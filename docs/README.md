# Documentation map

This map names the current records first and marks older records as history. If a
dated document disagrees with `docs/release/STATUS.md` or
`docs/release/BUILD-RECEIPT.md`, the current release record wins.

Current source head at this map update: `6ed0f54` (receipt metadata, JUnit gate
report and CI separation). Latest verified portable exe: artifact head
`915b7ac8` built from code commit `be5faea614c92ef18205510b434f275cfff588c0`
plus documentation only (2026-12-15).

## Current release records

- [Product README](../README.md) — GitLab repository, install, first run, limits
  and developer notes.
- [docs/release/RELEASE-EVIDENCE-CHECKLIST.md](release/RELEASE-EVIDENCE-CHECKLIST.md)
  — exact executable, source commit, hash, pipeline, test results and limits.
- [docs/release/STATUS.md](release/STATUS.md) — current head, artifact, pipeline,
  merged changes, open items and limits. Sections below the current head block are
  dated history.
- [docs/release/BUILD-RECEIPT.md](release/BUILD-RECEIPT.md) — the portable exe
  receipt for the current artifact head `915b7ac8`, with older receipts below it.
- [docs/release/BACKLOG.md](release/BACKLOG.md) — open work and closed history.
- [docs/release/CHANGELOG.md](release/CHANGELOG.md) — commit-level changes.
- [docs/release/ROW-OWNERSHIP-CONTRACT.md](release/ROW-OWNERSHIP-CONTRACT.md) —
  the row ownership contract.

## Current technical notes

- [docs/workbench/universal-inventory-all-files-2026-12-15.md](workbench/universal-inventory-all-files-2026-12-15.md)
  — Universal Inventory and All Files workflow, receipt fields, guarantees and limits.
- [docs/workbench/gitlab-ci-reporting-2026-12-15.md](workbench/gitlab-ci-reporting-2026-12-15.md)
  — why GitLab showed zero test cases, JUnit implementation and required vs
  optional CI jobs.
- [docs/workbench/load-metrics-2026-12-15.md](workbench/load-metrics-2026-12-15.md)
  — fixed load metric names, naming table, and gate and load measurements.
- [docs/workbench/helper-compile-cache.md](workbench/helper-compile-cache.md) —
  the per-gate compiled helper cache and the `DQIX_COMPILE_CACHE` variable.
- [docs/workbench/area-model-manifest-2026-12-15.md](workbench/area-model-manifest-2026-12-15.md)
  — automatic `AREA_MODEL_MANIFEST` build, reuse, counts and the F20 bank alias.
- [docs/workbench/preparation-cache.md](workbench/preparation-cache.md) —
  preparation stage cache and incremental reuse.
- [docs/workbench/README.md](workbench/README.md) — index of current workbench
  notes and dated workbench records.
- [docs/specs/README.md](specs/README.md) — index of format and contract specs.

## Historical records kept as written

These files record an older state and keep their own dates and numbers. They are not
current instructions.

- Release history: [docs/release/GITLAB-MIGRATION-REPORT.md](release/GITLAB-MIGRATION-REPORT.md),
  [INTEGRATION_LEDGER.md](release/INTEGRATION_LEDGER.md),
  [PHASE0-CYCLE-START.md](release/PHASE0-CYCLE-START.md),
  [PROGRESS-REPORT.md](release/PROGRESS-REPORT.md),
  [BRANCH-RECONCILIATION.md](release/BRANCH-RECONCILIATION.md),
  [CAPABILITY-MATRIX.md](release/CAPABILITY-MATRIX.md),
  [WORKSPACE-CONTAINMENT.md](release/WORKSPACE-CONTAINMENT.md).
- Older baselines: [docs/workbench/performance-baseline-2026-10-19.md](workbench/performance-baseline-2026-10-19.md),
  [ux-performance-baseline.md](workbench/ux-performance-baseline.md),
  [performance-baseline-2026-12-14.md](workbench/performance-baseline-2026-12-14.md),
  [optimization-backlog-2026-12-14.md](workbench/optimization-backlog-2026-12-14.md).
  Use `load-metrics-2026-12-15.md` for the current fixed metric names and
  measurements.
- Workbench snapshots: [completion-status.md](workbench/completion-status.md)
  (archived 2026-10-20), [feature-status.md](workbench/feature-status.md),
  [per-resource-capability.md](workbench/per-resource-capability.md), and other
  dated records listed in [docs/workbench/README.md](workbench/README.md).
- QA and clean-room records: [phase0-agent4-qa-2026-12-15.md](workbench/phase0-agent4-qa-2026-12-15.md)
  (measured on `ae9f4a8` / `aed6aa4`) and
  [clean-room-procedure-2026-12-15.md](workbench/clean-room-procedure-2026-12-15.md)
  (draft, not run).
- Probe records: [docs/release/evidence/](release/evidence/).
- Root historical records: `DQIX-VIEWER-README.md`, `GITHUB-READINESS.md`,
  `DQIX_ASSET_EXPLORER_MASTER_HANDOFF.md`, `BACKLOG.md`, `CHANGELOG.md`, and the
  `DQIX-*-RESEARCH.md`, `DQIX-*-PLAN.md` and `DQIX-*-INTERFACES.md` files keep older
  dated notes; current release records and the indexes above take precedence.
