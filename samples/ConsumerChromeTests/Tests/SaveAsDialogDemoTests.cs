// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Drives Chrome's real native Save As dialog, the one a CDP-based tool skips by intercepting the download instead.
[Collection("Chrome")]
public sealed class SaveAsDialogDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    // Ctrl+S opens the dialog; typing a full path into its file-name field and pressing Enter writes the page to disk, and the dialog is gone afterwards.
    [Fact]
    public async Task CtrlS_SaveAsDialog_WritesPageToChosenPath()
    {
        var savedPath = Path.Combine(Chrome.DownloadsDir, "saved-page.html");

        await Expect(Locator.ByName("Enable notifications")).ToBeVisibleAsync();
        await Browser.PressKeyAsync(Key.S, new KeyModifiers(Control: true));

        await Expect().ToHaveDialogAsync(FileDialog("Save As"));
        var dialog = await WaitForFileDialogAsync("Save As");
        await ConfirmFileDialogAsync(dialog, savedPath);

        await Expect(() => Task.FromResult(File.Exists(savedPath))).ToSatisfyAsync(exists => exists, $"'{savedPath}' to be written");
        await Expect().ToHaveNoDialogAsync(FileDialog("Save As"));
        Assert.Contains("AutoMancer Chrome Fixture", await File.ReadAllTextAsync(savedPath));
    }

    // Escape cancels the dialog: it closes and nothing is written.
    [Fact]
    public async Task CtrlS_SaveAsDialog_EscapeCancels_WritesNothing()
    {
        var wouldBePath = Path.Combine(Chrome.DownloadsDir, "cancelled-page.html");

        await Expect(Locator.ByName("Enable notifications")).ToBeVisibleAsync();
        await Browser.PressKeyAsync(Key.S, new KeyModifiers(Control: true));
        var dialog = await WaitForFileDialogAsync("Save As");
        await dialog.HotkeyAsync(new KeyModifiers(Control: true), [Key.A]);
        await dialog.TypeDirectAsync(wouldBePath);
        await dialog.PressKeyAsync(Key.Escape);

        await Expect().ToHaveNoDialogAsync(FileDialog("Save As"));
        Assert.False(File.Exists(wouldBePath));
    }
}
