// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Drives the browser itself rather than the page: tabs, the address bar, the Back button and the app menu, none of which are in the DOM.
[Collection("Chrome")]
public sealed class BrowserChromeDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    private static readonly Locator Tabs = Locator.ByControlType("TabItem");
    private static readonly Locator AddressBar = Locator.ByName("Address and search bar");

    // Tab names carry a changing "- Memory usage - N MB" suffix, so tabs are matched on how their name starts.
    private static Locator TabTitled(string title) => Locator.ByXPath($"//TabItem[starts-with(@Name, '{title}')]");

    // Ctrl+T opens a second tab; typing a URL into the address bar and pressing Enter loads it there, and Ctrl+W closes the tab again.
    [Fact]
    public async Task NewTab_NavigateThroughAddressBar_ThenCloseTab()
    {
        await Expect(Tabs).ToHaveCountAsync(1);
        await Browser.PressKeyAsync(Key.T, new KeyModifiers(Control: true));
        try
        {
            await Expect(Tabs).ToHaveCountAsync(2);

            await Browser.TypeAsync(AddressBar, Chrome.Url + "second.html");
            await Browser.PressKeyAsync(Key.Enter);

            await Expect(TabTitled("Second Page")).ToBeVisibleAsync();
            await Expect(Locator.ByName("Second Page")).ToBeVisibleAsync();
        }
        finally
        {
            await Browser.PressKeyAsync(Key.W, new KeyModifiers(Control: true));
        }
        await Expect(Tabs).ToHaveCountAsync(1);
    }

    // Following a link makes Back usable (it's disabled on a fresh tab); clicking it returns to the first page.
    [Fact]
    public async Task BackButton_AfterFollowingLink_ReturnsToFirstPage()
    {
        await Browser.ClickAsync(Locator.ByAutomationId("next"));
        await Expect(TabTitled("Second Page")).ToBeVisibleAsync();

        await Expect(Locator.ByName("Back")).ToBeEnabledAsync();
        await Browser.ClickAsync(Locator.ByName("Back"));

        await Expect(TabTitled("AutoMancer Chrome Fixture")).ToBeVisibleAsync();
        await Expect(Locator.ByName("Enable notifications")).ToBeVisibleAsync();
    }

    // The app menu is Chrome's own popup: opened from its toolbar button, listing items by name, and "New tab" in it opens a tab.
    [Fact]
    public async Task AppMenu_NewTab_OpensSecondTab()
    {
        await Expect(Tabs).ToHaveCountAsync(1);

        // BrowserAppMenuButton is the button's Chromium class name, the same in every language and Chrome state; its name changes ("Chrome", "Update Chrome", "Action required", ...).
        var menu = await Browser.OpenPopupAsync(Locator.ByClassName("BrowserAppMenuButton"), PopupTrigger.LeftClick, expect: Locator.ByControlType("MenuItem"));
        try
        {
            await menu.ClickAsync(Locator.ByXPath("//MenuItem[starts-with(@Name, 'New tab')]"));

            await Expect(Tabs).ToHaveCountAsync(2);
        }
        finally
        {
            await Browser.PressKeyAsync(Key.W, new KeyModifiers(Control: true));
        }
        await Expect(Tabs).ToHaveCountAsync(1);
    }
}
