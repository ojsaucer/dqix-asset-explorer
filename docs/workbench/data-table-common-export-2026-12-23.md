# Data-table common-format export: the 60 open rows (2026-12-23)

Branch `work/q1j-data-table-export`, based on `release/v1.0-integration` at `41b60bd405eb`.
Version 0.8.0. Agent 1 (desktop GUI).

## Open rows before this piece

Source: `docs/workbench/coverage-ledger.csv`, `family = data-table` (303 rows), where
`converted_export_common_format` is not `yes`. There are **243 yes** and **60 open** rows.

The 60 open rows fall into two large families and two small refused families. Each row is one
decoded `.nat` member. Row counts below are from the ledger, before any code change.

### Group 1: `itemdt` numeric item tables (42 rows)

| Member family | Open rows | Members | Proved layout today |
| --- | ---: | --- | --- |
| `itemdt` (combined, 5 languages) | 5 | `itemdt_de/en/es/fr/it.nat` | no; references disagree on record start |
| `itemdt_a` | 4 | `de, es, fr, it` | yes: equipment stats table |
| `itemdt_b` | 4 | `de, es, fr, it` (3 parsed, `_es` refused) | yes except `_es` names count |
| `itemdt_d` | 4 | `de, es, fr, it` | yes: equipment stats table |
| `itemdt_def` | 1 | `itemdt_def.nat` | no; words at +4 are not item ids |
| `itemdt_h` | 4 | `de, es, fr, it` | yes: equipment stats table |
| `itemdt_l` | 4 | `de, es, fr, it` | yes: equipment stats table |
| `itemdt_s` | 4 | `de, es, fr, it` | yes: equipment stats table |
| `itemdt_t` | 4 | `de, es, fr, it` | yes: tools table |
| `itemdt_u` | 4 | `de, es, fr, it` | yes: equipment stats table |
| `itemdt_w` | 4 | `de, es, fr, it` | yes: equipment stats table |
| **Subtotal** | **42** | | |

Parsed by the existing `DqixNatPreview` reader: 31 equipment rows + 4 tools rows = 35 rows.
Refused by the reader: 5 combined `itemdt`, 1 `itemdt_def`, 1 `itemdt_b_es` = 7 rows.

### Group 2: monster tables (12 rows)

| Member family | Open rows | Members | Proved layout today |
| --- | ---: | --- | --- |
| `mon_btldata` | 1 | `mon_btldata.nat` | yes: u32 count + 132-byte records |
| `mon_data` | 5 | `de, en, es, fr, it` | yes: 28-byte records + string block |
| `mon_list` | 5 | `de, en, es, fr, it` | yes: 32-byte records + string block |
| `mons_info2` | 1 | `mons_info2.nat` | no; head count/text split does not apply |
| **Subtotal** | **12** | | |

Parsed by the existing `DqixNatPreview` reader: 11 rows. Refused: 1 row (`mons_info2`).

### Group 3: `enchab` (5 rows)

| Member family | Open rows | Members | Proved layout today |
| --- | ---: | --- | --- |
| `enchab` | 5 | `de, en, es, fr, it` | no; no stride 2..64 closes |
| **Subtotal** | **5** | | |

### Group 4: `verinfo` (1 row)

| Member family | Open rows | Members | Proved layout today |
| --- | ---: | --- | --- |
| `verinfo` | 1 | `verinfo.nat` | no; head count 27/text 0 does not close |
| **Subtotal** | **1** | | |

### Totals

| Group | Rows | Parsed now (no converted export yet) | Refused now |
| --- | ---: | ---: | ---: |
| `itemdt` numeric item tables | 42 | 35 | 7 |
| monster tables | 12 | 11 | 1 |
| `enchab` | 5 | 0 | 5 |
| `verinfo` | 1 | 0 | 1 |
| **Total** | **60** | **46** | **14** |

## Target format and third-party editor per family

| Family | Target format | Third-party program that opens it | Basis |
| --- | --- | --- | --- |
| `itemdt_a/b/d/h/l/s/u/w` (equipment), `itemdt_t` (tools) | CSV (+ JSON) | Microsoft Excel 16.0 open read-only; Python 3.11 `csv`/`json` | existing parsed NAT columns exported as a typed table |
| `mon_data`, `mon_list`, `mon_btldata` | CSV (+ JSON) | Microsoft Excel 16.0 open read-only; Python 3.11 `csv`/`json` | existing parsed NAT columns exported as a typed table |
| `itemdt` combined, `itemdt_def`, `itemdt_b_es`, `mons_info2`, `enchab`, `verinfo` | none (named refusal) | not applicable | ROM evidence below; no layout is invented |

## ROM evidence for the refused families

Measured on the retail USA ROM from the accepted workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`:

- `itemdt` combined (5 rows, 101,500-105,350 B): head low 12 bits = 1423. `DQIX-3DS`
  (`d2198899ca8f5469e8d72eabc90b93c63cb3de6d`, `tools/dqixitem.py parse_items`) reads records
  at 0x20; `Dragon-Quest-IX-Modern` (`052943b8ee519cea23e8d48d0baac214b489c8f3`,
  `runtime/mapmarks.c icon_of`) reads records at 0x0C. The two references disagree and no
  record stride or field map is proved on this ROM.
- `itemdt_def` (1 row, 15,780 B): `64N+100` closes (N=245) but the words at +4 are not item
  ids (outside 0x2F8A..0x5712) and no field map is proved.
- `itemdt_b_es` (1 row): the names block holds 180 names for 183 entries; `64N+100+L` closes
  but the parsed names are not applied, so the file stays refused like the other `_es` refusal
  rule in `docs/workbench/nat-data-tables-2026-12-17.md`.
- `mons_info2` (1 row, 32,588 B): head count/text-size split does not apply; the text starts
  at 32,301 of 32,588 B.
- `enchab` (5 rows, 7,105-7,339 B): the first word changes with the language and is larger
  than the table, so the count/text split does not apply; no stride 2..64 closes. Owner
  accepted this permanent counted refusal on 2026-12-11
  (`docs/workbench/refused-families-2026-12-11.md`).
- `verinfo` (1 row, 1,232 B): head reads count 27 / text size 0 and does not close at stride
  2..64; the text starts at 164 (`4 + 8 x 20` or `4 + 16 x 10`), 20 vs 10 not proved.

## Plan

1. Add CSV and JSON export to `DqixNatPreview` and `DqixNatPreviewPanel`, following the BEFF and
   SADL panels. Keep the existing bitmap PNG export and All Files `Data tables` route.
2. Add a ROM-free gate suite for the new exports and register it.
3. Run the real-ROM proof over all 60 open rows from the accepted workspace, open each CSV in
   Microsoft Excel 16.0 and verify each CSV/JSON with Python 3.11, and commit the metadata
   manifests and this document. No ROM bytes are committed and no ledger or measurement file is
   edited here; Agent 3 records the after counts.

## Result (2026-12-23)

### App change

- `DqixNatPreview` (`src/DqixDesktop/Data/DqixGameplayData.cs`) keeps the decoded member bytes in
  `StoredBytes` and adds `ToCsv`, `ToJson`, `ExportCsvTo` and `ExportJsonTo`. CSV is UTF-8 without
  BOM, RFC 4180 quoting, one header row from the reader's dynamic `Columns` and one row per
  `Rows` entry. JSON is `Schema = dqix-nat-data-table-v1` with `Source`, `SourceSHA256`,
  `Family`, `Layout`, `Note`, `Columns` and an array of row objects keyed by column name; every
  value stays the string the reader produced. Refused previews throw `InvalidDataException` and
  write no file. An existing destination file is refused by `DqixExportRules.RequireNewFile`.
- `DqixNatPreviewPanel` gets `NatExportCsv` and `NatExportJson` buttons, `ExportCsvTo` and
  `ExportJsonTo`. The buttons are enabled only for a parsed preview. `ShowNat`, `ShowMember`,
  `ExportDisplayed` (PNG table bitmap), `ControlReport` and the All Files `Data tables` route
  stay as they were; the two new controls are added to `RequiredControls`.
- New ROM-free gate suite `scripts/Test-DqixDataTableExport.ps1` (54 checks) is registered in
  `tests/registry.json` and listed in `scripts/Test-DqixPublicReadiness.ps1`.
  `ci/Run-DqixPipeline.ps1` now pins 147 suites (146 prior suites plus this one; the prior pin
  read 145 while the gate list already carried 146).

### Real-ROM proof (accepted workspace)

Run: `tests/coverage/Invoke-DqixDataTableCommonFormatProof.ps1` against
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` (read-only), with
independent `tests/coverage/Verify-DqixDataTableCommonFormatOutputs.py`. Outputs:
`docs/workbench/export-data-table-common-format-manifest-2026-12-23.tsv` (60 rows) and
`docs/workbench/export-data-table-common-format-proof-2026-12-23.tsv` (17 member families and a
TOTAL row). Audit outputs stayed outside the repository in
`C:/Users/johnn/Desktop/v1-acceptance/agent1-datatable-common-2026-12-23`.

- **46 rows exported** as CSV and JSON, **14 rows** kept as named refusals, 0 failures.
- Every exported row is a parsed data-table member whose `SourceSHA256` equals the ledger
  `content_sha256` for that row.
- **Microsoft Excel 16.0** opened all 46 CSV files read-only (COM): `UsedRange` rows = data
  rows + 1 (header), `UsedRange` columns = reader columns, `A1` equals the first column name and
  `B2` equals the first data cell checked by Python. Result: PASS, 46 of 46.
- **Python 3.11.9** `csv` and `json` readers checked every exported file: CSV header matches the
  reader column list and has no BOM, row count and cell count match, JSON schema/family/columns
  parse, and every JSON cell string equals the matching CSV cell. Result: PASS, 46 of 46.
- Each of the 14 refused rows keeps its exact reason from `DqixNatPreview` and wrote no CSV or
  JSON file.

### Per-member-family result

| Member family | Open before | Exported now (CSV + JSON) | Named refusal now | Rows per file |
| --- | ---: | ---: | ---: | --- |
| `itemdt` (combined) | 5 | 0 | 5 | - |
| `itemdt_a` | 4 | 4 | 0 | 78, 21 col |
| `itemdt_b` | 4 | 3 | 1 (`_es`) | 183, 21 col |
| `itemdt_d` | 4 | 4 | 0 | 52, 21 col |
| `itemdt_def` | 1 | 0 | 1 | - |
| `itemdt_h` | 4 | 4 | 0 | 132, 21 col |
| `itemdt_l` | 4 | 4 | 0 | 101, 21 col |
| `itemdt_s` | 4 | 4 | 0 | 45, 21 col |
| `itemdt_t` | 4 | 4 | 0 | 234, 12 col |
| `itemdt_u` | 4 | 4 | 0 | 85, 21 col |
| `itemdt_w` | 4 | 4 | 0 | 268, 21 col |
| `mon_btldata` | 1 | 1 | 0 | 438, 14 col |
| `mon_data` | 5 | 5 | 0 | 438, 14 col |
| `mon_list` | 5 | 5 | 0 | 345, 4 col |
| `mons_info2` | 1 | 0 | 1 | - |
| `enchab` | 5 | 0 | 5 | - |
| `verinfo` | 1 | 0 | 1 | - |
| **Total** | **60** | **46** | **14** | |

### Counts for Agent 3 to record after merge

`converted_export_common_format` on the `data-table` family (303 rows):

| State | yes | no | not_run | not_applicable |
| --- | ---: | ---: | ---: | ---: |
| Before | 243 | 60 | 0 | 0 |
| After (this branch merged) | **289** | **14** | 0 | 0 |

The 14 remaining `no` rows are the named refusals above (`itemdt` 5, `itemdt_def` 1,
`itemdt_b_es` 1, `mons_info2` 1, `enchab` 5, `verinfo` 1), each backed by its exact ROM reason
in `export-data-table-common-format-manifest-2026-12-23.tsv`. All 303 data-table rows stay
reachable through All Files -> `Data tables`; the 14 refused rows still open the panel and show
their named refusal.

### Test results

| Check | Result |
| --- | --- |
| `scripts/CompileAll2.ps1` | compile ok |
| `scripts/Test-DqixDataTableExport.ps1` (new, gate) | PASS 54 |
| `tests/readers/nat/Test-DqixNatPreview.ps1` (existing) | PASS 31 |
| `scripts/Test-DqixTestRegistry.ps1` | PASS 3217 checks (282 scripts, 14 drivers, 147 gate suites) |
| Release build (`ci/Run-DqixPipeline.ps1 -Stage build`) | PASS, 0 errors, 13 warnings |
| Full ROM-free gate (`scripts/Test-DqixPublicReadiness.ps1`) | 147 suites: 135 passed, 0 failed, 12 skipped (14 skip reports); exit 0; log at `C:/Users/johnn/Desktop/v1-acceptance/full-gate-q1j-2026-12-23/gate.log` |

### Full gate: passed, failed and skipped suites

Passed (135, exit 0 and no skip report), including the new gate suite
`Test-DqixDataTableExport.ps1` (exit 0, 0 skip reports): every other suite in the gate list.

Failed: **0**.

Skipped (12 suites logged skipped; a skip is not a pass). Each skip is a missing fixture or data
bundle in this checkout, not the data-table export:

| Suite | Skip reason |
| --- | --- |
| `Test-DqixPreviewBackground.ps1` | font mask bank `pack_lv5` not in this checkout |
| `Test-DqixSymbolNativeAudit.ps1` | no ROM in the checkout; native tamper cases did not run |
| `Test-DqixOptionalFonts.ps1` | private `FONT_MASK_LIBRARY` absent |
| `Test-DqixFontSealedExport.ps1` | no ROM-prepared font data in the checkout |
| `Test-DqixMapGeometryContract.ps1` | no prepared map assets (2 skips) |
| `Test-DqixGpcVerifier.ps1` | `UNPACKED/data/data/effect/ev99_liner.gp1` not in checkout |
| `Test-DqixObg.ps1` | regional-map evidence CSV not in checkout |
| `Test-DqixOverlayEvidence.ps1` | `UNPACKED/y9.bin` not in checkout |
| `Test-DqixPlayerPreviewRealSample.ps1` | ROM-built player sample bundle not in checkout |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | ROM-built equipment inventory index not in checkout |
| `Test-DqixTextureCoverage.ps1` | missing `ev999993200.nsbmd` fixture (2 skips) |
| `Test-DqixTextureEvidence.ps1` | `UNPACKED/data/data/ani/arrow0.spr` not in checkout |
