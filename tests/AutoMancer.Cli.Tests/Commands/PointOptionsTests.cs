// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;

namespace AutoMancer.Cli.Tests.Commands;

// Tests parsing of the shared --at point option.
public sealed class PointOptionsTests
{
    // Two whole numbers, negative or padded, make a point.
    [Theory]
    [InlineData("500,300", 500, 300)]
    [InlineData("-1200,40", -1200, 40)]
    [InlineData(" 5 , 6 ", 5, 6)]
    public void ParsePoint_Coordinates(string text, int x, int y)
        => Assert.Equal((x, y), PointOptions.ParsePoint(text));

    // Anything else is a usage error that quotes what was given.
    [Theory]
    [InlineData("")]
    [InlineData("500")]
    [InlineData("500,")]
    [InlineData("a,b")]
    [InlineData("1.5,2")]
    [InlineData("1,2,3")]
    public void ParsePoint_Malformed_Throws(string text)
        => Assert.Throws<ArgumentException>(() => PointOptions.ParsePoint(text));
}
