# Quiet-PC validation on `3923e2ed` (2026-12-19)

**Status: complete.** Quiet-PC validation on `3923e2ed` finished 2026-12-19. Result: 12 of 13 stage receipts are EQUAL; the candidates stage is NOT EQUAL because its log files split differently by absolute path length (1 missing, 16 changed log files). The full store rehash finds `2d`, `library`, and `textures` EQUAL; `candidates` store records differ for all 1,997 records because `Fields.Outcome` embeds the absolute workspace path, while its 9,563 objects are equal. Both textures-only incremental scenarios (run3 and run4) are receipt- and store-EQUAL. No product code was changed in this validation.

- Canonical commit: `3923e2ed643bc45adf29529df725c4859a96608a`
- Validation root: `C:\Users\johnn\Desktop\v1-acceptance\agent1-real-rom-2026-12-19\real-3923e2e`
- Method: `docs/workbench/incremental-real-rom-validation-2026-12-18/clean-build-equivalence.md`
- ROM: `dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
- CSVs: `docs/workbench/incremental-real-rom-validation-2026-12-18/quiet-pc-benchmark-2026-12-19.csv`, `quiet-pc-stage-timings-2026-12-19.csv`

## Gate evidence at the merged head

- Pipeline `3221725350` (iid 425) on `3923e2ed643bc45adf29529df725c4859a96608a`: **success**. Created `2026-12-19T06:51:51.761Z`, finished `2026-12-19T07:08:59.203Z`, duration 1,017 s. URL: `https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3221725350`.
- `build:desktop` job `19142362645`: **success**. Queued 0.09 s, started `2026-12-19T06:53:45.044Z`, finished `2026-12-19T06:54:39.217Z`, duration 54.17 s. Build step `06:54:09.516Z` -> `06:54:30.690Z` = 21.17 s. Trace: `20O   Manifest: bin\\Release\\net10.0-windows\\win-x64\\.\\dqix-preparation-manifest.json (13 stages)`, `12 Warning(s)`, `0 Error(s)`, `PASS dotnet build reported 0 errors and 12 warning(s)`, `STAGE build: PASS (1 check(s))`, `Job succeeded`. No `MSB3073` line. The manifest was written by the build.
- `test:rom-free-gate` job `19142362646`: **success**. Queued 55.75 s, started `2026-12-19T06:54:40.769Z`, finished `2026-12-19T07:08:57.389Z`, duration 856.62 s. Gate step `06:55:03.179Z` -> `07:05:20.950Z` = 617.77 s. Trace: `PASS gate passed 144 suites with 15 skip report(s); a skip is not a pass`, `SKIPS: 15 skip report(s) from 13 suite(s). A skip is not a verified case`, `STAGE test: PASS (2 check(s))`, `Job succeeded`. The 15 skip reports come from these 13 suites: PreviewBackground, SymbolNativeAudit, OptionalFonts, FontSealedExport, MapGeometryContract (2 reports), PreparationRecovery, GpcVerifier, Obg, OverlayEvidence, PlayerPreviewRealSample, PlayerPreviewWorkspaceInventory, TextureCoverage (2 reports), TextureEvidence. Ledger verify step `07:05:21.014Z` -> `07:08:45.138Z` = 204.12 s (`elapsed_ms=202774`); upload and cleanup `07:08:45.289Z` -> `07:08:57.133Z` = 11.84 s.
- Gate timing condition: **quiet PC with brief metadata-only scans by this validation early in the gate window**. Process checks at `07:07:14Z` showed only idle desktop apps. Between about `06:54Z` and `06:59Z` this validation ran two file-metadata size scans of the old validation root (for disk planning); each was stopped at 120 s. No other heavy job ran. The gate step time (617.77 s) is therefore not compared as equal to the earlier quiet gate steps (416.1 s and 451.1 s).

## Benchmark build (not timed as a product run)

- Command: `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` at repo root, on `3923e2ed643bc45adf29529df725c4859a96608a`.
- `07:09:50Z` -> `07:10:47Z`, exit 0, 0 errors, 12 warnings, `Time Elapsed 00:00:54.66`, no `MSB3073`.
- `dqix-preparation-manifest.json` written at the build output with 13 stages and records `src/DqixDesktop/DqixTextureCatalog.cs`.
- DLL used by every run: `src/DqixDesktop/bin/Release/net10.0-windows/win-x64/DQIXAssetExplorer.dll`, SHA-256 `2a2e48c9351248c0d0a8e42a8c587e260e64828c22339173b2b9455aab52cb13`.
- Load state at `07:09:45Z`: normal desktop apps only (`infatica_agent` 4.83 CPU-s in 4 s, `explorer` 3.81, `EoAExperiences` 1.09, Freebuff 0.95; no build, gate or preparation process).

## Load state

Recorded before each timed run in `logs/load-<run>-before.txt`: `load-baseline-before.txt`, `load-clean-before.txt`, `load-rerun-before.txt`, `load-run3-inc-before.txt`, `load-run3-clean-before.txt`, `load-run4-inc-before.txt`, `load-run4-clean-before.txt`. Every check showed only normal desktop apps and no preparation, build or gate process. Runs never overlapped. One unrelated read-only PowerShell process (pid 30672, an old map-scene summary query) was present in the baseline/clean window; it is not part of this validation. After each run the PC was checked before the next run started.

## Full builds

### Baseline (finished, quiet PC)

- Command: `DQIXAssetExplorer.exe -Prepare C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds -Workspace .../real-3923e2e/ws-baseline -SourceRoot C:/Users/johnn/Desktop/dqix-wt/master`, run from the Release win-x64 folder.
- Attempt 0 was stopped during extraction at `07:18Z` when its log showed `Source root` equal to the build folder (the script did not pass `-SourceRoot`). Only its log remains (`logs/baseline.attempt0.log`); its fresh `ws-baseline` folder was removed and recreated. Attempt 1 ran with the correct `Source root: C:\Users\johnn\Desktop\dqix-wt\master`.
- Attempt 1: preparation total 6,046.193 s (`preparation-run.json` `TotalMilliseconds=6046193`), `Complete: True`, run record written `2026-12-19T08:59:23Z`. Start derived as `07:18:37Z`.
- **Protocol deviation:** `-NoOpen` was omitted, so after preparation the app opened the viewer and stayed open. It was stopped at `09:04Z`; the process exit code was not captured. The preparation outputs and run record were complete before the viewer opened. All later runs pass `-NoOpen`.
- Load state before attempt 1 (`logs/load-baseline-before.txt`, `07:18:31Z`): normal desktop apps only (infatica_agent 4.88 CPU-s in 4 s, explorer 3.70, Freebuff 1.22/0.83, EoAExperiences 1.11); no build, gate or preparation process. One unrelated read-only PowerShell process (pid 30672, old map-scene summary query) was present; it is not part of this validation.
- Build folder: `ws-baseline/a5bbe96f69256d97/b-251d452f2153`.
- Stage times and details (quiet PC):

| Stage | ms | Detail |
|---|---:|---|
| extraction | 89,611 | 7516 files written |
| fonts | 25,214 | 539 entries, 537 PNG masks |
| symbols | 10,318 | 53 entries, 53 candidate contexts |
| textures | 2,690,856 | 77359 files inspected, 7152 archives extracted, 37331 unresolved |
| 2d | 1,168,183 | 79365 files, 11326 PNGs, 0 failed, 77765 unresolved |
| maps | 2,898 | 268 sources |
| recovery | 14,734 | 0 recovered Nitro resources, 344 review items, 4658 wrapper sources examined |
| candidates | 602,081 | 21171 rows, 12520 review, 21127 images across 3216 Nitro contexts |
| context | 2,050 | 21171 rows, 12520 review, 0 carried failures |
| metadata | 17,464 | 21171 rows, 21171 mapped read-only, 0 blocked |
| library | 1,221,849 | 16026 assets, 21042 occurrences, 18062 review rows, 16026 verified copies |
| checkpoint | 70,213 | 16026 assets, 21042 occurrences, 6 manifests |
| inventory | 91,535 | 104031 entries, 8191 parsed containers |

### Clean full build (finished, quiet PC)

- Command: same as baseline, with `-Workspace .../real-3923e2e/ws-clean` and `-NoOpen`.
- Load state before start (`logs/load-clean-before.txt`, `09:04:20Z`): normal desktop apps only (infatica_agent 5.14 CPU-s in 4 s, explorer 3.80, EoAExperiences 0.98, Freebuff 0.59); no preparation, build or gate process. Same unrelated pid 30672 read-only query.
- Run: `2026-12-19T09:04:34Z` -> `2026-12-19T10:52:43Z`, wall 6,489 s, exit 0, `Complete: True`, preparation total 6,488.514 s (`preparation-run.json` `TotalMilliseconds=6488514`). Build folder `ws-clean/a5bbe96f69256d97/b-251d452f2153`.
- Stage times (quiet PC): extraction 90.5 s, fonts 25.3 s, symbols 10.9 s, textures 3,055.3 s, 2d 1,191.5 s, maps 2.9 s, recovery 16.7 s, candidates 635.3 s, context 2.1 s, metadata 18.7 s, library 1,236.9 s, checkpoint 73.6 s, inventory 89.6 s.
- Load state after finish (`10:53Z`): no DQIXAssetExplorer process; only the desktop apps and the same unrelated pid 30672.

## Baseline vs clean comparison (quiet PC, 13 stages)

Compared by stage receipts: `StageKey`, dependency path/SHA-256 set, and every recorded output path with SHA-256 and byte length. Saved: `logs/baseline-vs-clean-receipt-compare.txt`.

| Stage | Files A / B | Missing | Extra | Hash diff | Byte diff | `StageKey` / deps | Classification |
|---|---:|---:|---:|---:|---:|---|---|
| extraction | 7,521 / 7,521 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| fonts | 540 / 540 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| symbols | 120 / 120 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| textures | 77,036 / 77,036 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| 2d | 13,337 / 13,337 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| maps | 2 / 2 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| recovery | 3 / 3 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| candidates | 23,534 / 23,533 | 1 | 0 | 16 | 0 | equal | **NOT EQUAL**: `TEXTURE_CANDIDATES\logs\context01911_part*.txt` and `context01912_part*.txt` only; candidate data files equal (see defect) |
| context | 3 / 3 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| metadata | 3 / 3 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| library | 32,263 / 32,263 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| checkpoint | 1 / 1 | 0 | 0 | 0 | 0 | equal | **EQUAL** |
| inventory | 2 / 2 | 0 | 0 | 0 | 0 | equal | **EQUAL** |

All the 18 Dec path/staging/timing differences are gone: `2d Group`/staging GUIDs, maps downstream, candidate Bindings/review paths, context/metadata propagation, library counts, checkpoint receipt pins, inventory `Workspace`, and the Nitro timeout drops (candidates 21,171 rows in both, 3,216 contexts, 21,127 images; 0 timeout rows). The only difference is the log-file batch split caused by the absolute path length. Full `vtool store` object rehash result is recorded under "Store comparison" below.

## Unchanged rerun (quiet PC)

- Command: full `-Prepare` on the completed `ws-baseline` workspace with `-NoOpen`.
- Load state before start (`logs/load-rerun-before.txt`, `10:59:58Z`): normal desktop apps only (infatica_agent 5.09 CPU-s in 4 s, explorer 3.75, EoAExperiences 0.86, Freebuff 0.86); no preparation, build or gate process.
- Run: `2026-12-19T11:00:10Z` -> `2026-12-19T11:08:56Z`, wall 526 s, exit 0, `Complete: True`, preparation total 524.456 s (`preparation-run.json` `TotalMilliseconds=524456`).
- All 13 stages logged `Reused completed stage` with status `verified` and `Milliseconds=0`; file re-hash counts were extraction 7,521, fonts 540, symbols 120, textures 77,036, 2d 13,337, maps 2, recovery 3, candidates 23,534, context 3, metadata 3, library 32,263, checkpoint 1, inventory 2. Zero `resource store` lines and zero `processed` lines in the log: **zero resources regenerated**. `INCOMPLETE.txt` absent.
- Note: `preparation-run.json` on `ws-baseline` is now the rerun record; the baseline total 6,046,193 ms was read from it before the rerun and is recorded here and in the CSV.

## Known, still-open defect: candidates log batch split depends on absolute path length

`src/DqixDesktop/Preparation/CandidateNitro.cs` `SplitInfoPaths` splits the `apicula info` command line into batches by the sum of **absolute** path lengths (`path.Length + 3` against a 29,000-character budget). `ws-baseline` is 3 characters longer than `ws-clean`; across the 170 paths of context 01911 this moves a batch boundary, so baseline wrote 9 log parts (`context01911_part1..9.txt`) and clean wrote 8 (`part1..8.txt`). Context 01912 has 16 changed log files from the same cause. `TEXTURE_CANDIDATES\candidates.csv`, `review.csv`, `summary.json` and all candidate images are equal, and every later stage is equal. This is a real path-dependent output difference in the candidate log files. It is **not fixed in this validation**. Proposed fix: split batches on relative paths or a fixed count, not absolute path length.

## Run order

1. baseline full build (done, quiet PC)
2. clean full build on a new `ws-clean` (done, quiet PC)
3. unchanged rerun on the completed baseline workspace (done, quiet PC)
4. run3-inc (done, quiet PC), run3-clean (done, quiet PC), run4-inc (done, quiet PC), run4-clean (done, quiet PC) (textures-only scenario runs)
5. comparisons and final report

## Load state and stop points

Each timed run is started only after a quiet-PC process check (`qp-procs.ps1`: 4 s CPU delta + tool process list), with the result saved under `logs/load-<run>-before.txt`. Runs never overlap.

## Textures scenarios

Both scenarios use `-Stage textures -Build <scenario folder> -RomPath <rom> -SourceRoot C:/Users/johnn/Desktop/dqix-wt/master` from the Release win-x64 folder. Only the `textures` stage runs; other stages are absent by design.

Seeding (not timed):
- run3 (`run3-change`): both `inc` and `clean` get a hardlinked copy of baseline `UNPACKED`, then a fresh copy of `UNPACKED/data/dwc/utility.bin` with 34 bytes appended (`DQIX-VALIDATION-CHANGE-2026-12-18\n`); size 929,886 bytes, SHA-256 `25ad6cc96fa6452932b6aaf415c12690013f45ce7b251a1f0f1ce7ed7df01cc6` in both. `inc` also gets baseline texture store metadata (`resource-manifest.json`, `resource-index.json`), all 54,666 baseline texture store objects as Windows hardlinks, and a real robocopy copy of baseline `TEXTURE_EXPORT` (77,036 files, rc=1 = files copied). `clean` starts with `UNPACKED` only.
- run4 (`run4-addarchive`): both `inc` and `clean` get a hardlinked copy of baseline `UNPACKED` plus the new archive `UNPACKED/data/dwc/zzzz_new_archive.nsarc` (copy of `actskl.nsarc`; 125,544 bytes, SHA-256 `31de4382af8512d62db1f41671c346acf5575ad01ca4fd349a2dc1bfbdaf7aa5` in both). `inc` also gets baseline texture store metadata, 54,666 hardlinked objects, and a robocopy copy of baseline `TEXTURE_EXPORT` (77,036 files). `clean` starts with `UNPACKED` only. Seed log: `logs/seed-run4.out`.

### run3-inc (done, quiet PC)

- Load state before start (`logs/load-run3-inc-before.txt`, `11:39:23Z`): normal desktop apps only (infatica_agent 4.84 CPU-s in 4 s, explorer 3.86, EoAExperiences 1.11, Freebuff 0.75/0.55); no preparation, build or gate process.
- Run: `2026-12-19T11:39:40Z` -> `2026-12-19T12:07:40Z`, wall 1,680 s, exit 0. `Completed stage: textures (1670.6s)`; `STAGE textures executed: 77359 files inspected, 7152 archives extracted, 37331 unresolved.`
- Store: `Textures resource store: 1 processed, 7480 reused`. Candidate log: `TEXTURE_EXPORT: 77359 inspected, 7152 archives extracted, 570 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`.
- Receipt and store comparison: receipts inc vs clean EQUAL (77,036 files, 0 diffs; `logs/run3-receipt-compare.txt`); store inc vs clean EQUAL (7,481 records, 54,666 objects; `logs/run3-store-compare.txt`).

### run3-clean (done, quiet PC)

- Load state before start (`logs/load-run3-clean-before.txt`, `12:07:57Z`): normal desktop apps only (infatica_agent 4.84 CPU-s in 4 s, explorer 3.77, EoAExperiences 1.06, Freebuff 0.81/0.62); no preparation, build or gate process.
- Run: `2026-12-19T12:08:19Z` -> `2026-12-19T13:00:05Z`, wall 3,106 s, exit 0. `Completed stage: textures (3102.8s)`; `STAGE textures executed: 77359 files inspected, 7152 archives extracted, 37331 unresolved.`
- Store: `Textures resource store: 7481 processed, 0 reused`. Log: `TEXTURE_EXPORT: 77359 inspected, 7152 archives extracted, 570 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`.
- Receipt comparison inc vs clean (`logs/run3-receipt-compare.txt`): **EQUAL** - `StageKey` equal, dependencies equal (same paths and SHA-256), 77,036 files each, 0 missing, 0 extra, 0 hash differences, 0 byte differences.
- Receipt timing: inc total 1,537,866 ms / action 1,397,538 ms; clean total 3,102,478 ms / action 2,979,127 ms. Wall saving of inc vs clean: 3,106 - 1,680 = 1,426 s (45.9%). Store object rehash comparison: under "Store comparison".

### run4-inc (done, quiet PC)

Seed: `run4-addarchive`; both `inc` and `clean` get a hardlinked copy of baseline `UNPACKED` plus a new archive `UNPACKED/data/dwc/zzzz_new_archive.nsarc` (copy of `actskl.nsarc`; 125,544 bytes, SHA-256 `31de4382af8512d62db1f41671c346acf5575ad01ca4fd349a2dc1bfbdaf7aa5` in both). `inc` also gets the baseline texture store (metadata + 54,666 hardlinked objects) and a robocopy copy of baseline `TEXTURE_EXPORT` (77,036 files, rc=1 = files copied). `clean` starts with `UNPACKED` only. Seed log: `logs/seed-run4.out`.

- Load state before start (`logs/load-run4-inc-before.txt`, `13:15:54Z`): normal desktop apps only (infatica_agent 5.05 CPU-s in 4 s, explorer 4.05, Freebuff 0.95, EoAExperiences 0.75); no preparation, build or gate process.
- Run: `2026-12-19T13:16:06Z` -> `2026-12-19T13:47:20Z`, wall 1,874 s, exit 0. `Completed stage: textures (1863.4s)`; `STAGE textures executed: 77360 files inspected, 7152 archives extracted, 37331 unresolved.`
- Store: `Textures resource store: 1 processed, 7481 reused`. Log: `TEXTURE_EXPORT: 77360 inspected, 7152 archives extracted, 571 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`.
- Receipt and store comparison: receipts inc vs clean EQUAL (77,036 files, 0 diffs; `logs/run4-receipt-compare.txt`); store inc vs clean EQUAL (7,482 records, 54,666 objects; `logs/run4-store-compare.txt`).

### run4-clean (done, quiet PC)

- Load state before start (`logs/load-run4-clean-before.txt`, `13:48:19Z`): normal desktop apps only (infatica_agent 5.19 CPU-s in 4 s, explorer 3.55, EoAExperiences 1.16, Freebuff 0.83/0.50); no preparation, build or gate process.
- Run: `2026-12-19T13:48:32Z` -> `2026-12-19T14:38:01Z`, wall 2,970 s, exit 0. `Completed stage: textures (2962.5s)`; `STAGE textures executed: 77360 files inspected, 7152 archives extracted, 37331 unresolved.`
- Store: `Textures resource store: 7482 processed, 0 reused`. Log: `TEXTURE_EXPORT: 77360 inspected, 7152 archives extracted, 571 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`.
- Receipt comparison inc vs clean (`logs/run4-receipt-compare.txt`): **EQUAL** - `StageKey` equal, dependencies equal, 77,036 files each, 0 missing, 0 extra, 0 hash differences, 0 byte differences.
- Receipt timing: inc total 1,728,421 ms / action 1,601,622 ms (log Completed stage 1,863.4 s; wall 1,874 s); clean total 2,962,165 ms / action 2,815,708 ms (log 2,962.5 s; wall 2,970 s). Wall saving of inc vs clean: 2,970 - 1,874 = 1,096 s (36.9%).
- Run comparison notes: 7,482 sources inspected; 571 duplicate archives (one more than run3 because the added archive is a duplicate of an existing archive inside a different container, but it is still a new root resource, so 1 resource processed); 77,360 files inspected (one more than run3); 77,036 exported files equal in inc and clean; candidate stage log split not involved because only the textures stage ran.
- Texture store rehash inc vs clean: **EQUAL** (see "Store comparison").

## Store comparison

Tool: `vtool store A B` (built from the current source, hashes every object file with SHA-256, loads resource records, compares record text, manifest SHA-256, index SHA-256, and the full sorted object list per stage). Outputs saved in `logs/`.

### Baseline vs clean: full rehash complete (4 of 4 stages)

File: `logs/baseline-vs-clean-store-compare.txt`. Result: `STORE_COMPARE_COMPLETE stages=4 failures=1`, exit 1. Full coverage: every object file in all four store stages on both sides was rehashed (105,687 object files per side; 2d 25,440, candidates 9,563, library 16,018, textures 54,666).

| Store stage | Records A / B | Record diffs | Manifest SHA equal | Index equal | Object files equal (rehashed) | Objects A / B | Verdict |
|---|---:|---:|---|---|---|---:|---|
| 2d | 14,844 / 14,844 | 0 | yes (`628739a6...`) | yes | yes | 25,440 / 25,440 | **EQUAL** |
| candidates | 1,997 / 1,997 | 1,997 | no (`0cb82c38...` vs `c7a8851c...`) | no | yes | 9,563 / 9,563 | **DIFFERENT** (records only; objects equal; see open defect 2) |
| library | 21,042 / 21,042 | 0 | yes (`fed57983...`) | yes | yes | 16,018 / 16,018 | **EQUAL** |
| textures | 7,481 / 7,481 | 0 | yes (`03dd6869...`) | yes | yes | 54,666 / 54,666 | **EQUAL** |

### Scenario stores (textures only)

- run3 inc vs clean (`logs/run3-store-compare.txt`): `STORE_COMPARE_COMPLETE stages=1 failures=0`, exit 0. **EQUAL**: records 7,481 / 7,481, record diffs 0, manifest equal (`7867097d3d7ebf33645506f58fa5751a119089d95f5b27679efcfa8980fbe124`), index equal, object files equal after full rehash (54,666 / 54,666).
- run4 inc vs clean (`logs/run4-store-compare.txt`): `STORE_COMPARE_COMPLETE stages=1 failures=0`, exit 0. **EQUAL**: records 7,482 / 7,482, record diffs 0, manifest equal (`024446885059edacc22a9b520cf733d962a86fe060d0402778e46b1f17a166fb`), index equal, object files equal after full rehash (54,666 / 54,666). Only the textures store exists in these stage-only scenario folders; all of its objects were rehashed.

## Per-stage comparison (baseline vs clean, quiet PC)

All 13 stages were compared on receipts (`StageKey`, dependency path and SHA-256, and every output path with SHA-256 and bytes). Receipt comparison: `logs/baseline-vs-clean-receipt-compare.txt`. Per-stage times below are from the stage receipts (`TotalMilliseconds`); the baseline run's preparation total and wall value include all 13 stages.

| Stage | Files A / B | Result | Baseline ms | Clean ms | Clean - baseline ms | Notes |
|---|---:|---|---:|---:|---:|---|
| extraction | 7,521 / 7,521 | EQUAL | 89,551 | 90,489 | +938 | stage receipt total |
| fonts | 540 / 540 | EQUAL | 25,190 | 25,241 | +51 | stage receipt total |
| symbols | 120 / 120 | EQUAL | 10,305 | 10,887 | +582 | stage receipt total |
| textures | 77,036 / 77,036 | EQUAL | 2,690,657 | 3,055,030 | +364,373 | store: 7,481 processed each; clean slower on quiet PC |
| 2d | 13,337 / 13,337 | EQUAL | 1,168,143 | 1,191,497 | +23,354 | store: 14,844 processed each |
| maps | 2 / 2 | EQUAL | 2,879 | 2,861 | -18 | |
| recovery | 3 / 3 | EQUAL | 14,718 | 16,635 | +1,917 | |
| candidates | 23,534 / 23,533 | **NOT EQUAL (logs only)** | 602,020 | 635,220 | +33,200 | 1 missing + 16 changed log files; candidate data files equal; open defect 1; store records differ (open defect 2) |
| context | 3 / 3 | EQUAL | 2,024 | 2,090 | +66 | |
| metadata | 3 / 3 | EQUAL | 17,443 | 18,672 | +1,229 | |
| library | 32,263 / 32,263 | EQUAL | 1,221,736 | 1,236,802 | +15,066 | store: 21,042 processed each |
| checkpoint | 1 / 1 | EQUAL | 70,197 | 73,628 | +3,431 | |
| inventory | 2 / 2 | EQUAL | 91,491 | 89,604 | -1,887 | |

Totals (wall / preparation): baseline 6,046.193 s (`TotalMilliseconds=6046193`); clean wall 6,489 s (`TotalMilliseconds=6488514`).

## Loaded vs quiet timings

All timings in this document are **quiet-PC timings** (each run alone; see load checks per run), except the historical 18 Dec values quoted for comparison. The earlier 18 Dec validation was **loaded**: baseline 10,265 s wall and clean 10,262 s wall ran at the same time with other work, and runs 2-4 overlapped too. On the quiet PC the baseline full build took 6,046.193 s (about 4,219 s less than the 10,265 s loaded value), and all earlier loaded timings in `docs/workbench/incremental-real-rom-validation-2026-12-18/` are inflated by that other work and are not equal to these quiet measurements.

## Open defects (not fixed in this validation)

1. **Candidates log batch split depends on absolute path length** (full build only; candidates stage). `CandidateNitro.SplitInfoPaths` splits `apicula info` command lines by the sum of absolute path lengths against a 29,000-character budget. `ws-baseline` is 3 characters longer than `ws-clean`, so a batch boundary moves: baseline wrote 9 log parts for context 01911, clean wrote 8 (1 missing file, 16 changed log files under `TEXTURE_CANDIDATES\logs\context01911_part*.txt` and `context01912_part*.txt`). All candidate data outputs (`candidates.csv`, `review.csv`, `summary.json`, candidate images) are equal; every later stage is equal. Proposed fix: split by relative path or fixed count.
2. **Candidate resource store records embed the absolute workspace path** (found by the full store rehash). All 1,997 candidate records in `ws-baseline` and `ws-clean` differ (`recordDiffs=1997`), and `resource-manifest.json` / `resource-index.json` SHA-256 differ. Example: record `preview|TEXTURE_2D/pac/d0000007/entry_00000/bg_bt.bncg|...` has `Fields.Outcome` as a base64 field list whose third field is the absolute original path (`C:\Users\johnn\Desktop\...\ws-baseline\...` vs `...\ws-clean\...`). The 9,563 candidate object files are byte equal and the candidate stage outputs are equal. This is a real path-dependent internal record difference, not a missing output. Proposed fix: encode workspace-relative paths in the `Outcome` diagnostic fields of candidate resource records.

These defects are recorded only. No product code was changed in this validation.

## Protocol deviations and limits

- Baseline: `-NoOpen` was omitted. The viewer opened after preparation completed; the process was stopped at `09:04Z` and its exit code was not captured. All preparation outputs and `Complete: True` were written before the viewer opened.
- Baseline `preparation-run.json` (`TotalMilliseconds=6046193`) was overwritten by the later unchanged rerun (`TotalMilliseconds=524456`). The baseline value was read and recorded before the rerun.
- run3-inc and run4-inc receipt `TotalMilliseconds` are lower than the stage log `Completed stage` times (run3-inc: 1,537,866 ms vs 1,670.6 s; run4-inc: 1,728,421 ms vs 1,863.4 s). Both are recorded; wall times are from the run logs. Receipt-to-receipt comparisons use the same fields on both sides.
- The full store comparison was first attempted with a 285 s tool timeout and produced no output (not used as evidence). It was then rerun to completion with a per-stage progress and resumable log: all 4 store stages were rehashed and the result is complete.
