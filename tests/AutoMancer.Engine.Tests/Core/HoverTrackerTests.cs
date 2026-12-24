// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;

namespace AutoMancer.Engine.Tests.Core;

// Tests the hover tracker's change reporting against fake cursor, window and element lookups.
public sealed class HoverTrackerTests
{
    // One scripted poll: the window under the pointer (null for none), its process id, and the element id there (null for none).
    private sealed record Tick(IntPtr? Window, string? ElementId, int Pid = 1);

    // Runs a tracker over the scripted ticks with an instant delay and returns the events it raised, in order.
    private static async Task<List<string>> RunAsync(params Tick[] ticks)
    {
        var events = new List<string>();
        var index = 0;
        using var cts = new CancellationTokenSource();
        var tracker = new HoverTracker(
            getCursor: () => (index, 0),
            getWindow: (x, _) => ticks[x].Window,
            getProcessId: window => ticks.First(t => t.Window == window).Pid,
            resolveElement: (x, _, _) => Task.FromResult(ticks[x].ElementId is { } id ? new ElementHandle(id, "test", new object()) : null),
            delay: _ =>
            {
                if (++index >= ticks.Length)
                    cts.Cancel();
                return Task.CompletedTask;
            });
        tracker.WindowChanged += w => events.Add($"window:{w}");
        tracker.ElementChanged += e => events.Add($"element:{e?.Id ?? "none"}");
        await tracker.RunAsync(cts.Token);
        return events;
    }

    // Staying on one window and element fires each event once, on the first tick, not once per tick.
    [Fact]
    public async Task SamePoint_FiresOncePerChange_NotPerTick()
    {
        var events = await RunAsync(new Tick(10, "a"), new Tick(10, "a"), new Tick(10, "a"));
        Assert.Equal(["window:10", "element:a"], events);
    }

    // Moving between two elements of one window fires ElementChanged only.
    [Fact]
    public async Task NewElementInSameWindow_FiresElementChangedOnly()
    {
        var events = await RunAsync(new Tick(10, "a"), new Tick(10, "b"));
        Assert.Equal(["window:10", "element:a", "element:b"], events);
    }

    // Two windows of one process are still two windows.
    [Fact]
    public async Task SecondWindowOfSameProcess_FiresWindowChanged()
    {
        var events = await RunAsync(new Tick(10, "a"), new Tick(20, "b"));
        Assert.Equal(["window:10", "element:a", "window:20", "element:b"], events);
    }

    // Leaving for empty desktop fires ElementChanged(null) once, and staying there fires nothing more.
    [Fact]
    public async Task EmptyDesktop_FiresNullOnce()
    {
        var events = await RunAsync(new Tick(10, "a"), new Tick(null, null), new Tick(null, null));
        Assert.Equal(["window:10", "element:a", "element:none"], events);
    }

    // An empty-desktop first tick fires only ElementChanged(null).
    [Fact]
    public async Task EmptyDesktopFirstTick_FiresOnlyElementChanged()
    {
        var events = await RunAsync(new Tick(null, null));
        Assert.Equal(["element:none"], events);
    }

    // Leaving a window and coming back re-fires WindowChanged so the consumer re-attaches.
    [Fact]
    public async Task ReturningToAWindow_RefiresWindowChanged()
    {
        var events = await RunAsync(new Tick(10, "a"), new Tick(null, null), new Tick(10, "a"));
        Assert.Equal(["window:10", "element:a", "element:none", "window:10", "element:a"], events);
    }

    // A window owned by this process counts as nothing there.
    [Fact]
    public async Task OwnProcessWindow_IsTreatedAsNothing()
    {
        var events = await RunAsync(new Tick(10, "a", Environment.ProcessId));
        Assert.Equal(["element:none"], events);
    }

    // Cancelling ends the loop normally, without throwing.
    [Fact]
    public async Task Cancelled_ReturnsNormally()
    {
        using var cts = new CancellationTokenSource();
        var tracker = new HoverTracker(
            getCursor: () => (0, 0), getWindow: (_, _) => null, getProcessId: _ => 1,
            resolveElement: (_, _, _) => Task.FromResult<ElementHandle?>(null),
            delay: ct => { cts.Cancel(); return Task.Delay(Timeout.Infinite, ct); });
        await tracker.RunAsync(cts.Token);
    }
}
