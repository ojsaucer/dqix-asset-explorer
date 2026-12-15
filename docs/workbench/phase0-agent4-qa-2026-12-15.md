# Phase 0 QA report, Agent 4 (2026-12-15)

> Historical QA report measured on `ae9f4a8` / `aed6aa4`. Current release state is
> in `docs/release/STATUS.md` and `docs/release/BUILD-RECEIPT.md`.

Independent QA, regression and performance. Branch `qa/phase0-agent4-2026-12-15`, made from canonical head
`ae9f4a8`. This commit adds two documents only. No app code, test, suite or record of another agent was
edited. No window was opened. The clean-room gate was not run.

Times in this report use the machine clock (`-07:00`). The saved QA artifact window ran from
`2026-12-14 19:03:39` to `2026-12-14 19:19` local machine time (the date context of the assignment is
2026-12-15; earlier receipt checks and the branch push happened before this window). Commands ran on
this PC, which other agents were also using.

## 1. Accepted portable exe against `docs/release/BUILD-RECEIPT.md`

Artifact: `C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe`.

| Receipt field | Recorded | Measured by QA | Result |
|---|---|---|---|
| Path | `C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe` | exists | match |
| Size | 299,668,310 bytes | 299,668,310 bytes | match |
| SHA-256 | `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a` | same (`Get-FileHash`) | match |
| Source commit | `aed6aa4` (merge of `00c5522` into `9600341`) | `aed6aa4` parents are `96003411f9dc…`, `00c5522f0bc8…` | match |
| Version | not printed in the receipt | `-Version` prints `DQIX Asset Explorer 1.0.0+aed6aa4c3d63.aed6aa4c3d63d1bd6984f7d83e9875b0c69035ec`, path and SHA-256 equal to the receipt | match |
| Embedded FFmpeg | "one self-contained file with FFmpeg inside" | `-MovieBatch` materialised a 139,274,240-byte `ffmpeg.exe` into its own staging folder and reported `ffmpeg version N-129650-g2b5f17425f-20261208 ... mods demuxer present, mobiclip decoder present` | match |
| CI jobs `18975803392`–`18975803396` | success | not verifiable without runner logs or API token | not checked |
| Owner acceptance 2026-12-15 18:25 | recorded in the receipt | personal visual check; QA cannot verify it | not checked |

No mismatch was found in the receipt fields that can be measured. The receipt already states its own
gaps: clean-room gate not run, byte reproducibility unmeasured, `tests/v1-01/Test-DqixMovieExport.ps1`
not run on this exe, and five movie suites measured only on `ba77607`.

### Runs made with the accepted exe (no prepared workspace opened)

| Run | Exit | Wall time | Peak working set | Observed |
|---|---:|---:|---:|---|
| `-Version` | 0 | 1,916 ms | 29.3 MB | path and SHA-256 match the receipt |
| `-MovieProbe <TD.mods> -Out <tmp>` | 0 | 4,682 ms | 68.7 MB | MP4 6,219,395 B, SHA-256 `07186ADACFA06E90C54B57D4B8B112DA1E62C11088E5E4323B1F39485DB5A24E`, decode exit 0 with no error; 12-frame probe sample in 1.042 s |
| `-MovieBatch -Build <accepted build> -Out <tmp>` | 0 | 18,969 ms | 279.1 MB | 6 of 6 movies exported, decoded and verified; staging leftovers 0; 6 MP4 files listed below |
| `-MoviePlay <TD.mods> -Out <tmp>` | 0 | 106,910 ms | 196 MB | binary is the extracted `ffmpeg.exe`; declared 1,196 frames at 12 fps; frames shown 1,196; player rate 12 fps; play seconds 102.864; status `End of movie after 1196 frame(s).` |

`-MovieProbe` did not reproduce the "throws at `Application.SetUnhandledExceptionMode`" note carried in the
receipt: it exited 0 on this run.

Observation (not a receipt mismatch): `-MovieProbe` without a workspace printed binary
`C:\Users\johnn\Desktop\1new2\Runtime\tools\ffmpeg.exe (shipped with the app)`. It found a workspace on
this PC and preferred its `Runtime\tools` folder. `-MoviePlay` and `-MovieBatch` put the embedded copy in
their own staging folder and used that. A standalone movie probe should pass a staging/workspace folder
that QA controls if the result must rest on the exe's own decoder.

## 2. Coverage documents against what the app does

Measured facts from accepted build `b-0cf8eb52468f` (ROM `a5bbe96f…`):

- `TEXTURE_LIBRARY\assets.csv`: 16,026 rows; `occurrences.csv`: 21,042 rows (equal to the receipt).
- `TEXTURE_EXPORT\files.csv`: 77,359 rows; 6 `.mods` rows, ids `a006407`–`a006412`, SHA-256 equal to the
  `movies-acceptance-2026-12-14.md` table for all six.
- `-MovieBatch` on the accepted exe wrote the six MP4 files below (colour-fixed, from the accepted head):

| Id | File | Bytes | SHA-256 | Decoded frames |
|---|---|---:|---|---:|
| a006407 | TD_nouhin_DS_form.mods | 6,219,395 | `07186ADACFA06E90C54B57D4B8B112DA1E62C11088E5E4323B1F39485DB5A24E` | 1,196 |
| a006408 | to_be_conteinued_A.mods | 289,084 | `863C0B2DC9AAE0B1F96AB1A933503DAE8017FA0294FB4CEA529D000A191C4307` | 285 |
| a006409 | to_be_conteinued_B.mods | 122,713 | `A29B152543F83F1017BD75213F9A024F7AA14C05137DCC8FD51C938B87337ED1` | 285 |
| a006410 | xenlon_DR_henshu_DS.mods | 10,363,882 | `98D15BDDE1210A25535B55E22513901DAB06A49A55C72BE9E106776DF068A57C` | 2,310 |
| a006411 | xenlon_OP_A.mods | 7,572,727 | `7C57734762FBE5ED1CCEC454FECD918F1691E85CDFEBE66D9A750B8439E4595D` | 1,960 |
| a006412 | xenlon_OP_B.mods | 6,516,215 | `0E59DA78E191FFD0689EF5FBFA2FDEA283EE197E5984D390492208178DC9C888` | 1,960 |

### Defects found (reported to owners, not edited by QA)

| # | Document | Defect | Owner |
|---|---|---|---|
| D1 | `docs/workbench/resource-coverage-summary.json`, `ActiveFamily` movie rows | `PlaySeconds` values 5.932 / 2.622 / 3.045 / 6.12 / 5.656 / 6.358 are pre-pacing numbers. Accepted exe `-MoviePlay TD`: 1,196 frames at 12 fps, 102.864 s, exit 0. The other five were not replayed by QA this pass. | A2 |
| D2 | same file, `ActiveFamily.Rows[].Export` | Sizes and hashes are from before the colour fix (TD 6,904,431 `070F3A…`; others 302,152 / 133,143 / 11,647,051 / 8,453,544 / 7,286,690). Accepted exe writes the six files in the table above (TD `07186A…`, 6,219,395 B). | A2 |
| D3 | same file, provenance and denominators | `SourceCommit` `3e55abc`, `IntegrationHeadRead` `ce66d8c`, `TestDate` 2026-12-13, `PreparedBuildOfRecord` `b-1d73e6bb6acf`, `PreparedBuildUsedForFiles` `b-7cba6c682658`, `ExecutableHash` "not applicable". `logicalAssets` 15,961 conflicts with accepted 16,026. Movie catalog path cites `b-251d452f2153` (forbidden/damaged build), not `b-0cf8eb52468f`. | A2 |
| D4 | same file, `Evidence.PlayRun` vs `CapabilityRules` | `PlayRun` says "every one presented the declared frame count at the declared rate"; the same file says meaningful preview "not tested" and reports 0 meaningful preview / 0 full intersection. QA still has not tested meaningful preview in a window. | A2 |
| D5 | `docs/release/CAPABILITY-MATRIX.md` | Still names build `ws-prep3\…\b-1d73e6bb6acf`, denominators 15,961 / 20,954, exe `fe160fa`+ ("portable exe of record predates this cycle"), Movies "not measured this cycle", Models "was 0 in the accepted build", movies export "on one file … not in this cycle". Not the accepted build or head `ae9f4a8`. | A1 |
| D6 | `docs/release/STATUS.md` | Top table records owner acceptance 2026-12-15 18:25, but the 2026-12-14 history line still says "The screen check on the new exe is still pending." Top row says integration commit `aed6aa4` while canonical head is `ae9f4a8` (docs-only commit). | A1 |
| D7 | `docs/workbench/whole-rom-coverage.md`, `per-resource-capability.md` | Whole-ROM page is superseded as a method and uses old counts (154,232 files, 48,702 "fully supported"). `per-resource-capability.md` (2026-12-11) still says movie export is proved on 3 of 6. | A1/A2 |
| D8 | `docs/workbench/movies-acceptance-2026-12-14.md` | Points to the forbidden build `ws-clean\…\b-251d452f2153` and to old export hashes/MP4 folder. Manual acceptance text is otherwise valid. | A2 |
| D9 | accepted clean reference folder (QA side effect) | The app's own walk now counts 154,396 files, not the 154,376 in the receipt (+20). QA artifacts seen there: `Diagnostics\catalog-probe\catalog-click.png` and `catalog-reveal.png` (Dec 14 18:54), `Runtime\tools\ffmpeg.exe`, `Runtime\tools\apicula-latest-windows\apicula.exe`, and an empty `Staging\movies\`. The exact 20-file delta was not established (a full directory diff was not run). No receipt-listed file was edited by QA; QA did not delete anything from the shared workspace. | A4 |

### Claims I could not verify

1. CI job results and timings (jobs `18975803392`–`18975803396`, gate 484.9 s, package 79.3 s, build
   25.9 s). No CI log or API token was read.
2. Owner screen acceptance (2026-12-15 18:25) and every item it covers: preview colour on screen,
   Fit / Fill / 1:1 look, splitter drag, stage width memory, export selector fitting the toolbar,
   768x576 export.
3. Byte-for-byte reproducibility of the accepted exe (no second build exists).
4. Clean-room gate on this head (not run).
5. Meaningful movie preview in a window and the full movie intersection.
6. The suite results measured on `ba77607` and not re-run on this head (MovieCatalogPage 27, MoviePageList
   11, MoviePacing 12, MovieGreen 9, MovieAspect 18) and `Test-DqixMovieExport.ps1` on the exe.
7. Census and failure figures in `resource-coverage-summary.json`: 37,227 checked / 29,307 verified of
   70,211 occurrences, 1,141 structure refusals, 1,755 failure rows, 10 regressions, 5,924 containers /
   10 refused. Not re-run in this pass.
8. Resource counts inside the matrix and summary that QA did not re-derive: 94,797 script strings /
   13,457 rows / 78,489 joined lines; audio 5,131 entries (bgm 82/723/3, se_btl 936/835, se_norm 462/543);
   4,658 wrapped Nitro wrappers and 344 review items; 268 map rows; 9,221 model occurrences; 78,489
   text lines; per-family preview/export claims other than Movies.
9. Old whole-ROM counts (154,232 files, 79,695 population, 63,051 unique contents, 48,702 fully
   supported), which come from a build state QA does not hold.
10. Model glTF fidelity and preview: QA exported one model to glTF (231 ms, 2 files, 2 meshes) and did
    not compare pixels or open a preview.
11. The claim that 65 localised sprite parts explain the count delta from 15,961 to 16,026 (delta
    arithmetic was not re-derived row by row).

## 3. Automated test audit (measured from `tests/registry.json` at `ae9f4a8`)

Method: parsed all 249 registry entries; grouped `Classification` and `Gate`; read `Prerequisites`,
`Params`, `OptionalInputs`; separately scanned gate-script text for real-data tokens vs synthetic
tokens (heuristic, reported apart from the registry counts).

| Measure | Count |
|---|---:|
| Registered suites | 249 |
| Gate suites | 134 |
| Gate suites classified `rom-free` | 134 (all gate suites) |
| Gate suites classified real-data (`real-checkpoint` or `fresh-rom`) | 0 |
| Gate suites with non-empty `Prerequisites` | 0 |
| Gate suites whose `Params` ask for `RomPath` | 0 |
| Gate suites whose `Params` ask for `Checkpoint` | 1 |
| Gate suites whose `Params` ask for `Workspace` | 3 |
| Gate suites whose `Params` ask for `UiSwitch` | 2 |
| Gate suites with `OptionalInputs` | 2 (`Test-DqixModelGeometryPreview.ps1`, `Test-DqixSymbolNativeAudit.ps1`) |
| Real-data suites (`real-checkpoint` 83 + `fresh-rom` 2) | 85, none in gate |
| `rom-free` suites outside the gate | 14 |
| `dependency-blocked` suites | 7 |
| `unverified` suites | 5 |
| `retired` suites | 4 |
| Suites with non-empty `Prerequisites` (all outside gate) | 51 |
| Registry entries with a recorded `Result` | 168 PASS, 81 none |
| Gate-script text scan: mentions real-data token | 50 of 134 |
| Gate-script text scan: synthetic-only token | 58 of 134 |
| Gate-script text scan: neither token in text | 26 of 134 |

The text scan is a grep of test files for tokens such as `v1-acceptance`, `DQIX_DATA`, `UNPACKED`,
`.mods`, `checkpoint` versus `synthetic`, `fixture`, `Temp`. It does not prove a suite runs game data.
The registry classification is the authoritative measure: **0 gate suites use real game data; 85 suites
use real data and all 85 stay outside the gate.** Earlier registry validation (from the prior turn) ran
`Test-DqixTestRegistry.ps1`: PASS, 2,872 checks, 0 failed.

### Critical paths with no test, or no gate test

- **Search, filter and hex inspection:** zero registered suites have `Search`, `Filter` or `Hex` in their
  name. No headless probe exists for search or filter; `-CatalogProbe` prints the clicked hex length
  (7,661 chars) but no timer. There is no real-data gate test for these paths.
- **All Files browser on real data:** only `Test-DqixAllFilesBrowser.ps1` (`rom-free`, gate) is
  registered. No `real-checkpoint` suite for the All Files browser exists; QA used ad hoc probes only.
- **Movies family:** 9 registered movie suites (8 `real-checkpoint`, 1 `rom-free`) are all outside the gate
  (`tests/v1-01/Test-DqixMovieCatalogPage.ps1`, `MoviePageList`, `MoviePacing`, `MovieGreen`,
  `MovieExport`, `MovieOneFile`, `MovieStaging`, `MovieExportFamilies`, plus `MovieAspect` rom-free).
  `Test-DqixMovieExport.ps1` was not run on the accepted exe. `-MoviePlay` and `-MovieBatch` have no
  registered real-data gate run on this head; QA ran them by hand.
- **Fresh ROM preparation from the portable exe:** only `Test-DqixCleanRoom.ps1` and
  `Test-DqixEquipmentInventoryWorkspace.ps1` are `fresh-rom`; both are outside the gate, and the first
  drives the PowerShell bundle, not the accepted portable exe. A fresh prepare from the accepted exe is
  unproved.
- **Real-data export family paths:** `Test-DqixExport.ps1`, `Test-DqixGltfExport.ps1`,
  `Test-DqixMapGeometryExport.ps1`, `Test-DqixExportBasket.ps1` and `Test-DqixExportFamilies.ps1` are
  real-data and outside the gate. Universal batch extraction has no test because the command does not
  exist on the canonical head.
- **Window-only paths:** `-PerformanceProbe` prints `not measured: needs window` for cold start to first
  window visible, first frame of a model preview, and draw one texture page. No registered suite checks
  the real window paint for All Files, hex, search or Movies preview.
- **Not run at all:** 12 registered suites: 7 `dependency-blocked` (`Test-DqixPortableLibrary`,
  `PrivateValidation`, `ReplacementMetadata`, `SavedSelections`, `ThumbnailShutdown`,
  `ThumbnailShutdownProbe`, `ZoneObjectResources`) and 5 `unverified`
  (`Test-DqixPlayerPreviewPlanAcceptance`, `Test-DqixWorkbenchAcceptance`,
  `Test-DqixCaptureTrialHide`, `tests/v1-01/Test-DqixApiculaWrites`, `Test-DqixRuntimeWrites`).

## 4. Clean-room test procedure

Written as a separate document: `docs/workbench/clean-room-procedure-2026-12-15.md`. Not run.

## 5. Integration regressions and the two "uncommitted" files

- `git log --oneline aed6aa4..ae9f4a8` has one commit: `ae9f4a8 Record the owner's acceptance of aed6aa4`.
  `git diff --stat aed6aa4..ae9f4a8` changes 3 docs files only (`BUILD-RECEIPT.md`, `CHANGELOG.md`,
  `STATUS.md`, +75/-4). No source, test or registry change exists between the accepted Movies state and
  the canonical head, so QA finds **zero code or integration regressions** in that range.
- Branches not merged into canonical (`feat/universal-inventory` at `ae9f4a8` clean,
  `feat/fonts-symbols` at `ae9f4a8`, `phase0/a2-model-line` at `9017292` with other uncommitted edits,
  `fix/movies-export-colour-scale` at `00c5522` already merged) are outside this range and were not
  compared as regressions.
- **The two uncommitted files do not exist in any worktree.** QA read
  `git status --porcelain -- DqixMovieTools.cs src/DqixDesktop/Program.cs` in all 16 worktrees: empty
  everywhere. Those two files are the content of my committed change `6f78acc` on
  `chore/remove-powershell-dependency`, pushed to both remotes by name and not merged into canonical.
- **Built exe check:** the newest portable exe in `C:\ci\artifacts` is
  `DQIXAssetExplorer-aed6aa4c3d63.exe` (14 Dec 17:56), built from `aed6aa4` before `6f78acc` (14 Dec
  18:59). `Publish-DqixSingleFile.ps1` refuses a dirty tree, so no portable exe can hold those two files.
  The only build that holds them is my dev folder build at
  `C:\Users\johnn\Desktop\dqix-wt-shell\src\DqixDesktop\bin\Release\net10.0-windows\` (exe 162,816 B,
  dll 144,903,680 B, 14 Dec 18:48; `SweepStagedFolder` is present in the dll). No other worktree has a
  build output for it.

## 6. Performance baseline, first measurements

Conditions (measured on this PC during the run): Acer Nitro AN515-54; Intel Core i7-9750H, 6 cores /
12 threads, 2.592 GHz; 15.8 GB RAM (about 4 GB free); Windows 11 Home 10.0.26300; SSD `C:` 476 GB with
41 GB free; 356 processes running (other agents active) — timings are single samples and are not
controlled-baseline numbers.

App and data:

- Accepted exe `DQIXAssetExplorer-aed6aa4c3d63.exe` (commit `aed6aa4`, SHA-256 `15a0fb27…fa6a`) for the
  movie runs.
- Folder build at `6f78acc` (tree `ae9f4a8` + 2 files; version prints
  `1.0.0+uncommitted.ae9f4a8…`) for `-PerformanceProbe` and `-CatalogProbe`, because the single-file exe
  cannot run perf probes without a workspace. Method: `Start-Process` redirect to log, wall clock with
  `Stopwatch`, memory sampled every 100 ms plus `PeakWorkingSet64`, exit code kept.
- Dataset: accepted clean reference `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
  (ROM `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`); 16,026 assets, 21,042
  occurrences, 77,359 catalog rows; the app's walk found 154,396 files (receipt 154,376; see D9).

| Operation named by the directive | Status | Measured value | Method / note |
|---|---|---|---|
| Game-data preparation | exists; not run now | Recorded accepted build stage receipts: 12 stages, sum action 2,021,447.9 ms (33.69 min), sum total 2,080,598.0 ms (34.68 min); 3 stages reused donor bytes with action 0 (extraction, maps, symbols); whole run 55.36 min from clean tree `4b74939` | Read `stage-*.json` in the accepted build; whole-run figure from `BUILD-RECEIPT.md`. A fresh preparation on the accepted exe is not measured (needs ROM, approval, ~55 min). |
| Resource discovery | exists | Walk 154,396 files: 9,832 ms; classify 151,387 entries: 340 ms; sort 400 ms; table build 10,572 ms; first paint 806 ms | `-CatalogProbe` on the accepted workspace (exit 0, 18,886 ms wall, 207.6 MB peak). Head reads during load: 0. |
| Inventory generation | universal resource inventory **does not exist yet** | Nearest existing equivalents: All Files in-memory table build 10,572 ms (above); cold startup catalog build 34,261 ms for 16,026 assets | `-PerformanceProbe -ColdCache` (new empty cache folder) and `-CatalogProbe`. No persisted universal inventory file exists to measure. |
| Inventory load | nearest: warm workspace open / cached catalog | Warm open and reach asset tree: 24,960 ms, 16,026 asset rows | `-PerformanceProbe` warm run (exit 0, 85,517 ms whole probe, 400.3 MB peak). Not a universal inventory load; no such artifact exists yet. |
| Search | **no headless path; not measured** | — | Window-only feature in canonical app; no CLI probe and no registered test. |
| Filter | **no headless path; not measured** | — | Same as search. |
| Hex inspection | partially measured | Clicked `TEXTURE_2D\pac\d0006328\entry_00002\bg_dc3_1.bnsc`; family `texture-member` (by name); hex length 7,661 chars; probe printed no separate click/hex timer | `-CatalogProbe`; hex work sits inside the 18,886 ms probe wall. Not separately timed. |
| Single extraction | exists | Model → glTF: 231 ms (2 files, 2 meshes). Movie TD export + decode check + 12-frame probe: 4,682 ms (MP4 6,219,395 B, decode exit 0). MovieBatch first movie (TD): 2,399 ms | `-PerformanceProbe` model export; accepted exe `-MovieProbe`; accepted exe `-MovieBatch` per-item lines. |
| Batch extraction | exists for Movies only | `-MovieBatch`: 6 of 6 movies in 18,969 ms; 0 staging leftovers; all 6 decoded/verified | Accepted exe `-MovieBatch` on accepted build; 279.1 MB peak. Universal batch extraction does not exist yet on canonical. |
| Peak RAM | measured per probe (single sample) | 400.3 MB (`-PerformanceProbe`, folder build); 279.1 MB (`-MovieBatch`, accepted exe); 207.6 MB (`-CatalogProbe`); 196 MB (`-MoviePlay`); 68.7 MB (`-MovieProbe`); 29.3 MB (`-Version` accepted), 24.3 MB (`-Version` folder) | 100 ms polling of working set plus `PeakWorkingSet64`. Whole-app steady-state memory in a window is not measured. |
| Failure rate | sample only | 7 of 7 probe runs exited 0 (0 failures); MovieBatch 6 of 6 verified, 0 refused; MoviePlay 1,196 of 1,196 frames | One short session, not a statistical rate and not a long soak. |
| Movie playback (extra, needed to check D1) | exists | TD: 106,910 ms wall, play seconds 102.864, 1,196 / 1,196 frames, 12 fps | Accepted exe `-MoviePlay`, 196 MB peak, exit 0. |

`-PerformanceProbe` also prints these three lines by design: `cold start to first window visible`,
`first frame of a model preview`, `draw one texture page` — each `not measured: needs window`.

What is absent, not estimated: search timing, filter timing, a separate hex-click timer, universal
resource inventory generation and load, universal batch extraction, window start/paint timings, and a
fresh preparation measured on this head.

## Next action

1. Owners fix D1–D8 in the records they own; QA re-checks the six movie rows after the next movie run.
2. Jay chooses whether to run the clean-room procedure; QA stands ready with the commands.
3. Phase 1 work starts on `feat/universal-inventory`; QA needs a headless path and registry entries for
   search, filter and hex before a performance baseline for those three can exist.
