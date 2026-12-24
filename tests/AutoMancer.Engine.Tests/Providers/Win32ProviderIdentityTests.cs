// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;

namespace AutoMancer.Engine.Tests.Providers;

// Win32Provider's element identity: two handles are the same element exactly when they hold the same window handle, and a handle's Id finds that window again.
public sealed class Win32ProviderIdentityTests
{
    private static readonly IElementIdentity Identity = new Win32Provider();

    // Builds a Win32 handle around an hwnd value.
    private static ElementHandle Handle(long hwnd) => new($"hwnd:{hwnd}", "win32", (IntPtr)hwnd);

    // The same hwnd reached through two separate handles is one element.
    [Fact]
    public void IsSameElement_SameHwnd_True() => Assert.True(Identity.IsSameElement(Handle(42), Handle(42)));

    // Different hwnds are different elements.
    [Fact]
    public void IsSameElement_DifferentHwnd_False() => Assert.False(Identity.IsSameElement(Handle(42), Handle(43)));

    // A handle that isn't backed by an hwnd (another provider's, or a native menu item) is never the same as one that is.
    [Fact]
    public void IsSameElement_NonHwndHandle_False() =>
        Assert.False(Identity.IsSameElement(Handle(42), new ElementHandle("x", "uia3", new object())));

    // Creates a window of className with the given style and parent; returns its hwnd, or IntPtr.Zero on failure.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string? windowName, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    // Destroys a window this thread created, with its children.
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr windowHandle);

    // Waits for the next message on this thread's queue; 0 once WM_QUIT arrives.
    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg message, IntPtr window, uint min, uint max);

    // Hands a message to its window's procedure.
    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Msg message);

    // Posts a message to a thread's queue, here WM_QUIT to end its pump.
    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

    // The calling thread's id, for PostThreadMessage.
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    // The Win32 MSG structure GetMessage fills in.
    [StructLayout(LayoutKind.Sequential)]
    private struct Msg { public IntPtr Window; public uint Message; public IntPtr WParam, LParam; public uint Time; public int X, Y; }

    // A hidden popup root with one child, plus an unrelated popup, owned by a thread that pumps messages, since reading a window's title sends its owning thread WM_GETTEXT and waits for the answer.
    private sealed class TestWindows : IDisposable
    {
        private readonly Thread _thread;
        private uint _threadId;

        public IntPtr Root { get; private set; }
        public IntPtr Child { get; private set; }
        public IntPtr Outside { get; private set; }

        // Starts the thread and returns once its windows exist; none is ever shown, so nothing touches the desktop.
        public TestWindows()
        {
            const int WS_POPUP = unchecked((int)0x80000000), WS_CHILD = 0x40000000;
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                Root = CreateWindowEx(0, "STATIC", null, WS_POPUP, 0, 0, 100, 100, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Child = CreateWindowEx(0, "STATIC", "child", WS_CHILD, 0, 0, 10, 10, Root, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Outside = CreateWindowEx(0, "STATIC", null, WS_POPUP, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                ready.Set();
                while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
                    DispatchMessage(ref message);
                DestroyWindow(Outside);
                DestroyWindow(Root);
            }) { IsBackground = true };
            _thread.Start();
            ready.Wait();
        }

        // Ends the pump with WM_QUIT; the thread destroys its windows on the way out.
        public void Dispose()
        {
            PostThreadMessage(_threadId, 0x0012, IntPtr.Zero, IntPtr.Zero);
            _thread.Join();
        }
    }

    // Locator.ByRuntimeId with a win32 handle's own Id finds that window again under the session root, and an Id for a window outside it, or one in another form, finds nothing; the provider used to ignore RuntimeId, so its handles could never be found by Id.
    [Fact]
    public async Task FindByRuntimeId_Win32HandleId_FindsTheSameWindow()
    {
        using var windows = new TestWindows();
        var provider = new Win32Provider();
        var session = AppSession.CreateForTesting(System.Diagnostics.Process.GetCurrentProcess(), windows.Root);
        var found = await provider.FindElementAsync(Locator.ByName("child"), session);

        var again = await provider.FindElementAsync(Locator.ByRuntimeId(found!.Id), session);

        Assert.Equal(windows.Child, (IntPtr)again!.NativeHandle);
        Assert.Single(await provider.FindElementsAsync(Locator.ByRuntimeId(found.Id), session));
        Assert.Null(await provider.FindElementAsync(Locator.ByRuntimeId($"hwnd:{windows.Outside}"), session));
        Assert.Null(await provider.FindElementAsync(Locator.ByRuntimeId("42.1"), session));
    }
}
