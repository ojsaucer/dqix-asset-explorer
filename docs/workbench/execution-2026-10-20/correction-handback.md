# Bounded correction handback

Disposition: **Keep the work; return for corrections. Not candidate-ready.**

This owner-directed assignment order supersedes earlier next-work ordering.
Passing development tests and measurements remain evidence, not acceptance of
the unresolved findings. Another preparation run is not the next step.

## 1. Repair transaction, recovery and concurrency

- Implement durable, fail-closed interrupted-repair detection and explicit
  recovery; use `interrupted-repair-design.md` as design input, not implemented
  behavior. Plan-only paths must remain read-only.
- Serialize competing repair/recovery writers, revalidate dependencies before
  mutation, and refuse stale plans or unexpected target/backup bytes.
- Prove interruption and recovery at each replacement boundary, repeated
  recovery, concurrent apply, and byte-exact refusal/rollback using synthetic
  disposable workspaces. Preserve retained backups outside stage directories.

## 2. Checkpoint validation and adversarial tests

- Bind map rows to an explicit prepared data root in checkpoint producers;
  validate inventory count, distinct identities, hashes and parsed OBG layout.
- Cover full-path and basename `Inputs`, missing/both-missing indexes, tampered
  stage/checkpoint receipts, traversal/rooted/ADS/device/reparse paths, malformed
  layouts, duplicates and cross-wired source hashes.
- Close remaining plan-inventory and CLI-content findings without weakening
  existing file-set/path enforcement.

## 3. Strengthen UX and performance acceptance

- Replace focus-only/positive-height/accessibility-filter assertions with real
  viewport visibility, usable evidence/preview dimensions, and enumeration of
  unnamed actionable controls. Test failure/recovery and citation lifecycle.
- Disposition implicit investigation asset selection and stale viewer error
  behavior. Do not equate a zero-finding harness with human acceptance.
- Label search as debounce-inclusive input latency; bind measurements to a new
  completed search generation and representative result counts. Attribute
  scheduling/GC stalls, keep all maxima and failed runs, verify cache states and
  path isolation, and preserve failure diagnostics. Do not relax budgets or
  discard slow samples to produce a pass.

## 4. Independent technical review and integrated regression

- Obtain independent review of the corrected implementation and adversarial
  tests; resolve or explicitly disposition each finding.
- Rerun compile, integrated acceptance, release/path safety and ROM-free
  readiness on the resulting tree. Keep source/bundle identities and evidence
  provenance explicit; earlier bundle results do not certify later changes.

## 5. Candidate and externally gated acceptance — only afterward

Only after steps 1–4 pass: freeze and hash the candidate, obtain the separately
required fresh-preparation approval, then perform candidate-specific research,
relocation/performance and independent human/DPI acceptance. Missing facilities
remain Blocked/Not tested. This handback grants no preparation or release approval.

Preserve the uncommitted work and pre-existing `DebugCleanRoom.ps1`. No reset,
discard, commit, publication or new preparation is part of this handback.
