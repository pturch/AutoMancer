// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Diagnostics;
using AutoMancer.Engine.Errors;

namespace AutoMancer.Cli.Commands;

// The re-reads inspect, its TUI and its record log make of an element after it was first resolved, each reporting a closed window, or an element that is gone or can't be read, as a note instead of an exception.
internal static class ElementReads
{
    // What a read shows in place of its result when the window it attached to is gone.
    internal const string WindowClosed = "(window closed)";

    // Runs a read and returns its result with no note, or a default result with the note to show instead when the window closed, or the element is gone or can't be read.
    internal static async Task<(T? Result, string? Note)> ReadOrNoteAsync<T>(Func<Task<T>> read)
    {
        try { return (await read(), null); }
        catch (TargetNotFoundException) { return (default, WindowClosed); }
        // COMException and TimeoutException are how UIA3 and UIA2 report a read that failed or timed out; a slow app should cost only this read, not the whole session.
        catch (Exception ex) when (ex is ElementNotFoundError or StaleElementError or COMException or TimeoutException) { return (default, DetailFormatter.Unavailable); }
    }

    // Reads the element's suggested locator on its own view of its window, since the caller's view may re-attach while this runs; a null suggestion with no note means the element has no stable locator.
    internal static Task<(LocatorSuggestion? Result, string? Note)> SuggestAsync(IntPtr window, ElementHandle element, CancellationToken ct) => ReadOrNoteAsync(async () =>
    {
        await using var view = await CliSession.AttachAsync(window, ct, implicitWaitMs: 0);
        return await view.SuggestLocatorAsync(element, ct);
    });
}
