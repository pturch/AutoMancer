// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Text;
using System.Text.Json.Serialization;
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Commands;

// One node of the tree as the CLI prints it: an ElementSnapshot plus where --depth cut it.
internal sealed record TreeNode(string Id, string? Name, string? AutomationId, string? ClassName, string? ControlType, Rect BoundingRect, IReadOnlyList<TreeNode> Children)
{
    // Left out of the JSON when false, so its presence always means there is more below.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Truncated { get; init; }

    // True on the element --at pointed to.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Marked { get; init; }
}

// Turns engine snapshots into printable nodes and renders them as an indented list.
internal static class TreeRenderer
{
    // Copies the node down to remaining levels below it, flagging a node whose children were cut off and the one whose id is markedId.
    internal static TreeNode Project(ElementSnapshot node, int remaining, string? markedId = null)
        => new(node.Id, node.Name, node.AutomationId, node.ClassName, node.ControlType, node.BoundingRect,
            remaining == 0 ? [] : [.. node.Children.Select(c => Project(c, remaining - 1, markedId))])
        {
            Truncated = remaining == 0 && node.Children.Count > 0,
            Marked = node.Id == markedId,
        };

    // Renders the roots and their descendants with depth-based indentation.
    internal static string Render(IEnumerable<TreeNode> roots)
    {
        var sb = new StringBuilder();
        foreach (var root in roots)
            Print(sb, root, 0);
        return sb.ToString().TrimEnd();
    }

    // True if this node or any printed descendant carries the mark.
    internal static bool HasMark(TreeNode node) => node.Marked || node.Children.Any(HasMark);

    // Prints one node and its children, with an ellipsis line where children were cut off.
    private static void Print(StringBuilder sb, TreeNode node, int depth)
    {
        var indent = new string(' ', depth * 2);
        var type   = node.ControlType ?? node.ClassName ?? "?";
        var name   = node.Name is { Length: > 0 } n ? $"\"{n}\"" : "(no name)";
        var aid    = node.AutomationId is { Length: > 0 } a ? $"  [{a}]" : string.Empty;
        sb.AppendLine($"{indent}{(node.Marked ? ">> " : "")}{type}  {name}{aid}");
        if (node.Truncated)
            sb.AppendLine($"{indent}  …");
        foreach (var child in node.Children)
            Print(sb, child, depth + 1);
    }
}
