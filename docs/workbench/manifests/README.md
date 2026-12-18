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

Expected path: `docs/workbench/manifests/agent2-preview-manifest.csv`

Accepted dated pattern: `agent2-preview-manifest*.csv`

Required columns:

- `resource_id`
- `content_sha256` (canonical inventory SHA-256 for the occurrence)
- `status` (`pass`, `refused` or `fail`)
- `reason` (required for `refused` or `fail`)

Optional columns: `original_path`, `family`, `viewer_target`,
`scope` (`full_row` or `sample`), `preview_kind`, `output_count`,
`output_sha256`, `inventory_sha256`, `code_commit`, `exe_sha256`, `run_id`,
`elapsed_ms`.

## Agent 2 - converted export manifest

Expected path: `docs/workbench/manifests/agent2-converted-export-manifest.csv`

Accepted dated pattern: `agent2-converted-export-manifest*.csv`

Required columns:

- `resource_id`
- `source_sha256` (or `content_sha256`; must equal the inventory SHA-256)
- `status` (`pass`, `refused` or `fail`)
- `reason` (required for `refused` or `fail`)

Optional columns: `original_path`, `family`, `export_kind`, `output_count`,
`output_bytes`, `output_sha256`, `verification_mode`, `inventory_sha256`,
`code_commit`, `exe_sha256`, `run_id`, `elapsed_ms`.

## Existing evidence already read

The generator also reads these landed, in-repo evidence files:

- `docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv`
  (96,568 per-row raw-export rows, all PASS; applied per row)
- `docs/workbench/universal-access-raw-export-samples-2026-12-17.csv`
  (154 per-row raw-export samples, saved-file SHA-256 equals inventory SHA-256)
- `docs/workbench/universal-access-raw-export-families-2026-12-17.csv`
  (family-level aggregate only; not applied per row)
- `docs/workbench/universal-access-routing-audit-2026-12-17.csv`
- `docs/workbench/export-*-2026-12-16.tsv` converted-export manifests
- `docs/workbench/coverage-timings.csv` named timing measurements

Run from the repository root on Windows PowerShell 5.1:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Build-DqixCoverageLedger.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1
```
