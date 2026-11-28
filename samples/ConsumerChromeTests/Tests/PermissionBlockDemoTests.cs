// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Clicks Block on the same bubble; its own class (so its own Chrome profile) because Chrome remembers a site's decision and would never prompt again.
[Collection("Chrome")]
public sealed class PermissionBlockDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    // The same request, answered the other way: the page sees "denied".
    [Fact]
    public async Task ClickBlock_OnNotificationBubble_PageSeesDenied()
    {
        await Browser.ClickAsync(Locator.ByName("Enable notifications"));

        await ClickBubbleButtonAsync("Block");

        await Expect(Locator.ByName("permission:denied")).ToBeVisibleAsync();
    }
}
