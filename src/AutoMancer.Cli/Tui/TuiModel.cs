// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;

namespace AutoMancer.Cli.Tui;

// What the runner must do after a key, beyond the state the model has already changed itself.
internal enum TuiEffect { None, FollowToggled, OverlayToggled, RecordingToggled, ExtrasWanted, ColourToggled, CopyLocator, Screenshot, Search, Quit }

// One row of the visible tree: a node and how deep it sits.
internal readonly record struct VisibleNode(TreeNode Node, int Depth);

// All the inspect TUI's behavior with no console: the tree, selection, expansion, toggles and the search prompt.
internal sealed class TuiModel
{
    private readonly HashSet<string> _expanded = [];
    private (string Id, string? Details, string? Suggestion, string? Pair)? _extras;

    // The current window's element tree.
    public IReadOnlyList<TreeNode> Roots { get; private set; } = [];

    // The highlighted node, or null while there is no tree.
    public string? SelectedId { get; private set; }

    // The element the pointer is over right now, which the tree marks with ">>".
    public string? CursorId { get; set; }

    // True while the selection follows the pointer; any arrow key turns it off and only key 1 turns it back on.
    public bool Following { get; set; } = true;

    // True while the highlight frame is shown (key 2).
    public bool OverlayOn { get; set; }

    // True while settled elements are being written to the log (key 3).
    public bool RecordingOn { get; set; }

    // True while the pattern-details block is open (key 4).
    public bool DetailsOpen { get; set; }

    // True while the suggested locator is shown (key 5).
    public bool SuggestOn { get; set; }

    // True while colours are drawn (key 6); off draws with inverse and bold only.
    public bool ColourOn { get; set; } = true;

    // Where key 3 writes, shown in the status bar.
    public string RecordPath { get; set; } = "";

    // The text typed so far while the search prompt is open, else null.
    public string? SearchText { get; private set; }

    // The query the last Enter in the prompt asked for, read when the Search effect comes back.
    public string? PendingSearch { get; private set; }

    // A one-line problem shown in red in the status bar until the next key (a bad search, say).
    public string? Message { get; set; }

    // A one-line confirmation shown in green in the status bar until the next key (a copied locator, say).
    public string? Info { get; set; }

    // What the tree pane is busy reading ("reading tree"), or null when idle.
    public string? Busy { get; set; }

    // The ids the last search matched, in tree order, for stepping with n and N.
    public IReadOnlyList<string> Matches { get; private set; } = [];

    // The query that produced Matches.
    public string? MatchQuery { get; private set; }

    // "unique match" or "match 2 of 3", while the selection is one of the last search's matches; null otherwise.
    public string? MatchSummary => MatchQuery is { } q && SelectedId is { } id && Matches.ToList().IndexOf(id) is var at and >= 0
        ? Matches.Count == 1 ? $"{q}: unique match" : $"{q}: match {at + 1} of {Matches.Count}, so not unique (n next, N previous)"
        : null;

    // True when the last search matched more than one element.
    public bool MatchIsAmbiguous => Matches.Count > 1;

    // True while the help screen replaces the panes; any key closes it.
    public bool HelpOpen { get; private set; }

    // How many nodes the current tree has.
    public int NodeCount => Roots.SelectMany(All).Count();

    // The first root's name, which for a window tree is the window's title.
    public string? WindowTitle => Roots.Count > 0 ? Roots[0].Name : null;

    // The nodes from a root down to the selection, for the breadcrumb.
    public IReadOnlyList<TreeNode> SelectedPath => SelectedId is null ? [] : PathTo(SelectedId) ?? [];

    // The suggested locator as a --by/--value pair, once computed for the selected node.
    public string? SuggestedPair => _extras is { } e && e.Id == SelectedId ? e.Pair : null;

    // The selected node, if any.
    public TreeNode? SelectedNode => SelectedId is null ? null : Find(SelectedId);

    // The details text for the selected node, once it has been read.
    public string? DetailsText => _extras is { } e && e.Id == SelectedId ? e.Details : null;

    // The suggested-locator text for the selected node, once it has been computed.
    public string? SuggestionText => _extras is { } e && e.Id == SelectedId ? e.Suggestion : null;

    // Stores what the deeper reads found for one node, keeping an earlier read of the same node for any part left null; shown only while that node stays selected.
    public void SetExtras(string id, string? details, string? suggestion, string? pair = null)
        => _extras = _extras is { } old && old.Id == id ? (id, details ?? old.Details, suggestion ?? old.Suggestion, pair ?? old.Pair) : (id, details, suggestion, pair);

    // Every node in view, depth-first, skipping the descendants of collapsed nodes.
    public List<VisibleNode> VisibleNodes()
    {
        var rows = new List<VisibleNode>();
        foreach (var root in Roots)
            Walk(root, 0);
        return rows;

        // Adds the node, then its children when it is expanded.
        void Walk(TreeNode node, int depth)
        {
            rows.Add(new(node, depth));
            if (_expanded.Contains(node.Id))
                foreach (var child in node.Children)
                    Walk(child, depth + 1);
        }
    }

    // Records what a search found and selects the first match that is in the tree; false if none of them is.
    public bool SetMatches(string query, IReadOnlyList<string> ids)
    {
        (MatchQuery, Matches) = (query, ids);
        foreach (var id in ids)
            if (SelectById(id))
                return true;
        return false;
    }

    // Whether the node is expanded, for the view's marker.
    public bool IsExpanded(string id) => _expanded.Contains(id);

    // Whether any node in the tree has this id.
    public bool Contains(string id) => Find(id) is not null;

    // Selects the node, expanding every ancestor so it is visible; false if it isn't in the tree.
    public bool SelectById(string id)
    {
        var path = PathTo(id);
        if (path is null)
            return false;
        foreach (var ancestor in path.SkipLast(1))
            _expanded.Add(ancestor.Id);
        SelectedId = id;
        return true;
    }

    // Swaps in a new tree, keeping the selection and expansion for ids that survive; falls back to the first root.
    public void ReplaceSnapshot(IReadOnlyList<TreeNode> roots)
    {
        Roots = roots;
        var ids = roots.SelectMany(All).Select(n => n.Id).ToHashSet();
        _expanded.IntersectWith(ids);
        // A different window shares nothing, so open its roots instead of showing a single collapsed line.
        if (_expanded.Count == 0)
            foreach (var root in roots)
                _expanded.Add(root.Id);
        if (SelectedId is null || !ids.Contains(SelectedId))
            SelectedId = roots.Count > 0 ? roots[0].Id : null;
    }

    // Applies one key and says what else must happen; arrows pause following, digits flip their own flag, '/' opens the search prompt.
    public TuiEffect HandleKey(ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
            return TuiEffect.Quit;
        if (HelpOpen)
        {
            HelpOpen = false;
            return TuiEffect.None;
        }
        if (SearchText is not null)
            return HandleSearchKey(key);
        (Message, Info) = (null, null);
        switch (key.Key)
        {
            case ConsoleKey.UpArrow: Following = false; MoveBy(-1); return TuiEffect.None;
            case ConsoleKey.DownArrow: Following = false; MoveBy(1); return TuiEffect.None;
            case ConsoleKey.LeftArrow: Following = false; Collapse(); return TuiEffect.None;
            case ConsoleKey.RightArrow: Following = false; Expand(); return TuiEffect.None;
            case ConsoleKey.Escape: return TuiEffect.Quit;
        }
        switch (char.ToLowerInvariant(key.KeyChar))
        {
            case 'n': StepMatch(key.KeyChar == 'N' ? -1 : 1); return TuiEffect.None;
            case 's':
                if (SelectedNode is null)
                {
                    Message = "Nothing selected to screenshot.";
                    return TuiEffect.None;
                }
                return TuiEffect.Screenshot;
            case 'q': return TuiEffect.Quit;
            case '1': Following = !Following; return TuiEffect.FollowToggled;
            case '2': OverlayOn = !OverlayOn; return TuiEffect.OverlayToggled;
            case '3': RecordingOn = !RecordingOn; return TuiEffect.RecordingToggled;
            case '4': DetailsOpen = !DetailsOpen; return TuiEffect.ExtrasWanted;
            case '5': SuggestOn = !SuggestOn; return TuiEffect.ExtrasWanted;
            case '6': ColourOn = !ColourOn; return TuiEffect.ColourToggled;
            case '/': SearchText = ""; return TuiEffect.None;
            case '?': HelpOpen = true; return TuiEffect.None;
            case 'c':
                if (SuggestedPair is null)
                {
                    Message = "Nothing to copy yet: turn on 5 and let the element rest, then press c.";
                    return TuiEffect.None;
                }
                return TuiEffect.CopyLocator;
            default: return TuiEffect.None;
        }
    }

    // Edits the search prompt: Enter submits, Esc cancels, Backspace deletes, printable keys type.
    private TuiEffect HandleSearchKey(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.Enter:
                PendingSearch = SearchText;
                SearchText = null;
                return PendingSearch is { Length: > 0 } ? TuiEffect.Search : TuiEffect.None;
            case ConsoleKey.Escape:
                SearchText = null;
                return TuiEffect.None;
            case ConsoleKey.Backspace:
                if (SearchText!.Length > 0)
                    SearchText = SearchText[..^1];
                return TuiEffect.None;
        }
        if (!char.IsControl(key.KeyChar))
            SearchText += key.KeyChar;
        return TuiEffect.None;
    }

    // Selects the next (or previous) element the last search matched, wrapping round; pauses following.
    private void StepMatch(int step)
    {
        if (Matches.Count < 2)
        {
            Message = Matches.Count == 0 ? "Search with / first." : "Only one match.";
            return;
        }
        Following = false;
        var count = Matches.Count;
        var at = Matches.ToList().IndexOf(SelectedId ?? "");
        var from = at < 0 ? (step > 0 ? -1 : 0) : at;
        for (var tried = 1; tried <= count; tried++)
            if (SelectById(Matches[((from + step * tried) % count + count) % count]))
                return;
        Message = "The other matches aren't in the tree snapshot.";
    }

    // Moves the selection up or down the visible rows, stopping at the ends.
    private void MoveBy(int step)
    {
        var rows = VisibleNodes();
        if (rows.Count == 0)
            return;
        var at = rows.FindIndex(r => r.Node.Id == SelectedId);
        SelectedId = rows[Math.Clamp(at < 0 ? 0 : at + step, 0, rows.Count - 1)].Node.Id;
    }

    // Left: collapses an expanded node, otherwise selects its parent.
    private void Collapse()
    {
        if (SelectedNode is not { } node || PathTo(node.Id) is not { } path)
            return;
        if (node.Children.Count > 0 && _expanded.Remove(node.Id))
            return;
        if (path.Count > 1)
            SelectedId = path[^2].Id;
    }

    // Right: expands a collapsed node, otherwise selects its first child; a leaf does nothing.
    private void Expand()
    {
        if (SelectedNode is not { Children.Count: > 0 } node)
            return;
        if (_expanded.Add(node.Id))
            return;
        SelectedId = node.Children[0].Id;
    }

    // The node with this id anywhere in the tree.
    private TreeNode? Find(string id) => Roots.SelectMany(All).FirstOrDefault(n => n.Id == id);

    // The chain of nodes from a root down to the node with this id, or null.
    private List<TreeNode>? PathTo(string id)
    {
        foreach (var root in Roots)
            if (Descend(root) is { } found)
                return found;
        return null;

        // Depth-first search that returns the path once the id is found.
        List<TreeNode>? Descend(TreeNode node)
        {
            if (node.Id == id)
                return [node];
            foreach (var child in node.Children)
                if (Descend(child) is { } below)
                {
                    below.Insert(0, node);
                    return below;
                }
            return null;
        }
    }

    // The node and all its descendants.
    private static IEnumerable<TreeNode> All(TreeNode node) => node.Children.SelectMany(All).Prepend(node);
}
