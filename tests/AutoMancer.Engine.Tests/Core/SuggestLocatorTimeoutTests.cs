// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using AutoMancer.Engine.Core;

namespace AutoMancer.Engine.Tests.Core;

// App.SuggestLocatorAsync when checking one of its candidate locators times out.
public sealed class SuggestLocatorTimeoutTests
{
    // Holds one element with an automation ID and a name; searching by the automation ID times out.
    private sealed class SlowIdProvider : IElementProvider, IElementIdentity
    {
        private static readonly IReadOnlyList<ElementSnapshot> Tree =
            [new("w", "Window", null, null, "Window", default, [new("b", "Save", "saveButton", null, "Button", default, [])])];

        public string ProviderName => "uia3";

        // Times out for the automation ID, and finds the element by anything else.
        public Task<IReadOnlyList<ElementHandle>> FindElementsAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
            locator.Strategy == LocatorStrategy.AutomationId ? throw new TimeoutException() : Task.FromResult<IReadOnlyList<ElementHandle>>([new("b", "uia3", new object())]);

        // Places the element in the tree.
        public Task<(IReadOnlyList<ElementSnapshot> Tree, string TargetId)?> SnapshotLocatingAsync(ElementHandle target, AppSession session, CancellationToken ct = default) =>
            Task.FromResult<(IReadOnlyList<ElementSnapshot> Tree, string TargetId)?>((Tree, target.Id));

        // Compares by Id.
        public bool IsSameElement(ElementHandle a, ElementHandle b) => a.Id == b.Id;

        // Not used by a suggestion.
        public Task<ElementHandle?> FindElementAsync(Locator locator, AppSession session, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by a suggestion.
        public Task<ElementHandle?> FindScopedElementAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by a suggestion.
        public Task<IReadOnlyList<ElementHandle>> FindScopedElementsAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by a suggestion.
        public Task<ElementHandle?> FindParentAsync(ElementHandle element, AppSession session, CancellationToken ct = default) => throw new NotSupportedException();

        // Not used by a suggestion.
        public Task<IReadOnlyList<ElementSnapshot>> SnapshotTreeAsync(AppSession session, CancellationToken ct = default) => throw new NotSupportedException();
    }

    // The best candidate couldn't be checked, so the next one that can is suggested instead of failing.
    [Fact]
    public async Task SuggestLocatorAsync_BestCandidateTimesOut_SuggestsTheNext()
    {
        var app = App.CreateForTesting(AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1), [new SlowIdProvider()], new AppOptions { ProviderChain = ["uia3"], Logger = null });

        var suggestion = await app.SuggestLocatorAsync(new ElementHandle("b", "uia3", new object()));

        Assert.Equal(Locator.ByName("Save"), suggestion!.Locator);
    }
}
