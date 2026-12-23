# Asset coverage: animation sampling implementation

Implementation receipt (2026-10-23). This change adds
`DqixPlayerAnimationSampler.cs` and its focused test, plus routes model GIF
export through normalized clip time. It does not change decoders, ROM inputs,
archives, or extracted assets.

## What is exercised

The acceptance script compiles and uses the existing:

- `DqixPlayerAnimationCapture.cs` request/result validator;
- `DqixAnimatedExport.ExportGif` and its `AnimatedRecipe` contract; and
- `DqixPreviewTiming.cs`/shared preview compilation surface.

The sampler maps an inclusive normalized range to clip seconds, rejects invalid
ranges, disposes every rendered bitmap, and records canonical ARGB SHA-256
hashes. `DqixModelPreview` uses this normalized path for GIF frame timing.

Its frame factory is deterministic synthetic plumbing: an integer-only colour
function creates 8x6 bitmaps from a frame index. The test repeats frame hashes,
checks that distinct indices differ, validates normalized-time boundaries and
rejections, and validates a synthetic request/result pair. These checks prove
the plumbing only; synthetic pixels are not game animation evidence.

## GIF acceptance

The test exports four synthetic frames with explicit delays `3, 7, 11, 13`
centiseconds. It decodes the result and checks frame count and dimensions,
reads the GIF graphic-control extensions, checks the verified sidecar/marker
behavior, and confirms returned bitmaps are unusable after the exporter
completes. On the current `System.Drawing` encoder, later per-frame property
items can be emitted with zero delay even though the first delay is retained;
the test records that boundary rather than falsely claiming variable-duration
GIF support. A failure-path fixture confirms that frame 0 and the current
returned frame are disposed and that `INCOMPLETE.txt` remains when the export
fails.

## Runtime-trace boundary

The script invokes the existing `Test-DqixRuntimeAnimationEvidence.ps1` against
`ddebugging/dqix-equipment-trace.log`. Its result is reported separately as
`passed-with-pending-sampling`: queueing, named selection, create/add/apply
pipeline events are trace-backed, but the trace does **not** prove compatible
pose application, normalized-time samples, deterministic rendered frame
hashes, or game-time assignment. The acceptance result therefore uses
`passed-with-explicit-synthetic-boundary`, not a game-animation promotion. The
new sampler test proves deterministic normalized mapping and repeated frame
hashes with a synthetic renderer; it does not promote skeleton compatibility.

## Run

```powershell
pwsh -File .\scripts\Test-DqixAnimationSamplingAcceptance.ps1
```

Use `-TracePath` to point at an equivalent read-only runtime trace. A missing
trace is a failure rather than an implicit claim that synthetic tests cover the
game.
