// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Dpi;
using AutoMancer.Engine.Providers;

namespace AutoMancer.Engine;

// Screen-level queries that need no App: where the pointer is and what window or element sits at a point.
public static class Screen
{
    // The mouse pointer's position in physical screen pixels.
    public static (int X, int Y) GetCursorPosition()
    {
        DpiAwareness.EnsureConfigured();
        NativeMethods.GetCursorPos(out var point);
        return (point.X, point.Y);
    }

    // The top-level window under a physical screen point; null over the desktop or where there is no window at all.
    public static IntPtr? GetWindowAtPoint(int x, int y)
    {
        DpiAwareness.EnsureConfigured();
        var hit = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = x, Y = y });
        if (hit == IntPtr.Zero)
            return null;
        var window = NativeMethods.GetTopLevelWindow(hit);
        // Progman and WorkerW host the wallpaper and desktop icons, which aren't an app window.
        return NativeMethods.GetWindowClassName(window) is "Progman" or "WorkerW" ? null : window;
    }

    // The element at a physical screen point; null where there is no app window or UIA can't resolve one.
    public static async Task<ElementHandle?> ElementFromPointAsync(int x, int y, CancellationToken ct = default)
        // Always UIA3 (no provider chain applies before an App exists); it reaches Win32 controls via its MSAA bridge, so those may show less detail. Window check first because UIA answers with the desktop's own elements over empty desktop.
        => GetWindowAtPoint(x, y) is null ? null : await new Uia3Provider().ElementFromPointAsync(x, y, ct);
}
