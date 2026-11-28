// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;
using AutoMancer.Testing;
using static AutoMancer.Testing.Assertions;

namespace AutoMancer.Engine.Tests.Integration;

// Live checks of IncludeChildProcesses: winver.exe, started as a child of the test host, stands in for an app whose dialog belongs to a helper process (the host is the "app"; its child owns the window).
[Collection("Notepad")]
[Trait("Category", "Integration")]
public sealed class HelperProcessWindowTests : IAsyncLifetime
{
    private static readonly WindowMatchOptions AboutWindow = new() { TitleContains = "About Windows" };
    private static readonly WindowMatchOptions AboutWindowInTree = AboutWindow with { IncludeChildProcesses = true };

    private readonly App _host = App.CreateForTesting(
        AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1), [],
        new AppOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 5_000, PollIntervalMs = 100, Logger = null }, ownsProcess: false);

    private Process _winver = null!;

    // Starts winver as a child of this process and waits until its window is visible.
    public async Task InitializeAsync()
    {
        _winver = Process.Start("winver.exe")!;
        await Expect(_host).ToHaveDialogAsync(AboutWindowInTree);
    }

    // Closes winver if a test hasn't already, and waits for it to exit so its window is gone before the next test starts another.
    public async Task DisposeAsync()
    {
        _winver.Kill();
        await _winver.WaitForExitAsync();
        _winver.Dispose();
    }

    // Without the flag the host owns no window, so the child's is invisible to the wait; with it, the wait returns a view rooted at that window.
    [Fact]
    public async Task WaitForWindowAsync_ChildProcessWindow_FoundOnlyWithIncludeChildProcesses()
    {
        var fast = _host.WithOptions(new AppOptions { ProviderChain = ["uia3"], ImplicitWaitMs = 500, PollIntervalMs = 100 });
        await Assert.ThrowsAsync<ElementNotFoundError>(() => fast.WaitForWindowAsync(AboutWindow));

        var view = await _host.WaitForWindowAsync(AboutWindowInTree);

        await Expect(view).ToHaveTitleAsync("About Windows");
    }

    // The assertions agree with the wait: the dialog and the window count appear only with the flag, and "no dialog" flips once the child exits.
    [Fact]
    public async Task AppExpect_WindowAssertions_SeeChildProcessWindowOnlyWithIncludeChildProcesses()
    {
        await Expect(_host).ToHaveWindowCountAsync(0);
        await Expect(_host).ToHaveNoDialogAsync();
        await Assert.ThrowsAsync<ExpectFailedError>(() => Expect(_host).ToHaveDialogAsync(AboutWindow, timeoutMs: 300));

        await Expect(_host).ToHaveWindowCountAsync(1, AboutWindowInTree);
        await Expect(_host).ToHaveDialogAsync(AboutWindowInTree);
        var error = await Assert.ThrowsAsync<ExpectFailedError>(() => Expect(_host).ToHaveNoDialogAsync(AboutWindowInTree, timeoutMs: 300));
        Assert.Contains("About Windows", error.Message);

        _winver.Kill();
        await _winver.WaitForExitAsync();
        await Expect(_host).ToHaveNoDialogAsync(AboutWindowInTree);
        await Expect(_host).ToHaveWindowCountAsync(0, AboutWindowInTree);
    }
}
