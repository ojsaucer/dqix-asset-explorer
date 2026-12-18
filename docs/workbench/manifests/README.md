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

Expected path: `docs/workbench/manifests/agent1-raw-export-manifest.csv`

Accepted dated pattern: `agent1-raw-export-manifest*.csv`

Agent 1's live 2026-12-18 audit writes its working manifest to
`C:\Users\johnn\Desktop\v1-acceptance\agent1-raw-export-2026-12-18\universal-raw-export-manifest-2026-12-18.csv`.
When that audit finishes, either commit it at the canonical path above or pass
`-Agent1RawExportManifestPath` to the generator. Do not copy or edit Agent 1's file.

Required columns:

- `resource_id`
- `content_sha256` (canonical inventory SHA-256 for the occurrence)
- `status` (`pass`, `refused` or `fail`)
- `output_sha256` (required for `pass`; must equal `content_sha256`)
- `output_bytes`
- `hash_matches_source` (`true`/`false`; `true` or equal output hash for `pass`)
- `reason` (required for `refused` or `fail`)

Optional columns: `original_path`, `family`, `format`, `size_bytes`,
`inventory_sha256`, `code_commit`, `exe_sha256`, `workspace_build`, `run_id`,
`elapsed_ms`.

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
