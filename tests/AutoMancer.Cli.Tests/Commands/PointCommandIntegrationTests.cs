// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using System.Runtime.InteropServices;
using AutoMancer.Cli.Commands;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;

namespace AutoMancer.Cli.Tests.Commands;

// Runs find --at and tree --at end to end against a live GridHost: the right element comes back, the app is left running, and the saved target is untouched. Needs Windows and a free desktop, so it must not run alongside other live-UI projects.
[Trait("Category", "Integration")]
public sealed class PointCommandIntegrationTests(PointCommandIntegrationTests.GridHostAtPoint host) : IClassFixture<PointCommandIntegrationTests.GridHostAtPoint>
{
    // One launched GridHost for the class, in front, plus a screen point over its checkbox.
    public sealed class GridHostAtPoint : IAsyncLifetime
    {
        public App App { get; private set; } = null!;
        public string Point { get; private set; } = "";
        public Rect CheckboxRect { get; private set; }

        // Builds GridHost, launches it, waits until it is the window at a point over its checkbox, and kills it again if any of that fails (xunit skips DisposeAsync then).
        public async Task InitializeAsync()
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !File.Exists(Path.Combine(root.FullName, "AutoMancer.slnx")))
                root = root.Parent;
            var project = Path.Combine(root?.FullName ?? throw new InvalidOperationException("AutoMancer.slnx not found above the test output."), "fixtures", "GridHost");

            using var build = Process.Start(new ProcessStartInfo("dotnet", $"build \"{project}\"") { UseShellExecute = false, RedirectStandardOutput = true })!;
            var output = await build.StandardOutput.ReadToEndAsync();
            await build.WaitForExitAsync();
            if (build.ExitCode != 0)
                throw new InvalidOperationException($"Building GridHost failed:\n{output}");

            App = await App.LaunchAsync(Path.Combine(project, "bin", "Debug", "net10.0-windows10.0.22621.0", "GridHost.exe"));
            try
            {
                var rect = CheckboxRect = (await App.WithOptions(new AppOptions { ImplicitWaitMs = 5_000 }).FindAsync(Locator.ByAutomationId("loggingCheck"))).BoundingRect;
                var (x, y) = ((int)rect.X + 5, (int)(rect.Y + rect.Height / 2));
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (Screen.GetWindowAtPoint(x, y) != App.RootWindowHandle)
                {
                    if (DateTime.UtcNow > deadline)
                        throw new InvalidOperationException($"GridHost never became the window at {x},{y}; something else is covering it.");
                    SetForegroundWindow(App.RootWindowHandle);
                    await Task.Delay(50);
                }
                Point = $"{x},{y}";
            }
            catch
            {
                await App.KillAsync();
                await App.DisposeAsync();
                throw;
            }
        }

        // Kills the launched GridHost.
        public async Task DisposeAsync()
        {
            await App.KillAsync();
            await App.DisposeAsync();
        }
    }

    // find --at with every read turned on names the checkbox and its state, and neither leaves the app dead nor changes the saved target.
    [Fact]
    public async Task FindAt_WithDetailsAndSuggest_ReadsTheElementAndLeavesEverythingElseAlone()
    {
        var saved = SaveSomeTarget();

        var (stdout, stderr, exitCode) = await CliTestHelper.RunAppAsync("find", "--at", host.Point, "--details", "--suggest");

        Assert.True(exitCode == 0, stderr);
        Assert.Contains("loggingCheck", stdout);
        Assert.Contains("Toggle", stdout);
        Assert.Contains("Suggested", stdout);
        AssertAppAliveAndTargetUnchanged(saved);
    }

    // tree --at prints the window's tree with the marker on the checkbox, and likewise leaves the app and the saved target alone.
    [Fact]
    public async Task TreeAt_MarksTheElementAndLeavesEverythingElseAlone()
    {
        var saved = SaveSomeTarget();

        var (stdout, stderr, exitCode) = await CliTestHelper.RunAppAsync("tree", "--at", host.Point);

        Assert.True(exitCode == 0, stderr);
        Assert.Contains(">> CheckBox", stdout);
        AssertAppAliveAndTargetUnchanged(saved);
    }

    // inspect --overlay --at draws the frame around the checkbox without taking focus, and --duration ends the command and removes the frame.
    [Fact]
    public async Task InspectAt_OverlayWithDuration_FramesTheElementThenExitsAndRemovesTheFrame()
    {
        var saved = SaveSomeTarget();
        var foreground = GetForegroundWindow();
        var rect = host.CheckboxRect;
        var started = DateTime.UtcNow;

        var run = Task.Run(() => CliTestHelper.RunAppAsync("inspect", "--at", host.Point, "--overlay", "--duration", "2s"));
        var deadline = DateTime.UtcNow.AddSeconds(5);
        // The strips are created hidden at 0,0 and placed one at a time, so wait until all four sit where they should: top, bottom, left, right, 3px inside the checkbox.
        int x = (int)rect.X, y = (int)rect.Y, w = (int)rect.Width, h = (int)rect.Height;
        var expected = new[] { (x, y, w, 3), (x, y + h - 3, w, 3), (x, y + 3, 3, h - 6), (x + w - 3, y + 3, 3, h - 6) };
        List<(int X, int Y, int W, int H)> strips;
        while (!expected.All((strips = FrameStrips()).Contains))
        {
            Assert.True(DateTime.UtcNow < deadline, $"The frame never settled around the checkbox ({rect}); saw {string.Join(", ", strips)}.");
            await Task.Delay(10);
        }
        var foregroundWhileFramed = GetForegroundWindow();
        var (_, stderr, exitCode) = await run.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.True(exitCode == 0, stderr);
        Assert.Equal(foreground, foregroundWhileFramed);
        Assert.True(DateTime.UtcNow - started >= TimeSpan.FromSeconds(1.5), "It ended before --duration.");
        Assert.Empty(FrameStrips());
        AssertAppAliveAndTargetUnchanged(saved);
    }

    // inspect --details prints the pointed-at checkbox's value and pattern state, attaching to the window the pointer is over.
    [Fact]
    public async Task InspectAt_WithDetails_PrintsTheElementsPatternState()
    {
        InspectCommand.ForcePlainOutput = true;
        var makeTracker = InspectCommand.TrackerFactory;
        // Console.Out can't be read back while the command runs, so a writer the test can poll replaces it once the command has started.
        var output = new StringWriter();
        InspectCommand.TrackerFactory = pinned => { Console.SetOut(output); return makeTracker(pinned); };
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var run = Task.Run(() => CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), cts.Token, "--at", host.Point, "--details"));
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!output.ToString().Contains("Toggle (ToggleState="))
            {
                Assert.True(DateTime.UtcNow < deadline, "inspect --details never printed the Toggle pattern.");
                await Task.Delay(20);
            }
            cts.Cancel();
            var (_, stderr, exitCode) = await run;

            Assert.True(exitCode == 0, stderr);
            Assert.Contains("loggingCheck", output.ToString());
            Assert.Contains("Pattern:      Toggle (ToggleState=", output.ToString());
        }
        finally
        {
            InspectCommand.ForcePlainOutput = false;
            InspectCommand.TrackerFactory = makeTracker;
        }
    }

    // The bounds of every highlight strip window on the desktop right now.
    private static List<(int X, int Y, int W, int H)> FrameStrips()
    {
        var found = new List<(int, int, int, int)>();
        for (var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "AutoMancerOverlayStrip", null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "AutoMancerOverlayStrip", null))
        {
            NativeMethods.GetWindowRect(h, out var r);
            var box = r.ToRect();
            found.Add(((int)box.X, (int)box.Y, (int)box.Width, (int)box.Height));
        }
        return found;
    }

    // Saves a current target other than GridHost (this test process) so any change --at makes to it shows up.
    private static CliTarget SaveSomeTarget()
    {
        var target = CliTarget.ForProcess(Environment.ProcessId);
        CliState.Save(new CliStateData { Target = target });
        return target;
    }

    // Fails if GridHost has exited, or the saved target is no longer the one SaveSomeTarget wrote.
    private void AssertAppAliveAndTargetUnchanged(CliTarget saved)
    {
        Assert.False(Process.GetProcessById(host.App.ProcessId).HasExited);
        Assert.Equal(saved, CliState.Load().Target);
    }

    // Win32 SetForegroundWindow: brings the GridHost window to the front.
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    // Win32 GetForegroundWindow: shows whether the overlay took focus.
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    // Win32 FindWindowEx: walks the overlay strip windows by class name.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);

}
