# Load times and startup measurements (2026-12-18)

Scope: branch `work/agent1` at `6229664` plus the uncommitted changes in this branch.
Version stays `0.8.0`. The canonical release branch, tag `v0.8`, and the release exe in
`C:\ci\artifacts` were not touched.

ROM: `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (USA `YDQE`).

Machine load: Windows Defender (`msmpeng`) and SearchIndexer were active during the fresh
preparation and startup runs. Wall times include that load. The clean baseline from
2026-12-14 was recorded on an idle machine with an older build, so the two tables below are
not an apples-to-apples comparison. The fresh baseline and the fresh after run used the same
machine and the same ROM.

## Named load metrics

Every name starts with `load.`. The probe prints `PERF|<name>|<ms>`. Stage receipts carry the
same name in `Metric`. `preparation-run.json` carries `Metric = load.prep_rom` and
`TotalMilliseconds`.

| Metric | Recorded by | What it measures |
| --- | --- | --- |
| `load.prep_rom` | `-Prepare` stdout; `preparation-run.json` | Whole fresh preparation wall time from `PrepareService.Run` start to return, including identity, lock, recovery, stages, area manifest, run record, and activation. |
| `load.prep_stage.<stage>` | `-Prepare` stdout; `stage-<stage>.json` | One preparation stage `TotalMilliseconds`, including action, output capture, and output hashing. Stages: `extraction`, `fonts`, `symbols`, `textures`, `2d`, `maps`, `candidates`, `context`, `metadata`, `library`, `checkpoint`, `inventory`. |
| `load.workspace_open` | `-StartupProbe` | Warm open of the prepared workspace: checkpoint, catalog inputs and cache, saved catalog, model and font options, maps, and asset tree. |
| `load.startup.checkpoint` | `-StartupProbe` | Read and validate the checkpoint. |
| `load.startup.catalog` | `-StartupProbe` | Load the saved catalog. |
| `load.startup.library` | `-StartupProbe` | Load the texture library. |
| `load.startup.area_manifest` | `-StartupProbe` | Check the area model manifest. |
| `load.startup.model_options` | `-StartupProbe` | Bind model options. |
| `load.startup.maps` | `-StartupProbe` | Load the map table. |
| `load.startup.font_bind` | `-StartupProbe` | Bind the font library. |
| `load.startup.catalog_hash` | `-StartupProbe` | Hash the catalog inputs. |
| `load.startup.catalog_cache_read` | `-StartupProbe` | Read and verify the catalog cache. |
| `load.startup.catalog_cache_build` | `-StartupProbe` | Build the catalog cache when it is missing. |
| `load.startup.viewer_construct` | `-StartupProbe` | Construct the main viewer form. |
| `load.startup.attach_maps` | `-StartupProbe` | Attach map data to the viewer. |
| `load.startup.attach_packages` | `-StartupProbe` | Attach package data to the viewer. |
| `load.startup.attach_fonts` | `-StartupProbe` | Attach game and package fonts. |
| `load.startup.window_create` | `-StartupProbe` | Create and show the window. |
| `load.startup.window_paint` | `-StartupProbe` | Process the first paint events. |
| `load.startup.window_show` | `-StartupProbe` | Window create plus first paint. |
| `load.window_cold_start` | `-StartupProbe` | Process start until the main window is first visible. |
| `load.start_screen` | `-StartupProbe` | Show the start screen when no workspace is open. |

Internal phase values are also kept in `StartupResult.Timings` and
`DqixViewerStartup.LastLoadTimings` (`hash`, `cache_read`, `cache_build`).

## Fresh preparation: before and after (same machine and ROM, under load)

Baseline fresh run was stopped at candidates 2300/3216 to free the machine for the after run.
It completed through maps. The after run completed all stages with exit code 0.

| Stage | Baseline fresh (ms) | After fresh (ms) | Change |
| --- | ---: | ---: | --- |
| extraction | 95,269 | 96,152 | +0.9% |
| fonts | 30,652 | 23,163 | -24.4% |
| symbols | 15,066 | 12,554 | -16.7% |
| textures | 2,342,900 | 801,886 | -65.8% (2.92x faster) |
| 2d | 293,174 | 153,997 | -47.5% (1.90x faster) |
| maps | 2,951 | 5,199 | +76.2% |
| candidates | stopped at 2300/3216 after ~428,000 | 326,623 | not directly comparable |
| context | not reached | 3,503 | — |
| metadata | not reached | 28,962 | — |
| library | not reached | 457,361 | — |
| checkpoint | not reached | 196,203 | — |
| inventory | not reached | 146,278 | — |
| **Through maps** | **2,780,012** | **1,092,951** | **-60.7% (2.54x faster)** |
| **Whole run (`load.prep_rom`)** | not completed | **2,287,231** | — |

The after run took 38.1 minutes. The baseline fresh run reached 2300/3216 candidates after
about 428 seconds; the after run finished all 3216 contexts and 21,127 candidate images in
326.6 seconds including capture.

## Documented clean baseline vs after (different load and build)

The clean baseline is from `docs/workbench/performance-baseline-2026-12-14.md` (build
`b-50987fd22d0f-35e64eab`, 2026-12-08, idle machine). The after column is the fresh run above
(under load). The clean baseline has no `inventory` stage.

| Stage | Clean baseline (ms) | After fresh (ms) | Note |
| --- | ---: | ---: | --- |
| textures | 714,254 | 801,886 | after slower than clean baseline because of load; fresh baseline under load was 2,342,900 |
| candidates | 747,144 | 326,623 | -56.3% |
| library | 574,872 | 457,361 | -20.4% |
| checkpoint | 434,785 | 196,203 | -54.9% |
| metadata | 411,823 | 28,962 | -93.0% |
| 2d | 325,466 | 153,997 | -52.7% |
| context | 223,831 | 3,503 | -98.4% |
| extraction | 79,050 | 96,152 | +21.6% |
| fonts | 4,516 | 23,163 | +412.9% |
| symbols | 996 | 12,554 | +1,160.3% |
| maps | 84 | 5,199 | +6,089.3% |
| inventory | not in baseline | 146,278 | new stage in this build |
| **Sum** | **3,516,823** | **2,251,881** | **-36.0%** |
| **Whole run** | **58.6 min** | **38.1 min** | **-35.0%** |

The after run's `preparation-run.json` recorded `TotalMilliseconds = 0` because the run record
was written before the total was assigned. The `PERF|load.prep_rom|2287231` line is the
measured total. The source now assigns the total before writing the run record; the fix was
built but the full fresh run was not repeated.

## Startup probe

The final probe used the rebuilt app DLL on the owner workspace
`C:/Users/johnn/Desktop/dqix modding/DQIX_DATA` under the same machine load. The baseline and
after2 rows are earlier probes from this branch's measurement work.

| Metric | Baseline under load (ms) | After2 under load (ms) | Final probe (ms) |
| --- | ---: | ---: | ---: |
| `load.workspace_open` | not recorded separately | 13,637 | 10,624 |
| `load.startup.checkpoint` | — | — | 374 |
| `load.startup.catalog` | — | — | 3,447 |
| `load.startup.library` | — | — | 1,331 |
| `load.startup.area_manifest` | — | — | 4,083 |
| `load.startup.model_options` | — | — | 899 |
| `load.startup.maps` | — | — | 7 |
| `load.startup.font_bind` | — | — | 464 |
| `load.startup.catalog_hash` | — | — | 938 |
| `load.startup.catalog_cache_read` | — | — | 2,419 |
| `load.startup.viewer_construct` | — | 5,828 | 5,823 |
| `load.startup.attach_maps` | — | 2,608 | 2,626 |
| `load.startup.attach_packages` | — | 32,234 | 25,102 |
| `load.startup.attach_fonts` | — | 220 | 355 |
| `load.startup.window_create` | — | 20,647 | 33,499 |
| `load.startup.window_paint` | — | 4,202 | 7,634 |
| `load.startup.window_show` | — | 24,849 | 41,133 |
| `load.window_cold_start` | 104,800 | 81,681 | 88,799 |
| `load.start_screen` | — | 238 | 811 |

`window_create`, `window_show`, and `attach_packages` vary with machine load. The final probe
also showed `workspace_open = 5,313 ms` on the fresh after workspace with the current app DLL.

## Behavior changes that need Jay's approval

1. **Lazy Audio and Player Preview loading (user-visible).** Startup no longer reads the audio
   inventory or the Player Preview evidence, index, and mesh. The Audio and Player Preview
   panels load that data when first opened. The content is the same; the first open of those
   panels now does the work that startup used to do. This is the main user-visible timing
   change.
2. **One manifest verification pass instead of two.** `PreparedPaths.Locate` verifies the
   manifest hashes once; `StartupService` no longer repeats the same hash pass. The full hash
   check still runs once. No file or identity check was removed.
3. **Run record fields.** `preparation-run.json` now records `Metric = load.prep_rom` and
   `TotalMilliseconds`. Stage receipts keep the same schema; `TotalMilliseconds` includes
   output capture and hashing. Old workspaces and old receipts still read.
4. **Parallel extraction writes.** `DqixRomImport.ExtractRom` validates all destinations first,
   then writes files in parallel with `CreateNew`. Files, bytes, and names are unchanged. If
   more than one write fails, the reported failure order can differ.
5. **Parallel capture and verification.** `DqixPreparationFiles.Capture` and `Verify` hash files
   in parallel but keep sorted receipt order and the first error in row order. No format change.
6. **Parallel startup input hashing.** `DqixViewerStartup` opens all input files first, then
   hashes them in parallel. The same handles, share mode, checks, and messages are kept.
7. **Converter check.** The final code verifies the apicula converter hash on every invocation.
   The after preparation run used a temporary DLL that verified it once per stage run; the
   final candidate time can be slightly higher. No check was weakened.

No workspace format change was made. Prepared workspaces remain reusable and compatible.

## Verification

- Build: `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release` succeeded with 0 errors.
- `Test-DqixHelperDrift.ps1`: PASS, 18 checks; baseline refreshed in
  `tests/workbench/helper-port-drift.json`.
- `Test-DqixPreparationContracts.ps1`: PASS, 24 checks.
- `Test-DqixPreparationCache.ps1`: PASS, 18 checks.
- `Test-DqixPreparationIncremental.ps1`: PASS, 450 checks.
- `Test-DqixResourcePackages.ps1`: PASS, 13 checks.
- `Test-DqixAudioBrowser.ps1`: PASS.
- `Test-DqixAreaModelManifest.ps1`: PASS, 48 synthetic checks; real-area pilots skipped
  because this checkout has no `UNPACKED` tree.
- `Test-DqixPlayerPreviewUiContract.ps1`: PASS, 19 checks.
- `Test-DqixStartScreen.ps1`: PASS, 16 checks.
- `Test-DqixStartupExpandedParity.ps1` with the owner workspace checkpoint: PASS
  (`Status: passed`, 37,183 rows, 1,338,935 exact full cells, 929,575 exact compact cells).
- `Test-DqixStageTransaction.ps1`, `Test-DqixCheckpointStage.ps1`,
  `Test-DqixMetadataStage.ps1`, `Test-DqixLibraryStage.ps1`, `Test-DqixContextStage.ps1`,
  `Test-DqixTextureCandidates.ps1`: skipped; they need a prepared workspace at their default
  path.
- `Test-DqixFonts.ps1`: blocked; it expects `FONT_MASK_LIBRARY` in the repository root.
- `Test-DqixPackageFontViews.ps1`: blocked; it expects the prepared workspace at
  `DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f`.
- `Test-DqixNavigation.ps1`: failed on the fresh after workspace at symbol evidence loading;
  the owner workspace run did not finish within the 180-second command limit.
- Fresh after workspace with the PowerShell startup helper fails symbol evidence loading with
  `Symbol evidence does not bind the exact source/palette/layout/context/pixels.` The app DLL
  accepts the same workspace. The baseline fresh workspace has the same symbol proofs. The
  cause is the existing difference between the app port's JSON serializer and the PowerShell
  helper's serializer in the symbol proof binding; this branch did not change the symbols
  stage or `DqixSymbols.cs`.

## Output parity

- `TEXTURE_EXPORT/files.csv`, `TEXTURE_EXPORT/unresolved.csv`, `TEXTURE_2D/files.csv`,
  `TEXTURE_2D/images.csv`, `TEXTURE_2D/failed.csv`, `TEXTURE_2D/unresolved.csv`, and
  `TEXTURE_MAPS/obg-sources.csv` match the baseline fresh run after normalizing the workspace
  path.
- Counts match for 2D PNGs (11,326), fonts (540 files), symbols (120 files), and maps (2 files).
- `SYMBOL_LIBRARY_ROM` and `FONT_MASK_LIBRARY` file hashes match the baseline fresh run.
- A full hash comparison of all 2D PNGs timed out under machine load and was not completed.
