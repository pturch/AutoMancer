// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.CommandLine;
using AutoMancer.Engine;
using AutoMancer.Engine.Core;

namespace AutoMancer.Cli.Commands;

// CLI command: snapshot the element tree and print it as an indented list.
internal static class TreeCommand
{
    // Builds the 'tree' sub-command with its argument and handler.
    internal static Command Build()
    {
        var depthOpt   = new Option<int?>("--depth") { Description = "Show at most this many levels below each root (0 = roots only); applied after --interactive-only." };
        var interactiveOpt = new Option<bool>("--interactive-only") { Description = "Keep only controls a user can act on (buttons, edits, list items, ...); their children move up to the nearest kept ancestor." };
        var scopeOpts  = new ScopeOptions();
        var pointOpts  = new PointOptions();

        var command = new Command("tree", "Snapshot the element tree and print it.");
        command.Add(depthOpt);
        command.Add(interactiveOpt);
        scopeOpts.AddTo(command);
        pointOpts.AddTo(command);
        command.SetAction((pr, token) => CliSession.RunAsync(pr, token, async ct =>
        {
            // Step 1: read and validate the filter options before touching the app.
            var depth       = pr.GetValue(depthOpt);
            var interactive = pr.GetValue(interactiveOpt);
            if (depth < 0)
                throw new ArgumentException("--depth must be 0 or greater.");
            var scope = scopeOpts.Parse(pr);

            var point = pointOpts.Parse(pr);

            // Step 2: attach to the target, or to the window at the point and note which element is there, then take the full snapshot; every filter below only trims it.
            App attached;
            string? markedId = null;
            if (point is { } at)
            {
                var window = PointOptions.WindowAt(at);
                markedId = (await Screen.ElementFromPointAsync(at.X, at.Y, ct))?.Id;
                attached = await CliSession.AttachAsync(window, ct);
            }
            else
            {
                attached = await CliSession.AttachAsync(CliSession.ResolveTarget(pr), ct);
            }
            await using var app = attached;
            IReadOnlyList<ElementSnapshot>? roots = await app.SnapshotAsync(ct);

            // Step 3: apply the filters in order: --within (start from one element), --interactive-only, then --depth.
            if (roots is not null && scope is not null)
            {
                var rootId = (await app.FindAsync(scope, ct)).Id;
                var found = roots.DescendantsAndSelf().FirstOrDefault(n => n.Id == rootId)
                    ?? throw new InvalidOperationException($"Element '{rootId}' resolved but is not in the tree snapshot.");
                roots = [found];
            }
            // Whether the pointed-at element is there to be marked before the filters below can hide it.
            var markable = markedId is not null && roots?.DescendantsAndSelf().Any(n => n.Id == markedId) == true;
            if (roots is not null && interactive)
                roots = [.. roots.SelectMany(KeepInteractive)];

            // Step 4: apply --depth while projecting to printable nodes, then render them or report the tree empty.
            var nodes = roots?.Select(r => TreeRenderer.Project(r, depth ?? int.MaxValue, markedId)).ToList() ?? [];
            var text = nodes.Count == 0 ? "(empty tree)" : TreeRenderer.Render(nodes);
            if (markable && !nodes.Any(TreeRenderer.HasMark))
                text += $"{Environment.NewLine}(the element at {point!.Value.X},{point.Value.Y} is hidden by the current filters)";
            return new CliResult(text, new { roots = nodes });
        }));
        return command;
    }

    // Control types treated as user-actionable by --interactive-only.
    private static readonly HashSet<string> InteractiveTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Button", "CheckBox", "ComboBox", "Edit", "Hyperlink", "ListItem", "MenuItem", "RadioButton",
        "Slider", "Spinner", "SplitButton", "TabItem", "TreeItem", "Document", "DataItem",
    };

    // Returns this node if interactive (with filtered children), else its filtered descendants hoisted in its place.
    internal static IEnumerable<ElementSnapshot> KeepInteractive(ElementSnapshot node)
    {
        var children = node.Children.SelectMany(KeepInteractive).ToList();
        if (node.ControlType is { } t && InteractiveTypes.Contains(t))
            return [node with { Children = children }];
        return children;
    }
}
