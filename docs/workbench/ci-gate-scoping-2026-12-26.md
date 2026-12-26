# CI gate scoping and pass/skip/fail reporting (2026-12-26)

Jay approved CI scoping on 2026-12-26. This file records what CI runs for each kind of
pipeline and how the ROM-free gate reports passed, skipped and failed suites. Nothing here
publishes, uploads or releases an artifact.

## 1. Gate counts: passed, skipped and failed are separate

`scripts/Test-DqixPublicReadiness.ps1` now prints one machine-readable line from the same
suite results:

```
GATE-COUNTS|passed=<n>|skipped=<n>|failed=<n>|total=<n>|full=<1|0>|policy=<PASS|FAIL>
```

- A suite that reports any skip line is `skipped`, even if other checks in it passed. It is
  never added to the passed count.
- A full gate pins **153 total suites**, **141 passed suites**, and **12 allowlisted
  skipped suites**. The passed count (141), not the total (153), is the pin. The old pin
  was 153 and counted skipped suites as if they passed.
- Any skipped suite that is not on the explicit allowlist fails the gate. On a full run, an
  allowlisted suite that starts passing also fails the pin check until the pin and
  allowlist are changed on purpose.
- The gate also prints `PASS: 141 passed, 12 skipped, 0 failed, of 153 ROM-free readiness
  suites; ... a skipped suite is not a pass.`
- `ci/Run-DqixPipeline.ps1` reads `GATE-COUNTS`, checks `policy=PASS`, rejects any skip not
  on its copy of the allowlist, and on full runs checks `passed == 141`, `total == 153` and
  `skipped == 12`. It does not count skipped suites against `ExpectedSuiteCount`.
- `ci/Run-DqixPipeline.ps1` writes the same counts to `dist/gate-summary.txt` and the JUnit
  report keeps skipped suites as `<skipped>`, not passing test cases.

### Explicit skip allowlist (12 suites; 15 skip reports today)

These suites stay skipped in this ROM-free checkout. Each reason is printed on the
`SKIPS:` line of every gate run.

| Suite | Reason it is allowed to skip |
| --- | --- |
| `Test-DqixPreviewBackground.ps1` | Font mask bank in this checkout is absent; four font-mask export cases did not run. |
| `Test-DqixSymbolNativeAudit.ps1` | No ROM at the checkout path; native certificate cases mutate a copy of a real ROM. |
| `Test-DqixOptionalFonts.ps1` | Private `FONT_MASK_LIBRARY` is absent; 2 optional-font assertions skipped. |
| `Test-DqixFontSealedExport.ps1` | No ROM-prepared font data in this checkout. |
| `Test-DqixMapGeometryContract.ps1` | No prepared map assets in a ROM-free checkout; map geometry and scene export cases skipped. |
| `Test-DqixGpcVerifier.ps1` | `UNPACKED` `ev99_liner.gp1` is absent from this checkout. |
| `Test-DqixObg.ps1` | Research proof CSV is outside this checkout; synthetic OBG checks ran. |
| `Test-DqixOverlayEvidence.ps1` | `UNPACKED` `y9.bin` is absent from this checkout. |
| `Test-DqixPlayerPreviewRealSample.ps1` | Real player-model sample bundle and prepared workspace are absent from this checkout. |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | ROM-built equipment inventory index is absent from this checkout. |
| `Test-DqixTextureCoverage.ps1` | `TEXTURE_EFFECTS` `ev999993200.nsbmd` is absent from this checkout. |
| `Test-DqixTextureEvidence.ps1` | `UNPACKED` `ani` `arrow0.spr` is absent from this checkout. |

`Test-DqixPreparationRecovery.ps1` is not on the allowlist. It runs because the gate now
builds the plain Release DLL it needs.

## 2. Which paths select which suites

The selector is `ci/Select-DqixGateSuites.ps1`. It reads `ci/suite-selection.json` for path
rules and `tests/registry.json` for the `Area` of each gate suite. Patterns are matched
against repository-relative paths with `/` separators.

### Full gate paths (any match runs all 153 suites)

- `.gitlab-ci.yml`, `ci/**`
- `tests/registry.json`, `tests/workbench/**`, `tests/agent1/**`, `tests/agent4/**`
- `data/**`
- `scripts/Test-DqixPublicReadiness.ps1`, `scripts/Test-DqixTestRegistry.ps1`,
  `scripts/CompileAll2.ps1`, `scripts/DqixPreparationStages.ps1`,
  `scripts/DqixHostCompile.ps1`, `scripts/Verify-DqixDependencies.ps1`,
  `scripts/Publish-DqixSingleFile.ps1`, `scripts/Build-DqixSingleFile.ps1`,
  `scripts/Build-DqixRelease.ps1`, `scripts/Test-DqixTestOutputHygiene.ps1`
- `src/DqixDesktop/**/*.csproj`, `src/DqixDesktop/Launchers/**`
- `tests/**/*.json`, `tests/**/*.csv`
- Any changed path that matches no rule below. An unknown path is never silently ignored.

### Always-run core suites (13 suites, added to every affected selection)

`Test-DqixHelperDrift.ps1`, `Test-DqixTestRegistry.ps1`, `Test-DqixReleaseSafety.ps1`,
`Test-DqixTestOutputHygiene.ps1`, `Test-DqixBuildIdentity.ps1`, `Test-DqixFileOwnership.ps1`,
`Test-DqixRowOwnership.ps1`, `Test-DqixProtectedInputs.ps1`, `Test-DqixBundleReadiness.ps1`,
`Test-DqixPackagedStartup.ps1`, `Test-DqixDependenciesDefaults.ps1`,
`Test-DqixExternalPathBundle.ps1`, `Test-DqixExternalDriveSimulation.ps1`.

### Changed test script

A changed `Test-Dqix*.ps1` that is a gate suite selects that suite directly, plus the
always-run core suites. A non-gate test script does not select a gate suite.

### Source and coverage rules (area-based; areas come from `tests/registry.json`)

| Changed path | Gate suites selected by area |
| --- | --- |
| `src/DqixDesktop/Shell/**` | shell, workspace, export, archive, research, graphics, model, maps, player, symbols, fonts, audio, coverage, general |
| `src/DqixDesktop/Analysis/**` | coverage, graphics, symbols, general, model |
| `src/DqixDesktop/Containers/**` | archive, workspace, graphics, model, export, general |
| `src/DqixDesktop/Core/**` | general, workspace, validation, release, shell, export, archive |
| `src/DqixDesktop/Data/**` | workspace, general, research, model, archive, coverage, symbols, audio, graphics, maps |
| `src/DqixDesktop/Export/**` | export, graphics, model, maps, player, archive, coverage, shell, workspace |
| `src/DqixDesktop/Graphics/**` | graphics, fonts, model, archive, export, coverage, shell, player, maps |
| `src/DqixDesktop/Maps/**` | maps, graphics, model, workspace, archive, coverage |
| `src/DqixDesktop/Media/**` | audio, archive, workspace, graphics, shell |
| `src/DqixDesktop/Models/**` | model, player, graphics, export, workspace, archive, shell |
| `src/DqixDesktop/Player/**` | player, model, workspace, archive, graphics, export, shell |
| `src/DqixDesktop/Preparation/**` | workspace, archive, graphics, maps, fonts, symbols, model, audio, coverage, general, release |
| `src/DqixDesktop/Research/**` | research, workspace, release, general, shell |
| `src/DqixDesktop/Semantic/**` | workspace, shell, research, model, general, maps |
| `src/DqixDesktop/Symbols/**` | symbols, research, archive, coverage, workspace, graphics |
| `src/DqixDesktop/Workspace/**` | workspace, release, archive, validation, general |
| `src/DqixDesktop/Tests/**` | general, release, validation |
| `src/DqixDesktop/*.cs`, `src/DqixDesktop/*.json` | all areas (shared viewer/core files) |
| `tests/coverage/**` | coverage, graphics, export, archive, general |

### Non-code paths (always-run core suites only; no source rule)

`docs/**`, `*.md`, `.github/**`, `tools/**`, `apicula-latest-windows/**`, `porting/**`,
`directives/**`, `research/**`, `AGENTS.md`, `LICENSE`, `THIRD-PARTY-NOTICES.txt`,
`DEPENDENCIES.md`.

Examples measured on 2026-12-26 with `ci/Select-DqixGateSuites.ps1`:
`src/DqixDesktop/Shell/AllFilesPage.cs` selects 144 suites; `scripts/Test-DqixAllFilesPage.ps1`
selects 14 suites (13 core + that suite); `ci/Run-DqixPipeline.ps1` selects the full 153;
`docs/workbench/readme.md` selects 13 core suites; `docs/workbench/coverage-ledger.csv`
selects 13 core suites and sets `LedgerVerification = true`.

## 3. What each pipeline runs

`ci/Invoke-DqixGateJob.ps1` decides full or affected mode, then calls
`ci/Run-DqixPipeline.ps1 -Stage test`. Changed paths come from `git diff --name-only`:
`CI_MERGE_REQUEST_DIFF_BASE_SHA..CI_COMMIT_SHA` for merge requests and
`CI_COMMIT_BEFORE_SHA..CI_COMMIT_SHA` for branch pushes. If the diff base is missing or the
diff fails, the pipeline fails closed to the full gate.

### Branch push (non-release, non-default, non-milestone)

- Jobs: `smoke:runner`, `validate:repository`, `build:desktop`, `test:rom-free-gate`.
  `docs:check` also runs when `docs/**/*` or `*.md` changed.
- `test:rom-free-gate` runs only the suites selected by changed paths (plus the 13
  always-run core suites). `GATE-COUNTS` for a subset carries `full=0`; the 141 passed pin
  applies only to full runs.
- The ledger verifier runs only when changed paths match `ci/suite-selection.json`
  `LedgerPatterns`: `docs/workbench/coverage-ledger*`, `docs/workbench/manifests/**`,
  `docs/workbench/*coverage*`, `tests/coverage/**`, `ci/Build-DqixCoverageLedger.ps1`.
  Otherwise the job prints `LEDGER|skipped|no coverage, manifest or ledger path changed`.
- The ledger builder is not run by any pipeline job. It remains a local tool.
- Old job set for a feature-branch push (before this change): `smoke:runner`,
  `validate:repository`, `build:desktop` (plus `docs:check` for docs changes).
  `test:rom-free-gate` had no generic branch rule, so it did not run. New job set: the same
  jobs plus `test:rom-free-gate` running the affected suites.

### Merge request

- Jobs follow the existing MR `changes:` rules: `smoke:runner`, `validate:repository`,
  `build:desktop`, `test:rom-free-gate`, plus `docs:check` for docs changes.
- `test:rom-free-gate` runs only the affected suites and applies the same ledger
  conditional as a branch push.

### Release, default branch, tag and milestone pipelines

- `release/v1.0-integration`, the default branch, tag pipelines, any branch/ref whose name
  contains `milestone`, `CI_PIPELINE_SOURCE` values other than `push` or
  `merge_request_event` (manual/web/schedule/api/trigger), and jobs with
  `DQIX_FULL_GATE=true` or `DQIX_MILESTONE_PIPELINE=true` always run the full gate.
- They keep the full gate and **always** run the coverage ledger verifier. The full gate
  checks `passed == 141`, `total == 153`, `skipped == 12`, and `policy=PASS`.
- A missing or zero diff base on a branch push fails closed to the full gate, so a
  milestone or first push can never silently lose suites.
- `package:portable` rules are unchanged: automatic on tags, optional manual on
  `release/v1.0-integration` and the default branch. `accept:release` is unchanged: manual,
  tag pipelines only.

## 4. Removed duplicate work

- `GATE-BUILD` in `scripts/Test-DqixPublicReadiness.ps1` and `tests/Run-DqixFullGate.ps1`
  now compiles the desktop project **once**: `dotnet build ... -c Release` (plain
  `net10.0-windows` output, which the gate suites read). It no longer also builds
  `-c Release -r win-x64`; CI's `build:desktop` job already runs that win-x64 build with
  the pinned SDK.
- `validate:repository` in `ci/Run-DqixPipeline.ps1` no longer runs
  `scripts/Test-DqixTestRegistry.ps1`. The gate runs that suite once as its own suite.
  The required-files check in validate still checks that the registry script exists.

## 5. Files involved

- `scripts/Test-DqixPublicReadiness.ps1` — counts line, passed pin, skip allowlist, suite
  selection parameter, one desktop compile.
- `ci/Run-DqixPipeline.ps1` — parses `GATE-COUNTS`, passed pin 141 / total 153 / skipped 12,
  duplicate allowlist check, validates subset totals, no duplicate registry run.
- `ci/Invoke-DqixGateJob.ps1` — chooses full or affected mode, runs the scoped gate and the
  conditional ledger verifier.
- `ci/Select-DqixGateSuites.ps1`, `ci/suite-selection.json` — changed-path rules.
- `.gitlab-ci.yml` — `test:rom-free-gate` uses `ci/Invoke-DqixGateJob.ps1` and runs on every
  branch push and merge request; release/default/tag rules stay.
- `tests/Run-DqixFullGate.ps1` — same single Release compile.

## 6. Measured results on 2026-12-26

- Full gate through `ci/Invoke-DqixGateJob.ps1 -FullGate` on commit `0d0d228`:
  `GATE-COUNTS|passed=141|skipped=12|failed=0|total=153|full=1|policy=PASS`
  (exit 0, `GATE-METRIC|total|460286`, 15 skip reports from 12 allowlisted suites).
  The old gate at `7a7ada0` took 495,252 ms with two desktop compiles; this run took
  460,286 ms with one. `GATE-BUILD|done|net10.0-windows|ms=22297` (old two builds:
  23,606 ms + 17,680 ms).
- Pipeline summary line written by the same full run:
  `gate 141 passed, 12 skipped, 0 failed, 153 total suite(s), 15 skip report(s), exit 0, policy PASS`.
  The ledger verifier ran because this was a full gate: `PASS coverage ledger verify
  elapsed_ms=90520`.
- Affected-mode run with changed path `docs/workbench/readme.md`:
  `CI-SCOPE|mode=affected|suites=13|ledger=False|changed=1`, gate result
  `passed=13|skipped=0|failed=0|total=13|full=0|policy=PASS`, and
  `LEDGER|skipped|no coverage, manifest or ledger path changed`.
- Selector samples: `src/DqixDesktop/Shell/AllFilesPage.cs` -> 144 suites;
  `scripts/Test-DqixAllFilesPage.ps1` -> 14; `ci/Run-DqixPipeline.ps1` -> 153;
  `docs/workbench/readme.md` -> 13; `docs/workbench/coverage-ledger.csv` -> 13 with
  ledger verification enabled.

## 7. Limits

- GitLab pipelines were not executed from this PC; branch/MR job sets and rules are read
  from `.gitlab-ci.yml` and the local selector/gate runs. No GitLab API token is present.
- The skip allowlist is for the ROM-free gate only. Clean-room validation and manual GUI
  verification remain separate gates.
- Affected selection is a safety scoping choice: when in doubt it runs the full gate. A
  path that matches no rule never gets an empty selection.
