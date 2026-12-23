# Real-ROM validation (2026-12-20; full `ws-real` preparation complete)

Canonical head: `82848a152f965d3632ff768aeaf823f0c4bae3cd` (`release/v1.0-integration`, `origin` and `gitlab-dqix`).
Validation root: `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\`.
ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (read only). BIOS was not touched.
App builds from the clean canonical worktree `C:\Users\johnn\Desktop\dqix-wt\master` at `82848a1`:
- `src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll` SHA-256 `30d4504fdcffcc86caa6f0ba373cac63d58e1785da830ea437cdb75b5f7e9155`.
- `src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll` SHA-256 `e75bb31ab3e41c848a68cb29f67d95ff16a2d09a1c93d4499e0b6a9d5a1a02fc`.
- Both Release builds: 0 errors, 12 warnings (win-x64 and non-RID).
One full preparation ran at a time. The Master's `repro-bb6e7c5` and `ws-a*` reproducibility workspaces were not used or moved.

## 1. Test-DqixCheckpointStage.ps1 on a real prepared build copy

Fix for the earlier junction refusal: a clean detached worktree of `82848a1` was made inside the validation root (`repo\`), and a real copy of a real prepared build was placed under `repo\DQIX_DATA\a5bbe96f69256d97\b-251d452f2153\`.
- Source build copy: `agent1-real-rom-2026-12-19\real-3923e2e\ws-clean\a5bbe96f69256d97\b-251d452f2153` (real ROM prepared build; checkpoint relative format). Copied with robocopy `/E /MT:24`; 260,791 of 260,791 files at source and 260,791 at destination; copy exit 0 (`logs/real-rom-copy-prepared-build.log`). No link in the path.
- Command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\repo\Test-DqixCheckpointStage.ps1`.
- Result: FAIL, exit 1. 12 of 18 assertions passed, 1 failed, 5 not reached. Log: `logs/real-rom-Test-DqixCheckpointStage.log`.
- Passed (12): C# stage exits cleanly; C# writes the same checkpoint bytes as the existing real checkpoint; same asset and occurrence counts; same manifests and 2 resource packages; parity leaves no incomplete marker; synthetic build first run executes, writes checkpoint and record, is validated and bound to both packages; second run reuses the verified record; a tampered record redoes the stage; the redone stage restores the recorded output; a broken input fails the stage.
- Failed assertion 13: `the failure names the missing catalog manifest`. The stage refused with exit 2, but the output was the generic refusal sentence, not `Required catalog manifest missing: assets.csv`.
- Cause (pre-existing at canonical `82848a1`, not caused by D1/D2): `CheckpointStage.Run` throws `InvalidDataException("Required catalog manifest missing: " + required)`; `Program.RefusalSentence` maps `InvalidDataException` to `Cannot read <path>. Its contents are not readable as a prepared workspace or checkpoint...`. Reproduced directly with the canonical non-RID DLL on an empty `TEXTURE_LIBRARY`: exit 2 and the generic sentence (`logs/real-rom-probe-missing-manifest.log`). The registry records the last PASS for this suite as 2026-12-10.
- Not reached (5): failed run leaves previous output untouched; failed run leaves no temporary folder; unterminated map index fails; failure names the 268-source OBG check; map refusal leaves previous output untouched.

## 2. Real full preparation — interruptions, recovery and completion

Workspace: `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\ws-real` (build scope `a5bbe96f69256d97`, build `b-251d452f2153`). Command for each run: Release win-x64 `DQIXAssetExplorer.exe -Prepare "C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds" -Workspace "<ws-real>" -SourceRoot "C:\Users\johnn\Desktop\dqix-wt\master" -NoOpen`.

### Run 1 — early stage: extraction (killed)

- Start 2026-12-20T01:18:12Z; killed 2026-12-20T01:18:55Z during extraction. The log reached `Extracted 7500 / 7516 files...`; extraction checks every FAT entry before it writes files, so no output folder was written.
- Kept: `preparation-identity.json`, `INCOMPLETE.txt`, `.preparation.lock`, scope `rom-identity.json`; 5 files in the scope/build area. No stage receipt existed.
- Unfinished state left: `preparation-transaction.json` with `Stage: extraction`, `Directory: UNPACKED`, `Mode: direct`, `HadPrevious: false`, `TransactionId: 747b0e9dc36a45fb9f206c779b550ba4`; marker `.extraction.partial`.
- Evidence: `logs/real-rom-run1-early.log`, `logs/real-rom-run1-early-snapshot.txt`.

### Run 2 — recovery from the early interruption, then stopped at the textures stage

- Start 2026-12-20T01:25:54Z. Recovery line: `Recovered the interrupted extraction attempt: dropped-unfinished - The unfinished attempt was dropped; it had no earlier output, so the stage has none.`
- Extraction redid cleanly: `Completed stage: extraction (141.7s)`; fonts `Completed stage: fonts (62.9s)`; symbols `Completed stage: symbols (32.5s)`. Stage receipts `stage-extraction.json`, `stage-fonts.json`, `stage-symbols.json` exist; recovery record `recovery-747b0e9dc36a45fb9f206c779b550ba4.json` exists.
- Textures started at 2026-12-20T01:29:58Z (direct transaction `71633b0cab8a4dd580faf644bde1cfd8`, stage `textures`, directory `TEXTURE_EXPORT`). It printed `Inspecting 7481 source files. Originals will not be changed.` and stayed in that stage for 52 min 37 s (CPU 1750 s; `TEXTURE_EXPORT\assets`, `logs`, `textures` still empty). No error was logged.
- The run was stopped manually at 2026-12-20T02:22:35Z because the 120-minute turn limit expired; the driver target `Preparing: recovery` was not reached. State left: `.textures.partial`, journal `Stage: textures`, `INCOMPLETE.txt`, TEXTURE_EXPORT folders empty, 3 stage receipts (extraction, fonts, symbols). The next run should recover this direct attempt as `dropped-unfinished`; that was not run.
- Evidence: `logs/real-rom-run2-middle.log` (46 lines; texture progress lines stayed buffered), `logs/real-rom-run2-manual-stop.txt`, `logs/real-rom-run2-middle-snapshot.txt`.
- Not run: middle stage interruption (the planned `Preparing: recovery` kill), late stage interruption (checkpoint), final run to completion, and all stages after textures on this workspace.

### Run 3 — restart to pick up step 1 stage keys (stopped at textures)

- Start 2026-12-20T02:34:23Z (exe built before the `bdef739` rebuild; log `logs/real-rom-run3-resume.log`). Recovery: `Recovered the interrupted textures attempt: dropped-unfinished` for transaction `71633b0cab8a4dd580faf644bde1cfd8`.
- Fonts redid (`Completed stage: fonts (63.5s)`), symbols redid (`Completed stage: symbols (35.4s)`); stage keys changed again after the remaining defect 2/3 work, so the run was stopped at 2026-12-20T02:43:01Z, about 7 minutes into textures, to restart with the final head and build. State left a direct textures transaction `f25c31ba464344eeb1b00cc12871450e`.
- Evidence: `logs/real-rom-run3-resume.log`, validation root `logs/run3-stage-times.txt`, `evidence/run3-restart-stop.txt`.

### Run 4 — restart at `bdef739` (interrupted when the computer went offline during textures)

- Start 2026-12-20T02:46:07Z with the Release win-x64 exe built at `bdef739`. Recovery: `Recovered the interrupted textures attempt: dropped-unfinished` for transaction `f25c31ba464344eeb1b00cc12871450e` (`recovery-f25c31ba464344eeb1b00cc12871450e.json`).
- Extraction reused (stage key `388ec81341f34608`). Fonts stale `cc069be62ac84b5a -> 12c679ae96e6d9b8`: `Completed stage: fonts (48.0s)`. Symbols stale `19b015f9469df434 -> 725fa4c34a463e39`: `Completed stage: symbols (22.6s)`.
- Textures started at 2026-12-20T02:47:47Z (direct transaction `76e1e31e9d8f4daeb8a88bdb3e7e1a20`). It was still in `Inspecting 7481 source files. Originals will not be changed.` at 2026-12-20T03:41:20Z (53 min 33 s, PID 24912, CPU about 1437 s). The computer went offline before 2026-12-20T03:46:02Z; on return the process was gone with no exit file and no `Completed stage: textures` line.
- State left: `.textures.partial`, journal `Stage: textures` transaction `76e1e31e9d8f4daeb8a88bdb3e7e1a20`, `TEXTURE_EXPORT` folders empty, 3 stage receipts (extraction, fonts, symbols), `INCOMPLETE.txt`. Textures had run at least 53 min 33 s and up to about 58 min without finishing, longer than the earlier full clean runs on this machine (textures took 2929.0 s and 2775.5 s in `docs/workbench/real-rom-reproducibility-2026-12-19/logs/clean-a.log` and `clean-b.log`, and 1863–3103 s in `docs/workbench/quiet-pc-validation-2026-12-19.md`). The stage logs progress only after all source resources are processed and committed, so no progress line appeared before the interruption.
- Evidence: `logs/real-rom-run4-prepare-inprogress.log` (27 lines), validation root `logs/run4-prepare.log`, `logs/run4-stage-times.txt`.

### Run 5 — resume after the offline interruption (stages through library finished; checkpoint refused)

- Start 2026-12-20T18:59:22Z (PID 5516) with the same Release win-x64 exe built at `bdef739`. Recovery: `Recovered the interrupted textures attempt: dropped-unfinished` for transaction `76e1e31e9d8f4daeb8a88bdb3e7e1a20` at 2026-12-20T18:59:33Z (`recovery-76e1e31e9d8f4daeb8a88bdb3e7e1a20.json`).
- Extraction reused (stage key `388ec81341f34608`), fonts reused (stage key `12c679ae96e6d9b8`), symbols reused (stage key `725fa4c34a463e39`).
- The run survived the turn boundary. The next turn found it still running `2d` at 2026-12-20T19:54:35Z and polled it to the end. Exact stage lines and wall times:
  - Textures started at 2026-12-20T19:00:02Z (direct transaction `85cae63cbc5a4fee834de09ac8cdf037`). Output: `TEXTURE_EXPORT: 77359 inspected, 7152 archives extracted, 570 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`; `Textures resource store: 7481 processed, 0 reused`. `Completed stage: textures (2626.5s)` at 2026-12-20T19:43:48Z (43 min 46.5 s); receipt `stage-textures.json` exists.
  - 2d: `Transaction 7866b572af2d opened for stage 2d (staged)`; `DQIX 2D: finished 79365 files, 11326 PNGs, 0 failed, 77765 unresolved (including 20220 upstream and 139 metadata skips); Complete=false`; `Completed stage: 2d (782.3s)` at 2026-12-20T19:56:50Z.
  - maps: `DQIX maps: inventorying 268 minimap OBG sources; ...`; `DQIX maps: wrote 268 sources to ...`; `Completed stage: maps (2.2s)` at 2026-12-20T19:56:53Z.
  - recovery: `Wrapper recovery: examined 4658; recovered 0; unresolved 344`; `Completed stage: recovery (11.0s)` at 2026-12-20T19:57:04Z.
  - candidates: `Candidates resource store: 1997 processed, 0 reused`; `DQIX candidates: 21171 rows, 12520 review, 21127 images; ...`; `Completed stage: candidates (409.0s)` at 2026-12-20T20:03:53Z.
  - context: `DQIX context: 21171 rows, 12520 review; ...`; `Completed stage: context (1.8s)` at 2026-12-20T20:03:54Z.
  - metadata: `Completed stage: metadata (9.2s)` at 2026-12-20T20:04:04Z.
  - library: `Library resource store: 21042 processed, 0 reused`; `DQIX library: 16026 assets, 21042 occurrences, 18062 review rows; ...`; `Completed stage: library (790.2s)` at 2026-12-20T20:17:14Z.
  - checkpoint: `Preparing: checkpoint`; `Transaction fa0d182eced8 opened for stage checkpoint (staged)` at 2026-12-20T20:17:14Z; then exit 2 at 2026-12-20T20:18:02Z with stderr `Resource extraction receipt identity differs.` No checkpoint receipt or transaction journal was left; `INCOMPLETE.txt` remains. Cause and workaround are in Defect 4 below.
- Evidence: `logs/real-rom-run5-prepare.log`, `logs/real-rom-run5-checkpoint-refusal.err`, validation root `logs/run5-prepare.log`, `logs/run5-stage-times.txt`, `evidence/real-rom-run5-complete-attempt.log`, `evidence/real-rom-run5-checkpoint-refusal.err`, `evidence/real-rom-run5-complete-attempt.exit`.

### Run 6 — corrupt extraction receipt recovery, from the checkpoint refusal to completion

- Start 2026-12-20T20:21:45Z (PID 4156) with the same Release win-x64 exe built at `bdef739`; exit 0 at 2026-12-20T20:25:28Z (`preparation-run.json` total 222,434 ms). Before this run, `stage-extraction.json` was replaced on purpose with the 32-byte truncated JSON `{"Stage":"extraction","corrupt":` (original SHA-256 `f52a1d45575edfeb93a90c0b4a714f7f65e0e4784085bbab18cb0157b69d895d`; corrupted SHA-256 `f39eb3ff3947f13e20b9e6a7a29fd387af402acc4c90dd09ecc9e9300fa4f024`). The original receipt is kept at validation root `evidence/real-rom-stage-extraction-82848a1.json`.
- Receipt recovery line: `Stage record cannot be read (Expected depth to be zero at the end of the JSON payload. There is an open JSON object or array that should be closed. LineNumber: 0 | BytePositionInLine: 32.); redoing extraction`.
- Extraction redid: `Preparing: extraction`; `Transaction 364c8126b28b opened for stage extraction (direct)`; `Extracted 7516 files.`; `Completed stage: extraction (56.5s)` at 2026-12-20T20:22:45Z.
- Reused stages (all verified, 0 ms in the run record): fonts `12c679ae96e6d9b8` (540 files hashed again), symbols `725fa4c34a463e39` (120), textures `42625990739c23c0` (77036), 2d `37538d886366624c` (13337), maps `7e2e08de90cf0c8d` (2), recovery `a9d403ccda2497c7` (3), candidates `27ddc3a36a265ea8` (23560), context `bb75f6ec1412630c` (3), metadata `0c39641612bf626f` (3), library `c773f20f878e833c` (32263).
- Checkpoint: `Wrote checkpoint: ...\.checkpoint.staging-88bfb04344054addb477dd1d35cbd882\viewer-checkpoint.json (assets=16026, occurrences=21042)`; `Completed stage: checkpoint (42.9s)` at 2026-12-20T20:24:54Z.
- Inventory: `Universal inventory: 104031 entries, 8191 parsed containers, schema 1, sha256 ab4dd40e4c4405748c48c24ccfacb5984f2221f1d8dbf71173bb7b161d85cce2`; `Completed stage: inventory (18.7s)` at 2026-12-20T20:25:12Z.
- Final lines: `Area model manifest: Built area manifest for 669 areas (661 supported, 8 blocked) in 15.8s.`; `Activated build b-251d452f2153 at C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\ws-real\a5bbe96f69256d97\prepared-workspace.json`; `Data fingerprint: ad154d298842eb21675efc305ab35f77da968a99bef3b7e5b86d90b2ab2e45ce`; `Complete: True`; `Run record: ...\preparation-run.json`. Build folder has `checkpoint\viewer-checkpoint.json`, `stage-checkpoint.json` and `stage-inventory.json`; `INCOMPLETE.txt` is gone.
- Evidence: `logs/real-rom-run6-corrupt-extraction.log`, validation root `logs/run6-prepare.log`, `logs/run6-prepare.exit` (`0`).

## 3. Recovery / repair checks on real workspaces

- Repair on the real prepared build copy (`repo\DQIX_DATA`, a real build finished under the older `3923e2e` code): `-Repair -Workspace` exited 1, `Repair state: stale`, `Repair action: refused`, reason `The build's stage record does not match its preparation identity: This build finished under older code: stage key differs: candidates.` No files were rewritten. This shows repair fails closed on a stale real build, but it is not recovery cooking on the new `ws-real` workspace. Log: `logs/real-rom-step3-repair-real-copy.log`.
- Repair on the interrupted `ws-real`: `-Repair -Workspace` exited 1, `Repair state: invalid`, `Repair action: refused`, reason `No prepared checkpoint was found under this data workspace.` No files were rewritten. Log: `logs/real-rom-step3-repair-ws-real.log`.
- Recovery after the early extraction interruption did run and pass (run 2 above: `dropped-unfinished`, clean redo of extraction, fonts and symbols). Recovery of direct textures attempts as `dropped-unfinished` passed after interruptions (runs 3, 4 and 5 for textures).
- **Corrupt stage receipt -> stage redoes: PASS.** Run 6 above. `stage-extraction.json` was replaced with truncated JSON; the next `-Prepare` printed `Stage record cannot be read (...); redoing extraction`, redid extraction in 56.5 s, reused and verified all ten later stages, executed checkpoint (42.9 s) and inventory (18.7 s), activated the build and exited 0 with `Complete: True`.
- **Repair on the completed build: PASS.** `-Repair -Workspace ...\ws-real` exited 0: `Repair state: current`, `Repair action: none`, `Reason: The build is valid; nothing was written.` Log: `logs/real-rom-repair-1-current.log`.
- **Move check with the new relative checkpoint: PASS.** `ws-real` was renamed to `ws-real-moved`; `-Repair -Workspace ...\ws-real-moved` exited 0 with `Repair state: current`, `Repair action: none` because the checkpoint stores relative paths (`DataWorkspace: "."`, `ManifestDirectory: "TEXTURE_LIBRARY"`). A second run gave the same result; `ws-real` was renamed back and `-Repair` reported `current`/`none`. Logs: `logs/real-rom-repair-2-moved.log`, `real-rom-repair-3-moved-current.log`, `real-rom-repair-4-back.log`.
- **Repair rewrite path (relocated stale paths): PASS.** To exercise the rewrite path on the completed real build, the checkpoint and pointer were backed up, the checkpoint's two path fields were set to stale absolute paths (`...\old-ws\a5bbe96f69256d97\b-251d452f2153` and `...\old-ws\...\b-251d452f2153\TEXTURE_LIBRARY`), and the pointer `CheckpointSHA256` was updated to match that edited checkpoint. `-Repair -Workspace ...\ws-real` exited 0: `Repair state: relocated`; `Repair action: rewritten`; `Reason: Two recorded paths now point at this build. Manifests were hashed first; no stage output was touched.`; `Manifests checked: 6`; `Receipt: ...\b-251d452f2153\checkpoint\repair.receipt.json`. Both fields in the checkpoint were rewritten to the current absolute build paths; the receipt records `CheckpointSHA256Before` `627a723b965823d3c2b5c462bd4084f6c8d2655263a8cc89deba3ebd58a58990`, `CheckpointSHA256After` `1e5a005f5e080b86bd86da10d5b9b64732533472a60a89ea55c7e2366ca155b3`, `ManifestsChecked: 6`, `StageOutputsTouched: 0`; the pointer `CheckpointSHA256` became `1e5a005f5e080b86bd86da10d5b9b64732533472a60a89ea55c7e2366ca155b3`; a second `-Repair` run reported `current`/`none`. The original checkpoint and pointer were then restored byte for byte (SHA-256 `46babb8bc5f1d8c1c3c38650142c18404346d49fab2c449dbb0973b228ab84a4` and `c90b44c180b3e5cae271d4486ce02a143ed2772a57a98504ddec4ab166d2c065`), `repair.receipt.json` was removed, and `-Repair` reported `current`/`none`. Logs: `logs/real-rom-repair-5-rewrite.log`, `real-rom-repair-6-after-rewrite.log`, `real-rom-repair-7-restored.log`; receipt and backups under validation root `evidence/repair-check/`. Note: a first synthetic edit attempt produced invalid JSON escapes; `-Repair` refused it with `Repair state: invalid` and `Reason: The prepared checkpoint cannot be read: ...`; that was a setup error and was redone with valid JSON.
- **Not run:** planned middle-stage interruption (`Preparing: recovery` kill) and planned late-stage interruption (checkpoint); preparation completed without those planned kills. Timed fresh full-ROM rebuild from scratch was not run.

## 4. Test-DqixPreparedResourceIntegration.ps1 against the real workspace

Run from the validation-root `repo\` worktree at `82848a1` (AppDirectory `...\repo`; TestRoot `...\integration-test`, fresh). RomRoot was the real workspace UNPACKED folder: `...\ws-real\a5bbe96f69256d97\b-251d452f2153\UNPACKED` (extraction stage complete and verified; 7,516 ROM files). This probe copies only real ROM resource files from RomRoot into a fresh synthetic workspace; it does not need later preparation stages.
- Attempt 1: FAIL, exit 1, at the `fonts` child: `Add-Type : Cannot add type. The type name 'DqixPreparationFiles' already exists` (`logs/real-rom-step4-attempt1-fonts.stderr`). The child ran without `DQIX_COMPILE_CACHE`. With that variable empty, `Initialize-DqixSymbolsHelpers.ps1` compiles helper sources after `DqixFileSafety.ps1` already compiled `DqixPreparationFiles.cs`, and Add-Type rejects the duplicate type. The test does not set the variable itself; it inherits it from the caller. This is an environment prerequisite, not a ROM finding.
- Attempt 2 (same command with `DQIX_COMPILE_CACHE` set to a fresh validation temp folder `C:\Users\johnn\AppData\Local\Temp\dqix-agent3-cache`): FAIL, exit 1, at the `launcher` child. Children `fonts`, `symbols`, `library`, `checkpoint` exited 0. Font package: 539 entries, 537 PNGs, 127 spacing records (`logs/real-rom-step4-attempt2-fonts.stdout`); symbol package: 53 entries, 53 candidate contexts (`logs/real-rom-step4-attempt2-symbols.stdout`). Generated files exist under `integration-test\data` (`FONT_MASK_LIBRARY\manifest.json`, `SYMBOL_LIBRARY_ROM\manifest.json`, `checkpoint\viewer-checkpoint.json`).
- Launcher failure: `Initialize-DqixViewerStartup.ps1` compiles the viewer helpers; `src\DqixDesktop\Shell\MoviesPage.cs(352)` uses `DqixMovieResource`, but `DqixMovieResource.cs` is not in the viewer startup helper list. Error: `The type or namespace name 'DqixMovieResource' could not be found`. The file exists at the repo root and is listed in `CompileAll2.ps1` and `Initialize-DqixSymbolsHelpers.ps1`, but not in `Initialize-DqixViewerStartup.ps1`. It came from commits `7272508` / `0ae02cd` on the movie feature line merged before `82848a1`. This is a pre-existing defect at canonical `82848a1`, not caused by D1/D2. Log: `logs/real-rom-step4-attempt2-launcher.stderr`.
- Not reached: launcher `-ValidateOnly` resource-count check and bundle check, UI child (`-ProbeUI`), symbol override refusal, tampered native font source refusal, and final `PASS` line. The test reported no PASS line and exited 1 (0 of 4 unconditional main checks; the repo worktree has no `release-manifest.json`). Evidence: `logs/real-rom-step4-*`, validation root `evidence\`, generated `integration-test\` (not committed).

## 5. Timed real full-ROM rebuild from scratch

Not run in this validation. No fresh scope was created in that turn; `ws-real` remains the build from runs 1-6. Run 5 measured the full stage chain on that build: textures 2626.5 s, 2d 782.3 s, candidates 409.0 s, library 790.2 s, checkpoint 42.9 s, inventory 18.7 s, and the small stages (maps, recovery, context, metadata, fonts, symbols) each under 65 s.

Follow-up 2026-12-21 on merged head `a40158a`: a timed fresh rebuild in a new empty workspace ran and completed (`Complete: true`, wall 4494.0 s); an interruption in textures (stopped after extraction, fonts and symbols) was resumed and completed (exit 0, wall 2937.0 s); and an interruption in 2d was resumed and completed. See `real-rom-validation-2026-12-21.md` and the timing table `preparation-stage-timings-2026-12-21.csv`.

## 6. ROM-free gate (run after preparation completed)

- Command from `C:\Users\johnn\Desktop\dqix-wt\master`: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File C:\Users\johnn\Desktop\dqix-wt\master\Test-DqixPublicReadiness.ps1`. It ran after the full `ws-real` preparation completed and no product code changed this turn.
- Result: PASS, exit 0. Final line: `PASS: all 145 ROM-free readiness suites with 14 skip report(s). Local-ROM clean-room validation remains a separate mandatory binary release gate.` Timing line: `GATE-END|2026-12-20T13:37:56.4237548-07:00|403227|JAY` (403,227 ms = 6 min 43.2 s). Per `GATE-SUITE` lines: 136 ran, 9 skipped, 0 failed.
- A first launch attempt exited 127 because `-File .\scripts\Test-DqixPublicReadiness.ps1` was passed as `.Test-DqixPublicReadiness.ps1`; rerun with the full path produced the result above. That was a shell quoting error, not a gate failure.
- Evidence: `logs/real-rom-gate-romfree.log`, `logs/real-rom-gate-romfree.err` (empty), `logs/real-rom-gate-romfree.exit` (`0`).

## Not run (with reason)

| Item | Reason |
| --- | --- |
| Middle-stage (recovery) and late-stage (checkpoint) interruption at planned points | Preparation completed without a planned kill at those points: run 5 was left running across the turn boundary and reached checkpoint; run 6 completed after the corrupt-receipt recovery check. |
| Timed real full-ROM rebuild from scratch (fresh scope) | Not run; the existing `ws-real` build was reused and finished. |

## Defects and environment findings (all pre-existing at canonical `82848a1`, none caused by D1/D2)

1. **Missing-manifest refusal loses its detail** - `Test-DqixCheckpointStage.ps1` fails assertion 13 of 18. `CheckpointStage.Run` throws `InvalidDataException` with `Required catalog manifest missing: assets.csv`; `Program.RefusalSentence` turns any `InvalidDataException` (other than two special phrases) into the generic `Cannot read ...` sentence. Direct canonical DLL probe confirms exit 2 with the generic sentence. Fix direction: keep the detail for `InvalidDataException` raised by the preparation stages, or use `FileNotFoundException` with the same message; do not weaken the test.
2. **Viewer startup helper list is missing `DqixMovieResource.cs`** - `Initialize-DqixViewerStartup.ps1` compiles `MoviesPage.cs` without `DqixMovieResource.cs`, so the runtime launcher and `Test-DqixPreparedResourceIntegration.ps1` fail at catalog initialization (`DqixMovieResource` not found). `CompileAll2.ps1` and `Initialize-DqixSymbolsHelpers.ps1` list the file. Fix direction: add it to the viewer startup helper list (and its bound hash list) in a reviewed code change.
3. **Compile-cache prerequisite for font helpers** - Without `DQIX_COMPILE_CACHE`, `Export-DqixFontMasks.ps1` fails with `The type name 'DqixPreparationFiles' already exists` because `Initialize-DqixSymbolsHelpers.ps1` compiles `DqixPreparationFiles.cs` after `DqixFileSafety.ps1` already loaded it. Setting the cache (as the gate does) avoids this; the integration test does not set it itself.
4. **Checkpoint refuses a reused extraction receipt after a whole-code data fingerprint change (found in run 5; fixed 2026-12-20, see below)** - `CheckpointStage.NewResourcePackageBinding` takes `Fingerprint` from the fonts/symbols receipts and `ConfirmResourcePackages` requires the extraction receipt `Fingerprint` to equal it. In `ws-real`, `stage-extraction.json` was written at `82848a1` with `Fingerprint` `7f50431cd17bd2f817ea7b429a59759f05c4529bbb89293aa712d662aef42d04`, while fonts and symbols were redone at `4585a7b` with `Fingerprint` `ad154d298842eb21675efc305ab35f77da968a99bef3b7e5b86d90b2ab2e45ce`. Extraction's stage key (`388ec81341f34608...`) did not change, so preparation correctly reused it; checkpoint then failed with exit 2 and `Resource extraction receipt identity differs.` This is pre-existing at `bdef739` and appears when a build reuses a receipt from before a data-fingerprint change. Workaround used for validation: corrupting `stage-extraction.json` forced a redo of extraction at the current fingerprint (run 6), after which checkpoint passed. Fixed in the Defect 4 fix section below.

## Step 1 fixes (2026-12-20, after the first 120-minute turn)

Commits on `release/v1.0-integration`, pushed to `origin` and `gitlab-dqix`:
- `4585a7b` added `DqixMovieResource.cs` to `Initialize-DqixViewerStartup.ps1` `$helpers` (so it is also in the `$bound` hash list built from `@($helpers)`) and added an AST drift check in `Test-DqixViewerStartup.ps1`: every `CompileAll2.ps1` helper must be in the viewer startup list except `DqixPreparationFiles.cs` (loaded by `DqixFileSafety.ps1`), and the viewer startup list must have no helper absent from `CompileAll2.ps1`. It also made the first refusal-detail attempt and the first symbols-helper attempt.
- `bdef739` fixed refusal detail generally: `Program.RefusalSentence` now keeps an `InvalidDataException` message when it is a real reason (after the special `already holds files` and `Reparse-point` phrases), so `Required catalog manifest missing: assets.csv` and `OBG index must contain 268-source inventory rows.` reach the user. It also fixed the symbols helper without a cache: `Initialize-DqixSymbolsHelpers.ps1` compiles the helper closure to a temporary assembly and loads it, the same shape as the cache path.

Checks after `bdef739`:
- Both Release builds exited 0, 0 errors, 12 warnings each (`logs/real-rom-build-win-x64-bdef739.log`, `logs/real-rom-build-nonrid-bdef739.log`).
- `Test-DqixViewerStartup.ps1`: PASS, 60 assertions (`logs/real-rom-fix-viewer-startup.log`), including the new helper-list drift check.
- `Test-DqixCheckpointStage.ps1` on the real prepared build copy at `repo\` (head `bdef739`, non-RID DLL SHA-256 `8309afd521a3c6228a4134a9606b1663a1e257fd44076882a32a7142e36cb444`): PASS, exit 0, 18 of 18 assertions (`logs/real-rom-Test-DqixCheckpointStage.log`). The earlier attempt at `4585a7b` passed assertion 13 and exposed assertion 16 (generic OBG refusal), which led to the general refusal-detail fix.
- Font mask export without `DQIX_COMPILE_CACHE`: PASS, exit 0, 539 entries, 537 PNGs, 127 spacing records (`logs/real-rom-fix-font-nocache.log`). Defect 3 is fixed.

Measured real-ROM fact to keep (from the first turn, head `82848a1`): in workspace `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\ws-real`, build `a5bbe96f69256d97\b-251d452f2153`, the `textures` stage did not finish in 52 minutes 37 seconds (started 2026-12-20T01:29:58Z, stopped manually at 2026-12-20T02:22:35Z; the stage was still in `Inspecting 7481 source files.`).

## Launcher fixes found while verifying defect 2 (`97fb552`, `eab0e16`, `b66b526`)

Running `Test-DqixPreparedResourceIntegration.ps1` with the compile cache after `bdef739` exposed three more pre-existing viewer launcher faults; all are application/script-only (no preparation stage key changes):
- `97fb552`: the viewer startup helper closure must equal `CompileAll2.ps1` exactly, so `DqixPreparationFiles.cs` also joins `$helpers` and its bound hash list. The drift check now has no exception. The non-cache and failed-cache paths compile to a temporary assembly like the symbols helper.
- `eab0e16`: checkpoints store `DataWorkspace` and `ManifestDirectory` relative to the build folder. `Start-DqixTextureViewer.ps1` and `Initialize-DqixViewerStartup.ps1` now resolve relative values from the checkpoint build folder.
- `b66b526`: bound startup inputs use the resolved path for files under `src/DqixDesktop` (for example `DqixTextureCatalog.cs`), not `PSScriptRoot\name`.

Verification at `b66b526`:
- `Test-DqixViewerStartup.ps1`: PASS, 60 assertions (`logs/real-rom-fix-viewer-startup-b66b526.log`).
- Direct launcher `-ValidateOnly` on the synthetic real-resource workspace: exit 0, `CanonicalAssets 1`, `FontEntries 539`, `SymbolEntries 53` (`logs/real-rom-launcher-direct.log`).
- `Test-DqixPreparedResourceIntegration.ps1` with `DQIX_COMPILE_CACHE`: PASS, exit 0, all five checks (`logs/real-rom-step4-integration-b66b526.log`):
  - Actual packaged launcher validates resource counts.
  - Packaged initializer and actual Fonts/Symbols controls pass (8 actual-control checks).
  - ValidateOnly refuses a conflicting symbol override.
  - Actual launcher fails closed after native font source tampering.
  - `packaged-resource integration; synthetic catalog/ROM identity, real resource bytes.` Evidence path `integration-test-fix4`.

## Defect 4 fix (2026-12-20)

- **Pre-fix reproduction (ROM-free):**
  - New case in `Test-DqixResourcePackages.ps1` (stored extraction receipt with older fingerprint `4…`, matching stage key `1…`, fonts/symbols receipts with current fingerprint `b…` and `UpstreamKeys.extraction = 1…`) failed against the old script at `DqixResourcePackages.ps1:33` with `Resource extraction receipt identity differs.`.
  - New case in `Test-DqixCheckpointStage.ps1` against the pre-fix non-RID DLL (`8309afd521a3c6228a4134a9606b1663a1e257fd44076882a32a7142e36cb444`) failed on the older-fingerprint reuse with `Resource extraction receipt identity differs.`.
- **Narrow fix:** only the extraction identity check in `ConfirmResourcePackages` (`src/DqixDesktop/Preparation/CheckpointStage.cs`) and its script mirror `Confirm-DqixResourcePackages` (`DqixResourcePackages.ps1`) changed; no binding or checkpoint fields were added and checkpoint bytes/parity are unchanged.
  - Extraction receipt schema/stage/ROM and 64-hex fingerprint format, the extraction receipt pin, the ROM hash, the extraction file list, and original hashes against package manifests remain enforced.
  - Fonts and symbols receipts must still match the binding fingerprint, manifest pin, file list, and source hashes.
  - When any of the extraction, fonts, or symbols receipts declares `StageKey` or `UpstreamKeys`, the extraction receipt must declare a valid 64-hex `StageKey`, each package receipt must carry a valid `StageKey` if declared, and both package receipts must name that same valid extraction stage key in `UpstreamKeys.extraction`. A missing, malformed, or changed key refuses with `Resource extraction receipt stage key differs from the resource stages.` (or `...is invalid.`), regardless of fingerprint equality.
  - Receipts without any stage-key fields (legacy/simple fixtures) keep the original exact extraction-fingerprint equality check.
- **Regression tests added:**
  - `Test-DqixResourcePackages.ps1`: older-fingerprint reuse with matching stage keys passes; changed extraction stage key refused with an older fingerprint; changed stage key refused even with equal fingerprints; missing upstream key refused; truncated extraction receipt refused. Result: PASS, 22 checks, exit 0.
  - `Test-DqixCheckpointStage.ps1`: synthetic fixture receipts now carry `StageKey` and `UpstreamKeys.extraction`; added older-fingerprint reuse pass, changed-stage-key refusal (message names the extraction stage key, leaves no staging folder), and truncated `stage-checkpoint.json` redo assertions. Result on the validation `repo` worktree with the fixed test DLL: PASS, exit 0, 26 assertions; real prepared-build parity checkpoint bytes identical.
  - `Test-DqixPreparationRecovery.ps1`: truncated `stage-inventory.json` makes the next run redo inventory, write an executed receipt, and keep inventory output byte for byte. Result: PASS, 25 checks, exit 0.
- **ROM-free / checkpoint suites run this turn (test-only DLL built with `-p:UseAppHost=false`; 0 exe files in its output folder; DLL SHA-256 `57849aed85e138bf96c4d1a37fbb158c0b7f1de44bf5b2de9cbc0c14950192ba`):**
  - `Test-DqixResourcePackages.ps1`: PASS, 22 checks, exit 0.
  - `Test-DqixCheckpointStage.ps1` (real-checkpoint, validation `repo` prepared build): PASS, 26 assertions, exit 0.
  - `Test-DqixRomCheckpoint.ps1`: PASS, 53 checks, exit 0.
  - `Test-DqixViewerCheckpoint.ps1`: PASS, 60 assertions, exit 0.
  - `Test-DqixTransactionPathBudget.ps1`: PASS, 5 checks, exit 0.
  - `Test-DqixPreparationRecovery.ps1` (`DQIX_V1_APP` = test DLL): PASS, 25 checks, exit 0.
  - `Test-DqixPreparationIncremental.ps1`: PASS, 631 checks, exit 0.
  - `Test-DqixBuildIdentity.ps1`: PASS, 4 checks, exit 0.
  - `Test-DqixTestRegistry.ps1`: PASS, 3167 checks (278 scripts, 13 drivers, 145 gate suites, 5 unverified), exit 0.
  - `Test-DqixStageTransaction.ps1`: SKIP, exit 0, `SKIP: the prepared build has only 0 copyable 2D rows.` The prepared copy's `TEXTURE_EXPORT\files.csv` uses relative `UNPACKED\...` paths and the test filters them with `Test-Path` from the repo directory. `tests/v1-01/Test-DqixPreparationTransaction.ps1` (same row filter) and `tests/v1-01/Test-DqixPreparationIdentity.ps1` (runs `dotnet build -c Release -t:Rebuild`, which would build a new exe) were not run.
  - Full 145-suite gate was not run in this turn.
- **Short real-data reuse test on completed `ws-real`:**
  - Backed up the completed state to `evidence\defect4-reuse-backup`; swapped in the saved `82848a1` extraction receipt (`evidence\real-rom-stage-extraction-82848a1.json`, SHA-256 `f52a1d45575edfeb93a90c0b4a714f7f65e0e4784085bbab18cb0157b69d895d`, fingerprint `7f5043…`, stage key `388ec8…`), while fonts and symbols receipts stayed at fingerprint `ad154d…`.
  - Ran `dotnet.exe DQIXAssetExplorer.dll -Prepare <rom> -Workspace <ws-real> -SourceRoot C:\Users\johnn\Desktop\dqix-wt\master -NoOpen` with the test DLL (no exe built/overwritten). A first foreground attempt was cut by the tool's time limit after it had verified extraction through recovery; the workspace was left incomplete with no staging folder, and the background rerun recovered and completed. Run duration 201,044 ms (`PERF|load.prep_rom|201044`; `preparation-run.json` total 200,957 ms), under the 10-minute limit. Log: `logs/real-rom-defect4-reuse.log`.
  - Exact log lines:
    - `Reused completed stage: extraction (stage key 388ec81341f34608)`
    - `Reused completed stage: fonts (stage key 12c679ae96e6d9b8)`
    - `Reused completed stage: symbols (stage key 725fa4c34a463e39)`
    - `Stage checkpoint is stale: its stage key changed (2a694871b95a6f4f -> 90b94779757bbf66); redoing it`
    - `Preparing: checkpoint`
    - `Wrote checkpoint: ...\checkpoint\viewer-checkpoint.json (assets=16026, occurrences=21042)`
    - `Completed stage: checkpoint (47.9s)`
    - `Data fingerprint: cbd933b01a0b09a50d23a05f64b120f1cef32d3abf62088d50697b1cf8c01695`
    - `Complete: True`
    - `PERF|load.prep_rom|201044`
    - `  extraction: verified - Reused: stage key 388ec81341f34608 matched, 7521 file(s) hashed again.`
    - `  checkpoint: executed (47.9 s) - 16026 assets, 21042 occurrences, 6 manifests.`
    - `  inventory: verified - Reused: stage key 42215b3add85901f matched, 2 file(s) hashed again.`
  - Post-run state: extraction receipt SHA-256 unchanged (`f52a1d45…`, fingerprint still `7f5043…`), `INCOMPLETE.txt` absent, no staging folder or transaction journal left, `stage-checkpoint.json` `Mode: executed` with stage key `90b94779757bbf66…`. The new checkpoint's `ResourcePackages.Fingerprint` is `ad154d…` (from fonts/symbols receipts) and `Confirm-DqixResourcePackages` with the fixed script passes on the real checkpoint. Backup of the pre-test completed state remains in `evidence\defect4-reuse-backup`.
  - This run used the pre-existing ROM and completed workspace; no timed fresh rebuild or middle/late-stage interruption runs were started.
