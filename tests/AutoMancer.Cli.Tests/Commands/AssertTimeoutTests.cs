// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using AutoMancer.Cli.Commands;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Tests.Commands;

// assert's checks that count matches, when the search behind them times out and when it finishes empty.
public sealed class AssertTimeoutTests
{
    // Times out on every search for all matches; a single search finds an element, or times out too when findTimesOut is set.
    private sealed class TimingOutProvider(bool findTimesOut = false) : IElementProvider
    {
        public string ProviderName => "uia3";

        // Finds an element, so a scope resolves, unless told to time out.
        public Task<ElementHandle?> FindElementAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
            findTimesOut ? throw new TimeoutException() : Task.FromResult<ElementHandle?>(new("1", "uia3", new object()));

        // Always times out.
        public Task<IReadOnlyList<ElementHandle>> FindElementsAsync(Locator locator, AppSession session, CancellationToken ct = default) => throw new TimeoutException();

        // Always times out.
        public Task<ElementHandle?> FindScopedElementAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => throw new TimeoutException();

        // Always times out.
        public Task<IReadOnlyList<ElementHandle>> FindScopedElementsAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => throw new TimeoutException();

        // Has no parents to report.
        public Task<ElementHandle?> FindParentAsync(ElementHandle element, AppSession session, CancellationToken ct = default) => Task.FromResult<ElementHandle?>(null);

        // Has no tree to report.
        public Task<IReadOnlyList<ElementSnapshot>> SnapshotTreeAsync(AppSession session, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ElementSnapshot>>([]);
    }

    // Builds an App over provider with a short wait.
    private static App BuildApp(IElementProvider provider) =>
        App.CreateForTesting(AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1), [provider], new AppOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10, Logger = null });

    // Neither check may pass on a search that never finished, and both report it as a failed check that assert retries, not an exception that ends it.
    [Theory]
    [InlineData("count=0", false)]
    [InlineData("!exists", true)]
    public async Task SearchTimesOut_CheckFailsSayingSo(string expression, bool scoped)
    {
        var app = BuildApp(new TimingOutProvider());
        var target = new ScopedLocator(Locator.ByName("x"), scoped ? Locator.ByName("scope") : null);

        var check = Assert.Single(await AssertChecks.EvaluateAsync(app, target, [AssertChecks.Parse(expression)], 250, default));

        Assert.False(check.Passed);
        Assert.Contains("timed out", check.Detail);
    }

    // An unscoped !exists whose search never finished says so, instead of claiming the element was seen.
    [Fact]
    public async Task WaitUntilAbsent_SearchTimesOut_ReportsUnknown()
    {
        var check = await AssertChecks.WaitUntilAbsentAsync(BuildApp(new TimingOutProvider(findTimesOut: true)), Locator.ByName("x"), default);

        Assert.False(check.Passed);
        Assert.Null(check.Actual);
        Assert.Contains("timed out", check.Detail);
    }

    // One that is really still there is still reported as present.
    [Fact]
    public async Task WaitUntilAbsent_ElementStillThere_ReportsPresent()
    {
        var check = await AssertChecks.WaitUntilAbsentAsync(BuildApp(new TimingOutProvider()), Locator.ByName("x"), default);

        Assert.False(check.Passed);
        Assert.Equal(true, check.Actual);
        Assert.Null(check.Detail);
    }

    // Finds one element, visible and enabled, that the app times out on while it is being read when readTimesOut is set.
    private sealed class OneElementProvider(bool readTimesOut) : IElementProvider
    {
        public string ProviderName => "uia3";

        // Finds the element, with the blanks a timed-out read leaves when readTimesOut is set.
        public Task<ElementHandle?> FindElementAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
            Task.FromResult<ElementHandle?>(readTimesOut
                ? new("1", "uia3", new object()) { Name = "", AutomationId = "", ClassName = "", ControlType = "Unknown", IsEnabled = false, IsOffscreen = false, ReadTimedOut = true }
                : new("1", "uia3", new object()) { Name = "Save", ControlType = "Button", BoundingRect = new Rect(1, 2, 3, 4), IsEnabled = true, IsOffscreen = false });

        // Not used by these checks.
        public Task<IReadOnlyList<ElementHandle>> FindElementsAsync(Locator locator, AppSession session, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by these checks.
        public Task<ElementHandle?> FindScopedElementAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by these checks.
        public Task<IReadOnlyList<ElementHandle>> FindScopedElementsAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by these checks.
        public Task<ElementHandle?> FindParentAsync(ElementHandle element, AppSession session, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by these checks.
        public Task<IReadOnlyList<ElementSnapshot>> SnapshotTreeAsync(AppSession session, CancellationToken ct = default) => throw new NotSupportedException();
    }

    // The blanks of a half-read element look like "not visible", "disabled" and an empty name, so no check may pass on them; the element itself was still found.
    [Theory]
    [InlineData("!visible")]
    [InlineData("!enabled")]
    [InlineData("!clickable")]
    [InlineData("name=~^$")]
    [InlineData("control-type=Unknown")]
    public async Task ElementReadTimesOut_ChecksOnItsPropertiesFailSayingSo(string expression)
    {
        var checks = await AssertChecks.EvaluateAsync(BuildApp(new OneElementProvider(readTimesOut: true)), new(Locator.ByName("x"), null), [AssertChecks.Parse(expression)], 250, default);

        Assert.Equal(2, checks.Count);
        Assert.True(checks[0].Passed); // exists
        Assert.False(checks[1].Passed);
        Assert.Null(checks[1].Actual);
        Assert.Contains("timed out", checks[1].Detail);
    }

    // An element that was read in full is judged on its real values, both ways.
    [Theory]
    [InlineData("visible", true)]
    [InlineData("!visible", false)]
    [InlineData("enabled", true)]
    [InlineData("!enabled", false)]
    [InlineData("name=Save", true)]
    public async Task ElementReadInFull_ChecksUseItsProperties(string expression, bool passes)
    {
        var checks = await AssertChecks.EvaluateAsync(BuildApp(new OneElementProvider(readTimesOut: false)), new(Locator.ByName("x"), null), [AssertChecks.Parse(expression)], 250, default);

        Assert.Equal(passes, checks[1].Passed);
        Assert.Null(checks[1].Detail);
    }

    // Finishes every search: a scope is always found, the whole window holds matches elements, and nothing is inside a scope.
    private sealed class FinishingProvider(int matches) : IElementProvider
    {
        public string ProviderName => "uia3";

        // Finds the scope only.
        public Task<ElementHandle?> FindElementAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
            Task.FromResult(locator.Value == "scope" ? new ElementHandle("s", "uia3", new object()) : null);

        // Finds the given number of matches.
        public Task<IReadOnlyList<ElementHandle>> FindElementsAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ElementHandle>>([.. Enumerable.Range(0, matches).Select(i => new ElementHandle($"{i}", "uia3", new object()))]);

        // Finds nothing inside a scope.
        public Task<ElementHandle?> FindScopedElementAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => Task.FromResult<ElementHandle?>(null);

        // Finds nothing inside a scope.
        public Task<IReadOnlyList<ElementHandle>> FindScopedElementsAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ElementHandle>>([]);

        // Has no parents to report.
        public Task<ElementHandle?> FindParentAsync(ElementHandle element, AppSession session, CancellationToken ct = default) => Task.FromResult<ElementHandle?>(null);

        // Has no tree to report.
        public Task<IReadOnlyList<ElementSnapshot>> SnapshotTreeAsync(AppSession session, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ElementSnapshot>>([]);
    }

    // A search that finished and found nothing is a real answer, so waiting for absence passes.
    [Fact]
    public async Task WaitUntilAbsent_SearchFindsNothing_Passes()
    {
        var check = await AssertChecks.WaitUntilAbsentAsync(BuildApp(new FinishingProvider(0)), Locator.ByName("x"), default);

        Assert.True(check.Passed);
        Assert.Equal(false, check.Actual);
    }

    // Counts come from what the search returned, and an empty scoped search passes !exists.
    [Theory]
    [InlineData("count=2", false, true)]
    [InlineData("count=1", false, false)]
    [InlineData("!exists", true, true)]
    public async Task SearchFinishes_ChecksUseTheRealCount(string expression, bool scoped, bool passes)
    {
        var target = new ScopedLocator(Locator.ByName("x"), scoped ? Locator.ByName("scope") : null);

        var check = Assert.Single(await AssertChecks.EvaluateAsync(BuildApp(new FinishingProvider(2)), target, [AssertChecks.Parse(expression)], 250, default));

        Assert.Equal(passes, check.Passed);
    }
}
