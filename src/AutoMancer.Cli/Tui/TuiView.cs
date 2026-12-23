// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace AutoMancer.Cli.Tui;

// Turns a TuiModel into a fixed-size Spectre.Console layout: tree on the left, properties on the right, status and key legend below.
internal static class TuiView
{
    private const int StatusHeight = 5;
    private const int TitleHeight = 1;
    // The key legend in display order, each as a keycap and its label; the last two (help and quit) are never dropped.
    private static readonly (string Key, string Label)[] LegendItems =
    [
        ("arrows", "move"), ("1-6", "toggle"), ("/", "search"), ("c", "copy locator"), ("s", "screenshot"), ("?", "help"), ("q", "quit"),
    ];
    private const string SearchHint = "id (AutomationId)  name  class (ClassName)  control (ControlType)  path  runtime  xpath     e.g.  id=saveButton";

    // The styles one rendering uses; Mono drops every colour and relies on inverse and bold alone, for NO_COLOR and --no-color.
    private sealed record Palette(Style On, Style Off, Style Selected, Style Pointer, Style Error, Style Good, Style Prompt, Style PausedBorder, Style Title, Style Warn, Style Key, string FollowingMarkup, string PausedMarkup)
    {
        internal static readonly Palette Colour = new(
            new Style(Color.Black, Color.Green, Decoration.Bold), new Style(Color.Grey, decoration: Decoration.Dim),
            new Style(Color.White, Color.Blue, Decoration.Bold), new Style(Color.Black, Color.Yellow, Decoration.Bold),
            new Style(Color.Red, decoration: Decoration.Bold), new Style(Color.Green), new Style(Color.Aqua, decoration: Decoration.Bold),
            new Style(Color.Yellow), new Style(Color.Fuchsia, decoration: Decoration.Bold), new Style(Color.Yellow, decoration: Decoration.Bold), new Style(Color.Aqua, decoration: Decoration.Bold), "green bold", "yellow bold");

        internal static readonly Palette Mono = new(
            new Style(decoration: Decoration.Invert | Decoration.Bold), Style.Plain,
            new Style(decoration: Decoration.Invert | Decoration.Bold), new Style(decoration: Decoration.Invert | Decoration.Bold),
            new Style(decoration: Decoration.Bold), Style.Plain, new Style(decoration: Decoration.Bold),
            Style.Plain, new Style(decoration: Decoration.Bold), new Style(decoration: Decoration.Bold), new Style(decoration: Decoration.Bold), "bold", "bold");
    }

    // Lays out the model in exactly width x height cells; unicode picks rounded or plain ASCII borders, the model's colour switch picks the colour or mono palette.
    internal static IRenderable Build(TuiModel model, int width, int height, bool unicode)
    {
        var palette = model.ColourOn ? Palette.Colour : Palette.Mono;
        var border = unicode ? BoxBorder.Rounded : BoxBorder.Ascii;
        var title = new Paragraph();
        title.Append(" AUTOMANCER", palette.Title);
        title.Append("  inspect", Style.Plain);
        if (model.HelpOpen)
            return new Rows(title, new Panel(Lines(HelpLines(model, width - 4))) { Border = border, Header = new PanelHeader("Help"), Width = width, Height = height - TitleHeight });
        var bodyHeight = Math.Max(height - StatusHeight - TitleHeight, 3);
        var left = Math.Max(width * 3 / 5, 12);
        var right = Math.Max(width - left, 12);

        var tree = new Panel(Lines(TreeLines(model, left - 4, bodyHeight - 2, unicode, palette)))
            { Border = border, BorderStyle = model.Following ? Style.Plain : palette.PausedBorder, Header = new PanelHeader(TreeHeader(model, left - 6, palette)), Width = left, Height = bodyHeight };
        var props = new Panel(Lines(PropertyLines(model, right - 4, bodyHeight - 2)))
            { Border = border, Header = new PanelHeader("Properties"), Width = right, Height = bodyHeight };
        var body = new Grid().AddColumn(new GridColumn { Padding = new Padding(0), Width = left }).AddColumn(new GridColumn { Padding = new Padding(0), Width = right });
        body.AddRow(tree, props);

        var status = new Panel(Lines(StatusLines(model, width - 4, palette)))
            { Border = border, Width = width, Height = StatusHeight };
        return new Rows(title, body, status);
    }

    // Where the terminal cursor belongs for the same layout: on the selected row's marker, at the end of the search text while typing, or top-left on the help screen.
    internal static (int X, int Y) Caret(TuiModel model, int width, int height)
    {
        if (model.HelpOpen)
            return (0, TitleHeight);
        var bodyHeight = Math.Max(height - StatusHeight - TitleHeight, 3);
        if (model.SearchText is { } query)
            return (Math.Min(2 + "Search: ".Length + query.Length, width - 2), TitleHeight + bodyHeight + 2);
        var visible = model.VisibleNodes();
        var selected = Math.Max(visible.FindIndex(r => r.Node.Id == model.SelectedId), 0);
        var (start, _) = Window(selected, visible.Count, bodyHeight - 2);
        return (2, TitleHeight + 1 + selected - start);
    }

    // First and last row of the tree to show so the selected row stays in view, centred when there is room.
    internal static (int Start, int Count) Window(int selected, int total, int rows)
    {
        var count = Math.Min(total, rows);
        var start = Math.Clamp(selected - rows / 2, 0, Math.Max(total - rows, 0));
        return (start, count);
    }

    // The tree pane's title: whether the selection follows the pointer or is paused, then the window and its size, then what is being read.
    private static string TreeHeader(TuiModel model, int width, Palette palette)
    {
        var mode = model.Following ? "FOLLOWING the pointer" : "PAUSED";
        var title = model.WindowTitle is { Length: > 0 } t ? $" {t}" : "";
        var tail = model.NodeCount > 0 ? $"({model.NodeCount} nodes){title}" : "";
        var busy = model.Busy is null ? "" : $"  {model.Busy}...";
        var plain = Fit($"{mode}  {tail}{busy}", Math.Max(width, 8));
        var modeLength = Math.Min(mode.Length, plain.Length);
        var style = model.Following ? palette.FollowingMarkup : palette.PausedMarkup;
        return $"[{style}]{Markup.Escape(plain[..modeLength])}[/]{Markup.Escape(plain[modeLength..])}";
    }

    // One row per visible node around the selection, cut to the pane width, with a badge at the end of the pointer's row.
    private static List<IRenderable> TreeLines(TuiModel model, int width, int rows, bool unicode, Palette palette)
    {
        var visible = model.VisibleNodes();
        if (visible.Count == 0)
            return [new Text("(no tree yet: point at a window)")];
        var badge = unicode ? " ◀ pointer " : " <- pointer ";
        var (start, count) = Window(Math.Max(visible.FindIndex(r => r.Node.Id == model.SelectedId), 0), visible.Count, rows);
        var lines = new List<IRenderable>();
        foreach (var (node, depth) in visible.Skip(start).Take(count))
        {
            var selected = node.Id == model.SelectedId;
            var pointer = node.Id == model.CursorId;
            var glyph = node.Children.Count == 0 ? " " : model.IsExpanded(node.Id) ? "-" : "+";
            var type = node.ControlType ?? node.ClassName ?? "?";
            var name = node.Name is { Length: > 0 } n ? $"\"{n}\"" : "(no name)";
            var aid = node.AutomationId is { Length: > 0 } a ? $"  [{a}]" : "";
            var text = $"{(selected ? "*" : " ")} {new string(' ', depth * 2)}{glyph} {type}  {name}{aid}";
            var row = new Paragraph();
            row.Append(Fit(text, pointer ? width - badge.Length : width), selected ? palette.Selected : Style.Plain);
            if (pointer)
                row.Append(badge, palette.Pointer);
            lines.Add(row);
        }
        return lines;
    }

    // The selected node's breadcrumb and properties, then the details and suggestion blocks while they are switched on.
    private static List<IRenderable> PropertyLines(TuiModel model, int width, int rows)
    {
        if (model.SelectedNode is not { } node)
            return [new Text("(nothing selected)")];
        var crumb = string.Join(" > ", model.SelectedPath.Select(n => n.Name is { Length: > 0 } name ? name : n.ControlType ?? n.ClassName ?? "?"));
        var text = DetailFormatter.Block(new ElementDetail(node.Name, node.AutomationId, node.ControlType, node.ClassName, "snapshot", node.Id, node.BoundingRect, null, null));
        if (model.SuggestOn)
            text += Environment.NewLine + (model.SuggestionText ?? "Suggested:    (waiting for the element to rest)");
        if (model.DetailsOpen)
            text += Environment.NewLine + (model.DetailsText ?? DetailFormatter.FixedDetails(null, null, null, null));
        var lines = text.Split(Environment.NewLine).Select(l => Fit(l, width)).Prepend("Path:         " + FitEnd(crumb, Math.Max(width - 14, 2))).ToList();
        if (lines.Count > rows)
        {
            lines = lines.Take(rows).ToList();
            lines[^1] = "…";
        }
        return [.. lines.Select(l => (IRenderable)new Text(l))];
    }

    // The status rows: the toggle chips, one line of feedback, then the key legend or the search hint.
    private static List<IRenderable> StatusLines(TuiModel model, int width, Palette palette)
    {
        var (text, style) = StatusMessage(model, palette);
        IRenderable last = model.SearchText is null ? Legend(width, palette) : new Text(Fit(SearchHint, width));
        return [ToggleChips(model, width, palette), new Text(Fit(text, width), style), last];
    }

    // One chip per toggle; names are dropped on a narrow screen so the chips never wrap into the rows below.
    private static Paragraph ToggleChips(TuiModel model, int width, Palette palette)
    {
        (string Key, string Name, bool On)[] toggles = [("1", "Follow", model.Following), ("2", "Frame", model.OverlayOn), ("3", "Record", model.RecordingOn), ("4", "Details", model.DetailsOpen), ("5", "Suggest", model.SuggestOn), ("6", "Colour", model.ColourOn)];
        var compact = toggles.Sum(t => $" [{t.Key}] {t.Name} ON  ".Length) > width;
        var chips = new Paragraph();
        foreach (var (key, name, on) in toggles)
            AddChip(chips, key, compact ? "" : name, on, palette);
        return chips;
    }

    // The one line of feedback under the chips, most urgent first: the search prompt, a problem, a confirmation, the match summary, then the log path.
    private static (string Text, Style Style) StatusMessage(TuiModel model, Palette palette)
    {
        if (model.SearchText is { } query)
            return ($"Search: {query}_    (Enter finds, Esc cancels)", palette.Prompt);
        if (model.Message is { } problem)
            return (problem, palette.Error);
        if (model.Info is { } info)
            return (info, palette.Good);
        if (model.MatchSummary is { } match)
            return (match, model.MatchIsAmbiguous ? palette.Warn : palette.Good);
        if (model.RecordingOn)
            return ($"Recording to {model.RecordPath}", palette.Good);
        return ("", Style.Plain);
    }

    // The key legend with each key drawn as a keycap; when the row is too narrow, items are dropped from the right, but help and quit always stay.
    private static Paragraph Legend(int width, Palette palette)
    {
        static int WidthOf(List<(string Key, string Label)> items) => items.Sum(i => $"[{i.Key}] {i.Label}".Length) + 2 * (items.Count - 1);
        var items = LegendItems.ToList();
        while (items.Count > 2 && WidthOf(items) > width)
            items.RemoveAt(items.Count - 3);
        var line = new Paragraph();
        foreach (var (key, label) in items)
        {
            line.Append($"[{key}]", palette.Key);
            line.Append($" {label}  ");
        }
        return line;
    }

    // The help screen: every key, then what the row markers mean.
    private static List<IRenderable> HelpLines(TuiModel model, int width)
    {
        string[] lines =
        [
            "Keys",
            "  Up / Down      move the selection",
            "  Left / Right   collapse, or go to the parent  /  expand, or go to the first child",
            "  any arrow      also pauses following, so the tree stops changing under you",
            "  1              follow the pointer again, or pause",
            "  2              show or hide the red frame (on the pointer's element, or the selected one while paused)",
            $"  3              start or stop logging settled elements to {model.RecordPath}",
            "  4              show or hide the element's value and pattern details",
            "  5              show or hide a suggested locator; it appears once the element has rested",
            "  6              turn colours on or off; off uses inverse and bold only (also --no-color or NO_COLOR)",
            "  c              copy the suggested locator to the clipboard",
            "  s              save a screenshot of the selected element as a PNG in the current folder",
            "  n / N          after a search, step to the next or previous match (the status bar says how many)",
            "  /              search by strategy=value, such as id=saveButton; the match is selected",
            "  ?              this help",
            "  q or Esc       quit",
            "",
            "Markers",
            "  *              the selected row",
            "  pointer        the element under the mouse right now",
            "",
            "Press any key to close.",
        ];
        return [.. lines.Select(l => (IRenderable)new Text(Fit(l, width)))];
    }

    // Adds one toggle chip: the key as a keycap, its name and ON or off, in the lit style when on.
    private static void AddChip(Paragraph line, string key, string name, bool on, Palette palette)
    {
        line.Append(name.Length > 0 ? $" [{key}] {name} {(on ? "ON " : "off")} " : $"[{key}]{(on ? "ON" : "off")}", on ? palette.On : palette.Off);
        line.Append(" ");
    }

    // Stacks the rows into one renderable.
    private static Rows Lines(List<IRenderable> lines) => new(lines);

    // Replaces control characters with spaces and cuts the text to width cells, ending in an ellipsis when it was cut.
    private static string Fit(string text, int width)
    {
        var clean = new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]);
        return clean.Length <= width ? clean : width <= 1 ? clean[..Math.Max(width, 0)] : clean[..(width - 1)] + "…";
    }

    // Like Fit but keeps the end of the text, so a long breadcrumb still shows the selected node.
    private static string FitEnd(string text, int width)
    {
        var clean = new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]);
        return clean.Length <= width || width <= 1 ? Fit(clean, width) : "…" + clean[^(width - 1)..];
    }
}
