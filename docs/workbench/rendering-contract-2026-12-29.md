# Platform-independent rendering contract (Agent 2, 2026-12-29)

Status: first slice. The contract types compile in `src/DqixRendering` (net10.0, no Windows or
System.Drawing dependency). The first GPU backend is `src/DqixRendering.OpenGL`
(OpenGL 3.3 through `opengl32.dll`, no third-party package). The existing software rasterizer
(`DqixModelRasterizer` in `src/DqixDesktop/Models/DqixModelRaster.cs`) stays in place as the
reference, the fallback and the thumbnail generator.

Directive: master directive section 5, AGENT 2 (GPU rendering and performance engineering).

## Scope and boundaries

- The contract describes what a renderer draws: geometry, textures, materials, camera,
  animation state and scene. It does not decode ROM data. Decoding stays in the existing
  verified loaders until Agent 1's portable core exposes the same data.
- No byte identity, texture binding or admission rule changes. The adapter fills the contract
  from already verified `DqixModelPart`, `DqixModelTexture` and `DqixModelMesh` values.
- The contract is shared with: Agent 1 (portable geometry and texture/material representation),
  Agent 3 (viewport interface and animation playback state) and Agent 4 (fidelity checks).
  Changes to these types are contract changes and need the master's agreement.

## Coordinates and conventions

- World space is right-handed, +Y up, same axes and units as the existing decoded model space.
- Camera: `Position`, `Target`, `Up`, vertical field of view in degrees, near, far, aspect.
  `RenderCamera.FromOrbit` uses the same yaw/pitch orbit parameterisation as `DqixModelCamera`.
- Matrices: `System.Numerics.Matrix4x4`, row-vector convention (`v * M`). A GPU backend converts
  to its shader convention on upload; the OpenGL backend uploads each row as a column so GLSL
  computes `M * v` with the same transform.
- Triangle winding: a triangle is front-facing when its vertices are counter-clockwise in a
  Y-up view, exactly as `DqixModelRasterizer.FrontFacing`. Single-sided parts cull back faces;
  double-sided parts draw both faces.
- UV: native texture space, origin at the top-left texel (V down), matching the DS and the
  existing software sampler. Sampling is nearest (point) by default; no filtering is invented.
- Pixels: straight-alpha RGBA8888. `RenderTexture.PixelsRgba` and
  `RenderFrameResult.PixelsRgba` are top row first. The software path uses BGRA internally;
  the adapter swaps R and B and never resamples or rewrites texel values.

## Contract types (`Dqix.Rendering`)

| Type | Purpose | Key fields |
| --- | --- | --- |
| `RenderVertex` | One triangle-list vertex | `Position`, `Normal`, `Uv`, `Color` |
| `RenderPart` | One static drawable surface with one material | `Name`, `Material`, `DoubleSided`, `Visible`, `NativeOpacity`, `Vertices`, `Indices`, optional 4-influence skin arrays |
| `RenderMaterial` | Shading and alpha state of a part | `Texture`, `DiffuseColor` (RGBA, alpha = opacity), `Emissive`, `DoubleSided`, `AlphaMode`, `AlphaCutoff`, UV scale/translate, `Disposition` |
| `RenderTexture` | One verified texture image | `Name`, `Width`, `Height`, `PixelsRgba`, repeat/mirror flags, `Sha256` |
| `RenderAlphaMode` | Transparency class | `Opaque`, `Mask` (alpha cut-out), `Blend`, `Hidden` |
| `RenderCamera` | View state | `Position`, `Target`, `Up`, `FieldOfViewYDegrees`, `Near`, `Far`, `Aspect`; `FromOrbit` |
| `RenderSkeleton` | Fixed joint data for a skinned scene | `JointNames`, `Parent`, `InverseBind`, `RestLocal` |
| `RenderPose` | Per-frame animation state | `ClipName`, `TimeSeconds`, `Frame`, `SkinMatrices` |
| `RenderAnimationClip` | Clip identity and length | `Name`, `DurationSeconds`, `Frames`, `Kind` (`skeletal`, `material`, `pattern`) |
| `RenderScene` | One loaded model or map scene | `Id`, `Name`, `Source`, `SourceSha256`, `SourceCommit`, `BoundsCenter`, `BoundsRadius`, `Parts`, `Materials`, `Textures`, `Animations`, `Skeleton` |
| `RenderFrameOptions` | One frame request | `Width`, `Height`, background RGB, `DrawTextured`, `HonorDoubleSided`, `AlphaBlending` |
| `RenderFrameResult` | One frame result and counters | `PixelsRgba`, `DrawCalls`, `Triangles`, `Vertices`, `PartsDrawn`, `PartsCulled`, `PartsHidden`, `CpuMilliseconds` |
| `RenderUploadStats` | One-time scene upload result | part/material/texture counts, vertex/index/texture bytes, `UploadMilliseconds` |
| `IRenderBackend` | Backend interface | `Name`, `Kind`, `IsInitialized`, `HasScene`, `Initialize`, `DescribeDevice`, `UploadScene`, `RenderFrame`, `ReleaseScene`, `Dispose` |

### Alpha and culling rules carried into the contract

- The adapter classifies each part once at export, from data the existing loader already
  proved: hidden node visibility and `NativeAlpha` 0 become `Hidden`; a resolved texture with
  binary alpha (only 0 and 255) becomes `Mask`; partial alpha, animated opacity or native
  polygon alpha 1..30 with real alpha evidence becomes `Blend`; everything else is `Opaque`.
- A missing texture binding is the existing magenta marker (`#FF00FF`), never a guessed image.
- A flat-colour material carries its expanded native RGB555 colour in `DiffuseColor`.
- `HonorDoubleSided` is true for models, maps and thumbnails; `DoubleSided` comes from the
  verified material/polygon attribute.
- `NativeOpacity` stays on the part for reference; the host folds it into `DiffuseColor.W`.

### Backend selection and software fallback

`RenderBackendSelector` resolves, in order: an explicit argument, the `DQIX_RENDER_BACKEND`
environment value (`opengl|gl|gpu`, `software|sw|fallback`, `auto`), then `Auto`.
`Auto` keeps the existing software renderer until the GPU viewport is wired into the desktop
shell. A host that asks for OpenGL and cannot create a device must fall back to software and
report that fact; it must never fail to show a model because the GPU path is unavailable.

## OpenGL backend: first slice (`src/DqixRendering.OpenGL`)

Implemented and runnable today:

- Offscreen OpenGL 3.3 context through a hidden WGL window (never shown, 1x1, `WS_POPUP`) and a
  framebuffer object; PNG output through `Dqix.Rendering.PngWriter` with no System.Drawing.
- Persistent vertex and index buffers uploaded once per scene (`UploadScene`); camera movement
  and repeated frames only change uniforms and draw.
- GPU texture cache: one texture object per `RenderTexture`; nearest filtering; clamp, repeat
  and mirrored-repeat wrap modes from the texture flags.
- Depth test, per-part backface culling with double-sided override, alpha cut-out via
  `discard`, back-to-front blended parts with depth write off, and opaque-part batching sorted
  by material.
- Per-part bounding-sphere frustum culling against the six clip-space planes of the
  view-projection matrix (culled parts are counted in `RenderFrameResult.PartsCulled`).
- UV scale/translate per material, flat colour and missing-texture materials, and frame
  counters in `RenderFrameResult` (`DrawCalls`, `Triangles`, `PartsDrawn`, `PartsCulled`,
  `PartsHidden`).

Not yet in this slice (next work, tracked in `dashboard/agent-2.json`):

- Vertex-shader skeletal skinning (`RenderSkeleton`/`RenderPose` exist; the OpenGL shader does
  not consume them yet). Skeletal clips are still posed by the existing software skinning or
  will move to the shader in the next slice.
- The software rasterizer's blank-model fallbacks (ignore-alpha retry, turned-yaw edge-on
  camera, first-clip pose when the rest pose collapses) are not in the GPU backend; the
  benchmark shows this on the known-problematic models.
- Spatial partitioning, instanced rendering, asynchronous scene preparation, occlusion
  culling, per-pixel lighting and map scene streaming.
- Wiring the backend into the WinForms model and map viewports and the Avalonia shell. Until
  then the GPU path runs through `tools/DqixRenderBench` and the offscreen comparison in
  `scripts/Measure-DqixRenderingBaseline.ps1`.
- Exact pixel parity with the software rasterizer. Both use nearest sampling and the same
  camera fit; the OpenGL path uses the GPU's polygon rasterisation and fixed-point vertex
  transform, so edge pixels and tie cases can differ. Parity is reported as a measurement, not
  claimed as identical.

## Neutral scene file (`.dqixscene`)

`Dqix.Rendering.RenderSceneBinary` writes and reads one binary file (magic `DQIXSCN1`,
version 1, little-endian) with the scene metadata, materials, RGBA8888 textures, parts
(vertices, indices, optional skin), clip metadata and optional skeleton. The benchmark script
exports one real model through the existing verified loader into this file; `DqixRenderBench`
renders it with the OpenGL backend. No ROM-derived file is committed to the repository.

## Performance rules

- One upload per scene. A camera move or animation frame must not re-run model decoding,
  texture decoding or vertex/index upload.
- The adapter and backends expose per-stage timings; `dashboard/performance.json` records the
  numbers with hardware, scene identity, resolution and commit.
- Cached model/map switching is measured by the host (load from verified cache), not estimated.
