# Agent 4 audit: CI gate scoping and gate count policy (2026-12-26)

Audit of Agent 2's changes on `release/v1.0-integration` at `2e0a6e3` (commits `0d0d228`
and `2e0a6e3`). Rule enforced: a skipped test never counts as a pass. Nothing was merged
into this branch or edited outside `tests/agent4/**` and `docs/workbench/agent4-*`.

Tested tree: `release/v1.0-integration` at `2e0a6e3`, exported with `git archive` to a temp
folder. Harness: `tests/agent4/Invoke-Agent4CiGateAudit.ps1`.

Result: `RESULT total=47 pass=47 fail=0`, exit 0.

## 1. How the proof was forced

The harness never edits a repository file. Every script under test is copied verbatim from
the release tree into a temp stub repo, and only the things around it are stubbed:

- **Section B (gate counting)**: `scripts/Test-DqixPublicReadiness.ps1` runs unchanged in a
  stub repo that has no desktop project (so `GATE-BUILD` is skipped) and 153 stub suite
  scripts, one per gate suite name. A pass stub writes `PASS stub suite` and exits 0; an
  allowlisted stub also writes `SKIPPED: allowlisted stub skip for <name>`. Each run changes
  exactly one stub file to force one case. Gate called with `-Workers 12`.
- **Section C (pipeline test stage)**: `ci/Run-DqixPipeline.ps1` runs unchanged with
  `-Stage test` against a stub `scripts/Test-DqixPublicReadiness.ps1` that reads a JSON spec
  and prints the chosen `GATE-COUNTS`, `GATE-SUITE` and `SKIPS:` lines and writes a JUnit
  file. This tests the pipeline's reject paths, not the gate's counting.
- **Section D (selector and gate job chooser)**: `ci/Select-DqixGateSuites.ps1`,
  `ci/suite-selection.json`, `ci/Invoke-DqixGateJob.ps1` and `tests/registry.json` are copied
  verbatim into a stub git repo with 8 commits. `ci/Run-DqixPipeline.ps1` and
  `tests/coverage/Verify-DqixCoverageLedger.ps1` are stubs that print what they were called
  with. `Invoke-DqixGateJob.ps1` ran with `CI_*` variables set per case, and with real
  `git diff` between the stub commits.

## 2. Static pins and allowlists (A1-A6, all pass)

- Gate suite list: 153 entries; `tests/registry.json` has the same 153 `Gate=true` suites
  (0 names differ either way).
- Gate constants: `ExpectedSuiteCount = 153`, `ExpectedPassedSuites = 141`;
  `AllowedSkips` has 12 entries, 12 of 12 have a non-empty reason.
- Pipeline constants: `ExpectedSuiteCount = 141`, `ExpectedTotalSuiteCount = 153`,
  `ExpectedSkippedSuiteCount = 12`.
- The pipeline's duplicated allowlist has the same 12 names as the gate allowlist
  (0 differences).

## 3. Gate counting (B): real gate script, stubbed suites

| Id | Forced by | Exit | Observed |
| --- | --- | --- | --- |
| B0 | 141 pass stubs; 12 allowlisted stubs write `SKIPPED: allowlisted stub skip for <name>` | 0 | `GATE-COUNTS\|passed=141\|skipped=12\|failed=0\|total=153\|full=1\|policy=PASS`; `PASS: 141 passed, 12 skipped, 0 failed, of 153 ROM-free readiness suites...`; `SKIPS: 12 skip report(s) from 12 suite(s)`; 153 `GATE-SUITE` lines: 141 `ran`, 12 `skipped`; all 12 allowlisted suites named with a reason |
| B1 | Replaced the `Test-DqixPreparationCleanup.ps1` stub with `PASS partial` + `SKIPPED: forced skip outside the allowlist`, exit 0 | 1 | `GATE-COUNTS\|passed=140\|skipped=13\|failed=0\|total=153\|full=1\|policy=FAIL`; `ROM-free readiness gate policy failed: skipped suites not on the explicit allowlist: Test-DqixPreparationCleanup.ps1; full gate passed 140 suites, the pin is 141 passed suites; full gate skipped 13 suites...`. No `PASS: 141 passed` line. This one run proves both "skip outside the allowlist fails" and "140 passed with 13 skipped cannot pass". |
| B2 | Replaced the `Test-DqixRomCheckpoint.ps1` stub with `FAIL forced by harness`, exit 1 | 1 | `ROM-free release gate failed: Test-DqixRomCheckpoint.ps1 (exit 1).`; no `GATE-COUNTS` line and no PASS line were printed |
| B3 | Replaced the allowlisted `Test-DqixPreviewBackground.ps1` stub with a pass-only stub (it stops skipping) | 1 | `GATE-COUNTS\|passed=142\|skipped=11\|failed=0\|total=153\|full=1\|policy=FAIL`; message includes `full gate passed 142 suites, the pin is 141 passed suites` and `allowlisted suites did not report skipped: Test-DqixPreviewBackground.ps1` |

## 4. Pipeline reject paths (C): real `ci/Run-DqixPipeline.ps1 -Stage test`, stub gate

Every reject case exited 1 and printed `STAGE test: FAIL` plus the message below
(prefix `PIPELINE FAILED [test]: ` is in the real output).

| Id | Forced stub output | Exact failing message |
| --- | --- | --- |
| C1 (control) | 141/12/0/153 full=1 policy=PASS, 12 allowlisted skip names | exit 0; `STAGE test: PASS`; summary `gate 141 passed, 12 skipped, 0 failed, 153 total suite(s), 12 skip report(s), exit 0, policy PASS` |
| C2 | 140/12/0/153 full=1 policy=PASS | `PIPELINE FAILED [test]: the full gate passed 140 suites, the pipeline pins 141 passed suites. A skipped suite never counts as passed; restore the passed count or change the pin on purpose.` |
| C3 | policy=PASS, 140/13/0/153, one skipped suite `Test-DqixForcedSkip.ps1` not on the allowlist | `PIPELINE FAILED [test]: the gate skipped suites that are not on the explicit allowlist: Test-DqixForcedSkip.ps1` |
| C4 | exit 0, no `GATE-COUNTS` line | `PIPELINE FAILED [test]: the gate exited 0 but did not print its GATE-COUNTS line; a green run must say how many suites passed, skipped and failed.` |
| C5 (control) | scoped run: selection file names 3 suites; gate reports 3/0/0/3 full=0 policy=PASS | exit 0; `PASS gate passed 3 suites, skipped 0 allowlisted suite(s), failed 0, total 3; a skip is not a pass` |
| C6 | scoped run: selection file names 3 suites; gate reports total=4 full=0 policy=PASS | `PIPELINE FAILED [test]: the scoped gate ran 4 suites, the selection file names 3.` |
| C7 | 141/12/0/153 full=1 policy=FAIL | `PIPELINE FAILED [test]: the gate reported policy=FAIL; a skipped suite is not a pass and every skip must be on the explicit allowlist.` |
| C8 | gate exits 1 with `GATE-SUITE\|Test-DqixFakeFail.ps1\|ran\|5\|0\|1` and `FAIL forced by harness` | `PIPELINE FAILED [test]: the gate exited 1. Failed suite: Test-DqixFakeFail.ps1 (exit code 1). Suite output: FAIL forced by harness` |
| C9 | 140/12/0/152 full=1 policy=PASS | `PIPELINE FAILED [test]: the full gate ran 152 suites, the pipeline pins 153. A suite left the gate without this pin changing; restore it or change the pin on purpose.` |
| C10 | 141/11/0/153 full=1 policy=PASS | `PIPELINE FAILED [test]: the full gate skipped 11 suites, the pipeline pins 12 allowlisted skips.` |

## 5. Selector and gate job chooser (D): real scripts, stub repo

### Selector cases (real `ci/Select-DqixGateSuites.ps1` + `tests/registry.json`)

| Id | Changed path(s) | Mode | Suites | Ledger | Reasons |
| --- | --- | --- | --- | --- | --- |
| S1 | `-Full` switch | full | 153 | True | `full gate requested` |
| S2 | none (empty list) | affected | 13 | False | `no changed paths; always suites only` |
| S3 | `docs/workbench/readme.md` | affected | 13 | False | (none) |
| S4 | `src/DqixDesktop/Shell/AllFilesPage.cs` | affected | 144 | False | (none) |
| S5 | `scripts/Test-DqixAllFilesPage.ps1` | affected | 14 | False | (none) |
| S6 | `ci/Run-DqixPipeline.ps1` | full | 153 | True | `full-gate path: ci/Run-DqixPipeline.ps1` |
| S7 | `tests/coverage/Verify-DqixPreviewCompletionManifest.py` | affected | 57 | True | (none) |
| S8 | `docs/workbench/manifests/example.json` | affected | 13 | True | (none) |
| S9 | `docs/workbench/coverage-ledger.csv` | affected | 13 | True | (none) |
| S10 | `src/DqixDesktop/UnknownThing/foo.xyz` | full | 153 | True | `unmatched path: src/DqixDesktop/UnknownThing/foo.xyz` |

No case returned an empty selection. The smallest selection is the 13 always-run core
suites.

### Gate job cases (real `ci/Invoke-DqixGateJob.ps1` with `CI_*` variables, real `git diff`)

Full mode prints `CI-SCOPE|mode=full|suites=0|...` and passes no `-SuiteSelectionFile`, so
the gate runs its full 153-suite list. Affected mode passes a selection file with the
count shown.

| Id | Pipeline condition | Mode | Suites | Ledger line | Selection file | Reason |
| --- | --- | --- | --- | --- | --- | --- |
| J1 | tag pipeline (`CI_COMMIT_TAG` set) | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `tag pipeline` |
| J2 | push to `release/v1.0-integration` | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `release branch pipeline` |
| J3 | push to default branch `main` | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `default branch pipeline` |
| J4 | push to `work/milestone-1.0` | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `milestone pipeline` |
| J5 | source `web` (manual run) | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `pipeline source is not push or merge_request_event: web` |
| J6 | MR with no diff base SHA | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `merge request diff base is missing` |
| J7 | branch push, docs-only change | affected | 13 | `LEDGER\|skipped...` | 13 suites | (none) |
| J8 | MR, coverage change (`changed=3`) | affected | 57 | `LEDGER\|run...` | 57 suites | (none) |
| J9 | branch push, coverage-only change | affected | 57 | `LEDGER\|run...` | 57 suites | (none) |
| J10 | branch push, unmatched path | full | 153 shown, no selection file | `LEDGER\|run` | none | `unmatched path: src/DqixDesktop/UnknownThing/foo.xyz` |
| J11 | MR, Shell file change | affected | 144 | `LEDGER\|skipped...` | 144 suites | (none) |
| J12 | MR, manifest change | affected | 13 | `LEDGER\|run...` | 13 suites | (none) |
| J13 | MR, ledger CSV change | affected | 13 | `LEDGER\|run...` | 13 suites | (none) |
| J14 | MR with base SHA equal to head SHA (empty diff) | full | 0 shown, gate full 153 | `LEDGER\|run` | none | `git diff failed for merge request` |

Every case exited 0 in the stub run (the stub pipeline and stub ledger verifier always pass).

## 6. `.gitlab-ci.yml` rules (read, not parsed)

No YAML library was used and no YAML parse was done. The jobs and rules below are read from
the `.gitlab-ci.yml` text at `2e0a6e3`; the suite selection behind each pipeline type was
checked by running the selector/gate job chooser on file lists (section 5).

Jobs in the file: `docs:check`, `smoke:runner`, `validate:repository`, `build:desktop`,
`test:rom-free-gate`, `package:portable`, `accept:release`. Workflow rules: MR event, tag,
branch (suppressed when a merge request is open for the branch), `web`.

| Pipeline | Jobs that run | Gate suites |
| --- | --- | --- |
| Branch push (ordinary branch) | `smoke:runner` (always); `docs:check` when docs/`*.md` changed; `validate:repository`, `build:desktop`, `test:rom-free-gate` (every branch push). `package:portable` and `accept:release` do not run. | `Invoke-DqixGateJob.ps1` uses the push diff; e.g. docs-only 13, Shell 144, coverage 57, manifest/ledger 13 plus ledger verifier, unmatched or `ci/**` full 153 plus ledger verifier. |
| Merge request | `smoke:runner` (always); `docs:check` when docs/`*.md` changed; `validate:repository`, `build:desktop`, `test:rom-free-gate` only when changed paths match the MR `changes:` list (`src/**/*`, `tests/**/*`, `ci/**/*`, `*.ps1`, `scripts/**/*.ps1`, `data/**/*`, `tools/**/*.ini`, `src/**/*.cmd`, `src/**/*.vbs`, `.gitlab-ci.yml`; the gate job's list also has `docs/**/*` and `*.md` at lines 233-234). `package:portable` and `accept:release` do not run. | Same selector on the MR diff base..head. A docs-only MR includes `test:rom-free-gate` (13 suites) but not `validate:repository` (MR change list at lines 149-160 has no docs paths); the gate job declares `needs: ["validate:repository"]` (line 204). See defect D4. |
| Release (`release/v1.0-integration`) or default-branch push | `smoke:runner`; `docs:check` when docs changed; `validate:repository`, `build:desktop`, `test:rom-free-gate`; `package:portable` is manual with `allow_failure: true`. `accept:release` does not run. | Gate job sees the release/default branch and runs full mode: all 153 suites, 141 passed + 12 allowlisted skips pinned, ledger verifier runs. |
| Tag push (for reference) | `validate:repository`, `build:desktop`, `test:rom-free-gate`; `package:portable` automatic `on_success`; `accept:release` manual `allow_failure: false`. | Full mode, all 153 suites plus ledger verifier. |

## 7. Shell change selects 144 of 153: judgement and recommendation

Measured: `src/DqixDesktop/Shell/AllFilesPage.cs` gives mode=affected, 144 suites, no ledger
verification. The 9 gate suites it leaves out are:

`Test-DqixDiagnostics.ps1`, `Test-DqixDurableJson.ps1`, `Test-DqixLockConcurrency.ps1`,
`Test-DqixResourcePackages.ps1`, `Test-DqixTransactionPathBudget.ps1`,
`Test-DqixValidationProcess.ps1`, `Test-DqixValidationSnapshot.ps1`,
`Test-DqixOwnerBundle.ps1`, `Test-DqixOwnerBundleCollection.ps1`
(areas `validation` and `release`).

Judgement: a change to a Shell file is a change to the window and page code. It should force
the full gate. The Shell area list in `ci/suite-selection.json` line 66 omits `validation`
and `release`, so those 9 suites are skipped on a Shell-only branch or MR pipeline. That
violates nothing in the selector mechanically, but it lets window code merge without the
validation and release suites.

Recommendation (Agent 2's file, not edited by me):
- Add `"src/DqixDesktop/Shell/**"` to `FullGatePatterns` in `ci/suite-selection.json`.
  Insert it after line 23 (`"src/DqixDesktop/Launchers/**",`) so it becomes line 24.
- Delete the now-unreachable Shell rule at lines 64-67, or leave it; `FullGatePatterns` is
  checked first at `ci/Select-DqixGateSuites.ps1`, so the effect is all 153 suites plus the
  ledger verifier for any Shell path.
- The other broad rules (`Export/**`, `Maps/**`, `Models/**`, `Graphics/**`) also select
  most areas; they are outside this request, but the same question applies to them.

## 8. Defects and observations

| Id | Severity | File:line | Observation |
| --- | --- | --- | --- |
| D1 | Medium (design) | `ci/suite-selection.json:65-66` | Shell change selects 144/153 and skips 9 validation/release suites; see section 7 for the change. |
| D2 | Low (log) | `ci/Invoke-DqixGateJob.ps1:105,114` | In full mode `Suites = @()` and `CI-SCOPE` prints `suites=0` although the gate runs 153 suites. Use the full selector list or print 153. No wrong gate result; full mode passes no selection file. |
| D3 | Low (wording) | `ci/Invoke-DqixGateJob.ps1:34-38,73,82` | An empty diff (MR base equals head, or a push with no changed files) returns no paths and is reported as `git diff failed ...`, selecting the full gate (J14). It fails closed and the selection is never empty, but the reason text is wrong. |
| D4 | Medium (rules risk, not measured) | `.gitlab-ci.yml:204,221-234,149-160` | `test:rom-free-gate` MR rules include `docs/**/*` and `*.md`; `validate:repository` MR rules do not. A docs-only MR would include the gate job whose `needs: ["validate:repository"]` job is absent. GitLab was not run, so this is a rule reading, not a measured pipeline failure. |
| D5 | Low | `scripts/Test-DqixPublicReadiness.ps1:516-520,564` | On a failed suite the gate throws in the print loop before it prints `GATE-COUNTS` (B2). The pipeline handles the non-zero exit and names the suite (C8), but the count line is absent on failed runs. |
| D6 | Low (maintenance) | `scripts/Test-DqixPublicReadiness.ps1:187-199` and `ci/Run-DqixPipeline.ps1:438-442` | The 12-entry skip allowlist is copied in two files. They match today (A6); a single source would prevent drift. |

## 9. Not run and limits

- No real GitLab pipeline ran (this PC cannot reach or run GitLab CI). Jobs and rules are
  read from the file text; selector results are measured locally.
- No real 153-suite gate ran. Section 3 runs the real gate script with stub suite scripts;
  section 4 runs the real pipeline script with a stub gate. The measured full-gate numbers
  in `docs/workbench/ci-gate-scoping-2026-12-26.md` were not re-run here.
- No YAML parse was done; there is no YAML library on this PC.
- No GUI check; no headless run is claimed as manual verification.
- No auto-merge, no production edit, no change to Agent 2's files.

## 10. Reproduce

```
git archive release/v1.0-integration | tar -x -C <temp>/rel-2e0a6e3
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot <temp>/rel-2e0a6e3 -WorkRoot <temp>/audit -OutLog <temp>/audit.log
```

Exit 0 and `RESULT total=47 pass=47 fail=0` means all checks passed. A full run takes about
90 seconds (four stub gate runs of 153 child PowerShell processes each, ten pipeline stub
runs, one git stub repo).
