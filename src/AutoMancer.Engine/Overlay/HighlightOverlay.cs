// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;
using static AutoMancer.Engine.Overlay.OverlayNative;

namespace AutoMancer.Engine.Overlay;

// Draws a highlight frame around an element on screen, either on its own thread (Start) or by blocking the caller until cancelled (Run, RunStatic).
public static class HighlightOverlay
{
    // Starts the frame on its own message-pump thread and returns at once; the frame closes when ct is cancelled or the handle is disposed.
    public static IOverlayHandle Start(CancellationToken ct) => new Handle(ct);

    // Holds the frame at one rectangle until ct is cancelled.
    public static void RunStatic(Rect rect, CancellationToken ct)
    {
        using var handle = Start(ct);
        handle.Show(rect);
        ct.WaitHandle.WaitOne();
    }

    // Moves the frame to whatever element the tracker reports, starting the tracker itself, until ct is cancelled, or throws the tracker's failure.
    public static void Run(HoverTracker tracker, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var handle = Start(stop.Token);
        // Subscribed before the tracker starts so its first element isn't missed.
        Action<ElementHandle?> follow = element =>
        {
            if (element is null) handle.Hide();
            else handle.Show(element.BoundingRect);
        };
        tracker.ElementChanged += follow;
        // Ordinary cancellation ends the tracker without faulting it, so only a real failure reaches here; it is rethrown to the caller once the frame is closed.
        Exception? failure = null;
        var run = tracker.RunAsync(stop.Token).ContinueWith(task =>
        {
            failure = task.Exception!.GetBaseException();
            stop.Cancel();
        }, TaskContinuationOptions.OnlyOnFaulted);
        try { stop.Token.WaitHandle.WaitOne(); }
        finally { tracker.ElementChanged -= follow; }
        _ = run;
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    // The frame and the thread that owns it; the frame's windows must be created, pumped and destroyed on that one thread.
    private sealed class Handle : IOverlayHandle
    {
        private readonly OverlayFrame _frame;
        private readonly Thread _thread;
        private readonly uint _threadId;
        private int _disposed;

        // Starts the pump thread and waits until its frame exists, rethrowing a creation failure here.
        internal Handle(CancellationToken ct)
        {
            OverlayFrame? frame = null;
            uint threadId = 0;
            Exception? failure = null;
            // Not disposed: it never makes an OS handle here, and the pump thread may still be finishing Set when this returns.
            var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                try
                {
                    frame = new OverlayFrame();
                    threadId = NativeMethods.GetCurrentThreadId();
                }
                catch (Exception ex) { failure = ex; }
                finally { ready.Set(); }
                if (frame is null)
                    return;
                using (frame)
                    Pump(ct, threadId);
            }) { IsBackground = true, Name = "AutoMancer.Overlay" };
            _thread.Start();
            ready.Wait();
            if (failure is not null)
                throw failure;
            _frame = frame!;
            _threadId = threadId;
        }

        // Moves the frame around the rectangle.
        public void Show(Rect rect) => _frame.UpdateRect(rect);

        // Hides the frame.
        public void Hide() => _frame.UpdateRect(null);

        // Asks the pump to quit and waits for the thread to destroy the frame.
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;
            // A thread that already ended (cancellation) may have had its id reused by another process, so only post to a live one.
            if (_thread.IsAlive)
                PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
            _thread.Join();
        }
    }

    // Runs the thread's message loop until ct is cancelled, which posts WM_QUIT to it.
    private static void Pump(CancellationToken ct, uint thread)
    {
        // Creates this thread's queue, so the cancellation callback can post to it even when ct is already cancelled.
        PeekMessage(out _, IntPtr.Zero, 0, 0, PmNoRemove);
        using var registration = ct.Register(() => PostThreadMessage(thread, WmQuit, IntPtr.Zero, IntPtr.Zero));
        while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }
    }
}
