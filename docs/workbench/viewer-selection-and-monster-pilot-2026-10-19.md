# Viewer selection and monster research pilot

User-approved scope: (1) fix the main viewer selection bridge; (2) deliver one
source-backed monster/resource/code investigation. No extraction or clean-room rebuild.

## Task 1: implemented, targeted regression verified

- `DqixTextureViewer.Inspect` calls `researchPanel.SelectAsset`, not the legacy
  editor-model API with the original borrowed store.
- Panel navigation updates current project selection and keeps history before/after
  project creation, switching, closing and reopening.
- Changing the research asset with an unfinished editor prompts Store in memory /
  Discard / Cancel. A stored draft remains attached to the previous asset; it is not
  silently retargeted. Incoming assets do not inherit old manual-reference consent.
- A cancelled history move restores its prior position; browsing itself remains usable.
- `Test-DqixViewerResearchSelection.ps1`: **22** checks passed using the actual main
  WinForms viewer and synthetic textures/projects, no ROM preparation. The test opens
  and disposes only its own form. Registered in the workbench acceptance runner.
- Existing `Test-DqixEndToEndWorkflow.ps1`: **45** actual-control checks passed after
  the change. These are synthetic checks, not proof of a real asset/code connection.
- Full `Test-DqixWorkbenchAcceptance.ps1`: all **20** scripts passed after integration,
  including the new main-viewer selection regression. No preparation was started.

## Task 2: adapter delivered and wired; real-data UI run opt-in

`DqixMonsterNamingPilot.cs/.ps1` and the reviewed manifest
`dqix-monster-naming-pilot-sources.json` are wired into the viewer, startup
fingerprint, compile lists, and release allowlist. `Test-DqixMonsterNamingPilot.ps1`
passes inside the 21-test gate; `monster-naming-pilot.md` records 39 synthetic plus 17
optional private adapter checks. The main-viewer real-data workflow
`Test-DqixMonsterNamingWorkflow.ps1` is opt-in (`-CheckpointPath`) and was **not** run
in this pass, so the real-ROM naming chain is not claimed as manually accepted.
