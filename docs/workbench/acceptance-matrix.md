# Acceptance matrix (Wave 4 Q1)

Status: partially verified, 2026-10-19. G1 and the packaged-startup part of G0 are
evidenced; G2–G4 are not. This file records what passed, not an acceptance claim.

## Gates

- **G0 — reviewed; partially verified.** Audit reports reviewed; scope/budget decisions
  recorded. Manual usability record now exists but has open defects
  (`docs/workbench/manual-verification-checklist.md`).
- **G1 — PASS.** Contracts + diagnostics tests pass inside the 21/21 workbench gate;
  controlled startup failure shows stage/cause/log path (23 startup checks).
- **G2 — PARTIAL.** P1/I1/A1 suites pass synthetically. A synthetic root move preserves
  research/cache/diagnostics (`Test-DqixRelocationSimulation.ps1`, 26 checks). Reconnect
  and second-instance/crash/disk-full cases are not demonstrated. I1 has 0 resolved
  symbols (pin/mangled-name mismatch, see R06).
- **G3 — NOT RUN.** No real-ROM evidence chain and no second-person import/review run.
- **G4 — NOT MET.** Release acceptance is incomplete while gates 3–6 are open.

## Test cases (synthetic + clean-room)

- Portable root creation on NTFS: exercised. **exFAT: not tested.**
- Spaces/non-ASCII paths: exercised (`Test-DqixExternalPathBundle.ps1`).
- Drive letter change: not tested.
- Read-only folder, low disk, missing dependency, corrupt cache, cancellation, interrupted
  migration: missing-dependency is exercised; the rest are not.
- Multiple ROMs: discovery ambiguity is rejected (`Test-DqixReleaseSafety.ps1`); a real
  multi-ROM switch is not exercised.
- Disconnected sources reconnect: not implemented.
- Startup failure Code 1 shows stage/cause/log path: PASS (synthetic packaged failure).
- Theme/high-DPI/keyboard: manual record captured. Nav text clipping at 150%/200% and the
  missing Alt accelerators were fixed in source on 2026-10-19 and await owner re-verify.
  Still open: dark theme on the scene/area viewer; preview/library render artifact.
- Numeric performance budgets: warm-cache baseline only; no agreed budgets.
- Release bundle contains no game data/private receipts/test outputs: source-only bundle
  verified; full binary bundle not audited.

## Automated workbench tests

`Test-DqixWorkbenchAcceptance.ps1` → **21/21 PASS** (includes contract tests and all
`Test-Dqix*.ps1`; the opt-in `Test-DqixMonsterNamingWorkflow.ps1` requires
`-CheckpointPath` and is not part of the runner). Supporting evidence recorded at the
research-integration checkpoint: `CompileAll2.ps1` compile ok; `Test-DqixPortableStartup.ps1`
23 checks with `PreparationStarted=False`; `Test-DqixReleaseSafety.ps1` 99 checks.
`Test-DqixPackagedStartup.ps1` closure verified after the flat-manifest fix.

Release flatness: the bundle is intentionally directory-free. The reviewed monster-pilot
manifest ships as top-level `dqix-monster-naming-pilot-sources.json`; the release verifier
and `Test-DqixExternalPathBundle.ps1` reject nested paths and extra directories.
