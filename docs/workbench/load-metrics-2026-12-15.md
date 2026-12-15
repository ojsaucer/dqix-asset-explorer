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
