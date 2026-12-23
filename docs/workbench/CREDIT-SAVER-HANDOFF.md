# Low-credit continuation brief

Updated: 2026-10-20. Read this first; do not reconstruct the whole chat.

## Paid-model cutoff

User has run out of paid credits. Continue with a free model only. Catalog verified
`opencode/deepseek-v4.1-flash-free` with low/high/max variants and zero listed token
cost. In the OpenCode UI use `/models`; CLI availability is not guaranteed (the
reviewer's shell could not find `opencode` on PATH).
Do not spawn paid-model agents or restart unfinished work blindly. The last research
assignment was background session `ses_ead06d343ffeURQaI2CF9uOQsI`; its final result
has not yet been reviewed at this cutoff. Stop/resolve any active paid worker before
another agent edits the same files. First inspect current status and any returned
research hand-off, then perform only missing compilation/integration wiring and
targeted verification. The current storage/startup checkpoint is verified below;
research integration must not be assumed complete.

## Goal

Finish a self-contained Windows DQIX asset/code research workbench. Offline browsing;
optional decomp checkout; durable naming proposals/reviews; organized responsive UI.
No ROM rebuilding, live emulator, painting UI, automatic upstream edits, new regional
support, or framework rewrite this pass. Existing exports/source integrity must survive.

## Verified state at this checkpoint

- Startup portable defaults fixed: flat app uses contained `DQIX_DATA/`; a marked
  portable root can use app/data siblings. Explicit workspace overrides retained.
- Startup lifecycle/failure diagnostics added; GUI visibility independently tested.
  Historical silent exit did not reproduce and its original cause remains unknown.
- Strict project schemas, snapshots/restore retention, journaled per-file JSON writes,
  and lease-based locking implemented. Physical power-loss/exFAT not certified.
- Parent wired `DqixDurableJson.cs` and framework references into packaging/startup/
  research launch/test compile lists. Do not remove these dependencies.
- Parent verification: all **30** workbench scripts passed on 2026-10-20, including the
  migration-safety, citation-identity, session-reconnect, navigation and dark-mode
  changes; **24** scoped startup checks without a checkpoint (**25** with the existing
  checkpoint) passed after storage integration. Earlier startup GUI test passed **39**
  checks.
- 2026-10-20 package check: `RELEASE_BUNDLE_CLEAN_20261020_R2` built (92 files,
  1,281,019-byte zip, no game assets); all manifest hashes and the 91-file dependency
  closure verified; synthetic packaged startup passes. The repo-bound private checkpoint
  is not directly usable from the public bundle because it references repo-root
  `UNPACKED\arm9.bin`; the launcher now names that missing resource.
- Fresh-user packaged acceptance (**R3**) now **passes for the public first-run scope**:
  clean extraction, fresh default-`DQIX_DATA` preparation (EXIT=0, 34.1 min), default
  discovery (`15,961` assets, `20,954` occurrences, `1,446` sprite sources,
  `MapSources=268`, `FullRowsResolved=268`), and packaged launcher/GUI checks (actual
  launcher opened with default discovery and populated Textures; Textures 15,961; Sprites
  1,446 with ready preview; Maps 268 with real source preview; Models 8,806 contexts /
  100 visible after lazy indexing, first context loaded; Symbols explicit
  optional-unavailable). R2 remains historical partial/fail (Maps=0). See
  `docs/workbench/fresh-user-acceptance-2026-10-20.md`. This does not close private
  parity, map relocation, human review, manual UI, or clean-room gates.
- Map source slice: `Export-DqixMapSources.ps1` plus the `maps` preparation stage produce
  268 hash-bound OBG sources and copy `obg-sources.csv` into `TEXTURE_LIBRARY`.
  `Test-DqixMapSources.ps1` passes 13 checks; real `C01M0001.obg` preview verified with
  zero native-tile admissions. The R3 fresh preparation produced the 268-row index with
  `NativeTileTargets=0`. `OBG` source paths are absolute, so map relocation is unverified.
- Optional-symbol policy: the VBS passes the private package only when its folder
  exists; `Start-DqixTextureViewer.ps1` defaults to no package, and the fresh R3 Symbols
  tab reports `Symbols unavailable: No optional symbol evidence package is configured.`
  `Test-DqixSymbols.ps1` 206 checks, private candidate test 140 checks, real no-package
  probe passed. README marks Symbols optional.
- R3 package: `RELEASE_BUNDLE_CLEAN_20261020_R3` has 94 files on disk / 93 manifest
  entries, zip 1,282,951 bytes, all hashes matched, no game assets or symbol package.
  The final fresh R3 run used the default in-bundle workspace; packaged `-ValidateOnly`
  with default discovery exited 0 with `MapSources=268` and `FullRowsResolved=268`;
  packaged GUI checks show the populated Maps tab, Models lazy index, and optional-symbol
  unavailable state. Default discovery against external prepared data still correctly
  requires relocation.
- Navigation and dark mode are registered in the 31-suite gate: 42 and 33 assertions
  respectively. One full-gate run exposed a masked teardown error; the test now preserves
  the primary exception, writes `failure.json`, and avoids a redundant `Dispose` after
  `Close`. The original primary assertion was not captured, and there was no recurrence
  in 16 post-registration standalone runs plus two consecutive full gates; no functional
  navigation fix is claimed. The map-failure readiness check now also waits for the
  explicit `Preview unavailable:` status text instead of only the error flag; this is
  test-only. One 31-suite run hit a transient source-repair `File.Replace` lock with
  successful rollback; standalone and the next full run passed, with no fix claimed.
- Research/UI durable-session integration was assigned to subagent
  `ses_ead06d343ffeURQaI2CF9uOQsI`. The deliverable has since been integrated and
  reviewed at this checkpoint: `DqixResearchSession.cs` is wired into compile, startup
  fingerprint, launcher, and release lists; the main viewer now honors the research
  save/discard contract on close. See
  `docs/workbench/research-integration-2026-10-19.md` for commands/results. That work is
  still synthetic-only; it is not real-ROM or manual UI acceptance.
- Research schema v1->v2 migration safety fixed 2026-10-19: one plan/backup snapshot,
  refusal inside recognized projects except their `outputs\`, persistent sidecar gate,
  change detection before/after replace, and conditional rollback that never overwrites
  a concurrent writer. `Test-DqixSchemaMigration.ps1` **151 checks**; full workbench gate
  **31/31**. The replace passes the retained backup to `ReplaceFile` so the old target is
  renamed rather than deleted, avoiding intermittent `ERROR_UNABLE_TO_REMOVE_REPLACED`
  under file scanners. See `docs/workbench/schema-migration.md`.
- External project-source reconnect is now retained in memory for the open session,
  re-verified on every status read, shown as `connected (external, session-only)`, and
  cleared on close/reload/in-project persistence/clear. It is never persisted.
  `Test-DqixViewerResearchSelection.ps1` **53 checks**; project source reconnect **87**.
- About 40% implementation was an informal estimate, NOT release acceptance.

## Current worker ownership

Research worker files are integrated as of the research integration checkpoint. The
migration-safety worker (`ses_ea836660dffe5HTw00ulfOhiUt`) completed and its diff was
reviewed; it was followed by a second review round for snapshot coverage and diagnostics,
then a bounded `File.Replace` hardening. The session-reconnect worker
(`ses_ea8072235ffekw4P3bkAic6EzM`) completed and its diff was reviewed. There is no active
background worker; do not assume one is running. Any future change to
`DqixResearchStore.cs/.ps1`, `DqixResearchWorkflow.cs/.ps1`, `DqixResearchPanel.cs`,
`DqixResearchWindow.cs`, or `DqixResearchSession.cs` needs the same reviewed hand-off
discipline, and the integrator still owns main form/startup/release/compile-list wiring.

## Important references (read only when needed)

- Product plan: `DQIX-PORTABLE-RESEARCH-WORKBENCH-PLAN.md`.
- Execution boundaries: `docs/workbench/AGENT-HANDOFF.md`.
- Startup evidence: `docs/workbench/first-slice-2026-10-19.md`.
- Storage APIs/evidence: `docs/workbench/storage-slice-2026-10-19.md`.
- Prior defects: `docs/workbench/implementation-review-round-2.md`.
- `completion-status.md` and old release notes can be stale: verify claims in source.

## Hard prohibitions

1. Never start a ROM preparation or clean-room build without explicit approval.
2. Never kill user/preparation processes, delete run directories, use Force, reset
   Git, or discard untracked/modified work to make a test pass.
3. Never weaken tests, remove assertions, skip integrity validation, mark failures
   passed, or introduce fake provenance/verified flags to satisfy a demo.
4. Do not rewrite whole modules, add dependencies, change schemas, or change storage/
   locking/cryptographic evidence rules without a reviewed design and authorization.
5. Never label caller-supplied guesses as verified asset/code relationships.
6. Do not move files broadly or normalize unrelated whitespace. Existing
   `DqixAreaScenes.cs` changes are not yours to discard.
7. Synthetic tests are not real-ROM/external-drive/manual UI acceptance. A model
   class compiling is not an integrated feature. File enumeration is not startup.

## Test budget

Use the single task's targeted tests first, then affected integration tests. Do not
repeat every suite after every edit. Existing-data validation is available without
preparation. Full regression is a milestone gate, not a troubleshooting loop.

```powershell
# Fast actual packaged initializer + existing-data validation; no new preparation:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPortableStartup.ps1 -CheckpointPath ".\TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json"

# Integrated synthetic milestone gate:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixWorkbenchAcceptance.ps1
```

The GUI option opens/closes only owned test windows; do not close a user's viewer.
Real clean-room preparation has previously taken about 40 minutes and has many
partial retained runs. Never restart because a log is briefly quiet. PID observations
from chat are historical, not authority to stop a process or assume it is still alive.

## Assignment format for a lower-cost model

The integrator must fill every blank before dispatch; run one task at a time.

```text
Task ID / concrete outcome:
Owned files (exact paths):
Read-only files:
Existing behavior to preserve:
Exact change requested (no additional cleanup):
Tests to run / expected assertions:
Failure cases to add:
Forbidden actions / dependencies:
Stop conditions / questions requiring stronger review:
Return: changed files, actual commands and exit results, remaining failures,
  exact integration instructions. Do not claim full plan completion.
```

If blocked, collect one bounded diagnostic and report it. Do not retry the same
long operation, create another abstraction, or spawn another agent as a substitute
for diagnosing a failed assumption. Do not ask a second model to approve its own work.

## Next gates, in order

1. **Done at the 2026-10-19 research integration checkpoint.** Worker deliverable
   integrated; `DqixResearchSession.cs` wired into compile, startup fingerprint,
   standalone launcher, and release lists; viewer close honors the save/discard
   contract. Evidence: `docs/workbench/research-integration-2026-10-19.md`.
2. **Done synthetically at the same checkpoint.** `Test-DqixEndToEndWorkflow.ps1`
   exercises 45 checks through actual controls. Not a real-ROM investigation.
3. **Substantially advanced; not closed.** The reviewed index is regenerated at the
   reconciled pin `e40c44b` and resolves 12/12 symbols and 13/13 ranges exact-only;
   `DqixCitationCheck` and the metadata-only second-person packet are implemented. A
   real-ROM-backed monster pilot was demonstrated in the viewer, but no human
   second-person review exists. Fresh-user packaged acceptance now passes separately for
   the R3 public first-run scope. Repository identity is now checked before
   commit/revision. Next: human second-person review; no further automated identity work
   is pending here.
4. **Implemented synthetically; not closed.** Prepared-workspace relocation/reconnect
   (v2 relative pointer, hash binding, plan/apply, backups, rollback) and project
   `romSource` status/reconnect exist with targeted tests. A real fresh
   `prepared-workspace.json` now exists in the R3 test workspace, but no relocation has
   been applied; map source paths are absolute, so map relocation remains unverified.
   Persistent external reconnect remains open. Do not infer support from isolated JSON
   copies.
5. **Manual record captured 2026-10-19**, not passed. See
   `docs/workbench/manual-verification-checklist.md`. Scene/area viewer dark theme is now
   committed (`a4a4b51`); DPI nav sizing, Alt accelerators and accessibility names are in
   source. The preview/library render artifact has a recorded reproduction attempt
   (`a29a17d`) but was not reproduced; owner re-verify is still pending. Cold/warm
   application-cache startup and warm navigation are measured (2026-10-19 baseline);
   external-drive hardware remains unmeasured (no removable volume).
6. Consider a final clean-room run only after fast/integration gates pass and with
   explicit approval. Recover any usable existing run first; label recovery honestly.

## Tasks suitable for mechanical assistance

- Exact compile-list/allowlist/reference wiring supplied by a reviewed hand-off.
- Add a specific regression test with an independently defined expected result.
- Bounded test execution and reporting (no blind repeated retries).
- Documentation corrections tied to captured test output/source locations.
- Isolated UI labels/tab order/layout changes with fixed acceptance criteria.

Reserve stronger reasoning for schema/identity changes, save/recovery/locking,
evidence semantics, security review, and diagnosing unexplained test failures.
Model labels/pricing alone do not establish capability; audition the available model
on one small reversible task, and inspect its diff/tests before expanding its scope.
