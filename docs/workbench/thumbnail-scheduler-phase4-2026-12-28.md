# Shared thumbnail scheduler — Phase 4 (Agent 3)

Date: 2026-12-28
Branch: `work/agent3-thumbnail-scheduler-2026-12-28`
Base: `release/v1.0-integration` @ `92ac862ec78b7081ccf41cfac9dd19411b091e11`
Status: implemented on this branch; provisional contract/cache bridges must be removed on merge.

## Scope

This branch adds the Phase 4 shared thumbnail scheduler and moves the model browser to it.

- `src/DqixDesktop/Models/DqixThumbnailScheduler.cs` (new): one app-wide scheduler, bounded
  queue (`MaxQueued = 512`), five priorities, dedupe by master key, multi-subscriber sharing,
  reprioritization, pause/resume, clear-queued, bounded graceful shutdown, and a ref-counted
  workspace host lease (`DqixThumbnailSchedulerHost.Acquire`).
- `src/DqixDesktop/Models/DqixModelPreview.cs`: model-browser thumbnail requests now go through
  one scheduler lease per browser; selected row/tile, painted viewport rows/tiles, bounded
  nearby prefetch, current-filter background prewarm and unvisited idle work use the priority
  levels. UI completions are coalesced through one `BeginInvoke(FlushThumbnailUi)`; scroll,
  filter, page, size and navigation actions reprioritize or cancel queued work; completed
  masters survive those actions in the persistent master store.
- `tests/agent3/Test-DqixThumbnailScheduler.ps1` (new, gate suite, 33 checks): defaults and
  configuration, priority order and FIFO, reprioritization, coalescing, cache-first lookup,
  cancel, failure/unavailable records, fingerprint retry, bounded queue drop order, bounded
  shutdown and the host lease.
- `Test-DqixModelThumbnails.ps1` and `Test-DqixModelViewportResize.ps1` updated for the cutover.
- Registration updated in `scripts/CompileAll2.ps1`, `scripts/DqixHostCompile.ps1`,
  `scripts/DqixPreparationStages.ps1`, `scripts/Initialize-DqixSymbolsHelpers.ps1`,
  `scripts/Initialize-DqixViewerStartup.ps1`, `scripts/Invoke-DqixModelValidation.ps1`,
  `scripts/Test-DqixPublicReadiness.ps1` (155 total/143 passed pins), `tests/registry.json`,
  `data/dqix-release-files.json`, `data/dqix-file-owners.json`,
  `src/DqixDesktop/Preparation/ApplicationFiles.cs`, and the helper lists in the focused test
  scripts that name `DqixModelPreview.cs`.

## Extensions to the 2026-12-27 contract

The contract in `docs/workbench/thumbnail-shared-interfaces-2026-12-27.md` is kept. Three
small extensions are added and must be kept (or replaced by an equivalent) when the owned
files land:

1. `DqixThumbnailPriority.Idle = -1`: the four contract values stay unchanged
   (`Background = 0`, `Prefetch = 1`, `Visible = 2`, `Selected = 3`). `Idle` gives the
   directive's fifth level (unvisited assets during idle time) its own lowest level.
2. `DqixThumbnailSchedulerHost.Acquire(workspace, generator, maxWorkers)` and
   `DqixThumbnailSchedulerLease`: ref-counted lease per workspace. The lease exposes
   `Scheduler` and `Cache`; the last `Release()` shuts the scheduler down and disposes the
   cache and generator. The model browser owns one lease and all browser thumbnails share it.
3. `DqixThumbnailScheduler.ConfiguredMaxWorkers()`: resolves `DQIX_THUMBNAIL_WORKERS`
   when it is an integer in `1..8`, else `DefaultMaxWorkers`.

The browser wiring also keeps the existing renderer fallback path. The normal path uses
`DqixThumbnailGenerator(resources)`; the browser test hook `prewarmRenderer` still works and
its result is normalized to a 256x256 master before caching.

## Provisional bridges (must be deleted when Agent 1 and Agent 2 land)

At the Phase 4 base `92ac862`, Agent 1's identity/generator files and Agent 2's cache/store
files do not exist. This branch therefore adds two temporary files that implement the shared
contract signatures:

- `src/DqixDesktop/Models/DqixThumbnailContractProvisional.cs`: contract types
  (`DqixThumbnailContract`, `DqixThumbnailPoseChoice`, `DqixThumbnailRenderOptions`,
  `DqixThumbnailResolvedPose`, `DqixThumbnailIdentity`, `DqixThumbnailKey`,
  `DqixThumbnailRequest`, `DqixThumbnailResult`, generator result/fallback enums) plus the
  converter-only `DqixThumbnailGenerator(DqixModelResources)` that runs the existing proven
  converter/pose path moved out of `DqixModelPreview` at the 256x256 master size.
- `src/DqixDesktop/Models/DqixThumbnailCacheProvisional.cs`: `DqixThumbnailDerivative.FitExact`,
  `DqixThumbnailMasterStore` (workspace `VIEWER_USER_DATA/thumbnail-master-v1`, `index-v1.json`,
  `masters/<2hex>/<key>.png`, 2 MiB PNG cap, atomic writes, JavaScriptSerializer index, batched
  flush, LRU maintenance, unavailable records), and `DqixThumbnailCache` (memory master 64 /
  display 512, identity/fingerprint validation, `Lookup`, `PutMaster`, `MarkUnavailable`,
  `IsUnavailable`, `MasterCount`, `MasterDiskBytes`).

**Integration warning:** release `v1.0-integration` is now at `402d4130` and already contains
Agent 2's real cache (`8895a58`, files `DqixThumbnailCache.cs` and
`DqixThumbnailMasterStore.cs`). Do not merge `402d4130` with both cache implementations kept:
delete `DqixThumbnailCacheProvisional.cs` and use Agent 2's files. Delete
`DqixThumbnailContractProvisional.cs` and use Agent 1's `DqixThumbnailIdentity.cs` and
`DqixThumbnailGenerator.cs` when that branch lands; reconcile the duplicate request/result
and `Idle`/host extensions at that point. The converter-only generator path in the provisional
file is the fallback reference for that reconciliation.

One persistence bug was found and fixed in the provisional cache during measurement:
`JavaScriptSerializer.Deserialize<Dictionary<string, object>>` returns `ArrayList` for JSON
arrays, not `object[]`; the index loader only accepted `object[]`, so a reopened store loaded
zero entries. The loader now accepts `IEnumerable` (excluding strings). Agent 2's real store
replaces this file; keep a reopen test in the scheduler/cache suite either way.

## Benchmark

**Machine:** Intel(R) Core(TM) i7-9750H CPU @ 2.60 GHz, 12 logical CPUs, Windows, shared desktop
session. No exe was built for the measurement.

**Prepared workspace:** `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`
(read-only use; the existing `Cache/ModelIndex/3c193e...idx` was read through the private index
reader and was not rewritten; all benchmark cache/master roots were temporary under
`VIEWER_USER_DATA/bench-*` and were deleted afterwards).

**Library and index:** real `DqixViewerLibrary` from `StartupService.Open` on the prepared
checkpoint (16,026 catalog assets, 21,042 occurrences), real `DqixModelOptions`
(`CodeDirectory` = this worktree, converter = workspace
`Runtime/tools/apicula-latest-windows/apicula.exe`), and all 8,804 model contexts from the
saved index with their real occurrence-record groups. This is the same library/index setup
Agent 4 used for the 402d4130 sample render.

**Generator:** real `DqixThumbnailGenerator(resources)` with the verified converter; no stub
generator. Before timing, four non-sample contexts were probed with a fresh cache and master
root and checked for non-background pixels:

| Probe model | Source | ms (cold) | Master | Visible pixels |
|---|---|---:|---|---:|
| `TEXTURE_EXPORT:a061404` | `data\map\B01M05.amdj > B01M0500.nsbmd > decoded.nsbmd` | 8173 | 256x256 | 4868 |
| `TEXTURE_EXPORT:a061405` | `data\map\B01M05.amdj > B01M05L1.nsbmd > decoded.nsbmd` | 431 | 256x256 | 3519 |
| `TEXTURE_EXPORT:a061407` | `data\map\B01M05.amdj > B01M05L2.nsbmd > decoded.nsbmd` | 415 | 256x256 | 15289 |
| `TEXTURE_EXPORT:a061408` | `data\map\B01M05.amdj > B01M05L3.nsbmd > decoded.nsbmd` | 347 | 256x256 | 5132 |

**Fixed sample:** 160 rows from the 8,804-context index at context index
`floor(i * 8804 / 160)` for `i = 0..159` (the same systematic sample). All requests asked for
44x44 display thumbnails at `Background` priority. Cold passes used a fresh private model
cache and fresh master store; warm passes reopened the same cache/store. Results: 157 visible
(`Ready` with a 44x44 bitmap), 3 `Unavailable` (`EmptyGeometry`:
`TEXTURE_EXPORT:a008609`, `TEXTURE_EXPORT:a022958`, `TEXTURE_EXPORT:a031813`), 0 failed,
0 cancelled. Warm passes served all 160 results from the master cache (157 images resized
from master + 3 unavailable records).

**Measurement run (2026-12-28, sequential in one harness process, temp harness deleted after
the run):**

| Metric | 4 workers | 6 workers |
|---|---:|---:|
| Cold wall time (160 rows) | 61,306 ms | 63,713 ms |
| Cold wall ms/row | 383.2 | 398.2 |
| Cold rows/s | 2.61 | 2.51 |
| Cold time to first visible thumbnail | 682 ms | 558 ms |
| Cold time to first 10 visible | 1,978 ms | 1,894 ms |
| Cold per-call mean / p50 / p95 | 1494 / 1525 / 2417 ms | 2338 / 2312 / 4127 ms |
| Cold master count / bytes | 157 / 1,191,130 B | 157 / 1,191,130 B |
| Warm wall time (160 rows) | 806 ms | 1,025 ms |
| Warm wall ms/row | 5.0 | 6.4 |
| Warm rows/s | 198.45 | 156.03 |
| Warm time to first visible | 7 ms | 5 ms |
| Warm per-call mean / p50 / p95 | 4.9 / 4.8 / 6.6 ms | 6.1 / 6.0 / 8.3 ms |
| Warm master-cache results | 160/160 | 160/160 |

**Responsiveness (UI-loop heartbeat via `Application.DoEvents` + 5 ms sleep, and a
`Selected` 44x44 request submitted while the full 160-row background pass runs):**

| Metric | 4 workers | 6 workers | Idle baseline |
|---|---:|---:|---:|
| Background pass wall time | 65,596 ms | 65,046 ms | n/a |
| Background ready rows | 157/160 | 157/160 | n/a |
| Selected request latency under background | 1,123.2 ms (`Ready`) | 1,209.5 ms (`Ready`) | 311.1 ms cold / 1.3 ms warm |
| Heartbeat median | 15.55 ms | 15.56 ms | 15.55 ms |
| Heartbeat p95 | 16.47 ms | 16.50 ms | 16.24 ms |
| Heartbeat max gap | 94.68 ms | 196.49 ms | 16.62 ms |

**Recommended default: 4 workers.** On the target i7-9750H, 6 workers did not reduce cold
wall time (63.7 s vs 61.3 s; 398 vs 383 ms/row) and gave slower warm cache serving (6.4 vs
5.0 ms/row), higher selected-request latency under background load (1,210 vs 1,123 ms), and
more than twice the worst heartbeat gap (196 vs 95 ms). The shared desktop was also busy
during the run, so the two worker counts were compared back-to-back in one process to keep
conditions as close as possible; no speedup against another build is claimed. `DefaultMaxWorkers`
stays 4; `DQIX_THUMBNAIL_WORKERS` (1..8) remains the runtime override. Both 4 and 6 worker
cold passes produced the same 157 visible / 3 unavailable rows.

## Test results

- `tests/agent3/Test-DqixThumbnailScheduler.ps1`: 33 checks, PASS.
- `Test-DqixModelThumbnails.ps1`: 202 checks, PASS (updated for the scheduler cutover).
- `Test-DqixModelViewportResize.ps1`, `Test-DqixModelAutoLoad.ps1` (306 checks),
  `Test-DqixDarkMode.ps1`, `Test-DqixModelValidation.ps1` (19 checks),
  `Test-DqixFileOwnership.ps1` (311 checks), `Test-DqixThumbnailTransparency.ps1` (13 checks),
  `Test-DqixTestRegistry.ps1` (3,397 checks; 300 scripts, 155 gate suites): PASS.
- Full local ROM-free gate (`scripts/Test-DqixPublicReadiness.ps1`, isolated output root and
  compile cache): 155 suites total, 143 passed, 12 skipped (all on the explicit allowlist),
  0 failed, policy `PASS`, exit 0. The gate logs the 12 allowlisted skips; no suite is counted
  as passed when it skipped. Total suite count is 155 (154 before this branch plus
  `tests/agent3/Test-DqixThumbnailScheduler.ps1`). Downstream audit pins that still say 153
  or 154 must be updated to 155 total / 143 passed / 12 skipped in the integration/audit
  branches.

Skipped suites (allowlisted, unchanged from the pre-branch baseline): Test-DqixPreviewBackground,
Test-DqixSymbolNativeAudit, Test-DqixOptionalFonts, Test-DqixFontSealedExport,
Test-DqixMapGeometryContract, Test-DqixGpcVerifier, Test-DqixObg, Test-DqixOverlayEvidence,
Test-DqixPlayerPreviewRealSample, Test-DqixPlayerPreviewWorkspaceInventory,
Test-DqixTextureCoverage, Test-DqixTextureEvidence.

## Known outdated non-gate suite

`scripts/Test-DqixThumbnailShutdown.ps1` is not in the gate (not a suite in `tests/registry.json`
gate list) and still reflects the removed per-browser thumbnail stores: it reads fields
`listThumbs`, `gridThumbs` and `thumbCache` on `DqixModelBrowser`. Those fields were removed
by the scheduler cutover. It was not adapted on this branch. Shutdown and lease behavior is
covered by `tests/agent3/Test-DqixThumbnailScheduler.ps1` sections 9 and 10 (bounded shutdown
wait and host lease release/shutdown). Update or retire the old script when wiring the final
shutdown coverage.

## Limits

- Measurements come from a temporary harness that called the real library, index reader,
  converter generator, scheduler and provisional cache; it did not open the GUI window. UI
  responsiveness is represented by an STA message-loop heartbeat and completion callbacks on
  the UI loop, not by interactive clicks.
- The benchmark used the converter-only provisional generator. Agent 1's native generator
  and Agent 2's real cache will change absolute timings; rerun the same fixed sample after
  merging those files.
- No ROM was read or written by this work. All prepared-workspace writes were temporary
  benchmark roots under `VIEWER_USER_DATA`, deleted after the run; the existing model index
  and prepared workspace content were left unchanged.
