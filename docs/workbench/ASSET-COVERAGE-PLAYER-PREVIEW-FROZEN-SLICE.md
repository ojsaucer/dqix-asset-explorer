# Frozen Player Preview slice

Date: 2026-10-23. This is the current integrated boundary; it is **not** a
claim of complete equipment preview.

## Proven in this slice

- Synthetic Player Preview contracts pass: explicit selection, fail-closed
  unknown rows, camera bounds, PNG/GIF gating, cancellation, disposal, and
  stale-result rules.
- The prepared inventory loads 5,938 rows. Controlled in-memory promotion is
  limited to exact Rusty Sword/Rusty Shield runtime hashes.
- Rusty Sword resolves from `p_w024.nsbmd`, member SHA-256
  `d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c`, and
  renders individually from the hash-bound DAE/PNG sample.
- Rusty Shield resolves from `p_s009.nsbmd`, member SHA-256
  `0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6`, and
  is a controlled individually renderable rigid sample.
- Runtime evidence proves the controlled weapon/shield roles: sword object 28
  and shield object 29, with direct model-load and draw evidence.

## Explicitly not promoted

- This surface is not called a complete equipment preview or character creator.
- No complete body/weapon/shield assembly is claimed.
- No compatible target skeleton, attachment bone/name, or attachment transform
  has been proven for the sword/shield pair.
- `stand` and `run` remain runtime-associated animation candidates; normalized
  game-pose samples and skeleton-compatible animation application remain open.
- Unknown/candidate inventory rows remain retained and fail closed.

## Current acceptance

`Test-DqixAssetCoverageAcceptance.ps1`: 25/25 passing. The real render test
proves an individually resolved textured Rusty Sword sample, not a complete
assembled player.
