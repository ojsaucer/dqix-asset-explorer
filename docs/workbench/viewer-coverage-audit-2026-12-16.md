# Viewer coverage audit, 2026-12-16 (superseded)

> **Superseded, 2026-12-18.** This dated viewer coverage audit and its family-level and
> row-level percentage tables are withdrawn as coverage sources. They mixed routing,
> family-level preview runs and per-row evidence, and used a stale inventory SHA-256.

The authoritative per-occurrence record is:

- `docs/workbench/coverage-ledger.csv` — one row per inventory occurrence (104,031 rows), schema version 2
- `docs/workbench/coverage-ledger-summary.json` — machine-readable summary with definitions and denominators
- `docs/workbench/coverage-ledger-summary.md` — human-readable summary

Routing is tracked as its own field in the ledger (95,922 specialized-viewer rows, 646 Generic
inspector rows, 7,463 named no-panel gap rows across all 104,031 rows). Family-level preview
proof for six families (3,428 rows) is kept in the separate `preview_family_run` field and is
never counted as per-row `preview`. Per-row `preview` is `yes` only for the three named
headless proof rows until Agent 2's per-row preview manifest lands.

`docs/workbench/viewer-coverage-matrix-2026-12-16.csv` is kept only as a routing fixture for
`Test-DqixAllFilesPage.ps1`; its stale coverage evidence columns were removed.

Old path retained because historical citations and `DqixAllFilesBrowser.cs` evidence strings
name it.
