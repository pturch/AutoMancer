// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using System.Windows.Automation;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Operators;

namespace AutoMancer.Engine.Providers;

// Finds elements via the managed System.Windows.Automation API — the second provider in the fallback chain, used when UIA3 returns nothing.
public sealed class Uia2Provider : IElementProvider, IElementIdentity
{
    public string ProviderName => "uia2";

    private const int MaxTreeDepth = 20;

    // ---- Control type maps ----

    // AutoMancer's control type names mapped to System.Windows.Automation.ControlType values.
    private static readonly Dictionary<string, ControlType> ControlTypeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Button"] = ControlType.Button,
        ["Calendar"] = ControlType.Calendar,
        ["CheckBox"] = ControlType.CheckBox,
        ["ComboBox"] = ControlType.ComboBox,
        ["Edit"] = ControlType.Edit,
        ["Hyperlink"] = ControlType.Hyperlink,
        ["Image"] = ControlType.Image,
        ["ListItem"] = ControlType.ListItem,
        ["List"] = ControlType.List,
        ["Menu"] = ControlType.Menu,
        ["MenuBar"] = ControlType.MenuBar,
        ["MenuItem"] = ControlType.MenuItem,
        ["ProgressBar"] = ControlType.ProgressBar,
        ["RadioButton"] = ControlType.RadioButton,
        ["ScrollBar"] = ControlType.ScrollBar,
        ["Slider"] = ControlType.Slider,
        ["Spinner"] = ControlType.Spinner,
        ["StatusBar"] = ControlType.StatusBar,
        ["Tab"] = ControlType.Tab,
        ["TabItem"] = ControlType.TabItem,
        ["Text"] = ControlType.Text,
        ["ToolBar"] = ControlType.ToolBar,
        ["ToolTip"] = ControlType.ToolTip,
        ["Tree"] = ControlType.Tree,
        ["TreeItem"] = ControlType.TreeItem,
        ["Custom"] = ControlType.Custom,
        ["Group"] = ControlType.Group,
        ["Thumb"] = ControlType.Thumb,
        ["DataGrid"] = ControlType.DataGrid,
        ["DataItem"] = ControlType.DataItem,
        ["Document"] = ControlType.Document,
        ["SplitButton"] = ControlType.SplitButton,
        ["Window"] = ControlType.Window,
        ["Pane"] = ControlType.Pane,
        ["Header"] = ControlType.Header,
        ["HeaderItem"] = ControlType.HeaderItem,
        ["Table"] = ControlType.Table,
        ["TitleBar"] = ControlType.TitleBar,
        ["Separator"] = ControlType.Separator,
    };

    // Reverse of ControlTypeMap — turns a resolved element's ControlType.Id back into its AutoMancer name.
    private static readonly Dictionary<int, string> ControlTypeNames =
        ControlTypeMap.GroupBy(kv => kv.Value.Id).ToDictionary(g => g.Key, g => g.First().Key);

    // ---- IElementProvider implementation (public) + supporting private helpers ----

    // Resolves the session's root: its RootElement (null if another provider wrapped it — never the window instead, which would search outside the popup), else its window's element; null if that handle is invalid or destroyed (FromHandle can throw ElementNotAvailableException for one). Throws StaleElementError only for a closed RootElement.
    private static AutomationElement? TryGetRoot(AppSession session)
    {
        session.ThrowIfRootClosed();
        if (session.RootElement is { } root)
            return root.NativeHandle as AutomationElement;
        try { return AutomationElement.FromHandle(session.RootWindowHandle); }
        catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or COMException) { return null; }
    }

    // Finds the first descendant of scope (or the session's root window when scope is null) matching the locator; null if none match, but throws StaleElementError when a non-null scope is itself gone.
    private Task<ElementHandle?> FindFirstAsync(ElementHandle? scope, Locator locator, AppSession session, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var condition = BuildCondition(locator);
            if (condition is null)
                return (ElementHandle?)null;

            var element = scope is null ? TryGetRoot(session) : scope.NativeHandle as AutomationElement;
            if (element is null) return (ElementHandle?)null;

            // A stale element mid-search can abort FindFirst entirely — treat that as not-found instead of throwing, unless it's the scope itself that's gone.
            try
            {
                var found = element.FindFirst(TreeScope.Descendants, condition);
                if (found is null)
                {
                    // FindFirst returns null rather than throwing when scope is gone, so only a liveness probe can tell "scope died" from "nothing matches".
                    ElementInputHelpers.ThrowIfScopeGone(scope, null);
                    return null;
                }

                return Wrap(found); // a match was located, but Wrap can still be null if it went stale before we could read it
            }
            catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or COMException)
            {
                ElementInputHelpers.ThrowIfScopeGone(scope, ex);
                return null;
            }
        }, ct);
    }

    // Finds every descendant of scope (or the session's root window when scope is null) matching the locator; empty if none match or a dynamic app invalidates an element mid-search, but throws StaleElementError when a non-null scope is itself gone.
    private Task<IReadOnlyList<ElementHandle>> FindAllAsync(ElementHandle? scope, Locator locator, AppSession session, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var condition = BuildCondition(locator);
            if (condition is null)
                return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();

            var element = scope is null ? TryGetRoot(session) : scope.NativeHandle as AutomationElement;
            if (element is null)
                return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();

            try
            {
                var matches = element.FindAll(TreeScope.Descendants, condition);
                // FindAll returns empty rather than throwing when scope is gone, so only a liveness probe can tell "scope died" from "nothing matches".
                if (matches.Count == 0)
                    ElementInputHelpers.ThrowIfScopeGone(scope, null);

                // A match that times out is skipped, so one slow match doesn't lose the rest.
                return (IReadOnlyList<ElementHandle>)PropertyReader.WrapReadable(matches.Cast<AutomationElement>(), Wrap, timeouts: []);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or COMException)
            {
                // A descendant invalidated mid-search can throw too — blame the scope only if it's actually the one that's gone.
                ElementInputHelpers.ThrowIfScopeGone(scope, ex);
                return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();
            }
        }, ct);
    }

    // Finds the first descendant of the session's root window matching the locator; null if none match — never throws.
    public Task<ElementHandle?> FindElementAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
        FindFirstAsync(null, locator, session, ct);

    // Finds every descendant of the session's root window matching the locator; empty if none match or a dynamic app invalidates an element mid-search.
    public Task<IReadOnlyList<ElementHandle>> FindElementsAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
        FindAllAsync(null, locator, session, ct);

    // Finds the first descendant of scope's subtree matching the locator; null if none match, or scope's NativeHandle came from a different provider, StaleElementError if scope is gone.
    public Task<ElementHandle?> FindScopedElementAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) =>
        FindFirstAsync(scope, locator, session, ct);

    // Finds every descendant of scope's subtree matching the locator; empty if none match or scope came from a different provider, StaleElementError if scope is gone.
    public Task<IReadOnlyList<ElementHandle>> FindScopedElementsAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) =>
        FindAllAsync(scope, locator, session, ct);

    // Returns element's control-view parent, the UIA2 equivalent of Uia3Provider's; null at the top, for an element from a different provider, or when the read fails.
    public Task<ElementHandle?> FindParentAsync(ElementHandle element, AppSession session, CancellationToken ct = default) => Task.Run(() =>
    {
        if (element.NativeHandle is not AutomationElement uia2)
            return (ElementHandle?)null;
        try { return TreeWalker.ControlViewWalker.GetParent(uia2) is { } parent ? Wrap(parent) : null; }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { return null; }
    }, ct);

    // Snapshots the element tree rooted at the session's window using TreeWalker.ControlViewWalker.
    public Task<IReadOnlyList<ElementSnapshot>> SnapshotTreeAsync(AppSession session, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var root = TryGetRoot(session);
            if (root is null)
                return (IReadOnlyList<ElementSnapshot>)Array.Empty<ElementSnapshot>();

            return (IReadOnlyList<ElementSnapshot>)[WalkTree(root, TreeWalker.ControlViewWalker, 0)];
        }, ct);
    }

    // Recursively builds a snapshot of an element and its children (defensive reads, since dynamic apps like Task Manager can invalidate elements mid-walk), stopping at MaxTreeDepth.
    private static ElementSnapshot WalkTree(AutomationElement element, TreeWalker walker, int depth, List<AutomationElement>? live = null)
    {
        // Pre-order, before the children, so an element's index here equals its flat index in the snapshot.
        live?.Add(element);
        var children = new List<ElementSnapshot>();
        if (depth < MaxTreeDepth)
        {
            AutomationElement? child = null;
            try { child = walker.GetFirstChild(element); } catch { }
            while (child is not null)
            {
                try { children.Add(WalkTree(child, walker, depth + 1, live)); } catch { }
                AutomationElement? next = null;
                try { next = walker.GetNextSibling(child); } catch { }
                child = next;
            }
        }

        // Read all properties in one block; if the element goes stale partway through, use whatever was captured.
        string id = "", name = "", automationId = "", className = "", controlTypeName = "Unknown";
        Rect rect = default;
        try
        {
            id = GetRuntimeId(element);
            var props = element.Current;
            name = props.Name;
            automationId = props.AutomationId;
            className = props.ClassName;
            controlTypeName = ControlTypeNames.GetValueOrDefault(props.ControlType.Id, "Unknown");
            rect = ToRect(props.BoundingRectangle);
        }
        catch { }

        return new ElementSnapshot(id, name, automationId, className, controlTypeName, rect, children);
    }

    // True when both handles are UIA2 elements that UIA itself reports as the same element.
    bool IElementIdentity.IsSameElement(ElementHandle a, ElementHandle b) =>
        a.NativeHandle is AutomationElement x && b.NativeHandle is AutomationElement y && Automation.Compare(x, y);

    // Snapshots the tree in one walk, recording live elements beside their nodes, and returns it with the Id of the node UIA says is target.
    Task<(IReadOnlyList<ElementSnapshot> Tree, string TargetId)?> IElementIdentity.SnapshotLocatingAsync(ElementHandle target, AppSession session, CancellationToken ct) => Task.Run(() =>
    {
        if (target.NativeHandle is not AutomationElement native || TryGetRoot(session) is not { } root)
            return ((IReadOnlyList<ElementSnapshot> Tree, string TargetId)?)null;
        var live = new List<AutomationElement>();
        var snapshot = WalkTree(root, TreeWalker.ControlViewWalker, 0, live);
        var index = live.FindIndex(e => Automation.Compare(e, native));
        return index < 0 ? null : ([snapshot], snapshot.DescendantsAndSelf().ElementAt(index).Id);
    }, ct);

    // ---- Internal: exposed only for BuildConditionParityTests, otherwise an implementation detail of the finders above ----

    // Builds a UIA2 property condition for the locator's strategy; null if the strategy or control type name isn't recognized. Internal (not private) so BuildConditionParityTests can call it directly.
    internal static Condition? BuildCondition(Locator locator) => locator.Strategy switch
    {
        LocatorStrategy.Name => new PropertyCondition(AutomationElement.NameProperty, locator.Value),
        LocatorStrategy.AutomationId => new PropertyCondition(AutomationElement.AutomationIdProperty, locator.Value),
        LocatorStrategy.ClassName => new PropertyCondition(AutomationElement.ClassNameProperty, locator.Value),
        LocatorStrategy.ControlType => ControlTypeMap.TryGetValue(locator.Value, out var controlType)
            ? new PropertyCondition(AutomationElement.ControlTypeProperty, controlType)
            : null,
        LocatorStrategy.RuntimeId => ParseRuntimeId(locator.Value) is int[] id
            ? new PropertyCondition(AutomationElement.RuntimeIdProperty, id)
            : null,
        LocatorStrategy.Property => LookupProperty(locator.Value) is AutomationProperty property
            ? new PropertyCondition(property, locator.PropertyValue)
            : null,
        _ => null,
    };

    // Null for a custom property, since UIA2's managed registry only knows built-in ones — PropertyCondition throws on a null property, so this keeps that check out of BuildCondition's switch.
    private static AutomationProperty? LookupProperty(string value) =>
        int.TryParse(value, out var propertyId) ? AutomationProperty.LookupById(propertyId) : null;

    // Parses a dotted RuntimeId string (e.g. "42.333896.3.1") back to int[] for use in a UIA2 property condition.
    private static int[]? ParseRuntimeId(string value)
    {
        try { return value.Split('.').Select(int.Parse).ToArray(); }
        catch { return null; }
    }

    // ---- Private helpers ----

    private static readonly Uia2Operator _op = new();

    // Wraps a live UIA2 element as an ElementHandle; null only if identity can't be read; a property the provider fails leaves only that field blank.
    internal ElementHandle? Wrap(AutomationElement element)
    {
        string id;
        // Without an identity it is treated as not found; a TimeoutException is let through, since the app not answering says nothing about whether the element is there.
        try { id = GetRuntimeId(element); }
        catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or COMException) { return null; }
        if (id.Length == 0)
            return null;

        var reader = new PropertyReader();
        return new ElementHandle(id, "uia2", element)
        {
            Name = reader.Read(() => element.Current.Name, ""),
            AutomationId = reader.Read(() => element.Current.AutomationId, ""),
            ClassName = reader.Read(() => element.Current.ClassName, ""),
            ControlType = reader.Read(() => ControlTypeNames.GetValueOrDefault(element.Current.ControlType.Id, "Unknown"), "Unknown"),
            BoundingRect = reader.Read(() => ToRect(element.Current.BoundingRectangle), default),
            IsEnabled = reader.Read(() => element.Current.IsEnabled, false),
            IsOffscreen = reader.Read(() => element.Current.IsOffscreen, false),
            ProcessId = reader.Read(() => element.Current.ProcessId, 0),
            ReadTimedOut = reader.TimedOut, // last, once every read above has run
            Provider = this,
            Operator = _op,
        };
    }

    // Converts a UIA2 RuntimeId (int array) into the dotted string ID AutoMancer uses for ElementHandle.Id.
    private static string GetRuntimeId(AutomationElement element) => string.Join(".", element.GetRuntimeId());

    // Converts a System.Windows.Rect into AutoMancer's Rect struct; UIA2 reports an element with no on-screen box as Rect.Empty (+∞, +∞, −∞, −∞), which becomes all zeros, as UIA3 reports it, since infinities can't be written as JSON.
    internal static Rect ToRect(System.Windows.Rect rect) => rect.IsEmpty ? default : new(rect.X, rect.Y, rect.Width, rect.Height);
}
