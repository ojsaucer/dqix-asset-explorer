# Acceptance matrix (Wave 4 Q1)

Status: partially verified, updated 2026-10-20. G1 and the packaged-startup part of G0
are evidenced; G2–G4 remain open. The R3 public fresh-user package acceptance passes
separately and does not close those gates. This file records what passed, not a
whole-workbench acceptance claim.

## Gates

- **G0 — reviewed; partially verified.** Audit reports reviewed; scope/budget decisions
  recorded. Manual usability record now exists but has open defects
  (`docs/workbench/manual-verification-checklist.md`).
- **G1 — PASS.** Contracts + diagnostics tests pass inside the 31/31 workbench gate;
  controlled startup failure shows stage/cause/log path (23 startup checks).
- **G2 — PARTIAL (stronger).** P1/I1/A1 suites pass synthetically. A synthetic project
  root move preserves research/cache/diagnostics (`Test-DqixRelocationSimulation.ps1`,
  26 checks). Prepared-workspace relocation/reconnect is implemented and tested
  (`Test-DqixWorkspaceRelocation.ps1`, 87 checks; plan/apply, hash-bound relocation,
  under-scope reconnect, fail-closed ambiguity, rollback) and independently probed
  against the real prepared pointer/checkpoint/manifests with the actual startup
  validator. Project `romSource` identity/status/reconnect is implemented and tested
  (`Test-DqixProjectReconnect.ps1`, 87 checks) with full-hash identity and no rooted
  path persisted. Research v1->v2 migration is implemented conservatively and tested
  (`Test-DqixSchemaMigration.ps1`, 151 checks; one plan/backup snapshot, promotion only
  when the package already passes full writable v2 validation, backup + conditional
  rollback, persistent sidecar gate, and refusal of packages inside a recognized
  project except its `outputs\`). The minimal
  repair/reconnect UI is implemented: startup relocation prompt and dialog are plan-first
  and never auto-apply, and the Research tab panel connects/clears the project source
  through the held session lease (`Test-DqixSourceRepairUi.ps1`, 91 checks;
  `Test-DqixViewerResearchSelection.ps1`, 53 checks; an accepted external source is
  retained in memory for the open session and re-verified per status read). Still not
  demonstrated: project schema migration (no older project version exists), persistent
  external reconnect, first-source linking (lease-free tooling/CLI), second-instance/
  crash/disk-full, exFAT and real drive-letter changes. I1 now resolves all 12
  symbol-backed references and 13 source ranges from the reviewed pilot manifest at the
  reconciled pin `e40c44b` with exact-only matching (see `decomp-reference-index.md`);
  coverage is limited to that reviewed manifest. A read-only citation check now consumes
  that index (`DqixCitationCheck.cs`/`.ps1`, `Test-DqixCitationCheck.ps1`, 115 checks):
  stored proposal/claim/relationship pins are cross-checked exact-only against the
  reviewed 12 symbols / 13 source ranges, with explicit statuses and reasons, including
  repository identity before commit, wired into
  the viewer Research tab, the standalone research window and the CLI. It is a metadata
  cross-check only: not verification, not upstream acceptance, no binary equivalence, no
  resource identity and no writes to research.
- **G3 — PARTIAL.** One real-ROM resource/code chain (numeric monster ID 2 in the
  prepared USA/en workspace) is demonstrated in the actual viewer, cited to the pinned
  decomp revision, saved as a local hypothesis, reviewed, exported, and reopened
  (`Test-DqixMonsterNamingWorkflow.ps1`, 23 checks, two runs). The metadata-only
  second-person review packet is implemented with a tested reviewer round trip
  (`Test-DqixSecondPersonReviewPacket.ps1`, 71 checks; reviewer probe 28 checks):
  deterministic checksummed package, explicit redactions, refusals that write nothing.
  The packet's reviewer path can now add the read-only citation check against the
  packet's own `reference-index.json` and exported research (115-check suite; exact-only,
  coverage limited to the reviewed manifest).
  No human second-person review has been executed (the test is synthetic mechanics
  only), and no human manual-acceptance session yet. Fresh-user packaged acceptance for
  the R3 public first-run scope passes separately; see
  `docs/workbench/fresh-user-acceptance-2026-10-20.md`.
- **G4 — NOT MET.** Release acceptance is incomplete while gates 3–6 are open.

## Test cases (synthetic + clean-room)

- Portable root creation on NTFS: exercised. **exFAT: not tested.**
- Spaces/non-ASCII paths: exercised (`Test-DqixExternalPathBundle.ps1`).
- Drive letter change: not tested.
- Read-only folder, low disk, missing dependency, corrupt cache, cancellation, interrupted
  migration: missing-dependency is exercised, and a read-only migration target is
  exercised (fail-closed restore with retained backup); low disk, corrupt cache,
  cancellation and real power-loss interruption are not.
- Schema migration: research v1->v2 plan/apply is exercised synthetically
  (`Test-DqixSchemaMigration.ps1`, 151 checks) with Blocked inventory, byte-identical
  snapshot backup, byte-exact promotion, conditional rollback on a denied write,
  managed-project refusal, and detection of concurrent changes before and after
  replace. No real legacy package was migrated; project schemas have no older version.
- Second-person review packet: metadata-only build, redaction, byte determinism
  (including across processes), reviewer round trip with explicit conflict choices, and
  fail-closed refusals are exercised synthetically
  (`Test-DqixSecondPersonReviewPacket.ps1`, 71 checks; reviewer probe 28 checks). No
  human second-person review was executed and the packet contains no ROM/game bytes.
- Multiple ROMs: discovery ambiguity is rejected (`Test-DqixReleaseSafety.ps1`); a real
  multi-ROM switch is not exercised.
- Disconnected sources reconnect: prepared-workspace under-scope reconnection is
  implemented and hash-validated; project `romSource` status/reconnect is implemented
  with full-hash identity (external reconnect is retained in memory for the open
  session, re-verified per status read, and dropped on close/reload) and the repair/reconnect
  UI presents both (startup prompt, dialog, in-process panel controls). Reconnecting an
  arbitrary external location persistently and linking a first source from the UI are
  still deferred.
- Startup failure Code 1 shows stage/cause/log path: PASS (synthetic packaged failure).
- Theme/high-DPI/keyboard: manual record captured. Nav text clipping at 150%/200% and the
  missing Alt accelerators were fixed in source on 2026-10-19 and await owner re-verify.
  The scene/area viewer dark theme was fixed in source on 2026-10-19 and also awaits
  owner re-verify; the preview/library render artifact remains open (a read-only
  real-data attempt did not reproduce it; see
  `docs/workbench/render-artifact-investigation.md`).
- Numeric performance budgets: warm/cold full-cohort baseline captured 2026-10-19; external-drive hardware unavailable; no agreed budgets.
- Release bundle contains no game data/private receipts/test outputs: source-only bundle
  verified; full binary bundle not audited.

## Automated workbench tests

`Test-DqixWorkbenchAcceptance.ps1` → **31/31 PASS** (includes contract tests, navigation
and dark mode, the public map source test, and all
`Test-Dqix*.ps1`; the opt-in `Test-DqixMonsterNamingWorkflow.ps1` requires
`-CheckpointPath` and is not part of the runner). Supporting evidence verified
2026-10-19: `Test-DqixCitationCheck.ps1` 115 checks (reviewer probe 23);
`Test-DqixPortableStartup.ps1` 25 checks with `PreparationStarted=False`
(24 in the latest no-checkpoint run; added the packaged missing-runtime-evidence boundary);
`Test-DqixNavigation.ps1` 42 assertions; `Test-DqixDarkMode.ps1` 33 assertions;
`Test-DqixWorkspaceRelocation.ps1` 87 checks;
`Test-DqixProjectReconnect.ps1` 87 checks;
`Test-DqixSchemaMigration.ps1` 151 checks; `Test-DqixSourceRepairUi.ps1` 91 checks;
`Test-DqixViewerShellBinding.ps1` 65 checks;
`Test-DqixSecondPersonReviewPacket.ps1` 71 checks (reviewer probe 28);
`Test-DqixDecompReference.ps1` 135 checks (30 legacy + 105 reviewed generator);
`Test-DqixDecompUpstreamFormats.ps1` 8 checks;
`Test-DqixMapSources.ps1` 13 checks;
`Test-DqixResearchStore.ps1` 136 checks;
`Test-DqixResearchWorkflow.ps1` 18 checks; `Test-DqixViewerResearchSelection.ps1`
53 checks; opt-in real-data `Test-DqixMonsterNamingWorkflow.ps1` 23 checks passed twice
on the prepared workspace; `Test-DqixReleaseSafety.ps1` 108 checks;
`Verify-DqixDependencies.ps1 -SourceOnly` 92 files. Previously recorded and not re-run:
`CompileAll2.ps1` compile ok.
`Test-DqixPackagedStartup.ps1` closure verified after the flat-manifest fix.

Fresh-user packaged acceptance (2026-10-20): **PASS for the R3 public first-run
scope.** Clean R3 extraction, fresh default-`DQIX_DATA` preparation (EXIT=0, 34.1 min),
default checkpoint discovery (`-ValidateOnly` with no explicit checkpoint: 15,961 assets,
20,954 occurrences, 1,446 sprite sources, MapSources=268, FullRowsResolved=268), and
actual packaged launcher plus GUI checks passed: Textures 15,961 visible rows; Sprites 1,446 sources with a
ready preview page; Maps 268 sources with a real source preview; Models 8,806 matching
contexts / 100 visible, first context loaded; Symbols reports the explicit optional-
unavailable state. R2 remains the historical **PARTIAL / FAIL** run (Maps=0). Map
relocation, human second-person review, manual gate 5, and clean-room gate 6 remain open.
See `docs/workbench/fresh-user-acceptance-2026-10-20.md`.

Map source slice (post-R2): `Export-DqixMapSources.ps1` generates all 268 OBG sources
with source-byte hashes and copies `obg-sources.csv` into `TEXTURE_LIBRARY`; the new
`Test-DqixMapSources.ps1` passes 13 checks, and real `C01M0001.obg` previewed with zero
native-tile admissions. The full gate is 31/31. The R3 fresh preparation above produced
the 268-row index with `NativeTileTargets=0`; map relocation remains unverified because
source paths are absolute.

Optional-symbol policy (post-R2): the launcher passes the private package only if its
folder exists; the viewer defaults to no package and shows an explicit configured-
unavailable status. `Test-DqixSymbols.ps1` 206 checks; private candidate test 140 checks;
real no-package probe passed. The R3 fresh GUI reports
`Symbols unavailable: No optional symbol evidence package is configured.`

R3 package (post-slices): `RELEASE_BUNDLE_CLEAN_20261020_R3` contains 94 files on disk /
93 manifest entries, zip 1,282,951 bytes, all hashes matched, no game assets or symbol
package. Packaged `-ValidateOnly` against the real fresh map checkpoint exited 0 with
`MapSources=268` and `FullRowsResolved=268`; the final fresh R3 run above supersedes the
earlier existing-workspace check. R3 default discovery with external prepared data still
correctly requires relocation.

Release flatness: the bundle is intentionally directory-free. The reviewed monster-pilot
manifest ships as top-level `dqix-monster-naming-pilot-sources.json`; the release verifier
and `Test-DqixExternalPathBundle.ps1` reject nested paths and extra directories.

## Sprite sources: three counted figures, each with its rule

The same word "sprite source" has been counted three ways. Each figure is true of its own rule, and
none should replace another.

| figure | rule that produced it | workspace |
|---|---|---|
| **1,381 sources; 264 with more than one frame** | every `*.spr`/`*.swar`-bound source read through `DqixSpritePreview.Load`, frames counted one by one; 1,381 of 1,381 scanned | prepared build `b-7cba6c682658` (`dqix-ws-nops2/a5bbe96f69256d97`) |
| **1,526 sprites, 1,448 decode** | earlier census of the sprite catalogue, before the page was rebuilt | a different, earlier prepared workspace |
| **1,446 sprite sources** | occurrence census recorded in the gate entry above (line 130) | earlier gate workspace |

The three cannot be reconciled from the records I hold: two of them come from workspaces that are no
longer on disk, and the census rule for 1,446 is not written down next to its number. One line says
why: **different workspaces and different rules, and the older rules are not recorded.**

A user quoting a sprite count should quote **1,381** for the current build, with the multi-frame count
**264** beside it.
