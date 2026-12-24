// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Commands;

// Debounces element changes into dwells: onDwell runs only for an element the pointer stayed on for the full delay, so a sweep across controls triggers nothing.
internal sealed class DwellRecorder(Func<ElementHandle, CancellationToken, Task> onDwell, CancellationToken lifetime, Func<CancellationToken, Task>? delay = null)
{
    private readonly Func<CancellationToken, Task> _delay = delay ?? (ct => Task.Delay(300, ct));
    private readonly Lock _gate = new();
    private CancellationTokenSource? _pending;
    private bool _stopped;
    private HoverTracker? _tracker;
    private Action<ElementHandle?>? _handler;

    // Begins following the tracker's element changes; does nothing if already started.
    internal void Start(HoverTracker tracker)
    {
        if (_tracker is not null)
            return;
        lock (_gate) _stopped = false;
        _tracker = tracker;
        _handler = element => _ = Changed(element);
        tracker.ElementChanged += _handler;
    }

    // Stops following the tracker and drops any dwell still waiting; a write already underway finishes.
    internal void Stop()
    {
        if (_tracker is null)
            return;
        _tracker.ElementChanged -= _handler;
        _tracker = null;
        _handler = null;
        // A change already past the handler removal must not start a dwell after this returns.
        lock (_gate) _stopped = true;
        _ = Changed(null);
    }

    // Cancels any dwell still waiting and, for a real element, starts a new one; the returned task is for tests, the caller doesn't await it.
    internal Task Changed(ElementHandle? element)
    {
        CancellationToken token;
        // Tracker and key threads both land here; the swap is locked so neither disposes a source the other is cancelling.
        lock (_gate)
        {
            _pending?.Cancel();
            _pending?.Dispose();
            _pending = null;
            if (element is null || _stopped)
                return Task.CompletedTask;
            _pending = new CancellationTokenSource();
            token = _pending.Token;
        }
        return SettleAsync(element, token);
    }

    // Waits out the dwell on its own token, then runs onDwell on the command's lifetime token so a later hover can't cancel a write already underway.
    private async Task SettleAsync(ElementHandle element, CancellationToken dwell)
    {
        try { await _delay(dwell); }
        catch (OperationCanceledException) { return; }
        if (dwell.IsCancellationRequested)
            return;
        await onDwell(element, lifetime);
    }
}
