// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;

namespace AutoMancer.Engine.Overlay;

// The Win32 calls the highlight frame and its message pump need, kept here so NativeMethods doesn't grow for one feature.
internal static class OverlayNative
{
    // Window style: a bare window with no title bar, border or frame, which is all a coloured strip needs.
    internal const uint WsPopup = 0x80000000;

    // Extended style: stays above ordinary windows, even ones that are active.
    internal const uint WsExTopmost = 0x8;

    // Extended style: mouse input is not blocked by this window; together with WsExLayered it makes clicks pass through to the window underneath.
    internal const uint WsExTransparent = 0x20;

    // Extended style: a tool window, so it gets no taskbar button and doesn't appear in Alt+Tab.
    internal const uint WsExToolWindow = 0x80;

    // Extended style: a layered window, which is what lets WsExTransparent pass clicks through for every pixel of it.
    internal const uint WsExLayered = 0x80000;

    // Extended style: showing or clicking this window never makes it the active window, so it can't steal keyboard focus.
    internal const uint WsExNoActivate = 0x08000000;

    // Message the system sends to ask which part of a window the pointer is over; answering "transparent" makes the click go to the window underneath.
    internal const uint WmNcHitTest = 0x84;

    // Message that makes GetMessage return 0, ending a message loop.
    internal const uint WmQuit = 0x12;

    // PeekMessage flag: look at the queue but leave messages in it.
    internal const uint PmNoRemove = 0;

    // SetLayeredWindowAttributes flag: use the alpha (opacity) value given.
    internal const uint LwaAlpha = 0x2;

    // SetWindowPos "insert after" value that puts a window above every non-topmost window.
    internal static readonly IntPtr HwndTopmost = new(-1);

    // The WM_NCHITTEST answer meaning "pass this mouse event to the window underneath" (HTTRANSPARENT).
    internal static readonly IntPtr HtTransparent = new(-1);

    // The window procedure signature a window class registers: it receives each message sent to a window of that class.
    internal delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // Describes a window class for RegisterClassEx.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WndClassEx
    {
        public uint cbSize; // Size of this struct, which Windows checks.
        public uint style; // Class style flags; none are needed.
        public WndProc lpfnWndProc; // The procedure that handles this class's messages.
        public int cbClsExtra; // Extra bytes reserved per class; unused.
        public int cbWndExtra; // Extra bytes reserved per window; unused.
        public IntPtr hInstance; // The module registering the class.
        public IntPtr hIcon; // Large icon; none.
        public IntPtr hCursor; // Cursor over the window; none, since clicks pass through anyway.
        public IntPtr hbrBackground; // The brush that paints the window's background, which here is the strip's colour.
        public string? lpszMenuName; // Menu resource; none.
        public string lpszClassName; // The name windows are created by.
        public IntPtr hIconSm; // Small icon; none.
    }

    // One message from a thread's queue.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Msg
    {
        public IntPtr hwnd; // The window the message is for.
        public uint message; // Which message it is (a WM_ value).
        public IntPtr wParam; // First message-specific value.
        public IntPtr lParam; // Second message-specific value.
        public uint time; // When it was posted.
        public int ptX; // Pointer x when it was posted.
        public int ptY; // Pointer y when it was posted.
    }

    // Registers a window class; returns 0 on failure, including when it already exists.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern ushort RegisterClassEx(ref WndClassEx windowClass);

    // Creates a window of a registered class on the calling thread.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr CreateWindowEx(uint exStyle, string className, string? windowName, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    // Destroys a window; must run on the thread that created it.
    [DllImport("user32.dll")]
    internal static extern bool DestroyWindow(IntPtr hwnd);

    // Default handling for messages a window procedure doesn't deal with.
    [DllImport("user32.dll")]
    internal static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // Sets how opaque a layered window is; with the layered, transparent styles it also makes the window ignore clicks.
    [DllImport("user32.dll")]
    internal static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

    // Fills window backgrounds with one colour.
    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateSolidBrush(uint colorRef);

    // Blocks for the next message on the calling thread; 0 once WM_QUIT arrives, -1 on error.
    [DllImport("user32.dll")]
    internal static extern int GetMessage(out Msg msg, IntPtr hwnd, uint filterMin, uint filterMax);

    // Looks at the queue without waiting; calling it first creates the thread's queue so messages can be posted to it.
    [DllImport("user32.dll")]
    internal static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint filterMin, uint filterMax, uint remove);

    // Turns key messages into character messages; harmless here but part of the standard loop.
    [DllImport("user32.dll")]
    internal static extern bool TranslateMessage(ref Msg msg);

    // Sends a message to the window procedure it targets.
    [DllImport("user32.dll")]
    internal static extern IntPtr DispatchMessage(ref Msg msg);

    // Posts a message to a thread's queue without waiting; used to end that thread's pump from another thread.
    [DllImport("user32.dll")]
    internal static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);

    // The module handle of the running process, needed to register a window class.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetModuleHandle(string? name);
}
