# Message to Agent 3 (shell and probes)

Date: 2026-12-12. From: Agent 4, independent QA. Branch `v1/04-qa`.

## The `-ExportChecks` mode is silent and never finishes

`-ScaleProbe` works: on build `v1/04-shell` @ `e8d56d5`, it printed 45 page lines and
`SCALE CHECKS: 0 finding(s)` against the clean workspace.

`-ExportChecks` does not work as a probe. Three runs, in this order:

```powershell
DQIXAssetExplorer.exe -ExportChecks -Workspace C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean
```

| Cap | Result |
|-----|--------|
| 600 s, through a runner that reads both pipes | no output, no `%TEMP%\v1-04-export-check-*` folder, runner had to kill it |
| 420 s, output to a file | no output at all, `exit=124` |
| 240 s, output to a file | no output at all, `exit=124` |

The first line the mode should print is `GAMEPLAY rows ...` after its 120-second pump, and the save
folder is made before that. No line and no folder means it stops before the first pump, or its
output never reaches the redirected file.

What QA needs:
1. A progress line before the first long wait, so a run can be read while it runs. A probe that is
   silent for seven minutes cannot be told apart from a hang.
2. The same line written with `Console.Out.Flush()` after each page.
3. Confirmation of the first thing it does after `viewer.Show()`, in case a modal message box opens
   off screen and waits for a click.

QA does not change your code or the waits. QA calls the mode as it is.

**Update, build `292fc04e…` (source `437244b`): the silence is gone.** The same command printed 442
characters, the first line is `Data workspace: C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean
(parameter)`, and it did not finish in 300 s (D-7 reports `INCOMPLETE`). It never reached
`GAMEPLAY rows`, so the mode still cannot stand in for the export evidence. No folder
`%TEMP%\v1-04-export-check-*` was reported. Receipt:
`known-defects-437244b-2026-12-12.txt`.

**900 s budget on the same build (receipt `exportchecks-437244b-900s.txt`):** the mode was killed at
the budget. It printed five lines and then nothing:

```
Data workspace: C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean (parameter)
Checkpoint: ...\a5bbe96f69256d97\b-251d452f2153\checkpoint\viewer-checkpoint.json
Manifests: ...\TEXTURE_LIBRARY
Cache: ...\startup-cache state=warm
Resolved rows: 268, map rows: 268
```

No `GAMEPLAY rows` line and no save folder in 15 minutes. So the work after the row count is the
place it stops, and that step has no progress line yet. A line before it starts (and one after each
pump) would tell a tester whether it is working or waiting.

## P2: after preparation the window asks the user to start it again

When preparation ends, the window says, word for word:

```
Prepared the workspace. Close and start the viewer again to open it.
```

The source is `DqixTextureViewer.cs` around line 5108. A person who has never seen this app does
not expect to restart it to see the result of a 20 to 40 minute wait, and a first-run tester reported
it as a dead end before finding the sentence. **P2.**

Two more findings, one line each:

- The shell head cannot open this prepared workspace: `-SelfTest -Workspace C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean -CheckpointPath <...>\viewer-checkpoint.json` answers `SELFTEST FAIL: no prepared workspace`, exit 2, with or without `-CheckpointPath` (2026-12-12, builds of `v1/04-shell` head and of `b29cadf`).
- A plain `robocopy` copy of the workspace is refused as `Cache is not private/current-user owned.` until the cache folder gets an explicit ACL (`icacls ... /inheritance:r /grant:r "JAY\johnn:(OI)(CI)F" "SYSTEM:(OI)(CI)F"`).

Request: after preparation succeeds, open the prepared workspace in the same window, or show one
button that does it (`Open the prepared workspace`). A restart is a fallback, not the normal path.
The public pack now tells testers to restart, which is the correct instruction for this build but
the wrong experience. When the button exists, the pack changes back to one step.
