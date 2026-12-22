// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;
using static AutoMancer.Engine.Overlay.OverlayNative;

namespace AutoMancer.Engine.Overlay;

// A highlight frame made of four thin solid strips just inside a rectangle: topmost, never activating, click-through, and positioned in physical pixels.
internal sealed class OverlayFrame : IDisposable
{
    private const string ClassName = "AutoMancerOverlayStrip";
    private const int Thickness = 3;
    private const uint Red = 0x3030FF; // COLORREF is 0x00BBGGRR
    private const NativeMethods.SetWindowPosFlags HideInPlace = NativeMethods.SetWindowPosFlags.HideWindow | NativeMethods.SetWindowPosFlags.NoActivate | NativeMethods.SetWindowPosFlags.NoSize | NativeMethods.SetWindowPosFlags.NoMove | NativeMethods.SetWindowPosFlags.NoZOrder;
    private static readonly WndProc StripProc = StripWndProc;
    private static bool _registered;
    private static readonly object RegisterLock = new();

    // The frame is four separate thin windows, one per side, so the middle is never covered and clicks reach the app underneath; these are their positions in _strips.
    private const int Top = 0, Bottom = 1, Left = 2, Right = 3, StripCount = 4;

    // One window handle (HWND) per strip, indexed by Top/Bottom/Left/Right.
    private readonly IntPtr[] _strips = new IntPtr[StripCount];
    private volatile bool _disposed;

    // Creates the four hidden strips on the calling thread, which must then pump messages for them (HighlightOverlay does).
    internal OverlayFrame()
    {
        Dpi.DpiAwareness.EnsureConfigured();
        RegisterClass();
        for (var i = 0; i < _strips.Length; i++)
        {
            _strips[i] = CreateWindowEx(WsExTopmost | WsExToolWindow | WsExNoActivate | WsExTransparent | WsExLayered, ClassName, null, WsPopup, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
            if (_strips[i] == IntPtr.Zero)
                throw new InvalidOperationException("Could not create the highlight frame window.");
            // Fully opaque, but layered so mouse clicks pass through to whatever is underneath.
            SetLayeredWindowAttributes(_strips[i], 0, 255, LwaAlpha);
        }
    }

    // The strips' window handles, for tests that check where they ended up.
    internal IReadOnlyList<IntPtr> Strips => _strips;

    // Moves the frame to the rectangle, or hides it for null or an empty one; safe from any thread while the owning thread pumps.
    internal void UpdateRect(Rect? rect)
    {
        if (_disposed)
            return;
        if (rect is not { Width: > 0, Height: > 0 } r)
        {
            foreach (var strip in _strips)
                NativeMethods.SetWindowPos(strip, IntPtr.Zero, 0, 0, 0, 0, HideInPlace);
            return;
        }

        int x = (int)Math.Round(r.X), y = (int)Math.Round(r.Y), w = (int)Math.Round(r.Width), h = (int)Math.Round(r.Height);
        var t = Math.Max(1, Math.Min(Thickness, Math.Min(w, h) / 2));
        // Left and right sit between the top and bottom strips so the corners aren't drawn twice.
        Place(Top, x, y, w, t);
        Place(Bottom, x, y + h - t, w, t);
        Place(Left, x, y + t, t, h - 2 * t);
        Place(Right, x + w - t, y + t, t, h - 2 * t);
    }

    // Puts one strip at a physical-pixel rectangle, topmost and shown without taking focus.
    private void Place(int index, int x, int y, int width, int height)
        => NativeMethods.SetWindowPos(_strips[index], HwndTopmost, x, y, Math.Max(width, 1), Math.Max(height, 1), NativeMethods.SetWindowPosFlags.NoActivate | NativeMethods.SetWindowPosFlags.ShowWindow);

    // Destroys the strips; must run on the thread that created them.
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var strip in _strips)
            if (strip != IntPtr.Zero)
                DestroyWindow(strip);
    }

    // Registers the strip window class once per process.
    private static void RegisterClass()
    {
        lock (RegisterLock)
        {
            if (_registered)
                return;
            var windowClass = new WndClassEx
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WndClassEx>(),
                lpfnWndProc = StripProc,
                hInstance = GetModuleHandle(null),
                hbrBackground = CreateSolidBrush(Red),
                lpszClassName = ClassName,
            };
            if (RegisterClassEx(ref windowClass) == 0)
                throw new InvalidOperationException("Could not register the highlight frame window class.");
            _registered = true;
        }
    }

    // Answers "transparent" to hit tests so no click lands on a strip; everything else is default.
    private static IntPtr StripWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        => msg == WmNcHitTest ? HtTransparent : DefWindowProc(hwnd, msg, wParam, lParam);
}
