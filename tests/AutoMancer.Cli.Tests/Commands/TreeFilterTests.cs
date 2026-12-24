// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Tests.Commands;

// Tests the tree command's filtering, truncation and marking of nodes.
public sealed class TreeFilterTests
{
    // Builds a snapshot node with the given control type and children.
    private static ElementSnapshot Node(string id, string type, params ElementSnapshot[] children)
        => new(id, id, null, null, type, default, children);

    // Non-interactive containers vanish and their interactive descendants move up to the nearest kept ancestor.
    [Fact]
    public void KeepInteractive_HoistsChildrenOfDroppedNodes()
    {
        var tree = Node("win", "Window", Node("pane", "Pane", Node("ok", "Button"), Node("grp", "Group", Node("box", "Edit"))));

        var kept = TreeCommand.KeepInteractive(tree).ToList();

        Assert.Equal(["ok", "box"], kept.Select(n => n.Id));
    }

    // Projection keeps the requested number of levels below the node and drops the rest.
    [Fact]
    public void Project_LimitsDepth()
    {
        var tree = Node("a", "Window", Node("b", "Pane", Node("c", "Button")));

        Assert.Empty(TreeRenderer.Project(tree, 0).Children);
        Assert.Empty(TreeRenderer.Project(tree, 1).Children.Single().Children);
        Assert.Single(TreeRenderer.Project(tree, 2).Children.Single().Children);
    }

    // Only a node that actually lost children is flagged, so a real leaf at the limit stays unmarked.
    [Fact]
    public void Project_FlagsOnlyCutBranches()
    {
        var tree = Node("a", "Window", Node("b", "Pane", Node("c", "Button")), Node("leaf", "Button"));

        var cut = TreeRenderer.Project(tree, 1);

        Assert.False(cut.Truncated);
        Assert.True(cut.Children[0].Truncated);
        Assert.False(cut.Children[1].Truncated);
        Assert.True(TreeRenderer.Project(tree, 0).Truncated);
    }

    // A branch whose children --interactive-only already removed isn't reported as cut by --depth.
    [Fact]
    public void Project_AfterInteractiveFilter_FlagsOnlyKeptChildren()
    {
        var tree = Node("list", "ListItem", Node("text", "Text"));

        var kept = TreeCommand.KeepInteractive(tree).Single();

        Assert.False(TreeRenderer.Project(kept, 0).Truncated);
    }

    // The text shows an ellipsis one level under the cut node.
    [Fact]
    public void Render_MarksCutBranchWithEllipsis()
    {
        var tree = Node("a", "Window", Node("b", "Pane", Node("c", "Button")));

        var text = TreeRenderer.Render([TreeRenderer.Project(tree, 1)]);

        Assert.Equal(["Window  \"a\"", "  Pane  \"b\"", "    …"], text.ReplaceLineEndings("\n").Split('\n'));
    }

    // JSON carries "truncated" only on cut nodes; an uncut tree serializes without the property at all.
    [Fact]
    public void Json_CarriesTruncatedOnlyOnCutNodes()
    {
        var tree = Node("a", "Window", Node("b", "Pane"));

        Assert.Contains("\"Truncated\":true", System.Text.Json.JsonSerializer.Serialize(TreeRenderer.Project(tree, 0)));
        Assert.DoesNotContain("Truncated", System.Text.Json.JsonSerializer.Serialize(TreeRenderer.Project(tree, int.MaxValue)));
    }

    // The mark lands on exactly the matching node, in text and in JSON.
    [Fact]
    public void Project_MarksOnlyTheMatchingNode()
    {
        var tree = Node("a", "Window", Node("b", "Pane"), Node("c", "Button"));

        var projected = TreeRenderer.Project(tree, int.MaxValue, "c");

        Assert.Contains("  >> Button", TreeRenderer.Render([projected]));
        Assert.False(projected.Marked || projected.Children[0].Marked);
        Assert.True(projected.Children[1].Marked);
    }

    // A mark below the depth limit is absent from what prints, which is what triggers the "hidden by filters" note.
    [Fact]
    public void HasMark_FalseWhenDepthCutsTheMarkedNode()
    {
        var tree = Node("a", "Window", Node("b", "Button"));

        Assert.True(TreeRenderer.HasMark(TreeRenderer.Project(tree, 1, "b")));
        Assert.False(TreeRenderer.HasMark(TreeRenderer.Project(tree, 0, "b")));
    }

    // Bad filter arguments are rejected as usage errors before attaching to the target process.
    [Theory]
    [InlineData("--depth", "-1")]
    [InlineData("--within-by", "name")]
    [InlineData("--within-value", "x")]
    public async Task Tree_BadFilterArgs_AreUsageErrors(string option, string value)
    {
        var (_, _, exitCode) = await CliTestHelper.RunAsync(TreeCommand.Build(), [.. CliTestHelper.Self, option, value]);

        Assert.Equal(CliExitCode.Usage, exitCode);
    }
}
