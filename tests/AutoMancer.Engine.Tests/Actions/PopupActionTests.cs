// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Diagnostics;
using System.Runtime.InteropServices;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using Interop.UIAutomationClient;
using Moq;

namespace AutoMancer.Engine.Tests.Actions;

// PopupAction's candidate search against a mocked UIA3 window, with no live UI.
public sealed class PopupActionTests
{
    // Without expect, each popup type is searched for separately: the first timing out mustn't lose what the later ones find.
    [Fact]
    public async Task FindOnScreenCandidates_OnePopupTypeTimesOut_KeepsTheOthers()
    {
        var popup = new Mock<IUIAutomationElement>();
        popup.Setup(e => e.GetRuntimeId()).Returns([42, 7]);
        var matches = new Mock<IUIAutomationElementArray>();
        matches.SetupGet(m => m.Length).Returns(1);
        matches.Setup(m => m.GetElement(0)).Returns(popup.Object);
        var window = new Mock<IUIAutomationElement>();
        var searches = 0;
        window.Setup(e => e.FindAll(It.IsAny<TreeScope>(), It.IsAny<IUIAutomationCondition>()))
            .Returns(() => ++searches == 1 ? throw new COMException("Operation timed out.", unchecked((int)0x80131505)) : matches.Object);
        var session = AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1);

        var found = await PopupAction.FindOnScreenCandidatesAsync(session, null, new ElementHandle("1", "uia3", window.Object), default);

        Assert.Equal(4, searches);
        Assert.Equal(3, found.Count());
    }

    // A popup's contents timing out means not found yet, so detection polls again; any answer that did come back counts.
    [Fact]
    public async Task Contains_SearchTimesOut_IsNo()
    {
        var slow = new Mock<IElementProvider>();
        slow.Setup(p => p.FindScopedElementAsync(It.IsAny<Locator>(), It.IsAny<AppSession>(), It.IsAny<ElementHandle>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        var found = new Mock<IElementProvider>();
        found.Setup(p => p.FindScopedElementAsync(It.IsAny<Locator>(), It.IsAny<AppSession>(), It.IsAny<ElementHandle>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ElementHandle("2", "uia3", new object()));
        var session = AppSession.CreateForTesting(Process.GetCurrentProcess(), (IntPtr)1);
        var popup = new ElementHandle("1", "uia3", new object());

        Assert.False(await PopupAction.ContainsAsync(slow.Object, popup, Locator.ByName("x"), session, default));
        Assert.True(await PopupAction.ContainsAsync(found.Object, popup, Locator.ByName("x"), session, default));
    }
}
