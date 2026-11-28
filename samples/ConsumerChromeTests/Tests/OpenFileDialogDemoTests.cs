// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Drives the native Open dialog an <input type="file"> raises, and reads the page's own reaction to the chosen file.
[Collection("Chrome")]
public sealed class OpenFileDialogDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    private static readonly Locator UploadInput = Locator.ByAutomationId("upload");

    // Clicking the file input opens the Open dialog; typing a path and pressing Enter hands that file to the page, whose result line names it.
    [Fact]
    public async Task ChooseFile_OpenDialog_PageReceivesTheFile()
    {
        var chosen = Path.Combine(Chrome.DownloadsDir, "upload-me.txt");
        await File.WriteAllTextAsync(chosen, "to be chosen");

        await Browser.ClickAsync(UploadInput);
        var dialog = await WaitForFileDialogAsync("Open");
        await ConfirmFileDialogAsync(dialog, chosen);

        await Expect(Locator.ByName("file:upload-me.txt")).ToBeVisibleAsync();
        await Expect().ToHaveNoDialogAsync(FileDialog("Open"));
    }

    // Escape dismisses the dialog without choosing: it closes, and the page's result line still says no file.
    [Fact]
    public async Task ChooseFile_OpenDialog_EscapeCancels_PageStillHasNoFile()
    {
        // The other test may have run first and left a file chosen, so start from a freshly loaded page.
        await Browser.PressKeyAsync(Key.F5);
        await Expect(Locator.ByName("file:none")).ToBeVisibleAsync();

        await Browser.ClickAsync(UploadInput);
        var dialog = await WaitForFileDialogAsync("Open");
        await dialog.PressKeyAsync(Key.Escape);

        await Expect().ToHaveNoDialogAsync(FileDialog("Open"));
        await Expect(Locator.ByName("file:none")).ToBeVisibleAsync();
    }
}
