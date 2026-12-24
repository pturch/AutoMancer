// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Runtime.InteropServices;
using AutoMancer.Engine.Actions;
using AutoMancer.Engine.Core;
using AutoMancer.Engine.Operators;
using Interop.UIAutomationClient;

namespace AutoMancer.Engine.Providers;

// Finds elements via the UIAutomation3 COM API (CUIAutomation8) — the primary, most capable provider in the fallback chain.
public sealed class Uia3Provider : IElementProvider, IElementIdentity
{
    public string ProviderName => "uia3";

    private const int MaxTreeDepth = 20;

    internal static readonly IUIAutomation Automation = new CUIAutomation8Class();

    // IsUnobscured's same-window half: true when UIA's hit-test at (x, y) lands on target or a descendant, false when it lands elsewhere, null when it stops at one of target's ancestors and so can't tell.
    internal static bool? HitTestReaches(IUIAutomationElement target, int x, int y)
    {
        var hit = Automation.ElementFromPoint(new tagPOINT { x = x, y = y });
        // Raw view, matching IsDetached, so a hit element outside the control view still walks up to target.
        var current = hit;
        for (var depth = 0; current is not null && depth <= MaxTreeDepth; depth++)
        {
            if (Automation.CompareElements(current, target) != 0) return true;
            current = Automation.RawViewWalker.GetParentElement(current);
        }
        if (hit is null) return false;
        // Once UIA2 loads in-process, hit-tests stop at a XAML island's host HWND instead of descending into it, so a hit on target's own ancestor proves nothing either way.
        current = Automation.RawViewWalker.GetParentElement(target);
        for (var depth = 0; current is not null && depth <= MaxTreeDepth; depth++)
        {
            if (Automation.CompareElements(current, hit) != 0) return null;
            current = Automation.RawViewWalker.GetParentElement(current);
        }
        return false;
    }

    // ---- Control type maps ----

    // AutoMancer's control type names mapped to their UIA_*ControlTypeId constants.
    private static readonly Dictionary<string, int> ControlTypeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Button"] = UIA_ControlTypeIds.UIA_ButtonControlTypeId,
        ["Calendar"] = UIA_ControlTypeIds.UIA_CalendarControlTypeId,
        ["CheckBox"] = UIA_ControlTypeIds.UIA_CheckBoxControlTypeId,
        ["ComboBox"] = UIA_ControlTypeIds.UIA_ComboBoxControlTypeId,
        ["Edit"] = UIA_ControlTypeIds.UIA_EditControlTypeId,
        ["Hyperlink"] = UIA_ControlTypeIds.UIA_HyperlinkControlTypeId,
        ["Image"] = UIA_ControlTypeIds.UIA_ImageControlTypeId,
        ["ListItem"] = UIA_ControlTypeIds.UIA_ListItemControlTypeId,
        ["List"] = UIA_ControlTypeIds.UIA_ListControlTypeId,
        ["Menu"] = UIA_ControlTypeIds.UIA_MenuControlTypeId,
        ["MenuBar"] = UIA_ControlTypeIds.UIA_MenuBarControlTypeId,
        ["MenuItem"] = UIA_ControlTypeIds.UIA_MenuItemControlTypeId,
        ["ProgressBar"] = UIA_ControlTypeIds.UIA_ProgressBarControlTypeId,
        ["RadioButton"] = UIA_ControlTypeIds.UIA_RadioButtonControlTypeId,
        ["ScrollBar"] = UIA_ControlTypeIds.UIA_ScrollBarControlTypeId,
        ["Slider"] = UIA_ControlTypeIds.UIA_SliderControlTypeId,
        ["Spinner"] = UIA_ControlTypeIds.UIA_SpinnerControlTypeId,
        ["StatusBar"] = UIA_ControlTypeIds.UIA_StatusBarControlTypeId,
        ["Tab"] = UIA_ControlTypeIds.UIA_TabControlTypeId,
        ["TabItem"] = UIA_ControlTypeIds.UIA_TabItemControlTypeId,
        ["Text"] = UIA_ControlTypeIds.UIA_TextControlTypeId,
        ["ToolBar"] = UIA_ControlTypeIds.UIA_ToolBarControlTypeId,
        ["ToolTip"] = UIA_ControlTypeIds.UIA_ToolTipControlTypeId,
        ["Tree"] = UIA_ControlTypeIds.UIA_TreeControlTypeId,
        ["TreeItem"] = UIA_ControlTypeIds.UIA_TreeItemControlTypeId,
        ["Custom"] = UIA_ControlTypeIds.UIA_CustomControlTypeId,
        ["Group"] = UIA_ControlTypeIds.UIA_GroupControlTypeId,
        ["Thumb"] = UIA_ControlTypeIds.UIA_ThumbControlTypeId,
        ["DataGrid"] = UIA_ControlTypeIds.UIA_DataGridControlTypeId,
        ["DataItem"] = UIA_ControlTypeIds.UIA_DataItemControlTypeId,
        ["Document"] = UIA_ControlTypeIds.UIA_DocumentControlTypeId,
        ["SplitButton"] = UIA_ControlTypeIds.UIA_SplitButtonControlTypeId,
        ["Window"] = UIA_ControlTypeIds.UIA_WindowControlTypeId,
        ["Pane"] = UIA_ControlTypeIds.UIA_PaneControlTypeId,
        ["Header"] = UIA_ControlTypeIds.UIA_HeaderControlTypeId,
        ["HeaderItem"] = UIA_ControlTypeIds.UIA_HeaderItemControlTypeId,
        ["Table"] = UIA_ControlTypeIds.UIA_TableControlTypeId,
        ["TitleBar"] = UIA_ControlTypeIds.UIA_TitleBarControlTypeId,
        ["Separator"] = UIA_ControlTypeIds.UIA_SeparatorControlTypeId,
        ["SemanticZoom"] = UIA_ControlTypeIds.UIA_SemanticZoomControlTypeId,
        ["AppBar"] = UIA_ControlTypeIds.UIA_AppBarControlTypeId,
    };

    // Reverse of ControlTypeMap — used to turn a resolved element's numeric control type back into its AutoMancer name.
    private static readonly Dictionary<int, string> ControlTypeNames =
        ControlTypeMap.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    // ---- IElementProvider implementation (public) + supporting private helpers ----

    // Resolves the session's root: its RootElement (null if another provider wrapped it — never the window instead, which would search outside the popup), else its window's element; null if that handle is invalid or destroyed (ElementFromHandle can throw COMException for one). Throws StaleElementError only for a closed RootElement; a timeout propagates.
    private static IUIAutomationElement? TryGetRoot(AppSession session)
    {
        session.ThrowIfRootClosed();
        if (session.RootElement is { } root)
            return root.NativeHandle as IUIAutomationElement;
        try { return Automation.ElementFromHandle(session.RootWindowHandle); }
        catch (COMException ex) when (!PropertyReader.IsTimeout(ex)) { return null; }
    }

    // Runs search on a worker thread, turning UIA3's timeout into the TimeoutException UIA2 raises, so the resolver can tell an unfinished search from an empty one.
    internal static Task<T> SearchAsync<T>(Func<T> search, CancellationToken ct) => Task.Run(() =>
    {
        try { return search(); }
        catch (COMException ex) when (PropertyReader.IsTimeout(ex)) { throw new TimeoutException("The UI Automation search timed out before finishing.", ex); }
    }, ct);

    // Finds the first descendant of scope (or the session's root window when scope is null) matching the locator; null if none match or the strategy is unsupported, but throws StaleElementError when a non-null scope is itself gone and TimeoutException when the search didn't finish. AutoMancerXPath/AutoMancerPath ignore scope and always search from the session root.
    private Task<ElementHandle?> FindFirstAsync(ElementHandle? scope, Locator locator, AppSession session, CancellationToken ct)
    {
        return SearchAsync(() =>
        {
            if (locator.Strategy == LocatorStrategy.AutoMancerXPath)
                return FindByXPath(locator.Value, session);
            if (locator.Strategy == LocatorStrategy.AutoMancerPath)
                return FindByPath(locator.Value, session);

            var condition = BuildCondition(locator);
            if (condition is null)
                return (ElementHandle?)null;

            var element = scope is null ? TryGetRoot(session) : scope.NativeHandle as IUIAutomationElement;
            if (element is null) return (ElementHandle?)null;

            // A stale element mid-search can abort FindFirst entirely — treat that as not-found instead of throwing, unless it's the scope itself that's gone.
            try
            {
                var found = element.FindFirst(TreeScope.TreeScope_Descendants, condition);
                if (found is null)
                {
                    // FindFirst returns null rather than throwing when scope is gone, so only a liveness probe can tell "scope died" from "nothing matches".
                    ElementInputHelpers.ThrowIfScopeGone(scope, null);
                    return null;
                }

                return Wrap(found); // a match was located, but Wrap can still be null if it went stale before we could read it
            }
            catch (Exception ex) when ((ex is COMException or InvalidOperationException) && !PropertyReader.IsTimeout(ex))
            {
                ElementInputHelpers.ThrowIfScopeGone(scope, ex);
                return null;
            }
        }, ct);
    }

    // Finds every descendant of scope (or the session's root window when scope is null) matching the locator; empty if none match or a dynamic app invalidates an element mid-search, but throws StaleElementError when a non-null scope is itself gone and TimeoutException when the search didn't finish. AutoMancerXPath/AutoMancerPath ignore scope and always search from the session root.
    private Task<IReadOnlyList<ElementHandle>> FindAllAsync(ElementHandle? scope, Locator locator, AppSession session, CancellationToken ct)
    {
        return SearchAsync(() =>
        {
            if (locator.Strategy == LocatorStrategy.AutoMancerXPath)
                return (IReadOnlyList<ElementHandle>)FindAllByXPath(locator.Value, session);
            if (locator.Strategy == LocatorStrategy.AutoMancerPath)
                return (IReadOnlyList<ElementHandle>)FindAllByPath(locator.Value, session);

            var condition = BuildCondition(locator);
            if (condition is null)
                return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();

            var element = scope is null ? TryGetRoot(session) : scope.NativeHandle as IUIAutomationElement;
            if (element is null)
                return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();

            try
            {
                var matches = element.FindAll(TreeScope.TreeScope_Descendants, condition);
                // FindAll returns null/empty rather than throwing when scope is gone, so only a liveness probe can tell "scope died" from "nothing matches".
                if (matches is null || matches.Length == 0)
                    ElementInputHelpers.ThrowIfScopeGone(scope, null);
                if (matches is null)
                    return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();

                var elements = new List<IUIAutomationElement>();
                for (var i = 0; i < matches.Length; i++)
                    elements.Add(matches.GetElement(i));
                return (IReadOnlyList<ElementHandle>)WrapMatches(elements, timeouts: []);
            }
            catch (Exception ex) when ((ex is COMException or InvalidOperationException) && !PropertyReader.IsTimeout(ex))
            {
                // A descendant invalidated mid-search can throw too — blame the scope only if it's actually the one that's gone.
                ElementInputHelpers.ThrowIfScopeGone(scope, ex);
                return (IReadOnlyList<ElementHandle>)Array.Empty<ElementHandle>();
            }
        }, ct);
    }

    // Finds the first descendant of the session's root window matching the locator; null if none match or the strategy is unsupported.
    public Task<ElementHandle?> FindElementAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
        FindFirstAsync(null, locator, session, ct);

    // Finds every descendant of the session's root window matching the locator; empty if none match or a dynamic app invalidates an element mid-search.
    public Task<IReadOnlyList<ElementHandle>> FindElementsAsync(Locator locator, AppSession session, CancellationToken ct = default) =>
        FindAllAsync(null, locator, session, ct);

    // Finds the first descendant of scope's subtree matching the locator; null if none match, or scope's NativeHandle came from a different provider (treated as not-found, never falls back to the whole session); StaleElementError if scope is gone.
    public Task<ElementHandle?> FindScopedElementAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) =>
        FindFirstAsync(scope, locator, session, ct);

    // Finds every descendant of scope's subtree matching the locator; empty if none match or scope came from a different provider, StaleElementError if scope is gone.
    public Task<IReadOnlyList<ElementHandle>> FindScopedElementsAsync(Locator locator, AppSession session, ElementHandle scope, CancellationToken ct = default) =>
        FindAllAsync(scope, locator, session, ct);

    // ---- Snapshotting (public SnapshotTreeAsync + private helper) ----

    // Snapshots the element tree rooted at the session's window, walking up to MaxTreeDepth levels deep.
    public Task<IReadOnlyList<ElementSnapshot>> SnapshotTreeAsync(AppSession session, CancellationToken ct = default)
    {
        return SearchAsync(() =>
        {
            var root = TryGetRoot(session);
            if (root is null)
                return (IReadOnlyList<ElementSnapshot>)Array.Empty<ElementSnapshot>();

            return (IReadOnlyList<ElementSnapshot>)[WalkTree(root, Automation.ControlViewWalker, 0)];
        }, ct);
    }

    // True when both handles are UIA3 elements that UIA itself reports as the same element.
    bool IElementIdentity.IsSameElement(ElementHandle a, ElementHandle b) =>
        a.NativeHandle is IUIAutomationElement x && b.NativeHandle is IUIAutomationElement y && Automation.CompareElements(x, y) != 0;

    // Snapshots the tree in one walk, recording live elements beside their nodes, and returns it with the Id of the node UIA says is target.
    Task<(IReadOnlyList<ElementSnapshot> Tree, string TargetId)?> IElementIdentity.SnapshotLocatingAsync(ElementHandle target, AppSession session, CancellationToken ct = default) => SearchAsync(() =>
    {
        if (target.NativeHandle is not IUIAutomationElement native || TryGetRoot(session) is not { } root)
            return ((IReadOnlyList<ElementSnapshot> Tree, string TargetId)?)null;
        var live = new List<IUIAutomationElement>();
        var snapshot = WalkTree(root, Automation.ControlViewWalker, 0, live);
        var index = live.FindIndex(e => Automation.CompareElements(e, native) != 0);
        return index < 0 ? null : ([snapshot], snapshot.DescendantsAndSelf().ElementAt(index).Id);
    }, ct);

    // Records ex when it's a timeout, so a search that skipped what it couldn't read knows its empty result isn't an answer.
    private static void NoteTimeout(Exception ex, List<Exception>? timeouts)
    {
        if (PropertyReader.IsTimeout(ex))
            timeouts?.Add(ex);
    }

    // Wraps the matches that can still be read, as PropertyReader.WrapReadable describes.
    internal List<ElementHandle> WrapMatches(IEnumerable<IUIAutomationElement> matches, List<Exception> timeouts) =>
        PropertyReader.WrapReadable(matches, Wrap, timeouts);

    // Recursively builds a snapshot of an element and its children (defensive reads, since dynamic apps like Task Manager can invalidate elements mid-walk), stopping at MaxTreeDepth; a timeout leaves a gap like any other failed read, and is added to timeouts if given.
    internal static ElementSnapshot WalkTree(IUIAutomationElement element, IUIAutomationTreeWalker walker, int depth, List<IUIAutomationElement>? live = null, List<Exception>? timeouts = null)
    {
        // Pre-order, before the children, so an element's index here equals its flat index in the snapshot.
        live?.Add(element);
        var children = new List<ElementSnapshot>();
        if (depth < MaxTreeDepth)
        {
            IUIAutomationElement? child = null;
            try { child = walker.GetFirstChildElement(element); } catch (Exception ex) { NoteTimeout(ex, timeouts); }
            while (child is not null)
            {
                try { children.Add(WalkTree(child, walker, depth + 1, live, timeouts)); } catch (Exception ex) { NoteTimeout(ex, timeouts); }
                IUIAutomationElement? next = null;
                try { next = walker.GetNextSiblingElement(child); } catch (Exception ex) { NoteTimeout(ex, timeouts); }
                child = next;
            }
        }

        // Read all properties in one block; if the element goes stale partway through, use whatever was captured.
        string id = "", name = "", automationId = "", className = "";
        int controlTypeId = 0;
        tagRECT rect = default;
        try
        {
            id = GetRuntimeId(element);
            name = element.CurrentName;
            automationId = element.CurrentAutomationId;
            className = element.CurrentClassName;
            controlTypeId = element.CurrentControlType;
            rect = element.CurrentBoundingRectangle;
        }
        catch (Exception ex) { NoteTimeout(ex, timeouts); }

        return new ElementSnapshot(
            id,
            name,
            automationId,
            className,
            ControlTypeNames.GetValueOrDefault(controlTypeId, "Unknown"),
            ToRect(rect),
            children);
    }

    // ---- AutoMancerXPath/AutoMancerPath resolution (private helpers backing FindFirstAsync/FindAllAsync above) ----

    // Walks the tree once, recording each live element beside its snapshot, evaluates the XPath, and returns the first match in tree order.
    private ElementHandle? FindByXPath(string xpath, AppSession session) =>
        FindAllByXPath(xpath, session).FirstOrDefault();

    // Walks the tree once, recording each live element beside its snapshot, so the evaluator's flat indices can't drift from a second walk of a changing tree.
    private List<ElementHandle> FindAllByXPath(string xpath, AppSession session)
    {
        var root = TryGetRoot(session);
        if (root is null) return [];
        var live = new List<IUIAutomationElement>();
        var timeouts = new List<Exception>();
        var snapshot = WalkTree(root, Automation.ControlViewWalker, 0, live, timeouts);
        return WrapMatches(XPathEvaluator.Evaluate(xpath, [snapshot]).Order().Select(i => live[i]), timeouts);
    }

    // Resolves a tree-path locator ("Window > Pane[2] > Button[\"OK\"]") by walking live children segment by segment; returns the first match at the deepest level.
    private ElementHandle? FindByPath(string path, AppSession session)
    {
        var timeouts = new List<Exception>();
        var candidates = ResolvePathCandidates(AutoMancerPathParser.Parse(path), session, timeouts);
        return WrapMatches(candidates.Take(1), timeouts).FirstOrDefault();
    }

    // Resolves a tree-path locator like FindByPath, returning every match at the deepest level.
    private List<ElementHandle> FindAllByPath(string path, AppSession session)
    {
        var timeouts = new List<Exception>();
        return WrapMatches(ResolvePathCandidates(AutoMancerPathParser.Parse(path), session, timeouts), timeouts);
    }

    // Walks the tree from the root (which the first segment must match) through each later segment against direct children of every prior match — all matches when Index is unset, only the one at Index when it is; children that time out are skipped and noted in timeouts.
    private static List<IUIAutomationElement> ResolvePathCandidates(IReadOnlyList<PathSegment> segments, AppSession session, List<Exception> timeouts)
    {
        var root = TryGetRoot(session);
        if (root is null || segments.Count == 0 || !SegmentMatches(root, segments[0]))
            return [];

        var candidates = new List<IUIAutomationElement> { root };
        for (int i = 1; i < segments.Count && candidates.Count > 0; i++)
        {
            var segment = segments[i];
            var next = new List<IUIAutomationElement>();
            foreach (var candidate in candidates)
            {
                var matches = ChildrenMatching(candidate, segment, Automation.ControlViewWalker, timeouts);
                if (segment.Index is int index)
                {
                    if (index >= 0 && index < matches.Count) next.Add(matches[index]);
                }
                else
                {
                    next.AddRange(matches);
                }
            }
            candidates = next;
        }
        return candidates;
    }

    // Returns true when element's control type (or "*" wildcard) and optional Name both satisfy segment.
    private static bool SegmentMatches(IUIAutomationElement element, PathSegment segment)
    {
        if (segment.ControlType != "*" &&
            !string.Equals(ControlTypeNames.GetValueOrDefault(element.CurrentControlType, "Unknown"), segment.ControlType, StringComparison.OrdinalIgnoreCase))
            return false;
        return segment.Name is null || element.CurrentName == segment.Name;
    }

    // Returns parent's direct children whose control type/name satisfy segment, in tree order (defensive reads — a dynamic app can invalidate a child mid-walk), adding any timeout to timeouts.
    internal static List<IUIAutomationElement> ChildrenMatching(IUIAutomationElement parent, PathSegment segment, IUIAutomationTreeWalker walker, List<Exception> timeouts)
    {
        var result = new List<IUIAutomationElement>();
        IUIAutomationElement? child = null;
        try { child = walker.GetFirstChildElement(parent); } catch (Exception ex) when (ex is COMException or InvalidOperationException) { NoteTimeout(ex, timeouts); }
        while (child is not null)
        {
            try { if (SegmentMatches(child, segment)) result.Add(child); } catch (Exception ex) when (ex is COMException or InvalidOperationException) { NoteTimeout(ex, timeouts); }
            IUIAutomationElement? next = null;
            try { next = walker.GetNextSiblingElement(child); } catch (Exception ex) when (ex is COMException or InvalidOperationException) { NoteTimeout(ex, timeouts); }
            child = next;
        }
        return result;
    }

    // ---- Internal: exposed only for BuildConditionParityTests, otherwise an implementation detail of the finders above ----

    // Builds a UIA property condition for the locator's strategy; null if the strategy or control type name isn't recognized. Internal (not private) so BuildConditionParityTests can call it directly.
    internal static IUIAutomationCondition? BuildCondition(Locator locator) => locator.Strategy switch
    {
        LocatorStrategy.Name => Automation.CreatePropertyCondition(UIA_PropertyIds.UIA_NamePropertyId, locator.Value),
        LocatorStrategy.AutomationId => Automation.CreatePropertyCondition(UIA_PropertyIds.UIA_AutomationIdPropertyId, locator.Value),
        LocatorStrategy.ClassName => Automation.CreatePropertyCondition(UIA_PropertyIds.UIA_ClassNamePropertyId, locator.Value),
        LocatorStrategy.ControlType => ControlTypeMap.TryGetValue(locator.Value, out var controlTypeId)
            ? Automation.CreatePropertyCondition(UIA_PropertyIds.UIA_ControlTypePropertyId, controlTypeId)
            : null,
        LocatorStrategy.RuntimeId => ParseRuntimeId(locator.Value) is int[] id
            ? Automation.CreatePropertyCondition(UIA_PropertyIds.UIA_RuntimeIdPropertyId, id)
            : null,
        LocatorStrategy.Property => int.TryParse(locator.Value, out var propertyId)
            ? Automation.CreatePropertyCondition(propertyId, locator.PropertyValue)
            : null,
        _ => null,
    };

    // Parses a dotted RuntimeId string (e.g. "42.333896.3.1") back to int[] for use in a UIA property condition.
    private static int[]? ParseRuntimeId(string value)
    {
        try { return value.Split('.').Select(int.Parse).ToArray(); }
        catch { return null; }
    }

    // Returns element's control-view parent (skipping non-control layout elements, so a MenuItem's parent is its Menu); null at the top, for an element from a different provider, or when the read fails.
    public Task<ElementHandle?> FindParentAsync(ElementHandle element, AppSession session, CancellationToken ct = default) => Task.Run(() =>
    {
        if (element.NativeHandle is not IUIAutomationElement uia)
            return (ElementHandle?)null;
        try { return Automation.ControlViewWalker.GetParentElement(uia) is { } parent ? Wrap(parent) : null; }
        catch (COMException) { return null; }
    }, ct);

    // Wraps a top-level window outside the session's tree (a popup window, a #32768 menu, the target's own top-level window) as a uia3 handle usable as a search scope; null if UIA can't resolve it.
    internal ElementHandle? TryWrapWindow(IntPtr windowHandle)
    {
        try { return Wrap(Automation.ElementFromHandle(windowHandle)); }
        catch (COMException) { return null; }
    }

    // Returns whatever element sits at a physical screen point anywhere on the desktop; null if UIA can't resolve one.
    public Task<ElementHandle?> ElementFromPointAsync(int x, int y, CancellationToken ct = default) => Task.Run(() =>
    {
        try { return Wrap(Automation.ElementFromPoint(new tagPOINT { x = x, y = y })); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return null; }
    }, ct);

    // ---- Private helpers ----

    private static readonly Uia3Operator _op = new();

    // Wraps a live UIA3 element as an ElementHandle; null only if identity can't be read, though a timeout reading it propagates; a property the provider fails leaves only that field blank.
    internal ElementHandle? Wrap(IUIAutomationElement element)
    {
        // Couldn't even establish identity — treat the same as not found.
        string id;
        try { id = GetRuntimeId(element); }
        catch (Exception ex) when ((ex is COMException or InvalidOperationException) && !PropertyReader.IsTimeout(ex)) { return null; }
        if (id.Length == 0)
            return null;

        var reader = new PropertyReader();
        return new ElementHandle(id, "uia3", element)
        {
            Name = reader.Read(() => element.CurrentName, ""),
            AutomationId = reader.Read(() => element.CurrentAutomationId, ""),
            ClassName = reader.Read(() => element.CurrentClassName, ""),
            ControlType = reader.Read(() => ControlTypeNames.GetValueOrDefault(element.CurrentControlType, "Unknown"), "Unknown"),
            BoundingRect = reader.Read(() => ToRect(element.CurrentBoundingRectangle), default),
            IsEnabled = reader.Read(() => element.CurrentIsEnabled != 0, false),
            IsOffscreen = reader.Read(() => element.CurrentIsOffscreen != 0, false),
            ProcessId = reader.Read(() => element.CurrentProcessId, 0),
            ReadTimedOut = reader.TimedOut, // last, once every read above has run
            Provider = this,
            Operator = _op,
        };
    }

    // Converts a UIA RuntimeId (an int array, opaque per-session) into the dotted string ID AutoMancer uses for ElementHandle.Id.
    private static string GetRuntimeId(IUIAutomationElement element) => string.Join(".", element.GetRuntimeId());

    // Converts a UIA tagRECT into AutoMancer's Rect struct.
    internal static Rect ToRect(tagRECT rect) => new(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
}
