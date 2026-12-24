// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.CommandLine;
using System.Threading.Channels;
using System.Runtime.InteropServices;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;
using AutoMancer.Engine.Overlay;
using AutoMancer.Cli.Tui;

namespace AutoMancer.Cli.Commands;

// CLI command: follow the mouse (or hold at a point) and print whatever element is under it, until Ctrl+C.
internal static class InspectCommand
{
    // Test seam: forces the one-line-per-change output that redirected streams and screen readers get.
    internal static bool ForcePlainOutput { get; set; }

    // Test seam: builds the tracker, given the pinned point if any, so tests can run the loop against fakes.
    internal static Func<(int X, int Y)?, HoverTracker> TrackerFactory { get; set; }
        = pinned => pinned is { } point ? new HoverTracker(getCursor: () => point) : new HoverTracker();

    // Test seam: replaces the 300ms dwell wait so tests don't sleep.
    internal static Func<CancellationToken, Task>? DwellDelay { get; set; }

    // Win32 SystemParametersInfo, used here to ask whether a screen reader is running.
    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);

    // Whether a screen reader is running, which reads appended lines far better than a redrawn screen.
    private static bool ScreenReaderActive()
    {
        var active = false;
        return SystemParametersInfo(0x0046 /* SPI_GETSCREENREADER */, 0, ref active, 0) && active;
    }

    // Reads a duration like 2s, 500ms or 1m; a bare number is seconds.
    internal static TimeSpan ParseDuration(string text)
    {
        var (number, unit) = text.EndsWith("ms", StringComparison.OrdinalIgnoreCase) ? (text[..^2], 1.0)
            : text.EndsWith('s') || text.EndsWith('S') ? (text[..^1], 1000.0)
            : text.EndsWith('m') || text.EndsWith('M') ? (text[..^1], 60000.0)
            : (text, 1000.0);
        return double.TryParse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) && value > 0
            ? TimeSpan.FromMilliseconds(value * unit)
            : throw new ArgumentException($"--duration takes a positive time like 2s, 500ms or 1m, not '{text}'.");
    }

    // Builds the 'inspect' sub-command with its options and handler.
    internal static Command Build()
    {
        var pointOpts  = new PointOptions();
        var detailsOpt = new Option<bool>("--details") { Description = "Also read the element's current value and control-pattern state." };

        var suggestOpt = new Option<bool>("--suggest") { Description = "After the pointer rests on an element, also print the most stable locator for it; reads the whole tree." };
        var overlayOpt = new Option<bool>("--overlay") { Description = "Draw a frame around the element on screen; it follows the mouse, or holds at --at." };
        var durationOpt = new Option<string?>("--duration") { Description = "With --overlay and --at: close the frame and exit after this long (2s, 500ms, 1m) instead of waiting for Ctrl+C." };
        var tuiOpt     = new Option<bool>("--tui") { Description = "Full-screen view of the window's element tree with properties; arrows browse, 1-5 toggle follow/frame/record/details/suggest, / searches, q quits. Needs an interactive terminal." };
        var noColorOpt = new Option<bool>("--no-color") { Description = "With --tui: draw with no colours, using inverse and bold text and plain words instead. The NO_COLOR environment variable does the same." };
        var recordOpt  = new Option<string?>("--record") { Description = "Append a line to this file for each element the pointer rests on (about 300ms), not for ones it sweeps past." };

        var command = new Command("inspect", "Follow the mouse and print the element under it; Ctrl+C to stop. For people: use find --at or tree --at for one JSON result.");
        pointOpts.AddTo(command);
        command.Add(detailsOpt);
        command.Add(suggestOpt);
        command.Add(overlayOpt);
        command.Add(durationOpt);
        command.Add(recordOpt);
        command.Add(tuiOpt);
        command.Add(noColorOpt);
        command.SetAction((pr, token) => CliSession.RunStreamingAsync(pr, token, async ct =>
        {
            if (pr.GetValue(CliSession.JsonOption))
                throw new ArgumentException("inspect streams for people; use 'find --at' or 'tree --at' for one JSON result.");
            if (pr.GetValue(CliSession.PidOption) is not null)
                throw new ArgumentException("inspect follows the pointer and has no target; drop --pid.");
            // 'mouse' is what bare inspect does anyway, so it follows the pointer rather than pinning to where it is now.
            var follow = pr.GetValue(pointOpts.At)?.Equals("mouse", StringComparison.OrdinalIgnoreCase) == true;
            if (follow)
                Console.Error.WriteLine("Note: --at mouse is the default; inspect follows the mouse without it.");
            var pinned  = follow ? null : pointOpts.Parse(pr);
            var details = pr.GetValue(detailsOpt);
            var suggest = pr.GetValue(suggestOpt);
            var overlay = pr.GetValue(overlayOpt);
            var tui = pr.GetValue(tuiOpt);
            var noColor = pr.GetValue(noColorOpt);
            if (noColor && !tui)
                throw new ArgumentException("--no-color only applies to --tui; plain output has no colours.");
            if (tui && pr.GetValue(durationOpt) is not null)
                throw new ArgumentException("--tui is an open-ended session; drop --duration.");
            if (tui && (Console.IsOutputRedirected || Console.IsInputRedirected))
                throw new ArgumentException("--tui needs an interactive terminal; drop --tui for plain output.");
            var duration = pr.GetValue(durationOpt) is { } durationText ? ParseDuration(durationText) : (TimeSpan?)null;
            if (duration is not null && (!overlay || pinned is null))
                throw new ArgumentException("--duration is only valid alongside --overlay and --at.");

            var record = pr.GetValue(recordOpt);
            if (record is not null)
            {
                // Fail before the loop starts if the file can't be appended to (a folder, a missing drive).
                try { File.AppendAllText(record, ""); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    throw new ArgumentException($"--record can't write to '{record}': {ex.Message}");
                }
            }

            if (tui)
            {
                if (ScreenReaderActive())
                    Console.Error.WriteLine("Note: a screen reader is running; plain 'inspect' output (without --tui) usually reads better.");
                await TuiRunner.RunAsync(TrackerFactory(pinned), pinned is not null, details, suggest, overlay, record, noColor, ct);
                return;
            }

            var plain = ForcePlainOutput || Console.IsOutputRedirected || ScreenReaderActive();
            IntPtr window = IntPtr.Zero;
            App? app = null;
            IntPtr appWindow = IntPtr.Zero;

            var recorder = record is null && !suggest ? null : new DwellRecorder(SettledAsync, ct, DwellDelay);

            // Cancelled by the display worker if it faults, so the tracker doesn't run on with nothing printing.
            using var stopSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var stop = stopSource.Token;
            var tracker = TrackerFactory(pinned);
            tracker.WindowChanged += w => window = w;
            // The display runs on its own worker so a slow read (attaching to a big window) never holds up the tracker, or the frame that follows it. A redraw only wants the latest element; plain output keeps every line.
            var pending = plain
                ? Channel.CreateUnbounded<(ElementHandle? Element, IntPtr Window)>()
                : Channel.CreateBounded<(ElementHandle? Element, IntPtr Window)>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
            tracker.ElementChanged += el =>
            {
                pending.Writer.TryWrite((el, window));
            };
            recorder?.Start(tracker);
            var display = Task.Run(async () =>
            {
                try
                {
                    await foreach (var (el, shownWindow) in pending.Reader.ReadAllAsync())
                        await ShowAsync(el, shownWindow);
                }
                catch (OperationCanceledException) { }
                catch (Exception)
                {
                    stopSource.Cancel();
                    throw;
                }
            });
            try
            {
                if (overlay)
                    await RunWithOverlayAsync();
                else
                    await tracker.RunAsync(stop);
            }
            finally
            {
                pending.Writer.Complete();
                await display;
                if (app is not null) await app.DisposeAsync();
            }

            // Hands the thread to the highlight frame, which blocks until Ctrl+C or --duration; the console output keeps running off the same tracker.
            async Task RunWithOverlayAsync()
            {
                using var limit = duration is { } span ? new CancellationTokenSource(span) : null;
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, limit?.Token ?? default);
                if (pinned is not { } at)
                {
                    HighlightOverlay.Run(tracker, linked.Token);
                    return;
                }
                // A pinned point is resolved once and its frame held; with nothing there no frame is drawn and the tracker just runs.
                var element = await Screen.ElementFromPointAsync(at.X, at.Y, ct);
                var following = tracker.RunAsync(linked.Token);
                if (element is not null)
                    HighlightOverlay.RunStatic(element.BoundingRect, linked.Token);
                await following;
            }

            // Runs once the pointer has rested on an element: prints its suggested locator and appends the record line, each only if asked for.
            async Task SettledAsync(ElementHandle el, CancellationToken lifetime)
            {
                // Nothing awaits a dwell, so a failure is reported here or it vanishes with the unobserved task.
                try
                {
                    var entry = DetailFormatter.Line(ElementDetail.From(el));
                    if (suggest)
                    {
                        var (suggestion, note) = await ElementReads.SuggestAsync(window, el, lifetime);
                        Console.WriteLine(note switch { null => DetailFormatter.Suggested(suggestion), ElementReads.WindowClosed => note, _ => $"Suggested:    {note}" });
                        if (suggestion is not null)
                            entry += "  " + DetailFormatter.Pair(suggestion);
                    }
                    if (record is not null)
                        await File.AppendAllTextAsync(record, entry + Environment.NewLine, lifetime);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Console.Error.WriteLine($"inspect: could not record or suggest for this element: {ex.Message}");
                }
            }

            // Prints what is under the pointer, redrawing the screen unless output is plain.
            async Task ShowAsync(ElementHandle? el, IntPtr elementWindow)
            {
                var lines = new List<string>();
                if (el is null)
                    lines.Add("(nothing under the cursor)");
                else
                {
                    var detail = ElementDetail.From(el);
                    lines.Add(plain ? DetailFormatter.Line(detail) : DetailFormatter.Block(detail));
                    if (details)
                    {
                        // Re-attach only when the pointer is in a different window than the last read.
                        var (description, note) = await ElementReads.ReadOrNoteAsync(async () =>
                        {
                            if (app is null || appWindow != elementWindow)
                            {
                                if (app is not null) await app.DisposeAsync();
                                app = await CliSession.AttachAsync(elementWindow, ct, implicitWaitMs: 0);
                                appWindow = elementWindow;
                            }
                            var runtime = Locator.ByRuntimeId(el.Id);
                            return (Value: await app.GetValueAsync(runtime, ct), Patterns: await app.GetPatternDetailsAsync(runtime, ct), Properties: await app.GetPropertiesAsync(runtime, ct));
                        });
                        if (note == ElementReads.WindowClosed)
                            app = null;
                        lines.Add(note switch
                        {
                            null => DetailFormatter.Details(description.Value, description.Patterns, maxValue: 200, properties: description.Properties),
                            ElementReads.WindowClosed => note,
                            _ => $"Value:        {note}{Environment.NewLine}Pattern:      {note}",
                        });
                    }
                }

                if (!plain)
                {
                    // ISE-style hosts have no real console handle and throw here; fall back to plain lines from then on.
                    try { Console.Clear(); }
                    catch (IOException) { plain = true; }
                }
                Console.WriteLine(string.Join(Environment.NewLine, lines));
            }
        }));
        return command;
    }
}
