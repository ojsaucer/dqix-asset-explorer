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
| `load.all_files_selection` | All Files selects one row by resource id (`AllFilesPage.SelectRowById`). |
| `load.all_files_open_in_viewer` | All Files opens a routable row through its viewer route (`AllFilesPage.OpenRow`). |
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
changes); after was the final merged head `e14e5ca` (cache changes plus the release branch
change `bd7d3d8`). Both runs used `Workers = 1`. An earlier after run at branch commit
`5b7d143` took 426,038 ms with the same counts.

| Gate result | Baseline `f59d6d2` | After `e14e5ca` |
| --- | ---: | ---: |
| Suites | 139 | 139 |
| Failed suites | 0 | 0 |
| Skip reports | 13 | 13 |
| Skipped suites | 9 | 9 |
| Exit code | 0 | 0 |
| Start (local) | 2026-12-15 02:37:55 | 2026-12-15 04:02:58 |
| End (local) | 2026-12-15 02:46:40 | 2026-12-15 04:10:01 |
| Total wall | 525,340 ms (8m 45s) | 422,999 ms (7m 03s) |
| Change | | -102,341 ms (-19.5%) |

The skipped suite set and the per-suite run/skip status are identical in both local runs.
The 13 skip reports come from 9 skipped suites plus 3 suites that ran and wrote an
internal skip report (`Test-DqixMapGeometryContract.ps1`, `Test-DqixObg.ps1`,
`Test-DqixSymbolNativeAudit.ps1`), with `Test-DqixTextureCoverage.ps1` writing two.

## CI gate on `5b7a33b` and `be5faea`

Source: runner log `C:\Users\johnn\Desktop\dqix-runner\runner.log` and the gate
output of pipeline `3201576581` job `18990407518` (`GATE-START`, `GATE-END`,
`GATE-METRIC` and `SKIPS` lines). The release CI gate is job `test:rom-free-gate`.

| Measure | `5b7a33b` | `be5faea` |
| --- | ---: | ---: |
| Pipeline | `3200958429` | `3201576581` |
| Gate job | `18985874102` | `18990407518` |
| Job duration | 708.852 s | 409.303 s |
| Change | | -299.549 s (-42.3%) |
| Suites | 139 | 139 |
| Failed suites | 0 | 0 |
| Exit code | 0 | 0 |

On `be5faea` the gate metric total was 396,069 ms (`setup` 90 ms,
`process_wait` 393,104 ms, `output_scan` 187 ms, `suite_run` 394,918 ms,
`summary` 19 ms). The gate passed all 139 suites with 14 skip reports from 13
suites: 10 suites had status `skipped` and 3 suites ran with an internal skip
report (`Test-DqixMapGeometryContract.ps1`, `Test-DqixObg.ps1`,
`Test-DqixSymbolNativeAudit.ps1`), with `Test-DqixTextureCoverage.ps1` printing
two lines. `Test-DqixPreparationRecovery.ps1` adds the extra skip report and
skipped suite in the clean CI test job because the desktop Release DLL is absent
(commit `b770fbb`); the local Workers=1 run on `e14e5ca` has the desktop build
output and reports 13 skip reports from 12 suites (9 skipped suites).

| Gate driver stage | Baseline (ms) | After (ms) | Change (ms) |
| --- | ---: | ---: | ---: |
| `setup` | 75 | 111 | +36 |
| `process_wait` | 522,593 | 420,383 | -102,210 |
| `output_scan` | 200 | 183 | -17 |
| `suite_run` (sum of suite wall) | 524,908 | 422,270 | -102,638 |
| `summary` | 9 | 8 | -1 |
| `total` | 525,340 | 422,999 | -102,341 |

| Top suite (baseline) | Status | Baseline (ms) | After (ms) |
| --- | --- | ---: | ---: |
| `Test-DqixPreparationCleanup.ps1` | ran | 23,576 | 19,634 |
| `Test-DqixSymbols.ps1` | ran | 21,689 | 18,411 |
| `Test-DqixExportThroughput.ps1` | ran | 18,461 | 15,778 |
| `Test-DqixModelViewportResize.ps1` | ran | 14,957 | 14,183 |
| `Test-DqixViewerCheckpoint.ps1` | ran | 12,755 | 13,231 |
| `Test-DqixRomCheckpoint.ps1` | ran | 12,221 | 11,966 |
| `Test-DqixBundleReadiness.ps1` | ran | 10,211 | 9,926 |
| `Test-DqixMapAreaAutoSelect.ps1` | ran | 12,083 | 9,520 |
| `Test-DqixNavigationDpi.ps1` | ran | 15,017 | 9,514 |
| `Test-DqixModelAutoLoad.ps1` | ran | 9,914 | 9,445 |

| Largest suite saving | Baseline (ms) | After (ms) | Saved (ms) |
| --- | ---: | ---: | ---: |
| `Test-DqixAudioBrowser.ps1` | 8,373 | 2,509 | 5,864 |
| `Test-DqixNavigationDpi.ps1` | 15,017 | 9,514 | 5,503 |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | 5,447 | 639 | 4,808 |
| `Test-DqixResearchReviewCorrections.ps1` | 8,213 | 3,878 | 4,335 |
| `Test-DqixGltfExternalTexture.ps1` | 5,792 | 1,467 | 4,325 |
| `Test-DqixViewerResearchSelection.ps1` | 9,868 | 5,552 | 4,316 |
| `Test-DqixAllFilesBrowser.ps1` | 11,887 | 7,750 | 4,137 |
| `Test-DqixViewerShellBinding.ps1` | 8,939 | 4,863 | 4,076 |
| `Test-DqixPreparationCleanup.ps1` | 23,576 | 19,634 | 3,942 |
| `Test-DqixSseqRender.ps1` | 4,803 | 1,070 | 3,733 |

## Load metrics before and after

The earlier probe printed eight long names; five were measured and three need a window.
The new probe keeps the same measurement code and adds the fixed names. Before values are
from the old probe run at 02:57 on the same machine, workspace (`dqix-ws-nops2`) and ROM
(SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`). After values
are from the new probe run at 04:11 on final head `e14e5ca` with `-Rom` and `-Inventory`,
same workspace and ROM. The app load code paths were not changed in this job except that the
merged release commit `bd7d3d8` now builds the area model manifest during startup. The earlier
probe run on branch commit `5b7d143` (before that merge) measured `load.workspace_open` 4,936 ms
and `load.inventory_build` 45,887 ms; the final run measured 16,721 ms and 10,520 ms. Disk cache
state and the merged startup work affect those two rows. Only measurement code changed here.

The area manifest build that runs at startup from the merged release commit
`bd7d3d8` is described in `area-model-manifest-2026-12-15.md`.

| Fixed metric | Before (ms) | After (ms) | Note |
| --- | ---: | ---: | --- |
| `load.window_cold_start` | not measured | not measured | needs window |
| `load.workspace_open` | 12,375 | 16,721 | measured both; merged startup work |
| `load.catalog_build` | 15,123 | 7,878 | measured both |
| `load.inventory_build` | not measured | 10,520 | new metric; retail ROM |
| `load.inventory_load` | not measured | 1,254 | new metric |
| `load.all_files_first_page` | not measured | 940 | new metric |
| `load.all_files_page_change` | not measured | 1 | new metric |
| `load.map_2d` | not measured | 0 | new metric |
| `load.area_3d` | not measured | 3,400 | new metric |
| `load.model` | not measured | 16 | new metric |
| `load.movie` | not measured | 2 | new metric |
| `load.audio` | 33 | 10 | measured both |
| `load.archive_expand` | 21 | 7 | measured both |
| `load.model_preview_first_frame` | not measured | not measured | needs window |
| `load.texture_page` | not measured | not measured | needs window |
| `load.export` | 118 | 30 | measured both |
| `load.export_verify` | not measured | 2 | new metric |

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

