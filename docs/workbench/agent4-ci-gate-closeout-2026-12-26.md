# Agent 4: CI gate audit closeout (2026-12-26)

Owner: Agent 4 (QA and acceptance).
Release under audit: `release/v1.0-integration` at `56f4a4f` (merge of `7b585fd`, the D7 fix; after `abed381`, which merged `76d2d80`, the D1-D6 fixes).
Work branch: `work/agent4-review-qa-2026-12-26`, merge commit `f6e1524` (parents `3d341d3` and `56f4a4f`).
Agent 4 changed only `tests/agent4/**` and `docs/workbench/agent4-*`. No product code, `ci/**`, gate script or CI YAML was edited. No exe build.

## Final state of D1 to D7

All seven defects are fixed on `56f4a4f`. Each verdict below comes from my own run on the merged tree (`f6e1524`) against an export of `56f4a4f`, not from Agent 2's log.

| Defect | Verdict | Evidence line (my run) |
| --- | --- | --- |
| D1: Shell path selects the full gate | Fixed | S4: `mode=full suites=153 ledger=True reasons=full-gate path: src/DqixDesktop/Shell/AllFilesPage.cs`; J11: `mode=full suites=153 ledger=True selection=none reasons=full-gate path: src/DqixDesktop/Shell/NewThing.cs` |
| D2: full mode prints the real suite count | Fixed | J17: `CI-SCOPE` line `mode=full suites=153 ledger=True changed=0 reasons=FullGate switch`, `selection=none`, `LEDGER|run`; every full-mode J case now has `suites=153` |
| D3: empty diff and git failure have separate reasons | Fixed | J14: `reasons=empty merge request diff; fail closed to the full gate`; J15: `reasons=empty branch push diff; fail closed to the full gate`; J16: `mode=full suites=153 changed=0 ledger=True selection=none reasons=git diff failed for branch push` |
| D4: gate job needs validate:repository optionally | Fixed by static reading only | A7: `needs: - job: "validate:repository" optional: true`; no `needs: ["validate:repository"]` remains. Read from the `.gitlab-ci.yml` text; no YAML parse and no real pipeline. |
| D5: GATE-COUNTS prints before the gate-error exit | Fixed | B2: `exit=1`, `GATE-COUNTS|passed=15|skipped=0|failed=1|total=16|full=1|policy=FAIL`, no `PASS: 141` line |
| D6: allowlist drift fails the validate check | Fixed | E0: `PASS the gate skip allowlist and the pipeline copy match (12 suites)`; E1: `PIPELINE FAILED [validate]: the gate skip allowlist and the pipeline copy differ: only in gate=[Test-DqixDriftExtra.ps1]; only in pipeline=[].`; E2: same with `only in pipeline=[Test-DqixDriftExtra.ps1]`; E3: `PIPELINE FAILED [validate]: the skip allowlist in scripts/Test-DqixPublicReadiness.ps1 is empty or unreadable.` |
| D7: a real git failure aborted the gate job before fail-closed | Fixed | J16 (see D3 row): J16 failed at `abed381` (`exit=1`, no `CI-SCOPE` line, `NativeCommandError` at `ci/Invoke-DqixGateJob.ps1:35`) and passes at `56f4a4f`. Direct stub run, merge request path, base SHA `dddd…`: `CI-SCOPE|mode=full|suites=153|ledger=True|changed=0|reasons=git diff failed for merge request`, `STUB-PIPELINE|stage=test|selection=none`, `LEDGER|run`, exit 0. |

The D7 change is in `Get-GitChangedPaths` only (`ci/Invoke-DqixGateJob.ps1` lines 34-50): it saves `$ErrorActionPreference`, sets `Continue` around the one `git diff` call, restores it in `finally`, judges by `$LASTEXITCODE`, and drops stderr error records from the path list. I read the diff and confirmed the script-wide `Stop` preference is restored after the call.

## Results on the merged tree (`f6e1524`)

| Run | Exact result line | Exit |
| --- | --- | --- |
| `tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot <export of 56f4a4f> -WorkRoot <temp> -OutLog <log>` | `RESULT total=55 pass=55 fail=0 workRoot=C:\Users\johnn\AppData\Local\Temp\a4-closeout-audit\work` | 0 |
| `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root <worktree> -TestRoot <temp>` | `RESULT total=12 pass=12 fail=0 root=C:\Users\johnn\AppData\Local\Temp\a4-closeout-reg` | 0 |

Regression tests, all PASS: 1.1 (1,617 ms), 1.2 (177), 1.3 (908), 1.4 (19,671), 2.1 (632), 2.2 (514), 2.3 (49), 3.1 (14), 3.2 (52), 3.3 (13,569), 4.1 (313), 4.2 (26). Compile 14,452 ms.

Audit checks, all PASS: A1-A7, B0a-B0d, B1, B2, B3, C1-C10, S1-S10, J1-J17, E0-E3.

## Re-checked by me, not from Agent 2's log

- J16 and the D6 drift cases E0-E3, inside the merged-tree audit run above.
- Direct stub run of the merge-request real-git-failure path (`Invoke-DqixGateJob.ps1` in the audit stub repo with `CI_PIPELINE_SOURCE=merge_request_event` and base SHA `dddd…`), output quoted in the D7 row.
- The D7 diff in `ci/Invoke-DqixGateJob.ps1` and section 7 of `docs/workbench/ci-gate-scoping-2026-12-26.md`.

## What was checked only by static reading

- D4: the `needs` entry of `test:rom-free-gate` in `.gitlab-ci.yml` (check A7). I did not parse the YAML and did not see a GitLab job graph. The claim that a docs-only merge request still creates the gate job is read from the rules text only.

## What was not run

- No real GitLab pipeline. No GitLab API token is present, and the audit uses stub repos, stub suites, stub gate, stub pipeline and stub git history.
- No full 153-suite gate on `56f4a4f`. The audit B section runs the real gate script with 153 stub suites; C runs the real pipeline test stage with a stub gate; D runs the real selector and gate-job scripts.
- No real validate stage. `dotnet --version` here is 5.0.301 (pin 10.0.405) and `tools/ffmpeg/ffmpeg.exe` is absent. E0-E3 run the real allowlist check block from `ci/Run-DqixPipeline.ps1` lines 285-298 verbatim. That is a partial scan of one real check, not a full validate-stage run.
- No exe build, no ROM preparation, no clean-room gate, no GUI, ROM, prepared-workspace or Blender check. All results are automated and headless. A skipped suite never counts as a pass.

## Still needs Jay's PC or the GitLab runner

- One real GitLab pipeline run on `56f4a4f` (release branch) to see the job graph, the optional `needs` behavior for a docs-only merge request, and the validate-stage allowlist check pass on the runner.
- One full 153-suite gate run of `56f4a4f` on the runner or Jay's PC (with the pinned .NET SDK and `tools/ffmpeg/ffmpeg.exe`) to confirm `GATE-COUNTS|passed=141|skipped=12|failed=0|total=153|full=1|policy=PASS` on this exact commit.
- Manual GUI and real-ROM checks remain separate gates and are not part of this CI audit.

## Reproduce

```bash
T=$(mktemp -d)
mkdir -p "$T/rel"
git archive 56f4a4f | tar -x -C "$T/rel"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot "$T/rel" -WorkRoot "$T/audit" -OutLog "$T/audit.log"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root "$PWD" -TestRoot "$T/reg"
```

Expected on `f6e1524`: audit `total=55 pass=55 fail=0`, exit 0; regression `total=12 pass=12 fail=0`, exit 0.
