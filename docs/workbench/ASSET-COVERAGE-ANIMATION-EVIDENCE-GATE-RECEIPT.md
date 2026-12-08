# Animation evidence gate receipt

Date: 2026-10-23. Result: **blocked at native compatibility/sampling**.

## Proven

- `chara_pd.gp2` SHA-256:
  `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`.
- `md0201m.bcfg` SHA-256:
  `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c`.
- `md0201m.nsbca` SHA-256:
  `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a`.
- BCFG records include `stand` and `stand_cm`; runtime selects `stand` and
  `run` in the captured session.
- Runtime animation create, add, apply, named-select, and indexed-select
  return evidence is successful (`0x00000001`).
- Viewer-side normalized sampling, deterministic synthetic frame hashes, GIF
  disposal, and repeatability contracts pass.

## Not proven

- The exact base model identity associated with the loaded `md0201m` package.
- Native skeleton/joint-order compatibility between the base model and NSBCA.
- Normalized-time runtime pose samples for `stand` or `run`.
- Deterministic frame hashes from actual game poses.
- GIF repeatability from actual game animation frames.

Therefore `stand` and `run` remain runtime-associated candidates. The viewer
sampler is plumbing evidence, not native animation compatibility evidence.
