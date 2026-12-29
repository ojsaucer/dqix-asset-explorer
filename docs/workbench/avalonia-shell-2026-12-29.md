# Avalonia shell — 2026-12-29 (Agent 3)

## Work-cycle record

- Agent: Agent 3. Branch: `work/agent3-avalonia-ui-2026-12-29` at base `b244752`; not merged or pushed.
- Commits: `e96e078` (catalog, thumbnail services and view models), `f95c3fc` (shell, theme, controls and previews), plus this documentation commit.
- Completed work: new Avalonia 11.3.24 / .NET 10 MVVM project under `src/DqixAvalonia` (assembly `DQIXAssetExplorer.Avalonia`); real prepared-workspace data; three-panel shell; bounded thumbnail cache; composed cached icon previews; persistence; diagnostics; review screenshots.
- Current work: first reviewable Avalonia shell, ready for owner design review and contract alignment.
- Next action: match the approved concept image when received; replace adapter calls with the shared Agent 1 core contract and connect the Agent 2 GPU viewport.
- Blockers: approved concept image has not reached Agent 3; shared catalog/thumbnail/renderer contract is not fixed yet.
- Checks executed: `dotnet build src/DqixAvalonia/DqixAvalonia.csproj -c Debug` (pass); 11 launch runs on Windows against the prepared workspace (pass; one expected workspace-not-found state).
- Checks passed: build and 11 launch runs. Failed: 0. Skipped: new-project unit tests (none exist), Linux build/run, WinForms gate (WinForms project untouched), UI click/drag automation.
- Coverage changes: none; this work does not change the existing coverage ledger.
- Files modified: `src/DqixAvalonia/**`, `docs/workbench/avalonia-shell-2026-12-29.md`, `docs/workbench/README.md`, `dashboard/agent-3.json`, `.gitignore` (re-includes `/dashboard/`).
- Evidence locations: `artifacts/avalonia-shell-2026-12-29/` in the worktree (screenshots and diagnostics; ignored because screenshots contain ROM-derived pixels), `dashboard/agent-3.json`.
- Timestamp UTC: 2026-12-29T08:16:07Z.

## How to run

```text
C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixAvalonia/DqixAvalonia.csproj -c Debug
C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe src/DqixAvalonia/bin/Debug/net10.0/DQIXAssetExplorer.Avalonia.dll --workspace <prepared-workspace>
```

Options: `--workspace <path>`, `--prefs <json>`, `--category <id>`, `--select <asset-id>`, `--search <text>`, `--diag <json>`, `--width <n>`, `--height <n>`; environment `DQIX_WORKSPACE`. With no `--workspace`, discovery reads saved preferences and the existing explorer's `dqix-last-workspace.json`; it does not write to the legacy app. Default preferences path: `%LOCALAPPDATA%\DQIXAssetExplorerAvalonia\preferences.json`.

The WinForms project (`src/DqixDesktop/DqixDesktop.csproj`) is unchanged. No single-file or release executable was built.

## Service boundary and proposed shared contract

The UI has no game-format parsers copied into it. It reads existing prepared exports through two interfaces in `Services/CatalogContracts.cs`:

- `IAssetCatalogService.LoadAsync(ct)` → `CatalogSnapshot` (categories, search pool, references, timings, warnings). Current adapter: `PreparedWorkspaceCatalogService`. It reads `TEXTURE_LIBRARY/assets.csv` and `TEXTURE_LIBRARY/thumbnails`, full PNGs under `TEXTURE_LIBRARY/textures`, `SEMANTIC_INDEX/semantic-index.json`, `TEXTURE_EXPORT/files.csv`, and `FONT_MASK_LIBRARY/manifest.json` + `masks`. Nothing is written to the workspace.
- `IThumbnailService.LoadThumbnailAsync(path, ct)`, `LoadPreviewAsync(path, ct)`, `LoadComposedPreviewAsync(parts, ct)` → `ImageLoadResult`. Current adapter: `WorkspaceThumbnailService`. It loads only existing PNG cache files, caps concurrency at 4 thumbnails and 2 previews, and keeps LRU caches of 320 thumbnails and 24 previews. Composed icon previews draw cached parts at cached layout offsets with SkiaSharp 2.88.9 (pixel-aligned, no filtering); they are not native icon assembly.

Fields the current adapter needs from the shared core contract (proposed for Agent 1 / master review):

- Resource identity and display: `id` (`<kind>:<nativeKey>`, for example `monster:0001`, `equipment:12171`, `texture:<normalized-name-hash>`, `file:<archive>#<index>`), `kind`, `subtype`, `displayName` (game name when known), `sourceName` (filename/texture part name), `sourcePath`/`sourceId`, `categoryId`, `status` (`available`, `empty`, `unavailable`, `error`), `unavailableReason`.
- List and thumbnails: `thumbnailPath` (workspace-relative cached PNG), `thumbnailWidth`, `thumbnailHeight`, `thumbnailSource`, lightweight `subtitle` (model code/level/category/file), searchable text tokens (display name, filename, ID), sort keys.
- Preview: `previewPath`, `previewKind` (texture sheet, cached icon, composed cached icon, GPU model, map, none), `width`, `height`, `composedParts[] { relativePath, x, y, width, height, frame }`, and an honest `previewNote`.
- Relations and metadata: `relations[] { targetId, kind, label }` for texture parts, semantic entity links and references; indexed metadata (level, shared model code, icon path, archive source); `files[] { sourceId/relativePath, size, hash, extension, availability }`.
- Catalog query object for the portable core: `{ text, categoryId, favoritesOnly, sortKey, selectedIds }` returning records plus total count, and `GetByIds(ids)` for favorites/recent. Favorites, recent, layout and last selection remain UI preferences, not core data.
- Renderer seam (proposed, not implemented here): an `IAssetViewport` with `Attach(record)`, `Detach()`, and playback/camera state (`play`, `pause`, `step`, `seek`, `speed`, `loop`, `frame`, `cameraReset`, `fit`, `grid`, `wireframe`, `texture`, `snapshot`, `fullscreen`) so the Agent 2 GPU viewport can replace the preview stage without changing the shell.

Files read for the current adapter are existing exports only. The composer reads cache images and layout offsets; no ROM is opened or modified.

## Shell, layout and visual direction

The window has a top bar (panel toggles, brand, back/forward, global search, workspace chip), three panels, and a footer. Column widths follow the directive at about 15% / 20% / 65% on first run (1920×1080 at 150% scaling, 1264×676 logical: 189 / 253 / 812 logical pixels). Both left panels collapse independently and have pointer-drag splitters; widths and collapse flags persist. The window fits the screen working area on open. The theme uses dark navy/charcoal surfaces (`#0B1118` base), a subtle mint accent (`#6FE3B4`), small borders and large previews. Fonts use the bundled Inter family.

The approved concept image has not arrived. All visual decisions follow the written directive only and must be checked against the concept when it arrives.

Hidden or disabled future features: Collections, Modified assets, Export queue, Import queue, mod workspace tools, GPU viewport controls and functional export buttons. Skills and Scripts show honest empty views; maps show an unavailable preview note because no map preview service is connected yet.

## Categories and real counts

Counts observed from diagnostics against prepared workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`:

| Group | Category | Count | Source mapping |
| --- | --- | ---: | --- |
| Library | Monsters | 438 | semantic monsters; 421 link to cached texture parts |
| Library | Characters | 974 | texture library rows |
| Library | Equipment | 944 | semantic equipment; icon parts linked from `.spr` sources |
| Library | Items | 234 | non-equipment semantic items (tools/consumables) |
| Library | Maps | 669 | `.amdj` inventory rows |
| Library | Skills | 0 | honest empty state |
| Library | Effects | 2,620 | texture library effects |
| Resources | Models | 13,105 | `.nsbmd` inventory rows |
| Resources | Animations | 16,551 | animation inventory rows |
| Resources | Textures | 16,026 | texture library rows |
| Resources | Sprites | 1,459 | `.spr` inventory rows |
| Resources | Audio | 7 | sound inventory rows |
| Resources | Movies | 6 | `.mods` inventory rows |
| Resources | Fonts | 539 | font glyph masks |
| Resources | Text | 593 | `.nat` inventory rows |
| Resources | Scripts | 0 | honest empty state |
| Resources | Data tables | 670 | `.dat` inventory rows |
| Resources | All files | 77,359 | full inventory |
| Workspace | Favorites / Recent | dynamic | persisted UI preferences |
| Workspace | Settings | special view | preferences, shortcuts, thumbnail limits and workspace facts |

Catalog load totals: 16,026 textures, 1,616 named semantic entities (438 / 944 / 234), 77,359 inventory files, 539 font masks, 4,432 reference links, 95,540 search-pool records; 0 warnings.

## Contextual tabs

- Monster: Preview, Animations, Textures, Statistics, Files.
- Equipment: Preview, Variants, Textures, Statistics, Files.
- Item: Preview, Textures, Statistics, Files.
- Map: Preview, Files (Objects, Collision and Minimap are hidden until map services exist).
- Texture: Preview, Palette, References, Files.
- Font: Preview, Statistics, Files.
- Other inventory resources: Preview, Files. Animation, Audio and Text semantic tab sets are not shown because those categories currently come from generic inventory rows.

The Preview tab is an image stage with a checkerboard, badge, caption and unavailable/empty text. Animations, Variants, Textures, Statistics, Palette, References and Files tabs show real mapped data or explicit notes when a future capability is not connected. Playback, 3D and map controls are not shown.

## Honest states and usability

- Loading: the shell paints immediately and shows "Opening prepared workspace" plus progress; catalog work runs on worker threads and the window stays responsive.
- Empty: Skills and Scripts show "No resources in this view" and a category empty message.
- Unavailable preview: Maps and unmapped resources show a clear note instead of a placeholder image; the workspace chip and footer show "No workspace" / "Not connected" when the path is invalid.
- Error: an invalid workspace opens an error view with the reason and a Retry button.
- Previews: monsters show the largest mapped cached texture part with a caption that says a rendered model preview awaits the GPU viewport contract; equipment/items show composed cached icon parts when offsets are available (for example, heavenly helm is 4 parts, 24×24), otherwise one cached part with an honest caption.
- Thumbnails: `ThumbnailLoader` requests images only for realized list rows and cancels on detach/recycle; the service enforces bounded concurrency and LRU eviction.
- Browser: virtualized list, multi-selection, live search text, category filter, Favorites-only toggle, sort choices (Default, Name A–Z/Z–A, ID), star favorites, back/forward history, recent items, persisted last category/selection/layout.
- Keyboard shortcuts: `Ctrl+F` focus global search, `Ctrl+B` toggle navigation, `Ctrl+Shift+B` toggle asset browser, `Ctrl+D` favorite selected, `Alt+Left`/`Alt+Right` history, `Escape` clear search/selection.

## Measurements (this PC, Windows)

Debug build. Catalog subtasks run concurrently; total is wall time from load start to snapshot ready, written by the app's `--diag` JSON. All values are milliseconds.

| Run | Total | Textures | Semantic | Inventory | Fonts | Links | Result |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| monsters (slime) | 3,587.5 | 3,121.9 | 1,890.8 | 2,845.5 | 78.8 | 184.9 | 438 records; Preview Ready |
| textures | 2,027.3 | 1,791.6 | 1,015.2 | 1,574.0 | 53.8 | 94.5 | 16,026 records; Preview Ready |
| search `slime` | 2,741.4 | 2,440.8 | 1,404.4 | 2,226.2 | 78.8 | 122.5 | 45 / 45 results; Preview Ready |
| equipment | 3,849.5 | 3,466.4 | 2,025.3 | 3,225.4 | 86.5 | 171.6 | 944 records; composed icon Ready |
| maps | 4,757.3 | 4,057.6 | 2,110.9 | 3,631.2 | 66.9 | 279.7 | 669 records; Preview Unavailable |
| skills | 4,703.2 | 4,068.4 | 2,335.1 | 3,708.8 | 115.9 | 289.6 | 0 records; empty state |
| favorites (2 ids) | 3,805.7 | 3,291.3 | 1,693.4 | 2,976.5 | 77.0 | 247.1 | 2 records; Preview Ready |
| collapsed (both) | 3,459.6 | 3,053.6 | 1,603.2 | 2,677.6 | 39.8 | 178.9 | 438 records; Preview Ready |
| nav collapsed only | 3,390.0 | 2,884.4 | 1,581.1 | 2,563.5 | 32.3 | 242.1 | 438 records; Preview Ready |

No frame-rate or GPU timing is recorded because no GPU viewport exists yet. Thumbnail load latency was not instrumented separately; the screenshot captures show loaded thumbnails after settling.

## Verification and evidence

Verified by execution on Windows:

- Debug build succeeded (0 errors; one Avalonia `AVLN3001` warning for the parameterized `MainWindow` constructor).
- 11 captured states from the running app against the prepared workspace, with the app closed after each capture and no app process left running. Screenshots are in `artifacts/avalonia-shell-2026-12-29/` (ignored, not committed): `00-loading-state.png`, `01-monster-slime.png`, `02-texture-slime-sheet.png`, `03-search-slime.png`, `04-equipment-heavenly-helm.png`, `05-map-unavailable.png`, `06-skills-empty.png`, `07-favorites.png`, `08-collapsed-panels.png`, `09-workspace-unavailable.png`, `10-nav-collapsed-only.png`.
- Diagnostics JSON (`diag-*.json` in the same folder) shows real counts, timings, selected IDs, preview states, tab counts and history counts for each launch.
- Preferences persistence was exercised by feeding saved preferences (`NavWidth`, `BrowserWidth`, separate collapse flags, favorites and recent IDs) and observing the resulting layout/state; the app rewrote them on close.
- Search was executed with `--search slime` (45 results, first result `monster:0001` selected, preview Ready).

Not verified in this cycle, and therefore not claimed:

- Linux build or execution (only Windows .NET 10 was run).
- Visual match to the approved concept image (not received).
- Pointer-drag splitter resizing and click/keyboard activation of buttons, tabs, sort/filter controls, favorites, back/forward, retry, and contextual tabs. The handlers compile and persisted collapse/width states render correctly, but they were not driven by synthetic input in this cycle. The Settings view and non-Preview tabs were not screenshotted.
- GPU model/map viewport, animation playback/scrubbing and map navigation (not implemented; future controls are hidden).
- Automated tests for the new project (none were added).
- Single-file/portable executable publishing (not requested).

Known limitations and defects:

- Monster preview is a cached source texture sheet, not a textured model; equipment/item previews are composed from cached icon parts at cached offsets and may still differ from the game native icon assembly for unusual frame layouts.
- Characters/Effects use texture rows without semantic names; many inventory categories have no image preview and say so.
- Window layout auto-fit was verified at 150% scaling on a 1920x1080 display (logical 1280x720); behavior on other DPI/screen sizes is unverified.
- Search box placeholder is clipped slightly at narrow browser widths; top-bar search is wide enough at default width.
- Existing WinForms app was not rebuilt or run in this cycle; its project files were not modified.
