# V1.0 performance baseline, 2026-12-15

Agent 4. Baseline executable `DQIXAssetExplorer-915b7ac8ee0d.exe` (299,823,958 B,
SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`),
commit `915b7ac8ee0d8f56a199c2769e6a277c8decb413`. ROM: USA `YDQE`,
268,435,456 B, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
Machine: `JAY`, Intel Core i7-9750H (6 cores, 12 logical), 15.8 GB RAM, Windows 11
Home build 26300. Dataset: the accepted workspace copy
`C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-15\ws-copy` (same data as
`ws-a2\...\b-0cf8eb52468f`) and the ROM above.

Method: the existing `-PerformanceProbe` fixed-name metric system only. No new metric
names and no second timing tool were added. Three runs used a new `-ColdCache` folder,
a new `-InventoryOut` folder and a new `-Out` folder each time; the probe was run
against the workspace copy. RAM was read from the OS process working set while the
process ran (50 ms polling), not from a new application metric. The All Files test
measurement is quoted separately because it is not a fixed-name metric.

## Fixed-name results

| Metric | Run 1 | Run 2 | Run 3 | Median | Worst |
|---|---:|---:|---:|---:|---:|
| `load.workspace_open` | 16,111 | 15,427 | 16,868 | 16,111 | 16,868 |
| `load.catalog_build` | 25,257 | 22,445 | 26,129 | 25,257 | 26,129 |
| `load.inventory_build` | 128,682 | 30,348 | 38,882 | 38,882 | 128,682 |
| `load.inventory_load` | 4,044 | 4,371 | 3,219 | 4,044 | 4,371 |
| `load.all_files_first_page` | 4,493 | 4,199 | 4,540 | 4,493 | 4,540 |
| `load.all_files_page_change` | 6 | 13 | 12 | 12 | 13 |
| `load.map_2d` | 18 | 3 | 2 | 3 | 18 |
| `load.area_3d` | 9,413 | 7,780 | 8,751 | 8,751 | 9,413 |
| `load.movie` | 4 | 6 | 11 | 6 | 11 |
| `load.archive_expand` | 21 | 16 | 18 | 18 | 21 |
| `load.audio` | 28 | 22 | 50 | 28 | 50 |
| `load.model` | 62 | 89 | 37 | 62 | 89 |
| `load.export` | 107 | 183 | 86 | 107 | 183 |
| `load.export_verify` | 13 | 12 | 14 | 13 | 14 |

All values are milliseconds. The first `load.inventory_build` run is a cold-file-cache
and contention outlier; the later runs are the repeatable range. Do not optimize from
the 128.7 s value alone.

## Preparation stage receipts

These are the fixed-name `load.prep_stage.*` values recorded in the accepted build's
stage receipts. They are a record of that build, not a fresh preparation measured in
this pass. The accepted build reused extraction, maps and symbols from a donor, so its
receipts are not a clean-room baseline.

| Stage | Milliseconds | Mode |
|---|---:|---|
| `2d` | 258,801 | executed |
| `candidates` | 505,022 | executed |
| `checkpoint` | 229,361 | executed |
| `context` | 85,541 | executed |
| `extraction` | 57,887 | reused |
| `fonts` | 12,964 | executed |
| `library` | 271,573 | executed |
| `maps` | 64 | reused |
| `metadata` | 179,956 | executed |
| `recovery` | 11,174 | executed |
| `symbols` | 1,187 | reused |
| `textures` | 467,068 | executed |
| **Sum** | **2,080,598** | about 34.7 min |

A fresh preparation on the accepted build previously took 55.36 minutes. That is the
only fresh-preparation figure available; it was not re-measured here. The current
`StageTable` has 12 stages including `inventory`; the accepted build predates the
inventory stage and has `recovery` instead. A fresh run with the `915b7ac8` exe should
write `stage-inventory.json` and no `stage-recovery.json` unless a recovery event occurs.

## Operations without a fixed-name metric

| Operation | Status | Evidence |
|---|---|---|
| Cold application startup | **Unmeasured by a fixed metric.** `load.window_cold_start` prints `not measured: needs window`. `-ValidateOnly` wall time was 26.3 s and 29.8 s, but that is a process wall time, not the fixed metric. | `exe-check/validate3.log`, `perf/ram2-validate.log` |
| Warm workspace startup | Measured as `load.workspace_open`: median 16.1 s, worst 16.9 s. | Probe runs 1–3 |
| ROM preparation | **Not re-measured.** No fresh preparation was run. Accepted receipts sum 2,080.6 s; prior fresh run 55.36 min. | Stage receipts; prior record |
| Inventory generation | Measured as `load.inventory_build`: median 38.9 s, worst 128.7 s. Independent inventory run (separate driver) was 50.99 s. | Probe runs; `inv-run1.log` |
| Inventory loading | Measured as `load.inventory_load`: median 4.0 s, worst 4.4 s. | Probe runs |
| All Files first page | Measured as `load.all_files_first_page`: median 4.5 s, worst 4.5 s. Page change median 12 ms. | Probe runs |
| Search/filter responsiveness | **No fixed metric.** Correctness and counts are covered by the All Files test; no timing was recorded. | `allfiles-real.log` |
| Hex inspection | **No fixed metric.** Correctness is covered by the All Files test and extraction checks; no timing was recorded. | `allfiles-real.log`, `extract-check.log` |
| Single extraction | **No fixed metric.** Seven rows were extracted, saved, re-read and hashed; no per-row timing was recorded. | `extract-check.log` |
| Batch extraction | **No fixed metric.** The All Files test exercises batch extraction; its 93.0 s total includes compile, scan, extraction and workspace walk, not batch time alone. | `allfiles-real.log` |
| Hash verification | `load.export_verify` median 13 ms, worst 14 ms. Extraction hash checks passed but were not timed. | Probe runs; `extract-check.log` |
| Idle/browse/export RAM | Peak headless working set 29.6 MB (startup), 29.6 MB (all-section self-check), 30.1 MB (export probe). GUI idle RAM was not measured. | `perf/measure-ram2.ps1` output |

## The three window metrics

`load.window_cold_start`, `load.model_preview_first_frame` and `load.texture_page` are
**not measured**. The probe prints `not measured: needs window` for all three. Measuring
them requires opening the real window and observing the first frame and texture page;
this pass deliberately did not open a window, so no value is claimed. They remain the
only fixed-name metrics without a baseline.

## Observations

- The fixed-name metrics are repeatable for workspace open, catalog build, inventory
  load, All Files first page, page change, area 3D, export and export verification.
- Inventory generation has a wide first-run tail; report median and worst, not a single
  run.
- The accepted build's stage receipts are not a clean-room baseline because three
  stages were reused from a donor.
- No optimization was attempted. A repeatable baseline now exists for the measured
  operations; the unmeasured operations need a metric or a window before they can be
  optimized responsibly.
