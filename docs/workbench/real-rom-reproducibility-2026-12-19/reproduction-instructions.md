# Reproduction instructions: real-ROM reproducibility on `6e984b0`

These steps reproduce the measurements in this folder. Run one full preparation at a time, on a quiet PC, and pass `-NoOpen`.

## Inputs and head

- Canonical head (`release/v1.0-integration`): `6e984b0` (merge of `work/candidates-path-fixes`).
- Source root used by the app: `C:/Users/johnn/Desktop/dqix-wt/master` at `6e984b0` (clean worktree).
- Release app folder: `src/DqixDesktop/bin/Release/net10.0-windows/win-x64` in that worktree.
- App DLL used by every run: `DQIXAssetExplorer.dll`, SHA-256 `d744c30490eb2d41e5d8cd0a242be99d33bab60c4decf789f7b90a87f8188a07`.
- ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (USA `YDQE`).
- Preparation version string written to identity files by this build: `0.8.0+uncommitted.6a15b731271ea429757df43d645cf1d3ac1bdd56`. It is identical in every identity file compared here.
- Validation root: `C:/Users/johnn/Desktop/v1-acceptance/agent1-real-rom-2026-12-19/repro-6e984b0`.

## 1. Quiet-PC check and run A (fresh clean preparation)

The `-Workspace` folder must already exist (an empty folder is enough).

1. Create empty folders `ws-a` and `logs` under the validation root.
2. Check PC load with the quiet-PC probe. It records 4 s CPU deltas and running processes. Only idle desktop apps may be present; no preparation, build, gate or other heavy job. Save to `logs/load-clean-a-before.txt`.
3. From the Release app folder, run:

```powershell
.\DQIXAssetExplorer.exe -Prepare "C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds" `
  -Workspace "C:\Users\johnn\Desktop\v1-acceptance\agent1-real-rom-2026-12-19\repro-6e984b0\ws-a" `
  -SourceRoot "C:/Users/johnn/Desktop/dqix-wt/master" -NoOpen
```

4. Record the log, wall time and exit code (`logs/clean-a.log`, `logs/clean-a.log.meta`). Wait until the process ends and `preparation-run.json` has `Complete: true` and no `INCOMPLETE.txt` remains.
5. Copy the build's `stage-*.json`, `preparation-identity.json`, `prepared-database.json` and `preparation-run.json` to `logs/pre-relocation/`, and record the store manifest/index SHA-256 values.

## 2. Relocation check

1. Save the load check (`logs/load-relocated-before.txt`).
2. Rename the workspace folder to a different, longer path at the same drive: `ws-a` -> `ws-a-relocated-longer-name`.
3. From the Release app folder, run the same command with `-Workspace` set to the relocated folder and `-NoOpen`.
4. Confirm every stage logs `verified - Reused: ...`, zero stages are `executed`, and the log has no `resource store: ... processed` line. Confirm `stage-*.json`, `preparation-identity.json` and `prepared-database.json` are byte-equal to the pre-relocation copies, and the eight store manifest/index SHA-256 values are unchanged.
5. `preparation-run.json` is expected to change because it stores run timing and the workspace path.

## 3. Run B (second fresh clean preparation at a different path length)

1. Create empty folder `ws-b-fresh-clean` under the validation root.
2. Save the quiet-PC load check to `logs/load-clean-b-before.txt`.
3. Run from the Release app folder:

```powershell
.\DQIXAssetExplorer.exe -Prepare "C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds" `
  -Workspace "C:\Users\johnn\Desktop\v1-acceptance\agent1-real-rom-2026-12-19\repro-6e984b0\ws-b-fresh-clean" `
  -SourceRoot "C:/Users/johnn/Desktop/dqix-wt/master" -NoOpen
```

4. Record `logs/clean-b.log`, `logs/clean-b.log.meta`, stage times and `preparation-run.json`.

## 4. Comparisons (relocated A vs fresh B)

All commands use the build folders `...\b-251d452f2153` of `ws-a-relocated-longer-name` and `ws-b-fresh-clean`.

1. **Stage receipts:** compare `StageKey`, dependency path/SHA-256 set, and every output path/SHA-256/bytes with the receipt compare script. Output: `logs/compare-receipts-ab.txt`.
2. **Resource stores:** run the `vtool store` comparison on the two `.prepared-resources` folders (not on the build folder itself) over `2d,candidates,library,textures`. It loads every record, compares record text (identity, kind, source, chain, content hash, bytes, versions, status, reason, dependencies, artifacts, fields), manifest SHA-256, index SHA-256, and re-hashes every object file. Output: `logs/compare-store-ab.txt`. Confirm `STORE_COMPARE_COMPLETE stages=4 failures=0`.
3. **Tree:** run the `vtool tree` comparison over the whole build folder. Output: `logs/compare-tree-ab.txt`. It compares every file, including non-stage files. For `6e984b0` the expected differences are: 13 stage receipts (timing fields only), `preparation-run.json`, `prepared-database.json` (`CreatedUtc` only), 6 top-level `*-generation.log` files (workspace path and random staging ID), and 672 `AREA_MODEL_MANIFEST` files (absolute workspace paths plus timestamp and derived hashes). Any other difference is a new finding. Normalize by masking those items and verify equality per class; record all classes in `clean-build-differences.csv`.
4. **Cell-level comparison of receipts and indexes:** record equal file counts, dependency counts, store record/object counts, manifest/index hashes, candidate summary counts, review and refusal counts.
5. **Nitro failure counts:** in both workspaces count `review.csv` rows by reason and open the four `logs/context0226X_part1.txt` files. This validation found 4 `Nitro metadata errors` rows, 11,162 `Context inspection failed` rows (any cause) and 0 timeout rows in both.

## 5. Nitro inspection failure evidence

In each workspace build folder:

- Count rows in `TEXTURE_CANDIDATES\review.csv` with `Context inspection failed: Nitro metadata errors` (4 in each workspace, lines 952-955).
- Count all `Context inspection failed` rows (11,162 in each) and rows with `timed out` (0 in each).
- Inspect `TEXTURE_CANDIDATES\logs\context02262_part1.txt`, `context02263_part1.txt`, `context02266_part1.txt`, `context02267_part1.txt` for `[ERROR]` lines (line 30 in each: `unknown render command opcode: 0x48` for models `z038a`, `z038a_f`, `z038c`, `z038c_f`).
- Read `TEXTURE_CANDIDATES\summary.json` (`NitroContexts`, `CandidateOccurrences`, `Images`, `ReviewItems`), `candidates-generation.log` and the candidates stage log line. Expected: 3,216 contexts, 21,171 candidate rows, 21,127 images, 12,520 review rows.
- Do not edit any workspace output.

## 6. ROM-free gate

From the worktree at `6e984b0` with the docs present:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1
```

Expected result: exit 0, `PASS: all 144 ROM-free readiness suites with 14 skip report(s)`. A skip is not a pass; the skipped suites are listed in `logs/gate-romfree.log`.
