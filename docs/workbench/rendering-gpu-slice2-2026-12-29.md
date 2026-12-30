# DQIX GPU rendering slice 2 (Agent 2, 2026-12-29)

Status: implemented and measured on Windows; measured base commit
`016986101531ead069a0013ad6928f3e67287685` on branch
`work/agent2-gpu-rendering-2026-12-29` with the slice 2 working tree on top (recorded by the
following commit). Companion docs: `rendering-contract-2026-12-29.md` (contract),
`agent1-geometry-texture-contract-2026-12-29.md` (Agent 1 hand-off),
`rendering-baseline-2026-12-29.md` (slice 1 baseline), `rendering-egl-design-2026-12-29.md`
(**design only, not implemented, not executed**), `dashboard/performance.json` and
`dashboard/agent-2.json`.

Reference PC (`JAY`): Intel Core i7-9750H, 15.84 GB RAM, NVIDIA GeForce RTX 2060 (OpenGL 4.6.0
NVIDIA 591.59, GLSL 4.60 NVIDIA, renderer `NVIDIA GeForce RTX 2060/PCIe/SSE2`) + Intel UHD 630,
Windows NT 10.0.26300. Backend name `OpenGL 3.3 (offscreen WGL)`; context is a hidden WGL
window plus offscreen FBO (no visible window).

All evidence is in `C:/Users/johnn/AppData/Local/Temp/agent2-gpu-20261229/` and contains
ROM-derived PNGs and `.dqixscene` files, so it is **not committed**:

- `final-256-v2/` - final 256x192 run (models and maps, software + GPU, 0 failures).
- `final-real-model-877x195-v2/` - final models-only run at the real model preview surface
  877x195 (0 failures).
- `final-real-map-1034x212/` - maps-only run at the real map canvas 1034x212 (0 failures; no
  skeleton, so it is unaffected by the later GPU skinning fix and was kept).
- `playback-z077a-i1-software.json`, `playback-z077a-i1-opengl-v2.json` - real off-screen
  window playback.
- Earlier runs kept only for history, not used for final numbers: `final-256/` (clean software
  run before the bone-texture fix), `final-real-model-877x195-clean/` (before the fix),
  `final-real-model-877x195/` (discarded: 100% CPU load and broken pick regex),
  `playback-z077a-i1-opengl.json` (before the fix).

Real window sizes measured on this PC: primary screen 1280x720; default window 1280x720
(client 1264x681 in the baseline probe, 1258x664 in the playback run); model preview surface
877x195; map view canvas 1034x212. **No 1920x1080 measurement was made.**

## What slice 2 adds

- **Model viewport GPU bridge** (`DqixGpuViewport` in
  `src/DqixDesktop/Models/DqixModelPreview.cs`): selected by `DQIX_RENDER_BACKEND=opengl`
  (`RenderBackendSelector`); software stays the default. The bridge uploads the verified mesh
  as a contract scene once, uploads skin matrices per frame for skeletal clips, copies the RGBA
  result into the existing BGRA frame and reuses the existing bitmap/surface presentation. Any
  exception, failed init/upload, or blank GPU frame falls back to the software renderer for
  that frame and reports the reason in `GpuStatus`; it never shows a window.
- **GPU skeletal skinning** (`OpenGLRenderBackend`): skeleton uploaded with the scene, per-frame
  skin matrices in an RGBA32F bone texture (unit 1, `texelFetch`), four weighted influences in
  the 20-float vertex format, skinned parts skip the static bounding-sphere cull. The bone
  texture is kept bound on unit 1 while drawing (see Defects fixed; the first post-run check
  found and fixed an unbind bug that collapsed skinned vertices to the origin).
- **Map scene GPU upload**: `DqixRenderSceneAdapter.ExportMapScene` exports the frame-0
  evaluated map part list; all seven probed maps upload and render offscreen.
- **Pose export and bench options**: `.dqixposes` (`DQIXPOS1`), `--poses`, explicit camera
  `--cam-pos/--cam-target/--cam-fov/--cam-near/--cam-far`, report fields
  `skeletonJoints/boneCount/skinnedParts/skinnedVertices/poseFrames/lastPoseFrame`.
- **Material-animation evaluation fix** (`DqixModelRaster.cs`): removed LINQ closures, cached
  texture alpha hashes, reusable per-thread UV/texture scratch lists, one shared
  `ComputeSkinMatrices` used by `Pose` and `SkinMatricesToFloats`.
- **Cached pattern-frame reuse** (`DqixModelResources.cs`): on a verified pattern-cache hit the
  existing verified PNG is reused instead of decoding and PNG-encoding it again.
- **Reusable GPU readback** (`OpenGLRenderBackend`): one reusable `RenderFrameResult`, managed
  pixel buffers and one native `glReadPixels` buffer per size.
- **Scripts**: baseline script exports poses and map GPU scenes, compares GPU frame 0 with the
  software PNG, accepts `-SkipMaps` and `-SkipModels`; playback script accepts optional
  `-WindowWidth/-WindowHeight` and reports window/client/surface sizes, `RenderBackendEnv` and
  `GpuStatus`.
- **Docs**: contract updated with slice 2 semantics and the Agent 1 geometry/texture hand-off;
  EGL design doc added (design only, unexecuted).

## Software and GPU at 256x192 (full run v2, 120 model frames / 30 map frames)

Run 10:05:08-10:10:52 UTC; startup 81.98 s (cold, 16,026 items), index 105.25 s (8,804
contexts), peak host working set 611.7 MB; 0 failures. This run executed under background load
(see Limitations), so the clean 09:29 run (`final-256/`, startup 55.15 s, index 71.82 s) is
quoted where a clean software-path figure matters.

| Model | Cold / cached load ms | Frame total p50 ms | Headless FPS | Alloc/frame B | GPU FPS | GPU p50 ms | GPU alloc/frame B | GPU parity (diff px) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| simple-static-model | 940.14 / 87.10 | 2.1212 | 365.53 | 61,873 | 442.31 | 1.833 | 3,325 | 0.99992 (4) |
| complex-textured-model | 801.42 / 263.86 | 10.2646 | 87.91 | 143,486 | 271.30 | 2.833 | 3,326 | 0.85118 (7,315) |
| animated-monster (z077a_e1) | 1,154.72 / 275.97 | 4.3768 | 212.01 | 101,508 | 197.79 | 2.796 | 3,325 | 1.00000 (0) |
| equipment-model | 321.70 / 77.01 | 0.5729 | 1,597.58 | 21,163 | 260.98 | 2.272 | 3,325 | 1.00000 (0) |
| skeletal-animation-reference (z077a_e0) | 500.26 / 128.67 | 1.1854 | 797.50 | 63,228 | 374.51 | 2.204 | 3,325 | 0.99998 (1) |
| material-animation-model (b018010) | 7,258.37 / 3,301.91 | 10.8738 | 43.91 | 311,054 | 340.83 | 2.301 | 3,327 | 0.99469 (261) |
| known-problematic-edge-on-plane | 9,684.75 / 77.66 | 2.9163 | 297.20 | 95,300 | 327.36 | 2.276 | 3,324 | 0.89211 (5,303) |
| known-problematic-collapsed-rest | 356.77 / 105.83 | 13.9346 | 75.06 | 86,947 | 398.01 | 1.968 | 3,325 | 0.11975 (43,266) |
| known-problematic-sparse-subpixel | 475.22 / 124.47 | 6.4025 | 147.57 | 300,201 | 270.29 | 2.576 | 3,326 | 1.00000 (0) |

- GPU skeletal skinning parity at 256x192: `animated-monster` pixel-identical (0 differing px,
  background fraction 0.9996 in both, about 20 model pixels); clean reference `z077a_e0` 1
  differing pixel of about 644 model pixels (background 0.9869 in both); `complex-textured` 0.85118
  (7,315 px, mean channel diff 5.01, the known blended-parts approximation; matches slice 1
  0.85116); `b018010` 0.99469 (261 px, was 0.99133 in slice 1). The edge-on door and
  collapsed-rest still lack the software blank-model fallbacks: edge-on GPU is background only
  (0.89211, 5,303 px), collapsed-rest GPU draws rest geometry without the first-clip fallback
  (0.11975, 43,266 px; background 0.1394 software vs 0.3238 GPU).
- `b018010` material evaluation: clean 09:29 run p50 5.3103 ms, p95 36.0688 ms, p99 37.1578
  ms, mean 11.3018 ms, max 39.8369 ms; frame total p50/p95/p99 8.7412 / 39.343 / 40.043 ms;
  headless 68.45 FPS. Loaded v2 run: eval p50 6.6266 ms, p95 65.5246 ms, p99 73.8217 ms, mean
  18.1666 ms, max 83.4214 ms; frame total 10.8738 / 74.39 / 79.35 ms; 43.91 FPS.
- `known-problematic-no-standalone-geometry` refused with the existing empty-geometry message.
- GPU allocated/frame: 3,324-3,327 B at 120 frames. One-time 256x192 readback buffer pair is
  393,216 B (3,276 B/frame at 120 frames); calculated post-first-frame residual is about
  48 B/frame.

Maps at 256x192 (v2, loaded run):

| Map (area) | Software p50 ms | Software FPS | Software alloc/frame | GPU upload ms | GPU FPS | GPU p50 ms | GPU p99 ms | GPU alloc/frame | GPU parity (diff px) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| small-interior (B01M05) | 6.5522 | 131.83 | 446,156 | 42.75 | 275.69 | 2.578 | 4.715 | 13,196 | 0.96006 (1,963) |
| ordinary-exterior (Z01M01) | 26.7790 | 33.33 | 1,351,441 | 21.21 | 202.52 | 3.263 | 9.371 | 13,229 | 0.97963 (1,001) |
| large-complex (D04M02) | 66.2946 | 13.31 | 5,670,858 | 117.51 | 159.62 | 4.322 | 17.949 | 13,479 | 0.99300 (344) |
| pattern-uv-colour (S03) | 10.7851 | 91.12 | 975,519 | 158.57 | 174.27 | 3.731 | 9.058 | 13,211 | 0.97544 (1,207) |
| cross-area-texture (Z05M01) | 32.1539 | 29.28 | 1,219,706 | 15.05 | 233.37 | 3.078 | 6.279 | 13,252 | 0.97896 (1,034) |
| unique-texture (B07M07) | 9.5052 | 93.76 | 609,212 | 54.47 | 222.11 | 3.066 | 8.468 | 13,206 | 0.91431 (4,212) |
| large-pattern-interior (F02) | 109.1648 | 6.90 | 5,882,903 | 129.51 | 89.41 | 7.042 | 34.963 | 13,395 | 0.96918 (1,515) |

Clean 09:29 run map figures (same GPU/map code, no skeleton, less load): software 15.67 (D04M02)
to 183.04 (B01M05) FPS; GPU 189.02 (D04M02) to 428.47 (Z05M01) FPS including upload
9.20-105.90 ms once per scene; identical differing-pixel counts. GPU alloc/frame at 30 frames:
13,196-13,479 B; the 393,216-byte buffer pair is 13,107 B/frame, residual 89-372 B/frame.
Software map frames still allocate 0.43-5.88 MB/frame.

## Real model surface 877x195 (models only, v2, 120 frames)

Run 10:10:56-10:15:11 UTC; 0 failures. Startup 81.72 s, index 111.07 s, peak working set
590.8 MB.

| Model | Software p50 ms | Software FPS | GPU FPS | GPU p50 / p99 ms | GPU parity (diff px) | Background SW / GPU | Skinned parts / verts / joints |
| --- | ---: | ---: | ---: | --- | --- | --- | --- |
| simple-static-model | 2.8094 | 281.32 | 259.86 | 2.924 / 7.572 | 0.99998 (4) | 0.9276 / 0.9276 | 0 |
| complex-textured-model | 11.4818 | 82.51 | 350.41 | 2.384 / 7.918 | 0.95586 (7,548) | 0.9559 / 0.9559 | 6 / 4,524 / 8 |
| animated-monster (z077a_e1) | 4.2621 | 217.92 | 263.47 | 2.746 / 10.100 | 0.99924 (130) | 0.9991 / 0.9999 | 10 / 1,240 / 14 |
| equipment-model | 0.7777 | 1,234.45 | 360.28 | 2.499 / 5.098 | 1.00000 (0) | 0.9976 / 0.9976 | 0 |
| skeletal-animation-reference (z077a_e0) | 1.3191 | 744.87 | 406.06 | 2.168 / 3.691 | 0.99999 (2) | 0.9961 / 0.9961 | 3 / 192 / 20 |
| material-animation-model (b018010) | 10.6282 | 59.97 | 380.75 | 2.364 / 3.826 | 0.99842 (271) | 0.9984 / 0.9987 | 16 / 2,432 / 18 |
| known-problematic-edge-on-plane | 0.6419 | 1,477.55 | 382.67 | 2.193 / 4.357 | 0.99996 (6) | 0.9992 / 0.9992 | 0 |
| known-problematic-collapsed-rest | 25.1782 | 46.15 | 531.52 | 1.684 / 2.599 | 0.37469 (106,937) | 0.3806 / 0.7542 | 2 / 32 / 5 |
| known-problematic-sparse-subpixel | 1.4521 | 662.06 | 273.16 | 3.013 / 6.114 | 1.00000 (0) | 1.0000 / 1.0000 | 0 |

- Clean skeletal reference `z077a_e0` (3 parts, 32 triangles, 20 joints, 120 pose frames, no
  material/pattern tracks): 0.99999, 2 differing pixels (background fraction 0.9961 in both
  software and GPU; about 667 model pixels). GPU 406.06 FPS (p50 2.168 ms including `glFinish` +
  readback) vs software 744.87 FPS headless.
- `animated-monster` at this framing covers 154 pixels in software (background 0.9991) but 17
  pixels in the GPU frame (background 0.9999), so its 0.99924 parity comes from matching
  background; it does not prove pose parity at 877x195 (256x192 is pixel-identical, 0 px).
- GPU allocated/frame: 11,449-11,451 B at 120 frames. One-time 877x195 readback buffer pair is
  2 x 877 x 195 x 4 = 1,368,120 B (11,401 B/frame); calculated residual 48-50 B/frame.

## Real map canvas 1034x212 (maps only, 30 frames, run 09:45-09:51 UTC)

0 failures; startup 161.77 s, index 111.52 s, peak working set 565.5 MB. Run under background
load; kept because maps have no skeleton and the later GPU fix does not touch them.

| Map (area) | Software p50 ms | Software FPS | GPU upload ms | GPU FPS | GPU p50 / p99 ms | GPU alloc/frame | GPU parity (diff px) |
| --- | ---: | ---: | ---: | ---: | --- | ---: | --- |
| small-interior (B01M05) | 6.2757 | 101.85 | 30.96 | 322.72 | 2.258 / 3.649 | 58,545 | 0.98889 (2,436) |
| ordinary-exterior (Z01M01) | 15.1427 | 65.81 | 10.06 | 292.95 | 2.653 / 4.313 | 58,577 | 0.99470 (1,161) |
| large-complex (D04M02) | 63.6741 | 15.35 | 104.15 | 204.82 | 3.826 / 6.249 | 58,828 | 0.99823 (388) |
| pattern-uv-colour (S03) | 10.9510 | 86.49 | 70.77 | 184.63 | 3.835 / 11.381 | 58,559 | 0.99329 (1,470) |
| cross-area-texture (Z05M01) | 23.6386 | 39.05 | 11.11 | 299.91 | 2.403 / 3.511 | 58,600 | 0.99414 (1,284) |
| unique-texture (B07M07) | 7.5479 | 122.06 | 43.05 | 254.77 | 2.383 / 7.962 | 58,554 | 0.97640 (5,174) |
| large-pattern-interior (F02) | 62.9399 | 13.04 | 82.51 | 201.13 | 3.934 / 9.794 | 58,743 | 0.99157 (1,847) |

GPU allocated/frame at 30 frames: 58,545-58,828 B. One-time 1034x212 readback buffer pair is
2 x 1034 x 212 x 4 = 1,753,664 B (58,455 B/frame at 30 frames); calculated residual is
90-373 B/frame.

## Real-window playback (off-screen owned window, `z077a_i1`, 6 s)

Model `data\enemy\z077a_i1.chr > z077a_i1.nsbmd`: 2 clips, measured longest clip `777_i`
(0.5333 s), 9 parts, 22 triangles, 8 material tracks, 14 joints, no pattern clips. Window
1280x720, client 1258x664, model surface 877x195. Software run 09:53 UTC; OpenGL rerun
10:15-10:16 UTC after the bone-texture fix. Both on the live PC with background load (CPU
load about 77-82% observed); one 6 s sample each, not a clean-machine comparison.

| Metric | Software (`RenderBackendEnv=""`) | OpenGL (`RenderBackendEnv=opengl`, v2) |
| --- | ---: | ---: |
| `GpuStatus` | `software (default)` | `opengl: OpenGL 4.6.0 NVIDIA 591.59 \| GLSL 4.60 NVIDIA \| vendor NVIDIA Corporation \| renderer NVIDIA GeForce RTX 2060/PCIe/SSE2 (CPU material evaluation + scene re-upload; skeletal skinning on GPU)` |
| Measured span / frames | 5.566 s / 233 | 5.606 s / 243 |
| Presented FPS | 41.68 | 43.16 |
| Frame interval mean / median ms | 23.991 / 17.267 | 23.167 / 19.115 |
| Frame interval p95 / p99 / max ms | 59.120 / 106.435 / 179.539 | 41.328 / 62.884 / 88.836 |
| Render work mean / max ms | 10.306 / 122.105 | 13.177 / 85.438 |
| Long frames > 1.5 slots / > 20 ms | 54 / 80 | 75 / 111 |
| Loop wraps / repeated times | 2 / 0 | 2 / 0 |

What this shows: `DQIX_RENDER_BACKEND=opengl` reaches the OpenGL device inside the real model
viewport, presents real frames without a visible window, keeps skeletal skinning on the GPU,
and completes the 6 s sample without a blank-GPU-frame fallback (the pre-fix OpenGL run
measured 21.83 FPS and reported `software fallback: blank GPU frame`). What it does not show:
meeting the 60 FPS playback minimum (both runs are below it) or a large win over software.
`z077a_i1` has 8 material tracks, so the bridge evaluates material animation on the CPU and
re-exports/re-uploads the scene every frame: render work is higher than software (13.18 vs
10.31 ms mean) while frame-interval spikes are lower in this sample (p99 62.9 vs 106.4 ms).
No non-material animated model has two playable clips for this probe.

## Defects fixed (compared with slice 1, 3608fdb, 256x192 unless noted)

| Defect | Before | After |
| --- | ---: | ---: |
| `b018010` animation evaluation p50 (clean 09:29 run) | 48.16 ms | 5.31 ms |
| `b018010` frame total p95 / p99 (clean run) | 202.76 / 255.29 ms | 39.34 / 40.04 ms |
| `b018010` software headless FPS (clean run) | 13.12 | 68.45 |
| `b018010` software alloc/frame | 396,465 B | 310,905 B (clean run), 311,054 B (v2) |
| `b018010` cached load (cold) | 6,744.62 ms (4,422.60 ms) | 2,528.57 ms (4,058.34 ms) clean; 3,301.91 ms (7,258.37 ms) v2 |
| GPU readback alloc/frame, models | 394,503 B | 3,325 B at 120 frames (post-first-frame ~48 B/frame calculated) |
| GPU skeletal skinning (bone texture binding) | skinned vertices collapsed to origin, all skinned frames blank | animated-monster 1.00000, z077a_e0 0.99999 at 877x195, complex 0.95586 at 877x195 |
| GPU map rendering | not implemented | all 7 maps upload/render; 159.6-275.7 FPS (v2 256x192, loaded); 184.6-322.7 FPS at 1034x212 |
| Viewport GPU path | not wired | `DQIX_RENDER_BACKEND=opengl` drives `DqixGpuViewport`; software default; clean fallback; playback 43.16 vs 41.68 FPS (loaded samples) |

## Defects and gaps

1. **GPU material/pattern animation is not implemented.** Material-animated viewport meshes
   are CPU-evaluated and the scene is re-exported/re-uploaded every frame. Real-window
   playback is below 60 FPS on both paths; the OpenGL path is only slightly ahead in average
   FPS with higher render work.
2. **GPU blank-model fallbacks are missing**: edge-on plane 0.89211 at 256x192 (GPU background
   only), collapsed-rest 0.11975 at 256x192 and 0.37469 at 877x195 (GPU rest pose without the
   first-clip fallback). The real viewport falls back to software on blank GPU frames; the
   bench reports the raw GPU frame.
3. **Animated-monster 877x195 parity is background-dominated** (154 model pixels in software,
   17 in GPU; 0.99924). The clean skeletal reference `z077a_e0` (about 667 model pixels) and the
   256x192 animated-monster (0 differing pixels) are the meaningful skinning checks.
4. **Blended parts approximate parity**: complex-textured 0.85118 at 256x192 (mean channel
   diff 5.01), 0.95586 at 877x195; material-animation 0.99469 / 0.99842; both high-parity
   figures can still be background-dominated (models cover <1% of the frame).
5. **First post-run check found a real GPU skinning bug** (bone texture unbound from unit 1
   left all skinned vertices at the origin). Fixed in `OpenGLRenderBackend.UploadPose`; bench
   rebuilt and 256x192 and 877x195 runs repeated (`final-256-v2`,
   `final-real-model-877x195-v2`). The earlier 09:29 256x192 run is kept only as a clean
   software-path reference; the 09:56 877x195 clean run and the 09:53 OpenGL playback run are
   superseded.
6. **Background load on the live PC**: v2 256x192 ran with startup 82 s / index 105 s (clean
   09:29 run: 55 s / 72 s), lowering software map FPS (F02 6.9 vs 16.3) and GPU map FPS (F02
   89.4 vs 219.4). The 1034x212 map run and both playback runs also ran under 77-82% load.
   Numbers are single-run samples.
7. **Software map allocations are unchanged** (0.43-5.88 MB/frame) and software maps remain
   below the 60/30 FPS minimums; only the GPU map path is fast.
8. **Map viewport and Avalonia shell are not wired** to the GPU path; map results are offscreen
   bench only (frame-0 static scene, no map animation).
9. **Linux EGL is design-only and unexecuted.** No Linux runner exists in this piece; nothing
   claims Linux rendering works. See `rendering-egl-design-2026-12-29.md`.
10. Not measured: 1920x1080 window; interactive camera latency; cached map switching; GPU
    material/pattern animation; multi-run statistics.

## Agent 1 hand-off

The geometry and texture contract Agent 1's portable core must meet is in
`docs/workbench/agent1-geometry-texture-contract-2026-12-29.md`: contract fields, alpha and
missing-texture rules, skeleton/skin data, material/map evaluation state, and acceptance
checks. The approved contract types in `src/DqixRendering` are unchanged in slice 2.

## Reproduce

```
dotnet build tools\DqixRenderBench\DqixRenderBench.csproj -c Release
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixRenderingBaseline.ps1 -EvidenceDirectory <dir1> -ModelFrames 120 -MapFrames 30 -Width 256 -Height 192
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixRenderingBaseline.ps1 -EvidenceDirectory <dir2> -ModelFrames 120 -MapFrames 30 -Width 877 -Height 195 -SkipMaps
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixRenderingBaseline.ps1 -EvidenceDirectory <dir3> -ModelFrames 120 -MapFrames 30 -Width 1034 -Height 212 -SkipModels
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixPlayback.ps1 -ModelPattern 'z077a_i1' -Seconds 6 -OutJson <sw.json>
DQIX_RENDER_BACKEND=opengl powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixPlayback.ps1 -ModelPattern 'z077a_i1' -Seconds 6 -OutJson <gl.json>
```

## Repo changes in slice 2 (uncommitted until the slice 2 commit)

- `src/DqixRendering.OpenGL/{Gl.cs,WglContext.cs,OpenGLRenderBackend.cs}`: GPU skinning
  (including the bone-texture unit 1 binding fix), context seam, reusable readback.
- `src/DqixDesktop/Models/DqixModelPreview.cs`: `DqixGpuViewport`, env-gated hook, `GpuStatus`,
  clean fallback. `src/DqixDesktop/Models/DqixModelRaster.cs`: animation evaluation and shared
  skin-matrix optimization, `SkinMatricesToFloats`. `src/DqixDesktop/DqixModelResources.cs`:
  pattern cache-hit PNG reuse. `src/DqixDesktop/DqixDesktop.csproj`: links the five rendering
  files into the host build.
- `scripts/{CompileAll2.ps1,DqixHostCompile.ps1,Initialize-DqixSymbolsHelpers.ps1,Initialize-DqixViewerStartup.ps1}`:
  host compiles the rendering sources (C# 5 compatible).
- `scripts/{Measure-DqixRenderingBaseline.ps1,Measure-DqixPlayback.ps1}`: pose/camera/map GPU
  probe, split switches, window size and backend status reporting.
- `tools/DqixRenderBench/{Program.cs,adapter/DqixRenderSceneAdapter.cs}`: poses, skin/skeleton
  export, map scene export, camera args, skeleton stats.
- Docs: `rendering-contract-2026-12-29.md` updated, `agent1-geometry-texture-contract-2026-12-29.md`
  (new), `rendering-egl-design-2026-12-29.md` (new, design only), this file, dashboards
  `dashboard/performance.json` and `dashboard/agent-2.json`.
- No gate, thumbnail suite, exe build or CI run was executed. Host compile and net10 compile
  were run; the probe and scripts ran during measurements.
