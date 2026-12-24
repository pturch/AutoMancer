// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using System.IO;
using AutoMancer.Engine.Diagnostics;
using AutoMancer.Engine.Errors;

namespace AutoMancer.Engine.Core;

// Owns the engine's implicit-wait loops: polling the provider chain, lookups outside it, and retrying an action on a stale or not-yet-interactable element.
public sealed class ElementResolver
{
    private readonly IReadOnlyList<IElementProvider> _providers;
    private readonly ElementProviderOptions _options;
    private readonly IEngineLogger? _logger;
    private readonly int _foregroundActivationTimeoutMs;

    // Set for app.Force's resolver, so every handle it returns skips the enabled/visible gate.
    internal bool Force { get; init; }

    // What a wait's error adds when its last pass had a search that never finished.
    private const string TimedOutHint = "The last search timed out before finishing";

    // ---- Construction ----

    // Orders providers by ElementProviderOptions.ProviderChain, dropping any chain entry with no matching provider.
    public ElementResolver(IEnumerable<IElementProvider> providers, ElementProviderOptions? options = null, IEngineLogger? logger = null, int foregroundActivationTimeoutMs = 3_000)
    {
        _options = options ?? ElementProviderOptions.Default;
        _logger = logger;
        _foregroundActivationTimeoutMs = foregroundActivationTimeoutMs;

        var byName = providers.ToDictionary(p => p.ProviderName, StringComparer.OrdinalIgnoreCase);
        _providers = _options.ProviderChain
            .Where(byName.ContainsKey)
            .Select(name => byName[name])
            .ToList();
    }

    // Runs one provider's search; Finished is false when it timed out, since a search that didn't finish says nothing about what's there.
    private async Task<(bool Finished, T? Result)> TrySearchAsync<T>(string source, Func<Task<T>> search)
    {
        try
        {
            return (true, await search().ConfigureAwait(false));
        }
        catch (TimeoutException ex)
        {
            _logger?.Warn("Search timed out before finishing", new { provider = source, error = ex.Message });
            return (false, default);
        }
    }

    // Copies this resolver's per-App settings onto a handle it returns, so actions can read them without taking separate parameters.
    private void ApplySettingsTo(ElementHandle handle)
    {
        handle.Logger = _logger;
        handle.ForegroundActivationTimeoutMs = _foregroundActivationTimeoutMs;
        handle.Force = Force;
    }

    // Polls find, a lookup the provider chain can't make (a just-opened popup, the elements inside one, a window for a window view), every PollIntervalMs until it returns a match or ImplicitWaitMs elapses; throws ElementNotFoundError attributed to source, with no closest-match hint since the session tree isn't where it looked.
    internal async Task<ElementHandle> PollOutsideChainAsync(Locator locator, string source, Func<CancellationToken, Task<ElementHandle?>> find, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            var (finished, found) = await TrySearchAsync(source, () => find(ct)).ConfigureAwait(false);
            if (found is not null)
            {
                ApplySettingsTo(found);
                _logger?.Info("Element resolved", new { provider = source, locator.Strategy, locator.Value, elapsedMs = stopwatch.ElapsedMilliseconds });
                return found;
            }
            if (stopwatch.ElapsedMilliseconds >= _options.ImplicitWaitMs)
                throw new ElementNotFoundError(locator, [source], (int)stopwatch.ElapsedMilliseconds, hint: finished ? null : TimedOutHint);
            await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
        }
    }

    // WaitUntilGoneAsync's counterpart for a lookup outside the provider chain (a closing popup): polls isPresent until it reports false or ImplicitWaitMs elapses; throws ElementStillPresentError on timeout.
    internal async Task PollUntilGoneOutsideChainAsync(Locator locator, Func<CancellationToken, Task<bool>> isPresent, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        while (await isPresent(ct).ConfigureAwait(false))
        {
            if (stopwatch.ElapsedMilliseconds >= _options.ImplicitWaitMs)
                throw new ElementStillPresentError(locator, (int)stopwatch.ElapsedMilliseconds);
            await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
        }
    }

    // Runs action on what find returns; on StaleElementError (under ReresolveOnStale) or ElementNotInteractableError (unless Force) re-runs find and retries within ImplicitWaitMs — a recreated element gets a new RuntimeId, so re-finding is the only reliable way back to it; locator only labels the logs.
    internal async Task FindAndRunAsync(Locator locator, Func<CancellationToken, Task<ElementHandle>> find, Func<ElementHandle, Task> action, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            var element = await find(ct).ConfigureAwait(false);
            try
            {
                // Actions must raise StaleElementError before dispatching any input, since a retry here re-runs the whole action — staleness detected after a partial SendInput would duplicate it.
                await action(element).ConfigureAwait(false);
                return;
            }
            // ReresolveOnStale=false lets the error propagate instead, for callers driving their own recovery.
            catch (StaleElementError) when (_options.ReresolveOnStale && stopwatch.ElapsedMilliseconds < _options.ImplicitWaitMs)
            {
                _logger?.Warn("Element went stale mid-action, re-resolving via locator", new { locator.Strategy, locator.Value, staleId = element.Id, elapsedMs = stopwatch.ElapsedMilliseconds });
                await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
            }
            // Re-finds too, rather than re-checking the same handle, so an element replaced while becoming actionable is followed. Force never waits — what still throws for it (empty bounds, no keyboard focus) fails immediately.
            catch (ElementNotInteractableError ex) when (!Force && stopwatch.ElapsedMilliseconds < _options.ImplicitWaitMs)
            {
                _logger?.Info("Element not yet interactable, waiting", new { locator.Strategy, locator.Value, elementId = element.Id, reason = ex.Message, elapsedMs = stopwatch.ElapsedMilliseconds });
                await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
            }
        }
    }

    // ---- Finding a single element (public FindAsync/FindScopedAsync surface) ----

    // Polls the provider chain every PollIntervalMs until find (given a provider) returns a match or ImplicitWaitMs (or the implicitWaitMs override) elapses; throws ElementNotFoundError on timeout, with a closest-match hint and screenshot unless the wait was overridden.
    // Shared by the plain and scoped FindAsync paths — they only differ in which provider method find calls.
    private async Task<ElementHandle> PollAsync(Locator locator, AppSession session, Func<IElementProvider, Task<ElementHandle?>> find, CancellationToken ct, int? implicitWaitMs = null)
    {
        var stopwatch = Stopwatch.StartNew();
        var attempted = new List<string>();
        bool timedOut;

        while (true)
        {
            timedOut = false;
            foreach (var provider in _providers)
            {
                if (!attempted.Contains(provider.ProviderName))
                    attempted.Add(provider.ProviderName);

                // Delegates the actual lookup to the caller's closure — whole-session or scoped, per which FindAsync overload called in.
                var (finished, found) = await TrySearchAsync(provider.ProviderName, () => find(provider)).ConfigureAwait(false);
                timedOut |= !finished;
                if (found is not null)
                {
                    ApplySettingsTo(found);
                    _logger?.Info("Element resolved", new { provider = provider.ProviderName, locator.Strategy, locator.Value, elapsedMs = stopwatch.ElapsedMilliseconds });
                    return found;
                }
            }

            if (stopwatch.ElapsedMilliseconds >= (implicitWaitMs ?? _options.ImplicitWaitMs))
                break;

            await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
        }

        // An overridden wait means the caller runs its own retry loop (FindByScrollingAsync, once per scroll step), so the snapshot and screenshot are left to its final attempt.
        if (implicitWaitMs is not null)
            throw new ElementNotFoundError(locator, attempted.ToArray(), (int)stopwatch.ElapsedMilliseconds, hint: timedOut ? TimedOutHint : null);

        // No closest match after a timeout: the snapshot would likely wait out the same slow part of the app again.
        var tree = timedOut ? null : await TrySnapshotAsync(session, ct).ConfigureAwait(false);
        var closestMatch = tree is null ? null : ClosestMatchFinder.Find(locator, tree);
        var screenshotPath = _options.AnnotateFailureScreenshots ? await TrySaveAnnotatedScreenshotAsync(session, closestMatch?.BoundingRect, ct).ConfigureAwait(false) : null;
        throw new ElementNotFoundError(locator, attempted.ToArray(), (int)stopwatch.ElapsedMilliseconds, closestMatch, screenshotPath, timedOut ? TimedOutHint : null);
    }

    // Saves an annotated window screenshot to %TEMP% and returns its path; null (logged) on any failure, so a diagnostics problem never masks the ElementNotFoundError being thrown.
    private async Task<string?> TrySaveAnnotatedScreenshotAsync(AppSession session, Rect? highlight, CancellationToken ct)
    {
        try
        {
            var png = await Actions.ScreenshotAction.CaptureAnnotatedAsync(session.RootWindowHandle, highlight, ct).ConfigureAwait(false);
            var path = Path.Combine(Path.GetTempPath(), $"automancer-notfound-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
            await File.WriteAllBytesAsync(path, png, ct).ConfigureAwait(false);
            return path;
        }
        catch (Exception ex)
        {
            _logger?.Warn("Could not save annotated failure screenshot", new { error = ex.Message });
            return null;
        }
    }

    // Polls the provider chain until a match is found anywhere in the session, or ImplicitWaitMs elapses; throws ElementNotFoundError with a closest-match hint on timeout.
    public async Task<ElementHandle> FindAsync(Locator locator, AppSession session, CancellationToken ct = default)
    {
        if (locator.Strategy == LocatorStrategy.Spatial)
            return await FindSpatialAsync(locator, session, ct).ConfigureAwait(false);

        // Per-poll lookup: ask this provider for locator anywhere in session.
        return await PollAsync(locator, session, provider => provider.FindElementAsync(locator, session, ct), ct).ConfigureAwait(false);
    }

    // Polls the provider chain within a scope handle held fixed for the whole call, throwing StaleElementError if that scope is gone; implicitWaitMs overrides ImplicitWaitMs (0 = a single pass) for callers running their own retry loop.
    internal async Task<ElementHandle> FindScopedAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default, int? implicitWaitMs = null)
    {
        // locator (what we're searching FOR) is Spatial — unsupported combined with any scope, since anchor-relative matching needs a whole-session snapshot; scope is dropped.
        if (locator.Strategy == LocatorStrategy.Spatial)
        {
            _logger?.Warn("Scope is not honored for Spatial locators — searching the whole session instead", new { scope = scope.Id, locator.Direction, locator.MaxDistancePx });
            return await FindSpatialAsync(locator, session, ct).ConfigureAwait(false);
        }

        // Per-poll lookup: ask this provider for locator within scope's subtree.
        return await PollAsync(locator, session, provider => provider.FindScopedElementAsync(locator, session, scope, ct), ct, implicitWaitMs).ConfigureAwait(false);
    }

    // Resolves scope fresh via provider, then finds locator within it — picks up a scope element replaced mid-wait (e.g. a dialog that closes and reopens) instead of getting stuck against a dead handle.
    private async Task<ElementHandle?> FindViaFreshScopeAsync(IElementProvider provider, Locator locator, Locator scope, AppSession session, CancellationToken ct)
    {
        var scopeMatch = await provider.FindElementAsync(scope, session, ct).ConfigureAwait(false);
        if (scopeMatch is null)
            return null;

        try
        {
            return await provider.FindScopedElementAsync(locator, session, scopeMatch, ct).ConfigureAwait(false);
        }
        // Scope died between being resolved and searched — a miss for this attempt; the next poll re-resolves it.
        catch (StaleElementError) when (_options.ReresolveOnStale)
        {
            return null;
        }
    }

    // Resolves scope fresh from the same provider on every poll attempt, instead of once up front.
    public async Task<ElementHandle> FindScopedAsync(Locator locator, AppSession session, Locator scope, CancellationToken ct = default)
    {
        // locator (what we're searching FOR) is Spatial — unsupported combined with any scope, since anchor-relative matching needs a whole-session snapshot; scope is dropped.
        if (locator.Strategy == LocatorStrategy.Spatial)
        {
            _logger?.Warn("Scope is not honored for Spatial locators — searching the whole session instead", new { scope.Strategy, scope.Value, locator.Direction, locator.MaxDistancePx });
            return await FindSpatialAsync(locator, session, ct).ConfigureAwait(false);
        }

        // scope (the container we're searching WITHIN) is Spatial — a different, fully-supported case: only how the container is identified, not what we're searching for. No provider can redo this per poll, so resolve it up front and hold it, re-resolving only if it goes stale.
        if (scope.Strategy == LocatorStrategy.Spatial)
        {
            return await RetryOnStaleScopeAsync(scope, session, async () =>
            {
                var scopeHandle = await FindAsync(scope, session, ct).ConfigureAwait(false);
                return await FindScopedAsync(locator, session, scopeHandle, ct).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }

        return await PollAsync(locator, session, provider => FindViaFreshScopeAsync(provider, locator, scope, session, ct), ct).ConfigureAwait(false);
    }

    // Resolves LocatorStrategy.Spatial: the element nearest the anchor in the given direction, via SpatialMatcher; waits for the anchor, but looks for the target only once.
    private async Task<ElementHandle> FindSpatialAsync(Locator locator, AppSession session, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var anchor = await FindAsync(locator.Anchor!, session, ct).ConfigureAwait(false);
        // An empty rect (offscreen, collapsed) reads as the screen's origin, so measuring from it would pick whatever is near the corner.
        if (!(anchor.BoundingRect.Width > 0 && anchor.BoundingRect.Height > 0))
            throw new ElementNotFoundError(locator, new[] { "spatial" }, (int)stopwatch.ElapsedMilliseconds, hint: "The anchor was found but has no on-screen size to measure from");
        var tree = await TrySnapshotAsync(session, ct).ConfigureAwait(false);

        // Snapshot-backed stand-ins, only good for rect matching — they have no live native handle. They need a size too, for the same reason as the anchor.
        var candidates = (tree ?? Array.Empty<ElementSnapshot>())
            .DescendantsAndSelf()
            .Where(s => s.Id != anchor.Id && s.BoundingRect.Width > 0 && s.BoundingRect.Height > 0)
            .Select(s => new ElementHandle(s.Id, "snapshot", new object())
            {
                Name = s.Name,
                AutomationId = s.AutomationId,
                ClassName = s.ClassName,
                ControlType = s.ControlType,
                BoundingRect = s.BoundingRect,
            })
            .ToList();

        var nearest = SpatialMatcher.FindNearest(anchor.BoundingRect, candidates, locator.Direction!.Value, locator.MaxDistancePx!.Value);
        if (nearest is null)
            throw new ElementNotFoundError(locator, new[] { "spatial" }, (int)stopwatch.ElapsedMilliseconds);

        // Re-resolve the winner by RuntimeId so the caller gets a fully interactable handle, not the stand-in.
        return await FindAsync(Locator.ByRuntimeId(nearest.Id), session, ct).ConfigureAwait(false);
    }

    // Refuses a relative (Spatial) locator in a call that asks the providers directly: none of them understands one, so it would read as "no match" and let a wait for absence pass.
    private static void ThrowIfSpatial(Locator locator, string method)
    {
        if (locator.Strategy == LocatorStrategy.Spatial)
            throw new NotSupportedException($"{method} doesn't support relative locators (Locator.Near). Find the element with FindAsync first, then pass Locator.ByRuntimeId(element.Id).");
    }

    // ---- Waiting on element state (public) ----

    // Polls the provider chain every PollIntervalMs until every provider finishes a search without finding the locator, or ImplicitWaitMs elapses; throws ElementStillPresentError on timeout.
    public async Task WaitUntilGoneAsync(Locator locator, AppSession session, CancellationToken ct = default)
    {
        ThrowIfSpatial(locator, nameof(WaitUntilGoneAsync));
        var stopwatch = Stopwatch.StartNew();

        while (true)
        {
            var stillPresent = false;
            var timedOut = false;
            foreach (var provider in _providers)
            {
                bool finished;
                ElementHandle? found;
                try { (finished, found) = await TrySearchAsync(provider.ProviderName, () => provider.FindElementAsync(locator, session, ct)).ConfigureAwait(false); }
                // A closed popup view's elements are gone with it, which is what this waits for.
                catch (StaleElementError ex) when (session.RootElement is { } root && ex.Element == root) { (finished, found) = (true, null); }
                timedOut |= !finished;
                if (found is not null)
                {
                    stillPresent = true;
                    break;
                }
            }

            if (!stillPresent && !timedOut)
            {
                _logger?.Info("Element gone", new { locator.Strategy, locator.Value, elapsedMs = stopwatch.ElapsedMilliseconds });
                return;
            }

            if (stopwatch.ElapsedMilliseconds >= _options.ImplicitWaitMs)
            {
                // The element was still there on the last look, or that look never finished.
                if (stillPresent)
                    throw new ElementStillPresentError(locator, (int)stopwatch.ElapsedMilliseconds);
                throw new ElementStillPresentError(locator, (int)stopwatch.ElapsedMilliseconds, $"{TimedOutHint}, so it may already be gone") { SearchTimedOut = true };
            }

            await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
        }
    }

    // Polls the provider chain every PollIntervalMs until the located element satisfies condition, or ImplicitWaitMs elapses; throws ElementConditionTimeoutError on timeout. The primitive Stage 9's Expect() assertions poll on.
    public async Task<ElementHandle> WaitForAsync(Locator locator, Func<ElementHandle, bool> condition, AppSession session, CancellationToken ct = default)
    {
        ThrowIfSpatial(locator, nameof(WaitForAsync));
        var stopwatch = Stopwatch.StartNew();

        while (true)
        {
            var timedOut = false;
            foreach (var provider in _providers)
            {
                var (finished, found) = await TrySearchAsync(provider.ProviderName, () => provider.FindElementAsync(locator, session, ct)).ConfigureAwait(false);
                // A half-read element's blanks would pass for "not visible" or "disabled", so the condition isn't tried on one.
                if (!finished || found is { ReadTimedOut: true })
                {
                    timedOut = true;
                    continue;
                }
                if (found is not null && condition(found))
                {
                    ApplySettingsTo(found);
                    _logger?.Info("Wait condition met", new { provider = provider.ProviderName, locator.Strategy, locator.Value, elapsedMs = stopwatch.ElapsedMilliseconds });
                    return found;
                }
            }

            if (stopwatch.ElapsedMilliseconds >= _options.ImplicitWaitMs)
                throw new ElementConditionTimeoutError(locator, (int)stopwatch.ElapsedMilliseconds, timedOut ? TimedOutHint : null);

            await Task.Delay(_options.PollIntervalMs, ct).ConfigureAwait(false);
        }
    }

    // ---- Finding multiple elements (public FindAllAsync/FindAllScopedAsync surface) ----

    // Single pass across the provider chain (no retry) — calls find (given a provider) and returns the first non-empty match list; TimeoutException if nothing was found and a search timed out, since empty has to mean none are there. Shared by the plain and scoped FindAllAsync paths.
    private async Task<IReadOnlyList<ElementHandle>> FindAllViaAsync(Locator locator, Func<IElementProvider, Task<IReadOnlyList<ElementHandle>>> find, CancellationToken ct)
    {
        ThrowIfSpatial(locator, "Finding all matches");
        var timedOut = false;
        foreach (var provider in _providers)
        {
            var (finished, matches) = await TrySearchAsync(provider.ProviderName, () => find(provider)).ConfigureAwait(false);
            timedOut |= !finished;
            if (matches is { Count: > 0 })
            {
                foreach (var match in matches)
                    ApplySettingsTo(match);
                _logger?.Info("Elements found", new { provider = provider.ProviderName, locator.Strategy, locator.Value, count = matches.Count });
                return matches;
            }
        }

        if (timedOut)
            throw new TimeoutException($"No matches for {locator.Strategy}={locator.Value}, but a search timed out before finishing, so there may be some.");
        return Array.Empty<ElementHandle>();
    }

    // Single pass across the provider chain (no retry) — returns the first provider's non-empty match list from anywhere in the session.
    public async Task<IReadOnlyList<ElementHandle>> FindAllAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
        await FindAllViaAsync(locator, provider => provider.FindElementsAsync(locator, session, ct), ct).ConfigureAwait(false);

    // Single pass across the provider chain (no retry) — returns the first provider's non-empty match list within a scope handle held fixed for the call; StaleElementError if that scope is gone. Used directly for held-handle reuse and as the Spatial-scope fallback in the public overload below.
    internal async Task<IReadOnlyList<ElementHandle>> FindAllScopedAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) =>
        await FindAllViaAsync(locator, provider => provider.FindScopedElementsAsync(locator, session, scope, ct), ct).ConfigureAwait(false);

    // Resolves scope fresh via provider, then finds all locator matches within it.
    private static async Task<IReadOnlyList<ElementHandle>> FindAllViaFreshScopeAsync(IElementProvider provider, Locator locator, Locator scope, AppSession session, CancellationToken ct)
    {
        var scopeMatch = await provider.FindElementAsync(scope, session, ct).ConfigureAwait(false);
        if (scopeMatch is null)
            return [];

        return await provider.FindScopedElementsAsync(locator, session, scopeMatch, ct).ConfigureAwait(false);
    }

    // Resolves scope fresh from the same provider as part of this call, instead of taking a held handle; a scope that dies between being resolved and searched is re-resolved and searched again (see RetryOnStaleScopeAsync).
    // This also lets the whole provider chain work end to end — a scope resolved by one provider's native handle can't be honored by another.
    public async Task<IReadOnlyList<ElementHandle>> FindAllScopedAsync(Locator locator, AppSession session, Locator scope, CancellationToken ct = default)
    {
        // If the scope is identified via a Spatial locator, no provider can refresh it on its own — the whole Spatial resolution reruns instead.
        if (scope.Strategy == LocatorStrategy.Spatial)
        {
            return await RetryOnStaleScopeAsync(scope, session, async () =>
            {
                var scopeHandle = await FindAsync(scope, session, ct).ConfigureAwait(false);
                return await FindAllScopedAsync(locator, session, scopeHandle, ct).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }

        // But for the others, we can refresh the scope element and provider before searching.
        return await RetryOnStaleScopeAsync(scope, session, () => FindAllViaAsync(locator, provider => FindAllViaFreshScopeAsync(provider, locator, scope, session, ct), ct)).ConfigureAwait(false);
    }

    // Reruns attempt immediately on StaleElementError, up to ImplicitWaitMs, so a Locator scope that PollAsync can't refresh (FindAll, Spatial) is re-resolved rather than reported as empty.
    private async Task<T> RetryOnStaleScopeAsync<T>(Locator scope, AppSession session, Func<Task<T>> attempt)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return await attempt().ConfigureAwait(false);
            }
            // ReresolveOnStale=false lets the error propagate instead, for callers driving their own recovery; a closed popup view's root isn't coming back, so it isn't retried either.
            catch (StaleElementError ex) when (_options.ReresolveOnStale && ex.Element != session.RootElement && stopwatch.ElapsedMilliseconds < _options.ImplicitWaitMs)
            {
                _logger?.Warn("Scope went stale mid-search, re-resolving via locator", new { scope.Strategy, scope.Value, staleId = ex.Element.Id, elapsedMs = stopwatch.ElapsedMilliseconds });
            }
        }
    }

    // ---- Tree snapshot (public) ----

    // Snapshots the tree from the first provider whose result has descendants beneath the root; one whose snapshot times out is skipped.
    public async Task<IReadOnlyList<ElementSnapshot>?> TrySnapshotAsync(AppSession session, CancellationToken ct = default)
    {
        IReadOnlyList<ElementSnapshot>? rootOnlyFallback = null;
        string? rootOnlyProviderName = null;

        foreach (var provider in _providers)
        {
            var (_, snapshot) = await TrySearchAsync(provider.ProviderName, () => provider.SnapshotTreeAsync(session, ct)).ConfigureAwait(false);
            if (snapshot is null or { Count: 0 })
                continue;

            if (snapshot.Any(s => s.Children.Count > 0))
            {
                _logger?.Info("Snapshot taken", new { provider = provider.ProviderName, count = snapshot.Count });
                return snapshot;
            }

            // A childless root (e.g. UIA3 seeing the window but none of its content) doesn't count as success —
            // keep trying later providers for one that actually sees content, but remember this in case none do.
            rootOnlyFallback ??= snapshot;
            rootOnlyProviderName ??= provider.ProviderName;
        }

        // No provider ever found descendants — settle for the first root-only result rather than null.
        if (rootOnlyFallback is not null)
            _logger?.Info("Snapshot taken (root only — no descendants found by any provider)", new { provider = rootOnlyProviderName, count = rootOnlyFallback.Count });

        return rootOnlyFallback;
    }
}
