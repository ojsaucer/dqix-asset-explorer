# Research integration checkpoint — 2026-10-19

Scope: integrate and review the research worker deliverable (`DqixResearchSession.cs`,
`DqixResearchStore.cs/.ps1`, `DqixResearchWorkflow.cs/.ps1`, `DqixResearchPanel.cs`,
`DqixResearchWindow.cs`). No ROM preparation, no schema/identity change, no storage-rule
change. Synthetic evidence only; this is not real-ROM or manual UI acceptance.

## What was actually wrong at resume

The worker files existed and the two GUI research tests already passed, but
`DqixResearchSession.cs` was absent from every compile/release list, so
`CompileAll2.ps1` failed with `The type or namespace name 'DqixResearchSession'
could not be found`, and packaged startup would have failed the same way. Two older
integration tests also still used pre-strict-schema fixtures and wrote research JSON
through the export path.

## Changes made

Reference wiring (helper added, nothing removed):

- `CompileAll2.ps1` — added `DqixResearchSession.cs` to the compile list.
- `Initialize-DqixViewerStartup.ps1` — added `DqixResearchSession.cs` to `$helpers`, so it
  is both compiled and covered by the startup fingerprint hash set.
- `Open-DqixResearchWindow.ps1` — added `DqixResearchSession.cs` to the standalone
  launcher's `$files`.
- `dqix-release-files.json` — added `DqixResearchSession.cs` (now exactly once).
- `Test-DqixPackagedStartup.ps1` — `DqixResearchSession.cs` added to the required new
  modules asserted inside the staged bundle.

Host lifecycle:

- `DqixTextureViewer.cs` — `FormClosing` now calls `researchPanel.TryCloseSession()` and
  cancels the close when the panel refuses (dirty editor + Cancel), matching the
  standalone `DqixResearchWindow` contract. Previously the main viewer could close
  without consulting the research save/discard prompt.

Test fixtures corrected to the current strict schema (assertions unchanged, none
removed):

- `Test-DqixWorkbenchIntegration.ps1` — pin must be `owner/repository` + 40-hex commit,
  entity type must be `asset`, claim needs `entityId`/`rationale`/timestamps, and durable
  research is now written via `DqixPortableProject.WriteResearchJson` under a lease
  instead of `ExportJson` into `research/`.
- `Test-DqixRelocationSimulation.ps1` — same corrections, replacing
  `Export-DqixResearch` (an export helper) with the leased durable writer.

## Commands and results (this checkpoint)

| Command | Result |
| --- | --- |
| `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\CompileAll2.ps1` | `compile ok`, exit 0 |
| `Test-DqixResearchStore.ps1` | PASS, 136 checks |
| `Test-DqixResearchWorkflow.ps1` | PASS, 18 checks |
| `Test-DqixResearchWindow.ps1` | PASS (New / dirty Cancel / Discard close releases lease) |
| `Test-DqixEndToEndWorkflow.ps1` | PASS, 45 actual-control checks |
| `Test-DqixWorkbenchIntegration.ps1` | PASS, 10 checks |
| `Test-DqixRelocationSimulation.ps1` | PASS, 26 checks |
| `Test-DqixPackagedStartup.ps1` | PASS, dependency closure verified |
| `Test-DqixReleaseSafety.ps1` | PASS, 99 checks |
| `Test-DqixPortableStartup.ps1 -CheckpointPath ...` | PASS, 23 checks, `PreparationStarted=False` |
| `Test-DqixWorkbenchAcceptance.ps1` | ALL 19 WORKBENCH TESTS PASSED |
| Standalone launcher file-list compile + window construct | PASS |

Existing real checkpoint validation (`CanonicalAssets: 113340`) passed without
preparation, before and after the viewer `FormClosing` change.

## Honest status

- Gate 1 (integrate/review worker deliverable, wire helpers, confirm lease-bound
  save/reopen, all collections preserved, stable linked reviews, explicit import
  conflicts, invalid data rejection, truthful unavailable states): covered by the
  synthetic control tests above.
- Gate 2 (one synthetic durable research workflow through actual controls): the 45
  checks in `Test-DqixEndToEndWorkflow.ps1` exercise actual WinForms controls, save,
  close/reopen, import conflicts, recovery, read-only schema review, and lease release.
  This is synthetic, not a verified real-ROM investigation.
- Not done and not claimed: real-ROM evidence chain (gate 3), prepared-project
  relocation/reconnect (gate 4), UI performance/DPI/keyboard/external-drive manual
  checks (gate 5), clean-room run (gate 6). Physical power-loss/exFAT remains
  uncertified.
