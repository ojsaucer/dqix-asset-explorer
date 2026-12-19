# Backlog, V0.8

The one backlog for the release branch. An item leaves this file when a commit and a check close it.
`docs/workbench/post-release-backlog.md` is a different list: it holds work that is out of V0.8 scope.
`docs/release/STATUS.md` keeps the current facts; this file keeps the open work.

Owner key: A1 integration, A2 readers, A3 window, A4 QA.

## Status at 2026-12-19 (source head `ea59b806`)

- Current canonical head: `ea59b80682db6335af3a5a6fc3f5f820b04f1f09`, the merge of `work/agent-gate-turnaround` (`7be7888e0871086014d4051859af7a1d2c551429`, from `9decc2ce5ac3f5bfef3777fcf60f4b350bb50a06`) into canonical. Product version text stays `0.8.0`.
- ROM-free gate on the quiet PC from `7be7888`: PASS all 144 suites, 0 failures, 15 skip reports from 13 suites, exit 0; gate total 467,402 ms, external wall 468.6 s, against the earlier local baseline of 540.6 s. Skips are not passes.
- Latest built exe is still the 2026-12-15 build at `6b50b5e` (299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, pipeline `3205338495`). No newer exe was built for `ea59b806`.
- Open: real-ROM incremental validation on `9decc2c` reports NOT EQUAL. The report is `docs/workbench/incremental-real-rom-validation-2026-12-18/clean-build-equivalence.md`, on branch `work/agent1-real-rom-validation` until merged. Four validation defects are being fixed on branch `work/agent2-validation-fixes`; not merged and not claimed to pass yet.
- Held: exe build, release receipt and clean-room run for current head `ea59b806`, until Master says the fixes and cleanup branches are merged. Nothing is Certified; `accept:release` was not run. Old text below keeps its dates and numbers.

## Current status, 2026-12-15 (source/artifact head `6b50b5e`; baseline artifact `915b7ac8`)

- Phase 1 Universal Resource Access is merged: the universal resource inventory (`d61e9d4` via `eb7d8f8`), the `inventory` stage writing `universal-inventory.json`, and the All Files page (`2cfa730` via `8a5c6f4`). `Test-DqixAllFilesPage.ps1` is in the ROM-free gate at 139 suites and uses a synthetic fixture; real-workspace counts are not part of the gate.
- Shared resource accounting contract is at `docs/specs/resource-accounting-contract.md` (`875b9f9`). `6ed0f54` adds preparation receipt metadata (`PreparationVersion`, inventory SHA-256/schema/entry count/generation time/summary path+hash), the JUnit gate report (`-JunitPath`, CI upload), and clear required vs optional manual CI comments with `build:linux-portable` `allow_failure: true`. See `docs/workbench/universal-inventory-all-files-2026-12-15.md` and `docs/workbench/gitlab-ci-reporting-2026-12-15.md`.
- Latest portable exe is `DQIXAssetExplorer-6b50b5e5dd60.exe` from pipeline `3205338495`: 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, matching `dist/artifact.json`; pipeline all six automatic jobs success, gate 139 suites, 0 failures, 14 skip reports from 13 suites, 510,546 ms. Source head `6b50b5e` merges the clean-room QA report, desktop All Files/batch fixes (`4549dcb`) and 31 `.dat` map-code links (`ba58aba`; 450 of 669 linked, 219 unlinked) on top of `4aeaaaf` (loader-linked map selector `a77e3a3`, F1 apicula fix `ceefbbd`/`e0faa89`). On 2026-12-15 19:52 (America/Denver) Jay ran this exact exe himself on his own PC and reported "it works correctly", then confirmed "yes" for four items: All Files shows the missing-inventory message and "Build inventory..." button on a workspace with no inventory; batch extract shows a progress bar and Cancel works; the 31 new `.dat` map links show in the 2D to 3D map selector; and all 13 GUI acceptance checklist steps pass on this build. Those four items are Manually Accepted on `6b50b5e5dd60` only; nothing is Certified. The earlier map-selector acceptance ("Working perfectly!") is on `4aeaaaf46111`; a new headless clean-room run on `6b50b5e5dd60` passed steps 0-7 and 9 (step 8 on-screen NOT TESTED; fresh root `cleanroom-6b50b5e-2026-12-15`, 16,026 assets / 21,042 occurrences, 104,031 inventory entries; see `docs/release/clean-room-6b50b5e-2026-12-15.md`). The earlier clean room on `4aeaaaf46111` also passed headless steps 0-7 and 9. Directive baseline exe `DQIXAssetExplorer-915b7ac8ee0d.exe` from pipeline `3201808107` (#105) is kept in the receipt/checklist. Release evidence checklist: `docs/release/RELEASE-EVIDENCE-CHECKLIST.md`.
- Other agents' All Files acceptance and independent QA reports are in `docs/workbench/` (commits `d01972b`, `d0b12be`); they are not promoted to Certified by this backlog.
- The area model manifest is built in C# during preparation and startup at `4da485b` (merged `bd7d3d8`). The F20 bank alias changes blocked areas from 9 to 8. See `docs/workbench/area-model-manifest-2026-12-15.md`.
- Gate speed and named load metrics are in `5b7d143` (merged `e14e5ca`, measurements `be5faea`): 139 suites, 14 skip reports from 13 suites in the latest CI gate, helper compile cache `DQIX_COMPILE_CACHE`. See `docs/workbench/load-metrics-2026-12-15.md` and `docs/workbench/helper-compile-cache.md`.
- The preparation recovery receipt defect is closed at `62a4ad8` (merged `f55f40c`); `Test-DqixPreparationRecovery.ps1` is in the gate and skips only when the desktop Release DLL is absent, as in the clean CI test job.
- Still open: clean-room step 8 (on-screen) on the `6b50b5e5dd60` clean-room workspace `cleanroom-6b50b5e-2026-12-15\ws` is NOT TESTED (headless steps 0-7 and 9 passed on `6b50b5e5dd60`; the earlier `4aeaaaf46111` run also passed them); optional Movies-cycle visual re-check on `6b50b5e5dd60` (accepted on `aed6aa4c3d63` only); `accept` CI stage (not run; nothing Certified), transport/distribution decision, second movie decoder, schema v2 summary fields for PFE/PDR/VSL/unexplored accounting, and GitLab web/API retrieval of the uploaded JUnit report (no token on this PC). Jay's 2026-12-15 19:52 manual check covers the 13-step checklist, the All Files missing-inventory message and "Build inventory..." button, batch progress bar/Cancel, and the 31 new `.dat` links on `6b50b5e5dd60`.

## Phase 0 audit and current direction, 2026-12-15

- Jay's directive: finish Phase 0 stabilization, then Phase 1 Universal Resource Access (universal
  resource inventory and All Files browser). Specialized feature expansion stops.
- Phase 0 audit on canonical head `ae9f4a8` is recorded in `docs/release/STATUS.md`. Corrections made
  here:
  - `fix/p0-selftest-map-wait` was merged as `f242782` and `42fb649`; the old "map converter" blocker
    row is history, not open.
  - The one-file exe, embedded tools and start with no path are done. Build identity still has the
    recovery-receipt defect and startup does not verify every receipt's file hashes.
  - Owner acceptance of `aed6aa4` covers the Movies cycle by visual check. The 2026-12-14 "screen
    check still pending" notes in history sections are superseded for that cycle.
  - Still open: clean-room gate (not run), `accept` CI stage (not run), second-decoder fidelity, and
    current-code per-movie export hashes. Preparation recovery bug needs a fix and focused test.
- Phase 1 integration requirements note: `docs/specs/universal-resource-inventory-integration.md`
  (Agent 1). Agent 2 owns the inventory implementation. Do not start rows 7-9 before Phase 1.

## Branch cleanup, 2026-12-14

- 21 fully merged branches were deleted: 18 on `origin`, 17 on `gitlab-dqix` and 9 local. Both remotes
  refused `master` (GitHub: the current branch; GitLab: protected, and its message says to use the web
  interface). 12 local refs stay because a worktree still checks them out. Every `archive/*` snapshot,
  the four `v1/0x` branches, `phase0/a2-model-line` and the two checkpoints were kept.
- Ten stale worktrees and their ten local branches were removed, freeing about 3.1 GiB. Two
  stopped with unsaved work and keep both their worktree and branch: `v1/06-desktop` (one modified
  `src/DqixDesktop/DqixTextureViewer.cs`) and `v1/07-multimedia` (two modified audio sources and five
  untracked audio scripts).
- Both stopped worktrees stayed until the owner approved the two steps below. In `v1/07-multimedia`
  all eight files are byte-identical to `checkpoint/v1-07-audio-2026-12-13`, but `git worktree remove`
  refused the dirty tree and `--force` was not allowed yet. In `v1-06-desktop` the one edit, a
  `CaptureFromScreen` guard in `src/DqixDesktop/DqixTextureViewer.cs` (463,060 bytes, SHA-256
  `3c6f8dc4…`), existed in no commit then.
- The `v1/07-multimedia` working files were removed with `--force`, because every one is byte-identical
  to `checkpoint/v1-07-audio-2026-12-13`. Re-hash the checkpoint at these paths to check that:
  `DqixAudioBrowser.cs` `26d1d0e97007fd54dc128edbb8857f068ed2aff9c0403bd166a12cdbce561ee3`;
  `DqixAudioInventory.cs` `17fadc35713601528af93f3eb1decbb8effb0ff7e1d05bbe150422ef28d908b5`;
  `tests/audio/Test-DqixSoundEffectAudit.ps1` `25f3d6ff74c5b917c5e928acad4f7c41a024a5f1ae44feaac006d2989d99eb04`;
  `tests/audio/Invoke-DqixAudioExportAll.ps1` `98f17619c25998acc2c58688f48aeb6233ff55dde53ed355f62013aea5dc588f`;
  `tests/audio/Test-DqixModsAudio.ps1` `cb4281093d622a8aa931900cd8b9c3b8d536e1e95f4a35b58993eb3236fe18b7`;
  `tests/audio/a07-ab.ps1` `30c70391de239c8f84e291ae4346e57a1283d7ac642315021a482be8b1771cc1`;
  `tests/audio/a07-skipped.ps1` `87ee99764f9336e7cb8e3ffb9bb662d00cf4bc9a024b8efb1c957f7f9831db25`;
  `tests/audio/a07-zero.ps1` `57cb15ff7da29c63627c40b1a2c736e1d5ff8bdee0fa6d76dc8c9963561b7748`.
  The branch `v1/07-multimedia` stays: its `DqixAudioInventory.cs` still differs from canonical, and the
  checkpoint is the only holder of the working audio edits. The `v1-06` fix is now committed on
  `v1/06-desktop` at `a8cbc20` as unmerged, unreviewed work, and its worktree is gone.

## Branch audit, 2026-12-14: one canonical branch, nothing useful stranded

Every branch on `origin` and `gitlab-dqix` was compared with `40cb5e5`. No branch was deleted,
reset or force-pushed.

- **Already merged (20).** Zero commits ahead of `40cb5e5`: `a1-integration`, `csharp-migration`,
  `f26-selftest-index`, `feat/movies-a2`, `fix/gap2-movies-catalog`, `fix/movies-page-playback`,
  `fix/p0-interface`, `fix/p0-selftest-map-wait`, `fix/movies-green-aspect-stage` (Agent 3's live
  branch), `gui-consolidation`, `master`, `phase0/a1-gate-fix`, `phase0/a2-reconcile`,
  `phase0/ci-port`, `release/v1.0-integration`, `v1/02-catalog`, `v1/05-audio-port`,
  `v1/05-multimedia`, `v1/06-desktop`, `v1/07-multimedia`. They stay where they are.
- **Merged today (2).** `research/unidentified` into `1c3441a`: 20 research notes under
  `research/`, all new files, no overlap with the Movies work. `dotnet10-compat` into `48cc687`:
  one bounded note, `docs/workbench/dotnet10-investigation.md`. The ROM-free gate passed 139 suites
  with exit 0 after each merge.
- **Superseded (1).** `phase0/a2-evidence`: its one commit's content is already in canonical
  `docs/workbench/per-resource-capability.md`, which holds it plus the 238-line 2026-12-13
  reconciliation. Canonical adds nothing from the branch, so the branch is left alone.
- **Stop and ask (29).** Each conflicts with current code or cannot be judged.
  `v1/01-infrastructure` (16 conflicts), `v1/03-census` (3), `v1/04-qa` (4) and `v1/04-shell`
  (9) are the pre-port line: they edit root viewer files the C# port replaced, and many of their
  files no longer exist. `phase0/a2-model-line` (6 conflicts) edits
  `ci/Run-DqixPipeline.ps1` and `.gitlab-ci.yml`; its registry commit `aa024a3` is already on
  canonical as `feba702`, and the rest needs a review call. `checkpoint/root-uncommitted-2026-12-13`
  (2 conflicts) and `checkpoint/v1-07-audio-2026-12-13` (1) were committed as "not reviewed and not
  integrated". The 22 `archive/*` branches are deliberate WIP snapshots:
  `archive/initial-root-5e36378` has no common ancestor with canonical, and the others conflict or
  hold unreviewed work: `archive/stash-csharp-migration-2026-12-10-0403`,
  `archive/stash-csharp-migration-2026-12-10-0403b`, `archive/stash-csharp-migration-2026-12-10-0404`,
  `archive/stash-csharp-migration-2026-12-11-0417`, `archive/stash-csharp-migration-2026-12-11-0432`,
  `archive/stash-csharp-migration-2026-12-11-0432-full`,
  `archive/stash-csharp-migration-2026-12-11-1116`, `archive/stash-master-2026-10-16-1536`,
  `archive/stash-master-2026-10-18-0150`, `archive/stash-master-2026-10-18-0317`,
  `archive/stash-master-2026-10-18-0449`, `archive/stash-master-2026-10-18-0454`,
  `archive/stash-master-2026-10-18-1815`, `archive/stash-release-v1.0-integration-2026-12-12-0339`,
  `archive/stash-v1-03-census-2026-12-12-0318`, `archive/superseded-a1-integration-bb0981b`,
  `archive/superseded-csharp-migration-184b992`, `archive/superseded-csharp-migration-1d35571`,
  `archive/superseded-csharp-migration-5cf3109`, `archive/superseded-csharp-migration-5daf032`,
  `archive/superseded-master-c518634`.

## Colour closed, 2026-12-14: the Movies preview and export

- `d801047` fixed the hue: the decoder's `yuv420p(ycgco)` planes went to MPEG-4 as YCbCr, and one
  YCgCo to BT.709 conversion now serves preview and export. Measured: mean abs diff R 3.37 G 2.48
  B 3.42 on the exported frame and 0.45/0.19/0.53 on the preview; 9 of 9 checks, exit 0. `ba77607`
  refreshed the helper drift record for the one port-only viewer line. The screen check was open on 2026-12-14; superseded for this cycle by the owner's 2026-12-15 visual check of preview and exported MP4 colour on `aed6aa4`.

## 2026-12-14, the area-scenes suite was split, not dropped

`Test-DqixAreaScenes.ps1` holds two kinds of check. The synthetic ones (script header, rejected malformed
scene and pattern headers, raster addressing) need no ROM and stay in the ROM-free gate. The real ones read
F02, S03 and B01M05 from the unpacked map tree, so they need a prepared workspace and exit 2 with NOT RUN
without one. The real ones are now their own entry, `Test-DqixAreaScenesReal.ps1`, classified
`real-checkpoint`; the synthetic ones keep the gate entry. The gate runs 139 suites. Real result: 56
checks, exit 0, on `b-0cf8eb52468f`, the accepted clean build prepared 2026-12-14. The first real run was
on `b-251d452f2153`, the workspace A2 damaged; the map tree in it was intact, and the record says that
workspace was not clean.

## Gap 2 closed, 2026-12-14: the Movies page lists from the build catalog

The Movies page built its rows with a recursive `*.mods` walk of the whole workspace, so it showed 36
rows in a workspace that held six movies in six build folders. The page now reads
`TEXTURE_EXPORT\files.csv` through `DqixMovieCensus.Read`, the same reader `-FamilyProbe movie` uses,
and `Directory.GetFiles` and `Directory.EnumerateFiles` are gone from that path. It came in with
`fix/gap2-movies-catalog` at `0ae02cd`. New suite `tests/v1-01/Test-DqixMovieCatalogPage.ps1`: 27
checks, 0 failed, exit 0 on `a5bbe96f69256d97/b-0cf8eb52468f`; with a build that is absent it prints NOT
RUN and exits 2, so it is registered `real-checkpoint` and the gate stays at 139 suites.

Evidence, at the labels the record already carries: discovery, identification, structural decode and
original extraction are confirmed for all six movies; standard export is confirmed for TD only
(6,904,431 bytes, 256x192, 12 fps, `mp4 decode: exit 0 with no error`); the other five exports are read
from a record; meaningful in-app preview is **NOT tested**, because it needs a window; the full
intersection is **NOT tested**. **Reconciled 2026-12-15:** the owner accepted the Movies cycle by
visual check on `aed6aa4` (preview colour, pacing, Fit / Fill / 1:1, exported MP4 colour, 768x576);
per-movie agent preview and the full intersection are still not measured.

Unruled, not fixed here: `-MovieProbe` throws at its own `Application.SetUnhandledExceptionMode` line
(`src/DqixDesktop/Program.cs:570`) after a successful export and decode. Agent 3 could not reproduce it:
on `8d4dd75`, `0ae02cd` and `9184e7a` each build exited 0. Line 570 is inside `MovieProbe` only, and
`Main` sets the exception mode at line 182, so the page path cannot reach it. The cause is still not
known; the line is left alone.

## Two faults closed, 2026-12-14: the Movies page and its pacing

Jay saw two faults on his own screen. Both are measured, fixed at `9184e7a` and merged at `49decf6`.

The list could not be seen. `MoviesPage` had no `Dock = DockStyle.Fill`, so inside its tab it kept the
Windows Forms `UserControl` default of 150x150. The right-docked 340 px stage squeezed the split and
`MovieList` to width -190 and height 35. The six rows loaded and the page auto-selected the first, so
only that one was named. The page now fills the tab. `tests/v1-01/Test-DqixMoviePageList.ps1` (11 checks)
failed 3 of 11 on `8d4dd75` and passes 11 of 11 here; it hosts the real page in a hidden tab of the accept
size, so no window is shown.

The movie played too fast. The player read the header rate but used it only for a repaint timer, and its
reader published every frame as fast as FFmpeg gave them. Frame `n` is now held until `n / fps` from the
first frame at that movie's own header rate, and the repaint timer rounds up (84 ms at 12 fps, 67 ms at
15 fps). `tests/v1-01/Test-DqixMoviePacing.ps1` (12 checks) failed 11 of 12 on `8d4dd75` and passes 12 of
12 here. Real FFmpeg measurements: `a006407` 1,196 frames in 99.580 s (expected 99.583), `a006408` 285
frames in 18.942 s (expected 18.933). Both suites need a prepared build, so both are `real-checkpoint`
and the gate stays at 139 suites.

Not proven by an agent: the fixed page has not been seen on a screen by an agent. Superseded
2026-12-15 for the Movies cycle by the owner's visual check on `aed6aa4` (list, selector, pacing
accepted); per-movie agent evidence remains absent.

## Open, 2026-12-14: AnimationsPage has no Dock fill

`src/DqixDesktop/Shell/AnimationsPage.cs` gives `AnimationList` and its split `Dock = DockStyle.Fill` but
sets no `Dock` on the page itself, so it has the same defect `MoviesPage` had: inside its tab it keeps the
150x150 default. Agent 3 saw it. Not fixed here and not measured.

## Blocks a fresh user (reconciled 2026-12-15)

| # | Item | Owner | Why it blocks | Evidence of the state |
|---|---|---|---|---|
| 1 | ~~The one-file app cannot find the map converter, and waits blind for it~~ | A3, then A1 | **Closed** by `f242782` and `42fb649` (merged 2026-12-14); kept as history. | `STATUS.md`, head at 2026-12-14. |
| 2 | Build identity: startup does not verify every receipt's file hashes | A1 | A build with missing hashes can pass startup. The recovery receipt loss is **closed** by `62a4ad8` (merged `f55f40c`); `Test-DqixPreparationRecovery.ps1` is in the gate and skips when the desktop Release DLL is absent. Kept as history: clean reference `b-0cf8eb52468f` had 12/12 receipts; damaged `b-251d452f2153` had 10/12 plus `INCOMPLETE.txt`. |
| 3 | The map resolver returns 268 rows of a 15,680-row catalog | A3 | The model index starts nearly empty | `STATUS.md`, P1; not re-measured in the 2026-12-15 audit. |

## Release records and infrastructure

| # | Item | Owner | Note |
|---|---|---|---|
| 4 | Replay of `v1/01` (cancel and containment) and `v1/04-qa` (refusal proofs) | A1 | Partly open; see Replay 2026-12-14. Deferred behind Phase 0 fixes and Phase 1 inventory; no specialized feature expansion. |
| 5 | Transport and distribution of the 300 MB exe | owner | **Stopped by directive on 2026-12-14; no upload experiments.** Measured 2026-12-15: exe 299,668,310 bytes, FFmpeg inside 139,274,240 bytes (46.5%), .NET Optimal zip of the one exe 124,211,862 bytes (58.6% smaller, 31.2 s). Remaining blocker: the GitLab link refused the 300 MB exe (chunked probe failed on piece 181 with `schannel: SEC_E_MESSAGE_ALTERED`), GitHub release blocked by billing lock, and a transport test of the 124 MB zip is not allowed. |
| 6 | Byte-for-byte reproducibility of the portable exe | A1 | Measured 2026-12-15 on this PC/toolchain: two clean builds at `aed6aa4` both 299,668,310 bytes and SHA-256 `15a0fb27...fa6a`, matching the CI artifact. Not proved: cross-machine/SDK/culture/path, second CI pipeline, loose publish side files, full app launch. |

## Deferred specialized feature work (stopped by the 2026-12-15 Phase 1 directive)

Do not start rows 7-9 before Phase 1 universal resource inventory; they are preserved candidates,
not the active plan.

| # | Item | Owner | Branch |
|---|---|---|---|
| 7 | Batch export (`-ExportAll`, textures, music, volume) | A3 | `v1/04-shell` `265d8ac`, `00af047`, `61239b6`, `b32245d`, `da71d81` |
| 8 | Sprite export volume and audio page completion | A3 | `v1/04-shell` `16b9d64`, `ab0ff5d`, `3da33cc` |
| 9 | Scenario text page and `SCRIPT_STRINGS` in the page and the export | A2, A3 | `v1/03-census` `29433b7`, `58d0250`; the stage and `Export-DqixScriptStrings.ps1` already exist |

## Carried by the merge of `fix/p0-selftest-map-wait` (f242782), 2026-12-14

A gap, never a pass: `Test-DqixLibraryStage.ps1` is not reported, because the library has the same
pixels at a different stored resolution.

## Replay, 2026-12-14

Taken, one commit each, with the targeted test named:

| Piece | From | Test that ran |
|---|---|---|
| FFmpeg stops at once on a movie cancel | `v1/01` `af4eaf7` | `Test-DqixMovieStaging.ps1` 13 checks 0 failed; `Test-DqixExportSafety.ps1` 22 assertions |
| A stopped or failed map export removes its fresh folder | `v1/01` `c47e517` | `Test-DqixMapGeometryContract.ps1` 10 checks |
| Library output refuses a junction; both viewer copies name the removed folder | `v1/01` `2398cc7` | build 0 errors; `Test-DqixExportSafety.ps1` |
| Refusal-sentence check and F-09 call site | `v1/04-qa` `783818d`, `18bf7ea` | **Nothing to take**: `tests/qa/Check-DqixRefusalWording.ps1` and `Check-DqixKnownDefects.ps1` are identical to the branch tip in this tree. Only the branch's report pages are missing |

Left out, with the reason:

| Item | Why it is left out |
|---|---|
| `v1/04-shell` `97325a9` (every row bound to the member it came from) | It conflicts with `Test-DqixRowOwnership.ps1` in this tree. Two row-ownership rules would stand at once. Settle which one is the rule before either goes in. |
| `v1/01` `Program.cs` cancel-sweep switches and `tests/v1-01/Test-DqixCancelSweep.ps1` | The test drives `-CancelSweep` style switches that this head does not have. Adding them means new switches in `Program.cs`, which A3 is in for the map converter. |
| `v1/01` token-aware ROM read (`DqixRomImport.Read(romPath, token)`) and the Apicula stop | Preparation and startup path. A3 is in that path now; one agent at a time. |
| `v1/01` `Test-DqixTextureWrites.ps1` | A new `Test-Dqix*.ps1` needs a `tests/registry.json` entry and a gate hook; it does not come in with a one-line replay. |

## Kept as reference, not as work

- `research/unidentified` (6 commits): `.col2` and BMBL notes. The reader in the tree wins.
- `dotnet10-compat` (1 commit): a `WFO1000` suppression the tree does not need.
- `checkpoint/*` (8 commits): unreviewed snapshots, captured as-is.
