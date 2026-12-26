# Agent 4: CI gate re-audit after the D1-D6 fixes (2026-12-26)

Owner: Agent 4 (QA and acceptance).
Release under audit: `release/v1.0-integration` at `abed381` (merge of `76d2d80` D1-D6 fixes, docs `6717395`).
Work branch: `work/agent4-review-qa-2026-12-26`, merge commit `8ca7efa` (parents `25a0a90` and `abed381`).
No production source, `ci/**`, gate script or `.gitlab-ci.yml` file was edited by Agent 4. Only `tests/agent4/**` and `docs/workbench/agent4-*` changed. No exe build.

## Results on the merged tree (`8ca7efa`)

| Run | Command | Result | Exit |
| --- | --- | --- | --- |
| Review regression tests | `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root <worktree> -TestRoot <temp>` | `RESULT total=12 pass=12 fail=0` | 0 |
| CI gate audit | `tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot <export of abed381> -WorkRoot <temp> -OutLog <log>` | `RESULT total=55 pass=54 fail=1` | 1 |

The single audit failure is J16. It is a real defect in the D3 fix; see D7 below. The audit was red before this turn only because its expectations were written for the old behavior; those expectations were updated with the D1-D6 fixes (table below).

Review regression tests, all PASS: 1.1, 1.2, 1.3, 1.4, 2.1, 2.2, 2.3, 3.1, 3.2, 3.3, 4.1, 4.2 (compile 9,790 ms).

CI gate audit, all PASS except J16: A1-A7, B0a-B0d, B1, B2, B3, C1-C10, S1-S10, J1-J15, J17, E0-E3.

## Re-audit of Agent 2's D1-D6 claims (checked, not taken on trust)

| Defect | Claim | Check(s) | Result |
| --- | --- | --- | --- |
| D1 | `src/DqixDesktop/Shell/**` in `FullGatePatterns`, old Shell rule removed; Shell path selects full 153 + ledger | S4, J11 (real selector; Shell path `src/DqixDesktop/Shell/*.cs`) | Holds: `mode=full suites=153 ledger=True reasons=full-gate path: ...`. The Shell rule is gone from `ci/suite-selection.json`. |
| D2 | Full mode prints `CI-SCOPE|mode=full|suites=153|ledger=True|changed=0|reasons=FullGate switch` | J17 (real `ci/Invoke-DqixGateJob.ps1` with `-FullGate` in stub repo), plus `suites=153` now asserted on every full-mode J case | Holds: `mode=full suites=153 changed=0 ledger=True selection=none reasons=FullGate switch`. |
| D3 | `Get-GitChangedPaths` returns `Ok`/`Paths`; empty diff has its own reason; a real git failure still reports `git diff failed` | J14 (MR empty diff), J15 (branch push empty diff), J16 (branch push with a base SHA git cannot resolve) | Empty-diff part holds (J14, J15 PASS). The real-git-failure part does NOT hold: J16 FAILS (see D7). |
| D4 | `test:rom-free-gate` needs `validate:repository` optionally | A7 (static check of `.gitlab-ci.yml`) | Holds: `needs: - job: "validate:repository" optional: true`; the old `needs: ["validate:repository"]` is gone. Not checked by a real GitLab YAML parse or pipeline. |
| D5 | `GATE-COUNTS` prints before the gate-error exit, with `policy=FAIL`, exit 1 | B2 (real gate, one stub suite exits 1) | Holds: `exit=1`, `GATE-COUNTS|passed=15|skipped=0|failed=1|total=16|full=1|policy=FAIL`, no `PASS: 141` line. Counts are partial because the gate stops launching new suites after the first failure; failed is at least 1 and total = passed + skipped + failed. |
| D6 | Pipeline allowlist copy is script scope in `ci/Run-DqixPipeline.ps1`, and a validate-stage check fails on drift | A6 (static equality), E0-E3 (real validate-stage block run verbatim from the release script against temp repos) | Holds: E0 control passes `match (12 suites)`; E1 (gate has an extra name) fails `only in gate=[Test-DqixDriftExtra.ps1]; only in pipeline=[]`; E2 (pipeline has an extra name) fails `only in pipeline=[Test-DqixDriftExtra.ps1]`; E3 (gate allowlist emptied) fails `is empty or unreadable`. |

## Defect D7 (new)

**D3's "real git failure" branch does not run a full gate; the job aborts with exit 1 and prints nothing.**

- File and lines: `ci/Invoke-DqixGateJob.ps1:20` (`$ErrorActionPreference = 'Stop'`) and `ci/Invoke-DqixGateJob.ps1:35` (`$out = & git -C $RepoRoot diff --name-only $Base $Head 2>&1`).
- Cause: under `ErrorActionPreference = 'Stop'`, a native command that writes to stderr (`git diff` on a bad object prints `fatal: bad object <sha>`) raises a terminating `NativeCommandError` on the `2>&1` redirect. The script stops at line 35. It never reaches `git diff failed for branch push` / `git diff failed for merge request`, never prints `CI-SCOPE`, and never calls the pipeline.
- Evidence: audit J16, stub repo, `CI_PIPELINE_SOURCE=push`, `CI_COMMIT_BEFORE_SHA=dddddddddddddddddddddddddddddddddddddddd`, valid `CI_COMMIT_SHA`: `exit=1`, output is only the `NativeCommandError` for `Invoke-DqixGateJob.ps1:35`, no `CI-SCOPE` line, no `LEDGER` line. Same direct run outside the harness gives the same result.
- Effect: the job still does not run a smaller suite set (it fails), so it does not scope down. But the claimed fail-closed reason is never printed and the gate never runs. A git failure on a merge request takes the same path (same function, same lines).
- Fix direction (Agent 2): wrap the git call so stderr text does not become a terminating error while `Stop` is active, for example set `$ErrorActionPreference = 'Continue'` around the call and check `$LASTEXITCODE` only, or redirect stderr to a file. Then the `Ok = $false` branch and its reason can be reached.

## Expectation changes in `tests/agent4/Invoke-Agent4CiGateAudit.ps1`

No check was removed or weakened to pass. Each change follows an intended new behavior in `abed381`; the old and new expected text are recorded here.

| Check | Old expectation (at `5cf80e1`) | New expectation (at `abed381`) | Why |
| --- | --- | --- | --- |
| B2 | forced failed suite fails with no `GATE-COUNTS` line (`-notmatch 'GATE-COUNTS\|'`) | fails with exit != 0, `GATE-COUNTS` present with `policy=FAIL`, `failed >= 1`, `total = passed + skipped + failed`, no `PASS: 141` line, message names the suite and `(exit 1)` | D5: gate now prints `GATE-COUNTS` with `policy=FAIL` before the gate-error exit. |
| B1, B3 | policy message matched with regex on raw child text | message matched on child text with all whitespace removed (`Test-ContainsCompact`) | Console wrapping can split a long policy message or suite name across lines. Count `GATE-SUITE` lines are still parsed line by line. Text and counts unchanged. |
| S4 | Shell change selects affected 144 suites, no ledger | Shell change selects `mode=full`, `suites=153`, `ledger=True`, reason `full-gate path: src/DqixDesktop/Shell/AllFilesPage.cs` | D1. |
| J11 | MR Shell change runs affected 144 suites, no ledger | MR Shell change selects `mode=full`, `suites=153`, `ledger=True`, selection `none`, `LEDGER|run`, reason `full-gate path: src/DqixDesktop/Shell/NewThing.cs` | D1. |
| J1-J6, J10, J14 | full-mode `suites=153` in `CI-SCOPE` not asserted | full-mode cases now assert `CI-SCOPE ... suites=153` | D2. |
| J14 | MR empty diff reason `git diff failed for merge request` | reason `empty merge request diff; fail closed to the full gate` | D3. |
| A7 (new) | none | `test:rom-free-gate` needs `validate:repository` with `optional: true`, and no bare list need | D4. |
| J15 (new) | none | branch push empty diff: full 153, reason `empty branch push diff; fail closed to the full gate` | D3 second message. |
| J16 (new) | none | branch push with a base SHA git cannot resolve must print full-mode `CI-SCOPE` with reason `git diff failed for branch push` | D3 claims a real git failure keeps its own reason; this check keeps that claim honest. It FAILS (D7). |
| J17 (new) | none | `-FullGate` switch: `mode=full suites=153 ledger=True changed=0 reasons=FullGate switch`, selection `none`, `LEDGER|run` | D2 exact claim. |
| E0-E3 (new) | none | real validate-stage allowlist block, extracted verbatim: control passes, gate extra name fails, pipeline extra name fails, empty gate allowlist fails | D6 negative drift cases that Agent 2 did not run. |

Unchanged checks: A1-A6, B0a-B0d, C1-C10, S1-S3, S5-S10, J7-J9, J12, J13.

## Limits of this proof

- No real GitLab pipeline ran from this PC. The audit uses stub repos, stub suites, stub gate and stub git history. No YAML parse was done.
- No real 153-suite gate ran here. B uses the real gate script with 153 stub suites; C uses the real pipeline test stage with a stub gate; D runs the real selector and gate-job scripts.
- The full validate stage cannot run on this PC: `dotnet --version` is 5.0.301 (pin is 10.0.405) and `tools/ffmpeg/ffmpeg.exe` is absent. The D6 drift proof (E0-E3) runs the real allowlist check block from `ci/Run-DqixPipeline.ps1` lines 285-298 verbatim with the same `Fail`/`Passed`/`Write-Step` behavior. It is a partial scan of one real check, not a full validate-stage run.
- The audit J16 defect is shown in a stub repo. No real GitLab job failure was observed.
- These results are automated and headless only. No manual GUI, real ROM, prepared workspace or Blender check was made.

## Reproduce

```bash
T=$(mktemp -d)
git archive abed381 | tar -x -C "$T/rel"   # run inside work/agent4-review-qa-2026-12-26 after creating "$T/rel"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot "$T/rel" -WorkRoot "$T/audit" -OutLog "$T/audit.log"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root "$PWD" -TestRoot "$T/reg"
```

Expected on `8ca7efa`: audit `total=55 pass=54 fail=1` (J16), exit 1; regression `total=12 pass=12 fail=0`, exit 0.
