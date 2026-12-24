// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Overlay;
using AutoMancer.Engine.Providers;

namespace AutoMancer.Engine.Tests.Integration;

// Draws the real highlight frame on this machine's desktop and checks where its strips land and how they behave.
[Trait("Category", "Integration")]
public sealed class OverlayFrameIntegrationTests
{
    private const string StripClass = "AutoMancerOverlayStrip";

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);

    // The (x, y, width, height) a window occupies in physical pixels.
    private static (int X, int Y, int W, int H) Bounds(IntPtr hwnd)
    {
        NativeMethods.GetWindowRect(hwnd, out var b);
        var box = b.ToRect();
        return ((int)box.X, (int)box.Y, (int)box.Width, (int)box.Height);
    }

    // Every strip window the process currently has.
    private static List<IntPtr> AllStrips()
    {
        var found = new List<IntPtr>();
        for (var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, StripClass, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, StripClass, null))
            found.Add(h);
        return found;
    }

    // Polls until the condition holds or fails the test after five seconds.
    private static async Task WaitForAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, $"Timed out waiting for {what}.");
            await Task.Delay(10);
        }
    }

    // Runs the action on a fresh thread, as the frame must be created on the thread that pumps for it.
    private static Task<T> OnThread<T>(Func<T> action)
    {
        var done = new TaskCompletionSource<T>();
        new Thread(() => { try { done.SetResult(action()); } catch (Exception ex) { done.SetException(ex); } }).Start();
        return done.Task;
    }

    // Start returns at once with a live frame; Show and Hide work repeatedly from several threads and Dispose removes every strip.
    [Fact]
    public async Task Start_ShowHideFromAnyThread_ThenDisposeRemovesTheFrame()
    {
        var before = AllStrips().Count;
        var handle = HighlightOverlay.Start(CancellationToken.None);
        await WaitForAsync(() => AllStrips().Count == before + 4, "four strips");

        var rect = new Rect(200, 220, 400, 300);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 50; i++) { handle.Show(rect); handle.Hide(); }
        })));
        handle.Show(rect);
        var shown = AllStrips().Skip(before).Select(Bounds).ToList();
        handle.Hide();
        var hiddenVisible = AllStrips().Skip(before).Count(IsWindowVisible);
        handle.Dispose();
        handle.Show(rect);
        handle.Dispose();

        Assert.Contains((200, 220, 400, 3), shown);
        Assert.Equal(0, hiddenVisible);
        Assert.Equal(before, AllStrips().Count);
    }

    // Cancelling the token closes the frame without a Dispose.
    [Fact]
    public async Task Start_CancellationRemovesTheFrame()
    {
        var before = AllStrips().Count;
        using var cts = new CancellationTokenSource();
        using var handle = HighlightOverlay.Start(cts.Token);
        await WaitForAsync(() => AllStrips().Count == before + 4, "four strips");

        cts.Cancel();

        await WaitForAsync(() => AllStrips().Count == before, "the strips to go");
    }

    // The four strips sit just inside the rectangle, at exactly the physical pixels asked for, whatever the display's scale.
    [Fact]
    public async Task UpdateRect_PlacesStripsAtPhysicalPixels()
    {
        var strips = await OnThread(() =>
        {
            using var frame = new OverlayFrame();
            frame.UpdateRect(new Rect(200, 220, 400, 300));
            return frame.Strips.Select(Bounds).ToList();
        });

        Assert.Equal((200, 220, 400, 3), strips[0]);
        Assert.Equal((200, 517, 400, 3), strips[1]);
        Assert.Equal((200, 223, 3, 294), strips[2]);
        Assert.Equal((597, 223, 3, 294), strips[3]);
    }

    // Showing the frame leaves keyboard focus where it was.
    [Fact]
    public async Task UpdateRect_DoesNotTakeForeground()
    {
        var before = GetForegroundWindow();
        await OnThread(() =>
        {
            using var frame = new OverlayFrame();
            frame.UpdateRect(new Rect(200, 220, 400, 300));
            return true;
        });

        Assert.Equal(before, GetForegroundWindow());
    }

    // A null or empty rectangle hides every strip.
    [Fact]
    public async Task UpdateRect_NullOrEmpty_HidesTheFrame()
    {
        var visible = await OnThread(() =>
        {
            using var frame = new OverlayFrame();
            frame.UpdateRect(new Rect(200, 220, 400, 300));
            var shown = frame.Strips.All(IsWindowVisible);
            frame.UpdateRect(null);
            var afterNull = frame.Strips.Any(IsWindowVisible);
            frame.UpdateRect(new Rect(200, 220, 0, 0));
            return (shown, afterNull, afterEmpty: frame.Strips.Any(IsWindowVisible));
        });

        Assert.True(visible.shown);
        Assert.False(visible.afterNull);
        Assert.False(visible.afterEmpty);
    }

    // A point on a strip hit-tests to the window underneath, so clicks pass through.
    [Fact]
    public async Task Strip_IsClickThrough()
    {
        var hit = await OnThread(() =>
        {
            using var frame = new OverlayFrame();
            frame.UpdateRect(new Rect(200, 220, 400, 300));
            return NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = 300, Y = 221 });
        });

        Assert.DoesNotContain(hit, AllStrips());
    }

    // RunStatic blocks while the frame is up and returns, taking the frame down, when cancelled.
    [Fact]
    public async Task RunStatic_EndsWhenCancelled_AndRemovesTheFrame()
    {
        using var cts = new CancellationTokenSource();
        var run = Task.Run(() => HighlightOverlay.RunStatic(new Rect(200, 220, 400, 300), cts.Token));

        await WaitForAsync(() => AllStrips().Count == 4, "the frame to appear");
        Assert.False(run.IsCompleted);
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(AllStrips());
    }

    // RunStatic returns at once, still cleaning up, when it starts already cancelled.
    [Fact]
    public async Task RunStatic_AlreadyCancelled_ReturnsImmediately()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Task.Run(() => HighlightOverlay.RunStatic(new Rect(200, 220, 400, 300), cts.Token)).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(AllStrips());
    }

    // Run moves the frame, from the tracker's thread, to each element the tracker reports, and hides it over nothing.
    [Fact]
    public async Task Run_FollowsTheTrackersElements()
    {
        using var cts = new CancellationTokenSource();
        using var next = new SemaphoreSlim(0);
        var step = 0;
        var tracker = new HoverTracker(
            getCursor: () => (step, 0),
            getWindow: (_, _) => 10,
            getProcessId: _ => 1,
            resolveElement: (x, _, _) => Task.FromResult<ElementHandle?>(x switch
            {
                0 => new ElementHandle("a", "test", new object()) { BoundingRect = new Rect(300, 300, 200, 100) },
                1 => new ElementHandle("b", "test", new object()) { BoundingRect = new Rect(500, 400, 120, 60) },
                _ => null,
            }),
            delay: async ct => { await next.WaitAsync(ct); step++; });
        var run = Task.Run(() => HighlightOverlay.Run(tracker, cts.Token));

        await WaitForAsync(() => AllStrips().Count == 4 && AllStrips().Select(Bounds).Contains((300, 300, 200, 3)), "the frame around the first element");
        next.Release();
        await WaitForAsync(() => AllStrips().Select(Bounds).Contains((500, 400, 120, 3)), "the frame to move to the second element");
        next.Release();
        await WaitForAsync(() => !AllStrips().Any(IsWindowVisible), "the frame to hide over nothing");
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(AllStrips());
    }

    // A tracker that fails while the frame follows it closes the frame and throws that failure at the caller, rather than returning as if it had been cancelled.
    [Fact]
    public async Task Run_TrackerFails_RemovesTheFrameAndThrowsTheFailure()
    {
        var before = AllStrips().Count;
        var tracker = new HoverTracker(getCursor: () => (0, 0), getWindow: (_, _) => (IntPtr)1, getProcessId: _ => 1,
            resolveElement: async (_, _, _) => { await Task.Yield(); throw new InvalidOperationException("tracker broke"); });

        var failure = await OnThread(() => Record.Exception(() => HighlightOverlay.Run(tracker, CancellationToken.None)));

        Assert.IsType<InvalidOperationException>(failure);
        Assert.Equal("tracker broke", failure.Message);
        Assert.Equal(before, AllStrips().Count);
    }
}
