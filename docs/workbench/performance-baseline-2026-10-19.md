# Performance baseline (2026-10-19)

> Historical baseline of the older PowerShell viewer, written 2026-10-19. Current
> metrics and measurements are in
> [load-metrics-2026-12-15.md](load-metrics-2026-12-15.md) and
> [performance-baseline-2026-12-14.md](performance-baseline-2026-12-14.md).

Date: 2026-10-19. Measurement only; no runtime changes. This is a baseline, not
acceptance, and not an agreed budget.

## Conditions

- Code: `a29a17d` (scene/area dark-theme fix in `a4a4b51`; `a29a17d` is the
  documentation/evidence commit on top).
- Machine: Acer Nitro AN515-54, Intel Core i7-9750H (6 cores / 12 threads, 2.59 GHz
  base), 16 GB RAM, Windows 11 Home 10.0.26300, 64-bit. Both volumes are SSDs
  (Kingston 512 GB and Samsung 990 EVO 2 TB); the checkout/workspace is on `C:`.
  No removable volume was attached, so external-drive hardware was not measured.
- Display: 1280x720 logical desktop with 144-DPI system scaling; the viewer ran
  DPI-virtualized (`DeviceDpi` 96). Not expected to affect the measured operations.
- Prepared workspace: the repository checkpoint
  `TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json`
  (full cohort): 113,340 canonical assets, 139,170 occurrences, 1,446 sprites,
  268 map sources.
- No ROM preparation, extraction or clean-room run was started. Caches/selections
  were written only to ignored or temporary locations.
- Method: `Measure-DqixNavigation.ps1 -Phase after -NavigationOnly` for navigation
  (full cohort; `field_satori`; painted thumbnails/inspection; three native/sprite
  round trips; `F01` map search and preview), plus a phase harness around
  `Initialize-DqixViewerStartup.ps1` and viewer construction/show. Single samples
  unless stated; no forced GC; no reboot.

## Startup

"Cold" = a fresh empty application cache directory (the preparation cache was
rebuilt); the OS file cache was warm and the machine was not rebooted. "Warm" =
reused `VIEWER_USER_DATA\startup-cache` with cache state `warm`.

| Measurement | Cold app cache | Warm run 1 | Warm run 2 |
| --- | ---: | ---: | ---: |
| Process wall (launch to preview ready) | 51,350 ms | 24,100 ms | 23,633 ms |
| Initialization helper | 47,109.4 ms | 20,067.8 ms | 19,891.7 ms |
| Viewer construction + maps | 1,410.5 ms | 1,229.3 ms | 1,225.0 ms |
| Show to first results | 1,891.5 ms | 1,800.0 ms | 1,617.5 ms |
| Show to preview ready | 2,376.4 ms | 2,261.6 ms | 2,053.2 ms |
| Total in-process | 50,896.3 ms | 23,558.8 ms | 23,170.0 ms |
| Peak working set | 785,158,144 B (~749 MiB) | 792,338,432 B (~756 MiB) | 781,746,176 B (~746 MiB) |

The initialization helper includes PowerShell host startup, C# `Add-Type`
compilation, checkpoint/cache verification, and library construction. A compile-only
control using `Initialize-DqixSymbolsHelpers.ps1` (same core helper list, no
checkpoint) took **2,552 ms / 2,563 ms** across two fresh processes. The warm
initialization is therefore dominated by cache/manifest verification and library
construction, not compilation; the cold run's extra ~27 s is the cache rebuild.

## Navigation (warm application cache)

| Operation | 2026-10-18 baseline | 2026-10-19 |
| --- | ---: | ---: |
| textures-search-book-painted-inspection | 408.6 ms | 272.7 ms |
| switch-sprites-1 | 190.7 ms | 91.1 ms |
| switch-textures-1 | 191.4 ms | 78.9 ms |
| switch-sprites-2 | 179.4 ms | 90.8 ms |
| switch-textures-2 | 162.3 ms | 136.4 ms |
| switch-sprites-3 | 180.8 ms | 127.5 ms |
| switch-textures-3 | 149.0 ms | 109.4 ms |
| maps-search | 382.4 ms | 177.9 ms |
| maps-first-preview | 165.0 ms | 69.6 ms |
| maps-repeat-preview | 110.6 ms | 59.4 ms |

- Warm navigation run wall: **26.65 s** (cache state `warm`), including startup
  and the workload; cold-cache navigation run wall: **62.62 s** (cache state
  `cold`; includes the cache rebuild).
- Warm peak working set: **817,782,784 B (~780 MiB)**, versus
  706,760,704 B (~674 MiB) in the 2026-10-18 baseline (+15.7%). Cold navigation
  peak: 807,497,728 B (~770 MiB).
- The 2026-10-18 and 2026-10-19 columns are not a controlled A/B: the code/helper
  set changed between them, and each column is a single sample. `switch-textures-2`
  is an outlier in the warm run (136.4 ms versus 78.9-109.4 ms for the other
  switches) and should not be read as a regression on its own.

## Comparison with the proposed budgets

The budgets in `ux-performance-baseline.md` were placeholders pending measurement;
these numbers do not accept or revise them.

- **Cold startup <=5 s (SSD) / <=15 s (external):** measured cold application-cache
  startup was **51.35 s** on this machine. The definition here includes cache
  rebuild, PowerShell host, C# compilation, verification, and library construction.
  It does not meet the placeholder; the budget needs a defined scope before it can
  be used as a gate.
- **Warm startup <=2 s:** measured **23.6-24.1 s** wall including initialization.
  Show-to-first-results alone was **1.6-1.9 s**, which is the closest comparable
  phase to "first useful results." Initialization (mostly cache/manifest
  verification and library construction) dominates.
- **First useful results after search <=500 ms:** `field_satori` search + painted
  inspection was **272.7 ms** over the full 113k cohort (meets). Map search was
  **177.9 ms**.
- **Native preview <=200 ms:** map previews were **59.4-69.6 ms** (meets).
  Native/sprite switches were 78.9-136.4 ms.
- **UI heartbeat, export throughput, long-run memory, cache growth:** not measured.
- **Peak memory:** no agreed budget; measured ~746-780 MiB warm/cold navigation and
  ~746-756 MiB startup.
- **External drive:** unavailable (no removable volume); the existing external-path
  and external-drive *simulations* verify layout/behavior, not hardware performance.

## Limits

- Single-sample timings; no reboot; OS file cache warm; no forced GC.
- Startup includes PowerShell and runtime C# compilation; a packaged process may
  differ, but the portable scripts do compile at launch.
- `NavigationOnly` excludes the optional model (`np028a`) index/preview workload.
- Environment-specific: 16 GB RAM, 6C/12T mobile CPU, SSD, 1280x720 logical display.
- These are baseline numbers, not acceptance thresholds; budgets remain unagreed.
