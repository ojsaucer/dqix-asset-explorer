# Asset coverage: animation sampling verification

Research-only receipt (2026-10-23). This document changes no code, ROM, archive,
or extracted asset. “Proven” means directly supported by the cited trace/source;
“candidate” is a reproducible association without complete compatibility proof;
“blocked” means the missing observation must not be guessed.

## Evidence baseline

### Runtime trace

`ddebugging/dqix-equipment-trace.log` is read-only output from the hooks declared
in `ddebugging/dqix-equipment-trace.lua`. The captured cold-start player batch
queued `data/pack_lv5/chara_pd.gp2/md0201m.nsbca` and `md0201m.bcfg` (the
associated batch is also recorded in
`docs/workbench/ASSET-COVERAGE-PLAYER-ANIMATION-INVENTORY.md:111-125`).

- BCFG names decoded from the 96-byte member: `stand`, `stand_cm`.
- `md0201m.bcfg` SHA-256:
  `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c`.
- `md0201m.nsbca` SHA-256:
  `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a`.
- Archive SHA-256:
  `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`.
- Named selection is observed for `stand` (for example trace lines
  12933383 and 12933511-12933512, flags `0x10`) and `run` (lines 14179167
  and 14218019, flags `0x10`). `stand_cm` was not selected in this run.
- The trace observes `ANIMATION_CREATE`, `ANIMATION_ADD`, and
  `ANIMATION_APPLY` hooks (for example lines 10667436-10667437,
  10616649-10616652, and 10616648). These prove execution of the pipeline,
  not a successful return value or pose identity.
- No `ANIMATION_TIME`/normalized-time setter event was captured. No selected
  BCFG ordinal, target skeleton ID, posed joint matrix, or frame hash was
  captured.

### Existing contracts and APIs

`DqixPlayerAnimationCapture.cs` already requires archive/member hashes, clip
name/index, source and target skeleton IDs, compatible skeletons, a normalized
range in `[0,1]`, one SHA-256 per requested frame, and matching GIF frame count.
Its stable failure vocabulary includes `invalid-normalized-time-range`,
`invalid-deterministic-frame-hash`, `frame-hash-count-mismatch`, and
`gif-frame-count-mismatch`.

The decomp/API evidence (`ASSET-COVERAGE-PLAYER-ANIMATION-INVENTORY.md:68-84`)
proves selection by name and BCFG ordinal plus `SetNormalizedAnimationTime`;
it does not prove that BCFG ordinal N is NSBCA ordinal N. The existing preview
contract requires deterministic `CaptureFrame()` for identical configuration
and accepted-part order.

`DqixAnimatedExport.ExportGif` accepts a bounded recipe and fresh bitmap factory,
disposes each returned bitmap, writes centisecond delays, sidecar and verification
JSON, and attempts an infinite-loop Netscape extension. The model caller uses
deterministic `i/fps` timestamps, reuses the camera, and restores prior pose/play
state. GIF disposal of caller-owned resources and disposal during cancellation
are not yet evidence-backed tests.

## Status

| Area | Status | Boundary |
|---|---|---|
| `md0201m` package identity and hashes | **Proven** | Exact archive/member hashes retained. |
| Runtime named selection `stand`/`run` | **Proven** | Selection calls observed; record ordinal/result not captured. |
| BCFG `stand_cm` availability | **Candidate** | Parsed/name-bound, not selected or applied in trace. |
| Create/add/apply execution | **Proven pipeline; candidate result** | Calls observed; success, skeleton, and return/error state unknown. |
| NSBCA-to-player skeleton compatibility | **Blocked** | Need exact base model, joints/order/targets, and successful create against `pModel_`. |
| Normalized-time pose samples | **Blocked** | No setter trace, matrices, or repeatability receipt. |
| Deterministic rendered frame hashes | **Blocked** | Contract exists; no real hash-bound capture exists. |
| GIF encoding/sidecar/infinite loop attempt | **Proven API** | Actual artifact metadata and disposal behavior remain untested here. |

## Exact remaining tests

Run read-only, one fixture at a time, using the archive and two member hashes
above. Preserve GP2 member index/offset, model hash, selected name *and* ordinal,
BCFG start/end/frame rate, skeleton IDs, rejection reasons, and tool/build hashes.
Do not promote same stem, visual similarity, or converter output to compatibility.

### T1 — selection and compatibility receipt

1. Load the explicitly traced player base NSBMD, `md0201m.bcfg`, and
   `md0201m.nsbca`; reject if the base model cannot be identified exactly.
2. Compare joint count/order/raw names, parent hierarchy, bind/inverse-bind
   transforms, every NSBCA target, and frame bounds.
3. Record `CreateData(pModel_)` result and every `AddAnimation`/`ApplyAnimations`
   rejection. Select `stand` by name, then its returned BCFG ordinal; select the
   same ordinal directly and require identical record name/source identity.
4. Repeat for `run` only if that record exists in the same package. A passing
   trace must include selected record, ordinal, source hash, skeleton IDs, and
   successful pose application. Otherwise status is `candidate` or `blocked`.

### T2 — normalized-time sampling

After T1 passes, call `SetNormalizedAnimationTime` independently at exactly
`0.0, 0.25, 0.5, 0.75, 0.999, 1.0`; also test `-epsilon` and `1+epsilon` and
record clamp versus rejection. For each accepted point record effective source
time, BCFG start/end/rate, all finite posed joint matrices, and a render from a
fixed camera/model size. Repeat the full six-point sequence twice from a reset
state. Pass only if all accepted points apply without target rejection, the two
matrix/render sequences match byte-for-byte, and `0`/`1` are stable endpoints.

### T3 — deterministic frame hashes

For every T2 point, hash the canonical captured bitmap bytes (fixed pixel format,
dimensions, stride normalization, and no metadata) with SHA-256. Run two fresh
captures and one cache-hit capture; require identical ordered six-hash arrays.
Record the hashes in `DeterministicFrameSHA256` and validate with
`DqixPlayerAnimationCaptureValidator.ValidateResult`. A changed hash, count, or
source/member identity is a failure, not a visual-review exception. Also prove
that repeated rest-pose capture is unchanged and that a known moved sample
differs when the clip has motion.

### T4 — GIF disposal and artifact verification

Using only a T2/T3-passing fixture, call `DqixAnimatedExport.ExportGif` with 12
frames at 12 FPS, normalized times `i/11`, fixed dimensions, and fresh bitmaps.
Assert: factory called once per index; each bitmap is disposed exactly once;
export failure disposes frame 0 and the currently returned frame; cancellation
or exception leaves no live bitmap/stream; the output retains `INCOMPLETE.txt`
on failure and removes it on success. Decode the finished GIF and assert 12
frames, dimensions, uniform 8-centisecond delays (or the explicitly supplied
delay list), loop extension count 0, frame-0/frame-11 pixel hashes equal T2
normalized 0/1 hashes, sidecar source hashes, verification status, and GIF
SHA-256. Repeat export and require stable per-frame hashes; the whole GIF file
hash may differ only if encoder metadata is nondeterministic and must then be
labelled accordingly.

## Promotion rule

`proven-compatible-preview` requires T1–T4, exact source hashes, both selection
paths, all normalized samples, deterministic frame hashes, and GIF disposal /
artifact checks. Until then, `md0201m` is a **runtime-associated candidate**:
selection and pipeline execution are proven, while pose compatibility, sampling,
determinism, and disposal remain **blocked**.
