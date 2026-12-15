# All Files performance measurements — 2026-12-15

Status: **Real-data Verified** measurements from the existing fixed-name metric
system (`-PerformanceProbe` / `PERF|` lines and `Test-DqixPerformance.ps1`). No
second measurement tool was added.

## Measurement identity

| Item | Value |
| --- | --- |
| Date/time | 2026-12-15; primary probe 11:30–11:34 local, repeat 11:36–11:37 local (machine clock) |
| Machine | JAY, Windows 11 Home 10.0.26300, Intel i7-9750H 2.60 GHz, 15.8 GB RAM, PowerShell 5.1.26100.10248, dotnet 10.0.405 |
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, Dragon Quest IX (USA) YDQE, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Dataset | canonical universal inventory, 104,031 entries, SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` (summary `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45`), 209 pages of 500 rows |
| Workspace | temp evidence workspace `...a3-acceptance-2026-12-15\ws` (read-only large folders linked, writable metadata copied); accepted workspace not used |
| Source commit | `13e6191` on `a3/all-files-acceptance-2026-12-15` (base `875b9f9`; All Files page/access code unchanged from `915b7ac8`). Built proxy binary `-Version` reports `1.0.0+uncommitted.875b9f9...` because it was built from this working tree just before the commit; its source files are the committed files |
| Latest exe | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279` (used for the three baseline All Files metrics) |
| Method | `DQIXAssetExplorer.exe -PerformanceProbe -Workspace <temp ws> -Inventory <canonical> [-Rom <rom>]`; PERF lines for fixed names; POINT lines for memory (MB) and counts. No `-ColdCache` in the primary probe; repeat via `Test-DqixPerformance.ps1` (adds `-ColdCache` and writes `performance.csv`/`performance.md`) |
| Evidence | `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\logs\probe-built.out`, `logs\probe-exe-915b7ac.out`, `perf-suite\performance.md`, `logs\perf-suite.log`, `logs\allfiles-acceptance-run1.log` |

The machine was shared with other agents' processes. The primary probe's
`load.inventory_build` took 171,563 ms while the repeat measured 47,307 ms;
All Files metrics were stable (within a few ms to 23 ms). These are observations on
this machine, not a quiet benchmark and not a speedup claim.

## Fixed-name metrics

Primary = built app from `13e6191` with `-Rom` and `-Inventory` (exit 0, all names
measured). Repeat = `Test-DqixPerformance.ps1` (exit 0, `PASS: 37 measures written`;
the 7 All Files names are present and measured). Latest exe = 915b7ac8 headless
`-PerformanceProbe` with `-Inventory` (no `-Rom`; the latest exe predates the new
operation names, so only the three baseline All Files metrics are available there).

| Fixed metric | Primary (ms) | Repeat (ms) | Latest exe 915b7ac8 (ms) | What was measured / note |
| --- | ---: | ---: | ---: | --- |
| `load.inventory_build` | 171,563 | 47,307 | not measured (no `-Rom`) | Rebuild from ROM in the probe; stage run of the latest exe earlier measured 168.9 s. Load/cache variation |
| `load.inventory_load` | 3,850 | 3,908 | 4,600 | Streaming parse of 104,031-entry JSON; `POINT inventory loaded entries = 104031` |
| `load.all_files_first_page` | 3,664 | 3,636 | 3,573 | `AllFilesPage.LoadInventory` showing 500 rows; `POINT all files first page rows = 500`. Driver's background `EnsureLoaded` path measured 5,912 ms page load (6,451 ms wall) under shared load; the existing real suite measured 16,135 ms under heavier load (its total was 297,017 ms) |
| `load.all_files_page_change` | 10 | 9 | 6 | `GoToPage(1)`; driver's direct `GoToPage(1)` observed 12.1 ms |
| `load.all_files_search` | 115 | 138 | not in exe | Search `nsbmd`; 8,827 matches; all 104,031 rows scanned and view rebuilt |
| `load.all_files_filter` | 26 | 24 | not in exe | Format filter `NARC`; 6,049 matches. Driver single filters 41.3–139.1 ms (PowerShell host) |
| `load.all_files_nested_navigation` | 53 | 47 | not in exe | `DrillInto(fat:42!0)` showing 9 children; driver multi-step drill chain 459.7 ms (154/4/17-child containers, breadcrumb and reset assertions) |
| `load.all_files_hex` | 26 | 27 | not in exe | First `ShowBytes(fat:0, 0, 256)`; includes opening/resolving the session. Driver warm hex reads 0.3–10.6 ms; first read `fat:35` 32.3 ms |
| `load.all_files_export_single` | 55 | 62 | not in exe | `ExtractSingle(fat:0)` including disk write and saved-file hash check; driver single exports across 11 rows 6.3–91.8 ms |
| `load.all_files_export_batch` | 2,238 | 2,300 | not in exe | `ExtractBatch` 100 rows of 1..65,536 bytes from the probe's first 100 small rows; driver's 100 diverse rows (755,580 bytes, nested/container/duplicate samples) took 3,011.6 ms |
| `load.all_files_hash_verify` | 67 | 82 | not in exe | Re-read and SHA-256 of 101 saved files (1 single + 100 batch); `POINT all files hash verified files = 101`. Driver batch-only re-read of 100 files took 832.3 ms with PowerShell file/hash calls |

## Memory

Probe `POINT|all_files_*_working_set_mb` (whole app process working set after warm
workspace open and All Files operations; sampled by `PerfMemorySampler` every
~20 ms; includes the 16,026-row startup library/catalog loaded by the warm open):

| Point | Value (MB) |
| --- | ---: |
| `all_files_browse_working_set_mb` | 867.6 |
| `all_files_browse_peak_working_set_mb` | 868.0 |
| `all_files_export_working_set_mb` | 865.6 |
| `all_files_export_peak_working_set_mb` | 867.9 |

Page-only host driver (Windows PowerShell process, no viewer library/catalog):
before load 118.7 MB; after load 287.1 MB (+168.4 MB); after browsing 234.8 MB;
after single extraction 271.9 MB; after batch 253.7 MB. These are working-set
snapshots, not peaks. The probe's ~868 MB is whole-process memory on this shared
machine; no memory threshold is defined in the contracts, so this is recorded as an
observation/risk (O-3 family) for Agent 4 QA/performance to assess, not claimed as a
pass against a target. Memory during export stayed essentially flat relative to
browse (working set 865.6 vs 867.6 MB; peak 867.9 vs 868.0 MB).

## Responsiveness

- Inventory loading in the page uses a worker plus UI apply. In the driver, a
  25 ms WinForms timer ticked 146 times during the 6,451 ms `EnsureLoaded` wall time
  (5,912 ms page load); the maximum UI-thread gap was 505.3 ms at the apply step
  (assertion required < 5,000 ms). The UI was not blocked for the whole load.
- Page changes (6–12 ms), search (115–138 ms probe; 260.6 ms driver), filters
  (24–26 ms probe; 41.3–139.1 ms driver) and nested drill (47–53 ms probe) are
  sub-second in these runs.
- Batch extraction of 100 rows is synchronous and took 2.2–3.0 s; if invoked from
  the UI button it would hold the UI thread for that interval. Search/filter and
  page changes are much shorter. This is recorded as an observation for Agent 4 /
  release review; no responsiveness threshold is specified in the shared contract.
- `load.catalog_build` was not in the primary probe (no `-ColdCache`); the repeat
  measured 24,152 ms. `load.area_3d` was not measured in the temp workspace because
  the area-scene guard refused the linked `UNPACKED` folder (outside this lane;
  All Files metrics do not use it).

## Fixed names added in this lane

Existing metric system extended in `src/DqixDesktop/Program.cs` (`-PerformanceProbe`)
and required in `Test-DqixPerformance.ps1`: `load.all_files_search`,
`load.all_files_filter`, `load.all_files_nested_navigation`, `load.all_files_hex`,
`load.all_files_export_single`, `load.all_files_export_batch`,
`load.all_files_hash_verify`; memory POINT names
`all_files_browse_working_set_mb`, `all_files_browse_peak_working_set_mb`,
`all_files_export_working_set_mb`, `all_files_export_peak_working_set_mb`.
`docs/workbench/load-metrics-2026-12-15.md` was not edited to avoid conflicting
with the shared docs owner; Agent 1/4 can add these seven rows to that table from
this report.
