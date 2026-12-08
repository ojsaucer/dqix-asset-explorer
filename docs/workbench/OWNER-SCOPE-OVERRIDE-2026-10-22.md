# Owner scope override — 2026-10-22

**Owner decision:** Release scope is changed from "proven game-color contexts required"
to "candidate-only palettes acceptable for v1." This overrides the 2026-10-22 decision
recorded in `RELEASE-GATES-2026-10-22.md` ("Owner requires proven game-color contexts;
candidate-only v1 rejected").

## Consequences
- The 21 palette contexts remain **candidate-only**; no status promotion occurs.
- Palette proof is no longer a release blocker.
- `RuntimeObserved` remains false; candidate warnings are retained in UI/exports.
- Performance, clean-room, and ROM-free suite results for the current candidate bundle
  (`rf-56097d91`, manifest `82F61FD7F175C450A3EF09EAB5231BEAD9AA33D292D0110ED3FD6FB2B7548C96`)
  remain valid.

## Still required before release
1. Owner hands-on UI/keyboard/animation/resize/research/cancel-close review (Pass/Fail/Skipped).
2. Real Windows 150% / 200% DPI review.
3. Final owner release approval before tag/upload/publish.