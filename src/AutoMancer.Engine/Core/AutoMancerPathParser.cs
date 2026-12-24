// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Text.RegularExpressions;

namespace AutoMancer.Engine.Core;

// A single step in a tree-path expression; null Name and null Index mean "match any element of this type."
public sealed record PathSegment(string ControlType, string? Name, int? Index);

// Parses AutoMancer tree-path strings like "Window > Pane[2] > Button[\"OK\"]" into typed PathSegment records.
public static class AutoMancerPathParser
{
    // Regex: type name (letters or *), followed by an optional bracket containing either a numeric index or a double-quoted name, in which \" is a quote and \\ a backslash (any other backslash is literal).
    private static readonly Regex SegmentRegex = new(
        @"^(?<type>[A-Za-z]+|\*)(?:\[(?:(?<index>\d+)|""(?<name>(?:[^""\\]|\\.)*)"")\])?$",
        RegexOptions.Compiled);

    // Splits a path string on the ">" outside quoted names and parses each trimmed segment; throws FormatException on malformed input.
    public static IReadOnlyList<PathSegment> Parse(string path)
    {
        var segments = new List<PathSegment>();
        foreach (var raw in SplitSegments(path))
        {
            string part = raw.Trim();
            Match match = SegmentRegex.Match(part);
            if (!match.Success)
                throw new FormatException($"Invalid path segment: '{part}'");

            string controlType = match.Groups["type"].Value;
            string? name = match.Groups["name"].Success ? Regex.Replace(match.Groups["name"].Value, @"\\([""\\])", "$1") : null;
            int? index = match.Groups["index"].Success ? int.Parse(match.Groups["index"].Value) : null;

            segments.Add(new PathSegment(controlType, name, index));
        }

        return segments;
    }

    // Splits path at each ">" that isn't inside a quoted name, so a name like "Next >" stays whole; an escaped \" doesn't end the quote.
    private static List<string> SplitSegments(string path)
    {
        var parts = new List<string>();
        var start = 0;
        var quoted = false;
        for (var i = 0; i < path.Length; i++)
        {
            if (quoted && path[i] == '\\' && i + 1 < path.Length && path[i + 1] is '"' or '\\')
                i++;
            else if (path[i] == '"')
                quoted = !quoted;
            else if (path[i] == '>' && !quoted)
            {
                parts.Add(path[start..i]);
                start = i + 1;
            }
        }
        parts.Add(path[start..]);
        return parts;
    }
}
