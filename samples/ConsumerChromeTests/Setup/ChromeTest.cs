// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;
using AutoMancer.Testing.XUnit;

namespace ConsumerChromeTests;

// Base for this sample's test classes: the shared Chrome fixture plus the two Chrome behaviors several tests need, a permission bubble and a native file dialog.
public abstract class ChromeTest(ChromeFixture fixture) : AutoMancerTest(fixture)
{
    // The Chrome window under test: the App that ChromeFixture launched (the same object AutoMancerTest exposes as App, which Expect uses).
    protected App Browser { get; } = fixture.App;

    // The fixture, for the site's address and the profile and downloads folders.
    protected ChromeFixture Chrome { get; } = fixture;

    // Matches a native file dialog by title; ClassName pins it to a real #32770 dialog, and IncludeChildProcesses is what reaches it, since Chrome hosts file dialogs in a helper process.
    protected static WindowMatchOptions FileDialog(string title) => new() { TitleContains = title, ClassName = "#32770", IncludeChildProcesses = true };

    // Waits for a native Save As or Open dialog and returns a view rooted at it; keys sent through the view target the dialog, where the main App would pull the foreground back to Chrome.
    protected Task<App> WaitForFileDialogAsync(string title) => Browser.WaitForWindowAsync(FileDialog(title));

    // Types path into the dialog's file-name field (selected on open) and confirms with Enter; real keystrokes, because a UIA value-set shows in the field but doesn't commit.
    protected static async Task ConfirmFileDialogAsync(App dialog, string path)
    {
        await dialog.HotkeyAsync(new KeyModifiers(Control: true), [Key.A]);
        await dialog.TypeDirectAsync(path);
        await dialog.PressKeyAsync(Key.Enter);
    }

    // Clicks a button on Chrome's permission bubble, repeating until the bubble is gone: Chrome ignores clicks on a prompt for a moment after it opens (clickjacking protection), and retrying faster than that window keeps tripping it, so attempts are a second apart.
    protected async Task ClickBubbleButtonAsync(string buttonName)
    {
        var quick = Browser.WithOptions(new AppOptions { ImplicitWaitMs = 500, PollIntervalMs = 100 });
        await Expect(() => ClickIfPresentAsync(quick, buttonName)).ToSatisfyAsync(stillPresent => !stillPresent, "the permission bubble to close", pollIntervalMs: 1_000);
    }

    // Clicks the named button; returns false once it no longer exists.
    private static async Task<bool> ClickIfPresentAsync(App app, string buttonName)
    {
        try
        {
            await app.ClickAsync(Locator.ByName(buttonName));
            return true;
        }
        catch (ElementNotFoundError)
        {
            return false;
        }
    }
}
