# Agent 4 check: Equipment & Items thumbnails in fc4357a (2026-12-26)

Release head: `release/v1.0-integration` at `fc4357a` (5 files, +477 / -19).
Work branch: `work/agent4-review-qa-2026-12-26` (base `0b95dcf` + merge of `fc4357a` = `a6c5fa0`).
This check read product code only. It did not edit product code. New files are only
`tests/agent4/Verify-Agent4EquipmentThumbnails.ps1`,
`tests/agent4/Verify-Agent4EquipmentThumbnailPixels.ps1` and this record.

## 1. What was run, with exit codes

| Check | Result | Exit |
| --- | --- | --- |
| `tests/agent4` audit harness on export of `fc4357a` | 55/55 pass | 0 |
| `tests/agent4` regression harness on export of `fc4357a` | 12/12 pass | 0 |
| Same two harnesses on merge `a6c5fa0` | 55/55, 12/12 (same as release head) | 0 |
| `scripts/Test-DqixMonsterSemanticViews.ps1` synthetic | PASS: 206 (201 -> 206) | 0 |
| `scripts/Test-DqixMonsterSemanticViews.ps1 -Workspace <real>` | PASS: 218 (213 -> 218) | 0 |
| `tests/workbench/Test-DqixHelperDrift.ps1` | PASS 68 checks; `DqixTextureViewer.cs` at `fc4357a` sha `399f65dd...479888` matches `helper-port-drift.json` | 0 |
| `tests/agent4/Verify-Agent4EquipmentThumbnails.ps1` (new, 38 checks) | 33 pass, 5 fail (all 5 are defect evidence) | 1 |
| `tests/agent4/Verify-Agent4EquipmentThumbnailPixels.ps1` (new, real viewer, headless, 6 checks) | 3 pass, 3 fail (D2, D3, D4) | 1 |
| GitLab pipeline `3250019739` | **could not be read** | - |

### Pipeline result (item 6)
I tried the GitLab API (`https://gitlab.com/api/v4/projects/ojsauce-group2%2Fdqix-asset-explorer/pipelines/3250019739`).
It returned HTTP 404 `{"message":"404 Project Not Found"}`. The project is private.
No `glab` CLI and no API token are present in this session; the remote is an SSH deploy
key (`git@gitlab-dqix`). **I did not see the pipeline result, the trace or the gate line
with my own eyes.** The user supplied SUCCESS / 608 s / 141 suites pass / ledger sha
`e38bf69a...769c19`. I record that as user-supplied, not as verified.

## 2. Test strengthening (item 5)

Diff `fc4357a~1..fc4357a -- scripts/Test-DqixMonsterSemanticViews.ps1`: `32 0` (32 lines
added, 0 removed). Five new `Assert` calls: worker drains; one request per row; a picture
row shows a picture; a no-picture row shows label + cause; count and selection parity
between the two modes. No check was deleted, loosened or marked skipped. The inference
gate checks are still in the file, and the real-workspace run still reports
`Real workspace inferred WeaponType is not offered` as a pass (206 synthetic, 218 real
matches the claimed 201->206 / 213->218).

Weak spot in the test (defect D5): the new tests use an 8-row synthetic fixture, below
the store queue limit of 64. They also use a PowerShell scriptblock resolver, which the
page runs on the UI thread through the Runspace fallback path (measured: 49 of 49 calls
on the UI thread). So the release test does not cover a full 100-row page, a slow
resolver, or the failure-row image index. It passes while the real page drops requests.

## 3. Real viewer method (headless, not a GUI view)

Built the real viewer off screen from the `fc4357a` worktree:
`scripts/Initialize-DqixViewerStartup.ps1` with the real prepared workspace
`...\a5bbe96f69256d97\b-0cf8eb52468f`, real universal inventory (104,031 entries), real
`DqixTextureViewer`, the real Equipment & Items tab (`DqixEquipmentItemPage`) with the
real thumbnail resolver. `EnsureModels` was invoked through reflection (same code the
Models tab calls). No window was visible to a person; no GUI check is claimed.

## 4. Item results

### Item 1 - one request per row, no decode on repaint/scroll (harness, partly FAIL)

| Case | Rows | Resolver calls | Images | UI-thread calls | Off-UI calls |
| --- | --- | --- | --- | --- | --- |
| Small page (search "Metal"), instant resolver | 49 | 49 (1 per row) | 49 | 0 | 49 |
| Same page, 60 ms per row | 49 | 49 | 49 | 0 | 49 |
| Full page (100 rows), resolver 5 ms per row | 100 | **66** | **66** | 0 | 66 |
| Real viewer, page 1 (100 rows) with real resolver | 100 | (worker) | **61** | - | - |
| Real viewer, fail-all resolver, 100 rows | 100 | **65** | 0 | - | - |

- Small page: one request per row, all off the UI thread. Repaint, scroll, `DoEvents`
  and mode switches added 0 requests. Scroll moved (item 0 top 0 -> -206 px).
- Background 60 ms per row: UI loop ran 194 times, largest UI gap 240 ms, 0 resolver
  calls on the UI thread.
- Full page: **fails** when the worker is slower than the page fill. `DqixThumbnailStore`
  (`DqixTextureViewer.cs` around line 1152) has `MaxQueued = 64` and drops the oldest
  queued key silently. The page queues 100 requests synchronously while rendering row 1.
  Result: 66 (or 65, or 61 in the real viewer) of 100 rows are never requested and show
  no cause line.
- Scriptblock resolver path: 49 of 49 calls ran on the UI thread (Runspace fallback), so
  the release test does not show off-UI decoding.

### Item 2 - the picture is the right picture (sample, PASS for models, see icon note)

- Model rows: sample of 6 equipment rows with a model resource: `equipment:20024`
  (rusty sword, p_w024), `equipment:13162`, `equipment:16256`, `equipment:21009`,
  `equipment:12193`, `equipment:20025` (Erdrick's sword, p_w025). For each row the tile
  bitmap taken from the page ImageList (48x48) had the same SHA-256 over all decoded
  pixels as the 48x48 output of `DqixModelBrowser.TryRenderResourceThumbnail` for the
  same resource. 6 of 6 identical, all non-blank. A sample of 6 is a sample, not all rows.
  Limit: the tile is produced by that same method, so this shows the tile is that path's
  output, not that the path picks the right model for every row.
- Pixel images inspected (exported PNGs, not a GUI): `equipment_20024` looks like a
  sword sprite; `equipment_18000` looks like a ring.
- Icon rows: the icon path in `EquipmentIconThumbnail` calls `FindTextureAsset` first.
  In the real index, every resolved equipment/item icon (358 rows: 53+285 canonical
  texture rows + 17 blank rows) took the canonical-texture branch (`library.ReadNative`
  of an unpacked PNG asset). The claimed sprite path (`DqixSpritePreview.Load` +
  `RenderFrame(0)`) was taken 0 times. For `equipment:18000` (`d_c000.spr` -> asset
  `d_c000_f000_part00_...png`, 16x16, 140 opaque pixels) the tile is a non-blank ring.
  For `equipment:13170` (`d_b170.spr`) the canonical asset `al_qu_f000_part03_...png` is
  8x8 and fully transparent; the tile is 48x48 with 0 opaque pixels and the cause line is
  empty. The sprite's own frame (`RenderFrame(0)`) is 24x24 with 51 opaque pixels, so a
  usable sprite exists but is not used.

### Item 3 - the no-picture path is honest (FAIL)

- Label, cause text and tooltip are correct: mixed page with 17 rows that fail to decode
  kept all 49 labels, the 17 rows showed the cause in the label, the text and the tooltip
  (`ThumbnailLabels` excludes the cause line).
- **But all 17 failed rows had `ImageIndex = 0`** and showed the image at index 0, which
  belongs to another row (harness: 17 of 17; `No-picture rows never show another row picture`
  FAIL). Cause: `DqixEquipmentItemPage.cs` near line 683:
  `int imageAt = -1; thumbnailImageIndex.TryGetValue(key, out imageAt);` - on a miss the
  `out` parameter sets `imageAt = 0`. With an empty ImageList the control reports -1, so
  this only appears once any row has a picture.
- Real viewer: `equipment:12170` (wonder helm, cause "No model or icon resource is
  attached to this equipment or item.") showed image index 0; the saved tile
  `equipment_12170.png` is a purple icon that belongs to another row.
- Real viewer fresh start: `equipment:20024` before the Models tab exists had cause
  "Model thumbnail unavailable: The model viewer is not ready." and still had a tile
  (`hasTile=True`, 6 images from other rows), again image index 0 of another row.
- Pixel script final result: 6 checks, 3 pass, 3 fail. Passes: explicit
  `RefreshThumbnails` after the Models tab gives the picture; model tile pixels equal
  the preview path for 6 of 6 sample rows; `equipment:18000` icon tile is visible.
  Fails: `equipment:20024` before the Models tab shows a tile with the not-ready cause
  (D2+D3); after visiting the Models tab and re-rendering the search the same row still
  shows the not-ready cause (D3); `equipment:13170` blank tile with no cause (D4).
- Full page: 35 rows that were never requested (queue drop) showed image index 0 and 0
  rows showed a cause line. So a dropped row shows another row's picture and no cause.

### Item 4 - parity of both modes (PASS, one model-row gap)

Measured in list mode and thumbnail mode with the real index (2,122 equipment rows):
100 rows per page, 22 pages, page label `1-100 of 2122`, sort Name / ItemId / Category /
ModelAvailability, filter type + Category (weapon -> 268 rows), search `Rusty Sword`
-> 2 rows both modes, shared selection, Enter in both modes opens `fat:6449!889`, Back
(Alt+Left) in thumbnail mode returns, and `ViewMode=thumbnails` and `list` are restored
in a new page from `equipment-item-view.json`. No mismatch found.
Gap (defect D3): on a fresh start, if the Equipment & Items tab is opened before the
Models or Player Preview tab was ever opened, `ModelBrowser` is `null` (it is created
only in `EnsureModels()`), so model rows show "Model thumbnail unavailable: The model
viewer is not ready." and no pictures until the Models tab is visited; even after
visiting it, `RefreshThumbnails()` is only called from `AllFilesBrowser.SummaryChanged`,
so pictures stay empty until something else triggers a refresh.

## 5. Defects (owner: Agent 2 unless noted)

1. **D1 - Queue overflow drops requests silently (blocking).** `DqixThumbnailStore`,
   `DqixTextureViewer.cs` ~1152, `MaxQueued = 64`, drop-oldest. A 100-row page loses
   34-39 rows when decode is slower than fill (harness 66/100, real viewer 61/100,
   fail-all 65/100). Dropped rows get no cause line.
2. **D2 - Failed/unrequested row shows another row's picture (blocking).**
   `DqixEquipmentItemPage.cs` ~683, `TryGetValue(key, out imageAt)` leaves `imageAt = 0`
   on a miss. Harness 17/17 failed rows and 35/35 dropped rows pointed at image 0.
   Real viewer `equipment:12170` showed a foreign purple icon.
3. **D3 - Model rows not ready before the Models tab and sticky afterwards (blocking
   for first use).** `ModelBrowser == null` before `EnsureModels()`; after visiting the
   Models tab the outcome stays "not ready" through a re-render; `RefreshThumbnails()`
   is only called from `AllFilesBrowser.SummaryChanged`, so pictures appear only after
   an explicit refresh.
4. **D4 - Icon-only rows with a transparent canonical texture show a blank tile with no
   cause (blocking for those rows).** 17 of 700 icon-only rows (2 equipment, 15 item)
   resolve to an all-transparent canonical PNG; the code does not fall back to the
   sprite frame. Example `equipment:13170` (`d_b170.spr`). Also the claimed sprite path
   is dead code for every resolved icon row in this index (0 of 358 take it).
5. **D5 - Test suite covers only the easy path (non-blocking alone, but the 201->206 and
   213->218 counts overstate coverage).** 8-row fixture (< 64), scriptblock resolver on
   the UI thread, and no assertion on failed-row image index; so it passes with D1 and
   D2 present. Owner: Agent 2 test change; Agent 4 notes it.

Blocking call: D1 and D2 break the claims "one request per row" and "the no-picture path
shows no other row's picture / no fabricated image". D3 and D4 break first-open and 17
icon-only rows. The thumbnail feature claim should not be accepted as complete until
D1-D4 are fixed and the suite exercises a full page.

## 6. What I could not check

- GitLab pipeline `3250019739` (API 404, no token): not seen by me.
- GUI: no visible window was opened or inspected by a person.
- Sample sizes: 6 model rows checked pixel-for-pixel; 2 icon rows inspected in detail;
  counts for the other icon rows come from the resolver's branch counts, not pixels.
- The on-disk semantic index in the workspace is generator 1.2 (uncommitted work), not
  1.1; counts in section 4 use that index (944 equipment, 1,178 items).
