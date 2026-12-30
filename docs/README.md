# Documentation map

This is the index for project documents. The user front page is [README.md](../README.md).

## Start here

- Governing files: [AGENTS.md](../AGENTS.md), [ARCHITECTURE.md](../ARCHITECTURE.md), [ACCEPTANCE.md](../ACCEPTANCE.md), [CURRENT_MILESTONE.md](../CURRENT_MILESTONE.md), [LOCAL_ENVIRONMENT.md](../LOCAL_ENVIRONMENT.md).
- [docs/user/RELEASE_NOTES.md](user/RELEASE_NOTES.md) — what the app does, how to start, and known limits.
- [docs/workbench/release-notes-suggested.md](workbench/release-notes-suggested.md) — draft release wording for the GitLab release page.
- [DEPENDENCIES.md](../DEPENDENCIES.md) — build tools and versions.
- [docs/workbench/README.md](workbench/README.md) — workbench notes and records.
- [docs/specs/README.md](specs/README.md) — format and contract specs.

## Release records and history

Release records are in `docs/release/`; workbench records are in `docs/workbench/`. Older documents keep their dates and numbers. If an old record disagrees with the current release page or `docs/release/STATUS.md`, the current release record wins.

## Current release records

- [Product README](../README.md) — GitLab repository, install, first run, limits
  and developer notes.
- [docs/release/RELEASE-EVIDENCE-CHECKLIST.md](release/RELEASE-EVIDENCE-CHECKLIST.md)
  — exact executable, source commit, hash, pipeline, test results and limits.
- [docs/release/STATUS.md](release/STATUS.md) — current head, artifact, pipeline,
  merged changes, open items and limits. Sections below the current head block are
  dated history.
- [docs/release/BUILD-RECEIPT.md](release/BUILD-RECEIPT.md) — the portable exe
  receipt for the current artifact head `6b50b5e`, with older receipts below it.
- [docs/release/clean-room-6b50b5e-2026-12-15.md](release/clean-room-6b50b5e-2026-12-15.md)
  — clean-room result on exe `6b50b5e5dd60` (headless steps 0-7 and 9 pass; step 8
  on-screen NOT TESTED).
- [docs/release/clean-room-2026-12-16.md](release/clean-room-2026-12-16.md) —
  earlier clean-room result on exe `4aeaaaf46111` (headless steps 0-7 and 9 pass;
  step 8 on-screen NOT TESTED).
- [docs/release/BACKLOG.md](release/BACKLOG.md) — open work and closed history.
- [docs/release/CHANGELOG.md](release/CHANGELOG.md) — commit-level changes.
- [docs/release/ROW-OWNERSHIP-CONTRACT.md](release/ROW-OWNERSHIP-CONTRACT.md) —
  the row ownership contract.

## Current technical notes

- [docs/workbench/coverage-ledger-summary.md](workbench/coverage-ledger-summary.md) —
  authoritative per-occurrence coverage summary (schema 2, 2026-12-18), with
  `coverage-ledger.csv`, `coverage-ledger-summary.json`, `coverage-timings.csv` and
  `manifests/README.md`; verified by `tests/coverage/Verify-DqixCoverageLedger.ps1` in CI.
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
- [docs/workbench/v1-acceptance-ledger-2026-12-16-agent4.md](workbench/v1-acceptance-ledger-2026-12-16-agent4.md)
  — per-capability acceptance status with the exe it was proven on and the items
  that still need a GUI look from Jay.
- All Files acceptance and independent QA records (other agents):
  [all-files-acceptance-2026-12-15.md](workbench/all-files-acceptance-2026-12-15.md),
  [extraction-verification-2026-12-15.md](workbench/extraction-verification-2026-12-15.md),
  [hash-comparison-2026-12-15.md](workbench/hash-comparison-2026-12-15.md),
  [gui-acceptance-2026-12-15.md](workbench/gui-acceptance-2026-12-15.md),
  [performance-all-files-2026-12-15.md](workbench/performance-all-files-2026-12-15.md),
  [failed-resources-2026-12-15.md](workbench/failed-resources-2026-12-15.md),
  [v1-independent-qa-2026-12-15.md](workbench/v1-independent-qa-2026-12-15.md),
  [v1-performance-baseline-2026-12-15.md](workbench/v1-performance-baseline-2026-12-15.md),
  [v1-acceptance-followup-2026-12-15-agent4.md](workbench/v1-acceptance-followup-2026-12-15-agent4.md).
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
- Moved historical records in `docs/workbench/`: `DQIX-VIEWER-README.md`, `GITHUB-READINESS.md`,
  `DQIX_ASSET_EXPLORER_MASTER_HANDOFF.md`, `BACKLOG.md`, `CHANGELOG.md`, and the
  `DQIX-*-RESEARCH.md`, `DQIX-*-PLAN.md` and `DQIX-*-INTERFACES.md` files keep older
  dated notes; current release records and the indexes above take precedence.
