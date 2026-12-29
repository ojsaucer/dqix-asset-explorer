# Avalonia shell — 2026-12-29 (Agent 3)

## Work-cycle record

- Agent: Agent 3. Branch: `work/agent3-avalonia-ui-2026-12-29` at base `b244752`; not merged or pushed.
- Commits: `e96e078` (catalog, thumbnail services and view models), `f95c3fc` (shell, theme, controls and previews), plus this documentation commit.
- Completed work: new Avalonia 11.3.24 / .NET 10 MVVM project under `src/DqixAvalonia` (assembly `DQIXAssetExplorer.Avalonia`); real prepared-workspace data; three-panel shell; bounded thumbnail cache; composed cached icon previews; persistence; diagnostics; review screenshots.
- Current work: first reviewable Avalonia shell, ready for owner design review and contract alignment.
- Next action: match the approved concept image when received; replace adapter calls with the shared Agent 1 core contract and connect the Agent 2 GPU viewport.
- Blockers (first pass): shared catalog/thumbnail/renderer contract is not fixed yet; the original concept image did not reach the workspace. A written layout description arrived later; see "Concept match pass" below.
- Checks executed: `dotnet build src/DqixAvalonia/DqixAvalonia.csproj -c Debug` (pass); 11 launch runs on Windows against the prepared workspace (pass; one expected workspace-not-found state).
- Checks passed: build and 11 launch runs. Failed: 0. Skipped: new-project unit tests (none exist), Linux build/run, WinForms gate (WinForms project untouched), UI click/drag automation.
- Coverage changes: none; this work does not change the existing coverage ledger.
- Files modified: `src/DqixAvalonia/**`, `docs/workbench/avalonia-shell-2026-12-29.md`, `docs/workbench/README.md`, `dashboard/agent-3.json`, `.gitignore` (re-includes `/dashboard/`).
- Evidence locations: `artifacts/avalonia-shell-2026-12-29/` in the worktree (screenshots and diagnostics; ignored because screenshots contain ROM-derived pixels), `dashboard/agent-3.json`.
- Timestamp UTC: 2026-12-29T08:16:07Z.

## Concept match pass — second review (2026-12-29)

- Commit: `ce46e06` on `work/agent3-avalonia-ui-2026-12-29` (after `e96e078`, `f95c3fc`, `058a301`); not pushed or merged. The documentation and dashboard update follow in the next commit.
- Reference: `dqix-ui-concept-2026-12-29.md`, the written layout description from Jay's approved image. The image file itself was not in the workspace, so pixel comparison with the original is not possible.
- Matched in the running shell: one full-width top bar (mint wing mark, "DQIX Asset Explorer", centered rounded "Search all assets" field with "Ctrl K" key hint, folder + "DQIX · USA" selector, gear, thin divider); icon library rail with "Library" (Monsters, Characters, Equipment, Items, Maps, plus real Skills and Effects) and "Resources" (all real resource categories), with a mint rounded highlight on the selected row; asset column (bold title, filter/favorite, sort and collapse icons; rounded "Search monsters" field; thumbnail + name rows with a capitalized first letter; mint rounded border on the selected row); detail header (large title + outline star, small back/forward buttons, mint Export button with download icon and chevron, tabs with mint underline on the active tab); preview stage (dark blue-gray gradient, perspective floor grid, cached preview, top-left cached-source badge, top-right static X/Y/Z gizmo, right tool strip, floating rounded playback bar on monster previews, note below the stage).
- Honest limits kept: the stage shows the cached source texture part (monster), cached texture (textures), composed cached icon (equipment/items) or "Preview unavailable" (maps and many other categories); it does not render 3D. The badge and note say so. The gizmo is a static orientation indicator, not a live camera. The grid toggle works and controls both the backdrop grid and the tool-strip check state. Fit, screenshot and expand tools are disabled with GPU-pending tooltips. The playback bar is shown only for monster cached previews and is disabled: clip "No clip", frame "0 / 0", speed "1x", with a pending-playback tooltip and caption. Export opens an honest menu ("Export service not connected yet", "Open Files tab"); the "DQIX · USA" menu shows the prepared workspace and opens Settings. No clip names, frame counts, playback or export output are invented.
- Real controls kept from the first shell: full category list with real counts (empty/unavailable categories stay honest), Statistics tab on monsters (the concept lists four tabs), back/forward history, favorites-only filter, sort menu, panel collapse in panel headers with thin restore strips, Settings view, Ctrl+K and Ctrl+F focus for global search.

- Verification (executed on Windows, 1920x1080 at 150% scaling, window auto-fit to 1918x1070 physical):
  - `dotnet build src/DqixAvalonia/DqixAvalonia.csproj -c Debug` succeeded with 0 errors and the expected `AVLN3001` runtime-loader warning for the parameterized MainWindow constructor.
  - 9 launch captures were taken and inspected by the agent in `artifacts/avalonia-concept-match-2026-12-29/` (ignored, not committed because screenshots contain ROM-derived pixels): `01-slime.png` (Slime selected), `02-green-dragon.png` (Green dragon selected; concept example), `03-search-green-dragon.png` (global search "green dragon", 3 results), `04-textures.png` (cached texture, no playback bar), `05-map-unavailable.png` (honest unavailable state), `06-equipment.png` (composed cached icon), `07-collapsed.png` (both panels collapsed, restore strips shown), `08-error.png` (workspace-not-found error), `09-empty.png` (no search matches). Each launch was closed by the capture script; no app process remains. Jay has not reviewed these captures yet.
- Measurements (from the matching `diag-*.json` files; total load time in ms):

| Capture | Total ms | List items | Preview | Selected |
| --- | ---: | ---: | --- | --- |
| 01 slime | 5,753.1 | 438 | Ready | `monster:0001` |
| 02 green dragon | 3,534.0 | 438 | Ready | `monster:0169` |
| 03 search "green dragon" | 2,255.6 | 3 | Ready | `monster:0169` |
| 04 textures | 3,232.7 | 16,026 | Ready | `texture:010100500_01_57855fb9d14b652c` |
| 05 maps (unavailable) | 3,049.6 | 669 | Unavailable | `file:a004955#4955` |
| 06 equipment | 3,222.5 | 944 | Ready | `equipment:12171` |
| 07 collapsed (seeded flags) | 4,674.3 | 438 | Ready | `monster:0169` |
| 09 empty search | 3,700.9 | 0 | Unavailable | none |

  Capture 08 (error) has no diagnostics JSON; the workspace path check fails before diagnostics output. Capture 07 used seeded `NavCollapsed=true`, `BrowserCollapsed=true` preferences and rendered both restore strips.

- Not verified in this pass: pointer clicks or keyboard input for the Export menu, game selector menu, sort menu, Settings gear, grid toggle, Ctrl+K, collapse/restore buttons and splitter drag. The handlers compile and seeded preferences render, but no click-through automation was run. The workspace-not-found run wrote no diagnostics file. Non-Windows platforms, other DPI/screen sizes, accessibility and real playback/export are unverified. The WinForms project was not touched.
- Known gaps and defects: playback bar controls and viewport tools are visible but not functional; they wait for the shared GPU viewport and playback contracts. The rail keeps extra real categories and scrolls, so the Workspace group is below the first view. The error state keeps the rail and browser column visible with "Workspace unavailable". Restore strips are narrow chevrons. Statistics is an extra tab beyond the concept list. The top search field has no visible clear button; clear the query with selection and Backspace.
- Next action: owner review of this match pass, then connect the shared catalog, GPU viewport and playback contracts so the stage, gizmo, tools and playback bar become live; keep the cached preview as fallback.
- Blockers: shared catalog/thumbnail/renderer contract is not fixed; original concept image is not in the workspace; click-through UI automation is not set up yet.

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

## Click-through and keyboard proof + defect fixes — third review (2026-12-29)

- Commit: `9e95946` on `work/agent3-avalonia-ui-2026-12-29` (after `da574f7`); not pushed or merged. The documentation and dashboard update follow in the next commit.
- Automation: `tests/qa/Invoke-DqixAvaloniaShellUiProof.ps1` (non-root and not named `Test-Dqix*`, so it needs no root gate registration). It launches the built app, locates controls with Windows UI Automation, asserts the app window is foreground before each input, and drives real mouse clicks, key presses, hover and typed text through Win32 input (`SendInput`, `keybd_event`, `SetCursorPos`). No `InvokePattern` is used to activate controls. Evidence is written to `artifacts/avalonia-shell-ui-proof-2026-12-29/` (ignored; screenshots contain ROM-derived pixels): `summary.json`, `summary.txt`, 23 PNG captures, `main-prefs.json`, `main-diag.json`, `error-prefs.json`, `error-diag.json`.
- Result: 28 checks passed, 0 failed, exit code 0. Every check and its evidence is listed in `summary.txt`; the agent inspected `00-shell-loaded.png`, `02-export-menu.png`, `03-game-selector-menu.png`, `04-settings-view.png`, `07-filter-slime.png`, `09-nav-collapsed-restore-strip.png`, `10-browser-collapsed-restore-strip.png`, `20-workspace-unavailable.png` and `21-workspace-recovered.png`. The 9 earlier captures in `artifacts/avalonia-concept-match-2026-12-29/` were not touched.
- Screenshot method: normal states use `PrintWindow` (clean window surface); menu and restore/tooltip states use a foreground desktop copy because those surfaces float above the main window. The proof ran on Windows at 1920x1080 and 150% scaling with the app auto-fit.

### Real click and key results (final run: 28 passed, 0 failed)

| Check(s) | Input driven | Observed result | Proof |
| --- | --- | --- | --- |
| `shell-loads-with-fresh-prefs` | Launch only | Monsters / Abyss diver, 9 realized rows, `main-diag.json`: 438 browser items, 4,101.1 ms load | `00-shell-loaded.png` |
| `rail-fits-at-150pct` | Launch + UIA geometry | All 21 rail rows inside viewport `0,113 282x933`; Settings row `10,941 262x36`, row bottom 977, `VerticallyScrollable=False` | `01-rail-fit.png` |
| `export-menu-real-click`, `escape-closes-export-menu` | Click Export, press Escape | 2 items: disabled "Export service not connected yet", enabled "Open Files tab"; menu items 0 after Escape | `02-export-menu.png` |
| `game-selector-menu-real-click`, `escape-closes-game-selector-menu` | Click "DQIX · USA", press Escape | 2 items: disabled "DQIX · USA (prepared workspace)", enabled "Workspace settings…"; menu items 0 after Escape | `03-game-selector-menu.png` |
| `settings-gear-real-click` | Click gear | Settings heading and subtitle appear; rail click returns to Monsters | `04-settings-view.png` |
| `sort-menu-real-click`, `sort-option-real-click-reorders`, `sort-default-order-real-click-restores` | Click sort, click "Name (Z–A)", reopen and click "Default order" | Visible visual row order reversed (Abyss diver…Atlas -> Atlas…Abyss diver) and restored; menus closed each time | `05-sort-menu.png`, `06-sort-z-a.png`, `06b-sort-default-restored.png` |
| `browser-filter-real-typing`, `escape-clears-browser-filter` | Click filter, atomic keys `slime`, press Escape | Filter value `slime`; visible rows became 9 slime-named monsters; Escape cleared to empty and restored non-slime rows | `07-filter-slime.png` |
| `grid-toggle-real-click` | Click floor-grid toggle twice | Toggle state On -> Off -> On | `08-grid-off.png` |
| `nav-collapse-and-restore-real-click` | Click collapse, click restore strip | Rail hidden; restore strip `0,113 54x933` physical, help text and tooltip "Show library rail (Ctrl+Shift+B)"; click restored 282 px rail and hid strip | `09-nav-collapsed-restore-strip.png` |
| `browser-collapse-and-restore-real-click` | Click collapse, click restore strip | Asset list removed from tree; restore strip `292,113 54x933`, help text and tooltip "Show asset list (Ctrl+B)"; click restored 377 px list and hid strip | `10-browser-collapsed-restore-strip.png` |
| `tab-switch-real-click` | Click Animations, Statistics, Preview tabs | Animations shows "Animation resources" with preview tools hidden; Statistics shows "Values from the existing semantic index."; Preview returns stage | `11-animations-tab.png`, `12-statistics-tab.png` |
| `asset-row-real-click-selects` | Click second visible row | Detail title became Bomboulder, row selection true | `13-asset-row-selected.png` |
| `asset-list-keyboard-traversal` | Down arrow, Up arrow in list | Detail Bomboulder -> Boogie manguini -> Bomboulder; focus stayed on ListItem | `14-asset-list-keyboard-down.png` |
| `rail-keyboard-tab-traversal` | Click Monsters, Tab, Tab, Shift+Tab | Focus Nav_monsters -> Nav_characters -> Nav_equipment -> Nav_characters | `15-rail-keyboard-tab.png` |
| `ctrl-k-focuses-search`, `ctrl-f-focuses-search` | Ctrl+K, Ctrl+F from Nav_monsters | Focused element became Edit GlobalSearchBox both times | `16-ctrl-k-search-focus.png` |
| `search-clear-button-real-click` | Ctrl+F, atomic keys `slime`, click clear button | Typed `slime`; clear button `1387,52 39x38`; title "Search results" with 9 slime rows; click cleared value to empty, hid button, returned Monsters with 9 rows | `17-search-active-clear-button.png`, `18-search-cleared.png` |
| `disabled-stage-controls-remain-disabled` | UIA state check | Fit to viewport, Viewport screenshot, Expand viewport all `IsEnabled=False` (tooltips unchanged) | `19-disabled-stage-controls.png` |
| `main-diagnostics-written` | Read `main-diag.json` | Workspace set, load error null, 438 browser items, selected `abyss diver` | `main-diag.json` |
| `error-state-hides-shell-shows-path-and-retry`, `error-diagnostics-written` | Launch with a missing temp junction path | Title "Workspace unavailable"; path tried equals missing path; error "Workspace folder not found: …"; Retry enabled; rail, asset list and browser title absent; error diagnostics written | `20-workspace-unavailable.png`, `error-diag.json` |
| `retry-button-real-click-loads-workspace` | Create directory junction to prepared workspace, click Retry | Recovered Monsters / Abyss diver, 438 items, 3,488.3 ms; diagnostics workspace set and load error null | `21-workspace-recovered.png`, `error-diag.json` |
| `no-app-process-left` | Process query after run | 0 matching dotnet processes | `summary.txt` |

### Defect fixes

- Restore strips: collapsed columns now use 36 logical px (54 physical px at 150%) instead of 20, with the strip filling the full panel height (`54x933` physical), stronger hover/background and border, an 18 px chevron, `AutomationProperties.Name`/`HelpText`, and tooltips "Show library rail (Ctrl+Shift+B)" and "Show asset list (Ctrl+B)". Both tooltips are visible in `09-…` and `10-…`.
- Top search clear button: a 26 logical px circular clear button with a new close icon appears when the global search has text, hides the Ctrl K hint, invokes `ClearGlobalSearchCommand` (cancels the debounce, empties the field, restores the previous browser category and selection via the normal empty-query path), and disappears when empty. Verified with a real click: value `slime` -> empty, "Search results" -> Monsters.
- Rail fit: compact rail row padding (9,3), no row margin, smaller section-header spacing, and `AllowAutoHide=False` on the rail scroll viewer. At 150% on 1920x1080 all 21 rows and all three groups, including Workspace (Favorites, Recent, Settings), are visible without scrolling; the vertical scroll pattern is no longer scrollable. If a smaller window ever forces overflow, the scrollbar stays visible and reachable rather than auto-hiding.
- Workspace unavailable state: the three-panel shell now lives in a `ShellColumns` grid hidden while `HasLoadError` is true. A centered full-area error view replaces it with the title, explanation, a card labeled "PATH TRIED" with `AttemptedPathDisplay`, the load error, and a Retry button. Retry re-runs `WorkspaceDiscovery.Locate`, rebuilds the catalog and thumbnail services through a factory (disposing old thumbnails), clears the VM cache and re-initializes. Error launches now write diagnostics with `AttemptedWorkspace` and `LoadError`, and the main diagnostics include the same fields plus `HasGlobalSearchText`.
- Unchanged: no GPU viewport, no animation playback, no export service and no shared-file edits. Fit/zoom, screenshot and expand stage tools and the playback bar stay disabled with the same honest pending tooltips; the Export menu keeps its disabled "Export service not connected yet" entry.

### Measurements (this PC, Windows, 1920x1080 at 150%)

- Proof checks: 28 passed, 0 failed (automation exit code 0). Full per-check evidence is in `artifacts/avalonia-shell-ui-proof-2026-12-29/summary.txt` and `summary.json`.
- Window auto-fit physical size: 1896x1014 content window at 0,32 (physical screen coordinates used by UIA).
- Rail viewport: `0,113 282x933` physical; Settings row at `10,941 262x36`; maximum rail row bottom 977 against viewport bottom 1046 (69 px spare); vertical scrolling not needed (`VerticallyScrollable=False`).
- Restore strips (collapsed): rail strip `0,113 54x933`, browser strip `292,113 54x933` physical (36 logical px wide); panel widths restored to 282 px and 377 px after clicking each strip.
- Search clear button: `1387,52 39x38` physical (26 logical px) when global search has text; hidden when empty.
- Search for `slime`: title "Search results", 9 realized rows (all slime-named); after clear: title "Monsters", 9 realized rows; filter for `slime`: 9 realized slime rows, then restored non-slime rows after Escape.
- Sort check: Name (Z–A) reversed realized rows from Abyss diver..Atlas to Atlas..Abyss diver; Default order restored Abyss diver..Atlas.
- Load timings from diagnostics: main run 4,101.1 ms (438 browser items, 0 load error); retry recovery 3,488.3 ms (438 browser items, 0 load error). Error launch wrote diagnostics with the attempted missing path and no workspace before Retry.
- Earlier concept-match captures remain unchanged at `artifacts/avalonia-concept-match-2026-12-29/` (9 captures plus diag/prefs files). No frame-rate or GPU timing exists because the GPU viewport is still not built.

### Not verified, remaining defects and next action

- Verified by real click/key in this pass: Export menu, game selector menu, Settings gear, sort menu and two sort choices, browser filter typing, Escape closing menus and clearing the filter, grid toggle, both panel collapses and restore strips (including visible tooltips), tab switch (Preview, Animations, Statistics), asset row selection, asset list Up/Down traversal, rail Tab/Shift+Tab traversal, Ctrl+K and Ctrl+F focus, top search clear button, disabled stage controls, workspace-unavailable state, Retry recovery, and no leftover process.
- Only compiled or inspected statically, not driven by real input in this pass: splitter drag resizing; keyboard traversal through every focusable control outside the tested rail and asset-list paths; hidden/other contextual tabs beyond Animations and Statistics; favorite toggle, back/forward history, recent and favorites navigation; Ctrl+B, Ctrl+Shift+B, Ctrl+D, Alt+Left and Alt+Right shortcuts. Their handlers compile and are unchanged or only lightly touched, but no new real-input claim is made for them here.
- Not in scope and not built: GPU viewport, animation playback, export service, shared catalog/renderer contract changes, shared-file edits. The stage tools and playback bar remain disabled with the honest pending tooltips; the game selector and export menu keep their honest disabled entries.
- Known limits kept: cached source texture/composed icon previews are not 3D; maps and unmapped resources say preview unavailable; Statistics remains an extra tab beyond the concept list; proof automation requires an interactive Windows desktop and uses real foreground mouse/keyboard input, so it should not be run while another person is typing or playing on the same desktop; screenshots for popup/tooltip states include the desktop taskbar because they use a screen copy.
- Next action: owner review of the 28-check proof, its screenshots and the four defect fixes; then connect the shared Agent 1 catalog core and Agent 2 GPU viewport/playback contracts so the viewport tools and playback bar become live and the cached preview stays as fallback. Add real-input coverage for splitter drag and the remaining shortcuts when the shared contracts settle.
- Blockers: shared catalog/thumbnail/renderer/playback contracts are not settled (Agent 1 owns the portable core, Agent 2 owns the renderer); the original concept image is still not in the workspace.

## Application icon — Jay's glyph (2026-12-29)

- Commit: `92d21df` on `work/agent3-avalonia-ui-2026-12-29`; not pushed or merged. Documentation and dashboard update follow in the next commit.
- Assets added under `src/DqixAvalonia/Assets/Icons/` and included as `AvaloniaResource` via `DqixAvalonia.csproj`:
  - `icon-1024-transparent.png` (1024x1024) and `icon-256-transparent.png` (256x256), transparent background, copied unchanged from Jay's prepared files.
  - `icon-1024-black.png` (1024x1024) and `icon-256-black.png` (256x256), pure black background, copied unchanged.
  - `dqix-app.ico`, generated from `icon-1024-transparent.png` with ImageMagick 7.1.0-Q16-HDRI: `magick icon-1024-transparent.png -define icon:auto-resize=256,128,64,48,32,24,16 dqix-app.ico`. Frames: 16, 24, 32, 48, 64, 128, 256. The 256 frame is PNG-compressed; the smaller frames are ICO BMP entries. No recolor and no stretch; the mint stays `#85FFD7`.
- Applied:
  - Window, taskbar and Alt-Tab icon: `MainWindow.axaml` sets `Icon="/Assets/Icons/dqix-app.ico"`.
  - Top bar brand mark: `MainWindow.axaml` uses `icon-256-transparent.png` in an `Image` at 24x24 logical px (36x36 physical at 150%), `Stretch="Uniform"` and HighQuality interpolation. The placeholder `IconWing` path was removed from the view and `Colors.axaml`. The 1024 and black PNGs are in the asset set but are not loaded by the UI.
- UI proof changes: `tests/qa/Invoke-DqixAvaloniaShellUiProof.ps1` adds `window-icon-set-not-default` (29 checks total). UI Automation has no window-icon property (zero Icon fields in `AutomationElementIdentifiers`); the check records that plainly and reads the icon through Win32 `WM_GETICON` instead, rendering the small and big icon handles with `System.Drawing.Icon`. The proof also captures the revealed taskbar and a real Alt+Tab key hold (cancelled with Escape so focus returns to the app).
- Result (final run): 29 passed, 0 failed, exit 0. At 144 DPI the rendered icons are 24x24 (small, expected 16*1.5) and 48x48 (big, expected 32*1.5); 223 and 743 visible pixels are all mint (0 non-mint), with 57 and 386 fully opaque pixels. Small, big and small2 `WM_GETICON` handles are all non-zero. `TopBarBrandIcon` is present at 36x36 physical. Taskbar revealed at physical top y=1008 for capture. New captures: `22-window-icon-small.png`, `22-window-icon-big.png`, `23-taskbar-icon.png`, `24-alttab-icon.png`, plus the title bar and top bar mark in `00-shell-loaded.png`. The agent inspected these five captures: mint glyph in the title bar, top bar, taskbar and the DQIX Asset Explorer Alt-Tab tile. Proof folder now holds 27 PNGs; the 9 concept captures are untouched.
- Limits: the alt-tab/taskbar captures are desktop copies and include other open windows and the taskbar; the proof still needs an interactive Windows desktop and real foreground input. The icon was not applied as an executable file icon (the app runs through `dotnet DQIXAssetExplorer.Avalonia.dll`; no .exe build was added in this piece).
