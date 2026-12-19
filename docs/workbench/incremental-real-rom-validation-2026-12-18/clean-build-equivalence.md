# Clean-build equivalence and real-ROM incremental validation

> **2026-12-19 update:** Quiet-PC validation on the merged head `3923e2ed` is recorded in [`../quiet-pc-validation-2026-12-19.md`](../quiet-pc-validation-2026-12-19.md). That record replaces the loaded timings in this document (quiet baseline preparation 6,046.193 s vs 10,265 s wall loaded here). The candidates log-split defect from absolute path length remains open. This 18 Dec document is kept as the historical record.
>
> **2026-12-19 reproducibility update (head `6e984b0`):** Real-ROM reproducibility and clean-build equivalence is recorded in [`../real-rom-reproducibility-2026-12-19/clean-build-equivalence.md`](../real-rom-reproducibility-2026-12-19/clean-build-equivalence.md). At `6e984b0`, all 13 stage receipts and all 4 resource stores are EQUAL between two sequential clean preparations at different workspace path lengths. Non-stage `AREA_MODEL_MANIFEST` files and top-level generation logs still differ by workspace path (recorded defects, not fixed). This 18 Dec document remains the historical record.

**Verdict: clean-build equivalence is NOT EQUAL.**

Validation root: `C:\Users\johnn\Desktop\v1-acceptance\agent1-real-rom-2026-12-18\real-9decc2c`

- Canonical commit: `9decc2ce5ac3f5bfef3777fcf60f4b350bb50a06`
- Branch under test: `work/agent1-real-rom-validation`
- ROM: `dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
- Build folder: `b-251d452f2153`
- DLL used by every run: `src/DqixDesktop/bin/Release/net10.0-windows/win-x64/DQIXAssetExplorer.dll`, SHA-256 `333b0c7f5312d71753f24dae97d5fd5970ec12c92d2c58a27a462f8fa6443112`
- Date: 2026-12-18/19 (UTC)

## Timing condition and full-build measurements

**All timings in this report and in `stage-timings.csv` are loaded timings.** The fresh baseline full build (10,265 s wall, 2026-12-18T22:33:15Z to 2026-12-19T01:24:19Z) and the fresh clean full build (10,262 s wall, 2026-12-18T22:33:15Z to 2026-12-19T01:24:17Z) ran at the same time, with other load on the PC. Runs 2, 3 and 4 also overlapped each other and the tail of the full builds. Run 5 was run last, after the other runs finished, but was **not** a quiet-PC rerun. No quiet-PC rerun has been done yet.

Full-build per-stage wall times (baseline, loaded; clean comparable):

| Stage | Baseline | Clean |
|---|---:|---:|
| extraction | 195.4 s | 173.2 s |
| fonts | 53.9 s | 70.1 s |
| symbols | 44.1 s | 42.1 s |
| textures | 3,728.1 s | 3,733.9 s |
| 2d | 1,621.9 s | 1,625.8 s |
| maps | 13.0 s | 11.2 s |
| recovery | 480.1 s | 480.1 s |
| candidates | 1,177.3 s | 1,100.0 s |
| context | 3.1 s | 5.3 s |
| metadata | 38.1 s | 35.8 s |
| library | 1,848.5 s | 1,928.0 s |
| checkpoint | 681.9 s | 730.5 s |
| inventory | 304.3 s | 253.9 s |

`stage-timings.csv` gives, for every stage, the full-build `ActionMilliseconds`, receipt capture/hash overhead (`TotalMilliseconds - ActionMilliseconds`), and `ActionMilliseconds / work units`. That capture/hash overhead is the only measured fixed-per-execution component; the action average includes fixed stage inspection amortized over the units. Loaded variance is large (fonts and maps are faster in clean; textures and library are slower), so these figures must not be read as clean marginal costs. For textures only, run 3-inc measured 1 processed / 7,480 reused: action 4,943,489 ms + capture 964,589 ms = 5,908,078 ms internal, 5,919 s wall. That is longer than the loaded full textures stage (3,728 s), proving the fixed reuse/inspection/capture cost dominates under this load and that a fixed-vs-marginal split cannot be fitted from these loaded runs. A quiet-PC rerun is required before quoting marginal per-resource cost.

## Independent comparison method

Stages were compared by their own stage receipts (`stage-<name>.json`), not by row counts: StageKey equality, dependency-path/SHA-256 equality, and every recorded output path with SHA-256 and byte length (missing, extra, hash-different). Resource stores (textures, 2d, candidates, library) were also compared with `/tmp/vtool store` (record fields incl. dependencies/status/artifacts, manifest and index SHA-256, and object hashes). All 13 baseline and clean stage receipts have equal StageKey (`keyEq=True`) and equal dependency hashes (`depEq=True`).

| Stage | Files A / B | Missing | Extra | Hash diff | Classification |
|---|---:|---:|---:|---:|---|
| extraction | 7,521 / 7,521 | 0 | 0 | 0 | Equal |
| fonts | 540 / 540 | 0 | 0 | 0 | Equal |
| symbols | 120 / 120 | 0 | 0 | 0 | Equal |
| textures | 77,036 / 77,036 | 0 | 0 | 0 | Equal |
| 2d | 13,337 / 13,337 | 0 | 0 | 2 | Absolute workspace path + random staging ID in outputs |
| maps | 2 / 2 | 0 | 0 | 1 | Downstream of 2d `files.csv` hash |
| recovery | 3 / 3 | 0 | 0 | 0 | Equal |
| candidates | 21,985 / 23,097 | 1 | 1,113 | 12,966 | Load-triggered timeout defect + absolute paths + candidate ID shift |
| context | 3 / 3 | 0 | 0 | 3 | Inherited from candidates |
| metadata | 3 / 3 | 0 | 0 | 3 | Inherited from candidates/context |
| library | 29,969 / 31,694 | 2 | 1,727 | 197 | Downstream of candidates + inherited paths |
| checkpoint | 1 / 1 | 0 | 0 | 1 | Downstream of library/candidates + timing-sensitive receipt hashes |
| inventory | 2 / 2 | 0 | 0 | 2 | Absolute `Workspace` path |

## Candidate differences: causes and classification

### 1. 60 s wall-clock timeout silently drops resources under load — product defect

`src/DqixDesktop/Preparation/CandidateNitro.cs:398` kills the `apicula info` process and throws `Nitro metadata inspection timed out.` when `clock.Elapsed.TotalSeconds > 60`. The caller records the context as a review failure and does not emit its candidates.

- Baseline (shared load): **1,324** review rows say `Nitro metadata inspection timed out`; baseline candidate occurrences = 19,623, images = 19,579.
- Clean: **0** timeout rows; clean candidate occurrences = 20,735, images = 20,691.
- Net: baseline silently dropped **1,112** candidate occurrences relative to clean. The dropped rows explain the 1,112 additional PNGs and much of the 12,966 hash-different candidate files (candidate image names are assigned in sequence, so dropping a context shifts later image IDs and CSV rows); baseline also has one log file clean does not (`TEXTURE_CANDIDATES\logs\context01911_part9.txt`), consistent with timeout/partial-run handling. Candidate inputs were identical (textures outputs and stage keys equal).

This is **load-induced in trigger but a real product defect**: a 60 s wall-clock bound can fire under normal CPU contention and then silently omits whole Nitro contexts instead of retrying or refusing the stage. Proposed fix (not applied this turn): remove the wall-clock kill or replace it with a generous retryable bound/progress timeout; retry the batch once; on persistent timeout fail/refuse the stage rather than recording a normal review row and continuing with missing candidates. Keep deterministic apicula errors separate.

### 2. Nitro metadata error in clean is deterministic, not a timeout and not an input difference

Both baseline and clean contain the same **4** `Nitro metadata errors` rows for contexts `02262`, `02263`, `02266`, `02267`. The exact clean text is:

`Context inspection failed: Nitro metadata errors; see logs\context02262_part1.txt`

(and `context02263_part1.txt`, `context02266_part1.txt`, `context02267_part1.txt` for the other three). The apicula log ends with:

`[ERROR] error on model z038a: unknown render command opcode: 0x48`

(for the other contexts the model names are `z038a_f`, `z038c`, `z038c_f`). The same 4 rows are present in baseline. This is a deterministic limitation of the pinned apicula Nitro metadata reader (`CandidateNitro.cs:404` maps `[ERROR]` in stderr to `Nitro metadata errors; see logs\...`), with identical inputs and stage keys. It is **not** a timeout that can fire under load and **not** a difference in inputs; it is the known reader limit, not the cause of the baseline-vs-clean difference.

### 3. Candidate `Bindings` embeds the absolute workspace path — real product output defect

Baseline rows contain `... \ws-baseline\...\TEXTURE_EXPORT\assets\... #material:0`; clean rows contain the corresponding `... \ws-clean\...` path. The path is stored at `src/DqixDesktop/Preparation/CandidateNitro.cs:188`:

`pair.Bindings.Add(reference.SourcePath + " #" + reference.Binding);`

`reference.SourcePath` is parsed from apicula's `Found In:` line (`CandidateNitro.cs:432`), and the absolute decoded file paths are handed to apicula at `CandidateNitro.cs:375` (`PreparedContext.Paths`, from the workspace decode). The same absolute path also leaks into a review reason at `CandidateNitro.cs:154` (`Missing or ambiguous referenced texture '...' in <absolute path>.`). Therefore two clean builds with identical inputs in two workspace paths produce different candidate outputs. This is a **real product output difference that breaks equivalence between two different build paths**, independent of load. Proposed fix: persist workspace-relative paths (run `PreparationPaths.Relative` / a canonical stage-relative path over `SourcePath` before storing `Bindings` and review text; or invoke apicula with relative paths/labels and map back in memory). Do not persist absolute paths into any stage output, manifest, review text, or store record.

## 2d, maps, context, metadata, inventory, library, checkpoint

- **2d `TEXTURE_2D\files.csv`** (39,746,741 vs 39,514,664 bytes; 2 files differ in 2d): after replacing only `ws-baseline`→`ws-clean` and baseline staging GUID `90b5f3d6aee341eea5e655bea35737c0`→clean `04bbc47c7f0f47d884410eabd15f049d`, the file is byte-equal to clean. Two causes:
  1. `Group` column is `dir:<absolute lowercase directory>`: `TwoDStage.cs:162` (`input.GroupKey = "dir:" + directory.ToLowerInvariant()`) and `:483`, emitted unchanged at `RecordLine` (`TwoDStage.cs:1301`). This is path-dependent output (real defect, breaks equivalence).
  2. `Path` column contains `.2d.staging-<guid>\pac\...` for **2,006** PAC-member rows. The staging directory is randomized at `PrepareService.cs:267` (`"." + stage.Name + ".staging-" + Guid.NewGuid().ToString("N")`), PAC children are created under it at `TwoDStage.cs:934`/`:939`, and `WriteReport` (`TwoDStage.cs:1275`) calls `Relative(context.Data, issue.Path)` without replacing the staging prefix at finalization. This is a **real nondeterminism defect**: every fresh run produces a different staging GUID in the output.
- **2d `TEXTURE_2D\unresolved.csv`** (same byte size; hash differs): only the same random staging path in **926** PAC-member rows; replacing the staging GUID makes it byte-equal. Same defect and same fix (write the final relative path or rewrite the staging prefix when committing the stage).
- **maps `TEXTURE_MAPS\summary.json`** (only 1 of 2 maps files differs): only `InventorySHA256` differs. Clean `c02bd65a95dd0404017526439be99b60f65df9dce91bd0656a6a91a017c440e8` is the SHA-256 of clean 2d `files.csv`; baseline `cf41aeda...` is the baseline `files.csv` hash. **Downstream of the 2d path/staging leak**, not an independent maps defect.
- **context `TEXTURE_CONTEXT\candidates.csv`, `review.csv`, `summary.json`** (3/3 differ): `ContextStage.cs:62-63` reads candidates/review CSV; `:173` writes `review.csv` verbatim; `:174` derives summary counts. Clean has 20,735 candidate occurrences and 12,820 review items; baseline has 19,623 and 13,856. Differences are the candidate timeout row set plus inherited absolute `Bindings`/review paths (including `CandidateNitro.cs:154` text). **Inherited, not an independent context defect.**
- **metadata `TEXTURE_METADATA\candidates.csv`, `review.csv`, `summary.json`** (3/3 differ): `MetadataStage.cs:25-26`, `:58-60` read context candidates/review; `:231`, `:240-250` copy the rows and derive counts. Summary differs in `CandidateOccurrences`/`MappedReadOnly` (19,623 vs 20,735; `MappingBlocked` 0 in both). **Inherited from candidates/context.**
- **library `TEXTURE_LIBRARY`** (29,969 vs 31,694 files; missing 2, extra 1,727, hash-diff 197): summary count changes (`CandidateCount` 19,623→20,735, `CanonicalAssets` 14,884→15,743, `Occurrences` 19,552→20,664, `CollectorReview` 13,856→12,820, `ReviewRows` 19,230→18,194, `VerifiedCopies`/`FullResolutionPngs` 14,884→15,743; `RuntimeAdmitted` 19,544→20,656; `ExactDuplicatesMerged` 4,668→4,921). Library `candidates.csv` and `review.csv` also contain absolute workspace paths. **Downstream of candidates timeout row losses plus inherited paths**, not an independent library rule change.
- **checkpoint `checkpoint\viewer-checkpoint.json`** (1 file, hash differs): two causes. (a) It records library manifest/CSV hashes and counts, which change with candidates. (b) It records `ReceiptSHA256` for stage receipts; receipt JSON contains volatile `ActionMilliseconds`/`TotalMilliseconds`. For example, `FONT_MASK_LIBRARY` has identical outputs (`ManifestSHA256` `401C1F5D...` both) but different `ReceiptSHA256` (`67424B4C...` vs `F7EFE85A...`), and extraction receipt hash also differs. **Checkpoint hashing of timing-bearing receipts is a real determinism defect** (it makes a otherwise-identical stage appear changed); fix by hashing a deterministic projection of receipts (excluding timings/volatile fields) or not including receipt file hashes in the checkpoint.
- **inventory `UNIVERSAL_INVENTORY\universal-inventory.json` + `universal-inventory-summary.json`** (2/2 differ, each 3 bytes shorter in clean): the outputs contain the absolute field `"Workspace":"C:\\Users\\johnn\\Desktop\\v1-acceptance\\agent1-real-rom-2026-12-18\\real-9decc2c\\ws-baseline\\a5bbe96f69256d97\\b-251d452f2153"` vs `ws-clean`; `InventoryStage.cs:36` passes `buildDirectory` into `DqixUniversalInventory.Build`. Inventory entry/container counts are identical (104,031 / 8,191); schema hash differs because of this path. **Real path-dependent product output defect** (same class as candidate Bindings and 2d Group). Fix: do not serialize the absolute workspace/build path (record a relative or opaque path, or omit it).

## Scenario runs (incremental vs clean)

All scenario runs are `-Stage textures` runs on a copy of the unpacked data. All timings are loaded: run 3-inc ran 23:58:39Z–01:37:18Z (5,919 s wall) alongside the full builds and run 4-inc; run 3-clean ran 01:24:29Z–03:00:48Z (5,779 s wall); run 4-inc ran 00:41:56Z–02:32:49Z (6,653 s wall); run 4-clean ran 01:24:29Z–03:01:01Z (5,792 s wall).

| Scenario | Incremental | Clean comparator | Comparison |
|---|---|---|---|
| Run 3: one-resource change: appended 34 bytes `DQIX-VALIDATION-CHANGE-2026-12-18\n` to `UNPACKED\data\dwc\utility.bin` (SHA-256 `25ad6cc96fa6452932b6aaf415c12690013f45ce7b251a1f0f1ce7ed7df01cc6`) | `textures` 1 processed / 7,480 reused; 77,359 inspected; action 4,943,489 ms + capture 964,589 ms = 5,908,077.8601 ms | `textures` 7,481 processed / 0 reused; 77,359 inspected; action 5,119,812 ms + capture 649,204 ms = 5,769,015.9066 ms | **EQUAL**: same StageKey `93c572463b61c092...`, dependencies equal, 77,036 output files each (0 missing/extra/hash diff), store manifest SHA-256 `6c40eb1c...` and index SHA-256 `d1ce1c1c...` byte-identical, 54,666 object files each with identical content-hash name sets. Incremental wall was 140 s **slower** than clean under load despite reusing 7,480 resources (loaded; fixed inspection/capture dominates). |
| Run 4: new archive: added `UNPACKED\data\dwc\zzzz_new_archive.nsarc`, a 125,544-byte copy of real `actskl.nsarc` (SHA-256 `31de4382af8512d62db1f41671c346acf5575ad01ca4fd349a2dc1bfbdaf7aa5`) | `textures` 1 processed / 7,481 reused; 77,360 inspected, 571 duplicate archives; action 5,628,221 ms + capture 1,005,542 ms = 6,633,762.9424 ms | `textures` 7,482 processed / 0 reused; 77,360 inspected, 571 duplicate archives; action 5,114,363 ms + capture 667,947 ms = 5,782,310.0746 ms | **EQUAL**: same StageKey `93c572463b61c092...`, dependencies equal, 77,036 output files each (0 missing/extra/hash diff), store manifest SHA-256 `fe3c9176...` and index SHA-256 `0fdc9854...` byte-identical, 54,666 object files each with identical content-hash name sets. Incremental wall was 861 s **slower** than clean under load despite reusing 7,481 resources (loaded; fixed inspection/capture dominates). |

Scenario comparison evidence: stage receipts (StageKey, dependencies, 77,036 output path/SHA-256/byte entries), byte-identical `resource-manifest.json` (every resource record incl. dependencies/fields/artifacts) and `resource-index.json`, identical 54,666-entry content-hash object filename sets, and equal receipt output hashes. A concurrent full `vtool store` object-byte re-hash did not finish in the turn window and is not claimed as complete; manifest/index equality and the content-addressed object-name sets are the recorded evidence. `logs\scenario3-store-compare.txt` and `logs\scenario4-store-compare.txt` were left incomplete and are not evidence.

## Run 2 (unchanged rerun)

Run 2 (full `-Prepare` on the completed baseline workspace, 2026-12-19T01:24:25Z to 01:47:57Z, 1,412 s wall, exit 0, loaded) reused all 13 stages (`Reused completed stage` for extraction through inventory), logged no `resource store: ... processed` lines, wrote `Complete: True`, and removed `INCOMPLETE.txt`. Zero resources were regenerated.

## Run 5 (viewer-only change)

Run 5 was run last, after run 2 and all scenario runs had finished (2026-12-19T03:11:23Z–03:18:11Z, 408 s wall, exit 0; still on the shared PC, not a quiet-PC rerun). A temporary comment line was appended to the tracked, release-allowlisted, application-only `DqixAllFilesBrowser.cs` at the source root (not declared in any stage `Files`; a stage cannot declare an application-only file). Full `-Prepare` on the completed `ws-baseline` workspace reported `Reused completed stage` and `verified` for all 13 stages, with no `resource store: ... processed` lines and zero resources regenerated; `Complete: True`, and `INCOMPLETE.txt` was removed. `preparation-identity.json` shows `ApplicationFingerprint` moved from `f95c950c7f188349a1f8cf3475fef699668e1caade14a638574c9982fb0d4cd3` to `ce1cd84a99ecdc769407c452b3207f32fe72e0af87a564c235e9640b49225d80` while every stage key remained identical, so the viewer-only change was observed and still moved no data stage. The temporary edit was reverted immediately after the run and the worktree has no source changes. **Run 5 confirms a viewer-only change causes zero data regeneration.**

## Agent 2 limits recorded with this validation

- Decoder versions are stage-scoped and over-invalidate within a stage: a `DqixArchiveExtraction.cs` change reprocesses non-archive textures, and an `apicula.exe` change reprocesses 2D candidate resources.
- Wired stages have no explicit `DependsOn` edges for cross-resource dependencies; those dependencies are folded into fingerprints.
- Model decoder coverage on wired stages is not covered by this validation.

## Stale root and recovery disclosures

- Old root `C:\Users\johnn\Desktop\v1-acceptance\agent1-real-rom-2026-12-18\real` used old commit `0ad2044` before the `CandidateStage.cs` tile-fingerprint fix. Its runs are stale and are **not** mixed into any result here. All current runs and comparisons use `real-9decc2c` only.
- Earlier accidental `-Identity -RomPath` probe in `C:\Users\johnn\Desktop\2new1` was recovered; recovery record `recovery-88d862c52bea425b861d8b146a6671e6.json` remains; the build was restored complete/usable.
- No ROM, BIOS, accepted `ws-a2`, or `v0.8` files were modified. No release exe was built. No product code was edited during this validation turn; defects and proposed fixes are reported for Jay and the user to decide before merge. No `master-summary.md` was written.

## Gate evidence

`Test-DqixPublicReadiness.ps1` passed on the merge result `9decc2ce5ac3f5bfef3777fcf60f4b350bb50a06`: exit 0, 144 suites, 14 skip reports from 12 suites (skips are unverified, not passes). Gate log: `real-9decc2c\logs\gate-full-9decc2c.log`. Targeted Agent 2 suites passed (631, 161, 21, 34, 39, 22 checks; registry 3,146).

## Artifacts

- `docs/workbench/incremental-real-rom-validation-2026-12-18/real-rom-benchmark.csv`
- `docs/workbench/incremental-real-rom-validation-2026-12-18/stage-timings.csv`
- Logs/receipts: `real-9decc2c\logs\` and per-build `stage-*.json`, `preparation-run.json`, `.prepared-resources`.
- Existing Agent 2 deliverables in the same folder: `database-recovery-tests.md`, `resource-invalidation.md`, `resource-invalidation-matrix.csv`.
