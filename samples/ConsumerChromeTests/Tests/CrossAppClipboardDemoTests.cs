// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Testing;

namespace ConsumerChromeTests;

// Moves text between a Chrome page and a different application through the real system clipboard, which stops at the tab for any tool that only drives the page.
[Collection("Chrome")]
public sealed class CrossAppClipboardDemoTests(ChromeFixture fixture) : ChromeTest(fixture), IClassFixture<ChromeFixture>
{
    private const string SourceText = "Copied from Chrome — ünïcode ✓";
    private const string NotepadText = "Typed in Notepad — ünïcode ✓";
    private static readonly Locator SourceBox = Locator.ByAutomationId("source");
    private static readonly Locator DestBox = Locator.ByAutomationId("dest");
    private static readonly Locator NotepadDocument = Locator.ByControlType("Document");

    // Ctrl+A, Ctrl+C in the page's textarea puts its text on the OS clipboard; a separately launched Notepad then receives it with Ctrl+V.
    [Fact]
    public async Task CopyFromChrome_PasteIntoNotepad_TextArrivesIntact()
    {
        await Browser.ClickAsync(SourceBox);
        await Browser.HotkeyAsync(new KeyModifiers(Control: true), [Key.A]);
        await Browser.HotkeyAsync(new KeyModifiers(Control: true), [Key.C]);
        await Expect(() => Browser.GetClipboardTextAsync()).ToSatisfyAsync(text => text == SourceText, "the clipboard to hold the textarea's text");

        var notepad = await App.LaunchAsync("notepad.exe");
        try
        {
            await notepad.ClickAsync(NotepadDocument);
            await notepad.ClearAsync(NotepadDocument);
            await notepad.HotkeyAsync(new KeyModifiers(Control: true), [Key.V]);

            await Assertions.Expect(notepad, NotepadDocument).ToHaveValueAsync(SourceText);
        }
        finally
        {
            await notepad.KillAsync();
            await notepad.DisposeAsync();
        }
    }

    // The other direction: text typed into Notepad and copied there lands in a Chrome textarea on Ctrl+V.
    [Fact]
    public async Task CopyFromNotepad_PasteIntoChrome_TextArrivesIntact()
    {
        var notepad = await App.LaunchAsync("notepad.exe");
        try
        {
            await notepad.ClickAsync(NotepadDocument);
            await notepad.ClearAsync(NotepadDocument);
            await notepad.TypeAsync(NotepadDocument, NotepadText);
            await notepad.HotkeyAsync(new KeyModifiers(Control: true), [Key.A]);
            await notepad.HotkeyAsync(new KeyModifiers(Control: true), [Key.C]);
            await Expect(() => notepad.GetClipboardTextAsync()).ToSatisfyAsync(text => text == NotepadText, "the clipboard to hold Notepad's text");

            // Notepad stays open until after the paste: its clipboard data is served by the owning process, so closing it first would empty the clipboard.
            // SetFocusAsync, not a click: with Notepad just in front, Chrome is still activating and a click can leave focus in the previously focused textarea.
            await Browser.SetFocusAsync(DestBox);
            await Browser.HotkeyAsync(new KeyModifiers(Control: true), [Key.A]);
            await Browser.HotkeyAsync(new KeyModifiers(Control: true), [Key.V]);

            await Expect(DestBox).ToHaveValueAsync(NotepadText);
        }
        finally
        {
            await notepad.KillAsync();
            await notepad.DisposeAsync();
        }
    }

    // Text the test itself puts on the clipboard (no second app) pastes into the page the same way.
    [Fact]
    public async Task SetClipboardText_PasteIntoChrome_TextArrivesIntact()
    {
        await Browser.SetClipboardTextAsync("Set by the test");

        await Browser.SetFocusAsync(DestBox);
        await Browser.HotkeyAsync(new KeyModifiers(Control: true), [Key.A]);
        await Browser.HotkeyAsync(new KeyModifiers(Control: true), [Key.V]);

        await Expect(DestBox).ToHaveValueAsync("Set by the test");
    }
}
