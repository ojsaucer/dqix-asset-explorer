# Thumbnail clip default, cache prune and close-while-playing fixes (2026-12-27)

Agent 1 work report. Branch `work/agent1-equipment-item-naming-2026-12-26`: one commit directly above
`c9c1d84`, pushed once to `gitlab-dqix` without force-push; no merge.

## Summary

- Viewer and thumbnails now default to the first animation clip in the list. Rest pose is used only
  when the model has no playable clip. Thumbnails use real material transparency first and fall back
  to the halfway frame when frame 0 draws nothing; the ignore-alpha fallback stays last.
- The thumbnail raster version is bumped to `dqix-model-raster-9`. Prepared workspace checkpoints and
  layouts are unchanged.
- `DqixModelResources` now serializes cache prune and the pending -> destination move, pins cache
  entries in use, and gives new cache directories a 30 s grace period. This closes the shared-cache
  prune race that produced `Access to the path '<cache>\...' is denied` and missing-directory errors.
- Close-while-playing no longer hangs. Root cause and measurements are below.
- `Test-DqixModelPreview.ps1` `CloneContext` helper bug is fixed (test-only).
- `tests/workbench/helper-port-drift.json` is updated with `-EmitBaseline` for the reviewed changes
  to `DqixModelResources.cs` and `DqixTextureViewer.cs`.
- No ROM was read. No ROM-derived data or prepared-workspace data is committed. No exe is committed.

## Completed

### 1. First-clip default and thumbnail transparency

Files: `src/DqixDesktop/Models/DqixModelPreview.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs`,
`src/DqixDesktop/Shell/DqixBrowserAdapter.cs`.

- `DqixModelRaster.cs` adds `DefaultClipIndex`, `ClipMaterialFrame` and `MaterialFrameCount`.
  `DefaultClipIndex` returns the first playable animation clip in the list (rest only when no clip).
- `DqixModelBrowser.PrepareAnimation` selects `DefaultClipIndex`; the viewer therefore opens on the
  first clip.
- Thumbnail recipe (`RenderModelThumbnailCore`):
  - Clip present: first clip, frame 0, real material transparency -> if nothing visible, halfway
    frame of the first clip with real transparency -> if still nothing visible, halfway frame with
    ignore-alpha.
  - No clip: rest pose, material frame 0 with real transparency -> halfway material frame with real
    transparency -> ignore-alpha fallback.
  - No texture binding rule or material name was relaxed or guessed. Alpha behaviour follows Jay's
    2026-12-22 rule.
- `ThumbnailRasterVersion` is `dqix-model-raster-9` (was `dqix-model-raster-8`). Only thumbnail
  rasters rebuild.
- Accessible descriptions for the clip box and the model list/grid, and the
  `DqixModelThumbnailRecipe` comment, now name the first animation clip as the default. Old
  rest-default wording is removed.

### 2. Cache prune and pending move hardening

File: `src/DqixDesktop/DqixModelResources.cs`.

- A per-instance `cacheGate` serializes `Prune()` and the pending -> destination `Directory.Move`.
- `Prune` swallows per-entry and overall prune errors.
- Refcount pins protect entries being loaded or verified; the destination is pinned on a cache hit
  and from the pending -> destination move through verification; `pinnedProcessing` is released in
  `finally`.
- New cache directories get a 30 s `RecentCacheGrace` and are not evicted while recent.

### 3. Close-while-playing hang

File: `src/DqixDesktop/DqixTextureViewer.cs`.

Cause (traced with temporary instrumentation, now removed):

- `Form.Close` -> `DqixTextureViewer.Dispose` -> `WaitForThumbnailShutdown` ->
  `DqixTileGallery.DetachImagesOnOwningThread(this)` -> recursive `DetachImages` reached
  `DqixTextBrowser` name `TextBrowser` and threw
  `InvalidOperationException: Detach thumbnail images on the owning UI thread.` during close.
- The `TextBrowser` handle had been created on a worker thread: `AllFilesCatalog.MemberIndexReady`
  ran on a pool thread (`finish()`), its handler called `TextBrowser.LoadTextMembers`, and that
  method touched `Handle` (`IntPtr ensure = Handle`). The close path then blocked in the thumbnail
  shutdown wait and the window stayed open.

Fix:

- `DetachImages` applies the strict UI-thread check only to `DqixTileGallery` instances; it walks
  other controls (including `DqixTextBrowser`) without failing on thread ownership.
- The `MemberIndexReady` handler builds its apply action and marshals it to the UI thread with
  `BeginInvoke` when `InvokeRequired` (guarded by `IsHandleCreated` and an
  `InvalidOperationException` catch).
- `LoadTextMembers` marshals to the owning form with `FindForm().BeginInvoke` when `InvokeRequired`.

### 4. Tests updated

- `Test-DqixModelThumbnails.ps1`, `Test-DqixModelViewportResize.ps1`,
  `scripts/Test-DqixModelAutoLoad.ps1`, `scripts/Test-DqixModelPreview.ps1`,
  `scripts/Test-DqixModelViewerControls.ps1`, `scripts/Test-DqixThumbnailTransparency.ps1`,
  `tests/registry.json`.
- New checks cover first-clip default (`DefaultClipIndex`, `ClipMaterialFrame`,
  `MaterialFrameCount`, raster version 9), concurrent prune (four threads against old cache
  directories), close while playing (click Play, close, assert closed and disposed within 5 s), and
  thumbnail transparency.
- `scripts/Test-DqixModelPreview.ps1` `CloneContext`: `$record.Resolve() | Select-Object *`
  enumerated `DqixRow` (it implements `IEnumerable<KeyValuePair<string, object>>`) into `Object[]`.
  The helper now copies the resolved pairs into a new `DqixRow`.

### 5. Cleanup

- Temporary trace lines were removed from `DqixTextureViewer.cs` before the commit.
- Deleted probe scripts: `scripts/Probe-Agent1Inventory.ps1`, `scripts/Probe-Agent1PruneRace.ps1`,
  `scripts/Probe-Agent1Thumbs.ps1`.
- No untracked probe, trace or log file is committed; all verification logs and harness scripts stay
  in `%TEMP%`.
- Test scratch `VIEWER_USER_DATA\model-preview-<guid>` left by the preview test in the prepared
  workspace copy was deleted.

## Verified

All checks below ran on Windows PowerShell 5.1 `-STA` on this PC. "Passed" means the suite exited 0
and reported its checks passed. Skipped checks are listed separately and are not counted as passed.
The controls, transparency, preview and fixed `Race237` runs used the same changed files that are in
the final commit (the rebase only dropped unrelated local commits, see Integration).

| Check | Result | Elapsed | Notes |
| --- | --- | --- | --- |
| `scripts/Test-DqixThumbnailTransparency.ps1` | Passed: 11 checks | 6 s | Final code. |
| Description quick check | Passed | n/a | Source grep: old rest-default/rest-thumbnail strings absent from `DqixModelPreview.cs`, `DqixTextureViewer.cs`, `DqixBrowserAdapter.cs`; 3 new clip-first descriptions present; preview suite asserts `clipBox.AccessibleDescription` contains `first animation clip is the default`. |
| `scripts/Test-DqixModelViewerControls.ps1` | Passed: 47 passed, 0 failed | 82 s | Final code. Close while playing: `wasAnimating=True closed=True elapsedMs=631`. Suite not in full gate list. |
| `scripts/Test-DqixModelPreview.ps1` (with prepared-workspace checkpoint) | Passed: 410 assertions | 153 s | Final code. 1 optional check SKIPPED: `no TEXTURE_EFFECTS model fixture for the opened-file check.` Skipped is not a pass. Suite not in full gate list. |
| `scripts/Test-DqixHelperDrift.ps1` | Passed: 68 checks | n/a | After `-EmitBaseline` update of `tests/workbench/helper-port-drift.json`. |
| `scripts/Test-DqixMonsterSemanticViews.ps1` with `DQIX_COMPILE_CACHE` set | Passed: 213 checks | n/a | Standalone check of the gate failure mode (see Defects). |
| Full gate `tests/Run-DqixFullGate.ps1` with `DQIX_COMPILE_CACHE` set | Passed: 141 passed, 0 failed, 12 skipped, 0 no-code (exit 0) | 900 s (15 min, 07:33:04-07:48:04; build 18.8 s) | Log `%TEMP%gent1-full-gate2.log`; output dir `%TEMP%gent1-gate-out2`; 153 suites. Skipped suites: 12 suites, all skipped for missing ROM-derived/optional fixtures or partial-pass output; none counted as pass (see Appendix B). |
| 237-row fresh-cache replay, fixed tree | Passed: 237/237 visible, 0 failed | 98 s total (index 43.6 s, batch 31.4 s) | See 237-row section. |
| 237-row fresh-cache replay, pre-fix baseline | 237/237 visible, 0 failed | 115 s total (index 43.5 s) | Did not reproduce on the idle machine; see 237-row section. |
| `Race237` shared-cache prune-pressure test (4 threads, 2 passes, 237 rows, 64 seeded stale dirs) | Fixed: 474 ok / 0 failed. Baseline: 346 ok / 128 failed. | fixed 212.9 s; baseline 96.7 s (index 54.5 s / 51.2 s) | Fixed: `RACE fixed2 attempts=474 ok=474 fail=0 rows=237 passes=2 workers=4`, wall 212.9 s. Baseline: `RACE baseline2 attempts=474 ok=346 fail=128`, wall 96.7 s; failures were cache race errors on the same 237 rows, for example row 2722 `Access to the path 's016f02.dae' is denied.`, row 2698 `Access to the path 'receipt.json' is denied.`, row 2757 `Access to the path 'beast_duki_01.png' is denied.`, row 1854 `Access to the path 'probe.bin' is denied.`, `Reparse-point path rejected`, and missing evicted directories. The fixed run is wall-clock slower because it finishes every conversion and serializes prune; no speedup is claimed. |
| Earlier prune race probe (4 workers, 178 candidates) | Before fix: 39 ok / 9 failed; after fix: 48 ok / 0 failed | n/a | Logs in `%TEMP%` (`agent1-prune-race.log`, `agent1-prune-race-after.log`). |

Additional suites in the gate that cover this work (`Test-DqixModelThumbnails.ps1`,
`Test-DqixModelViewportResize.ps1`, `scripts/Test-DqixModelAutoLoad.ps1`) passed in the full gate
above. Their individual results are in Appendix B.

## 237-row transient check (Agent 4 report `thumbnail-full-sweep-2026-12-27.md`, commit `c8ea1db`)

Agent 4's full clean-cache sweep of 8,804 rows reported 236 failures with
`Access to the path '<cache>\pending-<guid>' is denied` plus 1 converter timeout, all passing on one
retry (237 rows total), and 175 real failures (155 Empty geometry, 19 other, 1 blank).

How this was tested here:

1. Fresh-cache replay of all 237 failing row indices from `%TEMP%\agent1-transient237.txt` on the
   fixed tree with 8 workers, private fresh caches per worker, 102x94 thumbnails, on a copy of the
   prepared workspace. `INDEX 8804 fromCache=False in 43.6 s`; `BATCH rows=237 visible=237 null=0
   blank=0 exception=0 wallMs=31357.9`; all 237 rows are `visible`; the full first-chance trace has
   0 occurrences of `is denied`.
2. Same replay on the pre-fix baseline (`git archive HEAD` of the base tree, `%TEMP%\agent1-before-full`):
   237/237 visible, 0 failures (`wallMs` 37.0 s, total 115 s). This replay used per-worker caches
   with fewer than 48 entries per worker, so it did not drive the shared-cache prune race and did
   not reproduce the transient on this idle machine.
3. Shared-cache prune-pressure test on the 237 rows (`Race237`): one `DqixModelResources` instance,
   one fresh shared cache seeded with 64 stale directories (> 48-entry cap), 4 worker threads,
   2 passes over all 237 rows (474 attempts), calling `Load` for contexts with animations and
   `LoadThumbnail` otherwise (same branch as `RenderModelThumbnailCore`). Fixed: `RACE fixed2 attempts=474 ok=474 fail=0 rows=237 passes=2 workers=4`, wall 212.9 s. Baseline: `RACE baseline2 attempts=474 ok=346 fail=128`, wall 96.7 s; failures were cache race errors on the same 237 rows, for example row 2722 `Access to the path 's016f02.dae' is denied.`, row 2698 `Access to the path 'receipt.json' is denied.`, row 2757 `Access to the path 'beast_duki_01.png' is denied.`, row 1854 `Access to the path 'probe.bin' is denied.`, `Reparse-point path rejected`, and missing evicted directories. The fixed run is wall-clock slower because it finishes every conversion and serializes prune; no speedup is claimed.
4. Earlier shared-cache probe (4 workers, 178 candidate rows, seeded old directories): pre-fix
   9 failures out of 48 (for example `Access to the path 'probe.bin' is denied.`,
   `Reparse-point path rejected`, `Could not find a part of the path ...`); fixed 48/0. This is the
   reproduced prune race that the `cacheGate`/pins/recent-grace fix targets.
5. Direct Windows check: `Directory.Move(src, dst)` with any open file inside `src` throws
   `System.IO.IOException: Access to the path '<src>' is denied.` (a plain DELETE lock gives "The
   process cannot access the file ...", and an existing destination gives "Cannot create a file
   when that file already exists."). The Agent 4 message therefore matches a file handle held in
   `pending` at move time.

Conclusion: the fixed tree passes all 237 rows in a fresh-cache replay with 0 failures and 0 denied
errors, and in the shared-cache prune-pressure test (474/474 attempts, 0 failures). The pre-fix
baseline fails that same shared-cache test on these rows (346 ok / 128 failed, including
`Access to the path 's016f02.dae' is denied.`), while the plain isolated replay passed on both
trees because per-worker caches stayed below the 48-entry prune cap. The original 236
`pending`-access-denied errors were therefore not reproduced in the plain isolated replay, but the
same failure class is reproduced on the 237 rows under shared-cache pressure and removed by the
fix. A full 8,804-row clean-cache sweep rerun is still required to confirm zero occurrences
across the whole run.

## Measurements

| Item | Before | After |
| --- | --- | --- |
| Close while playing (controls suite) | User report: 70.6 s, window left open. Instrumented rerun on pre-fix code: `elapsedMs=22040`, `closed=False`, exception at `DqixTextBrowser`/`TextBrowser` in `DetachImages`. | `elapsedMs=631`, `closed=True`, `wasAnimating=True`; controls suite 47/47 in 82 s. |
| Thumbnail transparency suite | n/a | 11 checks in 6 s |
| Preview suite | n/a | 410 assertions in 153 s; 1 optional check skipped |
| 237-row replay (fixed) | Baseline replay: 237/237 in 115 s | 237/237 visible, 0 failures; index 43.6 s + batch 31.4 s, total 98 s |
| Prune race probe | 39 ok / 9 failed | 48 ok / 0 failed |
| `Race237` shared-cache test | 346 ok / 128 failed (474 attempts, 96.7 s) | 474 ok / 0 failed (474 attempts, 212.9 s) |
| Full gate (`153 suites`) | Pre-fix gate not run | Release build 18.8 s (SDK 10.0.405); gate total 900 s (15 min); 153 suites: 141 pass, 0 fail, 12 skip, 0 no-code; exit 0 |

No speedup is claimed for thumbnails from this change; the work adds clip-first thumbnail rendering
and cache pinning/prune serialization.

## Defects

Fixed in this commit:

- Thumbnail rest-pose default and missing animated-material transparency (clip-first recipe,
  raster-9).
- Close-while-playing hang (worker-thread `TextBrowser` handle and strict tile-gallery detach check).
- Shared-cache prune race (`Access to the path ... is denied`, reparse-path rejections, missing
  directories) under concurrent cache work.
- `Test-DqixModelPreview.ps1` `CloneContext` helper returned `Object[]` instead of a `DqixRow`.
- `Test-DqixHelperDrift.ps1` failed until `tests/workbench/helper-port-drift.json` was re-emitted for
  the reviewed helper changes.

Open or out of scope:

- `Test-DqixMonsterSemanticViews.ps1` fails when run without `DQIX_COMPILE_CACHE`: `CompileAll2.ps1`
  then compiles the product in memory (`Assembly.Location` is empty), and the suite's
  `A2BigPageThumbProbe` requires a non-empty `Location`. With `DQIX_COMPILE_CACHE` set the suite
  passes 213 checks. This is a pre-existing test/compile-cache interaction, not caused by this
  change; the full gate below was run with the compile cache set.
- 175 real failures from Agent 4's sweep remain: 155 Empty geometry, 19 other (12 self-intersecting
  concave quad, 4 converter no output, 3 invalid COLLADA), 1 blank (row 2375 `B01M63L5`).
- The full 8,804-row clean-cache sweep was not rerun here; only the 237-row replay and prune-pressure
  tests above were run.
- `Test-DqixPreviewBackground.ps1` in the gate skips its font-mask export cases because the font
  mask bank fixture (`scripts/UNPACKED/data/data/pack_lv5`) is not in this checkout.
- No ROM-dependent or manual GUI check was run. The prepared workspace copies were used read-only as
  inputs; prepared workspace contents were not committed.

## Remaining

- Agent 2: merge this branch into `release/v1.0-integration`; do not add files from the dropped
  local doc/equipment commits.
- Rerun the full 8,804-row clean-cache sweep on the merged release to confirm 0 transient
  `pending`-access-denied rows across the full run.
- Triage the 175 real thumbnail failures (155 Empty geometry, 19 other, 1 blank).
- Optional: run `Test-DqixModelPreview.ps1` with a `TEXTURE_EFFECTS` loose fixture so the skipped
  opened-file check runs.
- Optional: make `Test-DqixMonsterSemanticViews.ps1` independent of `DQIX_COMPILE_CACHE` (or document
  that the full gate requires the compile cache).

## Integration

- Base: `c9c1d842cb17d54d7303741587b3ae900a928140` (`c9c1d84`). Commit: branch tip, a direct child of
  `c9c1d84` (one commit). Push: fast-forward push of `work/agent1-equipment-item-naming-2026-12-26`
  to `gitlab-dqix` (no force); remote branch head equals local `git log -1` (checked with
  `git ls-remote` after push).
- The local pre-existing commit `53fd84a` carried a duplicate of the doc commit already at `c9c1d84`
  and `8a40524` ("Support tools and verified empty placeholders in the app", already in
  `release/v1.0-integration`). The final commit sits directly above `c9c1d84`; it does not contain
  `8a40524` changes.
- Files in the commit (14):
  - `src/DqixDesktop/DqixModelResources.cs`
  - `src/DqixDesktop/DqixTextureViewer.cs`
  - `src/DqixDesktop/Models/DqixModelPreview.cs`
  - `src/DqixDesktop/Models/DqixModelRaster.cs`
  - `src/DqixDesktop/Shell/DqixBrowserAdapter.cs`
  - `Test-DqixModelThumbnails.ps1`
  - `Test-DqixModelViewportResize.ps1`
  - `scripts/Test-DqixModelAutoLoad.ps1`
  - `scripts/Test-DqixModelPreview.ps1`
  - `scripts/Test-DqixModelViewerControls.ps1`
  - `scripts/Test-DqixThumbnailTransparency.ps1`
  - `tests/registry.json`
  - `tests/workbench/helper-port-drift.json`
  - `docs/workbench/thumbnail-clip-default-fix-2026-12-27.md`
- No ROM-derived data, prepared-workspace file, cache file, log or exe is staged. The full gate's
  standard Release build writes gitignored `src/DqixDesktop/bin/` outputs; they are not in the
  commit.
- No merge was done. No force-push was used.

## Next action

Agent 2 merges `work/agent1-equipment-item-naming-2026-12-26` and reruns the full 8,804-row
clean-cache sweep; then triage the 175 real failures.

## Blockers

None.

## Appendix A - 237-row and prune-race logs (in `%TEMP%`, not committed)

- `agent1-verify-after.log`, `agent1-verify/after/rows.csv` (fixed, 237/237 visible).
- `agent1-verify-before.log`, `agent1-verify/before/rows.csv` (baseline, 237/237 visible).
- `agent1-prune-race.log` (before: 39 ok / 9 failed), `agent1-prune-race-after.log` (after: 48 ok / 0 failed).
- ``agent1-race237-fixed.log` (fixed: 474 ok / 0 failed), `agent1-race237-baseline.log` (baseline: 346 ok / 128 failed)`.
- Harness scripts: `agent1-verify-rows.ps1`, `agent1-verify/Race237.cs`,
  `agent1-verify-race237.ps1`, `agent1-verify/FullSweepTrace.cs`.

## Appendix B - Full gate suite results

| # | Suite | Result | Exit |
| --- | --- | --- | --- |
| 1 | `Test-DqixKeyboardEditing.ps1` | pass | 0 |
| 2 | `Test-DqixResearchGuidance.ps1` | pass | 0 |
| 3 | `Test-DqixPreparationCleanup.ps1` | pass | 0 |
| 4 | `Test-DqixRomCheckpoint.ps1` | pass | 0 |
| 5 | `Test-DqixSymbols.ps1` | pass | 0 |
| 6 | `Test-DqixExportThroughput.ps1` | pass | 0 |
| 7 | `Test-DqixBundleReadiness.ps1` | pass | 0 |
| 8 | `Test-DqixViewerCheckpoint.ps1` | pass | 0 |
| 9 | `Test-DqixNavigationDpi.ps1` | pass | 0 |
| 10 | `Test-DqixAllFilesBrowser.ps1` | pass | 0 |
| 11 | `Test-DqixModelViewportResize.ps1` | pass | 0 |
| 12 | `Test-DqixMapAreaAutoSelect.ps1` | pass | 0 |
| 13 | `Test-DqixModelAutoLoad.ps1` | pass | 0 |
| 14 | `Test-DqixReleaseSafety.ps1` | pass | 0 |
| 15 | `Test-DqixEndToEndWorkflow.ps1` | pass | 0 |
| 16 | `Test-DqixModelThumbnails.ps1` | pass | 0 |
| 17 | `Test-DqixPreviewBackground.ps1` | skip | 0 |
| 18 | `Test-DqixViewerResearchSelection.ps1` | pass | 0 |
| 19 | `Test-DqixTextureLibrary.ps1` | pass | 0 |
| 20 | `Test-DqixPackagedStartup.ps1` | pass | 0 |
| 21 | `Test-DqixTextureMemberExport.ps1` | pass | 0 |
| 22 | `Test-DqixAllFilesPage.ps1` | pass | 0 |
| 23 | `Test-DqixDurableJson.ps1` | pass | 0 |
| 24 | `Test-DqixSecondPersonReviewPacket.ps1` | pass | 0 |
| 25 | `Test-DqixResourceAccess.ps1` | pass | 0 |
| 26 | `Test-DqixProjectReconnect.ps1` | pass | 0 |
| 27 | `Test-DqixFontMasks.ps1` | pass | 0 |
| 28 | `Test-DqixDarkMode.ps1` | pass | 0 |
| 29 | `Test-DqixExportMenu.ps1` | pass | 0 |
| 30 | `Test-DqixRomSymbols.ps1` | pass | 0 |
| 31 | `Test-DqixSchemaMigration.ps1` | pass | 0 |
| 32 | `Test-DqixSymbolNativeAudit.ps1` | skip | 0 |
| 33 | `Test-DqixExternalDriveSimulation.ps1` | pass | 0 |
| 34 | `Test-DqixLockConcurrency.ps1` | pass | 0 |
| 35 | `Test-DqixExportDestination.ps1` | pass | 0 |
| 36 | `Test-DqixOptionalFonts.ps1` | skip | 0 |
| 37 | `Test-DqixSpriteIdentity.ps1` | pass | 0 |
| 38 | `Test-DqixViewerShellBinding.ps1` | pass | 0 |
| 39 | `Test-DqixModelValidation.ps1` | pass | 0 |
| 40 | `Test-DqixExternalPathBundle.ps1` | pass | 0 |
| 41 | `Test-DqixTextureGapAnalysis.ps1` | pass | 0 |
| 42 | `Test-DqixResearchReviewCorrections.ps1` | pass | 0 |
| 43 | `Test-DqixHelperDrift.ps1` | pass | 0 |
| 44 | `Test-DqixGameplayData.ps1` | pass | 0 |
| 45 | `Test-DqixMonsterSemanticViews.ps1` | pass | 0 |
| 46 | `Test-DqixSemanticIndex.ps1` | pass | 0 |
| 47 | `Test-DqixFontSealedExport.ps1` | skip | 0 |
| 48 | `Test-DqixSdatSampleDecode.ps1` | pass | 0 |
| 49 | `Test-DqixSseqRender.ps1` | pass | 0 |
| 50 | `Test-DqixMapGeometryContract.ps1` | skip | 0 |
| 51 | `Test-DqixNsbcaClipExport.ps1` | pass | 0 |
| 52 | `Test-DqixPackageMemberExtract.ps1` | pass | 0 |
| 53 | `Test-DqixPackageExport.ps1` | pass | 0 |
| 54 | `Test-DqixWorkers.ps1` | pass | 0 |
| 55 | `Test-DqixGltfExternalTexture.ps1` | pass | 0 |
| 56 | `Test-DqixLzDecompressor.ps1` | pass | 0 |
| 57 | `Test-DqixManagedImport.ps1` | pass | 0 |
| 58 | `Test-DqixPreparationContracts.ps1` | pass | 0 |
| 59 | `Test-DqixReproducibility.ps1` | pass | 0 |
| 60 | `Test-DqixPreparationIncremental.ps1` | pass | 0 |
| 61 | `Test-DqixResourceIncremental.ps1` | pass | 0 |
| 62 | `Test-DqixStageWiringLibrary.ps1` | pass | 0 |
| 63 | `Test-DqixStageWiringTextures.ps1` | pass | 0 |
| 64 | `Test-DqixStageWiringTwoD.ps1` | pass | 0 |
| 65 | `Test-DqixStageWiringCandidates.ps1` | pass | 0 |
| 66 | `Test-DqixPreparationRecovery.ps1` | pass | 0 |
| 67 | `Test-DqixGp2Extractor.ps1` | pass | 0 |
| 68 | `Test-DqixGpcVerifier.ps1` | skip | 0 |
| 69 | `Test-DqixAudioBrowser.ps1` | pass | 0 |
| 70 | `Test-DqixAudioWavPlayback.ps1` | pass | 0 |
| 71 | `Test-DqixCoverageBaseline.ps1` | pass | 0 |
| 72 | `Test-DqixAssetCoverageContracts.ps1` | pass | 0 |
| 73 | `Test-DqixBrowserShellModel.ps1` | pass | 0 |
| 74 | `Test-DqixPlayerAnimationSampler.ps1` | pass | 0 |
| 75 | `Test-DqixAssetCapabilityAdapter.ps1` | pass | 0 |
| 76 | `Test-DqixAssetCapabilityShellBinding.ps1` | pass | 0 |
| 77 | `Test-DqixAssetCoverageMatrix.ps1` | pass | 0 |
| 78 | `Test-DqixGraphicsAdmission.ps1` | pass | 0 |
| 79 | `Test-DqixAssetCoverageSchemas.ps1` | pass | 0 |
| 80 | `Test-DqixCandidateContext.ps1` | pass | 0 |
| 81 | `Test-DqixCandidatePerformanceContract.ps1` | pass | 0 |
| 82 | `Test-DqixDecompReference.ps1` | pass | 0 |
| 83 | `Test-DqixDecompUpstreamFormats.ps1` | pass | 0 |
| 84 | `Test-DqixDependenciesDefaults.ps1` | pass | 0 |
| 85 | `Test-DqixDiagnostics.ps1` | pass | 0 |
| 86 | `Test-DqixEquipmentInventoryJson.ps1` | pass | 0 |
| 87 | `Test-DqixEquipmentInventoryModel.ps1` | pass | 0 |
| 88 | `Test-DqixExplicitMeshProvider.ps1` | pass | 0 |
| 89 | `Test-DqixLanguageEvidence.ps1` | pass | 0 |
| 90 | `Test-DqixLibraryPipeline.ps1` | pass | 0 |
| 91 | `Test-DqixMonsterAnimationSweep.ps1` | pass | 0 |
| 92 | `Test-DqixMonsterNamingPilot.ps1` | pass | 0 |
| 93 | `Test-DqixMonsterRelationshipProvider.ps1` | pass | 0 |
| 94 | `Test-DqixObg.ps1` | skip | 0 |
| 95 | `Test-DqixOverlayEvidence.ps1` | skip | 0 |
| 96 | `Test-DqixPlayerAnimationCapture.ps1` | pass | 0 |
| 97 | `Test-DqixPlayerCompatibilityReport.ps1` | pass | 0 |
| 98 | `Test-DqixPlayerModelContextResolver.ps1` | pass | 0 |
| 99 | `Test-DqixPlayerPreviewComposition.ps1` | pass | 0 |
| 100 | `Test-DqixPlayerPreviewIntegratedContract.ps1` | pass | 0 |
| 101 | `Test-DqixPlayerPreviewRealSample.ps1` | skip | 0 |
| 102 | `Test-DqixPlayerPreviewRenderAdapter.ps1` | pass | 0 |
| 103 | `Test-DqixPlayerPreviewRenderService.ps1` | pass | 0 |
| 104 | `Test-DqixPlayerPreviewSamplesWorkspace.ps1` | pass | 0 |
| 105 | `Test-DqixPlayerPreviewSession.ps1` | pass | 0 |
| 106 | `Test-DqixPlayerPreviewUiContract.ps1` | pass | 0 |
| 107 | `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | skip | 0 |
| 108 | `Test-DqixPlayerStage0Assembly.ps1` | pass | 0 |
| 109 | `Test-DqixPreparationCache.ps1` | pass | 0 |
| 110 | `Test-DqixRelocationSimulation.ps1` | pass | 0 |
| 111 | `Test-DqixRepairRestorePathLength.ps1` | pass | 0 |
| 112 | `Test-DqixResearchStore.ps1` | pass | 0 |
| 113 | `Test-DqixResearchWindow.ps1` | pass | 0 |
| 114 | `Test-DqixResearchWorkflow.ps1` | pass | 0 |
| 115 | `Test-DqixSkeletonAttachmentPromotion.ps1` | pass | 0 |
| 116 | `Test-DqixRawNitroNames.ps1` | pass | 0 |
| 117 | `Test-DqixTextureCoverage.ps1` | skip | 0 |
| 118 | `Test-DqixTextureEvidence.ps1` | skip | 0 |
| 119 | `Test-DqixTransactionPathBudget.ps1` | pass | 0 |
| 120 | `Test-DqixVerifiedLeaf.ps1` | pass | 0 |
| 121 | `Test-DqixWorkbenchIntegration.ps1` | pass | 0 |
| 122 | `Test-DqixNarc.ps1` | pass | 0 |
| 123 | `Test-DqixTextureExportIdentity.ps1` | pass | 0 |
| 124 | `Test-DqixOwnerBundle.ps1` | pass | 0 |
| 125 | `Test-DqixOwnerBundleCollection.ps1` | pass | 0 |
| 126 | `Test-DqixRomInventoryReconciliation.ps1` | pass | 0 |
| 127 | `Test-DqixArchiveMemberReconciliation.ps1` | pass | 0 |
| 128 | `Test-DqixSoundInventoryEvidence.ps1` | pass | 0 |
| 129 | `Test-DqixModelInventoryEvidence.ps1` | pass | 0 |
| 130 | `Test-DqixAreaResourceInventory.ps1` | pass | 0 |
| 131 | `Test-DqixGraphicsFidelityInventory.ps1` | pass | 0 |
| 132 | `Test-DqixExtensionBreakdown.ps1` | pass | 0 |
| 133 | `Test-DqixUnknownQueue.ps1` | pass | 0 |
| 134 | `Test-DqixValidationProcess.ps1` | pass | 0 |
| 135 | `Test-DqixFileOwnership.ps1` | pass | 0 |
| 136 | `Test-DqixBuildIdentity.ps1` | pass | 0 |
| 137 | `Test-DqixRowOwnership.ps1` | pass | 0 |
| 138 | `Test-DqixPreviewExportGuards.ps1` | pass | 0 |
| 139 | `Test-DqixPreviewExport.ps1` | pass | 0 |
| 140 | `Test-DqixAnimatedExport.ps1` | pass | 0 |
| 141 | `Test-DqixViewerStartup.ps1` | pass | 0 |
| 142 | `Test-DqixProtectedInputs.ps1` | pass | 0 |
| 143 | `Test-DqixPreviewTiming.ps1` | pass | 0 |
| 144 | `Test-DqixModelGeometryPreview.ps1` | pass | 0 |
| 145 | `Test-DqixValidationSnapshot.ps1` | pass | 0 |
| 146 | `Test-DqixTextureRoundTrip.ps1` | pass | 0 |
| 147 | `Test-DqixAreaScenes.ps1` | pass | 0 |
| 148 | `Test-DqixResourcePackages.ps1` | pass | 0 |
| 149 | `Test-DqixUniversalInventory.ps1` | pass | 0 |
| 150 | `tests/audio/Test-DqixSoundEffectAudit.ps1` | pass | 0 |
| 151 | `Test-DqixDataTableExport.ps1` | pass | 0 |
| 152 | `Test-DqixTestOutputHygiene.ps1` | pass | 0 |
| 153 | `Test-DqixTestRegistry.ps1` | pass | 0 |

Skip details (gate logs these as skip, not pass):

- `Test-DqixPreviewBackground.ps1`: SKIP SKIP Preview background font export: font mask bank in C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\UNPACKED\data\data\pack_lv5 is not in this checkout. The four font-mask ex...
- `Test-DqixSymbolNativeAudit.ps1`: SKIP this machine has no ROM (`scripts\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`); the three native certificate cases did not run.
- `Test-DqixOptionalFonts.ps1`: SKIP 21 optional-font assertions passed; 2 skipped because private FONT_MASK_LIBRARY is absent from this bundle: C:\Users\johnn\AppData\Local\Temp\opencode\fs-539451
- `Test-DqixFontSealedExport.ps1`: SKIP SKIP this checkout has no ROM-prepared font data (C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\FONT_MASK_LIBRARY; C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\UNPACKE...
- `Test-DqixMapGeometryContract.ps1`: SKIP: map geometry and map scene export need ROM-prepared map assets; the synthetic guard checks passed (26 checks).
- `Test-DqixGpcVerifier.ps1`: SKIP SKIP GPC verifier real files: C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\UNPACKED\data\data\effect\ev99_liner.gp1 is not in this checkout. The packed GP1, real GPC2 and cor...
- `Test-DqixObg.ps1`: SKIP Obg research corpus validation: proof CSV `scriptsegional-map-evidence\obg-source-layout-proof.csv` is missing; the synthetic OBG checks ran.
- `Test-DqixOverlayEvidence.ps1`: SKIP SKIP Overlay evidence: C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\UNPACKED\y9.bin is not in this checkout. The real overlay and runtime-evidence cases did not run.
- `Test-DqixPlayerPreviewRealSample.ps1`: SKIP SKIP the real player-model sample bundle is not in this checkout (C:\Users\johnn\Desktop\dqix-wt\agent1-review\DQIX_DATA\evidence\player-model-samples-full-v2\manifest.json). It is b...
- `Test-DqixPlayerPreviewWorkspaceInventory.ps1`: SKIP SKIP the equipment inventory index is not in this checkout (C:\Users\johnn\Desktop\dqix-wt\agent1-review\DQIX_DATA\evidence\index\equipment-inventory-index.json). It is built from th...
- `Test-DqixTextureCoverage.ps1`: SKIP SKIP Texture coverage: fixture missing: C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd. Prepared build(s) present: . That...
- `Test-DqixTextureEvidence.ps1`: SKIP SKIP Texture evidence: C:\Users\johnn\Desktop\dqix-wt\agent1-review\scripts\UNPACKED\data\data\ani\arrow0.spr is not in this checkout. The native SPR and wide-SPR cases did not run.
