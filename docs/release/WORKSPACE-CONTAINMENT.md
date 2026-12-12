# Workspace containment audit

Scope: every write the app makes. Source: `src/DqixDesktop`, 142 write calls found by name
(`Directory.CreateDirectory`, `File.WriteAllText`, `File.WriteAllBytes`, `File.Move`, `File.Copy`,
`File.Delete`, `Directory.Delete`, `File.Replace`), plus every path root in the tree
(`GetTempPath`, `CurrentDirectory`, `BaseDirectory`, `SpecialFolder`).

## Write groups and verdict

| Group | Where the path comes from | Verdict |
|---|---|---|
| Stage output (`Preparation/*Stage.cs`, `StageManifest.cs`, `AtomicFile.cs`) | the build folder the wrapper passes as `--out` | inside the workspace |
| Texture and 2D work folders | `context.Output` under the same build | inside the workspace |
| Candidate staging (`CandidateStage.cs`, `AtomicFile.cs`) | build folder, `.staging-*` beside the target | inside the workspace |
| Model cache and pending conversion (`DqixModelResources.cs` 1253, 1623–1625, 1683, 1801, 1821–1861, 2158) | `Paths.CacheRoot`, `PendingOf`, `ReceiptOf` — the workspace layout | inside the workspace |
| Ship-set cache copies (2158–2247) | `CacheRoot` under the workspace | inside the workspace |
| Viewer user data (`DqixViewerStartup.cs` 220–376, `DqixTextureViewer.cs` 2148, 2740, 2936, 3120, 5123, 7253–7293) | `Paths.ViewerUserData`, a workspace child that holds locks and the atomic-write part files | inside the workspace |
| Diagnostics (`Program.cs` 48, 583, 270–303, 506–507) | `Paths.Diagnostics`, `Runtime\tools` | inside the workspace |
| Export (`DqixTextureExport.cs` 61–385, `DqixTextureViewer.cs` 2515, 3195, `Program.cs` 393, 1109) | the destination the user chose in the save dialog or `-Out` | the user's choice; allowed |
| ROM read and unpack (`Program.cs` 464) | read only | no write |

## Rules that hold in code today

- `ProtectExports` refuses an export destination inside the code folder, the app folder or the ROM
  folder, so a user cannot overwrite the shipped exe or the source ROM.
- The guarded library (My Documents, Desktop, the app folder, the current folder, the workspace) is
  compared against the export destination and refused when it matches.
- `-SelfCheck` reports workspace, layout, cache and diagnostics folders; none is created outside the
  workspace.

## Measured this cycle

- The published exe wrote only two files for the movie probe, both in the destination given with `-Out`:
  `xenlon_OP_A.mp4` (8,453,544 bytes) and `player.png` (115,446 bytes).
- Runtime tools land in `<workspace>\Runtime\tools`, not beside the exe: the movie probe printed that
  path.
- Nothing was written beside the exe in the publish folder during the window run.

## Open

The per-site table names each file and line, but the audit did not yet walk every one of the 142 calls
with a running app to watch the file system. That walk is the remaining step, and it needs a real
workspace on a machine where the test may run. Until then this audit states the roots, the rules and
the three measured runs, not a complete proof.
