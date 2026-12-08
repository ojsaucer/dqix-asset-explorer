# Worker plan: continuously prewarm model-library thumbnails

**Goal:** Once the Models index is available, keep generating rest-pose preview
thumbnails for all eligible indexed model contexts in the background. A user moving
between model-library pages should usually see thumbnails immediately, rather than
waiting for each newly shown page to paint and lazily request previews.

**This is an implementation plan, not an authorization to change release scope or
publish.** The current release candidate has already passed its performance budget;
any runtime changes require a new identified bundle and renewed applicable gates.

## 1. Baseline and code map

Read these before editing:

- `DqixModelPreview.cs:75-145`: model browser lifetime, list/grid stores, page size
  (`100`), current scheduling pause and shutdown methods.
- `DqixModelPreview.cs:541-619`: index/filter/page transition and current-page rebuild.
- `DqixModelPreview.cs:715-797`: owner-draw and grid-painted lazy thumbnail requests.
- `DqixModelPreview.cs:807-932`: deterministic thumbnail renderer, cache read,
  dependency validation, failure sentinel and render.
- `DqixBrowserAdapter.cs:150-203,207-373`: thumbnail recipe key and bounded
  ROM-scoped disk/memory cache (`64 MiB` disk, `256` memory entries).
- `DqixTextureViewer.cs:715-923`: shared visible-control thumbnail scheduler; queue
  bound is `64`, currently one worker. Do not let an all-index prewarm flood this
  visible/UI-oriented store or evict current visible work.
- `Test-DqixModelThumbnails.ps1`, `Test-DqixThumbnailShutdown.ps1`,
  `Test-DqixThumbnailShutdownProbe.ps1`, `Test-DqixModelAutoLoad.ps1`,
  `Test-DqixModelValidation.ps1`, `Test-DqixPreviewTiming.ps1`, and the registered
  performance harness/tests.

Current behavior is deliberately lazy: list rows request when drawn; grid requests
only when painted. Search/page changes clear queued-but-unstarted work. Existing
thumbnail keys are dimension-dependent; list and grid can generate separate images.
The browser has an explicit close/drain contract (`BeginCloseDrain`, `WaitForShutdown`,
`Dispose`) that must remain correct.

## 2. Proposed behavior and invariants

1. **Start:** begin a low-priority prewarm after the model index has finished loading
   and the browser/page is usable. Do not delay Models tab first paint or startup.
2. **Coverage:** enumerate all eligible `index.Contexts`, across all pages and current
   filters, without constructing an unbounded queue/list of render delegates.
   Persisted cache hits and fingerprint-matched failure sentinels count as examined;
   an unchanged failed model must not cause an endless retry loop.
3. **Fairness:** current visible rows/tiles, selected context, direct user navigation,
   and explicit retry always outrank prewarm. Search/page/filter changes reprioritize
   visible work immediately; they must not let background requests occupy the whole
   single-worker queue.
4. **Boundedness:** use a dedicated coordinator/worker or otherwise separate strict
   low-priority capacity from `DqixThumbnailStore`. Initially cap prewarm concurrency
   at **one worker**, queue only a small bounded window (e.g. one page at a time), and
   measure before considering two workers. Respect cancellation and UI responsiveness.
5. **Reuse:** evaluate one canonical persisted thumbnail size adequate for the grid;
   the existing list can downscale via `DqixThumbnailImage.Fit`. If separate list/grid
   keys remain necessary, define work/eviction so both variants do not double the
   intended cache footprint. Any recipe/dimension change must bump its version/key and
   invalidate old entries via existing fingerprints, never reinterpret old pixels.
6. **Disk/memory:** continue using `DqixModelThumbnailCache`; do not keep all models
   in memory. Disk eviction must remain bounded. Ensure FIFO background warming does
   not evict visible/current entries before use; consider touch/LRU-on-read or a
   protected visible working set, with explicit locking and multi-process safety.
   Do not add unbounded manifest/progress journals; cache contents are disposable.
7. **Page state:** page navigation must not cancel the overall prewarm cursor. It may
   cancel/reprioritize only stale queued visible work. An in-flight exact-key result
   remains reusable, while UI repaint remains generation-guarded.
8. **Pause policy:** continue warming while the Models section is hidden if the main
   application is open, but yield to visible application activity and pause during
   modal/blocking operations, shutdown or explicit user pause. Decide whether minimize
   or power/battery state should pause; make policy explicit and testable.
9. **Failure/integrity:** preserve source/native/texture fingerprint verification on
   cache hits; never infer preview validity from file existence. Keep unavailable
   sentinels keyed to exact dependency fingerprints; changed fingerprints retry.
   Cancellation is not an unavailable failure.
10. **Resources:** dispose model result, textures, frames and bitmaps on every success,
    cancellation and exception path. No access to the live selected model result or
    pose buffers from the prewarmer.
11. **Shutdown:** close/Cancel remains reversible. Closing cancels enumeration and
    queued work, drains all active workers, and retains leases/resources if drain times
    out. No worker may post to disposed controls or outlive the model cache safely.
12. **Honest UI:** optionally show `Prewarming: n/N` / `ready` / `paused` / `failed`
    in model status/metrics. Do not imply all files are valid/renderable; metadata-only,
    unavailable and sentinel-failed entries must be reported separately.

## 3. Implementation sequence

### Phase A — contracts and measurement

- Capture a clean baseline on the identified large cohort (8,806+ model contexts):
  Models first-index completion, first useful page, thumbnail cold/warm latency,
  page-switch latency under load, cache bytes/evictions, CPU/working-set, heartbeat
  p95/max and shutdown drain.
- Add a model-thumbnail prewarm design note covering priority, canonical size, cache
  protection/eviction, hidden-tab policy, cancellation and status semantics. Obtain
  review before threading changes.

### Phase B — coordinator, no rendering changes

- Introduce a deterministic, testable coordinator enumerating indexed contexts with
  a bounded pending window and explicit priority classes (visible, selected, prewarm).
- Expose operations: `Start(index, dependencySnapshot)`, `PrioritizeVisible(ids)`,
  `Pause`, `Resume`, `Cancel`, progress snapshot, and quiescence/drain.
- Deduplicate exact keys across list/grid/prewarm. A visible request should adopt or
  promote queued prewarm work, not launch a duplicate render.
- Make index replacement/fingerprint changes invalidate the cursor; ordinary page or
  text-filter changes must not reset full-library coverage.

### Phase C — renderer/cache integration

- Route background work through the exact existing `RenderModelThumbnail` recipe,
  isolated resources and ROM-scoped cache, not a second renderer.
- Warm the canonical size and derive smaller list images in memory (or document a
  measured reason not to). UI controls are invalidated only on the UI thread and only
  for currently visible matching identities.
- Protect current viewport/selected thumbnails from immediate FIFO eviction. Add a
  safe cache access/update policy and tests for concurrent read, write, eviction,
  duplicate work and another application process using the same ROM workspace.
- Record cheap counters/latencies without per-item disk journal writes. Avoid
  rescanning the entire cache or hashing the whole source on every paint beyond the
  validation already required by the current contract.

### Phase D — scheduling and UX

- Start only after the index is complete. Warm in deterministic index order in the
  background while visible work is promoted. Do not pre-render all pages synchronously.
- On changing page/filter, update visible priority immediately; prewarm continues
  without flooding the queue. On model selection, loading/preview takes priority.
- Show unobtrusive progress and allow Pause/Resume/Cancel if useful; do not add a
  blocking dialog or a progress window that steals focus.
- Verify List/Grid share ready images and context failure states; use a stable
  selection/preview while background completion triggers redraw.

## 4. Required automated tests

Add focused ROM-free tests and register them in readiness:

- **Whole-index coverage:** fake multi-page index; coordinator eventually examines
  every eligible context, not just the current 100, with bounded queue/worker count.
- **User priority:** block a prewarm worker, request visible page/selection, and prove
  it is next/soonest serviced without waiting for the rest of the library.
- **Page churn:** rapid next/previous/search/filter changes do not duplicate exact-key
  renders, starve current page, reset full prewarm coverage or repaint stale pages.
- **Cache hit/fingerprint:** valid disk/memory hit avoids render; bad PNG, changed
  source/native/inventory/texture/recipe version/dimensions refuses hit and rebuilds.
- **Failure/cancel:** same fingerprint unavailable is not retried every paint; changed
  fingerprint retries; cancellation is not marked failed; closing cancels and drains.
- **Bounded resource use:** assert maximum workers, queue size, memory entries and disk
  ceiling; run large synthetic result set and prove no unbounded allocations.
- **Eviction:** background insertion cannot evict a thumbnail currently painting or
  the explicit visible working set; cache remains safe with concurrent reader/writer.
- **Lifecycle:** hidden Models tab continues only according to documented policy;
  app close, Cancel-close, index rebuild, workspace reconnect and shutdown timeout
  retain existing safety semantics.
- **Production-shaped renderer:** test with generated/injected fixture geometry and
  cancellation at source hash, geometry load, texture hash, raster and disk write.

Do not pass the suite by skipping unavailable or empty fixture catalogs. Report exact
context counts, queue high-water mark, max workers, successful/unavailable/cancelled
counts and bytes.

## 5. Acceptance / release gates

On a fresh identified code bundle and the clean-room cohort:

- Warm all 8,806+ model contexts in the background while confirming Models opens and
  the first visible page is responsive; after completion, randomly visit every page
  with thumbnails present or explicit unavailable status and no page-load wait.
- Measure cold/warm initial Models time, first-page useful time, warm/cold page-switch
  p50/p95, model-selection latency, warm-search, native/map previews, heartbeat,
  working-set and cache size. Compare against pre-agreed budgets; **do not loosen
  existing release budgets or hide the added warm work in an unmeasured process**.
- Require no UI-thread rendering, no unbounded work/queue/cache growth, no unrelated
  model loads delaying selected previews, correct cancellation, and clean shutdown.
- Rerun all model geometry/resource/thumbnail suites, all ROM-free readiness suites,
  packaged startup/control tests, full clean-room launcher, and unchanged performance
  gates after final bytes. Record bundle/checkpoint hashes.
- Manual owner review: switch among multiple model pages rapidly, change search,
  resize/split panes, open selected model during prewarm, switch away/back, cancel
  close during work, then revisit after cache warm. Confirm visible thumbnails never
  block browsing, stale images never appear, no artifacts/errors, and cache use stays
  acceptable. Repeat real 150%/200% if layout or redraw code changes.

## 6. Stop conditions and out-of-scope

Stop if background jobs can bypass source verification, live preview resources become
shared unsafely, page navigation starves, UI heartbeat exceeds budget, cache exceeds
its bound, close cannot drain safely, or unsupported models silently appear valid.
Do not make all model meshes eager/live in memory, change model semantics/geometry,
include pre-rendered model images in public bundles, claim every model is supported,
or alter ROM/native data. Thumbnails remain disposable inspection derivatives,
not replacement assets or certified in-game renders.

## 7. Worker deliverable

Return a concise report naming changed files; scheduler/cache design; worker/queue and
memory/disk bounds; tests and raw metrics; bundle/checkpoint hashes; known limitations;
and owner manual steps. If any release budget fails, keep the finding as a failure and
propose an implementation correction—do not relax the budget or claim the task done.
