# Agent 2 performance baseline, cycle 2026-12-26

Directive: "DQIX Asset Explorer - Master Directive: Asset Intelligence, Fidelity and
Performance". Baseline commit `82414e8b`; measured head `b9caa2f6a989` (carries the D-2 and D-5
fixes). Product version `0.8.0`, branch `release/v1.0-integration`, no tag, no publish.

## What was measured

- Exe: `C:\ci\artifacts\DQIXAssetExplorer-b9caa2f6a989.exe`, 301,228,886 bytes, SHA-256
  `dae33644a0b93c998b8e0b2e5149e30dc98d835f298c9346294948b21361e466`,
  ProductVersion `0.8.0+b9caa2f6a989.b9caa2f6a989fd3a6763fed4debb3b292a03bd97`.
- Workspace for the startup, worker and cancel probes:
  `C:\Users\johnn\Desktop\1TestBuild\a5bbe96f69256d97`, build `b-251d452f2153`
  (13 stage receipts including `inventory`, no `INCOMPLETE.txt`, 7,521 unpacked files, 104,031
  inventory entries). This build has its own `UNIVERSAL_INVENTORY`; the accepted reference
  `ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` has no inventory stage, so it was not used for the
  inventory metrics. The workspace was not modified beyond the normal app caches and probe
  output folders created by the runs.
- ROM for `-Rom` metrics: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`
  (SHA-256 `a5bbe96f69256d97...`).
- Host: the shared developer PC, not a quiet bench. Repeat runs vary by about 1 to 3 s on
  startup. Every number below is from a run in this cycle on this exe.
- Probes used (all already in `Program.cs`): `-Version`, `-StartupProbe`,
  `-PerformanceProbe`, `-WorkerProbe`, `-CancelProbe`; `DQIX_VIEWER_PROFILE=1` adds the
  `TRACE|` phase lines. The repeatable driver is
  `tests/agent2/Measure-DqixPerformanceList.ps1`. Raw logs for this baseline are in
  `C:\Users\johnn\Desktop\v1-acceptance\perf-baseline-b9caa2f-2026-12-26\`.
- Cold bundle startup was run once with `DOTNET_BUNDLE_EXTRACT_BASE_DIR` on an empty folder.
  Cold catalog cache was run with `-CacheDirectory` on a new folder inside the workspace.

## Before table, directive section 15 list

| Item | Before (ms unless noted) | Method | Target | Target met? |
| --- | ---: | --- | --- | --- |
| `-Version` warm process time | 2,455-2,485 (29.8 MB working set) | process timer | - | - |
| Cold startup (fresh bundle extraction) | wall 33,076; `load.window_cold_start` 32,496 | `-StartupProbe` with empty bundle base | under 10 s (warm target) | No |
| Warm startup | `load.window_cold_start` 27,813-29,979; wall 28,674-31,017 | `-StartupProbe`, 4 runs | under 10 s | No |
| Cold catalog cache | wall 35,029; `load.workspace_open` 19,419; `load.startup.catalog_build` 5,597 | `-StartupProbe -CacheDirectory <new>` | under 10 s (warm target) | No |
| Workspace loading | `load.workspace_open` 14,698-19,619 | `-PerformanceProbe` / `-StartupProbe` | no separate target | - |
| Workspace loading breakdown | `startup.library` 10,045-14,298; `startup.catalog` 1,359-1,698; `startup.area_manifest` 827-2,052; `startup.model_options` 761-987; `startup.font_bind` 201-423; `startup.checkpoint` 142-197 | `-StartupProbe` | - | - |
| First viewer opening | `viewer_construct` 3,038-3,934; `attach_maps` 744-1,244; `attach_packages` 2,056-3,225; `attach_fonts` 64-120; `window_create` 4,222-5,835; `window_paint` 1,321-1,839; `window_show` 5,543-7,674 | `-StartupProbe` | no separate target | - |
| Inventory loading | `load.inventory_load` 2,024-2,402 (104,031 entries) | `-PerformanceProbe -Inventory` | under 3 s | Yes, on its own |
| Inventory to first page | `load.all_files_first_page` 1,907-2,356 (500 rows); load + first page 4,300-4,800 | `-PerformanceProbe -Inventory` | under 3 s (loading) | No for load + first page |
| Search latency | `load.all_files_search` 123-235 (8,827 matches for `nsbmd`) | `-PerformanceProbe` | under 500 ms | Yes |
| Filter latency | `load.all_files_filter` 14-19 (6,049 NARC matches) | `-PerformanceProbe` | under 500 ms | Yes |
| Sorting latency | not measured: no probe metric in this exe | - | under 500 ms | Not measured |
| Pagination | `load.all_files_page_change` 4-6 | `-PerformanceProbe` | under 500 ms | Yes |
| Selection / nested navigation | `load.all_files_selection` 19-52; `load.all_files_nested_navigation` 22-27; `load.all_files_open_in_viewer` 1-2; `load.all_files_hex` 6 | `-PerformanceProbe -Rom` | no separate target | - |
| Thumbnail generation | not measured: no probe metric in this exe | - | no separate target | Not measured |
| Model loading | `load.model` 42-68; `load.model_preview_first_frame` not measured (needs window); glTF `load.export` 172-332; `load.export_verify` 4-7 | `-PerformanceProbe` | initial preview under 5 s | Not measured |
| Map loading | `load.map_2d` 1-9; `load.area_3d` 2,070-2,564 (21 states) | `-PerformanceProbe` | gameplay/map under 5 s | Yes for this probe path |
| Movie / audio / archive | `load.movie` 7-35; `load.audio` 27-126; `load.archive_expand` 12-24 | `-PerformanceProbe` | no separate target | - |
| Player preview initialization | not measured: packaged probes do not cover it | - | under 5 s | Not measured |
| Animation switching | not measured: packaged probes do not cover it | - | under 500 ms | Not measured |
| Individual exports | `load.all_files_export_single` 40; glTF export 172-332 | `-PerformanceProbe -Rom` | no separate target | - |
| Batch exports | `load.all_files_export_batch` 1,613 (100 files); `load.all_files_hash_verify` 39 (101 files) | `-PerformanceProbe -Rom` | no separate target | - |
| Memory usage | browsable working set 448.2-489.8 MB; export working set 498.0 MB, peak 489.8-498.0 MB (probe points); peak whole process 487.5 MB (cold bundle run); `-Version` 29.8 MB | `-PerformanceProbe` POINT / sampler | no separate target | - |
| Cancellation latency | catalog stop 1,774 ms after cancel (window answered 38 ticks during the 1,200 ms wait); gameplay load stop 129 ms after cancel; gameplay export stop 1 ms after cancel | `-CancelProbe` | no separate target | - |
| Application closing | not measured: no probe metric in this exe | - | under 2 s | Not measured |
| UI-thread blocking (`-WorkerProbe`) | catalog 183,954 rows held the window 6,255 ms, 0 timer ticks; text tables 110 held 9,800 ms, 0 ticks; gameplay export 6,451 rows 330 ms, 0 ticks; startup 16,036 ms, 0 ticks | `-WorkerProbe` | gameplay loading under 5 s | No for the 9.8 s text-table load |

The previously observed "gameplay viewer loading about 31 seconds" and "initial player rig
availability 14-33 seconds" were not re-measured by a packaged probe in this cycle. The measured
related number is the 9.8 s text-table load that blocks the window.

## Startup trace on `b9caa2f`, top phases

`DQIX_VIEWER_PROFILE=1 -StartupProbe` on the workspace above. `window_cold_start` 29,047 ms in
that run, wall 29,754 ms.

| Phase | ms | Meaning |
| --- | ---: | --- |
| `startup.protected-paths` | 5,404.5 | third pass of `DqixViewerLibrary`: resolve every non-empty recorded path to a directory for the export guard |
| `startup.occurrences-index` | 3,890.0 | second pass of `DqixViewerLibrary`: 21,042 occurrence rows, each re-resolving its canonical path |
| `viewer.navigation-column` | 2,196.3 | viewer constructor segment: creates every tab and its page (All Files, Text, Gameplay, Animations, Movies, Player Preview, research, audio) and starts `AllFilesCatalog` scans |
| `startup.assets-index` | 1,856.3 | first pass: 16,026 asset rows and their paths |
| `startup.cache-read` | 900.1 | read the startup catalog cache |
| `navigation.total` | 694.9 | `NavigateTo("All Files")` during the `Shown` handler |
| `navigation.state-and-controls` | 601.6 | part of that navigation |
| `startup.cache-checksum` | 594.2 | verify the catalog cache checksum |
| `navigation.all-files-select` | 507.9 | select and create the All Files tab |
| `startup.hash-first-pass` | 422.8 | hash the catalog inputs |
| `startup.asset-search-index` | 88.0 | search text for assets |
| `startup.map-control-handles` | 215.2 | map controls prepared inside `AttachMaps` |
| `viewer.shell-frame` | 174.1 | shell frame construction |
| `startup.theme-tree` | 7.7 | theme applied to the control tree on `Shown` |

`attach_packages` (2,056-3,225 ms) is outside the trace phases: `DqixPackagePanel.Scan` walks the
7,521 unpacked files and reads container headers at construction time.

## Measured bottlenecks and top items

Ranked by measured cost and by how little risk the fix carries. Expected gains are estimates from
the measured phase costs, not yet measured results, unless marked "done".

1. **Path resolution in `DqixViewerLibrary` (measured 11.5 s of a 29.0 s startup).**
   - Done in `7411ea9`: cache the result of `FullPath` per manifest path string and compute the
     build folder once. Measured on the same workspace and exe pair, `-StartupProbe` with
     profile: `startup.library` 10,045 -> 6,273 ms; `startup.occurrences-index`
     3,877 -> 246 ms; `load.window_cold_start` 28,702 -> 23,554 ms; wall 29,958 -> 24,322 ms
     (second run of each exe, both warm). Path rules and guards are unchanged.
   - Remaining `startup.protected-paths` is still about 3,800-4,000 ms: about 32,000 unique
     recorded paths, each checked with `File.Exists`/`Directory.Exists` to choose the build
     folder or the manifest folder. Next step: cache the existence decision per directory
     prefix with the exact same fallback rule. Expected gain about 2-3 s.
2. **Eager viewer construction and tab work (2,196 ms in the constructor + 2,056-3,225 ms
   package scan + 744-1,244 ms map controls).** Create the Packages panel scan, the Maps
   controls, and the non-visible pages only when their tab is first shown. Expected gain about
   4-6 s of startup and a smaller first window paint; requires tab tests and `-SelfCheck` to be
   rechecked.
3. **Window show and first paint (5,543-7,674 ms).** The `Shown` handler navigates to All Files,
   applies the theme to the whole tree, and places splitters. Measure the sub-parts of
   `window_create` and defer non-visible work. Expected gain about 2-4 s.
4. **All Files first page (1,907-2,356 ms after a 2,024-2,402 ms load).** Cache the filtered and
   sorted first page with the loaded inventory so the page appears without rebuilding 104,031
   rows. Expected gain 1-2 s and a met "inventory loading under 3 s" when load and first page
   are counted together.
5. **UI thread blocking and cancellation.** The catalog walk (6,255 ms for 183,954 rows) and the
   text-table load (9,800 ms for 110 tables) run on the window thread with zero timer ticks, and
   catalog cancel takes 1,774 ms to stop. Move both to the existing worker path and check the
   cancel token per batch. Expected result: the window keeps answering, text load under 5 s,
   catalog cancel under 500 ms.
6. **Startup cache verification (about 1.9 s: hash 423 + checksum 594 + read 900 ms).** Not
   changed now: the full-hash identity check is a guard and must stay. Revisit only with a
   measured safe change (for example a larger read buffer), not by skipping verification.

Not yet measured by a packaged probe and therefore not claimed: sorting latency, thumbnail
generation, player preview initialization, animation switching, application closing. Add one
`-PerformanceProbe` metric for each in Phase B before reporting a target against them.

## D-5 confirmation on a real workspace

`tests/agent4/Verify-DqixContainerIndependent.ps1` was run at `b9caa2f` with:
workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
(7,521 unpacked files, clean reference), inventory
`C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`).
Result: `Independent container review passed: 369 checks; rows=104031; ... panelContainers=5928;
samples=5 (82 members, 20 extracted); scanMs=11020; cachedPanelMs=785; scanCachedMs=750;
inventoryLoadMs=3308`. The script no longer hard-codes 7,521 files; it checks the 5,928
candidates (5,797 high + 131 rare) against the workspace's own file list.

## Limits of this baseline

- A shared host, not a quiet machine; startup numbers vary by about 1-3 s between runs.
- The startup probes used the complete test build `1TestBuild/.../b-251d452f2153`, not the
  accepted `ws-a2` reference, because only the former has a universal inventory. The two builds
  have the same ROM hash and 7,521 unpacked files.
- Windowed-only metrics (`model_preview_first_frame`, `texture_page`) and the five items listed
  as not measured were not measured. No GUI window was opened by this work.
- No ROM preparation, release tag, publish or `accept:release` job was run.
