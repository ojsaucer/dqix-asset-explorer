# Thumbnail "unavailable" with a valid preview, 2026-12-27

Checked release `dd89b9c4fd9ef05f950dad773cffbe4dc0e73303`. While this report was
written, `gitlab-dqix/release/v1.0-integration` advanced to
`8a405242b646c644b9f5326e2a387445d8b98af6` ("Support tools and verified empty
placeholders in the app"). `git diff dd89b9c 8a40524` changes only
`src/DqixDesktop/Shell/AllFilesPage.cs`,
`src/DqixDesktop/Shell/DqixEquipmentItemPage.cs` (adds `EquipModelPreview`),
`tests/Test-DqixCoverageClassificationViews.ps1` and `tests/registry.json`. No
model conversion, thumbnail, raster or preview file changed. All numbers below
were measured on `dd89b9c`.

Inputs were the read-only USA ROM with SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
and a temporary copy of Jay's `b-251d452f2153` prepared workspace. Jay's
original workspace was not modified. All checks were headless. No product
code was changed, no executable was built and no window was opened. No
ROM-derived asset is in this report or commit; only model ids, hashes, counts
and rendered-pixel counts are cited.

The working files are in `%TEMP%\a4-thumb-dd89b9c` and the temporary workspace
copy is `%TEMP%\a4-large-2680534-f6b7\b-251d452f2153`. The real production
classes were called from the checked-out desktop assembly: `StartupService.Open`,
`DqixModelIndexCache.Open` (8,804 contexts), `DqixModelResources.LoadThumbnail`,
`DqixModelResources.Load` and the private
`DqixModelBrowser.RenderModelThumbnailCore` at the real grid image sizes
(102x94 Small, 134x132 Medium, 174x176 Large, 48x48 equipment) and at 102x94 for
the sweep.

## What the live cache shows for the three screenshots

Jay's read-only `VIEWER_USER_DATA\model-cache\thumbnails-v1` holds 35,126
`.png` and 1,465 `.unavailable` files. Of the `.unavailable` files, 145 were
written on 2026-12-27 (70 at 174x176, 44 at 102x94, 26 at 134x132, 5 at 48x48).
All 145 carry the current fingerprint: `dqix-model-thumb-1` /
`dqix-model-raster-8` / `dqix-animated-dae-10-sbc-node-visibility` /
converter `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`.
They cover 89 different context ids of Jay's index and 86 different source
rows (the four `ms07_shinra_ew*` rows share one source/native hash pair).

A `.unavailable` file is a failure sentinel. `RenderModelThumbnailCore` checks
it first: `if (thumbCache.IsFailed(key, fingerprint)) return null;`
(`src/DqixDesktop/Models/DqixModelPreview.cs:3277`). `IsFailed` compares the
file text with the whole fingerprint (`Shell/DqixBrowserAdapter.cs:317-329`).
The sentinel is only replaced or removed when the fingerprint changes or the
row later renders. The tile draws red "unavailable" when its item has an error
(`DqixTextureViewer.cs:1655-1657`); the Models tab sets that error to
"preview unavailable" when the thumbnail worker returns null
(`DqixModelPreview.cs:2668, 2778, 2846`).

### Example rows in Jay's cache and on a clean cache

| Row | Source | Today sentinel files | Clean-cache thumbnail (real core) | Clean-cache full preview |
| --- | --- | --- | --- | --- |
| `eb0100` idx 12 | `data\bin\btarc.nsarc > eb0100.chr > eb0100.nsbmd` | 134x132 at 00:49:59; 174x176 at 00:55:58 | bitmap at every size: 102x94 2,899 px, 134x132 4,949, 174x176 8,338, 48x48 685 (102x102 2,870) | visible, 3,780 px at 256x192 |
| `s256d` idx 439 | `data\chara_sub\s256d.chr > s256d.nsbmd` | 174x176 at 01:04:57 | bitmap at every size: 102x94 4,696, 134x132 9,268, 174x176 16,472, 48x48 1,286 (102x102 5,534) | visible, 11,627 px |
| `b018120` idx 554 | `data\effect\b018120.chr > b018120.nsbmd` | none | bitmap, 102x102 1,382 (44x44 404); halfway pose at 174x176 4,057 | visible, 9,681 px |
| `b018030` idx 550 | `data\effect\b018030.chr > b018030.nsbmd` | 174x176 at 01:09:31 | bitmap, 102x102 901 (ignore-alpha fallback); 174x176 2,629 | visible, 1,532 px |
| `b018110` idx 553 | `data\effect\b018110.chr > b018110.nsbmd` | 174x176 at 01:09:35 | bitmap, 102x102 3,501 (halfway pose); 174x176 10,451 | visible, 12,181 px |
| `b018130` idx 555 | `data\effect\b018130.chr > b018130.nsbmd` | 174x176 at 01:09:42 | bitmap, 102x102 5,675 (halfway pose); 174x176 16,874 | visible, 8,651 px |

Pixel counts are non-background pixels (background 28/32/42) at the stated
size. `b018000`, `b018010`, `b018020`, `b018040`, `b018050` and `b018120` had
no sentinel from today and all render on the clean cache; for example
`b018000` gives real-core bitmaps 174x176 2,027 px, 134x132 1,195, 102x94 673,
48x48 204, and preview 1,658 px.

Real-core bitmaps were run at all four grid/equipment sizes for `eb0100`,
`s256d`, `b018000` and `b018010`, and at 102x102/44x44 for the other effect
rows. The 174x176 pixel counts for `b018030`, `b018110`, `b018130` and the
`b018120` halfway row come from the exact rule replication of
`RenderModelThumbnailCore` at 174x176; the real-core 102x102 results agree
with it.

Of the 86 rows with a sentinel written today, a clean-cache rerun gives:

| Clean-cache result | Rows | Groups |
| --- | ---: | --- |
| Thumbnail bitmap visible and preview visible | 31 | bin 9, chara_sub 11, effect 6, pack_lv5 5 |
| Thumbnail null and preview load fails "Empty geometry" | 55 | chara 34, effect 20, chara_sub 1 |

So 55 of today's 86 marked rows are not "valid preview" rows at all: both
paths fail (Section 2, Class B). The 31 remaining rows, which include
`eb0100`, `s256d`, `b018030`, `b018110` and `b018130`, draw pixels on both
paths on a clean cache. Their tile "unavailable" comes from the persisted
sentinel alone.

## 1. Thumbnail path and full preview path for each example

`RenderModelThumbnailCore` (`DqixModelPreview.cs:3227`) calls
`resources.LoadThumbnail(context, token, null)`; for a context with
animations this asks the converter for the rest pose only (cache key suffix
`rest-pose-only-v1`, `DqixModelResources.cs:2658`) and gets a mesh with
`Clips.Count == 0`. The full preview calls `resources.Load(...)`
(`includeAnimations: true`) and then `Present` / `PresentSoftware` at 256x192
(`DqixModelPreview.cs:4182, 4296`).

### `eb0100` (idx 12, screenshot 1)

Inventory: `data\bin\btarc.nsarc > eb0100.chr > eb0100.nsbmd`, native
`TEXTURE_EXPORT\assets\a007992\files\eb0100.nsbmd`, 1 bca + 1 bma.

| Aspect | Thumbnail path | Full preview path |
| --- | --- | --- |
| Decode | `LoadThumbnail`: rest-pose-only conversion. Mesh 17 parts, 100 triangles, 152 vertices, 25 joints, 0 clips, 17 material tracks. 17/17 textures decoded. | `Load`: full conversion with animations. Same parts/tris/verts/joints; 1 clip `eb0100`, 32 frames, 60 Hz, 0.517 s, 25 tracks; material tracks 17. Attached animations: 1 skeletal, 1 colour, 0 unavailable. 17/17 textures decoded, 0 errors. |
| Texture binding | `ThumbnailTextures` (`DqixModelPreview.cs:3198`): keyed by material index, checks each SHA-256, skips a mismatching file. 17 material slots mapped. | `PartTexture` -> `LoadPartTexture` (`DqixModelPreview.cs:3847, 3857`): keyed by texture path, checks SHA-256 and refreshes a changed hash. 17 material slots, 0 errors. |
| Face culling | `ThumbnailRasterOptions` (`DqixModelPreview.cs:3185`): `TwoSided=false, HonorDoubleSided=true, FallbackTwoSidedWhenBlank=true`; supersample 1 for 102x94/134x132/174x176 (6 only at <=64 px). | `raster` (`DqixModelPreview.cs:638`): `TwoSided=false, HonorDoubleSided=true, FallbackTwoSidedWhenBlank=true`, supersample 1. Same culling rules. |
| Alpha rule | Rest frame with real alpha first (`FallbackIgnoreAlphaWhenBlank=false`). It is visible (2,870 px at 102x102; 2,899 at 102x94), so no fallback stage runs. | Single rest render with `FallbackIgnoreAlphaWhenBlank=true`; visible 3,780 px, so no blank fallback runs. |
| Clip / rest pose | Rest pose, no clip loaded, no pose call. | Rest pose at t=0; clip 0 frame 0 renders the same 3,780 px. Halfway pose would give 4,531 px. |
| Bounds / camera | `DqixModelThumbnailFraming.Frame` at yaw 0.5, pitch 0.15: center (-0.037, 3.579, 0.082), radius 16.29, distance 44.304 (102x102). Mesh bounds center (0, 3.939, 0), size 31.616 x 15.57 x 31.616, not empty. | `DqixModelCameraBounds.Fit` then yaw 0.5, pitch 0.15, `Fit(256/192)`: center (0, 3.939, 0), radius 23.673, distance 68.046. Same mesh bounds. |
| Path to "unavailable" | On a clean cache: none, bitmap returned. In Jay's cache: `IsFailed` returns true for the 134x132 and 174x176 keys (`DqixModelPreview.cs:3277`) -> null before any load. | Never "unavailable"; preview does not read the thumbnail sentinel. Renders visible pixels. |

Exact cause for `eb0100`: a persisted failure sentinel written by the
thumbnail catch-all after a runtime exception (Section 2, Class A). The model
data is good on both paths at every tile size.

### `s256d` (idx 439, screenshot 2)

Inventory: `data\chara_sub\s256d.chr > s256d.nsbmd`, native
`TEXTURE_EXPORT\assets\a002190\files\s256d.nsbmd`, no animation members.

| Aspect | Thumbnail path | Full preview path |
| --- | --- | --- |
| Decode | Mesh 1 part, 2 triangles, 4 vertices, 1 joint, 0 clips, 0 material tracks. 1/1 texture decoded. Because the context has no animations, the cache key has no `rest-pose-only-v1` suffix (`DqixModelResources.cs:2658`); thumbnail and preview use the same model-cache directory for this row. | Same mesh and bounds; 1/1 texture decoded, 0 errors; attached animations none. |
| Texture binding | 1 material slot mapped, SHA-256 ok. | 1 material slot resolved by path, SHA-256 ok. |
| Face culling | Same options as above (`TwoSided=false, HonorDoubleSided=true, FallbackTwoSidedWhenBlank=true`, supersample 1). | Same options. |
| Alpha rule | Rest real alpha visible (5,534 px at 102x102; 4,696 at 102x94); no fallback. | Rest with ignore-alpha fallback enabled visible, 11,627 px; fallback not needed. |
| Clip / rest pose | Rest pose; no clips. | Rest pose; no clips. |
| Bounds / camera | Thumbnail camera center (1.395, 14.831, -0.732), radius 17.076, distance 35.203 (102x102). Mesh bounds center (-11.267, 3.754, 0) size 22.533 x 22.511 x 0. | Preview camera center (0, 15.009, 0), radius 15.925, distance 45.777. Same mesh bounds. |
| Path to "unavailable" | Clean cache: bitmap returned at 102x94, 134x132, 174x176, 48x48. Jay's cache: `IsFailed` true for the 174x176 key (01:04:57) -> null. | Never unavailable; renders 11,627 px. |

Exact cause for `s256d`: the same Class A race-written sticky sentinel. It is
not caused by the missing clips, the texture binding, culling, alpha or
bounds. Nearby rows `s257c`, `s257e`, `s258c` and `s261` had no sentinel and
draw fine, which matches the clean-cache result; other tiles on the page had
their own sentinels, including `s065b` (Class B, no mesh).

### `b018120` (good tile, screenshot 3) and nearby `b018030`, `b018110`, `b018130`

Inventory `b018120`: `data\effect\b018120.chr > b018120.nsbmd`, native
`TEXTURE_EXPORT\assets\a002312\files\b018120.nsbmd`, 1 bca + 1 bta + 1 bma.
The converted preview mesh has 1 clip named `b018120` with 23 frames at
60 Hz (0.367 s), 29 tracks; no 23-entry clip list was found in the data (the
number 23 matches the frame count). `b018030`, `b018110` and `b018130` each
also have 1 bca clip (30, 21 and 15 frames).

| Aspect | Thumbnail path (all four effect rows) | Full preview path (all four) |
| --- | --- | --- |
| Decode | Rest-pose-only conversion. `b018120`: 25 parts, 190 tris, 384 verts, 29 joints, 0 clips, 25 material tracks, 25/25 textures decoded. `b018030`: 2 parts, 48 tris, 3 joints, 2/2 textures. `b018110`: 9 parts, 104 tris, 11 joints, 9/9 textures. `b018130`: 5 parts, 224 tris, 7 joints, 5/5 textures. | Full conversion: `b018120` 1 clip 23 frames, attached 1 skeletal + 1 material + 1 colour; `b018030` clip 30 frames; `b018110` clip 21 frames; `b018130` clip 15 frames. Textures decoded: 23 unique files for 25 `b018120` material slots (shared files), 2, 9 and 5 for the others; 0 errors. |
| Texture binding | `ThumbnailTextures` keyed by material index, SHA-256 checked: 25, 2, 9 and 5 slots mapped. | `PartTexture` keyed by path, SHA-256 refreshed on mismatch: all slots resolved, 0 errors. |
| Face culling | Same culling options; `b018*` parts are single-sided (`DoubleSided=false` in the mesh parts), so back faces are culled in both paths. | Same. |
| Alpha rule | Rest frame with real alpha: 0 px for all four (`b018*` materials have native alpha 0 at rest). Then halfway pose of clip 0 with real alpha: `b018120` 1,382 px (102x102), `b018110` 3,501, `b018130` 5,675; `b018030` still 0, so it falls through to the rest frame with the ignore-alpha fallback: 901 px. All four return a bitmap. | Rest render has `FallbackIgnoreAlphaWhenBlank=true`, so the rest frame is already visible with the opaque fallback: 9,681 px (`b018120`), 1,532 (`b018030`), 12,181 (`b018110`), 8,651 (`b018130`). The blank-rest pose fallback is not used. |
| Clip / rest pose | Rest pose mesh; when the rest real-alpha frame is blank, the core reloads with animations and poses clip 0 at `FirstClipFallbackTime` (half the clip duration): 0.183 s for `b018120` (material frame 11), and applies material animation (`DqixModelPreview.cs:3397-3423`). | Rest pose at t=0 with full clip data loaded; clip playback can then pose frames (e.g. frame 10 of 22). The blank-rest fallback would pose clip 0 at half duration without material animation (`ApplyBlankRestFallbacks`, `DqixModelPreview.cs:5764`). |
| Bounds / camera | Thumbnail framing uses the current pose bounds. `b018120` rest: center (0.598, 22.568, -4.395), radius 57.967, distance 126.626 (102x102); halfway pose bounds center (2.591, 30.656, -3.585) size 78.645 x 69.261 x 66.462. `b018030` rest: center (8.901, 30.187, 10.429), radius 55.986, distance 108.5 (102x102; halfway bounds center 2.116, 27.719, 14.563). `b018110` and `b018130` also fit finite non-empty bounds. | Preview `Fit`: `b018120` center (2.005, 25.602, -5.686), radius 59.442, distance 170.862; `b018030` center (2.119, 27.715, 14.56), radius 54.898, distance 157.801; `b018110` center (0, 19, 0.356), radius 46.374; `b018130` center (0, 24, 80), radius 32.59. No empty bounds. |
| Path to "unavailable" | Clean cache: bitmap returned for all four. Jay's cache: `b018120` has no sentinel and is fine. `b018030`, `b018110`, `b018130` have 174x176 sentinels (01:09:31, 01:09:35, 01:09:42); `IsFailed` returns true at `DqixModelPreview.cs:3277` -> null. | Never unavailable; every one renders visible pixels. |

Exact cause for `b018120` being good: no failure sentinel was written for it,
and its thumbnail is produced through the halfway real-alpha fallback. Exact
cause for `b018030`, `b018110` and `b018130`: the same Class A sticky
sentinel as `eb0100` and `s256d`. Their alpha-0 rest pose changes which
thumbnail fallback stage draws pixels (halfway real alpha, or ignore-alpha
for `b018030`), but it never returns "unavailable"; the preview and thumbnail
both return pixels on a clean cache.

## 2. Cause classification

### Class A -- sticky failure sentinel from the shared model-cache prune race

This is one root cause for all 31 "clean cache draws both paths" rows among
today's 86, including the screenshot examples `eb0100`, `s256d`, `b018030`,
`b018110` and `b018130`. It is a real product defect, not a data defect.

1. `DqixModelResources.LoadCore` holds a mutex only per cache key
   (`Local\DQIXModel-<hash(cache + key)>`, `DqixModelResources.cs:2673`).
   Different models load under different mutexes in different workers: the
   Models prewarm thread (`DqixModelThumbnailPrewarm`, `RunPrewarmJob`,
   `DqixModelPreview.cs:3064`), the grid tile store workers, and full preview
   loads.
2. On a cache hit, `LoadCore` runs `VerifyReceipt(destination, key, token)`
   (`DqixModelResources.cs:2368, 2689`), which reads `receipt.json` and hashes
   every file in that cache directory.
3. On a cache miss, `LoadCore` calls `Prune()` (`DqixModelResources.cs:2433,
   2694`) inside the same per-key mutex. `Prune()` lists every hash directory
   in the shared cache, sums all files, and deletes the oldest unpinned
   directories until at most 48 directories (and 402 MB) remain. No lock
   stops a second worker's `Prune()` from deleting a directory while the
   first worker is verifying or writing it. Only the current full-preview
   model directory is pinned (`PinCurrentModelCache`, `DqixModelPreview.cs:3839`;
   `PinCacheDirectory`, `DqixModelResources.cs:2416`); a directory used by a
   thumbnail cache hit is never pinned.
4. The thrown exception (`FileNotFoundException`, `DirectoryNotFoundException`,
   `UnauthorizedAccessException`, or `InvalidDataException: Reparse-point path
   rejected` from `CacheFiles`) reaches the catch-all in
   `RenderModelThumbnailCore` (`DqixModelPreview.cs:3470-3482`). That catch
   writes `.unavailable` with the exact fingerprint and returns null. The next
   call hits `IsFailed` (`DqixModelPreview.cs:3277`) and returns null until
   the fingerprint changes. There is no retry for a sentinel hit.

Headless reproduction on `dd89b9c`:

- Cache-hit eviction race, plain resource: target `eb0100` was the oldest of
  49 cache directories. Thread A called `LoadThumbnail(eb0100)` (cache hit,
  receipt verification). Thread B converted one more filler row 20 ms later,
  which called `Prune()` and deleted the oldest directory. Thread A failed
  after 789 ms with
  `FileNotFoundException: Could not find file '...\VIEWER_USER_DATA\agent4-race-2\52ba13e2...';`
  Thread B succeeded (844 ms).
- Same race through the real `RenderModelThumbnailCore` for `eb0100` at
  174x176 in a fresh cache directory: the core returned null after 887 ms and
  wrote `thumbnails-v1\7e7fd908...unavailable` with the current fingerprint
  text (context id and hashes from the temporary copy; same structure as
  Jay's 359-byte files). The second call on the same browser returned null in
  1.38 ms (`IsFailed`). A full preview of `eb0100` then loaded and drew
  3,780 px.
- Concurrent fresh conversions: 2 threads, 110 `LoadThumbnail` attempts on
  `data\chara_sub\s*` rows, shared 48-entry cache. Result: 99 OK, 11 failed
  (66.6 s total). Errors were `UnauthorizedAccessException: Access to the path
  'material-0-0.png'` / `'receipt.json'` / `'s260.dae'` is denied, and
  `InvalidDataException: Reparse-point path rejected:
  ...\<hash>\conversion.json` / `...\material-0-4.png` /
  `...\r01m01gds11.png`. With the real core these exceptions take the same
  `MarkFailed` path.

This explains the burst pattern in Jay's cache today: sentinels appear in
runs at 00:49-00:59, 01:04-01:19, grouped by page/size, mixed across pages
and unrelated model kinds, while later clean runs of the same rows succeed.
The same row can also fail at one size and pass at another because each size
has its own key and because timing differs.

### Class B -- no standalone mesh: both paths fail "Empty geometry"

55 of today's 86 sentinel rows (34 `data\chara\` rows such as `ms00_moon_c`,
`ms07_shinra_c`, `sp_*`; 20 `data\effect\` rows such as `b021041`, `b100041`;
1 `data\chara_sub\` row `s065b`) fail the thumbnail and the preview the same
way. Both `LoadThumbnail` and `Load` throw

`InvalidDataException: Empty geometry: the converter exported no mesh. This resource has no standalone 3D surface to display.`

at `Models/DqixModelGeometry.cs:381` because the converter DAE has zero
`<geometry>` elements. Running the bundled converter by hand on
`ms00_moon_c`, `ms07_shinra_ew`, `ms_gnebula_c` and `s065b`, with and without
`--all-animations`, exits 0 and writes a DAE with 0 geometries, 0 materials
and 0 animations. The tile says "unavailable" and the preview cannot render
these rows either (preview load fails with the same exception). These rows
are not "valid preview" defects. Their sentinels are written by the same
catch-all path, but the sentinel is not the reason the preview is empty.

### Not a cause: thumbnail versus preview render rules

The two paths differ in several ways, but none of them produced "unavailable"
on a clean cache in these tests:

- The thumbnail uses rest-pose-only conversion (no `--all-animations`),
  preview loads full animations.
- Thumbnail textures are keyed by material index with strict SHA skip;
  preview textures are keyed by path and refresh a changed hash.
- The thumbnail tries real alpha first, then the halfway clip-0 pose with
  material animation and real alpha, then the ignore-alpha rest frame, then
  the posed ignore-alpha frame. The preview always renders rest with
  ignore-alpha enabled and only then poses clip 0 at half duration.
- Framing differs: thumbnail uses `DqixModelThumbnailFraming` on the current
  mesh/pose; preview uses `DqixModelCameraBounds.Fit` at 256x192.

For the alpha-0 effect rows these differences change which pose draws the
pixels (for example `b018110` uses the halfway pose in the thumbnail and the
ignore-alpha rest frame in the preview), but `RenderModelThumbnailCore` still
returns a bitmap. No tested row returned null because of pose, alpha, culling,
texture binding or framing.

### Summary of causes

| Cause | Rows today | Examples | Same root cause? |
| --- | ---: | --- | --- |
| Class A: prune-race exception written into sticky `.unavailable` sentinel | 31 of 86 distinct rows | `eb0100`, `s256d`, `b018030`, `b018110`, `b018130`, plus 26 more | Yes, one root cause for all 31 |
| Class B: converter produces no geometry; both paths fail | 55 of 86 distinct rows | all `ms*`, `s065b`, `b02*`, `b10*` etc. | Different cause (input/converter geometry, not sentinel-only) |

## 3. Rows that fail the thumbnail path while a full preview draws pixels

Full 8,804-row rendering was not run; that would be many hours of converter
work. I ran a bounded uniform random sample of 120 rows (seed 20261227) from
the 8,804-row index and, separately, all 86 distinct rows that have a
sentinel from today in Jay's cache. Both sets used a clean cache (no
`.unavailable` files) and the production rules on `dd89b9c`: the real
`RenderModelThumbnailCore` at 102x94, and for preview
`resources.Load(context, ..., includeAnimations: true)` plus the preview
raster and blank-rest fallbacks at 256x192. A row was "preview visible" when
the final preview frame had non-background pixels.

| Set | Rows | Thumb null + preview visible | Both visible | Both fail |
| --- | ---: | ---: | ---: | ---: |
| Random sample (seed 20261227) | 120 | **0** | 118 | 2 |
| Rows with a 2026-12-27 sentinel (targeted) | 86 | **0** | 31 | 55 |

The sample is a sample, not a total. With 0 of 120 observed, the one-sided
95% upper bound is about 2.5% of rows (roughly 220 of 8,804) by the rule of
three, if the sample is representative. The sample contained 67 `map`, 30
`pack_lv5`, 19 `effect` and 4 `chara_sub` rows; it contained no `chara`, `bin`,
`event_lv5` or `enemy` rows, so the bound applies to the sampled mix. The
targeted 86-row set covers `chara`, `bin`, `effect`, `chara_sub` and
`pack_lv5`.

The two sample failures were both "Empty geometry" in both paths:
`z064011` (idx 1758, `data\effect\z064011.chr > z064011.nsbmd`) and
`F06M0000.nsbmd` (idx 3722, `data\map\F06.amdj > F06M0000.nsbmd > decoded.nsbmd`).

Conclusion: on clean caches and current rules I found no model row where the
thumbnail path fails while the preview could draw pixels. Every "unavailable
with valid preview" tile in Jay's cache is explained by a Class A sticky
sentinel, not by a render-rule difference. If the 8,804 rows were swept fully,
more Class A rows are not visible to a clean-cache sweep because they are
timing-dependent; rows that already carry today's sentinels are the 31 rows
listed above.

## 4. What a "first animation clip" default would change

Whole-inventory facts from the 8,804-row index:

- Rows with at least one animation member in the inventory (bca): **2,358**
  of 8,804 (26.8%). All rows with any animation member have at least one bca.
  Converted clips exist only for rows with a loaded mesh; in the 120-row
  sample, every loaded row with bca (26 rows) produced the same number of
  clips as bca members (1 to 4). In the 31 valid-preview rows from today's
  sentinels, 16 produced clips equal to bca members; one row (`b020040` idx
  566) has 1 bca but 0 converted clips.
- A full converted-clip count for all 8,804 rows was not run; 2,358 is the
  exact count of inventory rows that have at least one bca clip source.

Tested "first frame" means clip 0 at t = 0 (pose time 0, material frame 0),
with thumbnail camera and real-alpha thumbnail rules at 102x94. "Rest pose
invisible" means the rest frame under those real-alpha rules has 0 visible
pixels. Results:

| Set | Rows with clips > 0 | Rest visible, clip0 frame 0 visible | Rest invisible, clip0 frame 0 visible | Rest invisible, clip0 frame 0 invisible |
| --- | ---: | ---: | ---: | ---: |
| Random sample (120) | 26 | 13 | **0** | 13 |
| Today's valid-preview rows (31) | 16 | 8 | **0** | 8 |

No row in either set has a clip whose first frame (t = 0) draws visible
pixels where the rest pose does not. The rows with an invisible rest pose are
animated effect rows whose clip 0 is also invisible at frame 0
(`b016010`, `b022010`, `em1810`, `et0051`, `et1150`, `ev135300030`,
`ev180003000`, `z002000`, `z010010`, `z023130`, `z042110`, `z049000`,
`z076120` in the sample; `eb0321` twice, `eb0290`, `b008000`, `b018030`,
`b018110`, `b018130`, `b019030` among today's rows). Their thumbnails are
still visible today because `RenderModelThumbnailCore` falls back to the
halfway frame or the ignore-alpha frame.

What a first-clip default would change:

- It would change the chosen pose for thumbnails of the 2,358 rows with a
  bca source (all loaded ones have clips). In the sample this is 26 of 120
  rows.
- Among rows that fail the thumbnail while the preview is visible, there are
  0 in both tested sets; therefore 0 failing rows have a clip whose first
  frame draws visible pixels where the rest pose does not.
- For the 13 sample rows and 8 today rows whose rest pose is invisible, clip
  0 frame 0 is also invisible. A naive "pose clip 0 at frame 0" default would
  not produce visible pixels for them; the existing halfway and ignore-alpha
  fallbacks would still be required. Only a "first visible frame" rule could
  draw them from the clip, and that was not tested here.
- For the 55 rows in today's set that fail with "Empty geometry", conversion
  yields no mesh and no clips; a first-clip default cannot change them.

## Not run: items that need a real window or manual look

- Opening the Models tab on Jay's desktop and watching the grey checker tile
  and red "unavailable" text at the real DPI; checking the captions on the
  screenshots (for example the "23 clips" label versus the 1 clip with 23
  frames measured here).
- Re-running Jay's exact browsing sequence with the real window, prewarm and
  scrolling to see the prune race in the GUI and to confirm the timing in a
  live session.
- Watching the preview animation play (frame 10/22 or the purple glow and
  sepia card) and comparing it by eye with the clean-cache renders.
- Any change to product code, tests, registry, ledger files or an executable
  build.

## Defects found

1. `DqixModelResources.Prune()` (`src/DqixDesktop/DqixModelResources.cs:2433-2447`)
   runs inside a per-key mutex while a second cache key can run `Prune()` at
   the same time. It deletes unpinned cache directories without a shared
   lock, so a concurrent `LoadCore` hit verification (`VerifyReceipt`, line
   2368) or fresh conversion can lose its directory or files. Reproduced with
   `FileNotFoundException`, `UnauthorizedAccessException` and
   `InvalidDataException: Reparse-point path rejected` in 11 of 110 concurrent
   attempts.
2. `RenderModelThumbnailCore` (`src/DqixDesktop/Models/DqixModelPreview.cs:3277, 3470-3482`)
   persists every non-cancel exception as a `.unavailable` sentinel and then
   returns null on every later request until the fingerprint changes. A
   transient IO or race failure therefore becomes a permanent "unavailable"
   tile even though the preview and a clean-cache thumbnail draw fine.
3. Not a defect but a caveat for the report: 55 of the 86 rows with a
   sentinel from today have no standalone mesh; `Load` and `LoadThumbnail`
   both fail the same "Empty geometry" check. The tile is accurately
   unavailable for them because the preview cannot draw them either.

Suggested next action for the developers (not done here): add one shared cache
lock or pin every directory used by an in-flight load/verify so `Prune()`
cannot delete a directory in use; and do not keep a permanent failure
sentinel for transient exceptions (retry later or record the failure reason,
with only the empty-mesh check being definitive). A raster-version bump
would clear old sentinels but would not fix the race.

## Reproduce notes

- Temp scripts: `%TEMP%\a4-thumb-dd89b9c\stress.ps1` / `Stress.cs` (race),
  `sweep1.ps1` / `Sweep.cs` (real core + preview per row),
  `probe.ps1`, `probe2.ps1`, `probe3.ps1` (example path comparison),
  `today_idx.txt` (86 rows), `sample120_idx.txt` (120 rows).
- Index cache: rebuilt in the temporary workspace copy; 8,804 contexts.
- No ROM file was written; the input ROM was opened read-only. Jay's
  workspace was read only for cache evidence. All new cache directories were
  under the temporary workspace copy's `VIEWER_USER_DATA\agent4-*`.
