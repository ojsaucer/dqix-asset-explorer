# Models browser layout: thumbnail size, filter placement, All models button (2026-12-24)

Branch: `work/v1-model-browser-layout` (Agent 1, GUI), base `release/v1.0-integration` at
`281adb4bcdbc3d38184ea8e877fbff784e6f3295`. Version stays 0.8.0.

Request (Jay, 2026-12-24):
- Let the user change the thumbnail size for easier browsing.
- Move the "Filter by" options inside the browser area, nested at the top. They appear only there.
- Remove the "All models" button. Every viewer stays reachable through All Files.

Agent 2 owns thumbnail pixel rendering, placeholder tiles and effect thumbnail frames
(`src/DqixDesktop/Models/DqixModelRaster.cs` thumbnail rendering paths and placeholder generation).
This change changes none of that code. It calls the existing renderer through the existing
`RenderModelThumbnail(context, width, height, ...)` path and its size-keyed disk cache.

## What changed

| Item | Before | After |
| --- | --- | --- |
| Thumbnail tile size | Fixed 112x132 tile (102 px wide image area) | Combo `ModelThumbnailSize` in the browser pane: Small (112x132), Medium (144x170), Large (184x214), Extra large (232x264) |
| Image area per step | n/a | 102x102 (or 102x90 with a taller font line), 134x140, 174x184, 222x234 at 100%; all at or below the 256 px renderer bound |
| Thumbnail store | One store at the tile area | Rebuilt at the new tile `ImageArea` on every size change; the store requests the renderer at that exact size, and the cache key includes width and height. Small keeps the old small request; no large renders are made for small tiles. |
| Background prewarm | Current page first, then the rest | Restarted on a size change so it targets the new store size; order is unchanged (current page first) |
| "Filter by" options | In the lower `ModelFilters` row under the preview stage | `ModelBrowserFilters` bar at the top of the left browser pane, above the model list/tile grid. One `ModelGroupFilter` combo only; the choices are unchanged (All, Effects, Characters, Monsters, Event, Maps / environments, UI, Items & equipment, Unclassified). |
| "All models" button | In the lower filter row; unchecked "Selected image only" | Removed. "Selected image only" stays and can be unchecked. Every viewer is still reachable through All Files. |
| Persistence | n/a | Chosen step is kept for the session and saved in the existing `shell-layout.json` (`DqixShellLayout.ModelThumbnailSize`, additive field, schema version 1). It is restored when the Models tab first opens. |

Files changed:
- `src/DqixDesktop/Models/DqixModelPreview.cs`: `DqixModelThumbnailSizes` steps, `ModelThumbnailSize` combo and browser filter bar, `ThumbnailSizeIndex` / `ThumbnailTileSize` / `ThumbnailSizeChanged`, store rebuild on size change, All models button removed.
- `src/DqixDesktop/Shell/DqixShellLayout.cs`: save/load `ModelThumbnailSize` (0..3).
- `src/DqixDesktop/DqixTextureViewer.cs`: apply the saved size when the model browser is created, mirror changes back to the layout, apply on restore.
- `Test-DqixModelThumbnails.ps1`: filter bar placement, All models removed, size steps and store sizes, Small stays small, event and clamping.
- `Test-DqixModelViewportResize.ps1`: placement in the browser pane, grid reflow at each size, store size per step, reflow at 100/125/150% font scaling, shell layout save/restore.
- `tests/workbench/helper-port-drift.json`: baseline regenerated for the `DqixTextureViewer.cs` hash after review.

## Measurements (from the new suite checks)

- Thumbnail size steps (100% font, unshown browser fixture): Small 112x132 area 102x90; Medium 144x170 area 134x128; Large 184x214 area 174x172; Extra large 232x264 area 222x222. All areas are within 256 px in both axes.
- Grid reflow at 920x560 (shown browser): columns by size 2, 2, 1, 1; tile areas 102x102, 134x140, 174x184, 222x234. No tile crosses the pane edge; the next row starts below the first row.
- Small stays small: the grid store is 102 px wide at Small and only grows when a larger step is chosen.
- Reflow at 100/125/150% font scaling passes for Small and Extra large.

## Verification status

- Headless checks: `Test-DqixModelThumbnails.ps1` PASS 190 checks; `Test-DqixModelViewportResize.ps1` PASS 159 checks; `scripts/Test-DqixModelViewerControls.ps1` PASS 46; `scripts/Test-DqixModelAutoLoad.ps1` PASS 272; `scripts/Test-DqixViewerPolish.ps1` PASS 43; `scripts/Test-DqixDarkMode.ps1` PASS 35; `scripts/Test-DqixNavigationDpi.ps1` PASS 33; `scripts/Test-DqixHelperDrift.ps1` PASS 65; `scripts/Test-DqixTestRegistry.ps1` PASS; `scripts/Test-DqixPreparationIncremental.ps1` PASS 693.
- Full ROM-free gate (`scripts/Test-DqixPublicReadiness.ps1`): 151 suites, 139 ran and passed, 0 failed, 12 skipped (14 skip reports), exit 0. Log kept outside the repo at `C:/Users/johnn/AppData/Local/Temp/gate-modelbrowser2.log`.
- Not checked in a visible window (needs Jay): how the new bar looks and wraps at 100/125/150% on screen, real thumbnail sharpness at Large/Extra large on real models, the saved size across an actual app restart, and that the removed button does not change All Files reachability in practice. These were checked only by headless self-tests and synthetic fixtures.
