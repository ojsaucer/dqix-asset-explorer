# Coverage ledger input manifests

These are the canonical paths the coverage ledger generator expects for the
per-resource manifests from Agent 1 and Agent 2. The generator reads the fixed
path first, then any dated file matching the same name pattern in
`docs/workbench/` or `docs/workbench/manifests/`.

The generator joins by `resource_id` and checks `content_sha256` against the
pinned canonical inventory. A row is `yes` only when its manifest row says
`pass`; every refusal or failure must carry an exact reason and is written to
the ledger `failure` and `failure_reason` columns. Sample, skipped or
family-level records are never applied per row.

## Agent 1 - raw export manifest

Actual committed path:
`docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv`

Compatibility path (accepted when present):
`docs/workbench/manifests/agent1-raw-export-manifest.csv`

Accepted dated pattern: `docs/workbench/agent1-raw-export-*/universal-raw-export-manifest*.csv`
or `docs/workbench/manifests/agent1-raw-export-manifest*.csv`

The 2026-12-18 audit manifest has 96,568 rows and all rows are PASS. The
generator does not edit or copy this file. These actual column names map to the
generator contract fields:

| Actual column | Contract field | Rule |
| --- | --- | --- |
| `occurrence_id` | `resource_id` | Must match a canonical inventory `ResourceId`. |
| `inventory_sha256` | `content_sha256` | Must equal the inventory `SHA256` for that occurrence. |
| `export_result` | `status` | Lowercased. Only `pass` can count; any other value stays a refusal. |
| `exported_sha256` | `output_sha256` | For `pass`, must equal the inventory `SHA256`. |
| `exported_bytes` | `output_bytes` | For `pass`, must equal the inventory byte size. |
| `failure_reason` | `reason` | Required for a refusal or failure; a named reason is written when the manifest has none. |

Actual required columns: `occurrence_id`, `inventory_sha256`, `export_result`,
`exported_sha256`, `exported_bytes`.

Actual metadata columns also present: `source_path`, `family`, `format`,
`layer`, `depth`, `parent_occurrence_id`, `duplicate_of`, `byte_size`,
`exported_file_name`, `failure_reason`, `route_viewer`.

A row counts as `raw_export=yes` and `raw_export_hash_match=yes` only when
`export_result` is `PASS` and both `exported_sha256` and `exported_bytes`
equal the canonical inventory values. Any other row stays a refusal or failure,
never a pass. The old documented contract columns (`resource_id`,
`content_sha256`, `status`, `output_sha256`, `output_bytes`,
`hash_matches_source`, `reason`) are still accepted for compatibility.

## Agent 2 - preview manifest

Actual committed path:
`docs/workbench/manifests/agent2-preview-manifest.csv`

Accepted pattern: `docs/workbench/manifests/agent2-preview-manifest*.csv`
or `docs/workbench/agent2-preview-manifest*.csv`

The 2026-12-18 manifest has 104,031 rows (82,963 pass, 21,068 refused),
full-row scope, SHA-256
`194daa23357e2f47d4c9da446ee10f4d352d229e18667fd657d05f99c80451f6`.
The generator does not edit or copy this file. Actual columns and mapping:

| Actual column | Contract field | Rule |
| --- | --- | --- |
| `resource_id` | `resource_id` | Must match a canonical inventory `ResourceId`; rows must be unique. |
| `content_sha256` | `content_sha256` | Required; must equal the inventory `SHA256` for that occurrence. |
| `status` | `status` | Lowercased. Only `pass` can count; `refused` or `fail` stays a refusal. |
| `reason` | `reason` | Required and non-empty for every refusal or failure. |
| `inventory_sha256` | inventory pin | When present, must equal `8710c8d0...a360ee`. |
| `scope` | `scope` | A pass counts only when scope is `full_row`; `sample` or another value does not count. |
| `output_sha256` | `output_sha256` | When present on a `pass` row, must be a 64-hex SHA-256. Empty is allowed on carried-forward preview passes. |

Actual metadata columns also present: `original_path`, `family`,
`viewer_target`, `preview_kind`, `output_count`, `code_commit`, `exe_sha256`,
`run_id`, `elapsed_ms`.

A row counts as `preview=yes` only when `status` is `PASS`, `content_sha256`
equals the canonical inventory SHA-256, `inventory_sha256` equals the
inventory pin, `scope` is `full_row` and any supplied `output_sha256` is a
64-hex hash. Any other row stays a refusal or failure with its named reason.

## Agent 2 - preview completion supplement

Actual committed path:
`docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv`

Accepted pattern: `docs/workbench/manifests/agent2-preview-completion*.csv`
or `docs/workbench/agent2-preview-completion*.csv`

This supplemental manifest covers exactly the 13,605 non-gap ledger rows that
were `preview=no` in the canonical 2026-12-18 preview manifest. It has 13,605
rows (11,727 pass, 1,878 refused) with the full-probe fields `output_path`,
`pixel_state`, `non_background_pixels`, `image_width`, `image_height`,
`preview_state`, `unit_kind`, `unit_id` and `child_resource_ids`, SHA-256
`cfda9430ab39ca9398398f8cc3dca6513c7c2414109bf1adb53d9b4c196e08ea`. The refreshed full probe measures 7 blank PNG
refusals (6 flat colour, 1 transparent) and 13 texture-member conversions from
the strict NCGR pairing rule. The generator does not edit or copy the canonical preview
manifest. It loads the supplement after the canonical manifest and applies a
supplemental `pass` only after the same `content_sha256`, inventory pin,
`scope=full_row` and 64-hex `output_sha256` checks; a valid supplemental pass
clears the canonical preview refusal and counts as `preview=yes`. A refused row
keeps its named reason in `failure_reason`. Supplemental pass preview kinds are
text tables (`.dat` parsed, `.mes` glyph mask sheet, `.nat` string bank), strict
texture-member renders (BCFG/BNSC/BNCG/NCGR/BNCL/NCLR), parsed tdata tables,
game-font sheet PNGs, NDS banner PNG, GPC1 package member listings, and native
NSBMD geometry renders (flat-shaded; no guessed textures, palettes or names).
The 157 zero-geometry NSBMD rows and all other unsupported rows carry exact
refusal reasons. The 183 pink texture exceptions (117 models) stay exceptions.

| Actual column | Contract field | Rule |
| --- | --- | --- |
| `resource_id` | `resource_id` | Must match a canonical inventory `ResourceId`; rows must be unique and must have been preview=no non-gap in the canonical preview manifest. |
| `content_sha256` | `content_sha256` | Required; must equal the inventory `SHA256` for that occurrence. |
| `status` | `status` | Lowercased. Only `pass` counts; `refused` stays a refusal. |
| `reason` | `reason` | Required and non-empty for every refusal; empty on pass. |
| `inventory_sha256` | inventory pin | Must equal `8710c8d0...a360ee`. |
| `scope` | `scope` | Must be `full_row` for a pass. |
| `output_sha256` | `output_sha256` | Required on a pass row; must be a 64-hex SHA-256. |

Actual metadata columns also present: `original_path`, `family`,
`viewer_target`, `preview_kind`, `output_count`, `code_commit`, `exe_sha256`,
`run_id`, `elapsed_ms`.

## Agent 2 - scoped preview completion manifest

Actual committed path:
`docs/workbench/manifests/preview-completion-scoped-2026-12-26.csv`

Accepted pattern: `docs/workbench/manifests/preview-completion-scoped*.csv`
or `docs/workbench/preview-completion-scoped*.csv` or `-Agent2PreviewScopedManifestPath`

This overlay covers the same 13,605 non-gap rows as the 2026-12-25 supplement,
is rebuilt from the same full probe, and carries the probe fields
`preview_state`, `pixel_state`, `unit_kind` and `unit_id` beside its explicit
pass scope. SHA-256
`cfda9430ab39ca9398398f8cc3dca6513c7c2414109bf1adb53d9b4c196e08ea`.
Scope `full_row`, `visible_geometry` and `partial` are accepted; scope `none`
is a refusal and never a pass. Result: 11,727 pass and 1,878 refused (previous
scoped overlay 11,721 pass and 1,884 refused; 3 non-visible renders stay
refused, 7 blank PNG renders are refused, and 13 texture-member rows are
measured passes). The 2026-12-25 supplement stays committed beside this file;
the scoped manifest is loaded after it and can revoke a supplement pass.
`scope=visible_geometry` records reader evidence no, visible geometry yes,
material binding no, animation playback no, GUI opening not_verified.
`scope=partial` records reader evidence partial and visible geometry yes. The
summary JSON beside it (`preview-completion-scoped-2026-12-26.csv.summary.json`)
records rows 13,605, pass 11,727, refused 1,878.

## Agent 2 - converted export manifest

Actual committed path:
`docs/workbench/manifests/agent2-converted-export-manifest.csv`

Accepted pattern: `docs/workbench/manifests/agent2-converted-export-manifest*.csv`
or `docs/workbench/agent2-converted-export-manifest*.csv`

The 2026-12-18 manifest has 104,031 rows (83,579 pass, 20,452 refused),
SHA-256
`f36fd1152f29209cff4e4646397ae3be6d0234475639d1eccdc70ae1dabafafd`.
The generator does not edit or copy this file. Actual columns and mapping:

| Actual column | Contract field | Rule |
| --- | --- | --- |
| `resource_id` | `resource_id` | Must match a canonical inventory `ResourceId`; rows must be unique. |
| `source_sha256` | `content_sha256` | Required; must equal the inventory `SHA256` for that occurrence (`content_sha256` is still accepted as a fallback). |
| `status` | `status` | Lowercased. Only `pass` can count; `refused` or `fail` stays a refusal. |
| `reason` | `reason` | Required and non-empty for every refusal or failure. |
| `inventory_sha256` | inventory pin | When present, must equal `8710c8d0...a360ee`. |
| `output_sha256` | `output_sha256` | Required on a `pass` row; must be a 64-hex SHA-256. |
| `output_bytes` | `output_bytes` | Required on a `pass` row; must be a non-negative integer. |

Actual metadata columns also present: `original_path`, `family`,
`export_kind`, `output_count`, `verification_mode`, `code_commit`,
`exe_sha256`, `run_id`, `elapsed_ms`.

A row counts as `converted_export=yes` only when `status` is `PASS`,
`source_sha256` equals the canonical inventory SHA-256, `inventory_sha256`
equals the inventory pin, `output_sha256` is a 64-hex SHA-256 and
`output_bytes` is a non-negative integer. Any other row stays a refusal or
failure with its named reason. Output hash and bytes are converted-output
facts, so they are validated for format and presence; they are not required
to equal the source hash or size.

### Common third-party format definition (Jay, settled 2026-12-23 04:50)

Jay's definition: "the converted export expectation is that the file type is
exported instantly to a popular file format. for instance, any midi sequences
should have the ability to export directly to a format that can open in a
separate, unrelated 3rd party midi editor. This concept applies to all
filetypes."

A row counts as converted-export capable only when the app writes a file a common third-party tool can open: images to PNG, models to glTF/GLB/OBJ, audio to WAV/MIDI, movies to MP4, and tables and text to CSV/JSON/TXT. Raw-copy export of the stored bytes never counts here; a raw copy stays in the separate `raw_export` column. A rendered PNG table bitmap or a preview screenshot is not a converted export for a table or model row. The ledger's
`converted_export` column stays recorded per-row manifest evidence; the
`converted_export_common_format` column applies Jay's definition. See
`docs/workbench/converted-export-measurement-2026-12-23.md` for the per-family
measurement, the target format, and the package count (8,191 of 8,193 package
rows pass with a stored ZIP of member files plus `manifest.json`; the two
zero-member GPC2 rows are named refusals with inventory offset, format id and
header bytes; 0 preview-passing package rows lack a converted export).
The 2026-12-23 coverage-completion proof measures map and font per row and the
five previously uncovered families: battle-action 1,011, collision 1,178,
event-script 736, script 1,068, unknown 511 pass / 600 named refusals, map 657
pass / 10 named refusals and font 24 pass / 1 named refusal; no `not_run` row
remains.

## Existing evidence already read

The generator also reads these landed, in-repo evidence files:

- `docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv`
  (96,568 per-row raw-export rows, all PASS; applied per row)
- `docs/workbench/manifests/agent2-preview-manifest.csv`
  (104,031 per-row preview rows: 82,963 PASS, 21,068 refused; applied per row)
- `docs/workbench/manifests/agent2-converted-export-manifest.csv`
  (104,031 per-row converted-export rows: 83,579 PASS, 20,452 refused; applied per row)
- `docs/workbench/universal-access-raw-export-samples-2026-12-17.csv`
  (154 per-row raw-export samples, saved-file SHA-256 equals inventory SHA-256)
- `docs/workbench/universal-access-raw-export-families-2026-12-17.csv`
  (family-level aggregate only; not applied per row)
- `docs/workbench/universal-access-routing-audit-2026-12-17.csv`
- `docs/workbench/export-*-2026-12-16.tsv` converted-export manifests
- `docs/workbench/export-sound-common-format-manifest-2026-12-23.tsv`
  (111 sound-table rows: 107 effect-table BEFF passes, 3 sound-defines `#def` passes and 1 refusal for `sound_data.sadl`; applied per row by `original_path` / `status`)
- `docs/workbench/export-sound-common-format-audio-proof-2026-12-23.tsv`
  (audio family proof summary: 1,964 SSEQ MIDI files plus the browser-row anchor checked with Python `mido`, and 2,104 WAV parts checked with Python `wave`)
- `docs/workbench/export-package-common-format-manifest-2026-12-23.tsv`
  (8,193 package rows: 8,191 pass with a stored ZIP of member files plus
  `manifest.json` and 2 zero-member GPC2 named refusals with offset, header
  bytes and format id; applied per row by `resource_id` / `status`; pass rows
  require `zip_reader`, `sevenzip_test` and `child_hashes` all `pass` and a
  64-hex `zip_sha256`; written by `tests/coverage/Invoke-DqixPackageCommonFormatProof.ps1`)
- `docs/workbench/export-data-table-common-format-manifest-2026-12-23.tsv`
  (60 open data-table rows: 46 parsed NAT members pass CSV/JSON checked with
  Microsoft Excel 16.0 and Python 3.11, 14 named refusals carry their exact
  ROM reason into `failure_reason`; applied per row by `resource_id` /
  `original_path` / `status`)
- `docs/workbench/export-data-table-common-format-proof-2026-12-23.tsv`
  (data-table proof summary: 60 open rows, 46 export passes, 14 refusals;
  written by `tests/coverage/Invoke-DqixDataTableCommonFormatProof.ps1`)
- `docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv`
  (5,609 texture-member rows: 4,820 pass with 1,168 PNG image members and
  3,652 BCFG clip-list CSV files, 120 also table PNG; 789 named refusals in
  four groups: 224 NCGR no grid, 126 BCFG header variants, 291 BNSC pairing,
  148 BNCG palette; applied per row by `resource_id` / `original_path` /
  `status`; exact ROM reasons go into `failure_reason`)
- `docs/workbench/export-texture-member-common-format-proof-2026-12-23.tsv`
  (texture-member proof summary: 5,609 rows, 4,820 export passes, 789 named
  refusals; from the real-ROM probe for `work/q2f-texture-member-export`)
- `docs/workbench/export-coverage-completion-manifest-2026-12-23.tsv`
  (5,796 rows for battle-action, collision, event-script, script, unknown, map
  and font: 5,185 pass and 611 named refusals in six groups; applied per row by
  `resource_id`; pass rows require a verified output kind, `output_count > 0`,
  a 64-hex `output_sha256` and the family-specific independent Python check
  columns; refusal rows require `refusal_group` and a reason carrying inventory
  offset, header bytes and format id; written by
  `tests/coverage/Invoke-DqixCoverageCompletionProof.ps1`)
- `docs/workbench/export-coverage-completion-proof-2026-12-23.tsv`
  (coverage-completion proof summary: family totals and six refusal groups:
  250 placeholder-16b, 265 svn-metadata, 85 tmap-tdata-countoffset, 1
  MES-zero-glyphs, 2 map-no-visible-model-geometry, 8
  map-missing-shared-texture-bank; independent verifier
  `tests/coverage/Verify-DqixCoverageCompletionOutputs.py` plus Blender glTF
  sample)
- `docs/workbench/export-partial-refusals-2026-12-23.tsv`
  (measured refusal groups for the open partial families: text 1,452 no,
  animation 19, cell 10, sound-defines 1, model 1, texture-member 789,
  data-table 14 and package 2; texture-member, text, cell and data-table are
  owned by Agent 3 and their reasons are recorded without editing those
  exporters)
- `docs/workbench/v1-coverage-reconciliation-2026-12-23.md`
  (Agent 2 coverage-completion report: per-family table, 18 Dec baseline
  comparison, proof evidence, partial refusals, defects, gate results and
  remaining priorities)
- `docs/workbench/coverage-timings.csv` named timing measurements

Run from the repository root on Windows PowerShell 5.1:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Build-DqixCoverageLedger.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1
```
