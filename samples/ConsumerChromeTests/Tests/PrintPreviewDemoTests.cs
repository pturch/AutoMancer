// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;

namespace ConsumerChromeTests;

// Opens Chrome's print preview, which a headless CDP-based tool can only replace with its own PDF export.
[Collection("Chrome")]
public sealed class PrintPreviewDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    private static readonly Locator Destination = Locator.ByName("Destination");

    // Ctrl+P brings up the preview with its destination picker; Cancel closes it again.
    [Fact]
    public async Task CtrlP_PrintPreview_OpensAndCancels()
    {
        await Expect(Locator.ByName("Enable notifications")).ToBeVisibleAsync();
        await Browser.PressKeyAsync(Key.P, new KeyModifiers(Control: true));

        await Expect(Destination).ToBeVisibleAsync();
        await Browser.ClickAsync(Locator.ByName("Cancel"));

        await Browser.WaitUntilGoneAsync(Destination);
    }
}
