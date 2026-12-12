# F-09: the normal start throws after the viewer exists

Date: 2026-12-12. Build: integration head `d8624d7`, folder build, exe 162,816 bytes, SHA-256
`b3dc1a348f2f5d33f181a2088d62604d6c7d516f006695032889a08894c321ef`.
Workspace: `C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean`.
Receipt: `start-paths-head-2026-12-12.txt`.

## The command and the words on screen

```
"C:\Users\johnn\Desktop\v1-acceptance\builds\DQIXAssetExplorer-HEAD-d8624d7\DQIXAssetExplorer.exe" -Workspace "C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean"
```

The viewer window is created (`DQIX private library - original images and previews`), then a modal
dialog appears:

```
DQIX Asset Explorer could not start.

Thread exception mode cannot be changed once any Controls are created on the thread.
```

That text is built by the `catch` in `MainCore` (lines 203-204): `"DQIX Asset Explorer could not start."`
plus the exception message. The window was read on a private desktop. No button was pressed; the process tree was killed after
the text was captured. While the dialog is open, the start never reaches `Application.Run`.

## The call site, exactly

`src\DqixDesktop\Program.cs` in `d8624d7`:

| Line | Call | What it does |
|------|------|--------------|
| 726 | `DqixTextureViewer viewer = new DqixTextureViewer(startup.Library, …VIEWER_USER_DATA);` | **Creates the first control on the thread**: the form and all its panels. |
| 727-732 | `viewer.SuppressErrorDialogs = true;` `AttachMaps` `AttachPackages` `AttachGameFonts` | Fill the viewer. |
| 734-738 | five `Console.Out.WriteLine` lines | Print the workspace, checkpoint, manifests, cache and rows. |
| 739-750 | `if (selfCheck) { … return …; }` | `-SelfCheck` leaves here. |
| 775 | `Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);` | **Throws** `InvalidOperationException`, because line 726 already created a control. |
| 776-785 | `Application.ThreadException += …`, `AppDomain.CurrentDomain.UnhandledException += …` | Never reached. |
| 786 | `Application.Run(viewer);` | Never reached. |

Earlier control creation on this thread, in order: **line 726 only**. `RomPicker` (line 702) runs
only when no checkpoint was found, which is not this path. `StartupService.Open` and
`ProtectExports` create no controls.

The two start modes that set the mode in the correct order, and so do not show the fault:

- line 321, `MovieProbe`: the call is before `new Form()` on line 322.
- line 802, `SelfTest`: the call is before `Open` and before `new DqixTextureViewer` on line 850.

## Why `-SelfCheck` cannot see it

`-SelfCheck` opens the viewer and runs every section, then returns at line 750 — before line 775.
It never calls `SetUnhandledExceptionMode`, so the fault cannot occur on that path. A green
`SELF-CHECK: all sections opened` means the sections open; it does **not** mean the normal start
works. `-SelfTest` creates the mode early (line 802), so it is green for the same reason: it takes a
different order, not the user's.

**Seen, not inferred:** on this same exe and workspace, `-SelfCheck` printed 29 lines ending
`SELF-CHECK: all sections opened` and exited 0, while the normal start on the same exe and workspace
stopped at `Thread exception mode cannot be changed once any Controls are created on the thread.`
Receipt: `selfcheck-head-2026-12-12.txt`.

The normal start is the only path that calls the mode **after** a control exists. That path has no
switch, so it can only be tested by starting the window.

## The fix

Set the mode, and attach both handlers, **before** the first control is created: at the start of
`MainCore`, beside `Application.EnableVisualStyles()` / `SetCompatibleTextRenderingDefault`, or in
`Run` immediately after `Open` and before line 726. Delete the call at 775, so a second call cannot
throw for the same reason. A `try/catch` around line 775 only moves the fault one line later.

## How QA retests it

```
powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests\qa\Compare-DqixStartPaths.ps1 -Exe <exe> -Workspace <prepared ws>
```

It starts the normal path on a private desktop, prints every dialog word for word, kills that tree,
then runs `-SelfTest` on the same workspace. A pass is: no `#32770` dialog, and the viewer window
`DQIX private library - original images and previews` present.
