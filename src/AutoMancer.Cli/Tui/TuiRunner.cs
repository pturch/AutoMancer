// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Cli.Commands;
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;
using AutoMancer.Engine.Overlay;
using Spectre.Console;

namespace AutoMancer.Cli.Tui;

// Runs the inspect TUI: feeds the pointer and the keyboard into a TuiModel, draws it, and carries out what the keys ask for.
internal sealed class TuiRunner
{
    private const string DefaultLog = "inspect-session.log";
    private const int DwellMs = 300;

    private readonly TuiModel _model = new();
    private readonly object _gate = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly HoverTracker _tracker;
    private readonly DwellRecorder _recorder;
    private readonly CancellationToken _ct;
    private readonly ITuiTerminal _terminal;
    private volatile bool _dirty = true;
    private bool _pinFirst;
    private readonly ColorSystem _terminalColours;
    private volatile bool _repaint;

    // What the worker has been asked to do, latest wins; guarded by _gate.
    private IntPtr? _wantWindow;
    private ElementHandle? _wantElement;
    private bool _wantElementChanged;
    private string? _wantSearch;
    private IntPtr _cursorWindow;
    private ElementHandle? _cursorElement;
    private Rect? _cursorRect;

    // The tree window's attached view and handle; the worker owns _app, the rest read _window.
    private App? _app;
    private volatile IntPtr _window;
    private IOverlayHandle? _frame;
    private CancellationTokenSource? _extras;
    private long _lastLoadTick = long.MinValue;

    // Sets the starting toggles from the command's flags; a pinned point starts the session paused on its element.
    private TuiRunner(HoverTracker tracker, bool pinned, bool details, bool suggest, bool overlay, string? record, bool noColor, ITuiTerminal terminal, CancellationToken ct)
    {
        _terminal = terminal;
        // NO_COLOR shows up as a console with no colour support; either way the TUI starts in its mono styles, and key 6 can switch colours on.
        _terminalColours = terminal.Colours;
        _model.ColourOn = !noColor && _terminalColours != ColorSystem.NoColors;
        ApplyColour();
        _tracker = tracker;
        _ct = ct;
        _pinFirst = pinned;
        _model.DetailsOpen = details;
        _model.SuggestOn = suggest;
        _model.OverlayOn = overlay;
        _model.RecordingOn = record is not null;
        _model.RecordPath = record ?? DefaultLog;
        _recorder = new DwellRecorder(RecordAsync, ct);
    }

    // Runs the TUI until q, Esc or Ctrl+C, then puts the console back as it was.
    internal static Task RunAsync(HoverTracker tracker, bool pinned, bool details, bool suggest, bool overlay, string? record, bool noColor, CancellationToken ct, ITuiTerminal? terminal = null)
        => new TuiRunner(tracker, pinned, details, suggest, overlay, record, noColor, terminal ?? new ConsoleTerminal(), ct).LoopAsync();

    // Owns the screen and the key loop while the tracker and the worker run alongside.
    private async Task LoopAsync()
    {
        using var run = CancellationTokenSource.CreateLinkedTokenSource(_ct);
        var token = run.Token;
        var unicode = _terminal.Unicode;
        Task? worker = null, tracking = null;
        try
        {
            _terminal.Enter();

            _tracker.WindowChanged += OnWindow;
            _tracker.ElementChanged += OnElement;
            if (_model.RecordingOn)
                _recorder.Start(_tracker);
            worker = Task.Run(() => WorkAsync(token));
            tracking = _tracker.RunAsync(token);

            int lastWidth = -1, lastHeight = -1;
            while (!token.IsCancellationRequested)
            {
                if (tracking.IsFaulted || worker.IsFaulted)
                    await (tracking.IsFaulted ? tracking : worker);
                var quit = false;
                while (_terminal.KeyAvailable && !quit)
                    quit = Handle(_terminal.ReadKey());
                if (quit)
                    break;
                var width = _terminal.Width;
                var height = _terminal.Height;
                if (width != lastWidth || height != lastHeight || _repaint)
                {
                    _repaint = false;
                    _terminal.Clear();
                    (lastWidth, lastHeight) = (width, height);
                    _dirty = true;
                }
                if (_dirty)
                {
                    _dirty = false;
                    Draw(width, height, unicode);
                }
                await Task.Delay(30, token).ContinueWith(_ => { });
            }
        }
        finally
        {
            run.Cancel();
            _tracker.WindowChanged -= OnWindow;
            _tracker.ElementChanged -= OnElement;
            _recorder.Stop();
            // Under the lock: the worker may still be in ScheduleExtras, disposing _extras, and a throw here would skip putting the terminal back.
            lock (_gate)
                _extras?.Cancel();
            // A faulted task was already rethrown by the loop; swallowing it here lets the clean-up below still put the terminal back.
            try { if (tracking is not null) await tracking; } catch (Exception) { }
            try { if (worker is not null) await worker; } catch (Exception) { }
            _frame?.Dispose();
            if (_app is not null) await _app.DisposeAsync();
            _terminal.Exit();
        }
    }

    // Tells Spectre whether to emit colours to match the model's switch; turning them on under NO_COLOR uses plain 16 colours.
    private void ApplyColour()
        => _terminal.Colours = _model.ColourOn ? (_terminalColours == ColorSystem.NoColors ? ColorSystem.Standard : _terminalColours) : ColorSystem.NoColors;

    // Draws one frame from the model at the window's size, leaving the last row and column free so nothing scrolls or wraps.
    private void Draw(int width, int height, bool unicode)
    {
        var (viewWidth, viewHeight) = (Math.Max(width - 1, 20), Math.Max(height - 1, 8));
        Spectre.Console.Rendering.IRenderable view;
        (int X, int Y) caret;
        lock (_gate)
        {
            view = TuiView.Build(_model, viewWidth, viewHeight, unicode);
            caret = TuiView.Caret(_model, viewWidth, viewHeight);
        }
        _terminal.Draw(view, viewWidth, viewHeight, caret.X, caret.Y);
    }

    // Records the window the pointer entered, and asks for its tree while following.
    private void OnWindow(IntPtr window)
    {
        lock (_gate)
        {
            _cursorWindow = window;
            if (_model.Following)
                _wantWindow = window;
        }
        _signal.Release();
    }

    // Records the element under the pointer for the worker, which marks it and, while following, selects it.
    private void OnElement(ElementHandle? element)
    {
        lock (_gate)
        {
            _cursorElement = element;
            _wantElement = element;
            _wantElementChanged = true;
        }
        _signal.Release();
    }

    // Applies one key to the model and carries out its effect; true means quit.
    private bool Handle(ConsoleKeyInfo key)
    {
        TuiEffect effect;
        string? before, search = null;
        lock (_gate)
        {
            before = _model.SelectedId;
            effect = _model.HandleKey(key);
            if (effect == TuiEffect.Search)
                search = _model.PendingSearch;
        }
        switch (effect)
        {
            case TuiEffect.Quit:
                return true;
            case TuiEffect.FollowToggled:
                // Resuming re-reads the pointer's window and element so the tree catches up at once.
                lock (_gate)
                    if (_model.Following)
                    {
                        _wantWindow = _cursorWindow == IntPtr.Zero ? null : _cursorWindow;
                        _wantElement = _cursorElement;
                        _wantElementChanged = true;
                        _signal.Release();
                    }
                break;
            case TuiEffect.RecordingToggled:
                if (_model.RecordingOn) _recorder.Start(_tracker); else _recorder.Stop();
                break;
            case TuiEffect.ExtrasWanted:
                ScheduleExtras(0);
                break;
            case TuiEffect.ColourToggled:
                ApplyColour();
                _repaint = true;
                break;
            case TuiEffect.CopyLocator:
                _ = CopyLocatorAsync();
                break;
            case TuiEffect.Screenshot:
                _ = ScreenshotAsync();
                break;
            case TuiEffect.Search:
                lock (_gate)
                    _wantSearch = search;
                _signal.Release();
                break;
        }
        UpdateOverlay();
        string? after;
        lock (_gate)
            after = _model.SelectedId;
        if (after != before)
            ScheduleExtras(DwellMs);
        _dirty = true;
        return false;
    }

    // Puts the selected node's suggested --by/--value pair on the clipboard and says so, or says why not.
    private async Task CopyLocatorAsync()
    {
        string? pair;
        lock (_gate)
            pair = _model.SuggestedPair;
        string? note = null, problem = null;
        var app = _app;
        try
        {
            if (app is null || pair is null)
                problem = "Nothing to copy yet.";
            else
            {
                await app.SetClipboardTextAsync(pair, _ct);
                note = $"Copied: {pair}";
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { problem = $"Couldn't copy: {ex.Message}"; }
        lock (_gate)
            (_model.Info, _model.Message) = (note, problem);
        _dirty = true;
    }

    // Win32 GetForegroundWindow: the window the user is typing into, normally the terminal running the TUI.
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    // Win32 GetWindowRect: a window's bounds in physical screen pixels.
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out ScreenRect rect);

    // A window's bounds in physical screen pixels, as GetWindowRect fills it in.
    private struct ScreenRect { public int Left, Top, Right, Bottom; }

    // Saves the selected element as a PNG in the current folder; the highlight frame is hidden for the capture, and a terminal covering the element is refused because the capture reads real screen pixels.
    private async Task ScreenshotAsync()
    {
        string? note = null, problem = null;
        Commands.TreeNode? node;
        lock (_gate)
            node = _model.SelectedNode;
        var app = _app;
        try
        {
            if (node is null || app is null)
                problem = "Nothing selected to screenshot.";
            else if (node.BoundingRect is not { Width: > 0, Height: > 0 } box)
                problem = "That element has no on-screen rectangle to capture.";
            else if (GetWindowRect(GetForegroundWindow(), out var terminal) && terminal.Left < box.X + box.Width && terminal.Right > box.X && terminal.Top < box.Y + box.Height && terminal.Bottom > box.Y)
                problem = "The terminal covers the element: move it aside, then press s again.";
            else
            {
                var label = new string([.. (node.Name ?? node.AutomationId ?? node.ControlType ?? "element").Where(char.IsLetterOrDigit).Take(24)]);
                var file = $"inspect-{(label.Length > 0 ? label : "element")}-{DateTime.Now:HHmmss}.png";
                _frame?.Hide();
                // Gives the compositor a moment to drop the frame before the pixels are read.
                await Task.Delay(120, _ct);
                try { await app.TakeScreenshotAsync(Locator.ByRuntimeId(node.Id), Path.GetFullPath(file), _ct); }
                finally { UpdateOverlay(); }
                note = $"Saved {file} in the current folder";
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { problem = $"Couldn't take the screenshot: {ex.Message}"; }
        lock (_gate)
            (_model.Info, _model.Message) = (note, problem);
        _dirty = true;
    }

    // Does the slow work off the key loop, one request at a time: tree snapshots, selecting the pointer's element, searches.
    private async Task WorkAsync(CancellationToken ct)
    {
        while (true)
        {
            await _signal.WaitAsync(ct);
            IntPtr? window;
            ElementHandle? element;
            bool elementChanged;
            string? search;
            lock (_gate)
            {
                (window, element, elementChanged, search) = (_wantWindow, _wantElement, _wantElementChanged, _wantSearch);
                (_wantWindow, _wantElement, _wantElementChanged, _wantSearch) = (null, null, false, null);
            }
            try
            {
                if (window is { } w)
                    await LoadWindowAsync(w, ct);
                if (elementChanged)
                    await FollowAsync(element, ct);
                if (search is not null)
                    await SearchAsync(search, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                lock (_gate)
                    _model.Message = ex.Message;
            }
            _dirty = true;
        }
    }

    // Attaches to the window and swaps its tree into the model; a window that closed meanwhile is skipped.
    private async Task LoadWindowAsync(IntPtr window, CancellationToken ct)
    {
        SetBusy("reading tree");
        App? next = null;
        IReadOnlyList<ElementSnapshot>? roots;
        try
        {
            next = await CliSession.AttachAsync(window, ct, implicitWaitMs: 0);
            roots = await next.SnapshotAsync(ct);
        }
        catch (TargetNotFoundException) { return; }
        catch
        {
            if (next is not null)
                await next.DisposeAsync();
            throw;
        }
        finally { SetBusy(null); }
        _lastLoadTick = Environment.TickCount64;
        var old = _app;
        _app = next;
        _window = window;
        if (old is not null)
            await old.DisposeAsync();
        lock (_gate)
            _model.ReplaceSnapshot(roots is null ? [] : [.. roots.Select(r => TreeRenderer.Project(r, int.MaxValue))]);
    }

    // Shows or clears the busy note in the tree header.
    private void SetBusy(string? note)
    {
        lock (_gate)
            _model.Busy = note;
        _dirty = true;
    }

    // Marks the pointer's element and, while following, selects it, taking a fresh snapshot once if the tree hasn't seen it yet.
    private async Task FollowAsync(ElementHandle? element, CancellationToken ct)
    {
        bool following, selected = false;
        lock (_gate)
        {
            _model.CursorId = element?.Id;
            _cursorRect = element?.BoundingRect;
            following = _model.Following;
            if (following && element is not null)
                selected = _model.SelectById(element.Id);
        }
        // Only re-read the tree when the last read is old, so a pointer sweeping over elements the snapshot doesn't hold can't trigger a read per move.
        if (following && element is not null && !selected && Environment.TickCount64 - _lastLoadTick > 2000)
        {
            IntPtr window;
            lock (_gate)
                window = _cursorWindow;
            await LoadWindowAsync(window, ct);
            lock (_gate)
                _model.SelectById(element.Id);
        }
        if (_pinFirst && element is not null)
        {
            _pinFirst = false;
            lock (_gate)
                _model.Following = false;
        }
        UpdateOverlay();
        if (following)
            ScheduleExtras(DwellMs);
    }

    // Finds an element by 'strategy=value', selects it and pauses following; problems show in the status bar.
    private async Task SearchAsync(string query, CancellationToken ct)
    {
        var split = query.IndexOf('=');
        if (split <= 0)
        {
            lock (_gate)
                _model.Message = "Search takes strategy=value, like id=saveButton.";
            return;
        }
        try
        {
            var locator = FindCommand.ParseLocator(query[..split].Trim(), query[(split + 1)..]);
            if (_app is null)
                throw new InvalidOperationException("Nothing to search yet: point at a window first.");
            var found = await _app.FindAllAsync(locator, ct);
            if (found.Count == 0)
            {
                lock (_gate)
                    _model.Message = $"No element matches {query}";
                return;
            }
            var ids = found.Select(f => f.Id).ToList();
            bool selected;
            lock (_gate)
                selected = _model.SetMatches(query, ids);
            if (!selected)
            {
                await LoadWindowAsync(_window, ct);
                lock (_gate)
                    selected = _model.SetMatches(query, ids);
            }
            lock (_gate)
            {
                _model.Following = selected ? false : _model.Following;
                if (!selected)
                    _model.Message = $"Found {found.Count}, but none is in the tree snapshot: {query}";
            }
        }
        catch (ArgumentException ex)
        {
            lock (_gate)
                _model.Message = ex.Message;
        }
        catch (ElementNotFoundError)
        {
            lock (_gate)
                _model.Message = $"No element matches {query}";
        }
        catch (TimeoutException)
        {
            lock (_gate)
                _model.Message = $"The search timed out before finishing: {query}";
        }
        UpdateOverlay();
        ScheduleExtras(DwellMs);
    }

    // Puts the frame on the pointer's element while following, otherwise on the selected node, or hides it; starts the frame on first use.
    private void UpdateOverlay()
    {
        Rect? target;
        bool on;
        lock (_gate)
        {
            on = _model.OverlayOn;
            target = _model.Following ? _cursorRect : _model.SelectedNode?.BoundingRect;
        }
        if (!on)
        {
            _frame?.Hide();
            return;
        }
        lock (_gate)
            _frame ??= HighlightOverlay.Start(_ct);
        if (target is { } rect)
            _frame.Show(rect);
        else
            _frame.Hide();
    }

    // After the delay, reads the selected node's details and suggestion (whichever are switched on) and hands them to the model; a newer request cancels this one.
    private void ScheduleExtras(int delayMs)
    {
        CancellationToken token;
        string id;
        bool details, suggest;
        lock (_gate)
        {
            _extras?.Cancel();
            _extras?.Dispose();
            _extras = null;
            if (_model.SelectedId is not { } selected || !(_model.DetailsOpen || _model.SuggestOn))
                return;
            (id, details, suggest) = (selected, _model.DetailsOpen, _model.SuggestOn);
            _extras = CancellationTokenSource.CreateLinkedTokenSource(_ct);
            token = _extras.Token;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                if (delayMs > 0)
                    await Task.Delay(delayMs, token);
                string? detailText = null, suggestText = null, pairText = null;
                try
                {
                    // Its own view of the window, since the worker may re-attach while this runs.
                    var (read, note) = await ElementReads.ReadOrNoteAsync(async () =>
                    {
                        if (_window == IntPtr.Zero)
                            throw new InvalidOperationException("no window read yet");
                        await using var view = await CliSession.AttachAsync(_window, token, implicitWaitMs: 0);
                        var runtime = Locator.ByRuntimeId(id);
                        var description = details ? (Value: await view.GetValueAsync(runtime, token), Patterns: await view.GetPatternDetailsAsync(runtime, token), Properties: await view.GetPropertiesAsync(runtime, token)) : default;
                        var suggestion = suggest ? await view.SuggestLocatorAsync(await view.FindAsync(runtime, token), token) : null;
                        return (description, suggestion);
                    });
                    if (note is null)
                    {
                        if (details)
                            detailText = DetailFormatter.FixedDetails(read.description.Value, read.description.Patterns, 200, read.description.Properties);
                        if (suggest)
                        {
                            suggestText = DetailFormatter.Suggested(read.suggestion);
                            pairText = read.suggestion is null ? null : DetailFormatter.Pair(read.suggestion);
                        }
                    }
                    else
                    {
                        var closed = note == ElementReads.WindowClosed;
                        detailText = details ? closed ? note : DetailFormatter.FixedDetails(note, null, null, null) : null;
                        suggestText = suggest ? closed ? note : $"Suggested:    {note}" : null;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Anything unexpected is shown in place of the read, so "(reading...)" never hangs on screen.
                    detailText = details ? $"Value:        (error: {ex.Message})" : null;
                    suggestText = suggest ? $"Suggested:    (error: {ex.Message})" : null;
                }
                lock (_gate)
                    _model.SetExtras(id, detailText, suggestText, pairText);
                _dirty = true;
            }
            catch (OperationCanceledException) { }
        });
    }

    // Appends the settled element to the log, with its suggested locator when key 5 is on; a failed write or suggestion shows in the status bar, since nothing awaits this.
    private async Task RecordAsync(ElementHandle element, CancellationToken lifetime)
    {
        try
        {
            var entry = DetailFormatter.Line(ElementDetail.From(element));
            bool suggest;
            IntPtr window;
            string path;
            lock (_gate)
                (suggest, window, path) = (_model.SuggestOn, _cursorWindow, _model.RecordPath);
            if (suggest && (await ElementReads.SuggestAsync(window, element, lifetime)).Result is { } suggestion)
                entry += "  " + DetailFormatter.Pair(suggestion);
            await File.AppendAllTextAsync(path, entry + Environment.NewLine, lifetime);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lock (_gate)
                _model.Message = ex is IOException or UnauthorizedAccessException ? $"Can't write the log: {ex.Message}" : $"Can't record this element: {ex.Message}";
            _dirty = true;
        }
    }
}
