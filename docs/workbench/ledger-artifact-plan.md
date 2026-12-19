# Ledger and manifest CI artifact plan

Date: 2026-12-19
Owner: Agent 4 (Reproducibility Cleanup)
Status: Plan only. No ledger or manifest is moved out of Git in this cycle.

## Purpose and scope

The workbench keeps row-level coverage evidence beside the prose that explains it. Some of those
generated CSV and TSV files are now tens of megabytes each and change whenever a validation run is
repeated. This plan describes moving the large row-level files to CI artifacts while keeping the
small human-readable records, contracts, summaries and pins in Git.

Out of scope for this cycle: moving files, editing `.gitlab-ci.yml` (owned by Agent 3), changing
product code, changing test expectations, or rewriting history. This document is the plan that a
later cycle can implement and review.

## Current tracked size (release head `ea59b806`)

Measured with `git ls-tree -r -l HEAD docs/workbench`.

| Tracked file | Bytes | MiB | Proposed first wave |
| --- | ---: | ---: | --- |
| `docs/workbench/coverage-ledger.csv` | 43,234,616 | 41.23 | Move to CI artifact |
| `docs/workbench/manifests/agent2-converted-export-manifest.csv` | 38,691,588 | 36.90 | Move to CI artifact |
| `docs/workbench/manifests/agent2-preview-manifest.csv` | 35,389,248 | 33.75 | Move to CI artifact |
| `docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv` | 25,223,860 | 24.06 | Move to CI artifact |
| `docs/workbench/export-gap-closure-manifest-2026-12-16.tsv` | 2,790,248 | 2.66 | Move to CI artifact |
| `docs/workbench/export-model-full-manifest-2026-12-16.tsv` | 1,906,702 | 1.82 | Move to CI artifact |
| `docs/workbench/export-full-row-manifest-2026-12-16.tsv` | 974,977 | 0.93 | Keep in Git for now |
| `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` | 507,058 | 0.48 | Keep in Git for now |
| `docs/workbench/export-font-full-manifest-2026-12-16.tsv` | 61,674 | 0.06 | Keep in Git |
| `docs/workbench/export-data-table-manifest-2026-12-16.tsv` | 60,302 | 0.06 | Keep in Git |
| `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv` | 37,098 | 0.04 | Keep in Git |
| `docs/workbench/coverage-timings.csv` | 11,454 | 0.01 | Keep in Git |

First wave: six files larger than 1 MiB, total 147,236,262 bytes (140.42 MiB). Moving all twelve
row-level files listed above would remove 148,888,825 bytes (141.99 MiB) from the tracked working
tree; the six smaller files can move in a second wave after the first wave is proven.

Keep in Git: `docs/workbench/manifests/README.md`, `docs/workbench/coverage-ledger-summary.json`,
`docs/workbench/coverage-ledger-summary.md`, the Markdown workbench reports, specs and the small
provenance/summary files. They are read by people and carry the meanings and pins that make the
raw rows interpretable. History still contains older copies of removed files; no history rewrite is
planned, and the measured reduction is for the tracked working tree of new commits, not a claim
about existing clone size.

## Proposed artifact layout

For a commit `<sha>`, the pipeline writes and publishes:

```
artifacts/coverage/<sha>/
  coverage-ledger.csv
  manifests/agent2-converted-export-manifest.csv
  manifests/agent2-preview-manifest.csv
  manifests/agent1-raw-export-manifest.csv
  export-gap-closure-manifest-2026-12-16.tsv
  export-model-full-manifest-2026-12-16.tsv
  artifact-index.json
```

`artifact-index.json` is a small JSON file (kept also as a CI artifact, and optionally copied into
the workbench as a small provenance record) containing each file's logical contract path, source
path in the artifact, byte size, SHA-256, row count and generating commit. The existing pinned
SHA-256 values and row counts in `docs/workbench/manifests/README.md` and
`tests/coverage/Verify-DqixCoverageLedger.ps1` stay authoritative; the index makes the download
checkable before verification runs.

GitLab job outline (to be added later by the CI owner):

1. A generation job rebuilds the row-level artifacts from the pinned inventory and evidence inputs.
2. It computes the SHA-256 and row count of each output and writes `artifact-index.json`; a mismatch
   against the committed pins fails the job before upload.
3. It publishes `artifacts/coverage/<sha>/` with `artifacts:paths` and an explicit `expire_in`
   (recommend 90 days, with a longer retention decision for release tags).
4. A verification job downloads the same artifact, checks `artifact-index.json`, and places or
   passes the files at the contract paths before running the ledger verifier.

`.gitlab-ci.yml` records that a 300 MB single-file exe upload previously failed on this project's
link, while JSON receipts upload. The first-wave payload is 140.42 MiB of CSV/TSV, which normally
compresses, but artifact upload must be measured on the runner before the first wave is enabled. If
GitLab artifact upload fails or is disabled, keep the same layout on the runner host under
`C:\ci\artifacts\coverage\<sha>\` and make the verification job fetch it from there, matching the
existing release-exe handling. The generator must always fail closed if an artifact is missing: a
missing ledger or manifest is never treated as an empty or passing dataset.

## Effect on tests and verification

- ROM-free gate: none of the 144 gate suite scripts directly references the six first-wave paths
  (search of the 144 scripts in the gate list). The gate should continue to pass without downloading
  the artifacts, as long as the small summaries/README and the code that does not read the large
  rows remain available.
- Coverage verification: `tests/coverage/Verify-DqixCoverageLedger.ps1` currently defaults to
  `docs/workbench/coverage-ledger.csv`, `docs/workbench/coverage-ledger-summary.json` and
  `docs/workbench/coverage-ledger-summary.md`, and asserts the canonical manifest paths and pinned
  SHA-256 values. A follow-up change must let it take an artifact root or use the CI checkout mount,
  keep the canonical logical path names and hashes in the summary checks, and fail closed when the
  downloaded files are absent or hash-mismatched.
- Ledger generation: `ci/Build-DqixCoverageLedger.ps1` already accepts explicit `-LedgerPath`,
  `-SummaryPath`, `-SummaryMarkdownPath`, `-TimingsCsvPath`, `-Agent1RawExportManifestPath`,
  `-Agent2PreviewManifestPath` and `-Agent2ConvertedExportManifestPath`. The CI job should pass
  artifact paths explicitly or materialize the artifact tree at the contract paths inside the job
  workspace; local developers can obtain the same tree by downloading the CI artifact.
- Agent 2 manifest generation: `tests/agent2/Build-DqixAgent2Manifests.ps1` defaults `-OutDir` to
  `docs\workbench\manifests`; the CI job should pass `-OutDir` into the artifact directory. The
  canonical path contract in `docs/workbench/manifests/README.md` then describes both the artifact
  logical path and the CI mount convention rather than a committed file.
- Small records kept in Git: `coverage-ledger-summary.json`, `coverage-ledger-summary.md` and
  `manifests/README.md` remain the auditable pins and definitions. If a summary references a moved
  ledger, its path field should say the artifact logical path and its SHA-256 should equal the
  artifact index and existing verifier pins.

## Migration steps (future cycle, not now)

1. Record current sizes, SHA-256 values and row counts; confirm them against
   `tests/coverage/Verify-DqixCoverageLedger.ps1` and `docs/workbench/manifests/README.md`.
2. Add the generation job, `artifact-index.json`, upload/retention and a verification job that
   downloads the artifact into a fresh workspace.
3. Run the ledger verifier against the downloaded artifact and confirm every hash and row count.
4. In a separate reviewed commit, `git rm --cached` the first-wave files (and add their paths to the
   appropriate ignore rules if local generation should not dirty the tree). Keep the small pins and
   summaries tracked.
5. Update default paths or add artifact-root parameters in the ledger verifier and README; run the
   full ROM-free gate and the ledger verification in CI.
6. Measure clone/checkout size and artifact upload size, then decide whether to move the six smaller
   row-level files in a second wave.

Rollback: restore the files from the previous commit (`git restore --source <parent> -- <path>`) or
from the downloaded artifact, then revert the path/README/CI changes together. No force-push or
history rewrite is required at any step.

## Open questions for the CI owner

- Confirm GitLab artifact retention and whether release tags need a longer or separate retention.
- Confirm artifact upload succeeds for the first-wave payload or approve the runner-host artifact
  fallback under `C:\ci\artifacts`.
- Decide whether `export-full-row-manifest-2026-12-16.tsv` (0.93 MiB) stays in Git or joins the second
  wave.
- Decide whether a small `docs/workbench/coverage-artifact-index.json` is committed for offline
  readers or kept only as a CI artifact.
