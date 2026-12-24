// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Tests.Commands;
using AutoMancer.Cli.Tui;
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Tests.Tui;

// Runs the TUI runner against a live GridHost with the pointer held over its checkbox: following, the fixed details rows, the suggested locator, search and the record log. Needs Windows and a free desktop, so it must not run alongside other live-UI projects.
[Trait("Category", "Integration")]
public sealed class TuiRunnerIntegrationTests(PointCommandIntegrationTests.GridHostAtPoint host) : IClassFixture<PointCommandIntegrationTests.GridHostAtPoint>
{
    // A tracker that keeps the pointer on the fixture's checkbox and uses the real screen lookups.
    private HoverTracker TrackerOnTheCheckbox()
    {
        var parts = host.Point.Split(',');
        var point = (int.Parse(parts[0]), int.Parse(parts[1]));
        return new HoverTracker(getCursor: () => point);
    }

    // Starts the runner on its own task with the given toggles.
    private Task Start(FakeTerminal terminal, bool details = false, bool suggest = false, string? record = null)
        => Task.Run(() => TuiRunner.RunAsync(TrackerOnTheCheckbox(), false, details, suggest, false, record, true, default, terminal));

    // Presses q and waits for the runner to finish.
    private static async Task QuitAsync(FakeTerminal terminal, Task run)
    {
        terminal.Press('q');
        await run.WaitAsync(TimeSpan.FromSeconds(15));
    }

    // Following selects the checkbox under the pointer and badges it as the pointer's element.
    [Fact]
    public async Task Following_SelectsAndBadgesTheElementUnderThePointer()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);

        var frame = await terminal.WaitForFrameAsync(f => f.Split('\n').Any(l => l.Contains("* ") && l.Contains("CheckBox") && l.Contains("pointer")));

        Assert.Contains("Path:", frame);
        Assert.Contains("loggingCheck", frame);
        await QuitAsync(terminal, run);
    }

    // An arrow key pauses following, and the details rows are all there at once, then fill with the element's values.
    [Fact]
    public async Task Details_ShowEveryRowThenFillThemIn()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("loggingCheck") && f.Contains("pointer"));

        terminal.Press('4');
        var rows = await terminal.WaitForFrameAsync(f => f.Contains("State:") && f.Contains("Supports:"));
        foreach (var row in new[] { "Value:", "State:", "Layout:", "Other:", "Process:", "Focus:", "Flags:", "Help:", "Status:" })
            Assert.Contains(row, rows);
        await terminal.WaitForFrameAsync(f => f.Contains("Toggle(ToggleState="));

        await QuitAsync(terminal, run);
    }

    // The suggested locator shows after the dwell once key 5 is on.
    [Fact]
    public async Task Suggest_ShowsTheLocatorOnceTheElementRests()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("loggingCheck") && f.Contains("pointer"));

        terminal.Press('5');

        await terminal.WaitForFrameAsync(f => f.Contains("--by id --value") && f.Contains("loggingCheck") && !f.Contains("waiting for the element"));
        await QuitAsync(terminal, run);
    }

    // A search selects its match, pauses following and says the locator was unique.
    [Fact]
    public async Task Search_SelectsTheMatchAndReportsItUnique()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("loggingCheck") && f.Contains("pointer"));

        terminal.Press('/');
        terminal.Type("id=loggingCheck");
        terminal.Press(ConsoleKey.Enter);

        var frame = await terminal.WaitForFrameAsync(f => f.Contains("unique match"));
        Assert.Contains("PAUSED", frame);
        await QuitAsync(terminal, run);
    }

    // An arrow key pauses following without losing the tree.
    [Fact]
    public async Task ArrowKey_PausesFollowingAndKeepsTheTree()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal);
        await terminal.WaitForFrameAsync(f => f.Contains("loggingCheck") && f.Contains("pointer"));

        terminal.Press(ConsoleKey.DownArrow);

        var frame = await terminal.WaitForFrameAsync(f => f.Contains("PAUSED"));
        Assert.Contains("CheckBox", frame);
        await QuitAsync(terminal, run);
    }

    // Pressing c once the locator has been suggested puts the --by/--value pair on the clipboard and says so.
    [Fact]
    public async Task Copy_PutsTheSuggestedLocatorOnTheClipboard()
    {
        var terminal = new FakeTerminal();
        var run = Start(terminal, suggest: true);
        await terminal.WaitForFrameAsync(f => f.Contains("--by id --value") && f.Contains("loggingCheck") && !f.Contains("waiting for the element"));

        terminal.Press('c');

        await terminal.WaitForFrameAsync(f => f.Contains("Copied: --by id"));
        Assert.StartsWith("--by id --value", await host.App.GetClipboardTextAsync());
        await QuitAsync(terminal, run);
    }

    // With a record path the settled element is appended to the log after the dwell.
    [Fact]
    public async Task Record_AppendsTheSettledElementToTheLog()
    {
        var path = Path.Combine(Path.GetTempPath(), $"automancer-tui-{Guid.NewGuid():N}.log");
        try
        {
            var terminal = new FakeTerminal();
            var run = Start(terminal, record: path);

            await FakeTerminal.WaitUntilAsync(() => File.Exists(path) && ReadWhileOpen(path).Contains("loggingCheck"));

            await QuitAsync(terminal, run);
        }
        finally { File.Delete(path); }
    }

    // Reads the log while the runner may still be appending to it.
    private static string ReadWhileOpen(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }
}
