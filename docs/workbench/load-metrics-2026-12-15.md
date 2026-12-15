# Named load metrics (2026-12-15)

One fixed name for each load metric. The performance probe (`-PerformanceProbe`) prints every
name as `PERF|<name>|<ms>`. `Test-DqixPerformance.ps1` copies the same names into
`performance.csv` and `performance.md`. C# preparation receipts carry the same name in their
`Metric` field (`StageReceipt.MetricName`), and this document uses the same table.

One naming rule: every name starts with `load.` and uses lower-case words joined by `_`.
A preparation stage adds its stage name: `load.prep_stage.<stage>`.

| Metric | What it measures |
| --- | --- |
| `load.window_cold_start` | Process start until the main window is first visible. Headless probe: not measured: needs window. |
| `load.workspace_open` | Warm open of the prepared workspace: read the checkpoint, verify catalog inputs and cache, load the saved catalog, bind model and font options, reach the asset tree. |
| `load.catalog_build` | Startup catalog build with a new empty application cache folder (`-ColdCache`). |
| `load.prep_stage.<stage>` | Total wall time (`TotalMilliseconds`) of one preparation stage from `stage-<stage>.json`. Stages in the measured build: `extraction`, `fonts`, `symbols`, `textures`, `2d`, `maps`, `candidates`, `context`, `metadata`, `library`, `checkpoint`. |
| `load.inventory_build` | Build the universal resource inventory from the ROM (`DqixUniversalInventory.Build`). Needs `-Rom <file>`. |
| `load.inventory_load` | Parse and load `universal-inventory.json` with the streaming reader (`DqixUniversalInventoryJson.Load`). |
| `load.all_files_first_page` | All Files page loads the inventory and shows the first page of 500 rows (`AllFilesPage.LoadInventory`). |
| `load.all_files_page_change` | All Files page changes to the next page (`AllFilesPage.GoToPage(1)`). |
| `load.map_2d` | Read and decode the first 2D map OBG listed in `TEXTURE_MAPS/obg-sources.csv` (`DqixObg.Read`). |
| `load.area_3d` | Load one 3D area scene, `B01M05`, from its AMBL and AMDj archives (`DqixAreaScenes.Load`). |
| `load.model` | Read one NSBMD model with its textures (`DqixNsbmd.ReadWithTextures`). |
| `load.movie` | Read one MODS movie container (`DqixModsMovie.Read`). |
| `load.audio` | Read one SDAT bank and its first sequence archive list (`DqixSdatIndex.ListFileIds`, `DqixSseqArchive.Read`). |
| `load.archive_expand` | Expand one AMDj archive to its members (`DqixArchiveView.Read`). |
| `load.model_preview_first_frame` | First frame of a model preview. Headless probe: not measured: needs window. |
| `load.texture_page` | Draw one texture page. Headless probe: not measured: needs window. |
| `load.export` | Export one model to glTF and its textures (`DqixGltfExport.Export`). |
| `load.export_verify` | Read back the exported glTF: check the asset header, check buffers and images exist, compare buffer byte lengths, and hash the glTF and buffer files. |

## Renamed from the earlier probe

The earlier eight long names map one-to-one to the fixed names:

| Earlier name | Fixed name |
| --- | --- |
| cold start to first window visible | `load.window_cold_start` |
| open the prepared workspace and reach the asset tree | `load.workspace_open` |
| full catalog build on the retail ROM | `load.catalog_build` |
| expand one archive to its members | `load.archive_expand` |
| first frame of a model preview | `load.model_preview_first_frame` |
| draw one texture page | `load.texture_page` |
| open the sound browser list | `load.audio` |
| export one model to glTF | `load.export` |

## How to run

`Test-DqixPerformance.ps1` runs the existing probe and writes the same names to the receipt files.
Optional arguments: `-Rom <dqix.nds>` times `load.inventory_build`; `-Inventory <universal-inventory.json>`
times `load.inventory_load`, All Files and the other data loads; `-InventoryOut <folder>` writes the
freshly built inventory so the same run can load it.

## Gate before and after (machine JAY, same workspace and ROM)

Both runs used `Test-DqixPublicReadiness.ps1` on machine `JAY`, canonical worktree
`C:/Users/johnn/Desktop/dqix-wt-canonical`. Baseline was commit `f59d6d2` (before the cache
changes); after was commit `5b7d143` with the helper compile cache. Both runs used
`Workers = 1`.

| Gate result | Baseline `f59d6d2` | After `5b7d143` |
| --- | ---: | ---: |
| Suites | 139 | 139 |
| Failed suites | 0 | 0 |
| Skip reports | 13 | 13 |
| Skipped suites | 9 | 9 |
| Exit code | 0 | 0 |
| Start (local) | 2026-12-15 02:37:55 | 2026-12-15 03:50:47 |
| End (local) | 2026-12-15 02:46:40 | 2026-12-15 03:57:53 |
| Total wall | 525,340 ms (8m 45s) | 426,038 ms (7m 06s) |
| Change | | -99,302 ms (-18.9%) |

The skipped suite set and the per-suite run/skip status are identical in both runs.
The 13 skip reports come from 9 skipped suites plus 3 suites that ran and wrote an
internal skip report (`Test-DqixMapGeometryContract.ps1`, `Test-DqixObg.ps1`,
`Test-DqixSymbolNativeAudit.ps1`), with `Test-DqixTextureCoverage.ps1` writing two.

| Gate driver stage | Baseline (ms) | After (ms) | Change (ms) |
| --- | ---: | ---: | ---: |
| `setup` | 75 | 101 | +26 |
| `process_wait` | 522,593 | 423,378 | -99,215 |
| `output_scan` | 200 | 208 | +8 |
| `suite_run` (sum of suite wall) | 524,908 | 425,302 | -99,606 |
| `summary` | 9 | 9 | 0 |
| `total` | 525,340 | 426,038 | -99,302 |

| Top suite (baseline) | Status | Baseline (ms) | After (ms) |
| --- | --- | ---: | ---: |
| `Test-DqixPreparationCleanup.ps1` | ran | 23,576 | 20,869 |
| `Test-DqixSymbols.ps1` | ran | 21,689 | 18,441 |
| `Test-DqixExportThroughput.ps1` | ran | 18,461 | 16,003 |
| `Test-DqixNavigationDpi.ps1` | ran | 15,017 | 9,391 |
| `Test-DqixModelViewportResize.ps1` | ran | 14,957 | 14,155 |
| `Test-DqixViewerCheckpoint.ps1` | ran | 12,755 | 12,742 |
| `Test-DqixRomCheckpoint.ps1` | ran | 12,221 | 11,213 |
| `Test-DqixMapAreaAutoSelect.ps1` | ran | 12,083 | 10,341 |
| `Test-DqixAllFilesBrowser.ps1` | ran | 11,887 | 8,763 |
| `Test-DqixBundleReadiness.ps1` | ran | 10,211 | 9,980 |

| Largest suite saving | Baseline (ms) | After (ms) | Saved (ms) |
| --- | ---: | ---: | ---: |
| `Test-DqixAudioBrowser.ps1` | 8,373 | 2,479 | 5,894 |
| `Test-DqixNavigationDpi.ps1` | 15,017 | 9,391 | 5,626 |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | 5,447 | 577 | 4,870 |
| `Test-DqixResearchReviewCorrections.ps1` | 8,213 | 3,771 | 4,442 |
| `Test-DqixGltfExternalTexture.ps1` | 5,792 | 1,461 | 4,331 |
| `Test-DqixViewerResearchSelection.ps1` | 9,868 | 5,637 | 4,231 |
| `Test-DqixViewerShellBinding.ps1` | 8,939 | 5,209 | 3,730 |
| `Test-DqixAreaScenes.ps1` | 4,943 | 1,216 | 3,727 |
| `Test-DqixSseqRender.ps1` | 4,803 | 1,357 | 3,446 |
| `Test-DqixSymbols.ps1` | 21,689 | 18,441 | 3,248 |

## Load metrics before and after

The earlier probe printed eight long names; five were measured and three need a window.
The new probe keeps the same measurement code and adds the fixed names. Before values are
from the old probe run at 02:57 on the same machine, workspace (`dqix-ws-nops2`) and ROM
(SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`). After values
are from the new probe run at 03:59 with `-Rom` and `-Inventory`, same workspace and ROM.
The app load code paths were not changed in this job; only measurement code was added.

| Fixed metric | Before (ms) | After (ms) | Note |
| --- | ---: | ---: | --- |
| `load.window_cold_start` | not measured | not measured | needs window |
| `load.workspace_open` | 12,375 | 4,936 | measured both |
| `load.catalog_build` | 15,123 | 8,155 | measured both |
| `load.inventory_build` | not measured | 45,887 | new metric; retail ROM |
| `load.inventory_load` | not measured | 1,009 | new metric |
| `load.all_files_first_page` | not measured | 1,202 | new metric |
| `load.all_files_page_change` | not measured | 3 | new metric |
| `load.map_2d` | not measured | 1 | new metric |
| `load.area_3d` | not measured | 3,781 | new metric |
| `load.model` | not measured | 16 | new metric |
| `load.movie` | not measured | 2 | new metric |
| `load.audio` | 33 | 9 | measured both |
| `load.archive_expand` | 21 | 7 | measured both |
| `load.model_preview_first_frame` | not measured | not measured | needs window |
| `load.texture_page` | not measured | not measured | needs window |
| `load.export` | 118 | 38 | measured both |
| `load.export_verify` | not measured | 10 | new metric |

The new probe also read the preparation stage receipts in the workspace build
`b-7cba6c682658` (these are recorded stage totals, not a sum of sequential work):

| Preparation stage metric | TotalMilliseconds |
| --- | ---: |
| `load.prep_stage.extraction` | 28,444 |
| `load.prep_stage.fonts` | 12,148 |
| `load.prep_stage.symbols` | 3,675 |
| `load.prep_stage.textures` | 306,743 |
| `load.prep_stage.2d` | 58,278 |
| `load.prep_stage.maps` | 1,611 |
| `load.prep_stage.candidates` | 327,486 |
| `load.prep_stage.context` | 1,502 |
| `load.prep_stage.metadata` | 9,309 |
| `load.prep_stage.library` | 223,174 |
| `load.prep_stage.checkpoint` | 95,008 |

