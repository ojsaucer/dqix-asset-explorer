# V1.0 consolidation ledger, 2026-12-16

Master Agent consolidation record under Jay's 2026-12-16 11:58 directive.
Canonical branch: `release/v1.0-integration`, local HEAD `a47bc27`
(8 commits ahead of remote `24f2be7` at 12:48 MST; push and new pipeline
outcome recorded in the final report). Tag `v1.0.0` is still annotated tag
`5d066a8` -> commit `300922a`, unchanged. No exe was built or packaged, no
`accept:release`, no feature work, and Jay's desktop, accepted workspace and
ROM were not touched.

## 1. Four phases

| Phase | Directive scope | Status | Evidence and remaining work |
| --- | --- | --- | --- |
| Phase 1 Stabilization | Review integration branch; complete pipeline #150; resolve regressions; review v1/10 and v1/11; integrate completed work | IN PROGRESS | Ready branches merged in the required order: battle-action `4cf680b`, event-script `f77399b`, viewer-gap-closeout `134a12d`, QA realdata proof `a47bc27`. v1/10 `985141c` and v1/11 `c7b75d0` were already merged before this round. Focused checks pass on the merged tree except the pre-existing external-library Font test. The new canonical pipeline for `a47bc27` is not yet verified here; remote head at writing is `24f2be7`, whose pipeline `3209369039` is green. `v1/16-viewer-wiring` stays in flight and unmerged. |
| Phase 2 Coverage completion | Inventory routing audit; 27-family classification; verify preview/export; identify unsupported categories | NOT COMPLETE | Inventory accounting and 53-row/27-family reconciliation are complete. Family-level preview: 2 proven / 17 partial / 8 no-viewer. 5 families / 455 rows still need a viewer; routing for script, unknown `.bats`, battle-action and event-script is not wired in the main window until `v1/16-viewer-wiring` is reviewed. Export verification is not complete for all 27 families. |
| Phase 3 Performance and UX | Baseline; address largest measured bottlenecks; verify navigation and export workflows; regression testing | PARTIAL | Earlier merged gate/pipeline work (`v1/09`, `v1/12`, `v1/13`) is in canonical. `24f2be7` pipeline `3209369039` gate job 307.44 s, gate wall 285,157 ms, 139 suites, 14 skip reports from 13 suites. No fresh UX/clean-room acceptance exists for `a47bc27`; Agent 4's standalone acceptance plan is on unmerged `v1/17-a3-a4-consolidation`. |
| Phase 4 Release acceptance | Build portable Windows app; clean Windows test; verify critical workflows; final coverage and readiness reports | NOT STARTED | No portable exe on current canonical. Latest exe is old `6b50b5e5dd60` from 2026-12-15; clean-room step 8 remains NOT TESTED on that exe; nothing is Certified. `accept:release` not run; tag not moved. |

## 2. Roles and current branches

| Role | Ownership | Current branch / head | State |
| --- | --- | --- | --- |
| Master | Integration, prioritization, release decisions, merge commits, unified ledger | `release/v1.0-integration` `a47bc27` | Ahead 8 of remote `24f2be7`; push pending; all four ready branches merged; ledger uncommitted at writing |
| Agent 1 All Files, Inventory & Routing | Main window routing, All Files page/browser, default section, main-window tests | Remote `v1/16-viewer-wiring` `eb4d652`; local worktree `v1-07` at `eb4d652` | IN FLIGHT: 2 commits ahead, 7 behind; wires script, event-script and packaged gameplay rows into the viewer; DO NOT MERGE until its turn ends. Earlier `v1/11-allfiles-routing-gaps` `f7808cf` merged. |
| Agent 2 Viewer Completeness & Export | Viewer readers/panels, coverage matrix/audit, export verification | Remote `v1/17-viewer-export-audit` `627783e` (docs commit, 1 ahead); local branch `v1/18-viewer-export-closeout` `bc6e688` (same subject, local only) | New audit/export branch not in the ready merge list; pending Master review. Viewer panels from `v1/14-script-viewer`, `v1/15-battle-action-viewer`, `v1/16-event-script-viewer`, and gap closeout are merged. |
| Agent 3 Performance, ROM-free gate & CI/CD | Gate/CI, `.gitlab-ci.yml`, `ci/`, pipeline audit | Remote `v1/17-a3-a4-consolidation` `a26bf6a` (docs-only audit); local branch `v1/18-ci-reliability-and-speedup` at `24f2be7` (no commits ahead) | Audit report written on unmerged `a26bf6a`; branch merges cleanly into `a47bc27` but is not in the listed ready set. New local `v1/18` branch has no work yet. |
| Agent 4 Windows UX and QA acceptance | Acceptance ledger, release docs, registry QA notes, standalone acceptance | `qa/v1-acceptance-2026-12-16` `a0d0ac7` merged earlier; standalone plan on `a26bf6a` | No separate branch or report from Agent 4 reproducing the 139-suite keyboard-editing CI result was found at writing. The standalone acceptance plan records the old-exe acceptance baseline and remaining work; Agent 3's audit independently read the runner workspace/gate log. |

## 3. Ready branch integration record

All four branches were reviewed by diff before merge. `git diff --check` is clean.
The `DqixGameplayData.cs` conflict expected with `v1/14-script-viewer` did not occur:
canonical `24f2be7` already equaled chain base `92c0c60` for that file and the
battle/event branches append disjoint sections.

| Branch | Reviewed commit | Merge commit | Change summary | Conflicts and resolution |
| --- | --- | --- | --- | --- |
| `v1/15-battle-action-viewer` | `55b4a59` (base `92c0c60`) | `4cf680b` | 1,011/1,011 BACT rows parsed and rendered in `DqixGameplayData.cs`; evidence doc, matrix/audit updates | Clean; all panels kept; latest docs numbers retained |
| `v1/16-event-script-viewer` | `7f1181c` (base `55b4a59`) | `f77399b` | 736/736 SB2 rows parsed and rendered in `DqixGameplayData.cs`; evidence doc, matrix/audit updates | Clean; all panels kept |
| `v1/14-viewer-gap-closeout` | `7227bf9` | `134a12d` | MES font reader + Fonts preview; NCER-only single-set cell preview; exact collision row selection; `Proofs()` refresh; `DqixAreaScenes.cs`, `DqixCensusRules.cs`, `DqixFonts.cs`, `DqixNitroCellView.cs`, paired `src/DqixDesktop/DqixTextureViewer.cs`, `Test-DqixAllFilesPage.ps1` (+163 lines), drift baseline | Only conflict: `Test-DqixAllFilesPage.ps1` adjacent inserted blocks. Kept both the HEAD route-coverage block and the v1/14 synthetic MES/cell/collision/proof block. Paired helper changed, so refreshed `tests/workbench/helper-port-drift.json`: `DqixTextureViewer.cs` 4,431 differing lines in 203 hunks, SHA `5f13b4200becaa6e` (was 4,411 / 206 / `85b4849d`). |
| `v1/16-qa-realdata-viewer-proof` | `662b05c` (base `24f2be7`) | `a47bc27` | QA 53-row/27-family inventory reconciliation; registry SpritePreview notes; `docs/workbench/script-viewer-2026-12-16.md`, audit, `tests/registry.json` | Conflict in `docs/workbench/viewer-coverage-audit-2026-12-16.md` top accounting block. Resolved using both accounting levels with post-merge numbers: family proven 2 / partial 17 / no-viewer 8; row-level 1,763 / 93,687 / 8,581; totals 104,031. Updated script-viewer and remaining no-viewer lists from "pending battle-action" to merged status. |

Net diff from `24f2be7` through `a47bc27`: 14 files changed, 2,243 insertions,
380 deletions. Commits in this round: `4cf680b`, `f77399b`, `134a12d`, `a47bc27`
(merge commits) plus the four worker commits `55b4a59`, `7227bf9`, `662b05c`,
`7f1181c`.

## 4. Open branches and state

Remote active open branches (not merged into `a47bc27`):

| Branch | Head | Ahead/behind | State |
| --- | --- | ---: | --- |
| `phase0/a2-model-line` | `9017292` | +13 / -274 | Old experimental model line; not in ready set; no merge |
| `v1/01-infrastructure` | `734ff45` | +8 / -480 | Old WIP branch; not in ready set; no merge |
| `v1/03-census` | `58d0250` | +39 / -467 | Old census WIP; not in ready set; no merge |
| `v1/04-qa` | `fce8864` | +41 / -314 | Old QA WIP; not in ready set; no merge |
| `v1/04-shell` | `16b9d64` | +46 / -482 | Old shell WIP; not in ready set; no merge |
| `v1/06-desktop` | `a8cbc20` | +1 / -516 | Commit says WIP, unmerged and unreviewed; no merge |
| `v1/16-viewer-wiring` | `eb4d652` | +2 / -7 | IN FLIGHT (Agent 1); do not merge until its turn ends; remote matches local worktree, clean |
| `v1/17-a3-a4-consolidation` | `a26bf6a` | +1 / -8 | Agent 3 audit + Agent 4 standalone plan, docs only; reviewed, merges cleanly, but not in listed ready set; pending Master/Jay review |
| `v1/17-viewer-export-audit` | `627783e` | +1 / -8 | Agent 2 coverage/export audit, docs only; pending review; not merged |

Local-only open branches: `v1/18-viewer-export-closeout` `bc6e688` (1 commit
ahead, same subject/tree change as `627783e`; not pushed/merged) and
`v1/18-ci-reliability-and-speedup` at `24f2be7` (branch only, no commits ahead).
Other local branches are already merged or archives.

Merged remote branches (31 names, no merge action left): `master`,
`feat/all-files-universal-access`, `perf/gate-speed-and-load-metrics-2026-12-15`,
`qa/v1-acceptance-2026-12-15`, `qa/v1-acceptance-2026-12-16`,
`a2/all-files-resource-contract-2026-12-15`, `a2/inventory-reconciliation-2026-12-15`,
`a2/map-links-2026-12-16`, `a3/all-files-acceptance-2026-12-15`,
`v1/05-allfiles-batch-fixes`, `v1/07-allfiles-default-viewer-link`,
`v1/08-viewer-coverage-audit`, `v1/09-pipeline-speed`,
`v1/10-viewer-frame-previews`, `v1/11-allfiles-routing-gaps`, `v1/12-gate-suite-speed`,
`v1/13-gate-top-suites`, `v1/14-script-viewer`, `v1/14-viewer-gap-closeout`,
`v1/15-battle-action-viewer`, `v1/15-qa-viewer-checks`, `v1/16-event-script-viewer`,
`v1/16-qa-realdata-viewer-proof`.

Archived/checkpoint refs (not merge candidates):
22 `archive/*` refs: `initial-root-5e36378@5e36378`,
`stash-csharp-migration-2026-12-10-0403@7e8cfd9`,
`stash-csharp-migration-2026-12-10-0403b@3aef4db`,
`stash-csharp-migration-2026-12-10-0404@dacaca9`,
`stash-csharp-migration-2026-12-11-0417@854beac`,
`stash-csharp-migration-2026-12-11-0432@8dd7f1e`,
`stash-csharp-migration-2026-12-11-0432-full@39fcb58`,
`stash-csharp-migration-2026-12-11-1116@28280f8`,
`stash-master-2026-10-16-1536@3379c63`, `stash-master-2026-10-18-0150@31586f2`,
`stash-master-2026-10-18-0317@317fba4`, `stash-master-2026-10-18-0449@667c0fd`,
`stash-master-2026-10-18-0454@5e299fb`, `stash-master-2026-10-18-1815@5ddd5b7`,
`stash-release-v1.0-integration-2026-12-12-0339@77dfb4b`,
`stash-v1-03-census-2026-12-12-0318@c23e159`,
`superseded-a1-integration-bb0981b@bb0981b`,
`superseded-csharp-migration-184b992@184b992`,
`superseded-csharp-migration-1d35571@1d35571`,
`superseded-csharp-migration-5cf3109@5cf3109`,
`superseded-csharp-migration-5daf032@5daf032`,
`superseded-master-c518634@c518634`. Two `checkpoint/*` refs:
`root-uncommitted-2026-12-13@7e652e1` and `v1-07-audio-2026-12-13@389945d`.

## 5. Coverage accounting rules and current numbers

Rules: the five terms stay separate and never combine into one percentage; every
percentage names its denominator; 104,031 is the census/inventory row population
and is not 104,031 fully supported assets. Family-level and row-level preview
counts must not be added together. Synthetic tests are not coverage evidence.
Skips are not passes. `proven` requires a real-data run plus an existing viewer
host; a partial run is `partial`; no reader/viewer is `no-viewer`.

Inventory basis: `universal-inventory.json` SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`,
104,031 rows (7,516 ROM files / 89,044 archive members / 8 non-FAT regions /
7,463 gaps; 96,568 non-gap rows). QA reconciled all 53 category-format CSV rows
and all 27 family totals against this file.

| Coverage term | Named denominator | Current measured status | Limit / evidence |
| --- | --- | --- | --- |
| Inventory coverage | 104,031 inventory rows | **104,031 / 104,031 rows accounted = 100% of inventory accounting** | Accounting traceability only, not support. Rows include 7,463 unreferenced gaps, 8,574 unknown, 504 wrapper-only, 309 refused. Inventory structure: 8,193/8,193 containers opened, 0 refused. |
| Extraction coverage | No full-inventory percentage claimed | **Sample only on old exe `6b50b5e5dd60`: 111 / 111 sampled rows hash-verified** (11 individual + 100-row batch), 8,193/8,193 containers opened, 22 refusal/error cases | No full 104,031-row extraction run; current `a47bc27` not re-verified in clean room/exe. Do not state a 104,031-row extraction percent. |
| Preview coverage (family level) | 27 families / 104,031 rows; non-gap denominator 96,568 | **Proven: 2 families / 1,763 rows = 1.69% of 104,031 / 1.83% of 96,568** (`texture` 1,495, `minimap` 268). **Partial: 17 families / 94,307 rows = 90.65% all / 97.66% non-gap**. **No-viewer: 8 families / 7,961 rows = 7.65% all / 0.52% non-gap** | No-viewer includes non-assets `unreferenced` 7,463 + `code` 42 + `rom-region` 1 = 7,506 rows. Remaining viewer targets: **5 families / 455 rows** (`data-table` 303, `effect-table` 107, `screen-layer` 38, `sound-defines` 4, `minimap-manifest` 3). |
| Preview coverage (row level) | 53 category-format CSV rows / 104,031 rows | **Proven 1,763 / partial 93,687 / no-viewer 8,581 rows** (sum 104,031) | Difference from family level is 620 rows: 13 refused `script`/DAT rows + 607 unresolved `unknown` rows; both levels total 104,031. Merged panel components for script, unknown `.bats`, battle-action and event-script still lack main-window routing until `v1/16-viewer-wiring`. |
| Export coverage | Per-family catalog/inventory denominators; no combined percent | Texture **2,226 / 2,226 catalog `.nsbtx` exported** (46,146 PNG, 0 refused; inventory 1,495 rows not row-joined); model **13,108 / 13,114 catalog exported** (6 named refused; inventory 8,822 not joined); map **3 exported** (catalog basis 3 of 664); movie **6 / 6 exported/decoded** | Not verified for every claimed viewer or every family; no 104,031-row export proof. Agent 2's export audit branch `v1/17-viewer-export-audit` is unmerged/pending review. |
| Verification coverage | Current canonical `a47bc27` and 27 families | **2 / 27 families have real-data proven preview**; QA reconciliation 53/53 format rows and 27/27 family totals; manual acceptance exists only for old exe `6b50b5e5dd60`; clean-room headless steps 0-7 and 9 passed on old exe, **step 8 NOT TESTED**; nothing Certified | No exe or clean-room run on `a47bc27`; latest `24f2be7` CI gate PASS 139 suites with 14 skip reports from 13 suites (skips not passes). Current-head evidence is focused tests only until the new pipeline finishes. |

## 6. Shared-file ownership and overlaps

| Owner | Owned files / overlap | Conflict or handoff |
| --- | --- | --- |
| Agent 1 All Files / main window | `src/DqixDesktop/DqixTextureViewer.cs`, `src/DqixDesktop/Shell/AllFilesPage.cs`, `DqixAllFilesBrowser.cs`, `Test-DqixAllFilesPage.ps1`; in-flight `v1/16-viewer-wiring` also touches these + `DqixTextureViewer.cs`, matrix | Owns the still-in-flight wiring of script/event-script/battle-action/packaged gameplay rows. Do not edit these files while that branch is in flight. v1/14 also changed the paired `src/DqixDesktop/DqixTextureViewer.cs` (74 lines), requiring the drift baseline refresh; this is a shared-file overlap to coordinate on the next main-window merge. |
| Agent 2 viewers / coverage | `DqixGameplayData.cs`, `DqixFonts.cs`, `DqixNitroCellView.cs`, `DqixAreaScenes.cs`, `DqixCensusRules.cs`, coverage matrix/audit/script/battle/event docs | Battle-action and event-script both edit `DqixGameplayData.cs` in disjoint sections; no conflict occurred. v1/14 and QA touch coverage docs and matrix; QA conflict resolved. `v1/17-viewer-export-audit` and local `v1/18-viewer-export-closeout` touch coverage docs again and need rebase/review after canonical advances. |
| Agent 3 gate / CI | `.gitlab-ci.yml`, `ci/`, `Test-DqixPublicReadiness.ps1`/gate docs (`pipeline-speed-2026-12-16.md`, `helper-compile-cache.md`) | No overlap in this merge round; v1/09/v1/12/v1/13 gate changes were already merged. New audit on `v1/17-a3-a4-consolidation` only adds two docs files and merges cleanly. |
| Agent 4 QA / acceptance | `tests/registry.json` QA notes, `docs/workbench/v1-acceptance-ledger-2026-12-16-agent4.md`, release docs, standalone plan | v1/16 QA proof changed registry SpritePreview notes; Agent 1 previously changed the All Files registry count, so registry notes are shared. QA audit conflict with Agent 2 docs resolved; standalone plan sits on unmerged `a26bf6a`. |
| Master | `docs/workbench/v1-consolidation-ledger-2026-12-16.md`, merge commits, branch integration | Only merge point; no direct feature edits. |

Actual conflicts resolved this round: `Test-DqixAllFilesPage.ps1` (v1/14 vs
canonical v1/15/v1/11 blocks) and `docs/workbench/viewer-coverage-audit-2026-12-16.md`
(QA proof vs post-battle/event canonical). No `DqixGameplayData.cs` conflict.

## 7. Pipeline #147 and #150 mapping, latest canonical evidence

Hard anchor: pipeline **#105 = `3201808107`** on canonical `915b7ac`
(`docs/release/BUILD-RECEIPT.md`, `RELEASE-EVIDENCE-CHECKLIST.md`). The Windows
runner log (`C:\Users\johnn\Desktop\dqix-runner\runner.log`) records 53 distinct
project pipelines from `3201808107` through `3209530524`, in order. The runner
only logs pipelines that start a job; auto-canceled pipelines never started are
not in the log, so a raw count is a lower bound on GitLab IIDs.

Best-supported mapping for Jay's labels:

| Jay's label | Pipeline ID | Ref / commit | Evidence |
| --- | --- | --- | --- |
| #147 | `3209113220` | Canonical; runner checkout reflog `3685d08` at 10:52:03 | Gate job `test:rom-free-gate` failed exit status 1 after 61.59 s; gate log `cd910...` starts 10:55:26, `Test-DqixKeyboardEditing.ps1` exit 1 after 33,048 ms (`Owned UI readiness timed out.`) |
| #148 (candidate) | `3209170212` | `v1/10-viewer-frame-previews` | Light docs/smoke pipeline |
| #149 (candidate) | `3209190717` | `v1/11-allfiles-routing-gaps` | Light docs/smoke pipeline |
| #150 | `3209220247` | Canonical; runner checkout reflog `1f3f823` at 11:16:59 | First green canonical after keyboard fix: gate job 442.87 s, gate log `d9b15d...` 11:20:22-11:27:22, wall 420,042 ms, 139 suites, 14 skip reports, keyboard-editing 17,148 ms exit 0 |
| #153 (candidate) | `3209263092` | Canonical | Green gate job 343.26 s |
| #154 (candidate) | `3209316944` | Canonical | Green gate job 391.35 s |
| #155 (candidate) | `3209346538` | Canonical | Gate job canceled after 613.53 s by newer push |
| #158 (candidate) | `3209369039` | Canonical `24f2be7` | Latest verified green pipeline: jobs smoke 11.73 s, validate 22.86 s, build 27.68 s, gate 307.44 s; gate log `10f44e8...` 12:03:59-12:08:44, wall 285,157 ms, 139 suites, 14 skip reports from 13 suites, keyboard 12,446 ms exit 0 |

Why this mapping: #147 is described as the keyboard-editing regression pipeline
and #150 as the pipeline after that fix. The observed sequence from the #105
anchor requires **7 unlogged auto-canceled pipelines before `3209113220`** for
`3209113220` to be #147; with that same offset, `3209220247` is exactly #150
(three observed increments later: v1/10 light, v1/11 light, canonical green).
The zero-hidden alternative would make #147 = `3209316944` and #150 =
`3209352214` (a light branch pipeline), but `3209316944` passed keyboard-editing
in 18,994 ms, so it does not match Jay's "keyboard-editing regression" label.

Limits and rejected inference: GitLab API for the private project remains
unavailable (404/302, no token/glab), so the IID mapping is inferred, not an API
read. Agent 3's report on `v1/17-a3-a4-consolidation` proposes `#147 =
3209369039` and `#150 = 3209410299` from active pipeline refs observed around
12:06; that cannot be squared with the #105 anchor count (46 observed
pipelines after #105 already place `3209369039` at #151 at minimum, before any
hidden auto-cancels). Treat Agent 3's four IDs as observed active refs, not
verified IID labels. Confirm with GitLab UI or a read-only token.

Latest canonical `3209369039` on `24f2be7`: confirmed green by the runner log
(job durations above) and gate log `dqix-pipeline-gate-10f44e81748c4f8e811254919b480e01.log`
(139 suites PASS, 14 skip reports, `GATE-END|2026-12-16T12:08:44.6101248-07:00|285157|JAY`).
This is the independent runner evidence for the 139-suite keyboard-editing
result; no local rerun was substituted. Agent 4 had no separate CI-reproduction
report at writing, so this ledger uses the runner evidence plus Agent 3's audit
and did not duplicate a repro. The standalone acceptance plan on `a26bf6a` is
recorded as a plan, not executed acceptance.

## 8. Final release gate checklist

Checklist copied from the directive:

> Final release gate: all boxes required by Master before declaring v1.0 complete: complete inventory accounting traceable; every entry documented routing outcome; all 27 families evidence-backed classification; claimed viewers verified preview; claimed exports tested; no critical navigation defects; no unresolved critical regressions; GitLab CI required release jobs pass; portable exe builds; clean-environment Windows acceptance passes; install and first-launch instructions complete; final coverage report and release notes published.

| # | Required box | Status | Evidence |
| ---: | --- | --- | --- |
| 1 | Complete inventory accounting traceable | MET (accounting only) | 104,031/104,031 rows traceable to `universal-inventory.json` SHA `7087e312...`; 53/53 CSV rows and 27/27 family totals reconciled by QA. Not a support claim. |
| 2 | Every entry documented routing outcome | NOT MET | Family/format matrix documents outcomes, but main-window routing for script, unknown `.bats`, battle-action and event-script is pending `v1/16-viewer-wiring`; 5 families / 455 rows have no viewer; per-entry routing outcome is not complete. |
| 3 | All 27 families evidence-backed classification | PARTIAL | 27/27 families have evidence-backed status in matrix/audit (2 proven, 17 partial, 8 no-viewer) and QA count reconciliation; directive's Fully supported/Export only/Unsupported/Unverified split with export verdict is not applied to all families. |
| 4 | Claimed viewers verified preview | NOT MET | Only 2/27 families have real-data proven preview; 17 partial; 8 no-viewer; merged panels for script/battle/event/unknown not routed in main window and no GUI check; 14 skip reports remain in gate. |
| 5 | Claimed exports tested | NOT MET | Only listed per-family exports have evidence (texture catalog 2,226/2,226; model catalog 13,108/13,114; map 3; movie 6/6); no all-family/104,031-row export verification; `v1/17-viewer-export-audit` unmerged. |
| 6 | No critical navigation defects | NOT VERIFIED | No fresh GUI/clean-room navigation acceptance on `a47bc27`; open wiring branch and `.mes`/route history require retest; only old-exe manual acceptance exists. |
| 7 | No unresolved critical regressions | PARTIAL | `24f2be7` pipeline `3209369039` green 139 suites; keyboard-editing fixed (12,446 ms exit 0); merged-head focused tests pass, but new canonical pipeline result pending at writing. |
| 8 | GitLab CI required release jobs pass | NOT MET (for merged head) | `24f2be7` required jobs passed in `3209369039`; `a47bc27` pipeline not yet verified; `accept:release` not run; optional package not run. |
| 9 | Portable exe builds | NOT MET | No exe/package build on current canonical; latest exe is old `6b50b5e5dd60`; Phase 4 portable build needs Jay's escalation, not done early. |
| 10 | Clean-environment Windows acceptance passes | NOT MET | Clean-room headless steps 0-7 and 9 passed only on old `6b50b5e5dd60`; step 8 NOT TESTED; no clean-room run on consolidating head. |
| 11 | Install and first-launch instructions complete | NOT VERIFIED | Existing release/install docs predate this consolidation and have not been re-audited against a fresh portable exe; Agent 4 standalone plan lists remaining acceptance steps. |
| 12 | Final coverage report and release notes published | NOT MET | Workbench coverage audit/matrix and this ledger exist; no final published coverage report or updated release notes for the consolidated head. |

## 9. Tests executed on this consolidation

Earlier post-battle/event checks on tree `f77399b`: `CompileAll2.ps1` exit 0;
`Test-DqixGameplayData.ps1` 38 checks exit 0; `Test-DqixWorkers.ps1` 32 checks
exit 0; `Test-DqixTestRegistry.ps1` 2,973 checks exit 0; `Test-DqixHelperDrift.ps1`
18 checks exit 0.

Final merged tree `a47bc27`:

| Check | Result | Measured |
| --- | --- | --- |
| `CompileAll2.ps1` | PASS exit 0 | 5,109 ms |
| `Test-DqixGameplayData.ps1` | PASS 38 checks | 25,410 ms |
| `Test-DqixWorkers.ps1` | PASS 32 checks | 24,637 ms |
| `Test-DqixAllFilesPage.ps1` | PASS 292 checks, synthetic gate fixture | 8,538 ms (9,596 ms on v1/14 tree) |
| `Test-DqixNitroCell.ps1` | PASS 352 checks | 165,047 ms |
| `Test-DqixMapAreaAutoSelect.ps1` | PASS 25 assertions | 14,718 ms |
| `Test-DqixAreaScenes.ps1 -SkipRealAreas -SkipUI` | PASS 11 checks | 7,613 ms |
| `Test-DqixTestRegistry.ps1` | PASS 2,973 checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified) | 1,882 ms (2,012 ms on v1/14 tree) |
| `Test-DqixHelperDrift.ps1` | PASS 18 checks; 5 helper pairs | 3,420 ms |
| `ci/Run-DqixPipeline.ps1 -Stage docs` | PASS 1 check | 2,213 ms |
| `git diff --check` | clean | exit 0 |
| `Test-DqixFonts.ps1` | FAIL exit 1 | 4,972 ms; `FONT_MASK_LIBRARY\manifest.json` missing (pre-existing external private package; not in gate, `Gate: false`; not caused by merge). Font MES/preview changes are covered by the 292-check AllFilesPage synthetic block. |

Not run: full 139-suite ROM-free gate locally on `a47bc27`, new exe
build/package, clean-room/GUI acceptance, real-ROM acceptance, `accept:release`.
Synthetic checks are not real-data coverage evidence.

## 10. Remaining defects and risks

- No new canonical CI pipeline green yet for `a47bc27`; pipeline #147/#150 IID
  mapping is inferred, not API-verified; Agent 3's candidate mapping conflicts
  with the #105 anchor count.
- Routing for script, unknown `.bats`, battle-action and event-script panels
  waits on in-flight `v1/16-viewer-wiring`; 5 families / 455 rows still have no
  viewer; several partial families lack whole-family preview or per-row joins.
- Export evidence uses catalog denominators for texture/model/map and does not
  match inventory rows; no all-family export verification.
- Full 104,031-row extraction is not proven; current evidence is sampled on the
  older exe; clean-room step 8 remains NOT TESTED; nothing Certified.
- `Test-DqixFonts.ps1` needs absent private `FONT_MASK_LIBRARY`; 14 skip reports
  from 13 suites remain in the ROM-free gate (skips are not passes).
- `v1/16-viewer-wiring` must not be touched/merged until its turn ends; Agent 1
  and Agent 2 branches overlap main-window/coverage docs and need conflict checks
  after canonical advances.
- No portable build/package was done; Phase 4 build is a Jay decision.

## 11. Exact next action

1. Commit this ledger, push `release/v1.0-integration` to `gitlab-dqix` (GitHub
   mirror optional), and verify the new canonical pipeline's required jobs and
   gate log are green; record its pipeline ID and outcome.
2. Review `v1/16-viewer-wiring` only after its turn ends (full diff, routing
   tests, drift/registry checks, conflict resolution); then review Agent 2's
   `v1/17-viewer-export-audit`/`v1/18-viewer-export-closeout` and Agent 3/4's
   `v1/17-a3-a4-consolidation` docs branch if accepted.
3. Complete Phase 2 coverage/routing handoffs and export verification; then ask
   Jay to authorize a fresh portable Phase 4 build, clean-room step 8 and full
   Windows acceptance before any release declaration. Do not run `accept:release`
   or move `v1.0.0`.

## 12. Continuation merges after the green 2e1ce88 pipeline

This section supersedes earlier status notes in this file where they say
`v1/16-viewer-wiring` is in flight or that no pipeline for the newer head has
been checked. Earlier sections remain as the 12:48 record.

### 12.1 `v1/16-viewer-wiring` (reviewed `eb4d652`)

- Full diff reviewed before merge. The branch contains merge `d391cd7` of
  `7227bf9` and `24f2be7`, then commit `eb4d652` which changes 5 files:
  `DqixAllFilesBrowser.cs` (cell capability ledger note), `Test-DqixAllFilesPage.ps1`
  (wiring route checks), `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`,
  `src/DqixDesktop/DqixTextureViewer.cs` (Scripts/Event scripts tabs, routing,
  GameplayGrid `LoadWorkspaceAsync` + member-index hook), and
  `src/DqixDesktop/Shell/AllFilesPage.cs` (script/.bats/event-script routing).
- Merge commit: `b2b18b3` on `release/v1.0-integration`.
- Scope limit: this branch wires event-script rows to a header-preview text box
  only and does not host the full `DqixBattleActionPreviewPanel` or
  `DqixEventScriptPreviewPanel`. Agent 1's next branch
  `v1/17-allfiles-routing-audit` will do that later. No edit was made to
  `DqixGameplayData.cs` or `AnimationsPage.cs` by Master.
- Conflicts and resolutions:
  - `Test-DqixAllFilesPage.ps1`: the branch moved/duplicated the identical
    89-line `SYNTHETIC-PROOF` route-coverage block relative to canonical. Kept
    one copy at the canonical position and kept the v1/14 block plus the new
    wiring checks. Result: 305 synthetic checks pass.
  - `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`: kept the branch's
    routed script/unknown `.bats` rows (Scripts tab) and the newer post-merge
    battle-action/event-script evidence from v1/15/v1/16 (not the branch's old
    no-viewer rows). Marked event-script as partial with header-preview routing
    and full panel not hosted yet. Result: 53 format rows, 27 families,
    104,031 rows total.
- Paired helper changed (`src/DqixDesktop/DqixTextureViewer.cs`), so refreshed
  `tests/workbench/helper-port-drift.json`: `DqixTextureViewer.cs` 4,848
  differing lines in 227 hunks, SHA `22ac45803fbb3930` (was 4,431 / 203 /
  `5f13b4200becaa6e`).
- Focused checks on the merge tree: `CompileAll2.ps1` exit 0 (13,079 ms);
  `Test-DqixAllFilesPage.ps1` PASS 305 checks (24,139 ms; 17,021 ms rerun);
  `Test-DqixHelperDrift.ps1` PASS 18 checks after baseline refresh;
  `Test-DqixTestRegistry.ps1` PASS 2,973 checks; docs stage PASS; `git diff
  --check` clean.
- Pushed with the ledger update; new canonical pipeline result is recorded in
  the continuation updates and final report.
- Pipeline `3209670705` on `ce95071` failed all three validate jobs with
  `script_failure` (not a source/docs failure): `docs:check` job 19053868436
  failed after 43.9865712 s, `smoke:runner` job 19053868437 failed after
  22.5797148 s, and `validate:repository` job 19053868438 failed after
  34.9342733 s. Root cause: C: drive was full (474 GB used, 2.0 GB free).
  Local reproduction of `ci/Show-RunnerFacts.ps1` failed with `only 1.95 GB
  free; the package stage needs about 2 GB.`; local `docs` stage still PASS at
  363 tracked markdown files, proving the repo content was not the failure.
  Cleanup removed only stale project test scratch directories in
  `%TEMP%`: 41 `dqix-alone-*` directories older than 2026-12-16 11:00, each a
  ~286 MB standalone exe test copy (about 12.2 GB freed; no workspace, source,
  run or artifact directory was touched). Free space returned to ~14 GB;
  `Show-RunnerFacts.ps1` then PASSed. `ce95071` was not re-pushed; the next
  merge push triggers the verifying pipeline.

### 12.2 `v1/17-viewer-export-audit` (reviewed `627783e`)

- Full diff reviewed before merge. The branch is based on `24f2be7` and adds
  `docs/workbench/export-verification-2026-12-16.md`,
  `missing-functionality-2026-12-16.md`,
  `per-family-implementation-status-2026-12-16.md`,
  `prioritized-remaining-viewer-work-2026-12-16.md`, and rewrites
  `viewer-coverage-audit-2026-12-16.md` and
  `viewer-coverage-matrix-2026-12-16.csv` with directive classification labels
  and five coverage measures.
- Merge commit: `ef8108e` on `release/v1.0-integration`.
- Conflicts and resolutions:
  - `docs/workbench/viewer-coverage-audit-2026-12-16.md`: whole-file content
    conflict. Kept the canonical post-merge top line, family matrix, routing
    evidence and branch updates (proven 2/1,763; partial 17/94,307; no-viewer
    8/7,961; row-level 1,763/93,687/8,581; merged v1/15/v1/16 panels). Added
    the branch's directive classification section updated to the post-merge
    tree: Fully supported 1 family/1,495; Partially supported 17/88,966;
    Export only 1/303; Unsupported 7/7,658; Unverified 1/5,609; total
    27/104,031. Added the five coverage measures labelled as the audited-head
    `24f2be7` snapshot with explicit post-merge notes (v1/15/v1/16 panels
    merged; script/unknown `.bats` routed by v1/16-viewer-wiring; 607 unknown
    rows still have no reader).
  - `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`: whole-file content
    conflict. Kept the canonical post-merge 53 format rows / 27 families /
    104,031 rows, including routed script/unknown `.bats`, event-script
    header-preview route, battle-action not routed, and v1/15/v1/16 evidence;
    did not take the branch's stale `24f2be7` statuses/labels. The classification
    labels and audit detail remain in the merged audit doc and the four new
    v1/17 docs.
- Focused checks on the merge tree: `CompileAll2.ps1` exit 0; `Test-DqixAllFilesPage.ps1`
  PASS 305 checks; `Test-DqixHelperDrift.ps1` PASS 18 checks (baseline already
  current; paired files unchanged); `Test-DqixTestRegistry.ps1` PASS 2,973
  checks; docs stage PASS 367 tracked markdown files; `git diff --check` clean.
- Pushed to `gitlab-dqix` and `origin` (head `431717b`). Pipeline `3209752351`
  on `431717b`: `docs:check` job 19054525247 PASS in 75.0333179 s;
  `smoke:runner` job 19054525248 PASS in 48.2223504 s;
  `validate:repository` job 19054525249 FAILED after 63.9820218 s with
  `exit status 0xffffffff` / `exit_code=-1` / `script_failure` (process killed
  without a normal exit, not a test assertion or docs failure). Local
  `ci/Run-DqixPipeline.ps1 -Stage validate` on the same `431717b` PASSES all 12
  checks, including clean tracked tree and 2,973 registry checks; local
  `Get-DqixToolchain.ps1` PASSES (cache hit). Pipeline refs were not listed by
  `git ls-remote gitlab-dqix 'refs/pipelines/*'` after the failure. The next
  merge push provides the fresh verifying pipeline; exact failure cause remains
  unverified without the job trace.

### In-flight branches observed, not merged

- At the pre-`v1/17-viewer-export-audit` check: `v1/17-allfiles-routing-audit`
  remote head `e8e266105c2e1905b751686afec78d256e6cb9be`;
  `v1/18-viewer-export-closeout` remote head
  `5c2c1ac4b55e86488f2f6f98a9803f176121a820`;
  `v1/18-ci-reliability-and-speedup` later showed remote head
  `acd3cb68af78f149985740c1d21cc889e3cf861f` (observed, not merged). None of
  these in-flight branches were reviewed or merged per the directive; review
  when their turns end.

### 12.3 `v1/17-a3-a4-consolidation` (reviewed `a26bf6a`)

- Full diff reviewed before merge. The branch is based on `24f2be7` and adds
  only `docs/workbench/v1-0-pipeline-ci-audit-2026-12-16-agent3.md` (354 lines)
  and `docs/workbench/v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md`
  (212 lines, 38-check acceptance plan, marked Planned; not executed).
- Merge commit: `4fb88e8` on `release/v1.0-integration`; clean merge, no
  conflicts.
- Audit note: Agent 3's pipeline-ID mapping candidate still conflicts with the
  ledger #105 anchor evidence; it is retained as an audit document only and not
  treated as verified mapping. The acceptance plan is documentation only: no
  exe was built or packaged, no clean-room run, and no `accept:release`.
- Focused checks on the merge tree: `CompileAll2.ps1` exit 0;
  `Test-DqixAllFilesPage.ps1` PASS 305 checks; `Test-DqixHelperDrift.ps1` PASS
  18 checks (paired files unchanged; baseline current);
  `Test-DqixTestRegistry.ps1` PASS 2,973 checks; docs stage PASS 369 tracked
  markdown files; local validate stage PASS 12 checks; `git diff --check`
  clean.
- Pushed to `gitlab-dqix` and `origin` (head `add919b`). Pipeline `3209786230`
  on `add919b`: `docs:check` job 19054783602 PASS 56.4516294 s; `smoke:runner`
  job 19054783603 PASS 33.9891656 s; `validate:repository` job 19054783604 PASS
  63.2446775 s; `build:desktop` job 19054783605 PASS 138.4967067 s;
  `test:rom-free-gate` job 19054783606 FAILED after 501.7397562 s on
  `Test-DqixHelperDrift.ps1`: `DqixTextureViewer.cs` had the same counts
  (4,848 differing lines / 227 hunks reviewed) but a different `DiffSHA256`.
  Root cause: `Test-DqixHelperDrift.ps1` piped native `git diff` text through
  PowerShell 5.1, which decodes it with the console code page. The local
  baseline refresh ran on CP437 and hashed the UTF-8 bullet `•` as CP437
  mojibake `ΓÇó`; the gate decoded UTF-8 correctly, so the recorded hash did not
  match. The paired helper sources were not drifted; only the test and record
  hashes needed fixing.
- CI reliability fix committed after the gate failure: `Test-DqixHelperDrift.ps1`
  now runs `git --no-pager diff --no-index --unified=0` via `Start-Process`,
  redirects stdout to a temp file and reads it as fixed UTF-8; the changed-line
  filter `^[-+](?:[^-+]|$)` also includes single-character +/- diff lines without
  depending on a trailing CR. `tests/workbench/helper-port-drift.json` was
  regenerated with the fixed script: `DqixTextureCatalog.cs` 21 lines / 4 hunks
  SHA `997e9221a5b0f70a`; `DqixTextureExport.cs` 16/2 `f85ea672e651932d`;
  `DqixTextureViewer.cs` 4,848/227 `db34a0a05166a95a`; `DqixViewerStartup.cs`
  20/6 `136eb3eb96b245e1`; `DqixModelResources.cs` unchanged 0/0 empty SHA.
  Verified `Test-DqixHelperDrift.ps1` PASS 18 checks under both code page 437
  and 65001; `Test-DqixTestRegistry.ps1` PASS 2,973 checks; `git diff --check`
  clean. Pushed to `gitlab-dqix` and `origin` (head `153b7aa`).

### 12.4 Pipeline verification for `153b7aa`

- Pipeline `3209863352` on `153b7aa`: all required jobs GREEN:
  `docs:check` PASS 51.1048702 s; `smoke:runner` PASS 26.2857164 s;
  `validate:repository` PASS 48.3423573 s; `build:desktop` PASS 63.7711965 s;
  `test:rom-free-gate` PASS 563.126215 s. Gate log
  `dqix-pipeline-gate-df87b84e7541408e8bfb7c12818a2962.log`: 139 suites ran,
  0 failures, 14 skip reports from 13 suites, `GATE-END` internal total
  529,723 ms (14:14:41), `PASS: all 139 ROM-free readiness suites with 14 skip
  report(s)`. Skip reports are not passes.
- Confirmed remote `release/v1.0-integration` on both `gitlab-dqix` and
  `origin` at `153b7aa` before this final ledger commit; tag `v1.0.0` unchanged;
  no exe build/package, no `accept:release`.
- In-flight branches observed at the same check, none merged:
  `v1/17-allfiles-routing-audit` `e8e266105c2e1905b751686afec78d256e6cb9be`;
  `v1/18-viewer-export-closeout` `5c2c1ac4b55e86488f2f6f98a9803f176121a820`;
  `v1/18-ci-reliability-and-speedup` `acd3cb68af78f149985740c1d21cc889e3cf861f`.
  Review them when their turns end. The final ledger-only commit's pipeline
  result is recorded in the final report.

## 13. Consolidation round 2 (2026-12-16)

### 13.1 Merges and conflict resolutions

- `v1/17-allfiles-routing-audit` `e8e2661` merged as `504c2e4` on `84701b1`.
  Reviewed the local `v1/16-viewer-wiring` merge `a46bcb1` (already merged as
  `b2b18b3`) plus the routing audit, All Files sort/selection work and docs.
  Conflicts resolved by keeping one canonical copy: `Test-DqixAllFilesPage.ps1`
  (branch copy = canonical plus sort/keyboard/selection tests) and
  `viewer-coverage-matrix-2026-12-16.csv` (53 rows / 27 families / 104,031 rows;
  branch routing host/gap text). Audit doc auto-merged cleanly. Checks after
  merge: `CompileAll2.ps1` exit 0; `Test-DqixAllFilesBrowser.ps1` PASS 213;
  `Test-DqixAllFilesPage.ps1` PASS 316; `Test-DqixHelperDrift.ps1` PASS 18;
  docs stage PASS 373 tracked markdown files.
- `v1/18-viewer-export-closeout` `5c2c1ac` merged as `11316ea`.
  Matrix CSV conflicted as a whole file; resolved row-wise by keeping branch A
  routing host/gap facts and adding branch B export evidence/limits (statuses
  unchanged). Audit and closeout docs auto-merged. Checks after merge:
  `CompileAll2.ps1` exit 0; `Test-DqixPreviewExport.ps1` PASS 4x4 smoke;
  `Test-DqixPreviewExportGuards.ps1` PASS 8; `Test-DqixGameplayData.ps1` PASS 38;
  `Test-DqixHelperDrift.ps1` PASS 18.
- `v1/19-export-full-row-verification` `ad790f2` (stacked on B) merged as
  `7faf2d2`. Matrix CSV conflicted again; resolved with the same row-wise rule
  using branch C full-row evidence and limits. Added `DqixPreviewExport.cs`
  `PixelsEqual` LockBits comparator, 6,027-line/6,026-row
  `export-full-row-manifest-2026-12-16.tsv`, and
  `export-full-row-verification-2026-12-16.md`; closeout doc updated.
- `v1/18-ci-reliability-and-speedup` `acd3cb6` merged as `91094ac`.
  Reviewed diff: bounded compile-cache waits/atomic writes in `CompileAll2.ps1`,
  `Initialize-DqixSymbolsHelpers.ps1`, `Initialize-DqixViewerStartup.ps1`,
  `Test-DqixModelAutoLoad.ps1`; suite-timeout tree kill/JUnit in
  `Test-DqixPublicReadiness.ps1`; symbol fixture cache and tests in
  `Test-DqixSymbols.ps1`; `ci/Run-DqixPipeline.ps1`; new
  `tests/workbench/Invoke-DqixCiReliabilityChecks.ps1`. Conflict in
  `v1-0-pipeline-ci-audit-2026-12-16-agent3.md` resolved with the branch copy;
  the Agent 4 acceptance plan already matched the branch copy after auto-merge.
  `tests/registry.json` unchanged by design: the new harness is `Invoke-*.ps1`,
  not a `Test-Dqix*.ps1` suite (branch audit note).
- Doc reconciliation commit `f8392d6`: updated stale v1/18 remaining-items list
  in `viewer-export-closeout-2026-12-16.md` to the v1/19 limits and appended the
  v1/19 update note to `viewer-coverage-audit-2026-12-16.md` (older
  classification table retained as the v1/17 audit snapshot).

### 13.2 Focused checks after all merges (`91094ac` / doc fix `f8392d6`)

- `CompileAll2.ps1`: exit 0, `compile ok`.
- `Test-DqixPreviewExport.ps1`: exit 0, 4x4 smoke PASS;
  `Test-DqixPreviewExportGuards.ps1`: exit 0, 8 protected-path checks PASS.
- `Test-DqixGameplayData.ps1`: exit 0, 38 checks PASS (check run after B).
- `Test-DqixHelperDrift.ps1`: exit 0, 18 checks PASS, all five helper pairs
  match the recorded baseline.
- `Test-DqixTestRegistry.ps1`: exit 0, PASS 2,973 checks (257 scripts,
  11 drivers, 139 gate suites, 5 unverified).
- `Test-DqixModelAutoLoad.ps1`: exit 0, PASS 258 checks.
- `Test-DqixSymbols.ps1`: exit 0, PASS 206 checks.
- `tests/workbench/Invoke-DqixCiReliabilityChecks.ps1`: exit 0, PASS 19
  checks; synthetic fixtures removed.
- `Test-DqixPublicReadiness.ps1`: exit 0, `PASS: all 139 ROM-free readiness
  suites with 14 skip report(s)` (13 suites); 0 failures; gate wall 475,882 ms
  (14:39:38 to 14:47:34 local). Skip reports are not passes.
- `ci/Run-DqixPipeline.ps1 -Stage docs`: exit 0, PASS 375 tracked markdown
  files present and not empty (1 no-heading note).
- `git diff --check` clean; working tree clean after commits.

### 13.3 Push, tag, disk

- Content head `f8392d6457d0f1908dce620284f6b171b168ebfc` pushed to both
  `gitlab-dqix` and `origin` `release/v1.0-integration`.
- Tag `v1.0.0` unchanged at annotated tag object targeting
  `300922a95bf6c06fef98cc9d18eb8633ba53775c`; no exe build/package, no
  `accept:release`.
- C: free space 16 GB (97% used); no workspace/run/source/artifact data deleted.
- Not merged, still in flight (observed remote tips):
  `v1/18-ux-audit-and-acceptance-ready` `d2c82bc`;
  `v1/19-allfiles-association-fixes` `f4d2c3f`;
  `v1/20-export-gap-closure` `4355eeb`.

### 13.4 Pipeline verification for `f8392d6`

- Pipeline `3210034819` on `f8392d6`: all required jobs GREEN:
  `docs:check` PASS 22.6129232 s; `smoke:runner` PASS 16.4447504 s;
  `validate:repository` PASS 43.2183129 s; `build:desktop` PASS 43.1375725 s;
  `test:rom-free-gate` PASS 453.7225642 s. Gate log
  `dqix-pipeline-gate-f8c77f134ac742da96a8ed8c086e054d.log`: 139 suites ran,
  0 failures, 14 skip reports from 13 suites, `GATE-END` internal total
  426,372 ms (14:59:09 local), `PASS: all 139 ROM-free readiness suites with
  14 skip report(s)`. Skip reports are not passes.
- Both remotes were verified at `f8392d6457d0f1908dce620284f6b171b168ebfc`
  before this final ledger-only commit; tag `v1.0.0` unchanged at `300922a`.
  Measured pipeline job walls vs the prior green pipeline `3209863352`:
  gate 453.72 s vs 563.13 s (-19.4%), docs 22.61 s vs 51.10 s, smoke
  16.44 s vs 26.29 s, validate 43.22 s vs 48.34 s, build 43.14 s vs 63.77 s;
  host load was not isolated, so these are observed run differences.
- In-flight branches were not merged: `v1/18-ux-audit-and-acceptance-ready`
  `d2c82bc`; `v1/19-allfiles-association-fixes` `f4d2c3f`;
  `v1/20-export-gap-closure` `4355eeb`. The final ledger-only commit's pipeline
  result is recorded in the final report.

## 14. Consolidation round 4 (2026-12-16)

### 14.1 Prior pipeline result on `707bc85`

- Pipeline `3210074417` on `707bc85`: all required jobs GREEN:
  `docs:check` PASS 35.367318 s; `smoke:runner` PASS 23.4034003 s;
  `validate:repository` PASS 44.3637457 s; `build:desktop` PASS 51.702499 s;
  `test:rom-free-gate` PASS 871.8139192 s. Gate log
  `dqix-pipeline-gate-a3599064928f4457a83c6026e115a3a4.log`: 139 suites ran,
  0 failures, 14 skip reports from 13 suites, `GATE-END` internal total
  834,701 ms (15:17:17 local), `PASS: all 139 ROM-free readiness suites with
  14 skip report(s)`. Skip reports are not passes.
- The gate job was slower than pipeline `3210034819` (871.81 s vs 453.72 s);
  host load was not isolated, so this is an observed run difference.

### 14.2 Merges and conflict resolutions

- `v1/18-ux-audit-and-acceptance-ready` `7b00e53` (including `086a107`,
  `d2c82bc`) merged as `27bf985`; no conflicts. Brings R1-R5 UX fixes,
  permanent R1-R5 tests, UX/acceptance docs and the acceptance runner. New
  PASS counts: ExportDestination 33, ExportBasket 99, WorkspaceContract 99,
  ExportSafety 22, DarkMode 33, MapAreaAutoSelect 25.
- `v1/19-allfiles-association-fixes` `f4d2c3f` merged as `8a43b0f` (amended
  cleanly). Conflicts resolved: kept UX `StageExternalMember(DqixViewerLibrary
  source)` and dropped the superseded duplicate `FileSha256Hex` and
  `FindCellBankForRow`; matrix keeps association routing gaps plus export
  evidence; audit doc keeps the branch association section and the v1/19
  export update; drift baseline later refreshed from the merged tree.
- `v1/20-export-gap-closure` `4355eeb` merged as `b6602d3`. Matrix keeps the
  newest v1/20 evidence/gaps with Agent 1 routing prefixes; closeout takes the
  v1/20 remaining limits and keeps the external sprite-preview limitation;
  adds the 15,320-row/15,321-line `export-gap-closure-manifest-2026-12-16.tsv`.
  Measured export results: animation 15,046/15,065 (19 named refusals), MP4
  6/6, cell 128/138 (10 refusals; all 5 second NCER banks pass), cell-animation
  108/108 (14 rows have extra sequences not exported), audio 3/3 archives one
  complete sequence each.
- `v1/20-host-battle-and-event-viewers` `f35dca9` merged as `76280f8`.
  Battle actions and Event scripts panels are hosted in the main window; matrix
  rows updated, routing totals recorded then; section 15 updates them to
  **88,932 viewer targets** (85.49% of all 104,031 rows; 92.09% of non-gap
  96,568 rows) and **15,099 named no-panel** (14.51% of all 104,031 rows;
  7.91% of non-gap 96,568 rows). Audit/routing/broken-association docs
  auto-merged; sections 14.x are superseded by section 15 where status differs.
- Follow-up commit `fcf8ad4`: fixed the host branch's missed zero-argument
  `StageExternalMember()` call at `DqixTextureViewer.cs:3109` to pass
  `library`; refreshed `tests/workbench/helper-port-drift.json` from
  `-EmitBaseline` (TextureViewer 5,777 lines / 258 hunks SHA `84f57195...`,
  Catalog 21/4 `997e9221...`, Export 16/2 `f85ea672...`, Startup 20/6
  `136eb3eb...`, Model 0/0 empty SHA); cleaned stale duplicate Scripts host
  text in the matrix (the last cleanup is committed with this ledger entry).

### 14.3 Focused checks after merges

- `CompileAll2.ps1`: exit 0, `compile ok`.
- Pinned SDK `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build
  src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`: exit 0, `Build
  succeeded`, 0 errors, 11 warnings.
- `Test-DqixHelperDrift.ps1`: exit 0, 18 checks PASS.
- `Test-DqixTestRegistry.ps1`: exit 0, 2,973 checks PASS (257 scripts,
  11 drivers, 139 gate suites, 5 unverified).
- `Test-DqixExportDestination.ps1` 33; `tests/v1-01/Test-DqixExportBasket.ps1`
  99; `tests/v1-01/Test-DqixWorkspaceContract.ps1` 99;
  `Test-DqixExportSafety.ps1` 22; `Test-DqixDarkMode.ps1` 33;
  `Test-DqixMapAreaAutoSelect.ps1` 25: all exit 0.
- `Test-DqixAllFilesBrowser.ps1` 213 assertions; `Test-DqixAllFilesPage.ps1`
  synthetic 317 checks; `Test-DqixNavigationDpi.ps1` 25 assertions;
  `Test-DqixGameplayData.ps1` 38 checks: all exit 0.
- `ci/Run-DqixPipeline.ps1 -Stage docs`: exit 0, PASS 378 tracked markdown
  files present and not empty (1 no-heading note).
- `git diff --check` clean; no GUI screen viewed; no exe package built; no
  `accept:release`.

### 14.4 Remaining gaps and owners

- **Real-window look of the new Battle actions and Event scripts tabs and the
  export button**: needs Jay. Owner: Jay, with Agent 4 acceptance evidence.
- **Fresh portable exe build for acceptance**: only when Jay asks or at the
  release gate. Owner: Jay / Agent 4.
- **Stale `dqix-ws-nops2` workspace re-preparation**: Owner: Agent 1
  (workspace/preparation).
- **`Test-DqixSpritePreview` external input (`Sprites.md`)**: Owner: Agent 1
  (sprites).
- **Remaining named refusals**: export — animation 19 (14 BTA0 frame count,
  5 BTP0 no pattern tracks), cell 10 (5 affine, 5 empty static cell 0),
  script 13 DAT; cell-animation extra sequences in 14 rows not exported;
  owner Agent 2 (export). Association — texture 7,069 named refusals and
  sprite 116 named refusals; owner Agent 1 (routing/association).
- **Other v1/06 and v1/20 limits**: export buttons/All Files export paths,
  `.mes` route to Fonts, collision/cell/script routing, larger Partial families
  (text 49,041; model 8,822; package 8,193; texture-member 5,609; map 667),
  audio playback not re-proved on `se_btl`/`se_norm` and one sequence per
  archive; owner Agent 1 for routing/preview and Agent 2 for export gaps.
- Not merged, still in flight: `v1/21-export-defects-and-next-family`
  (observed tip `84a4144`), `v1/21-no-panel-evidence-audit` and
  `v1/19-acceptance-readiness` (no remote tip found at this check); do not
  merge until the next instruction.

### 14.5 Push, tag, disk

- Content head `fcf8ad4a701d0d73dc9398ee5868165b2ca02e07` pushed to both
  `origin` and `gitlab-dqix` `release/v1.0-integration`; final ledger commit
  (with matrix cleanup) pushed to both.
- Tag `v1.0.0` unchanged at annotated tag object targeting
  `300922a95bf6c06fef98cc9d18eb8633ba53775c`; no exe build/package, no
  `accept:release`, no workspace/artifact deletion.
- C: free space 15 GB (97% used) at commit; no workspace, run, source or
  artifact data deleted.

### 14.6 Pipeline verification for `fcf8ad4`

- Pipeline `3210173775` on `fcf8ad4`: all required jobs GREEN:
  `docs:check` PASS 20.0430404 s; `smoke:runner` PASS 20.4578919 s;
  `validate:repository` PASS 41.0478667 s; `build:desktop` PASS 59.6891815 s;
  `test:rom-free-gate` PASS 344.8356471 s. Gate log
  `dqix-pipeline-gate-a8e78139d16f46b583b1962ed9490f0c.log`: 139 suites ran,
  0 failures, 14 skip reports from 13 suites, `GATE-END` internal total
  315,213 ms (15:33:03 local), `PASS: all 139 ROM-free readiness suites with
  14 skip report(s)`. Skip reports are not passes.
- The Scripts host-label matrix cleanup is in this final ledger commit; the
  final ledger-only commit's pipeline result is recorded in the final report.

## 15. Round 5: v1/21 merges, reconciled coverage docs and release gate now

This section supersedes earlier status notes that say the v1/21 branches are
in flight or that the coverage docs still show older totals.

### 15.1 Pipeline `3210201030` on `c5e1a4f`

- **GREEN**. All required jobs passed: `docs:check` 18.616722 s;
  `smoke:runner` 15.2897172 s; `validate:repository` 24.212885 s;
  `build:desktop` 38.1704163 s; `test:rom-free-gate` 444.1943481 s. Gate log
  `dqix-pipeline-gate-1c5d77d47e884c388438cfacb0bffa40.log`: 139 suites ran,
  0 failures, 14 skip reports from 13 suites, `GATE-END` internal total
  418,082 ms (15:43:03 local), PASS all 139 ROM-free readiness suites with 14
  skip report(s). Skip reports are not passes.

### 15.2 Merges, conflicts and docs reconciliation

- `v1/21-export-defects-and-next-family` `84a41446a678b922c44408b1cf14a2f683e4d223`
  (base `4355eeb`, already merged) merged as
  `67795a0313f499b546884aef76a447bcbd745a4b`. Scope: font full export
  (539 entries; 537 PNG masks, 2 metadata-only); data-table export 303
  attempted / 219 pass / 84 named refusals / 0 fail at v1/21 (later corrected by v1/22 to 224 pass / 79 named refusals); model 8,822 attempted /
  8,821 pass / 1 named refusal. Conflicts: coverage matrix and closeout.
  Resolution: newest Agent 2 evidence/gaps for font, model and data-table;
  kept Agent 1 routing host labels; kept both closeout caveats (GUI visual
  review not performed; `Test-DqixSpritePreview` blocked by external
  `Sprites.md`).
- `v1/21-no-panel-evidence-audit` `190c2657324563d3ddb430cc440a11f785835767`
  (base `f35dca9`, already merged) merged as
  `a3fec0cdfc9aaac406afeb69846f38ac862479db` (amended). Scope: four
  `unknown/unknown` `pack_lv5` fi/fd font-bank rows (`fi_s7.bin`, `fd_s7.bin`,
  `fi_me.bin`, `fd_me.bin`) route to `Game fonts`; new
  `all-files-no-panel-audit-2026-12-16.md`; routing totals update. Only
  conflict: `tests/workbench/helper-port-drift.json`. Resolution: regenerated
  with `Test-DqixHelperDrift.ps1 -EmitBaseline`: TextureViewer 5,804 changed
  lines / 258 hunks / SHA
  `86ec979838dc1d3103159f219e1ab19e1e555b94b4faefd1904917c3508ab1c2`.
- Docs reconciliation commit `2b527369d424c57ec9d815606e7da8d9770f1b4f`:
  one consistent set of numbers across
  `viewer-coverage-matrix-2026-12-16.csv`,
  `viewer-export-closeout-2026-12-16.md`,
  `export-full-row-verification-2026-12-16.md`,
  `all-files-broken-viewer-associations-2026-12-16.md/.csv`,
  `all-files-routing-audit-2026-12-16.md`,
  `viewer-coverage-audit-2026-12-16.md` and
  `all-files-no-panel-audit-2026-12-16.md`. Routing totals from Agent 1:
  **88,932 viewer targets** (85.49% of all 104,031 rows; 92.09% of non-gap
  96,568 rows) and **15,099 named no-panel outcomes** (14.51% of all 104,031
  rows; 7.91% of non-gap 96,568 rows), 14 viewer targets, 0 empty outcomes.
  Export totals (round 5 figures corrected in round 6 by v1/22): 18 families /
  89,653 rows = 86.179120% of all 104,031 rows with any verified converted
  export evidence; 8 families / 6,328 rows = 6.082802% of all 104,031 rows
  full-resource-family verified converted export; 4 families / 3,295 rows =
  3.167325% of all 104,031 rows fully supported; 9 families / 14,378 rows =
  13.820880% of all 104,031 rows no converted export evidence (texture-member
  5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4;
  minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463; sum 14,378).
  Font preview 25/25; font full export 539 entries; data-table 224/303 pass
  (79 named refusals); model 8,821/8,822 pass (1 named refusal). Stale `.mes` open/misroute text removed (All Files
  routes `.mes` to `Fonts`); stale 607/3-of-25 rows updated; every percentage
  names its denominator.
- Not merged, still in flight: `v1/22-export-refusal-review-and-gate-evidence`
  (Agent 2; GitLab tip `c23ac963d793ef81481ff99bbfa81aaf2a81d91c`),
  `v1/22-navigation-gate-evidence` (Agent 1; no remote tip found at check),
  `v1/19-acceptance-readiness` (A4; GitLab tip
  `1246cfa5098679736755680ba7ba6fb0335bdcee`). Do not merge until the next
  instruction.

### 15.3 Focused checks on the merged tree

| Check | Result | Measured |
| --- | --- | --- |
| Pinned SDK build `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` | PASS exit 0 | 0 errors, 11 warnings; 26,811 ms |
| `Test-DqixAllFilesPage.ps1` | PASS exit 0 | 323 checks; 24,345 ms |
| `Test-DqixAllFilesBrowser.ps1` | PASS exit 0 | 213 assertions; 37,211 ms |
| `Test-DqixNavigationDpi.ps1` | PASS exit 0 | 25 assertions; 48,839 ms |
| `Test-DqixGameplayData.ps1` | PASS exit 0 | 38 checks; 10,316 ms |
| `Test-DqixTestRegistry.ps1` | PASS exit 0 | 2,973 checks; 8,217 ms |
| `Test-DqixHelperDrift.ps1` | PASS exit 0 | 18 checks; TextureViewer 5,804 lines / 258 hunks / `86ec9798...` matches; 11,522 ms |
| `ci/Run-DqixPipeline.ps1 -Stage docs` | PASS exit 0 | 379 tracked markdown files; 7,005 ms |
| `git diff --check` | clean | exit 0 |

No exe build/package, no `accept:release`, no tag move, no workspace or
artifact deletion, and no GUI screen viewed.

### 15.4 Release gate now

| # | Gate box | Now | Evidence that exists | Still missing |
| ---: | --- | --- | --- | --- |
| 1 | Complete inventory accounting traceable | MET (accounting only) | 104,031/104,031 rows traceable to `universal-inventory.json` SHA `7087e312...`; 27/27 families; matrix 53 rows = 104,031; routing CSV 54 outcome rows = 104,031. | Nothing for accounting; this is not a support claim. |
| 2 | Every entry documented routing outcome | MET (routing only) | v1/21 route audit covers all 104,031 rows: 88,932 viewer targets (85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows), 15,099 named no-panel (14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows), 14 viewer targets, 0 empty outcomes. | Routing outcome is not viewer loading or preview proof. |
| 3 | All 27 families evidence-backed classification | PARTIAL | Matrix/audit cover 27/27 families; closeout: 4 families / 3,295 rows = 3.167325% of all 104,031 rows fully supported, 18 families / 89,653 rows = 86.179120% of all 104,031 rows any converted export, 9 families / 14,378 rows = 13.820880% no converted export, 8 families / 6,328 rows = 6.082802% full-resource-family export. | Directive Export only / Unsupported / Unverified split with export verdict is not applied to all 27 families in one table; no-viewer families need final labels. |
| 4 | Claimed viewers verified preview | NOT MET | Matrix: 2 proven / 17 partial / 8 no-viewer families. Preview measures: 6 families / 3,428 rows = 3.295172% of all 104,031 rows full-family proof; 8 families / 83,107 rows = 79.886765% of all 104,031 rows partial/sample; 4 families / 3,926 rows = 3.773875% of all 104,031 rows headless-only; 9 families / 13,570 rows = 13.044189% of all 104,031 rows no preview evidence. | No real-window GUI verification of new/reworked panels (Game fonts route, Battle actions, Event scripts, export button/All Files paths); whole-family preview still missing for partial/no-viewer families; 14 skip reports remain (skips are not passes). |
| 5 | Claimed exports tested | PARTIAL | 8 families / 6,328 rows = 6.082802% of all 104,031 rows full-resource-family converted export; 18 families / 89,653 rows = 86.179120% of all 104,031 rows any verified converted export; full-row runs: animation 15,046/15,065 (19 named refusals), cell 128/138 (10), cell-animation 108/108 first sequence, script 1,055/1,068 (13 DAT), movie MP4 6/6, audio 3/3 archives one sequence each, font 539 entries, data-table 224/303 (79 refusals), model 8,821/8,822 (1 refusal); 0 fail in full-row runs. | 9 families / 14,378 rows = 13.820880% of all 104,031 rows have no converted export evidence; audio all 1,982 sequences not rendered; cell-animation extra sequences in 14 rows not exported; named refusals remain; export buttons/All Files export paths still need v1/06 wiring. |
| 6 | No critical navigation defects | NOT VERIFIED | Routing gate passes 53 matrix rows / 27 families / 28 inventory families; association audits fixed texture/sprite/map/cell joins and hosted battle/event tabs; v1/21 font-bank route headless-proved; all 104,031 rows have a named outcome. | No real-window or clean-room navigation acceptance on current head; animation still routes 15,065 rows to Models (`AnimationsPage` not invoked); no GUI click-through of tabs/routes. |
| 7 | No unresolved critical regressions | PARTIAL | Pipeline `3210201030` on `c5e1a4f` GREEN (139 suites, 0 failures, 14 skip reports). Pipeline `3210254763` on content head `2b52736` failed in `test:rom-free-gate` (627.46 s) at suite 49 in existing `Test-DqixWorkers.ps1` check "a cancelled load shows no new rows" (cancel raced with the 600-file async walk); local `Test-DqixWorkers.ps1` rerun passed 3/3 in 12.6-15.0 s. Focused suites 323/213/25/38/2,973/18 pass; docs stage 379 files pass; drift baseline refreshed. | Real-window and clean-room Windows acceptance not run on current head; 14 skip reports; final ledger-only commit pipeline pending at writing. |
| 8 | GitLab CI required release jobs pass | NOT MET for content head | Pipeline `3210254763` on `2b52736`: `docs:check` 49.902772 s, `smoke:runner` 23.8369989 s, `validate:repository` 50.7898103 s and `build:desktop` 52.0770408 s passed; `test:rom-free-gate` failed after 49 suites in existing `Test-DqixWorkers.ps1` (timing race in cancel check; local rerun 3/3 pass). | Fresh pipeline for the final ledger-only head must pass; `accept:release` and optional package not run. |
| 9 | Portable exe builds | NOT MET | Pinned SDK Release build compiles the desktop project (0 errors, 11 warnings); latest portable exe remains old `6b50b5e5dd60`. | No fresh portable exe/package build on the consolidated head; needs Jay authorization at release gate. |
| 10 | Clean-environment Windows acceptance passes | NOT MET | Old clean-room headless steps 0-7 and 9 passed only on old `6b50b5e5dd60`; step 8 NOT TESTED. | Fresh portable exe, clean-room run on current head, step 8, and full Windows acceptance are missing. |
| 11 | Install and first-launch instructions complete | NOT VERIFIED | Existing release/install docs predate consolidation; A4 standalone acceptance plan lists remaining steps. | Re-audit and update install and first-launch instructions against the fresh portable exe. |
| 12 | Final coverage report and release notes published | NOT MET | Matrix, routing, broken-association, no-panel, closeout, verification and this ledger exist with reconciled totals. | Final published coverage report and updated release notes for the consolidated head; no release declaration. |

Remaining gaps and owners:
- Real-window look of the Game fonts route, Battle actions and Event scripts tabs,
export button/All Files paths, and font/model preview: owner Jay for the window
acceptance look; Agent 1/Agent 2 for fixes found.
- Fresh portable exe build for acceptance: owner Jay (only when Jay asks or at
the release gate); not done this round.
- Stale `dqix-ws-nops2` re-preparation: owner workspace preparation (Agent 1/2);
consistent read-only evidence used `ws-a2`.
- `Test-DqixSpritePreview` external input `Sprites.md`: owner Agent 1.
- Remaining named refusals/limits: export animation 19 (14 BTA0, 5 BTP0), cell
10 (5 affine, 5 empty static cell 0), script 13 DAT, data-table 84, model 1;
cell-animation extra sequences in 14 rows; association texture 7,069 and
sprite 116; audio one sequence per archive with playback proof only on
`bgm.sdat`: owner Agent 2 (export) and Agent 1 (routing/association).
- In-flight branches were not merged: `v1/22-export-refusal-review-and-gate-evidence`
(Agent 2, `c23ac963...`), `v1/22-navigation-gate-evidence` (Agent 1, no remote
tip found), `v1/19-acceptance-readiness` (A4, `1246cfa5...`). Do not merge
until the next instruction.

### 15.5 Push, tag, disk and pipeline on the new head

- Content/docs head `2b527369d424c57ec9d815606e7da8d9770f1b4f` was pushed to
  both `origin` and `gitlab-dqix` `release/v1.0-integration`; both remotes
  were verified at that commit before the final ledger commit.
- Pipeline `3210254763` on `2b52736`: **FAILED** in required job
  `test:rom-free-gate` after 49 suites (627.4639522 s). `docs:check`
  49.902772 s, `smoke:runner` 23.8369989 s, `validate:repository`
  50.7898103 s and `build:desktop` 52.0770408 s passed. Gate log
  `dqix-pipeline-gate-07e6f39f12114060becd642136669bd7.log` stopped at
  `Test-DqixWorkers.ps1` check "a cancelled load shows no new rows": the
  cancel call raced with the worker completing the 600-file async walk. The
  test and worker code are unchanged by this merge (`git diff c5e1a4f..HEAD`
  touches no worker/browser code). Local `Test-DqixWorkers.ps1` passed 3/3
  runs (12,611 / 12,599 / 15,029 ms).
- Final ledger commit (this commit) pushed to both remotes; its ledger-only
  pipeline result is recorded in the final report.
- Tag `v1.0.0` unchanged at `300922a95bf6c06fef98cc9d18eb8633ba53775c`; no
  exe build/package, no `accept:release`, no deletions.
- C: free space 14 GB (98% used) at commit (15 GB / 97% at round start); no
  workspace, run, source or artifact data was deleted. Watch C: free space.

## 16. Consolidation round 6 (2026-12-16)

This section supersedes section 15 where it says the v1/22/v1/19 branches are
in flight, export totals are 19/89,956 or 8/14,075, or the pipeline on
`2205f03` is failed.

### 16.1 CI on `2205f03`: retry pipeline `3210307064` GREEN

- Pipeline `3210307064` (IID `191`) on
  `2205f03abf639bed9d1cc0b70878b341edde9fff` was retried through the connected
  GitLab account `gitlab_ankoli-review` (`project_id 90268046`) after its
  original gate job failed.
- Original failed job `19058964533` (`test:rom-free-gate`, 140.695684 s)
  stopped in `Test-DqixNavigationDpi.ps1` with a ToolTip access violation
  (`exit -1073741819`); earlier pipeline `3210254763` on `2b52736` stopped in
  `Test-DqixWorkers.ps1` check 3 "a cancelled load shows no new rows".
- Retry job `19059219887` (`test:rom-free-gate`): **success**, started
  `2026-12-16T23:18:52.993Z`, finished `23:24:47.359Z`, duration
  **354.365455 s**. Pipeline finished **success** at `23:24:49.191Z`
  (duration 516 s). Gate log
  `dqix-pipeline-gate-293acb44b170418ba6b148cab5823cce.log`: **139 suites
  ran, 0 failures, 14 skip reports**,
  `GATE-END|2026-12-16T16:24:35.8873595-07:00|324360|JAY`;
  `PASS: all 139 ROM-free readiness suites with 14 skip report(s)`. Skip
  reports are not passes.
- Retry was green, so no test-only flake fix was needed. `Test-DqixWorkers.ps1`,
  `Test-DqixNavigationDpi.ps1` and product code were unchanged in round 6.

### 16.2 Merges, conflicts and docs reconciliation

- `v1/22-export-refusal-review-and-gate-evidence`
  `c23ac963d793ef81481ff99bbfa81aaf2a81d91c` (base `84a4144`, already merged
  as `67795a0`) merged as **`3ec4b67`** (`Merge v1/22 export refusal review
  and corrected gate evidence`). Scope: export all 5 byte-identical
  `itemexpl` copies in `iteminfo_*.gp2` (303 attempted / 224 pass / 79 named
  refusals / 0 fail; 39,201 strings; 1,834,439 UTF-8 bytes; 42/42 sampled
  strings; 28,150/28,150 rows re-read over 46 members; itemexpl 11,780/11,780
  joined; wall 11,455 ms; manifest
  `docs/workbench/export-data-table-manifest-2026-12-16.tsv` SHA-256
  `08ff4a445744dac37917ccababf0c5aedd9be3e027e84c5a5155394d5707e374`); new
  `release-gate-export-evidence-2026-12-16.md`; updated manifest and coverage
  docs.
- Conflicts in `docs/workbench/export-full-row-verification-2026-12-16.md`,
  `viewer-coverage-audit-2026-12-16.md`,
  `viewer-coverage-matrix-2026-12-16.csv` and
  `viewer-export-closeout-2026-12-16.md` resolved with newest proven evidence:
  kept round 5 routing/MES evidence (`All Files` routes `.mes` to `Fonts`, the
  four `pack_lv5` fi/fd rows to `Game fonts`, routing totals 88,932/15,099) and
  took the accepted v1/22 corrected export figures and classification
  (4 proven / 15 partial / 8 no-viewer; sprite and movie proven; data-table
  224/303 pass, 79 refusals). Corrected totals are now consistent across
  verification, closeout, audit, matrix, broken-association docs and this
  ledger:
  - Any verified converted export evidence: **18 families / 89,653 rows =
    86.179120% of 104,031**.
  - No converted export evidence: **9 families / 14,378 rows = 13.820880%
    of 104,031** = texture-member 5,609; unknown 1,111; effect-table 107;
    screen-layer 38; sound-defines 4; minimap-manifest 3; code 42;
    rom-region 1; unreferenced 7,463 (sum 14,378; 18 + 9 = 27;
    89,653 + 14,378 = 104,031).
  - Full-resource-family converted export: **8 families / 6,328 rows =
    6.082802%**; real-data verification evidence: **19 families / 90,764 rows
    = 87.247071%**; no independent verification: **8 families / 13,267 rows
    = 12.752929%**.
  - Family-level classification: **4 proven / 3,295 rows = 3.167325%**;
    **15 partial / 92,775 rows = 89.180148%**; **8 no-viewer / 7,961 rows =
    7.652527%**; row-level 3,295 proven / 92,155 partial / 8,581 no-viewer;
    non-gap no-viewer 498 / 96,568 = 0.515699%.
  - Remaining data-table refusals: 51 itemdt, 10 itemplace2/itemdrop2,
    5 mon_list, 5 mon_data, 5 enchab, 1 mon_btldata, 1 mons_info2,
    1 verinfo.
- `v1/19-acceptance-readiness`
  `1246cfa5098679736755680ba7ba6fb0335bdcee` (base `7b00e53`) merged as
  **`c6b0055`** (`Merge v1/19 acceptance readiness`); clean auto-merge. Scope:
  `Test-DqixNavigation.ps1` skips once with a plain reason without a
  checkpoint while keeping synthetic checks; `Test-DqixGpcVerifier`,
  `Test-DqixObg`, `Test-DqixOptionalFonts`, `Test-DqixOverlayEvidence`,
  `Test-DqixPreviewBackground`, `Test-DqixTextureCoverage` and
  `Test-DqixTextureEvidence` skip wording; `Invoke-DqixAcceptance.ps1
  -DryRun`; acceptance checklist/plan updates with headless/fresh-exe/screen
  tags; pipeline CI audit addendum section 9; `tests/registry.json` 5-line
  update.
- `v1/20-navigation-checkpoint-diag`
  `a1ba1bdbf9f074a4454ce1f0dc04184e09391fb6` (includes `0a73e7c` and
  already-merged `1246cfa`; branch pipeline IID 192 success) merged as
  **`d9262f0`** (`Merge v1/20 navigation checkpoint diagnosis`); clean
  auto-merge. Finished report adds
  `navigation-checkpoint-diagnosis-2026-12-16.md`: `Test-DqixNavigation.ps1`
  fails assertion 5 on the accepted workspace and both QA copies because
  `DqixTextureViewer.cs` captures an unrendered first Textures section (empty
  grid/matches; `currentAsset` null). The QA checkpoints are byte-identical
  (SHA `2de50779...`); ROM SHA-256 `a5bbe96f...` is unchanged; no product code
  changed.
- Not merged (in-flight/absent): `v1/22-navigation-gate-evidence` and
  `v1/23-texture-export-manifest-and-limits` have no remote tip on `origin` or
  `gitlab-dqix` at check; left untouched.

### 16.3 Focused checks on the merged tree

| Check | Result | Measured |
| --- | --- | --- |
| Pinned SDK build `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` | PASS exit 0 | 0 errors, 11 warnings; 19,971 ms |
| `Test-DqixAllFilesPage.ps1` | PASS exit 0 | 323 checks; 14,964 ms |
| `Test-DqixAllFilesBrowser.ps1` | PASS exit 0 | 213 assertions; 26,604 ms |
| `Test-DqixNavigationDpi.ps1` | PASS exit 0 | 25 assertions; 28,670 ms |
| `Test-DqixGameplayData.ps1` | PASS exit 0 | 38 checks; 9,379 ms |
| `Test-DqixTestRegistry.ps1` | PASS exit 0 | 2,971 checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified); 6,399 ms (2 fewer than round 5 after acceptance registry edit) |
| `Test-DqixHelperDrift.ps1` | PASS exit 0 | 18 checks; 11,016 ms; `-EmitBaseline` output identical to `tests/workbench/helper-port-drift.json` (1,497 B, 5 pairs; TextureViewer 5,804 lines / 258 hunks / `86ec9798...`) |
| `Test-DqixNavigation.ps1 -Workspace <missing temp>` | exit 0, SKIPPED | plain reason `prepared workspace '...' is not present`; synthetic checks ran; skip is not a pass; 8,729 ms |
| `tests/workbench/Invoke-DqixAcceptance.ps1 -DryRun` on pinned SDK exe | PASS exit 0 | 4 passed, 0 failed of 4; 8,660 ms; A4-29/A4-30/A4-04/A4-32/A4-35/A4-36/A4-34 need fresh portable exe/workspace |
| `ci/Run-DqixPipeline.ps1 -Stage docs` | PASS exit 0 | 381 tracked markdown files present and not empty (1 no-heading note); 8,760 ms |
| `git diff --check` | clean | exit 0 |

No exe build/package, no `accept:release`, no tag move, no workspace or
artifact deletion, and no GUI screen viewed. Local full
`Test-DqixPublicReadiness.ps1` was not rerun because the `2205f03` retry
pipeline was green; the new-head CI pipeline result is recorded in the final
report.

### 16.4 Release gate now (12 boxes)

| # | Gate box | Now | Evidence that exists | Still missing |
| ---: | --- | --- | --- | --- |
| 1 | Complete inventory accounting traceable | MET (accounting only) | 104,031/104,031 rows traceable to `universal-inventory.json` SHA `7087e312...`; 27/27 families; matrix 53 rows = 104,031; routing CSV 54 outcome rows = 104,031. | Nothing for accounting; this is not a support claim. |
| 2 | Every entry documented routing outcome | MET (routing only) | Routing audit covers all 104,031 rows: 88,932 viewer targets (85.49% of all 104,031; 92.09% of non-gap 96,568), 15,099 named no-panel (14.51% of all 104,031; 7.91% of non-gap 96,568), 14 viewer targets, 0 empty; `.mes` routes Fonts; four `pack_lv5` fi/fd rows route `Game fonts`. | Routing outcome is not viewer loading or preview proof. |
| 3 | All 27 families evidence-backed classification | PARTIAL | Matrix/audit cover 27/27 families; accepted v1/22 reconciliation: 4 proven / 3,295 rows = 3.167325%; 15 partial / 92,775 = 89.180148%; 8 no-viewer / 7,961 = 7.652527%; row-level 3,295 / 92,155 / 8,581; export evidence 18 families / 89,653 = 86.179120%, no evidence 9 / 14,378 = 13.820880%. | Directive Export only / Unsupported / Unverified split with an export verdict is not applied to all 27 families in one table; historical audit notes remain for some families; no-viewer families need final labels. |
| 4 | Claimed viewers verified preview | NOT MET | Preview measures: 6 families / 3,428 rows = 3.295172% full-family proof; 8 / 83,107 = 79.886765% sample/partial; 4 / 3,926 = 3.773875% headless-only; 9 / 13,570 = 13.044189% no preview evidence; matrix/audit 4 proven / 15 partial / 8 no-viewer. | No real-window GUI verification; whole-family preview missing for partial/no-viewer; open Textures first-visit defect from v1/20 report; 14 skip reports remain (skips are not passes). |
| 5 | Claimed exports tested | NOT MET (per-family evidence substantial) | Full-resource-family 8 families / 6,328 rows = 6.082802%; any verified converted export 18 / 89,653 = 86.179120%; no evidence 9 / 14,378 = 13.820880% (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463); real-data verification 19 / 90,764 = 87.247071%; data-table 224/303 pass, 79 named refusals, 0 fail; font 539 entries; model 8,821/8,822; animation 15,046/15,065; cell 128/138; script 1,055/1,068; cell-animation 108/108 first sequence; movie 6/6; audio 3/3 archives one sequence. | No all-family 104,031-row export pass; texture per-row manifest; remaining refusals data-table 79, model 1, animation 19, cell 10, script 13; cell-animation extra sequences in 14 rows; audio all 1,982 sequences; export buttons/All Files export paths need v1/06 wiring; no fresh exe export run. |
| 6 | No critical navigation defects | NOT VERIFIED / OPEN DEFECT | Routing gate 53 rows / 27 families / 28 inventory families; association audits; hosted Battle actions and Event scripts tabs; all 104,031 rows have a named outcome; v1/20 diagnosis documents open product defect in `DqixTextureViewer.cs` (first Textures visit shows 0 rows/no inspector on accepted ws-a2 and QA copies). | Product fix for empty first Textures section (product code unchanged in round 6); real-window and clean-room navigation acceptance; no GUI click-through. |
| 7 | No unresolved critical regressions | PARTIAL | Pipeline `3210307064` on `2205f03` retry GREEN (139 suites, 0 failures, 14 skip reports, retry gate job 354.365 s, `GATE-END` 324,360 ms); focused suites 323 / 213 / 25 / 38 / 2,971 / 18 pass; `-DryRun` 4/4; docs stage 381 files pass; pinned build 0 errors / 11 warnings. | Open Textures first-visit navigation defect; no fresh exe or clean-room regression run; 14 skip reports; new-head pipeline pending at writing (record in final report). |
| 8 | GitLab CI required release jobs pass | NOT MET for new head (last verified `2205f03`) | Pipeline `3210307064` on `2205f03` retry green (retry job `19059219887` success 354.365455 s, IID 191; original job failed on `Test-DqixNavigationDpi` ToolTip access violation). | Green pipeline for the final round 6 head (merges `3ec4b67`, `c6b0055`, `d9262f0` plus docs/ledger); `accept:release` not run; optional package jobs not run. |
| 9 | Portable exe builds | NOT MET | Pinned SDK Release compile passes (0 errors, 11 warnings); latest portable exe remains old `6b50b5e5dd60`; no exe build until Jay asks. | Fresh portable exe/package build on the consolidated head; Jay authorization. |
| 10 | Clean-environment Windows acceptance passes | NOT MET | `-DryRun` 4/4 on pinned exe; acceptance checklist/plan updated by v1/19 and v1/20 with headless/fresh-exe/screen tags and fresh-exe command order; old clean-room headless steps 0-7 and 9 passed only on old `6b50b5e5dd60`; step 8 NOT TESTED. | Fresh portable exe, clean-room run on current head, step 8, full Windows acceptance. |
| 11 | Install and first-launch instructions complete | NOT VERIFIED | Acceptance checklist/plan contain fresh-exe command order and full A4-01..A4-38 split with headless/fresh-exe/screen tags; existing release/install docs predate consolidation. | Re-audit and update install and first-launch instructions against the fresh portable exe. |
| 12 | Final coverage report and release notes published | NOT MET | Matrix, routing, broken-association, no-panel, closeout, verification, audit, release-gate export evidence and ledger updated with corrected totals and 9-family list. | Final published coverage report and approved updated release notes for the consolidated head; no release declaration. |

### 16.5 Branch queue, gaps and items needing Jay

Round 6 record; superseded for the current queue by section 17.2 (all five round 7 branches are merged).

| Branch | Remote tip | State | Action |
| --- | --- | --- | --- |
| `v1/22-export-refusal-review-and-gate-evidence` | `c23ac96` | merged as `3ec4b67` | None; matrix/coverage corrections accepted. |
| `v1/19-acceptance-readiness` | `1246cfa` | merged as `c6b0055` | None; acceptance evidence merged. |
| `v1/20-navigation-checkpoint-diag` | `a1ba1bd` | merged as `d9262f0`; finished report | None; navigation diagnosis merged. |
| `v1/22-navigation-gate-evidence` | no remote tip on `origin` or `gitlab-dqix` | in-flight/absent | Leave alone. |
| `v1/23-texture-export-manifest-and-limits` | no remote tip on `origin` or `gitlab-dqix` | in-flight/absent | Leave alone. |

Remaining gaps and owners:
- **Open navigation defect**: first Textures visit shows 0 rows/no inspector in
  `DqixTextureViewer.cs` on the accepted workspace and QA copies (v1/20
  diagnosis). Owner: product/Jay for fix; Agent 4 for rerun of
  `Test-DqixNavigation.ps1` on real workspace after fix. Product code was not
  changed in round 6.
- **Real-window look**: Game fonts route, Battle actions and Event scripts
  tabs, export button/All Files paths, font/model preview, and the remaining
  on-screen checks. Owner: Jay with Agent 4 acceptance evidence.
- **Fresh portable exe build**: owner Jay; only when Jay asks or at the release
  gate. Not done in round 6; latest exe remains old `6b50b5e5dd60`.
- **Stale `dqix-ws-nops2` re-preparation**: owner workspace preparation
  (Agent 1/2); consistent read-only evidence used `ws-a2`.
- **`Test-DqixSpritePreview` external input `Sprites.md`**: owner Agent 1.
- **Remaining named refusals/limits**: export animation 19 (14 BTA0, 5 BTP0),
  cell 10 (5 affine, 5 empty static cell 0), script 13 DAT, data-table 79
  (51 itemdt, 10 itemplace2/itemdrop2, 5 mon_list, 5 mon_data, 5 enchab,
  1 mon_btldata, 1 mons_info2, 1 verinfo), model 1; cell-animation extra
  sequences in 14 rows; association texture 7,069 and sprite 116; audio one
  sequence per archive with playback proof only on `bgm.sdat`. Owner Agent 2
  (export) and Agent 1 (routing/association).

Needs from Jay:
1. Fresh portable exe build authorization when ready (keep "no exe build until
   Jay asks").
2. On-screen checks with the fresh exe: real-window look of Game fonts route,
   Battle actions and Event scripts tabs, export button/All Files paths,
   font/model preview, and the other screen-tagged acceptance items; rerun of
   the Textures first-visit navigation check after the product fix.
3. Decision on the **219 unlinked 3D maps** (link/keep as-is/report scope).

### 16.6 Push, tag, disk and pipeline on the new head

- Round 6 merge commits: `3ec4b67` (v1/22 export refusal review), `c6b0055`
  (v1/19 acceptance readiness), `d9262f0` (v1/20 navigation checkpoint
  diagnosis). Docs reconciliation and this ledger commit were staged with
  explicit path lists and pushed to both `origin` and `gitlab-dqix`
  `release/v1.0-integration`; both remotes were verified at the final head.
- Tag `v1.0.0` unchanged at `300922a95bf6c06fef98cc9d18eb8633ba53775c`; no exe
  build/package, no `accept:release`, no deletions.
- C: free space 14 GB (98% used); no workspace, run, source or artifact data
  was deleted. Watch C: free space.
- Pipeline `3210307064` on `2205f03` is GREEN after retry (section 16.1); the
  pipeline on the final round 6 head is recorded in the final report.

## 17. Consolidation round 7 (2026-12-16): final merge round under the directive

This section supersedes section 16 where it says branches are in flight, the
first-Textures defect is open, or a new-head pipeline is pending. Jay said
"finish current jobs and give me a status report" and asked for no new work
after the running jobs end. Round 7 was integration only: no new features, no
product fixes beyond merged branch work, no exe build, no `accept:release`, no
tag move, no deletions.

### 17.1 Merges in order and conflicts resolved

Starting head `3e0357e790b36effef99bb7803ac9abef4edc700` (round 6; pipeline
`3210401342` / IID 195 green). All five branch tips were checked on
`gitlab-dqix` and fetched; `origin` had no branch tips for them. Merged one at
a time with `--no-ff`, resolving conflicts by keeping both sides' intent.

| Branch | Reviewed tip | Merge commit | Conflicts and resolution |
| --- | --- | --- | --- |
| `v1/22-navigation-gate-evidence` | `44fedbb` | `7177327` | Only `tests/workbench/helper-port-drift.json`; regenerated from the merged tree (`DqixTextureViewer.cs` 5,810 lines / 261 hunks / `0847d48c...`) and passed. Adds the navigation gate evidence report, All Files Ctrl+F focus, worker load path, 3D map row routing after 2D restriction, stale Scripts/Cell preview export guards, and staged model glTF lifetime. |
| `v1/23-navigation-defect-fixes` | `6ffda31` | `e3fe60c` | Product conflicts: `src/DqixDesktop/DqixTextureViewer.cs` kept the audio `try/catch ReleaseStage(directory)` guard and called `RefreshAudioNativeGuard()` only after a successful open; `src/DqixDesktop/Shell/AnimationsPage.cs` kept both `System.Security.Cryptography` and `System.Text`. Drift baseline regenerated (`5,892` lines / 265 hunks / `694a672c...`). Adds animation routing and clip selection, `Program.AttachFontPackage` Fonts wiring, ActiveSection for Packages/Game fonts/Research, Models indexing status, and audio STRM native export disabled/labeled metadata only. |
| `v1/23-texture-export-manifest-and-limits` | `e8453b7` | `f2fb8e0` | Doc conflicts in `release-gate-export-evidence`, `viewer-coverage-audit`, `viewer-coverage-matrix.csv` and `viewer-export-closeout`; kept All Files texture/sprite gap facts and v1/23 texture/sprite evidence. Adds per-row texture manifest (1,495/1,495 pass, 0 refused), named-limits register, corrected join CSV. |
| `v1/24-typed-export-and-gap-verdicts` | `6bb9361` | `7b3e5dd` | Doc conflict in `viewer-coverage-audit` gap #4; kept All Files routing facts and v1/24 sprite PASS historical-admitted wording. Adds typed numeric proof (61 rows, 19 pass, 42 named refusals, kept separate from text 224/303), 27 proof CSVs, resource-failures 37 stale rows converted to PASS historical admitted (0 FAIL in class), 9-family no-evidence verdicts, and register/release-gate Box 5 update. |
| `v1/21-textures-first-render-fix` | `4b6aa2e` | `0346705` | Product files auto-merged cleanly; both `DqixTextureViewer.cs` copies gained `nativeSectionRendered`, so no product conflict. Test conflict `Test-DqixNavigation.ps1` took the branch's test-owned model cache under checkpoint `DataWorkspace` while keeping `-Workspace` support; add/add `navigation-checkpoint-diagnosis` took the v1/21 updated report. Adds the first-Textures DPI regression check and aligned navigation test expectations; drift passes without a baseline change (`5,892` / 265 / `694a672c...`); checklist section 2b already present. |

Final round 7 merge head before docs/ledger: `0346705`. The docs reconciliation
and this ledger commit is the final head; its exact SHA, push result and
pipeline result are recorded in the final report.

### 17.2 Docs reconciliation, coverage totals and branch queue

Reconciled once after all merges:
- `docs/workbench/viewer-coverage-audit-2026-12-16.md`: added current coverage
  totals at top, marked the five-measure v1/17 section as a historical audited
  snapshot, fixed its stale "current" family totals, and added the v1/24 typed
  numeric proof to the data-table row.
- `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`: data-table row
  includes the v1/24 typed proof (19 pass / 42 named refusals, separate from
  text) alongside the v1/22 text result and All Files gaps.
- `docs/workbench/viewer-export-closeout-2026-12-16.md`: added the v1/24 typed
  proof/resource-failure/verdicts update with unchanged coverage totals.
- `docs/workbench/release-gate-navigation-evidence-2026-12-16.md`: added the
  round 7 integration note (fixes merged, product conflicts resolved, open
  blockers, gate unchanged).
- `docs/workbench/release-gate-export-evidence-2026-12-16.md`: added the round 7
  integration note with unchanged coverage totals and open Box 5.
- `docs/workbench/v1-0-acceptance-checklist-2026-12-16-agent4.md`: changed the
  former "known blocking" first-Textures defect to fixed on v1/21 with
  fresh-exe verification still required.

Current consolidated coverage totals (all current docs agree):
- Any verified converted export evidence: **18 families / 89,653 rows =
  86.179120% of 104,031**.
- No converted export evidence: **9 families / 14,378 rows = 13.820880%** =
  texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38;
  sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463.
- Full-resource-family converted export: **8 families / 6,328 rows = 6.082802%**.
- Real-data verification: **19 families / 90,764 rows = 87.247071%**; no
  independent verification 8 families / 13,267 rows = 12.752929%.
- Preview family-presence: 6 families / 3,428 rows = 3.295172%; 8 / 83,107 =
  79.886765%; 4 / 3,926 = 3.773875%; none 9 / 13,570 = 13.044189%.
- Classification: **4 families / 3,295 rows = 3.167325% proven**; **15 /
  92,775 = 89.180148% partial**; **8 / 7,961 = 7.652527% no-viewer**; row-level
  3,295 / 92,155 / 8,581; non-gap no-viewer 498 / 96,568 = 0.515699%.
- Data-table: text 303 attempted / 224 pass / 79 named refusals / 0 fail; v1/24
  typed numeric 61 rows / 19 pass / 42 named refusals, kept separate. Texture:
  1,495/1,495 inventory rows pass, 0 refused; 2,226 catalog rows accounted
  (1,492 source + 734 derived), 46,146 PNG, 57,590,288 B. Current unique export
  refusals: 122 = data-table text 79 + model 1 + animation 19 + cell 10 +
  script 13.

Branch queue now (no branch left in this round's queue):

| Branch | Tip | State | Action |
| --- | --- | --- | --- |
| `v1/22-navigation-gate-evidence` | `44fedbb` | merged as `7177327` | None. |
| `v1/23-navigation-defect-fixes` | `6ffda31` | merged as `e3fe60c` | None. |
| `v1/23-texture-export-manifest-and-limits` | `e8453b7` | merged as `f2fb8e0` | None. |
| `v1/24-typed-export-and-gap-verdicts` | `6bb9361` | merged as `7b3e5dd` | None. |
| `v1/21-textures-first-render-fix` | `4b6aa2e` | merged as `0346705` | None. |

Known open items recorded for this round:
- **Reference workspace font checkpoint pins are stale.** The checkpoint pins
  font manifest `03EB131ED7BE81BB209956B27B857B13DE3394E60E9626EC7CE859629B653BE1`,
  but the real `FONT_MASK_LIBRARY/manifest.json` SHA-256 is
  `401C1F5D609001236AFD7F89F98B7B6B82327F53F39F6F6B5A8B7D728740C982` (stage-fonts
  receipt pin is also stale). Default startup on that workspace will not bind
  the Fonts package until the pins/receipt are refreshed; do not weaken pin
  verification.
- **Audio native stream export 0-byte API path is CLOSED in round 3
  (`9688b86`).** `DqixAudioInventory.ReadStream` no longer overwrites the FAT
  record size with `0` (`stream.Size = fatIndex >= 0 ? 0 : 0;` removed), so
  each STRM reports its FAT size and `DqixAudioBrowser.SelectedNativeBytes` /
  `ExportSelectedNativeTo` return or write the full stored STRM resource. New
  focused test `tests/readers/audio/Test-DqixAudioStreamSize.ps1` passes 24
  checks on real `bgm.sdat` (3 STRM parts, positive sizes, native bytes and
  export SHA-256 match the resource, stream decode intact).
- **First Textures visit defect is fixed on v1/21 and merged cleanly.**
  `nativeSectionRendered` is in both `DqixTextureViewer.cs` copies; the merged
  tree's `Test-DqixNavigationDpi.ps1` passes 26 assertions including the new
  first-Textures check; real-window/fresh-exe verification remains.
- **Release gate stays open exactly as before.** No box improves in round 7:
  boxes 1 and 2 met for accounting/routing only; box 3 partial; box 4 not met;
  box 5 not met (texture per-row gap closed, typed numeric proof added, other
  limits open); box 6 not verified; box 7 partial; box 8 requires the final-head
  pipeline (result in final report); boxes 9 and 10 not met; box 11 not
  verified; box 12 not met.
- Other open items: 14 skip reports in the gate (skips are not passes);
  `Test-DqixSpritePreview` blocked by external `Sprites.md`; model full
  real-workspace index and glTF run; Cell cell-PNG export; Scripts export
  action; Symbols/Player Preview controlled surfaces; fresh portable exe,
  clean-room and on-screen acceptance; decision on the 219 unlinked 3D maps.

### 17.3 Checks run on the merged tree

| Check | Result | Measured |
| --- | --- | --- |
| Pinned SDK build `C:\\Users\\johnn\\AppData\\Local\\dotnet10\\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` | PASS exit 0 | 0 errors, 11 warnings; 19.03 s |
| `Test-DqixHelperDrift.ps1` | PASS exit 0 | 18 checks; `DqixTextureViewer.cs` 5,892 differing lines / 265 hunks / `694a672cca9fce50`; baseline unchanged |
| `Test-DqixAllFilesPage.ps1` | PASS exit 0 | 325 checks, synthetic gate fixture |
| `Test-DqixNavigationDpi.ps1` | PASS exit 0 | 26 assertions (includes first-Textures regression check) |
| `Test-DqixTestRegistry.ps1` | PASS exit 0 | 2,971 checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified) |
| `ci/Run-DqixPipeline.ps1 -Stage docs` | PASS exit 0 | 384 tracked markdown files present and non-empty |
| `git diff --check` | clean | exit 0 |

No full local `Test-DqixPublicReadiness.ps1` rerun; the final-head CI pipeline
runs the full ROM-free gate. No exe build/package, no `accept:release`, no tag
move, no deletions and no GUI screen viewed.

### 17.4 Push, tag, disk and pipeline

- Final head pushed to `gitlab-dqix` and `origin` `release/v1.0-integration`;
  exact head SHA and CI pipeline result are recorded in the final report.
- Tag `v1.0.0` unchanged at `300922a95bf6c06fef98cc9d18eb8633ba53775c`; no exe
  build/package, no `accept:release`, no deletions.
- C: free space **8.6 GB (99% used)** after build/test artifacts; no workspace,
  run, source or artifact data was deleted. Watch C: free space.
- Final-head pipeline result is recorded in the final report.

## 18. Branch consolidation, fresh portable exe and section 2b headless acceptance (2026-12-16/17)

Housekeeping round from canonical head
`8250392e5471a4e094916f3916008d5e9461b97a`: consolidate remote branches to
the four-branch scheme, build one fresh portable exe from `8250392`, and run
the section 2b headless acceptance checks. Feature freeze kept: no feature
changes, no tag move, no `accept:release`, and no exe build beyond the one
fresh portable exe.

### 18.1 Branch scheme and remote consolidation

Active branch scheme for later rounds (exactly four branches on both
`gitlab-dqix` and `origin`):

| Branch | Role |
| --- | --- |
| `release/v1.0-integration` | Canonical integration branch |
| `work/agent1` | Agent 1: All Files, Inventory & Routing |
| `work/agent2` | Agent 2: Viewer Completeness & Export |
| `work/agent4` | Agent 4: Windows UX and QA acceptance |

Later rounds branch from and merge into these three work branches; no other
long-lived branches remain on either remote. At consolidation all four pointed
at `8250392e5471a4e094916f3916008d5e9461b97a`. This ledger commit is docs only
on top of `8250392`, and all four branches were fast-forwarded together to it;
the exact head SHA is recorded in the final report.

Archived remote branches: **77 non-active branches** were archived as
lightweight tags on `gitlab-dqix` at each branch's tip, verified with
`git ls-remote --tags gitlab-dqix 'refs/tags/archive/*'`, then deleted on both
`gitlab-dqix` and `origin`. A branch already named `archive/*` (22 branches)
uses the tag `archive/archive/<name>` to avoid a collision. No unmerged and
untagged tip was deleted.

`master` handling: the `origin` `master` tip `c2994dc2b7262cf02aee712549aeff2fa0b95733`
(unmerged into `8250392`) is archived as tag `archive/master`; the GitLab
`master` tip `715a28a0d5054f79fee1bff960e66ba3cf37ff9b` was already merged into
`8250392`. The default branch on both remotes was changed to
`release/v1.0-integration` so `master` could be deleted; GitLab `master`
protection was removed only for `master`, and `release/*` protection was not
touched. `master` is deleted on both remotes.

Tag `v1.0.0` is unchanged: annotated tag `5d066a8144dfde4c085ac173e90e0572f12a9881`
to commit `300922a95bf6c06fef98cc9d18eb8633ba53775c`. Final remote check:
`gitlab-dqix` and `origin` each have exactly four heads at the same SHA,
`gitlab-dqix` has 77 `archive/*` tags, and both remotes default to
`release/v1.0-integration`.

Archived branch names (77; each archived as `archive/<name>`, or
`archive/archive/<name>` for the 22 `archive/*` branches):
`a2/all-files-resource-contract-2026-12-15`,
`a2/inventory-reconciliation-2026-12-15`, `a2/map-links-2026-12-16`,
`a3/all-files-acceptance-2026-12-15`, `archive/initial-root-5e36378`,
`archive/stash-csharp-migration-2026-12-10-0403`,
`archive/stash-csharp-migration-2026-12-10-0403b`,
`archive/stash-csharp-migration-2026-12-10-0404`,
`archive/stash-csharp-migration-2026-12-11-0417`,
`archive/stash-csharp-migration-2026-12-11-0432`,
`archive/stash-csharp-migration-2026-12-11-0432-full`,
`archive/stash-csharp-migration-2026-12-11-1116`,
`archive/stash-master-2026-10-16-1536`, `archive/stash-master-2026-10-18-0150`,
`archive/stash-master-2026-10-18-0317`, `archive/stash-master-2026-10-18-0449`,
`archive/stash-master-2026-10-18-0454`, `archive/stash-master-2026-10-18-1815`,
`archive/stash-release-v1.0-integration-2026-12-12-0339`,
`archive/stash-v1-03-census-2026-12-12-0318`,
`archive/superseded-a1-integration-bb0981b`,
`archive/superseded-csharp-migration-184b992`,
`archive/superseded-csharp-migration-1d35571`,
`archive/superseded-csharp-migration-5cf3109`,
`archive/superseded-csharp-migration-5daf032`,
`archive/superseded-master-c518634`, `checkpoint/root-uncommitted-2026-12-13`,
`checkpoint/v1-07-audio-2026-12-13`, `chore/remove-powershell-dependency`,
`feat/all-files-universal-access`, `fix/movies-export-colour-scale`, `master`,
`perf/gate-speed-and-load-metrics-2026-12-15`, `phase0/a2-evidence`,
`phase0/a2-model-line`, `qa/v1-acceptance-2026-12-15`,
`qa/v1-acceptance-2026-12-16`, `v1/01-infrastructure`, `v1/03-census`,
`v1/04-qa`, `v1/04-shell`, `v1/05-allfiles-batch-fixes`, `v1/06-desktop`,
`v1/07-allfiles-default-viewer-link`, `v1/08-viewer-coverage-audit`,
`v1/09-pipeline-speed`, `v1/10-viewer-frame-previews`,
`v1/11-allfiles-routing-gaps`, `v1/12-gate-suite-speed`,
`v1/13-gate-top-suites`, `v1/14-script-viewer`, `v1/14-viewer-gap-closeout`,
`v1/15-battle-action-viewer`, `v1/15-qa-viewer-checks`,
`v1/16-event-script-viewer`, `v1/16-qa-realdata-viewer-proof`,
`v1/16-viewer-wiring`, `v1/17-a3-a4-consolidation`,
`v1/17-allfiles-routing-audit`, `v1/17-viewer-export-audit`,
`v1/18-ci-reliability-and-speedup`, `v1/18-ux-audit-and-acceptance-ready`,
`v1/18-viewer-export-closeout`, `v1/19-acceptance-readiness`,
`v1/19-allfiles-association-fixes`, `v1/19-export-full-row-verification`,
`v1/20-export-gap-closure`, `v1/20-host-battle-and-event-viewers`,
`v1/20-navigation-checkpoint-diag`, `v1/21-export-defects-and-next-family`,
`v1/21-no-panel-evidence-audit`, `v1/21-textures-first-render-fix`,
`v1/22-export-refusal-review-and-gate-evidence`,
`v1/22-navigation-gate-evidence`, `v1/23-navigation-defect-fixes`,
`v1/23-texture-export-manifest-and-limits`,
`v1/24-typed-export-and-gap-verdicts`.

### 18.2 Fresh portable exe

One fresh portable exe was built from clean `8250392` with pinned SDK
`10.0.405` through `Publish-DqixSingleFile.ps1`. Direct publish does not write
`artifact.json`, so the package-stage receipt was written to `dist/artifact.json`
and `ci/Save-DqixArtifact.ps1` copied it (PASS).

| Field | Value |
| --- | --- |
| Path | `C:\ci\artifacts\DQIXAssetExplorer-8250392e5471.exe` |
| Bytes | 299,991,894 |
| SHA-256 | `710d0276ed50619cad01ad95007b389984b834880a36b4cf67445c7c5112537e` |
| Version | `DQIX Asset Explorer 1.0.0+8250392e5471.8250392e5471a4e094916f3916008d5e9461b97a` |

No other exe was built; the exe remained unchanged at the end of the run.

### 18.3 Section 2b headless acceptance

Fresh root: `J:\DQIX\acceptance-8250392-01`. Preparation completed with
`Complete: True`, 12 executed stages, validated checkpoint with 16,026 assets /
21,042 occurrences, inventory 104,031 entries, data fingerprint
`b6c83585cb7aa38c95dab9ebfd6ee27a84b200efff557386b65a3f3de55f47b6`, and no
`INCOMPLETE.txt`. Prepare took about 25 minutes.

The original `tests/workbench/Invoke-DqixAcceptance.ps1` passed A4-01, A4-29,
A4-03 and A4-22, then exited **127** after preparation and before writing
`evidence\headless-results.tsv`. The exit 127 cause was not confirmed. The
prepared root was verified valid, and the remaining checks were run directly
against it with a temporary continuation script; results are in
`evidence\headless-results-continued.tsv` (7 PASS / 2 FAIL of 9):

| Check | Result | Detail |
| --- | --- | --- |
| A4-35 | PASS | 12 executed stages, 1 build, validated checkpoint 16,026/21,042, inventory present |
| A4-30 | PASS | Pinned apicula and ffmpeg hashes; 3 contract files, 9 code files |
| A4-04 | PASS (headless part) | ValidateOnly exit 0 in 40.5 s, `startup ok (Ready)`; visual part manual |
| A4-32 | PASS | ValidateOnly exit 0; SelfCheck exit 0, 23 sections |
| A4-36a | PASS | PerformanceProbe 26.4 s, ConverterProbe 0.8 s, both exit 0 |
| A4-36b | FAIL as written | Checklist script omits `-Workspace`; exit 1, 0.2 s, `No workspace was chosen...` |
| A4-36c | FAIL as written | Checklist script omits `-Workspace`; exit 1, 0.2 s, `No workspace was chosen...` |
| A4-02 | PASS (headless part) | App folder holds only `DQIXAssetExplorer.exe`; visible-window check manual |
| A4-38 | PASS | Exe, ROM and accepted checkpoint hashes unchanged; 0 DQIX processes |

The A4-36b/A4-36c failures are a checklist defect, not a product defect: a
single-file bundle requires `-Workspace`. Reruns with corrected arguments
passed:

- **A4-36b MovieBatch PASS**: `-MovieBatch -Workspace <ws> -Build <build> -Out <out> -RomPath <rom>`,
exit 0, 6 of 6 MP4 files, all six reference SHA-256 hashes matched, staging
leftovers 0. Log: `evidence\movie-batch-workspace.out.txt`.
- **A4-36c MoviePlay PASS**: `-MoviePlay "<movie>" -Workspace <ws> -Out <out>`,
exit 0, declared frames 1196, frames shown 1196, declared rate 12 fps, player
rate 12 fps, play seconds 102.929, player picture 6,017 bytes. Log:
`evidence\movie-play-workspace2.out.txt`. Argument order matters: `-MoviePlay`
takes the movie path as its immediate value, so `-Workspace` must come after
the movie path (or after `-Out`); putting `-Workspace` first makes `-MoviePlay`
read no value and the app opens its main window.

A4-28 limitation: the watched Desktop/Documents/LocalAppData/TEMP recently
changed DQIX names were operator/other-agent files (`dqix-cleanup-agent3`,
`dqix-cleanup-agent3b`, `gitlab-dqix-heads-now.txt`, `dqix-version-*.txt`, and
`dqix-release-out`), not app-created files. The A4-28 snapshot was therefore
not cleanly verified in this round.

On-screen phase (checklist section 2b step 4, only after the headless script
exits 0) did not run: section 4 walk items 1-7 (A4-02, A4-05..A4-21,
A4-23..A4-28, A4-31, A4-37 and screen parts of A4-38), A4-03 windowed
dialog, A4-24 protected-destination attempts, and A4-23 export walk remain
waits for Jay's screen.

### 18.4 Checks on the ledger change

- `ci/Run-DqixPipeline.ps1 -Stage docs`: PASS (tracked markdown files present
  and non-empty).
- `git diff --check`: clean.
- Active branch heads and archive tags rechecked on both remotes after push;
  `v1.0.0` unchanged.
- C: free space after this work: **92 GB free (81% used)**; J: 105 GB free
  (95% used). Cleanup agent space recovery was not repeated here.

### 18.5 Local cleanup list (not deleted; for cleanup agent)

Local branches (81 total including `release/v1.0-integration`; the 80 below
are cleanup candidates, plus the local checkout branch itself stays):
`a2/all-files-resource-contract-2026-12-15`,
`a2/inventory-reconciliation-2026-12-15`, `a2/map-links-2026-12-16`,
`a3/all-files-acceptance-2026-12-15`, `archive/initial-root-5e36378`,
`archive/stash-csharp-migration-2026-12-10-0403`,
`archive/stash-csharp-migration-2026-12-10-0403b`,
`archive/stash-csharp-migration-2026-12-10-0404`,
`archive/stash-csharp-migration-2026-12-11-0417`,
`archive/stash-csharp-migration-2026-12-11-0432`,
`archive/stash-csharp-migration-2026-12-11-0432-full`,
`archive/stash-csharp-migration-2026-12-11-1116`,
`archive/stash-master-2026-10-16-1536`, `archive/stash-master-2026-10-18-0150`,
`archive/stash-master-2026-10-18-0317`, `archive/stash-master-2026-10-18-0449`,
`archive/stash-master-2026-10-18-0454`, `archive/stash-master-2026-10-18-1815`,
`archive/stash-release-v1.0-integration-2026-12-12-0339`,
`archive/stash-v1-03-census-2026-12-12-0318`,
`archive/superseded-a1-integration-bb0981b`,
`archive/superseded-csharp-migration-184b992`,
`archive/superseded-csharp-migration-1d35571`,
`archive/superseded-csharp-migration-5cf3109`,
`archive/superseded-csharp-migration-5daf032`,
`archive/superseded-master-c518634`, `checkpoint/root-uncommitted-2026-12-13`,
`checkpoint/v1-07-audio-2026-12-13`, `docs/current-docs-2026-12-15`,
`feat/all-files-universal-access`, `feat/fonts-symbols`,
`fix/area-model-manifest-auto`, `fix/bundled-apicula-toolpath`,
`fix/map-area-3d-selector`, `fix/map-area-manifest-message`,
`perf/gate-speed-and-load-metrics-2026-12-15`, `phase0/a2-model-line`,
`qa/v1-acceptance-2026-12-15`, `qa/v1-acceptance-2026-12-16`,
`v1/01-infrastructure`, `v1/03-census`, `v1/04-qa`, `v1/04-shell`,
`v1/05-allfiles-batch-fixes`, `v1/06-desktop`,
`v1/07-allfiles-default-viewer-link`, `v1/08-viewer-coverage-audit`,
`v1/09-pipeline-speed`, `v1/10-viewer-frame-previews`,
`v1/11-allfiles-routing-gaps`, `v1/12-gate-suite-speed`,
`v1/13-gate-top-suites`, `v1/14-script-viewer`, `v1/14-viewer-gap-closeout`,
`v1/15-battle-action-viewer`, `v1/15-qa-viewer-checks`,
`v1/16-event-script-viewer`, `v1/16-qa-realdata-viewer-proof`,
`v1/16-viewer-wiring`, `v1/17-a3-a4-consolidation`,
`v1/17-allfiles-routing-audit`, `v1/17-viewer-export-audit`,
`v1/18-ci-reliability-and-speedup`, `v1/18-ux-audit-and-acceptance-ready`,
`v1/18-viewer-export-closeout`, `v1/19-acceptance-readiness`,
`v1/19-allfiles-association-fixes`, `v1/19-export-full-row-verification`,
`v1/20-export-gap-closure`, `v1/20-host-battle-and-event-viewers`,
`v1/20-navigation-checkpoint-diag`, `v1/21-export-defects-and-next-family`,
`v1/21-no-panel-evidence-audit`, `v1/21-textures-first-render-fix`,
`v1/22-export-refusal-review-and-gate-evidence`,
`v1/22-navigation-gate-evidence`, `v1/23-navigation-defect-fixes`,
`v1/23-texture-export-manifest-and-limits`,
`v1/24-typed-export-and-gap-verdicts`, `v1/agent1-accounting-2026-12-15`.

Local worktrees (39): `C:/Users/johnn/Desktop/dqix`,
`C:/Users/johnn/.local/share/opencode/worktree/bc4179/phase1-f02`,
`C:/Users/johnn/.local/share/opencode/worktree/bc4179/phase1-pc`,
`C:/Users/johnn/.local/share/opencode/worktree/bc4179/phase1-sd`,
`C:/Users/johnn/Desktop/dqix-wt/a1-release`,
`C:/Users/johnn/Desktop/dqix-wt/a2-contract`,
`C:/Users/johnn/Desktop/dqix-wt/a2-gate`,
`C:/Users/johnn/Desktop/dqix-wt/a2-map-links`,
`C:/Users/johnn/Desktop/dqix-wt/a2-reconcile`,
`C:/Users/johnn/Desktop/dqix-wt/a3-allfiles`,
`C:/Users/johnn/Desktop/dqix-wt/agent4-qa`,
`C:/Users/johnn/Desktop/dqix-wt/area-manifest-auto`,
`C:/Users/johnn/Desktop/dqix-wt/map-area-3d-selector`,
`C:/Users/johnn/Desktop/dqix-wt/map-area-auto-fix`,
`C:/Users/johnn/Desktop/dqix-wt/phase0-a2`,
`C:/Users/johnn/Desktop/dqix-wt/rel`,
`C:/Users/johnn/Desktop/dqix-wt/v1-01`,
`C:/Users/johnn/Desktop/dqix-wt/v1-03`,
`C:/Users/johnn/Desktop/dqix-wt/v1-04`,
`C:/Users/johnn/Desktop/dqix-wt/v1-05`,
`C:/Users/johnn/Desktop/dqix-wt/v1-07`,
`C:/Users/johnn/Desktop/dqix-wt/v1-08`,
`C:/Users/johnn/Desktop/dqix-wt/v1-09-pipeline-speed`,
`C:/Users/johnn/Desktop/dqix-wt/v1-10`,
`C:/Users/johnn/Desktop/dqix-wt/v1-12-gate-suite-speed`,
`C:/Users/johnn/Desktop/dqix-wt/v1-13-gate-top-suites`,
`C:/Users/johnn/Desktop/dqix-wt/v1-14`,
`C:/Users/johnn/Desktop/dqix-wt/v1-15-qa-viewer-checks`,
`C:/Users/johnn/Desktop/dqix-wt/v1-16-qa-realdata-viewer-proof`,
`C:/Users/johnn/Desktop/dqix-wt/v1-17-a3-a4-consolidation`,
`C:/Users/johnn/Desktop/dqix-wt/v1-18`,
`C:/Users/johnn/Desktop/dqix-wt/v1-18-ci-reliability-and-speedup`,
`C:/Users/johnn/Desktop/dqix-wt/v1-18-ux-audit-and-acceptance-ready`,
`C:/Users/johnn/Desktop/dqix-wt/v1-19-acceptance-readiness`,
`C:/Users/johnn/Desktop/dqix-wt/v1-20-navigation-checkpoint-diag`,
`C:/Users/johnn/Desktop/dqix-wt/v1-21-textures-first-render-fix`,
`C:/Users/johnn/Desktop/dqix-wt-canonical`,
`C:/Users/johnn/Desktop/dqix-wt-qa2`, `J:/a3-wt-fonts`.

### 18.6 Open items

- Update the section 2b headless script: add `-Workspace <folder>` to the
  MovieBatch and MoviePlay calls, and put `-MoviePlay <movie>` first so the
  movie path binds before `-Workspace`. The commands fail as written on a
  single-file bundle; both pass with corrected arguments.
- The original headless script exit 127 after preparation is unexplained; the
  prepared root itself validated cleanly.
- A4-28 snapshot was not cleanly verified because other agents created DQIX
  names in the watched folders during the run.
- On-screen acceptance step 4 (A4 screen items, windowed refusal, protected
  destinations, export walk) was not started; it waits for Jay's screen after
  a clean headless exit 0.
- Cleanup agent still owns local branch/worktree deletion from section 18.5;
  no local branch or worktree was deleted by this round.

### 18.7 Pipeline 97373df result and resumed section 2b headless run

This subsection supersedes sections 18.4, 18.6 and 18.3 where they say the
`97373df` pipeline is unverified, the section 2b script still has missing
`-Workspace` flags, A4-28 is not clean, or `headless-results.tsv` is absent.

**Pipeline on `97373df`:** green per the Windows runner log and gate log. All
five jobs succeeded: `docs:check` job `19062912583` PASS 36.62 s;
`smoke:runner` job `19062912584` PASS 16.03 s; `validate:repository` job
`19062912585` PASS 30.98 s; `build:desktop` job `19062912586` PASS 51.68 s;
`test:rom-free-gate` job `19062912587` PASS 334.48 s. Gate log
`dqix-pipeline-gate-9f9218ce8c4f4483908046c8696c71aa.log`: 139 ROM-free
suites, 14 skip reports from 13 suites, 0 failures, `GATE-METRIC|total|310209`
ms, `GATE-END|2026-12-16T19:40:26.8866671-07:00|310209|JAY`. The numeric
pipeline ID was not read (GitLab API unavailable); the result is from the
runner log and gate log. Skips are not passes.

**Script fix (`tests/workbench/Invoke-DqixAcceptance.ps1`):**
- MovieBatch now passes `-Workspace <ws>` with the rest of its arguments.
- MoviePlay now passes `-MoviePlay <movie> -Workspace <ws> -Out <out>`;
the movie path stays immediately after `-MoviePlay` so it binds before
`-Workspace`.
- Added an opt-in `-ResumePrepared` switch. A normal run still refuses any
existing root. Resume mode requires the existing root and prepared workspace,
requires the copied exe in the existing root to match `-ExePath` by SHA-256,
skips the exe copy and `-Prepare`, and keeps the same prepared-build checks
(12 executed stage receipts, validated checkpoint 16,026 assets / 21,042
occurrences, inventory present, no `INCOMPLETE.txt`).
- No product code, no exe build, no tag move.

**Resumed headless acceptance on `J:\DQIX\acceptance-8250392-01`:**
run against `C:\ci\artifacts\DQIXAssetExplorer-8250392e5471.exe` with the
fixed script and `-ResumePrepared`. Exit **0**, **14 passed, 0 failed of 14**,
elapsed 5.4 minutes. Results: `evidence\headless-results.tsv`; stdout:
`evidence\headless-run.out.txt`; stderr empty. All 14 checks PASS: A4-01,
A4-29, A4-03, A4-22, A4-35 (`resume=True`, builds=1, receipts=12,
nonExecuted=0, assets=16026/occurrences=21042, validated), A4-30, A4-04
(40.1 s, `startup ok (Ready)`), A4-32 (23 sections), A4-36a, A4-36b (exit 0,
6 files, `hashesMatch=True`, 33.3 s), A4-36c (exit 0, 1196 frames, 12 fps,
playSeconds=103.4, 110.3 s wall), A4-02, A4-28, A4-38 (exeSame=True,
romSame=True, acceptedSame=True, processes=0).

Exe and copied app exe SHA-256 both remain
`710d0276ed50619cad01ad95007b389984b834880a36b4cf67445c7c5112537e`; no DQIX or
ffmpeg process remains. C: free space 92 GB (81% used); J: 105 GB (95% used).
On-screen checklist step 4 is still not started and is ready for Jay on the
prepared root. The script fix and this ledger evidence were committed on
`work/agent1`, then all four active branches were fast-forwarded to that
commit; the exact commit SHA and branch heads are recorded in the final
report.

## 19. No-panel campaign, 2026-12-17: research reference rule and register

Canonical head at campaign start: `6969a2f`. Campaign goal: add viewer routes
and readers for all 7,328 real asset rows that have a named no-panel reason in
`docs/workbench/all-files-no-panel-audit-2026-12-16.md`. Non-asset rows stay
out of scope: ROM gaps 7,463, code 42, banner 1, `.svn` 265.

| Format group | Rows | Owner |
| --- | ---: | --- |
| NARC | 6,049 | A1 container |
| PAC | 466 | A1 container |
| CountOffset | 5 | A1 container |
| GPC1 | 2 | A1 container |
| tdata `.bin` nested in PAC | 85 | A1 container / A2 reader |
| NAT | 303 | A2 |
| BEFF | 107 | A2 |
| LI5 screen layers | 38 | A2 |
| minimap MBK/MAP | 3 | A2 |
| sound defines `#def` | 3 | A2 |
| sound defines SADL | 1 | A2 |
| script DAT refused | 13 | A2 |
| loose unresolved `.bin` | 338 | A2 |
| **Total** | **7,328** | |

The 85 tdata `.bin` rows are inside the 338 loose unresolved `.bin` rows in
the audit (245 event-localization, 85 tdata, 5 inevent, 3 loose/config). Do
not count them twice.

### 19.1 Campaign research rule (Jay reminder, 2026-12-17)

Every agent must check the critical research assets in our other repositories
before writing any reader or decoder. The six reference repositories are:

| ID | Repository | URL |
| --- | --- | --- |
| R1 | `recompsmith/Dragon-Quest-IX-Modern` | https://github.com/recompsmith/Dragon-Quest-IX-Modern |
| R2 | `birabittoh/DQ9Recompiled` | https://github.com/birabittoh/DQ9Recompiled |
| R3 | `ZevyaDev/dqix-decomp` (`decomp-matching` branch) | https://github.com/ZevyaDev/dqix-decomp/tree/decomp-matching |
| R4 | `DQIX/dqix-decomp` | https://github.com/DQIX/dqix-decomp |
| R5 | `ojsaucer/DQIX-3DS` | https://github.com/ojsaucer/DQIX-3DS |
| R6 | `sackchief/dqix-enhanced` | https://github.com/sackchief/dqix-enhanced |

The rules are:

1. Do not independently reverse engineer a format until the relevant existing
   implementations in these repositories are checked.
2. For each format, record the repository, exact commit hash, file and
   function. A branch name or default branch is not enough.
3. Do not copy unverified guesses. Record what was used, what was verified on
   our USA ROM (`YDQE`), and what stays unknown.
4. Prefer verified existing implementations over new rewrites.
5. A worker handoff must state the reference used for each format in its
   scope. A decoder with no reference check or no source record is rejected.

Earlier pins in `docs/workbench/v1-external-reference-register.md` are leads
only. A row below is not valid until the worker records the exact commit,
file, function and the result of the check on our ROM.

### 19.2 Reference register (kept with this ledger)

Entries start empty. The Master Agent fills the row at merge from the worker
handoff and the Agent 4 review. A row with no repository, commit, file and
function does not move to `merged`.

| Format | Rows | Owner | Repository | Exact commit | File | Function | What was used | Verified on our ROM | Still unknown | Status |
| --- | ---: | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| NARC | 6,049 | A1 | R1-R6 all six checked (see handoff) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R4/Zevya `NarcHandle.cpp` `IsFileValidNarc`, `Initialize`, `GetFileByIndex`; `FileIO.cpp` `GetFileInNarc`, `GetFileInNarcPermissive`; R1 `nds.py` `narc`, `mapmarks.c` `narc_file`; R2 `l5_archive.py` `read_narc`/`ReadNarc`; R5 `dqixnarc.py` `parse`; R6 `catalog.py` `legacy_bosses` BTAF/BTNF walk | Existing `DqixAssetContainers.ReadNarc` and `DqixArchiveView.FromNarc`; no copied guess | 6,049 NARC rows route to Packages; `s224a.chr` opens 4 named members, `stand.nsbtp` extract SHA matches, original export byte-identical; nested `bgii20_de.pac` reads 3 members and exports under its display name; Wave1 37 and Wave2 59 pass | Unusual BTNF directory layouts and non-CP932 names not in samples | merged |
| PAC | 466 | A1 | R1-R6 all six checked (see handoff) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R4/Zevya `PAC.cpp` `GetPACInnerFileHeader`, `GetFileInPAC`, `GetFileInPACByIndex`, `GetNumFilesInPAC`, `PAC.h` `PACInnerFileHeader`; R2 `ja-convert.py` `pac_members` (line 750), `l5_archive.py` `is_named_table_pac`/`read_named_table_pac`; R1/R5/R6 no PAC record parser found | Existing `DqixGraphics.ReadPac` exposed through `DqixArchiveView.FromPac` and `DqixContainerReader`; matches decomp record shape | 466 PAC rows route to Packages; `bg_btl3.pac` opens 13 named members; `battleaction.dat` opens as PAC by header with 53 members; nested `bg_cm_ec.pac` reads 9 members and exports under its display name; 2,087 PAC descendants route, including the 1 BEFF effect table (route tag `Effect tables` wired in round 3 at `bedc4cc`) | Zero-length or non-80-byte PAC records not in samples; separate named-table `.pac` variant not found | merged |
| CountOffset | 5 | A1 | R1-R6 all six checked; layouts in R2 and R6 | R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R2 `scripts/ja-convert.py` `tdata_ops` (line 914); R6 `tools/cheats/catalog.py` `legacy_bosses` (line 176), `runtime/forcebtl.c` (line 19); R1/R3/R4/R5 no CountOffset parser found | Existing count+offset rule in `DqixArchiveView.TryCountOffset`/`FromCountOffset` plus `DqixContainerReader` `.pac` count+offset sniff | 5 rows `fat:7514!0`..`!4` with 17 members each; all 85 members match inventory offsets, sizes and SHA-256; `tdata_fr.pac` header count 17, first offset 72, member 16 at 6963; panel lists `#0`..`#16`, extracts `0000.bin`, original exports `tdata_fr.pac` | Full schema of the other 17 sections; references document text sections 4, 11, 13 and 16 and section 16 boss rows only; no single viewer format for mixed sections | merged |
| GPC1 | 2 | A1 | R1-R6 all six checked; decomp in R4/R3 | R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R4/Zevya `include/Filesystem/GPC.h`, `src/Filesystem/GPCSignatures.cpp`, `src/Filesystem/GPC.cpp` `GetGPCInnerFileByCRC` (108), `LoadAndDecompressGPCHeaderAndInnerFileInfo` (145), `DecompressFileFromGPC` (243); R2 `l5_archive.py` `read_gpc2` (117), `read_gpc2_stored` (192); R1 `level5.py` `gpc` (52); R5 `dqixgpc.py` `parse` (83); R6 `rom_text.py` `gpc2` (135) | `DqixContainerReader` detects 4-byte prefixed GPC1 and raw GPC1, delegates to existing `DqixArchiveView.Read` and `DqixGpcVerifier`; outer prefix handled by measured `DqixGpcVerifier.Decode` | 2 rows `fat:3239` `ev99_liner.gp1` and `fat:3240` `ev99_ship.gp1` route to Packages; both decode inner GPC1 uncompressed with 2 stored NARC members matching inventory SHA-256; 4 child NARC rows route; panel scan finds both as `prefixed-GPC1`; original export keeps prefixed bytes | Only 2 prefixed GPC1 files exist; raw/non-prefixed GPC1 and other flag/metadata variants not in samples; outer 4-byte prefix not documented in references | merged |
| tdata `.bin` nested in PAC (subset of loose `.bin`) | 85 | A1/A2 | R2/R6 as CountOffset (all six checked for CountOffset) | R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R2 `ja-convert.py` `tdata_ops` (914); R6 `catalog.py` `legacy_bosses` (176), `forcebtl.c` (19); refusal in `src/DqixDesktop/Shell/AllFilesPage.cs` `DqixAllFilesRoute.IsTdataCountOffsetSection` / `TdataSectionReason` | Named refusal only; uses the CountOffset reference record and makes no guessed viewer | 85 tdata `.bin` descendants get the named CountOffset refusal and 0 route to a viewer; all 85 match the CountOffset inventory offsets, sizes and SHA-256 | Full schemas and semantics of the 17 mixed tdata sections remain unknown | merged |
| NAT | 303 | A2 | R1-R6 all six checked (`nat-data-tables-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R3/R4 `include/Resource/StringList.h`, `src/Resource/StringList.cpp` `StringList::NATData::Prepare`, `VerifySize`, `LoadFromMemory`, `GetStringFromNAT`, `GetNAT`; R5 `tools/dqixnat.py` `parse`, `tools/dqixitem.py` `parse_names`, `parse_items`; R2 `scripts/dq9_text_table.py` `parse_nat`; R1 `runtime/mapmarks.c` `load_names`, `mon_name`, `load_equip`; R6 `runtime/enemy_info.c` `nat_text`, `load_words`, `load` | `DqixNatPreview` in `DqixGameplayData.cs` uses the existing generic NAT/itemname/itemdt tables; fixed `ParseStringBank` first-record skip, `ParseItemExpl` string-size closure, mending bits and `mon_btldata` count mask | 303 census rows: 289 parsed / 14 named refusals / 55,817 preview rows; `Test-DqixNatPreview.ps1` 31 checks PASS; Agent 4 independent 162 checks PASS | Full schemas of the 14 refused tables; runtime meanings; All Files route tag `Data tables` wired in round 3 at `bedc4cc` | merged |
| BEFF | 107 | A2 | R3 used; R1-R6 all six checked (`beff-effect-tables-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R3 `src/Combat/Main/func_02055180.cpp`, `func_020546c8.cpp`, `func_02055108.cpp`, `func_02055120.cpp`, `func_02055138.cpp`, `func_02055150.cpp`, `func_020553ec.cpp`, `func_02058750.cpp`, `func_020589b8.cpp` (header/section pointers and key records); R1/R2/R4/R5/R6 no BEFF reader | `DqixBeffPreview` in `DqixGameplayData.cs` uses R3 variant A/B layouts | 107 rows: 107 parsed / 0 refused / 3,552 rows; 104 variant A / 3 variant B; `Test-DqixBeffPreview.ps1` 34 checks PASS; Agent 4 independent 26,446 checks PASS | Runtime effect semantics; variant B only 3 samples; All Files route tag `Effect tables` wired in round 3 at `bedc4cc` | merged |
| LI5 screen layers | 38 | A2 | R1-R6 all six checked; no LI5 reader found (`screen-layers-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R3 `SetSubScreenLayers_020daf20` / `ReadMainScreenLayers_020daf6c` are UI layer masks, not LI5; R2 `.lia` is an image extension only; no LI5/LIA parser in any repo | `DqixScreenLayerPreview` in `DqixGameplayData.cs` uses existing repo proof `docs/specs/lia-screen-layer.md` and `tests/readers/screen/DqixScreenLayers.cs`; measured 40-byte middle block; LI5 name refusal fixed to empty or not positive multiple of 32 | 38 census rows: 38 parsed / 0 refused / 2,264 rows; `Test-DqixScreenLayerPreview.ps1` 33 checks PASS; Agent 4 independent 130 checks PASS | Field meanings and graphics join; All Files route tag `Screen layers` wired in round 3 at `bedc4cc` | merged |
| minimap MBK/MAP | 3 | A2 | R1-R6 all six checked; no MBK/MAP reader (`minimap-manifest-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R1 `runtime/mapmarks.c` `load_pics` reads `minimap.gp2` via GPC helpers and skips non-`.bmmp`; no `.MBK`/`.MAP` parser in R1-R6 | Named refusal only; no reader added; uses existing `DqixAllFilesRoute` no-panel message | 3 raw GPC2 members (`C01M0000.MBK` 51,158 B, `C01M0001.MBK` 14,444 B, `C01M0000.MAP` 81,643 B) keep named refusal; Agent 4 independent 30 checks PASS | Layout and coding of `.MBK`/`.MAP` and field meanings; the 3 rows keep the named refusal after the round 3 route wave | merged |
| sound defines `#def` | 3 | A2 | R1-R6 all six checked; no SADL reader (`sound-defines-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No repository, file or function implements SADL; format from ROM samples and `research/unidentified/13-small-containers.md` / `docs/specs/ssar-sound-effect-binding.md` | `DqixSoundDefinesPreview` in `DqixGameplayData.cs` accepts `#def` header and parses `#define NAME VALUE` lines | 3 parsed (`bgm.sadl` 258, `se_btl.sadl` 2,534, `se_norm.sadl` 1,665 = 4,457 rows, 4,358 unique names; 9 duplicate names/99 rows); `Test-DqixSoundDefinesPreview.ps1` 24 checks PASS; Agent 4 independent 95 checks PASS | Runtime binding to SSAR/audio; All Files route tag `Sound defines` wired in round 3 at `bedc4cc` (the one refused SADL row still routes to the panel to show its exact refusal) | merged |
| sound defines SADL | 1 | A2 | no SADL reader in R1-R6 (`sound-defines-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No repository, file or function implements SADL; `sound_data.sadl` starts `#pragma once` with no `#define` | `DqixSoundDefinesPreview` exact named refusal `refused: no #def header.`; no viewer claim, 0 rows | `sound_data.sadl` (245 B) refused with exact reason; 0 rows and 0 columns; Agent 4 independent 95 checks PASS | Meaning and use of the `#include`-only SADL file | merged |
| script DAT refused | 13 | A2 | R1-R6 all six checked; R3/R4/R6 used (`script-dat-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | R3/R4 `src/Grotto/Main/TreasureMapFileData.cpp` `DetailedTreasureMapData::LoadLegacyBossStats` and `include/Grotto/Main/DetailedTreasureMapData.h` `LegacyBossStats`; R6 `tools/cheats/catalog.py` `legacy_bosses`, `runtime/forcebtl.c`, `runtime/mod_cheats.c`; R1/R2/R5 no reader | `DqixScriptDatPreview` in `DqixGameplayData.cs` decodes 2,417-byte 99-level rows; keeps ZevyaDev/DQIX stat-label order and records dqix-enhanced label disagreement | 13 `param.pac` members (`p_500..p_508`, `p_511..p_514`): 13 parsed / 0 refused / 1,364 rows (1,287 level + 77 move); `Test-DqixScriptDatPreview.ps1` 20 PASS; Agent 4 independent 170 PASS | Order of labels at `+0x08/+0x0A/+0x0C`; drop list meaning; runtime effect; All Files route tag `Script DAT` wired in round 3 at `bedc4cc` | merged |
| loose unresolved `.bin` (includes tdata) | 338 | A2 | R1-R6 all six checked; no layout reader (`loose-bin-2026-12-17.md`) | R1 `052943b8ee519cea23e8d48d0baac214b489c8f3`; R2 `51dc7350d74e75c1ff252ae351fd226a90908842`; R3 `a106274e8358f70e2f37ddad5edafc97205ac1cf`; R4 `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`; R5 `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`; R6 `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No reader covers `mapname.bin`, `mons_dmy.bin`, `shipMPos.bin` or the 16-byte placeholders; R2/R6 read different tagged `data/map/mapname.gp2`; R1 `mapmarks.c` reads `.bmmp`; R3/R4/R5 no match | `DqixLooseBinPreview` in `DqixGameplayData.cs`: raw readers/panels for 3 proved layouts; `Claimed(path)` true only for the 3 exact census paths; 250 placeholders refused by name; 85 tdata handled under CountOffset | 338 = 85 tdata (already merged) + 253 Wave 6: 3 parsed (`mapname.bin` 463, `mons_dmy.bin` 438, `shipMPos.bin` 204 = 1,105 rows) + 250 identical 16-byte placeholders refused with 0 rows/columns; `Test-DqixLooseBinPreview.ps1` 48 PASS; Agent 4 independent 53 PASS | Field meanings; 250 placeholders remain unresolved with named refusal; `Loose BIN` route wired in round 3 at `bedc4cc` only when `Claimed(row.OriginalPath)` is true, so placeholders and other unclaimed `.bin` rows stay unviewed | merged |

### 19.3 Review gate for every worker handoff

Reject the handoff and send the exact defect back to the owner when any of
these is true:

- the handoff does not name the repository, exact commit hash, file and
  function checked for a decoder in scope;
- the decoder was written by independent reverse engineering without a
  recorded check of the six repositories;
- unverified guesses are copied as facts, or the handoff does not separate
  what was used, what was verified on our ROM, and what stays unknown;
- a verified existing implementation was replaced by a new rewrite without
  a recorded reason;
- files outside the worker's ownership, or a non-asset group, are changed;
- the handoff or the Master pre-review has no clean pinned desktop build:
  `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`
  with .NET SDK 10.0.405 and 0 errors. A green PowerShell helper compile
  (`CompileAll2.ps1` / Add-Type) or `Test-DqixHelperDrift.ps1` is not proof
  that the desktop project compiles. Do not merge until this build exits 0.

### 19.4 Handoff text for Agent 1 and Agent 2

Include this text in the next handoff to both workers:

> Before you write a reader or decoder, check the six reference repositories:
> recompsmith/Dragon-Quest-IX-Modern, birabittoh/DQ9Recompiled,
> ZevyaDev/dqix-decomp (decomp-matching), DQIX/dqix-decomp, ojsaucer/DQIX-3DS,
> and sackchief/dqix-enhanced. Do not independently reverse engineer a format
> until the relevant existing implementations are checked. For each format,
> state the repository, exact commit hash, file and function you used, what
> was verified on our ROM, and what stays unknown. Do not copy unverified
> guesses. Prefer verified existing implementations over new rewrites. A
> decoder without a recorded reference check will be rejected at review.

### 19.5 Merge round 1: Agent 1 containers (2026-12-17)

- Starting canonical head `6969a2f`; `work/agent1` remote tip `4dfe2f1`
  (Wave 1 NARC/PAC, Wave 2 CountOffset/GPC1, review fixes) merged by
  fast-forward. Merged code head `4dfe2f1c7f6aae6053e56e27f205d960226a20dd`.
- Agent 4 review: APPROVE, no defects. Master pre-review: PASS. The three
  earlier defects are fixed and rechecked: six-repository reference record for
  NARC and PAC, Packages panel scan regression, nested original export name
  `container.bin`.
- `tests/registry.json` entry for `Test-DqixAllFilesPage.ps1` refreshed to 336
  synthetic checks (package/NARC, package/PAC, package/CountOffset and
  package/GPC1 route to Packages; 85 tdata `.bin` rows get the named refusal).
- Section 19.2 register rows filled for NARC, PAC, CountOffset, GPC1 and the
  85 tdata `.bin` refusal from the Agent 1 handoff; status merged.
- Checks on `4dfe2f1`: `tests/agent1/Verify-DqixContainerWave1.ps1` 37 PASS;
  `tests/agent1/Verify-DqixContainerWave2.ps1` 59 PASS;
  `Test-DqixAllFilesPage.ps1` 336 PASS; `Test-DqixPackageFontViews.ps1` 28 PASS
  (temporary workspace copy, removed after); `Test-DqixHelperDrift.ps1`
  18 PASS; `Test-DqixTestRegistry.ps1` 2,971 PASS. Scan measurements in a
  fresh process: real workspace 149 ms scan / 145 ms first panel (5,928
  containers); fresh 7,521-file copy 114 ms / 152 ms; cached second panel
  28 ms. True cold disk could not be tested because the OS cache cannot be
  flushed without administrator tools.
- Branch tips after the round 1 push: `release/v1.0-integration` and
  `work/agent1` advance; `work/agent2` stays at `0f43e87` and `work/agent4`
  stays at `f20c6fb` (round 2 awaits Agent 4 verdict).
- No exe build, no tag move, no `accept:release`, no ROM assets committed.
- Pipeline on the round 1 push failed at `build:desktop`; see subsection 19.6.

### 19.6 Round 1 pipeline on `04231f4`: FAILED at `build:desktop`

- Source: Windows runner log `C:\Users\johnn\Desktop\dqix-runner\runner.log`
  and gate log
  `dqix-pipeline-gate-41d080d550464ad68f6e4366acfb7741.log`. The numeric
  pipeline ID was not read because the GitLab API is unavailable; job IDs are
  from the runner log.
- `docs:check` job `19065659372`: success, 31.56 s.
- `smoke:runner` job `19065659373`: success, 25.51 s.
- `validate:repository` job `19065659374`: success, 46.66 s.
- `build:desktop` job `19065659375`: **FAILED**, exit status 1, 61.18 s. The
  desktop build (`src/DqixDesktop/DqixDesktop.csproj`, Release win-x64) reported
  3 errors:
  - `src/DqixDesktop/DqixTextureViewer.cs(2989,13): error CS0723: Cannot declare a variable of static type 'DqixUniversalInventory'`
  - `src/DqixDesktop/DqixTextureViewer.cs(2989,48): error CS0029: Cannot implicitly convert type 'Dqix.Working.DqixUniversalInventory' to 'DqixUniversalInventory'`
  - `src/DqixDesktop/DqixTextureViewer.cs(2992,52): error CS1061: 'DqixUniversalInventory' does not contain a definition for 'Find'`
  Cause: `OpenPackageMember` declares `DqixUniversalInventory inventory =
  AllFilesBrowser.Inventory;` at line 2989. In the desktop project the root
  static helper class `DqixUniversalInventory` hides
  `Dqix.Working.DqixUniversalInventory` from `AllFilesPage.cs`. The fix is to
  qualify it as `Dqix.Working.DqixUniversalInventory` (or use `var`). The line
  came from `0384a3f` and is still present at `4dfe2f1` and `04231f4`. Agent 1
  and Master pre-review checks compiled the PowerShell helper
  `DqixTextureViewer.cs`, not the desktop `src/DqixDesktop/DqixTextureViewer.cs`,
  so the desktop build was not covered before merge. Master reproduced the
  failure with `ci/Run-DqixPipeline.ps1 -Stage build`: exit 1, 3 errors and
  11 warnings in 15.40 s.
- `test:rom-free-gate` job `19065659376`: success, 314.32 s. 139 ROM-free
  suites ran: 129 ran, 10 skipped, 14 skip reports from 13 suites, 0 failures;
  `GATE-END|2026-12-16T22:36:12.8378443-07:00|289745|JAY`.
- Result: pipeline is RED. No blind retry was done. Agent 1 must fix line 2989
  in `src/DqixDesktop/DqixTextureViewer.cs` and pass the pinned desktop build
  (`dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`,
  0 errors) before the fix merges. Merge round 2 waits for that fix. Master
  changed no production code; this subsection is in a follow-up docs commit.

### 19.7 Desktop build gate (2026-12-17)

Round 1 failed only at `build:desktop`: the desktop project did not compile at
`src/DqixDesktop/DqixTextureViewer.cs:2989` (`DqixUniversalInventory` is
ambiguous in the desktop csproj), while all 139 ROM-free suites passed and the
PowerShell helper compile passed.

Why the helper drift check did not catch it: `Test-DqixHelperDrift.ps1` only
normalizes and diffs the loose root copy against `src/DqixDesktop/<name>.cs`
and compares that diff with `tests/workbench/helper-port-drift.json`. It never
compiles `src/DqixDesktop/DqixDesktop.csproj`. At `4dfe2f1` it passed 18 checks
(6,012 differing lines, 267 hunks) after the baseline was refreshed, while the
desktop build reported 3 errors. Even matching text would not prove the desktop
project compiles, because the desktop csproj compiles the root
`DqixUniversalInventory.cs` static class together with
`Shell/AllFilesPage.cs` `Dqix.Working.DqixUniversalInventory`, which the
PowerShell helper compile does not combine in one assembly.

Gate changes:

- Ledger 19.3 now rejects a handoff and blocks a merge until the pinned desktop
  build exits 0:
  `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`
  with .NET SDK `10.0.405`. PowerShell helper compilation
  (`CompileAll2.ps1` / Add-Type) and `Test-DqixHelperDrift.ps1` are not proof.
- `.gitlab-ci.yml` now runs `validate:repository` and `build:desktop` on every
  branch push (`$CI_COMMIT_BRANCH`), so worker branches get the desktop build
  check before merge, not only after a push to `release/v1.0-integration`.
  `build:desktop` calls `ci/Run-DqixPipeline.ps1 -Stage build`, which pins SDK
  10.0.405 and runs the exact command above. Merge request pipelines still run
  it when code files change. No production code changed and no exe was built.
- This gate fix does not fix the open `DqixTextureViewer.cs:2989` compile error;
  Agent 1 owns that fix and merge round 2 waits for it.

**Resolved by merge round 1b (`ca79a5e`, 2026-12-17):** Agent 1 commits
`306b953` (prefixed-GPC1 sniff methods 0-1 only, scan cache fingerprint
refresh, header check for all 5,928 candidates, Wave 2 69 assertions) and
`4953437` (line 2989 qualified as `Dqix.Working.DqixUniversalInventory`,
helper drift hash refreshed) were merged into `release/v1.0-integration` on
top of `07b145f` as merge commit
`ca79a5e391a984c594f0cc6aea041b5407e04409`. Pinned desktop build with SDK
10.0.405 (`dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`):
Build succeeded, 0 errors, 11 warnings on `4953437` and on merged `ca79a5e`.
Focused checks on `4953437`: Wave 1 37 PASS; Wave 2 69 PASS;
`Test-DqixAllFilesPage.ps1` 336 PASS; `Test-DqixHelperDrift.ps1` 18 PASS;
`Test-DqixTestRegistry.ps1` 2,971 PASS. Pipeline on `ca79a5e` is GREEN:
`docs:check` job `19066199459` success 17.58 s; `smoke:runner` job
`19066199460` success 12.74 s; `validate:repository` job `19066199461` success
22.50 s; `build:desktop` job `19066199462` success 29.22 s;
`test:rom-free-gate` job `19066199463` success 254.14 s (139 suites, 14 skip
reports from 13 suites, `GATE-END|2026-12-16T23:08:13.3413713-07:00|233053|JAY`).
Numeric pipeline ID was not read (GitLab API unavailable). Registry note for
`Test-DqixAllFilesPage.ps1` stays 336; Wave 2 69 is
`tests/agent1/Verify-DqixContainerWave2.ps1`, not a root `Test-Dqix*.ps1`, so
no registry row change. `work/agent2` and `work/agent4` were not moved; round
2 did not start. No exe was built.

### 19.8 Round 2 pre-review: Agent 2 commits `98e7107` and `97a9be7` (2026-12-17)

Pre-review only; not merged. Checked `98e7107` (0f43e87 defects) and `97a9be7`
(bf21a66 defects) on `work/agent2`, whose tip is `97a9be7`.

- **Scope and ownership:** the full Agent 2 branch diff from `6969a2f` touches
  only `DqixGameplayData.cs`, the six `docs/workbench/*-2026-12-17.md` reader
  records and the five `tests/readers/*` synthetic tests. No Agent 1 file, no
  shared Master file (`tests/registry.json`, `dqix-file-owners.json`, ledger),
  no binary asset. `98e7107` touches `DqixGameplayData.cs`, NAT/sound docs and
  the NAT test. `97a9be7` touches `DqixGameplayData.cs`, DAT/minimap docs and
  the DAT test.
- **Code sites verified:** equipment mending is `SBits(b, st, 128, 10)`;
  `ParseMonBattle` count is `U32(b, 0) & 0xFFF`; the DAT reader Note uses the
  current member's `storedBytes` head and `U32(storedBytes, 0)` max_hp (test
  case `64 19 00 00`, max_hp 6500).
- **Reference records:** NAT, SADL sound, script DAT and minimap docs each list
  all six campaign repositories with exact commits, files and functions, and
  separate what was used, verified on our ROM and still unknown. SADL records
  that no repository implements it (format from ROM samples, not a reference
  decoder). Minimap records no reader in the six repositories and keeps the
  named refusal. DAT records the stat-label disagreement between
  ZevyaDev/DQIX and dqix-enhanced and keeps the ZevyaDev/DQIX order.
- **Merged-tree check:** a temporary detached worktree at `1d40fbe` merged
  `97a9be7` with no conflict. Pinned desktop build (`dotnet build
  src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`, SDK 10.0.405):
  Build succeeded, 0 errors, 11 warnings. Tests on the merged tree: NAT 31
  passed, sound defines 24, script DAT 20, screen layer 33,
  `Test-DqixGameplayData.ps1` 38, BEFF 34; all exit 0. The temporary worktree
  was removed.
- **Minor doc items before merge:** the sound-defines doc still says the NAT
  test is 29 checks (now 31), and the script-dat doc still says NAT and sound
  are 29 and 24 checks (NAT now 31); several Agent 2 docs still say the branch
  was at `0f43e87` or `bf21a66`. Agent 2's Wave 5 LI5 empty name-block wording
  fix at `DqixGameplayData.cs:4358` (`not a multiple of 32` must say empty or
  not a positive multiple of 32) and the loose `.bin` Wave are still open.
- **Status:** pre-review PASS for `98e7107` and `97a9be7`. Round 2 waits for
  Agent 4 verdicts and Agent 2's last wave. No branch was moved and no exe was
  built.

### 19.9 Round 2 pre-review: Agent 2 tip `e135347` (2026-12-17)

Pre-review only; not merged. Checked `8e88286` (loose `.bin` wave) and
`e135347` (LI5 wording and doc refresh) on top of `97a9be7`; `work/agent2`
remote tip is `e135347`.

- **Scope and ownership:** the full diff from `6969a2f` to `e135347` touches
  14 files: `DqixGameplayData.cs`, the seven
  `docs/workbench/*-2026-12-17.md` records and the six `tests/readers/*`
  tests. No Agent 1 file, no shared Master file (`tests/registry.json`,
  `dqix-file-owners.json`, ledger), no binary asset. `97a9be7..e135347`
  touches `DqixGameplayData.cs`, the seven docs, the new loose-bin test and
  the screen-layer test.
- **Loose-bin reader and gate:** `DqixLooseBinPreview` is in
  `DqixGameplayData.cs`; `Claimed(path)` is true only for
  `data/data/bin/mapname.bin`, `data/data/prm/mons_dmy.bin` and
  `data/data/pack_lv5/minimap.gp2!shipMPos.bin` (plus the `/shipMPos.bin`
  form), and false for the event placeholders and other bins. The loose-bin
  test asserts this at lines 78-79. `Read` dispatches by leaf name and does
  not call `Claimed` itself, so the route must enforce
  `DqixLooseBinPreview.Claimed(row.OriginalPath)` as the handoff says. No
  routing or Agent 1 file was changed.
- **Loose-bin counts:** 253 in-scope rows = 251 package members + 2 loose
  files. 3 parsed with proved bounded layouts: `mapname.bin` 463 records,
  `mons_dmy.bin` 438 records, `shipMPos.bin` 204 records = 1,105 rows.
  250 identical 16-byte event-localization placeholders are refused with 0
  rows and 0 columns and `Claimed` false; the doc keeps the named refusal.
  The loose-bin doc lists all six reference repositories with exact commits;
  none covers the three layouts, so field names stay raw.
- **Wording and doc fixes:** LI5 name-block refusal at `DqixGameplayData.cs`
  now says `empty or not a positive multiple of 32` and the screen-layer test
  asserts it. The stale counts are fixed (sound doc NAT 31; script DAT doc
  NAT 31 and sound 24). All seven Agent 2 docs now say they cover commits to
  the current tip and have no stale base hash. Minimap doc keeps the named
  refusal and records no reader in the six repositories. Script DAT records
  the stat-label disagreement.
- **Trial merge and checks:** a temporary detached worktree at `f5e801f`
  (current canonical, code head `1d40fbe` plus ledger 19.8) merged `e135347`
  with no conflict. Pinned desktop build (`dotnet build
  src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`, SDK 10.0.405):
  Build succeeded, 0 errors, 11 warnings. Tests on the merged tree: NAT 31,
  sound defines 24, BEFF 34, script DAT 20, screen layer 33, loose BIN 48,
  `Test-DqixGameplayData.ps1` 38; all exit 0. `git diff --check` clean. The
  temporary worktree was removed. No branch was moved and no exe was built.

#### Round 2 ledger plan (fill at merge, after Agent 4 verdicts)

Section 19.2 rows to fill from the Agent 2 docs and Agent 4 verdicts. All
six reference repositories are checked in each doc at pinned commits:
R1 Dragon-Quest-IX-Modern `052943b8ee519cea23e8d48d0baac214b489c8f3`;
R2 DQ9Recompiled `51dc7350d74e75c1ff252ae351fd226a90908842`;
R3 ZevyaDev/dqix-decomp `a106274e8358f70e2f37ddad5edafc97205ac1cf`;
R4 DQIX/dqix-decomp `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`;
R5 DQIX-3DS `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`;
R6 dqix-enhanced `49060dd7f1f44797264d44a157acfa60bfc13ab4`.

| Row | Rows | Plan to record |
|---|---:|---|
| NAT | 303 | R1-R6 checked; used `StringList::NATData` (R3/R4), `dqixnat.py`/`dqixitem.py` (R5), `dq9_text_table.py` (R2), `mapmarks.c` (R1), `enemy_info.c` (R6); verified 289 parsed / 14 named refusals / 55,817 rows; unknown: full schemas of refused tables. |
| BEFF | 107 | R1-R6 checked; R3 `src/Combat/Main/` used for variants A/B; verified 107 parsed / 0 refused / 3,552 rows, 104 A / 3 B; unknown: runtime semantics. |
| LI5 screen layers | 38 | Six-repo record in doc; verified 38 resolved / 38 parsed / 0 refused / 2,264 rows; unknown: layer meaning. |
| minimap MBK/MAP | 3 | R1-R6 checked; only R1 `mapmarks.c load_pics` used as GPC2/`.bmmp` confirmation; no reader; 3 raw GPC2 members; named no-panel refusal stays; unknown: layout and code. |
| sound defines `#def` | 3 | R1-R6 checked, none implements SADL; format from ROM samples; verified `bgm` 258, `se_btl` 2,534 (9 duplicate names, 99 rows), `se_norm` 1,665 = 4,457 rows, 4,358 unique names; unknown: runtime binding. |
| sound defines SADL | 1 | Same R1-R6 record; `sound_data.sadl` is `#pragma once` with no `#define`; refused with exact `refused: no #def header.`, 0 rows. |
| script DAT refused | 13 | R1-R6 checked; R3/R4 `LoadLegacyBossStats`, R6 `legacy_bosses`; stat labels at `+0x08/+0x0A/+0x0C` disagree and stay noted; verified 13 parsed / 0 refused / 1,364 rows (1,287 level + 77 move); unknown: label order, drop list meaning. |
| loose unresolved `.bin` (includes tdata) | 338 | 85 tdata already merged; Wave 6 253 = 3 parsed (`mapname.bin` 463, `mons_dmy.bin` 438, `shipMPos.bin` 204 = 1,105 rows) + 250 16-byte placeholders refused with 0 rows/columns; R1-R6 checked, none covers the layouts; `Claimed` gate true only for the 3 paths; route tag `Loose BIN` pending Agent 1. |

Route status in the rows will say that Agent 1 has not wired the new route
tags yet: NAT/BEFF/sound/script DAT/LI5/loose BIN routes still return the
existing no-viewer or refused messages in `DqixAllFilesRoute`, so round 2
merges readers and docs only. Minimap keeps its named refusal.

Agent 4 tests brought by `work/agent4` (tip `03cb797` at pre-review; non-root,
so do not add to `tests/registry.json`):

- `d4a4501`: `tests/readers/nat/Test-DqixNatIndependent.ps1`.
- `fb6e726` and `f20c6fb`: `tests/agent4/Verify-DqixContainerIndependent.ps1`.
- `037e24a`: `tests/agent4/Verify-DqixBeffIndependent.ps1`.
- `82e0243` and `7f25e9c`: `tests/readers/scriptdat/Test-DqixScriptDatIndependent.ps1`.
- `85f02de`: `tests/readers/nat/Test-DqixNatIndependent.ps1` and
  `tests/readers/sounddefines/Test-DqixSoundDefinesIndependent.ps1`.
- `4f27b5b`: `tests/readers/screenlayer/Test-DqixScreenLayerIndependent.ps1`.
- `03cb797`: `tests/agent4/Verify-DqixMinimapIndependent.ps1`.

Registry note plan: no registry row changes are needed in round 2. All Agent 2
and Agent 4 new tests are under `tests/readers/*` or `tests/agent4/*`, not
root `Test-Dqix*.ps1`, so they stay out of `tests/registry.json`.
`Test-DqixGameplayData.ps1` stays at 38 checks (its test file did not change).
`Test-DqixAllFilesPage.ps1` stays at 336 until Agent 1 changes the route file
and its synthetic check count; update that row in the Agent 1 route wave.

Exact round 2 steps when the user gives the order:

1. Re-fetch both remotes; confirm `work/agent2` is `e135347` (or newer
   approved tip), read Agent 4 verdicts, and confirm `work/agent4` tip
   including any final review commit.
2. Merge `work/agent2` into `release/v1.0-integration`, then merge
   `work/agent4`. Resolve conflicts only in Master-owned files if any.
3. Fill the eight 19.2 rows above and add the round 2 merge record. Do not
   add non-root tests to `tests/registry.json`.
4. Run the pinned desktop build on the merged head, the seven Agent 2 tests,
   the seven Agent 4 independent tests, `Test-DqixAllFilesPage.ps1`,
   `Test-DqixHelperDrift.ps1` and `Test-DqixTestRegistry.ps1`.
5. Commit the ledger on canonical, push `release/v1.0-integration` to both
   remotes, wait for the pipeline GREEN, then fast-forward all four branches
   to canonical and push them. No exe build.

### 19.10 Merge round 2: Agent 2 readers and Agent 4 independent tests (2026-12-17)

- Starting canonical `30050e9` (code `1d40fbe` plus ledger 19.8/19.9).
  Confirmed remote tips: `work/agent2` `e135347`; `work/agent4` `a0c039b`,
  then test fix `fddc943`. All merged cleanly into local
  `release/v1.0-integration` with no conflict and no change to an Agent 1 or
  shared file:
  - `07817c1` merged `work/agent2 e135347` (14 files: `DqixGameplayData.cs`,
    seven `docs/workbench/*-2026-12-17.md` records, six `tests/readers/*`
    tests).
  - `86d641d` merged `work/agent4 a0c039b` (8 non-root Agent 4 test files).
  - `970064e` merged `work/agent4 fddc943` (fixes to two `tests/agent4`
    test files).
- **Agent 4 test contributions (non-root, 8 files; not in
  `tests/registry.json`):** `d4a4501` NAT independent
  (`tests/readers/nat/Test-DqixNatIndependent.ps1`); `fb6e726` and `f20c6fb`
  container independent (`tests/agent4/Verify-DqixContainerIndependent.ps1`);
  `037e24a` BEFF independent (`tests/agent4/Verify-DqixBeffIndependent.ps1`);
  `85f02de` NAT review update and sound-defines independent
  (`tests/readers/sounddefines/Test-DqixSoundDefinesIndependent.ps1`);
  `82e0243` and `7f25e9c` script DAT independent
  (`tests/readers/scriptdat/Test-DqixScriptDatIndependent.ps1`); `4f27b5b`
  screen-layer independent
  (`tests/readers/screenlayer/Test-DqixScreenLayerIndependent.ps1`);
  `03cb797` minimap independent
  (`tests/agent4/Verify-DqixMinimapIndependent.ps1`); `c8571b1` loose BIN
  independent (`tests/readers/loosebin/Test-DqixLooseBinIndependent.ps1`);
  `a0c039b` screen-layer wording update at LI5. The initial Agent 4 test
  pass on `86d641d` failed on the container per-root cache check because it
  expected the old cached list after a file was added, and the BEFF and
  container tests had a wrong default `-Root`; the two test fix commits
  `86d641d`/`fddc943` close this. `fddc943` changes the default root to
  `..\..` and checks the fingerprint refresh after add (3), change to
  non-container bytes (2) and remove (1).
- **Final checks on `970064e`:**
  - Pinned desktop build (`C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe
    build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`, SDK
    10.0.405): Build succeeded, 0 errors, 11 warnings.
  - Agent 2 tests: NAT 31, sound defines 24, BEFF 34, script DAT 20, screen
    layer 33, loose BIN 48, `Test-DqixGameplayData.ps1` 38; all PASS.
  - Agent 4 independent tests (default root): NAT 162, sound defines 95,
    BEFF 26,446, container 369, script DAT 170, screen layer 130, loose BIN
    53, minimap 30; all PASS.
  - Root checks: `Test-DqixAllFilesPage.ps1` 336 PASS,
    `Test-DqixHelperDrift.ps1` 18 PASS, `Test-DqixTestRegistry.ps1` 2,971
    PASS.
- **Registry and ledger:** `tests/registry.json` is unchanged. All new tests
  are non-root (`tests/readers/*`, `tests/agent4/*`), so they stay out of the
  registry. The `Test-DqixAllFilesPage.ps1` note stays at 336 because Agent 1
  has not wired the new routes. The eight 19.2 rows are filled with references
  and ROM results. `merged` means the Agent 2 reader/doc handoff and Agent 4
  tests are merged; Agent 1 must still wire the `Data tables`, `Effect
  tables`, `Sound defines`, `Script DAT`, `Screen layers` and `Loose BIN`
  route tags (the last only when `DqixLooseBinPreview.Claimed(row.OriginalPath)`
  is true), and keep the minimap named refusal.
- **State:** no exe build, no tag move. This ledger commit on top of `970064e`
  is the final round 2 head. The pipeline on this head must be GREEN before
  the four branches are fast-forwarded to it and pushed.

### 19.11 Merge round 3: Agent 1 routing wave, Agent 4 route expectation, Agent 2 stream size fix (2026-12-17)

- Starting canonical `796fa2d`. Three approved commits were merged in the
  ordered sequence on top of it, all clean with no conflict:
  - Agent 4 `11e8c68c90572f1581dbc061650e9a56d96dd757` (order prefix
    `11e8c681` had one wrong character; the branch has this one commit over
    `796fa2d`) merged as `7075bb0`. It updates
    `tests/agent4/Verify-DqixContainerIndependent.ps1` to the new routing
    expectation: 2,087 real PAC descendants routed, 1 BEFF to `Effect
    tables`. Review verdict: APPROVE, no defects.
  - Agent 1 `bedc4cc90eeb061946274c369cad6d0815dd7b2d` merged as `18adf1d`.
    It wires six new route tags in `src/DqixDesktop/Shell/AllFilesPage.cs`
    `DqixAllFilesRoute.Route` and hosts the six preview panels in
    `src/DqixDesktop/DqixTextureViewer.cs` `OpenMember`, and updates
    `Test-DqixAllFilesPage.ps1`, `tests/agent1/Verify-DqixContainerWave1.ps1`
    and `tests/workbench/helper-port-drift.json`. Review verdict: APPROVE, no
    defects.
  - Agent 2 `9688b86a702b5d51d4f73cb7deef04425dff0101` merged as `0847f86`.
    It removes the stray `stream.Size = fatIndex >= 0 ? 0 : 0;` overwrite in
    `DqixAudioInventory.ReadStream` and adds
    `tests/readers/audio/Test-DqixAudioStreamSize.ps1`. Review verdict:
    APPROVE. The later `work/agent2` tip (if any) was not taken.
- **Routing wave done for six routes:**
  - `Data tables` (`data-table`/NAT) and `Effect tables`
    (`effect-table`/BEFF) route to their panels; the 2,087 real PAC
    descendants all route, including the 1 BEFF.
  - `Sound defines` (`sound-defines`) routes to its panel; the one refused
    `sound_data.sadl` row still routes so the panel shows the exact refusal.
  - `Script DAT` (`script`/DAT) routes to its panel before the generic
    refused-row check.
  - `Screen layers` (`screen-layer`/LI5) routes before the generic
    refused-row check.
  - `Loose BIN` routes only when `DqixLooseBinPreview.Claimed(row.OriginalPath)`
    is true (3 exact paths: `data/data/bin/mapname.bin`,
    `data/data/prm/mons_dmy.bin`, `data/data/pack_lv5/minimap.gp2!shipMPos.bin`).
    The 250 event-localization placeholders and all other unclaimed `.bin`
    rows stay unviewed on the unknown/refused path.
  - The 3 minimap-manifest rows (`C01M0000.MBK`, `C01M0001.MBK`,
    `C01M0000.MAP`) keep the exact named refusal
    `No viewer for minimap-manifest entries yet.`
  - `tests/workbench/helper-port-drift.json` refreshed to 6,177 differing
    lines / 265 hunks, SHA-256 `4ab52a121ebf4ab652c47d16c6a2923f3be58c3bb21cbe63353889ef77e30d2d`.
- **Defect closed:** the `DqixAudioInventory.ReadStream` stream size 0 defect
  is closed at `9688b86`; STRM parts now report their positive FAT size, and
  `DqixAudioBrowser.SelectedNativeBytes` / `ExportSelectedNativeTo` return or
  write the full stored STRM bytes. New real-data test
  `tests/readers/audio/Test-DqixAudioStreamSize.ps1` passes 24 checks on
  `bgm.sdat`.
- **Registry:** `tests/registry.json` updates the `Test-DqixAllFilesPage.ps1`
  note from 336 to 353 synthetic checks and records the routing wave. All new
  tests are non-root (`tests/agent4/*`, `tests/readers/audio/*`), so they stay
  out of the registry. `Test-DqixTestRegistry.ps1` 2,971 PASS with the update.
- **Checks on merged head `0847f86` (with the registry update):**
  - Pinned desktop build
    (`C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build
    src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`, SDK 10.0.405):
    Build succeeded, 0 errors, 11 warnings.
  - Agent 2 tests: NAT 31, sound defines 24, BEFF 34, script DAT 20, screen
    layer 33, loose BIN 48, `Test-DqixGameplayData.ps1` 38, audio stream
    size 24; all PASS.
  - Agent 4 independent tests (default root): NAT 162, sound defines 95, BEFF
    26,446, container 369 (2,087/2,087 PAC descendants, BEFF routed=1), script
    DAT 170, screen layer 130, loose BIN 53, minimap 30; all PASS.
  - Root checks: `Test-DqixAllFilesPage.ps1` 353 PASS,
    `Test-DqixHelperDrift.ps1` 18 PASS, `Test-DqixTestRegistry.ps1` 2,971
    PASS.
  - Agent 1 checks: `tests/agent1/Verify-DqixContainerWave1.ps1` 37 PASS,
    `tests/agent1/Verify-DqixContainerWave2.ps1` 69 PASS.
  - Audio checks: `Test-DqixAudioBrowser.ps1` PASS,
    `Test-DqixAudioWavPlayback.ps1` PASS.
- **State:** no exe build, no tag move, no `accept:release`, no ROM assets
  committed. This ledger commit on top of `0847f86` is the final round 3 head.
  The pipeline on this head must be GREEN before `work/agent1`, `work/agent4`
  and (if its tip is still `9688b86`) `work/agent2` are fast-forwarded to it
  and pushed; if `work/agent2` has moved, leave it alone and report its tip.

### 19.12 Merge round 4: Agent 2 SSEQ tick-range expectation (2026-12-17)

- Starting canonical `90af26dd9738174e3f30b9bc1c4272d7d7802b8e` (tag `v1.1.0`,
  tag pipeline `3213950295` GREEN). Agent 4 APPROVED `work/agent2` tip
  `11c6737052c1a5adfb3ba5076444639dd9c89aa2`, one test-only commit on top of
  `9688b86` with merge base `796fa2d`.
- Agent 2 `11c6737052c1a5adfb3ba5076444639dd9c89aa2` merged clean as
  `78230b1e2bc8d830319ff057c865d1026f56ee2a`, no conflict. It edits the root
  `Test-DqixSseq.ps1` tick-range expectation from 85,939 to 68,147 and adds
  a comment citing the 2026-12-11 tick-walk fix
  (`docs/specs/sseq-tick-walk.md`) and the certified 2026-12-16 export
  record. Path check: the file is at repo root on both branches, and
  `tests/registry.json` lists `Test-DqixSseq.ps1` by that root name; no
  path discrepancy. No product code change.
- **Docs:** `docs/workbench/whole-rom-coverage.md` line 163 keeps the
  historical 85,939-tick reading and adds a short note that it predates the
  2026-12-11 tick-walk fix and that the correct value is 68,147 ticks. No
  historical number was rewritten.
- **Registry:** `tests/registry.json` is unchanged because no assertion
  count changed.
- **Checks on merged head `78230b1`:** `Test-DqixTestRegistry.ps1` PASS
  (2,971 checks); `git diff --check` clean.
- **State:** no exe build, no tag move, no `accept:release`, no product code
  edit, no ROM assets committed. This ledger commit on top of `78230b1` is
  the final round 4 head. The canonical pipeline on this head must be GREEN
  before `work/agent1`, `work/agent2` and `work/agent4` are fast-forwarded
  to it and pushed. The 11:00 cutoff applies: no new category starts after
  this merge.

### 19.13 Merge round 5: Agent 1 STRM native export guard narrowed (2026-12-17)

- Starting canonical `656ec655dd66cfc1411f93bce6421203b60b9bc8` (round 4, GREEN
  pipeline `3214276580`). Agent 4 APPROVED `work/agent1` tip
  `73f7e3414491cb876b3923c29b1d05b9defe0064` (`656ec65..73f7e34`), one commit
  over canonical.
- Agent 1 `73f7e3414491cb876b3923c29b1d05b9defe0064` merged clean as
  `eca6c7130d932819fe94e56002aabe7a42c788a4`, no conflict. The five expected
  files changed, no others: `src/DqixDesktop/DqixTextureViewer.cs`,
  `DqixTextureViewer.cs` (helper copy), `Test-DqixAudioBrowser.ps1`,
  `tests/readers/audio/Test-DqixAudioStreamSize.ps1` and
  `tests/workbench/helper-port-drift.json`.
- **Change:** the audio native export guard in `RefreshAudioNativeGuard`
  no longer forces `STRM` parts to metadata only; only a zero-byte native
  selection disables the button. The audio heading, status and navigation
  wording now say native export and bounded WAV, not metadata only. The
  guard label no longer names an SDAT stream part. `Test-DqixAudioBrowser.ps1`
  checks the enabled button and stored stream bytes; `Test-DqixAudioStreamSize.ps1`
  adds the enabled-button and source-guard checks. The helper drift record is
  refreshed to 6,170 differing lines / 268 hunks, SHA-256
  `35b40d382847f8aa4b61779c504316255994f6e6b03facefefc2dde4d30986b8`.
- **Counts:** AllFilesPage 353, Wave1 37, Wave2 69, AudioBrowser 39,
  AudioStreamSize 33, HelperDrift 18. Local checks on `eca6c71`:
  `Test-DqixAllFilesPage.ps1` 353 PASS, `Test-DqixAudioBrowser.ps1` 39 PASS,
  `Test-DqixHelperDrift.ps1` 18 PASS, `Test-DqixTestRegistry.ps1` 2,971 PASS.
- **Registry:** `tests/registry.json` is unchanged. `Test-DqixAudioBrowser.ps1`
  has no count note in the registry, and `Test-DqixAudioStreamSize.ps1` is
  non-root under `tests/readers/audio/`.
- **State:** no exe build, no tag move, no `accept:release`, no ROM assets
  committed. This ledger commit on top of `eca6c71` is the final round 5
  head. The canonical pipeline on this head must be GREEN before
  `work/agent1`, `work/agent2` and `work/agent4` are fast-forwarded to it
  and pushed. This is the last merge of the campaign window: stop after it,
  and the 11:00 cutoff applies.

### 19.14 Round 5 fix: Agent 1 audio nav label shortened (2026-12-17)

- Canonical `5d0b844` had RED pipeline `3214419312`: `test:rom-free-gate`
  failed on `Test-DqixNavigationDpi.ps1` assertion `Default 100% layout
  keeps the established 150 px section column`, because the
  `Audio` / `Native export / PCM WAV` label widened the navigation column
  past 150 px.
- Agent 1 `996cf3d0ffd97d6a2abcfc38c4ea3d327343dffa` (`73f7e34..996cf3d`,
  three files, +4/-4) shortens the label to `Bytes / PCM WAV` in the root
  `DqixTextureViewer.cs` button and measure text and in
  `src/DqixDesktop/DqixTextureViewer.cs` `AddNavFamily`, and refreshes
  `tests/workbench/helper-port-drift.json` (6,170 differing lines / 268
  hunks, SHA-256
  `fbe3c7c668b35888b6487ecaae2ceaea80a4e561e82502c0bfd0425926652851`).
  Review verdict: APPROVE.
- Merged clean as `1a7365dbda2b97ad22e19683ab199cb188d11fc1`, no conflict,
  only the three expected files.
- **Counts:** NavigationDpi 26, AudioBrowser 39, HelperDrift 18,
  AllFilesPage 353. Local checks on `1a7365d`: `Test-DqixNavigationDpi.ps1`
  26 PASS, `Test-DqixAudioBrowser.ps1` 39 PASS, `Test-DqixHelperDrift.ps1`
  18 PASS, `Test-DqixAllFilesPage.ps1` 353 PASS.
- **Registry:** `tests/registry.json` is unchanged because no count note
  changed.
- **State:** no exe build, no tag move, no `accept:release`, no ROM assets
  committed. This ledger commit on top of `1a7365d` is the final round 5
  fix head. The canonical pipeline on this head must be GREEN before
  `work/agent1`, `work/agent2` and `work/agent4` are fast-forwarded to it
  and pushed. The campaign window closes after this merge; start no new
  work.
