// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;
using AutoMancer.Engine;
using AutoMancer.Engine.Actions;
using System.Globalization;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Diagnostics;

namespace AutoMancer.Cli.Tests.Commands;

// Tests inspect's argument handling, plain output and dwell logic against a fake tracker, with no live desktop and no real 300ms waits.
public sealed class InspectCommandTests : IDisposable
{
    private readonly Func<(int X, int Y)?, HoverTracker> _factory = InspectCommand.TrackerFactory;
    private readonly string _recordPath = Path.Combine(Path.GetTempPath(), $"inspect-{Guid.NewGuid():N}.log");

    // Puts the command's test seams back and removes the record file.
    public void Dispose()
    {
        InspectCommand.TrackerFactory = _factory;
        InspectCommand.DwellDelay = null;
        InspectCommand.ForcePlainOutput = false;
        // The writer can still hold the file for a moment after its last line is readable; a stray temp file is harmless.
        try { File.Delete(_recordPath); } catch (IOException) { }
    }

    // A handle shaped like one UIA returned; the id doubles as the name.
    private static ElementHandle Handle(string id)
        => new(id, "test", new object()) { Name = id, AutomationId = $"auto{id}", ControlType = "Button", BoundingRect = new Rect(1, 2, 3, 4) };

    // Points the command at a tracker that visits the given elements (null for empty desktop), runs beforeEnd after the last one, then cancels the run.
    private (CancellationTokenSource Cts, Func<(int X, int Y)?, HoverTracker> Factory) Script(Func<Task> beforeEnd, params string?[] ids)
    {
        var cts = new CancellationTokenSource();
        var index = 0;
        HoverTracker Make((int X, int Y)? _) => new(
            getCursor: () => (index, 0),
            getWindow: (_, _) => 10,
            getProcessId: _ => 1,
            resolveElement: (x, _, _) => Task.FromResult(ids[x] is { } id ? Handle(id) : null),
            delay: async _ =>
            {
                if (++index < ids.Length) return;
                await beforeEnd();
                cts.Cancel();
            });
        return (cts, Make);
    }

    // The record file's lines, readable while the command may still be appending to it; empty if it doesn't exist yet.
    private string[] ReadRecord()
    {
        if (!File.Exists(_recordPath)) return [];
        using var reader = new StreamReader(new FileStream(_recordPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
    }

    // Polls until the condition holds, failing the test after five seconds rather than hanging.
    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the command's output.");
            await Task.Delay(10);
        }
    }

    // --json is refused: inspect streams for people.
    [Fact]
    public async Task Inspect_Json_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--json");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("find --at", stderr);
    }

    // --pid is refused: inspect follows the pointer and has no target.
    [Fact]
    public async Task Inspect_Pid_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--pid", "1");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("no target", stderr);
    }

    // --tui refuses redirected streams, which the test run always has.
    [Fact]
    public async Task Inspect_Tui_RedirectedOutput_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--tui");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("--tui needs an interactive terminal", stderr);
    }

    // --tui is open-ended, so a duration makes no sense.
    [Fact]
    public async Task Inspect_Tui_WithDuration_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--tui", "--overlay", "--at", "1,1", "--duration", "2s");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("drop --duration", stderr);
    }

    // --tui is for people, so --json is refused as it is for plain inspect.
    [Fact]
    public async Task Inspect_Tui_WithJson_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--tui", "--json");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("find --at", stderr);
    }

    // --tui follows the pointer, so --pid is refused as it is for plain inspect.
    [Fact]
    public async Task Inspect_Tui_WithPid_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--tui", "--pid", "1");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("no target", stderr);
    }

    // --no-color only means something to the TUI, so on its own it is refused.
    [Fact]
    public async Task Inspect_NoColor_WithoutTui_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--no-color");

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("only applies to --tui", stderr);
    }

    // A malformed --at is a usage error before the loop starts.
    [Fact]
    public async Task Inspect_MalformedAt_IsUsageError()
    {
        var (_, _, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--at", "foo");

        Assert.Equal(CliExitCode.Usage, exit);
    }

    // --record pointed at a folder is a usage error before the loop starts.
    [Fact]
    public async Task Inspect_RecordToAFolder_IsUsageError()
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), "--record", Path.GetTempPath());

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("--record can't write", stderr);
    }

    // --duration without --at, or without --overlay, is a usage error before anything starts.
    [Theory]
    [InlineData("--overlay", "--duration", "2s")]
    [InlineData("--at", "5,5", "--duration", "2s")]
    public async Task Inspect_DurationWithoutAtAndOverlay_IsUsageError(params string[] args)
    {
        var (_, stderr, exit) = await CliTestHelper.RunAsync(InspectCommand.Build(), args);

        Assert.Equal(CliExitCode.Usage, exit);
        Assert.Contains("--duration is only valid alongside --overlay and --at.", stderr);
    }

    // Durations read as seconds, milliseconds or minutes, and anything else is a usage error.
    [Theory]
    [InlineData("2s", 2000)]
    [InlineData("500ms", 500)]
    [InlineData("1m", 60000)]
    [InlineData("1.5", 1500)]
    public void ParseDuration_ReadsTheUnits(string text, double milliseconds)
        => Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), InspectCommand.ParseDuration(text));

    // A zero, negative or unreadable duration is rejected.
    [Theory]
    [InlineData("0s")]
    [InlineData("-2s")]
    [InlineData("soon")]
    [InlineData("")]
    public void ParseDuration_RejectsBadValues(string text)
        => Assert.Throws<ArgumentException>(() => InspectCommand.ParseDuration(text));

    // --at mouse follows the pointer like bare inspect, and says it was unnecessary.
    [Fact]
    public async Task Inspect_AtMouse_FollowsTheMouseWithANote()
    {
        (int X, int Y)? seen = (-1, -1);
        var (cts, make) = Script(() => Task.CompletedTask, "a");
        InspectCommand.TrackerFactory = pinned => { seen = pinned; return make(pinned); };
        InspectCommand.ForcePlainOutput = true;

        var (_, stderr, exit) = await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), cts.Token, "--at", "mouse");

        Assert.Equal(0, exit);
        Assert.Null(seen);
        Assert.Contains("--at mouse is the default", stderr);
    }

    // Forced plain output prints one line per change and never clears the screen.
    [Fact]
    public async Task Inspect_ForcedPlainOutput_PrintsLineFormatInsteadOfRedrawing()
    {
        var (cts, make) = Script(() => Task.CompletedTask, "a", "b", null);
        InspectCommand.TrackerFactory = make;
        InspectCommand.ForcePlainOutput = true;

        var (stdout, _, exit) = await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), cts.Token);

        Assert.Equal(0, exit);
        Assert.Equal(
            ["Button  \"a\"  [autoa]  1, 2, 3x4", "Button  \"b\"  [autob]  1, 2, 3x4", "(nothing under the cursor)"],
            stdout.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    // --details adds the value line and one line per pattern, through the formatter find also uses.
    [Fact]
    public void Inspect_Details_AddsValueAndPatternLines()
    {
        var text = DetailFormatter.Details("hello", [new PatternDetail("Toggle", [new("ToggleState", "On")])]);

        Assert.Contains("Value:        hello", text);
        Assert.Contains("Pattern:      Toggle (ToggleState=On)", text);
    }

    // The identity, focus, flag and supported-pattern lines appear when the properties are known, and parts that aren't reported are left out.
    [Fact]
    public void Details_WithProperties_AddsIdentityFocusFlagsAndSupportedPatterns()
    {
        var props = new ElementProperties(4321, 0x1A2B, "WPF", "button", false, true, "S", null, "Saves the file", null, false, true, true, "None", ["Invoke", "Toggle"]);

        var text = DetailFormatter.Details("v", [], properties: props);

        Assert.Contains("Process:      pid 4321  hwnd 0x1A2B  framework WPF", text);
        Assert.Contains("Focus:        focusable yes, has focus no, access key S", text);
        Assert.Contains("Flags:        type \"button\", content yes, control yes", text);
        Assert.DoesNotContain("orientation", text);
        Assert.DoesNotContain("password", text);
        Assert.Contains("Help:         Saves the file", text);
        Assert.DoesNotContain("Status:", text);
        Assert.Contains("Supports:     Invoke, Toggle", text);
    }

    // Without properties the details block is exactly what it was before.
    [Fact]
    public void Details_WithoutProperties_HasOnlyValueAndPatterns()
    {
        var lines = DetailFormatter.Details("v", []).Split(Environment.NewLine);

        Assert.Equal(["Value:        v", "Pattern:      (none)"], lines);
    }

    // The fixed layout lists every row whether or not the element has anything there, so it is the same height before and after the read.
    [Fact]
    public void FixedDetails_ListsEveryRowBlankOrFilled()
    {
        var props = new ElementProperties(4321, 0, "WPF", null, false, true, null, null, null, null, false, true, true, "None", ["Toggle"]);
        PatternDetail[] patterns = [new("Toggle", [new("ToggleState", "On")])];

        var unread = DetailFormatter.FixedDetails(null, null, null, null).Split(Environment.NewLine);
        var read = DetailFormatter.FixedDetails("v", patterns, 200, props).Split(Environment.NewLine);

        Assert.Equal(unread.Length, read.Length);
        Assert.Equal(10, read.Length);
        Assert.Equal("Value:        ", unread[0]);
        Assert.Contains("State:        Toggle(ToggleState=On)", read);
        Assert.Contains("Layout:       ", read);
        Assert.Contains("Other:        ", read);
        Assert.Contains("Help:         ", read);
        Assert.Contains("Supports:     Toggle", read);
    }

    // A long multi-line value is squeezed onto one line and cut, so a document can't flood the live display.
    [Fact]
    public void Details_WithMaxValue_CompactsAndCutsALongValue()
    {
        var longValue = string.Join("\n\n", Enumerable.Repeat("line of text", 100));

        var line = DetailFormatter.Details(longValue, [], maxValue: 50).Split(Environment.NewLine)[0];

        Assert.Equal("Value:        " + string.Join(" ", Enumerable.Repeat("line of text", 4))[..50] + "…", line);
        Assert.Contains(longValue, DetailFormatter.Details(longValue, []));
    }

    // Records only elements the pointer rested on: sweeping across controls writes nothing.
    [Fact]
    public async Task Inspect_Record_QuickPassThrough_ProducesNoEntry()
    {
        var gate = new TaskCompletionSource();
        var dwelled = new List<string>();
        var recorder = new DwellRecorder((el, _) => { dwelled.Add(el.Id); return Task.CompletedTask; }, CancellationToken.None, ct => gate.Task.WaitAsync(ct));

        var tasks = new[] { recorder.Changed(Handle("a")), recorder.Changed(Handle("b")), recorder.Changed(null) };
        gate.SetResult();
        await Task.WhenAll(tasks);

        Assert.Empty(dwelled);
    }

    // Only the element the pointer finally rests on is written, once.
    [Fact]
    public async Task Inspect_Record_SustainedDwell_ProducesOneEntry()
    {
        var gate = new TaskCompletionSource();
        var dwelled = new List<string>();
        var recorder = new DwellRecorder((el, _) => { dwelled.Add(el.Id); return Task.CompletedTask; }, CancellationToken.None, ct => gate.Task.WaitAsync(ct));

        var tasks = new[] { recorder.Changed(Handle("a")), recorder.Changed(Handle("b")) };
        gate.SetResult();
        await Task.WhenAll(tasks);

        Assert.Equal(["b"], dwelled);
    }

    // The write runs on the command's own token, not the dwell's, so a later hover can't cancel it.
    [Fact]
    public async Task Inspect_Record_WriteUsesTheLifetimeToken()
    {
        using var lifetime = new CancellationTokenSource();
        CancellationToken seen = default;
        var recorder = new DwellRecorder((_, ct) => { seen = ct; return Task.CompletedTask; }, lifetime.Token, _ => Task.CompletedTask);

        await recorder.Changed(Handle("a"));

        Assert.Equal(lifetime.Token, seen);
    }

    // A tracker stepped by hand: Step(n) moves the fake pointer to element "e{n}" and returns once the tracker has reported it.
    private sealed class SteppedTracker : IAsyncDisposable
    {
        private readonly SemaphoreSlim _tick = new(0), _seen = new(0);
        private readonly CancellationTokenSource _cts = new();
        private Task _run = Task.CompletedTask;
        private int _x;

        // Builds the tracker without starting it, so a recorder can subscribe before the first report.
        internal SteppedTracker()
        {
            Tracker = new HoverTracker(() => (_x, 0), (_, _) => (IntPtr)1, _ => -1, (x, _, _) => Task.FromResult<ElementHandle?>(Handle($"e{x}")), ct => _tick.WaitAsync(ct));
            Tracker.ElementChanged += _ => _seen.Release();
        }

        internal HoverTracker Tracker { get; }

        // Starts the tracker and waits for its first report, "e0".
        internal Task BeginAsync()
        {
            _run = Tracker.RunAsync(_cts.Token);
            return _seen.WaitAsync();
        }

        // Moves the pointer to element n and waits until the tracker reports it.
        internal async Task StepAsync(int n)
        {
            _x = n;
            _tick.Release();
            await _seen.WaitAsync();
        }

        // Stops the tracker.
        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            await _run;
        }
    }

    // A recorder that dwells on whatever the gate lets through and notes each element it wrote.
    private static DwellRecorder GatedRecorder(TaskCompletionSource gate, List<string> dwelled, SemaphoreSlim written)
        => new((el, _) => { dwelled.Add(el.Id); written.Release(); return Task.CompletedTask; }, CancellationToken.None, ct => gate.Task.WaitAsync(ct));

    // A stopped recorder writes nothing, however long the pointer rests.
    [Fact]
    public async Task DwellRecorder_StartStop_NothingWrittenWhileStopped()
    {
        var gate = new TaskCompletionSource();
        var dwelled = new List<string>();
        var recorder = GatedRecorder(gate, dwelled, new SemaphoreSlim(0));
        await using var stepped = new SteppedTracker();
        recorder.Start(stepped.Tracker);
        recorder.Stop();

        await stepped.BeginAsync();
        await stepped.StepAsync(1);
        gate.SetResult();
        await Task.Delay(50);

        Assert.Empty(dwelled);
    }

    // A dwell still waiting when Stop runs is dropped, and Start resumes recording afterwards.
    [Fact]
    public async Task DwellRecorder_StartStop_StopDropsPendingDwellAndStartResumes()
    {
        var gate = new TaskCompletionSource();
        var dwelled = new List<string>();
        var written = new SemaphoreSlim(0);
        var recorder = GatedRecorder(gate, dwelled, written);
        await using var stepped = new SteppedTracker();
        recorder.Start(stepped.Tracker);
        await stepped.BeginAsync();
        recorder.Stop();
        gate.SetResult();
        await stepped.StepAsync(1);

        recorder.Start(stepped.Tracker);
        await stepped.StepAsync(2);
        await written.WaitAsync();

        Assert.Equal(["e2"], dwelled);
    }

    // Starting twice subscribes once, so one dwell is one entry.
    [Fact]
    public async Task DwellRecorder_Start_Twice_RecordsOnce()
    {
        var gate = new TaskCompletionSource();
        var dwelled = new List<string>();
        var written = new SemaphoreSlim(0);
        var recorder = GatedRecorder(gate, dwelled, written);
        await using var stepped = new SteppedTracker();
        recorder.Start(stepped.Tracker);
        recorder.Start(stepped.Tracker);
        await stepped.BeginAsync();
        gate.SetResult();
        await written.WaitAsync();
        await Task.Delay(50);

        Assert.Equal(["e0"], dwelled);
    }

    // Each session appends to the same file, never truncating it.
    [Fact]
    public async Task Inspect_Record_AppendsAcrossSessions()
    {
        InspectCommand.ForcePlainOutput = true;
        InspectCommand.DwellDelay = _ => Task.CompletedTask;
        foreach (var (id, expected) in new[] { ("a", 1), ("b", 2) })
        {
            var (cts, make) = Script(() => WaitForAsync(() => ReadRecord().Length >= expected), id);
            InspectCommand.TrackerFactory = make;
            await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), cts.Token, "--record", _recordPath);
        }

        var lines = ReadRecord();
        Assert.Equal(2, lines.Length);
        Assert.Contains("\"a\"", lines[0]);
        Assert.Contains("\"b\"", lines[1]);
    }

    // --suggest does nothing while the pointer keeps moving and acts only once it rests; here the rest finds no window, which it reports.
    [Fact]
    public async Task Inspect_Suggest_RunsOnlyAfterDwell()
    {
        InspectCommand.ForcePlainOutput = true;

        InspectCommand.DwellDelay = ct => Task.Delay(Timeout.Infinite, ct);
        var (sweepCts, sweep) = Script(() => Task.CompletedTask, "a", "b", "c");
        InspectCommand.TrackerFactory = sweep;
        var (swept, _, _) = await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), sweepCts.Token, "--suggest");

        InspectCommand.DwellDelay = _ => Task.CompletedTask;
        var (restCts, rest) = Script(() => WaitForAsync(() => Console.Out.ToString()!.Contains("(window closed)")), "a");
        InspectCommand.TrackerFactory = rest;
        var (rested, _, _) = await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), restCts.Token, "--suggest");

        Assert.DoesNotContain("window closed", swept);
        Assert.Contains("(window closed)", rested);
    }

    // A TextWriter whose every write fails, standing in for a console that went away.
    private sealed class BrokenWriter : TextWriter
    {
        // The encoding is never used; nothing is ever written.
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        // Fails the write.
        public override void Write(char value) => throw new IOException("console gone");

        // Fails the write.
        public override void Write(string? value) => throw new IOException("console gone");

        // Fails the write.
        public override void WriteLine(string? value) => throw new IOException("console gone");
    }

    // A failure while printing stops the tracker and fails the command with the error, instead of freezing the output until Ctrl+C.
    [Fact]
    public async Task Inspect_DisplayFails_StopsTheCommandAndReportsTheError()
    {
        InspectCommand.ForcePlainOutput = true;
        InspectCommand.TrackerFactory = _ =>
        {
            Console.SetOut(new BrokenWriter());
            return new HoverTracker(getCursor: () => (0, 0), getWindow: (_, _) => 10, getProcessId: _ => 1,
                resolveElement: (_, _, _) => Task.FromResult<ElementHandle?>(Handle("a")), delay: ct => Task.Delay(Timeout.Infinite, ct));
        };
        using var safety = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var (_, stderr, exit) = await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), safety.Token);

        Assert.False(safety.IsCancellationRequested, "The tracker was left running after the display failed.");
        Assert.Equal(CliExitCode.Error, exit);
        Assert.Contains("console gone", stderr);
    }

    // A record file that can't be written to after the start is reported on stderr, and the command carries on.
    [Fact]
    public async Task Inspect_RecordWriteFails_IsReportedAndTheCommandContinues()
    {
        InspectCommand.ForcePlainOutput = true;
        FileStream? lockFile = null;
        // Takes the file exclusively the moment the first dwell completes, so its append fails.
        InspectCommand.DwellDelay = _ =>
        {
            lockFile ??= new FileStream(_recordPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return Task.CompletedTask;
        };
        // Console.Error can't be read back while the command runs, so the test swaps in a writer it can poll.
        var errors = new StringWriter();
        var (cts, make) = Script(() => WaitForAsync(() => errors.ToString().Contains("could not record")), "a");
        InspectCommand.TrackerFactory = pinned => { Console.SetError(errors); return make(pinned); };
        try
        {
            var (_, _, exit) = await CliTestHelper.RunUntilCancelledAsync(InspectCommand.Build(), cts.Token, "--record", _recordPath);

            Assert.Equal(0, exit);
            Assert.Contains("could not record or suggest", errors.ToString());
        }
        finally { lockFile?.Dispose(); }
    }

    // A change that lands after Stop starts no dwell, and Start makes the recorder live again.
    [Fact]
    public async Task DwellRecorder_ChangedAfterStop_StartsNoDwell()
    {
        var dwelled = new List<string>();
        var recorder = new DwellRecorder((el, _) => { dwelled.Add(el.Id); return Task.CompletedTask; }, CancellationToken.None, _ => Task.CompletedTask);
        await using var stepped = new SteppedTracker();
        recorder.Start(stepped.Tracker);
        recorder.Stop();

        await recorder.Changed(Handle("late"));

        Assert.Empty(dwelled);
        recorder.Start(stepped.Tracker);
        await recorder.Changed(Handle("again"));
        Assert.Equal(["again"], dwelled);
    }

    // Changes from one thread racing Stop and Start from another never throw, and nothing is left running afterwards.
    [Fact]
    public async Task DwellRecorder_ChangedRacingStopAndStart_NeverThrows()
    {
        var recorder = new DwellRecorder((_, _) => Task.CompletedTask, CancellationToken.None, ct => Task.Delay(1, ct));
        await using var stepped = new SteppedTracker();
        var element = Handle("a");

        var changes = Task.Run(() => { for (var i = 0; i < 2000; i++) _ = recorder.Changed(element); });
        var toggles = Task.Run(() => { for (var i = 0; i < 2000; i++) { recorder.Start(stepped.Tracker); recorder.Stop(); } });

        await Task.WhenAll(changes, toggles).WaitAsync(TimeSpan.FromSeconds(30));
    }

    // Quotes in a suggested value, and backslashes before them or at the end, are escaped so the pair pastes back as the same value.
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("Say \"Hi\"", "Say \\\"Hi\\\"")]
    [InlineData("C:\\dir\\", "C:\\dir\\\\")]
    [InlineData("a\\\"b", "a\\\\\\\"b")]
    public void Pair_EscapesQuotesAndTrailingBackslashes(string value, string escaped)
        => Assert.Equal($"--by name --value \"{escaped}\"", DetailFormatter.Pair(new LocatorSuggestion(Locator.ByName(value), true)));

    // Numbers print the same in the fixed details block whatever the machine's culture, matching the plain details.
    [Fact]
    public void FixedDetails_FormatsNumbersInvariantly()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var text = DetailFormatter.FixedDetails("v", [new PatternDetail("RangeValue", [new("Value", 12.5)])], 200, null);

            Assert.Contains("RangeValue(Value=12.5)", text);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }
}
