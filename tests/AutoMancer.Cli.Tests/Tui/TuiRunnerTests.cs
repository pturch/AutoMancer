// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Tui;
using AutoMancer.Engine.Core;
using Spectre.Console;

namespace AutoMancer.Cli.Tests.Tui;

// Drives the TUI runner with queued keys and a fake terminal, against a tracker that never sees a window: the key loop, drawing, the status messages and clean-up, with no live UI.
public sealed class TuiRunnerTests
{
    // A tracker that polls quickly and never finds a window, so the tree stays empty.
    private static HoverTracker EmptyTracker() => new(getCursor: () => (0, 0), getWindow: (_, _) => null, delay: ct => Task.Delay(10, ct));

    // Starts the runner on its own task; noColor starts it in the mono styles.
    private static Task Start(FakeTerminal terminal, CancellationToken ct = default, bool noColor = false, HoverTracker? tracker = null)
        => Task.Run(() => TuiRunner.RunAsync(tracker ?? EmptyTracker(), false, false, false, false, null, noColor, ct, terminal));

    // Presses q and waits for the runner to finish.
    private static async Task QuitAsync(FakeTerminal terminal, Task run)
    {
        terminal.Press('q');
        await run.WaitAsync(TimeSpan.FromSeconds(15));
    }

    // The first frame carries the title and the empty-tree note, and the screen is entered once.
    [Fact]
    public async Task FirstFrame_ShowsTitleAndEmptyTree()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);

        var frame = await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        Assert.Contains("(no tree yet", frame);
        Assert.Equal(1, terminal.Entered);
        await QuitAsync(terminal, run);
    }

    // q and Esc both end the loop and leave the terminal exactly once.
    [Theory]
    [InlineData('q')]
    [InlineData('\u001b')]
    public async Task QuitKeys_EndTheLoopAndRestoreTheTerminal(char key)
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        if (key == 'q') terminal.Press('q'); else terminal.Press(ConsoleKey.Escape);
        await run.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(1, terminal.Exited);
    }

    // Cancelling the token ends the loop without a key, and the terminal is still restored.
    [Fact]
    public async Task Cancellation_EndsTheLoopAndRestoresTheTerminal()
    {
        var terminal = new FakeTerminal();
        using var cts = new CancellationTokenSource();
        var run = Start(terminal, cts.Token);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(1, terminal.Exited);
    }

    // A tracker that throws surfaces its error from the runner, and the terminal is still restored.
    [Fact]
    public async Task TrackerFailure_Propagates_AndRestoresTheTerminal()
    {
        var terminal = new FakeTerminal();
        var broken = new HoverTracker(getCursor: () => throw new InvalidOperationException("boom"), delay: ct => Task.Delay(10, ct));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(terminal, tracker: broken).WaitAsync(TimeSpan.FromSeconds(15)));

        Assert.Equal("boom", error.Message);
        Assert.Equal(1, terminal.Exited);
    }

    // Key 1 pauses following and pressing it again resumes, and the header says which.
    [Fact]
    public async Task FollowKey_PausesAndResumes()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("FOLLOWING"));

        terminal.Press('1');
        await terminal.WaitForFrameAsync(f => f.Contains("PAUSED") && !f.Contains("FOLLOWING"));
        terminal.Press('1');
        await terminal.WaitForFrameAsync(f => f.Contains("FOLLOWING"));

        await QuitAsync(terminal, run);
    }

    // The help screen opens on ? and any key closes it.
    [Fact]
    public async Task HelpKey_OpensAndAnyKeyCloses()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        terminal.Press('?');
        await terminal.WaitForFrameAsync(f => f.Contains("Press any key to close."));
        terminal.Press('x');
        await terminal.WaitForFrameAsync(f => !f.Contains("Press any key to close."));

        await QuitAsync(terminal, run);
    }

    // Key 3 turns the record chip on and off.
    [Fact]
    public async Task RecordKey_TogglesTheChip()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("[3] Record off"));

        terminal.Press('3');
        await terminal.WaitForFrameAsync(f => f.Contains("[3] Record ON"));
        terminal.Press('3');
        await terminal.WaitForFrameAsync(f => f.Contains("[3] Record off"));

        await QuitAsync(terminal, run);
    }

    // --no-color starts with colours off and key 6 turns them on and back off on the terminal.
    [Fact]
    public async Task ColourKey_SwitchesTheTerminalsColours()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal, noColor: true);
        await FakeTerminal.WaitUntilAsync(() => terminal.Entered == 1);
        Assert.Equal(ColorSystem.NoColors, terminal.Colours);

        terminal.Press('6');
        await FakeTerminal.WaitUntilAsync(() => terminal.Colours == ColorSystem.TrueColor);
        terminal.Press('6');
        await FakeTerminal.WaitUntilAsync(() => terminal.Colours == ColorSystem.NoColors);

        await QuitAsync(terminal, run);
    }

    // A resize clears the screen and draws again.
    [Fact]
    public async Task Resize_ClearsAndRedraws()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));
        var (clears, frames) = (terminal.Clears, terminal.Frames);

        terminal.Width = 90;
        await FakeTerminal.WaitUntilAsync(() => terminal.Clears > clears && terminal.Frames > frames);

        await QuitAsync(terminal, run);
    }

    // With no tree to search, a well-formed search says so in the status bar instead of failing.
    [Fact]
    public async Task Search_WithNoTree_SaysSo()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        terminal.Press('/');
        terminal.Type("id=saveButton");
        terminal.Press(ConsoleKey.Enter);

        await terminal.WaitForFrameAsync(f => f.Contains("Nothing to search yet"));
        await QuitAsync(terminal, run);
    }

    // A search without strategy=value, or with an unknown strategy, is explained in the status bar.
    [Theory]
    [InlineData("saveButton", "Search takes strategy=value")]
    [InlineData("nope=1", "Unknown strategy")]
    public async Task Search_Malformed_ExplainsWhatIsWrong(string query, string expected)
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        terminal.Press('/');
        terminal.Type(query);
        terminal.Press(ConsoleKey.Enter);

        await terminal.WaitForFrameAsync(f => f.Contains(expected));
        await QuitAsync(terminal, run);
    }

    // Copy and screenshot with nothing selected say so instead of doing anything.
    [Theory]
    [InlineData('c', "Nothing to copy yet")]
    [InlineData('s', "Nothing selected to screenshot.")]
    public async Task CopyAndScreenshot_WithNothingSelected_SayNothingHappened(char key, string expected)
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("AUTOMANCER"));

        terminal.Press(key);

        await terminal.WaitForFrameAsync(f => f.Contains(expected));
        await QuitAsync(terminal, run);
    }

    // A log that can't be written to says so in the status bar, since nothing else would report it, and the TUI keeps running.
    [Fact]
    public async Task Record_LogCantBeWritten_SaysSo()
    {
        var terminal = new FakeTerminal();
        var tracker = new HoverTracker(getCursor: () => (0, 0), getWindow: (_, _) => 10, getProcessId: _ => 1,
            resolveElement: (_, _, _) => Task.FromResult<ElementHandle?>(new("a", "uia3", new object())), delay: ct => Task.Delay(10, ct));
        // A folder can't be appended to as a file.
        var run = Task.Run(() => TuiRunner.RunAsync(tracker, false, false, false, false, Path.GetTempPath(), false, default, terminal));

        await terminal.WaitForFrameAsync(f => f.Contains("Can't write the log"));
        await QuitAsync(terminal, run);
    }
}
