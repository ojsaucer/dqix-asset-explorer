# Test output isolation and Windows runner checkout recovery (2026-12-23)

## Root cause

Several test suites wrote generated output inside the checkout. `Test-DqixPreviewBackground.ps1`
wrote exports under `scripts/TEST_PREVIEW_BACKGROUND/run-<guid>/exports/...`. A generated file
there was 201 characters relative to the repository root, and 261 characters from the runner
checkout root `C:/ci/builds/fRxsGaO6U/0/ojsauce-group2/dqix-asset-explorer/...`. The Windows
GitLab runner starts Git checkout with `core.longpaths` unset, so `git checkout` failed with
`warning: could not lstat ...: Filename too long` before the job could run any test. Earlier gate
suites wrote similar ignored folders (`TEST_*`, `*.work`, `VIEWER_USER_DATA`) in the repository
root and under `scripts/`.

## Fix

- `scripts/DqixTestOutput.ps1` gives tests a short run folder outside the repository at
  `%LOCALAPPDATA%\Temp\dqix-t\<tag>\r<8hex>`. `DQIX_TEST_OUTPUT_ROOT` overrides the root.
  `New-DqixTestRun` removes earlier run folders of the same tag at the start, so an interrupted
  or failed run does not keep old output. `Clear-DqixTestRun` only removes a path under the
  output root and deletes deep paths with the Windows extended-length prefix. The root does not
  use `$env:TEMP`, because some suites redirect `TEMP` while they compile.
- ROM-free gate suites write to this folder and clear it in `finally` or on failure, after they
  dispose file handles. Suites that need a sample workspace inside the repository
  (`Test-DqixModelAutoLoad`, `Test-DqixModelThumbnails`, `Test-DqixModelValidation`,
  `Test-DqixMonsterAnimationSweep`, `Test-DqixValidationSnapshot`) use the external run folder
  as that workspace root and keep the repository only as the code and converter folder.
- Non-gate `Test-Dqix*.ps1` writers and `scripts/Invoke-DqixTextureRoundTrip.ps1` use the same
  external folder. `scripts/Initialize-DqixSymbolsHelpers.ps1` compiles in a short folder under
  the temp root, not under `scripts/SYMBOL_BUILD_WORK`.
- `ci/Clear-DqixJobOutput.ps1` removes old generated folders named `TEST_*`, `COVERAGE_TEST_*`,
  `SYMBOL_BUILD_WORK` or `*.work` directly under the repository root and under `scripts/`. It
  refuses a folder that holds a tracked file, keeps user data, build output and other folders,
  deletes deep trees with the extended-length prefix, and fails the job when a removal fails.
  `ci/Run-DqixPipeline.ps1` keeps calling it in the package stage; GitLab jobs keep their
  before-script cleanup.
- Git configuration: the runner checkout and the local worktree get `core.longpaths true` as a
  defence in depth only. The fix is that tests no longer write inside the repository. Windows
  has `LongPathsEnabled = 1`. Git is 2.56.0.windows.2.

## Regression check

`scripts/Test-DqixTestOutputHygiene.ps1` is a ROM-free gate suite (`tests/registry.json`,
`Test-DqixPublicReadiness.ps1`; pin 148 to 149). It checks 42 assertions:

- the default output root is outside the repository and short (80 characters or less);
- no tracked file sits in a generated output folder;
- no gate suite builds its output path inside the repository;
- `Test-DqixPreviewBackground.ps1` leaves `git status --ignored --porcelain` unchanged and
  removes its external run folder after a passed run;
- cleanup works after a passed run, a failed run and an interrupted (killed) run, and the next
  run removes the stale folder left by the interrupted run;
- `ci/Clear-DqixJobOutput.ps1` removes generated folders, including a path longer than 260
  characters, keeps user data and tracked files, and refuses a folder with a tracked file.

## Evidence

Paths are under `C:/Users/johnn/Desktop/v1-acceptance/`.

- Before, old runner failure traces and pipeline data: `v1-ci-recovery-2026-12-23/runner-cleanup/`
  (`job-19186848368-trace.log`, `job-19271822427-trace.log`, `job-19271822426-trace.log`,
  `before.txt`: 201-character relative path, 261-character absolute path).
- Runner cleanup: `v1-ci-recovery-2026-12-23/runner-cleanup/cleanup-run.log` removed
  `scripts/TEST_PREVIEW_BACKGROUND` from the runner checkout with exit 0. The checkout at
  `C:/ci/builds/fRxsGaO6U/0/ojsauce-group2/dqix-asset-explorer` then had no generated folders.
- Hygiene suite standalone: `v1-ci-recovery-2026-12-23/standalone/Test-DqixTestOutputHygiene.ps1.log`
  (`PASS: 42 test output hygiene checks passed.`).
- Pipeline `3241115722` for `f165619` (before this branch): `smoke:runner`, `validate:repository`,
  `docs:check` and `build:desktop` passed; checkout no longer failed with "Filename too long".
- Final gate and pipeline for the merged branch: see the handoff report.

## Limitations

- Non-gate test scripts have no per-run cleanup at exit. They write to the external run folder,
  and the next run of the same tag removes the old folder. The repository stays clean.
- `Test-DqixModelAutoLoad.ps1 -NativeSmoke` and suites that need a real checkpoint or ROM still
  need local private data. Those checks are skipped in the ROM-free gate and are not counted as
  passes.
- `Test-DqixContextRefinement20261012.ps1` and `Test-DqixPrivateCohort.ps1` are private analysis
  tools. Their input and output defaults still use `TEXTURE_LIBRARY_V2.work` inside the
  repository; they are not gate suites and need private fixtures.
- The runner's local `core.longpaths` setting helps keep old runner folders visible to Git, but
  new jobs must not rely on it. No path-length error is suppressed.
