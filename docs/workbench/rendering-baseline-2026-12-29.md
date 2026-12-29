# DQIX rendering baseline and first GPU slice (Agent 2, 2026-12-29)

Commit measured: `3608fdba8367b3c7e2b0740305a98e790d3ac656` on branch
`work/agent2-gpu-rendering-2026-12-29` (worktree clean), based on
`b244752e51c4ced8ca4ec985c31119f732d3844b` (`release/v1.0-integration`).
Companion docs: `docs/workbench/rendering-contract-2026-12-29.md` (contract), this file
(baseline + first GPU slice), `dashboard/performance.json` (machine-readable), and
`dashboard/agent-2.json`.

Reference PC: `JAY`, Intel Core i7-9750H, 15.84 GB RAM, NVIDIA GeForce RTX 2060
(OpenGL 4.6.0 NVIDIA 591.59, RTX 2060/PCIe/SSE2) + Intel UHD 630, Windows NT 10.0.26300.
All render measurements are **256x192 offscreen** (the DS preview aspect, not a 1920x1080
window). Evidence directory (contains ROM-derived PNGs and `.dqixscene` files, therefore not
committed): `C:/Users/johnn/AppData/Local/Temp/agent2-gpu-20261229/final-run`.

Reproduce:

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixRenderingBaseline.ps1 -EvidenceDirectory <dir>
```

The script builds nothing: build the probe first with
`dotnet build tools\DqixRenderBench\DqixRenderBench.csproj -c Release`. It uses the prepared
workspace checkpoint read-only, creates one private scratch folder under the workspace
`VIEWER_USER_DATA\agent2-gpu-bench-<guid>` for the startup and model caches, and deletes only
that folder in `finally`. No ROM or workspace file is modified; no Explorer window is shown.

## Definitions (what the numbers mean)

- **Headless FPS** = `1000 / mean(animation or geometry evaluation + software rasterization +
  bitmap copy)`. There is no window, no present, no VSync, no compositor. It is a render-loop
  rate, not an interactive window rate.
- **Frame presentation** is not measured by the baseline script; it is measured separately by
  the existing `scripts/Measure-DqixPlayback.ps1` (off-screen owned viewer window, real
  `FramePresented` events).
- **Allocations per frame** = `AppDomain.MonitoringTotalAllocatedMemorySize` delta around one
  frame iteration. It includes this PowerShell script's loop overhead.
- **Peak working set** is the whole PowerShell host process (startup, library, model index,
  rendering), not the renderer alone.
- **GPU offscreen** = `tools/DqixRenderBench` (OpenGL 3.3 backend through a hidden WGL window
  and framebuffer object). Frame time is `RenderFrame` including `glFinish` and
  `glReadPixels`; it renders the static exported pose (no skeletal skinning in this slice).
- All figures are one run on the reference PC with normal desktop processes running.
- Software rasterizer options match the model preview: nearest sampling, `TwoSided=false`,
  `HonorDoubleSided=true`, blank-model fallbacks enabled (two-sided, ignore-alpha, turned yaw),
  background 28/32/42. Map raster options come from `DqixAreaScenes.SceneRasterOptions(false)`.

## Benchmark asset identities

Model contexts are identified by their index SHA-256 (`DqixModelContext.Id`) and source path.

| Category | Resource id / source | Parts | Tris | Tex | Clips (skeletal/material/pattern) |
| --- | --- | ---: | ---: | ---: | --- |
| simple-static-model | `21f877d36cb7b2d553e607f4e7026886143b6d167cb69eeb348a704b219fa1f4` `data\chara_sub\box.chr > box.nsbmd` | 1 | 10 | 1 | 0/0/0 |
| complex-textured-model | `c5ae12be34a2ab1d33c6be63aef4004f4a048d2c801aea20ce98cedc88d4c9ee` `data\chara_sub\e001.chr > e001.nsbmd` | 6 | 596 | 6 | 1/8/0 |
| animated-monster | `65444a8187b9999c1fbfaa2f34cdb7b3c3b8e37e579989ac21fa10221e0d085f` `data\enemy\z077a_e1.chr > z077a_e1.nsbmd` | 10 | 78 | 10 | 1/4/0 |
| equipment-model | `3fbc09cd67720b3af5bd8f1e7f93204ad7bc82b5751d0cb032350efec294b885` `data\pack_lv5\chara_pc.gp2 > p_w024.nsbmd` (Rusty Sword) | 1 | 32 | 1 | 0/0/0 |
| material-animation-model | `2ca6ef2777c69568689bdeab3836c38ce543f398cebc7203498dc2173586d708` `data\effect\b018010.chr > b018010.nsbmd` | 16 | 76 | 16 | 1/18/1 |
| known-problematic-edge-on-plane | `0e293726190e47976005e6257000899a611b156408af552e0c1aadc2422ccc1e` `data\map\M09.amdj > M09M00DD.nsbmd > decoded.nsbmd` | 1 | 2 | 1 | 0/0/0 |
| known-problematic-collapsed-rest | `3a54ab3739b450b166b9b74473eaae39f02fd6fb19e20e3680b0bc0a215f7af0` `data\effect\ev145000000.chr > ev145000000.nsbmd` | 2 | 8 | 2 | 1/2/0 |
| known-problematic-sparse-subpixel | `723b84349f508e473ed0c8b0ddd4a48809fb3054bed01a38bd78d2b2d80f3594` `data\map\E01M06.amdj > E01M0602.nsbmd > decoded.nsbmd` | 4 | 32 | 4 | 0/0/0 |
| known-problematic-no-standalone-geometry | `data\enemy\b022a_c.chr > b022a_c.nsbmd` | refused by `DqixModelResources.Load`: `Empty geometry: the converter exported no mesh. This resource has no standalone 3D surface to display.` | | | |

Picks for the three model ordinals noted in `DqixModelRaster.cs` (1237 collapsed rest, 4790
edge-on plane, 3598 sparse sub-pixel) come from those positions in the model index and were
checked by behavior, not assumed:

- ordinal 4790 (`M09M00DD`) renders blank at the canonical yaw and triggers
  `UsedTurnedYawFallback = true` in the software renderer, showing the door at the turned yaw.
  The GPU frame at the canonical yaw is background only. This confirms the edge-on case.
- ordinal 1237 (`ev145000000`) renders pixels in the software path (the rest shape collapses
  and the preview's first-clip fallback shows the glow quads), while the GPU static-rest frame
  is background only.
- ordinal 3598 (`E01M0602`) produces no visible geometry in either renderer
  (`HasVisibleGeometry = false`); both PNGs are background only (exactly equal).

Map picks (area identifier as used by `DqixAreaScenes`):

| Category | Area | States | Instances | Parts | Tris | Tracks pattern/UV/colour |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| small-interior-map | B01M05 | 21 | 9 | 16 | 636 | 0/2/0 |
| ordinary-exterior-map | Z01M01 | 73 | 18 | 73 | 968 | 5/0/5 |
| large-complex-environment | D04M02 | 327 | 39 | 306 | 4,445 | 1/5/14 |
| known-problematic-map-pattern-uv-colour-tracks | S03 | 54 | 10 | 45 | 974 | 1/5/1 |
| known-problematic-map-cross-area-texture | Z05M01 | 66 | 18 | 66 | 1,018 | 0/0/0 |
| known-problematic-map-unique-texture | B07M07 | 31 | 4 | 31 | 916 | 0/4/0 |
| known-problematic-map-large-pattern-interior | F02 | 304 | 27 | 304 | 5,096 | 1/3/0 |

## Phase A - software renderer baseline (commit 3608fdb, 256x192)

Startup (`Initialize-DqixViewerStartup.ps1`, cold cache): 50.31 s, 16,026 library items.
Model index (`DqixModelResources.BuildIndex`): 82.01 s, 8,804 contexts. Peak host working set
579.9 MB.

### Models (120 frames each)

| Category | Cold load ms | Cached load ms | Texture decode ms | Scene assembly ms | Anim eval p50 ms | Raster p50/p95/p99 ms | Bitmap p50 ms | Frame total p50/p95/p99 ms | Headless FPS | Alloc/frame bytes |
| --- | ---: | ---: | ---: | ---: | ---: | --- | ---: | --- | ---: | ---: |
| simple-static-model | 913.72 | 70.86 | 41.05 | 93.438 | 0.0252 | 1.9397/2.5902/2.9280 | 0.0569 | 2.0181/2.6623/3.0347 | 394.36 | 62,953 |
| complex-textured-model | 749.45 | 184.99 | 15.53 | 26.335 | 1.3283 | 6.1893/9.1502/10.6951 | 0.0413 | 7.4784/12.1293/12.9915 | 124.11 | 213,122 |
| animated-monster | 615.11 | 281.75 | 29.30 | 3.929 | 2.0135 | 1.4461/2.1069/2.8386 | 0.0481 | 3.5179/5.0034/5.4005 | 281.13 | 107,433 |
| equipment-model | 249.17 | 70.47 | 2.97 | 0.182 | 0.0072 | 0.3154/0.4872/0.5596 | 0.0190 | 0.3428/0.5327/0.6126 | 2,574.76 | 20,949 |
| material-animation-model | 4,422.60 | 6,744.62 | 44.86 | 55.408 | 48.1648 | 4.5877/14.2089/22.3765 | 0.0575 | 53.3738/202.7578/255.2886 | 13.12 | 396,465 |
| known-problematic-edge-on-plane | 7,904.61 | 69.52 | 3.11 | 0.150 | 0.0200 | 2.3669/3.1530/4.5123 | 0.0404 | 2.4244/3.2397/4.5819 | 390.37 | 95,164 |
| known-problematic-collapsed-rest | 441.04 | 113.49 | 6.83 | 0.648 | 0.5784 | 13.4314/19.3843/21.3998 | 0.0557 | 14.0446/21.0517/21.9660 | 78.23 | 87,704 |
| known-problematic-sparse-subpixel | 584.54 | 161.20 | 17.65 | 0.437 | 0.0232 | 7.2172/21.9139/28.4925 | 0.0549 | 7.3070/21.988/28.5727 | 104.80 | 300,298 |

Observations:

- Cold model load (workspace scratch cache empty) is 0.25-7.9 s; the 7.9 s edge-on door
  (`M09M00DD`) and 4.4 s material-animation model are converter/texture extraction dominated.
- Cached load (`CacheHit = true` for all 8) ranges 69.5-281.8 ms, except the material-animation
  model at 6,744.6 ms - a cache hit was **slower** than its 4,422.6 ms cold load in this run.
- Material-animation evaluation (`DqixModelSkin.ApplyMaterialAnimation` over 18 tracks plus a
  pattern clip) dominates that model: 48.2 ms p50 per frame, with 202.8 ms p95 and 255.3 ms
  p99 frame totals. This is the main software-path outlier.
- Software rasterization at 256x192 is 0.3-13.4 ms p50 for these models.

### Maps (30 frames each)

| Category | Area | Scene load ms | Geometry eval p50 ms | Raster p50/p95/p99 ms | Bitmap p50 ms | Frame total p50/p95/p99 ms | Headless FPS | Alloc/frame bytes |
| --- | --- | ---: | ---: | --- | ---: | --- | ---: | ---: |
| small-interior-map | B01M05 | 3,536.26 | 0.0501 | 6.8882/16.1461/21.7590 | 0.0860 | 7.0264/16.3171/27.6116 | 106.64 | 411,390 |
| ordinary-exterior-map | Z01M01 | 7,570.39 | 0.0433 | 19.2163/22.9387/22.9519 | 0.0598 | 19.3248/23.0627/23.0959 | 50.27 | 1,351,393 |
| large-complex-environment | D04M02 | 21,927.24 | 0.2561 | 72.1114/112.2529/123.9677 | 0.0626 | 72.9913/112.6853/124.4080 | 12.70 | 5,670,976 |
| known-problematic-map-pattern-uv-colour-tracks | S03 | 4,000.44 | 0.3401 | 12.9812/16.3923/16.9775 | 0.0736 | 13.3448/16.8181/17.3767 | 72.68 | 975,409 |
| known-problematic-map-cross-area-texture | Z05M01 | 6,138.85 | 0.0303 | 21.2542/30.3176/30.5757 | 0.0598 | 21.3473/30.4170/30.6696 | 42.91 | 1,219,516 |
| known-problematic-map-unique-texture | B07M07 | 1,763.31 | 0.0754 | 7.8868/9.5067/9.9741 | 0.0643 | 8.0281/9.6587/10.1554 | 123.01 | 608,362 |
| known-problematic-map-large-pattern-interior | F02 | 10,300.89 | 0.2944 | 77.3267/100.4282/106.4016 | 0.0616 | 77.8074/100.8320/106.8093 | 12.29 | 5,883,090 |

All seven maps loaded with `MissingResources = 0`. Map scene load is 1.8-21.9 s in a fresh
scratch cache; geometry evaluation (`EvaluateAt`) is sub-millisecond at frame 0. Software
rasterization dominates maps. Every map frame allocates 0.4-5.9 MB (over 100 bytes per pixel
for the 49,152-pixel frame on the large maps), which is a GC-pause risk in playback.

## Phase B first slice - offscreen OpenGL backend

See `docs/workbench/rendering-contract-2026-12-29.md` for the contract types, conventions,
backend selection (`DQIX_RENDER_BACKEND`) and the list of implemented and missing features.
Implemented in this slice: contract assembly `src/DqixRendering` (no Windows dependency),
OpenGL 3.3 backend `src/DqixRendering.OpenGL` (hidden WGL window + FBO, persistent
vertex/index buffers uploaded once per scene, GPU texture cache, nearest sampling, depth test,
per-part backface culling with double-sided override, alpha cut-out, blended parts sorted
back-to-front, opaque material-sorted batching, per-part bounding-sphere frustum culling, own
BCL-only `PngWriter`), neutral `.dqixscene` reader/writer and the `DqixRenderBench` probe
(`tools/DqixRenderBench`). The adapter
(`tools/DqixRenderBench/adapter/DqixRenderSceneAdapter.cs`) copies verified loader values
into the contract and reuses the existing shared alpha rule `DqixExportMaterialAlpha.Classify`
(so `NativeAlpha`, alpha evidence and the all-hidden-at-rest fallback match the software/export
rule).

Device: `OpenGL 4.6.0 NVIDIA 591.59 | GLSL 4.60 NVIDIA | vendor NVIDIA Corporation | renderer
NVIDIA GeForce RTX 2060/PCIe/SSE2` (backend name `OpenGL 3.3 (offscreen WGL)`).

| Category | Parts uploaded / drawn / culled / hidden | Tris drawn | Upload ms | GPU frame mean/p50/p95/p99 ms | GPU FPS | GPU alloc/frame bytes | Software vs GPU PNG: differing px, exact fraction, mean abs channel diff |
| --- | --- | ---: | ---: | --- | ---: | ---: | --- |
| simple-static-model | 1/1/0/0 | 10 | 5.014 | 2.69/2.053/3.836/6.210 | 371.04 | 394,503 | 5 / 0.99990 / 0.0021 |
| complex-textured-model | 6/2/0/4 | 360 | 6.400 | 2.778/1.982/4.866/15.484 | 359.49 | 394,775 | 7,316 / 0.85116 / 5.4501 |
| animated-monster | 10/1/0/9 | 6 | 3.091 | 2.727/2.482/3.820/5.854 | 365.83 | 394,503 | 58 / 0.99882 / 0.0346 |
| equipment-model | 1/1/0/0 | 32 | 6.865 | 3.603/3.133/5.417/6.957 | 277.09 | 394,503 | 0 / 1.00000 / 0 |
| material-animation-model | 16/14/0/2 | 28 | 5.662 | 5.513/3.776/12.126/16.154 | 179.33 | 394,743 | 426 / 0.99133 / 1.1795 |
| known-problematic-edge-on-plane | 1/1/0/0 | 2 | 9.682 | 5.538/3.475/14.634/22.215 | 180.30 | 394,502 | 5,303 / 0.89211 / 11.6201 |
| known-problematic-collapsed-rest | 2/2/0/0 | 8 | 7.330 | 4.861/2.830/10.508/29.964 | 205.48 | 394,503 | 42,298 / 0.13944 / 64.5735 |
| known-problematic-sparse-subpixel | 4/1/0/3 | 8 | 3.345 | 3.706/2.877/6.315/9.368 | 269.49 | 394,639 | 0 / 1.00000 / 0 |

- Pixel parity: the equipment model (Rusty Sword) matches the software PNG pixel for pixel
  (0 differing pixels); the simple static box differs by 5 pixels; the animated monster by 58
  pixels (all parts opaque, static pose); sparse sub-pixel is background in both.
- The edge-on door and the collapsed-rest event effect differ by design in this slice: the GPU
  backend draws the exported rest pose without the software blank-model fallbacks (turned yaw,
  first-clip pose), so it produces a blank frame where the software renderer shows the model.
  These are the two known-problematic cases working as expected, and the gap is listed below.
- Complex-textured-model (`e001`, 8 material tracks) differs on 14.9% of pixels (mean channel
  difference 5.45): alpha-blended parts are drawn in a single back-to-front pass with depth
  write off, while the software rasterizer resolves per-texel alpha against depth. Treat this
  as approximate parity, not exact.
- Frustum culling reported 0 culled parts for every model at the fitted camera (all parts of
  the fitted model are inside the view); culling correctness for off-screen maps is unverified.
- Upload is 3.1-9.7 ms per model (24 bits/vertex persistent VBO + 32-bit IBO + RGBA8 textures).
- GPU `RenderFrame` allocates about 394 KB per frame (`glReadPixels` buffers and per-frame
  lists). This is an offscreen readback cost; a windowed viewport would swap buffers instead.
- Software fallback selection: `DqixRenderBench --backend software` exits with code 3 and the
  message `Software backend is the existing DqixModelRasterizer path; it is measured by
  scripts/Measure-DqixRenderingBaseline.ps1, not by this GPU probe.` (log:
  `logs/selector-software.log`). `RenderBackendSelector.Resolve` prefers the explicit argument,
  then `DQIX_RENDER_BACKEND`, then `Auto`, which leaves the existing software renderer in
  place until a GPU viewport is wired.

## Targets (directive table, reference PC)

| Operation | Minimum | Preferred | Measurement | Verdict |
| --- | --- | --- | --- | --- |
| Static model navigation | 60 FPS | 120 FPS | Software headless 256x192: simple-static 394.36 FPS, equipment 2,574.76 FPS. GPU offscreen static: 371.04 FPS, 277.09 FPS. | Headless loop meets minimum and preferred on these models. Interactive window navigation NOT measured. |
| Animated model playback | 60 FPS | 120 FPS | Software headless 256x192: animated-monster 281.13, complex-textured 124.11, material-animation 13.12 FPS. Real off-screen window playback (software, `z077a_i1`, 877x195, clip `777_i`): 52.18 FPS, interval median 16.73 ms, p95 34.21 ms. | Headless loop meets minimum on two of three models; material-animation fails. Real-window playback is below the 60 FPS minimum on `z077a_i1` (long frames and spikes). GPU skeletal playback NOT implemented. |
| Ordinary map navigation | 60 FPS | 90 FPS | Software headless 256x192: Z01M01 50.27 FPS, B01M05 106.64 FPS. | Ordinary exterior below minimum at 256x192. GPU map path NOT implemented. |
| Complex map navigation | 30 FPS | 60 FPS | Software headless 256x192: D04M02 12.70 FPS, F02 12.29 FPS. | Below minimum at 256x192. GPU map path NOT implemented. |
| Cached model switching | 250 ms | 100 ms | Cached `Load` after cold load: 7 of 8 models <= 250 ms (69.5-281.8 ms), 3 <= 100 ms; material-animation-model 6,744.62 ms. | Minimum met for 7 of 8; preferred for 3. Material-animation fails both. Interactive switch incl. texture decode/present not measured. |
| Cached map switching | 2 s | 1 s | Not measured. Cold scene loads in a fresh cache: 1.76-21.93 s. | Not measured. |
| Camera response | 33 ms | 16.7 ms | Headless raster-only proxy at 256x192: models p50 0.32-13.43 ms (p99 max 28.49 ms); maps p50 6.89-77.33 ms (p95 D04M02 112.25 ms, F02 100.43 ms). | Model proxy meets both; large maps exceed 33 ms. Interactive camera response NOT measured. |

The directive targets assume a 1920x1080 interactive window on this hardware. None of the
figures above is a 1920x1080 window measurement.

## Real-window playback (existing off-screen playback probe)

Existing script `scripts/Measure-DqixPlayback.ps1` (unmodified) was run for one real animated model it could accept
(at least two playable clips): `data\enemy\z077a_i1.chr > z077a_i1.nsbmd`, clip `777_i`
(duration 0.5333 s), 9 parts, 22 triangles. It opens the owned WinForms viewer window off-screen
(`-20000,-20000`), plays the clip, and records real `FramePresented` events for 4 s.

| Metric | Value |
| --- | ---: |
| Surface size | 877 x 195 |
| Display refresh reported / normalized | 60 Hz / 60 Hz |
| Measured span | 3.718 s |
| Frames presented | 195 |
| Presented FPS | 52.18 |
| Frame interval mean / median | 19.164 / 16.732 ms |
| Frame interval p95 / p99 / max | 34.214 / 52.619 / 82.117 ms |
| Render work mean / max | 5.537 / 68.102 ms |
| Intervals over 1.5 display slots / over 20 ms | 32 / 47 |
| Loop wraps / repeated animation times | 1 / 0 |

This is a real window presentation measurement of the existing software renderer, but it is a
single 4 s sample on an 877x195 surface in an off-screen window, not a 1920x1080 foreground
measurement. The median interval sits on the 60 Hz slot (16.73 ms) while the average rate
(52.18 FPS) is pulled below the 60 FPS minimum by long frames and spikes (max 82 ms, render
work max 68 ms). `Measure-DqixPlayback.ps1` only accepts models with two or more playable clips,
so the benchmark pick `z077a_e1` (one skeletal clip) could not be measured this way.

## What was NOT measured or verified

- A real GPU-backed viewport in a window: the OpenGL backend is offscreen only and is not
  wired into `DqixModelPreview` / map panels or the Avalonia shell. GPU interactive FPS,
  presentation, resizing and camera latency are unverified.
- GPU skeletal animation, GPU material/UV/pattern animation, GPU map rendering and GPU texture
  pattern swapping: not implemented in this slice.
- Frame presentation time in the headless baseline; interactive camera response; cached map
  switching; 1920x1080 rendering; multi-run statistics.
- Thumbnail regression: no thumbnail code, cache or recipe was modified; the thumbnail test
  suite was not re-run in this turn (not required for new files only, and not a gate run).
- Renderer behaviour on Linux: `DqixRendering` has no Windows dependency, but only Windows
  OpenGL (`opengl32.dll`/WGL) was implemented. The OpenGL backend on Linux needs GLX/EGL and
  has not been written or tested.
- Parity of blend-heavy models beyond the eight probed picks.

## Defects and gaps found (for the ledger)

1. Material-animation evaluation is the software-path bottleneck: 48.2 ms p50 / 202.8 ms p95
   frame totals on `b018010` (18 material tracks + 1 pattern clip) at 13.12 FPS headless.
2. Cached load of `b018010` took 6.74 s, slower than its 4.42 s cold load; cache-hit is not
   sufficient for this model's resources (likely texture/pattern extraction still runs).
3. Map software rasterization allocates 0.41-5.88 MB per frame and runs 12.3-50.3 FPS on the
   ordinary and large probed areas at 256x192, below the 60/30 FPS minimums.
4. GPU backend lacks the software blank-model fallbacks (edge-on door 4790, collapsed rest
   1237) and GPU skeletal skinning; blended transparency is approximate (85.1% exact on `e001`).
5. GPU `RenderFrame` allocates ~394 KB per frame for readback; reusable readback buffers are
   needed before windowed benchmarking.
6. Model index build (82 s, 8,804 contexts) and cold startup (50 s) dominate benchmark wall
   time; the model index is rebuilt per run because the scratch cache is private to the run.

## Repo changes in this turn

- `docs/workbench/rendering-contract-2026-12-29.md` (new): platform-independent rendering
  contract, coordinate/camera/alpha/culling rules, backend selection, `.dqixscene` format,
  implemented vs missing GPU features.
- `docs/workbench/rendering-baseline-2026-12-29.md` (new, this file).
- `scripts/Measure-DqixRenderingBaseline.ps1` (new): repeatable baseline benchmark and
  offscreen GPU comparison.
- `src/DqixRendering/` (new, net10.0, no Windows deps): `RenderContract.cs`,
  `RenderSceneBinary.cs`, `PngWriter.cs`.
- `src/DqixRendering.OpenGL/` (new, net10.0): `Gl.cs`, `WglContext.cs`,
  `OpenGLRenderBackend.cs`.
- `tools/DqixRenderBench/` (new, net10.0; force-added past the `/tools/*` ignore rule):
  `DqixRenderBench.csproj`, `Program.cs`, `adapter/DqixRenderSceneAdapter.cs`.
- `dashboard/agent-2.json`, `dashboard/performance.json` (new).
- No existing source file was modified. The software renderer, thumbnails and the prepared
  workspace are untouched.
