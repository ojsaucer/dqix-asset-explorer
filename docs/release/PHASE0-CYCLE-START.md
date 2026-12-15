# Phase 0 cycle start

> Historical cycle-start block from 2026-12-12. Its commit, exe hash, size note and active work are superseded by the 2026-12-15 audit in `docs/release/STATUS.md`.

Published by A1 (integration) on 2026-12-12. This block starts a cycle. It holds the integration commit,
the one active work item, the exclusive file ownership map, and the shared interface contracts.

## 1. Integration commit

| Field | Value |
|---|---|
| Branch | `release/v1.0-integration` (canonical) |
| Commit at cycle start | `b44fc38` |
| Last green gate | `6b230a2`: 131 suites, 629 PASS, 0 FAIL, 1 skip report, exit 0 |
| Last prepared build of record | `ws-prep3\a5bbe96f69256d97\b-1d73e6bb6acf`, exit 0, `assets.csv` 15,961 rows, `occurrences.csv` 20,954 rows, 9,221 `.nsbmd` rows |
| Portable executable (republished this cycle) | `DQIXAssetExplorer.exe`, 298,275,670 bytes, SHA-256 `3e7a21ae049f89125f157af9ad5f69e1a732c36d4ea89d5d610acc75a4190d9f`, published from `cb4e5e9`. Opened a real window at 14:31 with the catalog loaded: `15961 / 15961 unique PNGs`, page 1 of 160. |
| Exe size note | 298 MB is a stated size, not a defect. FFmpeg (139 MB) stays inside the exe, because one self-contained file is the requirement. |

## 2. Active work

**Phase 0 only. No resource category is active.** No agent starts a category until Phase 0 closes.
Phase 0 covers, in this order: ownership map and contracts (done), branch reconciliation, one copy of
every source, the four critical failure groups, workspace containment, a republished executable, a
proven window launch, one capability matrix, one progress report.

## 3. Ownership map

The map is per file: `dqix-file-owners.json`. `Test-DqixFileOwnership.ps1` fails the gate when a
production file has no owner, an owner is not A1..A4, a map entry is stale, the two copies of a paired
source have different owners, or a second copy of a component appears that is not a named pair.

| Owner | Owns | Count |
|---|---|---:|
| A1 (integration) | preparation pipeline, stage table and receipts, workspace and startup code, identity, release build, guards, release texts | 152 |
| A2 (readers) | census, audio, fonts, symbols, script strings, palette and raw-material evidence, reader scripts and evidence JSON | 55 |
| A3 (window) | window shell, pages, previews, exports, movie tools, the compiled copies of the paired sources | 103 |
| A4 (QA) | no production file. Owns the QA harness and refusal-case fixtures only. | 0 |

Rules that bind every agent:

1. Nobody edits a file owned by another agent. Ask A1; A1 either makes the change or hands the file over
   in a commit that records the handover in this table.
2. A paired source (`DqixModelResources.cs`, `DqixTextureCatalog.cs`, `DqixTextureExport.cs`,
   `DqixTextureViewer.cs`, `DqixViewerStartup.cs`, `DqixResearchStore.cs`) has one owner for both copies.
3. The check runs in the gate, so a new production file without an owner stops the build.
4. A4 makes no production change. A QA finding comes with the failing command and the expected sentence.

## 4. Shared interface contracts

These are the seams between decoders, exporters and the window. A change to one needs A1 review and a
suite that reads both sides.

| Contract | Shape | Owner | Rule |
|---|---|---|---|
| Workspace layout | `<ws>\<rom-8>\b-<hash>\`, `checkpoint\viewer-checkpoint.json`, `prepared-workspace.json`, manifests in `TEXTURE_LIBRARY\` | A1 | The app reads only what the checkpoint pins. A path inside the workspace is the only accepted location. |
| Catalog rows | `assets.csv`, `occurrences.csv`, `obg-sources.csv`; `DqixRow` in the app, `PSObject` in the PowerShell host | A1 | One row shape per table. A page never shows a row from a member it did not open. |
| Model and preview options | `DqixModelOptions`: workspace, code directory, cache, converter path, helper hashes, compiled identity, protected preview folders | A1 | Startup fills it once. Four bound parts must always be present. |
| Texture evidence | `DqixTextureEvidence.Read`, `ReadVerifiedRawMaterial` | A2 | A derived preview, a candidate palette and an admitted palette stay distinct. |
| Runtime tool layout | `<ws>\Runtime\tools\ffmpeg.exe`, `<ws>\Runtime\tools\apicula-latest-windows\apicula.exe`, `Runtime\bundle`, `Staging`, `Diagnostics` | A1 | The embedded tools land here with a hash check. Nothing outside the workspace is written. |
| Export report | `export-report.json`, `verification.json`, final count line read from disk | A3 | The run fails when the disk count differs from the item sum. |
| Refusal | one sentence with the path and the reason, detail in `Diagnostics\refusal.txt`, exit 2 | A1 | A tester never sees a stack trace. |
| Preparation identity | `DqixPreparationStages.ps1` classification, stage keys, receipts | A1 | No stage output is accepted without a receipt that matches the current key. |

## 5. What Phase 0 still needs

| Item | State |
|---|---|
| 1. Cycle start block | done, this file |
| 2. Branch reconciliation | decision table written; replay not done |
| 3. One copy of every source | six named pairs; the guard exists; reduction not done |
| 4. Critical failures | F-09 fixed (mode set before any control); `UNPACKED` join fixed and follows the checkpoint; row ownership open |
| 5. Workspace containment | not audited yet |
| 6. Republished executable | done: `3e7a21ae…190d9f`, 298,275,670 bytes |
| 7. Real window launch | done: window painted, catalog loaded, screen captured |
| 8. Capability matrix | not written |
| 9. Progress report | not written |

# Cycle start, 2026-12-14 (second cycle)

Published by A1 (migration) on 2026-12-14. Sections 1 to 5 above belong to the first cycle and stay as
written. This block starts the second cycle and records its own integration commit, scope and needs.

## 1. Integration commit

| Field | Value |
|---|---|
| Branch | `release/v1.0-integration` (canonical) |
| Commit at cycle start | `080464d` |
| Merge in this cycle | `080464d` merges `fix/p0-interface` (`37b179a`) into `70e346a`; normal merge commit, no rebase, no force push |
| Last green gate | `080464d`: 138 ROM-free suites, 622 `PASS:` lines, 12 skip reports from 11 suites, exit 0 |
| Remotes | GitHub and GitLab both at `080464d` |
| GitLab default branch | `release/v1.0-integration`, protected, project private |
| Work in progress not merged | `phase0/ci-port` (`58fa46b`), GitLab only, three commits, never run |

The gate numbers above are from a run on this PC with `%LOCALAPPDATA%` redirected to
`J:\Users\johnn\AppData\Local`. The 11 skip suites skip for a missing ROM-built input or a missing
fixture. A skip is not a verified case (section 17.4 of the migration report).

## 2. Active work

Phase 0 only, and within it the closeout of Phase 0A and Phase 0B. No resource category is active.
Nothing new is built until CI can run: the port is written, reviewed against the local commands, and
waiting on an account check and a runner.

## 3. Ownership map

Unchanged. `dqix-file-owners.json` still lists A1, A2, A3 and A4, and the counts in section 3 above still
hold. This cycle adds and moves no production file. It changes two documents only:
`docs/release/GITLAB-MIGRATION-REPORT.md` and this file.

Two areas belong to other agents and are out of scope here: the 12 modified and 7 untracked files of the
model and texture work in the main worktree (`phase0/a2-model-line`), and the `-SelfTest` Models row.

## 4. Rules in force for this cycle

1. The GitLab project stays private. No second project is created.
2. Authentication stays on the deploy key in `~/.ssh/dqix_gitlab_deploy`. Nothing is typed by the owner
   into an agent tool, and no token is stored.
3. No `git gc`, no destructive reset, no force push, no recursive deletion. Named files only, every
   number names its source, and a skip is not a pass.
4. The CI branch is ported from the integration head and is not merged in this cycle.
5. No hosted CI job gets a ROM, a save, a key file or extracted assets.
6. Hosted CI is not retried to learn a known answer. Pipelines stay out until the account is verified.

## 5. What this cycle still needs

| Item | State |
|---|---|
| GitLab account identity verification | owner; blocks every job with HTTP 400 |
| Windows runner, `shell` executor, tag `windows` | owner; blocks every job after verification |
| `DQIX_APICULA_URL`, `DQIX_FFMPEG_URL` | addresses and pins measured (report 17.1), values not set |
| First pipeline read, then `validate`, then the gate | waits on the two items above |
| `only_allow_merge_if_pipeline_succeeds` | false on purpose until one job has run |
| Merge of `phase0/ci-port` | waits on a green pipeline |
| Release records and the two zip assets on GitLab | waits on an API-capable credential, or stays on GitHub with a note |
