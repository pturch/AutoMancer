// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Diagnostics;

namespace AutoMancer.Cli.Commands;

// The element properties the CLI prints, detached from the live handle so formatting needs no app.
internal sealed record ElementDetail(string? Name, string? AutomationId, string? ControlType, string? ClassName, string ResolvedVia, string Id, Rect BoundingRect, bool? IsEnabled, bool? IsOffscreen)
{
    // Copies the printable properties off a resolved element.
    internal static ElementDetail From(ElementHandle el)
        => new(el.Name, el.AutomationId, el.ControlType, el.ClassName, el.ResolvedVia, el.Id, el.BoundingRect, el.IsEnabled, el.IsOffscreen);
}

// Builds the text view of one element, shared by every command that describes one.
internal static class DetailFormatter
{
    // What a deeper read prints when the element went away, or couldn't be searched for, after it was first resolved.
    internal const string Unavailable = "(unavailable: element could not be re-read)";

    // Squeezes a value onto one line and cuts it at max characters, so a whole document or terminal buffer can't flood a live display.
    internal static string Compact(string value, int max)
    {
        var oneLine = System.Text.RegularExpressions.Regex.Replace(value, @"\s+", " ").Trim();
        return oneLine.Length > max ? oneLine[..max] + "…" : oneLine;
    }

    // The --details lines: the live value (cut to maxValue characters when given), one line per reported pattern, then the identity, focus and flag lines when the properties are known.
    internal static string Details(string? value, IReadOnlyList<PatternDetail> patterns, int? maxValue = null, ElementProperties? properties = null) => string.Join(Environment.NewLine,
    [
        $"Value:        {(value is null ? "(no readable value)" : maxValue is { } max ? Compact(value, max) : value)}",
        .. patterns.Count == 0
            ? ["Pattern:      (none)"]
            : patterns.Select(p => FormattableString.Invariant($"Pattern:      {p.Name} ({string.Join(", ", p.Values.Select(v => FormattableString.Invariant($"{v.Key}={v.Value}")))})")),
        .. properties is { } props ? PropertyLines(props) : [],
    ]);

    // The pattern rows of the fixed layout: each row gathers the patterns of one theme, so a few stable rows cover them all.
    private static readonly (string Label, string[] Patterns)[] PatternRows =
    [
        ("State:", ["Toggle", "RangeValue", "ExpandCollapse", "SelectionItem", "Selection"]),
        ("Layout:", ["Grid", "GridItem", "Table", "TableItem", "Scroll", "MultipleView"]),
        ("Other:", ["Text", "Window", "Transform", "Dock"]),
    ];

    // The same labels PropertyLines uses, in the order the fixed layout lists them.
    private static readonly string[] PropertyRows = ["Process:", "Focus:", "Flags:", "Help:", "Status:", "Supports:"];

    // Every details row, always present: the value, three rows of pattern values grouped by theme and the property rows, left blank when the element has nothing there, so the layout never changes as reads arrive; null patterns means not read yet.
    internal static string FixedDetails(string? value, IReadOnlyList<PatternDetail>? patterns, int? maxValue, ElementProperties? properties)
    {
        static string Row(string label, string text) => label.PadRight(Math.Max(14, label.Length + 1)) + text;
        var shown = properties is { } props ? PropertyLines(props).ToList() : [];
        var lines = new List<string> { Row("Value:", value is null ? (patterns is null ? "" : "(no readable value)") : maxValue is { } max ? Compact(value, max) : value) };
        foreach (var (label, names) in PatternRows)
            lines.Add(Row(label, string.Join("  ", (patterns ?? []).Where(p => names.Contains(p.Name)).Select(p => FormattableString.Invariant($"{p.Name}({string.Join(", ", p.Values.Select(v => FormattableString.Invariant($"{v.Key}={v.Value}")))})")))));
        foreach (var label in PropertyRows)
            lines.Add(shown.FirstOrDefault(l => l.StartsWith(label, StringComparison.Ordinal)) ?? Row(label, ""));
        return string.Join(Environment.NewLine, lines);
    }

    // The identity, focus, flag, help and supported-pattern lines for one element; parts the provider doesn't report are left out.
    internal static IEnumerable<string> PropertyLines(ElementProperties p)
    {
        string Yes(bool? flag) => flag is true ? "yes" : "no";
        var process = new List<string>();
        if (p.ProcessId is { } pid) process.Add($"pid {pid}");
        if (p.WindowHandle is { } hwnd and not 0) process.Add($"hwnd 0x{hwnd:X}");
        if (p.FrameworkId is { } framework) process.Add($"framework {framework}");
        if (process.Count > 0)
            yield return $"Process:      {string.Join("  ", process)}";

        var focus = new List<string>();
        if (p.IsKeyboardFocusable is not null) focus.Add($"focusable {Yes(p.IsKeyboardFocusable)}");
        if (p.HasKeyboardFocus is not null) focus.Add($"has focus {Yes(p.HasKeyboardFocus)}");
        if (p.AccessKey is { } access) focus.Add($"access key {access}");
        if (p.AcceleratorKey is { } accelerator) focus.Add($"accelerator {accelerator}");
        if (focus.Count > 0)
            yield return $"Focus:        {string.Join(", ", focus)}";

        var flags = new List<string>();
        if (p.LocalizedControlType is { } localized) flags.Add($"type \"{localized}\"");
        if (p.IsContentElement is not null) flags.Add($"content {Yes(p.IsContentElement)}");
        if (p.IsControlElement is not null) flags.Add($"control {Yes(p.IsControlElement)}");
        if (p.IsPassword is true) flags.Add("password yes");
        if (p.Orientation is { } orientation and not "None") flags.Add($"orientation {orientation}");
        if (flags.Count > 0)
            yield return $"Flags:        {string.Join(", ", flags)}";

        if (p.HelpText is { } help) yield return $"Help:         {Compact(help, 200)}";
        if (p.ItemStatus is { } status) yield return $"Status:       {Compact(status, 200)}";
        if (p.SupportedPatterns is not null)
            yield return $"Supports:     {(p.SupportedPatterns.Count == 0 ? "(none)" : string.Join(", ", p.SupportedPatterns))}";
    }

    // The --suggest lines, written as a --by/--value pair that can be pasted into any command.
    internal static string Suggested(LocatorSuggestion? suggestion) => suggestion is null
        ? "Suggested:    (none)"
        : string.Join(Environment.NewLine,
            $"Suggested:    {Pair(suggestion)}",
            $"Stability:    {(suggestion.IsStable ? "stable" : "unstable: depends on the rest of the tree staying as it is")}");

    // The suggestion as a --by/--value pair; quotes and the backslashes before them are escaped the way Windows command lines read them, so the value pastes back as itself.
    internal static string Pair(LocatorSuggestion suggestion)
    {
        var escaped = System.Text.RegularExpressions.Regex.Replace(suggestion.Locator.Value, @"(\\*)(""|$)", m => m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Value == "\"" ? "\\\"" : ""));
        return $"--by {StrategyName(suggestion.Locator.Strategy)} --value \"{escaped}\"";
    }

    // The --by name for a strategy the suggester can produce.
    internal static string StrategyName(LocatorStrategy strategy) => strategy switch
    {
        LocatorStrategy.AutomationId    => "id",
        LocatorStrategy.Name            => "name",
        LocatorStrategy.ClassName       => "class",
        LocatorStrategy.AutoMancerXPath => "xpath",
        _                               => throw new InvalidOperationException($"No --by name for suggested strategy {strategy}."),
    };

    // The one-line plain form, for streams and screen readers.
    internal static string Line(ElementDetail el)
        => $"{el.ControlType ?? "(none)"}  \"{el.Name}\"  [{el.AutomationId}]  {el.BoundingRect.X}, {el.BoundingRect.Y}, {el.BoundingRect.Width}x{el.BoundingRect.Height}";

    // The aligned one-property-per-line block.
    internal static string Block(ElementDetail el) => string.Join(Environment.NewLine,
        $"Name:         {el.Name ?? "(none)"}",
        $"AutomationId: {el.AutomationId ?? "(none)"}",
        $"ControlType:  {el.ControlType ?? "(none)"}",
        $"ClassName:    {el.ClassName ?? "(none)"}",
        $"ResolvedVia:  {el.ResolvedVia}",
        $"Id:           {el.Id}",
        $"Rect:         {el.BoundingRect.X}, {el.BoundingRect.Y}, {el.BoundingRect.Width}x{el.BoundingRect.Height}",
        $"Enabled:      {el.IsEnabled?.ToString() ?? "(unknown)"}",
        $"Offscreen:    {el.IsOffscreen?.ToString() ?? "(unknown)"}");
}
