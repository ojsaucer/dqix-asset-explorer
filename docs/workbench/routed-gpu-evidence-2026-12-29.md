# Routed GPU Evidence — 2026-12-29

## Parity harness setup

`scripts/Test-DqixRoutedGpuParity.ps1` fixes the prior harness setup faults:

- Temporary decoded-model cache is under the prepared workspace's
  `VIEWER_USER_DATA/routed-parity-*` directory, so it remains within the workspace.
- The harness creates that directory through `DqixViewerStartup.PrivateWorkspaceFolder`,
  which establishes the required current-user ACL before model loading.
- `DQIX_COMPILE_CACHE` points to a persistent compile cache containing atomically published
  helper assemblies. The no-cache path had produced `BadImageFormatException` while loading
  `dqix-symbols-nocache.dll`; the cached helper load succeeded.

The parity run completed and returned exit code 0. Model and map data were read from the
prepared workspace; generated caches were removed after the run. No ROM was written.

## Fresh pixel parity

GPU output was compared pixel-for-pixel with the software rasterizer at 877×195 for static
models and 1034×212 for maps. Similarity is `1 - differing pixels / total pixels`; the
accepted floor is 0.90.

| Routed preview | Sample | Similarity | Differing pixels | Mean absolute channel difference |
| --- | --- | ---: | ---: | ---: |
| Large static model | `chara_sub/e001` | 0.99872 | 219 | 0.0324 |
| Large static model | `chara_sub/s002` | 0.99970 | 52 | 0.0117 |
| Large static model | `chara_sub/s003` | 0.99994 | 11 | 0.0022 |
| Large static model | `chara_sub/s015` | 0.99975 | 42 | 0.0142 |
| Large static model | `chara_sub/s011` | 0.99968 | 55 | 0.0228 |
| Map | `B01M05` | 0.99164 | 1832 | 0.1821 |
| Map | `Z01M01` | 0.99521 | 1051 | 0.0960 |
| Map | `D04M02` | 0.99824 | 386 | 0.0746 |
| Map | `S03` | 0.99324 | 1481 | 0.0979 |
| Map | `Z05M01` | 0.99491 | 1116 | 0.0599 |

All ten samples used the GPU renderer successfully and exceeded the 0.90 floor.

## Model routing checks

The parity harness exercised the browser's `GpuRenderingRequested` method with a real decoded
model result and `DQIX_RENDER_BACKEND=auto`:

| Runtime case | Selected backend | Diagnostic reason | Result |
| --- | --- | --- | --- |
| `chara_sub/e001`, 596 triangles and 6 parts, no active playback | GPU | `GPU selected: large complex static preview (596 triangles, 6 parts)` | Passed |
| Same model with active animation | Software | `software selected: animation playback is active` | Passed |

The map UI routing checks remain as recorded by commit `e73c909`: automatic map preview uses
GPU; `software` and `opengl` environment overrides choose their requested backend; a forced
GPU initialization failure draws with software and records the failure reason.

## F02 first-frame timing

`scripts/Measure-DqixMapFirstFrame.ps1` measured the real map panel with a requested
1920×1080 top-level window. Windows clamped that window to a 1278×684 client area; both
backends used the same actual client size. Cold total is wall time from `SelectMap("F02")`
through the posted first frame. Warm is a second `FitView` render on the same panel, with the
scene and GPU context already resident. Scene load and renderer-frame time are panel timings;
GPU context creation and shader compile/link are substeps of the cold GPU renderer-frame time.

| Backend | State | End-to-end total | Scene load | Renderer frame | Context creation | Shader compile/link |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| GPU | Cold | 12,692.896 ms | 10,679.000 ms | 1,711.572 ms | 697.824 ms | 279.326 ms |
| Software | Cold | 8,631.569 ms | 8,285.000 ms | 104.496 ms | 0 ms | 0 ms |
| GPU | Warm | 236.529 ms | 0 ms | 228.180 ms | 0 ms | 0 ms |
| Software | Warm | 70.375 ms | 0 ms | 34.238 ms | 0 ms | 0 ms |

These are measured samples, not a claim that GPU is faster: GPU cold was 4.061 s slower and
warm was 166.154 ms slower on this F02 map at the actual client size. No playback FPS sample
was taken in this turn.

## Warm static-map frame profile and resident-scene update

The allowed warm-frame profile was taken on F02 at 1278×684 client size (1300×740 requested).
The machine was busy with other agent work, so this is a **contaminated sample**, not a clean
performance result. This profile was captured before the resident-scene guard below.

| Warm-frame step | Cost |
| --- | ---: |
| Scene evaluation | 0.217 ms |
| Scene build | 0 ms |
| Scene update | 62.294 ms |
| Texture upload | 0 ms |
| Geometry upload | 0 ms |
| Context creation | 0 ms |
| Shader compile/link | 0 ms |
| Frame setup | 0.002 ms |
| Draw | 26.040 ms |
| Readback | 59.604 ms |
| Readback copy | 4.724 ms |
| Pixel copy | 10.361 ms |
| Bitmap conversion | 1.966 ms |
| UI dispatch after renderer frame | 2.917 ms |

The renderer-frame total was 327.755 ms; the end-to-end warm sample was 359.322 ms. The
instrumented renderer steps sum to 165.208 ms, leaving 162.547 ms inside the renderer frame
unaccounted by the current step timers. The 31.567 ms difference between end-to-end and panel
frame includes scheduling and event-pump time. These times describe the pre-change busy sample
only.

The static map path now keeps its scene, GPU buffers, textures and shader resident across
unchanged frames. Before calling the existing incremental scene update, it checks source part
and geometry/UV/index collection identity plus the material, visibility and texture-key state;
unchanged frames skip `UpdateScene`, and changed state continues through the existing update or
rebuild path. This replaces a full per-vertex/per-index comparison on every warm draw with a
per-part state check. Map evaluation is frame-zero; phase, texture, UV, material and visibility
changes still invalidate the match. Public viewport entry points and backend routing are
unchanged. The focused map suite passed 178 checks after this change.

Fresh routed parity was rerun after the resident-scene change. The five static model and five
map similarities in the tables above are from that run; all ten were at or above the unchanged
0.90 floor. The runtime routing check again selected GPU for `chara_sub/e001` (596 triangles,
6 parts, static) and software for that model during active animation. No post-change timing or
FPS sample was taken while another agent's gate was running.

## Full gate attempt

The full gate was started with `DQIX_COMPILE_CACHE` unset. It declared 156 suites; before
the run was stopped, 72 suites had ended: 64 passed, 2 failed, and 6 skipped. The gate-managed
desktop build completed with zero errors. This was an incomplete gate run and is not a pass.

The same error occurred twice, so the run was stopped under the requested stop rule:

- `Test-DqixResourceIncremental.ps1`: `Invoke-DqixIncrementalResourcePreparation : Exception calling "Apply" with "5" argument(s): "Unable to remove the file to be replaced."`
- `Test-DqixStageWiringTwoD.ps1`: `Exception calling "RunManifest" with "7" argument(s): "Unable to remove the file to be replaced."`

Another full gate was observed running concurrently in a separate Agent 3 worktree. That may
have contributed to file contention, but causation is not proven. The gate with
`DQIX_COMPILE_CACHE` set was not started because the same failure reason had already occurred
twice.
