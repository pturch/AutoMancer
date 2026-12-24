// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Errors;
using AutoMancer.Engine.Providers;
using Interop.UIAutomationClient;
using Moq;

namespace AutoMancer.Engine.Tests.Actions;

// Checks the pattern values and properties the inspector reads, against mocked UIA3 elements and a Win32 handle, so no live UI is involved.
public sealed class PatternDetailsActionTests
{
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();

    // An element that supports exactly the patterns given, keyed by UIA pattern id.
    private static ElementHandle Element(params (int Id, object Pattern)[] patterns)
    {
        var native = new Mock<IUIAutomationElement>();
        foreach (var (id, pattern) in patterns)
            native.Setup(e => e.GetCurrentPattern(id)).Returns(pattern);
        return new ElementHandle("1", "uia3", native.Object) { Provider = new Uia3Provider() };
    }

    // The values of one named pattern, as name=value pairs.
    private static Dictionary<string, object> Values(IReadOnlyList<PatternDetail> details, string pattern)
        => Assert.Single(details, d => d.Name == pattern).Values.ToDictionary(v => v.Key, v => v.Value);

    // A UIA array of the given length.
    private static IUIAutomationElementArray ElementArray(int length)
        => Mock.Of<IUIAutomationElementArray>(a => a.Length == length);

    // A Win32 window handle has no patterns, so the details are empty rather than an error.
    [Fact]
    public async Task GetAsync_Win32Handle_IsEmpty()
    {
        var element = new ElementHandle("1", "win32", GetDesktopWindow());

        Assert.Empty(await PatternDetailsAction.GetAsync(element));
    }

    // A Win32 window's properties name the framework and the handle and list no patterns.
    [Fact]
    public async Task GetPropertiesAsync_Win32Handle_ReportsFrameworkAndHandle()
    {
        var window = GetDesktopWindow();
        var element = new ElementHandle("1", "win32", window);

        var properties = await ElementPropertiesAction.GetAsync(element);

        Assert.NotNull(properties);
        Assert.Equal("Win32", properties.Value.FrameworkId);
        Assert.Equal((long)window, properties.Value.WindowHandle);
        Assert.Empty(properties.Value.SupportedPatterns!);
    }

    // A handle no provider owns has no properties.
    [Fact]
    public async Task GetPropertiesAsync_UnknownHandle_IsNull()
        => Assert.Null(await ElementPropertiesAction.GetAsync(new ElementHandle("1", "x", new object())));

    // An element that left the tree while its patterns were read is reported as stale, for both reads.
    [Fact]
    public async Task Reads_ElementGone_ThrowStaleElementError()
    {
        var native = new Mock<IUIAutomationElement>();
        native.Setup(e => e.GetCurrentPattern(It.IsAny<int>())).Throws(new COMException("gone", unchecked((int)0x80040201)));
        native.SetupGet(e => e.CurrentProcessId).Throws(new COMException("gone", unchecked((int)0x80040201)));
        var element = new ElementHandle("1", "uia3", native.Object) { Provider = new Uia3Provider() };

        await Assert.ThrowsAsync<StaleElementError>(() => PatternDetailsAction.GetAsync(element));
        await Assert.ThrowsAsync<StaleElementError>(() => ElementPropertiesAction.GetAsync(element));
    }

    // Scroll reports percentages rounded to a tenth, and "none" for an axis that can't scroll.
    [Fact]
    public async Task GetAsync_Scroll_ReportsPercentagesAndNoneForAFixedAxis()
    {
        var scroll = Mock.Of<IUIAutomationScrollPattern>(s => s.CurrentHorizontalScrollPercent == 12.34 && s.CurrentVerticalScrollPercent == -1.0
            && s.CurrentHorizontallyScrollable == 1 && s.CurrentVerticallyScrollable == 0);

        var values = Values(await PatternDetailsAction.GetAsync(Element((UIA_PatternIds.UIA_ScrollPatternId, scroll))), "Scroll");

        Assert.Equal(12.3, values["HorizontalPercent"]);
        Assert.Equal("none", values["VerticalPercent"]);
    }

    // A Text pattern with no selection support is not asked for its selection, which such providers throw on.
    [Fact]
    public async Task GetAsync_TextWithoutSelectionSupport_DoesNotReadTheSelection()
    {
        var text = new Mock<IUIAutomationTextPattern>();
        text.SetupGet(t => t.SupportedTextSelection).Returns(SupportedTextSelection.SupportedTextSelection_None);
        text.Setup(t => t.GetSelection()).Throws(new COMException("not supported", unchecked((int)0x80004005)));

        var values = Values(await PatternDetailsAction.GetAsync(Element((UIA_PatternIds.UIA_TextPatternId, text.Object))), "Text");

        Assert.Equal("None", values["SelectionSupport"]);
        Assert.Equal("", values["Selected"]);
        text.Verify(t => t.GetSelection(), Times.Never);
    }

    // The selected text is squeezed onto one line, and the support level loses its interop prefix.
    [Fact]
    public async Task GetAsync_TextWithSelection_ReportsTheSelectedTextOnOneLine()
    {
        var range = new Mock<IUIAutomationTextRange>();
        range.Setup(r => r.GetText(100)).Returns("hello\r\n   world");
        var ranges = new Mock<IUIAutomationTextRangeArray>();
        ranges.SetupGet(a => a.Length).Returns(1);
        ranges.Setup(a => a.GetElement(0)).Returns(range.Object);
        var text = new Mock<IUIAutomationTextPattern>();
        text.SetupGet(t => t.SupportedTextSelection).Returns(SupportedTextSelection.SupportedTextSelection_Single);
        text.Setup(t => t.GetSelection()).Returns(ranges.Object);

        var values = Values(await PatternDetailsAction.GetAsync(Element((UIA_PatternIds.UIA_TextPatternId, text.Object))), "Text");

        Assert.Equal("Single", values["SelectionSupport"]);
        Assert.Equal("hello world", values["Selected"]);
    }

    // Window reports its states without the interop prefix, and what it allows.
    [Fact]
    public async Task GetAsync_Window_ReportsStatesAndFlags()
    {
        var window = Mock.Of<IUIAutomationWindowPattern>(w => w.CurrentWindowVisualState == WindowVisualState.WindowVisualState_Maximized
            && w.CurrentWindowInteractionState == WindowInteractionState.WindowInteractionState_Running
            && w.CurrentCanMaximize == 0 && w.CurrentCanMinimize == 1 && w.CurrentIsModal == 1 && w.CurrentIsTopmost == 0);

        var values = Values(await PatternDetailsAction.GetAsync(Element((UIA_PatternIds.UIA_WindowPatternId, window))), "Window");

        Assert.Equal("Maximized", values["VisualState"]);
        Assert.Equal("Running", values["InteractionState"]);
        Assert.Equal(false, values["CanMaximize"]);
        Assert.Equal(true, values["CanMinimize"]);
        Assert.Equal(true, values["IsModal"]);
        Assert.Equal(false, values["IsTopmost"]);
    }

    // Transform and Dock report their flags and position.
    [Fact]
    public async Task GetAsync_TransformAndDock_ReportFlagsAndPosition()
    {
        var transform = Mock.Of<IUIAutomationTransformPattern>(t => t.CurrentCanMove == 1 && t.CurrentCanResize == 0 && t.CurrentCanRotate == 1);
        var dock = Mock.Of<IUIAutomationDockPattern>(d => d.CurrentDockPosition == DockPosition.DockPosition_Left);

        var details = await PatternDetailsAction.GetAsync(Element((UIA_PatternIds.UIA_TransformPatternId, transform), (UIA_PatternIds.UIA_DockPatternId, dock)));

        var transformValues = Values(details, "Transform");
        Assert.Equal(true, transformValues["CanMove"]);
        Assert.Equal(false, transformValues["CanResize"]);
        Assert.Equal(true, transformValues["CanRotate"]);
        Assert.Equal("Left", Values(details, "Dock")["DockPosition"]);
    }

    // Selection reports its rules and how many items are selected; Table and TableItem report their ordering and header counts.
    [Fact]
    public async Task GetAsync_SelectionTableAndTableItem_ReportRulesAndCounts()
    {
        var selection = Mock.Of<IUIAutomationSelectionPattern>(s => s.CurrentCanSelectMultiple == 1 && s.CurrentIsSelectionRequired == 0 && s.GetCurrentSelection() == ElementArray(3));
        var table = Mock.Of<IUIAutomationTablePattern>(t => t.CurrentRowOrColumnMajor == RowOrColumnMajor.RowOrColumnMajor_ColumnMajor
            && t.GetCurrentRowHeaders() == ElementArray(2) && t.GetCurrentColumnHeaders() == ElementArray(5));
        var tableItem = Mock.Of<IUIAutomationTableItemPattern>(t => t.GetCurrentRowHeaderItems() == ElementArray(1) && t.GetCurrentColumnHeaderItems() == ElementArray(4));

        var details = await PatternDetailsAction.GetAsync(Element(
            (UIA_PatternIds.UIA_SelectionPatternId, selection), (UIA_PatternIds.UIA_TablePatternId, table), (UIA_PatternIds.UIA_TableItemPatternId, tableItem)));

        var selectionValues = Values(details, "Selection");
        Assert.Equal(true, selectionValues["CanSelectMultiple"]);
        Assert.Equal(false, selectionValues["IsSelectionRequired"]);
        Assert.Equal(3, selectionValues["SelectedCount"]);
        var tableValues = Values(details, "Table");
        Assert.Equal("ColumnMajor", tableValues["RowOrColumnMajor"]);
        Assert.Equal(2, tableValues["RowHeaders"]);
        Assert.Equal(5, tableValues["ColumnHeaders"]);
        var itemValues = Values(details, "TableItem");
        Assert.Equal(1, itemValues["RowHeaders"]);
        Assert.Equal(4, itemValues["ColumnHeaders"]);
    }

    // MultipleView reports the name of the current view.
    [Fact]
    public async Task GetAsync_MultipleView_ReportsTheCurrentViewName()
    {
        var view = new Mock<IUIAutomationMultipleViewPattern>();
        view.SetupGet(v => v.CurrentCurrentView).Returns(2);
        view.Setup(v => v.GetViewName(2)).Returns("Details");

        var values = Values(await PatternDetailsAction.GetAsync(Element((UIA_PatternIds.UIA_MultipleViewPatternId, view.Object))), "MultipleView");

        Assert.Equal("Details", values["CurrentView"]);
    }
}
