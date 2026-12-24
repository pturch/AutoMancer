// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using AutoMancer.Cli;
using System.Runtime.InteropServices;
using AutoMancer.Cli.Commands;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;

namespace AutoMancer.Cli.Tests.Commands;

// Covers how a re-read reports a closed window or a vanished element as a note instead of throwing.
public sealed class ElementReadsTests
{
    // A read that succeeds returns its result and no note.
    [Fact]
    public async Task ReadOrNoteAsync_Success_ReturnsResultWithoutNote()
    {
        var (result, note) = await ElementReads.ReadOrNoteAsync(() => Task.FromResult(7));

        Assert.Equal(7, result);
        Assert.Null(note);
    }

    // A closed window becomes the window-closed note.
    [Fact]
    public async Task ReadOrNoteAsync_WindowGone_ReturnsWindowClosedNote()
    {
        var (_, note) = await ElementReads.ReadOrNoteAsync<int>(() => throw new TargetNotFoundException("gone"));

        Assert.Equal(ElementReads.WindowClosed, note);
    }

    // A vanished element becomes the unavailable note.
    [Fact]
    public async Task ReadOrNoteAsync_ElementGone_ReturnsUnavailableNote()
    {
        var (_, note) = await ElementReads.ReadOrNoteAsync<int>(() => throw new ElementNotFoundError(Locator.ByName("x"), [], 0));

        Assert.Equal(DetailFormatter.Unavailable, note);
    }

    // Anything else is not swallowed.
    [Fact]
    public async Task ReadOrNoteAsync_OtherFailure_Propagates()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ElementReads.ReadOrNoteAsync<int>(() => throw new InvalidOperationException()));
    }

    // A slow app costs only the read, whichever way its UIA library reports the timeout; it used to end inspect, and drop the record line.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadOrNoteAsync_ReadTimesOut_ReturnsUnavailableNote(bool uia3)
    {
        Exception failure = uia3 ? new COMException("Operation timed out.", unchecked((int)0x80131505)) : new TimeoutException();

        var (_, note) = await ElementReads.ReadOrNoteAsync<int>(() => throw failure);

        Assert.Equal(DetailFormatter.Unavailable, note);
    }
}
