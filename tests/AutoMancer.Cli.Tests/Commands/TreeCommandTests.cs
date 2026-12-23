// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli.Commands;

namespace AutoMancer.Cli.Tests.Commands;

// Tests the tree command's arguments and output.
public sealed class TreeCommandTests
{
    // --at supplies its own app, so --pid with it is refused, as is a malformed point.
    [Theory]
    [InlineData("--at", "1,1", "--pid", "1")]
    [InlineData("--at", "1")]
    public async Task Tree_BadPointArgs_AreUsageErrors(params string[] args)
    {
        var (_, _, exitCode) = await CliTestHelper.RunAsync(TreeCommand.Build(), args);

        Assert.Equal(CliExitCode.Usage, exitCode);
    }

    // A point beyond every monitor has no app window.
    [Fact]
    [Trait("Category", "Integration")] // asks the real desktop what is at a point
    public async Task Tree_NoAppAtPoint_ExitsTargetNotFound()
    {
        var (_, _, exitCode) = await CliTestHelper.RunAsync(TreeCommand.Build(), "--at", "-100000,-100000");

        Assert.Equal(CliExitCode.TargetNotFound, exitCode);
    }

    // With no --pid and no current target, the command fails with a clear message and the target-not-found exit code.
    [Fact]
    public async Task Tree_NoTarget_PrintsErrorAndExitsTargetNotFound()
    {
        CliTestHelper.ClearState();

        var (stdout, stderr, exitCode) = await CliTestHelper.RunAsync(TreeCommand.Build());

        Assert.Equal(CliExitCode.TargetNotFound, exitCode);
        Assert.Empty(stdout);
        Assert.Contains("No target", stderr);
    }
}
