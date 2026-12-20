# Real-ROM validation (2026-12-20, in progress)

Canonical head: `82848a152f965d3632ff768aeaf823f0c4bae3cd` (`release/v1.0-integration`, `origin` and `gitlab-dqix`).
Validation root: `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\`.
ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (read only). BIOS was not touched.
App builds from the clean canonical worktree `C:\Users\johnn\Desktop\dqix-wt\master` at `82848a1`:
- `src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll` SHA-256 `30d4504fdcffcc86caa6f0ba373cac63d58e1785da830ea437cdb75b5f7e9155`.
- `src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll` SHA-256 `e75bb31ab3e41c848a68cb29f67d95ff16a2d09a1c93d4499e0b6a9d5a1a02fc`.
- Both Release builds: 0 errors, 12 warnings.
One full preparation ran at a time. The Master's `repro-bb6e7c5` and `ws-a*` reproducibility workspaces were not used or moved.

## 1. Test-DqixCheckpointStage.ps1 on a real prepared build copy

The test hardcodes `DQIX_DATA` under its `$PSScriptRoot`; a junction was refused by the product path guard in the earlier attempt. Fix: a clean detached worktree of `82848a1` was made inside the validation root (`repo\`), and a real copy of a real prepared build was placed under `repo\DQIX_DATA\a5bbe96f69256d97\b-251d452f2153\`.
- Source build copy: `agent1-real-rom-2026-12-19\real-3923e2e\ws-clean\a5bbe96f69256d97\b-251d452f2153` (real ROM prepared build; checkpoint relative format). Copied with robocopy `/E /MT:24`; 260,791 of 260,791 files at source and 260,791 at destination; copy exit 0 (`logs/real-rom-copy-prepared-build.log`). No link in the path.
- Command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\repo\Test-DqixCheckpointStage.ps1`.
- Result: FAIL, exit 1. 12 of 18 assertions passed, 1 failed, 5 not reached. Log: `logs/real-rom-Test-DqixCheckpointStage.log`.
- Passed before the failure: C# stage exits cleanly; C# writes the same checkpoint bytes as the existing real checkpoint; same asset and occurrence counts; same manifests and 2 resource packages; parity leaves no incomplete marker; synthetic build first run executes, writes checkpoint and record, is validated and bound to both packages; second run reuses the verified record; a tampered record redoes the stage; the redone stage restores the recorded output; a broken input fails the stage.
- Failed assertion: `the failure names the missing catalog manifest` (assertion 13 of 18). The stage refused with exit 2, but the output was the generic refusal sentence, not `Required catalog manifest missing: assets.csv`.
- Root cause (pre-existing at canonical `82848a1`, not caused by D1/D2): `CheckpointStage.Run` throws `InvalidDataException("Required catalog manifest missing: " + required)`; `Program.RefusalSentence` maps `InvalidDataException` to the generic sentence `Cannot read <path>. Its contents are not readable as a prepared workspace or checkpoint...`. Reproduced directly with the canonical non-RID DLL on an empty `TEXTURE_LIBRARY`: exit 2 and the generic sentence (`logs/real-rom-probe-missing-manifest.log`). The registry records this suite's last PASS as 2026-12-10.
- Not reached (5 assertions): failed run leaves previous output untouched; failed run leaves no temporary folder; unterminated map index fails; failure names the 268-source OBG check; map refusal leaves previous output untouched.

## 2. Interrupted real full preparation

Workspace: `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-19\ws-real` (build scope `a5bbe96f69256d97`, build `b-251d452f2153`). Command for each run: Release win-x64 `DQIXAssetExplorer.exe -Prepare "C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds" -Workspace "<ws-real>" -SourceRoot "C:\Users\johnn\Desktop\dqix-wt\master" -NoOpen`.

### Run 1 — early stage: extraction (killed)

- Start 2026-12-20T01:18:12Z; killed 2026-12-20T01:18:55Z during extraction (log reached `Extracted 7500 / 7516 files...`; extraction checks every FAT entry before writing).
- Kept: `preparation-identity.json`, `INCOMPLETE.txt`, `.preparation.lock`, scope `rom-identity.json`. No stage output or stage receipt existed before; no `UNPACKED` folder was written; tree had 5 files.
- Unfinished state left: `preparation-transaction.json` with `Stage: extraction`, `Directory: UNPACKED`, `Mode: direct`, `HadPrevious: false`, `TransactionId: 747b0e9dc36a45fb9f206c779b550ba4`; marker `.extraction.partial`.
- Evidence: `logs/real-rom-run1-early.log`, `logs/real-rom-run1-early-snapshot.txt`.
- Run 2 recovery line: `Recovered the interrupted extraction attempt: dropped-unfinished - The unfinished attempt was dropped; it had no earlier output, so the stage has none.` Then extraction ran again: `Completed stage: extraction (141.7s)`, fonts 62.9 s, symbols 32.5 s.

### Run 2 — middle stage (recovery): in progress

See the live log `logs/real-rom-run2-middle.log`; result to be recorded when the run ends.

## 4. Test-DqixPreparedResourceIntegration.ps1 against the real workspace

Run from the validation-root `repo\` worktree at `82848a1` (AppDirectory `...\repo`; TestRoot `...\integration-test`, fresh). RomRoot was the real workspace UNPACKED folder: `...\ws-real\a5bbe96f69256d97\b-251d452f2153\UNPACKED` (extraction stage complete and verified; 7,516 ROM files). This probe copies only real ROM resource files from RomRoot into a fresh synthetic workspace; it does not need later preparation stages.
- Attempt 1: FAIL, exit 1, at the `fonts` child: `Add-Type : Cannot add type. The type name 'DqixPreparationFiles' already exists` (`logs/real-rom-step4-attempt1-fonts.stderr`). The child was started without `DQIX_COMPILE_CACHE`; when that variable is empty, `Initialize-DqixSymbolsHelpers.ps1` compiles the helper sources after `DqixFileSafety.ps1` already compiled `DqixPreparationFiles.cs`, and Add-Type rejects the duplicate type. The test does not set this variable itself; it inherits it from the caller. This is an environment prerequisite, not a ROM finding.
- Attempt 2 (same command, with `DQIX_COMPILE_CACHE` set to a fresh validation temp folder `C:\Users\johnn\AppData\Local\Temp\dqix-agent3-cache`): FAIL, exit 1, at the `launcher` child. Children `fonts`, `symbols`, `library` and `checkpoint` all exited 0. Fonts package: 539 entries, 537 PNGs, 127 spacing records (`logs/real-rom-step4-attempt2-fonts.stdout`); symbols package: 53 entries, 53 candidate contexts (`logs/real-rom-step4-attempt2-symbols.stdout`).
- Launcher failure: `Initialize-DqixViewerStartup.ps1` compiles the viewer helper set; `src\DqixDesktop\Shell\MoviesPage.cs(352)` uses `DqixMovieResource`, but `DqixMovieResource.cs` is not in the viewer startup helper list. Error: `The type or namespace name 'DqixMovieResource' could not be found`. The file exists at the repo root and is listed in `CompileAll2.ps1` and `Initialize-DqixSymbolsHelpers.ps1`, but not in `Initialize-DqixViewerStartup.ps1`. It came from commit `0ae02cd` / `7272508` on the movie feature branch merged before `82848a1`. This is a pre-existing defect at canonical `82848a1`, not caused by D1/D2. Log: `logs/real-rom-step4-attempt2-launcher.stderr`.
- Not reached: launcher `-ValidateOnly` resource-count check and bundle check, UI child (`-ProbeUI`), symbol override refusal, tampered native font source refusal, and final `PASS` line. The test reported 0 main checks passed and exited 1.
- Evidence kept under validation root: `evidence\step4-attempt*.log/.err`, `evidence\step4-attempt2-*.stdout`, `evidence\step4-attempt2-launcher.stderr`; generated synthetic workspace `integration-test\` (not committed).
