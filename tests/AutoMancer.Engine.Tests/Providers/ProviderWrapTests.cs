// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using System.Runtime.InteropServices;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;
using Interop.UIAutomationClient;
using Moq;

namespace AutoMancer.Engine.Tests.Providers;

// How the UIA providers turn what UIA reports into an ElementHandle's metadata, against mocked elements and plain values.
public sealed class ProviderWrapTests
{
    // UIA2's Rect.Empty for an element with no on-screen box becomes all zeros, as UIA3 reports it; it used to be copied as (+∞, +∞, −∞, −∞), which JSON output can't write.
    [Fact]
    public void Uia2ToRect_EmptyRect_IsAllZeros() => Assert.Equal(default, Uia2Provider.ToRect(System.Windows.Rect.Empty));

    // An ordinary rect is copied as-is.
    [Fact]
    public void Uia2ToRect_OrdinaryRect_IsCopied() => Assert.Equal(new Rect(1, 2, 3, 4), Uia2Provider.ToRect(new System.Windows.Rect(1, 2, 3, 4)));

    // An element whose Name read fails, without being gone, keeps every other property; one failure used to blank everything read after it, IsEnabled and ProcessId included.
    [Fact]
    public void Uia3Wrap_OnePropertyFails_KeepsTheOthers()
    {
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.GetRuntimeId()).Returns([42, 7]);
        native.SetupGet(e => e.CurrentName).Throws(new COMException("failed", unchecked((int)0x80004005)));
        native.SetupGet(e => e.CurrentAutomationId).Returns("save");
        native.SetupGet(e => e.CurrentControlType).Returns(UIA_ControlTypeIds.UIA_ButtonControlTypeId);
        native.SetupGet(e => e.CurrentBoundingRectangle).Returns(new tagRECT { left = 1, top = 2, right = 11, bottom = 22 });
        native.SetupGet(e => e.CurrentIsEnabled).Returns(1);
        native.SetupGet(e => e.CurrentProcessId).Returns(1234);

        var handle = new Uia3Provider().Wrap(native.Object)!;

        Assert.Equal("42.7", handle.Id);
        Assert.Equal("", handle.Name);
        Assert.Equal("save", handle.AutomationId);
        Assert.Equal("Button", handle.ControlType);
        Assert.Equal(new Rect(1, 2, 10, 20), handle.BoundingRect);
        Assert.True(handle.IsEnabled);
        Assert.Equal(1234, handle.ProcessId);
        Assert.False(handle.ReadTimedOut); // one failed property isn't a timeout
    }

    // After a read times out, the rest are skipped rather than each waiting out a hung provider; the Id read first still identifies the element.
    [Fact]
    public void Uia3Wrap_ReadTimesOut_SkipsTheRest()
    {
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.GetRuntimeId()).Returns([42, 7]);
        native.SetupGet(e => e.CurrentName).Throws(new COMException("Operation timed out.", unchecked((int)0x80131505)));

        var handle = new Uia3Provider().Wrap(native.Object)!;

        Assert.Equal("42.7", handle.Id);
        Assert.True(handle.ReadTimedOut);
        native.VerifyGet(e => e.CurrentAutomationId, Times.Never);
        native.VerifyGet(e => e.CurrentProcessId, Times.Never);
    }

    // An element whose identity can't be read is no element at all.
    [Fact]
    public void Uia3Wrap_IdReadFails_IsNull()
    {
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.GetRuntimeId()).Throws(new COMException("gone", unchecked((int)0x80040201)));

        Assert.Null(new Uia3Provider().Wrap(native.Object));
    }

    // UIA2 raises a timeout as TimeoutException rather than COMException; it used to escape the property reads (and Wrap) entirely, and is now a fallback that skips the reads after it.
    [Fact]
    public void PropertyReader_Uia2Timeout_FallsBackAndSkipsTheRest()
    {
        var reader = new PropertyReader();
        var laterReads = 0;

        var name = reader.Read<string>(() => throw new TimeoutException(), "fallback");
        var processId = reader.Read(() => ++laterReads, 0);

        Assert.Equal("fallback", name);
        Assert.Equal(0, processId);
        Assert.Equal(0, laterReads);
    }

    // A failure that isn't a timeout falls back for that property only, and the next read still happens.
    [Fact]
    public void PropertyReader_OtherFailure_FallsBackForThatPropertyOnly()
    {
        var reader = new PropertyReader();

        var name = reader.Read<string>(() => throw new System.Windows.Automation.ElementNotAvailableException(), "fallback");
        var processId = reader.Read(() => 1234, 0);

        Assert.Equal("fallback", name);
        Assert.Equal(1234, processId);
    }

    // ---- A UIA3 search that times out ----

    private static readonly AppSession Session = AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1);

    private static COMException UiaTimeout() => new("Operation timed out.", unchecked((int)0x80131505));

    // A timed-out search is raised as TimeoutException, as UIA2 does; it used to come back as not found.
    [Fact]
    public async Task Uia3Find_SearchTimesOut_ThrowsTimeoutException()
    {
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.FindFirst(It.IsAny<TreeScope>(), It.IsAny<IUIAutomationCondition>())).Throws(UiaTimeout());
        native.Setup(e => e.FindAll(It.IsAny<TreeScope>(), It.IsAny<IUIAutomationCondition>())).Throws(UiaTimeout());
        var scope = new ElementHandle("1", "uia3", native.Object);
        var provider = new Uia3Provider();

        await Assert.ThrowsAsync<TimeoutException>(() => provider.FindScopedElementAsync(Locator.ByName("x"), Session, scope));
        await Assert.ThrowsAsync<TimeoutException>(() => provider.FindScopedElementsAsync(Locator.ByName("x"), Session, scope));
    }

    // Timing out on a match's Id when it's the only match leaves the search unfinished too, rather than reporting none.
    [Fact]
    public async Task Uia3Find_MatchIdReadTimesOut_ThrowsTimeoutException()
    {
        var match = new Mock<IUIAutomationElement>();
        match.Setup(e => e.GetRuntimeId()).Throws(UiaTimeout());
        var matches = new Mock<IUIAutomationElementArray>();
        matches.SetupGet(m => m.Length).Returns(1);
        matches.Setup(m => m.GetElement(0)).Returns(match.Object);
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.FindFirst(It.IsAny<TreeScope>(), It.IsAny<IUIAutomationCondition>())).Returns(match.Object);
        native.Setup(e => e.FindAll(It.IsAny<TreeScope>(), It.IsAny<IUIAutomationCondition>())).Returns(matches.Object);
        var scope = new ElementHandle("1", "uia3", native.Object);
        var provider = new Uia3Provider();

        await Assert.ThrowsAsync<TimeoutException>(() => provider.FindScopedElementAsync(Locator.ByName("x"), Session, scope));
        await Assert.ThrowsAsync<TimeoutException>(() => provider.FindScopedElementsAsync(Locator.ByName("x"), Session, scope));
    }

    // Any other failure mid-search is still just not found.
    [Fact]
    public async Task Uia3Find_SearchFailsOtherwise_IsNotFound()
    {
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.FindFirst(It.IsAny<TreeScope>(), It.IsAny<IUIAutomationCondition>())).Throws(new COMException("failed", unchecked((int)0x80004005)));

        Assert.Null(await new Uia3Provider().FindScopedElementAsync(Locator.ByName("x"), Session, new ElementHandle("1", "uia3", native.Object)));
    }

    // A walk skips what times out, at any of its reads, and keeps the rest; it notes the timeout so an XPath that then matches nothing isn't taken for an answer.
    [Theory]
    [InlineData("child")]
    [InlineData("sibling")]
    [InlineData("property")]
    public void Uia3WalkTree_TimesOut_KeepsTheRestAndNotesIt(string failingRead)
    {
        var root = new Mock<IUIAutomationElement>();
        root.Setup(e => e.GetRuntimeId()).Returns([1]);
        var child = new Mock<IUIAutomationElement>();
        child.Setup(e => e.GetRuntimeId()).Returns([2]);
        var walker = new Mock<IUIAutomationTreeWalker>();
        walker.Setup(w => w.GetFirstChildElement(root.Object)).Returns(child.Object);
        walker.Setup(w => w.GetFirstChildElement(child.Object)).Returns((IUIAutomationElement)null!);
        walker.Setup(w => w.GetNextSiblingElement(child.Object)).Returns((IUIAutomationElement)null!);
        if (failingRead == "child") walker.Setup(w => w.GetFirstChildElement(child.Object)).Throws(UiaTimeout());
        if (failingRead == "sibling") walker.Setup(w => w.GetNextSiblingElement(child.Object)).Throws(UiaTimeout());
        if (failingRead == "property") child.SetupGet(e => e.CurrentName).Throws(UiaTimeout());

        var timeouts = new List<Exception>();
        var snapshot = Uia3Provider.WalkTree(root.Object, walker.Object, 0, timeouts: timeouts);

        Assert.Equal("2", Assert.Single(snapshot.Children).Id);
        Assert.Single(timeouts);
    }

    // A path locator's walk does the same: the child that times out is skipped and noted, and its siblings still match.
    [Fact]
    public void Uia3ChildrenMatching_OneChildTimesOut_KeepsTheOthersAndNotesIt()
    {
        var parent = new Mock<IUIAutomationElement>();
        var slow = new Mock<IUIAutomationElement>();
        slow.SetupGet(e => e.CurrentControlType).Throws(UiaTimeout());
        var button = new Mock<IUIAutomationElement>();
        button.SetupGet(e => e.CurrentControlType).Returns(UIA_ControlTypeIds.UIA_ButtonControlTypeId);
        var walker = new Mock<IUIAutomationTreeWalker>();
        walker.Setup(w => w.GetFirstChildElement(parent.Object)).Returns(slow.Object);
        walker.Setup(w => w.GetNextSiblingElement(slow.Object)).Returns(button.Object);
        walker.Setup(w => w.GetNextSiblingElement(button.Object)).Returns((IUIAutomationElement)null!);
        var timeouts = new List<Exception>();

        var matches = Uia3Provider.ChildrenMatching(parent.Object, AutoMancerPathParser.Parse("Button")[0], walker.Object, timeouts);

        Assert.Same(button.Object, Assert.Single(matches));
        Assert.Single(timeouts);
    }

    // Any match is a valid answer even if part of the search timed out; only finding nothing reports the timeout.
    [Fact]
    public void Uia3WrapMatches_AfterATimeout_ThrowsOnlyWhenNothingMatched()
    {
        var match = new Mock<IUIAutomationElement>();
        match.Setup(e => e.GetRuntimeId()).Returns([42, 7]);
        var slow = new Mock<IUIAutomationElement>();
        slow.Setup(e => e.GetRuntimeId()).Throws(UiaTimeout());
        var provider = new Uia3Provider();

        Assert.Equal("42.7", Assert.Single(provider.WrapMatches([slow.Object, match.Object], [])).Id);
        Assert.Equal("42.7", Assert.Single(provider.WrapMatches([match.Object], [UiaTimeout()])).Id);
        Assert.Throws<COMException>(() => provider.WrapMatches([], [UiaTimeout()]));
        Assert.Empty(provider.WrapMatches([], []));
    }

    // The same rule for UIA2, whose elements can't be mocked and whose timeouts are TimeoutException: one slow match is skipped, and only finding nothing reports it.
    [Fact]
    public void WrapReadable_Uia2Timeout_SkipsOnlyThatMatch()
    {
        // Times out for "slow", can't identify "gone", and wraps anything else.
        static ElementHandle? Wrap(string match) => match switch
        {
            "slow" => throw new TimeoutException(),
            "gone" => null,
            _ => new ElementHandle(match, "uia2", new object()),
        };

        Assert.Equal("ok", Assert.Single(PropertyReader.WrapReadable(["slow", "gone", "ok"], Wrap, [])).Id);
        Assert.Throws<TimeoutException>(() => PropertyReader.WrapReadable(["slow", "gone"], Wrap, []));
        Assert.Empty(PropertyReader.WrapReadable(["gone"], Wrap, []));
    }
}
