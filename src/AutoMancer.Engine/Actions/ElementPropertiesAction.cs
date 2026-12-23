// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Windows.Automation;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Providers;
using Interop.UIAutomationClient;

namespace AutoMancer.Engine.Actions;

// Reads an element's identity, focus and flag properties and the full list of control patterns it supports.
public static class ElementPropertiesAction
{
    // The UIA pattern ids and names, grouped by what they do so Supports lists related patterns together; the ids are fixed by the UI Automation specification.
    private static readonly (int Id, string Name)[] Patterns =
    [
        // Acting on or setting a value.
        (10000, "Invoke"), (10015, "Toggle"), (10005, "ExpandCollapse"), (10002, "Value"), (10003, "RangeValue"),
        // Selecting items.
        (10001, "Selection"), (10010, "SelectionItem"),
        // Grids, tables and collections.
        (10006, "Grid"), (10007, "GridItem"), (10012, "Table"), (10013, "TableItem"), (10008, "MultipleView"), (10019, "ItemContainer"), (10020, "VirtualizedItem"),
        // Scrolling, windows and placement.
        (10004, "Scroll"), (10017, "ScrollItem"), (10009, "Window"), (10016, "Transform"), (10028, "Transform2"), (10011, "Dock"),
        // Text and its annotations.
        (10014, "Text"), (10024, "Text2"), (10029, "TextChild"), (10032, "TextEdit"), (10023, "Annotation"), (10025, "Styles"),
        // Spreadsheets.
        (10026, "Spreadsheet"), (10027, "SpreadsheetItem"),
        // Everything else.
        (10018, "LegacyIAccessible"), (10021, "SynchronizedInput"), (10022, "ObjectModel"), (10030, "Drag"), (10031, "DropTarget"), (10033, "CustomNavigation"),
    ];

    // Returns the element's properties, or null for a handle no provider here can read them from.
    public static async Task<ElementProperties?> GetAsync(ElementHandle element, CancellationToken ct = default)
    {
        try { return await Task.Run(() => Read(element), ct); }
        catch (Exception ex) when (ElementInputHelpers.IsStaleFailure(ex, element)) { throw ElementInputHelpers.Stale(element, ex); }
    }

    // Reads the properties from whichever UIA version or Win32 window the handle came from.
    private static ElementProperties? Read(ElementHandle element)
    {
        switch (element.NativeHandle)
        {
            case IUIAutomationElement uia3:
                return new ElementProperties(
                    uia3.CurrentProcessId, (long)uia3.CurrentNativeWindowHandle, Text(uia3.CurrentFrameworkId), Text(uia3.CurrentLocalizedControlType),
                    uia3.CurrentHasKeyboardFocus != 0, uia3.CurrentIsKeyboardFocusable != 0, Text(uia3.CurrentAccessKey), Text(uia3.CurrentAcceleratorKey),
                    Text(uia3.CurrentHelpText), Text(uia3.CurrentItemStatus), uia3.CurrentIsPassword != 0, uia3.CurrentIsContentElement != 0, uia3.CurrentIsControlElement != 0,
                    uia3.CurrentOrientation.ToString().Replace("OrientationType_", ""),
                    [.. Patterns.Where(p => uia3.GetCurrentPattern(p.Id) is not null).Select(p => p.Name)]);
            case AutomationElement uia2:
                var c = uia2.Current;
                return new ElementProperties(
                    c.ProcessId, c.NativeWindowHandle, Text(c.FrameworkId), Text(c.LocalizedControlType),
                    c.HasKeyboardFocus, c.IsKeyboardFocusable, Text(c.AccessKey), Text(c.AcceleratorKey),
                    Text(c.HelpText), Text(c.ItemStatus), c.IsPassword, c.IsContentElement, c.IsControlElement,
                    c.Orientation.ToString(),
                    [.. uia2.GetSupportedPatterns().Select(p => p.ProgrammaticName.Replace("PatternIdentifiers.Pattern", ""))]);
            case IntPtr window:
                NativeMethods.GetWindowThreadProcessId(window, out var pid);
                return new ElementProperties((int)pid, (long)window, "Win32", null, null, null, null, null, null, null, null, null, null, null, []);
            default:
                return null;
        }
    }

    // An empty string as null, so "has no help text" and "not reported" look the same to a caller.
    private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
