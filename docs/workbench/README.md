# Workbench index

The workbench holds current technical notes and dated records. The release truth is
`docs/release/STATUS.md` and `docs/release/BUILD-RECEIPT.md`; the full documentation
map is `docs/README.md`.

## Current notes

- [avalonia-shell-2026-12-29.md](avalonia-shell-2026-12-29.md) — Agent 3 Avalonia desktop shell:
  service boundary and proposed contract fields, category mapping, real-data counts,
  concept match pass (2026-12-29), screenshot evidence locations, measurements and known limits.
- [native-pixel-diff-cause-2026-12-29.md](native-pixel-diff-cause-2026-12-29.md) — cause analysis for the full candidate-stage filename/pixel mismatch and one instrumented `GenerateMaster` thumbnail boundary.
- [coverage-ledger-summary.md](coverage-ledger-summary.md) — **authoritative coverage record**
  (schema 2, 2026-12-18): one row per inventory occurrence in `coverage-ledger.csv`,
  machine-readable `coverage-ledger-summary.json`, named timings in `coverage-timings.csv`,
  and expected Agent 1/Agent 2 manifest paths in `manifests/README.md`. Every percentage
  names its denominator; 104,031 is inventory accounting, not fully supported assets.
- [next-cycle-windows-acceptance-checklist-2026-12-17-agent4.md](next-cycle-windows-acceptance-checklist-2026-12-17-agent4.md)
  — Next Development Cycle Windows usability and release acceptance checklist,
  headless baseline and coverage inventory; fresh exe and GUI pass pending.
- [universal-inventory-all-files-2026-12-15.md](universal-inventory-all-files-2026-12-15.md)
  — Universal Inventory and All Files workflow, preparation receipt fields,
  guarantees and limits; links the shared accounting contract.
- [v1-acceptance-ledger-2026-12-16-agent4.md](v1-acceptance-ledger-2026-12-16-agent4.md)
  — per-capability acceptance status with the exe it was proven on; lists the items
  that still need a GUI look from Jay on `4aeaaaf46111`.
- [clean-room-2026-12-16.md](../release/clean-room-2026-12-16.md) — clean-room
  result on `4aeaaaf46111` (headless pass; step 8 NOT TESTED).
- [gitlab-ci-reporting-2026-12-15.md](gitlab-ci-reporting-2026-12-15.md) — why
  GitLab showed zero test cases, the JUnit gate report implementation and the
  required vs optional manual job split.
- All Files acceptance and independent QA records: [all-files-acceptance-2026-12-15.md](all-files-acceptance-2026-12-15.md), [extraction-verification-2026-12-15.md](extraction-verification-2026-12-15.md), [hash-comparison-2026-12-15.md](hash-comparison-2026-12-15.md), [gui-acceptance-2026-12-15.md](gui-acceptance-2026-12-15.md), [performance-all-files-2026-12-15.md](performance-all-files-2026-12-15.md), [failed-resources-2026-12-15.md](failed-resources-2026-12-15.md), [v1-independent-qa-2026-12-15.md](v1-independent-qa-2026-12-15.md), [v1-performance-baseline-2026-12-15.md](v1-performance-baseline-2026-12-15.md),   [clean-room-procedure-2026-12-15-agent4.md](clean-room-procedure-2026-12-15-agent4.md),
  [v1-acceptance-followup-2026-12-15-agent4.md](v1-acceptance-followup-2026-12-15-agent4.md).
- [load-metrics-2026-12-15.md](load-metrics-2026-12-15.md) — fixed names for load
  metrics (`load.*`), the earlier-name mapping, local gate before/after measurements,
  CI gate measurements and load timings.
- [helper-compile-cache.md](helper-compile-cache.md) — how the gate compiles helper
  sources once per run and uses `DQIX_COMPILE_CACHE`.
- [area-model-manifest-2026-12-15.md](area-model-manifest-2026-12-15.md) — current
  `AREA_MODEL_MANIFEST` build and reuse, 669 areas / 661 supported / 8 blocked, and
  the F20 bank alias.
- [preparation-cache.md](preparation-cache.md) — preparation stage dependency map,
  stage identity and incremental reuse.
- [movies-verification-2026-12-14.md](movies-verification-2026-12-14.md) and
  [movies-acceptance-2026-12-14.md](movies-acceptance-2026-12-14.md) — movie family
  verification and acceptance records.
- [clean-room-procedure-2026-12-15.md](clean-room-procedure-2026-12-15.md) — draft
  portable-exe clean-room procedure; **not run**.
- Superseded coverage reports (`resource-coverage-summary.json`, `resource-coverage.csv`,
  `resource-coverage-by-family.csv`, `whole-rom-coverage.csv`) were removed on 2026-12-18.
  The dated markdown snapshots `per-resource-capability.md`, `whole-rom-coverage.md`,
  `inventory-coverage-2026-12-15.md` and `viewer-coverage-audit-2026-12-16.md` keep their
  paths as pointers only; do not cite their old numbers. Use `coverage-ledger-summary.md`
  and `coverage-ledger-summary.json`. `viewer-coverage-matrix-2026-12-16.csv` is kept only
  as a routing fixture for `Test-DqixAllFilesPage.ps1`.

## Dated records and historical snapshots

These files keep the date and numbers of the run or date that made them. They are
records, not current instructions. Where one disagrees with the current release
records, the current release records win.

- Phase 0 QA and status records:
  [phase0-agent4-qa-2026-12-15.md](phase0-agent4-qa-2026-12-15.md) (on `ae9f4a8` /
  `aed6aa4`), [completion-status.md](completion-status.md) (archived 2026-10-20),
  [feature-status.md](feature-status.md), [per-resource-capability.md](per-resource-capability.md).
- Older performance records:
  [performance-baseline-2026-10-19.md](performance-baseline-2026-10-19.md),
  [ux-performance-baseline.md](ux-performance-baseline.md),
  [performance-baseline-2026-12-14.md](performance-baseline-2026-12-14.md),
  [optimization-backlog-2026-12-14.md](optimization-backlog-2026-12-14.md).
  Current names and measurements are in [load-metrics-2026-12-15.md](load-metrics-2026-12-15.md).
- Area and placement research:
  [placement-b01m05.md](placement-b01m05.md), [placement-c01m14.md](placement-c01m14.md),
  [placement-dialects-2026-12-12.md](placement-dialects-2026-12-12.md),
  [workspace-contract.md](workspace-contract.md).
- Resource and data-table records: [master-handoff-2026-12-11.md](master-handoff-2026-12-11.md),
  [resource-census-2026-12-11.md](resource-census-2026-12-11.md),
  [census-v4-2026-12-11.md](census-v4-2026-12-11.md),
  [export-proof-2026-12-11.md](export-proof-2026-12-11.md),
  [whole-rom-coverage.md](whole-rom-coverage.md), [narc-census.md](narc-census.md),
  [narc-reader-change-list.md](narc-reader-change-list.md),
  [per-file-pass-2026-12-11.md](per-file-pass-2026-12-11.md),
  [refused-families-2026-12-11.md](refused-families-2026-12-11.md),
  [model-texture-lost-16.md](model-texture-lost-16.md),
  [unidentified-2026-12-11.md](unidentified-2026-12-11.md),
  [rule-gaps-2026-12-11.md](rule-gaps-2026-12-11.md),
  [screen-layers-2026-12-11.md](screen-layers-2026-12-11.md),
  and the dated `*-2026-12-11.md` table records.
- Older design and execution records: `ASSET-COVERAGE-*.md`,
  `GOAL-ALIGNMENT-EXECUTION-PLAN-2026-10-20.md`, `execution-2026-10-20/`,
  `v1-*.md`, `csharp-migration-plan.md`, `release-notes-draft.md`,
  `paint-stall-handoff.md`, `movie-paint-stall.md`, `AGENT-HANDOFF.md`,
  `CREDIT-SAVER-HANDOFF.md`, and the 2026-10 research notes in this folder.
