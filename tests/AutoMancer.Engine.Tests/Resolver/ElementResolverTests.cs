// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Diagnostics;
using AutoMancer.Engine.Errors;
using Moq;

namespace AutoMancer.Engine.Tests.Resolver;

public sealed class ElementResolverTests
{
    private static readonly AppSession Session = AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1);
    private static readonly Locator TestLocator = Locator.ByName("Submit");

    private static ElementHandle Handle(string id) => new(id, "test", new object());

    private static Mock<IElementProvider> MockProvider(string name, ElementHandle? findResult, Locator? locator = null)
    {
        var mock = new Mock<IElementProvider>();
        mock.SetupGet(p => p.ProviderName).Returns(name);
        mock.Setup(p => p.FindElementAsync(locator ?? TestLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(findResult);
        mock.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<ElementSnapshot>());
        return mock;
    }

    [Fact]
    public async Task FindAsync_FirstProviderSucceeds_ReturnsImmediately()
    {
        var handle = Handle("1");
        var provider = MockProvider("uia3", handle);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] });

        var result = await resolver.FindAsync(TestLocator, Session);

        Assert.Same(handle, result);
        provider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task FindAsync_AllProvidersFail_ThrowsElementNotFoundError()
    {
        var provider = MockProvider("uia3", null);
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 };
        var resolver = new ElementResolver([provider.Object], options);

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() => resolver.FindAsync(TestLocator, Session));

        Assert.Equal(TestLocator, ex.Locator);
        Assert.Contains("uia3", ex.AttemptedProviders);
    }

    [Fact]
    public async Task FindAsync_FirstProviderFails_FallsThroughToSecondProvider()
    {
        var handle = Handle("2");
        var failingProvider = MockProvider("uia3", null);
        var succeedingProvider = MockProvider("uia2", handle);
        var options = new ElementProviderOptions { ProviderChain = ["uia3", "uia2"] };
        var resolver = new ElementResolver([failingProvider.Object, succeedingProvider.Object], options);

        var result = await resolver.FindAsync(TestLocator, Session);

        Assert.Same(handle, result);
        failingProvider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Once);
        succeedingProvider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WaitUntilGoneAsync_AllProvidersReturnNull_ResolvesImmediately()
    {
        var provider = MockProvider("uia3", null);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] });

        await resolver.WaitUntilGoneAsync(TestLocator, Session);

        provider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WaitUntilGoneAsync_ElementDisappearsOnSecondPoll_ResolvesAfterRetry()
    {
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.SetupSequence(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Handle("1"))
            .ReturnsAsync((ElementHandle?)null);
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5000, PollIntervalMs = 10 };
        var resolver = new ElementResolver([provider.Object], options);

        await resolver.WaitUntilGoneAsync(TestLocator, Session);

        provider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task WaitUntilGoneAsync_ElementStillFoundAfterTimeout_ThrowsElementStillPresentError()
    {
        var provider = MockProvider("uia3", Handle("1"));
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 };
        var resolver = new ElementResolver([provider.Object], options);

        var ex = await Assert.ThrowsAsync<ElementStillPresentError>(() => resolver.WaitUntilGoneAsync(TestLocator, Session));

        Assert.Equal(TestLocator, ex.Locator);
    }

    [Fact]
    public async Task WaitUntilGoneAsync_OneProviderStillFindsElement_KeepsWaiting()
    {
        var goneProvider = MockProvider("uia3", null);
        var stillPresentProvider = MockProvider("uia2", Handle("1"));
        var options = new ElementProviderOptions { ProviderChain = ["uia3", "uia2"], ImplicitWaitMs = 30, PollIntervalMs = 10 };
        var resolver = new ElementResolver([goneProvider.Object, stillPresentProvider.Object], options);

        await Assert.ThrowsAsync<ElementStillPresentError>(() => resolver.WaitUntilGoneAsync(TestLocator, Session));

        stillPresentProvider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task WaitForAsync_ConditionAlreadyTrue_ReturnsImmediately()
    {
        var handle = Handle("1");
        var provider = MockProvider("uia3", handle);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] });

        var result = await resolver.WaitForAsync(TestLocator, e => e.Id == "1", Session);

        Assert.Same(handle, result);
        provider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WaitForAsync_ConditionBecomesTrueOnSecondPoll_ResolvesAfterRetry()
    {
        var stale = Handle("stale");
        var fresh = Handle("fresh");
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.SetupSequence(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stale)
            .ReturnsAsync(fresh);
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5000, PollIntervalMs = 10 };
        var resolver = new ElementResolver([provider.Object], options);

        var result = await resolver.WaitForAsync(TestLocator, e => e.Id == "fresh", Session);

        Assert.Same(fresh, result);
        provider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task WaitForAsync_ConditionNeverTrue_ThrowsElementConditionTimeoutError()
    {
        var provider = MockProvider("uia3", Handle("1"));
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 };
        var resolver = new ElementResolver([provider.Object], options);

        var ex = await Assert.ThrowsAsync<ElementConditionTimeoutError>(() => resolver.WaitForAsync(TestLocator, e => e.Id == "never", Session));

        Assert.Equal(TestLocator, ex.Locator);
    }

    [Fact]
    public async Task WaitForAsync_ElementNeverFound_ThrowsElementConditionTimeoutError()
    {
        var provider = MockProvider("uia3", null);
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 };
        var resolver = new ElementResolver([provider.Object], options);

        await Assert.ThrowsAsync<ElementConditionTimeoutError>(() => resolver.WaitForAsync(TestLocator, _ => true, Session));
    }

    [Fact]
    public async Task FindAsync_Success_WritesInfoLogEntry()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = MockProvider("uia3", Handle("1"));
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        await resolver.FindAsync(TestLocator, Session);

        Assert.Contains("Element resolved", writer.ToString());
    }

    [Fact]
    public async Task WaitUntilGoneAsync_Success_WritesInfoLogEntry()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = MockProvider("uia3", null);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        await resolver.WaitUntilGoneAsync(TestLocator, Session);

        Assert.Contains("Element gone", writer.ToString());
    }

    [Fact]
    public async Task WaitForAsync_Success_WritesInfoLogEntry()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = MockProvider("uia3", Handle("1"));
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        await resolver.WaitForAsync(TestLocator, e => e.Id == "1", Session);

        Assert.Contains("Wait condition met", writer.ToString());
    }

    [Fact]
    public async Task FindAllAsync_Success_WritesInfoLogEntryWithMatchCount()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementsAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Handle("1"), Handle("2")]);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        var results = await resolver.FindAllAsync(TestLocator, Session);

        Assert.Equal(2, results.Count);
        Assert.Contains("Elements found", writer.ToString());
        Assert.Contains("\"count\":2", writer.ToString());
    }

    [Fact]
    public async Task FindAllAsync_NoMatches_WritesNoLogEntry()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementsAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ElementHandle>());
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        var results = await resolver.FindAllAsync(TestLocator, Session);

        Assert.Empty(results);
        Assert.Empty(writer.ToString());
    }

    [Fact]
    public async Task TrySnapshotAsync_Success_WritesInfoLogEntryWithSnapshotCount()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        var snapshot = new ElementSnapshot("1", "root", null, null, "Window", default, Array.Empty<ElementSnapshot>());
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([snapshot]);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        var result = await resolver.TrySnapshotAsync(Session);

        Assert.NotNull(result);
        Assert.Contains("Snapshot taken", writer.ToString());
        Assert.Contains("\"count\":1", writer.ToString());
    }

    [Fact]
    public async Task TrySnapshotAsync_AllProvidersEmpty_WritesNoLogEntry()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var provider = MockProvider("uia3", null);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        var result = await resolver.TrySnapshotAsync(Session);

        Assert.Null(result);
        Assert.Empty(writer.ToString());
    }

    [Fact]
    public async Task FindAsync_SpatialLocator_ResolvesNearestCandidateByRuntimeId()
    {
        var anchorLocator = Locator.ByName("Username");
        var spatialLocator = Locator.Near(anchorLocator, SpatialDirection.RightOf, maxDistancePx: 200);
        var anchorHandle = new ElementHandle("anchor-rid", "test", new object()) { BoundingRect = new Rect(0, 0, 50, 20) };
        var nearCandidate = new ElementSnapshot("near-rid", "Input", null, "Edit", "Edit", new Rect(60, 0, 50, 20), Array.Empty<ElementSnapshot>());
        var farCandidate = new ElementSnapshot("far-rid", "Other", null, "Edit", "Edit", new Rect(500, 0, 50, 20), Array.Empty<ElementSnapshot>());
        var resolvedHandle = new ElementHandle("near-rid", "test", new object());

        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(anchorLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(anchorHandle);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([nearCandidate, farCandidate]);
        provider.Setup(p => p.FindElementAsync(Locator.ByRuntimeId("near-rid"), Session, It.IsAny<CancellationToken>())).ReturnsAsync(resolvedHandle);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] });

        var result = await resolver.FindAsync(spatialLocator, Session);

        Assert.Same(resolvedHandle, result);
    }

    [Fact]
    public async Task FindAsync_SpatialLocator_NoQualifyingCandidate_ThrowsElementNotFoundError()
    {
        var anchorLocator = Locator.ByName("Username");
        var spatialLocator = Locator.Near(anchorLocator, SpatialDirection.RightOf, maxDistancePx: 10);
        var anchorHandle = new ElementHandle("anchor-rid", "test", new object()) { BoundingRect = new Rect(0, 0, 50, 20) };
        var tooFar = new ElementSnapshot("far-rid", "Other", null, "Edit", "Edit", new Rect(500, 0, 50, 20), Array.Empty<ElementSnapshot>());

        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(anchorLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(anchorHandle);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([tooFar]);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 });

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() => resolver.FindAsync(spatialLocator, Session));

        Assert.Equal(spatialLocator, ex.Locator);
    }

    // An element with an empty rect (offscreen, collapsed) never wins a spatial match, though (0,0,0,0) reads as a box at the screen's origin.
    [Fact]
    public async Task FindAsync_SpatialLocator_EmptyRectCandidate_IsSkipped()
    {
        var anchorLocator = Locator.ByName("Username");
        var spatialLocator = Locator.Near(anchorLocator, SpatialDirection.LeftOf, maxDistancePx: 200);
        var anchorHandle = new ElementHandle("anchor-rid", "test", new object()) { BoundingRect = new Rect(20, 0, 50, 20) };
        var hidden = new ElementSnapshot("hidden-rid", "Hidden", null, "Edit", "Edit", default, Array.Empty<ElementSnapshot>());

        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(anchorLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(anchorHandle);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([hidden]);
        provider.Setup(p => p.FindElementAsync(Locator.ByRuntimeId("hidden-rid"), Session, It.IsAny<CancellationToken>())).ReturnsAsync(new ElementHandle("hidden-rid", "test", new object()));
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 });

        await Assert.ThrowsAsync<ElementNotFoundError>(() => resolver.FindAsync(spatialLocator, Session));
    }

    // An anchor with no size has no position to measure from; it used to count as the screen's top-left corner, picking whatever was near it.
    [Fact]
    public async Task FindAsync_SpatialLocator_AnchorHasNoSize_ThrowsElementNotFoundErrorSayingSo()
    {
        var anchorLocator = Locator.ByName("Anchor");
        var provider = MockProvider("uia3", Handle("anchor"), anchorLocator);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ElementSnapshot("corner", "Corner", null, null, "Button", new Rect(5, 0, 20, 20), [])]);
        provider.Setup(p => p.FindElementAsync(Locator.ByRuntimeId("corner"), Session, It.IsAny<CancellationToken>())).ReturnsAsync(Handle("corner"));

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() => ShortWaitResolver(provider).FindAsync(Locator.Near(anchorLocator, SpatialDirection.RightOf), Session));

        Assert.Contains("no on-screen size", ex.Message);
    }

    [Fact]
    public async Task FindAsync_SpatialLocator_AnchorNotFound_PropagatesElementNotFoundError()
    {
        var anchorLocator = Locator.ByName("Username");
        var spatialLocator = Locator.Near(anchorLocator, SpatialDirection.RightOf);
        var options = new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50, PollIntervalMs = 10 };
        var provider = MockProvider("uia3", null, anchorLocator);
        var resolver = new ElementResolver([provider.Object], options);

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() => resolver.FindAsync(spatialLocator, Session));

        Assert.Equal(anchorLocator, ex.Locator);
    }

    // Proves scope is resolved independently per provider, not once globally then reused everywhere. Provider A can see the scope element but not the target inside it; provider B can find both, using its own resolution of scope. A single global scope resolve (the old design) would settle on provider A's handle first, and provider B could never honor a handle it didn't resolve itself — so the search would fail even though provider B could have succeeded end to end on its own.
    [Fact]
    public async Task FindScopedAsync_FirstProviderResolvesScopeButNotTarget_SecondProviderSucceedsWithItsOwnScope()
    {
        var scope = Locator.ByName("Dialog");
        var scopeHandleA = Handle("dialog-a");
        var scopeHandleB = Handle("dialog-b");
        var target = Handle("target");

        var providerA = new Mock<IElementProvider>();
        providerA.SetupGet(p => p.ProviderName).Returns("uia3");
        providerA.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(scopeHandleA);
        providerA.Setup(p => p.FindScopedElementAsync(TestLocator, Session, scopeHandleA, It.IsAny<CancellationToken>())).ReturnsAsync((ElementHandle?)null);

        var providerB = new Mock<IElementProvider>();
        providerB.SetupGet(p => p.ProviderName).Returns("uia2");
        providerB.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(scopeHandleB);
        providerB.Setup(p => p.FindScopedElementAsync(TestLocator, Session, scopeHandleA, It.IsAny<CancellationToken>())).ReturnsAsync((ElementHandle?)null);
        providerB.Setup(p => p.FindScopedElementAsync(TestLocator, Session, scopeHandleB, It.IsAny<CancellationToken>())).ReturnsAsync(target);

        var options = new ElementProviderOptions { ProviderChain = ["uia3", "uia2"] };
        var resolver = new ElementResolver([providerA.Object, providerB.Object], options);

        var result = await resolver.FindScopedAsync(TestLocator, Session, scope);

        Assert.Same(target, result);
        providerB.Verify(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>()), Times.Once);
        providerB.Verify(p => p.FindScopedElementAsync(TestLocator, Session, scopeHandleB, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Same cross-provider fallback as above, for the single-pass FindAllScopedAsync path.
    [Fact]
    public async Task FindAllScopedAsync_FirstProviderResolvesScopeButNotTarget_SecondProviderSucceedsWithItsOwnScope()
    {
        var scope = Locator.ByName("Dialog");
        var scopeHandleA = Handle("dialog-a");
        var scopeHandleB = Handle("dialog-b");
        var targets = new[] { Handle("t1"), Handle("t2") };

        var providerA = new Mock<IElementProvider>();
        providerA.SetupGet(p => p.ProviderName).Returns("uia3");
        providerA.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(scopeHandleA);
        providerA.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, scopeHandleA, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<ElementHandle>());

        var providerB = new Mock<IElementProvider>();
        providerB.SetupGet(p => p.ProviderName).Returns("uia2");
        providerB.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(scopeHandleB);
        providerB.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, scopeHandleA, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<ElementHandle>());
        providerB.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, scopeHandleB, It.IsAny<CancellationToken>())).ReturnsAsync(targets);

        var options = new ElementProviderOptions { ProviderChain = ["uia3", "uia2"] };
        var resolver = new ElementResolver([providerA.Object, providerB.Object], options);

        var result = await resolver.FindAllScopedAsync(TestLocator, Session, scope);

        Assert.Equal(2, result.Count);
        Assert.Same(targets[0], result[0]);
        Assert.Same(targets[1], result[1]);
    }

    // A held scope that's gone can't be re-resolved, so the provider's StaleElementError reaches the caller instead of reading as "nothing matches".
    [Fact]
    public async Task FindAllScopedAsync_HeldScopeGoneStale_PropagatesStaleElementError()
    {
        var heldScope = Handle("dialog-old");
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, heldScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(heldScope, "gone"));
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] });

        var ex = await Assert.ThrowsAsync<StaleElementError>(() => resolver.FindAllScopedAsync(TestLocator, Session, heldScope));

        Assert.Same(heldScope, ex.Element);
    }

    // Provider whose scope locator resolves to staleScope first and rebuiltScope after, with staleScope's FindAll raising StaleElementError — a dialog closed and reopened between resolve and search.
    private static Mock<IElementProvider> ScopeRebuiltMidCallProvider(Locator scope, ElementHandle staleScope, ElementHandle? rebuiltScope, IReadOnlyList<ElementHandle> rebuiltMatches)
    {
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.SetupSequence(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync(staleScope)
            .ReturnsAsync(rebuiltScope);
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, staleScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(staleScope, "gone"));
        if (rebuiltScope is not null)
            provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, rebuiltScope, It.IsAny<CancellationToken>())).ReturnsAsync(rebuiltMatches);
        return provider;
    }

    // A Locator scope is the engine's to keep fresh: one that dies mid-call is re-resolved and the rebuilt scope searched, immediately rather than after a PollIntervalMs wait.
    [Fact]
    public async Task FindAllScopedAsync_LocatorScopeGoesStaleMidCall_ReresolvesImmediatelyAndReturnsRebuiltScopesMatches()
    {
        var scope = Locator.ByName("Dialog");
        var targets = new[] { Handle("t1"), Handle("t2") };
        var provider = ScopeRebuiltMidCallProvider(scope, Handle("dialog-old"), Handle("dialog-new"), targets);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 10_000, PollIntervalMs = 5_000 });
        var stopwatch = Stopwatch.StartNew();

        var results = await resolver.FindAllScopedAsync(TestLocator, Session, scope);

        Assert.Equal(targets, results);
        Assert.True(stopwatch.ElapsedMilliseconds < 2_000, $"took {stopwatch.ElapsedMilliseconds}ms — the re-resolve waited a PollIntervalMs instead of running immediately");
    }

    // The re-resolve ends on its own: a scope that's gone for good no longer resolves, which is a genuine empty result.
    [Fact]
    public async Task FindAllScopedAsync_LocatorScopeGoneForGood_ReturnsEmpty()
    {
        var scope = Locator.ByName("Dialog");
        var provider = ScopeRebuiltMidCallProvider(scope, Handle("dialog-old"), null, []);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 10_000 });

        var results = await resolver.FindAllScopedAsync(TestLocator, Session, scope);

        Assert.Empty(results);
    }

    // ImplicitWaitMs caps a UI that keeps rebuilding faster than it can be read — past it, the error propagates rather than becoming empty.
    [Fact]
    public async Task FindAllScopedAsync_LocatorScopeStaysStalePastImplicitWait_PropagatesStaleElementError()
    {
        var scope = Locator.ByName("Dialog");
        var staleScope = Handle("dialog-old");
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(staleScope);
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, staleScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(staleScope, "gone"));
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 50 });

        await Assert.ThrowsAsync<StaleElementError>(() => resolver.FindAllScopedAsync(TestLocator, Session, scope));
    }

    [Fact]
    public async Task FindAllScopedAsync_ReresolveOnStaleFalse_PropagatesOnFirstStale()
    {
        var scope = Locator.ByName("Dialog");
        var provider = ScopeRebuiltMidCallProvider(scope, Handle("dialog-old"), Handle("dialog-new"), [Handle("t1")]);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ReresolveOnStale = false });

        await Assert.ThrowsAsync<StaleElementError>(() => resolver.FindAllScopedAsync(TestLocator, Session, scope));
        provider.Verify(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Control: re-resolving is for staleness only — a genuinely empty result still makes exactly one pass, like Playwright's locator.all().
    [Fact]
    public async Task FindAllScopedAsync_LiveScopeWithNoMatches_MakesExactlyOnePass()
    {
        var scope = Locator.ByName("Dialog");
        var liveScope = Handle("dialog");
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(liveScope);
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, liveScope, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<ElementHandle>());
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 10_000 });

        var results = await resolver.FindAllScopedAsync(TestLocator, Session, scope);

        Assert.Empty(results);
        provider.Verify(p => p.FindScopedElementsAsync(TestLocator, Session, liveScope, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Single-element find: a scope that dies between being resolved and searched is a miss for that poll, and the next poll's fresh resolve finds the rebuilt scope.
    [Fact]
    public async Task FindScopedAsync_LocatorScopeGoesStaleBetweenResolveAndSearch_NextPollFindsRebuiltScope()
    {
        var scope = Locator.ByName("Dialog");
        var staleScope = Handle("dialog-old");
        var rebuiltScope = Handle("dialog-new");
        var target = Handle("target");
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.SetupSequence(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync(staleScope)
            .ReturnsAsync(rebuiltScope);
        provider.Setup(p => p.FindScopedElementAsync(TestLocator, Session, staleScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(staleScope, "gone"));
        provider.Setup(p => p.FindScopedElementAsync(TestLocator, Session, rebuiltScope, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5_000, PollIntervalMs = 10 });

        var result = await resolver.FindScopedAsync(TestLocator, Session, scope);

        Assert.Same(target, result);
    }

    [Fact]
    public async Task FindScopedAsync_LocatorScopeGoesStale_ReresolveOnStaleFalse_PropagatesStaleElementError()
    {
        var scope = Locator.ByName("Dialog");
        var staleScope = Handle("dialog-old");
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ReturnsAsync(staleScope);
        provider.Setup(p => p.FindScopedElementAsync(TestLocator, Session, staleScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(staleScope, "gone"));
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ReresolveOnStale = false });

        await Assert.ThrowsAsync<StaleElementError>(() => resolver.FindScopedAsync(TestLocator, Session, scope));
    }

    // The locator being searched FOR is Spatial — unsupported combined with any scope, so scope must be dropped (never passed to FindScopedElementAsync) and a warning logged, rather than the search silently timing out.
    [Fact]
    public async Task FindScopedAsync_SpatialLocator_DropsScopeAndLogsWarning()
    {
        var writer = new StringWriter();
        var logger = new EngineLogger(writer);
        var anchorLocator = Locator.ByName("Username");
        var spatialLocator = Locator.Near(anchorLocator, SpatialDirection.RightOf, maxDistancePx: 200);
        var scope = Locator.ByName("Dialog");
        var anchorHandle = new ElementHandle("anchor-rid", "test", new object()) { BoundingRect = new Rect(0, 0, 50, 20) };
        var nearCandidate = new ElementSnapshot("near-rid", "Input", null, "Edit", "Edit", new Rect(60, 0, 50, 20), Array.Empty<ElementSnapshot>());
        var resolvedHandle = new ElementHandle("near-rid", "test", new object());

        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(anchorLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(anchorHandle);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([nearCandidate]);
        provider.Setup(p => p.FindElementAsync(Locator.ByRuntimeId("near-rid"), Session, It.IsAny<CancellationToken>())).ReturnsAsync(resolvedHandle);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] }, logger);

        var result = await resolver.FindScopedAsync(spatialLocator, Session, scope);

        Assert.Same(resolvedHandle, result);
        Assert.Contains("Scope is not honored for Spatial locators", writer.ToString());
        provider.Verify(p => p.FindScopedElementAsync(It.IsAny<Locator>(), Session, It.IsAny<ElementHandle>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // scope (the container) being identified via a Spatial locator is a different, fully-supported case — it's resolved once via the normal spatial path (anchor + snapshot), not per-provider, since no provider can redo that resolution on its own.
    [Fact]
    public async Task FindScopedAsync_SpatialScope_ResolvesScopeOnceThenSearchesWithinIt()
    {
        var anchorLocator = Locator.ByName("Toolbar");
        var spatialScope = Locator.Near(anchorLocator, SpatialDirection.Below, maxDistancePx: 200);
        var anchorHandle = new ElementHandle("anchor-rid", "test", new object()) { BoundingRect = new Rect(0, 0, 50, 20) };
        var panelCandidate = new ElementSnapshot("panel-rid", "Panel", null, "Pane", "Pane", new Rect(0, 30, 200, 200), Array.Empty<ElementSnapshot>());
        var scopeHandle = new ElementHandle("panel-rid", "test", new object());
        var target = Handle("target");

        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(anchorLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(anchorHandle);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([panelCandidate]);
        provider.Setup(p => p.FindElementAsync(Locator.ByRuntimeId("panel-rid"), Session, It.IsAny<CancellationToken>())).ReturnsAsync(scopeHandle);
        provider.Setup(p => p.FindScopedElementAsync(TestLocator, Session, scopeHandle, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"] });

        var result = await resolver.FindScopedAsync(TestLocator, Session, spatialScope);

        Assert.Same(target, result);
        provider.Verify(p => p.FindElementAsync(spatialScope, Session, It.IsAny<CancellationToken>()), Times.Never);
    }

    // Provider whose Spatial scope (a panel below a toolbar anchor) resolves to staleScope first and rebuiltScope after.
    private static Mock<IElementProvider> SpatialScopeRebuiltProvider(Locator anchorLocator, ElementHandle staleScope, ElementHandle rebuiltScope)
    {
        var anchorHandle = new ElementHandle("anchor-rid", "test", new object()) { BoundingRect = new Rect(0, 0, 50, 20) };
        var panelCandidate = new ElementSnapshot("panel-rid", "Panel", null, "Pane", "Pane", new Rect(0, 30, 200, 200), Array.Empty<ElementSnapshot>());
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia3");
        provider.Setup(p => p.FindElementAsync(anchorLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(anchorHandle);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync([panelCandidate]);
        provider.SetupSequence(p => p.FindElementAsync(Locator.ByRuntimeId("panel-rid"), Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync(staleScope)
            .ReturnsAsync(rebuiltScope);
        return provider;
    }

    // A Spatial scope is still a Locator the caller handed us, so a held scope that goes stale reruns the whole Spatial resolution rather than polling a dead handle until ElementNotFoundError.
    [Fact]
    public async Task FindScopedAsync_SpatialScopeGoesStale_RerunsSpatialResolutionAndFindsInRebuiltScope()
    {
        var anchorLocator = Locator.ByName("Toolbar");
        var spatialScope = Locator.Near(anchorLocator, SpatialDirection.Below, maxDistancePx: 200);
        var staleScope = Handle("panel-old");
        var rebuiltScope = Handle("panel-new");
        var target = Handle("target");
        var provider = SpatialScopeRebuiltProvider(anchorLocator, staleScope, rebuiltScope);
        provider.Setup(p => p.FindScopedElementAsync(TestLocator, Session, staleScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(staleScope, "gone"));
        provider.Setup(p => p.FindScopedElementAsync(TestLocator, Session, rebuiltScope, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5_000 });

        var result = await resolver.FindScopedAsync(TestLocator, Session, spatialScope);

        Assert.Same(target, result);
    }

    [Fact]
    public async Task FindAllScopedAsync_SpatialScopeGoesStale_RerunsSpatialResolutionAndSearchesRebuiltScope()
    {
        var anchorLocator = Locator.ByName("Toolbar");
        var spatialScope = Locator.Near(anchorLocator, SpatialDirection.Below, maxDistancePx: 200);
        var staleScope = Handle("panel-old");
        var rebuiltScope = Handle("panel-new");
        var targets = new[] { Handle("t1"), Handle("t2") };
        var provider = SpatialScopeRebuiltProvider(anchorLocator, staleScope, rebuiltScope);
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, staleScope, It.IsAny<CancellationToken>())).ThrowsAsync(new StaleElementError(staleScope, "gone"));
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, rebuiltScope, It.IsAny<CancellationToken>())).ReturnsAsync(targets);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5_000 });

        var results = await resolver.FindAllScopedAsync(TestLocator, Session, spatialScope);

        Assert.Equal(targets, results);
    }

    // A lookup outside the provider chain (a context menu's items) is polled until it matches, without consulting any provider.
    [Fact]
    public async Task PollOutsideChainAsync_MatchOnLaterPoll_ReturnsIt()
    {
        var resolver = new ElementResolver([], new ElementProviderOptions { ImplicitWaitMs = 2_000, PollIntervalMs = 10 });
        var expected = Handle("menu-item");
        var calls = 0;

        var result = await resolver.PollOutsideChainAsync(TestLocator, "uia3 context menu", _ => Task.FromResult(++calls < 3 ? null : expected), CancellationToken.None);

        Assert.Same(expected, result);
        Assert.Equal(3, calls);
    }

    // On timeout it raises the standard ElementNotFoundError, naming the lookup's source and carrying no closest-match hint (it never searched the session tree).
    [Fact]
    public async Task PollOutsideChainAsync_NeverMatches_ThrowsElementNotFoundNamingSource()
    {
        var resolver = new ElementResolver([], new ElementProviderOptions { ImplicitWaitMs = 50, PollIntervalMs = 10 });

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() =>
            resolver.PollOutsideChainAsync(TestLocator, "win32 context menu", _ => Task.FromResult<ElementHandle?>(null), CancellationToken.None));

        Assert.Equal(["win32 context menu"], ex.AttemptedProviders);
        Assert.Null(ex.ClosestMatch);
    }

    // A closing context menu is polled until it reports gone.
    [Fact]
    public async Task PollUntilGoneOutsideChainAsync_GoneOnLaterPoll_Returns()
    {
        var resolver = new ElementResolver([], new ElementProviderOptions { ImplicitWaitMs = 2_000, PollIntervalMs = 10 });
        var calls = 0;

        await resolver.PollUntilGoneOutsideChainAsync(Locator.ByControlType("Menu"), _ => Task.FromResult(++calls < 3), CancellationToken.None);

        Assert.Equal(3, calls);
    }

    // One that never closes raises the standard ElementStillPresentError from the resolver.
    [Fact]
    public async Task PollUntilGoneOutsideChainAsync_NeverGone_ThrowsElementStillPresent()
    {
        var resolver = new ElementResolver([], new ElementProviderOptions { ImplicitWaitMs = 50, PollIntervalMs = 10 });

        await Assert.ThrowsAsync<ElementStillPresentError>(() =>
            resolver.PollUntilGoneOutsideChainAsync(Locator.ByControlType("Menu"), _ => Task.FromResult(true), CancellationToken.None));
    }

    // ---- A search that times out isn't an answer ----

    // Builds a resolver over mocks named in chain order, with a short wait.
    private static ElementResolver ShortWaitResolver(params Mock<IElementProvider>[] providers) =>
        new(providers.Select(p => p.Object), new ElementProviderOptions { ProviderChain = providers.Select(p => p.Object.ProviderName).ToList(), ImplicitWaitMs = 50, PollIntervalMs = 10 });

    // A provider whose every single and multiple search for TestLocator times out.
    private static Mock<IElementProvider> TimingOutProvider(string name)
    {
        var mock = MockProvider(name, null);
        mock.Setup(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        mock.Setup(p => p.FindElementsAsync(TestLocator, Session, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        return mock;
    }

    // A provider whose multiple search for TestLocator finishes with matches.
    private static Mock<IElementProvider> FindAllProvider(string name, params ElementHandle[] matches)
    {
        var mock = MockProvider(name, null);
        mock.Setup(p => p.FindElementsAsync(TestLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(matches);
        return mock;
    }

    // The wait goes on after a timed-out search rather than failing on it.
    [Fact]
    public async Task FindAsync_SearchTimesOutThenFinds_ReturnsTheElement()
    {
        var handle = Handle("1");
        var provider = MockProvider("uia3", null);
        provider.SetupSequence(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException())
            .ReturnsAsync(handle);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5_000, PollIntervalMs = 10 });

        Assert.Same(handle, await resolver.FindAsync(TestLocator, Session));
    }

    // One provider timing out doesn't cost the next its turn.
    [Fact]
    public async Task FindAsync_FirstProviderTimesOut_TriesTheNext()
    {
        var handle = Handle("2");

        Assert.Same(handle, await ShortWaitResolver(TimingOutProvider("uia3"), MockProvider("uia2", handle)).FindAsync(TestLocator, Session));
    }

    // Never finishing still fails as not found, says the search timed out, and skips the closest-match snapshot.
    [Fact]
    public async Task FindAsync_SearchAlwaysTimesOut_ThrowsElementNotFoundErrorSayingSo()
    {
        var provider = TimingOutProvider("uia3");

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() => ShortWaitResolver(provider).FindAsync(TestLocator, Session));

        Assert.Contains("timed out before finishing", ex.Message);
        provider.Verify(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>()), Times.Never);
    }

    // Only the last pass counts: an early timeout followed by finished searches is an ordinary miss.
    [Fact]
    public async Task FindAsync_OnlyAnEarlierSearchTimedOut_DoesNotMentionIt()
    {
        var provider = MockProvider("uia3", null);
        var calls = 0;
        provider.Setup(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .Returns(() => ++calls == 1 ? Task.FromException<ElementHandle?>(new TimeoutException()) : Task.FromResult<ElementHandle?>(null));

        var ex = await Assert.ThrowsAsync<ElementNotFoundError>(() => ShortWaitResolver(provider).FindAsync(TestLocator, Session));

        Assert.True(calls > 1);
        Assert.DoesNotContain("timed out", ex.Message);
    }

    // A lookup outside the provider chain follows the same rule.
    [Fact]
    public async Task PollOutsideChainAsync_TimesOutThenFinds_ReturnsTheElement()
    {
        var handle = Handle("1");
        var calls = 0;
        var resolver = new ElementResolver([], new ElementProviderOptions { ImplicitWaitMs = 5_000, PollIntervalMs = 10 });

        var found = await resolver.PollOutsideChainAsync(TestLocator, "popup", _ => ++calls == 1 ? throw new TimeoutException() : Task.FromResult<ElementHandle?>(handle), default);

        Assert.Same(handle, found);
    }

    // A timed-out search is no proof the element is gone, even when another provider finished empty.
    [Fact]
    public async Task WaitUntilGoneAsync_OneProviderAlwaysTimesOut_DoesNotPass()
    {
        var ex = await Assert.ThrowsAsync<ElementStillPresentError>(() => ShortWaitResolver(TimingOutProvider("uia3"), MockProvider("uia2", null)).WaitUntilGoneAsync(TestLocator, Session));

        Assert.Contains("may already be gone", ex.Message);
        Assert.True(ex.SearchTimedOut);
    }

    // Once a search does finish without finding it, the wait passes.
    [Fact]
    public async Task WaitUntilGoneAsync_SearchTimesOutThenFinishesEmpty_Passes()
    {
        var provider = MockProvider("uia3", null);
        provider.SetupSequence(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException())
            .ReturnsAsync((ElementHandle?)null);
        var resolver = new ElementResolver([provider.Object], new ElementProviderOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5_000, PollIntervalMs = 10 });

        await resolver.WaitUntilGoneAsync(TestLocator, Session);

        provider.Verify(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    // WaitForAsync fails with its own error, saying the search timed out.
    [Fact]
    public async Task WaitForAsync_SearchAlwaysTimesOut_ThrowsElementConditionTimeoutErrorSayingSo()
    {
        var ex = await Assert.ThrowsAsync<ElementConditionTimeoutError>(() => ShortWaitResolver(TimingOutProvider("uia3")).WaitForAsync(TestLocator, _ => true, Session));

        Assert.Contains("timed out before finishing", ex.Message);
    }

    // An element the app timed out on while being read has blanks that look like "not visible" and "disabled", so a wait for either must not pass on it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WaitForAsync_ElementReadTimedOut_DoesNotPassOnItsBlanks(bool waitForHidden)
    {
        var halfRead = new ElementHandle("1", "uia2", new object()) { IsEnabled = false, IsOffscreen = false, ReadTimedOut = true };
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia2");
        provider.Setup(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(halfRead);
        var condition = WaitConditions.Not(waitForHidden ? WaitConditions.IsVisible() : WaitConditions.IsEnabled());

        var ex = await Assert.ThrowsAsync<ElementConditionTimeoutError>(() => ShortWaitResolver(provider).WaitForAsync(TestLocator, condition, Session));

        Assert.Contains("timed out before finishing", ex.Message);
    }

    // Once the app answers in full, the same wait judges the real values.
    [Fact]
    public async Task WaitForAsync_ElementReadTimesOutThenFinishes_UsesTheRealValues()
    {
        var halfRead = new ElementHandle("1", "uia2", new object()) { ReadTimedOut = true };
        var visible = new ElementHandle("1", "uia2", new object()) { IsOffscreen = false, BoundingRect = new Rect(1, 2, 3, 4) };
        var provider = new Mock<IElementProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("uia2");
        provider.SetupSequence(p => p.FindElementAsync(TestLocator, Session, It.IsAny<CancellationToken>())).ReturnsAsync(halfRead).ReturnsAsync(visible);

        Assert.Same(visible, await ShortWaitResolver(provider).WaitForAsync(TestLocator, WaitConditions.IsVisible(), Session));
    }

    // Any matches are a valid answer, whichever provider found them.
    [Fact]
    public async Task FindAllAsync_FirstProviderTimesOutSecondFinds_ReturnsTheMatches() =>
        Assert.Single(await ShortWaitResolver(TimingOutProvider("uia3"), FindAllProvider("uia2", Handle("2"))).FindAllAsync(TestLocator, Session));

    // Nothing found plus an unfinished search isn't "none".
    [Fact]
    public async Task FindAllAsync_NothingFoundAndOneTimedOut_ThrowsTimeoutException() =>
        await Assert.ThrowsAsync<TimeoutException>(() => ShortWaitResolver(TimingOutProvider("uia3"), FindAllProvider("uia2")).FindAllAsync(TestLocator, Session));

    // Every search finishing empty is a real "none".
    [Fact]
    public async Task FindAllAsync_AllFinishEmpty_ReturnsEmpty() =>
        Assert.Empty(await ShortWaitResolver(FindAllProvider("uia3"), FindAllProvider("uia2")).FindAllAsync(TestLocator, Session));

    // A snapshot that times out falls through to the next provider's.
    [Fact]
    public async Task TrySnapshotAsync_FirstProviderTimesOut_UsesTheNext()
    {
        var slow = MockProvider("uia3", null);
        slow.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        var working = MockProvider("uia2", null);
        ElementSnapshot[] tree = [new("1", "root", null, null, "Window", default, [])];
        working.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>())).ReturnsAsync(tree);

        Assert.Same(tree, await ShortWaitResolver(slow, working).TrySnapshotAsync(Session));
    }

    // ---- Calls that don't support a relative locator ----

    // Each call that hands its locator straight to the providers, by name.
    private static Task CallWithLocator(ElementResolver resolver, string method, Locator locator) => method switch
    {
        "WaitUntilGone" => resolver.WaitUntilGoneAsync(locator, Session),
        "WaitFor" => resolver.WaitForAsync(locator, _ => true, Session),
        "FindAll" => resolver.FindAllAsync(locator, Session),
        _ => resolver.FindAllScopedAsync(locator, Session, TestLocator),
    };

    // No provider understands a relative locator, so these used to read it as "no match": WaitUntilGoneAsync passed at once with the element still there.
    [Theory]
    [InlineData("WaitUntilGone")]
    [InlineData("WaitFor")]
    [InlineData("FindAll")]
    [InlineData("FindAllScoped")]
    public async Task RelativeLocator_InACallThatCantResolveIt_ThrowsNotSupportedException(string method)
    {
        var resolver = ShortWaitResolver(FindAllProvider("uia3"));

        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => CallWithLocator(resolver, method, Locator.Near(TestLocator, SpatialDirection.RightOf)));

        Assert.Contains("relative locators", ex.Message);
    }

    // Only the locator being searched for is refused; a relative scope is still resolved and searched within.
    [Fact]
    public async Task FindAllScopedAsync_RelativeScope_IsStillSupported()
    {
        var anchorLocator = Locator.ByName("Anchor");
        var panel = Handle("panel");
        var provider = MockProvider("uia3", new ElementHandle("anchor", "uia3", new object()) { BoundingRect = new Rect(0, 0, 10, 10) }, anchorLocator);
        provider.Setup(p => p.SnapshotTreeAsync(Session, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ElementSnapshot("panel", "Panel", null, null, "Pane", new Rect(20, 0, 10, 10), [])]);
        provider.Setup(p => p.FindElementAsync(Locator.ByRuntimeId("panel"), Session, It.IsAny<CancellationToken>())).ReturnsAsync(panel);
        provider.Setup(p => p.FindScopedElementsAsync(TestLocator, Session, panel, It.IsAny<CancellationToken>())).ReturnsAsync([Handle("1")]);

        Assert.Single(await ShortWaitResolver(provider).FindAllScopedAsync(TestLocator, Session, Locator.Near(anchorLocator, SpatialDirection.RightOf)));
    }

    // Not being able to finish looking for the scope isn't the same as the scope having no matches.
    [Fact]
    public async Task FindAllScopedAsync_ScopeSearchTimesOut_ThrowsTimeoutException()
    {
        var scope = Locator.ByName("Panel");
        var provider = MockProvider("uia3", null);
        provider.Setup(p => p.FindElementAsync(scope, Session, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());

        await Assert.ThrowsAsync<TimeoutException>(() => ShortWaitResolver(provider).FindAllScopedAsync(TestLocator, Session, scope));
    }
}
