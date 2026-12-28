# Thumbnail shared interfaces (2026-12-27)

Status: design contract for Phase 2, Phase 3, Phase 4, Phase 5 and Phase 6 of the
high-performance thumbnail directive. This document contains no product code and no test
changes. It fixes the type names, signatures, file and folder paths, and ownership that
Agents 1 and 3 must use before either side writes code.

Baseline: `docs/workbench/thumbnail-architecture-phase1-baseline-2026-12-27.md` (commit
`e6ee210`), measured on release head `fdbfafd`. Key baseline numbers are used throughout
this contract:

- Cold sweep: 8,804 rows, 8,644 visible, 223.89 ms/row wall; warm: 5.362 ms/row wall.
- Cache enumeration and eviction is 58.22% of cold row time (`cache_prune` 53.20%,
  `cache_files` 39.42%); the dominant cost is `Prune()` calling `CacheFiles()` on every
  cache entry on every miss.
- Converter subprocess time is 16.16%, texture/palette resolution 10.78%, source
  verification 1.56%, render frame 3.18%.
- Worker scaling stops at 4 workers (1.59, 2.30, 4.31, 4.26, 4.99 and 5.33 rows/s at
  1, 2, 4, 6, 8 and 12 workers).

All new types below are global-namespace types in the existing `DqixDesktop` source tree
(the existing model helpers do not use a namespace wrapper). Keep them C# 5 compatible so
the PowerShell host (`Add-Type`) and the .NET 10 project compile the same files.

## 1. Scope and non-negotiable rules

1. A thumbnail master is a derived preview, not a native asset. It never replaces a
   missing native asset and never invents geometry, textures, colours or poses.
2. Every cache hit still revalidates the live source and native hashes and the context
   identity before pixels are returned. A stale or corrupt master is discarded and
   regenerated, never served.
3. Availability failures are remembered separately from successful images. A failure is
   retried only when its identity fingerprint or source/native dependency changes.
4. Cancellation is not a failure. Cancelled work never writes an unavailable entry and is
   not remembered as failed.
5. Existing visible output, frame/pose rules and refusals stay unchanged for the same
   source identity. The native path may replace only internal work; it must match the
   proven converter-path result or fall back and record why.
6. The generic `DqixThumbnailStore` used by Fonts, Symbols, Maps and Equipment is not
   changed by this contract. The model browser moves to the new scheduler/cache in Phase 4.
7. New runtime files must be registered in every existing registration point for model
   helpers before tests: `scripts/CompileAll2.ps1` (`$helpers` and the file map),
   `src/DqixDesktop/DqixDesktop.csproj` (automatic for `Models\*.cs`, explicit otherwise),
   `data/dqix-release-files.json`, `src/DqixDesktop/Preparation/ApplicationFiles.cs`
   (startup fingerprint), `src/DqixDesktop/Workspace/BundledSources.cs` and the
   `DqixDesktop.csproj` `None`/`EmbeddedResource` lists when the file is a loose helper
   bound by the model code, and `scripts/DqixPreparationStages.ps1` classification exactly once
   (application-only for runtime thumbnail code; do not add a preparation stage dependency
   or widen the application-only list for a data-producing file). New tests that need a
   gate entry must follow `tests/registry.json` and `scripts/Test-DqixPublicReadiness.ps1`.

## 2. Ownership

Directive split:

- Agent 1: native thumbnail generation and visual fidelity (Phases 2 and 6).
- Agent 2: persistent cache architecture and resource reuse (Phases 3 and 5).
- Agent 3: application-wide scheduling and UI integration (Phase 4).
- Agent 4: instrumentation, benchmarks and regression verification (Phase 9).

Agent 2 owns the three-tier cache, the master store and the shared decoded resource
cache:

- Tier 1 (memory and display): `DqixThumbnailCache` in-memory master and display LRU
  copies, keyed by `MasterKey` and `DqixThumbnailKey.DisplayKey`; display sizes are resized
  from the master.
- Tier 2 (persistent master): `DqixThumbnailMasterStore` at
  `<Workspace>\VIEWER_USER_DATA\thumbnail-master-v1\` with one 256x256 PNG per `MasterKey`
  and `index-v1.json`.
- Tier 3 (shared decoded resource cache): the existing persistent converter/decoded model
  resource cache under `<Workspace>\VIEWER_USER_DATA\model-cache` in `DqixModelResources.cs`
  (receipt-verified conversion entries, decoded geometry/texture reuse,
  `PinCacheDirectory`/`UnpinCacheDirectory` and prune/eviction policy). Thumbnails,
  previews and exports share this tier through the existing public
  `DqixModelResources` API; no second conversion copy is added.

Agent 3 owns the scheduler and the model browser cutover. Agent 1's generator uses the
shared decoded resource cache through the existing `DqixModelResources.Load`,
`LoadThumbnail` and verification API; Agent 1 does not change the cache files or their
eviction/reuse policy.

File ownership at a glance:

- Agent 1 writes `src/DqixDesktop/Models/DqixThumbnailIdentity.cs`,
  `src/DqixDesktop/Models/DqixThumbnailGenerator.cs`, and generation/visual-fidelity edits
  in `src/DqixDesktop/Models/DqixModelRaster.cs` (and `Models/DqixModelGeometry.cs` only if
  native parsing needs it).
- Agent 2 writes `src/DqixDesktop/Models/DqixThumbnailMasterStore.cs`,
  `src/DqixDesktop/Models/DqixThumbnailCache.cs`, cache/resource-reuse portions of
  `src/DqixDesktop/DqixModelResources.cs`, and legacy cache compatibility in
  `src/DqixDesktop/Shell/DqixBrowserAdapter.cs` (`DqixModelThumbnailCache`).
- Agent 3 writes `src/DqixDesktop/Models/DqixThumbnailScheduler.cs` and model browser
  request/cutover code in `src/DqixDesktop/Models/DqixModelPreview.cs`.
- Agent 4 owns instrumentation, benchmarks and regression verification for Phase 9; it
  writes tests/measurement artifacts and does not change the production contract files
  above.

One writer per file at a time. Land files in this order so each side compiles against real
signatures.

| Area | Files | Owner | Responsibility |
|---|---|---|---|
| Thumbnail identity, pose policy, render options, resolved pose | `src/DqixDesktop/Models/DqixThumbnailIdentity.cs` (new) | Agent 1 | Canonical identity fields, fingerprint text and SHA-256 `Key`/`MasterKey`; shared by scheduler and cache |
| Native generator and converter fallback | `src/DqixDesktop/Models/DqixThumbnailGenerator.cs` (new); generation/visual-render edits in `Models/DqixModelRaster.cs` and `Models/DqixModelGeometry.cs` if required | Agent 1 | Single 256x256 master generation, pose/frame choice, native-first path, converter fallback, resolved pose, fallback reason, failure classification |
| Shared decoded resource cache and resource reuse | `src/DqixDesktop/DqixModelResources.cs` (cache receipt/lookup, `PinCacheDirectory`/`UnpinCacheDirectory`, prune/eviction and resource-reuse portions only; preserve public `Load`/`LoadThumbnail`/hash verification) | Agent 2 | Tier 3 persistent converter/decoded resource cache shared by thumbnails and previews; removes per-miss prune cost without weakening hash/receipt checks |
| Canonical master store and index | `src/DqixDesktop/Models/DqixThumbnailMasterStore.cs` (new) | Agent 2 | Tier 2 workspace path, on-disk master layout, index load/save, atomic writes, bounds/eviction, unavailable records |
| Thumbnail cache and display sizing | `src/DqixDesktop/Models/DqixThumbnailCache.cs` (new) | Agent 2 | Tier 1 master lookup/validation, live source/native hash check, display resize from master, memory caches, size-switch behaviour |
| Legacy cache compatibility | `src/DqixDesktop/Shell/DqixBrowserAdapter.cs` (`DqixModelThumbnailCache`) | Agent 2 | Keep existing public cache methods working for existing tests during transition; do not add new master-store logic there |
| Scheduler | `src/DqixDesktop/Models/DqixThumbnailScheduler.cs` (new) | Agent 3 | Priorities, coalescing, subscription, reprioritize, cancel, pause/resume, shutdown, bounded queues, default 4 workers |
| Model browser cutover | `src/DqixDesktop/Models/DqixModelPreview.cs` model list, grid and prewarm request code | Agent 3, after Agent 1 lands identity/generator and Agent 2 lands store/cache | Replace model `DqixModelThumbnailCache` and model `DqixThumbnailStore` requests with scheduler/cache; keep generic store untouched |

Agent 1 must not edit `DqixThumbnailMasterStore.cs`, `DqixThumbnailCache.cs`,
`DqixThumbnailScheduler.cs`, `DqixBrowserAdapter.cs`, the cache/resource-reuse portions of
`DqixModelResources.cs` or the model browser's UI request code.
Agent 2 must not edit `DqixThumbnailIdentity.cs`, `DqixThumbnailGenerator.cs` or
`DqixThumbnailScheduler.cs`; Agent 2 owns the master store, cache and shared decoded
resource cache files above. If both Agent 1 and Agent 2 need `DqixModelResources.cs`,
coordinate one writer at a time and keep Agent 2's cache policy changes separate from
Agent 1's generation call sites.
Agent 3 must not edit `DqixThumbnailIdentity.cs`, `DqixThumbnailGenerator.cs`,
`DqixThumbnailMasterStore.cs`, `DqixThumbnailCache.cs`, `DqixBrowserAdapter.cs` or the
shared decoded resource cache; if a signature is wrong, update this contract first and
tell all sides. Agent 2 owns this contract, the cache architecture and the final
integration review.

Pose selection currently lives inside `RenderModelThumbnailCore` in
`Models/DqixModelPreview.cs`. Phase 2 moves that logic into `DqixThumbnailGenerator` so
Agent 3 can later change the UI request path without touching pose rules. The raster
fallback helpers (`DqixModelRasterOptions`, `DqixModelRasterizer`, `DqixModelSkin`) stay
where they are.

## 3. (a) Thumbnail identity and stable key

File: `src/DqixDesktop/Models/DqixThumbnailIdentity.cs` (Agent 1).

The identity is the only input to the key. Both scheduler and cache call the same methods;
neither side builds key strings, formats versions, or appends its own size suffix.

```csharp
public static class DqixThumbnailContract
{
    public const string IdentityVersion = "dqix-thumbnail-identity-1";
    public const string MasterStoreVersion = "dqix-thumbnail-master-1";
    public const int MasterWidth = 256;
    public const int MasterHeight = 256;
    public const int MinSize = 1;
    public const int MaxSize = 256;
}

// Stable description of the pose/frame request. It is known before generation, so the
// scheduler can deduplicate work before any pixels exist. The resolved clip/frame is
// recorded separately in DqixThumbnailResolvedPose after generation.
public sealed class DqixThumbnailPoseChoice
{
    // "stand-else-first": exact clip named "stand" if present, else clip index 0.
    // "rest": rest pose only, no clip frames.
    // "explicit": use ClipName or ClipIndex exactly (the "material" pose is selected
    //             with ClipIndex = -1 and PoseKind = "material").
    public string ClipPolicy = "stand-else-first";
    public string ClipName = "";
    public int ClipIndex = -1;
    public string FramePolicy = "0-50-80-real-alpha"; // "0-50-80-real-alpha", "0-50-80-material", "explicit", "rest"
    public double FrameFraction = -1.0;               // 0.0..1.0 only when FramePolicy == "explicit"
    public bool AllowOtherClipFallback = true;
    public bool AllowIgnoreAlphaFallback = true;
    public bool AllowRestFallback = true;
    public bool AllowTurnedYawFallback = true;

    public string CanonicalText();
}

public sealed class DqixThumbnailRenderOptions
{
    // Bump RecipeVersion when the visual recipe, camera recipe, fallback order, colour
    // or alpha rules change. Keep this equal to DqixModelPreview.ThumbnailRasterVersion
    // for the current raster path (currently "dqix-model-raster-11"; Agent 1 may bump it in Phase 2 or 6
    // only if visible output changes and the change is proven).
    public string RecipeVersion = "dqix-model-raster-11";
    public double Yaw = 0.5;
    public double Pitch = 0.15;
    public double TurnedYaw = 0.0;
    public double FieldOfView = 45.0;
    public int BackgroundR = 28;
    public int BackgroundG = 32;
    public int BackgroundB = 42;
    public DqixModelSampling Sampling = DqixModelSampling.Nearest;
    public bool Lighting = false;
    public int Supersample = 1;
    public bool TwoSided = false;
    public bool HonorDoubleSided = true;
    public bool DrawTextured = true;

    public static DqixThumbnailRenderOptions CanonicalMaster();
    public string CanonicalText();
}

public sealed class DqixThumbnailResolvedPose
{
    public string PoseKind = "";          // "clip", "rest" or "material"
    public string ClipRule = "";          // "exact-stand", "first-clip", "explicit", "none"
    public int ClipIndex = -1;
    public string ClipName = "";
    public double FrameFraction = -1.0;   // 0.0, 0.5 or 0.8 when resolved by policy
    public int FrameAttempt = -1;         // 0, 1, 2 for the 0/50/80 policy; material frame index otherwise
    public bool UsedOtherClipFallback;
    public bool UsedIgnoreAlphaFallback;
    public bool UsedRestFallback;
    public bool UsedTurnedYawFallback;

    public string CanonicalText();
}

public sealed class DqixThumbnailIdentity
{
    public string IdentityVersion = DqixThumbnailContract.IdentityVersion;
    public string ContextId = "";          // DqixModelContext.Id
    public string SourceSha256 = "";       // lowercase 64 hex
    public string NativeSha256 = "";       // lowercase 64 hex
    public string InventorySha256 = "";    // context.InventorySHA256 or "" (same dependency as current inventory cacheKey)
    public string ConverterSha256 = "";    // DqixModelResources.ConverterSHA256
    public string GeometryVersion = "";    // DqixModelGeometry.Version
    public DqixThumbnailPoseChoice Pose = new DqixThumbnailPoseChoice();
    public DqixThumbnailRenderOptions RenderOptions = new DqixThumbnailRenderOptions();
    public int Width = DqixThumbnailContract.MasterWidth;
    public int Height = DqixThumbnailContract.MasterHeight;

    public bool IsMaster { get; }          // Width == 256 && Height == 256
    public string Fingerprint { get; }     // canonical UTF-8 text, see below
    public string Key { get; }             // lowercase SHA-256 hex of Fingerprint (includes Width/Height)
    public string MasterKey { get; }       // lowercase SHA-256 hex of the same fingerprint with 256x256

    public DqixThumbnailIdentity ToMaster();
    public DqixThumbnailIdentity WithSize(int width, int height);

    public static DqixThumbnailIdentity Master(DqixModelContext context,
        DqixThumbnailPoseChoice pose, DqixThumbnailRenderOptions renderOptions);
    public static DqixThumbnailIdentity Display(DqixModelContext context,
        DqixThumbnailPoseChoice pose, DqixThumbnailRenderOptions renderOptions, int width, int height);
}

public static class DqixThumbnailKey
{
    // Display memory cache key only. The master store and scheduler never use this key.
    public static string DisplayKey(string masterKey, int width, int height);
    public static string Sha256Hex(string text);
}
```

### 3.1 Canonical fingerprint text

`DqixThumbnailIdentity.Fingerprint` is one UTF-8 string with `\n` separators and invariant
culture formatting. Exact line order:

1. `IdentityVersion`
2. `ContextId`
3. `source=<SourceSha256 lower>`
4. `native=<NativeSha256 lower>`
5. `inventory=<InventorySha256 lower>`
6. `converter=<ConverterSha256 lower>`
7. `geometry=<GeometryVersion>`
8. `pose=<DqixThumbnailPoseChoice.CanonicalText()>`
9. `render=<DqixThumbnailRenderOptions.CanonicalText()>`
10. `size=<Width>x<Height>`

`DqixThumbnailPoseChoice.CanonicalText()` must include, in fixed order: `clippolicy`,
`clipname`, `clipindex` (invariant integer), `framepolicy`, `framefraction` (`R` format,
invariant), and the four fallback booleans. `DqixThumbnailRenderOptions.CanonicalText()`
must include `recipeversion`, `yaw`, `pitch`, `turnedyaw`, `fieldofview`, `background`
(three components), `sampling` name, `lighting`, `supersample`, `twosided`,
`honordoublesided`, `drawtextured`. Null values become empty strings; SHA-256 text is
lowercase; keys are lowercase 64-hex.

`Key` = SHA-256 of `Fingerprint`. `MasterKey` = SHA-256 of the same text with
`size=256x256` substituted. A display identity therefore has a size-specific `Key` for
memory/display cache lookups and always shares `MasterKey` with every other display size
of the same model/pose/render options. Cache and scheduler must agree on both values or
work is duplicated; only these two methods may produce them.

`DqixThumbnailIdentity.Master(...)` and `Display(...)` fill `ContextId`, hashes, converter
version and geometry version from the `DqixModelContext` and current constants. They clamp
`Width`/`Height` to 1..256 and reject sizes outside bounds; master is always 256x256.
Keep the existing `DqixModelThumbnailRecipe.Version`/`Fingerprint`/`Key` public methods
working for legacy tests until the Phase 4 model-browser cutover removes their callers; do not mix their strings
with the new identity.

## 4. (b) Canonical master thumbnail store

Owner: Agent 2 (Tier 2 of the three-tier cache).
File: `src/DqixDesktop/Models/DqixThumbnailMasterStore.cs` (Agent 2).

### 4.1 Location in the prepared workspace

The prepared data workspace is `DqixModelOptions.Workspace` (the folder that contains
`TEXTURE_EXPORT`, `UNPACKED`, `paint` and `VIEWER_USER_DATA`). The canonical master store
is one shared folder per prepared workspace:

```
<Workspace>\VIEWER_USER_DATA\thumbnail-master-v1\
    index-v1.json
    masters\<first-two-hex>\<master-key>.png
```

- Production constructor: `public DqixThumbnailMasterStore(string workspace)` uses
  `Path.Combine(Path.GetFullPath(workspace), "VIEWER_USER_DATA", "thumbnail-master-v1")`.
- Test/isolation constructor: `public DqixThumbnailMasterStore(string workspace, string explicitRoot)`
  accepts a root only inside the same workspace (`LocalPath`/`NoLinks` rules apply); do
  not let tests move the production store outside the workspace.
- This is separate from the derived converter cache
  `<Workspace>\VIEWER_USER_DATA\model-cache` (which keeps the existing `receipt.json`
  entries and `thumbnails-v1` legacy thumbnails). New model code never writes into
  `model-cache\thumbnails-v1`. Old `thumbnails-v1` files are ignored, not migrated and
  not deleted automatically.
- Every path is checked with the existing workspace containment and reparse-point rules
  (`DqixViewerStartup.NoLinks`, `DqixModelResources.LocalPath`, private directory rules for
  new folders). The master store must be included in protected/preview-guard roots that
  already protect `VIEWER_USER_DATA`.

### 4.2 On-disk format and index

One 256x256 PNG master per `MasterKey`:

- File: `masters\<first-two-hex>\<master-key>.png`, mode `Format32bppArgb` PNG.
- Exactly 256x256 pixels, opaque background RGB(28,32,42) per canonical render options.
  The image is a derived preview; it keeps the real alpha/transparent result inside the
  frame as the current rasterizer produces it.
- Write atomically: write `masters\<shard>\<master-key>.<guid>.pending`, validate the PNG
  decodes as 256x256, flush, then replace/move to the final path. Delete a failed pending
  file. A missing or corrupt master is removed from the index and rebuilt on next request.
- Maximum PNG size bound: 2 MiB per master (current 256x256 PNGs are far below this).

Index: `index-v1.json`. It is the single authority for lookups, byte accounting, LRU
eviction and unavailable entries. Read it once on construction; never enumerate
`masters\` on a cache miss. Exact JSON shape:

```json
{
  "Kind": "dqix-thumbnail-master-index",
  "SchemaVersion": 1,
  "StoreVersion": "dqix-thumbnail-master-1",
  "Entries": [
    {
      "MasterKey": "64 lowercase hex",
      "File": "masters/ab/ab....png",
      "Width": 256,
      "Height": 256,
      "Bytes": 12345,
      "PngSha256": "64 lowercase hex of the PNG bytes",
      "ContextId": "...",
      "SourceSha256": "...",
      "NativeSha256": "...",
      "InventorySha256": "...",
      "PoseFingerprint": "canonical pose text",
      "RenderFingerprint": "canonical render-options text",
      "Generator": "Native",
      "GeneratorVersion": "...",
      "FallbackReason": "None",
      "FallbackDetail": "",
      "ResolvedPose": { "PoseKind": "clip", "ClipRule": "exact-stand", "ClipIndex": 0, "ClipName": "stand", "FrameFraction": 0.5, "FrameAttempt": 1, "UsedOtherClipFallback": false, "UsedIgnoreAlphaFallback": false, "UsedRestFallback": false, "UsedTurnedYawFallback": false },
      "Visible": true,
      "CreatedUtc": "2026-12-28T00:00:00Z",
      "LastAccessUtc": "2026-12-28T00:00:00Z"
    }
  ],
  "Unavailable": [
    {
      "MasterKey": "64 lowercase hex",
      "Fingerprint": "the full identity fingerprint that failed",
      "Reason": "EmptyGeometry",
      "Detail": "bounded message",
      "UpdatedUtc": "2026-12-28T00:00:00Z"
    }
  ]
}
```

- `Entries` and `Unavailable` are keyed by `MasterKey`; duplicate keys are rejected or
  resolved by keeping the newest valid entry. `Unavailable` is retained only while
  `Fingerprint` matches the exact current master fingerprint. A changed source/native
  hash, pose/render option or version changes the key/fingerprint and retries.
- Index save is serialized and atomic: write `index-v1.json.<guid>.pending`, flush,
  replace the old file. One background flush per batch is allowed; shutdown flushes
  synchronously. Index size is bounded (for example max 20,000 entries and max 512
  unavailable records); if the index is over the bound, drop oldest unavailable records
  and LRU entries first.
- On first construction, if `index-v1.json` is absent but `masters\` has files, run one
  reconciliation scan and rewrite the index. If the index is corrupt or has a different
  `StoreVersion`, quarantine/rename it once and rebuild from `masters\`; never do this
  scan per request.
- `ReadMaster` checks index bounds, file size, PNG decode and 256x256 dimensions (and
  `PngSha256` when the entry is loaded or evicted). Missing/corrupt files delete the entry
  from the index and return a miss.
- `WriteMaster` records exact `Bytes` and `PngSha256`, updates `LastAccessUtc`, and marks
  the entry for a batched index flush. `Touch` only updates `LastAccessUtc` in memory and
  is flushed with the next index save, not on every read.
- Eviction: `Maintain()` runs at construction and after a write batch, not on every
  lookup. Limits: `MaxEntries = 20000`, `MaxBytes = 512 * 1024 * 1024` (constants on the
  store). Evict LRU by `LastAccessUtc` from index metadata; never evict a key with an
  active generation or in-flight pin; never walk `CacheFiles`/`Prune` recursively on a
  lookup. This removes the 58.22% cold-row cost measured in Phase 1.

### 4.3 Store API

```csharp
public sealed class DqixThumbnailMasterEntry
{
    public string MasterKey, FilePath, PngSha256;
    public string ContextId, SourceSha256, NativeSha256, InventorySha256;
    public string PoseFingerprint, RenderFingerprint;
    public string Generator, GeneratorVersion;
    public DqixThumbnailFallbackReason FallbackReason;
    public string FallbackDetail;
    public DqixThumbnailResolvedPose ResolvedPose;
    public bool Visible;
    public int Width, Height;
    public long Bytes;
    public DateTime CreatedUtc, LastAccessUtc;
}

public sealed class DqixThumbnailUnavailableEntry
{
    public string MasterKey, Fingerprint, Reason, Detail;
    public DateTime UpdatedUtc;
}

public sealed class DqixThumbnailMasterStore : IDisposable
{
    public const int MaxEntries = 20000;
    public const long MaxBytes = 512L * 1024L * 1024L;

    public DqixThumbnailMasterStore(string workspace);
    public DqixThumbnailMasterStore(string workspace, string explicitRoot);

    public string Root { get; }              // full path of thumbnail-master-v1
    public string IndexPath { get; }         // Root\index-v1.json
    public int EntryCount { get; }
    public long TotalBytes { get; }

    public bool TryGetEntry(string masterKey, out DqixThumbnailMasterEntry entry);
    public Bitmap ReadMaster(DqixThumbnailMasterEntry entry, CancellationToken token);
    public void WriteMaster(DqixThumbnailIdentity masterIdentity,
        DqixThumbnailGenerateResult result, CancellationToken token);
    public void MarkUnavailable(DqixThumbnailIdentity masterIdentity, string fingerprint,
        string reason, string detail);
    public bool TryGetUnavailable(string masterKey, out DqixThumbnailUnavailableEntry entry);
    public void ClearUnavailable(string masterKey);
    public void Touch(string masterKey);
    public void Maintain();
    public void Remove(string masterKey);
    public void Flush();
    public void ReloadFromDisk();
    public void Dispose();
}
```

All methods are thread-safe. `WriteMaster` accepts only a 256x256 `IsMaster` identity
and a successful generation result; it copies the bitmap bytes before the caller disposes
its result. `MarkUnavailable` bounds `Detail` to 1024 characters and stores no absolute
path outside the workspace. `Dispose` flushes the index and stops background persistence.

## 5. (c) Scheduler API

File: `src/DqixDesktop/Models/DqixThumbnailScheduler.cs` (Agent 3).

Indexed list/grid thumbnails have three display sizes in the product (44x44 list,
48x48 equipment list, and the grid tile area up to 256x256), plus future size changes.
They are all display requests for one master key. The scheduler schedules **master
generation only**; it never schedules a separate conversion per display size.

```csharp
public enum DqixThumbnailPriority
{
    Background = 0,   // prewarm all rows / off-screen fill
    Prefetch = 1,     // next page, adjacent rows
    Visible = 2,      // currently painted row or tile
    Selected = 3      // selected/open preview and explicit user retry
}

public enum DqixThumbnailStatus { Ready, Unavailable, Cancelled, Miss, Failed }

public sealed class DqixThumbnailRequest
{
    public string RequestId = "";             // caller supplies or scheduler assigns a stable id
    public DqixModelContext Context;          // transient, not stored in the master index
    public DqixThumbnailIdentity Identity;    // display or master identity; scheduler normalizes with ToMaster()
    public DqixThumbnailPriority Priority = DqixThumbnailPriority.Visible;
    public bool CacheOnly;                    // true returns Miss immediately without generating
    public Action<DqixThumbnailResult> Completed; // optional; called once, never under a scheduler lock
}

public sealed class DqixThumbnailResult
{
    public string RequestId;
    public DqixThumbnailIdentity Identity;    // caller's display identity
    public string MasterKey;
    public DqixThumbnailStatus Status;
    public Bitmap Image;                      // display-sized fresh Bitmap; caller owns and disposes; null unless Ready
    public DqixThumbnailMasterEntry Master;   // master metadata when Ready
    public DqixThumbnailCacheHit CacheHit;
    public bool FromMasterCache;              // true when no master generation ran in this request
    public bool ResizedFromMaster;            // true when a non-256 display size was made from the master
    public DqixThumbnailGeneratorKind Generator;
    public DqixThumbnailFallbackReason FallbackReason;
    public string UnavailableReason;          // bounded reason when Status == Unavailable/Failed
    public double ElapsedMs;
}

public sealed class DqixThumbnailSubscription : IDisposable
{
    public string Id { get; }
    public DqixThumbnailIdentity Identity { get; }
    public DqixThumbnailPriority Priority { get; }
    public DqixThumbnailResult Result { get; }  // latest completed result, null while pending
    public event Action<DqixThumbnailResult> Changed; // worker callback; UI marshals to its own thread
    public void Cancel();
    public void Dispose();
}

public sealed class DqixThumbnailScheduler : IDisposable
{
    public const int DefaultMaxWorkers = 4;   // Phase 1: scaling stops at 4 workers
    public const int MaxQueued = 512;         // bounded per scheduler; lowest-priority oldest dropped first

    public DqixThumbnailScheduler(IDqixThumbnailGenerator generator,
        DqixThumbnailCache cache, int maxWorkers = DefaultMaxWorkers);

    public int MaxWorkers { get; }             // clamped 1..8; product default 4 (or Environment.ProcessorCount if lower)
    public int ActiveWorkers { get; }
    public int QueuedCount { get; }
    public bool IsPaused { get; }
    public bool IsQuiescent { get; }           // no queued, active or cancelling work

    // Subscribe is persistent: a new subscription for the same MasterKey joins the existing
    // pending generation, receives the result, and its Changed event fires when done.
    public DqixThumbnailSubscription Subscribe(DqixThumbnailRequest request);

    // Request is one-shot: Completed fires exactly once, or not at all after cancellation.
    public void Request(DqixThumbnailRequest request);

    public void Reprioritize(DqixThumbnailSubscription subscription, DqixThumbnailPriority priority);
    public void Reprioritize(string requestId, DqixThumbnailPriority priority);
    public void Cancel(DqixThumbnailSubscription subscription);
    public void Cancel(string requestId);
    public void CancelAll();
    public void Pause();
    public void Resume();
    public void ClearQueued();                // drops queued work; in-flight work still completes keyed
    public bool WaitForIdle(int millisecondsTimeout);

    public void BeginShutdown();
    public bool WaitForShutdown(int millisecondsTimeout);
    public void Dispose();
}
```

### 5.1 Scheduler rules

- **Coalescing key is `MasterKey`.** Different display sizes of one model/pose/options are
  one queued job. The first subscriber provides `Context`; later subscribers join the
  entry. Cancelling one subscriber does not cancel the shared job while another
  subscriber remains. Cancelling the last subscriber cancels queued work and requests
  cancellation of the in-flight generator token; an in-flight completion still saves a
  valid master under its key but is not delivered to a cancelled subscriber.
- **Priority order:** `Selected` before `Visible` before `Prefetch` before `Background`,
  FIFO inside a level. `Reprioritize` moves queued work and recomputes its position; an
  already in-flight job cannot be demoted (it completes or is cancelled by
  `Cancel`/`Shutdown`).
- **Cache-first:** on `Subscribe`/`Request`, scheduler first asks
  `DqixThumbnailCache.Lookup(identity, token)`. A hit returns `Ready` from the master or
  display cache without starting a worker; a hit due to an unavailable record returns
  `Unavailable`; `CacheOnly` returns `Miss` if no master is present.
- **Worker count:** default 4 (measured plateau), configurable only for tests/benchmarks;
  never spawn one thread per subscriber. Workers do not own UI controls or call
  `Control.BeginInvoke` synchronously. Callbacks run on a worker thread; the UI marshals
  to its own thread.
- **Queue bounds:** total queued requests default `MaxQueued = 512`; when full, drop the
  oldest queued `Background` request first, then `Prefetch`, then `Visible`; never drop
  `Selected` or in-flight work. Dropped requests complete as `Cancelled`/`Miss` only if
  they had a callback, and are never marked unavailable.
- **Pause/Resume:** `Pause` stops dequeuing new work but lets in-flight work finish;
  `Resume` restarts dispatch. `ClearQueued` cancels queued entries without touching ready
  results or failures.
- **Shutdown:** `BeginShutdown` marks the scheduler stopping, clears queues, cancels
  linked tokens of in-flight requests, and waits for worker exits without requiring a UI
  message loop. `WaitForShutdown(ms)` returns true only when workers and callbacks are
  quiescent. `Dispose` calls `BeginShutdown`; shutdown must not deadlock on UI callbacks
  or mark cancelled requests unavailable.
- **Failures:** a generator `Success == false` result calls
  `DqixThumbnailCache.MarkUnavailable` once, with the bounded failure reason, and
  completes all current subscribers as `Unavailable`. A later request with the same
  fingerprint gets that unavailable result without spending a worker; changed
  fingerprint retries. `OperationCanceledException` is `Cancelled`, never unavailable.

## 6. (d) Native generator API and converter fallback

File: `src/DqixDesktop/Models/DqixThumbnailGenerator.cs` (Agent 1).

The generator produces one master image at 256x256 for one master identity. It has no
index, no disk cache, no scheduler queue and no UI dependency. The existing converter
(apicula via `DqixModelResources`) remains the fallback path, not a second public
generation pipeline.

```csharp
public enum DqixThumbnailGeneratorKind { None = 0, Native = 1, Converter = 2 }

public enum DqixThumbnailFallbackReason
{
    None = 0,
    NativeDisabled = 1,            // native path deliberately off in this build
    NativeUnsupportedFormat = 2,  // native parser does not admit this model/animation form
    NativeParseFailed = 3,        // native decode/parse error
    NativeVerificationFailed = 4, // native data failed source/hash/binding verification
    NativeNoVisibleGeometry = 5,  // native path produced no visible pixel under the pose rule
    NativeRenderFailed = 6,       // native render exception
    ConverterUnavailable = 7,     // verified apicula converter absent/unreadable
    ConverterFailed = 8,          // converter path threw or produced no verified geometry
    EmptyGeometry = 9,            // proven empty geometry on both paths; availability failure
    InvalidAsset = 10             // invalid/missing native identity; availability failure
}

public sealed class DqixThumbnailGenerateResult
{
    public bool Success;
    public bool Visible;                 // at least one non-background pixel; preserve blank class honestly
    public Bitmap Image;                 // 256x256 master; caller owns and disposes when Success
    public DqixThumbnailGeneratorKind Generator = DqixThumbnailGeneratorKind.None;
    public string GeneratorVersion = ""; // native version or converter version, see below
    public DqixThumbnailFallbackReason FallbackReason = DqixThumbnailFallbackReason.None;
    public string FallbackDetail = "";   // bounded <= 1024 chars; no secrets/absolute paths
    public DqixThumbnailResolvedPose ResolvedPose = new DqixThumbnailResolvedPose();
    public string FailureReason = "";    // set when Success == false; short stable code/text
    public string FailureDetail = "";    // bounded diagnostic
    public double ElapsedMs;
}

public interface IDqixThumbnailGenerator
{
    string Name { get; }                 // "native" or "converter" for diagnostics
    string Version { get; }              // current generator version string
    DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token);
}

public sealed class DqixThumbnailGenerator : IDqixThumbnailGenerator, IDisposable
{
    public DqixThumbnailGenerator(DqixModelResources resources);
    public string Name { get { return "native+wrapper"; } }
    public string Version { get; }
    public DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token);
    public void Dispose();
}
```

### 6.1 Generation rules

1. `GenerateMaster` requires `request.Identity != null && request.Identity.IsMaster` and
   `request.Context != null`. It normalizes via `ToMaster()` if a display identity is
   passed, so a caller cannot generate a second master for another size.
2. It validates the exact source/native identity through the existing
   `DqixModelResources` verification path (`VerifyNative`, hash checks) and preserves
   `ConverterSHA256` verification before any converter use.
3. Native-first: `DqixThumbnailGenerator` tries the in-process native path for the
   admitted model/animation form. If native cannot prove geometry, texture binding, pose
   or visible output, it sets one exact `DqixThumbnailFallbackReason` and
   `FallbackDetail`, then runs the proven converter fallback. It must not guess geometry,
   palette, frame or texture.
4. Converter fallback uses the existing proven behavior, not a copy:
   - clip models: `DqixModelResources.Load(context, false, token, null)` with rest-pose
     `LoadThumbnail` fallback only when full load fails or yields no drawable parts, as
     today;
   - no-clip models: `DqixModelResources.LoadThumbnail(context, token, null)`;
   - the existing pose rule: exact `stand` clip else first clip, 0% / 50% / 80% real-alpha
     frames; then other clips at 0/50/80; then chosen-clip 80% ignore-alpha; then rest
     pose for collapsed clips; no-clip material frames 0/50/80 when material animation is
     present, then ignore-alpha; existing turned-yaw edge-on fallback only where current
     code applies it.
   All of this is moved into `DqixThumbnailGenerator` so `DqixModelPreview` later only
   submits requests. `DqixModelRasterOptions`, `DqixModelRasterizer` and `DqixModelSkin`
   remain the single render/pose implementation.
5. `ResolvedPose` records the actual winning clip/frame/pose, `FrameAttempt` (0, 1, 2 for
   the 0/50/80 rule), fallback flags and `ClipRule`. `Generator` is `Native` when native
   produced the master, `Converter` when the converter path produced it. `FallbackReason`
   is `None` only when native succeeded without fallback; when the converter ran it is
   the first native reason (or `NativeDisabled`). `FallbackDetail` is a short bounded
   diagnostic. Both are stored in the master index entry.
6. `GeneratorVersion` is `DqixModelResources.ConverterSHA256` for converter output and a
   new `NativeThumbnailVersion` constant (for example `"dqix-native-thumb-1"`) for native
   output; bump the native constant for any native decode/render change. `RecipeVersion`
   in the identity is bumped whenever the visible recipe changes, so old masters do not
   mix with new pixels.
7. Failure:
   - Empty proof / invalid asset: return `Success = false` with `FailureReason`
     (`"EmptyGeometry"`, `"InvalidAsset"`, `"ConverterUnavailable"`, `"ConverterFailed"`,
     etc.) and `Image = null`. No blank substitute and no guessed image is returned.
   - If the proven converter path returns a blank 256x256 frame (zero non-background
     pixels), keep the current honest classification: `Success = true`,
     `Visible = false`, store `Visible=false` in the index, and do not use the blank as
     proof of another model or invent pixels.
   - `OperationCanceledException` propagates; the scheduler does not persist an
     unavailable record for it.
8. Native/Converter parity check: for every identity where both paths can produce a
   result, Phase 2 records a test comparison before native becomes default. A native
   mismatch falls back to converter with `NativeVerificationFailed` (or the exact render
   reason) and is reported, not hidden.

## 7. (e) Cache API and size switch

Owner: Agent 2 (Tier 1, using the Agent 2 master store in Tier 2 and the shared decoded
resource cache in Tier 3).
File: `src/DqixDesktop/Models/DqixThumbnailCache.cs` (Agent 2).

```csharp
public enum DqixThumbnailCacheHit
{
    Miss = 0,
    MemoryMaster = 1,
    DiskMaster = 2,
    MemoryDisplay = 3,
    ResizedFromMaster = 4,
    Unavailable = 5
}

public sealed class DqixThumbnailLookup
{
    public bool Found;
    public DqixThumbnailCacheHit Hit;
    public Bitmap Image;                    // fresh display-sized Bitmap; caller owns; null unless Found
    public DqixThumbnailMasterEntry Master; // present for master and resized hits
    public string MasterKey;
    public string UnavailableReason;        // set when Hit == Unavailable
}

public sealed class DqixThumbnailCache : IDisposable
{
    public const int MaxMasterMemoryEntries = 64;
    public const int MaxDisplayMemoryEntries = 512;

    public DqixThumbnailCache(string workspace);
    public DqixThumbnailCache(DqixThumbnailMasterStore store);

    public string MasterRoot { get; }
    public DqixThumbnailMasterStore Store { get; }

    // Accepts either a display or master identity. Never runs the generator or converter.
    public DqixThumbnailLookup Lookup(DqixThumbnailIdentity identity, CancellationToken token);

    // Master-store write-through used by the scheduler after generation.
    public void PutMaster(DqixThumbnailIdentity masterIdentity,
        DqixThumbnailGenerateResult result, CancellationToken token);
    public void MarkUnavailable(DqixThumbnailIdentity masterIdentity, string fingerprint,
        string reason, string detail);
    public bool IsUnavailable(DqixThumbnailIdentity identity, out string reason);
    public void ClearMemory();
    public void Invalidate(DqixThumbnailIdentity identity); // removes master + memory; tests/rebuild only
    public long MasterDiskBytes { get; }
    public int MasterCount { get; }
    public void Dispose();
}
```

### 7.1 Lookup algorithm and size switching

1. Normalize `identity` to `master = identity.ToMaster()`, compute `master.MasterKey`
   once with `DqixThumbnailIdentity` and `identity.Key`/`DisplayKey` with
   `DqixThumbnailKey.DisplayKey(master.MasterKey, identity.Width, identity.Height)`.
   Never construct a key anywhere else.
2. **Live source/context validation first:** verify the current context/source/native
   hashes match `master.ContextId`, `SourceSha256`, `NativeSha256`, and
   `InventorySha256` (use the existing exact hash guard; a cached index entry never
   bypasses this rule). If the context is stale or the hash differs, return `Miss` and do
   not serve old pixels.
3. Check `Unavailable` for `MasterKey` with the exact `master.Fingerprint`. A match
   returns `Found = false`, `Hit = Unavailable`, `UnavailableReason = entry.Reason`.
   A different fingerprint is a miss and retries.
4. Check the display memory cache `(MasterKey, Width, Height)` (bounded LRU, default 512
   entries or 64 MiB). A hit returns a fresh copy, `Hit = MemoryDisplay`,
   `ResizedFromMaster = true` for non-master sizes. Master-size hit returns
   `Hit = MemoryMaster`.
5. Check the master memory cache (bounded LRU, default 64 entries). On a hit, resize to
   `identity.Width x identity.Height` if not 256x256 and return `Hit = ResizedFromMaster`
   (or `MemoryMaster` for 256x256); cache the display copy in memory.
6. Read the master from `DqixThumbnailMasterStore` using the index entry. On a hit,
   validate PNG/bytes/dimensions, decode and resize to the requested display size with the
   existing shared `DqixThumbnailImage.Fit` path (owned by Agent 2's cache layer). Return
   `Hit = DiskMaster` for 256x256 or `ResizedFromMaster` for
   other sizes; update index `LastAccessUtc` via `Touch` (batched).
7. Otherwise return `Miss`. Only the scheduler may call the generator, and it requests
   the 256x256 master, never the display size.

### 7.2 Size-switch contract

- A list request at 44x44, a grid request at the tile area (for example 112x102) and a
  later size change all share the same `MasterKey`. Once one 256x256 master exists,
  `Lookup` for every other size returns `ResizedFromMaster` or `MemoryDisplay` with
  **zero additional generator/converter calls**.
- A size change while a master generation is in flight joins the same scheduler entry
  (same `MasterKey`); when the master completes, each subscriber gets the display size
  it requested, resized from that master in the cache. The generator call count for the
  `MasterKey` remains one.
- Display images are memory-only derivatives. They are never written as separate master
  files; the canonical master store keeps one 256x256 PNG per entry. `Invalidate` removes
  the master entry and its display memory entries together.
- A corrupt/missing master deletes its index entry and returns `Miss`, which lets the
  scheduler regenerate the one master. A stale hash returns `Miss` without deleting a
  still-valid master for another identity; version/fingerprint changes naturally move to
  a new `MasterKey`.
- Legacy `DqixModelThumbnailCache` (`thumbnails-v1` under `model-cache`) may keep its old
  public behavior for existing tests during Phases 2-4, but after the Phase 4 cutover the
  model browser uses only `DqixThumbnailCache`. No dual write to both stores.

### 7.3 Three-tier cache and shared decoded resource cache (Agent 2)

The persistent cache architecture has three tiers; all three are owned and changed by
Agent 2, and Agent 3 calls them through the `DqixThumbnailCache`/`Lookup` and
`DqixThumbnailMasterStore` signatures above.

| Tier | Owner | Where it lives | What it holds | Who reads it |
|---|---|---|---|---|
| 1 - memory and display | Agent 2 | Process memory in `DqixThumbnailCache` (`MaxMasterMemoryEntries = 64`, `MaxDisplayMemoryEntries = 512`) | Fresh master/display `Bitmap` copies keyed by `MasterKey` and `DisplayKey` | Scheduler and UI through `Lookup` |
| 2 - persistent master | Agent 2 | `<Workspace>\VIEWER_USER_DATA\thumbnail-master-v1\index-v1.json` and `masters\<2hex>\<key>.png` | One 256x256 PNG per `MasterKey` plus fallback/resolved-pose metadata and unavailable records | `DqixThumbnailCache`, scheduler, diagnostics |
| 3 - shared decoded resource cache | Agent 2 | `<Workspace>\VIEWER_USER_DATA\model-cache` (existing receipt-verified entries in `DqixModelResources.cs`) | Converter output, decoded geometry, texture/palette bindings and extracted resources shared by thumbnails, previews and exports | Generator (Agent 1) through existing `DqixModelResources.Load`/`LoadThumbnail`; preview/export callers |

- Tier 3 is not replaced or duplicated by the master store. The generator uses the
  existing receipt/hash-verified `DqixModelResources` API; a Tier 2 master hit does not
  enter Tier 3 or start the converter.
- Agent 2 owns resource-reuse improvements in Tier 3: receipt lookup without rescanning
  every entry, reuse between thumbnail and preview loads, bounded cache policy and
  avoiding per-miss `Prune`/`CacheFiles` directory walks (the measured 58.22% cold-row
  cost). Public method names and exact hash/receipt checks stay unchanged.
- Agent 1 records generator/fallback results into the `DqixThumbnailGenerateResult`
  contract; Agent 2's `PutMaster` writes them to Tier 2. Agent 3 schedules through Tier 1
  and Tier 2 only; it never asks Tier 3 for a conversion directly.

## 8. Phase map and acceptance checks

Directive ownership: Agent 1 owns Phases 2 and 6 (native thumbnail generation and visual
fidelity); Agent 2 owns Phases 3 and 5 (persistent cache architecture and resource reuse);
Agent 3 owns Phase 4 (application-wide scheduling and UI integration); Agent 4 owns Phase 9
(instrumentation, benchmarks and regression verification).

Phase 2 (Agent 1 - native generation and identity): Agent 1 lands
`DqixThumbnailIdentity.cs` and `DqixThumbnailGenerator.cs` and moves the existing pose rule
out of `DqixModelPreview.cs`. Checks: deterministic 64-hex `Key`/`MasterKey`; master key
unchanged across display sizes; native success records `Generator=Native,
FallbackReason=None` and resolved pose; converter fallback records the first exact reason
and `Generator=Converter`; converter failure records an unavailable reason;
source/native/converter hash verification stays; native/converter comparison on the same
identity before defaulting native; no guessed image for empty geometry/invalid asset.

Phase 3 (Agent 2 - persistent cache architecture): Agent 2 lands
`DqixThumbnailMasterStore.cs` and the Tier 3 shared decoded resource cache/reuse changes
in `DqixModelResources.cs`. Checks: workspace path and containment; 256x256 PNG/index
roundtrip; atomic replacement; corrupt/oversize master rebuild; index-only lookup with no
directory enumeration per miss; unavailable fingerprint retry rule; receipt/hash
verification unchanged and no per-miss `Prune`/`CacheFiles` walk.

Phase 4 (Agent 3 - application-wide scheduling and UI integration): Agent 3 lands
`DqixThumbnailScheduler.cs` and switches `Models/DqixModelPreview.cs` list, grid and
prewarm paths to scheduler+cache subscriptions (`Selected`/`Visible`/`Prefetch`/
`Background`), removes model use of `DqixModelThumbnailCache` and `DqixThumbnailStore`,
and keeps the generic store for other pages. Checks: priority order
`Selected > Visible > Prefetch > Background`; FIFO in a level; same `MasterKey` requests
coalesce to one generator call; reprioritize moves queued work; cancel removes queued and
links in-flight token; cancelled work is not unavailable; bounded queue and worker count
default 4; `WaitForShutdown` drains without a UI message loop; list/grid selection and
prewarm regressions stay green.

Phase 5 (Agent 2 - cache API and resource reuse): Agent 2 lands
`DqixThumbnailCache.cs` and completes Tier 3 resource reuse. Checks: 44x44 and grid-size
lookups after one 256x256 master do not call the generator again; master memory and
display memory copies are fresh and owned by the caller; live source/native hash mismatch
returns `Miss`; corrupt master deletes index entry and retries; display cache is
memory-only; no `Prune`/`CacheFiles` call in lookup; decoder/conversion work is reused
between thumbnail and preview loads without weakening receipts.

Phase 6 (Agent 1 - visual fidelity): Agent 1 confirms visual parity with the Phase 1
baseline (8,644 visible, same pose/pixel expectations; any diff named and justified) and
registers its generator/identity files and tests. Agent 1 writes no master/cache/scheduler
files.

Phase 9 (Agent 4 - instrumentation, benchmarks and regression verification): Agent 4
measures cold/warm row time, cache share, worker scaling at 4 and size-switch generator
call count; runs regression verification and the required full gate with output-root
isolation. Agent 4 does not change production contract files. No ROM-derived assets,
images or caches are committed.

## 9. Integration constraints

- Use existing `DqixViewerStartup.NoLinks`, `DqixModelResources.LocalPath`, exact SHA-256
  checks and workspace-private directories; do not weaken a guard to make a cache faster.
- Do not change `data/dqix-preparation-stages.json`, the coverage ledger or the export
  manifests for thumbnail work. Prepared workspace content is read-only except the
  `VIEWER_USER_DATA` master store, which is runtime application data.
- Do not build an executable, open Explorer, write the ROM or commit thumbnails/caches.
- Update this document when a shared signature changes; Agents 1, 2 and 3 must agree
  through it before one side edits a file owned by another.
