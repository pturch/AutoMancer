// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;

namespace AutoMancer.Engine.Tests.Core;

public sealed class AppSessionTests
{
    [Fact]
    public async Task AttachByPidAsync_InvalidPid_ThrowsAppLaunchError()
    {
        await Assert.ThrowsAsync<AppLaunchError>(() => AppSession.AttachByPidAsync(99_999_999));
    }

    [Fact]
    public async Task AttachByPidAsync_ProcessWithNoWindow_ThrowsAppLaunchError()
    {
        // The test host is a console process — MainWindowHandle is IntPtr.Zero.
        var pid = Process.GetCurrentProcess().Id;
        await Assert.ThrowsAsync<AppLaunchError>(() => AppSession.AttachByPidAsync(pid));
    }

    // A handle that names no window can't be attached to, and says so as an AppLaunchError.
    [Fact]
    public async Task AttachByWindowAsync_InvalidHandle_ThrowsAppLaunchError()
    {
        await Assert.ThrowsAsync<AppLaunchError>(() => AppSession.AttachByWindowAsync((IntPtr)0x7FFF_FFF0));
    }

    [Fact]
    public async Task AttachByTitleAsync_NoMatchingTitle_ThrowsAppLaunchError()
    {
        var uniqueTitle = $"__AutoMancer_NoWindow_{Guid.NewGuid()}";
        await Assert.ThrowsAsync<AppLaunchError>(() => AppSession.AttachByTitleAsync(uniqueTitle));
    }

    [Fact]
    public async Task AttachByTitleAsync_WindowMatchOptionsOverload_MissingTitleContains_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => AppSession.AttachByTitleAsync(new WindowMatchOptions()));
    }

    [Fact]
    public async Task AttachByTitleAsync_NullWindowMatch_ThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => AppSession.AttachByTitleAsync((WindowMatchOptions)null!));
    }


    [Fact]
    public async Task LaunchAsync_NonExistentExecutable_ThrowsAppLaunchError()
    {
        await Assert.ThrowsAsync<AppLaunchError>(() =>
            AppSession.LaunchAsync("__automancer_does_not_exist__.exe"));
    }
}
