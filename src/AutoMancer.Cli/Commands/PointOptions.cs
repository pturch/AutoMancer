// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.CommandLine;
using System.CommandLine.Parsing;
using AutoMancer.Engine;

namespace AutoMancer.Cli.Commands;

// The --at option: a screen point that stands in for the target app, given as coordinates or as the mouse pointer.
internal sealed class PointOptions
{
    public Option<string?> At { get; } = new("--at") { Description = "Act on whatever is at this screen point: x,y in physical pixels, or 'mouse' for the pointer. Needs no --pid or current target." };

    // Adds the option to the command.
    public void AddTo(Command command) => command.Add(At);

    // Reads the point, or null when --at wasn't given; ArgumentException for a malformed point or one combined with --pid.
    public (int X, int Y)? Parse(ParseResult result)
    {
        if (result.GetValue(At) is not { } text)
            return null;
        if (result.GetValue(CliSession.PidOption) is not null)
            throw new ArgumentException("--at finds its own app; drop --pid.");
        return ParsePoint(text);
    }

    // Turns "x,y" or "mouse" into a point; negative numbers are valid on a monitor left of or above the primary.
    internal static (int X, int Y) ParsePoint(string text)
    {
        if (text.Equals("mouse", StringComparison.OrdinalIgnoreCase))
            return Screen.GetCursorPosition();
        var parts = text.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var y)
            ? (x, y)
            : throw new ArgumentException($"--at takes x,y or mouse, not '{text}'.");
    }

    // The window under the point; TargetNotFoundException when there is no app there.
    internal static IntPtr WindowAt((int X, int Y) point)
        => Screen.GetWindowAtPoint(point.X, point.Y) ?? throw new TargetNotFoundException($"No app window at {point.X},{point.Y}.");
}
