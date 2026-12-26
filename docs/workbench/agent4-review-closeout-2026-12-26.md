# Agent 4 review rerun on release 5cf80e1 (2026-12-26)

Date: 26 December 2026. Branch: `work/agent4-review-qa-2026-12-26`.
Scope: merge `release/v1.0-integration` at `5cf80e1` into the review QA branch, rerun the
12 review regression tests (`tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1`) and the
CI gate audit (`tests/agent4/Invoke-Agent4CiGateAudit.ps1`) against `5cf80e1`.
Only `tests/agent4/**` and `docs/workbench/agent4-*` were written. No production source,
`ci/**`, `scripts/Test-DqixPublicReadiness.ps1` or `.gitlab-ci.yml` was edited. Nothing
was merged into `release/v1.0-integration`.

## Merge

`git merge --no-edit 5cf80e1` made merge commit **`f1d431b`** with no conflicts.
`5cf80e1` holds `afffa8b` (merge of `cb81bc0`: Agent 1 `a74d60b` for 2.3 and 3.2, Agent 3
`ddecf80` scoped preview ledger policy) and the scoped preview manifest commit. Both the
Agent 4 files and all release files are kept.

## Regression tests: 12 of 12 pass

Command (Windows PowerShell 5.1, `-STA`, merged tree at `f1d431b`):

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root <worktree> -TestRoot <temp>
```

Result: `RESULT total=12 pass=12 fail=0`, exit 0. Compile 36,405 ms.

| Test | Result | Time |
| --- | --- | --- |
| 1.1 ROM handoff and metadata without a source | PASS | 1,246 ms |
| 1.2 Member index cache validation | PASS | 271 ms |
| 1.3 Converted/hex export bound to row hash | PASS | 2,355 ms |
| 1.4 Single move failure and batch manifest failure | PASS | 8,710 ms |
| 2.1 OBJ separate vertex/UV indices and opacity key | PASS | 652 ms |
| 2.2 glTF sampler wrap priority | PASS | 439 ms |
| 2.3 Map export uses selected day phase | PASS | 16 ms |
| 3.1 Failed rollback keeps journal | PASS | 43 ms |
| 3.2 Sibling index in preview probe | PASS | 16 ms |
| 3.3 Converted batch cap and dispose cancel | PASS | 19,110 ms |
| 4.1 Visible geometry flag in preview proof | PASS | 297 ms |
| 4.2 Ledger verifier accepts a fixed row | PASS | 20 ms |

The last open findings from the `0c188f1` run, 2.3 and 3.2, now pass: `a74d60b` wires the
panel's `SelectedTimeOfDay` (`src/DqixDesktop/Maps/DqixAreaScenes.cs:3053,3960,3998`) into
`src/DqixDesktop/DqixTextureViewer.cs:6705,6717`, and changes the preview probe's sibling
dependency handling (`tests/coverage/DqixPreviewCompletionProbe.cs`). 2.3 and 3.2 remain
tested as labelled source-contract checks; their full behavioural proof needs the real
ROM/workspace and, for 2.3, Blender. 1.1's picker/CLI handoff part also still needs the
Windows app on Jay's screen and a real ROM. These limits are printed by the test itself.

## CI gate audit: 47 of 47 pass

Tree tested: `git archive 5cf80e1` extracted to a temp folder. Harness:
`tests/agent4/Invoke-Agent4CiGateAudit.ps1` with `-ReleaseRoot <temp>/rel-5cf80e1`.

Result: `RESULT total=47 pass=47 fail=0`, exit 0. No check differs from the 47/47 at
`2e0a6e3`. Reason: `git diff 2e0a6e3 5cf80e1 -- ci scripts/Test-DqixPublicReadiness.ps1
.gitlab-ci.yml tests/registry.json` shows only `ci/Build-DqixCoverageLedger.ps1` changed,
and the harness does not test that file's logic (the ledger verifier is a stub in section D).

Defects D1-D6 from
`docs/workbench/agent4-ci-gate-scoping-audit-2026-12-26.md` are still open on `5cf80e1`
(Agent 2 is fixing them in parallel; this is expected, not a regression):

- D1 Shell change selects 144/153 (`ci/suite-selection.json:65-66`).
- D2 full mode prints `CI-SCOPE suites=0` (`ci/Invoke-DqixGateJob.ps1:105,114`).
- D3 empty diff reported as `git diff failed` (`ci/Invoke-DqixGateJob.ps1:34-38,73,82`).
- D4 docs-only MR includes the gate job that needs absent `validate:repository` (`.gitlab-ci.yml:204,221-234,149-160`; rule reading, not measured).
- D5 no `GATE-COUNTS` on a failed gate (`scripts/Test-DqixPublicReadiness.ps1:516-520,564`).
- D6 duplicated 12-entry skip allowlist (`scripts/Test-DqixPublicReadiness.ps1:187-199`, `ci/Run-DqixPipeline.ps1:438-442`).

## Not run and limits

- No real GitLab pipeline ran; this PC cannot run one. No YAML parse was done.
- No real 153-suite gate ran here; the audit uses the real gate and pipeline scripts with
  stub suites/gate (as before). Agent 2's reported 141/12/153 run was not reproduced.
- No real ROM, no prepared workspace, no GUI check, no Blender, no exe build. Headless
  checks are not manual GUI verification.

## Reproduce

```
git archive 5cf80e1 | tar -x -C <temp>/rel-5cf80e1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot <temp>/rel-5cf80e1 -WorkRoot <temp>/audit -OutLog <temp>/audit.log
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root <worktree> -TestRoot <temp>/regtest
```
