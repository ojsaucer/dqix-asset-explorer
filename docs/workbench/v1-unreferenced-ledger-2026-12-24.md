# Agent 2 unreferenced not-applicable reasons (2026-12-24)

Branch: `work/v1-unreferenced-ledger`, based on the release branch head
`f6977af323921c8655edf3a12ad6b756af9fc159`. Goal: record the proven reason on all
7,463 unreferenced not-applicable rows in the inventory producer and the coverage
ledger, as approved by Jay on 2026-12-24. Source research:
`docs/workbench/v1-unreferenced-research-2026-12-23.md` on
`work/v1-unreferenced-research` commit
`561e52adad851dc884555ab595824188f5704099`.

Pinned inputs (read-only):
- Inventory `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`,
  104,031 rows, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`.
- ROM `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Accepted workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.

## Completed

### Proven reasons (identical text in producer, ledger and verifier)

| Rows | Reason |
| ---: | --- |
| 7,461 | `erased-0xFF inter-file alignment padding to 512-byte file boundary` |
| 1 | `erased-0xFF ROM tail` |
| 1 | `DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset` |

The DSi extended header is not split out as a separate region; the single
`gap:0x00000200` row keeps its identity and carries the reason.

### Inventory producer

- `src/DqixDesktop/Data/DqixUniversalInventory.cs`: added `GapReasonAlignmentPadding`,
  `GapReasonRomTail`, `GapReasonDsiExtendedHeader` and `GapReasonUnproven`. The gap
  loop sets `entry.Note = GapReason(rom, start, end)`.
- `GapReason` uses ROM bytes only: all-`0xFF` range ending on the 512-byte-aligned ROM
  image end is the ROM tail; all-`0xFF` range of 4..508 bytes ending on a 512-byte
  boundary is alignment padding; the mixed `0x200..0x4000` range is the DSi extended
  header; any other gap keeps the older neutral note `no FAT entry and no named region
  covers this range`.
- Schema stays 1. Fields, IDs, order, layers, families and counts are unchanged. Only
  the `Note` text of gap rows changes.

### Coverage ledger

- `ci/Build-DqixCoverageLedger.ps1`: appends column `not_applicable_reason` after
  `evidence_refs` (column 33). The first 32 column positions are unchanged and
  `schema_version` stays 2. Non-gap rows have an empty value.
- The generator derives each reason and validates it: `gap:0x00000200` size 15,872 is
  the DSi row; `gap:0x0F5F7C3C` size 10,519,492 is the ROM tail; every other gap row
  must be 4..508 bytes and end on a 512-byte boundary. Any other shape fails the build.
  The three counts must be 7,461 / 1 / 1.
- Summary JSON gains `NotApplicableReasonAccounting` (column, counts, reason text,
  rule, source). Markdown summary gains the column definition, the gap-reason
  breakdown, the not-applicable reason table and a `ChangesInThisReport` entry.
- Regenerated `docs/workbench/coverage-ledger.csv`,
  `docs/workbench/coverage-ledger-summary.json`,
  `docs/workbench/coverage-ledger-summary.md` from the pinned inputs. Row counts,
  family and denominators are unchanged: 104,031 rows, 96,568 non-gap, 7,463
  not-applicable; route 95,922 / 646 / 7,463; classification 34,650 / 60,807 /
  1,111 / 7,463; all capability counts as before.

### Tests and docs

- `tests/coverage/Verify-DqixCoverageLedger.ps1`: expected 33-column header; checks the
  exact reason text on every gap row, padding geometry and file end, empty reason on
  every non-gap row, summary JSON counts/text, Markdown text and the
  7,461 / 1 / 1 invariant.
- `tests/coverage/Verify-DqixConvertedExportDefinition.ps1`: expected header updated.
- `scripts/Test-DqixUniversalInventory.ps1`: synthetic fixture now lays out the DSi gap
  `0x200..0x4000`, 512-aligned files with `0xFF` padding and an `0xFF` tail; asserts
  all three reasons on the gap entries.
- `docs/specs/universal-resource-inventory.md` and
  `docs/workbench/per-resource-capability.md`: document the reasons, the `Note`
  compatibility and the corrected producer path.

### Compatibility with existing workspaces and databases

- No database schema or workspace layout change. Prepared workspaces and their
  databases load as before with the inventory schema 1 file already on disk; the
  All Files page reads `Note` for display. The new `Note` text appears after the
  `inventory` preparation stage is run again (`DqixUniversalInventory.cs` is a
  declared dependency of that stage), or when the producer is run again.
- The ledger is a documentation and CI artifact; the app and workspace databases do
  not read it. The appended column leaves every existing column position unchanged.

## Verified

- Real producer run (`tests/census/Invoke-DqixUniversalInventory.ps1` on the accepted
  ROM and accepted workspace, output to temp): exit 0, 170.67 s; entries 104,031;
  gaps 7,463; gap `Note` counts 7,461 padding / 1 tail / 1 DSi; 0 non-`Note` field
  differences against the pinned inventory; workspace match 7,521; generated
  inventory SHA-256 `6a4f4455d2ab254a4f020dfdef3e08711e8fcc2bb83fd26b08eade3996cc0c2b`.
  Temp output deleted.
- Synthetic inventory test (`scripts/Test-DqixUniversalInventory.ps1`): PASS, 1,367
  checks; 46 entries, 16 members, 10 unknown non-gap, 13 gaps; inventory SHA-256
  `D13C6315207115D968FCF25F66541D9E779D8EC2A0845482EEB4FAB95C52D27F`.
- Ledger generator: exit 0, `elapsed_ms=1471874`; `rows=104031 non_gap=96568`;
  route 95922 / 646 / 7463; classification 34650 / 60807 / 1111 / 7463.
- `tests/coverage/Verify-DqixCoverageLedger.ps1`: PASS, elapsed 57,244 ms; rows=104031
  non_gap=96568 ledger_sha256=`453e1311a66a451460ec104ff3f3564950629924052b45d1fbddc7bb38ede9c0`
  markdown_sha256=`c3c35d867f7d841851b4f7a539e7b424bfcc121e2e60add8ad2682e2f0d63882`;
  not-applicable reasons padding=7461 tail=1 dsi=1 non_gap_empty=yes.
- `tests/coverage/Verify-DqixConvertedExportDefinition.ps1`: PASS; checks=129495
  rows=104031 yes=93585 no=2983 not_run=0 not_applicable=7463 package_yes=8191
  package_preview_yes=8189.
- Public readiness gate `scripts/Test-DqixPublicReadiness.ps1`: PASS, exit 0; 150
  ROM-free suites completed with 14 skip reports, 12 suites skipped; total
  513,154 ms; GATE-END `2026-12-24T01:28:52.4450331-07:00`.

## Remaining

- Nothing open on this branch. Merge and any downstream review belong to Master.

## Measurements

- Generator elapsed time: 1,471,874 ms (about 24.5 min).
- `docs/workbench/coverage-ledger.csv`: 44,883,658 bytes, SHA-256
  `453e1311a66a451460ec104ff3f3564950629924052b45d1fbddc7bb38ede9c0`.
- `docs/workbench/coverage-ledger-summary.md`: 55,790 bytes, SHA-256
  `c3c35d867f7d841851b4f7a539e7b424bfcc121e2e60add8ad2682e2f0d63882`.
- `docs/workbench/coverage-ledger-summary.json`: 358,721 bytes, SHA-256
  `85558fd261e20286a4c2463be6eaeb16c340d28be561b3ec9089b0c9d9198a6e`.
- Producer elapsed time on the accepted ROM: 170.67 s.
- Gate total: 513,154 ms. Ledger verifier: 57,244 ms.

## Defects

- None in the delivered change. Two defects in the new verifier check were found and
  fixed before the final PASS: a summary count check that ran before the ledger
  counts were computed, and a PowerShell variable-name collision between the reason
  constants and the counters (`$NaReason*` and `$naReason*` are the same variables).
  The counters now have distinct names.

## Integration

- No exe rebuild. No decoder, viewer or exporter added. No app window was opened.
- Branch `work/v1-unreferenced-ledger` is pushed to `gitlab-dqix` only. After the
  branch was created from `f6977af323921c8655edf3a12ad6b756af9fc159`, the release
  branch on `gitlab-dqix` advanced to `5707c7344e31f2aa4ad11da9cf4d54119da9bd7a`
  (`work/v1-playback-speed` merge). `f6977af` is an ancestor of that head and this
  branch was not rebased.

## Next action

- Master reviews and merges `work/v1-unreferenced-ledger` into the release branch.
- Optional for Jay: rerun the `inventory` stage on existing workspaces to show the new
  `Note` text in the All Files page.

## Blockers

- None.
