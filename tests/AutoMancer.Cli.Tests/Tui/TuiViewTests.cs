// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;
using AutoMancer.Cli.Tui;
using AutoMancer.Engine.Core;
using Spectre.Console;
using TreeNode = AutoMancer.Cli.Commands.TreeNode;

namespace AutoMancer.Cli.Tests.Tui;

// Renders the TUI into a fixed-size in-memory console and checks what is on screen.
public sealed class TuiViewTests
{
    // A node with the given children.
    private static TreeNode Node(string id, string? aid = null, params TreeNode[] children)
        => new(id, id, aid, null, "Button", new Rect(1, 2, 30, 40), children);

    // The model's view as text, with no colour codes, in a console of the given size.
    private static string Render(TuiModel model, int width = 100, int height = 24, bool unicode = true)
    {
        var writer = new StringWriter();
        // Without the default enrichers, since under CI (GITHUB_ACTIONS) Spectre turns colour codes back on whatever the settings say.
        var console = AnsiConsole.Create(new AnsiConsoleSettings { Ansi = AnsiSupport.No, ColorSystem = ColorSystemSupport.NoColors, Out = new AnsiConsoleOutput(writer), Interactive = InteractionSupport.No, Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false } });
        console.Profile.Width = width;
        console.Profile.Height = height;
        console.Profile.Capabilities.Unicode = unicode;
        console.Write(TuiView.Build(model, width, height, unicode));
        return writer.ToString();
    }

    // The lines of the output, trailing blanks removed.
    private static string[] LinesOf(string text) => [.. text.Split('\n').Select(l => l.TrimEnd('\r'))];

    // A small tree with the root open and the selection on the root.
    private static TuiModel Sample()
    {
        var model = new TuiModel();
        model.ReplaceSnapshot([Node("root", "rootId", Node("kid", "kidId", Node("deep")), Node("sibling"))]);
        return model;
    }

    // The selected row, the pointer marker and the expand/collapse glyphs all appear as text.
    [Fact]
    public void Render_ShowsSelectionPointerAndGlyphs()
    {
        var model = Sample();
        model.SelectById("kid");
        model.CursorId = "sibling";

        var rows = LinesOf(Render(model));

        Assert.Contains(rows, r => r.Contains("* ") && r.Contains("+ Button  \"kid\"  [kidId]"));
        Assert.Contains(rows, r => r.Contains("\"sibling\"") && r.Contains("◀ pointer"));
        Assert.Contains(rows, r => r.Contains("- Button  \"root\"  [rootId]"));
    }

    // Opening the selected node swaps the glyph and shows its children.
    [Fact]
    public void Render_ExpandedNodeShowsItsChildren()
    {
        var model = Sample();
        model.SelectById("deep");

        var text = Render(model);

        Assert.Contains("- Button  \"kid\"", text);
        Assert.Contains("\"deep\"", text);
    }

    // The status bar spells out every toggle and the legend lists every key.
    [Fact]
    public void Render_StatusBarAndLegend()
    {
        var model = Sample();
        model.OverlayOn = true;
        model.RecordingOn = true;
        model.RecordPath = "session.log";

        var text = Render(model, width: 120);

        Assert.Contains("[1] Follow ON", text);
        Assert.Contains("[2] Frame ON", text);
        Assert.Contains("[3] Record ON", text);
        Assert.Contains("Recording to session.log", text);
        Assert.Contains("[4] Details off", text);
        Assert.Contains("[5] Suggest off", text);
        Assert.Contains("[6] Colour ON", text);
        Assert.Contains("[q] quit", text);
        Assert.Contains("[s] screenshot", text);
    }

    // The details and suggestion blocks appear only while switched on, with a placeholder until they are read.
    [Fact]
    public void Render_DetailsAndSuggestionOnlyWhenOn()
    {
        var model = Sample();
        Assert.DoesNotContain("Value:", Render(model));
        Assert.DoesNotContain("Suggested:", Render(model));

        model.DetailsOpen = true;
        model.SuggestOn = true;
        var skeleton = Render(model, width: 160, height: 60);
        foreach (var row in new[] { "Value:", "State:", "Layout:", "Other:", "Process:", "Help:", "Status:", "Supports:" })
            Assert.Contains(row, skeleton);
        Assert.Contains("Suggested:    (waiting for the element to rest)", Render(model, width: 160));

        model.SetExtras("root", "Value:        hello", "Suggested:    --by id --value \"rootId\"");
        var text = Render(model, width: 160);
        Assert.Contains("Value:        hello", text);
        Assert.Contains("--by id --value \"rootId\"", text);
    }

    // The search prompt replaces the legend while it is open.
    [Fact]
    public void Render_SearchPromptShowsTypedText()
    {
        var model = Sample();
        model.HandleKey(new ConsoleKeyInfo('/', ConsoleKey.Oem2, false, false, false));
        foreach (var c in "id=abc") model.HandleKey(new ConsoleKeyInfo(c, ConsoleKey.A, false, false, false));

        var text = Render(model);

        Assert.Contains("id=abc_", text);
        Assert.DoesNotContain("Recording to", text);
    }

    // Brackets and newlines in element text are drawn as given, never read as markup.
    [Fact]
    public void Render_ElementTextIsNeverMarkup()
    {
        var model = new TuiModel();
        model.ReplaceSnapshot([new TreeNode("r", "a [b] [/] line\nbreak", "[red]id[/]", null, "Edit", new Rect(0, 0, 1, 1), [])]);

        var text = Render(model);

        Assert.Contains("a [b] [/] line break", text);
        Assert.Contains("[[red]id[/]]", text);
    }

    // A tree taller than the pane scrolls so the selected row is always on screen.
    [Fact]
    public void Render_TallTreeScrollsToTheSelection()
    {
        var kids = Enumerable.Range(0, 100).Select(i => Node($"item{i}")).ToArray();
        var model = new TuiModel();
        model.ReplaceSnapshot([Node("root", null, kids)]);
        model.SelectById("item80");

        var rows = LinesOf(Render(model, height: 20));

        Assert.Equal(20, rows.Count(r => r.Length > 0));
        Assert.Contains(rows, r => r.Contains("* ") && r.Contains("\"item80\""));
        Assert.DoesNotContain(rows, r => r.Contains("\"item0\""));
    }

    // The first row is the AutoMancer title, on both the main screen and the help screen.
    [Fact]
    public void Render_ShowsTheAutoMancerTitle()
    {
        var model = Sample();
        Assert.Contains("AUTOMANCER", LinesOf(Render(model))[0]);

        model.HandleKey(new ConsoleKeyInfo('?', ConsoleKey.Oem2, true, false, false));
        Assert.Contains("AUTOMANCER", LinesOf(Render(model))[0]);
    }

    // The tree header says whether the selection follows the pointer or is paused, and which window and how many nodes.
    [Fact]
    public void Render_HeaderShowsModeWindowAndSize()
    {
        var model = Sample();
        Assert.Contains("FOLLOWING the pointer", Render(model));
        Assert.Contains("(4 nodes) root", Render(model));

        model.Following = false;
        model.Busy = "reading tree";

        var text = Render(model);
        Assert.Contains("PAUSED", text);
        Assert.DoesNotContain("FOLLOWING", text);
        Assert.Contains("reading tree...", text);
    }

    // The properties pane starts with the path from the window down to the selected node.
    [Fact]
    public void Render_ShowsABreadcrumbToTheSelection()
    {
        var model = Sample();
        model.SelectById("deep");

        Assert.Contains("Path:         root > kid > deep", Render(model, width: 160));
    }

    // A long breadcrumb keeps its end, so the selected node is always visible.
    [Fact]
    public void Render_LongBreadcrumbKeepsTheSelectedEnd()
    {
        var model = new TuiModel();
        var node = Node("leaf");
        for (var i = 0; i < 12; i++) node = Node($"level-number-{i}", null, node);
        model.ReplaceSnapshot([node]);
        model.SelectById("leaf");

        var text = Render(model, width: 100);

        Assert.Contains("> leaf", text);
    }

    // Problems, confirmations and the search hint each appear in the status bar.
    [Fact]
    public void Render_StatusRowShowsProblemsConfirmationsAndSearchHint()
    {
        var model = Sample();
        model.Message = "No element matches id=nope";
        Assert.Contains("No element matches id=nope", Render(model));

        model.Message = null;
        model.Info = "Copied: --by id --value \"x\"";
        Assert.Contains("Copied:", Render(model));

        model.HandleKey(new ConsoleKeyInfo('/', ConsoleKey.Oem2, false, false, false));
        var text = Render(model, width: 140);
        Assert.Contains("id=saveButton", text);
        Assert.Contains("xpath", text);
    }

    // After a search the status bar says whether the locator was unique or how many it matched.
    [Fact]
    public void Render_StatusRowShowsTheMatchCount()
    {
        var model = Sample();
        model.SetMatches("class=x", ["kid", "sibling"]);
        Assert.Contains("class=x: match 1 of 2, so not unique", Render(model, width: 140));

        model.SetMatches("id=rootId", ["root"]);
        Assert.Contains("id=rootId: unique match", Render(model, width: 140));
    }

    // The help screen lists the keys and the markers, replacing the panes.
    [Fact]
    public void Render_HelpScreenReplacesThePanes()
    {
        var model = Sample();
        model.HandleKey(new ConsoleKeyInfo('?', ConsoleKey.Oem2, true, false, false));

        var text = Render(model, width: 140);

        Assert.Contains("copy the suggested locator", text);
        Assert.Contains("save a screenshot", text);
        Assert.Contains("n / N", text);
        Assert.Contains("the element under the mouse", text);
        Assert.DoesNotContain("Properties", text);
    }

    // The view as the raw escape codes a real terminal would get.
    private static string RenderAnsi(TuiModel model, bool colour)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings { Ansi = AnsiSupport.Yes, ColorSystem = ColorSystemSupport.TrueColor, Out = new AnsiConsoleOutput(writer), Interactive = InteractionSupport.No, Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false } });
        console.Profile.Width = 120;
        console.Profile.Height = 24;
        model.ColourOn = colour;
        console.Write(TuiView.Build(model, 120, 24, true));
        return writer.ToString();
    }

    // Matches an escape sequence that sets a foreground or background colour.
    private static readonly System.Text.RegularExpressions.Regex ColourCode = new(@"\u001b\[[\d;]*(?<![\d])(38|48|3[0-7]|4[0-7]|9[0-7]|10[0-7])(?![\d])[\d;]*m");

    // The coloured view sets colours, and the mono view sets none yet still marks the selected row and lit chips with inverse.
    [Fact]
    public void Render_MonoPaletteUsesNoColourButStillInverts()
    {
        var model = Sample();
        model.OverlayOn = true;

        var coloured = RenderAnsi(model, colour: true);
        var mono = RenderAnsi(model, colour: false);

        Assert.Matches(ColourCode, coloured);
        Assert.DoesNotMatch(ColourCode, mono);
        Assert.Matches(new System.Text.RegularExpressions.Regex(@"\u001b\[[\d;]*(?<![\d])7(?![\d])[\d;]*m"), mono);
    }

    // On a narrow screen the chips drop their names so they stay on one row.
    [Fact]
    public void Render_NarrowStatusBarKeepsChipsOnOneRow()
    {
        var model = Sample();

        var text = Render(model, width: 70);

        Assert.Contains("[1]ON", text);
        Assert.Contains("[6]ON", text);
        Assert.Contains("[q] quit", text);
    }

    // The cursor sits on the selected row's marker, so a reader that follows the cursor follows the selection.
    [Fact]
    public void Caret_SitsOnTheSelectedRow()
    {
        var model = Sample();
        model.SelectById("kid");
        var rows = LinesOf(Render(model));

        var (x, y) = TuiView.Caret(model, 100, 24);

        Assert.Equal('*', rows[y][x]);
    }

    // On a scrolled tree the cursor still lands on the selected row.
    [Fact]
    public void Caret_FollowsTheSelectionWhenScrolled()
    {
        var kids = Enumerable.Range(0, 100).Select(i => Node($"item{i}")).ToArray();
        var model = new TuiModel();
        model.ReplaceSnapshot([Node("root", null, kids)]);
        model.SelectById("item80");
        var rows = LinesOf(Render(model, height: 20));

        var (x, y) = TuiView.Caret(model, 100, 20);

        Assert.Equal('*', rows[y][x]);
    }

    // While searching the cursor is at the end of the typed text.
    [Fact]
    public void Caret_IsAtTheEndOfTheSearchText()
    {
        var model = Sample();
        model.HandleKey(new ConsoleKeyInfo('/', ConsoleKey.Oem2, false, false, false));
        foreach (var c in "id=ab") model.HandleKey(new ConsoleKeyInfo(c, ConsoleKey.A, false, false, false));
        var rows = LinesOf(Render(model));

        var (x, y) = TuiView.Caret(model, 100, 24);

        Assert.StartsWith("Search: id=ab_", rows[y][2..]);
        Assert.Equal('_', rows[y][x]);
    }

    // On a narrow screen the legend keeps quit and help and drops the lowest-priority keys; on a wide one it shows them all.
    [Fact]
    public void Render_LegendDropsItemsFromTheRightWhenNarrow()
    {
        var narrow = Render(Sample(), width: 60);
        Assert.Contains("[q] quit", narrow);
        Assert.Contains("[?] help", narrow);
        Assert.DoesNotContain("[c] copy locator", narrow);
        Assert.DoesNotContain("[s] screenshot", narrow);
        Assert.Contains("[arrows] move", narrow);

        var wide = Render(Sample(), width: 140);
        Assert.Contains("[s] screenshot", wide);
        Assert.Contains("[c] copy locator", wide);
        Assert.Contains("[arrows] move", wide);
    }

    // Every line fits the width, and nothing is drawn with escape codes.
    [Fact]
    public void Render_FitsTheWidthWithoutEscapeCodes()
    {
        var model = Sample();
        model.SelectById("kid");

        var rows = LinesOf(Render(model, width: 60, height: 16));

        Assert.All(rows, r => Assert.True(r.Length <= 60));
        Assert.False(string.Join("", rows).Contains('\u001b'));
    }

    // Without Unicode the borders are plain ASCII.
    [Fact]
    public void Render_AsciiBordersWithoutUnicode()
    {
        var text = Render(Sample(), unicode: false);

        Assert.Contains("+---", text);
        Assert.DoesNotContain("╭", text);
    }

    // The window keeps the selection inside it and never runs off either end.
    [Theory]
    [InlineData(0, 100, 10, 0)]
    [InlineData(50, 100, 10, 45)]
    [InlineData(99, 100, 10, 90)]
    [InlineData(3, 4, 10, 0)]
    public void Window_KeepsTheSelectionInView(int selected, int total, int rows, int expectedStart)
    {
        var (start, count) = TuiView.Window(selected, total, rows);

        Assert.Equal(expectedStart, start);
        Assert.InRange(selected, start, start + count - 1);
    }
}
