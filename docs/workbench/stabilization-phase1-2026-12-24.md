# Stabilization Phase 1: pipeline health, portable exe and origin mirror (2026-12-24)

Phase 1 piece for Agent 1 / Master, from Jay's "DQIX Asset Explorer — Stabilization and
Quality Directive" (2026-12-24). Base: `release/v1.0-integration` at
`072647399bf2f2b34692d6400027d62185f7f1a9`. Version stays **0.8.0**; no tag, no publish.

- **Canonical code commit:** `0330660334e35682f7f56c4eb6707819c7b8c222` (merge, `--no-ff`, of
  work commit `1a179d7`).
- **Pipeline:** **#590** (id `3245082936`), **success** —
  https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3245082936
- **Portable exe:** `C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe`
- **Origin mirror:** `origin/release/v1.0-integration` = `0330660334e3` (was stale at `a3340cb`).

## Completed

- **Confirmed Agent 4's QA report (`61f706b`,
  `docs/workbench/stabilization-independent-qa-2026-12-24.md`):**
  - #586 (id `3243860534`, sha `281adb4`): test job artifacts read back
    `gate FAIL: exit 0, 151 suite result(s), 0 failed suite(s), 14 skip report(s)`,
    error `the gate ran 151 suites, the pipeline pins 149.`; `package:portable` skipped. The
    gate itself passed 151 suites with 0 failures; only the stale pin failed the pipeline.
  - Counted independently: the gate list in `scripts/Test-DqixPublicReadiness.ps1` has 151
    suites, `tests/registry.json` has 151 `"Gate": true` entries (286 tests total), and the
    two name sets are identical (diff 0). The two suites added since `a4e56ba` are
    `Test-DqixExportMenu.ps1` and `Test-DqixPlayerStage0Assembly.ps1`.
  - #588 (id `3244929452`, sha `0726473`): failed at `Test-DqixViewerStartup.ps1` with exit
    code 2 after 60 assertions passed. Gate log:
    `GATE-SUITE|Test-DqixViewerStartup.ps1|ran|46878|0|2`; gate summary's "first failing
    line" quoted the benign negative-test exception from `Test-DqixAllFilesPage.ps1`
    (`Exception calling "Load" ... (Kind: wrong)`), not the real failure.
- **ViewerStartup exit-code-2 root cause (not environmental — a real race in the test):**
  Windows Error Reporting archive report
  `C:\ProgramData\Microsoft\Windows\WER\ReportArchive\Critical_powershell.exe_d8426c26328d6ae889b15ada9a6f71fcfc94dea_00000000_18885946-68d6-4f18-bc00-128a9fe40157\Report.wer`
  records `Event Name: PowerShell`, `P1: powershell.exe`, version `10.0.26100.10248`,
  `System.NullReferenceException`, deepest frame
  `System.Threading.CancellationTokenSource.NotifyCancellation`, at **2026-12-24 13:39:56**
  local; the gate log's last write is 13:39:58 (final suite flush). The same crash signature
  appears once before in the archive (2026-12-13 19:01:52; 2 of 366 reports).
  The test's C# helper used `new CancellationTokenSource(100)` (timer-based) inside `using`.
  When the timer callback sets the wait handle, `Lock` wakes and the main thread reaches
  `Dispose()` while the timer thread is still inside `NotifyCancellation`; the null
  dereference on the thread-pool thread kills `powershell.exe` (exit code 2). All 60
  assertions had already printed before the crash landed.
- **Fixes in the merge commit `0330660`** (work commit `1a179d7` on short-lived
  `work/v1-stabilization-ci`, merged `--no-ff`, branch deleted):
  - `ci/Run-DqixPipeline.ps1`: `ExpectedSuiteCount` **149 → 151**, with the reason written in
    the pin comment. Removed the whole-log `Exception calling` regex. Added
    `Get-FailedSuiteList` and `Get-FailedSuiteOutputLine`: the failure message now parses
    `GATE-SUITE|<file>|...|<exit>` lines (field 6) and reads only the failed suite's output
    block (between `Running <file>` and its `GATE-SUITE` line). Message form:
    `the gate exited <code>. Failed suite: <file> (exit code N). Suite output: <line>`.
    A benign exception line from a passing suite can no longer be quoted. When no failed
    `GATE-SUITE` line exists (gate timeout/abort), a gate-level fallback names the
    `did not finish within` / gate failure line.
  - `scripts/Test-DqixViewerStartup.ps1`: replaced the timer `CancellationTokenSource(100)`
    with a `CancellationTokenSource()` cancelled by a dedicated `Thread` (sleeps 100 ms, then
    `token.Cancel()`); the test calls `canceller.Join()` in `finally` before
    `token.Dispose()`, so cancellation has finished before dispose. Added the check
    `cancellation thread completed without error` (assertions **60 → 61**) and an explicit
    `exit 0` at the end. The `trap` still rethrows for a real failure.
  - `.gitlab-ci.yml`: stale count comments 144 → 151 (two comments; no rule or job change).
  - `scripts/Test-DqixPublicReadiness.ps1`: the synthetic timing object for a timed-out suite
    lacked `PassLines`, so writing the JUnit report under StrictMode crashed with
    `The property 'PassLines' cannot be found` and hid the timeout message. Added
    `PassLines = @()` so a timeout is reported as `did not finish within ...` and recorded
    as one JUnit failure. Found by running the existing CI reliability harness.
  - `tests/workbench/Invoke-DqixCiReliabilityChecks.ps1`: added check 3b (fake gate with a
    passing suite printing the benign `Exception calling "Load" ... (Kind: wrong)` line and
    a failing suite `Test-DqixFakeFailing.ps1` with exit code 2; asserts the error and the
    summary name the failed suite and exit code, not the benign line, and no
    `First failing line` is printed). Fixed two setup bugs in the harness itself:
    `New-FakeGitRepo` and the timeout test now create their `scripts` folder before writing
    `scripts\Test-DqixPublicReadiness.ps1`.
- **Pipeline #590 on `0330660`: success.**
  - `smoke:runner` success, 18.9 s (job `19299235951`).
  - `validate:repository` success, 41.1 s (job `19299235952`).
  - `build:desktop` success, 59.6 s (job `19299235953`).
  - `test:rom-free-gate` success, 590.5 s (job `19299235954`).
  - `package:portable` success, 140.6 s (job `19299235955`) — played manually through the
    GitLab API after the gate passed. It ran publish, the receipt check, the verify stage
    (hash, ProductVersion, alone in an empty folder) and `ci/Save-DqixArtifact.ps1`.
  - `build:linux-portable` manual, not played (job `19299235956`).
- **Portable exe built and saved** by `package:portable`: one self-contained Windows exe with
  apicula embedded (the project embeds `apicula-latest-windows/apicula.exe` as resource
  `DQIXAssetExplorer.Tools.apicula.exe` and fails the build if it is missing), stored at
  `C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe`. No external tool is required.
- **Origin mirrored** after the GitLab pipeline was green: `git push origin
  release/v1.0-integration` moved `origin` from `a3340cb` to `0330660`.

## Verified

- **Pipeline #590 GitLab test report:** 151 total, 139 success, 0 failed, 0 error,
  12 skipped; total time 1,547.2 s (suite wall sum). `Test-DqixViewerStartup.ps1` success,
  7.55 s. `Test-DqixWorkers.ps1` success, 7.068 s (the earlier local flake did not repeat).
- **Gate summary artifact (test job):**
  `gate 151 suites, 0 failure(s), 14 skip report(s), exit 0`;
  `commit 0330660334e35682f7f56c4eb6707819c7b8c222`; 14 skip reports from 12 suites (same
  baseline as before: `Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`,
  `Test-DqixOptionalFonts.ps1`, `Test-DqixFontSealedExport.ps1`,
  `Test-DqixMapGeometryContract.ps1` ×2, `Test-DqixGpcVerifier.ps1`, `Test-DqixObg.ps1`,
  `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`,
  `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1` ×2,
  `Test-DqixTextureEvidence.ps1`). **A skipped suite is not a pass.**
- **Package receipt (`dist/artifact.json`, package job artifact):** Commit `0330660334e3...`,
  Bytes 301118294, Sha256 `560281c8...`, VersionReport
  `0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222`, DotnetSdk `10.0.405`,
  BuiltAtUtc `2026-12-24T21:51:44Z`.
- **Package job trace:** `PASS sha256 matches the receipt: 560281c8...`;
  `PASS the exe runs alone in an empty folder, exit 0, ProductVersion
  0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222`.
- **Stored exe re-checked locally:**
  - `C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe` — 301,118,294 bytes, SHA-256
    `560281c80f0dad055d653709fc8252fce62713163f3a0df553a77085df38129e`.
  - File metadata: ProductVersion
    `0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222`; FileVersion `0.8.0.0`.
    ProductVersion cites the short commit and the full commit; no "1.0" text.
  - `-Version` on the stored exe: exit 0, stdout
    `DQIX Asset Explorer 0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222`,
    `path: C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe`,
    `sha256: 560281c8...`.
  - Copied alone into an empty temp folder: `-Version` exit 0, same version text and same
    hash; the folder still held only `DQIXAssetExplorer.exe` after the run (no files written
    beside it).
  - The exe bytes contain the embedded resource name `DQIXAssetExplorer.Tools.apicula.exe`
    (apicula embedded; a missing apicula fails the build in `DqixDesktop.csproj`).
- **Local focused checks on the new code:**
  - `scripts/Test-DqixViewerStartup.ps1`: two runs, both exit 0, each printed
    `61 startup assertions passed: ...`.
  - `scripts/Test-DqixTestRegistry.ps1`: exit 0, `3277 test registry checks (286 scripts,
    14 drivers, 151 gate suites, 5 unverified)`.
  - `tests/workbench/Invoke-DqixCiReliabilityChecks.ps1`: exit 0,
    `23 CI reliability checks; synthetic fixtures removed` — includes check 3b (benign
    `Exception calling "Load" ... (Kind: wrong)` from a passing suite is not quoted; failed
    suite and exit code are named in the error and the summary) and the timeout checks.
  - PowerShell parser: 0 parse errors on the three changed `.ps1` files.
- **Origin:** `git ls-remote origin refs/heads/release/v1.0-integration` =
  `0330660334e35682f7f56c4eb6707819c7b8c222`.

## Remaining

- `build:linux-portable` (optional manual job) was not played.
- The local-ROM clean-room gate was **not run** in this phase (per directive).
- Live GUI checks were not part of this phase and were not run: the Models layout visual
  check on `work/v1-model-browser-layout`, Player Preview Stage 2 live playback, and the new
  exe's interactive start-up. The exe was checked with `-Version` only (no window, no
  workspace).
- `work/v1-thumbnail-content` (Agent 2) and `work/v1-player-assembly-research` (Agent 3)
  remain active work branches; `work/v1-model-browser-layout` stays in place until Jay's
  visual check. No feature merge was done while the pipeline was red.
- This doc file has its own docs-only pipeline on `gitlab-dqix` (`docs:check` and
  `smoke:runner`); its result is reported in the Phase 1 reply.

## Measurements

| Item | Value |
| --- | --- |
| Gate suite pin | 149 → 151 (`ci/Run-DqixPipeline.ps1`, comment updated) |
| Gate list / registry Gate suites | 151 / 151, name sets identical (diff 0) |
| Registry totals | 286 tests, 14 drivers, 151 gate suites, 5 unverified |
| Pipeline #590 | id `3245082936`, sha `0330660334e35682f7f56c4eb6707819c7b8c222`, status success |
| Gate result (#590) | 151 suites, 0 failures, 14 skip reports from 12 suites, exit 0 |
| GitLab test report | 151 total, 139 success, 0 failed, 0 error, 12 skipped |
| Test job | `19299235954`, 590.5 s |
| `Test-DqixViewerStartup.ps1` in #590 | success, 7.55 s (was exit 2 at 46,878 ms in #588) |
| ViewerStartup assertions | 60 → 61 (new canceller-thread check) |
| Package job | `19299235955`, 140.6 s |
| Other jobs | smoke 18.9 s; validate 41.1 s; build:desktop 59.6 s |
| Exe path | `C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe` |
| Exe bytes | 301,118,294 |
| Exe SHA-256 | `560281c80f0dad055d653709fc8252fce62713163f3a0df553a77085df38129e` |
| ProductVersion | `0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222` |
| FileVersion | `0.8.0.0` |
| Exe commit | `0330660334e35682f7f56c4eb6707819c7b8c222` |
| Receipt BuiltAtUtc | `2026-12-24T21:51:44Z` |
| WER crash | `powershell.exe` 10.0.26100.10248, `System.NullReferenceException`,
  `System.Threading.CancellationTokenSource.NotifyCancellation`, 2026-12-24 13:39:56 local |
| Local focused checks | ViewerStartup ×2 exit 0 (61 assertions); registry exit 0 (3277 checks);
  reliability harness exit 0 (23 checks); parse errors 0 |
| Origin | `origin/release/v1.0-integration` = `0330660334e35682f7f56c4eb6707819c7b8c222`
  (was `a3340cb`) |

## Defects

- **Fixed (pre-existing):**
  - Stale gate pin 149 vs 151 real gate suites (#586 failure).
  - Timer `CancellationTokenSource(100)` dispose race in `Test-DqixViewerStartup.ps1`
    (crashed `powershell.exe` in `NotifyCancellation`; pipeline #588 exit code 2).
  - Gate "first failing line" quoted a benign negative-test exception from a passing suite;
    now names the failed suite, exit code and that suite's own output line.
  - Gate timeout path crashed in JUnit writing (`PassLines` missing on the synthetic timing
    object) instead of reporting `did not finish within ...`.
  - CI reliability harness setup did not create its fake `scripts` folder (tests 1–3 and 6
    could not run).
- **Observed, not fixed (out of scope of Phase 1):**
  - `Test-DqixViewerStartup.ps1` leaves its temp run folder behind
    (`%TEMP%\dqix-t\vs\r...`) because `Clear-DqixTestRun -Quiet` cannot delete the loaded
    `Loader.dll`; `Get-DqixTestRoot` removes stale `vs` folders on the next run, so one
    folder remains between runs.
  - The earlier pre-existing `Test-DqixWorkers.ps1` line 133 flake ("the cancelled panel
    export leaves no folder") did not occur in #590 (success, 7.068 s); the race itself was
    not touched.
- **Skipped gate suites:** 12 suites (14 skip reports) stay skipped for missing ROM-derived
  fixtures on the runner; skips are not passes. No new skip was added by this change.

## Integration

- **Files changed in `0330660`** (5 files, no app/runtime code):
  - `ci/Run-DqixPipeline.ps1` — pin 151, failed-suite detection and reporting helpers.
  - `scripts/Test-DqixViewerStartup.ps1` — cancellable thread joined before dispose, 61st
    assertion, explicit `exit 0`.
  - `scripts/Test-DqixPublicReadiness.ps1` — `PassLines = @()` on the timeout timing object.
  - `.gitlab-ci.yml` — comments 144 → 151 only.
  - `tests/workbench/Invoke-DqixCiReliabilityChecks.ps1` — new check 3b, harness folder
    setup fix.
- **Branch flow:** work commit `1a179d7` on `work/v1-stabilization-ci`; merged `--no-ff` into
  `release/v1.0-integration` as `0330660`; temp branch deleted. Pushed to `gitlab-dqix`
  only, then mirrored to `origin` after pipeline #590 was green.
- **Branches kept:** the 4 active branches are untouched (`release/v1.0-integration` plus
  `work/v1-thumbnail-content` at `281adb4`, `work/v1-player-assembly-research` at `c21df6a`,
  `work/v1-model-browser-layout` at `a7cab42`). Agent 2's `DqixModelRaster.cs` work and
  Agent 3's files were not touched.
- **Rules kept:** ROM/BIOS read-only; no ROM-derived file committed or uploaded (only
  `dist/artifact.json` uploaded by `package:portable`; exe saved on the runner under
  `C:\ci\artifacts`); no tag, no publish, no "1.0" version text; no Explorer window opened.

## Next action

- Jay: use `C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe` (SHA-256
  `560281c80f0dad055d653709fc8252fce62713163f3a0df553a77085df38129e`) for the next manual
  check; the Models layout visual check on `work/v1-model-browser-layout` and the Player
  Preview live checks are still open.
- Master: review Agent 2 (`work/v1-thumbnail-content`, `DqixModelRaster.cs`) and Agent 3
  (`work/v1-player-assembly-research`) branches; merge only with green pipelines, and keep
  `ExpectedSuiteCount` in step when a suite joins the gate.
- Optional: play `package:portable` on each integration head that needs an exe.

## Blockers

- None for Phase 1. Remaining external checks are manual: the local-ROM clean-room gate
  (deliberately not run now) and live window/visual checks on Jay's desktop.
