# DQIX GPU rendering slice 3 (Agent 2, 2026-12-29)

Status: implemented and measured on Windows; slice 3 worktree on branch
`work/agent2-gpu-rendering-2026-12-29` (slice 2 accepted commit `de52540`; slice 3 checkpoint
commit `3306eda`). Companion docs: `rendering-contract-2026-12-29.md`,
`agent1-geometry-texture-contract-2026-12-29.md`,
`rendering-gpu-slice2-2026-12-29.md`, `dashboard/performance.json` (slice 2 data),
`dashboard/agent-2.json`.

Evidence is in `C:/Users/johnn/AppData/Local/Temp/agent2-gpu-20261229/` and contains
ROM-derived PNGs/scenes, so it is **not committed**: `slice3-probe4/` (focused baseline
`complex-textured-model` 256x192 after the fix), `final-256-v2/` and
`final-real-model-877x195-v2/` (slice 2 before numbers), `slice3-playback-*-run*.json`
(1920x1080 playback), `fallback-viewport` check log. No gate, exe build or CI run was run.

## 1. Blended-part parity (GPU backend only)

Root causes found and fixed in the GPU backend / adapter:

1. **Pose texture upload clobbered a part texture.** `UploadPose` switched back to texture unit
   0 and then called `glTexImage2D`, replacing the last bound part texture with pose floats.
   It now uploads while unit 1 (bone texture) is bound. This was the dominant colour/shape
   error; software was never changed.
2. **Material and alpha state were not mirrored.** The shader now applies BMA0 material tint,
   ambient/emission/specular, native 5-bit opacity scaling and integer alpha rules in the same
   order and integer math as `DqixModelRasterizer`; the adapter classifies alpha by the preview
   rule (drawable `NativeAlpha==0` hidden, `NativeAlpha` 1..30 with evidence scales alpha and
   blends, `HasAlpha` blends), not the export-only `DqixExportMaterialAlpha.Classify`.
3. **Blend order was per part, not global.** Blended triangles from all parts are now sorted
   globally far-to-near by average view-space Z with part/triangle tie-breaks (matching software
   `AlphaDepthOrder`) and drawn in part runs; opaque parts stay depth-tested. Frame alpha is
   forced opaque (255) like software.
4. **Five native skin influences.** Slice 2 exported top four renormalised; slice 3 exports all
   five (loader-normalised), and the backend accepts 4- or 5-influence arrays and skins all
   five in the vertex shader.

Same parity check (software final frame vs GPU frame, 120 model frames, 256x192,
`complex-textured-model`), before vs after:

| Metric | Slice 2 before | Slice 3 after |
| --- | ---: | ---: |
| Exact pixel fraction | 0.85118 | **0.90456** |
| Differing pixels | 7,315 | **4,691** |
| Mean absolute channel diff | 5.0149 | **0.9798** |
| Software / GPU non-background pixels | 7,318 / ~7,192 | 7,318 / 7,192 |

At 877x195 (model surface in the real window), the same check improves from slice 2
0.95586 / 7,548 differing px / mean diff 0.9854 to slice 3 **0.9968 / 547 differing px /
mean diff 0.0461** (same background fraction 0.9559 on both sides; focused run
`slice3-probe877`).

**What the residue is, plainly:** the remaining 4,691 pixels are not a layering or material
error. The sphere centre pixel matches software RGB exactly. 126 silhouette pixels differ
because GPU float32 skinning/rasterisation covers a slightly different edge than the software
double-precision rasteriser, and 4,565 overlapping pixels differ by small amounts: mostly ±1-9
per channel from fixed-function 8-bit blend rounding, plus 1-pixel nearest-texel boundary
flips on the 578x578 texture from float32 UV interpolation (the pattern specks shift by at most
one texel). The software path uses its own double-precision rasteriser, so GPU parity is a
measured approximation, not a bit-exact copy claim.

## 2. GPU blank-model fallbacks

The OpenGL backend now mirrors the software `RenderChain`: normal → native opacity off (only
when native opacity was used) → ignore alpha (when opted in) → two-sided repeats in the same
order, each retry only when the frame stays background-only. The backend reports
`HasVisibleGeometry`, `UsedIgnoreAlphaFallback`, `UsedNativeOpacityDisabledFallback`,
`UsedTwoSidedFallback`, `UsedTurnedYawFallback`, `RenderAttempts`.

The viewport (`DqixGpuViewport`) owns the two preview fallbacks:

- **First-clip pose (collapsed rest):** the preview sets `restFallbackClipTime`; the GPU
  viewport receives it and renders clip 0 at that time through GPU skeletal skinning instead
  of the blank rest pose. The blank GPU frame is returned as a GPU frame (not a software
  fallback), so `ApplyBlankRestFallbacks` continues on the GPU.
- **Turned-yaw edge-on camera:** the preview's `ApplyBlankRestFallbacks` detects the edge-on
  outline, sets yaw to the fallback yaw and re-enters the GPU path; the GPU renders the turned
  view.
- **Ignore-alpha / two-sided / native-opacity retries:** passed to the backend as
  `RenderFrameOptions` flags; active clips suppress ignore-alpha exactly like `RenderCurrent`.

Verified GPU fallback result (256x192, scene exported by the benchmark, fallback flags on):
`known-problematic-edge-on-plane` was blank background only in slice 2 (0.89211, 5,303 px
different); with the GPU turned-yaw fallback it returns a visible frame (5 attempts,
`usedTurnedYawFallback=true`) with 6 differing pixels, exact fraction **0.99988**, mean diff
0.0018.

End-to-end viewport check (`check-fallback-viewport.ps1`, real host preview, same two
models on software and on `DQIX_RENDER_BACKEND=opengl`):

| Model | Software preview | GPU preview |
| --- | --- | --- |
| edge-on plane (`M09M00DD`) | rest blank -> `turnedFallbackYaw=0` (fallback yaw), visible, 2 triangles | **renders on GPU**: `turnedFallbackYaw=0`, visible, 2 triangles, GpuStatus `opengl: ...` |
| collapsed rest (`ev145000000`) | rest blank -> `restFallbackClipTime=0.1166667`, visible, 8 triangles | **renders on GPU**: `restFallbackClipTime=0.1166667`, visible, 8 triangles, GpuStatus `opengl: ... (CPU material evaluation + incremental scene update; skeletal skinning on GPU)` |

A first pass of this check exposed a real GPU-only gap: GPU rest rendering skinned the
bind positions, so the collapsed rest shape looked visible and the preview never entered the
first-clip fallback. The fix (in `DqixGpuViewport` only) builds the no-clip rest scene from
raw `part.Positions` exactly like software and reuses the skinned scene for active clips and
for the first-clip fallback time. The check was rerun after the fix: both fallback models now
take the same preview fallback on GPU and render there with no software fallback;
`DqixModelPreview` compile (0 errors) and bench build (0 errors) pass.

Cases that still use the software fallback: only hard failures (OpenGL context/shader/scene
creation or update exception, or a host without the OpenGL library). A blank GPU frame is no
longer a software fallback; for a model that software also draws blank (for example no
geometry) the GPU returns the blank frame. The benchmark probe's raw frame export does not
apply the preview's first-clip pose fallback; that fallback lives in the viewport.

## 3. Material/pattern animation on the GPU path

CPU evaluation of BTA0/BMA0/BTP0 remains (`DqixModelSkin.ApplyMaterialAnimation`), but the
per-frame re-export/re-upload was replaced with in-place scene updates through the new
`IRenderSceneUpdateBackend.UpdateScene`:

- Only changed materials, changed/added pattern textures and changed per-vertex UVs are sent.
  Vertex/index buffers stay on the GPU and are only rewritten (dynamic draw) when UVs change;
  unchanged textures stay uploaded. Managed scratch buffers are reused and GPU material
  objects are updated in place (no per-frame material allocations).
- Viewport `GpuStatus` reports `(CPU material evaluation + incremental scene update; skeletal
  skinning on GPU)`.

1920x1080 window result (`z077a_i1`, clip `777_i`, 6 s per run, 3 runs per backend, off-screen
window forced to 1920x1080 with `SetWindowPos` + `SWP_NOSENDCHANGING` because Windows clamps
normal windows to the 1280x720 desktop; window 1920x1080, client 1904x1041, model surface
1336x350):

| Case | Runs FPS | Median FPS (min-max, spread) | Frame median ms | Frame p95 ms | Frame p99 ms | Render work mean ms | CPU load during (min-max) |
| --- | --- | --- | --- | --- | --- | --- | --- |
| OpenGL | 58.36 / 53.72 / 55.40 | **55.40** (53.72-58.36, 4.64) | 16.834 (16.757-16.854) | 28.385 (27.773-28.863) | 33.680 (30.066-36.528) | 5.447 (5.094-5.704) | 48.4% (37.3-55.2%) |
| Software | 59.49 / 59.10 / 59.42 | **59.42** (59.10-59.49, 0.39) | 16.674 (16.665-16.693) | 25.598 (25.567-26.250) | 29.130 (29.120-31.243) | 2.782 (2.728-2.945) | 49.4% (44.6-55.7%) |

CPU load before/after the GPU runs was 20/28%, 69/28%, 34/59% for runs 1/2/3; the
reporting script records free physical memory before and after as well. Run 2 (53.72 FPS)
ran at the highest during-load (55.2%); run 3 (55.40 FPS) at the lowest (37.3%); no run was
discarded. Values are medians with min-max and spread; every run had
`wraps=2`, `repeatedTimes=0`, 326-344 GPU frames and 347-351 software frames in about 5.9 s.

Plain statement: **the GPU path is still under 60 FPS** - 3-run median **55.40 FPS**
(53.72-58.36) at the 1920x1080 window / 1336x350 surface, versus software median 59.42 FPS
(59.10-59.49). Incremental update keeps GPU render work at 5.45 ms mean, but frame p95 is
28.4 ms (dropped frames), so the display-paced loop lands at 53.7-58.4 FPS. Both backends
are under 60 on this 9-part texture-animated model at this surface; the software path was
already fast (2.78 ms work) and the GPU path is 4.0 FPS behind it in this case.

## 4. Clean 1920x1080 measurement protocol

- Each case was run 3 times as separate invocations (fresh viewer, same model, clip, 6 s).
- The playback script records window/client/surface sizes, CPU load before/during/after
  (`Win32_Processor LoadPercentage` and a 1 s `Processor\% Processor Time` sample during the
  run), and free physical memory before/after.
- No run was discarded; any anomalous run is named in the table below with its reason.
- Machine: reference PC `JAY`, Intel Core i7-9750H, 15.84 GB RAM, NVIDIA GeForce RTX 2060
  (OpenGL 4.6.0 NVIDIA 591.59), Windows NT 10.0.26300, primary desktop 1280x720.

## 5. Agent 1 contract fields (additive only)

Names added to `src/DqixRendering/RenderContract.cs` (defaults mean "not provided"; old
scenes and consumers still work; `.dqixscene` carries them in a trailing `DXS2` extension block
parsed only when bytes remain):

- `RenderScene`: `DeclaredBounds`, `UpScale`, `NativeVersion`, `NativeVertexCount`,
  `NativePolygonCount`, `NativeQuadCount`, `HasEmbeddedTextures`, `SiblingTexture`,
  `PaletteNames`, `Palettes`, `TexelBlock`, `PaletteBound`, `PaletteConflict`, `Provenance`.
- `RenderPart`: `NativeDrawOrdinal`, `NativeShapeIndex`, `NativeNodeIndex`,
  `NativeMaterialIndex`, `NativeDrawOrdinals`, `NativeShapeIndices`, `NativeNodeIndices`.
- `RenderMaterial`: `DiffuseAmbient`, `SpecularEmission`, `PolygonAttr`, `TextureParameters`,
  `TextureMask`, `PaletteName`, `PaletteBase`; plus evaluated material fields `ApplyMaterial`,
  `MaterialR/G/B`, `ApplyAmbient`, `AmbientR/G/B`, `EmissionR/G/B`, `SpecularR/G/B`,
  `NativeAlpha`, `ApplyNativeOpacity`, `IntrinsicAlphaMode`.
- `RenderTexture`: `Format`, `Parameters`, `OriginalWidth`, `OriginalHeight`, `PaletteIndex`,
  `PaletteCount`, `Bank`, `Provenance`.
- `RenderFrameOptions` / `RenderFrameResult` fallback fields and
  `IRenderSceneUpdateBackend.UpdateScene`.

Both the benchmark adapter and the viewport `BuildScene` fill these fields. Contract doc:
`rendering-contract-2026-12-29.md`; Agent 1 hand-off:
`agent1-geometry-texture-contract-2026-12-29.md`.

## Defects and limits

- Three-run playback numbers in section 3 were measured before the rest-view-only
  `DqixGpuViewport` fix (the initial rest scene draw). Active-clip rendering and `UpdateScene`
  are unchanged by that fix. A post-fix GPU confirmation measured 58.51 FPS, 16.573 ms frame
  median, 27.166 ms p95, and 48.1% CPU load (`slice3-playback-gpu-postfix.json`); the three-run
  result remains under 60 FPS.
- The `-Runs 3` convenience loop in `Measure-DqixPlayback.ps1` failed on run 2 because clip
  selection disappeared after the first WinForms message loop. The reported three-run results
  came from six separate fresh-viewer invocations (`*-run1.json` through `*-run3.json`), with
  no discarded runs.
- The GPU path still loses to software by about 4 FPS on this large-surface
texture-animated model (GPU median 55.40 vs software 59.42 FPS at 1920x1080 window).
- Parity residue is expected rasterisation/rounding difference, not bit-exactness (see
  section 1). The benchmark probe's raw frame export does not apply the preview's first-clip
  pose fallback; that path is covered by the end-to-end viewport check above.
- EGL/Linux is still design-only and unexecuted; no gate, exe build or CI was run.
- Slice 2's smaller-surface 877x195 playback baseline (software 41.68 vs OpenGL 43.16 FPS)
  is not directly comparable to the 1920x1080 / 1336x350 surface measured here.

## Reproduce

```
dotnet build tools\DqixRenderBench\DqixRenderBench.csproj -c Release
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixRenderingBaseline.ps1 -Category complex-textured-model -SkipMaps -EvidenceDirectory <dir> -Width 256 -Height 192
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixPlayback.ps1 -ModelPattern 'z077a_i1' -Seconds 6 -WindowWidth 1920 -WindowHeight 1080 -OutJson <sw.json>
DQIX_RENDER_BACKEND=opengl powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixPlayback.ps1 -ModelPattern 'z077a_i1' -Seconds 6 -WindowWidth 1920 -WindowHeight 1080 -OutJson <gl.json>
```

## 6. Playback follow-up on release `c1159e9`

The previous accepted three-run comparison remains the cleanest controlled baseline: GPU
55.40 FPS median (53.72-58.36, 4.64 FPS range) versus software 59.42 FPS
(59.10-59.49, 0.39 FPS range). This follow-up used the same `z077a_i1` model, `777_i`
clip, six-second sample, 1920x1080 off-screen window and 1332x343 model surface. It did
not produce a clean post-change comparison because system CPU load was high throughout:

| Post-change sample | FPS | Frame interval median / p95 / p99 / max | Stdev | Render work mean | CPU during | Disposition |
| --- | ---: | --- | ---: | ---: | ---: | --- |
| Software warm cache | 48.08 | 16.932 / 36.698 / 93.178 / 219.079 ms | 17.509 ms | 6.268 ms | 83.6% | Load-contaminated |
| OpenGL warm cache | 48.39 | 17.494 / 36.077 / 64.189 / 113.081 ms | 11.266 ms | 9.203 ms | 71.9% | Load-contaminated |

Both post-change samples are around 11 FPS below the previous clean samples and are not
used to claim a backend delta. The GPU run was only 0.31 FPS above that software run, but
the CPU load differs and both were heavily loaded; the old clean comparison still shows a
4.02 FPS GPU deficit. The frame-time spread in these loaded runs is not representative of
normal viewing, so visibility of the post-change delta cannot be judged from them. On the
clean baseline the GPU deficit was about 6.8% of the software rate; that can show as an
occasional missed display interval on this texture-animated model, but the prior run did
not establish that a viewer would reliably notice it.

The identified synchronization overhead was an explicit `glFinish()` immediately before
`glReadPixels()`. `glReadPixels()` is already synchronous for this context/framebuffer, so
the extra full-pipeline drain was redundant. The OpenGL backend now proceeds directly to
readback. This is a GPU-only change; software rendering is untouched and the readback,
pixel format, and visual output path are unchanged. The post-change measurements above do
not demonstrate a performance gain under the observed load. No change was made to texture
binding, swap/vsync, or readback format because the evidence did not isolate those as a
small safe improvement.

### First-frame model load timing

The harness measures from selecting the model context until the decoded `CurrentResult`
is ready (`ModelLoadToResultMs`), and from that selection through the first presented
model frame (`LoadToFirstPresentedFrameMs`). These include viewer-side lookup, cache I/O or
decode, scene creation, and dispatch/presentation; they exclude application startup and
checkpoint loading. A warm hit still includes lookup, deserialization, UI dispatch, and
first-frame presentation.

| Backend | Cold cache: result ready / first presented | Warm cache: result ready / first presented |
| --- | ---: | ---: |
| Software | 4118.548 / 4557.826 ms | 3327.282 / 3844.135 ms |
| OpenGL | 6501.707 / 7185.035 ms | 6107.815 / 6633.614 ms |

All four load probes were under substantial or variable machine load (cold GPU 86.1%,
cold software 62.9%, warm software 83.6%, warm GPU 71.9% CPU during sample). Treat these
as observed end-to-end timings on this machine, not intrinsic decoder costs. Warm OpenGL
result readiness took 6.108 s versus 3.327 s for software, a 2.781 s difference in these
loaded probes. No separate load-time optimization was attempted.

## 7. First-frame phase breakdown and load-gated playback follow-up

The playback probe now records phase timings at model presentation and refuses an FPS sample
unless one of five CPU checks is below 25%. The same `z077a_i1` model, `777_i` clip, 1920x1080
off-screen window and 1332x343 surface were used. Cold means the task-specific model cache
missed; warm means it hit. Each probe used a fresh viewer, so the GPU context was cold in both
GPU probes. CPU readings below are at selection and when the model result was ready.

| First-frame phase (ms) | GPU cold, CPU 99->97% | GPU warm, CPU 21->56% | Software cold, CPU 59->62% | Software warm, CPU 57->70% |
| --- | ---: | ---: | ---: | ---: |
| Total selection to model result ready | 11164.180 | 4818.096 | 4186.175 | 3560.208 |
| Resource load/decode work | 6891.495 | 1467.881 | 2007.222 | 1495.190 |
| Model-load UI dispatch wait | 41.934 | 22.619 | 43.397 | 8.535 |
| WGL context creation | 1016.724 | 706.710 | — | — |
| Shader compile and link | 315.104 | 200.013 | — | — |
| GPU scene construction | 3.022 | 2.349 | — | — |
| GPU scene update | 0.481 | 0.337 | — | — |
| Texture upload | 0.395 | 0.233 | — | — |
| Skeleton, vertex and index preparation/upload | 2.556 | 1.228 | — | — |
| Frame target and pose setup | 0.091 | 0.077 | — | — |
| Draw | 0.193 | 0.162 | — | — |
| Synchronous `glReadPixels` | 0.411 | 0.188 | — | — |
| Readback copy, vertical flip and alpha scan | 0.220 | 0.165 | — | — |
| GPU RGBA-to-preview pixel copy | 0.493 | 0.448 | — | — |
| Software raster | — | — | 0.372 | 0.314 |
| Surface conversion/scaling | 0.546 | 0.405 | 0.983 | 0.537 |
| Surface assignment and paint/update | 1.340 | 0.384 | 0.465 | 0.420 |

The largest measured GPU-only cost is WGL context creation, followed by shader compile/link.
The code compiles the program once when a `DqixGpuViewport` initializes, not once per model;
the viewport/backend and program are reused for later model selections in that same browser.
Texture and geometry upload, render, and readback were each a few milliseconds for this model.
The high and different CPU loads make the total column unsuitable for a GPU-versus-software
latency claim: in particular, cold GPU resource-load work ran at 99% CPU while cold software
ran at 59-62%, and the warm probes also had different load. No small safe change can remove
context construction or shader compilation from this per-browser initialization; moving them
earlier would move the wait rather than remove it, and cross-thread/context sharing would be a
larger lifecycle change. The render path was left unchanged after profiling.

The FPS harness now checks CPU load before every playback sample and permits at most five
checks. The five checks on this PC were **71%, 52%, 68%, 63%, and 48%**. Every reading exceeded
25%, so the harness refused to start a sample. No post-instrumentation FPS pair was run or
reported. The previously accepted pre-change baseline (55.40 FPS GPU vs 59.42 FPS software)
still does not prove current relative performance.

## 8. Quiet-window batch and backend guidance

The harness now polls five CPU readings about one second apart, waits 30 seconds between
failed windows, and times out after 15 minutes. It starts the batch on the first reading below
25%. The first accepted window here was 91%, 91%, **20%** (wait 5.4 s). GPU then software ran
back to back, three six-second windows each, in one continuous `777_i` animation session at
1920x1080 (client 1904x1041; model surface 1336x350). `FramePresented` callback work includes
the renderer plus its surrounding preview/UI work; `RendererWork` is the renderer's own GPU
pipeline or software raster timing.

| Backend | Per-run FPS | FPS median (min-max; spread) | Frame median ms (min-max; spread) | Renderer work mean ms per run | Callback work mean ms per run | CPU before / during / after per run |
| --- | --- | --- | --- | --- | --- | --- |
| GPU | 38.27 / 43.48 / 47.43 | 43.48 (38.27-47.43; 9.16) | 20.199 / 20.325 / 17.342 (17.342-20.325; 2.983) | 4.702 / 3.276 / 2.324 (median 3.276) | 11.088 / 6.927 / 4.506 (median 6.927) | 20/73/26%, 54/56/41%, 36/37.1/42% |
| Software | 41.10 / 28.88 / 42.75 | 41.10 (28.88-42.75; 13.87) | 18.098 / 21.802 / 18.736 (18.098-21.802; 3.704) | 0.869 / 1.368 / 1.028 (median 1.028) | 7.990 / 12.683 / 8.387 (median 8.387) | 57/77.8/73%, 80/89.5/82%, 77/74/90% |

This batch is **not a clean FPS comparison**. Although it began at 20% CPU, load was already
73% during the first GPU sample and every later sample began above 25%; the final runs reached
90%. The medians describe these observed samples only. They do not establish that GPU matches
or beats software. They do show renderer-only work separately: GPU 2.324-4.702 ms versus
software 0.869-1.368 ms per frame, while callback work varied substantially with system load.

Measured recommendation: use the GPU backend for maps and large complex static previews, and
software for animation playback, while leaving the shipping default and environment flag
unchanged. The map benchmark's large cases were 201-205 FPS GPU versus 13-15 FPS software
(small map 323 versus 102); the large complex 877x195 static preview was 350.41 versus 82.51
FPS. The static rule is scoped to large complex previews because the simple static model was
281.32 software versus 259.86 GPU, and the equipment model was 1234.45 versus 360.28. For
animation, the previously accepted 1920x1080 baseline measured 55.40 GPU versus 59.42 software,
and this CPU-contended batch cannot overturn that direction. GPU playback therefore remains
unproven as equal and should not be preferred for animation based on current evidence.
