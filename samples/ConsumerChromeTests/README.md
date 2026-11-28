# ConsumerChromeTests

A working test project built with `AutoMancer.Testing`/`AutoMancer.Testing.XUnit`, using only public API, that automates Google Chrome the way a user sees it: the real window, the real Save As and Open dialogs, the real permission bubble, the real clipboard, the browser's own tabs and menus.

**For a guide to the API this project demonstrates, see [TESTING.md](../../TESTING.md).** This file is an index of what's in this folder.

## Run it

```bash
dotnet test samples/ConsumerChromeTests/
```

Requires Windows + Google Chrome. It launches its own isolated Chrome (own `--user-data-dir`, with downloads and Save As pointed at a folder inside it), so it never touches a Chrome you already have open or your real Downloads folder. It serves a small fixture site from localhost, so it needs no network. It drives real mouse and keyboard input, so don't use the machine while it runs, and don't run it alongside the Notepad projects (two tests launch Notepad).

## How the folder is laid out

| Folder | What's in it |
|---|---|
| [`Site/`](Site/) | The pages Chrome loads, as plain files: [`index.html`](Site/index.html) (one element per test area, each commented), [`second.html`](Site/second.html) for navigation, and [`report.txt`](Site/report.txt) for the download. The build copies them next to the test assembly. |
| [`Setup/`](Setup/) | Everything that gets Chrome ready before a test runs: launching it, serving `Site/`, and the base class the tests share |
| [`Tests/`](Tests/) | The demo tests, one class per area |

## What's demonstrated where

**Setup**

| File | What it shows |
|---|---|
| [`ChromeLauncher.cs`](Setup/ChromeLauncher.cs) | An isolated launch with `AppOptions.Arguments`, `WindowMatchOptions.RequireNewWindow` and `KillEntireProcessTree`; `--force-renderer-accessibility` so the page's UI Automation tree exists up front; a pre-seeded `Preferences` file that sends downloads to the profile |
| [`ChromeFixture.cs`](Setup/ChromeFixture.cs) | An `AppFixture` that starts the site, then launches Chrome on it in a fresh profile, and cleans both up afterwards |
| [`FixtureSite.cs`](Setup/FixtureSite.cs) | A small in-process `HttpListener` serving `Site/` on a free `localhost` port (a `localhost` origin is a secure context, so notification prompts work) |
| [`ChromeTest.cs`](Setup/ChromeTest.cs) | The base class the tests share: `Browser`, the Chrome window under test (the fixture's `App`, declared here so tests don't rely on an inherited name); the permission-bubble click retry; and a file dialog found through `IncludeChildProcesses` |
| [`ChromeCollection.cs`](Setup/ChromeCollection.cs), [`TestSetup.cs`](Setup/TestSetup.cs) | One sequential xUnit collection for every class (one desktop, one foreground), and failure screenshots turned on for the assembly |

**Tests**

| File | What it shows |
|---|---|
| [`SaveAsDialogDemoTests.cs`](Tests/SaveAsDialogDemoTests.cs) | Ctrl+S through the native Save As dialog, confirmed and cancelled; `Expect().ToHaveDialogAsync` / `ToHaveNoDialogAsync` with `IncludeChildProcesses` around it; the saved file checked on disk |
| [`OpenFileDialogDemoTests.cs`](Tests/OpenFileDialogDemoTests.cs) | The Open dialog an `<input type="file">` raises, confirmed and cancelled, read back through the page's own result line |
| [`PermissionPromptDemoTests.cs`](Tests/PermissionPromptDemoTests.cs), [`PermissionBlockDemoTests.cs`](Tests/PermissionBlockDemoTests.cs) | Allow and Block on the notification permission bubble, each in its own class because Chrome remembers a site's decision |
| [`CrossAppClipboardDemoTests.cs`](Tests/CrossAppClipboardDemoTests.cs) | The system clipboard between Chrome and Notepad in both directions, plus `SetClipboardTextAsync` pasted into the page |
| [`DownloadDemoTests.cs`](Tests/DownloadDemoTests.cs) | A download link: the file on disk matches `Site/report.txt`, and the toolbar shows its own "New download available" button |
| [`BrowserChromeDemoTests.cs`](Tests/BrowserChromeDemoTests.cs) | Tabs (new, navigate through the address bar, close), the Back button's enabled state, and the app menu opened as a popup |
| [`PrintPreviewDemoTests.cs`](Tests/PrintPreviewDemoTests.cs) | Chrome's print preview opened with Ctrl+P and cancelled |

## What this does and doesn't replace

Playwright drives the page over the DevTools protocol and is the better tool for testing a web app's content (CSS selectors, network mocking, headless, parallel). Nothing here competes with that. This sample is about the layer around the page, which Playwright either skips or can't reach:

- **Playwright can do the outcome without the UI.** It intercepts downloads (`download.saveAs`), answers file choosers (`setInputFiles`), pre-grants permissions (`grantPermissions`) and reads page clipboard text. These tests exercise the real dialogs and bubble instead, which matters when the dialog or bubble is the thing under test.
- **Playwright can't do it at all** for the File System Access picker, extension toolbar popups, protocol-handler prompts, the browser's own toolbar and menus, or moving data into another application.

## Chrome behaviors this sample works around

- **File dialogs live in a separate utility process.** Chrome runs Save As and Open in a `chrome.mojom.UtilWin` helper, not the browser process, and `WaitForWindowAsync` only looks at the app's own process by default. The tests set `WindowMatchOptions.IncludeChildProcesses`, which widens the search to Chrome's whole process tree (and `ToHaveDialogAsync` / `ToHaveNoDialogAsync` accept the same option). UI Automation also nests the dialog under Chrome's window, so locators on the main `App` can *see* it, but keystrokes sent through the main `App` pull the foreground back to Chrome, so typing has to go through the dialog's own window view.
- **UIA value-set doesn't commit in the dialog.** `TypeAsync` on the dialog's file-name field shows the text, but Save then writes the default name. Real keystrokes (through the dialog's view) do commit.
- **Permission bubbles ignore early clicks.** Chrome drops clicks on a prompt for a moment after it opens, and retrying faster than that window keeps tripping it, so the test clicks once a second until the bubble is gone.
- **Ctrl+S before the page loads does nothing.** The tests wait for a page element before sending it.
- **Tab names carry a memory badge** ("Second Page - Memory usage - 37 MB"), so tabs are matched on how their name starts.
- **Notepad's clipboard data lives and dies with Notepad.** Close it before pasting and the clipboard is empty, so the paste happens first.
- **A click right after another window was in front can leave focus where it was.** The clipboard tests focus the target textarea with `SetFocusAsync` instead of clicking it.
- **Geolocation is a poor fixture.** Its result also depends on the Windows location service, so the page asks for notifications, which resolve the same way every time.
- **Your own Chrome is off-limits.** Launching without `RequireNewWindow` can attach to an already-open Chrome (single-instance handoff); the launcher sets it so the suite never does.
