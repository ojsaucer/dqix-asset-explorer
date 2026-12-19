# Changelog, V0.8

Newest first. One line per commit that a user or an owner can see. `RELEASE_NOTES.md` is the
user-facing description of the product and stays separate.

## 2026-12-19, source head `ea59b806`

- Current canonical head: `ea59b80682db6335af3a5a6fc3f5f820b04f1f09`, the merge of `work/agent-gate-turnaround` (`7be7888e0871086014d4051859af7a1d2c551429`, from `9decc2ce5ac3f5bfef3777fcf60f4b350bb50a06`) into canonical. Product version text stays `0.8.0`.
- ROM-free gate on the quiet PC from `7be7888`: PASS all 144 suites, 0 failures, 15 skip reports from 13 suites, exit 0; gate total 467,402 ms, external wall 468.6 s, against the earlier local baseline of 540.6 s. Skips are not passes.
- Latest built exe is still the 2026-12-15 build at `6b50b5e` (299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, pipeline `3205338495`). No newer exe was built for `ea59b806`.
- Open: real-ROM incremental validation on `9decc2c` reports NOT EQUAL. The report is `docs/workbench/incremental-real-rom-validation-2026-12-18/clean-build-equivalence.md`, on branch `work/agent1-real-rom-validation` until merged. Four validation defects are being fixed on branch `work/agent2-validation-fixes`; not merged and not claimed to pass yet. Nothing is Certified; `accept:release` was not run. Older entries below keep their dates and numbers.

## 2026-12-15

- `6b50b5e` Merge `a2/map-links-2026-12-16` (`ba58aba`, 31 `.dat` map-code loader links; coverage 450 of 669 linked, 219 unlinked), `v1/05-allfiles-batch-fixes` (`4549dcb`/`b1e70ab`, All Files missing-inventory message, `Build inventory...` offer, async batch extraction with progress/cancel, PowerShell `$cacheDirectory` fix) and `qa/v1-acceptance-2026-12-16` (`92849d9`, clean-room report/ledger). Pipeline `3205338495` all six automatic jobs passed (docs:check 13.194 s, smoke 11.559 s, validate 22.284 s, build 36.410 s, gate 525.625 s, package 92.513 s); gate PASS 139 suites, 0 failures, 14 skip reports from 13 suites, 510,546 ms; exe `DQIXAssetExplorer-6b50b5e5dd60.exe`, 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`. On 2026-12-15 19:52 (America/Denver) Jay ran this exact exe himself on his own PC and said "it works correctly"; he confirmed "yes" that all four items were checked: All Files shows the missing-inventory message and "Build inventory..." button on a workspace with no inventory; batch extract shows a progress bar and Cancel works; the 31 new `.dat` map links show in the 2D to 3D map selector; and all 13 GUI acceptance checklist steps pass on this build. Those four items are Manually Accepted on `6b50b5e5dd60` only; nothing is Certified. Headless clean-room run on this exe from fresh root `cleanroom-6b50b5e-2026-12-15` passed steps 0-7 and 9 (step 8 NOT TESTED); earlier clean room on `4aeaaaf46111` also passed headless steps 0-7 and 9; map selector accepted earlier on `4aeaaaf46111` before the 31 new links.
- `4aeaaaf` Merge `fix/map-area-3d-selector` (`a77e3a3`): the 3D map selector now reads `minimap.gp2` `.bmmp` loader scripts for loader-linked areas, keeps only loader-linked 3D maps, auto-selects one supported match and asks the user to choose when several exist. Loader-based link: 419 of 669 3D maps have a 2D map; 250 do not (245 supported, 5 blocked). Pipeline `3204991739` all five automatic jobs passed; gate PASS 139 suites, 0 failures, 14 skip reports from 13 suites, 644,959 ms; exe `DQIXAssetExplorer-4aeaaaf46111.exe`, 299,844,438 bytes, SHA-256 `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`, matching `dist/artifact.json`. Jay manually passed the map selector on this exact exe: "Working perfectly!". The 13-step GUI checklist remains passed on `178ddad67bda`, not yet on this exe.
- `e0faa89` Merge `fix/bundled-apicula-toolpath` (`ceefbbd`): resolve bundled apicula from the workspace tools folder with the pinned SHA-256 and embed apicula unconditionally; the new fresh-workspace check reached 16,026 assets / 21,042 occurrences with 0 missing-tool rows (old exe: 9,505 / 11,821). Pipeline `3204467050` passed; exe `DQIXAssetExplorer-e0faa896b350.exe`, 299,832,150 bytes, SHA-256 `9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9`. `b85b3f0` records that artifact and fixes the new check script's PowerShell 5.1 exit-code capture.
- `44ad09b` Merge All Files acceptance driver/fixed-name metrics (`13e6191`) and reports (`d0b12be`, `d01972b`) with the receipt/JUnit/CI changes; canonical pipeline `3203959894` all six automatic jobs success, gate PASS 139 suites, 14 skip reports from 13 suites, total 501,549 ms, job 518.682 s; exe `C:\ci\artifacts\DQIXAssetExplorer-44ad09b6033a.exe`, 299,832,150 bytes, SHA-256 `9a56467c9e0d1ddcd0077964fbc79a9c7c8ad824d0b5448794f70613718bdcf7`, matching `dist/artifact.json`; test job succeeded with the JUnit report upload guard.
- `13e6191` Add the All Files acceptance driver and fixed-name All Files metrics; `d0b12be` and `d01972b` record All Files acceptance, extraction, hash, GUI, failed-resource, independent QA and performance reports in `docs/workbench/`.
- `5f382d8` Reconcile release records, update the main README for GitLab and the portable exe, add the Universal Inventory/All Files workflow note, GitLab CI reporting note and `docs/release/RELEASE-EVIDENCE-CHECKLIST.md`.
- `6ed0f54` Record preparation receipt metadata and emit a JUnit gate report. Stage receipts and preparation records now carry `PreparationVersion`; `stage-inventory.json` carries ROM SHA-256, inventory SHA-256, schema version, entry count, generation duration, summary path and summary SHA-256. `Test-DqixPublicReadiness.ps1` accepts `-JunitPath` and writes one test case per suite from the same 139 results; `ci/Run-DqixPipeline.ps1 -Stage test` passes `dist/gate-junit.xml` and checks it exists; `.gitlab-ci.yml` uploads it under `artifacts.reports.junit`. CI comments separate required automatic jobs from optional manual jobs; `build:linux-portable` is `allow_failure: true`. `Test-DqixUniversalInventory.ps1` (1006 checks) and `Test-DqixPreparationRecovery.ps1` (22 checks, built Release DLL, synthetic fixture) passed locally.
- `875b9f9` Add the shared resource accounting contract (`docs/specs/resource-accounting-contract.md`): TE, PFE, NAO, CO, UCH, DO, UR, RR, PDR, VSL and UUR definitions, reconciliation identities, Universal Inventory/All Files guarantees and limits, evidence requirements and schema v1 gaps.
- `915b7ac` Documentation-only update to the `be5faea` release head; pipeline `3201808107` (#105) built `DQIXAssetExplorer-915b7ac8ee0d.exe`, 299,823,958 bytes, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`. Effective code commit remains `be5faea` (34 `.md` files changed, no code/test/CI change). Gate PASS 139 suites, 14 skip reports from 13 suites, job 541.560 s; `git diff --name-only be5faea..915b7ac` confirms documentation only. GitLab showed zero test cases because that pipeline uploaded only `dist/gate-summary.txt` and no JUnit report.
- `be5faea` Record final merged-head measurements and the release head: pipeline `3201576581` has all six automatic jobs success (`docs:check`, `smoke:runner`, `validate:repository`, `build:desktop`, `test:rom-free-gate`, `package:portable`); exe `DQIXAssetExplorer-be5faea614c9.exe`, 299,823,958 bytes, SHA-256 `a3b46d3739d5684a3379e7a21245dd72a3c5cbe64af132c5becb3b7a704ccbe6`; CI gate job 409.303 s (708.852 s on `5b7a33b` in pipeline `3200958429`), 139 suites, 0 failures, 14 skip reports from 13 suites. `build:linux-portable` remains manual.
- `5b7d143` Cache helper compiles per gate run through `DQIX_COMPILE_CACHE`, default the gate to one worker, and add fixed load metric names (`load.*`) to the probe, receipts and `docs/workbench/load-metrics-2026-12-15.md`. Local gate baseline `f59d6d2` 525,340 ms; after `e14e5ca` 422,999 ms (-19.5%). `f59d6d2` records per-suite and per-stage gate timing; `14500c1` and `be5faea` record measurements.
- `bd7d3d8` Merge `fix/area-model-manifest-auto` (`4da485b`): the C# `DqixAreaModelManifestBuilder.Ensure` builds `AREA_MODEL_MANIFEST` during preparation and startup, verifies the source stamp and slice receipts before reuse, and adds the unique leading-zero bank alias `F020M00T1` -> `F20M00T1.nsbtx` (recorded as `StoredName` and `Aliased: true`). Full survey on workspace build `b-7cba6c682658` (2026-12-15T11:10:33Z): 669 areas, 661 supported, 8 blocked (was 9); F20 becomes a supported 3D map link (map coverage 240 supported, 2 choices, 2 blocked).
- `5b7a33b` Merge `fix/map-area-manifest-message` (`96ada4e`): auto-select 3D map reports a missing or unreadable `AREA_MODEL_MANIFEST` with the generator command instead of the old no-match message; map tests restore the Windows Forms synchronization context.
- `8a5c6f4` Merge `feat/all-files-universal-access` (`ed36dc1`): universal resource inventory stage (`inventory` writes `universal-inventory.json`), All Files page through `DqixResourceSession` / `DqixResourceAccess`, and `Test-DqixAllFilesPage.ps1` in the ROM-free gate. `95d141a` updates stale 138-suite release docs counts to 139.
- `62a4ad8` Keep a matching restored stage receipt when recovery restores its output; add `Test-DqixPreparationRecovery.ps1` to the gate; merged at `f55f40c`. `b770fbb` lets that suite print a reported skip in the clean CI test job when the desktop Release DLL is absent.
- Phase 1 integration requirements design note: `docs/specs/universal-resource-inventory-integration.md` records stable resource/occurrence IDs, metadata, deterministic output, source locations and build/receipt requirements for Agent 2's universal inventory. No inventory code or parser is added.
- Phase 0 audit record, 2026-12-15: clean `ae9f4a8` pipeline PASS (`STAGE all: PASS (22 check(s))`, exit 0; 0 build errors, 11 warnings; 139 gate suites, 12 skip reports; 2872 registry checks). Movies acceptance/coverage records reconciled with the owner's visual check and current BT.601 export code; stale status records archived; preparation receipt loss traced to `PreparationTransaction.cs:247`; CI exe identity verified; two clean `aed6aa4` builds reproduce the CI exe hash `15a0fb27...fa6a`; .NET Optimal zip measured at 124,211,862 bytes; clean-room procedure drafted (not run; old script stale against allowlist).
- `aed6aa4` Merge `fix/movies-export-colour-scale` at `00c5522`: the exported MP4 was tagged BT.709 while
  Jay's player assumes BT.601 for standard definition, so his exported colours were wrong while the
  in-app preview was right. The export now converts YCgCo to BT.601 (`smpte170m`, limited range) and
  tags the stream `-color_primaries smpte170m -color_trc smpte170m -colorspace smpte170m -color_range tv`.
  The Movies page gains an Export selector: `256x192` (default) or `768x576` (3x Lanczos, 4:3 kept).
  New `tests/v1-01/Test-DqixMovieExport.ps1` failed 4 of 7 checks on `9600341` and passes 12 of 12 on the
  branch; it is `real-checkpoint` and `Gate: false`, so the gate stays at 139 suites. Pipeline
  `3199508398`: all five jobs success; exe `DQIXAssetExplorer-aed6aa4c3d63.exe`, 299,668,310 bytes,
  SHA-256 `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a`.
- Owner acceptance, 2026-12-15 18:25, a user visual check on that exe by name and SHA-256:
  "everything seems to be functioning correctly!" It covers the Movies cycle: preview colour, movie
  list and selector, playback pacing, Fit / Fill / 1:1, splitter width, exported MP4 colour in his usual
  player, the new Export selector fitting the toolbar, and the 768x576 smooth export. The `accept` CI
  stage is manual and was not run. Still open: one decoder only, the clean-room gate not run on this
  head, byte reproducibility unmeasured, and `Test-DqixMovieExport.ps1` not run on this exe.

## 2026-12-14

- `d801047` Merge `fix/movies-green-aspect-stage` at `bbec3a0`: the Movies preview and export turned
  purple cloth olive and skin magenta. Measured cause: the Mobiclip decoder emits `yuv420p(ycgco)`,
  planar 4:2:0, 12 bits per pixel, 73,728 bytes for a 256x192 frame, and the exporter gave those YCgCo
  planes to the MPEG-4 encoder as if they were YCbCr. One explicit YCgCo to BT.709 conversion now
  serves preview and export. `tests/v1-01/Test-DqixMovieGreen.ps1` (9 checks) failed 2 of 9 on
  `40cb5e5`; here the exported frame matches the YCgCo frame (mean abs diff R 3.37 G 2.48 B 3.42, 77 of
  49,152 pixels over 20) and the preview matches it (0.45/0.19/0.53), 9 of 9, exit 0. The same merge
  adds the Fit / Fill / 1:1 selector, a real 6 px stage splitter with a 340 px default, a 160 px stage
  minimum, a 240 px list minimum and a remembered width; `tests/v1-01/Test-DqixMovieAspect.ps1` passes
  18 of 18 with no prepared build. `ba77607` refreshed the reviewed helper drift record for the one
  port-only viewer line, which the gate requires in the same change. Neither suite is in the gate, so
  it stays at 139 suites. The screen check on this exe is still pending.
- `49decf6` Merge `fix/movies-page-playback` at `9184e7a`: two faults Jay saw on the Movies tab are
  fixed. `MoviesPage` had no `Dock = DockStyle.Fill`, so inside its tab it kept the Windows Forms
  `UserControl` default of 150x150, and the 340 px stage left the split and `MovieList` at width -190;
  the six rows loaded but the list could not be seen, and the page auto-selected the first row. The
  player read the movie header rate but used it only for a repaint timer, and its reader published every
  frame as fast as FFmpeg gave them. Frame `n` is now held until `n / fps` from the first frame at that
  movie's own rate, and the timer rounds up. New `tests/v1-01/Test-DqixMoviePageList.ps1` (11 checks)
  failed 3 of 11 on `8d4dd75` and passes 11 of 11 here; new `tests/v1-01/Test-DqixMoviePacing.ps1` (12
  checks) failed 11 of 12 on `8d4dd75` and passes 12 of 12 here. Both are `real-checkpoint`, so the gate
  stays at 139 suites. FFmpeg measured 1,196 frames in 99.580 s and 285 frames in 18.942 s, against
  99.583 and 18.933 expected. The screen check on the new exe is still pending.
- `0ae02cd` The Movies page lists its rows from the build catalog through `DqixMovieCensus`, the reader
  `-FamilyProbe movie` uses, so the folder walk that showed 36 `.mods` rows is gone. New
  `tests/v1-01/Test-DqixMovieCatalogPage.ps1`: 27 checks, exit 0 on the accepted reference; it is
  `real-checkpoint`, so the gate stays at 139 suites. Standard export is confirmed for TD only; the
  other five are read from a record; meaningful in-app preview and the full intersection are not tested.
- The accepted clean reference is build `b-0cf8eb52468f`, prepared from clean tree `4b74939`. QA verified
  it; `BUILD-RECEIPT.md` names it with its three limits and its +65 asset and +88 row count change. It
  replaces `b-50987fd22d0f-35e64eab`.
- `2adcdba` The two model-helper copies are in step after the merge, and the reviewed difference record
  is refreshed with them.
- The area-scenes suite is split: `Test-DqixAreaScenes.ps1` keeps its synthetic checks in the gate and
  `Test-DqixAreaScenesReal.ps1` holds the real ones as `real-checkpoint`. Its 2026-12-08 PASS came from a
  run that skipped the real checks; today's run is 56 checks, exit 0, on `b-0cf8eb52468f`, a clean build.
  The first real run was on `b-251d452f2153`, and its record says that workspace was not clean. The gate
  is 139 suites.
- The accepted language set in `DqixCatalogIntegrity.ps1`, `New-DqixViewerCheckpoint.ps1` and
  `Test-CuratedDqixLibrary.ps1` now names `de`, `es`, `fr`, `it` and `Unknown` beside `English` and
  `Neutral`, because the library writes 65 such sprite parts and they are valid.
- `af88521` Merge `fix/p0-selftest-map-wait` at `42fb649`: A3's map tree and helper lookup in both builds,
  the startup preparation-identity refusal, the movie converter's lifetime, and the area-scenes suite.
- `2b556fd` `DqixMovieResource.cs` is registered in the release allowlist, the PowerShell compile list
  and the application-only classification. No stage key moves.
- `4b0c9c1` The new movie record file has an owner (A2).
- `3a92370` The PowerShell helper compile works after the merges, and the movie census cells now say
  what Agent 4 proved.
- `42d163c` Merge `feat/movies-a2` at `fb16c06`: one movie record type, the duration in the page, six
  exports, and the movie census file.
- `f0fd54b` Merge `fix/p0-selftest-map-wait` at `f242782`: a one-file build finds the map converter and
  stops waiting blind.
- `f040bd3` The last upload probe leaves CI. The script stays as the record; nothing runs it.
- `b131606` The library output refuses a junction, and the export status says the partial folder was
  removed instead of marked incomplete. A cancel now removes the partial folder it names.
- `a0dd8d5` A stopped or failed map export deletes its fresh folder, so no half-written OBJ or JSON
  stays behind.
- `19bc144` A movie cancel kills FFmpeg at once. The export no longer waits for a blocked log read.
- `ca4985a` Transport work stops: the chunked probe leaves CI, the branch reconciliation is refreshed
  at `5a76262`, and the build receipt, backlog and changelog join `STATUS.md`.
- `5a76262` Chunked upload probe writes its result to a file on this PC.
- `f3d587a` The probe starts by itself on this branch instead of waiting for a manual play.
- `5f0007a` Probe: split the built exe into 1 MiB pieces and send them through the package registry.
- `156d26d` Compile-only Linux job: it compiles, then stops, because the preparation manifest needs
  the Windows app to run. The job is manual, has no upload step, and ships nothing.
- `5264d89` GitHub release workflow, kept but never run: the account is locked on billing.
- `0121147` Manual single-upload probe, kept manual; it is dormant and runs nothing by itself.
- `516a2d6` The package job takes the pinned FFmpeg from the local tool cache first.
- `a7ab29e` Merge `phase0/a2-reconcile`: preparation parity fix, and the parity suites now use a real
  source tree and a real build folder.

## 2026-12-13

- `34f7851` The package job verifies the exe on disk and keeps it on this PC; nothing is uploaded.
- `6c1f936` The package job fetches the pinned FFmpeg and proves both hashes.
- `3981045`, `39211f7`, `bf09e44` A failed publish now says why, cannot hang the step, and its log can
  be read while another process holds it.
- `e2707d5`, `d4659b1`, `491ecab` The pinned apicula binary is tracked, so the toolchain check needs
  no download; FFmpeg is the only download.
- `a7c81c3` A converter that will not start gets one message in both languages.
- `1082a82` Merge of the CI port: GitLab runs docs, validation, build, the ROM-free gate and the
  package job on the Windows runner.
- `080464d` Merge of the interface fixes, including the form scale back at 150% display.
- `ca451b4` Second cycle recorded; Phase 0B closed as written but not run.

## 2026-12-12

- Phase 0 records: cycle start, ownership map, row-ownership contract, containment note, capability
  matrix, progress report, branch reconciliation decision table.
- Fixes of record: thread-exception mode set before any control exists (F-09); the workspace join
  follows the checkpoint's build; the single-file artifact opens a prepared workspace; the start with
  no path keeps the chosen workspace beside the program.
