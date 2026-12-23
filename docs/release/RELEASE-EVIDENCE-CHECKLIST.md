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
| Artifact path | `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe` |
| Size | 299,869,014 bytes |
| SHA-256 | `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76` |
| ProductVersion | `1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8`; `path: C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`; `sha256: 009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`; exit 0 |
| Artifact/source commit | `6b50b5e5dd60d687708e80c563ddc3388cb367f8` |
| Included code | `6b50b5e` merges `a2/map-links-2026-12-16` (`ba58aba`, 31 `.dat` map-code links), `v1/05-allfiles-batch-fixes` (`4549dcb`, desktop All Files/batch fixes) and `qa/v1-acceptance-2026-12-16` (`92849d9`, clean-room report/ledger) on top of `4aeaaaf` (loader-linked 3D map selector `a77e3a3`, F1 apicula fix `ceefbbd`/`e0faa89`, receipt/JUnit code `6ed0f54`, All Files `13e6191`). |
| Artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `6b50b5e5dd60...`, bytes 299,869,014, SHA-256 `009f95a5...7c76`, VersionReport above, .NET SDK `10.0.405`, `BuiltAtUtc` `2026-12-16T02:24:21Z`, schema 1 |
| Pipeline | `3205338495` on canonical `release/v1.0-integration` |
| Release tag identity (Jay's decision, 2026-12-16) | Jay's words: "tag maps to the build I already checked". The release tag (not created yet) will point at canonical head `69a9549a91cfedb4e297d36eb94a8aee6f6036d1` or a later docs-only head with the same product code as `6b50b5e5dd60`. The accepted build is this exe (`DQIXAssetExplorer-6b50b5e5dd60.exe`, SHA-256 `009f95a5...7c76`). Pipeline `3205438347` on `69a9549` packed `C:\ci\artifacts\DQIXAssetExplorer-69a9549a91cf.exe`, 299,869,014 bytes, SHA-256 `ede5cc538048ab7636298b99fdb208e3366fb3250e709f4725783e7eafebe022`: same size and product code, different only by the embedded commit name. Jay did not re-check the `69a9549a91cf` exe by hand |
| Runner | Windows runner `dqix-windows-jay-pc`, host `JAY` |
| Previous portable exe | `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe`, 299,844,438 bytes, SHA-256 `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`, pipeline `3204991739`; Jay manually passed the map selector on it and the first clean room ran on it (headless steps 0-7 and 9 passed; step 8 NOT TESTED). The 13-step GUI checklist was passed on `178ddad67bda` only. |
| Manual acceptance on this exe | Jay ran this exact exe himself on his own PC on 2026-12-15 19:52 (America/Denver) and reported "it works correctly", then "yes" that he checked all four items: (1) All Files shows the missing-inventory message and the "Build inventory..." button on a workspace with no inventory; (2) batch extract shows a progress bar and Cancel works; (3) the 31 new `.dat` map links show in the 2D to 3D map selector; (4) all 13 steps of the GUI acceptance checklist pass on this build. Scope: those four items only. Not Certified; `accept:release` did not run. Headless clean-room run on this exe from fresh root `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-6b50b5e-2026-12-15`: steps 0-7 and 9 pass; step 8 on-screen NOT TESTED; see [clean-room-6b50b5e-2026-12-15.md](clean-room-6b50b5e-2026-12-15.md). Previous `4aeaaaf46111` result in [clean-room-2026-12-16.md](clean-room-2026-12-16.md). |
| Map selector coverage | Latest head `6b50b5e`: `.dat` map-code loader links (`ba58aba`, opcodes `0x68`/`0x67`) add 31 proven links, giving 450 of 669 3D maps linked and 219 unlinked. Previous `4aeaaaf` coverage was 419 linked / 250 unlinked (417 direct `.bmmp` refs plus world fixed pair `O00a`/`O00b` via `O00M0001`). Single supported match auto-selects; several matches ask the user to choose. Jay manually confirmed the 31 new links show in the selector on `6b50b5e5dd60` on 2026-12-15 19:52; his earlier "Working perfectly!" acceptance was on `4aeaaaf` before those links. |
| F1 real-ROM fresh prep | Proved on `e0faa896b350` (same preparation code): `Test-DqixFreshPreparationCounts.ps1` passed on a new workspace; `Complete: True`, 12 executed stages, checkpoint `validated` and `ArtifactValidated: true`, 16,026 assets, 21,042 occurrences, 21,171 candidate rows, 12,520 review rows, 21,127 images, 0 missing-tool rows, pinned apicula in `Runtime\tools`. Clean room on the `4aeaaaf46111` exe passed headless preparation on a fresh root: 16,026 assets / 21,042 occurrences, 0 missing-tool rows, 104,031 inventory entries, normalized inventory SHA-256 `7087e312...d4802`; clean room on `6b50b5e5dd60` also passed fresh preparation (2,409,247 ms, 12 executed stages, 16,026 / 21,042, 104,031 inventory entries, 0 missing-tool rows, normalized inventory SHA-256 `7087e312...d4802`; see [clean-room-6b50b5e-2026-12-15.md](clean-room-6b50b5e-2026-12-15.md)). |

### Pipeline `3205338495` jobs

| Job | Job id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19020415623` | 13.194 s | success |
| `smoke:runner` | `19020415624` | 11.559 s | success |
| `validate:repository` | `19020415625` | 22.284 s | success |
| `build:desktop` | `19020415626` | 36.410 s | success |
| `test:rom-free-gate` | `19020415627` | 525.625 s | success; gate PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 510,546 ms; `GATE-END 2026-12-15T19:22:47.7776593-07:00` on `JAY`; gate summary records commit `6b50b5e5dd60...`; writes/verifies `dist/gate-junit.xml` and uploads it as the JUnit report |
| `package:portable` | `19020415628` | 92.513 s | success; `dist/artifact.json` matches the exe above |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Pipeline `3205438347` on canonical `69a9549` (docs-only after `6b50b5e`)

| Job | Job id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19021122530` | 11.795 s | success |
| `smoke:runner` | `19021122531` | 9.443 s | success |
| `validate:repository` | `19021122532` | 16.725 s | success |
| `build:desktop` | `19021122533` | 27.494 s | success |
| `test:rom-free-gate` | `19021122534` | 447.555 s | success |
| `package:portable` | `19021122535` | 91.453 s | success; packed `C:\ci\artifacts\DQIXAssetExplorer-69a9549a91cf.exe`, 299,869,014 bytes, SHA-256 `ede5cc538048ab7636298b99fdb208e3366fb3250e709f4725783e7eafebe022` |
| `accept:release` | not run | - | manual tag-only human gate |

Evidence sources: runner log `C:\Users\johnn\Desktop\dqix-runner\runner.log`; gate log
`C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-49df5c4e42904919adf86dc2a47af967.log`;
gate summary `dist\gate-summary.txt`; `dist\artifact.json`; direct file properties, SHA-256 and
`-Version` output; previous fresh check log and workspace under
`C:\Users\johnn\Desktop\v1-acceptance\a1-apicula-2026-12-15\`.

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

- Latest pipeline `3205338495` (commit `6b50b5e`): PASS, 139 ROM-free readiness suites, 0
  failures, exit 0; 14 skip reports from 13 suites (a skip is not a pass).
  `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL is absent.
  Gate metric total 510,546 ms on `JAY`; gate log
  `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-49df5c4e42904919adf86dc2a47af967.log`.
  `docs:check` was scheduled and passed (13.194 s); local docs check also passed on the records commit.
- Previous pipeline `3204991739` (commit `4aeaaaf`): PASS, 139 suites, 0 failures, 14 skip reports
  from 13 suites, exit 0; gate metric total 644,959 ms; gate log
  `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-09d2fbec9d1640e6b52a0e7a5b32a296.log`.
- Map selector: `a77e3a3` merged at `4aeaaaf`; `ba58aba` merges at `6b50b5e` and adds 31 proven
  `.dat` map-code links (coverage 450 of 669 linked, 219 unlinked; opcodes `0x68`/`0x67`), with
  `Test-DqixAreaModelManifest.ps1` and `Test-DqixMapAreaNavigation.ps1` passing in the gate. Jay
  manually confirmed the 31 new `.dat` links show in the 2D to 3D map selector on `6b50b5e5dd60`
  on 2026-12-15 19:52 (before that he passed the map selector on `4aeaaaf46111` with "Working
  perfectly!").
- Desktop fixes `4549dcb` (`b1e70ab`) are in `6b50b5e`: All Files missing-inventory message and
  `Build inventory...` offer, batch extraction off the UI thread with progress/cancel, and the
  PowerShell `$cacheDirectory`/`$CacheDirectory` fix. Worker headless checks passed
  (`Test-DqixAllFilesPage.ps1` 160 checks, `Test-DqixViewerStartup.ps1` 59 checks, helper drift
  5 pairs/18 checks) and the merged gate passed. Jay confirmed the missing-inventory message and
  "Build inventory..." button and the batch progress bar and Cancel on this build on 2026-12-15
  19:52; he confirmed all 13 GUI checklist steps pass on `6b50b5e5dd60` (earlier pass on
  `178ddad67bda`).
- F1 fresh-workspace real-ROM check `Test-DqixFreshPreparationCounts.ps1` passed on the
  `e0faa896b350` exe with 16,026 assets / 21,042 occurrences and zero missing-tool rows; that
  code is included in `6b50b5e5dd60` (and `4aeaaaf46111`).
- Clean room on `6b50b5e5dd60` (fresh root `cleanroom-6b50b5e-2026-12-15`): preparation exit 0,
  2,409,247 ms (40.15 min), 12 executed stages, checkpoint validated (16,026 assets / 21,042
  occurrences), inventory 104,031 entries and normalized canonical SHA-256 `7087e312...d4802`;
  0 missing-tool rows; validate and selfcheck exit 0; PerformanceProbe exit 0 (three window
  metrics not measured); MovieBatch 6 of 6 with reference hashes, 0 staging leftovers; MoviePlay
  1196 frames in 102.575 s; AllFilesPage real-data 162 checks and synthetic 160 checks; map
  probe 17/17 (450 linked / 219 unlinked, 31 new `.dat` links); everything suite 50 checks,
  0 failed; isolation 15/15; step 8 NOT TESTED. Full result:
  [clean-room-6b50b5e-2026-12-15.md](clean-room-6b50b5e-2026-12-15.md).
- Earlier clean room on `4aeaaaf46111` (fresh root `cleanroom-2026-12-16-agent4`): headless
  steps 0-7 and 9 passed; step 8 NOT TESTED; MoviePlay 1196 frames in 102.459 s; map probe
  11/11. Local ROM-free gate on canonical `a2a8f91` passed 139 suites with 0 failures and 14 skip
  reports from 13 suites, exit 0 (933,337 ms). Full result:
  [clean-room-2026-12-16.md](clean-room-2026-12-16.md).
- Pipeline `3204991739` did not schedule `docs:check` because `4aeaaaf` changes no docs file;
  local `ci/Run-DqixPipeline.ps1 -Stage docs` passed on its records commit. Latest pipeline
  `3205338495` did schedule and pass `docs:check`.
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

| Commit | Purpose | In baseline `915b7ac8` exe? | In latest `4aeaaaf` exe? |
|---|---|---|---|
| `4aeaaaf` | Merge `fix/map-area-3d-selector` into canonical; built this exe (Jay passed the map selector on it) | No | Yes (head commit) |
| `a77e3a3` | Filter the 3D map selector to loader-linked areas per 2D map; tests and helper drift updated | No | Yes |
| `ceefbbd` | Fix F1: resolve bundled apicula from workspace tools with SHA-256 check; embed apicula unconditionally; add fresh real-ROM count checks | No | Yes |
| `e0faa89` | Merge `fix/bundled-apicula-toolpath` into canonical; built the prior exe | No | Yes (included) |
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
| `178ddad` | Record `065fcf7` artifact evidence and point GUI checklist at new exe; built that exe (Jay passed the GUI checklist on it) | No (docs only) | Yes (included) |

A later records commit after `4aeaaaf` changes records only. It does not change executable
code; the exe's embedded commit string remains `4aeaaaf`.

## 5. Real-ROM dataset and workspace references

These references are inputs for Agent 2, Agent 3 and Agent 4 acceptance work. They are not proof
that this agent ran real-ROM verification.

| Item | Value |
|---|---|
| Retail ROM | Dragon Quest IX (USA) `YDQE`, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Run copy | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` |
| Accepted workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` |
| Old-exe fresh reproduction | `C:\Users\johnn\Desktop\v1-acceptance\a1-apicula-2026-12-15\ws\a5bbe96f69256d97\b-251d452f2153` (exe `178ddad67bda`, exit 0, `Complete: True`): 9,505 assets / 11,821 occurrences, 11,879 candidates / 16,681 review / 11,879 images, 5,111 missing-tool rows; 2D summary and area manifest totals match the accepted workspace |
| New F1-fixed fresh workspace | `C:\Users\johnn\Desktop\v1-acceptance\a1-apicula-2026-12-15\fresh-fixed\ws\a5bbe96f69256d97\b-251d452f2153` (exe `e0faa896b350`, exit 0, `Complete: True`): 16,026 assets / 21,042 occurrences, 21,171 candidates / 12,520 review / 21,127 images, 0 missing-tool rows, 12 executed stages, 104,031 inventory entries / 8,191 parsed containers |
| Clean-room fresh workspace | `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4\ws\a5bbe96f69256d97\b-251d452f2153` (exe `4aeaaaf46111`, exit 0, `Complete: True`): 16,026 assets / 21,042 occurrences, 104,031 inventory entries, checkpoint 4,517 B, normalized inventory SHA-256 `7087e312...d4802` |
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
| Latest exe `4aeaaaf46111` | Integrated; Synthetically Verified; Real-data Verified (headless); Manually Accepted (map selector only) | Pipeline `3204991739` all five automatic jobs passed; gate PASS 139 suites, 0 failures, 14 skip reports from 13 suites; local size/hash/version and `dist/artifact.json` match; `-Version` exit 0. Clean room headless steps 0-7 and 9 passed on a fresh root (16,026 / 21,042; 104,031 entries; normalized inventory `7087e312...d4802`; MovieBatch 6 of 6; MoviePlay 1196 frames 102.459 s); step 8 NOT TESTED. Jay manually passed the map selector on this exact file with "Working perfectly!". The 13-step GUI checklist was passed on `178ddad67bda`, not yet on this file. Not Certified. |
| Clean-room procedure on `4aeaaaf46111` | Real-data Verified (headless steps 0-7, 9); NOT TESTED step 8 | Fresh root `cleanroom-2026-12-16-agent4`: preparation exit 0, 3,304,893 ms, 12 executed stages, checkpoint 4,517 B validated, inventory 104,031 entries; validate/selfcheck exit 0; PerformanceProbe exit 0; MovieBatch 6 of 6, 0 leftovers; MoviePlay 102.459 s; isolation pass; step 8 on-screen NOT TESTED. Details: [clean-room-2026-12-16.md](clean-room-2026-12-16.md); per-capability ledger: [v1-acceptance-ledger-2026-12-16-agent4.md](../workbench/v1-acceptance-ledger-2026-12-16-agent4.md) |
| Previous exe `e0faa896b350` | Integrated; Synthetically Verified; Real-data Verified | Pipeline `3204467050` all five automatic jobs passed; gate PASS 139 suites; fresh real-ROM headless preparation reached 16,026 assets / 21,042 occurrences with 0 missing-tool rows (`Test-DqixFreshPreparationCounts.ps1` passed). F1 fix code is included in latest `4aeaaaf`. Not Manually Accepted on this exact file. Kept as history. |
| Earlier exe `178ddad67bda` | Integrated; Synthetically Verified; Manually Accepted | Jay passed the 13-step GUI checklist on this exact file. Its fresh real-ROM preparation missed the Nitro candidates (F1: 9,505 / 11,821, 5,111 missing-tool rows); superseded by `e0faa896b350` and then `4aeaaaf46111`. Kept as history. |
| Previous exe `065fcf778aec` | Integrated; Synthetically Verified | Pipeline `3204063774` all automatic jobs passed; gate PASS 139 suites; local size/hash/version and `dist/artifact.json` matched at that build; same executable code. Kept as history. |
| Earlier exe `44ad09b6033a` | Integrated; Synthetically Verified | Pipeline `3203959894` all automatic jobs passed; gate PASS 139 suites; local size/hash/version and `dist/artifact.json` match. Kept as history. |
| Baseline exe `915b7ac8ee0d` | Integrated; Synthetically Verified | Pipeline #105 all automatic jobs passed; gate PASS 139 suites; local size/hash/version match. Predates receipt/JUnit code. |
| Shared accounting contract | Integrated | `875b9f9` on canonical, corrected at `0181a13`: five `tdata` PAC rows are parsed `CountOffset` with 17 children each (85 child rows present); `PDR = 0` for this producer; schema v1 lacks summary fields and `Summary.PartiallyDiscoveredEntries` would be a schema v2 field (not added now). |
| Inventory reconciliation reports | Integrated | Agent 2 branch `a2/inventory-reconciliation-2026-12-15` at `6dbd212` merged at `c2a038a`; six doc files only; measured real-ROM numbers kept (104,031 entries, 8,193 opened containers, 8,191 with children, inventory 71,842,743 bytes, SHA-256 `7087e312...d4802`). |
| Receipt metadata and JUnit report | Integrated; Synthetically Verified | `6ed0f54` code is in latest exe `4aeaaaf` and earlier exes; local build 0 errors; `Test-DqixUniversalInventory.ps1` is in the gate; CI gate job `19017892041` passed with the JUnit existence guard. |
| Universal Inventory and All Files | Integrated; Synthetically Verified | Existing gate suites (139) and new receipt fixtures pass on synthetic data. Real-ROM All Files acceptance is covered by other agents' reports in `docs/workbench/`; not certified here. |
| Release acceptance | Manually Accepted for map selector only; not Certified | Manual `accept:release` job has not run; clean room on `4aeaaaf46111` passed headless steps 0-7 and 9 but step 8 is NOT TESTED; Jay passed the map selector on `4aeaaaf46111` but the 13-step GUI checklist was passed only on `178ddad67bda`. |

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
- Clean-room gate ran once on `4aeaaaf46111` from fresh root `cleanroom-2026-12-16-agent4`:
  headless steps 0-7 and 9 passed; step 8 (on-screen) is NOT TESTED and needs Jay or an
  observer; full clean-room acceptance is not complete until step 8 is observed. Result:
  [clean-room-2026-12-16.md](clean-room-2026-12-16.md). `Test-DqixCleanRoom.ps1` targets a
  retired allowlist; the portable-exe procedure is in
  `docs/workbench/clean-room-procedure-2026-12-15-agent4.md` (its input table still names the
  older `915b7ac8` exe).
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
  `6ed0f54`; the latest exe `4aeaaaf46111` (and earlier `e0faa89`/`178ddad67bda`/`065fcf778aec`/`44ad09b`)
  does contain that code.
- Jay passed the 13-step manual GUI checklist on `178ddad67bda`, not on `4aeaaaf46111`.
  Jay separately passed the map selector on `4aeaaaf46111` with "Working perfectly!"; that is a
  narrower acceptance, not the 13-step checklist. No agent opened the GUI window.
- `docs:check` was not scheduled in pipeline `3204991739` because the merge changed no docs file;
  it ran locally on the records commit and passed.

## 8. Verification commands

Run from a source checkout at the named commit and use a read-only ROM path:

```powershell
# Latest executable size, version, SHA-256 and artifact metadata
(Get-Item 'C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe').Length
(Get-Item 'C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe').VersionInfo.ProductVersion
sha256sum /c/ci/artifacts/DQIXAssetExplorer-4aeaaaf46111.exe
& 'C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe' -Version
Get-Content 'C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json'

# Fresh real-ROM count check (needs the retail ROM and a new root folder)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixFreshPreparationCounts.ps1 `
  -ExePath 'C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe' `
  -RomPath 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds' -Root '<new-folder>'

# Baseline executable and documentation-only delta
sha256sum /c/ci/artifacts/DQIXAssetExplorer-915b7ac8ee0d.exe
git diff --name-only be5faea614c92ef18205510b434f275cfff588c0..915b7ac8ee0d8f56a199c2769e6a277c8decb413

# Focused synthetic checks (requires a desktop Release build for the recovery receipt test)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixUniversalInventory.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPreparationRecovery.ps1

# Gate with the optional JUnit report
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1 -JunitPath .\dist\gate-junit.xml
```

Expected latest SHA-256:
`63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`.
Expected previous `e0faa89` SHA-256:
`9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9`.
Expected previous `178ddad` SHA-256:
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
- [clean-room-2026-12-16.md](clean-room-2026-12-16.md) — clean-room result on `4aeaaaf46111`
  (headless pass; step 8 NOT TESTED).
- [v1-acceptance-ledger-2026-12-16-agent4.md](../workbench/v1-acceptance-ledger-2026-12-16-agent4.md)
  — per-capability status with the exe it was proven on.
- [v1-acceptance-followup-2026-12-15-agent4.md](../workbench/v1-acceptance-followup-2026-12-15-agent4.md)
  — finding F1 (missing apicula during fresh preparation) and the expected counts.
