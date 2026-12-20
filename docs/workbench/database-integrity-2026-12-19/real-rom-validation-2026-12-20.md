# Real-ROM validation (2026-12-20, partial: in progress)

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

## 2. Interrupted real full preparation (partial)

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

### Run 5 — resume after the offline interruption (in progress at the turn limit)

- Start 2026-12-20T18:59:22Z with the same Release win-x64 exe built at `bdef739`. Recovery: `Recovered the interrupted textures attempt: dropped-unfinished` for transaction `76e1e31e9d8f4daeb8a88bdb3e7e1a20` at 2026-12-20T18:59:33Z (`recovery-76e1e31e9d8f4daeb8a88bdb3e7e1a20.json`).
- Extraction reused (stage key `388ec81341f34608`), fonts reused (stage key `12c679ae96e6d9b8`), symbols reused (stage key `725fa4c34a463e39`).
- Textures started at 2026-12-20T19:00:02Z (direct transaction `85cae63cbc5a4fee834de09ac8cdf037`). Output: `TEXTURE_EXPORT: 77359 inspected, 7152 archives extracted, 570 duplicate archives, 37331 unresolved, 0 failed, 3891 Nitro groups held for the texture stages`; `Textures resource store: 7481 processed, 0 reused`. `Completed stage: textures (2626.5s)` at 2026-12-20T19:43:48Z (43 min 46.5 s); receipt `stage-textures.json` exists.
- 2d started at 2026-12-20T19:43:48Z (staged transaction `7866b572af2d46f5b30f5f92aa3d9fb2`, `.2d.staging-340952edaff84d9a8b84e74c5e4167fb`), log line `DQIX 2D: inventorying 77359 inputs`. It was still running when the turn limit was reached; the preparation was left running, not killed.
- Evidence: `logs/real-rom-run5-prepare-inprogress.log`, validation root `logs/run5-prepare.log`, `logs/run5-stage-times.txt`.

## 3. Recovery / repair checks on real workspaces (partial)

- Repair on the real prepared build copy (`repo\DQIX_DATA`, a real build finished under the older `3923e2e` code): `-Repair -Workspace` exited 1, `Repair state: stale`, `Repair action: refused`, reason `The build's stage record does not match its preparation identity: This build finished under older code: stage key differs: candidates.` No files were rewritten. This shows repair fails closed on a stale real build, but it is not recovery cooking on the new `ws-real` workspace. Log: `logs/real-rom-step3-repair-real-copy.log`.
- Repair on the interrupted `ws-real`: `-Repair -Workspace` exited 1, `Repair state: invalid`, `Repair action: refused`, reason `No prepared checkpoint was found under this data workspace.` No files were rewritten. Log: `logs/real-rom-step3-repair-ws-real.log`.
- Recovery after the early extraction interruption did run and pass (run 2 above: `dropped-unfinished`, clean redo of extraction, fonts and symbols).
- Not run: recovery cooking on a completed real `ws-real` workspace (corrupt-receipt redo and repair after move) because the full preparation did not finish. Recovery of direct textures attempts as `dropped-unfinished` passed twice after an interruption (run 2 for extraction, runs 3, 4 and 5 for textures).

## 4. Test-DqixPreparedResourceIntegration.ps1 against the real workspace

Run from the validation-root `repo\` worktree at `82848a1` (AppDirectory `...\repo`; TestRoot `...\integration-test`, fresh). RomRoot was the real workspace UNPACKED folder: `...\ws-real\a5bbe96f69256d97\b-251d452f2153\UNPACKED` (extraction stage complete and verified; 7,516 ROM files). This probe copies only real ROM resource files from RomRoot into a fresh synthetic workspace; it does not need later preparation stages.
- Attempt 1: FAIL, exit 1, at the `fonts` child: `Add-Type : Cannot add type. The type name 'DqixPreparationFiles' already exists` (`logs/real-rom-step4-attempt1-fonts.stderr`). The child ran without `DQIX_COMPILE_CACHE`. With that variable empty, `Initialize-DqixSymbolsHelpers.ps1` compiles helper sources after `DqixFileSafety.ps1` already compiled `DqixPreparationFiles.cs`, and Add-Type rejects the duplicate type. The test does not set the variable itself; it inherits it from the caller. This is an environment prerequisite, not a ROM finding.
- Attempt 2 (same command with `DQIX_COMPILE_CACHE` set to a fresh validation temp folder `C:\Users\johnn\AppData\Local\Temp\dqix-agent3-cache`): FAIL, exit 1, at the `launcher` child. Children `fonts`, `symbols`, `library`, `checkpoint` exited 0. Font package: 539 entries, 537 PNGs, 127 spacing records (`logs/real-rom-step4-attempt2-fonts.stdout`); symbol package: 53 entries, 53 candidate contexts (`logs/real-rom-step4-attempt2-symbols.stdout`). Generated files exist under `integration-test\data` (`FONT_MASK_LIBRARY\manifest.json`, `SYMBOL_LIBRARY_ROM\manifest.json`, `checkpoint\viewer-checkpoint.json`).
- Launcher failure: `Initialize-DqixViewerStartup.ps1` compiles the viewer helpers; `src\DqixDesktop\Shell\MoviesPage.cs(352)` uses `DqixMovieResource`, but `DqixMovieResource.cs` is not in the viewer startup helper list. Error: `The type or namespace name 'DqixMovieResource' could not be found`. The file exists at the repo root and is listed in `CompileAll2.ps1` and `Initialize-DqixSymbolsHelpers.ps1`, but not in `Initialize-DqixViewerStartup.ps1`. It came from commits `7272508` / `0ae02cd` on the movie feature line merged before `82848a1`. This is a pre-existing defect at canonical `82848a1`, not caused by D1/D2. Log: `logs/real-rom-step4-attempt2-launcher.stderr`.
- Not reached: launcher `-ValidateOnly` resource-count check and bundle check, UI child (`-ProbeUI`), symbol override refusal, tampered native font source refusal, and final `PASS` line. The test reported no PASS line and exited 1 (0 of 4 unconditional main checks; the repo worktree has no `release-manifest.json`). Evidence: `logs/real-rom-step4-*`, validation root `evidence\`, generated `integration-test\` (not committed).

## 5. Timed real full-ROM rebuild from scratch

Not run. The 120-minute turn limit and the textures stage time (more than 52 minutes on `ws-real` before the limit) left no time. The workspace `ws-real` is still the build from runs 1-2; no fresh scope was created.

## Not run (with reason)

| Item | Reason |
| --- | --- |
| Middle-stage (recovery) and late-stage (checkpoint) interruption at planned points | Textures finished in run 5 at 2626.5 s; the turn limit was reached with 2d running. |
| Final recovery run to completion on `ws-real` (reuse, checkpoint, inventory, activation) | Same reason; `ws-real` is incomplete with 2d running (staged transaction `7866b572af2d46f5b30f5f92aa3d9fb2`). |
| Recovery cooking on the completed `ws-real` (corrupt-receipt redo, move/repair) | No completed `ws-real` yet; only fail-closed repair checks on the stale real copy and the incomplete workspace ran. |
| `Test-DqixPreparedResourceIntegration.ps1` full PASS and UI child | Blocked by the missing `DqixMovieResource.cs` entry in `Initialize-DqixViewerStartup.ps1`; the UI child and later checks were not reached. |
| Timed real full-ROM rebuild from scratch | 120-minute turn limit. |

## Defects and environment findings (all pre-existing at canonical `82848a1`, none caused by D1/D2)

1. **Missing-manifest refusal loses its detail** - `Test-DqixCheckpointStage.ps1` fails assertion 13 of 18. `CheckpointStage.Run` throws `InvalidDataException` with `Required catalog manifest missing: assets.csv`; `Program.RefusalSentence` turns any `InvalidDataException` (other than two special phrases) into the generic `Cannot read ...` sentence. Direct canonical DLL probe confirms exit 2 with the generic sentence. Fix direction: keep the detail for `InvalidDataException` raised by the preparation stages, or use `FileNotFoundException` with the same message; do not weaken the test.
2. **Viewer startup helper list is missing `DqixMovieResource.cs`** - `Initialize-DqixViewerStartup.ps1` compiles `MoviesPage.cs` without `DqixMovieResource.cs`, so the runtime launcher and `Test-DqixPreparedResourceIntegration.ps1` fail at catalog initialization (`DqixMovieResource` not found). `CompileAll2.ps1` and `Initialize-DqixSymbolsHelpers.ps1` list the file. Fix direction: add it to the viewer startup helper list (and its bound hash list) in a reviewed code change.
3. **Compile-cache prerequisite for font helpers** - Without `DQIX_COMPILE_CACHE`, `Export-DqixFontMasks.ps1` fails with `The type name 'DqixPreparationFiles' already exists` because `Initialize-DqixSymbolsHelpers.ps1` compiles `DqixPreparationFiles.cs` after `DqixFileSafety.ps1` already loaded it. Setting the cache (as the gate does) avoids this; the integration test does not set it itself.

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
