# Real-ROM reproducibility and clean-build equivalence on `6e984b0` (2026-12-19)

**Status: stage outputs and resource stores are EQUAL. The whole build folder is NOT byte-equal (693 changed files in non-stage generated files), and relocation is not byte-stable for `AREA_MODEL_MANIFEST`.** All 13 stage receipts, all 4 resource stores and every other stage output match between relocated A and fresh B. Two non-stage path-dependent findings are recorded, not fixed: `AREA_MODEL_MANIFEST` (672 files, regenerated at the new path on relocation) and top-level `*-generation.log` files (6 files, original workspace path and random staging ID).

This record covers Jay's directive "Agent 1 - Real-ROM reproducibility and clean-build equivalence" on canonical head `6e984b0`. Two fresh clean full preparations ran one at a time on the quiet PC at this head, in workspaces of different path lengths. The first workspace was then moved to a longer path and reopened.

- Canonical head (`release/v1.0-integration`): `6e984b0` (merge of `work/candidates-path-fixes`). Worktree clean at run time.
- Source root passed to every run: `C:/Users/johnn/Desktop/dqix-wt/master` at `6e984b0`.
- Release app folder: `src/DqixDesktop/bin/Release/net10.0-windows/win-x64`.
- App DLL: `DQIXAssetExplorer.dll`, SHA-256 `d744c30490eb2d41e5d8cd0a242be99d33bab60c4decf789f7b90a87f8188a07`.
- ROM: `dqix.nds`, USA `YDQE`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Preparation version in every identity file: `0.8.0+uncommitted.6a15b731271ea429757df43d645cf1d3ac1bdd56` (same string in A, relocated A and B).
- Validation root: `C:\Users\johnn\Desktop\v1-acceptance\agent1-real-rom-2026-12-19\repro-6e984b0`.
- Build folder in every workspace: `a5bbe96f69256d97\b-251d452f2153`.
- Path lengths at the same parent: `ws-a` = 4 chars, `ws-a-relocated-longer-name` = 26 chars, `ws-b-fresh-clean` = 16 chars.
- No product source or cache code was changed in this validation. No v0.8 tag or exe was touched. No defect fix was merged.

## Runs and preparation results

All commands use `-Prepare <rom> -Workspace <folder> -SourceRoot C:/Users/johnn/Desktop/dqix-wt/master -NoOpen` from the Release app folder. Runs were sequential and each was alone on the PC; load checks are saved in `logs/load-clean-a-before.txt`, `logs/load-relocated-before.txt`, `logs/load-clean-b-before.txt`. No preparation, build or gate process ran in any check; only normal desktop apps and idle tool processes were listed. The only preparation in flight at any time was the current run. Run A attempt 0 failed before start because `ws-a` did not exist; the folder was created and attempt 1 ran with the log kept as `clean-a.log`.

| Run | Head | Workspace (path length) | Start UTC | End UTC | Wall s | Exit | Preparation total ms | Complete |
|---|---|---|---:|---:|---:|---:|---:|---|
| A fresh clean | `6e984b0` | `ws-a` (4) | 2026-12-19T15:56:23Z | 2026-12-19T17:42:24Z | 6,361 | 0 | 6,359.928 s | true |
| Relocation reuse | `6e984b0` | `ws-a-relocated-longer-name` (26) | 2026-12-19T17:43:12Z | 2026-12-19T17:50:49Z | 457 | 0 | 455.145 s | true |
| B fresh clean | `6e984b0` | `ws-b-fresh-clean` (16) | 2026-12-19T17:54:55Z | 2026-12-19T19:47:19Z | 6,744 | 0 | 6,742.553 s | true |

Run A executed all 13 stages from empty. Run B executed all 13 stages from empty (all four store lines show `processed, 0 reused`). Run B took 383 s more wall than run A; both were quiet-PC runs and timing is not an equality claim.

### Stage times (from the run logs, quiet PC)

| Stage | A executed s | B executed s | A detail / store line | B detail / store line |
|---|---:|---:|---|---|
| extraction | 144.5 | 104.0 | 7,516 files written | 7,516 files written |
| fonts | 35.7 | 23.5 | 539 entries, 537 PNG masks | 539 entries, 537 PNG masks |
| symbols | 20.5 | 11.3 | 53 entries, 53 candidate contexts | 53 entries, 53 candidate contexts |
| textures | 2,929.0 | 2,775.5 | 7,481 processed, 0 reused | 7,481 processed, 0 reused |
| 2d | 1,101.2 | 1,568.6 | 14,844 processed, 0 reused | 14,844 processed, 0 reused |
| maps | 2.8 | 9.9 | 268 sources | 268 sources |
| recovery | 14.1 | 385.2 | 0 recovered, 344 review items, 4,658 wrapper sources | 0 recovered, 344 review items, 4,658 wrapper sources |
| candidates | 615.8 | 708.5 | 1,997 processed, 0 reused | 1,997 processed, 0 reused |
| context | 2.9 | 1.9 | 21,171 rows, 12,520 review, 0 carried failures | 21,171 rows, 12,520 review, 0 carried failures |
| metadata | 25.7 | 19.8 | 21,171 rows, 21,171 mapped, 0 blocked | 21,171 rows, 21,171 mapped, 0 blocked |
| library | 1,234.9 | 963.9 | 21,042 processed, 0 reused | 21,042 processed, 0 reused |
| checkpoint | 102.1 | 59.8 | 16,026 assets, 21,042 occurrences, 6 manifests | 16,026 assets, 21,042 occurrences, 6 manifests |
| inventory | 91.1 | 75.7 | 104,031 entries, 8,191 parsed containers | 104,031 entries, 8,191 parsed containers |

The run record from A before relocation was saved to `logs/pre-relocation/preparation-run.json` before the relocation run overwrote the build's copy.

## Relocation check: A before move vs A after move

`ws-a` was renamed to `ws-a-relocated-longer-name` (4 -> 26 chars, same drive) and `-Prepare -NoOpen` was run on the moved workspace. Evidence: `logs/relocate-reuse.log`, `logs/relocation-verify.txt`, `logs/pre-relocation/`, `logs/relocation-store-post.txt`.

- All 13 stages logged `verified - Reused: stage key ... matched, N file(s) hashed again`. No stage logged `executed`; the log has no `resource store: ... processed` line. **0 resources were regenerated.**
- Files re-hashed under verification: extraction 7,521; fonts 540; symbols 120; textures 77,036; 2d 13,337; maps 2; recovery 3; candidates 23,560; context 3; metadata 3; library 32,263; checkpoint 1; inventory 2. Sum 154,391 files.
- All 13 `stage-*.json` receipts are byte-equal before and after the move.
- `preparation-identity.json` and `prepared-database.json` are byte-equal before and after the move.
- All 8 store manifest/index SHA-256 values are unchanged after the move (hash columns identical; `sha256sum` prints `*` for the relative path form, which is not a content difference):
  - 2d manifest `628739a61d182a61683b9b9e77024f5cbe98d7d4fc0fc7943a1aa51974ad6251`, index `a02c48b11616acbc799630ff7ffa07aaeb257e6724246030bf00e9467ad39656`
  - candidates manifest `d2d7b7dd4802513b33aeb8acc7b6f429e809cd82a56167073367fecc7a05aabe`, index `078ddbff90690660a187eada1a1711331114cf364fcc52dcd652893f68b3646f`
  - library manifest `fed579835d25d06da6e7a8b8c214c2faac6a69e65e67f6786e4fed5777c6a4e3`, index `46989c6c87194679edaf2957a4775ae293674574ecb6f48a51a3b51fdcf6af98`
  - textures manifest `03dd68690a09d57893352c9223fd40834acfd2b55cc9c7b3e9f929759b92dcde`, index `fd5631ee8699a33a0e9d199ad1b6f60285fe15e62f46185e0f671358750fb262`
- `preparation-run.json` changed, as expected: it records the new run's timing, stage status `verified` and `IncompleteMarker` path. `INCOMPLETE.txt` is absent.
- **`AREA_MODEL_MANIFEST` was rewritten during the relocation reuse run.** Its files in A have mtime 2026-12-19 17:50:27Z to 17:50:48Z, inside the reuse run 17:43:12Z-17:50:49Z, and its contents contain the new `ws-a-relocated-longer-name` path and `BuiltAtUtc` 17:50:48Z. The pre-move bytes of this directory were not saved, so pre/post byte equality is not claimed for it. This is a non-stage generated metadata directory (see DEF-REPRO-1).
- The top-level generation logs in the build folder were not rewritten by reuse; they still contain the original `ws-a` path and original staging IDs. They are logs, not stage outputs.

**Result: all 13 stages reuse is verified, 0 resources regenerate, and stage receipts, identity, database and stores are equal. Full persistent build-folder equality after relocation is NOT achieved because `AREA_MODEL_MANIFEST` is rebuilt at the new path.**

## Relocated A vs fresh B (both at `6e984b0`)

Both workspaces are fresh clean runs at `6e984b0`, now at different path lengths (relocated A 26 chars; B 16 chars).

### Stage receipts and dependencies

Tool: receipt compare (`StageKey`; dependency path/SHA-256 set; every recorded output path with SHA-256 and bytes). Output: `logs/compare-receipts-ab.txt`.

| Stage | Files A / B | Missing | Extra | Hash diff | Byte diff | StageKey | Dependencies | Verdict |
|---|---:|---:|---:|---:|---:|---|---|---|
| extraction | 7,521 / 7,521 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| fonts | 540 / 540 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| symbols | 120 / 120 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| textures | 77,036 / 77,036 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| 2d | 13,337 / 13,337 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| maps | 2 / 2 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| recovery | 3 / 3 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| candidates | 23,560 / 23,560 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| context | 3 / 3 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| metadata | 3 / 3 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| library | 32,263 / 32,263 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| checkpoint | 1 / 1 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |
| inventory | 2 / 2 | 0 | 0 | 0 | 0 | equal | equal | EQUAL |

**All 13 stage receipts are EQUAL:** `keyEq=True` and `depEq=True` for every stage; 0 missing, 0 extra, 0 hash differences, 0 byte differences across 154,391 recorded output files per side. Stage keys: extraction `388ec81341f34608`, fonts `caf6afcff09862b6`, symbols `6c9aec104cf174f8`, textures `42625990739c23c0`, 2d `37538d886366624c`, maps `7e2e08de90cf0c8d`, recovery `a9d403ccda2497c7`, candidates `27ddc3a36a265ea8`, context `bb75f6ec1412630c`, metadata `0c39641612bf626f`, library `c773f20f878e833c`, checkpoint `eef51d58b0163c7f`, inventory `42215b3add85901f`. Dependency path/SHA-256 sets are equal for all stages.

### Resource stores, identities, dependencies and indexes

Tool: `vtool store` full rehash on both `.prepared-resources` folders: every record field (identity, kind, source, container chain, content SHA-256, bytes, decoder/processor versions, status, reason, declared `DependsOn`, artifacts with SHA-256/bytes, fields), manifest SHA-256, index SHA-256, and every object file re-hashed. Output: `logs/compare-store-ab.txt`.

| Store stage | Records A / B | Record diffs | Manifest equal | Index equal | Objects rehashed A / B | Verdict |
|---|---:|---:|---|---|---|---|
| 2d | 14,844 / 14,844 | 0 | yes (`628739a6...`) | yes (`a02c48b1...`) | 25,440 / 25,440 | EQUAL |
| candidates | 1,997 / 1,997 | 0 | yes (`d2d7b7dd...`) | yes (`078ddbff...`) | 9,563 / 9,563 | EQUAL |
| library | 21,042 / 21,042 | 0 | yes (`fed57983...`) | yes (`46989c6c...`) | 16,018 / 16,018 | EQUAL |
| textures | 7,481 / 7,481 | 0 | yes (`03dd6869...`) | yes (`fd5631ee...`) | 54,666 / 54,666 | EQUAL |

`STORE_COMPARE_COMPLETE stages=4 failures=0`, exit 0. All 45,364 records per side have 0 differences, all manifests and indexes are equal, and all 105,687 object files per side were re-hashed and are equal. An earlier invocation that passed the build folder instead of `.prepared-resources` reported `stages=0` and is not evidence (`compare-store-ab-mispath.txt`); the corrected run above compared all 4 stages.

### Whole build-folder tree and persistent generated files

Tool: `vtool tree` hashes every file under both build folders. Output: `logs/compare-tree-ab.txt`; per-class details in `clean-build-differences.csv`.

- Files per side: **260,791**. Missing (A not B): **0**. Extra (B not A): **0**. Changed: **693**. Byte-equal: **260,098**. The tool hashed every file on both sides; its log prints the first 500 changed paths, and all 693 changed paths were verified and classified by file class (for example, the 672 `AREA_MODEL_MANIFEST` files were also hash-compared directly).
- All 693 changed files are explained:

| Class | Files | Why different | Equal after normalization? |
|---|---:|---|---|
| `AREA_MODEL_MANIFEST/areas/*.json` | 669 | Absolute workspace paths in area JSON (e.g. `AmblPath`, `AmdjPath`) | Yes, after replacing only the workspace folder name |
| `AREA_MODEL_MANIFEST/dqix-area-model-manifest.json` | 1 | Absolute workspace paths | Yes, after replacing only the workspace folder name |
| `AREA_MODEL_MANIFEST/dqix-area-model-manifest-source.json` | 1 | Absolute `MapRoot`, `BuiltAtUtc`, `Stamp`, derived hashes | No (time and derived hashes also change) |
| `AREA_MODEL_MANIFEST/dqix-area-model-manifest-summary.json` | 1 | Absolute paths plus time-derived/area-file hashes | No |
| top-level `*-generation.log` (2d, candidates, checkpoint, context, library, maps) | 6 | Original absolute workspace path + random staging ID | Yes, after masking path and staging ID |
| `stage-*.json` receipts (13 stages) | 13 | Timing fields `ActionMilliseconds`, `TotalMilliseconds`, `InventoryGenerationMilliseconds` | Yes, after zeroing those fields |
| `preparation-run.json` | 1 | Run timing, stage status (A verified vs B executed), workspace path | No (expected run record) |
| `prepared-database.json` | 1 | `CreatedUtc` only | Yes, after masking `CreatedUtc` |
| **Total changed** | **693** | | |

- `preparation-identity.json` is byte-equal. All 6 other generation logs (extraction, fonts, inventory, recovery, symbols, textures) are byte-equal.
- **The top-level `*-generation.log` files are outside stage receipts and outside persistent output.** They are run diagnostic console captures, not resource outputs and not cache inputs. They are not in any `stage-*.json` and not in `.prepared-resources`. The 6 changed logs differ only by the workspace path and a random staging ID (DEF-REPRO-2).
- **`AREA_MODEL_MANIFEST` is not in any stage receipt and not in any store, but it is a persistent generated metadata directory in the build folder.** It is produced after the stage loop by `DqixAreaModelManifestBuilder.Ensure` (`src/DqixDesktop/Preparation/PrepareService.cs:133`). `Ensure` compares absolute `MapRoot` (`DqixAreaModelManifest.cs:640`) and writes `MapRoot` (lines 874 and 901) and `BuiltAtUtc` (line 885). Fresh A and fresh B therefore produce different 672 files, and a relocated workspace rebuilds them at the new path (DEF-REPRO-1).

### Candidate inventory and counts

From `TEXTURE_CANDIDATES\summary.json`, CSV files and the run logs:

| Measure | Relocated A | Fresh B | Equal |
|---|---:|---:|---|
| Nitro contexts | 3,216 | 3,216 | yes |
| Candidate occurrences (`candidates.csv` data rows) | 21,171 | 21,171 | yes |
| Candidate images (PNG files) | 21,127 | 21,127 | yes |
| Review rows (`review.csv` data rows) | 12,520 | 12,520 | yes |
| `review.csv` rows with `Context inspection failed` (any cause) | 11,162 | 11,162 | yes |
| `review.csv` rows with `Nitro metadata errors` | 4 | 4 | yes |
| `review.csv` rows with timeout text | 0 | 0 | yes |

### Metadata and indexes

Context and metadata stages carry candidate and review rows forward: context produced 21,171 candidate rows, 12,520 review rows and 0 carried failures; metadata mapped 21,171 rows read-only with 0 blocked. Both stage receipts and outputs are equal above. The universal inventory has 104,031 entries and 8,191 parsed containers in both. The library has 16,026 assets, 21,042 occurrences and 18,062 review rows in both. Their receipt entries and store objects are equal above.

### Differences and classification

Complete list: `clean-build-differences.csv`. Stage outputs (154,391 files per side), stores (45,364 records and 105,687 objects per side), receipts and dependencies are all equal. The only differences are non-stage generated files: `AREA_MODEL_MANIFEST` (672) and top-level generation logs (6), plus the expected volatile run metadata (`preparation-run.json`, `prepared-database.json` timestamp, 13 receipt timing fields).

## Nitro inspection failure evidence (contexts 02262, 02263, 02266, 02267)

**Failure path in code (head `6e984b0`):** `src/DqixDesktop/Preparation/CandidateNitro.cs`:
- `ReadInfoBatch` runs the pinned `apicula info` converter. It writes stderr/stdout to `TEXTURE_CANDIDATES\logs\<id>_part<N>.txt`, sanitizing the build root. If exit code is non-zero or stderr contains `[ERROR]`, line 337 throws `InvalidDataException("Nitro metadata errors; see logs\\<id>.txt")`.
- The context-level catch at lines 233-238 rethrows `NitroTimeoutException` (a timeout stops the candidates stage; no timeout review row is written and no context is dropped). Other exceptions, including the metadata error here, are recorded as review rows for every record in that context: `Context inspection failed: <message>` (`CandidateNitro.cs:202` and lines 233-238).
- Each failed context is **explicitly recorded in `review.csv`**, counted in `summary.json` `ReviewItems` and in the candidates stage log line. The failed inspection is refused with a recorded reason; it does not silently remove rows or lower the candidate count without a refusal record.

**Observed in relocated A and fresh B:**

| Evidence | Relocated A | Fresh B |
|---|---|---|
| `review.csv` rows with `Context inspection failed: Nitro metadata errors; see logs\context0226X_part1.txt` | 4 (lines 952-955) | 4 (lines 952-955) |
| Contexts with `[ERROR] error on model ...: unknown render command opcode: 0x48` | 02262 `z038a`, 02263 `z038a_f`, 02266 `z038c`, 02267 `z038c_f` at line 30 of each `logs\context0226X_part1.txt` | same 4 contexts and model names at line 30 |
| `NitroContexts` inspected (`summary.json`, log) | 3,216 of 3,216 | 3,216 of 3,216 |
| `CandidateOccurrences` / `candidates.csv` rows | 21,171 / 21,171 | 21,171 / 21,171 |
| `Images` / PNG files | 21,127 / 21,127 | 21,127 / 21,127 |
| `ReviewItems` / `review.csv` rows | 12,520 / 12,520 | 12,520 / 12,520 |
| `Context inspection failed` rows (any cause) | 11,162 | 11,162 |
| Timeout review rows | 0 | 0 |

The four failed contexts each contain one source record. They are recorded once each in `review.csv` (refusal rows) and the corresponding `logs\context02262_part1.txt`, `context02263_part1.txt`, `context02266_part1.txt`, `context02267_part1.txt` hold the apicula error line. The other 11,158 `Context inspection failed` rows are other recorded inspection failures (for example non-ASCII Nitro names and non-NMD/BTX decoded inputs); all are explicit review rows, not silent drops. No `Nitro metadata inspection timed out` text exists in either `review.csv`.

## Coverage, provenance and limits

- **Measured at `6e984b0`:** run A fresh (15:56Z-17:42Z), relocation reuse, run B fresh, receipt compare, store full rehash (all 4 stages, 105,687 objects per side), whole-tree compare (260,791 files per side), Nitro counts. All commands used the same Release DLL SHA-256, ROM hash and preparation settings.
- **Prior evidence at other heads (quoted for context only, not mixed):** quiet-PC full baseline/clean on `3923e2ed` (baseline 6,046.193 s, clean 6,489 s wall) found two candidates defects (log batch split and absolute path in candidate store `Fields.Outcome`); those were fixed on `e6948df` and merged as `6e984b0`. Candidate-stage reruns at `6e984b0` on `real-3923e2e/ws-baseline` and `ws-clean` produced equal candidate receipts (23,560 files), equal stores (1,997 records, 9,563 objects), equal log parts 01911 = 22 and 01912 = 21. This validation is the first full two-clean-run equivalence at `6e984b0`.
- **Limits:** pre-move bytes of `AREA_MODEL_MANIFEST` were not saved; its rewrite is proven by mtime inside the reuse run and by the new relocated path in current content. `vtool store` and `vtool tree` used the scratch tool built against the Release DLL; both outputs are saved. Store records and object hashes cover `.prepared-resources`; tree compare covers the whole build folder including non-stage files.
- **Not run:** no real-checkpoint PowerShell parity suites were run in this turn (`Test-Dqix2D.ps1`, `Test-DqixTextureCandidates.ps1`, `Test-DqixCheckpointStage.ps1`); they need prepared-workspace harness conditions and are outside this directive. No code fix was made and no fix branch was merged. No full clean-room gate (`Test-DqixCleanRoom.ps1`) was run; the ROM-free gate result is below.
- **ROM-free gate (first run):** PASS on the `6e984b0` worktree with these docs present (uncommitted at gate start): exit 0, 144 suites, 14 skip reports from 12 suites, wall 1,128 s (start 2026-12-19T19:47:20Z, end 2026-12-19T20:06:08Z). The gate ran while the store rehash and whole-tree compare were also running, so its 1,128 s is not a quiet timing. `logs/gate-romfree.log` and `.meta`.
- **ROM-free gate (post-commit run on `f983801`, docs-only commit, same code as `6e984b0`):** PASS alone on the PC: exit 0, 144 suites, 14 skip reports from 12 suites, wall 446 s (start 2026-12-19T20:23:44Z, end 2026-12-19T20:31:10Z). Logs: `logs/gate-romfree-final.log` and `.meta`.
- **Reproduction:** `reproduction-instructions.md` in this folder. Logs and comparison outputs: `logs/` in this folder and the validation root's `logs/`.
- **v0.8 tag/exe:** not touched.

## Acceptance criteria check

| Criterion | Status | Evidence |
|---|---|---|
| Same ROM, application revision, configuration and preparation settings; two sequential clean full preparations at one head, alone on quiet PC, never concurrent | MET | Runs table; A and B both `6e984b0`, same ROM/DLL/preparation settings; load logs; run times do not overlap |
| Compare resource inventories/candidate counts, stage manifests/receipts, resource identities/hashes, dependencies, metadata/indexes, persistent generated files | MET | Receipt compare 13/13 EQUAL (154,391 files/side); store rehash 4/4 EQUAL (45,364 records, 105,687 objects/side); tree compare 260,791 files/side; candidate counts and Nitro rows; `clean-build-differences.csv` |
| Confirm relocation does not introduce differences in persistent outputs; show reuse and equality | **NOT FULLY MET** | All 13 stages verified/reused, 0 regenerated; receipts/identity/database/stores equal. But `AREA_MODEL_MANIFEST` (672 persistent metadata files) is rewritten at the new path/time (DEF-REPRO-1), and its pre-move bytes were not saved |
| Nitro inspection failure cannot silently remove resources; known deterministic contexts 02262/02263/02266/02267 with `unknown render command opcode: 0x48`; refusal recorded and count explicit | MET | 4 contexts, 4 `Nitro metadata errors` rows, 11,162 `Context inspection failed` rows, 0 timeout rows, 3,216 contexts and 21,171 candidate rows in both A and B; `[ERROR]` at line 30 of each context log; timeout rethrow code |
| Deliverables exact names + reproduction instructions + logs | MET | This file, `clean-build-differences.csv`, `preparation-run-results.csv`, `reproduction-instructions.md`, `logs/` |
| Record exact head for every measurement; never claim coverage not obtained | MET | Every measurement labelled `6e984b0`; prior heads labelled separately; limits and not-run items listed |
| Do not modify caching architecture; record defect and ask before fixing; do not touch v0.8 | MET | No product edits, no fix merge; defects recorded below for Jay; v0.8 untouched |
| Commit docs/CSVs to `release/v1.0-integration`, push `origin` and `gitlab-dqix`, ROM-free gate green | MET | Docs and CSVs committed on `release/v1.0-integration`; pushed to both remotes; ROM-free gate PASS (exit 0, 144 suites, 14 skip reports from 12 suites; see gate evidence above and `logs/gate-romfree.log`) |

## Defects (recorded, not fixed; ask Jay before any fix)

### DEF-REPRO-1: `AREA_MODEL_MANIFEST` is path-dependent and is rebuilt on workspace relocation

- **Observed at `6e984b0`:** fresh A and fresh B differ in all 672 files of `AREA_MODEL_MANIFEST` (669 `areas/*.json`, top manifest, source stamp, summary). 670 files equal after replacing only the workspace folder name; `source.json` and `summary.json` also carry `BuiltAtUtc` and derived hashes. After moving `ws-a` to `ws-a-relocated-longer-name`, the reuse run at 17:43:12Z-17:50:49Z rewrote this directory (mtime 17:50:27Z-17:50:48Z) with the new absolute path and `BuiltAtUtc` 17:50:48Z, although all 13 stages were verified and reused.
- **Cause:** `DqixAreaModelManifestBuilder.Ensure` is called after the stage loop on every preparation (`src/DqixDesktop/Preparation/PrepareService.cs:133`; also `StartupService.cs:138`). `ExistingMatches` compares the stored absolute `MapRoot` (`DqixAreaModelManifest.cs:640`) with the current absolute map root, so a path change invalidates the existing manifest; rebuild writes absolute `MapRoot` and area paths (lines 874, 901) and `BuiltAtUtc` (line 885). The directory is outside every stage receipt and outside `.prepared-resources`, so receipt/store comparisons do not see it.
- **Impact:** two clean builds at different paths do not produce byte-identical build folders, and relocation changes persistent generated metadata and its derived hashes. Stage resource outputs and stores are unaffected. This defect is not fixed and no merge is made.
- **Proposed fix for review:** make the area manifest cache key and output path-independent (workspace-relative paths in all fields; compare relative snapshot names/sizes/hashes; omit or isolate `BuiltAtUtc` from deterministic output), and decide whether a relocated build should reuse an unchanged manifest. Do not change caching behavior until Jay approves.

### DEF-REPRO-2: top-level `*-generation.log` files contain absolute workspace paths and random staging IDs

- **Observed at `6e984b0`:** six of the twelve top-level build-folder logs (`2d`, `candidates`, `checkpoint`, `context`, `library`, `maps`) differ between A and B only by the absolute workspace path (`ws-a` original path in A after relocation; `ws-b-fresh-clean` in B) and a random 32-hex staging directory ID. After masking those two items all six logs are byte-equal. Reuse did not rewrite these logs.
- **Classification:** path-dependent diagnostic-log defect; these logs are outside stage receipts and outside persistent output (not resource outputs and not cache inputs).
- **Proposed fix for review:** sanitize the build root and staging IDs when writing the generation logs, or move them to a declared diagnostic location excluded from deterministic output. Not fixed; no merge.

### Explained non-defect differences

`stage-*.json` timing fields, `preparation-run.json` timing/status/path, `prepared-database.json` `CreatedUtc` and the 6 unchanged generation logs are expected volatile run metadata or equal files; they are classified in `clean-build-differences.csv`.
