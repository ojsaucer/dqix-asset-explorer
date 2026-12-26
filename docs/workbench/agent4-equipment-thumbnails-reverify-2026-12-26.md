# Agent 4 re-verify: Equipment & Items thumbnails in 5ba1e09 (2026-12-26)

Release head checked: `release/v1.0-integration` at `5ba1e09` (4 files, +225/-19:
`src/DqixDesktop/DqixTextureViewer.cs`, `src/DqixDesktop/Shell/DqixEquipmentItemPage.cs`,
`scripts/Test-DqixMonsterSemanticViews.ps1`, `tests/workbench/helper-port-drift.json`).
Work branch: `work/agent4-review-qa-2026-12-26` (merge of `5ba1e09` = `0d68eb4`).
This turn edited only `tests/agent4/Verify-Agent4EquipmentThumbnailPixels.ps1` (one
stale D3 check) and added this record. No product code was edited.

## 1. Change to my tests

One check changed in `tests/agent4/Verify-Agent4EquipmentThumbnailPixels.ps1`:
- Old check: "Before the Models tab exists, a model row shows a cause and no picture"
  (expected `ModelBrowser == null`, no tile, cause "not ready").
- New check: "On first open of the Equipment & Items tab, the tab creates the model
  browser and the model row shows its picture" (expects `ModelBrowser != null`, tile
  present, cause empty). It still prints the same values on failure. The 60 s wait in
  that one `Collect-Tile` call was raised from 30 s to 60 s so a cold model index can
  finish. No other check was changed or removed.

## 2. Script runs against 5ba1e09 (headless)

| Script | Result | Exit |
| --- | --- | --- |
| `tests/agent4/Verify-Agent4EquipmentThumbnails.ps1` | 38 pass, 0 fail (was 33/5) | 0 |
| `tests/agent4/Verify-Agent4EquipmentThumbnailPixels.ps1` (real viewer, real workspace) | 6 pass, 0 fail (was 3/3) | 0 |
| `tests/agent4/Invoke-Agent4CiGateAudit.ps1` on export of `5ba1e09` | 55 pass, 0 fail | 0 |
| `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1` on export of `5ba1e09` | 12 pass, 0 fail | 0 |
| `scripts/Test-DqixMonsterSemanticViews.ps1` (synthetic, worktree) | PASS: 213 (was 206; +7 new page checks) | 0 |
| Pipeline `3250169162` | **not seen** (running; user will report) | - |

Harness measurements on the merged tree:
- small page: rows=49, calls=49, images=49, uiCalls=0, offUiCalls=49; extra requests on
  repaint/scroll/DoEvents/mode switch = 0; scroll item0 top 0 -> -206.
- full 100-row page, 5 ms per row: rows=100, resolverCalls=100, images=100,
  rowsShowingImage0=1 (the owner of image 0), rowsWithCause=0. (Was 66 calls, 35 rows at
  index 0.)
- mixed page: rows=49, failedRows=17, images=32, failedRowsWithImage=0, indexes empty.
  (Was 17 failed rows pointing at index 0.)
- 60 ms/row: rows=49, loadMs=3051, uiLoops=185, maxUiGapMs=46, 0 UI-thread calls.
- scriptblock resolver: 49 calls, 49 on UI thread (expected; the suite path).

Real viewer (off screen, not a GUI check), inventory 104,031 entries:
- `ON_TAB_OPEN modelBrowserNull=False hasTile=True images=82 cause=[]` for
  `equipment:20024`. The tab created the model browser and the model row has its picture
  without a visit to the Models tab. (Was: no ModelBrowser, not-ready cause, image index 0.)
- Model tile pixels: 6 of 6 sample rows equal `TryRenderResourceThumbnail` output, 48x48,
  non-blank (same SHAs as before).
- `equipment:13170` (`d_b170.spr`, canonical texture 8x8 transparent): tile now
  48x48 with 313 opaque pixels, cause empty (sprite frame fallback).
- `equipment:18000` (`d_c000.spr`): tile 48x48 with 1,456 opaque pixels, cause empty.

## 3. Would the new gate test catch the old defects? (temp copies only)

Each mutant is a temp copy of `5ba1e09` under the temp folder. Nothing was committed or
pushed from any copy. The gate script used in each copy is the new 213-check version
from `5ba1e09`.

| Mutant | Change in the copy | Gate result |
| --- | --- | --- |
| mutA | Only the old `imageAt` default: `int imageAt = -1; TryGetValue(..., out imageAt);` | **PASS 213** (not caught) |
| mutB | mutA plus remove `item.ImageIndex = -1;` from the failed-row branch (the old visible defect) | **FAIL** "Every full-page no-picture row has image index -1 and shows its cause", exit 1 |
| mutQ | Only the old 64 queue: `new DqixThumbnailStore(thumbnails, 48, 48)` | **PASS 213** (not caught) |
| mutQ2 | mutQ plus remove the dropped-row re-request loop in `ApplyThumbnailCompletions` | **FAIL** "A full 100-row page with a slow resolver drains all thumbnails", exit 1 |

What this shows:
- The gate test catches the old visible D2 defect (wrong image index on no-picture rows)
  when the old default and the missing reset are both back, and it catches the old D1
  defect (queue drop with no retry) when the retry loop is also gone.
- The new code has two layers for each defect: D2's failed branch always resets
  `ImageIndex = -1`, so the old `imageAt` default alone is hidden; D1's re-request loop
  recovers dropped rows, so the old 64 queue alone is hidden. These single revert
  mutants pass, so the gate does not pin the two layers separately. That is an
  observation, not a defect in current behaviour.
- The temp copies changed only `src/DqixDesktop/Shell/DqixEquipmentItemPage.cs`; nothing
  was pushed from them.

## 4. Claim verdict

Headless checks on `5ba1e09` support the claim:
- On a fresh open of the Equipment & Items tab the tab creates the model browser itself;
  a model row (`equipment:20024`) shows its picture with an empty cause and no visit to
  the Models tab (real viewer, headless).
- A full 100-row page requests every row once, shows 100 pictures, and has only the
  owner of image 0 at index 0.
- No-picture rows show label plus cause in text and tooltip, and sit at image index -1;
  17 of 17 failed rows in the mixed page have no image.
- Icon-only rows with a fully transparent canonical texture now fall back to the sprite
  frame (`equipment:13170`: 313 opaque pixels, empty cause).
- Model sample pixels still match the existing model preview path (6 of 6).

What I still cannot check without a screen: how the tiles look in a visible window
(layout, clipping, DPI scaling, tooltip display, real mouse scroll and redraw), and how
the real tab feels on a cold model index with a real user. A headless pass is not a
screen check. Pipeline `3250169162` was not seen by me.

Defects: none found in the tested behaviour. D1-D5 from the fc4357a record are closed by
the harness, the pixel script and the gate checks, with the test-pinning note above.
