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
- `Test-DqixViewerResearchSelection.ps1`: **27** checks passed using the actual main
  WinForms viewer and synthetic textures/projects, no ROM preparation. This now also
  covers the investigation texture chooser, copied preview, citation copy and the
  "citation does not acknowledge the naming hypothesis" rule. The test opens and
  disposes only its own form. Registered in the workbench acceptance runner.
- Existing `Test-DqixEndToEndWorkflow.ps1`: **45** actual-control checks passed after
  the change. These are synthetic checks, not proof of a real asset/code connection.
- Full `Test-DqixWorkbenchAcceptance.ps1`: all **21** scripts passed at that checkpoint
  (the runner has since grown to 25 scripts with the relocation, source, migration and
  repair/reconnect UI slices),
  including the new main-viewer selection regression. No preparation was started.

## Task 2: adapter delivered and wired; real-data viewer run passed

`DqixMonsterNamingPilot.cs/.ps1` and the reviewed manifest
`dqix-monster-naming-pilot-sources.json` are wired into the viewer, startup
fingerprint, compile lists, and release allowlist. Source pin is exactly
`e40c44b35bc9583a8a0afaca2e8751f8da294533` (Unlicense); the source manifest itself is
checksum-bound and fails closed on other bytes/revisions.

Verification recorded 2026-10-19:

- `Test-DqixMonsterNamingPilot.ps1`: **39 synthetic** checks in the acceptance gate.
  Optional private runs with both retained catalogs and the local source checkout:
  **56 checks**; a prepared-only rerun: **47 checks**. These are adapter checks.
- `Test-DqixMonsterNamingWorkflow.ps1` (opt-in, `-CheckpointPath`, no preparation):
  **23 checks passed twice consecutively** against the completed prepared workspace
  (15,961 assets). It drives the actual main viewer and asserts:
  the Investigate button completes the bounded record -> named resource -> BMD0 chain;
  the two native textures resolve to exactly the browser assets
  `z000b_00_5b79887df473a9ab` and `z000b_01_d216a789a2fa20ce`; the selected texture is
  navigable in both the viewer and the research session; the citation button
  revalidates original inputs and copies the explicitly chosen reviewed loader with its
  immutable URL and source-file hash; the human proposal stays `Hypothesis` /
  `user-claim` / `NotValidated`; the local review, metadata + Markdown export, and
  durable reopen all survive.
- `Test-DqixPortableStartup.ps1` (existing real checkpoint): **23 checks**,
  `PreparationStarted=False`; the existing-checkpoint assertion now reads the
  checkpoint's own `CanonicalAssets` instead of a stale hardcoded count.

```powershell
# Opt-in real-data demonstration; never prepares or extracts a ROM.
.\scripts\Test-DqixMonsterNamingWorkflow.ps1 -CheckpointPath <prepared>\checkpoint\viewer-checkpoint.json
```

Scope boundaries kept explicit in UI and exported reports: numeric ID 2 is not asserted
to be a bestiary display number; bestiary population, animation assignment, shared
textures, field variants, EUR/JPN, ARM binary equivalence, runtime execution, and
upstream naming acceptance are not claimed. Citations are candidates backed by reviewed
source/symbol/delink data, never automatic approval of the proposed semantic name. The
workflow is a local automated demonstration, not a human manual-acceptance session.
