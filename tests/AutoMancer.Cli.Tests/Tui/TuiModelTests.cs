// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;
using AutoMancer.Cli.Tui;
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Tests.Tui;

// Tests the TUI's state machine with no console and no live window.
public sealed class TuiModelTests
{
    // A node with the given children; the id doubles as the name.
    private static TreeNode Node(string id, params TreeNode[] children)
        => new(id, id, null, null, "Button", new Rect(0, 0, 1, 1), children);

    // root > (a > (a1, a2), b); only the root starts expanded.
    private static TuiModel Sample()
    {
        var model = new TuiModel();
        model.ReplaceSnapshot([Node("root", Node("a", Node("a1"), Node("a2")), Node("b"))]);
        return model;
    }

    // A key press with no modifiers.
    private static ConsoleKeyInfo Key(ConsoleKey key, char c = '\0') => new(c, key, false, false, false);

    // A digit or letter key.
    private static ConsoleKeyInfo Char(char c) => Key(c is >= '0' and <= '9' ? ConsoleKey.D0 + (c - '0') : ConsoleKey.A, c);

    // The ids of the rows in view.
    private static string[] Visible(TuiModel m) => [.. m.VisibleNodes().Select(r => r.Node.Id)];

    // A fresh tree opens its roots and selects the first one.
    [Fact]
    public void ReplaceSnapshot_OpensRootsAndSelectsFirst()
    {
        var m = Sample();

        Assert.Equal(["root", "a", "b"], Visible(m));
        Assert.Equal("root", m.SelectedId);
    }

    // Down and up skip the children of a collapsed node.
    [Fact]
    public void UpDown_SkipHiddenNodes()
    {
        var m = Sample();
        m.HandleKey(Key(ConsoleKey.DownArrow));
        m.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.Equal("b", m.SelectedId);

        m.HandleKey(Key(ConsoleKey.UpArrow));
        Assert.Equal("a", m.SelectedId);
    }

    // Moving past either end stays put.
    [Fact]
    public void UpDown_StopAtTheEnds()
    {
        var m = Sample();
        m.HandleKey(Key(ConsoleKey.UpArrow));
        Assert.Equal("root", m.SelectedId);
        for (var i = 0; i < 9; i++) m.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.Equal("b", m.SelectedId);
    }

    // Right expands a collapsed node, then selects its first child; a leaf selects nothing new.
    [Fact]
    public void Right_ExpandsThenDescends_AndLeafDoesNothing()
    {
        var m = Sample();
        m.SelectById("a");
        m.HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal(["root", "a", "a1", "a2", "b"], Visible(m));
        Assert.Equal("a", m.SelectedId);

        m.HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal("a1", m.SelectedId);
        m.HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal("a1", m.SelectedId);
    }

    // Left collapses an expanded node, then moves to the parent; a leaf or collapsed node goes straight to its parent.
    [Fact]
    public void Left_CollapsesThenSelectsParent()
    {
        var m = Sample();
        m.SelectById("a1");
        m.HandleKey(Key(ConsoleKey.LeftArrow));
        Assert.Equal("a", m.SelectedId);

        m.HandleKey(Key(ConsoleKey.LeftArrow));
        Assert.Equal("a", m.SelectedId);
        Assert.Equal(["root", "a", "b"], Visible(m));

        m.HandleKey(Key(ConsoleKey.LeftArrow));
        Assert.Equal("root", m.SelectedId);
    }

    // Left on a root with nothing above it stays put.
    [Fact]
    public void Left_OnARootCollapsesThenStays()
    {
        var m = Sample();
        m.HandleKey(Key(ConsoleKey.LeftArrow));
        m.HandleKey(Key(ConsoleKey.LeftArrow));

        Assert.Equal("root", m.SelectedId);
        Assert.Equal(["root"], Visible(m));
    }

    // Every arrow turns following off and only 1 turns it back on.
    [Theory]
    [InlineData(ConsoleKey.UpArrow)]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.LeftArrow)]
    [InlineData(ConsoleKey.RightArrow)]
    public void AnyArrow_TurnsFollowingOff_AndOnlyOneTurnsItBackOn(ConsoleKey arrow)
    {
        var m = Sample();
        Assert.True(m.Following);

        m.HandleKey(Key(arrow));
        Assert.False(m.Following);
        m.HandleKey(Char('2'));
        m.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.False(m.Following);

        Assert.Equal(TuiEffect.FollowToggled, m.HandleKey(Char('1')));
        Assert.True(m.Following);
    }

    // SelectById opens every ancestor so the node is in view, and reports an unknown id.
    [Fact]
    public void SelectById_ExpandsAncestors()
    {
        var m = Sample();

        Assert.True(m.SelectById("a2"));
        Assert.Equal(["root", "a", "a1", "a2", "b"], Visible(m));
        Assert.Equal("a2", m.SelectedId);
        Assert.False(m.SelectById("nope"));
        Assert.Equal("a2", m.SelectedId);
    }

    // A new snapshot with the same ids keeps the selection and what was expanded.
    [Fact]
    public void ReplaceSnapshot_KeepsSurvivingSelectionAndExpansion()
    {
        var m = Sample();
        m.SelectById("a2");

        m.ReplaceSnapshot([Node("root", Node("a", Node("a1"), Node("a2")), Node("b"), Node("c"))]);

        Assert.Equal("a2", m.SelectedId);
        Assert.Equal(["root", "a", "a1", "a2", "b", "c"], Visible(m));
    }

    // When the selected node is gone the selection falls back to the first root.
    [Fact]
    public void ReplaceSnapshot_FallsBackToRootWhenSelectionIsGone()
    {
        var m = Sample();
        m.SelectById("a2");

        m.ReplaceSnapshot([Node("other", Node("x"))]);

        Assert.Equal("other", m.SelectedId);
        Assert.Equal(["other", "x"], Visible(m));
    }

    // Keys 2 to 6 each flip only their own flag and name their effect.
    [Theory]
    [InlineData('2', 2)]
    [InlineData('3', 3)]
    [InlineData('4', 4)]
    [InlineData('5', 4)]
    [InlineData('6', 5)]
    public void NumberKeys_FlipOnlyTheirOwnFlag(char key, int expected)
    {
        var m = new TuiModel();
        bool[] Flags() => [m.Following, m.OverlayOn, m.RecordingOn, m.DetailsOpen, m.SuggestOn, m.ColourOn];
        var before = Flags();

        Assert.Equal((TuiEffect)expected, m.HandleKey(Char(key)));
        var after = Flags();
        Assert.Equal(1, before.Zip(after).Count(p => p.First != p.Second));

        m.HandleKey(Char(key));
        Assert.Equal(before, Flags());
    }

    // The suggestion is shown only for the node it was computed for, so moving the selection hides it until it is recomputed.
    [Fact]
    public void Suggestion_ShowsOnlyForTheNodeItBelongsTo()
    {
        var m = Sample();
        m.HandleKey(Char('5'));
        Assert.Null(m.SuggestionText);

        m.SetExtras("root", null, "--by id --value \"x\"");
        Assert.NotNull(m.SuggestionText);

        m.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.Null(m.SuggestionText);
    }

    // The help screen opens on ? and any key closes it without doing anything else.
    [Fact]
    public void Help_OpensOnQuestionMarkAndAnyKeyCloses()
    {
        var m = Sample();

        m.HandleKey(Char('?'));
        Assert.True(m.HelpOpen);
        Assert.Equal(TuiEffect.None, m.HandleKey(Char('q')));
        Assert.False(m.HelpOpen);
        Assert.True(m.Following);
    }

    // Copying needs a suggestion for the selected node; without one it explains how to get one.
    [Fact]
    public void CopyKey_NeedsASuggestionForTheSelectedNode()
    {
        var m = Sample();

        Assert.Equal(TuiEffect.None, m.HandleKey(Char('c')));
        Assert.Contains("turn on 5", m.Message);

        m.SetExtras("root", null, "Suggested: ...", "--by id --value \"x\"");
        Assert.Equal(TuiEffect.CopyLocator, m.HandleKey(Char('c')));
        Assert.Null(m.Message);

        m.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.Equal(TuiEffect.None, m.HandleKey(Char('c')));
    }

    // The node count, window title and selection path come from the current tree.
    [Fact]
    public void TreeFacts_CountTitleAndPath()
    {
        var m = Sample();
        m.SelectById("a2");

        Assert.Equal(5, m.NodeCount);
        Assert.Equal("root", m.WindowTitle);
        Assert.Equal(["root", "a", "a2"], m.SelectedPath.Select(n => n.Id));
    }

    // A search's matches select the first one that is in the tree and report whether it was unique.
    [Fact]
    public void SetMatches_SelectsTheFirstMatchInTheTreeAndSummarises()
    {
        var m = Sample();

        Assert.True(m.SetMatches("name=a", ["missing", "a1"]));
        Assert.Equal("a1", m.SelectedId);
        Assert.True(m.MatchIsAmbiguous);
        Assert.Contains("match 2 of 2", m.MatchSummary);

        Assert.True(m.SetMatches("id=b", ["b"]));
        Assert.Equal("id=b: unique match", m.MatchSummary);
        Assert.False(m.MatchIsAmbiguous);
        Assert.False(m.SetMatches("id=x", ["nope"]));
    }

    // n and N step through the matches, wrap round, and pause following.
    [Fact]
    public void StepKeys_WalkTheMatchesAndWrap()
    {
        var m = Sample();
        m.SetMatches("class=x", ["a1", "a2", "b"]);

        m.HandleKey(Char('n'));
        Assert.Equal("a2", m.SelectedId);
        Assert.False(m.Following);
        m.HandleKey(Char('n'));
        m.HandleKey(Char('n'));
        Assert.Equal("a1", m.SelectedId);
        m.HandleKey(Char('N'));
        Assert.Equal("b", m.SelectedId);
        Assert.Contains("match 3 of 3", m.MatchSummary);
    }

    // Stepping with no search, or with a single match, explains itself and moves nothing.
    [Fact]
    public void StepKeys_WithoutSeveralMatches_SayWhy()
    {
        var m = Sample();

        m.HandleKey(Char('n'));
        Assert.Contains("Search with /", m.Message);

        m.SetMatches("id=b", ["b"]);
        m.HandleKey(Char('n'));
        Assert.Contains("Only one match", m.Message);
        Assert.Equal("b", m.SelectedId);
    }

    // The summary disappears once the selection moves off the matches.
    [Fact]
    public void MatchSummary_OnlyWhileTheSelectionIsAMatch()
    {
        var m = Sample();
        m.SetMatches("id=b", ["b"]);
        Assert.NotNull(m.MatchSummary);

        m.HandleKey(Key(ConsoleKey.UpArrow));

        Assert.Null(m.MatchSummary);
    }

    // S asks for a screenshot of the selected node.
    [Fact]
    public void ScreenshotKey_NeedsASelection()
    {
        Assert.Equal(TuiEffect.Screenshot, Sample().HandleKey(Char('s')));

        var empty = new TuiModel();
        Assert.Equal(TuiEffect.None, empty.HandleKey(Char('s')));
        Assert.Contains("Nothing selected", empty.Message);
    }

    // Q, Esc and Ctrl+C quit.
    [Fact]
    public void QuitKeys_Quit()
    {
        var m = Sample();

        Assert.Equal(TuiEffect.Quit, m.HandleKey(Char('q')));
        Assert.Equal(TuiEffect.Quit, m.HandleKey(Key(ConsoleKey.Escape)));
        Assert.Equal(TuiEffect.Quit, m.HandleKey(new ConsoleKeyInfo('\u0003', ConsoleKey.C, false, false, true)));
    }

    // A key the TUI doesn't know changes nothing.
    [Fact]
    public void UnknownKey_IsANoOp()
    {
        var m = Sample();

        Assert.Equal(TuiEffect.None, m.HandleKey(Char('x')));
        Assert.True(m.Following);
        Assert.Equal("root", m.SelectedId);
    }

    // The prompt collects text, treats digits and q as text, and Enter hands the query back as a Search effect.
    [Fact]
    public void Search_PromptCollectsTextAndSubmits()
    {
        var m = Sample();
        m.HandleKey(Char('/'));
        Assert.Equal("", m.SearchText);

        foreach (var c in "id=q5") m.HandleKey(Char(c));
        m.HandleKey(Key(ConsoleKey.Backspace));
        m.HandleKey(Char('4'));
        Assert.Equal("id=q4", m.SearchText);
        Assert.False(m.OverlayOn);
        Assert.True(m.Following);

        Assert.Equal(TuiEffect.Search, m.HandleKey(Key(ConsoleKey.Enter)));
        Assert.Equal("id=q4", m.PendingSearch);
        Assert.Null(m.SearchText);
    }

    // Esc leaves the prompt without quitting, and an empty Enter searches for nothing.
    [Fact]
    public void Search_EscCancelsAndEmptyEnterIsANoOp()
    {
        var m = Sample();
        m.HandleKey(Char('/'));
        Assert.Equal(TuiEffect.None, m.HandleKey(Key(ConsoleKey.Escape)));
        Assert.Null(m.SearchText);

        m.HandleKey(Char('/'));
        Assert.Equal(TuiEffect.None, m.HandleKey(Key(ConsoleKey.Enter)));
    }
}
