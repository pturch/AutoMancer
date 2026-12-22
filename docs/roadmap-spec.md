# AutoMancer — Master Implementation Roadmap

> This is the sequencing document. It organizes work from the three detailed plans into stages and batches that can be picked up and executed independently. Each batch has a concrete deliverable and a clear "done" signal.
>
> **Numbering:** Stages are `Phase.Stage` (e.g. `2.3` is the 3rd stage of Phase 2) and batches are `Phase.Stage.Batch` (e.g. `2.3.4`). Numbering restarts at 1 within each phase specifically so that adding a stage to an earlier phase never renumbers a later phase — only append.
>
> **Version control stays manual.** Whoever picks up a batch commits deliberately — nothing in this workflow auto-commits or auto-pushes.
>
> **Tech stack:** C# latest / .NET 10 (`net10.0-windows10.0.22621.0`). The .NET 10 SDK creates `.slnx` solution files instead of `.sln` — use `AutoMancer.slnx` everywhere.
>
> **Detailed specs:** [Core Engine](./core-engine-spec.md) · [Extended Coverage](./extended-coverage-spec.md) · [Daemon](./daemon-spec.md) · [SDKs](./sdks-spec.md)

---

## Delivery Strategy

This project ships in three distinct phases. **Phase 1** is a self-contained C# proof of concept that grows into the complete interaction surface and a test adapter layer — engine + CLI + `AutoMancer.Testing`. **Phase 2** deepens that surface — richer locators, wait primitives, native fallbacks, and interaction coverage — all additive to what Phase 1 built.

**Phase 2's completion is v1.** At that point the engine, CLI, and test adapter are a complete, hardened C# product on their own — that's what ships and what people build on. **Phase 3** adds the daemon and polyglot SDKs on top of that surface without modifying it, but it isn't the next sprint after Phase 2 — it's deliberately deferred, long-running future work, picked up once v1 has had real time in the field to prove the engine out. There's no fixed timeline for starting it.

```
╔══════════════════════════════════════════════════════════╗
║  PHASE 1 — C# Engine  (Stages 1.1–1.9)                   ║
║                                                          ║
║   Stage 1.1: Core Types                                  ║
║       │                                                  ║
║   Stage 1.2: UIA3 Provider + Resolver ──► first find     ║
║       │                                                  ║
║   Stage 1.3: Actions + DPI ───────────► first click/type ║
║       │                                                  ║
║   Stage 1.4: Full Provider Chain ─────► UIA2, Win32      ║
║       │                                                  ║
║   Stage 1.5: Extended Locators ───────► RuntimeId, XPath ║
║       │                                                  ║
║   Stage 1.6: Window Management + CLI ─► PoC complete ✓   ║
║       │                                                  ║
║   Stage 1.7: Extended Interactions ───► hover, hotkeys,  ║
║       │                                 double-click,drag║
║       │                                                  ║
║   Stage 1.8: Screenshot + Wait + App ─► full C# API ✓    ║
║       │                                engine surface set║
║       │                                                  ║
║   Stage 1.9: Test Adapter Layer ──────► Expect()+fixtures║
╚══════════════════════════════════════════════════════════╝
                        │
                        │  Core surface done. Deepen coverage.
                        ▼
╔══════════════════════════════════════════════════════════╗
║  PHASE 2 — Extended Coverage (Stages 2.1–2.8)            ║
║                                                          ║
║  Stage 2.1: Locator Power Tools ────► spatial, ByProperty║
║       │                        scoped find, virtualized  ║
║       │                                 list find        ║
║   Stage 2.2: Wait & Resilience ──────► canned conditions,║
║       │                                 stale re-resolve ║
║       │                                                  ║
║   Stage 2.3: Menus, Popups, Windows ─► native HMENU,     ║
║       │                        popups, window views      ║
║       │                                                  ║
║   Stage 2.4: Resource Diagnostics ───► GDI/USER handle   ║
║       │                                 + memory watch   ║
║       │                                                  ║
║   Stage 2.5: Locator Suggestion ─────► best unique       ║
║       │                                 locator          ║
║       │                                                  ║
║   Stage 2.6: Visual Stability ───────► WaitForVisual-    ║
║       │       + Regression              Stable, pixel    ║
║       │                                 baseline         ║
║       │                                                  ║
║   Stage 2.7: Engine Hardening ───────► error shots,     ║
║       │                                                  ║
║       │                                                  ║
║   Stage 2.8: Interaction Coverage ─► toggle/expand/select,║
║                          clipboard, grid cells, range val║
║                          + AppExpect window checks       ║
║                                     v1.0 shippable ✓     ║
╚══════════════════════════════════════════════════════════╝
                        │
                        │  v1 ships here. Phase 3 is deferred,
                        │  long-running future work — picked up
                        │  once v1 has real field time behind it.
                        ▼
╔══════════════════════════════════════════════════════════╗
║  PHASE 3 — Polyglot HTTP Layer (Future — Stages 3.1–3.6) ║
║                                                          ║
║   Stage 3.1: Daemon Foundation ─────► curl finds elements║
║       │                                                  ║
║   Stage 3.2: Daemon Interactions ────► full HTTP surface ║
║       │                                                  ║
║   ├──► Stage 3.3: Python SDK ────────► pip install works ║
║   ├──► Stage 3.4: TypeScript SDK ────► npm install works ║
║       │                                                  ║
║   Stage 3.5: CI Session ─────────────► headless CI works ║
║       │                                                  ║
║   Stage 3.6: Polish ─────────────────► daemon+SDKs ship ✓║
╚══════════════════════════════════════════════════════════╝
```

### Why this split works

`AutoMancer.Engine` is a pure class library with no HTTP awareness. C# consumers in Phases 1 and 2 call the engine API directly — no port, no process, no wire protocol. When Phase 3 adds the daemon, it wraps whatever the engine surface looks like at that point; the daemon is purely additive.

Phase 1 covers the full arc from first find to a complete interaction surface and a test adapter layer — proof of concept through "a C# consumer has everything they need" — in one phase, so there's no artificial seam between "does it work" and "is it complete." Stage 1.9 (test adapter layer) is sequenced at the end of Phase 1 because it's the natural next thing a C# consumer reaches for once the interaction surface is complete, and it only adds new projects (`AutoMancer.Testing`, `AutoMancer.Testing.XUnit`) on top of the `App`/`Locator` surface.

Phase 2 deepens that surface — richer locators, canned wait conditions, opt-in resilience, a native context-menu fallback, a resource-leak diagnostic, animation-settle waits and pixel-baseline visual regression, and the checkbox/list/grid/clipboard interaction coverage Phase 1 never reached. Every batch in this phase is additive — existing callers and existing tests keep working unchanged whether or not a given batch has landed. **Phase 2's completion is the v1 milestone** — a hardened, complete C# engine, CLI, and test adapter, shipped and usable on its own with no daemon or SDKs required.

Phase 3 adds the daemon and polyglot SDKs on top of whatever the engine looks like by then. Nothing in Phase 3 modifies engine source files. Unlike Phases 1 and 2, Phase 3 is not the next thing to pick up after v1 ships — it's long-running future work, taken up once the engine has had real field time to surface the bugs and API rough edges that only show up under sustained use. Rushing straight into a daemon and two SDKs on top of a freshly-shipped engine just multiplies the surface area that breaking changes have to ripple through.

The one thing to keep clean throughout Phases 1 and 2: `ElementHandle` must stay opaque (only `Id` and `NativeHandle` exposed). The daemon's element registry depends on this — it stores handles by ID between stateless HTTP requests.

---

## Test Language Summary

All C# code (engine + daemon) is tested in C# with xunit + Moq. SDK client code is tested in the SDK's own language.

| Layer | Test framework | Location |
|---|---|---|
| Engine (core library) | C# / xunit 2.8 / Moq 4.20 | `tests/AutoMancer.Engine.Tests/` |
| Test adapter (`.Testing` / `.Testing.XUnit`) | C# / xunit 2.8 / Moq 4.20 | `tests/AutoMancer.Engine.Tests/TestingAdapter/` — folded into the engine test project rather than a separate one, since both `.Testing` and `.Testing.XUnit` are thin layers over `App`/`Locator` and `App.CreateForTesting` already gives them the same fake-provider seam the engine tests use |
| Daemon (HTTP server) | C# / xunit 2.8 / Moq 4.20 | `tests/AutoMancer.Daemon.Tests/` |
| Python SDK | Python / pytest | `sdk/python/tests/` |
| TypeScript SDK | TypeScript / vitest | `sdk/typescript/tests/` |

---

## Phase 1 — C# Engine

### Stage 1.1 — Core Types and Contracts
> **Unlocks:** Everything. This is the type vocabulary the entire codebase shares.
> **Done when:** `dotnet build AutoMancer.slnx` passes with 0 errors.

| Batch | Work | Plan ref |
|---|---|---|
| 1.1.1 | Solution scaffold — `AutoMancer.slnx`, three `.csproj` files, NuGet refs, delete stubs | Engine Task 1 |
| 1.1.2 | `LocatorStrategy`, `Locator`, `ElementHandle`, `Rect`, `ElementProviderOptions` | Engine Task 2 |
| 1.1.3 | `IElementProvider` + `ElementSnapshot`; `AppSession` (`LaunchAsync`, `AttachByPid`, `AttachByTitle`) | Engine Task 3 |

**UWP / packaged app launch:** `LaunchAsync` identifies a session by watching the launched PID for a window. UWP and MSIX-packaged apps (Calculator, Windows Terminal, new Paint, etc.) work differently — `calc.exe` is a thin activator that exits immediately; the real window appears under a different PID managed by the Windows app model. `LaunchAsync` will throw `AppLaunchError` for these apps. Workaround until Stage 1.6: use `Process.Start` with `UseShellExecute = true` and then call `AttachByTitleAsync`. Addressed properly in batch 1.6.6.
| 1.1.4 | `EngineLogger` — opt-in structured trace of AutoMancer's own process (off by default, no-op when unset); wired into `ElementResolver`'s retry loops and exposed via `AppOptions.Logger` + error types (`ElementNotFoundError`, `ElementNotInteractableError`, `AppLaunchError`) | Engine Task 4 |
| 1.1.5 | `ClosestMatchFinder` + Levenshtein; `DpiHelper` testable overloads | Engine Tasks 5–6 |

**After 1.1.5:** run `dotnet test --filter "Category!=Integration"` — all unit tests green.

---

### Stage 1.2 — UIA3 Provider and Element Resolver
> **Unlocks:** Finding elements in any UIA-accessible Windows app.
> **Done when:** `automancer find <session> --by control --value Edit` returns an element in a live Notepad window.

| Batch | Work | Plan ref |
|---|---|---|
| 1.2.1 | `NativeMethods.cs` — all P/Invoke declarations | Engine Task 7 |
| 1.2.2 | `Uia3Provider` — Name, AutomationId, ClassName, ControlType strategies; `ControlTypeMap` | Engine Task 8 |
| 1.2.3 | `ElementResolver` — retry loop, fallback chain, `TrySnapshotAsync`, throws `ElementNotFoundError` with closest match | Engine Task 9 |
| 1.2.4 | Integration tests — launch Notepad, find Edit control via UIA3, verify `ResolvedVia == "uia3"`; typo → closest match hint | Engine Task 10 |

**After 1.2.4:** `dotnet test --filter "Category=Integration"` — 3 integration tests green.

---

### Stage 1.3 — Actions and DPI
> **Unlocks:** Actually interacting with elements, not just finding them.
> **Done when:** The integration test types "Hello AutoMancer" into Notepad and opens the File menu.

| Batch | Work | Plan ref |
|---|---|---|
| 1.3.1 | `DpiHelper` production overloads (`GetDpiForWindow`, `GetWindowRect`); integrate into the engine | Engine Task 6 (prod side) |
| 1.3.2 | `ClickAction` — `InvokePattern` first, `SendInput` fallback; `GetCenter` uses `DpiHelper` | Engine Task 11 |
| 1.3.3 | `TypeAction` — `ValuePattern.SetValue` first, Unicode `SendInput` fallback (layout-agnostic via `KEYEVENTF_UNICODE`) | Engine Task 11 |
| 1.3.4 | Integration tests — `TypeInEditor_TextAppears`, `ClickFileMenu_OpensMenu` | Engine Task 11 |

**After 1.3.4:** 5 integration tests green. You can now automate Notepad end-to-end from C#.

---

### Stage 1.4 — Full Provider Fallback Chain
> **Unlocks:** Automating apps with partial or no UIA accessibility trees.
> **Done when:** Win32 fallback triggers correctly when UIA finds nothing; all 15 integration tests pass.

| Batch | Work | Plan ref |
|---|---|---|
| 1.4.1 | `IElementOperator` interface (find/operate split); extract `Uia3Operator` from `Uia3Provider`; add `Uia2Provider` + `Uia2Operator`; `UseWPF` in engine csproj | Engine Task 12 |
| 1.4.2 | `Win32Provider` — `EnumChildWindows`, title/class match; no operator (SendInput covers it; `Win32Operator` added in 1.6.1 for window management) | Engine Task 13 |
| 1.4.3 | `ClearAction` — `ValuePattern.SetValue("")` → Ctrl+A Delete; `ScrollAction` — `ScrollItemPattern` | Engine Task 14 |
| 1.4.4 | `NotepadWorkflowTests` — 10-test comprehensive suite covering the full chain, all locator strategies, snapshot, and error hints | Engine Task 13b |

**Architecture note:** Provider and operator responsibilities are separated. `IElementProvider` (find-only) and `IElementOperator` (native interact) are distinct interfaces. Each provider holds a stateless operator singleton in a `private static readonly` field and injects it into `ElementHandle.Operator` at wrap time. `ClickAction` and `TypeAction` check `element.Operator` first; they fall through to `SendInput` when it is `null` (Win32/Visual) or when the pattern returns `false` (pattern not supported).

**WinUI3 test isolation:** Windows 11 Notepad is single-instance. Test classes that each launch Notepad must share a `[Collection("Notepad")]` with `DisableParallelization = true`. Each `DisposeAsync` adds an 800 ms post-kill delay to ensure the process fully exits before the next `LaunchAsync`. A UIA3-only warmup in each `InitializeAsync` ensures the COM element tree is populated before the chain resolver runs.

**After 1.4.4:** 15 integration tests pass; Win32 snapshot and provider-chain order verified.

---

### Stage 1.5 — Extended Locator Strategies
> **Unlocks:** Complex element addressing — positional paths, re-finding by ID, XPath queries.
> **Done when:** `RuntimeId` and `AutoMancerXPath` find correct elements in Notepad end-to-end. `AutoMancerPath` parser is complete; provider wiring (segment-by-segment tree traversal) is deferred to Stage 1.6.

| Batch | Work | Plan ref |
|---|---|---|
| 1.5.1 | `AutoMancerPathParser` — `"Window > Pane[2] > Button[\"OK\"]"` syntax; unit tests | Engine Task 15 |
| 1.5.2 | `RuntimeId` strategy — add to enum, `Locator.ByRuntimeId`, `UIA_RuntimeIdPropertyId` in both providers | Engine Task 17 |
| 1.5.3 | `XPathEvaluator` — UIA tree snapshot → `XDocument` → XPath → element indices; unit tests | Engine Task 18 |
| 1.5.4 | Wire `AutoMancerXPath` into `Uia3Provider.FindElementAsync`; add `CollectElements` helper for index→element mapping | Engine Task 18 |

**After 1.5.4:** `Locator.ByXPath("//MenuItem[@Name='File']")` finds the File menu in Notepad. (File is a `MenuItem` in WinUI3 Notepad, not a `Button`.)

---

### Stage 1.6 — Window Management and CLI Harness
> **Unlocks:** The `automancer` command-line tool is usable for manual testing of any app.
> **Done when:** `automancer launch notepad.exe && automancer tree` produces a readable element tree.
> **Proof-of-concept milestone — Phase 1 continues through Stage 1.9 (interaction depth, wait utilities, and the test adapter layer).**

| Batch | Work | Plan ref |
|---|---|---|
| 1.6.1 | `WindowAction` — `ResizeAsync`, `MoveAsync`, `SetVisualStateAsync` (maximize/minimize/restore), `GetSizeAsync`; `WindowPattern` → `SetWindowPos` fallback | Engine Task 19 |
| 1.6.2 | `SessionStore.cs` — `%TEMP%\automancer-sessions.json` (later replaced by PID targets and `%LOCALAPPDATA%\AutoMancer\state.json`; see CLI Parity) | Engine Task 16 |
| 1.6.3 | CLI commands — `launch`, `find`, `tree` (first three) | Engine Task 16 |
| 1.6.4 | CLI commands — `click`, `type` | Engine Task 16 |
| 1.6.5 | Full unit test pass | Engine Task 20 |
| 1.6.6 | `App.LaunchPackagedAsync(string aumid)` — uses `IApplicationActivationManager.ActivateApplication(aumid)` (COM, no extra package) to activate a UWP/MSIX app by its Application User Model ID; returns the real host PID so the existing window-wait logic works unchanged. Integration test: launch Calculator by AUMID, find the display element. |

**After 1.6.6:** Proof-of-concept milestone reached — the engine library handles basic automation from C# and every unit and integration test is green. Phase 1 continues into extended interactions, wait utilities, and the test adapter layer.

---

### Stage 1.7 — Extended Interactions
> **Unlocks:** The full range of mouse and keyboard interactions a real automation script needs.
> **Done when:** Integration tests confirm double-click, right-click, hover, hotkey, drag, scroll wheel, Ctrl+click, and set-focus all work against Notepad.

| Batch | Work |
|---|---|
| 1.7.1 | `DoubleClickAction`, `RightClickAction`, `HoverAction` — SendInput mouse event variants; extend `ClickAction` with `modifiers` (Shift/Ctrl/Alt/Win held during click) and `button` (left/middle/right/back/forward) parameters; add `CloseAsync` to `WindowAction` via `WindowPattern` → `WM_CLOSE` fallback |
| 1.7.2 | `KeyboardAction` — `PressKeyAsync(Key)`, `HotkeyAsync(modifiers, key)`, `KeyDownAsync`/`KeyUpAsync`; VK codes for non-printable keys; `KEYEVENTF_KEYUP` for release |
| 1.7.3 | `DragAction` — `DragAsync(from, to)` via SendInput mouse press + move + release |
| 1.7.4 | `ScrollWheelAction` — `ScrollAsync(element, deltaX, deltaY)` via `SendInput` `MOUSEEVENTF_WHEEL` (vertical) / `MOUSEEVENTF_HWHEEL` (horizontal); `SetFocusAction` — `UIAutomationElement.SetFocus` |
| 1.7.5 | Integration tests — double-click selects a word, Ctrl+A selects all text, right-click opens context menu, Ctrl+click, scroll wheel moves caret, SetFocus focuses element |

**After 1.7.5:** All mouse and keyboard interaction types covered.

---

### Stage 1.8 — Screenshot, Wait Utilities, and App Facade
> **Unlocks:** Screenshot capture and reactive wait patterns; the `App` facade exposes everything as a single cohesive C# API.
> **Done when:** `app.TakeScreenshotAsync()` returns a valid PNG; `app.WaitUntilGoneAsync(locator)` resolves when an element disappears; `app.WaitForAsync(locator, predicate)` resolves once the predicate is true instead of racing a single find.
> **Planned engine API work finished after this stage.**

| Batch | Work |
|---|---|
| 1.8.1 | `ScreenshotAction` — `CaptureAsync(hwnd)` → `byte[]` PNG via GDI+ `BitBlt`; no external dependencies |
| 1.8.2 | `WaitUntilGoneAsync` in `ElementResolver` — retry until every provider returns null within the implicit wait window |
| 1.8.3 | `App` facade enrichment — add `DoubleClickAsync`, `RightClickAsync`, `HoverAsync`, `HotkeyAsync`, `DragAsync`, `ScrollWheelAsync`, `SetFocusAsync`, `CloseAsync`, `TakeScreenshotAsync`, `WaitUntilGoneAsync` |
| 1.8.4 | Integration tests — screenshot returns non-empty bytes; wait-until-gone resolves after Notepad dialog is dismissed |
| 1.8.5 | `WaitForAsync(Locator, Func<ElementHandle, bool> condition)` in `ElementResolver`/`App` — generic retry-asserting primitive (poll-until-true, not just poll-until-found); this is the primitive Stage 1.9's `Expect()` API is built on |
| 1.8.6 | `AppOptions.TestDefaults` static — longer implicit wait, shorter action delay, tuned for CI/test-runner use rather than interactive scripting |

**After 1.8.6:** Engine API is production-ready and the planned Phase 1 work is complete. Stage 1.9 adds a new project on top of it — the engine itself can still gain features later; it's just not blocking anything downstream right now.

---

### Stage 1.9 — Test Adapter Layer
> **Unlocks:** Consumers write UI tests against `Expect(locator).ToHaveName(...)` — a retry-asserting API — instead of hand-rolled `FindAsync` + single-shot `Assert.Equal` races. Existing xUnit test projects get fixture/teardown boilerplate for free.
> **Done when:** A Notepad-based test written against `AutoMancerTest`/`Expect()` passes and is shorter than the equivalent hand-rolled `IAsyncLifetime` version in `NotepadWorkflowTests.cs`.
> This stage adds two new projects; it does not modify `AutoMancer.Engine`.

| Batch | Work |
|---|---|
| 1.9.1 | `AutoMancer.Testing` project scaffold — references only `AutoMancer.Engine`, no test-framework dependency |
| 1.9.2 | `Expect(ElementHandle)` / `Expect(App, Locator)` assertion API — `ToHaveName`, `ToBeVisible`, `ToHaveText`, wrapping `App.WaitForAsync` from batch 1.8.5 so assertions poll instead of racing |
| 1.9.3 | On-failure diagnostics — a single-pass `FindAllAsync` lookup folds what was actually found into `ExpectFailedError`'s message; screenshot capture (opt-in) saves to `%TEMP%` and folds the path into the same message. Self-contained, no logger object — matches Playwright's model of a rich failure message over a managed logger |
| 1.9.4 | `AutoMancer.Testing.XUnit` project scaffold — `AppFixture` (`IAsyncLifetime`, one `App` per xUnit collection) and `AutoMancerTest` base class exposing `App` and `Expect` to derived test classes |
| 1.9.5 | `AutoMancerTestOptions.CaptureScreenshotsOnFailure` — one process-wide policy switch (set once, e.g. via `[ModuleInitializer]`) instead of a per-test logger; `AutoMancerTest` exposes it as an overridable default |
| 1.9.6 | Unit tests for `AutoMancer.Testing` (assertion pass/fail timing, retry behavior against a fake provider) + an integration test rewriting one `NotepadWorkflowTests` scenario on `AutoMancerTest`/`Expect()` |

**Scope boundary — what this stage does *not* provide**, left to whichever test project consumes it: which test framework to use (xUnit, NUnit, MSTest — only xUnit gets a first-party adapter here), test parallelism decisions (one `App` per collection vs. per class), what to assert about business logic (this stage provides "does this element exist / have this value," not "did the save succeed"), and test data setup (launching the right app in the right initial state).

**After 1.9.6:** Phase 1 complete. Direct engine calls (`App`/`Locator`) and the `Expect()` wrapper both work against the same engine surface — consumers choose per line of test code, not per project.

---

## Phase 2 — Extended Coverage

> **Prerequisite:** Phase 1 complete and `dotnet build AutoMancer.slnx` reporting 0 errors.
> Every batch here is additive to the Phase 1 engine surface — existing callers and existing tests are unaffected whether or not a given batch has landed. Nothing in this phase is a hard gate for Phase 3.

### Stage 2.1 — Locator Power Tools
> **Unlocks:** Finding elements that have no reliable `Name`/`AutomationId`; querying any built-in UIA property by name instead of a magic number; reaching properties a specific app registered itself, which no fixed enum could ever anticipate; disambiguating identically-named elements by restricting a search to a specific subtree instead of always searching the whole window; and finding items in virtualized lists/grids that aren't realized in the UIA tree until scrolled into view.
> **Done when:** A spatial locator finds an unlabeled `Edit` control next to a known label element in a live app; `Locator.ByProperty(UiaProperty.HelpText, ...)` finds an element via the named enum; a custom, app-registered property is resolved via `RegisterCustomPropertyAsync` and found through `Locator.ByProperty(int, ...)`; `app.FindScopedAsync(locator, dialogScope)` finds a "Cancel" button inside a specific dialog while an identically-named button exists elsewhere in the window; `app.FindByScrollingAsync(listLocator, itemLocator)` finds a list item hundreds of rows below the currently-realized range.

Batch numbers below match the task numbers 1:1 in `extended-coverage-spec.md` (e.g. batch `2.1.7` is Task `2.1.7` there).

| Batch | Work |
|---|---|
| 2.1.1 | `Locator.Near(Locator anchor, SpatialDirection direction, int maxDistancePx = ...)` — new `LocatorStrategy.Spatial` case; the anchor locator, direction (`Above`/`Below`/`LeftOf`/`RightOf`/`Near`), and distance travel as internal `init`-only properties added to the `Locator` record, not encoded into its string `Value` — a nested `Locator` and an `int` don't fit a single string losslessly |
| 2.1.2 | `SpatialMatcher` — resolves the anchor via the existing `ElementResolver.FindAsync`, then filters candidate elements by `BoundingRect` proximity/direction; lives once in `ElementResolver`, not duplicated per provider, since it operates on already-resolved rects rather than raw UIA queries |
| 2.1.3 | `Locator.ByProperty(int propertyId, object value)` — generic escape-hatch strategy for the built-in UIA property set; `Uia3Provider.BuildCondition` routes it straight to `IUIAutomation.CreatePropertyCondition(propertyId, value)`, bypassing the fixed strategy→property map |
| 2.1.4 | `UiaProperty` enum — named constants for the built-in properties worth surfacing (`HelpText`, `LocalizedControlType`, `IsOffscreen`, `ItemStatus`, `IsContentElement`, `AriaRole`, `AriaProperties`, ...) mapped to their well-known integer IDs; `Locator.ByProperty(UiaProperty property, object value)` overload so the common case never needs a raw int |
| 2.1.5 | `RegisterCustomPropertyAsync(Guid, string programmaticName, UiaAutomationType)` — for app-registered custom properties, which don't have stable integer IDs across processes; resolves the GUID (plus its declared name/type, which `IUIAutomationRegistrar.RegisterProperty` requires) to this session's `PropertyId`, then queried via the existing `Locator.ByProperty(int, ...)` from batch 2.1.3 rather than a separate `Locator` factory — a custom property's numeric ID is assigned at registration time and can't be hardcoded, but a bare GUID isn't enough information to resolve it either |
| 2.1.6 | Unit tests for `SpatialMatcher` against a synthetic rect layout; integration tests — spatial locator finds a label's adjacent input, `UiaProperty` enum lookup finds an element by `HelpText`, and a custom-property lookup against a test app that registers one via `AutomationProperties.RegisterProperty` |
| 2.1.7 | Scoped/relative find — `App.FindScopedAsync(Locator locator, Locator scope, CancellationToken ct = default)` (and `FindAllScopedAsync`), distinctly-named methods rather than an overload or widened parameter on `FindAsync`/`FindAllAsync`, which stay untouched. `IElementProvider` splits into unscoped `FindElementAsync`/`FindElementsAsync` and scoped `FindScopedElementAsync`/`FindScopedElementsAsync` (required `ElementHandle scope`, not optional) — `Uia3Provider`/`Uia2Provider` pass `scope.NativeHandle` as the UIA search root instead of the session's root element; `Win32Provider` calls `EnumChildWindows` from `scope`'s `hwnd` instead of the session root's. `ElementResolver`'s scoped methods come in an internal `ElementHandle`-scope form plus the public `Locator`-scope form, which resolves scope fresh every call — that's the only scope shape `App` exposes publicly |
| 2.1.8 | Virtualized-list find — `App.FindByScrollingAsync(ElementHandle container, Locator itemLocator, int maxScrolls = 20, CancellationToken ct = default)`; loops: try 2.1.7's `FindScopedAsync` against `container`, and if not found, scroll `container` one notch via the existing `ScrollWheelAction` and retry. Stops early via `IUIAutomationScrollPattern.CurrentVerticalScrollPercent` — if two consecutive scrolls report the same percentage, the container has hit its end and further attempts would loop forever, so it throws `ElementNotFoundError` immediately rather than burning through `maxScrolls`. Batch 2.2.2 later changed `container` to a `Locator` so a stale container can be re-found |
| 2.1.9 | Unit tests — scoped find against a fake provider returns only descendants of the given scope, not sibling matches elsewhere in the tree; `FindByScrollingAsync` against a fake provider that "reveals" an item only after N simulated scrolls, plus a control test proving it stops (not infinite-loops) when the scroll percentage stalls. Integration tests — scoped find disambiguates two identically-named buttons in different dialogs of a live app; `FindByScrollingAsync` locates a far-down item in a long live `ListView` |

**After 2.1.9:** Locators cover the three cases the fixed strategy set can't reach (unnamed elements, unmapped built-in properties, app-registered properties), plus two disambiguation problems no locator *strategy* alone can solve: which of several identically-matched elements is the right one, and elements the UIA tree hasn't realized yet at all.

---

### Stage 2.2 — Wait and Resilience Primitives
> **Unlocks:** A ready-made vocabulary of wait conditions instead of hand-rolled predicates, a stale UIA element always raising a real, catchable error instead of silently degrading into a bad click — auto-retried by default, or left to the caller via an explicit opt-out — that same wait-condition vocabulary available through `Expect()` (not just `WaitForAsync`), an opt-in way to check whether an element will actually receive a click before committing to one, and input actions that refuse a hidden or disabled target — judged live, not from find-time state — unless forced per call.
> **Done when:** A canned `WaitConditions` predicate works as a drop-in `WaitForAsync` condition; a locator-based action whose element goes stale mid-action raises `StaleElementError`, which `AppOptions.ReresolveOnStale` (default `true`) catches, re-running the original locator and succeeding — set `false` and that same error propagates to the caller instead; an action on a held `ElementHandle` whose element is gone always throws `StaleElementError`, since there's no locator to re-run; `Expect(locator).ToBeEnabledAsync()` polls and fails the same way `ToHaveNameAsync` already does; `app.IsUnobscuredAsync(locator)` returns `false` when another window or an in-app overlay is covering the element's hit point, and `true` once it's clear; clicking a held handle to a menu item whose menu has since closed throws `ElementNotInteractableError`, while `app.Force` performs it.
>
> **The stage runs engine pipeline first, then the layers on top of it:** stale handling (2.2.2–2.2.3) and the actionability gate (2.2.4–2.2.5) both reshape the same action pipeline (`FindAndRunAsync`, `EnsureInteractable`), so they run back to back; `Expect()`'s extensions (2.2.6) then sit on that finished pipeline, so its visibility/enabled assertions can mean the same thing an action waits for; opt-in occlusion (2.2.7–2.2.8) comes last as the one fully independent piece. **The actionability gate and occlusion are a different shape than 2.2.1/2.2.6's predicates:** those are closures over properties an `ElementHandle` already carries, while these need a live COM/Win32 call at check time — the gate shares the predicates' visible/enabled rules but applies them to one batched live read. They're grouped into 2.2 anyway because they're the same actionability-primitive family Selenium's `ExpectedConditions`/Playwright's actionability checks live in, not because they fit 2.2.1's "small predicate closure" contract.

| Batch | Work |
|---|---|
| 2.2.1 | `WaitConditions` static class — canned `Func<ElementHandle, bool>` factories (`IsVisible()`, `NameEquals`, `NameContains`, `TextEquals`, `IsEnabled()`), mirroring Selenium's `ExpectedConditions`; each is a small predicate closure, no new engine surface |
| 2.2.2 | Guiding rule: a `Locator` the caller hands us is the engine's to re-resolve on staleness, an `ElementHandle` is the caller's (`StaleElementError`) — handles inside, locators at the edges. `StaleElementError` — a genuinely stale element (`UIA_E_ELEMENTNOTAVAILABLE`) always throws it, distinct from the pre-existing, unrelated swallow-and-continue for elements that merely fail one property lookup without being gone. `AppOptions.ReresolveOnStale` (default `true`) controls what happens next: each element-targeting `App` method runs as a short sequence — `EnsureWindowNotMinimized`, `FindAndRunAsync` (resolves the locator and runs the action; on staleness, re-runs the **original locator** and retries, polling every `PollIntervalMs` until `ImplicitWaitMs` elapses — the same retry budget/cadence `FindAsync`/`WaitForAsync` already use), `SettleAsync` (the `ActionDelayMs` pause). Re-resolving by locator rather than `RuntimeId` matters: a destroyed-and-recreated element gets a new `RuntimeId`, so the old one can't find it (and recycled ids could match the wrong element); set `ReresolveOnStale = false` to have the error propagate to the caller immediately instead, for tests that want to drive their own recovery. `FindByScrollingAsync`'s container switches from `ElementHandle` to `Locator` (matching `FindScopedAsync`), and its scroll loop re-finds a stale container itself rather than running through `FindAndRunAsync` — each re-find counts toward `maxScrolls`, so a long search keeps its progress and stays bounded by scrolls, not a clock; `Locator.ByRuntimeId(handle.Id)` pins a specific element. `GetValueAsync` raises/retries staleness instead of reading `null`, and UIA2 elements get the same detection as UIA3 — all through one shared definition of stale: the stale HRESULT, E_UNEXPECTED once the owning process has exited, or a readable element detached from the tree (a closed XAML dialog never throws). `FindAllAsync`/`FindAllScopedAsync` stay single-pass, like Playwright's `locator.all()` — waiting for a collection is 2.2.6's `ToHaveCountAsync` — but stop reporting staleness as emptiness: providers raise `StaleElementError` for a gone scope from both single-element and `FindAll` scoped searches (a liveness probe after a null/empty result, since raw UIA on a dead scope doesn't throw); every public `Locator`-scope path re-resolves it — `FindScopedAsync` on its next poll, `FindAllScopedAsync` and both Spatial-scope branches via an immediate, `ImplicitWaitMs`-capped re-run honoring `ReresolveOnStale` — while internal held-`ElementHandle` scopes propagate it to a locator-level retry above them |
| 2.2.3 | Stale-element tests (`WaitConditions` predicate tests shipped with 2.2.1): a resilience test simulating a stale COM failure via a mock provider, verifying the default auto-retry re-resolves and succeeds, a second verifying `ReresolveOnStale = false` lets `StaleElementError` propagate, plus a control test proving a non-stale COM failure is still silently swallowed either way; scoped-find staleness tests (held scopes propagate; `Locator` and Spatial scopes re-resolve, immediately for `FindAll`; the cap and the opt-out propagate; a genuine empty takes one pass) and a Paint process-kill integration test proving a dead scope raises `StaleElementError` from both UIA providers' single and `FindAll` scoped searches while a live scope's genuine miss stays null/empty |
| 2.2.4 | Actionability gate on every input path — `EnsureInteractable` runs before the native Invoke/SetValue path as well as synthesized input (previously the native path had no check, so a hidden or disabled element with InvokePattern/ValuePattern was acted on anyway), for every input action (`ScrollIntoViewAsync`, `SetFocusAsync`, `GetValueAsync` exempt); visible/enabled are judged by one shared definition with `WaitConditions.IsVisible()`/`IsEnabled()` (visible = not offscreen and non-empty bounds; unknown enabled counts as enabled), which previously disagreed with the gate and with each other; `FindAndRunAsync` waits on `ElementNotInteractableError` up to `ImplicitWaitMs` like it does on staleness. The gate (`EnsureInteractable`) and the aim point (`GetCenter`, which validates its own non-empty bounds) are independent helpers, each taking one batched live read (a UIA cache request fetching enabled/offscreen/bounds in a single call, which also detects staleness), so a held handle — or the daemon's stored ones — acts on current state and position, not find-time (a held Notepad menu item read cached-visible after its menu closed, and a native Invoke on it still opened a tab). No opt-out until 2.2.5's `app.Force` |
| 2.2.5 | `app.Force`, keyboard focus, plus tests — `app.Force` is a cached, non-owning view of `App` (same session; disposing it never closes the app; shares the parent's held-input tracking) whose handles skip the enabled/visible gate and its wait — opt-in per call, `await app.Force.ClickAsync(...)`, with no run-wide default yet — but never stale detection, and a forced synthesized input still needs non-empty bounds. Synthesized typing/clearing focuses the target element and confirms live that it (or a descendant) took keyboard focus before any keystroke — today it types into whatever control in the window already has focus — throwing `ElementNotInteractableError` (waited on like the rest of the gate) if it didn't — `app.Force` skips this too, still attempting `SetFocus` but typing wherever focus landed; Win32 hwnds are focused too (via `AttachThreadInput` + `SetFocus`, after their top-level window is foregrounded), and only non-UIA stand-ins keep type-into-the-window. Alongside: `SetFocusAction`/`ScrollAction` cover UIA2 handles (previously a silent no-op) and `SetFocusAction` covers Win32 hwnds. Unit tests: live state overrides find-time state in both directions, the gate runs before native Invoke, the wait polls then throws, `app.Force` skips the gate, the focus check, and the wait but not `StaleElementError` or the non-empty-bounds rule, and doesn't own the session; integration tests: Notepad's held "New tab" menu item, after the menu closes, is rejected by default and opens a tab when held through `app.Force`, and synthesized typing into the Document lands there after focus was moved elsewhere |
| 2.2.6 | Extend `AutoMancer.Testing`'s `LocatorExpect` with assertions built on 2.2.1's vocabulary — `ToBeEnabledAsync()` (`WaitConditions.IsEnabled()`), `ToContainTextAsync(substring)` (`NameContains`), `ToHaveCountAsync(n)` (polls single-pass `FindAllAsync`, Playwright's `toHaveCount`) — so `Expect()` gets the same conditions `WaitForAsync` does instead of only the four hand-written checks from Stage 1.9 (`ToHaveName`/`ToBeVisible`/`ToHaveText`/`ToHaveValueAsync`), and the existing `ToBeVisible`/`ToBeVisibleAsync` move onto `WaitConditions.IsVisible()` so `Expect()` visibility means what actions wait on; unit tests mirroring `ElementExpectTests`/`LocatorExpectTests` |
| 2.2.7 | `App.IsUnobscuredAsync(Locator locator, CancellationToken ct = default)` — opt-in occlusion check, not a gate on any existing action. Cross-window half works for every provider via a new `NativeMethods.WindowFromPoint` compared against the resolved element's own top-level HWND; same-window/sibling-overlay half only for `uia3`-resolved elements, via a new `Uia3Provider` internal helper that walks ancestors from `IUIAutomation.ElementFromPoint` (bounded by the existing `MaxTreeDepth`, compared via `CompareElements`) — a `uia2`/`win32`-resolved element degrades to the cross-window check alone rather than throwing. Not part of `EnsureInteractable` (a point question, irrelevant to native/keyboard input): an internal `ElementInputHelpers.IsUnobscured(element, point)` hit-tests the point `GetCenter` returns, so it checks exactly where a click would go; empty bounds report `false`, and it never foregrounds. Folding it into pointer actions later means a step after `EnsureForeground`, skipped by `app.Force` |
| 2.2.8 | Integration test against live Notepad — an on-screen button reports unobscured; the same button reports obscured once the Save-changes `ContentDialog` covers it |

**After 2.2.8:** `WaitForAsync` and `Expect()` share a starter vocabulary instead of `WaitForAsync` alone having one, a stale element always raises a real, catchable `StaleElementError` instead of silently degrading into a bad click — auto-retried by default, or left to the caller via an explicit opt-out, callers get an explicit, opt-in way to check whether an element will actually receive a click before committing to one, and every input action checks that its target is visible and enabled — on the native path too, and waiting for it like Playwright does — with `app.Force` as a one-line opt-out.

---

### Stage 2.3 — Context Menus, Popups and Windows
> **Unlocks:** Right-click context menus on apps that don't expose them through UIA at all, and more generally, reaching UI outside the session's one root window without making every search span every window. Every provider searches from `session.RootWindowHandle` only, so an unowned dialog, a second main window, or a popup (context menu, dropdown list, flyout, tooltip) is unreachable by an ordinary find. `App.FindDialogAsync`, the only workaround, builds a separate `App` for the same process. That splits options and held-input tracking, and disposing it kills the whole app.
> **Design:**
> - **Searches stay scoped to one window**, so there are no cross-window false matches from shared names or `AutomationId`s.
> - **Real windows are reached by explicitly scoping to them:** `app.WaitForWindowAsync(match)` returns a *window view*, the same `App` with a different root.
> - **Popups are reached through the interaction that opened them:** a general popup handle, of which `ContextMenu` is the first case.
> - **A find never falls back to popups automatically.** That would bring back "which 'Undo'?" ambiguity.
>
> **Done when:**
> - `app.ClickContextMenuItemAsync(target, itemName)` finds and clicks a menu item via the native `HMENU`, on an app whose popup menu UIA can't see.
> - `app.WaitForWindowAsync(match)` returns a view that finds and acts inside a dialog or secondary window, and disposing it leaves the app running.
> - An element held from another window passes the per-action window checks.
> - A popup opened by right-click, left-click, Shift+F10 or hover can be found, acted on and closed through one popup handle. `ContextMenu` is built on it with its public API unchanged.

| Batch | Work |
|---|---|
| 2.3.1 | `ContextMenuAction` — right-clicks the target, then locates the resulting popup window (class `#32768`) via `EnumWindows`/`GetClassName`; tries the existing UIA `Menu`/`MenuItem` path first and only falls back to native when UIA comes back empty, matching the existing provider-chain philosophy |
| 2.3.2 | Native menu item enumeration and invocation — `GetMenu`/`GetSubMenu`/`GetMenuItemInfo` to read item text and state, `GetMenuItemRect` plus a synthetic click (or `TrackPopupMenuEx` command dispatch) to invoke the matched item |
| 2.3.3 | `App.OpenContextMenuAsync(Locator target, ContextMenuTrigger trigger = RightClick)` → `ContextMenu` (`GetItemsAsync`, `ClickItemAsync`, `CloseAsync`), so a test can open and inspect a menu before acting, which matters for popup-window menus a session-rooted `FindAsync` can't reach. `App.ClickContextMenuItemAsync(Locator target, string itemName, ContextMenuTrigger trigger = RightClick)` is the one-call shortcut built on it. Menus open by right-click, Shift+F10 or left-click, and are always detected through UIA3, scoped to the target's own window and processes |
| 2.3.4 | Integration tests against new WinForms (native `#32768` menu, `ContextMenuStrip`, secondary window) and WPF test apps, plus Notepad and Calculator. Covers every menu kind, every trigger, both the UIA3 path and the native `HMENU` path (driven directly, since no app's `#32768` menu was invisible to UIA3), and every error case |
| 2.3.5 | Fix the `FindDialogAsync` dispose bug: a dialog `App` wraps the same process as the main one, and `DisposeAsync` kills it. A dialog `App` must not own the process. Unit test that disposing one leaves the process alone |
| 2.3.6 | Window views. `App.WaitForWindowAsync(WindowMatchOptions match, CancellationToken ct = default)` waits (through the resolver's polling) for a matching visible top-level window of the app's processes, and returns an `App` view rooted at it. It shares the session's process, options, logger, held-input trackers and `Force` handling. Disposing it is a no-op. Every provider already reads `session.RootWindowHandle`, so the view needs no provider changes |
| 2.3.7 | Fix the checks that assume the root window. `EnsureWindowNotMinimized` checks the target element's own top-level window. `Win32Provider`'s scope check records each window handle's process when found, and treats a later change of owner as stale, instead of requiring the session's process |
| 2.3.8 | Dialogs: check whether window views cover them without extra wrapping. Try a classic common dialog (Notepad's Save As, `#32770`, owned top-level), a message box, and an in-window XAML `ContentDialog` (no new window at all). Covers modality, the disabled owner, and foregrounding. Outcome: views covered every dialog tried, so `FindDialogAsync` was removed outright (no `[Obsolete]` shims this early) and its callers moved to `WaitForWindowAsync` |
| 2.3.9 | The general popup pattern. The snapshot → trigger → find-what's-new detection from 2.3.1 becomes a `PopupAction` whose only recognizer is an optional `Locator expect`: the popup is the new surface that is, or contains, a match (a menu is `expect: MenuItem`; anything else the app exposes can be named directly; omitted, any new popup surface). A UIA-invisible native `#32768` is reached by asking `Win32Provider` for `expect` when UIA3 finds nothing, a provider fallback rather than a menu special case. A public `Popup` handle (`App.OpenPopupAsync(Locator target, PopupTrigger trigger, Locator? expect)`) is a view of the `App` whose session is rooted at the popup's surface (`AppSession.WithRootElement`, alongside window views' `WithRootWindow`), so every `App` find, wait, action and `Expect` works inside it; it adds `CloseAsync` and `WaitUntilClosedAsync`. Triggers generalize to `PopupTrigger` (right-click, left-click, Shift+F10, hover, Alt+Down) |
| 2.3.10 | Rebuild `ContextMenu` on `Popup`: `expect: MenuItem`, item listing, and the native `#32768` path. Its public API is unchanged. Regression: the Notepad `ContextMenuDemoTests` sample plus the live checks from 2.3.1–2.3.4 (native, WinForms, WPF, native path driven directly). 2.3.4's tests target this final shape |
| 2.3.11 | More popup kinds through the generic handle: a `ComboBox` dropdown list (Alt+Down or a click), a tooltip (hover), a flyout from a "⋯" button. Integration tests on the 2.3.4 test apps |
| 2.3.12 | Integration tests and samples for window views: a Notepad dialog driven through a view, a held element from a dialog clicked from the main `App`, a view's dispose leaving the app running, a secondary window. Plus `samples/ConsumerNotepadTests` demos for views and popups |
| 2.3.13 | Windows from helper processes. `WindowMatchOptions.IncludeChildProcesses` (default off) makes `WaitForWindowAsync` accept a window owned by any descendant of the target process, read from a process snapshot on every poll. Found by `samples/ConsumerChromeTests`: Chrome shows Save As from a utility process the single-PID wait never saw || 2.3.14 | Window assertions honor it too. `ToHaveDialogAsync` (which promises the same matching as `WaitForWindowAsync`), `ToHaveNoDialogAsync` and `ToHaveWindowCountAsync` accept `IncludeChildProcesses`, through one window-enumeration helper shared with `WaitForWindowAsync` (`ToHaveWindowCountAsync` and `ToHaveNoDialogAsync` gain `WindowMatchOptions` overloads) |

**After 2.3.12:** Context menus join the list of things AutoMancer can drive even when an app's accessibility tree doesn't cooperate. Dialogs, secondary windows and popups are reached the same way everywhere: scope to a window explicitly, or open a popup through what triggers it. No separate `App` objects, and no engine-wide multi-root search.

---

### Stage 2.4 — Resource Diagnostics
> **Unlocks:** Visibility into whether the engine's own COM/UIA interop leaks GDI/USER handles or working-set memory across a long automation run — the exact pattern the existing Notepad/Paint integration suites already exercise by launching and killing real app instances dozens of times.
> **Done when:** `ResourceMonitor.MeasureAsync(app, work)` returns before/after GDI, USER, handle, thread and memory readings, usable to confirm the existing integration suite's repeated launch/kill cycles are clean.

| Batch | Work |
|---|---|
| 2.4.1 | Resource measurement — `ResourceMonitor.MeasureAsync(app, work)` reads GDI/USER objects, kernel handles, threads, working set and private bytes before and after `work` and returns a `ResourceSummary` of deltas; `Capture`/`DiffTo` for checkpoints |
| 2.4.2 | Tests — unit tests for the summary, plus integration tests measuring a live Notepad and the engine host across launch/kill cycles |

**After 2.4.2:** The engine can report its own resource footprint over a run. Multi-monitor positioning, the other half of the original diagnostics idea, stays in Future Work Ideas — it needs a physical multi-monitor rig to pay off, which this doesn't. Phase 2 continues into locator suggestion.

---

### Stage 2.5 — Locator Suggestion
> **Unlocks:** Given any element, the engine can say which locator to use for it — the strongest one that matches only that element — instead of the tester working it out by hand from a tree dump. Built entirely from the snapshot data the tree walker already collects.
> **Done when:** `app.SuggestLocatorAsync(element)` returns a locator that, passed back to `FindAsync`, resolves to that same element.

| Batch | Work |
|---|---|
| 2.5.1 | `LocatorSuggester` — ranks the locators that single out one element in an `ElementSnapshot` tree: a unique `AutomationId`, else a unique `Name`, else a unique `ClassName`, else a positional XPath (the last two marked unstable). `App.SuggestLocatorAsync(ElementHandle)` runs each candidate through `FindAllAsync` and returns the first that matches exactly one element the owning provider reports as the same one, so a suggestion cannot drift from what the engine resolves (UIA3, UIA2 and Win32 each implement their own identity check, because a non-client element's RuntimeId differs by how it was reached; UIA2 and Win32 cannot resolve the XPath, so an element with nothing unique to name it gets no suggestion there). Also fixes `Uia3Provider`'s XPath lookup, which walked the tree twice and returned a neighboring element when the tree changed between walks — it now walks once |
| 2.5.2 | Unit tests against synthetic trees (candidate ranking, duplicate omission, XPath round-trips through `XPathEvaluator`, unknown Id); integration tests that UIA2 (Notepad) and Win32 (the WinForms test app) handles get only accurate suggestions, and that, in a settled Notepad window, every on-screen element — title-bar chrome included — gets a suggestion that `FindAsync` resolves back to that same element, `IsStable` matches the strategy, and multi-match XPath returns every match in order; destroyed, cross-provider and native-menu handles get `null`, and a cancelled token throws. `ConsumerNotepadTests` gains `LocatorSuggestionDemoTests` |

**After 2.5.2:** The engine can locate elements no named strategy reaches, wait on more than raw predicates, opt into stale-element resilience, drive native context menus, and suggest a stable locator for any element — all additive to the Phase 1 surface. This is also the engine half of the Interactive Element Inspector in Future Work Ideas, which would add point resolution and a CLI on top of it. Phase 2 continues into idle wait and visual regression.

---

### Stage 2.6 — Visual Stability Wait and Visual Regression
> **Two general-purpose capabilities, useful against *any* app, UIA-accessible or not:** `WaitForVisualStableAsync` (wait for animations to actually finish instead of guessing with a fixed delay) and visual regression assertions (fail when rendered pixels drift from a stored baseline). Both build on the existing `TakeScreenshotAsync()` capture. The Visual Provider (OCR and template-matching locator fallback for apps with no accessibility tree) used to share this stage and now lives in Future Work Ideas.
>
> **Done when:** a visual regression assertion fails when a window's rendered output drifts from a stored baseline; `app.WaitForVisualStableAsync()` resolves once consecutive screenshots stop changing.

| Batch | Work |
|---|---|
| 2.6.1 | `App.WaitForVisualStableAsync()` — diffs consecutive `TakeScreenshotAsync()` captures at a short interval until two frames match within a pixel-difference threshold, or a timeout is hit; a real settledness check in place of guessing with a fixed delay |
| 2.6.2 | Visual regression snapshot assertion — captures the current window/element region and pixel-diffs it against a stored baseline PNG, failing past a configurable difference threshold; shares the pixel-compare code with 2.6.1. Baselines are same-DPI only: `TakeScreenshotAsync()` captures physical pixels, so a capture at a different display scale than the baseline fails with a message saying so, rather than rescaling (tried and measured live; text rasterisation differs too much across scales to give a dependable threshold) |

**This stage is entirely engine-side** — like the rest of Phase 2, it only touches `AutoMancer.Engine`.

**After 2.6.2:** Any app — UIA-accessible or not — gets real animation-settle waits and pixel-level regression assertions from the existing screenshot infrastructure. The fallback chain stays UIA3 → UIA2 → Win32. Phase 2 continues into engine hardening and examples.

---

### Stage 2.7 — Engine Hardening
> **Unlocks:** A failed find leaves behind an annotated screenshot instead of just a stack trace.
> **Done when:** A failed find under a debug flag leaves an annotated PNG in `%TEMP%`. Done — the stage's other three batches were dropped.

| Batch | Work |
|---|---|
| 2.7.1 | Annotated error screenshots — on `ElementNotFoundError`, capture a screenshot and draw a red overlay around the search area / closest-match bounding rect via GDI+, save to `%TEMP%`; a new `AppOptions`/`ElementProviderOptions` flag (off by default) turns this on. The engine sibling of Stage 1.9's on-failure diagnostics, for direct `App` consumers rather than `Expect()` |
| 2.7.2 | ~~DPI compat matrix~~ — dropped: the engine's only load-bearing DPI piece is `DpiAwareness` (physical-pixel rects, already exercised by every live test), and `DpiHelper`'s logical coordinates have no consumer to validate. Number kept so later references stay stable |
| 2.7.3 | ~~Windows 10/11 compat~~ — dropped: a verification pass that needs a Windows 10 machine the project doesn't have. The integration suite passes on Windows 11; Windows 10 is unverified. Number kept so later references stay stable |
| 2.7.4 | ~~Example projects~~ — dropped: `samples/ConsumerNotepadTests` and `samples/ConsumerVsCodeTests` already cover the Notepad and xunit examples, and a WinForms app built only as an example isn't worth it. Number kept so later references stay stable |

**This stage is entirely engine-side**, same as the rest of Phase 2 — none of the batches touch `AutoMancer.Daemon` or either SDK. Exposing the debug-screenshot flag over HTTP is Phase 3's job (see batch 3.6.1), same split pattern as batch 3.2.8.

**After 2.7.1:** Stage 2.7 is done. Phase 2 continues into one more stage: the UIA pattern coverage the daemon and SDKs already assume exists.

---

### Stage 2.8 — Extended UIA Pattern and Clipboard Actions
> **Unlocks:** Core interaction coverage Phase 1 never reached. Checkboxes, list/combo selections, grid cells, and clipboard text are as common in real Windows apps as clicking a button or typing into a field — Phase 1's action set (`ClickAction`, `TypeAction`, `ScrollAction`, ...) has no answer for any of them today, so a checkbox or a `DataGrid` cell simply can't be driven from `App` without this stage, independent of anything else in the roadmap.
> **Also unblocks Phase 3, whenever that's picked up:** the daemon's `PatternEndpoints`/`ClipboardEndpoints` (roadmap batch 3.2.6) and the SDKs' `ComboBox`/`DataGrid` control classes (sdks-spec.md) need `Toggle`/`ExpandCollapse`/`SelectionItem`/`Grid` and clipboard access to delegate to; without this stage, the daemon can only get there by reaching around the engine (`ElementHandle.NativeHandle` cast directly to `IUIAutomationElement`) instead of calling a real `App` method the way every other endpoint does. This is a secondary bonus, not the reason to build it — Phase 3 has no start date, and the capability stands on its own for direct C# consumers today.
> **Done when:** `app.ToggleAsync(locator)` flips a checkbox's `Toggle.ToggleState`; `app.SelectAsync(locator)`/`GetSelectedItemsAsync(locator)` round-trip a list selection; `app.GetGridCellAsync(locator, row, col)` returns the element at a `DataGrid` cell; `app.SetClipboardTextAsync(...)`/`GetClipboardTextAsync()` round-trip a string through the system clipboard; `app.SetRangeValueAsync(locator, value)`/`GetRangeValueAsync(locator)` round-trip a slider/progress-bar's numeric value. `Expect(app)` also asserts window title, state, bounds, process liveness, dialog presence, visual stability and resource bounds, each retrying until a match or timeout.

| Batch | Work |
|---|---|
| 2.8.1 | `ClipboardAction` — `GetTextAsync`/`SetTextAsync`, each a `Task.Run` wrapper around `System.Windows.Clipboard.GetText()`/`SetText(string)` (`UseWPF` is already enabled in the engine csproj, so no raw `OpenClipboard`/`GetClipboardData` P/Invoke is needed); not element-scoped, same category as `ScreenshotAction`/`WindowAction`; `App.GetClipboardTextAsync()`/`SetClipboardTextAsync(string)` |
| 2.8.2 | `ToggleAction` — `TogglePattern.Toggle()`, mirrors `ScrollAction`'s no-op-when-unsupported shape; `App.ToggleAsync(Locator)` |
| 2.8.3 | `ExpandCollapseAction` — `ExpandCollapsePattern.Expand()`/`Collapse()`; `App.ExpandAsync(Locator)`/`CollapseAsync(Locator)` |
| 2.8.4 | `SelectionAction` — `SelectionItemPattern.Select()`/`AddToSelection()`/`RemoveFromSelection()`; `SelectionPattern.GetCurrentSelection()`/`CanSelectMultiple` for reads; `App.SelectAsync(Locator)`, `AddToSelectionAsync(Locator)`, `RemoveFromSelectionAsync(Locator)`, `GetSelectedItemsAsync(Locator)` |
| 2.8.5 | `GridAction` — `GridPattern.CurrentRowCount`/`CurrentColumnCount`/`GetItem(row, col)` (falling back to `TablePattern` when only that's supported); `App.GetGridRowCountAsync(Locator)`, `GetGridColumnCountAsync(Locator)`, `GetGridCellAsync(Locator, int row, int col)` → `ElementHandle` for the cell, so existing actions/locators work on it unchanged |
| 2.8.6 | Unit tests for each action's no-op/unsupported-pattern path (mirroring `ScrollActionTests`/`SetFocusActionTests`); integration tests — toggle a checkbox, select/multi-select a list, read a `ListView`/`DataGrid`-style control's row and column counts and fetch a specific cell, clipboard round-trip |
| 2.8.7 | `RangeValueAction` — `RangeValuePattern.SetValue(double)`; reads `CurrentValue`/`CurrentMinimum`/`CurrentMaximum`/`CurrentLargeChange`/`CurrentSmallChange`; mirrors `ToggleAction`'s no-op-when-unsupported shape. `App.SetRangeValueAsync(Locator, double value)`, `App.GetRangeValueAsync(Locator)` → a `RangeValueInfo(double Value, double Minimum, double Maximum)` record. Covers sliders, scrollbars, and progress bars — controls Phase 1's `ClickAction`/`DragAction` could only fake with pixel-position math |
| 2.8.8 | Unit tests for `RangeValueAction`'s no-op/unsupported-pattern path; integration test — set a live slider/progress bar's value and read it back, and confirm `CurrentMinimum`/`CurrentMaximum` match the control's declared range |
| 2.8.9 | `AppExpect` window-level assertions, each retrying until a match or timeout and throwing `ExpectFailedError` with `ExpectDiagnostics`, like `ToMatchScreenshotAsync`. State and geometry: `ToHaveTitleAsync(string \| Regex)`, `ToBeMinimizedAsync`/`ToBeMaximizedAsync`/`ToBeForegroundAsync`, `ToHaveBoundsAsync(Rect, tolerancePx)`. Process and windows: `ToBeRunningAsync`/`ToHaveExitedAsync`/`ToBeRespondingAsync`, `ToHaveWindowCountAsync(n)`, `ToHaveDialogAsync(WindowMatchOptions)`/`ToHaveNoDialogAsync()` (reusing Stage 2.3's window-view matching). Stability and resources: `ToBeVisuallyStableAsync()` over Stage 2.6, `ToHaveMemoryBelowAsync`/`ToHaveHandleCountBelowAsync` over Stage 2.4's sampling. Element-level checks stay on `LocatorExpect` |
| 2.8.10 | Unit tests through the `TestingAdapter` fake-provider seam; integration tests against live Notepad that use the new pattern and clipboard actions as setup and teardown, so the end of Stage 2.8 validates both; a `samples/ConsumerNotepadTests` demo |

**After 2.8.10:** Phase 2 complete — **v1**. The engine, CLI, and test adapter are a hardened, complete C# product on their own; this is what ships. Phase 3 (below) is deferred, long-running future work, not the next thing in the queue. Whenever it is picked up, the daemon's `PatternEndpoints`/`ClipboardEndpoints` (Stage 3.2.6) and the SDKs' `ComboBox`/`DataGrid` controls can delegate to real `App` methods instead of reaching around the engine — daemon-spec.md Task 3.2.6 and sdks-spec.md's control-subclass tasks (3.3.5, 3.4.5) should be revisited at that point to switch from the `NativeHandle`-direct workaround to calling these actions.

---

### CLI Parity — Closing the CLI's Gap with the Engine
> **Unlocks:** An AI agent or a shell script can launch an app, look at it, act on it, check the result, and recover from failures using only the command line, with machine-readable output and exit codes that say what kind of failure it was.
> **Done when:** Every engine capability that makes sense as a one-shot command has one, `--json` gives exactly one object for every command (including a mistake in the command line), and a systematic check (random option combinations plus a comparison of `assert`, `find` and `tree` against the full element tree on live Notepad) finds nothing that disagrees.

Not a numbered stage, and entirely CLI-side — `AutoMancer.Engine` isn't touched. Phase 1 left the CLI with five commands (`launch`, `find`, `tree`, `click`, `type`) while Phase 2 grew the engine a long way; this brings the command line up to the engine's surface, each command wrapping one or two existing `App` methods. It ran alongside Phase 2, after Stage 2.6, and is complete. The working plan is `cli-parity-plan.md`.

| Batch | Work |
|---|---|
| CP.1 | Shared command plumbing — one helper that does the argument handling, the attach and the error-to-exit-code mapping, so each command is only what makes it different; a global `--json`; structured errors with a fixed exit-code table (0 success, 1 expectation not met, 2 bad command line, 3 no app to act on, 4 the tool broke) |
| CP.2 | `tree` filters (`--depth`, `--interactive-only`) so an observation doesn't return the whole UI Automation tree, and `find --json` returns the locator that resolved |
| CP.3 | `screenshot` — the window, or one element, as a PNG |
| CP.4 | `assert` — element properties and counts, window stability, and a two-image comparison. Its `--timeout` also drives the engine's own wait, which makes it the CLI's wait: it appears, goes away, or settles. `compare`, `wait` and `wait-stable` were built or planned and folded into it; `suggest` was built and dropped as redundant with `tree`, `find --json` and `assert` |
| CP.5 | `key`, `hotkey` and `hover` |
| CP.6 | Apps are identified by process ID instead of session ID: a global `--pid`, a current target set by `launch` and `configure --attach`, and `configure` for saved engine settings, with everything kept in one atomically written `state.json`. This replaced the first design (one JSON file of sessions in the temp folder), which could lose entries under overlapping commands and could attach to the wrong program after Windows reused a PID |
| CP.7 | `window` — `--move`, `--resize`, `--state`, `--close` and `--kill`, with `--close` and `--kill` clearing the current target when that app goes away |
| CP.8 | `focus`. A `context-menu` command was built and removed: live testing showed `click --right` then `click` on the item works in two steps, and the command failed where those steps succeeded. A `get-value` command was built here and removed again: reading an element's live value belongs with the other property reads, as part of `find --details` in the inspector plan, not in a command of its own |
| CP.9 | Scoped locators — `--within-by` and `--within-value` on every command that takes a locator, backed by one shared option group. Path and XPath locators can't be scoped, because the engine always searches them from the window root |
| CP.10 | A hardening pass — about 3,000 random option combinations, a model-based check of `assert`, `find` and `tree` against the full element tree on live Notepad, and targeted probes for Unicode, file paths, state-file damage and concurrency. It fixed syntax errors ignoring `--json`, text that wasn't UTF-8, a race on the state file, and a set of validation gaps |

**After CP.10:** the command line covers the engine's surface. Left out on purpose are the things that hold state which disappears when the process exits, or that need design for little scripting value: `KeyDownAsync`/`KeyUpAsync`, `DragAsync`, `ScrollWheelAsync`, `OpenPopupAsync` (it returns a stateful `Popup`), custom UIA property registration, `TypeDirectAsync`, and launching a packaged app by its AUMID (`configure --attach` covers the main need). The reference is [src/AutoMancer.Cli/README.md](../src/AutoMancer.Cli/README.md).

---

## Phase 3 — Polyglot HTTP Layer (Future)

> **Not the next phase to pick up after v1.** Phase 2's completion ships v1 — the engine, CLI, and test adapter as a complete, hardened C# product. Phase 3 is deliberately deferred, long-running future work: a daemon and polyglot SDKs on top of that surface, started once v1 has had real time in the field to prove the engine's API and behavior out under sustained use, not immediately after Phase 2 lands. There's no fixed date for starting it — this section documents the plan for when it's picked up.
>
> **Prerequisite:** Phase 1 complete and `dotnet build AutoMancer.slnx` reporting 0 errors. Phase 2 is sequenced first because the daemon gets to wrap a deeper surface if it's already there — but nothing in Phase 2 is a hard technical gate; Phase 3 could start against the Phase 1 surface alone if priorities changed. The engine and `App` facade APIs are settled at this point. The daemon, SDKs, and test adapter are additive — no engine source files are modified for this phase's work.

### Stage 3.1 — Daemon Foundation
> **Unlocks:** Any HTTP client can find elements in a Windows app. `curl` test is possible.
> **Done when:** `curl -X POST http://127.0.0.1:27272/session/.../element -d '{"using":"control type","value":"Edit"}'` returns an element ID.

Batch numbers below match `daemon-spec.md`'s task numbers 1:1 (batch `3.1.3` is Task `3.1.3` there).

| Batch | Work |
|---|---|
| 3.1.1 | Daemon project scaffold — `AutoMancer.Daemon.csproj`, test project; add both to solution |
| 3.1.2 | `W3CErrorWriter`, `HttpContext`, `DaemonConfig` |
| 3.1.3 | `Router` (regex route table), `DaemonSession` (element registry + lock), `SessionManager` |
| 3.1.4 | `StatusEndpoint` + `Program.cs` entry point; smoke test `GET /status` |
| 3.1.5 | `SessionEndpoints` — `POST /session` (parse capabilities, launch/attach, return sessionId), `DELETE /session/:id` |
| 3.1.6 | `FindEndpoints` — 4 W3C find endpoints; routes all strategies including `id` and `automancer:xpath` |
| 3.1.7 | Route `AppOptions.Logger` (owned by `App` since batch 1.1.4) into daemon session construction — attach an `EngineLogger` sink (file or stdout `TextWriter`, configurable via `DaemonConfig`) when building each session's `AppOptions`, so the engine's existing structured operational trace (`ElementResolver` + `AppSession` launch/attach) reaches daemon request handling. Daemon-side only, no engine source changes needed. Unrelated to Stage 1.9's `Expect()` diagnostics, which stay self-contained |

**After 3.1.7:** Full element-finding stack reachable via HTTP, with structured operational logging wired end-to-end. Selenium client can locate elements.

---

### Stage 3.2 — Daemon Interactions and Properties
> **Unlocks:** Full automation loop over HTTP. SDKs can now be built.
> **Done when:** All C# daemon integration tests pass.

Batch numbers below match `daemon-spec.md`'s task numbers 1:1 (batch `3.2.5` is Task `3.2.5` there).

| Batch | Work |
|---|---|
| 3.2.1 | `InteractionEndpoints` — click (with `modifiers` and `button` params), double-click, right-click, hover, value (type), clear, drag, scroll wheel (deltaX/deltaY); coordinate-based click and hover without an element ID |
| 3.2.2 | `PropertyEndpoints` — text, name, enabled, selected, displayed, rect, attribute |
| 3.2.3 | `WindowEndpoints` — size GET/POST, maximize, minimize, restore, close |
| 3.2.4 | `KeyboardEndpoints` — hotkey, key-down/up |
| 3.2.5 | `ScreenshotEndpoint` (base64 PNG), `TimeoutEndpoints`, `ExtensionEndpoints` — provider, scroll-to, app PID, kill, snapshot |
| 3.2.6 | `ClipboardEndpoints` — `GET/POST /session/:id/clipboard` (text); `PatternEndpoints` — expand, collapse, toggle, select, addToSelection, removeFromSelection, allSelectedItems, rowcount, columncount, cell, under each element's `windows/` path segment |
| 3.2.7 | C# daemon integration tests — `DaemonIntegrationTests.cs`; tests covering full HTTP surface including clipboard, pattern commands, and coordinate-based interactions |
| 3.2.8 | Expose the Visual Provider over HTTP — add it to `FindEndpoints`' resolver builder; surface via `automancer:resolverChain` capability. Depends on the Visual Provider (Future Work Ideas) having been built; skip this batch until then |

**After 3.2.8:** Complete daemon. All W3C + extension endpoints covered by C# tests, including the visual fallback provider if it was built first. No Python/TypeScript toolchain needed to verify daemon correctness.

---

### Stage 3.3 — Python SDK
> **Unlocks:** `pip install automancer` and `from automancer import App`.
> **Done when:** `pytest tests/integration/ -m integration` passes all 7 Notepad tests.

Batch numbers below match `sdks-spec.md`'s task numbers 1:1 (batch `3.3.4` is Task `3.3.4` there).

| Batch | Work |
|---|---|
| 3.3.1 | `pyproject.toml`, `errors.py`, package scaffold |
| 3.3.2 | `locator.py` — `build_locator` with all strategies including `runtime_id` and `xpath`; `session.py` — W3C HTTP client, `_unwrap` error mapper, window methods |
| 3.3.3 | `element.py` (`Rect`, `Element`) + `app.py` (`App.launch`, `attach`, `find`, `wait_*`, `window_size`, `maximize`) |
| 3.3.4 | Clipboard, pattern, and grid methods — `App.get_clipboard`/`set_clipboard`; `Element.expand`/`collapse`/`toggle`/`select`/`add_to_selection`/`remove_from_selection`/`all_selected_items`/`row_count`/`column_count`/`cell`. Depends on Stage 2.8 and daemon-spec.md Task 3.2.6; skip or defer if Phase 2 hasn't reached that stage yet |
| 3.3.5 | Control subclasses — `Button`, `TextBox`, `ComboBox`, `DataGrid` |
| 3.3.6 | Integration tests — launch, type, click, attach-by-pid, screenshot, closest-match error; `mypy --strict` pass |

**After 3.3.6:** Python SDK ships.

---

### Stage 3.4 — TypeScript SDK
> **Unlocks:** `npm install automancer` and `import { App } from 'automancer'`.
> **Done when:** `npm test` passes all integration tests; `tsc --noEmit` clean.

Batch numbers below match `sdks-spec.md`'s task numbers 1:1 (batch `3.4.4` is Task `3.4.4` there).

| Batch | Work |
|---|---|
| 3.4.1 | `package.json`, `tsconfig.json`, `errors.ts`, `index.ts` scaffold |
| 3.4.2 | `types.ts` (all interfaces incl. `runtimeId`, `xpath`), `Locator.ts` (`buildLocator`), unit tests; `Session.ts` — HTTP client, error mapper, window methods |
| 3.4.3 | `Element.ts` (async getters + actions) + `App.ts` (launch, attach, find, waitUntilGone, window management) |
| 3.4.4 | Clipboard, pattern, and grid methods — `App.getClipboard`/`setClipboard`; `Element.expand`/`collapse`/`toggle`/`select`/`addToSelection`/`removeFromSelection`/`allSelectedItems`/`rowCount`/`columnCount`/`cell`. Depends on Stage 2.8 and daemon-spec.md Task 3.2.6; skip or defer if Phase 2 hasn't reached that stage yet |
| 3.4.5 | Control subclasses — `Button`, `TextBox`, `ComboBox`, `DataGrid`; integration tests + final `tsc --noEmit` pass |

**After 3.4.5:** Both SDKs ship. The full stack (engine → daemon → SDKs) is complete.

---

### Stage 3.5 — CI Session (`automancer-session`)
> **Unlocks:** Running AutoMancer tests in GitHub Actions and Azure Pipelines without a real desktop.
> **Done when:** `automancer-session start && automancer-session run pytest tests/ && automancer-session stop` exits 0 in a CI pipeline.
> **Not the `automancer` CLI from Stage 1.6.** The CLI (`launch`, `find`, `click`, `type`, `assert`, ...) drives one action at a time against a desktop a human is already logged into — a developer tool. `automancer-session` solves a different problem: `SendInput`/UIA generally need an interactive desktop (`WinSta0\Default`), which most CI runners don't have — clicks silently go nowhere and screenshots come back black. `start`/`stop` create and tear down an isolated virtual desktop (`CreateDesktop`/`SetThreadDesktop`); `run <command>` executes a whole test command (`pytest tests/`, `npm test`, ...) inside it, not individual UI actions.

**No detailed spec doc covers this stage yet** — unlike Phases 1–3's other stages, there's no `Task N` breakdown for `VirtualDesktop.cs`/`automancer-session` in any of the four spec docs. Write one before starting, matching the format of `core-engine-spec.md`/`daemon-spec.md`.

| Batch | Work | Plan ref |
|---|---|---|
| 3.5.1 | `VirtualDesktop.cs` in daemon — `CreateDesktop` / `SetThreadDesktop` Win32 APIs | — |
| 3.5.2 | `automancer-session` CLI — `start`, `run`, `stop`, `list` sub-commands | — |
| 3.5.3 | Session isolation — each `automancer-session start` gets a named desktop; parallel sessions don't interfere | — |
| 3.5.4 | CI example — GitHub Actions `.yml` with start/run/stop steps | — |

**After 3.5.4:** Headless CI works. The `automancer-session run pytest tests/integration/` pattern is validated.

---

### Stage 3.6 — Polish and Release
> **Unlocks:** A publishable daemon + SDK layer on top of the already-shipped v1 engine.
> **Done when:** The Definition of Done checklist below is fully satisfied.

| Batch | Work |
|---|---|
| 3.6.1 | Wire the `automancer:debugScreenshots` session capability — a thin daemon pass-through that turns on the `AppOptions`/`ElementProviderOptions` flag from batch 2.7.1. Depends on Stage 2.7 having shipped; skip or defer otherwise, same pattern as batch 3.2.8 |
| 3.6.2 | `protocol/endpoints.md` — generated endpoint reference from the daemon's route table |
| 3.6.3 | `README.md` — 15-minute quickstart; `pip install automancer` + 10-line Notepad example |
| 3.6.4 | Apache-2.0 license header audit — every `.cs`, `.py`, `.ts` file must start with the copyright line |

---

## Quick-Reference: Definition of Done

**Phase 1 complete when:**
- [x] `dotnet test tests/AutoMancer.Engine.Tests/ --filter "Category!=Integration"` — all unit tests green
- [ ] `dotnet test tests/AutoMancer.Engine.Tests/ --filter "Category=Integration"` — all integration tests green on Windows
- [ ] `automancer launch notepad.exe && automancer tree <id>` produces a readable element tree
- [ ] `ElementNotFoundError` includes `closestMatch` when a near-match exists
- [ ] Double-click, right-click, hover, hotkey, drag all verified against a live app
- [ ] `TakeScreenshotAsync()` returns a valid PNG from a live window
- [ ] `WaitUntilGoneAsync()` resolves correctly when an element disappears
- [ ] `WaitForAsync(locator, condition)` resolves once the condition is true, not merely once the element is found
- [ ] `AutoMancer.Testing` / `AutoMancer.Testing.XUnit` ship; `Expect(locator).ToHaveName(...)` and direct `App`/`Locator` calls both work in the same test method against the same engine surface
- [ ] `dotnet test tests/AutoMancer.Engine.Tests/ --filter "FullyQualifiedName~TestingAdapter"` — all tests green
- [x] Apache-2.0 license header present in all `.cs` source files

**Phase 2 complete when (v1 release):**
- [x] `dotnet test tests/AutoMancer.Engine.Tests/ --filter "Category!=Integration"` — all unit tests green including Phase 2 additions
- [x] A spatial locator finds an unlabeled control relative to a known anchor
- [x] `Locator.ByProperty(UiaProperty.HelpText, ...)` finds an element via the named enum
- [ ] `RegisterCustomPropertyAsync` resolves an app-registered custom property's GUID to an ID, and `Locator.ByProperty(int, ...)` finds an element via it
- [x] `app.FindScopedAsync(locator, element)` only matches descendants of `element`, ignoring identically-matched elements elsewhere in the tree
- [x] `app.FindByScrollingAsync(container, itemLocator)` finds an item in a live virtualized list that isn't realized in the tree until scrolled into view, and throws (rather than looping forever) when the item genuinely isn't there
- [x] A canned `WaitConditions` predicate works as a drop-in `WaitForAsync` condition
- [x] `Expect(locator).ToBeEnabledAsync()` (or another `WaitConditions`-backed assertion) polls and fails the same way the Stage 1.9 `Expect()` checks already do
- [x] Stale-element re-resolve is on by default (`AppOptions.ReresolveOnStale`) and covered by a test — setting it `false` lets `StaleElementError` propagate to the caller
- [x] `app.IsUnobscuredAsync(locator)` returns `false` when another window or an in-app overlay covers the element's hit point, `true` once it's clear, and doesn't change the behavior of any existing action
- [ ] A native context-menu item is found and clicked via the `HMENU` fallback on an app where UIA doesn't expose it
- [x] `ResourceMonitor.MeasureAsync()` returns before/after handle and memory readings over a live test run
- [ ] `app.SuggestLocatorAsync(element)` returns a locator that resolves back to that same element
- [ ] `app.WaitForVisualStableAsync()` resolves once consecutive screenshots stop changing, and a visual regression assertion fails when rendered output drifts from a stored baseline
- [x] A failed find under the debug-screenshot flag leaves an annotated PNG in `%TEMP%`
- [x] `app.ToggleAsync(locator)` flips a checkbox's `Toggle.ToggleState`
- [x] `app.SelectAsync(locator)` / `GetSelectedItemsAsync(locator)` round-trip a list selection
- [x] `app.GetGridCellAsync(locator, row, col)` returns the element at a table/`DataGrid`-style control's cell
- [x] `app.SetClipboardTextAsync(...)` / `GetClipboardTextAsync()` round-trip a string through the system clipboard
- [x] `app.SetRangeValueAsync(locator, value)` / `GetRangeValueAsync(locator)` round-trip a slider or progress bar's numeric value

**Phase 3 complete when (daemon + SDKs shipped — future, deferred work):**
- [ ] `automancer-session start && automancer-session run pytest tests/integration/notepad_test.py && automancer-session stop` exits 0 on clean Windows 11
- [ ] Same test passes at 100%, 125%, 150% DPI without modification
- [ ] Raw `curl` to `/session` with Selenium capabilities creates a session and returns a valid `sessionId`
- [ ] All W3C error responses conform to `{"value":{"error":"...","message":"...","stacktrace":"..."}}`
- [ ] Python SDK passes `mypy --strict` with zero errors
- [ ] TypeScript SDK passes `tsc --noEmit` with zero errors
- [ ] Apache-2.0 license header present in all `.cs`, `.py`, `.ts` source files

---

## Future Work Ideas (Unscheduled)

> Ideas worth building someday but not committed work — no `Phase.Stage.Batch` numbering, no place in the phase sequence above, picked up opportunistically if a real need surfaces rather than on a schedule. Unlike Phases 1–3, nothing else in this roadmap depends on any of these landing, and none of them block v1 or Phase 3.

### Visual Provider (OCR and Template Matching)

**Idea:** A *locator* fallback for apps that expose no accessibility tree at all (legacy ERP, custom-rendered UIs) — finds elements by visible text (OCR) or a reference image (template matching) when no UIA/Win32 strategy can see anything. Originally Stage 2.6 batches 2.6.1–2.6.4; moved here when that stage was narrowed to idle wait and visual regression.

- `VisualProvider` — find-only `IElementProvider`; screenshots the target window via `ScreenshotAction`'s GDI+ path, then dispatches on the locator strategy. Returns `null`/empty on not-found like every other provider.
- OCR path — `Windows.Media.Ocr.OcrEngine` (on-device, no external service, no extra package via the `windows10.x` TFM suffix); `automancer:text` strategy, `Locator.ByText`.
- Template matching — `OpenCvSharp4.Windows` (native-wrapping package; verify it has a build compatible with `net10.0-windows10.0.22621.0` before starting); `automancer:image` strategy, `Locator.ByImage`.
- Adds `visual` as the last entry of the default `ElementProviderOptions.ProviderChain`, which means updating the two unit tests that assert the exact 3-element default chain (`AppOptionsTests`, `ElementProviderOptionsTests`), plus an integration test against a no-UIA test app (raw GDI/Direct2D; none exists yet).
- Unblocks daemon batch 3.2.8 (`automancer:resolverChain` including `"visual"`) and the Python/TypeScript SDKs' `find(text=...)`/`find(image=...)`, and the `examples/legacy-no-uia/` showcase dropped from Stage 2.7.
- **Why it's here instead of a numbered stage:** it's the heaviest piece of the old Stage 2.6 (new native dependency, new test app, nondeterministic OCR/DPI behavior) and nothing in v1 depends on it; the general-purpose idle-wait and visual-regression batches stayed in Phase 2.
- Detailed task breakdown (former Tasks 2.6.1–2.6.4) is preserved in `extended-coverage-spec.md`'s Future Work section.

### Multi-Monitor Positioning

**Idea:** Reposition a window to a specific monitor and read each monitor's bounds/DPI — useful for testing across a multi-monitor rig with mixed scaling.

- `MonitorHelper` — enumerates monitors via `EnumDisplayMonitors`; `App.MoveToMonitorAsync(int monitorIndex)` would reposition a window to a specific monitor's work area.
- **Done when (if picked up):** `MoveToMonitorAsync(index)` relocates a window to a specific monitor, or degrades gracefully — inconclusive, not failed — on single-monitor CI.
- **Why it's here instead of a numbered Phase 2 stage:** it only pays off on a physical multi-monitor rig, which most dev and CI machines don't have — nothing else in the roadmap depends on it, and no downstream stage assumes it exists.
- No detailed task breakdown exists yet — write one, matching the format of `extended-coverage-spec.md`'s other stages, if this gets picked up.

### Interactive Element Inspector

**Idea:** A live "hover to inspect" mode — CLI or lightweight GUI — that highlights whatever element is under the cursor in real time and prints its locator candidates (`Name`, `AutomationId`, `ControlType`, `AutoMancerXPath`), the way browser dev tools' "inspect element" does.

- Point resolution (`Screen.ElementFromPointAsync`, `Screen.GetWindowAtPoint`, `App.AttachByWindowAsync`) and the one-shot CLI lookups (`find --at`, `tree --at`) are built; `LocatorSuggester` (Stage 2.5) supplies the locator. Still to build: the live mode and its highlight overlay.
- New surface is really just a CLI mode (or a tiny always-on-top overlay window) that polls the cursor position and re-renders.
- **Why it's here instead of a numbered stage:** it's a developer-experience tool for *writing* automation faster, not a capability the engine or a consuming test needs — nothing downstream depends on it, and `automancer find`/`tree` already cover the non-interactive version of the same job.

### Structural Snapshot Regression ("Golden Tree" Diffing)

**Idea:** Compare a full `ElementSnapshot` tree against a stored baseline tree (names, types, positions — structure, not pixels) and fail when it drifts, catching accessibility-tree regressions between app versions that look identical on screen but have silently changed underneath.

- Structural counterpart to Stage 2.6's pixel-based visual regression (batch 2.6.2) — same "capture now, diff against a stored baseline" shape, but comparing `ElementSnapshot` trees instead of bitmaps, so it reuses `TrySnapshotAsync` rather than `TakeScreenshotAsync`.
- An app can look pixel-identical while a renamed `AutomationId` or a reordered control silently breaks every locator built against it — pixel regression alone wouldn't catch that.
- **Why it's here instead of extending Stage 2.6:** it's a different signal (tree structure vs. rendered pixels) serving a narrower audience (teams already using `SnapshotAsync` for tree dumps) rather than a gap in the core find/interact surface — nothing else in the roadmap assumes it exists.

### Touch/Pen Input Simulation and Recorded-Gesture Replay

**Idea:** `TouchAction`/`PenAction` via `InitializeTouchInjection`/`InjectTouchInput` (or `InjectSyntheticPointerInput` for pen), for automating apps built for Windows tablet/touch scenarios — tap, swipe, pinch, and pen-hover, none of which `SendInput`'s mouse/keyboard events can produce.

- Genuinely orthogonal to everything Phase 1/2 already cover — `SendInput` mouse events aren't a substitute for real `WM_POINTER`-based touch input, so this isn't an extension of `ClickAction`/`DragAction`, it's a new input pipeline.
- **Recorded-gesture replay, folded into this same idea:** `DragThroughAsync` (already exercised by the Paint art tests — `PaintRatTests`, `PaintFrogTests`, etc.) interpolates straight lines between waypoints at a fixed rate, which is fine for Paint's outline-and-fill-bucket workflow but won't fool an app that keys off velocity or timing — a canvas app with pressure-sensitive brushes, or anything gesture-sensitive. Recording a real demo's mouse timing/velocity curve (and, once pen injection above exists, real pressure/tilt from a Windows Ink-aware app) and replaying it bit-for-bit instead of a constant-speed interpolation would make those tests far more faithful. It's a natural extension of the same input-injection work rather than a separate capability — pen pressure/tilt replay has nowhere to live *without* the touch/pen pipeline existing first.
- **Why it's here instead of a numbered stage:** niche relative to the desktop-mouse-and-keyboard apps the rest of the roadmap targets — real value for a small slice of touch-first and gesture-sensitive Windows apps, but nothing else depends on it and it shouldn't gate v1.

### Remote/Grid Execution

**Idea:** A secured multi-machine mode for the Phase 3 daemon — auth, TLS, and session routing across a farm of Windows VMs — the natural next step after Stage 3.5's `automancer-session` once headless single-machine CI is solved.

- Stage 3.1's daemon is deliberately scoped to `127.0.0.1` only (see `DaemonConfig`); this would be the first time the daemon accepts non-loopback connections, which is a meaningfully different trust boundary (auth, transport security, and probably per-session resource limits) rather than a small addition to existing endpoints.
- **Why it's here instead of a numbered Phase 3 stage:** it's a phase *beyond* Phase 3 — Phase 3 itself has no start date yet, so committing to what comes after it is premature. Worth writing down now so the idea isn't lost, not worth scheduling.

---
