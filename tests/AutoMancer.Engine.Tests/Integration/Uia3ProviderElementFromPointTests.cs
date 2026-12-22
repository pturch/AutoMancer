// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;
using static AutoMancer.Engine.Tests.Integration.GridHostFixture;

namespace AutoMancer.Engine.Tests.Integration;

// Live checks of screen-point resolution and pattern reads against the GridHost fixture app.
[Trait("Category", "Integration")]
public sealed class Uia3ProviderElementFromPointTests(GridHostFixture fixture) : IClassFixture<GridHostFixture>
{
    private readonly App _app = fixture.App.WithOptions(new AppOptions { ProviderChain = ["uia3"] });

    // A point inside the app resolves to its window and to the element drawn there.
    [Fact]
    public async Task PointOverElement_ResolvesWindowAndElement()
    {
        NativeMethods.EnsureForegroundOrThrow(_app.RootWindowHandle, 2_000);
        var rect = (await _app.FindAsync(VolumeSlider)).BoundingRect;
        var (x, y) = ((int)rect.X + 2, (int)(rect.Y + rect.Height / 2));

        var element = await Screen.ElementFromPointAsync(x, y);

        Assert.Equal(_app.RootWindowHandle, Screen.GetWindowAtPoint(x, y));
        Assert.NotNull(element);
        Assert.True(element.BoundingRect.Width > 0);
        // The element found at the point is part of the slider, not something else in the window.
        Assert.True(element.BoundingRect.X >= rect.X && element.BoundingRect.Y >= rect.Y);
    }

    // A combo box's drop-down is a second top-level window of the process: a point over it leads there, and attaching by handle searches it, where attaching by PID would search the main window.
    [Fact]
    public async Task PointOverDropDown_AttachesToThatWindowNotTheMainOne()
    {
        NativeMethods.EnsureForegroundOrThrow(_app.RootWindowHandle, 2_000);
        await _app.ExpandAsync(SizeCombo);
        try
        {
            var item = (await _app.FindAsync(Locator.ByName("Large"))).BoundingRect;
            var window = Screen.GetWindowAtPoint((int)(item.X + item.Width / 2), (int)(item.Y + item.Height / 2));

            Assert.NotNull(window);
            Assert.NotEqual(_app.RootWindowHandle, window.Value);
            // Not disposed: like any attached App it would kill the fixture's process.
            var attached = await App.AttachByWindowAsync(window.Value);
            Assert.Equal(_app.ProcessId, attached.ProcessId);
            Assert.NotEmpty(await attached.FindAllAsync(Locator.ByName("Large")));
            Assert.Empty(await attached.FindAllAsync(VolumeSlider));
        }
        finally
        {
            await _app.CollapseAsync(SizeCombo);
        }
    }

    // Beyond every monitor there is no window and no element.
    [Fact]
    public async Task PointOffAllMonitors_ResolvesNothing()
    {
        // 76 and 77 are the virtual screen's left and top, which can be negative with a monitor left of or above the primary.
        var (x, y) = (GetSystemMetrics(76) - 500, GetSystemMetrics(77) - 500);

        Assert.Null(Screen.GetWindowAtPoint(x, y));
        Assert.Null(await Screen.ElementFromPointAsync(x, y));
    }

    // The cursor reads back where it was put, in physical pixels.
    [Fact]
    public async Task GetCursorPosition_ReadsWhereCursorIs()
    {
        var rect = (await _app.FindAsync(FruitGrid)).BoundingRect;
        var (x, y) = ((int)rect.X + 5, (int)rect.Y + 5);
        var before = Screen.GetCursorPosition();
        SetCursorPos(x, y);
        try
        {
            Assert.Equal((x, y), Screen.GetCursorPosition());
        }
        finally
        {
            // Put the real pointer back, so it isn't left over whatever opens here next.
            SetCursorPos(before.X, before.Y);
        }
    }

    // A checkbox reports Toggle with its current state.
    [Fact]
    public async Task PatternDetails_CheckBox_ReportsToggleState()
    {
        var toggle = Assert.Single(await _app.GetPatternDetailsAsync(LoggingCheck), p => p.Name == "Toggle");

        Assert.Contains(toggle.Values.Single().Value, new object[] { "On", "Off" });
    }

    // A slider reports RangeValue with its current value and bounds.
    [Fact]
    public async Task PatternDetails_Slider_ReportsRange()
    {
        await _app.SetRangeValueAsync(VolumeSlider, 3);

        var range = Assert.Single(await _app.GetPatternDetailsAsync(VolumeSlider), p => p.Name == "RangeValue");

        Assert.Equal([3d, 0d, 10d], range.Values.Select(v => v.Value));
    }

    // A grid reports its row and column counts.
    [Fact]
    public async Task PatternDetails_Grid_ReportsCounts()
    {
        var grid = Assert.Single(await _app.GetPatternDetailsAsync(FruitGrid), p => p.Name == "Grid");

        Assert.Equal([4, 3], grid.Values.Select(v => v.Value));
    }

    // Reads one system metric, used for the virtual screen's origin.
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    // Moves the pointer without sending any click.
    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
}
