# Whole-ROM coverage report (superseded)

> **Superseded, 2026-12-18.** This 2026-12-10 report is withdrawn as a coverage record. Its
> "fully supported" buckets graded a whole family from the files a probe touched, so a
> family with three proved files read as fully supported. Its counts and percentages are
> not current coverage evidence.

The authoritative record is:

- `docs/workbench/coverage-ledger.csv` — one row per inventory occurrence (104,031 rows), schema version 2
- `docs/workbench/coverage-ledger-summary.json` — machine-readable summary with definitions and denominators
- `docs/workbench/coverage-ledger-summary.md` — human-readable summary

Every percentage in the canonical summary names its denominator. Non-gap coverage uses
96,568 occurrences; all-row coverage uses 104,031 occurrences; unique-content coverage uses
55,295 non-gap content hashes (55,471 all rows). 104,031 is inventory accounting, not fully
supported assets.

Old path retained only because historical citations and `DqixAllFilesBrowser.cs` evidence strings
name it.
