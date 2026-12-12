# P0 comparison: the normal start and `-SelfTest` on one workspace

Date: 2026-12-12. Artifact: `C:\Users\johnn\Desktop\v1-acceptance\app-new\DQIXAssetExplorer.exe`,
136,742,912 bytes, SHA-256 `93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0`,
product version `1.0.0+c81f81a4`, source `d170b84`.
Workspace: `C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean` (build `a5bbe96f69256d97/b-251d452f2153`).
Receipt: `start-paths-artifact-2026-12-12.txt` in the evidence folder.
Driver: `tests\qa\Compare-DqixStartPaths.ps1` (one line, below).

## 1. The normal start (what a double-click does)

```
"C:\Users\johnn\Desktop\v1-acceptance\app-new\DQIXAssetExplorer.exe" -Workspace "C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean"
```

The run was started on a private Windows desktop (`DQIXQA-740fb27ace7e45f39d5d249eb5eaebcf`),
so its dialog could be read without appearing on the desktop in use. The window text was taken with
`WM_GETTEXT`, then the process tree was killed. The process was alive 4 s after start with one
dialog open.

| Part | Text, word for word |
|------|---------------------|
| Caption | `DQIX Asset Explorer` |
| Body line 1 | `DQIX Asset Explorer could not start.` |
| Body line 2 | (empty) |
| Body line 3 | `Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.` |
| Button | `OK` |

The same workspace, the same exe, the same guard text as the 05:32 capture. No window was clicked.

## 2. `-SelfTest` on the same exe and the same workspace

```
"C:\Users\johnn\Desktop\v1-acceptance\app-new\DQIXAssetExplorer.exe" -Workspace "C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean" -SelfTest
```

| Fact | Value |
|------|-------|
| Exit | 1 |
| Console | `SELFTEST FAIL: A wait of 120000 ms ended before its condition arrived.` |
| Report | `ws-clean\Diagnostics\SELFTEST.txt`, written this run |
| Report `Result` | `Result: FAIL - A wait of 120000 ms ended before its condition arrived.` |

The workspace opened. The only failure is the two-minute map-picker wait. This is the 05:28
behaviour again, and it is not a pass.

## 3. Why the two calls differ

Both calls run the same executable from the same folder on the same workspace. The difference is in
the source at `d170b84`, the artifact's own commit:

- `Program.Run` calls `WorkspaceLocator.AssertPreparationWorkspace` (line 674 of
  `src\DqixDesktop\Program.cs`).
- `Program.SelfTest` (line 753) opens the workspace with `Open(args, true)` and **never calls that
  guard**.
- At `d170b84` the guard refuses any code folder inside the data folder:
  `if (IsInside(code, data) || ...) throw ...`. A one-file build runs its child from
  `<workspace>\Runtime\app\<payload-hash>`, which is inside the workspace. The normal start
  therefore refuses, and the self-test never asks.

So the self-test's `SELFTEST` start is **not** evidence that the workspace would open at the first
real start. It is evidence that the prepared data reads. That is why the self-test was green while
the window was refused.

## 4. The fix, and which builds have it

Commit `1a40b28` contains both changes:

- The guard accepts a code folder under `<workspace>\Runtime` as app-managed data
  (`codeIsAppManaged`), and still refuses the workspace that is the program folder itself.
- `SelfTest` calls the same guard, with the comment that a packaged build once reported a passing
  self-test and then refused the same workspace at the first real start.

No published artifact contains `1a40b28`. The artifact is `d170b84`. The folder build of
`437244b` used for the QA-05 retest also predates the fix. **Publish from `1a40b28` or later.**

## 4b. What the next build does: the guard is fixed, a new start failure replaces it

I built the integration head `d8624d7` here (356 files, exe 162,816 bytes, SHA-256
`b3dc1a348f2f5d33f181a2088d62604d6c7d516f006695032889a08894c321ef`) and ran the same two calls on
the same workspace. Receipt: `start-paths-head-2026-12-12.txt`.

- The normal start **opens the workspace**: the viewer window
  `DQIX private library - original images and previews` is created. The guard no longer refuses.
- A dialog is still on screen, so the start still fails as a user experience:

  | Part | Text, word for word |
  |------|---------------------|
  | Caption | `DQIX Asset Explorer` |
  | Body | `DQIX Asset Explorer could not start.` then `Thread exception mode cannot be changed once any Controls are created on the thread.` |

  That is `Application.SetUnhandledExceptionMode` throwing because the code that sets it runs after
a control exists. The artifact never reached this line: the guard refused first. The self-test sets
the mode before it opens any window, which is why the self-test is not affected.

- `-SelfTest` on the same build opened the workspace and failed only at the 120 s map wait
  (`SELFTEST FAIL: A wait of 120000 ms ended before its condition arrived.`), exit 1.

So the guard change is correct, and the next release still needs the exception-mode call moved to
before the first control is created. This is **F-09** in the matrix, P0 by the class rule (a crash
at first start), and it blocks the fresh-user flow just as the guard did.

## 5. Reproduction

```
powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests\qa\Compare-DqixStartPaths.ps1 -Exe <exe> -Workspace <prepared workspace>
```

The script starts the normal path on a private desktop, reads the dialog text, kills that process
tree only, and then runs `-SelfTest` on the same workspace and prints its exit code and report line.
