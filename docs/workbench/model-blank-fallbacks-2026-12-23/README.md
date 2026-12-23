# Blank-model fallbacks: first clip pose for 1237 and turned camera for 4790 (Agent 1, 2026-12-23)

Branch `work/q1i-blank-model-fallbacks`, started from `release/v1.0-integration` head
`a96dd33fa3d3` in worktree `C:/Users/johnn/Desktop/dqix-wt/q1i-fallbacks`. The release branch later
moved to `5c72090de32b` (Agent 2 map textures, Agent 3 ledger column); this branch is not rebased
and Master merges it. Version text stays 0.8.0. No exe build. Map files were not touched (Agent 2
owns those).

## Completed

Jay decided on 2026-12-23 04:46. Two cases are approved as zero-pixel fallbacks. Both apply only
when the normal render shows 0 visible pixels. Both are used in the full view and in the list
thumbnail. Models that already show pixels keep their current view.

- **Fallback 1, first clip pose, model `1237`.** Agent 2 proved that 1237's rest-pose triangles
  have zero area (geometry probe: fitted box 145.19 x 29.54 px, triangle area sum 0.02) and that
  it draws 3,797 pixels in a clip mid-pose. Jay: "we should show the first clip pose as the first
  fallback if it's available". Rule: when the rest render shows 0 pixels and the model has a clip,
  render the first clip pose instead. If no clip exists, keep the current result.
  - `DqixModelSkin.FirstClipFallbackTime(mesh)` returns the mid time of clip 0,
    `max(0, ((frames - 1) / rate) * 0.5)`. For 1237 that is frame 7 of 15 at 60 Hz = 0.1167 s.
    Frame 0 is not used because 1237's frame 0 is degenerate too. Mid pose only.
  - Full view (`DqixModelPreview.cs`): `ApplyBlankRestFallbacks(mesh)` runs in `PrepareAnimation`
    after `CaptureRestPose`. If `renderFrame.HasVisibleGeometry` is false and the model is poseable
    with clips, it poses the first clip, renders, and keeps the time (`restFallbackClipTime`) when
    pixels show. The camera bounds (`center`/`radius`) refit to the posed mesh.
    `RestoreDisplayedRestPose(mesh)` puts the fallback pose back when the user returns to Rest
    (Stop, clip index < 0, deselect clip).
  - Thumbnail (`DqixModelPreview.cs`, `RenderModelThumbnailCore`): the thumbnail load omits
    clips by design, so after a blank canonical render with `context.Animations.Count > 0` the
    model is loaded with its animation member (`resources.Load(context, false, token, null)`),
    posed at `FirstClipFallbackTime`, refit, and rendered again.
- **Fallback 2, turned camera, model `4790`.** Agent 2 proved that 4790's door plane sits exactly
  edge-on at the canonical yaw 0.5 (geometry probe: fitted box 0.24 x 165.77 px) and shows 5,303
  pixels at yaw 0. Jay: "I agree, turn the camera". Rule: when the render at canonical yaw 0.5
  shows 0 pixels, retry at yaw 0 (`TurnedYaw`) and use that view only if it shows pixels. Keep
  the canonical view for every model that already shows pixels.
  - The camera retry comes **after** the existing fallback order (two-sided, then ignore-alpha).
    The normal render first runs the full chain at canonical yaw. The turned pass runs with the
    ignore-alpha retry off, so alpha-0 data (invisible by design) can never show pixels in the
    turned pass and never triggers the turn.
  - **Edge-on guard.** `DqixModelRaster.EdgeOnView(frame, camera, parts)` projects every triangle
    with non-zero 3D area (skipping triangles with any vertex nearer than the near plane) and
    requires a fitted screen box with `width <= 1.0 px` or `height <= 1.0 px`, and the other
    side `> 1.0 px`. This keeps the turn to shapes that collapse to a line. Models with a thin but
    visible outline do not turn: 3598 (120.29 x 15.71 px), 1284 (124.44 x 12.46), 1317
    (103.50 x 97.38), 1702 (100.72 x 66.95), 4406 (151.55 x 48.13). Only 4790 (0.24 x 165.77)
    passes among the probed models.
  - Rasterizer (`DqixModelRaster.cs`): new `DqixModelRasterOptions.FallbackTurnedYawWhenBlank`
    (off by default) and `TurnedYaw = 0.0`. `Render` is split into `RenderChain(...,
    ignoreAlphaFallback)`. The canonical chain runs unchanged; if it is blank, the option is on,
    the camera yaw differs from `TurnedYaw`, and `EdgeOnView` is true, the render repeats at
    `TurnedYaw` with `ignoreAlphaFallback = false`.
  - Full view: `ApplyBlankRestFallbacks` turns when the rest render is still blank after the clip
    attempt, `EdgeOnView` is true, and yaw is not 0. It renders with ignore-alpha off. On pixels
    it keeps yaw 0 and stores `turnedFallbackYaw = 0`. `ResetCamera` uses `turnedFallbackYaw`
    when set (else 0.5).
  - Thumbnail: `ThumbnailRasterOptions` sets `FallbackTurnedYawWhenBlank = true` and
    `TurnedYaw = DqixModelThumbnailRecipe.TurnedYaw` (0.0). The recipe fingerprint now ends with
    `CanonicalYaw/CanonicalPitch/TurnedYaw` (`0.5/0.15/0`) in `DqixBrowserAdapter.cs`, and
    `ThumbnailRasterVersion` moves to `dqix-model-raster-6`.
- **Not approved, kept as is:** `508` (canonical data collapses at rest; shows 1,914 px),
  `5054` (stays pink, 4,395 pink pixels), `3598` (stays as is, 0 full-view pixels, no
  supersampling). The 183 pink materials, the single-sided culling rule, `NativeAlpha` and the
  ignore-alpha rule and its order are unchanged.

### Files changed

- `src/DqixDesktop/Models/DqixModelRaster.cs` — options, `Render`/`RenderChain`, `EdgeOnView`,
  `FirstClipFallbackTime`.
- `src/DqixDesktop/Models/DqixModelPreview.cs` — full-view fallback fields,
  `ApplyBlankRestFallbacks`, `RestoreDisplayedRestPose`, `ResetCamera`, field resets; thumbnail
  version, options and clip-pose retry.
- `src/DqixDesktop/Shell/DqixBrowserAdapter.cs` — `DqixModelThumbnailRecipe.TurnedYaw` and
  fingerprint.
- `Test-DqixModelThumbnails.ps1` — synthetic checks: door plane edge-on 0 -> 267 px (equals the
  yaw-0 reference), sparse sub-pixel outline stays 0, front triangle bytes identical, alpha-0
  triangle stays 0 without ignore-alpha and equals canonical ignore-alpha with turned on,
  thumbnail options/turned yaw/fingerprint, raster version, `FirstClipFallbackTime`.
- `scripts/Test-DqixModelViewerControls.ps1` — real-ROM checks for 1237 and 4790: full view and
  44x44 list thumbnail show pixels; 1237 keeps yaw 0.5 at the clip pose, 4790 shows yaw 0.

## Verified

Real ROM, ws-a2 checkpoint `.../b-0cf8eb52468f/checkpoint/viewer-checkpoint.json`, read only.
Index from cache, 8804 contexts. Before = master worktree at `a96dd33` (the same base code);
after = this branch. Each model: select, load, `ResetCamera`, read the 256x192 viewer frame at
the default camera, count pixels that are not the background (RGB 28,32,42); pink = pixels RGB
230,65,175; thumbnails from `RenderModelThumbnail` at 44x44 and 112x102. Logs and row JSON are in
`logs/`.

### Pixel table (23 contexts: 2 targets + 21 others)

| Model | Source | Before: full / thumb44 / thumb112 | After: full / thumb44 / thumb112 | Result |
|---|---|---|---|---|
| `1237` | `ev145000000.nsbmd` | 0 / 0 / 0 | 3797 / 444 / 2628 (clip pose 0.1167 s, yaw 0.5) | fallback 1 shows pixels |
| `4790` | `M09M00DD.nsbmd` (decoded) | 0 / 0 / 0 | 5303 / 336 / 1588 (yaw 0, turned yaw 0) | fallback 2 shows pixels |
| `5054` | `M12M0303` | 4395 pink 4395 / 334 (265) / 1642 (1642) | same, pink 4395 | identical, stays pink |
| `508` | `b010011.nsbmd` | 1914 / 461 / 1793 | 1914 / 461 / 1793 | identical, 3 PNGs MD5 equal |
| `3598` | `E01M0602` (decoded) | 0 / 6 / 4 | 0 / 6 / 4 | identical, no turn |
| `1284` | `ev155200900.nsbmd` | 849 / 125 / 512 | 849 / 125 / 512 | identical |
| `1317` | `ev175100100.nsbmd` | 2745 / 584 / 2163 | 2745 / 584 / 2163 | identical, 3 PNGs MD5 equal |
| `1702` | `z052120.nsbmd` | 3015 / 531 / 3154 | 3015 / 531 / 3154 | identical |
| `4406` | `M01M0002` (decoded) | 5 / 1 / 4 | 5 / 1 / 4 | identical |
| `765` | `eb1500.nsbmd` | 460 / 40 / 127 | 460 / 40 / 127 | identical |
| `2837` | `C01M07N` (decoded) | 1 / 1 / 25 | 1 / 1 / 25 | identical |
| `1333` | `ev180000610.nsbmd` | 1697 / 185 / 779 | 1697 / 185 / 779 | identical |
| `26` | `ev999990300.nsbmd` (icon.nsarc) | 2299 / 260 / 1090 | 2299 / 260 / 1090 | identical |
| `33` | `ev999990300.nsbmd` (icon.nsarc) | 2299 / 260 / 1090 | 2299 / 260 / 1090 | identical |
| `264` | `s097.nsbmd` | 2330 / 239 / 1084 | 2330 / 239 / 1084 | identical |
| `1059` | `ev010000020.nsbmd` | 11 / 29 / 8 | 11 / 29 / 8 | identical |
| `1086` | `ev013700000.nsbmd` | 5814 / 574 / 2729 | 5814 / 574 / 2729 | identical |
| `1406` | `ev999990300.nsbmd` | 2330 / 239 / 1084 | 2330 / 239 / 1084 | identical |
| `8399` | `z017b.nsbmd` | 4212 / 835 / 4618 | 4212 / 835 / 4618 | identical |
| — | `em1140.nsbmd` | 2539 / 414 / 2255 | 2539 / 414 / 2255 | identical |
| — | `z061120.nsbmd` | 3073 / 694 / 2563 | 3073 / 694 / 2563 | identical |
| — | `np028a.nsbmd` | 2045 / 356 / 1743 | 2045 / 356 / 1743 | identical |
| — | `s108.nsbmd` (`ms_ookami_01.chr`) | 3388 / 570 / 2631 | 3388 / 570 / 2631 | identical |

The 21 non-target models cover the clean cases, the pink case (`5054`), the alpha-0 /
invisible-by-design cases (`1284`, `1317`, `1702`, `4406`), the 0-pixel rest case `3598`, and
`508`. Their four pixel counts are equal to base in every row. For `508` and `1317` the saved
full, thumb44 and thumb112 PNG files are byte-identical (MD5 equal). For 1237, Rest -> Clip 0 ->
Rest gave 0 px at clip frame 0 and 3797 px after returning to Rest: the fallback pose comes back.

### Screenshots

Before = base head, after = this branch. All are 256x192 full view or 44x44 / 112x102 list
thumbnails, taken by the probe on the real ROM.

| Model | Before | After |
|---|---|---|
| 1237 full | ![](screenshots/1237-full-before.png) | ![](screenshots/1237-full-after.png) |
| 1237 thumb 44 | ![](screenshots/1237-thumb44-before.png) | ![](screenshots/1237-thumb44-after.png) |
| 1237 thumb 112 | ![](screenshots/1237-thumb112-before.png) | ![](screenshots/1237-thumb112-after.png) |
| 4790 full | ![](screenshots/4790-full-before.png) | ![](screenshots/4790-full-after.png) |
| 4790 thumb 44 | ![](screenshots/4790-thumb44-before.png) | ![](screenshots/4790-thumb44-after.png) |
| 4790 thumb 112 | ![](screenshots/4790-thumb112-before.png) | ![](screenshots/4790-thumb112-after.png) |

### Test table

| Suite | Result | Notes |
|---|---|---|
| `Test-DqixModelThumbnails.ps1` | PASS 184 checks | includes the new synthetic fallback checks |
| `Test-DqixModelViewportResize.ps1` | PASS 114 checks | |
| `scripts/Test-DqixTestRegistry.ps1` | PASS 3187 | |
| `scripts/Test-DqixViewerShellBinding.ps1` | PASS 65 checks, 0 failed, 0 skipped | |
| `scripts/Test-DqixModelViewerControls.ps1` | PASS 38, 0 failed | real checkpoint; new checks: 1237 full 3797 px, thumb 444 px, yaw 0.5, clip -1; 4790 full 5303 px, thumb 336 px, yaw 0 |
| `scripts/Test-DqixModelPreview.ps1` | FAIL, not run to the end | fails at line 523, `CloneContext`: `[DqixCatalogRow]::new($copy)` from an `Object[]`; the master worktree at `a96dd33` fails at the same line with the same error, so it is pre-existing. Its inner check "no TEXTURE_EFFECTS model fixture" is SKIPPED. Not caused by this branch. |

Run command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File <script>` from the
worktree root. The two real-checkpoint suites take `-CheckpointPath` and `-TestRoot`.
Suite logs are in `logs/` (`modelthumbnails.log`, `modelviewportresize.log`, `registry.log`,
`viewershellbinding.log`, `modelviewercontrols.log`, `modelpreview.log`,
`modelpreview-base.log`).

## Remaining

- `Test-DqixModelPreview.ps1` fails on the base head as well; left untouched here.
- Nothing else in this piece.

## Measurements

- Real ROM: 23 contexts probed, before and after. 21 non-target: all four counts equal; 2 of
  them also byte-identical PNGs. 2 targets: 0 -> 3797 px (1237) and 0 -> 5303 px (4790), full
  view and both thumbnail sizes.
- Geometry probe, fitted box at 256x192: 4790 0.24 x 165.77 px; 1237 145.19 x 29.54 px, area sum
  0.02; 3598 120.29 x 15.71; 1284 124.44 x 12.46; 1317 103.50 x 97.38; 1702 100.72 x 66.95;
  4406 151.55 x 48.13; 5054 40.77 x 138.56; 508 110.06 x 70.08.
- 1237 first clip mid pose: 0.1167 s (frame 7 of 15 at 60 Hz).

## Defects

- `scripts/Test-DqixModelPreview.ps1` fails on base `a96dd33` and on this branch at line 523
  (`CloneContext`, `DqixCatalogRow` constructor from an `Object[]`). Not caused by this change.
- Probe harness only (not the product): model conversion in fresh scratch dirs sometimes passed
  the 240 s load timeout (508, 1317, s097 rows timed out in batch runs and matched when rerun
  alone). One 508 thumbnail call returned null when 508 was the 4th model in a session; on base
  and branch alike it returned 461 px when run alone.

## Integration

- Not committed yet at the time of writing; see the commit on
  `work/q1i-blank-model-fallbacks`, pushed to `origin` and `gitlab-dqix`.
- Read-only checkpoint and index under ws-a2 were used; probe scratch dirs
  `VIEWER_USER_DATA/model-fallback-probe-*` were created and removed by the probe. No
  `model-fallback-probe-*` dirs remain. The master worktree is clean.

## Next action

Master merges `work/q1i-blank-model-fallbacks`. No merge or rebase is done on this branch.

## Blockers

- None.
