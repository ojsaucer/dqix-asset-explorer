# Workbench completion status

> Archived historical snapshot, dated 2026-10-20. This is not current release status. Read `docs/release/STATUS.md` and `docs/release/BUILD-RECEIPT.md` for the canonical head; this file is kept for its old workbench counts only and conflicts with the current C# app and ROM-free gate.

Date: 2026-10-20. Maintained per AGENT-HANDOFF.md. Replaces the 2026-10-18 snapshot,
whose test counts (17/17, 41 store checks, 23 workflow checks) were stale.

Verification for this update (2026-10-19 citation check slice):
`Test-DqixWorkbenchAcceptance.ps1` → **31/31 PASS** (now includes the navigation and
dark-mode suites); `Test-DqixCitationCheck.ps1`
→ **115 checks** (reviewed-index load and fail-closed refusals, all eleven statuses with
exact-only rules incl. repository identity before commit and `overlay_25` != `ov025`, deterministic CheckStore ordering and
summary wording, byte-unchanged research/index files, CLI human + `-Json` output with
failure exit codes, and the actual panel controls including the missing-index and
no-session cases); reviewer's independent probe → **23 checks** (all 12 reviewed symbols
match from their own identity with commit-bound URLs, module identity/spelling, the
negative statuses, cross-process CLI JSON byte determinism, and refusals that write
nothing). `Test-DqixReleaseSafety.ps1` → **108 checks**;
`Verify-DqixDependencies.ps1 -SourceOnly` → **92 files**; `Test-DqixPortableStartup.ps1`
→ **24 checks without a checkpoint**; `CompileAll2.ps1` compile ok.
2026-10-20 packaging check: fresh binary bundle `RELEASE_BUNDLE_CLEAN_20261020_R2`
(92 files, no game assets) built; all 92 manifest hashes matched; dependency verification
91 files; synthetic packaged startup and the missing-runtime-evidence failure boundary
passed. The repo-bound private checkpoint cannot be used directly inside the public
bundle because its evidence references repo-root `UNPACKED\arm9.bin`; that path is
intentionally absent from the bundle, and the packaged failure now names the missing
resource instead of a generic property error. Fresh-user packaged acceptance now
**passes for the R3 public first-run scope**: clean extraction, fresh default-`DQIX_DATA`
preparation (EXIT=0, 34.1 min), default discovery (15,961 assets, 20,954 occurrences,
1,446 sprite sources, `MapSources=268`, `FullRowsResolved=268`), and packaged
launcher/GUI checks (actual launcher opened with default discovery and populated
Textures; Textures 15,961 visible; Sprites 1,446 sources with ready preview; Maps 268 with
a real source preview; Models 8,806 contexts / 100 visible after lazy indexing, first
context loaded; Symbols explicit optional-unavailable). R2 remains historical partial/fail
(Maps=0). See `docs/workbench/fresh-user-acceptance-2026-10-20.md`.

Map source slice (post-R2): `Export-DqixMapSources.ps1` and the `maps` preparation stage
now produce a 268-row `obg-sources.csv` from the existing OBG inventory and copy it into
`TEXTURE_LIBRARY`; `Test-DqixMapSources.ps1` passes **13 checks** and the full gate is
**31/31**. Real-data verification produced 268 sources and previewed `C01M0001.obg`
without native tile admission. The R3 fresh preparation above produced the 268-row index
with `NativeTileTargets=0`; map relocation remains unverified because source paths are
absolute. `Test-DqixNavigation.ps1` now waits for the explicit map error text, not merely
the error flag; this is a test-only readiness hardening. One 31-suite run hit a transient source-repair `File.Replace` lock
with successful rollback; standalone and the next full run passed, and no fix is claimed.

Optional-symbol policy (post-R2): the launcher passes the private package only when its
folder exists; the viewer defaults to no package and reports
`Symbols unavailable: No optional symbol evidence package is configured.` The public
README now marks Symbols optional. `Test-DqixSymbols.ps1` passes 206 checks and the
private candidate test 140 checks; a real no-package viewer probe passed. This policy is
in R3; the fresh packaged GUI reports
`Symbols unavailable: No optional symbol evidence package is configured.`

R3 package (post-slices): `RELEASE_BUNDLE_CLEAN_20261020_R3` has **94 files on disk / 93
manifest entries** (92 source files + the pinned tool), zip **1,282,951 bytes**, all
manifest hashes matched, no game assets/symbol package. The final fresh R3 run above
(preparation EXIT=0, 34.1 min) supersedes the earlier existing-workspace check. Packaged
`-ValidateOnly` with default discovery and no explicit checkpoint exited 0 with
**MapSources=268** and **FullRowsResolved=268**; packaged GUI checks show the populated
Maps tab, Models lazy index, and optional-symbol unavailable state. R3 default discovery
with external prepared data still correctly requires relocation.
Navigation/dark mode are registered in the gate: `Test-DqixNavigation.ps1` → **42
assertions** and `Test-DqixDarkMode.ps1` → **33 assertions**. One full-gate run exposed a
masked teardown error; the test now preserves the primary exception, writes
`failure.json`, and avoids a redundant `Dispose` after `Close`. The original primary
assertion was not captured, and there was no recurrence in 16 post-registration
standalone runs plus two consecutive full gates; no functional navigation fix is claimed.
Same-day scene/area dark-theme slice: `Test-DqixDarkMode.ps1` → **33 assertions**
(fresh area browser/associations form default light; dark window/field/text/button/
combo/list/gallery field colors; clean light revert on both forms; fixed 3D canvas;
the model browser forwards dark mode into a new area window; area window/field
colors match the main viewer; empty temp workspace so construction/theming needs
no prepared workspace and writes no files; native PNG bytes unchanged);
`Test-DqixWorkbenchAcceptance.ps1` → **31/31 PASS**; `CompileAll2.ps1`
compile ok; `Test-DqixPortableStartup.ps1` → **24 checks without a checkpoint**;
`Test-DqixReleaseSafety.ps1` → **108 checks**; `Verify-DqixDependencies.ps1
-SourceOnly` → **91 files**. Details: `docs/workbench/area-viewer-dark-theme.md`.
2026-10-19 performance baseline (measurement only, full cohort): warm startup
23.6-24.1 s wall (initialization ~20 s; show-to-first-results 1.6-1.9 s); cold
application-cache startup 51.35 s (cache rebuild included); warm `field_satori`
search 272.7 ms; map preview 59.4-69.6 ms; peak ~746-780 MiB. External-drive
hardware unavailable. See `docs/workbench/performance-baseline-2026-10-19.md`;
budgets remain unagreed.
Previously recorded in this pass (second-person review packet slice):
`Test-DqixWorkbenchAcceptance.ps1` → **27/27 PASS**; `Test-DqixSecondPersonReviewPacket.ps1`
→ **71 checks** (metadata-only build, redaction, two-build determinism, reviewer round
trip with explicit conflict choices, refusals that write nothing); reviewer's independent
probe → **28 checks** (cross-process byte determinism for all six packet files,
byte-identical copies of the pilot manifest/reference index/guide, allowed in-project
output, redaction scan, refusals, fresh-project import). Previously recorded in this pass:
decomp reference index 135 (30 legacy + 105 reviewed) + upstream formats 8 (12/12 symbols
and 13/13 source ranges at `e40c44b`, byte-identical regeneration, 23,949 bytes, SHA256
`63f625fbc167e845dabb3218535d070ba12d02252b90ab02609c78191de54c40`; probe 19); viewer
shell binding 65 (probe 9); source
repair/reconnect UI (91 + 53, probe 19); schema migration 151; research store 136;
research workflow 18; relocation 87; project source reconnect 87;
`Test-DqixReleaseSafety.ps1` **105 checks**;
`Verify-DqixDependencies.ps1 -SourceOnly` **89 files**;
`Test-DqixPortableStartup.ps1` **22 checks without a checkpoint** (23 with the existing
real checkpoint earlier); independent real-shaped relocation probe (15,961 canonical
assets, exit 0); `Test-DqixMonsterNamingWorkflow.ps1` (opt-in, no preparation) **23
checks twice**; `CompileAll2.ps1` compile ok. Details:
`docs/workbench/second-person-review-packet.md`,
`docs/workbench/citation-check.md`,
`docs/workbench/decomp-reference-index.md`,
`docs/workbench/viewer-shell-binding.md`,
`docs/workbench/source-repair-ui.md`,
`docs/workbench/schema-migration.md`,
`docs/workbench/relocation-reconnect-migration.md`,
`docs/workbench/external-source-reconnect.md`,
`docs/workbench/viewer-selection-and-monster-pilot-2026-10-19.md`,
`docs/workbench/research-integration-2026-10-19.md`.

| Task | Status | Evidence / Location | Open blockers / Next owner |
| --- | --- | --- | --- |
| D1 startup/portability audit | Implemented | `docs/workbench/startup-portability-audit.md` | None |
| D2 research/decomp audit | Implemented | `docs/workbench/research-pilot-audit.md`; `docs/workbench/decomp-reference-index.md` | Pin reconciled: the stale plan pin `0b92999` is retired; manifest, checkout, and regenerated index all carry `e40c44b` |
| D3 UX/perf audit | Partial | `docs/workbench/ux-performance-baseline.md`; `docs/workbench/performance-baseline-2026-10-19.md`; `docs/workbench/manual-verification-checklist.md` (2026-10-19) | Full-cohort warm/cold baseline captured 2026-10-19 (warm startup 23.6-24.1 s, cold app-cache 51.35 s, warm search 272.7 ms, preview 59-70 ms, peak ~780 MiB); external-drive hardware unavailable; budgets unagreed; manual gate 5 recorded with 4 defects |
| D3b second-person review packet | Implemented (mechanics only, synthetic) | `New-DqixSecondPersonReviewPacket.ps1`; `Test-DqixSecondPersonReviewPacket.ps1` (71); `docs/workbench/second-person-review-packet.md`; reviewer probe (28) | Metadata-only packet (research export + reviewed manifest/index/guide + deterministic checksummed `packet-manifest.json`, explicit redactions, no wall-clock, refusals write nothing, byte-deterministic including across processes). **Open:** no human second-person review executed (the test is synthetic mechanics, never a review), CLI-only readiness (no UI wiring); gate 3/D |
| C1 contracts | Implemented | `docs/workbench/contracts/*`; `tests/workbench/contracts/*` | Passing in the 19-test gate |
| R1 diagnostics | Partial | `DqixDiagnostics.cs/.ps1`; `Test-DqixDiagnostics.ps1` | Hidden-launcher UX still limited; R09 |
| P1 portable projects | Partial | `DqixPortableProject.cs/.ps1` (storage-3), `DqixWorkspace.ps1`, `Repair-DqixPreparedWorkspace.ps1`, `DqixResearchStore.cs/.ps1`, `Open-DqixSourceRepair.ps1`, `DqixResearchSession.cs`, `DqixResearchPanel.cs`; `Test-DqixPortableProject.ps1`, `Test-DqixRelocationSimulation.ps1`, `Test-DqixWorkspaceRelocation.ps1` (87), `Test-DqixProjectReconnect.ps1` (87), `Test-DqixSchemaMigration.ps1` (151), `Test-DqixSourceRepairUi.ps1` (91), `Test-DqixViewerResearchSelection.ps1` (53) | Lock/storage defects fixed; prepared-workspace relocation/reconnect implemented (v2 relative pointer, plan/apply, backups, fail-closed hash binding, rollback) and independently probed against the real prepared metadata; project `romSource` identity/status/reconnect implemented with full-hash identity, session-retained external reconnect (memory only, re-verified per status read) and strict `relativePath` rules; research schema v1->v2 migration implemented conservatively (promote only when the package already passes full writable v2 validation; otherwise Blocked with inventory, no invented fields, backup + rollback; the retained backup is passed to `ReplaceFile` so the old target is renamed rather than deleted); minimal repair/reconnect UI implemented (startup relocation prompt, sources dialog, in-process panel connect/clear through the held session lease; no auto-apply). **Still open:** project schemas have no older version to migrate, persistent external reconnect, first-source linking (CLI), future preparation writer v2, exFAT/power-loss; R02/R03 partially closed |
| I1 decomp importer | Implemented (reviewed, exact-only) | `DqixDecompReference.cs/.ps1`; `data/reference-index/reference-index.json` (format 2); `Test-DqixDecompReference.ps1` (135), `Test-DqixDecompUpstreamFormats.ps1` (8) | Reviewed generator consumes the pilot manifest plus the pinned checkout (`e40c44b`): 12/12 symbol-backed references and 13/13 source ranges resolved (0 unresolved, 0 ambiguous) with deterministic format-2 output, distinct binary vs source-line fields, commit-bound URLs, and exact failure reasons. Exact-only matching (no fuzzy/demangle); commit mismatch fails closed without writing. The wrong/truncated scaffold config is deleted. A read-only citation check now consumes the reviewed index (`DqixCitationCheck.cs`/`.ps1`, `docs/workbench/citation-check.md`): stored proposal/claim/relationship pins are cross-checked with explicit statuses and reasons, wired into the viewer Research tab, the standalone research window and the CLI, and tested by `Test-DqixCitationCheck.ps1` (115 checks; metadata cross-check, never verification). **Open:** coverage is driven by the reviewed manifest only (not the full symbol table/overlays), no index updater, no upstream submission; R06 addressed for this slice |
| A1 research persistence | Implemented (synthetic) | `DqixResearchStore.cs/.ps1`, `DqixResearchSession.cs`; `Test-DqixResearchStore.ps1` (136 checks), `Test-DqixEndToEndWorkflow.ps1` (45 actual-control checks) | Durable journaled writes, lease-bound save/reopen, all collections, reviews, conflicts, recovery, read-only states verified synthetically; physical power-loss/exFAT uncertified; R07 |
| L1 monster provider | Partial | `DqixMonsterRelationshipProvider.cs/.ps1`; `Test-DqixMonsterRelationshipProvider.ps1` | Synthetic only; no ROM proof; R05 |
| L1b monster naming pilot | Real-data demonstrated (not manually accepted) | `DqixMonsterNamingPilot.cs/.ps1`, `dqix-monster-naming-pilot-sources.json`; `Test-DqixMonsterNamingPilot.ps1`, `Test-DqixMonsterNamingWorkflow.ps1` | 39 synthetic + 17 optional private adapter checks (56 total; prepared-only rerun 47); opt-in real-data viewer workflow **23 checks, two consecutive passes** on the prepared workspace (ID 2 resources, exact `z000b_00`/`z000b_01` browser matches, pinned citation, saved hypothesis, local review, export, reopen). Wired into viewer, startup fingerprint, compile lists, and release allowlist. No bestiary/animation/binary-equivalence/upstream claim; no second-person human review |
| U1 browsing shell | Implemented (synthetic) | `DqixBrowserShellModel.cs/.ps1`, `DqixTextureViewer.cs` (`ShellMode`); `Test-DqixBrowserShellModel.ps1`, `Test-DqixViewerShellBinding.ps1` (65) | Explore/Research mode control and the single shared model instance are bound to the real viewer: query/filter/layout state, selection/preview context with the accepted-load stale guard, page-bounded left/center/right pane state (no invented capabilities/queues/relationships), refresh/error/empty status, preview pause. **Still open:** R08 navigator/inspector redesign, sub-browser (Maps/Models/Fonts/Symbols) panes not mirrored, no sort/queue surface, no manual/accessibility acceptance |
| U2 research workflow | Implemented (synthetic) | `DqixResearchWorkflow.cs/.ps1`, `DqixResearchPanel.cs`, `DqixResearchWindow.cs`, `DqixResearchSession.cs`; `Test-DqixResearchWindow.ps1`, `Test-DqixEndToEndWorkflow.ps1` | Research tab in viewer + standalone launcher + compile/startup/release wiring verified; viewer opens a borrowed store until the user creates/opens a project; no project auto-load on startup; R08 |
| F1 preparation cache | Partial | `DqixPreparationCache.cs/.ps1`; `Test-DqixPreparationCache.ps1` | Key self-compare fixed; byte bounds + safe stage names added; scheduling incomplete; R04 |
| O1 organization | Plan only | `docs/workbench/organization-plan.md` | No moves performed |
| Q1 verification | Partial | `Test-DqixWorkbenchAcceptance.ps1` (31/31, including navigation and dark mode); citation check (115) + second-person review packet (71 + probe 28) + decomp reference (135) + performance baseline 2026-10-19 + viewer shell binding (65) + source repair/reconnect UI (91) + main-viewer selection/lease sharing (53) + prepared-workspace relocation (87) + project source reconnect (87) + schema migration (151) + relocation simulation (26) + workbench integration (10) + external-path + external-drive + packaged-startup + concurrency tests; `manual-verification-checklist.md` | Clean-room binary gate still not run (historical child-preparation stall unexplained); gate 3 chain demonstrated for one prepared workspace and the packet mechanics verified synthetically, but no human second-person review has been performed (the packet is metadata-only and its test is not a review); gate 5 still has the render-artifact defect open (scene/area dark theme fixed in source 2026-10-19, pending owner re-verify); R10 |

## Manual gate 5 record (2026-10-19)

Recorded in `docs/workbench/manual-verification-checklist.md`. Pass rows are owner-reported.
Status of the four recorded defects:

1. **Dark theme not applied to the scene/area viewer UI** — **fixed in source
   2026-10-19; pending owner re-verify.** A local palette now themes
   `DqixAreaBrowser`/`DqixAreaAssociationsForm`; the viewer sets `DarkMode` on
   both the map and Models area launch paths (the model browser forwards it when
   it creates the area window); the 3D viewport keeps its inspection canvas.
2. **Left category-tab text clipping at 150%/200%** — **fixed in source 2026-10-19**;
   nav column and buttons now size from measured font metrics instead of fixed 132×56 px.
   Pending owner re-verify at 150%/200%.
3. **No Alt/underlined accelerators** — **fixed in source 2026-10-19**; mnemonics added to
   sections, paging, search, theme/grid toggles, selection and export controls. Pending
   owner re-verify.
4. **Render artifact** between preview and library — **still open.** A read-only
   real-data reproduction attempt on 2026-10-19 did not reproduce it in the tested
   states; see `docs/workbench/render-artifact-investigation.md`. The defect stays
   open pending owner specifics.

Accessibility: every user-facing interactive control now has an `AccessibleName`
(automated probe: 0 missing; only internal `NumericUpDown` children remain unnamed). This
is source evidence, not a screen-reader session.

## Closeout fixes (2026-10-19)

- **Nav text clipping (gate 5).** The left category column and its buttons now size from
  `TextRenderer.MeasureText` at the runtime font instead of fixed `132×56` px. At 100% the
  measured layout is unchanged (button 132×56, nav 150); at a 1.5× font it computes
  166 px buttons and a 184 px nav column.
- **Alt accelerators (gate 5).** Mnemonics added to sections (Alt+T/S/A/O/F/B), paging,
  search, dark/grid toggles, clear, save/load selection, and cancel export.
- **Scene/area dark theme (gate 5).** `DqixAreaBrowser` and
  `DqixAreaAssociationsForm` now take a local dependency-free dark palette
  (`DqixAreaTheme` in `DqixAreaScenes.cs`, same values as `DqixViewerTheme`) and the
  viewer sets `DarkMode` on both before they open; the Models path forwards it via
  `DqixModelBrowser.CreateAreaBrowser()`. Owner-drawn gallery selection and text are
  themed; the 3D canvas stays intentionally dark; light mode is unchanged. Native
  ListView headers/scrollbars, ComboBox dropdowns and scrollbars keep system colors.
  `Test-DqixDarkMode.ps1` 33 assertions.
- **Accessibility names.** `AccessibleName` added to every user-facing interactive control.
  Automated probe: 87 interactive controls, 0 missing (only internal `NumericUpDown`
  children remain unnamed and are not separately focusable).
- **Test compile wiring.** `Initialize-DqixSymbolsHelpers.ps1` and the older viewer tests /
  model invokers now compile the research helpers (`DqixDurableJson`, `DqixPortableProject`,
  `DqixResearchStore`, `DqixResearchWorkflow`, `DqixResearchSession`,
  `DqixBrowserShellModel`, `DqixResearchPanel`) with `System.Runtime.Serialization`.
- **Verification:** `CompileAll2.ps1` compile ok; acceptance 19/19 at that checkpoint
  (21/21 after the monster-pilot and flat-manifest fixes; 22/22 after the relocation
  slice); `Test-DqixDarkMode.ps1`
  17 assertions; `Test-DqixSavedSelections.ps1` 115 checks; `Test-DqixSymbols.ps1` 205 checks;
  accessibility/DPI probe passed.

- **Release bundle flatness (2026-10-19).** The monster-pilot source manifest moved to
  top-level `dqix-monster-naming-pilot-sources.json`. The release verifier and
  `Test-DqixExternalPathBundle.ps1` require a directory-free, allowlisted bundle, so the
  nested `data/reference-index/` entry was invalid. Viewer, startup fingerprint, and CLI
  default were updated together. `Test-DqixWorkbenchAcceptance.ps1` → **21/21 PASS at that
  checkpoint** (22/22 after the relocation slice).

One gate-5 defect remains **open**: the preview/library render artifact. The
scene/area dark theme is fixed in source (2026-10-19) and awaits owner re-verify.

## Gates

- **A (packaged startup)** — validated: 23 startup checks with the real checkpoint (22 in
  the latest no-checkpoint run) + 105 release-safety checks, the staged bundle closure
  test passes, and the R3 fresh default-discovery/GUI acceptance above passes.
- **B (durable project safety)** — partial: synthetic journaled save/recovery/locking pass;
  prepared-workspace relocation/reconnect is implemented and synthetic-tested (87 checks)
  plus real-shaped independent probe; project `romSource` status/reconnect is
  implemented and full-hash tested (87 checks, external reconnect retained in memory for
  the open session and re-verified per status read);
  research schema v1->v2 migration is implemented conservatively (151 checks; promotes
  only packages that already pass full writable v2 validation, otherwise Blocked with an
  inventory and no writes; apply uses one plan/backup snapshot, refuses packages inside
  recognized projects except their `outputs\`, holds a persistent sidecar gate, and
  conditionally rolls back without overwriting a concurrent writer); the minimal repair/reconnect UI is implemented (91 + 53
  checks: startup relocation prompt, status-only dialog, in-process panel connect/clear
  through the held session lease, no auto-apply). Project schemas have no older version to
  migrate, first-source linking still needs lease-free tooling/CLI, and persistent
  external reconnect, real drive-letter/exFAT moves and power-loss are not certified.
- **C (trustworthy data)** — **partial**: one real USA/en combat chain (numeric monster
  ID 2: definition table -> `.mon` -> `.cchr` -> BMD0 -> two exact browser textures)
  is demonstrated and source-cited. Whole-ROM identity and ARM binary equivalence are
  still not certified.
- **D (research correctness)** — partial: schema/import/review semantics verified
  synthetically; the ID 2 citation/review/export path is real for one prepared
  workspace; the metadata-only second-person review packet and its reviewer round trip
  are implemented and synthetically verified (71 + 28 checks). No human second-person
  review has been executed and no bestiary/animation semantics.
- **E (UI workflow)** — real-data automated: opt-in viewer workflow 23 checks (twice);
  the synthetic 45-check suite still applies; the repair/reconnect UI (startup prompt,
  dialog, panel source controls) is covered by 91 + 53 synthetic checks, and the shared
  Explore/Research shell mode, state retention and pane binding by 65 synthetic checks.
  Not yet a manual end-user session.
- **F (release evidence)** — incomplete: gates 4 and 6 remain open and gate 5 still has
  the render-artifact defect (scene/area dark theme fixed in source 2026-10-19, pending
  owner re-verify); gate 3 is now partially evidenced. The R3 public fresh-user package
  acceptance passes, but it is not a whole-workbench release acceptance.

## Recommendation

**Not release-ready.** Ready for targeted, reviewed work on gates 3–6 in the handoff's
order. Prepared-workspace relocation/reconnect is synthetic plus one real-shaped probe,
not a real drive-letter/exFAT run or a manual session. Do not describe the synthetic
test pass as real-ROM, external-drive relocation, or manual UI acceptance.

## 2026-12-09 release bundle and checklist

`Build-DqixRelease.ps1` staged a fresh public bundle (source-only=False) to a temp folder: **125
files, 4,811,216 bytes (4.8 MB)**, `release-manifest.json` SHA-256
`47c581f9c9be1240f104bd4949a09922a10aadb0ba31d53714707db701c0463f` with 124 entries, and
`GameAssetsIncluded: False`. The staged list matches `dqix-release-files.json` (123 files plus the
`Tool` entry for `apicula.exe`); no `*.nds`, no `DQIX_DATA` path, no `ffmpeg*`, no `INCOMPLETE.txt`.

Checklist results:

| Step | Result |
| --- | --- |
| 1. `CompileAll2.ps1` compile ok | pass |
| 2. `Test-DqixPublicReadiness.ps1` | pass, all 118 ROM-free suites |
| 3. `Test-DqixTestRegistry.ps1` | pass, 2,263 checks (189 scripts, 118 gate suites) |
| 4. `Test-DqixExportSafety.ps1` | pass, 49 assertions |
| 5. Bundle built and diffed against the allowlist | pass, see the numbers above |
| 6. `ConverterSHA256` and the FFmpeg notice | pass, `apicula.exe` `b546d359...98597d8`, notices say FFmpeg is not included and name 4.4 |
| 7. Viewer from the bundle with no workspace | pass, it says `No prepared checkpoint. Run Prepare-DqixWorkspace.ps1 first or pass -CheckpointPath.` |
| 8. Fresh preparation from a clean ROM, every section opened, map view and export | **not run**: needs a clean ROM, 20-40 minutes and a person at the screen |
| 9. Record the results | this section |

Before this run the gate stopped twice on suites that compiled `DqixAllFilesBrowser.cs` without
`DqixMovieTools.cs` and `DqixMobiclip.cs`. Those helper lists and
`Initialize-DqixSymbolsHelpers.ps1` now include them; no assertion changed and the gate file was not
edited. `Test-DqixAssetContainers.ps1` now finds its `b003a.cchr` fixture by name under either
`TEXTURE_EXPORT` or a prepared `DQIX_DATA` build (the asset folder id differs per build) and skips
loudly with the paths it tried if no tree has it.

## Skipped-test accounting (2026-12-09)

`tests/registry.json` lists 189 scripts: 132 `rom-free` (118 of them in `Test-DqixPublicReadiness.ps1`),
44 `real-checkpoint`, 7 `dependency-blocked`, 3 `unverified`, 2 `fresh-rom` and 1 `retired`. A suite
exits 0 when it prints `SKIPPED:`, so a gate pass alone did not say every case ran.

Six suites print a skip, and the gate skips two more with its own flags.

| Suite | In gate | What the skip covers | On this machine |
| --- | --- | --- | --- |
| `Test-DqixTextureCoverage.ps1` | yes | shared-leaf case over a real effect model named by a build-specific export folder id (`a000005`) | **now runs**: the file is resolved by name under `TEXTURE_EFFECTS`, `TEXTURE_EXPORT` or `DQIX_DATA`; PASS 254 checks |
| `Test-DqixOptionalFonts.ps1` | yes | the private `FONT_MASK_LIBRARY` cases (sealed manifest, verified browsing and export) | **now runs**: the manifest is resolved from a prepared build; 29 assertions, 0 skipped |
| `Test-DqixAssetContainers.ps1` | no | whole suite until a `b003a.cchr` fixture is found | **now runs**: 28 assertions pass |
| `Test-DqixObg.ps1` | yes | corpus census against the research source-layout proof CSV | **cannot run**: that CSV is not in the repo or in any build; it is a research artifact and is not regenerated here |
| `Test-DqixObgIntegration.ps1` | no | same census, plus the prepared checkpoint | **cannot run**: same missing CSV |
| `Test-DqixAreaModelManifest.ps1` | no | coverage-gap reconciliation when `files.csv` differs from the pinned inventory | not run this session (about 62 s); the skip depends on where `files.csv` comes from |

The gate's own flags skip work too: `Test-DqixAreaScenes.ps1` runs with `-SkipRealAreas -SkipUI`, and
`Test-DqixTextureRoundTrip.ps1` runs with `-SyntheticOnly`. Run without the flags on the prepared data
this session:

- `Test-DqixAreaScenes.ps1`: **FAIL** at `S03 combined native material and UV tracks are attached`
  (`$scene.ColorTracks` and `$scene.UVTracks` are zero). Its real-area part reads a repo `UNPACKED`
  tree, which this machine does not have; the failure was not investigated further.
- `Test-DqixTextureRoundTrip.ps1 -LibraryRoot <prepared build>\TEXTURE_LIBRARY`: **FAIL** at
  `Current library has original tiles and palette`, because the prepared library's asset rows do not
  carry the `Kind` and `Palette` fields that suite expects. Its real-library path needs a library
  rebuilt by its own script, which is prepared data and is not regenerated here.

No assertion was weakened and no prepared data was regenerated. `Test-DqixPublicReadiness.ps1` now
collects every skip line a suite prints and reports the count with the pass, so `PASS: all 118 ROM-free
readiness suites with N skip report(s)` cannot hide a skip again.

The full gate was rerun after these changes: `PASS: all 118 ROM-free readiness suites with 1 skip
report(s)`, exit 0, and the single report is the Obg corpus census. Inside that run
`Test-DqixOptionalFonts.ps1` reported 29 assertions and 0 skipped, and `Test-DqixTextureCoverage.ps1`
reported `PASS: 254 checks`.

## Named visual limit: three drop-down outlines in the dark theme

Date: 2026-12-10. The desktop window asks Windows for its dark mode (the immersive dark mode attribute
on the window, plus the dark theme handle on every text field, drop-down, list, grid and scroll bar).
Three drop-downs still draw a one-pixel light outline around their field in the dark theme:

- `2D background (preview only)`, in the Textures and Sprites inspector;
- `Display zoom (not export)`, under the texture preview;
- `Saved selection`, in the asset action row.

Windows draws that outline for a drop-down control. The field inside it and the text on it are dark
and readable, so this is cosmetic and it is the only known gap in the dark theme. It is recorded as a
named limit and not fixed: removing it needs an owner-drawn drop-down, which is outside the V1.0
scope. The window title bar is drawn by the desktop window manager, not by the app, so its colour can
only be confirmed by one look at the running window on a real desktop.
