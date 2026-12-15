# Release evidence checklist, V1.0 Universal Access Acceptance

Date: 2026-12-15. Branch: `release/v1.0-integration` (canonical). Repository:
`https://gitlab.com/ojsauce-group2/dqix-asset-explorer` (SSH remote `gitlab-dqix`).

This checklist lets a reviewer find the exact executable, its source commit, its hash, its
pipeline, its test results and its outstanding limitations without searching old reports. It
records evidence; it does not certify a release. `docs/release/STATUS.md` and
`docs/release/BUILD-RECEIPT.md` keep the current facts.

## 1. Baseline portable executable (pipeline #105)

| Item | Evidence |
|---|---|
| Artifact path | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe` |
| Size | 299,823,958 bytes |
| SHA-256 | `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279` |
| ProductVersion | `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Artifact/CI commit | `915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Effective code commit | `be5faea614c92ef18205510b434f275cfff588c0` |
| Commit difference | `915b7ac8` adds documentation only: `git diff --name-only be5faea..915b7ac8` lists 34 files, all `.md`; no code, test, CI or build file changed. The exe carries the `915b7ac8` commit string, and its behaviour is the `be5faea` code plus no code change. |
| Pipeline | `3201808107` (pipeline #105 on canonical `release/v1.0-integration`) |
| Runner | Windows runner `dqix-windows-jay-pc`, host `JAY` |

### Pipeline #105 jobs

| Job | Job id | Duration | Result |
|---|---|---|---|
| `docs:check` | `18992069721` | 20.448 s | success |
| `smoke:runner` | `18992069722` | 11.954 s | success |
| `validate:repository` | `18992069723` | 23.051 s | success |
| `build:desktop` | `18992069724` | 34.963 s | success |
| `test:rom-free-gate` | `18992069725` | 541.560 s | success; gate PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, total gate metric 525,792 ms |
| `package:portable` | `18992069726` | 130.405 s | success |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

Evidence sources: runner log `C:\Users\johnn\Desktop\dqix-runner\runner.log` for job ids,
durations and results; gate log
`C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-44ddda2b73ae4bf3be605cb7052cc0cd.log`
for the 139-suite result and `GATE-END` line; local file properties and SHA-256 for the exe.

### Artifact access limitation

`dist/artifact.json` from the GitLab job artifact was not readable directly on this PC because the
project API needs a token and this project does not store one. The local file was verified by
path, size, SHA-256 and ProductVersion. The runner log records the successful `package:portable`
job. Direct GitLab job-artifact download remains an unverified external step.

## 2. Gate and test result details

- Gate result: PASS, 139 ROM-free readiness suites, 0 failures, exit 0.
- Skip reports: 14 skip reports from 13 suites (10 suites reported `skipped`; 3 suites ran with an
  internal skip report; `Test-DqixTextureCoverage.ps1` prints two skip lines). A skip is not a pass.
- `Test-DqixPreparationRecovery.ps1` skipped in the clean CI test job because the desktop Release
  DLL is absent. Its local run on a built DLL is separate evidence and is not a CI pass.
- The gate uses synthetic fixtures, not the retail ROM. Synthetic results are not real-ROM
  verification.
- Test result artifact: pipeline `3201808107` uploaded `dist/gate-summary.txt`. It did not upload a
  JUnit report, so GitLab showed zero test cases for that pipeline; see
  [gitlab-ci-reporting-2026-12-15.md](../workbench/gitlab-ci-reporting-2026-12-15.md).

## 3. Changes after the baseline executable

The baseline executable above was built at `915b7ac8`. Later canonical commits do not change that
artifact record:

| Commit | Purpose | In the baseline exe? | Status |
|---|---|---|---|
| `875b9f9c349aa1c476afa60535892ee0877b69d2` | Shared resource accounting contract (`docs/specs/resource-accounting-contract.md`) and specs index | No (documentation only) | Integrated |
| `6ed0f54` | Receipt fields (`PreparationVersion`, inventory SHA-256, schema/version, entry count, generation time, summary location/hash); JUnit XML emission and GitLab upload; required/optional CI separation; `build:linux-portable` `allow_failure: true`; tests | No (built after baseline) | Implemented; local focused checks passed; CI verification tracked below |

A new pipeline from `6ed0f54` was started when that commit was pushed. Its jobs use a later job id
range (`19008096297` and later); the final job list and artifact (if produced) must be added from the
runner log after the pipeline finishes. Until then, `6ed0f54` has no verified portable exe.

## 4. Real-ROM dataset and workspace references

These references are inputs for Agent 2, Agent 3 and Agent 4 acceptance work. They are not proof
that this agent ran real-ROM verification.

| Item | Value |
|---|---|
| Retail ROM | Dragon Quest IX (USA) `YDQE`, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Run copy | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` |
| Accepted workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` |
| Workspace limitation | This workspace was built before the universal inventory stage merged and does **not** contain `UNIVERSAL_INVENTORY`. It cannot demonstrate the new inventory files or new receipt fields. A fresh preparation on the current code is needed for real-ROM inventory evidence. |
| ROM status | Read-only; never modified. No ROM-derived files are committed. |

## 5. Status vocabulary and current evidence

The only allowed status words are: Planned, Implemented, Integrated, Synthetically Verified,
Real-data Verified, Manually Accepted, Certified. A status is promoted only with evidence on the
named commit, executable and dataset.

| Item | Status | Evidence or missing proof |
|---|---|---|
| Baseline exe `915b7ac8ee0d` | Integrated; Synthetically Verified | Pipeline #105 all automatic jobs passed; gate PASS 139 suites; local size/hash/version match. Not Real-data Verified by this agent, not Manually Accepted on this exact file, not Certified. |
| Shared accounting contract | Integrated | `875b9f9` on canonical; defines terms and guarantees; schema v1 lacks summary fields it requires next. |
| Receipt metadata and JUnit report | Implemented; local synthetic checks | `6ed0f54` build 0 errors; `Test-DqixUniversalInventory.ps1` PASS 1006 checks; `Test-DqixPreparationRecovery.ps1` PASS 22 checks with built Release DLL and synthetic NDS fixture; new CI pipeline pending. Not Real-data Verified. |
| Universal Inventory and All Files | Integrated; Synthetically Verified | Existing gate suites (139) and new receipt fixtures pass on synthetic data. Real-ROM All Files acceptance belongs to Agent 2/3 and is not certified here. |
| Release acceptance | Not accepted | Manual `accept:release` job has not run; clean-room gate has not run; no owner screen check of `915b7ac8ee0d` is recorded. |

## 6. Outstanding limitations

- No GitLab API token: pipeline artifacts, job logs and JUnit test-report UI cannot be fetched
  directly from this PC. Runner log and local files are the available evidence.
- `build:linux-portable` is optional and manual; it was not started. Jay must press Play if a
  Linux compile-only result is wanted. No Linux deliverable is approved.
- `accept:release` is manual and tag-only; it has not run.
- Clean-room gate has not been run; `Test-DqixCleanRoom.ps1` targets a retired allowlist.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder comparison.
- Gate skips are honest gaps, not passes; `Test-DqixPreparationRecovery.ps1` skips in clean CI
  without the Release DLL.
- Universal inventory schema v1 does not yet emit `PFE`, `PDR`, `VSL`, `UnexploredBytes` or
  `UnexploredRegions` summary fields. The accounting contract defines them and states that the
  next summary revision must add them. Refused container rows stay visible (known real-ROM example:
  `fat:7514!0..4` refused PAC rows, 85 unlisted children).
- The accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY`; real-ROM verification of
  the inventory files and new receipt fields requires a fresh preparation.
- The baseline exe `915b7ac8ee0d` does not contain the receipt fields or JUnit changes added in
  `6ed0f54`.

## 7. Verification commands

Run from a source checkout at the named commit and use a read-only ROM path:

```powershell
# Baseline executable size, version and SHA-256
(Get-Item 'C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe').Length
(Get-Item 'C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe').VersionInfo.ProductVersion
sha256sum /c/ci/artifacts/DQIXAssetExplorer-915b7ac8ee0d.exe

# Documentation-only delta between effective code and artifact commit
git diff --name-only be5faea614c92ef18205510b434f275cfff588c0..915b7ac8ee0d8f56a199c2769e6a277c8decb413

# Focused synthetic checks (requires a desktop Release build for the recovery receipt test)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixUniversalInventory.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPreparationRecovery.ps1

# Gate with the optional JUnit report
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1 -JunitPath .\dist\gate-junit.xml
```

Expected baseline SHA-256:
`d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`.

## 8. Related records

- [BUILD-RECEIPT.md](BUILD-RECEIPT.md) — build receipt and previous heads.
- [STATUS.md](STATUS.md) — current status and dated history.
- [resource-accounting-contract.md](../specs/resource-accounting-contract.md) — accounting terms,
  reconciliation identities and evidence requirements.
- [universal-inventory-all-files-2026-12-15.md](../workbench/universal-inventory-all-files-2026-12-15.md)
  — Universal Inventory and All Files workflow, guarantees and limits.
- [gitlab-ci-reporting-2026-12-15.md](../workbench/gitlab-ci-reporting-2026-12-15.md) — zero test
  case cause, JUnit implementation and required vs optional CI jobs.
