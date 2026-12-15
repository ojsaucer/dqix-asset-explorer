# Release evidence checklist, V1.0 Universal Access Acceptance

Date: 2026-12-15. Branch: `release/v1.0-integration` (canonical). Repository:
`https://gitlab.com/ojsauce-group2/dqix-asset-explorer` (SSH remote `gitlab-dqix`).

This checklist lets a reviewer find the exact executable, its source commit, its hash, its
pipeline, its test results and its outstanding limitations without searching old reports. It
records evidence; it does not certify a release. `docs/release/STATUS.md` and
`docs/release/BUILD-RECEIPT.md` keep the current facts.

## 1. Latest integrated portable executable

| Item | Evidence |
|---|---|
| Artifact path | `C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe` |
| Size | 299,832,150 bytes |
| SHA-256 | `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab` |
| ProductVersion | `1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916`; `path: C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe`; `sha256: 5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`; exit 0 |
| Artifact/source commit | `178ddad67bdacfb606b1cbc426c2bbab4331a916` |
| Included code | `6ed0f54` (preparation receipt metadata, JUnit gate report, CI required/optional separation), `13e6191` (All Files acceptance driver and fixed-name metrics), merged at `44ad09b`; executable code is the same as `44ad09b`. Docs-only contract wording fix `0181a13`, merge `c2a038a` of Agent 2 inventory reports `6dbd212`, workflow note `065fcf7`, and first receipt record `178ddad` are in this head. |
| Artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `178ddad67bda...`, bytes 299,832,150, SHA-256 `5f3d348c...2eab`, VersionReport above, .NET SDK `10.0.405`, `BuiltAtUtc` `2026-12-15T19:57:52Z`, schema 1 |
| Pipeline | `3204123101` on canonical `release/v1.0-integration` |
| Runner | Windows runner `dqix-windows-jay-pc`, host `JAY` |
| Manual GUI checklist exe | This is the exe for Jay's manual checklist in `docs/workbench/gui-acceptance-2026-12-15.md`; no owner manual check is recorded on this exact file |

### Pipeline `3204123101` jobs

| Job | Job id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19010960494` | 15.354 s | success |
| `smoke:runner` | `19010960495` | 12.180 s | success |
| `validate:repository` | `19010960496` | 19.433 s | success |
| `build:desktop` | `19010960497` | 23.734 s | success |
| `test:rom-free-gate` | `19010960498` | 503.185 s | success; gate PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 487,477 ms; `GATE-END 2026-12-15T12:56:19.4120654-07:00` on `JAY`; writes/verifies `dist/gate-junit.xml` and uploads it as the JUnit report |
| `package:portable` | `19010960499` | 95.985 s | success; `dist/artifact.json` matches the exe above |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

Evidence sources: runner log `C:\Users\johnn\Desktop\dqix-runner\runner.log`; gate log
`C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-860117628b5245aa807ecd0bd833a2aa.log`;
gate summary `dist\gate-summary.txt`; `dist\artifact.json`; direct file properties, SHA-256 and
`-Version` output.

## 2. Baseline portable executable (directive baseline, pipeline #105)

This is the executable named in Jay's directive. It was built from code commit `be5faea` plus
`915b7ac8`, which adds documentation only. The later executable above is newer; this baseline
record is kept so older reports and the directive remain traceable.

| Item | Evidence |
|---|---|
| Artifact path | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe` |
| Size | 299,823,958 bytes |
| SHA-256 | `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279` |
| ProductVersion | `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Artifact/CI commit | `915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Effective code commit | `be5faea614c92ef18205510b434f275cfff588c0` |
| Commit difference | `915b7ac8` adds documentation only: `git diff --name-only be5faea..915b7ac8` lists 34 files, all `.md`; no code, test, CI or build file changed. The exe carries the `915b7ac8` commit string, and its behaviour is the `be5faea` code. |
| Pipeline | `3201808107` (pipeline #105 on canonical `release/v1.0-integration`) |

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

Baseline evidence source: runner log and gate log
`C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-44ddda2b73ae4bf3be605cb7052cc0cd.log`.
The baseline `dist/artifact.json` was not fetched (private project API needs a token); local file
properties, SHA-256 and VersionReport match the directive values above, and the runner log records
the successful package job.

## 3. Gate and test result details

- Latest pipeline `3204123101`: PASS, 139 ROM-free readiness suites, 0 failures, exit 0; 14 skip
  reports from 13 suites (same skip set as the earlier pipelines; a skip is not a pass).
  `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL is absent.
- Baseline pipeline #105: same 139-suite PASS and 14 skip reports from 13 suites.
- `Test-DqixPreparationRecovery.ps1` skipped in the clean CI test jobs because the desktop Release
  DLL is absent. Its local run on a built DLL is separate evidence and is not a CI pass.
- The gate uses synthetic fixtures, not the retail ROM. Synthetic results are not real-ROM
  verification.
- CI test reporting: pipeline #105 uploaded only `dist/gate-summary.txt`, so GitLab showed zero
  test cases. `6ed0f54` adds `dist/gate-junit.xml` from the same 139 suite results; pipeline
  `3204123101`'s gate job succeeded after `Run-DqixPipeline` verified that file exists, and
  `.gitlab-ci.yml` uploads it under `artifacts.reports.junit`. The XML file was not left in the
  build folder after the later package job/cleanup, and the GitLab web test count cannot be fetched
  without an API token. Local `Write-JunitReport` sample check produced 4 cases, 1 skip, 1 failure
  and 1 system-err as designed. See
  [gitlab-ci-reporting-2026-12-15.md](../workbench/gitlab-ci-reporting-2026-12-15.md).

## 4. Changes after the baseline executable

| Commit | Purpose | In baseline `915b7ac8` exe? | In latest `178ddad` exe? |
|---|---|---|---|
| `875b9f9c349aa1c476afa60535892ee0877b69d2` | Shared resource accounting contract (`docs/specs/resource-accounting-contract.md`) and specs index | No (docs only) | Documentation only |
| `6ed0f54` | Receipt fields (`PreparationVersion`, inventory SHA-256, schema/version, entry count, generation time, summary location/hash); JUnit XML emission and GitLab upload; required/optional CI separation; `build:linux-portable` `allow_failure: true`; tests | No | Yes |
| `5f382d8` | Release record reconciliation, main README GitLab/portable-exe update, Universal Inventory/All Files workflow and CI reporting notes, this checklist | No (docs only) | Documentation only |
| `d01972b` | Independent V1.0 acceptance QA and performance baseline reports (Agent 4) | No (docs only) | Documentation only |
| `13e6191` | All Files acceptance driver and fixed-name All Files metrics (Agent 3) | No | Yes |
| `d0b12be` | All Files acceptance, extraction, hash and performance reports (Agent 3) | No (docs only) | Documentation only |
| `44ad09b` | Merge integrating the All Files work and reports; built an earlier exe | No | Yes (same executable code) |
| `0181a13` | Correct stale `tdata` PAC wording in the accounting contract and release docs; set `PDR = 0` for this producer; note schema v2 field | No (docs only) | Documentation only |
| `c2a038a` | Merge Agent 2 inventory reconciliation reports (`6dbd212`, six doc files under `docs/workbench/inventory-*`) | No (docs only) | Documentation only |
| `065fcf7` | Correct stale `tdata` PAC example in inventory workflow note; built the previous `065fcf7` exe | No (docs only) | Yes (same executable code) |
| `178ddad` | Record `065fcf7` artifact evidence and point GUI checklist at new exe; built this exe | No (docs only) | Yes (head commit) |

Any docs-only records commit after `178ddad` does not change the exe's code; its embedded commit
string remains `178ddad`.

## 5. Real-ROM dataset and workspace references

These references are inputs for Agent 2, Agent 3 and Agent 4 acceptance work. They are not proof
that this agent ran real-ROM verification.

| Item | Value |
|---|---|
| Retail ROM | Dragon Quest IX (USA) `YDQE`, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Run copy | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` |
| Accepted workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` |
| Canonical real-ROM inventory | 104,031 entries; 8,193 opened containers, 8,191 with children, 0 refused containers; 309 refused non-container rows; inventory 71,842,743 bytes, SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` |
| Workspace limitation | This workspace was built before the universal inventory stage merged and does **not** contain `UNIVERSAL_INVENTORY`. It cannot demonstrate the new inventory files or new receipt fields. A fresh preparation on the current code is needed for real-ROM inventory evidence. |
| Agent reports | Other agents' All Files acceptance, extraction, hash, GUI, separate failed-resource, independent QA and performance reports are in `docs/workbench/` (for example `all-files-acceptance-2026-12-15.md`, `v1-independent-qa-2026-12-15.md`). They are their evidence, not promoted by this checklist. |
| ROM status | Read-only; never modified. No ROM-derived files are committed. |

## 6. Status vocabulary and current evidence

The only allowed status words are: Planned, Implemented, Integrated, Synthetically Verified,
Real-data Verified, Manually Accepted, Certified. A status is promoted only with evidence on the
named commit, executable and dataset.

| Item | Status | Evidence or missing proof |
|---|---|---|
| Latest exe `178ddad67bda` | Integrated; Synthetically Verified | Pipeline `3204123101` all automatic jobs passed; gate PASS 139 suites; local size/hash/version and `dist/artifact.json` match; `-Version` exit 0. Not Real-data Verified by this checklist, not Manually Accepted on this exact file, not Certified. |
| Previous exe `065fcf778aec` | Integrated; Synthetically Verified | Pipeline `3204063774` all automatic jobs passed; gate PASS 139 suites; local size/hash/version and `dist/artifact.json` matched at that build; same executable code. Kept as history. |
| Earlier exe `44ad09b6033a` | Integrated; Synthetically Verified | Pipeline `3203959894` all automatic jobs passed; gate PASS 139 suites; local size/hash/version and `dist/artifact.json` match. Kept as history. |
| Baseline exe `915b7ac8ee0d` | Integrated; Synthetically Verified | Pipeline #105 all automatic jobs passed; gate PASS 139 suites; local size/hash/version match. Predates receipt/JUnit code. |
| Shared accounting contract | Integrated | `875b9f9` on canonical, corrected at `0181a13`: five `tdata` PAC rows are parsed `CountOffset` with 17 children each (85 child rows present); `PDR = 0` for this producer; schema v1 lacks summary fields and `Summary.PartiallyDiscoveredEntries` would be a schema v2 field (not added now). |
| Inventory reconciliation reports | Integrated | Agent 2 branch `a2/inventory-reconciliation-2026-12-15` at `6dbd212` merged at `c2a038a`; six doc files only; measured real-ROM numbers kept (104,031 entries, 8,193 opened containers, 8,191 with children, inventory 71,842,743 bytes, SHA-256 `7087e312...d4802`). |
| Receipt metadata and JUnit report | Integrated; Synthetically Verified | `6ed0f54` code is in latest exe `178ddad` and earlier `065fcf7`/`44ad09b`; local build 0 errors; `Test-DqixUniversalInventory.ps1` PASS 1006 checks; `Test-DqixPreparationRecovery.ps1` PASS 22 checks with built Release DLL and synthetic NDS fixture; CI gate job `19010960498` passed with the JUnit existence guard. Not Real-data Verified. |
| Universal Inventory and All Files | Integrated; Synthetically Verified | Existing gate suites (139) and new receipt fixtures pass on synthetic data. Real-ROM All Files acceptance is covered by other agents' reports in `docs/workbench/`; not certified here. |
| Release acceptance | Not accepted | Manual `accept:release` job has not run; clean-room gate has not run; no owner screen check of `178ddad`, `065fcf7`, `44ad09b` or `915b7ac8` is recorded. Jay must run the manual GUI checklist. |

## 7. Outstanding limitations

- No GitLab API token: GitLab web test-report counts, uploaded JUnit file, pipeline artifacts and
  job logs cannot be fetched directly from this PC. Runner log, build-host `dist/artifact.json`,
  gate log and local files are the available evidence. The baseline `dist/artifact.json` was not
  fetched.
- The CI `dist/gate-junit.xml` was not left in the build folder after the package job/cleanup;
  JUnit emission is proved by the gate job success (which fails if the file is missing), the local
  writer sample check and the `.gitlab-ci.yml` report declaration, not by re-reading the uploaded
  CI XML.
- `build:linux-portable` is optional and manual; it was not started. Jay must press Play if a
  Linux compile-only result is wanted. No Linux deliverable is approved.
- `accept:release` is manual and tag-only; it has not run.
- Clean-room gate has not been run; `Test-DqixCleanRoom.ps1` targets a retired allowlist; draft
  procedures are in `docs/workbench/clean-room-procedure-2026-12-15-agent4.md` and `STATUS.md`.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder comparison.
- Gate skips are honest gaps, not passes; `Test-DqixPreparationRecovery.ps1` skips in clean CI
  without the Release DLL.
- Universal inventory schema v1 does not yet emit `PFE`, `PDR`, `VSL`, `UnexploredBytes` or
  `UnexploredRegions` summary fields. The accounting contract defines them and states that
  `Summary.PartiallyDiscoveredEntries` would be a schema v2 field (not added now). On the
  canonical retail-ROM inventory, `PDR = 0`: all 8,193 discovered containers opened and the
  five `tdata` PAC containers `fat:7514!0..4` are parsed `CountOffset` rows with 17 children
  each (85 child rows present). Refused rows (309 non-container rows) stay visible.
- The accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY`; real-ROM verification of
  the inventory files and new receipt fields requires a fresh preparation.
- The baseline exe `915b7ac8ee0d` does not contain the receipt fields or JUnit changes from
  `6ed0f54`; the latest exe `178ddad67bda` (and earlier `065fcf778aec`/`44ad09b`) does contain that code.
- No manual GUI checklist has run on `178ddad67bda`; Jay must press Play himself on the manual
  checklist. Agent 1 did not open the GUI window.

## 8. Verification commands

Run from a source checkout at the named commit and use a read-only ROM path:

```powershell
# Latest executable size, version, SHA-256 and artifact metadata
(Get-Item 'C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe').Length
(Get-Item 'C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe').VersionInfo.ProductVersion
sha256sum /c/ci/artifacts/DQIXAssetExplorer-178ddad67bda.exe
& 'C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe' -Version
Get-Content 'C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json'

# Baseline executable and documentation-only delta
sha256sum /c/ci/artifacts/DQIXAssetExplorer-915b7ac8ee0d.exe
git diff --name-only be5faea614c92ef18205510b434f275cfff588c0..915b7ac8ee0d8f56a199c2769e6a277c8decb413

# Focused synthetic checks (requires a desktop Release build for the recovery receipt test)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixUniversalInventory.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPreparationRecovery.ps1

# Gate with the optional JUnit report
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1 -JunitPath .\dist\gate-junit.xml
```

Expected latest SHA-256:
`5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`.
Expected previous `065fcf7` SHA-256:
`5ff2cbce983379d60e297c705b721debf8ad6be929e36381615da3df2fbd25df`.
Expected earlier `44ad09b` SHA-256:
`9a56467c9e0d1ddcd0077964fbc79a9c7c8ad824d0b5448794f70613718bdcf7`.
Expected baseline SHA-256:
`d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`.

## 9. Related records

- [BUILD-RECEIPT.md](BUILD-RECEIPT.md) — build receipts for the latest and baseline heads.
- [STATUS.md](STATUS.md) — current status and dated history.
- [resource-accounting-contract.md](../specs/resource-accounting-contract.md) — accounting terms,
  reconciliation identities and evidence requirements.
- [universal-inventory-all-files-2026-12-15.md](../workbench/universal-inventory-all-files-2026-12-15.md)
  — Universal Inventory and All Files workflow, guarantees and limits.
- [gitlab-ci-reporting-2026-12-15.md](../workbench/gitlab-ci-reporting-2026-12-15.md) — zero test
  case cause, JUnit implementation and required vs optional CI jobs.
