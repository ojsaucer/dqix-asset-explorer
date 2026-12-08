# Read-only cache/performance closeout review — 2026-10-20

## Outcome

**The model-cache growth has a concrete unbounded staging component; it is not
adequately explained as ordinary bounded cache population.** Committed model
entries already have eviction, but orphaned `pending-*` directories do not.
Launcher end-to-end timing is still unmeasured by F1. No production changes,
cache deletion, preparation, new measurements, or budget changes were performed
for this review. Only this report was written. Other agents' changes were left
untouched.

## Existing evidence independently read

Read the current harness, model resource/preview/thumbnail/runtime code, launcher
scripts, performance contracts, and authoritative top section of
`correction-progress.md`. Read existing JSON under
`%LOCALAPPDATA%\Temp\opencode` (not newly executed tests):

| Existing run directory | Status / failed checks | Warm model-cache after bytes |
| --- | --- | --- |
| `perf-out-final3b-20261020-224609` | Fail / warm-search | 1778429 → 1805836 → 1819928 |
| `perf-out-final3c-20261020-225020` | Fail / warm-search | 1834020 → 1848112 → 1876296 |
| `perf-out-profile-20261020-225730` | Fail / warm-search, heartbeat-p95 | 1918572 → 1918572 → 1932664 |

All workers in those reports recorded startup-cache bytes **155876771**.
The non-profile runs' exact search maxima 539.686 / 550.235 ms and profile
653.72 ms remain failures against 500 ms; the owner disposition in
`correction-progress.md:36-50` is an accepted deviation, not a technical pass.
No budget relaxation is proposed.

The inspected prepared model-cache root was the one named in those reports:
`%LOCALAPPDATA%\Temp\opencode\dqix-r3-fresh-20261020-073746\DQIX_DATA\a5bbe96f69256d97\b-b5c37d1a7365\VIEWER_USER_DATA\model-cache`.
One read-only inventory found:

| Root child category | Directories | Recursive file bytes |
| --- | ---: | ---: |
| 64-hex committed entries | 22 | 1058981 |
| `pending-*` | 45 | 887775 |
| `thumbnails-v1` | 1 | 0 |

This later inventory totals **1946756 bytes**; it is not an atomic historical
snapshot or proof that nothing else used the workspace. The final profile
worker recorded 1932664 bytes before shutdown: the difference is **14092**.
`pending-45f1bcf2dd504133ba426ccae5a8d4d6` contains exactly
`source.nsbmd` (12776 bytes) plus `colour-0.nsbma` (1316 bytes), with directory
last-write `2026-10-21T05:01:27.6226102Z`, shortly after that worker's recorded
finish `2026-10-21T05:01:27.5748744Z`. Many other pending directories have the
same two-file size; final3c pending timestamps similarly follow worker finish
timestamps. Thus committed population and rendered thumbnail PNGs cannot alone
explain this growth. Historical per-file before/after manifests were not recorded,
so attribution of every earlier byte remains unknown.

SHA256 comparisons confirmed `DqixModelResources.cs`, `DqixModelPreview.cs`, and
`DqixBrowserAdapter.cs` exactly match the measured
`dqix-final3-bundle-20261020-224538` copies. This is not a whole-tree or new
candidate certification.

## Growth mechanism and actual bounds

1. **Staging survives process exit; no orphan eviction exists here.**
   `DqixModelResources.cs:1545-1561` creates a fresh GUID `pending-*` directory
   even for eventual cache hits and stages native bytes. Additional animation
   inputs are staged before the hit decision (`1570-1623`). Its `finally` deletes
   pending state (`2041-2044`), but only if execution reaches that cleanup.
   `Prune()` (`1435-1445`) selects only 64-hex directory names, excluding all
   pending directories. It cannot reclaim these observed leftovers.
2. **Shutdown interruption is strongly supported, not dynamically reproduced.**
   Model thumbnails execute `LoadThumbnail(..., CancellationToken.None, ...)`
   (`DqixModelPreview.cs:799-804`) on the background `DqixThumbnailStore` pump
   (`DqixTextureViewer.cs:765,780-804`). `ClearQueued()` does not stop in-flight
   work (`769-778`). Browser `Dispose()` (`DqixModelPreview.cs:1865-1879`)
   cancels preview work but neither drains thumbnail work nor disposes its
   `listThumbs`/current `gridThumbs`/thumbnail memory cache. `ActiveWorkers`
   counts index and interactive preview workers (`144,461,901`), not those
   thumbnail factories. F1 writes final bytes before disposing the viewer and
   exits immediately after `Run-WorkerSample` (`Measure-DqixCandidatePerformance.ps1:
   427-510,526-536`). That permits a thumbnail to stage more bytes after the
   snapshot and be terminated before its `finally`. The timestamp/size evidence
   above matches this path. A trace or synthetic interruption regression is
   needed to prove the exact terminating worker rather than infer it.
3. **Committed conversion cache already evicts.**
   `DqixModelResources.cs:1435-1445,1653-1662` prunes oldest directory timestamps
   on misses/rebuilds toward **48 entries / 384 MiB**; successful loads refresh
   the directory timestamp (`2024`). It prunes *before* admitting the new entry,
   so these are not strict post-write maxima (49 entries / one extra entry's
   bytes are possible serially). Each inspected entry is limited to 513 files /
   48 MiB by `CacheFiles` (`1411-1433`); the receipt is written afterward.
   Pruning is not a global-cache transaction: the mutex is per cache+key
   (`1645`), and deletion failure can prevent the intended bound. No stress,
   concurrent eviction, or failure-path bound was tested here.
4. **Model thumbnail cache is only partly bounded.**
   `DqixBrowserAdapter.cs:207-245` limits its own memory map to 256 bitmaps.
   `278-291,337-365` evicts oldest PNGs toward 64 MiB *before* writing a new
   PNG. This does not include `.unavailable` failure sentinels (`316-328`) or
   abandoned `.pending` files; `DiskBytes()` also counts PNGs only. These are
   separate gaps, not the observed cause: this workspace's thumbnail directory
   contained no files.
5. **Queue bounds are not retained-image bounds.**
   Shared `DqixThumbnailStore` queues at most 64 items and uses one pump per
   store (`DqixTextureViewer.cs:714-765`), but ready bitmaps and sticky failures
   accumulate for requested keys until `Dispose` (`728-730,800-801,822-829`).
   Therefore the separate 256-entry model-thumbnail memory map does not cap
   the list/grid stores' retained images. This is a lifecycle/memory follow-up,
   not measured proof of a working-set failure.
6. **Area-scene scope is separate.**
   `DqixAreaScenes.cs:483-485` creates GUID `area-*` work directories;
   `Scene.Dispose` (`444-452`) deletes them. Resident scenes are limited to three
   (`1556-1557`). `scene-thumbnails` PNG/hash derivatives (`1432-1464`) have no
   disk eviction in that path. Crash cleanup/old recipe accumulation are not
   globally covered by model-entry pruning. No area directories were present
   in the inspected cache, and F1 does not exercise area-scene browsing.

## Timing coverage and precise gaps

- **Covered:** the F1 worker uses its process start as the origin, calls
  `Initialize-DqixViewerStartup.ps1` directly, constructs/attaches a viewer,
  calls `Show`/`DoEvents`, and waits for `PageReady && InspectorReady`
  (`Measure-DqixCandidatePerformance.ps1:178-180,217-254`). It records helper,
  construction, visible-window and first-useful times, native/map preview,
  generation-checked debounce-inclusive multi-result search, working set, and
  model index plus first result. Navigation budgets include all workers
  (`717-758`), including the cold-start worker after navigation warm-up.
- **Not actual launcher timing:** F1 never invokes `Open-DqixTextureViewer.cmd`,
  `.vbs`, or `Start-DqixTextureViewer.ps1`. Excluded work is more than shell
  launch overhead: CMD → WScript → hidden PowerShell startup, workspace and
  checkpoint discovery/repair prompting, loading-form creation/visibility,
  asynchronous PowerShell runspace setup and polling, lifecycle/log writes,
  and actual `Application.Run` handoff. See CMD `1-3`, VBS `15-17`, and
  Start script `104-188,199-247,254-271`. F1's visible-window metric is the main
  form after synchronous initialization, **not first visible loading feedback**.
  The harness limitation at `801` discloses shell exclusion but does not by
  itself quantify these additional path differences.
- Existing launcher lifecycle records have UTC stages (`Start:27-31`) and a
  `form-shown` event (`265`), but no CMD/VBS invocation origin or
  `PageReady && InspectorReady` endpoint. They cannot alone produce exact
  user-click-to-useful-result latency or validate loading feedback visibility.
- F1 heartbeat stops before model indexing/preview (`379,389`); it covers
  warmed search/native/map work plus idle, not startup or model conversion.
  The harness explicitly excludes thumbnail completion from search latency
  (`311`). `CurrentResult` is model availability, not proof of fully painted
  pixels or human-perceived usability.
- Model index completion can automatically start a preview (`DqixModelPreview.cs:
  467,552,868-872`). F1 waits for index-ready **and not busy**, then calls
  `SelectContext` (whose filter also starts preview) and explicitly calls
  `StartPreview(false)` again (`Measure:394-409`). Thus `IndexMs` may include
  initial preview work, and the second interval may include cancellation/restart;
  it is not a clean decomposition of index-only versus exactly one first load.
  It remains real observed elapsed time, not a justification for changing budgets.
- Startup cache alone is checked for non-increase (`Measure:773-774`); total
  application bytes and model before/after are informational. This now matches
  its stated scope but does **not** establish model-cache stability. A failed
  process/timeout can also leave staging not represented by its last persisted
  sample. Cold means fresh startup cache, not cold OS or model cache.

## Minimum follow-up / source-change disposition

1. **A narrow source fix is warranted for staging/lifecycle correctness**, not
   a blanket new cache implementation: make background thumbnail shutdown
   cancellable and observably drainable; dispose the stores and bitmap cache;
   let cleanup complete before a measurement worker exits. Track thumbnail
   factories separately or include them in a reliable quiescence endpoint.
   Add a synthetic close-during-cache-hit-stage regression. Do not claim
   `ActiveWorkers == 0` alone proves thumbnail quiescence.
2. Crash/forced-exit orphan retention needs an explicitly safe policy if bounded
   **total** model-cache storage is required. Any reclamation must distinguish
   live writers and validate allowed derived paths; age-only deletion is not
   enough to justify deleting another process's staging. Do not clear the current
   cache as a substitute for the regression or do this without approval.
3. Capture a non-mutating inventory before/after an authorized future existing-
   checkpoint run, including committed/pending/area/thumbnail/failure categories,
   and sample final bytes only after quiescence. Retain raw failures and budgets.
   No ROM preparation is needed to diagnose this mechanism.
4. Launcher coverage needs a separate explicitly authorized actual-entry-point
   test, with invocation origin, loading-form-visible, main-form-shown and
   first-useful endpoint, plus corresponding cold/warm startup-cache state.
   Use bounded temporary instrumentation/test hooks rather than assume F1
   equals launcher performance. Fix the model index/preview double-start
   measurement contract if an index-only breakdown is required. No broad
   production launcher rewrite is justified by the present evidence.
5. PNG soft-limit overshoot, failure-sentinel retention, scene-thumbnail retention,
   retained store images and prune concurrency should be documented/tested as
   specific follow-ups; no new owner-approved storage budgets were supplied.
   Neither those findings nor existing eviction support an unconditional
   whole-model-cache boundedness claim.

## Read-only probe commands

Executed `git status --short`, path/content reads/searches, and PowerShell
`Get-ChildItem`, `Get-Content | ConvertFrom-Json`, `Measure-Object`, and
`Get-FileHash` only. Reproduction of the central inventory/hash probes:

```powershell
$root = Join-Path $env:LOCALAPPDATA 'Temp\opencode'
$r = Get-Content -LiteralPath (Join-Path $root 'perf-out-final3c-20261020-225020\performance.json') -Raw | ConvertFrom-Json
$cache = $r.Samples[0].Cache.ModelCacheDirectory
Get-ChildItem -LiteralPath $cache -Directory | ForEach-Object {
    $files = @(Get-ChildItem -LiteralPath $_.FullName -Recurse -File)
    [pscustomobject]@{Name=$_.Name; Files=$files.Count; Bytes=($files | Measure-Object Length -Sum).Sum; LastWrite=$_.LastWriteTimeUtc}
}
Get-ChildItem -LiteralPath (Join-Path $cache 'pending-45f1bcf2dd504133ba426ccae5a8d4d6') -Recurse -File | Select-Object Name,Length
'DqixModelResources.cs','DqixModelPreview.cs','DqixBrowserAdapter.cs' | ForEach-Object {
    [pscustomobject]@{File=$_; Same=((Get-FileHash -LiteralPath $_).Hash -eq (Get-FileHash -LiteralPath (Join-Path $r.AppDirectory $_)).Hash)}
}
```

Existing reports were read for all three named run directories and their sample
cache/timing fields projected. No harness/test/launcher was executed. This audit
does not confer candidate, human, visual/DPI, removable-drive, or power-loss sign-off.
