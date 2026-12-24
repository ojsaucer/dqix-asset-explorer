# Per-resource capability record (superseded)

> **Superseded, 2026-12-18.** This 2026-12-11 snapshot is no longer a coverage source. Its
> nine-capability buckets, percentages and family claims are withdrawn because they
> graded whole families from files a probe happened to touch.

The authoritative per-occurrence coverage record is:

- `docs/workbench/coverage-ledger.csv` — one row per inventory occurrence (104,031 rows), schema version 2
- `docs/workbench/coverage-ledger-summary.json` — machine-readable summary with definitions and denominators
- `docs/workbench/coverage-ledger-summary.md` — human-readable summary

The ledger keeps Discovery, Classification, Routing, Metadata, Hex inspection, Raw export,
Hash verification, Preview, Converted export and GUI verification separate, and states the
denominator for every percentage. 104,031 is inventory accounting, not fully supported assets.
The 96,568 non-gap denominator excludes the 7,463 unreferenced gap rows. Each unreferenced
row records its proven `not_applicable_reason` in the ledger: 7,461 erased-`0xFF` inter-file
alignment padding rows, 1 erased-`0xFF` ROM tail row and 1 DSi extended-header platform row.
Row counts, family and denominators are unchanged.

Old path retained only because historical citations and `DqixAllFilesBrowser.cs` evidence strings
name it. Current release truth is `docs/release/STATUS.md`.
