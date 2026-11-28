// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Clicks Allow on the real permission bubble Chrome draws over the page, which a CDP-based tool normally sidesteps by pre-granting the permission.
[Collection("Chrome")]
public sealed class PermissionPromptDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    // The page asks for notifications; the bubble's Allow button is a UIA Button, and the page's own result text shows what the user decided.
    [Fact]
    public async Task ClickAllow_OnNotificationBubble_PageSeesGranted()
    {
        await Browser.ClickAsync(Locator.ByName("Enable notifications"));

        await ClickBubbleButtonAsync("Allow");

        await Expect(Locator.ByName("permission:granted")).ToBeVisibleAsync();
    }
}
