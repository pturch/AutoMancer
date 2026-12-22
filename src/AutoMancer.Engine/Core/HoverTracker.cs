// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Providers;

namespace AutoMancer.Engine.Core;

// Polls the pointer and raises an event whenever the window or element under it changes, with no debounce; ignores this process's own windows.
public sealed class HoverTracker
{
    private readonly Func<(int X, int Y)> _getCursor;
    private readonly Func<int, int, IntPtr?> _getWindow;
    private readonly Func<IntPtr, int> _getProcessId;
    private readonly Func<int, int, CancellationToken, Task<ElementHandle?>> _resolveElement;
    private readonly Func<CancellationToken, Task> _delay;

    // Raised when the pointer moves onto a different top-level window, including returning to one it left.
    public event Action<IntPtr>? WindowChanged;

    // Raised when the element under the pointer changes, and once on the first tick; null means nothing is there.
    public event Action<ElementHandle?>? ElementChanged;

    // Every lookup defaults to the real screen and a 100ms delay; tests override them all to run against fakes.
    public HoverTracker(
        Func<(int X, int Y)>? getCursor = null,
        Func<int, int, IntPtr?>? getWindow = null,
        Func<IntPtr, int>? getProcessId = null,
        Func<int, int, CancellationToken, Task<ElementHandle?>>? resolveElement = null,
        Func<CancellationToken, Task>? delay = null)
    {
        _getCursor = getCursor ?? Screen.GetCursorPosition;
        _getWindow = getWindow ?? Screen.GetWindowAtPoint;
        _getProcessId = getProcessId ?? (window => { NativeMethods.GetWindowThreadProcessId(window, out var pid); return (int)pid; });
        _resolveElement = resolveElement ?? ((x, y, ct) => Screen.ElementFromPointAsync(x, y, ct));
        _delay = delay ?? (ct => Task.Delay(100, ct));
    }

    // Polls until cancelled, firing the events on real changes; cancellation ends it normally.
    public async Task RunAsync(CancellationToken ct)
    {
        IntPtr? lastWindow = null;
        string? lastId = null;
        var first = true;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var (x, y) = _getCursor();
                var window = _getWindow(x, y);
                // This process's own windows (the overlay frame) are treated as nothing there.
                if (window is { } w && _getProcessId(w) == Environment.ProcessId)
                    window = null;

                if (window is { } current && current != lastWindow)
                    WindowChanged?.Invoke(current);

                var element = window is null ? null : await _resolveElement(x, y, ct);
                if (first || element?.Id != lastId)
                    ElementChanged?.Invoke(element);

                lastWindow = window;
                lastId = element?.Id;
                first = false;
                await _delay(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }
}
