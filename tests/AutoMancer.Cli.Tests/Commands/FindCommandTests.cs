// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Diagnostics;

namespace AutoMancer.Cli.Tests.Commands;

// Tests the find command's arguments, point lookup and output.
public sealed class FindCommandTests
{
    // Every recognized --by strategy maps to the matching Locator with the given value carried through unchanged.
    [Theory]
    [InlineData("name", LocatorStrategy.Name)]
    [InlineData("id", LocatorStrategy.AutomationId)]
    [InlineData("class", LocatorStrategy.ClassName)]
    [InlineData("control", LocatorStrategy.ControlType)]
    [InlineData("path", LocatorStrategy.AutoMancerPath)]
    [InlineData("runtime", LocatorStrategy.RuntimeId)]
    [InlineData("xpath", LocatorStrategy.AutoMancerXPath)]
    [InlineData("automationid", LocatorStrategy.AutomationId)]
    [InlineData("AutomationId", LocatorStrategy.AutomationId)]
    [InlineData("classname", LocatorStrategy.ClassName)]
    [InlineData("controltype", LocatorStrategy.ControlType)]
    [InlineData("runtimeid", LocatorStrategy.RuntimeId)]
    public void ParseLocator_KnownStrategy_ReturnsMatchingLocator(string by, LocatorStrategy expected)
    {
        var locator = FindCommand.ParseLocator(by, "some-value");

        Assert.Equal(expected, locator.Strategy);
        Assert.Equal("some-value", locator.Value);
    }

    // Strategy matching is case-insensitive.
    [Fact]
    public void ParseLocator_MixedCaseStrategy_StillMatches()
    {
        var locator = FindCommand.ParseLocator("NAME", "Text Editor");

        Assert.Equal(LocatorStrategy.Name, locator.Strategy);
    }

    // An unrecognized strategy throws ArgumentException naming the valid set, instead of silently defaulting.
    [Fact]
    public void ParseLocator_UnknownStrategy_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => FindCommand.ParseLocator("css", "Text Editor"));

        Assert.Contains("css", ex.Message);
        Assert.Contains("name, id (AutomationId), class (ClassName), control (ControlType), path, runtime, xpath", ex.Message);
    }

    // Enabled and Offscreen print as read, and as (unknown) for providers that can't tell.
    [Theory]
    [InlineData(true, "True")]
    [InlineData(false, "False")]
    [InlineData(null, "(unknown)")]
    public void Block_ShowsEnabledAndOffscreen(bool? state, string shown)
    {
        var text = DetailFormatter.Block(new ElementDetail("n", "id", "Button", "c", "uia3", "1.2", default, state, state));

        Assert.Contains($"Enabled:      {shown}", text);
        Assert.Contains($"Offscreen:    {shown}", text);
    }

    // --at is an alternative to a locator, so mixing it with one, a scope or --pid is refused, as is giving neither or a malformed point.
    [Theory]
    [InlineData("--at", "1,1", "--pid", "1")]
    [InlineData("--at", "1,1", "--by", "name", "--value", "x")]
    [InlineData("--at", "1,1", "--within-by", "name", "--within-value", "x")]
    [InlineData("--at", "here")]
    [InlineData("--details")]
    [InlineData("--by", "name")]
    public async Task Find_BadPointArgs_AreUsageErrors(params string[] args)
    {
        var (_, _, exitCode) = await CliTestHelper.RunAsync(FindCommand.Build(), args);

        Assert.Equal(CliExitCode.Usage, exitCode);
    }

    // A point beyond every monitor has no app window, which reports like any other missing target.
    [Fact]
    [Trait("Category", "Integration")] // asks the real desktop what is at a point
    public async Task Find_NoAppAtPoint_ExitsTargetNotFound()
    {
        var (_, stderr, exitCode) = await CliTestHelper.RunAsync(FindCommand.Build(), "--at", "-100000,-100000");

        Assert.Equal(CliExitCode.TargetNotFound, exitCode);
        Assert.Contains("No app window", stderr);
    }

    // An empty value and no value are different answers.
    [Theory]
    [InlineData("", "Value:        ")]
    [InlineData(null, "Value:        (no readable value)")]
    public void Details_DistinguishesEmptyFromUnreadable(string? value, string line)
    {
        var lines = DetailFormatter.Details(value, []).ReplaceLineEndings("|").Split('|');

        Assert.Equal([line, "Pattern:      (none)"], lines);
    }

    // Each pattern prints on its own line with its current values.
    [Fact]
    public void Details_ListsPatternValues()
    {
        var text = DetailFormatter.Details(null, [new PatternDetail("RangeValue", [new("Value", 4.5), new("Min", 0d), new("Max", 10d)])]);

        Assert.Contains("Pattern:      RangeValue (Value=4.5, Min=0, Max=10)", text);
    }

    // A suggestion prints as a --by/--value pair using the CLI's own strategy names.
    [Fact]
    public void Suggested_PrintsPasteableLocator()
    {
        var text = DetailFormatter.Suggested(new LocatorSuggestion(Locator.ByAutomationId("SaveBtn"), true));

        Assert.Contains("Suggested:    --by id --value \"SaveBtn\"", text);
        Assert.Contains("Stability:    stable", text);
        Assert.Equal("Suggested:    (none)", DetailFormatter.Suggested(null));
    }

    // With no --pid and no current target, the command fails with a clear message and the target-not-found exit code, without touching UIA.
    [Fact]
    public async Task Find_NoTarget_PrintsErrorAndExitsTargetNotFound()
    {
        CliTestHelper.ClearState();

        var (stdout, stderr, exitCode) = await CliTestHelper.RunAsync(
            FindCommand.Build(), "--by", "name", "--value", "irrelevant");

        Assert.Equal(CliExitCode.TargetNotFound, exitCode);
        Assert.Empty(stdout);
        Assert.Contains("No target", stderr);
    }
}
