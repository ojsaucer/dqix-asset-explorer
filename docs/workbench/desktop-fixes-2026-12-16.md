# Desktop fixes — 2026-12-16

Status: **Real-data Verified** (headless) and **Manually Accepted** on `6b50b5e5dd60`
for the missing-inventory message, the "Build inventory..." button and the batch
extract progress bar and working Cancel. Jay ran the exe himself on his own PC on
2026-12-15 19:52 (America/Denver), said "it works correctly", and confirmed "yes"
that both items were checked. Scope: the message and button show (not reported as
clicked to build an inventory) and the progress bar shows with Cancel working. The
gate result is recorded below.

Branch: `v1/05-allfiles-batch-fixes` (base `4aeaaaf46111` on
`gitlab-dqix/release/v1.0-integration`).

## Completed

1. **All Files missing-inventory message and startup check**
   (`src/DqixDesktop/Shell/AllFilesPage.cs`, `src/DqixDesktop/DqixTextureViewer.cs`)
   - `AllFilesPage.CheckInventoryAtStartup()` runs when the window is built and
     shows the missing-inventory status before the tab is opened instead of an
     empty page. A valid workspace keeps the existing lazy placeholder and
     loads on tab open.
   - The status now names the workspace used and the exact expected file:
     `All Files unavailable: universal inventory JSON not found at <path>. Workspace used: <workspace>.`
   - When a ROM is in the session (`DQIX_ROM` / `DQIX_ROM_PATH`) and the file
     is missing, the page shows a `Build inventory...` button
     (`AllFilesBuildInventory`) and says so in the status. The button runs the
     existing `inventory` preparation stage on a worker with
     `PrepareService.RunSingleStage` and then loads the new inventory.
   - `ShellProbeReport` prints the All Files status and build-offer state, so
     the headless probe can prove the message without a visible window.
2. **Batch extraction off the UI thread** (`src/DqixDesktop/Shell/AllFilesPage.cs`)
   - `DqixAllFilesStore.ExtractBatch` has a cancellation/progress overload; the
     existing synchronous overload keeps its signatures and behaviour.
   - `AllFilesPage.PromptExtractSelected` starts multi-row extraction with
     `StartExtractBatch`: the worker opens its own ROM session, writes the same
     files, counts and manifest, reports progress through a progress bar
     (`AllFilesExtractProgress`) and can be stopped with `Cancel`
     (`AllFilesCancelExtract`). Completed files and their manifest rows are
     kept on cancel.
   - Single-file extraction, the short-lived session and all existing sync
     methods used by tests and the performance probe are unchanged.
3. **PowerShell startup cache parameter bug**
   (`Initialize-DqixViewerStartup.ps1`)
   - Confirmed: line 58 assigned `$cacheDirectory = $env:DQIX_COMPILE_CACHE`.
     PowerShell variable names are case-insensitive, so this overwrote the
     mandatory `[string]$CacheDirectory` parameter (null when the environment
     variable was unset, wrong folder when set).
   - Fixed by renaming the local to `$compileCacheDirectory`; the catalog still
     receives the caller's `$CacheDirectory`.
   - `Test-DqixViewerStartup.ps1` now parses the script and fails if any
     assignment targets the `CacheDirectory` parameter.
4. **Helper drift record** — refreshed `tests/workbench/helper-port-drift.json`
   for the port-only changes in `src/DqixDesktop/DqixTextureViewer.cs`.

## Verified (headless)

| Check | Result |
| --- | --- |
| `Test-DqixAllFilesPage.ps1` (synthetic gate fixture) | PASS 160 checks (was 146 before this change; added missing-inventory/startup/build-offer/async-batch/cancel checks) |
| `Test-DqixViewerStartup.ps1` | PASS 59 startup assertions (includes new CacheDirectory parameter clobber check) |
| `Test-DqixHelperDrift.ps1` | PASS 5 pairs, 18 checks |
| `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` | 0 errors, 11 warnings (pre-existing) |
| Published exe `b1e70ab` | bytes 299,856,726; SHA-256 `bf999cc0dba36d8ed89a7e73c0b0c633e070259528b3fa1ccf862ed30d523b2c`; `-Version` `1.0.0+b1e70abd3d4f.b1e70abd3d4f91aa83a962cdf1065bacceba1294` |
| New exe `-SelfCheck` on copied valid workspace | exit 0; all sections opened (including All Files page controls) |
| New exe `-ShellProbe 1350x850`, valid inventory, ROM set | exit 0; `All Files status: loaded 104,031 entries ... \| build offer False`; no clipping |
| New exe `-ShellProbe 1350x850`, inventory folder moved away, ROM set | exit 0; status named the workspace and exact expected `UNIVERSAL_INVENTORY\universal-inventory.json`; `build offer True`; no clipping |
| New exe `-ShellProbe 1350x850`, inventory folder moved away, no ROM | exit 0; same workspace/path naming; `build offer False`; no clipping |
| Gate (`tests/Run-DqixFullGate.ps1`) | PASS 139 suites, 139 pass, 0 fail, 0 skip, 0 no-code; exit 0; 18:21:45–18:43:01 local (1,277 s) |

## Measurements

Existing fixed metric names from `-PerformanceProbe` on the copied workspace
with the canonical inventory and ROM (same command for both exes):

| Metric | Before: `4aeaaaf46111` | After: `b1e70ab` |
| --- | ---: | ---: |
| `load.all_files_export_batch` (100 small rows) | 1,692 ms | 1,880 ms |
| `load.all_files_export_single` | 37 ms | 42 ms |
| `load.all_files_first_page` | 1,833 ms | 2,486 ms |
| `load.all_files_page_change` | 14 ms | 5 ms |
| `load.all_files_search` | 65 ms | 64 ms |
| `load.all_files_filter` | 16 ms | 10 ms |
| `load.all_files_nested_navigation` | 38 ms | 28 ms |
| `load.all_files_hex` | 20 ms | 18 ms |
| `load.all_files_hash_verify` | 43 ms | 37 ms |
| `load.inventory_build` | 13,797 ms | 14,900 ms |
| `load.inventory_load` | 1,952 ms | 2,274 ms |
| All Files browse working set | 869.3 MB | 935.3 MB |
| All Files export working set | 875.0 MB | 937.5 MB |

Batch extraction time is the same order (run variation); the user-visible
change is that the window keeps pumping messages. Headless UI-thread probe
(same 100 rows, timer tick every 20 ms):

| Path | Files written / failures / manifest rows | Total | Longest UI-thread gap |
| --- | --- | ---: | ---: |
| Old path: synchronous `ExtractBatch` on the UI thread | 100 / 0 / 100 | 1,652 ms | 1,658 ms (window frozen) |
| New path: `StartExtractBatch` worker with progress + cancel | 100 / 0 / 100 | 1,278 ms | 48 ms |

Saved files hashes matched between both paths (`same-files=True`).

## Remaining

- None for these two visual checks: Jay confirmed the named workspace/path missing-inventory
  message and the `Build inventory...` button on a workspace with no inventory, and the batch
  extract progress bar and working Cancel, on `6b50b5e5dd60` on 2026-12-15 19:52. The report
  does not say that he clicked `Build inventory...` to build an inventory.
- Merged at `4549dcb` into `6b50b5e`; the final integration exe `DQIXAssetExplorer-6b50b5e5dd60.exe`
  was published by pipeline `3205338495`.

## Defects

- `Initialize-DqixViewerStartup.ps1` parameter overwrite **confirmed and
  fixed** (owner: this branch; master should note the fix in integration).
- No new defects found in the All Files or batch paths; `load.all_files_export_batch`
  timing is unchanged within run variation.

## Integration

- Merged by master at `4549dcb` into `6b50b5e` on `release/v1.0-integration` and built as
  `DQIXAssetExplorer-6b50b5e5dd60.exe` (pipeline `3205338495`). Branch `v1/05-allfiles-batch-fixes`
  (commits `b1e70ab` + this report) is on `gitlab-dqix`.
- No changes to `Initialize-DqixSymbolsHelpers.ps1` (same local variable name
  there is not a parameter in that script).
- No ROM-derived assets committed; ROM, accepted workspace and apicula bundle
  untouched.

## Next action

- Recorded complete for this workbench: Jay's manual check on `6b50b5e5dd60` is in the
  acceptance ledger. Remaining release steps are outside this branch (manual `accept:release`
  not run; clean-room step 8 on the `4aeaaaf46111` clean-room workspace NOT TESTED).

## Blockers

- None for the code and headless checks. Visible-window acceptance needs Jay.
