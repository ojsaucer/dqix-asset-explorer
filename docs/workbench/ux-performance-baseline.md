# UX and performance baseline (Wave 0 D3)

> Historical record, measured 2026-10-18/19 on the older PowerShell viewer, not the
> compiled desktop app. Current metrics and measurements are in
> [load-metrics-2026-12-15.md](load-metrics-2026-12-15.md) and
> [performance-baseline-2026-12-14.md](performance-baseline-2026-12-14.md).

Status: discovery artifact, 2026-10-18. No runtime behavior changed.

## Scope

Inventory of the current WinForms texture viewer (`DqixTextureViewer.cs`, ~217 KB),
browser adapter (`DqixBrowserAdapter.cs`), tests, and consistency plan, with
measured baseline conditions, proposed Explore/Research wireframes, progressive
disclosure rules, and recommended numeric budgets. Source of truth for Gate G0
usability/performance decisions.

## 1. Current control inventory

From `Test-DqixTextureViewer.ps1` (421 lines, ~120 assertions) and the viewer
source, the main form exposes:

- Browse mode selector (`BrowseMode`) with at least two modes: original textures
  (default index 0) and assembled sprites (index 1).
- Search box (`Search`) with text filtering; empty search lists full cohort.
- Results grid (`Textures` / `ActiveResultsGrid`) with `Selected` checkbox column,
  `Thumbnail`, `Size`, paging (100-row pages, `NextPage`).
- Preview/inspector tabs (`InspectorTabs`) with native PNG inspection and
  assembled-sprite inspection.
- Sprite inspector controls: `Clip` (clip name selector), `PlayAnimation`,
  `PreviewUpdateRate`, `SlowerAnimation`/`FasterAnimation`/`NormalAnimation`,
  `AdvancedAnimation`, `AnimationAdvancedPanel` (hidden by default),
  `InspectFrame`, source-frame stepping.
- Exclusion checkboxes: `ExcludeSpriteTextures`, `ExcludeMapTextures`,
  `ExcludeModelTextures` (scoped to original images tab only).
- Selection operations: `SelectAllMatches`, `SelectSpriteTextures`, `ClearPicks`.
- Saved selections: `SavedSelection` combo, `SaveSelection`, `LoadSelection`.
- Export: `ExportOriginals` button, export parent, `BeginExport`.
- Map browser tab (`MapTab`/`MapBrowser`) with source list (268 OBG sources),
  tile index (`MapTile`), `InspectMapTile`.
- Status/progress: `InspectorReady`, `SpriteReady`, `VisibleResultCount`,
  `LastError`, `LastExportDirectory`.

## 2. Adapter and selection state

- `DqixViewerLibrary` owns items, occurrences, sprites, map asset ids, model asset
  ids (memoized), filter methods (`Filter`, `FilterSprites`), `ReadNative`,
  `ById`, `FindOccurrences`.
- `DqixViewerSelection` is a separate selection object; IDs deduplicate; filter
  changes do not reset selection; unknown IDs reject explicitly; clear is explicit.
- Saved selections persisted via `DqixSavedSelections` to a directory of JSON files
  named by SHA-256 of the group name; malformed files surface `LastError` without
  clearing picks.
- Sprite mode groups multiple native textures into one source row; selection of
  sprite textures expands to contributing native IDs; paging does not clear picks.

## 3. Exports

- Native exact copy export produces `export-report.json` with Status/AssetCount/
  Verification; byte-identical PNG output verified by SHA-256 against originals.
- Folder-picker export is scoped below chosen parent; never overwrites earlier
  folders.
- Export never includes previews/composed images; verification is separate from
  preview.
- Selection persistence and export remain independent of browsing mode.

## 4. Accessibility and layout observations

- Visual styles enabled; controls found by name for automation.
- Advanced timing/source-frame controls hidden by default (progressive
  disclosure already present for animation).
- Pause/play state reflected in button text.
- High-DPI, keyboard focus, long labels, themes: not explicitly verified in the
  captured tests; listed as open items.
- The test harness drives the real WinForms message loop (`DoEvents`), so UI
  responsiveness is observable but not numerically baselined.

## 5. Baseline conditions (from tests and scripts)

- Native cohort: `CanonicalAssets` items, `Occurrences` occurrences (values come
  from checkpoint; not reproduced here).
- Sprite paging: 100 rows per page; full sprite listing bounded to 100-row page.
- Map browser: 268 OBG sources; regional tile links (e.g. F01M0001 tile 7).
- Search debounce: tests sleep ~300 ms after typing before asserting
  `InspectorReady`/`SpriteReady`.
- UI timeout guard in tests: 30 s per `Pump` condition.
- Export verification: SHA-256 byte equality against original PNG.

## 6. Measured baseline (navigation-only, warm cache, 2026-10-18)

Conditions: full cohort (113340 canonical assets, 139170 occurrences, 1446 sprites, 268 maps);
field_satori query with painted thumbnails/inspection; three native/sprite round trips;
F01 source query and preview. Phase `before`, NavigationOnly=true, CacheState=warm,
PeakBytes=706760704 (~674 MB).

| Operation | Milliseconds |
| --- | ---: |
| textures-search-book-painted-inspection | 408.6 |
| switch-sprites-1 | 190.7 |
| switch-textures-1 | 191.4 |
| switch-sprites-2 | 179.4 |
| switch-textures-2 | 162.3 |
| switch-sprites-3 | 180.8 |
| switch-textures-3 | 149.0 |
| maps-search | 382.4 |
| maps-first-preview | 165.0 |
| maps-repeat-preview | 110.6 |

Cold-startup and external-drive numbers remained unmeasured in the 2026-10-18 pass.
A 2026-10-19 follow-up captured full-cohort cold/warm startup, warm navigation and
memory: see `performance-baseline-2026-10-19.md`. Summary: warm startup 23.6-24.1 s
wall (initialization ~20 s; show-to-first-results 1.6-1.9 s), cold application-cache
startup 51.35 s, warm `field_satori` search 272.7 ms, native/map preview
59.4-69.6 ms, peak ~746-780 MiB; external-drive hardware was unavailable (no
removable volume).

## 6b. Performance cost centers

- Startup: `Initialize-DqixViewerStartup.ps1` + library construction; checkpoint
  loading; manifest hashing.
- Preparation: `Invoke-DqixRomPreparation.ps1` (not in this repo's test path for
  viewer tests; uses prepared checkpoint).
- Search/filter: `Library.Filter` over full cohort; sprite grouping.
- Preview: native PNG decode (`ReadNative`), sprite document load + clip decode,
  map OBG rasterization.
- Export: file copy + verification hashing.
- Process/verification costs: Apicula conversion, protected-input checks.

The 2026-10-18 pass captured no numeric baseline. `Measure-DqixNavigation.ps1` was
run on 2026-10-19 for warm/cold navigation and startup numbers; see
`performance-baseline-2026-10-19.md`. Budgets still require agreement.

## 7. Proposed Explore / Research wireframes

Explore (default, approachable):
- Left: asset types (Textures, Sprites, Maps) + simple filters.
- Center: results grid with thumbnails + search; paging.
- Right: preview + identity (name, dimensions, source) + "Research" toggle.
- Advanced/exclusion controls collapsed; animation advanced panel hidden.

Research (technical):
- Left: contexts, collections, research queues, provenance.
- Center: results + relationship/evidence tables.
- Right: identity, relationships, code references, evidence, notes/proposals,
  source pin, uncertainty, stale-reference indicators.
- Progressive disclosure: technical fields (addresses, hashes, provenance) shown
  only in Research mode or Advanced panel.

Progressive-disclosure rules:
- Default to approachable details; technical info behind explicit toggle.
- Keep search/filter/layout/export controls consistent across modes.
- Preserve state and selections on mode switch.
- Pause inactive previews; reject stale background results.
- Support loading/empty/error/unavailable states, keyboard focus, accessible
  names, high DPI, long labels, themes, predictable resizing.

## 8. Existing-workflow preservation checklist

- Native textures remain default browsing mode.
- Sprite-texture/map/model exclusion toggles retain exact-set semantics.
- Selection deduplication and persistence across filter/mode changes.
- Saved groups load/replace confirmation behavior.
- Export byte-exactness and report verification.
- Map browser regional tile links.
- Sprite timing after owner review: approximate Normal is now 60 inspection ticks/s
  (the previous 4x setting) with an 8x ceiling; models retain their prior timing
  profile. This is not native-rate evidence and still requires owner visual recheck.
- Manifest hash preservation (no mutation of source manifests).

## 9. Recommended numeric budgets (placeholders pending measurement)

Set after running `Measure-DqixNavigation.ps1` and a cold-start stopwatch:

- Cold startup to first useful results: <= 5 s (SSD), <= 15 s (external drive).
- Warm startup: <= 2 s.
- First useful results after search: <= 500 ms for <= 10k items.
- Preview latency (native PNG): <= 200 ms; sprite clip: <= 500 ms.
- UI heartbeat: no > 100 ms unresponsive gaps during filtering/export.
- Peak memory: TBD from baseline + 25% headroom.
- Cache growth: bounded by preparation receipts; no unbounded temp.

These are recommendations, not accepted thresholds, until Gate G0 measurement.

## 10. Open items

- `Measure-DqixNavigation.ps1` was run on the full checkpoint on 2026-10-19; see
  `performance-baseline-2026-10-19.md`. `Test-DqixTextureViewer.ps1` on a real
  checkpoint and external-drive hardware remain open.
- High-DPI/keyboard/theme manual checks not yet recorded.
- No diagnostic service yet (Wave 1 R1).
- No portable project storage yet (Wave 2 P1).
