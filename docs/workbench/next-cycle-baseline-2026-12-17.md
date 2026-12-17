# Next development cycle baseline, 2026-12-17

Master setup record for Jay's "Next Development Cycle: End-to-End Coverage and v1.0
Completion" order, 2026-12-17. Target branch: `release/v1.0-integration`.

Cycle directive file: Jay named `directives/next-development-cycle-2026-12-17.md`.
**Unverified:** that file was not found in the canonical worktree at `189324c` and no
copy was found under `C:/Users/johnn/Desktop` on 2026-12-17. The cycle rules below are
taken from Jay's message text only and must be checked against the directive when it
is available.

Rules restated from the order:

- Priorities: measurable resource accessibility, original-byte preservation, verified
  inspection and export.
- No v2.0 features. No replacement, rebuild, re-encoding or archive reconstruction.
- Never remove unsupported resources from the inventory.
- Every non-gap resource must stay discoverable with a path to generic inspection and
  raw export.
- Every success claim needs reproducible evidence. A synthetic test or a sample alone
  does not make a family complete.
- Keep canonical green. No inventory schema changes without Master.
- Inventory accounting, viewer coverage and export coverage stay separate measures.

## 1. Canonical state

| Item | Value | Source |
| --- | --- | --- |
| Canonical branch | `release/v1.0-integration` | `git` in `C:/Users/johnn/Desktop/dqix-wt/master` |
| Canonical head | `189324c7a4c1bcedc7f415656c5f7b047f806153` | `git rev-parse HEAD` this turn |
| Remote `gitlab-dqix` head | `189324c7a4c1bcedc7f415656c5f7b047f806153` | `git ls-remote` this turn |
| Remote `origin` head | `189324c7a4c1bcedc7f415656c5f7b047f806153` | `git ls-remote` this turn |
| Head commit subject | Fill round 5 fix ledger record for audio nav label | `git log -1` |
| Last pipeline on this head | `3214483845`, GREEN, 267,871 gate checks | Prior round 5 report, 2026-12-17; **not re-read this turn** (GitLab API returned 404 without a token) |
| Tags | `v1.0.0`, `v1.1.0` unchanged | Prior round 5 report; tag targets not re-read this turn |
| Exe build | None in this cycle | This turn |

## 2. Inventory baseline

| Item | Value | Source |
| --- | --- | --- |
| Census inventory rows | 104,031 | `docs/workbench/release-gate-export-evidence-2026-12-16.md` lines 10-12: "Census inventory: 104,031 rows / 27 families" |
| Inventory families | 27 | Same |
| Inventory file | `universal-inventory.json` SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` | Same; `docs/workbench/viewer-export-closeout-2026-12-16.md` line 56 region |
| Non-gap denominator | 96,568 rows = 104,031 - 7,463 unreferenced gap rows | `docs/workbench/release-gate-export-evidence-2026-12-16.md` line 12; `docs/workbench/viewer-export-closeout-2026-12-16.md` line 57 |
| Inventory accounting | 104,031 / 104,031 entries traceable; 7,516 FAT files + 89,044 archive members + 8 regions + 7,463 gaps | `docs/workbench/release-gate-export-evidence-2026-12-16.md` Box 1 |

**Unverified in this turn:** the 71 MB external `universal-inventory.json` was not
re-hashed or re-counted. The row count and SHA-256 are the values recorded in the
repo evidence docs.

## 3. All Files routing baseline (viewer coverage, separate from export)

| Measure | Value | Source |
| --- | --- | --- |
| Inventory rows | 104,031 | `docs/workbench/all-files-no-panel-audit-2026-12-16.md` one-screen table |
| Viewer targets | 88,932 rows = 85.49% of 104,031; 92.09% of non-gap 96,568 | Same; `docs/workbench/all-files-broken-viewer-associations-2026-12-16.md` line 5; `docs/workbench/viewer-export-closeout-2026-12-16.md` lines 104-105 |
| Named no-panel outcomes | 15,099 rows = 14.51% of 104,031; 7.91% of non-gap 96,568; 0 empty outcomes | Same; non-gap no-panel rows 7,636 = 15,099 - 7,463 |
| Distinct viewer targets | 14 (includes `Game fonts` for four `pack_lv5` fi/fd font-bank rows) | Same |
| Non-gap viewer targets | 88,932 of 96,568 routed to a viewer | `docs/workbench/all-files-no-panel-audit-2026-12-16.md`; `docs/workbench/viewer-export-closeout-2026-12-16.md` |

No-panel accounting from `docs/workbench/all-files-broken-viewer-associations-2026-12-16.md`
line 118: 455 no-reader/viewer (`data-table` 303 + `effect-table` 107 + `screen-layer`
38 + `sound-defines` 4 + `minimap-manifest` 3) + 6,522 package + 13 script DAT + 603
unknown + 7,506 non-asset (`code` 42 + `rom-region` 1 + `unreferenced` 7,463) = 15,099.

Preview evidence (family presence, separate from routing and from export),
`docs/workbench/release-gate-export-evidence-2026-12-16.md` Box 4 and
`docs/workbench/viewer-export-closeout-2026-12-16.md`:

| Preview measure | Families / rows | Share of 104,031 |
| --- | ---: | ---: |
| Full-resource-family preview proof | 6 families / 3,428 rows | 3.295172% |
| Sample/partial preview | 8 families / 83,107 rows | 79.886765% |
| Headless-only preview | 4 families / 3,926 rows | 3.773875% |
| No preview evidence | 9 families / 13,570 rows | 13.044189% |

Sum check: 3,428 + 83,107 + 3,926 + 13,570 = 104,031 rows; 6 + 8 + 4 + 9 = 27
families (same source).

## 4. Export coverage baseline (separate from inventory and viewer)

| Export measure | Value | Source |
| --- | --- | --- |
| Any verified converted export evidence | 18 families / 89,653 rows = 86.179120% of 104,031 | `docs/workbench/release-gate-export-evidence-2026-12-16.md` Box 5 (lines 108-113, 179); `docs/workbench/viewer-export-closeout-2026-12-16.md` line 92; `docs/workbench/export-full-row-verification-2026-12-16.md` line 216 |
| Full-resource-family converted export | 8 families / 6,328 rows = 6.082802% of 104,031; non-gap 6,328 / 96,568 = 6.552895% | Same Box 5; `docs/workbench/release-gate-export-evidence-2026-12-16.md` lines 108, 178 |
| No converted export evidence | 9 families / 14,378 rows = 13.820880% of 104,031 | Same Box 5 (lines 113, 180) |
| Real-data verification evidence | 19 families / 90,764 rows = 87.247071% of 104,031 | `docs/workbench/release-gate-export-evidence-2026-12-16.md` lines 96, 181 |
| No independent verification evidence | 8 families / 13,267 rows = 12.752929% of 104,031 | Same line 182 |
| Family-level classification | 4 proven / 3,295 rows = 3.167325%; 15 partial / 92,775 rows = 89.180148%; 8 no-viewer / 7,961 rows = 7.652527% | `docs/workbench/named-limits-register-2026-12-16.md` section 1; `docs/workbench/release-gate-export-evidence-2026-12-16.md` lines 68, 183-186 |
| Row-level classification | 3,295 proven / 92,155 partial / 8,581 no-viewer | Same; `docs/workbench/named-limits-register-2026-12-16.md` section 1 |

No-evidence families and rows, from `docs/workbench/release-gate-export-evidence-2026-12-16.md`
lines 113 and 180:

| Family | Rows |
| --- | ---: |
| texture-member | 5,609 |
| unknown | 1,111 |
| effect-table | 107 |
| screen-layer | 38 |
| sound-defines | 4 |
| minimap-manifest | 3 |
| code | 42 |
| rom-region | 1 |
| unreferenced | 7,463 |
| **Total** | **14,378** |

Export refusals and scope limits, from `docs/workbench/named-limits-register-2026-12-16.md`:

- 122 unique refused rows: data-table 79 + model 1 + animation 19 + cell 10 + script 13.
- Data-table text export: 303 attempted, 224 pass, 79 named refusals, 0 fail. Of the 79
  refusals, 61 are numeric rows and 18 are text-layout rows.
- Typed numeric data-table proof, kept separate from text: 61 rows, 19 pass, 42 named
  refusals.
- Model: 8,822 rows, 8,821 pass, 1 named refusal (unresolved member
  `s043??01.nsbmd` in `s043f01.chr`).
- Animation: 15,065 rows, 15,046 pass, 19 refused (14 BTA0 frame count, 5 BTP0 no
  pattern tracks).
- Cell: 138 rows, 128 pass, 10 refused.
- Audio: one complete sequence per archive verified; not all 1,982 sequences.
- Cell-animation: 14 rows have extra sequences not exported.
- Release gate Box 2 (per-entry routing outcome for all 104,031 entries) and Box 5
  (all-family export pass) stay open.

## 5. Test suite baseline

Counted this turn from `tests/registry.json` at canonical `189324c` (file not edited):

| Measure | Count |
| --- | ---: |
| Registered tests | 257 |
| Gate tests (`Gate: true`) | 139 |
| Classification `rom-free` | 153 |
| Classification `real-checkpoint` | 85 |
| Classification `fresh-rom` | 3 |
| Classification `dependency-blocked` | 7 |
| Classification `retired` | 4 |
| Classification `unverified` | 5 |

The gate runs 139 suites, matching the registry count and the run note in
`.gitlab-ci.yml` item 4. Last recorded gate check count: 267,871 checks in pipeline
`3214483845` (prior round 5 report; not re-run this turn).

## 6. Cycle team and branches

| Role | Ownership | Branch | Head |
| --- | --- | --- | --- |
| Master (this session) | Integration, review, green branch, ledger, blocker list, progress reports | `release/v1.0-integration` | `189324c` (plus this baseline record) |
| Agent 1 | Universal accessibility and raw export; routing and raw-export implementation | `work/agent1` | `189324c` on both remotes |
| Agent 2 | Specialized viewers and conversions | `work/agent2` | `189324c` on both remotes |
| Agent 3 (new) | Coverage ledger, regression tests and CI | `work/agent3` | `189324c` on both remotes; worktree `C:/Users/johnn/Desktop/dqix-wt/agent3` |
| Agent 4 | Windows usability and release acceptance | `work/agent4` | `189324c` on both remotes |

All four active branches keep their round 5 tips (`189324c`). `work/agent3` was created
from canonical `189324c` and pushed to `gitlab-dqix` and `origin` on 2026-12-17.

## 7. Unverified items

- Cycle directive file `directives/next-development-cycle-2026-12-17.md`: not found.
- Pipeline `3214483845` status and check total: from the prior round report, not re-read
  this turn. The unauthenticated GitLab API returned "404 Project Not Found".
- Tag targets `v1.0.0` / `v1.1.0`: from the prior round report, not re-read this turn.
- Inventory JSON SHA-256 and row counts: from repo evidence docs; the external inventory
  file was not re-read this turn.
- All routing, preview, export and classification figures: from repo evidence docs dated
  2026-12-16; no probe or full-row export run was repeated in this setup turn.
