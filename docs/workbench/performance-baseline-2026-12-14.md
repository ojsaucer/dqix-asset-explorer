# Performance baseline, canonical compiled app (2026-12-14)

> Historical baseline, measured 2026-12-14 on the build named below. It is kept
> for its measurements. Current fixed metric names (`load.*`) and current gate and
> load measurements are in [load-metrics-2026-12-15.md](load-metrics-2026-12-15.md).
> The movie folder-walk description below was replaced by the build-catalog read
> at `0ae02cd` (merged `49decf6`, 2026-12-14).

Measurement only. No app code, suite or architecture was changed. This is one
baseline for the compiled desktop app, not for the older PowerShell viewer that
`performance-baseline-2026-10-19.md` measured. The owner's rule is that this must
not become another infrastructure project, so it reuses the performance probe
that already existed.

## App identity, with numbers

| Field | Value |
| --- | --- |
| Exe | `src/DqixDesktop/bin/Release/net10.0-windows/DQIXAssetExplorer.exe`, 162,816 B |
| Exe SHA-256 | `912c80de6ccf9ae47438cd3a8bd6d79afd2af6e1733ee24877803952ad6fd8a3` |
| Assembly | `DQIXAssetExplorer.dll`, 143,526,400 B |
| Assembly SHA-256 | `f9800d2d8d0422ce865cb93779ada70d5095743e70a444661d666351444a62a5` |
| Version string | `1.0.0+uncommitted.fcde265174c5e6b313fb76e6aea74c5851fc913c` |
| Host | `%LOCALAPPDATA%\dotnet10\dotnet.exe`, SHA-256 `64a0b49be5cce1c90c1d980fc195eb851be503fc6c66a314df5ccfd06308b0cd` |
| Build time | 2026-12-12 15:32 |

The exe is an apphost; the run uses the `dotnet.exe` above, which is what
`Test-DqixPerformance.ps1` also uses.

## Conditions

- Workspace: `DQIX_DATA/a5bbe96f69256d97`, pointer to build `b-50987fd22d0f-35e64eab`.
  ROM SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Workspace size: **15,961 catalog assets, 108,190 folders, 528,865 files**. The
  byte total was not measured: a `du` walk of the workspace did not finish in 295 s.
- Hardware: Acer Nitro AN515-54; Intel Core i7-9750H, 6 cores / 12 threads,
  2.59 GHz; 15.8 GB RAM; Windows 11 Home 10.0.26300; checkout and workspace on
  the SSD `C:`.
- No ROM preparation ran. No window opened. The app's own `-PerformanceProbe`
  did all product measurement.
- "Cold" means a new empty application cache folder. The operating-system file
  cache was not cleared, so this is not a cold disk.
- The probe prints a stopwatch value per step. It does **not** split hashing from
  JSON parsing, nor processing from file I/O. Each step below is the whole step.

## Measured

| Item | Workload | Cache | n | Median | p95 |
| --- | --- | --- | ---: | ---: | ---: |
| Process start to exit, no workspace work (`-Version`) | 1 process | cold process | 5 | 1,489 ms | 2,678 ms |
| Process start to the probe's first line | workspace resolve, checkpoint find | cold process | 2 | 2,728 ms | 2,961 ms |
| Open workspace and reach the asset tree | 15,961 assets | warm startup cache | 9 | 13,480 ms | 21,951 ms |
| Cold catalog build | 15,961 assets, new cache folder | cold application cache | 6 | 15,961 ms | 25,258 ms |
| Archive expansion | 1 `.amdj`, 12 members | OS cache warm | 6 | 16 ms | 21 ms |
| Sound browser list | `se_norm.sdat`, 205 entries | OS cache warm | 6 | 36 ms | 50 ms |
| Individual export, model to glTF | 1 `.nsbmd`, 2 meshes, 2 files | OS cache warm | 6 | 123 ms | 159 ms |
| Recursive walk of the workspace, in process | 108,190 folders | OS cache warm | 2 | 42,111 ms | 53,047 ms |
| Recursive walk of the workspace, `find -type d` | 108,190 folders, 528,865 files | OS cache warm | 1 | 93,944 ms | — |

Reading of these numbers:

- Startup work that the user waits for is **one step**: open the workspace,
  13.5 s warm and 16.0 s cold. The app does not report hashing, validation and
  catalog construction apart, so this baseline cannot say which part dominates.
  That split is the first thing a later optimization must instrument.
- The two walk rows are the same operation measured two ways. The probe's own
  scaffolding (`PreparedBuildOf`) walks every folder of the workspace to find
  `UNPACKED`, and that walk sits between two printed lines: **31,175 ms** in the
  cold run and **53,047 ms** in the warm run. A shell `find` over the same tree
  took 93,944 ms. This is the largest measured cost of anything in the app's
  data layout, and it scales with the file count.
- Archive expansion, the sound list and one glTF export are all under 200 ms.
  They are not a problem at this workload, and the archive measured is small
  (12 members), so a large archive is still unmeasured.

## Movie category, first category row

Six movies, all silent. The count and the six rows come from the build catalog
(`TEXTURE_EXPORT/files.csv`, ids `a006407`–`a006412`). The app does not read that
catalog for movies: it walks folders, as the note under the table says. (Historical:
that walk was replaced by `DqixMovieCensus.Read` at `0ae02cd`, merged `49decf6`.)

| Movie | Bytes | Frames | Rate | Seconds | MP4 bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| `TD_nouhin_DS_form.mods` | 1,898,140 | 1,196 | 12 | 99.667 | 6,904,431 |
| `to_be_conteinued_A.mods` | 245,148 | 285 | 15 | 19.000 | 302,152 |
| `to_be_conteinued_B.mods` | 154,760 | 285 | 15 | 19.000 | 133,143 |
| `xenlon_DR_henshu_DS.mods` | 4,470,876 | 2,310 | 12 | 192.500 | 11,647,051 |
| `xenlon_OP_A.mods` | 1,973,308 | 1,960 | 12 | 163.333 | 8,453,544 |
| `xenlon_OP_B.mods` | 2,218,764 | 1,960 | 12 | 163.333 | 7,286,690 |
| **Total** | **10,960,996** | **7,996** | — | **656.833** | **34,727,011** |

Timings and hashes that exist:

| Fact | Value | Where it comes from |
| --- | --- | --- |
| TD export and playback | 7,000 ms, 45 frames painted | `Test-DqixMovieOneFile.ps1`, 2026-12-11, checks 15 failed 0 |
| TD MP4 SHA-256 | `070f3ab4…2f003c`, 6,904,431 B | `docs/workbench/single-file-experiment.md` |
| TD decode back | exit 0, no error | same |
| TD playback, single-file run | 32 frames painted | same |
| OP_A MP4 | 8,453,544 B, decode exit 0, 18 frames painted | `docs/release/STATUS.md` |
| OP_A full decode | `frame= 1960`, matching the header | `docs/specs/mods-container-phase0.md` |
| Per-frame time | none | no counter exists |

The Movies page finds these six files with a recursive `*.mods` walk of the whole
workspace (`src/DqixDesktop/Shell/MoviesPage.cs:153`), so the cost of building that
list is the walk cost in the table above, not the 16 ms of one `.amdj`.

The full SHA-256 of five of the six MP4s was never retained, and no MP4 is kept
in the project. The 7,000 ms covers export **and** playback together, so it is
not a decode rate. Per-frame movie cost is therefore unmeasured.

## Preparation stages, recovered from the build receipts

No preparation ran. These numbers are `ActionMilliseconds` / `TotalMilliseconds`
from `stage-*.json` in build `b-50987fd22d0f-35e64eab`, written 2026-12-08.

| Stage | Mode | Action | Total | Files | Bytes out |
| --- | --- | ---: | ---: | ---: | ---: |
| textures | executed | 714,250 ms | 714,254 ms | 77,036 | 374,875,865 |
| candidates | executed | 747,140 ms | 747,144 ms | 23,467 | 61,388,914 |
| library | executed | 574,864 ms | 574,872 ms | 32,132 | 646,416,451 |
| checkpoint | executed | 434,782 ms | 434,785 ms | 1 | 4,489 |
| metadata | executed | 411,815 ms | 411,823 ms | 3 | 71,966,196 |
| 2d | executed | 325,464 ms | 325,466 ms | 13,337 | 173,563,574 |
| context | executed | 223,826 ms | 223,831 ms | 3 | 28,340,107 |
| extraction | reused | 0 (no work) | 79,050 ms | 7,521 | 256,085,005 |
| fonts | reused | 0 (no work) | 4,516 ms | 540 | 502,402 |
| symbols | reused | 0 (no work) | 996 ms | 120 | 115,306 |
| maps | reused | 0 (no work) | 84 ms | 2 | 75,578 |
| **Sum** | 7 executed, 4 reused | **3,432,143 ms** | **3,516,823 ms** | 154,162 | 1,625,304,380 |

- Executed work totals **57.2 minutes**; the whole run recorded **58.6 minutes**.
- A reused stage does no work, but its check is not free: re-hashing the
  extraction output cost **79 s** for 7,521 files. That is the measured price of
  cache reuse, and it is inside `TotalMilliseconds`.
- The stage clock includes writing and hashing every output file. Hashing and
  I/O are not separate fields, so they cannot be separated from these receipts.

## Not measured, and why

| Item | Reason |
| --- | --- |
| Cold start to the first visible window | Needs a window on the owner's desktop. Not run. |
| Texture page draw, first model frame, sprite preview, map preview | Window path. The 2026-10-19 numbers are the old PowerShell viewer, so they are not comparable. |
| Search and filtering | Window path. There is no headless filter probe. |
| Category transitions | Window path. |
| Thumbnail generation | Window path; thumbnails run as UI workers. |
| Animation rendering and frame times | Window path, and no frame-time counter exists. |
| Batch export of a whole workspace | `-ExportAll` creates the viewer window. Only 12 files over 7 kinds are proved, and no duration was recorded. |
| Individual texture, sprite, audio and map export | The probe exports one model only. |
| Movie decode rate per frame | Only aggregate export+playback numbers exist. |
| Cancellation and shutdown | Window path. One existing receipt records an incomplete thumbnail shutdown, so this area also has a correctness question. |
| Hashing versus parsing in the catalog open | The app does not instrument them apart. |

Every row above needs the app on screen. It is left for the owner to schedule;
no window was opened on his desktop for this baseline.

## Existing instrumentation reused

| Instrument | What it already measures |
| --- | --- |
| `-PerformanceProbe` in `src/DqixDesktop/Program.cs` (driver: `Test-DqixPerformance.ps1`) | Warm open of the prepared workspace to asset rows, cold catalog build into a named cache folder, one archive expanded to members, the sound browser list, one model exported to glTF, and it prints `not measured: needs window` for the window steps. Prints `PERF\|name\|ms`. |
| `POINT\|` lines from the same probe | Workload size for each step (asset rows, archive members, sound entries, glTF files and meshes), so a timing is always tied to a measured size. |
| `stage-<name>.json` receipts (`StageReceipt.cs`) | Per-stage `ActionMilliseconds`, `TotalMilliseconds`, mode, reuse source, and every output file with its hash and size. |
| `preparation-run.json` | Whether the build's preparation completed. |
| `-Version` mode | Build identity and both runtime hashes; also a no-work process start measurement. |
| `Diagnostics/SELFTEST.txt` | Workload facts for the other prepared workspace: 151,349 files in All Files, 3 audio archives with 723 samples, 138 cell banks. |
| `Test-DqixExportThroughput.ps1` | 256-asset synthetic export throughput with a receipt. Applies to the older `DqixTextureExport.cs`, not the compiled app, so its number is not used here. |
| `Measure-DqixCandidatePerformance.ps1` and `Measure-DqixNavigation.ps1` | Startup, search, native and map preview, model availability, heartbeat and memory for the older PowerShell viewer. Not comparable to the compiled app. |

Nothing new was built. The only addition was a shell loop that repeats the
existing probe and a pipe that timestamps its existing lines, so the gap between
two lines could be attributed.

## Where the results live

- Machine-readable: `DQIX_DATA/Diagnostics/perf-20261214/receipt.json` (ignored
  folder; no resource data committed).
- Raw probe logs: `DQIX_DATA/Diagnostics/perf-20261214/*.log`.
- This report and `docs/workbench/optimization-backlog-2026-12-14.md` are the two
  historical records. Current names and current measurements are in
  `docs/workbench/load-metrics-2026-12-15.md`.
