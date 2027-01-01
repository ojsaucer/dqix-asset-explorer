# Model gaps: cold thumbnails, cold open, warm-index race (2027-01-01)

Branch: `work/agent4-model-timing-2027-01-01` (off prior timing piece `9c51bd7`).

No product source (`src/`) was changed. Added files: the gaps probe
`tests/agent4/DqixModelGapsProbe/` and the driver `scripts/Measure-DqixModelGaps.ps1`.
No `Test-Dqix*.ps1` script was added, so there is no registry or gate change.
All measurements ran on scratch copies of the real prepared workspace on `J:`; the scratch copies
were deleted after this note. The evidence stays under `J:\dqix-model-gaps-2027-01-01\`.

The probe has four modes: `thumbnail`, `coldopen`, `leak`, `race`. It drives the real app classes
offscreen with 2 ms polling and `Application.DoEvents()`. It does not show a visible window.

## 1. Cold thumbnail generation (20 models, empty thumbnail cache)

Fixture: scratch copy of the real prepared workspace with `VIEWER_USER_DATA/thumbnail-master-v1`
emptied (0 files), `model-cache` kept (327 files), and one saved `Cache/ModelIndex/*.idx` present.

Important caveat: the app rejected the retained index and rebuilt it in 72.4 s before thumbnail
generation (`thumbnailIndex.fromCache=false`, 8,804 contexts). The per-thumbnail wall times below
are cold generation times after that rebuild. They do not prove that the saved index was reused.
See Defect 2.

All 20 targets returned `Ready`, generator `Native`, fallback `None`, and a visible master. Total
time for the 20 sequential requests was 38,527.6 ms. p95 uses nearest-rank `ceil(0.95*n)` over
successful thumbnails.

| Metric | Value |
|---|---:|
| n / Ready / Failed | 20 / 20 / 0 |
| min | 238.1 ms |
| median | 927.4 ms |
| p95 | 7,031.9 ms |
| max | 7,117.5 ms |
| mean | 1,909.0 ms |
| over 500 ms target | 15 / 20 |

| Class | Entity | Model code | Wall ms | Over 0.5 s |
|---|---|---|---:|---|
| small | monster:0001 | z000a | 7,117.5 | yes |
| small | monster:0002 | z000b | 425.1 | no |
| small | monster:0003 | z000c | 413.7 | no |
| small | monster:0116 | z006a | 238.1 | no |
| small | monster:0179 | z012a | 444.6 | no |
| mid | monster:0007 | z011a | 2,579.7 | yes |
| mid | monster:0127 | z045b | 2,402.3 | yes |
| mid | monster:0263 | z084b | 760.2 | yes |
| mid | monster:0307 | b010a | 1,588.8 | yes |
| mid | monster:0308 | b011a | 829.0 | yes |
| large | monster:0301 | b004a | 931.3 | yes |
| large | monster:0302 | b005a | 957.9 | yes |
| large | monster:0310 | b013a | 583.9 | yes |
| large | monster:0317 | b020a | 923.4 | yes |
| large | monster:0320 | b023a | 915.0 | yes |
| shared-variant | monster:0614 | b104a | 1,883.9 | yes |
| shared-variant | monster:0769 | b112a | 2,060.1 | yes |
| shared-variant | monster:0654 | b111a | 5,707.6 | yes |
| shared-variant | monster:0621 | b105a | 7,031.9 | yes |
| shared-variant | monster:0602 | b101a | 386.8 | no |

Outliers: `monster:0001` 7,117.5 ms (generator 4,616.1 ms), `monster:0621` 7,031.9 ms,
`monster:0654` 5,707.6 ms, `monster:0007` 2,579.7 ms, `monster:0127` 2,402.3 ms. Cache state:
thumbnail cache 0 files before, 21 after (20 masters + index); model index 1 file before and after;
model cache 327 files.

Evidence: `J:\dqix-model-gaps-2027-01-01\thumbnails\`.

## 2. Cold open with saved index and cold model cache

Fixture: second scratch copy of the same prepared workspace. Before open: saved model index 1 file,
`model-cache` absent (0 files), thumbnail cache 0 files. After open: index 1 file, model-cache 14
files, thumbnail cache 5 files.

Important caveat: this was **not** a warm-index reuse run. The app rejected the saved index and
rebuilt it in 30.2 s inside the open (`indexSource=rebuilt`, `indexFromCache=false`, 8,804 contexts).
So the measurement separates the index build time from app startup and model conversion, but the
index build still happened inside the cold open because of Defect 2.

| Stage | Value |
|---|---:|
| App setup (`AppBuilder.SetupWithoutStarting`) | 1,710.1 ms |
| View model ready | 40,670.0 ms |
| `StartupService.Open` | 14,887.1 ms |
| Browser first seen | 61,744.5 ms |
| Index ready first seen | 94,058.7 ms |
| Index build (rebuilt, not cache) | 30,233.1 ms |
| Model index context count | 8,804 |
| Index ready to first valid GPU frame | 8,799.7 ms |
| Model load work | 3,837.4 ms |
| GPU pipeline | 37.4 ms |
| **Open to first valid GPU frame** | **102,858.4 ms (102.86 s)** |

Startup timings inside `StartupService.Open`: checkpoint 330.4 ms, catalog 4,110.7 ms, library
7,064.6 ms, area manifest 2,897.7 ms, model options 146.9 ms, maps 14.7 ms, font bind 322.2 ms.

Initial selection: `monster:0004` dracky, `z007a`, viewport backend GPU, reason "GPU selected:
animated model preview (130 triangles, 2 parts)", 130 triangles, 2 parts, 9 joints, 2 textures,
4 attached animations, 4 clips, cache miss, no index-ready recovery used. GPU status:
`opengl: OpenGL 4.6.0 NVIDIA 591.59 | GLSL 4.60 NVIDIA | vendor NVIDIA Corporation | renderer
NVIDIA GeForce RTX 2060/PCIe/SSE2 | GPU drew ...`. The report's `gpuContextCreateMs` and
`surfaceConversionMs` fields read 0; the GPU status and rendered frame show the GPU path actually
drew.

Compare the prior single cold sample (`J:\dqix-model-timing-2027-01-01\real-run\`): prior
open-to-first-frame 130,849.5 ms, view model ready 47,024.9 ms, app setup 2,933.5 ms. That sample
had no model index and built it; this sample had a saved index that was rejected and rebuilt. Two
different single samples are not a trend.

Evidence: `J:\dqix-model-gaps-2027-01-01\coldopen\`.

## Defects

### Defect 1 — warm-index race drops the index-ready completion

Minimal reproduction:

1. Start with a workspace whose saved model index loads from cache. The synthetic fixture
   `race-ws` was warmed and the saved index read from cache in 0.0356 s
   (`notes/race-index-check/report.json`, `fromCache=true`).
2. Launch the app offscreen with `--category monsters --select monster:9002 --tab Preview` on
   `race-ws`, fresh preferences (the probe's `race` mode).
3. `MonsterWorkflowNativeHost.SelectMonsterEntity` runs while `_modelBrowser.IndexReady` is still
   false. The flow log records `monster-selection ... rendererIndexReady=False`.
4. The index worker publishes the finished index on the worker thread:
   `DqixModelPreview.cs:2805` sets `index = ready; indexFailed = false; IsBusy = false;`.
   The completion UI action is posted after that at `DqixModelPreview.cs:2807-2817`.
5. While the index is already non-null and `IsBusy` is false, `Activate` takes
   `else if (index != null && !IsBusy && CurrentResult == null) PreviewSelection();`
   (`DqixModelPreview.cs:2749`).
6. `PreviewSelection` has no selected choice, so it calls `CancelPending()`
   (`DqixModelPreview.cs:2667`). `CancelPending` increments `version`
   (`DqixModelPreview.cs:2672`).
7. The pending `Ui` action checks `request == version` (`DqixModelPreview.cs:2564`) and is dropped.
   `IndexReadyChanged` (`DqixModelPreview.cs:2815`) never reaches `OnIndexReady`
   (`MonsterWorkflowNativeHost.cs:615`), so the pending selection is never resolved.
8. If the host's `if (_modelBrowser.IndexReady)` check (`MonsterWorkflowNativeHost.cs:464`) sees
   true before the drop, the model renders, but the completion is still dropped: `indexSource`,
   `indexSeconds` and `indexNote` stay empty despite a cache hit.

Deciding lines: `DqixModelPreview.cs:2749` (`Activate` → `PreviewSelection`), `2667`/`2672`
(`CancelPending` → `version++`), `2564` (`Ui` `request == version` guard), `2805` (worker publish,
before the posted completion); host check `MonsterWorkflowNativeHost.cs:464` and `OnIndexReady`
at `615`.

Two fresh full-stall reproductions on 2027-01-01 (both with saved index present in `cacheBefore`,
`browserIndexReady=true`, `indexReady=true`, `indexFailed=false`, `isBusy=false`, `indexSource`
empty, `selectedContextId` empty, 0 parts, backend `pending`, 4 flow lines with no
`monster-context-resolution`, no recovery used):

| Run | View model ready | Index ready first seen | Detected inactive after index ready | Result |
|---|---:|---:|---:|---|
| `race-7` | 61,552.6 ms | 61,694.3 ms | 65,961.2 ms | stall; status "Verified body model: synthB.nsbmd · resolving renderer context..." |
| `race-25` | 7,398.7 ms | 14,198.6 ms | 18,207.4 ms | stall; same pending state |

The same race also appeared in the silent variant in `race-2` through `race-6`, `race-8` through
`race-24`, etc.: the completion was dropped (`indexSource`/`indexSeconds`/`indexNote` empty) but
the preview still rendered because the host's `IndexReady` check saw the worker's published index
before the cancellation. That is the same deciding window with a different ordering outcome. The
runs are on the synthetic warm-index fixture, not the real workspace; they do not give a rate for
real use.

Evidence: `J:\dqix-model-gaps-2027-01-01\race-7\`, `race-25\`, and the attempt runs
`race-2`..`race-27` in the same evidence folder.

### Defect 2 — saved model index is rejected on this real prepared workspace

Evidence: the app progress message was `Building the model list (the catalog no longer matches the
saved index).` The thumbnail run reported `fromCache=false`, "index rebuilt in 72.4 s and saved";
the cold-open run reported `indexSource=rebuilt`, "index rebuilt in 30.2 s and saved". A newly
rebuilt index in the copied workspace was also rejected on the next open. The synthetic workspace
did reuse its saved index (`fromCache=true`, 0.0356 s).

Code path:
- `BuildIndex` stores `context.SourcePath = InventoryPath(workspace, first.Field("SourcePath"))`
  (`DqixModelResources.cs:871`), which resolves to an absolute workspace path.
- On cache read, the context key uses `FullPath(options.Workspace, context.SourcePath)`
  (`DqixModelPreview.cs:7787`).
- Cache reattachment keys use `AdmittedGroups` (`DqixModelResources.cs:1240-1254`), which only
  calls `InventoryPath` when `SourcePath` is rooted. This copied workspace's
  `TEXTURE_LIBRARY/occurrences.csv` model rows carry relative `SourcePath` values, so the
  reattachment key keeps a relative path while the cached context key is absolute.
- `DqixModelPreview.Read` (`DqixModelPreview.cs:7782-7789`) drops the cache with "the catalog no
  longer matches the saved index" on the first key mismatch.

Deciding lines: `DqixModelResources.cs:871` (absolute stored path), `DqixModelPreview.cs:7787`
(absolute compared path), `DqixModelResources.cs:1248-1254` (relative path left relative for the
catalog key). The fix is to normalize both sides to the same absolute full path before comparing,
and to keep the stored index format unchanged. Product source was not changed in this piece.

## Leak loop (30 cycles) — deferred until the index fix

The 30-cycle open/select/close leak loop was **not run** in this piece. It is deferred until after
the saved-index rejection (Defect 2) is fixed, and ideally after the warm-index race (Defect 1) is
fixed too.

Why: with the index rejected and rebuilt on each open, each open costs about 100 s (the cold-open
sample was 102.86 s, of which 30.2 s was the index rebuild). Thirty cycles would mostly measure the
index defect and repeated index rebuilding, not leaks in model previews, GPU contexts, handles or
managed memory. An initial attempt was stopped during cycle 1; the `leak\` folder contains only
that aborted attempt's plan/flow files and is **not** a leak result.

Still to do after the fix: 30 open/select/close cycles on one scratch copy, one model per class
(small, mid, large, shared-variant), snapshots every 5 cycles of working set, managed heap after
GC, handle count and GPU context alive before/after close, and a clear verdict (stable, growing,
or not enough data).

## Harness and evidence

- `scripts/Measure-DqixModelGaps.ps1`: driver for `-Mode thumbnail|coldopen|leak|race`, writes
  `plan.json`, `probe.log`, `mainwindow-flow.log`, `report.json` under `-OutputDirectory`.
- `tests/agent4/DqixModelGapsProbe/DqixModelGapsProbe.csproj` and `Program.cs`: probe. The
  temporary index diagnostic instrumentation used while investigating Defect 2 was removed; the
  probe remains.
- Evidence kept at `J:\dqix-model-gaps-2027-01-01\`: `thumbnails\`, `coldopen\`, `race-7\`,
  `race-25\`, attempt runs `race-1\`..`race-27\`, `notes\` (including the synthetic cache-hit
  check `notes\race-index-check\report.json` and the aborted cold-open attempt flow). `leak\` is
  the aborted attempt noted above.
- Scratch copies `J:\dqix-gaps-scratch\` and temporary scripts were deleted at closeout.

## What these numbers do not prove

- They are one run each on a shared desktop, not isolated benchmark runs. Outliers reached
  several seconds; a single run is not a trend and does not set an SLA.
- The thumbnail times are cold thumbnail generation after the model index was rebuilt, not a
  warm-index run. The index rebuild time (72.4 s) happened before generation and is excluded from
  the per-thumbnail wall times. All 20 used one scheduler worker (`DqixThumbnailScheduler` with
  one worker) in a sequential order, not UI batch/prefetch; the report proves `Native` generator
  and visible master, not visual quality.
- The cold-open 102.86 s is not a warm-index open: it includes 30.2 s of index rebuilding because
  the saved index was rejected. It is not comparable as a trend against the prior 130.85 s single
  sample. The 2 ms polling, `Application.DoEvents()` and offscreen 900 x 566.67 window do not
  measure visible-window perceived latency.
- The race runs used a synthetic fixture, not the real workspace. Two full stalls plus silent
  dropped-completion runs show the race can happen and give the deciding lines; they do not give
  its frequency in normal use or prove every open will stall. The synthetic cache-hit check
  (0.0356 s) is separate from the stall runs and confirms the saved index was warm.
- No leak measurements exist from this piece. The aborted `leak\` files do not support any
  statement about working set, managed heap, handles or GPU context lifetime.
- No product fix was validated: both defects are reported with deciding lines for their owners.
