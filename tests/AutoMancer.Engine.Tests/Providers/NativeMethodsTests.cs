// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using AutoMancer.Engine.Errors;
using AutoMancer.Engine.Providers;

namespace AutoMancer.Engine.Tests.Providers;

public sealed class NativeMethodsTests
{
    [Fact]
    public void ThrowIfFailed_Success_DoesNotThrow()
        => true.ThrowIfFailed("SomeOperation");

    [Fact]
    public void ThrowIfFailed_Failure_ThrowsWin32CallErrorNamingOperation()
    {
        var ex = Assert.Throws<Win32CallError>(() => false.ThrowIfFailed("SomeOperation"));

        Assert.Equal("SomeOperation", ex.Operation);
    }

    // A PID with no process behind it has no children, so the tree is just that PID.
    [Fact]
    public void GetProcessTree_UnknownPid_ReturnsJustThatPid()
        => Assert.Equal([0x7FFFFFF0], NativeMethods.GetProcessTree(0x7FFFFFF0));

    // The tree reaches past direct children: the inner cmd, a grandchild of the test host, is in it, and an unrelated process (System) isn't.
    [Fact]
    public void GetProcessTree_SpawnedChildAndGrandchild_AreIncluded_AndUnrelatedProcessesAreNot()
    {
        // The outer cmd is a direct child; the inner cmd it starts is a grandchild.
        using var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c cmd.exe /c ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            var self = Environment.ProcessId;
            Assert.Contains(child.Id, NativeMethods.GetProcessTree(self));

            // Found as a cmd.exe under the outer cmd, not by counting: a console cmd also gets a conhost.exe child, which would make up the numbers on its own.
            var grandchild = 0;
            Assert.True(SpinWait.SpinUntil(() => (grandchild = NativeMethods.GetProcessTree(child.Id).FirstOrDefault(pid => pid != child.Id && IsCmd(pid))) != 0, 5_000), "the inner cmd never started");

            var tree = NativeMethods.GetProcessTree(self);
            Assert.Contains(grandchild, tree);
            Assert.Contains(self, tree);
            // PID 4 is the Windows System process, which no test process descends from.
            Assert.DoesNotContain(4, tree);
        }
        finally
        {
            child.Kill(entireProcessTree: true);
        }

        // True if pid is a running cmd.exe; false once it has exited.
        static bool IsCmd(int pid)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return process.ProcessName == "cmd";
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }

    [Fact]
    public void EnsureForegroundOrThrow_WindowNeverBecomesForeground_ThrowsWindowActivationError()
    {
        // Not a real window, so it can never equal GetForegroundWindow()'s result.
        var bogusHandle = (IntPtr)0x7FFFFFFF;

        var ex = Assert.Throws<WindowActivationError>(() => NativeMethods.EnsureForegroundOrThrow(bogusHandle, timeoutMs: 50, pollIntervalMs: 10));

        Assert.Equal(bogusHandle, ex.WindowHandle);
    }
}
