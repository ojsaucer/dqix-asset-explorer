# Real-ROM validation: timed fresh rebuild and interruption prefix (2026-12-21)

Canonical head: `a40158a4fadf612b2c2fa5657564a7aba4c53744` (`release/v1.0-integration`, `origin` and `gitlab-dqix`). The code tree is the same as `3420903`; `git diff 3420903 a40158a` changes only docs, logs, tests and the test registry. Defect 4 fix `6033c83` is in this ancestry.

- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (read only, untouched).
- `ws-real` was not changed or used.
- App build: existing Release win-x64 build from `3420903` at `C:\Users\johnn\Desktop\dqix-wt\incremental-invalidation\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.exe`. No new exe was built. Exe SHA-256 `fb1c75ab5656250fe99d981dc03016d67b744eea4fda52c73279dc6f927d8e51`; DLL SHA-256 `2fda048a1e4289987c4d2bb89ae14748b6fbd52a425a11de8929e9f6bbbcc33f`.
- Source root: `C:\Users\johnn\Desktop\dqix-wt\master` at `a40158a` (clean).
- Validation root: `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-21\`.
- Logs: `docs/workbench/database-integrity-2026-12-19/logs/real-rom-2026-12-21-*` and `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-21\logs\`.
- Only one full preparation ran at a time. An older idle viewer window (`C:\ci\artifacts\DQIXAssetExplorer-273cf233f129\DQIXAssetExplorer.exe`, PID 22036, about 3% of one core) was open at the start and was gone before the run ended; it was not a preparation and was not touched.

## 1. Timed fresh full rebuild

Workspace: `J:\dqix-agent3-2026-12-21\fresh\ws` (new, empty; build `a5bbe96f69256d97\b-251d452f2153`). Command: `DQIXAssetExplorer.exe -Prepare <rom> -Workspace <ws> -SourceRoot C:\Users\johnn\Desktop\dqix-wt\master -NoOpen`.

- Start 2026-12-21T19:13:33Z, end 2026-12-21T20:28:27Z, wall **4,494.0 s (74 min 54 s)**; `preparation-run.json` `TotalMilliseconds` 4,492,287, `Complete: true`; `PERF|load.prep_rom|4492446`.
- All 13 stages `executed`; no reuse. Store lines: `Textures resource store: 7481 processed, 0 reused`; `2d resource store: 14844 processed, 0 reused`; `Candidates resource store: 1997 processed, 0 reused`; `Library resource store: 21042 processed, 0 reused` (45,364 resources, 0 reused).
- DataFingerprint `4ea706b318720f5981d3b730dff5640d60145c3c6535ae3e328664a4728252bb`; ApplicationFingerprint `9e01ab487b27ba9497b7b4b8ce8e356fecb1fbbd6974828b312a19da2397582a`; PreparationVersion `0.8.0+3420903b...`. Build directory has 13 `stage-*.json` receipts, `checkpoint\viewer-checkpoint.json`, `prepared-workspace.json`; no `INCOMPLETE.txt`.
- Output lines: `TEXTURE_EXPORT: 77359 inspected, 7152 archives extracted, 570 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`; `DQIX 2D: finished 79365 files, 11326 PNGs, 0 failed, 77765 unresolved (including 20220 upstream and 139 metadata skips); Complete=false`; `DQIX candidates: 21171 rows, 12520 review, 21127 images`; `Wrote checkpoint: ... (assets=16026, occurrences=21042)`; `Universal inventory: 104031 entries, 8191 parsed containers, schema 1, sha256 ab4dd40e4c4405748c48c24ccfacb5984f2221f1d8dbf71173bb7b161d85cce2`; `Area model manifest: Built area manifest for 669 areas (661 supported, 8 blocked) in 14.9s.`; `Activated build b-251d452f2153`; `Complete: True`.
- The wrapper did not record the process exit code (`exit=` empty in `fresh-prepare.exit`), so exit 0 is not claimed from the wrapper. The run log ends with `Complete: True`, the run record says `Complete: true`, and `-Repair` on this workspace reported `current`/`none`, exit 0.
- Slow-run note: this fresh run is much slower than the earlier `3420903` baseline (wall 2,238 s; textures 1,063.5 s; 2d 381.4 s; recovery 8.5 s; library 469.6 s; inventory 17.0 s) and slower than run 5 on `ws-real` (wall 2,832 s). No stage error occurred.
- Attribution of the slow fresh run (plain statement, no product change made):
  - **Environment factors present:** an older idle viewer process (`C:\ci\artifacts\DQIXAssetExplorer-273cf233f129\DQIXAssetExplorer.exe`, PID 22036, about 3% of one core and about 1 GB RAM) was open at the start and gone before the end; `J:` had about 40 GB free (98% used at the start) versus 104 GB free for the earlier `3420903` baseline; this turn's PC was also shared with the desktop GUI agent, which may run ROM-free suites (no specific contention was measured).
  - **What the environment can plausibly explain:** some I/O and CPU slowdown from a nearly full `J:` and a small background process. The idle viewer's 3% of one core cannot by itself explain a 2.2x wall increase, and no lock or process contention was measured.
  - **What is unexplained:** the size and stage pattern of the excess. Compared with the baseline, textures is +936 s, 2d +562 s, recovery +364 s, library +166 s, inventory +54 s, candidates +124 s. The 372.1 s recovery stage versus 11.0 s on the resume (same code and workspace size) is not explained by the recorded factors. The resume run of the same day is much closer to baseline (textures 1,553.0 s, 2d 486.6 s, recovery 11.0 s, library 512.3 s, inventory 50.0 s), so the fresh-run excess is at least partly run-to-run/machine variability that these records do not isolate. This is recorded as a measurement observation only; no product code was tuned or changed.

### Timing table

CSV: `docs/workbench/database-integrity-2026-12-19/preparation-stage-timings-2026-12-21.csv`.

| Stage | Fresh 2026-12-21 s | Interruption-1 resume 2026-12-21 s | Run 5 `ws-real` s | Baseline `3420903` s |
|---|---:|---:|---:|---:|
| extraction | 22.8 | verified reused (0) | reused | 17.3 |
| fonts | 10.4 | verified reused (0) | reused | 7.2 |
| symbols | 2.9 | verified reused (0) | reused | 2.2 |
| textures | 1,999.6 | 1,553.0 (redone) | 2,626.5 | 1,063.5 |
| 2d | 943.3 | 486.6 | 782.3 | 381.4 |
| maps | 7.1 | 1.3 | 2.2 | 0.8 |
| recovery | 372.1 | 11.0 | 11.0 | 8.5 |
| candidates | 346.6 | 266.1 | 409.0 | 222.9 |
| context | 2.0 | 1.7 | 1.8 | 1.4 |
| metadata | 19.5 | 8.4 | 9.2 | 7.6 |
| library | 635.9 | 512.3 | 790.2 | 469.6 |
| checkpoint | 38.8 | 29.6 | 42.9 | 25.3 |
| inventory | 71.0 | 50.0 | 18.7 | 17.0 |
| **Wall total** | **4,494.0** | **2,937.0** | **2,832** | **2,238** |

## 2. Planned interruption run 1 — stopped after 3 stages, in textures (resumed and completed)

Workspace: `J:\dqix-agent3-2026-12-21\interrupt\ws` (own new empty workspace; build `a5bbe96f69256d97\b-251d452f2153`). Same exe and command.

- Start 2026-12-21T20:30:20Z. Completed `extraction (24.5s)`, `fonts (8.5s)`, `symbols (2.6s)`. Three stage receipts exist: `stage-extraction.json`, `stage-fonts.json`, `stage-symbols.json`.
- `textures` started: `Transaction f9cd49e96469 opened for stage textures (direct)`; journal `StartedUtc` 2026-12-21T20:31:02.1624230Z; log printed `Inspecting 7481 source files. Originals will not be changed.`.
- Killed with `Stop-Process -Id 4288 -Force` at 2026-12-21T20:33:14.51Z, 132.3 s into textures (about 174 s after start). The test monitor script did not fire its automatic stop; the manual kill produced the same interrupted state. Kill record: `logs\interrupt-prefix.kill.txt`.
- State left, as expected for an interrupted direct stage: `preparation-transaction.json` (`Stage: textures`, `Directory: TEXTURE_EXPORT`, `Mode: direct`, `TransactionId: f9cd49e964694d8fbdbebda45c43930c`, `HadPrevious: false`), `.textures.partial`, `INCOMPLETE.txt`, `TEXTURE_EXPORT` with empty `assets`, `logs`, `textures` folders, and no `stage-textures.json`.
- **Resume (2026-12-21T20:39:25Z to 2026-12-21T21:28:22Z, wall 2,937.0 s, `PERF|load.prep_rom|2935679`, run record `TotalMilliseconds` 2,935,587, exit 0, `Complete: True`):**
  - Recovery line: `Recovered the interrupted textures attempt: dropped-unfinished - The unfinished attempt was dropped; it had no earlier output, so the stage has none.` Recovery record `recovery-f9cd49e964694d8fbdbebda45c43930c.json`: `TransactionId f9cd49e964694d8fbdbebda45c43930c`, `Stage textures`, `Action dropped-unfinished`, `RecoveredUtc 2026-12-21T20:39:28.5130444Z`. The old journal, `.textures.partial` marker and transaction are gone.
  - Reused and verified (0 ms in the run record): extraction `388ec81341f34608` (7,521 files hashed again), fonts `12c679ae96e6d9b8` (540), symbols `725fa4c34a463e39` (120). They were not redone.
  - Redone/executed: textures `1553.0 s` (`7481 processed, 0 reused`; new transaction `a631bddcc569`), 2d `486.6 s` (`14844 processed, 0 reused`), maps `1.3 s`, recovery `11.0 s`, candidates `266.1 s` (`1997 processed, 0 reused`), context `1.7 s`, metadata `8.4 s`, library `512.3 s` (`21042 processed, 0 reused`), checkpoint `29.6 s` (`16026 assets, 21042 occurrences, 6 manifests`), inventory `50.0 s` (`104031 entries, 8191 parsed containers`).
  - Final lines: `Activated build b-251d452f2153`, `Data fingerprint: 4ea706b318720f5981d3b730dff5640d60145c3c6535ae3e328664a4728252bb` (same as the fresh run), `Complete: True`. All 13 `stage-*.json` receipts exist; `INCOMPLETE.txt` is gone; no partial marker or transaction journal remains. Log `real-rom-2026-12-21-interrupt-resume.log`, run record copy `evidence\interrupt-resume-preparation-run.json`, recovery record copy `evidence\interrupt-resume-recovery-f9cd49e96469.json`.
  - This run was faster than the fresh run: textures 1,553.0 s versus 1,999.6 s, 2d 486.6 s versus 943.3 s, recovery 11.0 s versus 372.1 s, inventory 50.0 s versus 71.0 s.

## 2b. Planned interruption run 2 — stopped in 2d (resumed and completed)

Workspace: `J:\dqix-agent3-2026-12-21\interrupt2\ws` (own new empty workspace; build `a5bbe96f69256d97\b-251d452f2153`). Same exe (`fb1c75ab...`), same command.

- **Prefix run:** start 2026-12-21T21:30:01.858Z. Completed `extraction (21.4s)`, `fonts (9.1s)`, `symbols (2.3s)`, `textures (1572.5s)`. Four stage receipts existed before `2d`. `2d` started as transaction `61af1ed89fca4341898893ffd059ac6c` at 21:56:52.328Z (`Mode: staged`, staging `.2d.staging-c24936d2eb1a404a8443c6e8eea10c5c`). The test monitor killed PID 12804 at 2026-12-21T21:57:38.048Z, **45.4 s into 2d** (wall 1,656,293 ms, exit -1). State left: `.2d.partial`, staging folder, `preparation-transaction.json` for stage `2d`, `INCOMPLETE.txt`, no `stage-2d.json`. Kill record `real-rom-2026-12-21-interrupt2-prefix.kill.txt`.
- **Resume:** start 2026-12-21T21:58:28.6248610Z, end 2026-12-21T22:34:06.6519921Z, wall 2138030 ms (2,138.0 s), exit 0, `Complete: True`, `PERF|load.prep_rom|2136311`, run record `TotalMilliseconds` 2,136,265.
  - Recovery line: `Recovered the interrupted 2d attempt: dropped-unfinished - The unfinished attempt was dropped; it had no earlier output, so the stage has none.` Recovery record `recovery-61af1ed89fca4341898893ffd059ac6c.json`: `TransactionId 61af1ed89fca4341898893ffd059ac6c`, `Stage 2d`, `Action dropped-unfinished`, `RecoveredUtc 2026-12-21T21:58:31.9298160Z`. Old staging folder, journal and partial marker are gone.
  - Reused and verified (0 ms in the run record): extraction `388ec81341f34608`, fonts `12c679ae96e6d9b8`, symbols `725fa4c34a463e39`, textures `42625990739c23c0`. None of these ran again.
  - Executed after the interruption: 2d `552.8 s` (new transaction `0a2ee6cedc17`), maps `5.9 s`, recovery `429.9 s`, candidates `477.6 s`, context `2.0 s`, metadata `18.4 s`, library `529.5 s`, checkpoint `34.2 s`, inventory `57.1 s`.
  - Final lines: ``Activated build b-251d452f2153`, `Data fingerprint: 4ea706b318720f5981d3b730dff5640d60145c3c6535ae3e328664a4728252bb` (same as fresh run), `Complete: True`.`. All 13 `stage-*.json` receipts exist; `INCOMPLETE.txt` is gone; no partial marker or transaction journal remains. Logs `real-rom-2026-12-21-interrupt2-prefix.log`, `real-rom-2026-12-21-interrupt2-resume.log`.
- Note: `recovery` again took much longer than its baseline value (429.9 s versus 11.0 s on resume 1 and 8.5 s in the baseline), while 2d and the small stages were fast. This supports the recorded run-to-run stage variability; no product change was made.

## 3. Recovery behaviour recheck on the merged head (short checks)

ROM-free suites with the existing `3420903` win-x64 DLL:
- `Test-DqixPreparationRecovery.ps1 -App <DLL>`: PASS, exit 0, 25 checks (includes truncated receipt redo: `PASS: a truncated receipt makes the stage redo instead of reuse`, fresh executed receipt, inventory output byte-equal). Log `real-rom-2026-12-21-recovery-suite.log`.
- `tests/v1-01/Test-DqixDatabaseRecovery.ps1 -App <DLL>`: PASS, exit 0, 87 checks (interrupted stage recovery, damaged/corrupt receipt redo, repair, move with pointer update, incomplete build refusal). Log `real-rom-2026-12-21-database-recovery-suite.log`.

Real checks on the completed fresh workspace with `dotnet.exe DQIXAssetExplorer.dll -Repair -Workspace ...`:
- **Current:** `Repair state: current`, `Repair action: none`, `Reason: The build is valid; nothing was written.`, exit 0. Log `real-rom-2026-12-21-repair-1-current.log`.
- **Move with relative checkpoint paths:** renamed `J:\dqix-agent3-2026-12-21\fresh\ws` to `ws-moved`; `-Repair -Workspace ...\ws-moved` gave `Repair state: current`, `Repair action: none`, exit 0; renamed back to `ws`. Log `real-rom-2026-12-21-repair-2-moved.log`.
- **Stale absolute path rewrite:** backed up checkpoint and schema-2 pointer (`evidence\repair-check\`); replaced checkpoint fields with stale absolute paths (`...\old-ws\a5bbe96f69256d97\b-251d452f2153` and its `TEXTURE_LIBRARY`) and updated pointer `CheckpointSHA256` from `7e27461e...` to `5b030e18...`. `-Repair` gave `Repair state: relocated`, `Repair action: rewritten`, `Manifests checked: 6`, receipt written (checkpoint SHA after `d65cd19c...`), exit 0. Restored original checkpoint (`7e27461e...`) and pointer (`6dc32753...`) byte for byte; second `-Repair` gave `current`/`none`, exit 0. Logs `real-rom-2026-12-21-repair-3-rewrite.log`, `real-rom-2026-12-21-repair-4-restored.log`.
- Note: `Repair-DqixPreparedWorkspace.ps1 -Workspace` only printed an unapplied plan (`Status: Relocatable`, `Applied: false`, no writes) because it treats relative checkpoint fields as old paths; the exe `-Repair` is the path that correctly reports `current` for relative checkpoint paths. This is pre-existing script/executable behavior, not caused by this run. Log `repair-current.log`.

## Remaining and defects

- Remaining: none for this brief. Both planned interruption runs are complete: interruption 1 stopped in textures (section 2) and interruption 2 stopped in 2d (section 2b).
- Defect note: no product defect; the variable slow recovery stage (11.0 s on resume 1, 429.9 s on resume 2) and the slow fresh run are recorded measurement observations only.
- Defects: no product defect observed in the timed fresh rebuild, the interruption-1 resume, or recovery checks on `a40158a`. Measurement caveats: fresh wall 4,494.0 s is slower than earlier runs; `recovery` 372.1 s versus 11.0 s on the resume; the fresh wrapper did not capture its exit code (the resume wrapper did, exit 0); the first test monitor script did not auto-kill (manual stop used); the second monitor waits on the `.2d.partial` marker.
