// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Windows.Automation;
using AutoMancer.Engine.Core;
using Interop.UIAutomationClient;
using ExpandCollapseState = System.Windows.Automation.ExpandCollapseState;
using ToggleState = System.Windows.Automation.ToggleState;

namespace AutoMancer.Engine.Actions;

// Reports which of the readable UIA control patterns an element supports (Toggle, RangeValue, ExpandCollapse, SelectionItem, Grid, Scroll, Text, Window and more), with their current values.
public static class PatternDetailsAction
{
    // Returns one entry per supported pattern; empty for an element with none of them, including every Win32 handle.
    public static async Task<IReadOnlyList<PatternDetail>> GetAsync(ElementHandle element, CancellationToken ct = default)
    {
        var details = new List<PatternDetail>();
        var (toggle, expand, selectable, grid, more) = await Task.Run(() => Probe(element), ct);

        if (toggle is { } toggleState)
            details.Add(new("Toggle", [new("ToggleState", toggleState.ToString())]));
        // The rest read through the same functions the App getters use, so the two can't disagree.
        if (await RangeValueAction.GetValueAsync(element, ct) is { } range)
            details.Add(new("RangeValue", [new("Value", range.Value), new("Min", range.Minimum), new("Max", range.Maximum)]));
        if (expand is { } expandState)
            details.Add(new("ExpandCollapse", [new("ExpandCollapseState", expandState.ToString())]));
        if (selectable)
            details.Add(new("SelectionItem", [new("IsSelected", await SelectionAction.IsSelectedAsync(element, ct))]));
        if (grid)
            details.Add(new("Grid", [new("RowCount", await GridAction.GetRowCountAsync(element, ct)), new("ColumnCount", await GridAction.GetColumnCountAsync(element, ct))]));
        details.AddRange(more);
        return details;
    }

    // Reads the states with no existing getter, whether the selection and grid patterns are there at all, and the values of the remaining patterns.
    private static (ToggleState? Toggle, ExpandCollapseState? Expand, bool Selectable, bool Grid, List<PatternDetail> More) Probe(ElementHandle element)
    {
        try
        {
            switch (element.NativeHandle)
            {
                // The interop and managed enums share numeric values, so the cast gives readable names.
                case IUIAutomationElement uia3:
                    return (
                        uia3.GetCurrentPattern(UIA_PatternIds.UIA_TogglePatternId) is IUIAutomationTogglePattern t ? (ToggleState)(int)t.CurrentToggleState : null,
                        uia3.GetCurrentPattern(UIA_PatternIds.UIA_ExpandCollapsePatternId) is IUIAutomationExpandCollapsePattern e ? (ExpandCollapseState)(int)e.CurrentExpandCollapseState : null,
                        uia3.GetCurrentPattern(UIA_PatternIds.UIA_SelectionItemPatternId) is IUIAutomationSelectionItemPattern,
                        uia3.GetCurrentPattern(UIA_PatternIds.UIA_GridPatternId) is IUIAutomationGridPattern,
                        MoreUia3(uia3));
                case AutomationElement uia2:
                    return (
                        uia2.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle) ? ((TogglePattern)toggle).Current.ToggleState : null,
                        uia2.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expand) ? ((ExpandCollapsePattern)expand).Current.ExpandCollapseState : null,
                        uia2.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _),
                        uia2.TryGetCurrentPattern(GridPattern.Pattern, out _) || uia2.TryGetCurrentPattern(TablePattern.Pattern, out _),
                        MoreUia2(uia2));
                default:
                    return (null, null, false, false, []);
            }
        }
        catch (Exception ex) when (ElementInputHelpers.IsStaleFailure(ex, element))
        {
            throw ElementInputHelpers.Stale(element, ex);
        }
    }

    // The most selected text to show; the selection can be a whole document.
    private const int SelectionCap = 100;

    // Reads Scroll, Text, Window, Transform, Dock, Selection, Table, TableItem, GridItem and MultipleView from a UIA3 element, for those it supports.
    private static List<PatternDetail> MoreUia3(IUIAutomationElement el)
    {
        var more = new List<PatternDetail>();
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_ScrollPatternId) is IUIAutomationScrollPattern scroll)
            more.Add(ScrollDetail(scroll.CurrentHorizontalScrollPercent, scroll.CurrentVerticalScrollPercent, scroll.CurrentHorizontallyScrollable != 0, scroll.CurrentVerticallyScrollable != 0));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_TextPatternId) is IUIAutomationTextPattern text)
        {
            var support = text.SupportedTextSelection;
            var selected = new List<string>();
            // A provider with no selection support throws from GetSelection, so it isn't asked.
            if (support != Interop.UIAutomationClient.SupportedTextSelection.SupportedTextSelection_None && text.GetSelection() is { } ranges)
            {
                for (var i = 0; i < ranges.Length; i++)
                    selected.Add(ranges.GetElement(i).GetText(SelectionCap));
            }
            more.Add(TextDetail(Short(support), selected));
        }
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_WindowPatternId) is IUIAutomationWindowPattern window)
            more.Add(WindowDetail(Short(window.CurrentWindowVisualState), Short(window.CurrentWindowInteractionState), window.CurrentCanMaximize != 0, window.CurrentCanMinimize != 0, window.CurrentIsModal != 0, window.CurrentIsTopmost != 0));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_TransformPatternId) is IUIAutomationTransformPattern transform)
            more.Add(new("Transform", [new("CanMove", transform.CurrentCanMove != 0), new("CanResize", transform.CurrentCanResize != 0), new("CanRotate", transform.CurrentCanRotate != 0)]));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_DockPatternId) is IUIAutomationDockPattern dock)
            more.Add(new("Dock", [new("DockPosition", Short(dock.CurrentDockPosition))]));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_SelectionPatternId) is IUIAutomationSelectionPattern selectionPattern)
            more.Add(SelectionDetail(selectionPattern.CurrentCanSelectMultiple != 0, selectionPattern.CurrentIsSelectionRequired != 0, selectionPattern.GetCurrentSelection()?.Length ?? 0));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_TablePatternId) is IUIAutomationTablePattern table)
            more.Add(TableDetail(Short(table.CurrentRowOrColumnMajor), table.GetCurrentRowHeaders()?.Length ?? 0, table.GetCurrentColumnHeaders()?.Length ?? 0));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_TableItemPatternId) is IUIAutomationTableItemPattern tableItem)
            more.Add(TableItemDetail(tableItem.GetCurrentRowHeaderItems()?.Length ?? 0, tableItem.GetCurrentColumnHeaderItems()?.Length ?? 0));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_GridItemPatternId) is IUIAutomationGridItemPattern gridItem)
            more.Add(GridItemDetail(gridItem.CurrentRow, gridItem.CurrentColumn, gridItem.CurrentRowSpan, gridItem.CurrentColumnSpan));
        if (el.GetCurrentPattern(UIA_PatternIds.UIA_MultipleViewPatternId) is IUIAutomationMultipleViewPattern view)
            more.Add(new("MultipleView", [new("CurrentView", view.GetViewName(view.CurrentCurrentView))]));
        return more;
    }

    // Reads the same patterns from a UIA2 element, for those it supports.
    private static List<PatternDetail> MoreUia2(AutomationElement el)
    {
        var more = new List<PatternDetail>();
        if (el.TryGetCurrentPattern(ScrollPattern.Pattern, out var scroll))
        {
            var s = ((ScrollPattern)scroll).Current;
            more.Add(ScrollDetail(s.HorizontalScrollPercent, s.VerticalScrollPercent, s.HorizontallyScrollable, s.VerticallyScrollable));
        }
        if (el.TryGetCurrentPattern(TextPattern.Pattern, out var text))
        {
            var textPattern = (TextPattern)text;
            var support = textPattern.SupportedTextSelection;
            var selected = new List<string>();
            // A provider with no selection support throws from GetSelection, so it isn't asked.
            if (support != System.Windows.Automation.SupportedTextSelection.None)
            {
                foreach (var range in textPattern.GetSelection())
                    selected.Add(range.GetText(SelectionCap));
            }
            more.Add(TextDetail(support.ToString(), selected));
        }
        if (el.TryGetCurrentPattern(WindowPattern.Pattern, out var window))
        {
            var w = ((WindowPattern)window).Current;
            more.Add(WindowDetail(w.WindowVisualState.ToString(), w.WindowInteractionState.ToString(), w.CanMaximize, w.CanMinimize, w.IsModal, w.IsTopmost));
        }
        if (el.TryGetCurrentPattern(TransformPattern.Pattern, out var transform))
        {
            var t = ((TransformPattern)transform).Current;
            more.Add(new("Transform", [new("CanMove", t.CanMove), new("CanResize", t.CanResize), new("CanRotate", t.CanRotate)]));
        }
        if (el.TryGetCurrentPattern(DockPattern.Pattern, out var dock))
            more.Add(new("Dock", [new("DockPosition", ((DockPattern)dock).Current.DockPosition.ToString())]));
        if (el.TryGetCurrentPattern(SelectionPattern.Pattern, out var selection))
        {
            var s = ((SelectionPattern)selection).Current;
            more.Add(SelectionDetail(s.CanSelectMultiple, s.IsSelectionRequired, s.GetSelection().Length));
        }
        if (el.TryGetCurrentPattern(TablePattern.Pattern, out var table))
        {
            var t = ((TablePattern)table).Current;
            more.Add(TableDetail(t.RowOrColumnMajor.ToString(), t.GetRowHeaders().Length, t.GetColumnHeaders().Length));
        }
        if (el.TryGetCurrentPattern(TableItemPattern.Pattern, out var tableItem))
        {
            var t = ((TableItemPattern)tableItem).Current;
            more.Add(TableItemDetail(t.GetRowHeaderItems().Length, t.GetColumnHeaderItems().Length));
        }
        if (el.TryGetCurrentPattern(GridItemPattern.Pattern, out var gridItem))
        {
            var g = ((GridItemPattern)gridItem).Current;
            more.Add(GridItemDetail(g.Row, g.Column, g.RowSpan, g.ColumnSpan));
        }
        if (el.TryGetCurrentPattern(MultipleViewPattern.Pattern, out var view))
        {
            var v = (MultipleViewPattern)view;
            more.Add(new("MultipleView", [new("CurrentView", v.Current.GetSupportedViews().Contains(v.Current.CurrentView) ? v.GetViewName(v.Current.CurrentView) : v.Current.CurrentView.ToString())]));
        }
        return more;
    }

    // An interop enum's name without its type prefix, such as WindowVisualState_Normal as Normal; managed enums have no prefix and pass through.
    private static string Short(object value) => value.ToString()![(value.ToString()!.LastIndexOf('_') + 1)..];

    // The Scroll pattern's two positions (as percentages, or none when that axis can't scroll).
    private static PatternDetail ScrollDetail(double horizontal, double vertical, bool horizontally, bool vertically) => new("Scroll",
    [
        new("HorizontalPercent", horizontally && horizontal >= 0 ? Math.Round(horizontal, 1) : "none"), new("VerticalPercent", vertically && vertical >= 0 ? Math.Round(vertical, 1) : "none"),
    ]);

    // The Text pattern's selection support and the selected text on one line, or empty when nothing is selected.
    private static PatternDetail TextDetail(string supportedSelection, IEnumerable<string> selected) => new("Text",
    [
        new("SelectionSupport", supportedSelection),
        new("Selected", System.Text.RegularExpressions.Regex.Replace(string.Concat(selected), @"\s+", " ").Trim()),
    ]);

    // The Window pattern's visual and interaction state and what the window allows.
    private static PatternDetail WindowDetail(string visual, string interaction, bool canMaximize, bool canMinimize, bool modal, bool topmost) => new("Window",
    [
        new("VisualState", visual), new("InteractionState", interaction), new("CanMaximize", canMaximize), new("CanMinimize", canMinimize), new("IsModal", modal), new("IsTopmost", topmost),
    ]);

    // The Selection pattern's rules and how many items are selected.
    private static PatternDetail SelectionDetail(bool multiple, bool required, int selected) => new("Selection",
    [
        new("CanSelectMultiple", multiple), new("IsSelectionRequired", required), new("SelectedCount", selected),
    ]);

    // The Table pattern's ordering and header counts.
    private static PatternDetail TableDetail(string major, int rowHeaders, int columnHeaders) => new("Table",
    [
        new("RowOrColumnMajor", major), new("RowHeaders", rowHeaders), new("ColumnHeaders", columnHeaders),
    ]);

    // The TableItem pattern's header counts.
    private static PatternDetail TableItemDetail(int rowHeaders, int columnHeaders) => new("TableItem",
    [
        new("RowHeaders", rowHeaders), new("ColumnHeaders", columnHeaders),
    ]);

    // The GridItem pattern's cell position and span.
    private static PatternDetail GridItemDetail(int row, int column, int rowSpan, int columnSpan) => new("GridItem",
    [
        new("Row", row), new("Column", column), new("RowSpan", rowSpan), new("ColumnSpan", columnSpan),
    ]);
}
