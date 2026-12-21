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
- Slow-run note: this fresh run is much slower than the earlier `3420903` baseline (wall 2,238 s; textures 1,063.5 s; 2d 381.4 s; recovery 8.5 s; library 469.6 s; inventory 17.0 s) and slower than run 5 on `ws-real` (wall 2,832 s). No stage error occurred. `J:` had about 40 GB free at the start (98% used) versus 104 GB free for the earlier baseline; the idle viewer window above was also open for part of this run. These are recorded as measurement conditions, not proven causes.

### Timing table

CSV: `docs/workbench/database-integrity-2026-12-19/preparation-stage-timings-2026-12-21.csv`.

| Stage | Fresh 2026-12-21 s | Run 5 `ws-real` s | Baseline `3420903` s |
|---|---:|---:|---:|
| extraction | 22.8 | reused | 17.3 |
| fonts | 10.4 | reused | 7.2 |
| symbols | 2.9 | reused | 2.2 |
| textures | 1,999.6 | 2,626.5 | 1,063.5 |
| 2d | 943.3 | 782.3 | 381.4 |
| maps | 7.1 | 2.2 | 0.8 |
| recovery | 372.1 | 11.0 | 8.5 |
| candidates | 346.6 | 409.0 | 222.9 |
| context | 2.0 | 1.8 | 1.4 |
| metadata | 19.5 | 9.2 | 7.6 |
| library | 635.9 | 790.2 | 469.6 |
| checkpoint | 38.8 | 42.9 | 25.3 |
| inventory | 71.0 | 18.7 | 17.0 |
| **Wall total** | **4,494.0** | **2,832** | **2,238** |

## 2. Planned interruption run — stopped after 3 stages, in textures (partial; resume not run this turn)

Workspace: `J:\dqix-agent3-2026-12-21\interrupt\ws` (own new empty workspace; build `a5bbe96f69256d97\b-251d452f2153`). Same exe and command.

- Start 2026-12-21T20:30:20Z. Completed `extraction (24.5s)`, `fonts (8.5s)`, `symbols (2.6s)`. Three stage receipts exist: `stage-extraction.json`, `stage-fonts.json`, `stage-symbols.json`.
- `textures` started: `Transaction f9cd49e96469 opened for stage textures (direct)`; journal `StartedUtc` 2026-12-21T20:31:02.1624230Z; log printed `Inspecting 7481 source files. Originals will not be changed.`.
- Killed with `Stop-Process -Id 4288 -Force` at 2026-12-21T20:33:14.51Z, 132.3 s into textures (about 174 s after start). The test monitor script did not fire its automatic stop; the manual kill produced the same interrupted state. Kill record: `logs\interrupt-prefix.kill.txt`.
- State left, as expected for an interrupted direct stage: `preparation-transaction.json` (`Stage: textures`, `Directory: TEXTURE_EXPORT`, `Mode: direct`, `TransactionId: f9cd49e964694d8fbdbebda45c43930c`, `HadPrevious: false`), `.textures.partial`, `INCOMPLETE.txt`, `TEXTURE_EXPORT` with empty `assets`, `logs`, `textures` folders, and no `stage-textures.json`.
- **Not run:** the resume of this workspace. The timed fresh rebuild took 74.9 min of the 120-minute turn, so the resume (about 55–60 min expected) was not started. Next turn: run `dotnet.exe DQIXAssetExplorer.dll -Prepare <rom> -Workspace J:\dqix-agent3-2026-12-21\interrupt\ws -SourceRoot C:\Users\johnn\Desktop\dqix-wt\master -NoOpen`; expect `Recovered the interrupted textures attempt: dropped-unfinished` for transaction `f9cd49e964694d8fbdbebda45c43930c`, extraction/fonts/symbols verified reused, textures redone once, remaining stages executed, `Complete: True`; then record elapsed and rerun/reused sets. A separate interruption at another stage was not run.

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

- Remaining: resume the interrupted workspace (see section 2); then run the remaining recovery checks if more are needed and record per-stage reuse/redo timing for the complete resume. A full interruption run at a second stage was not started.
- Defects: no product defect observed in the timed fresh rebuild or recovery checks on `a40158a`. Measurement caveats: fresh wall 4,494.0 s is slower than earlier runs; `recovery` 372.1 s versus 8.5 s in the `3420903` baseline; wrapper exit code not captured; test monitor script did not auto-kill (manual stop used).
