// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.CommandLine;
using System.Text.Json;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;

namespace AutoMancer.Cli.Tests;

public sealed class CliSessionTests
{
    // Builds a throwaway 'probe' command whose body is the given function, run through the shared helper.
    private static Command Probe(Func<CancellationToken, Task<CliResult>> body)
    {
        var command = new Command("probe");
        command.SetAction((pr, token) => CliSession.RunAsync(pr, token, body));
        return command;
    }

    // Attaching to a window handle that names no window reports the target as not found, so commands exit with TargetNotFound.
    [Fact]
    public async Task AttachAsync_InvalidWindow_ThrowsTargetNotFound()
        => await Assert.ThrowsAsync<TargetNotFoundException>(() => CliSession.AttachAsync((IntPtr)0x7FFF_FFF0, CancellationToken.None));

    // With --json, a successful result is one parseable JSON object with ok=true and the data payload.
    [Fact]
    public async Task Json_Success_EmitsSingleOkObject()
    {
        var (stdout, _, exitCode) = await CliTestHelper.RunAsync(
            Probe(_ => Task.FromResult(new CliResult("text", new { count = 3 }))), "--json");

        using var doc = JsonDocument.Parse(stdout);
        Assert.Equal(0, exitCode);
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(3, doc.RootElement.GetProperty("data").GetProperty("count").GetInt32());
    }

    // Without --json, the human text is printed verbatim.
    [Fact]
    public async Task Text_Success_PrintsText()
    {
        var (stdout, _, exitCode) = await CliTestHelper.RunAsync(
            Probe(_ => Task.FromResult(new CliResult("hello"))));

        Assert.Equal(0, exitCode);
        Assert.Equal("hello", stdout.Trim());
    }

    // With --json, a failure is one JSON object on stdout carrying the error code and message.
    [Fact]
    public async Task Json_Failure_EmitsErrorObject()
    {
        var (stdout, stderr, exitCode) = await CliTestHelper.RunAsync(
            Probe(_ => throw new TargetNotFoundException("no app")), "--json");

        using var doc = JsonDocument.Parse(stdout);
        Assert.Equal(CliExitCode.TargetNotFound, exitCode);
        Assert.Empty(stderr);
        Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("target_not_found", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    // Each mapped exception type yields its documented exit code and JSON error code.
    [Theory]
    [MemberData(nameof(MappedErrors))]
    public async Task Errors_MapToExitCodes(Exception ex, int expectedExit, string expectedCode)
    {
        var (stdout, _, exitCode) = await CliTestHelper.RunAsync(Probe(_ => throw ex), "--json");

        using var doc = JsonDocument.Parse(stdout);
        Assert.Equal(expectedExit, exitCode);
        Assert.Equal(expectedCode, doc.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    private static readonly Locator L = Locator.ByName("x");

    // A minimized window tells the user how to restore it with this CLI, in text and JSON.
    [Fact]
    public async Task WindowMinimized_SuggestsTheRestoreCommand()
    {
        var (stdout, stderr, _) = await CliTestHelper.RunAsync(Probe(_ => throw new WindowMinimizedError(IntPtr.Zero)));
        var (json, _, _) = await CliTestHelper.RunAsync(Probe(_ => throw new WindowMinimizedError(IntPtr.Zero)), "--json");

        Assert.Contains("window --state normal", stderr);
        Assert.Contains("window --state normal", json);
        Assert.Empty(stdout);
    }

    // The token the host hands the action (cancelled on Ctrl-C) is the one the command body sees, and a cancellation surfaces as the normal error exit.
    [Fact]
    public async Task CancellationToken_ReachesBody_AndCancellationIsAnError()
    {
        using var cts = new CancellationTokenSource();
        var seen = CancellationToken.None;
        var parseResult = new Command("probe").Parse([]);

        var exitCode = await CliSession.RunAsync(parseResult, cts.Token, async ct =>
        {
            seen = ct;
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return new CliResult("unreachable");
        });

        Assert.Equal(cts.Token, seen);
        Assert.Equal(CliExitCode.Error, exitCode);
    }

    // A streaming body that returns normally exits 0 and prints nothing.
    [Fact]
    public async Task Streaming_NormalReturn_ExitsZeroWithNoOutput()
    {
        var (stdout, stderr, exitCode) = await CliTestHelper.RunAsync(StreamingProbe(_ => Task.CompletedTask));

        Assert.Equal(0, exitCode);
        Assert.Empty(stdout);
        Assert.Empty(stderr);
    }

    // A streaming body that throws a mapped error exits with that error's code, message on stderr, nothing on stdout.
    [Fact]
    public async Task Streaming_MappedError_ExitsWithItsCode()
    {
        var (stdout, stderr, exitCode) = await CliTestHelper.RunAsync(StreamingProbe(_ => throw new TargetNotFoundException("no app")));

        Assert.Equal(CliExitCode.TargetNotFound, exitCode);
        Assert.Empty(stdout);
        Assert.Contains("no app", stderr);
    }

    // Cancelling a streaming body (Ctrl+C) is a clean exit 0, not the generic error.
    [Fact]
    public async Task Streaming_Cancellation_ExitsZero()
    {
        using var cts = new CancellationTokenSource();
        var parseResult = new Command("probe").Parse([]);

        var exitCode = await CliSession.RunStreamingAsync(parseResult, cts.Token, async ct =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        });

        Assert.Equal(CliExitCode.Ok, exitCode);
    }

    // Builds a throwaway 'probe' command whose streaming body is the given function.
    private static Command StreamingProbe(Func<CancellationToken, Task> body)
    {
        var command = new Command("probe");
        command.SetAction((pr, token) => CliSession.RunStreamingAsync(pr, token, body));
        return command;
    }

    // Supplies one exception per mapping row.
    public static TheoryData<Exception, int, string> MappedErrors() => new()
    {
        { new ArgumentException("bad"), CliExitCode.Usage, "usage" },
        { new InvalidOperationException("boom"), CliExitCode.Error, "error" },
        { new ElementNotFoundError(L, [], 0), CliExitCode.CheckFailed, "element_not_found" },
        { new ElementStillPresentError(L, 0), CliExitCode.CheckFailed, "still_present" },
        { new WindowMinimizedError(IntPtr.Zero), CliExitCode.CheckFailed, "window_minimized" },
        { new ElementNotInteractableError(null!, "disabled"), CliExitCode.CheckFailed, "not_interactable" },
        { new ElementConditionTimeoutError(L, 0), CliExitCode.CheckFailed, "condition_timeout" },
        { new TimeoutException(), CliExitCode.CheckFailed, "timeout" },
        { new BaselineDpiMismatchError(96, 144), CliExitCode.Error, "baseline_dpi_mismatch" },
    };
}
