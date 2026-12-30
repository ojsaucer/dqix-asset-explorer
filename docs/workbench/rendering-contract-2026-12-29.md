# Platform-independent rendering contract (Agent 2, 2026-12-29)

Status: approved contract (master sign-off 2026-12-29) with two conditions: `src/DqixRendering`
stays net10.0 with no Windows-only APIs, and the scene types carry every field the loaders
produce without dropping data. This file and the contract types are the sole source of truth
for Agent 3's viewport and Agent 4's fidelity checks; later breaking changes need master
sign-off first. Slice 2 (same date) adds the GPU skeletal-skinning path, map scene export, the
GPU viewport bridge, the Agent 1 geometry/texture hand-off
(`agent1-geometry-texture-contract-2026-12-29.md`), the slice 2 measurements
(`rendering-gpu-slice2-2026-12-29.md`) and the EGL design
(`rendering-egl-design-2026-12-29.md`, design only, unexecuted). Slice 3 (same date) adds
optional additive fields for Agent 1's lost loader data, GPU blank-model fallbacks,
incremental scene updates and the slice 3 measurements (`rendering-gpu-slice3-2026-12-29.md`).
Existing fields and defaults are unchanged.

Directive: master directive section 5, AGENT 2 (GPU rendering and performance engineering).

## Scope and boundaries

- The contract describes what a renderer draws: geometry, textures, materials, camera,
  animation state and scene. It does not decode ROM data. Decoding stays in the existing
  verified loaders until Agent 1's portable core exposes the same data.
- No byte identity, texture binding or admission rule changes. The adapter fills the contract
  from already verified `DqixModelPart`, `DqixModelTexture`, `DqixModelMesh` and evaluated map
  `DqixModelPart` values.
- The contract is shared with: Agent 1 (portable geometry and texture/material representation),
  Agent 3 (viewport interface and animation playback state) and Agent 4 (fidelity checks).
  Any breaking change to these types needs the master's agreement.
- `src/DqixRendering` (contract + scene file + PNG writer) stays net10.0 and contains no Windows
  or System.Drawing API. `src/DqixRendering.OpenGL` is the Windows-executed OpenGL 3.3 backend
  (WGL today, EGL design target for Linux; see
  `docs/workbench/rendering-egl-design-2026-12-29.md`).

## Coordinates and conventions

- World space is right-handed, +Y up, same axes and units as the existing decoded model space.
- Camera: `Position`, `Target`, `Up`, vertical field of view in degrees, near, far, aspect.
  `RenderCamera.FromOrbit` uses the same yaw/pitch orbit parameterisation as `DqixModelCamera`.
  Benchmark GPU frames take `--cam-pos/--cam-target/--cam-fov/--cam-near/--cam-far` straight
  from the software camera so both PNGs share one view.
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
| `RenderPart` | One drawable surface with one material | `Name`, `Material`, `DoubleSided`, `Visible`, `NativeOpacity`, `Indices`, `Vertices`, `SkinJointIndices`/`SkinWeights` (4 or 5 per vertex, empty when static), `ModelName`; optional `NativeDrawOrdinal`, `NativeShapeIndex`, `NativeNodeIndex`, `NativeMaterialIndex`, `NativeDrawOrdinals`, `NativeShapeIndices`, `NativeNodeIndices` |
| `RenderMaterial` | Shading and alpha state of a part | `Name`, `SourceMaterialName`, `Texture`, `DiffuseColor` (RGBA, alpha = opacity), `Emissive`, `DoubleSided`, `AlphaMode`, `AlphaCutoff`, `UvScaleX/Y`, `UvRotation`, `UvTranslateX/Y`, `Disposition`; optional evaluated material fields `ApplyMaterial`, `MaterialR/G/B`, `ApplyAmbient`, `AmbientR/G/B`, `EmissionR/G/B`, `SpecularR/G/B`, `NativeAlpha`, `ApplyNativeOpacity`, `IntrinsicAlphaMode`; optional native words `DiffuseAmbient`, `SpecularEmission`, `PolygonAttr`, `TextureParameters`, `TextureMask`, `PaletteName`, `PaletteBase` |
| `RenderTexture` | One verified texture image | `Name`, `Width`, `Height`, `PixelsRgba`, `RepeatS/T`, `MirrorS/T`, `Sha256`; optional native metadata `Format`, `Parameters`, `OriginalWidth`, `OriginalHeight`, `PaletteIndex`, `PaletteCount`, `Bank`, `Provenance` |
| `RenderAlphaMode` | Transparency class | `Opaque`, `Mask` (alpha cut-out), `Blend`, `Hidden` |
| `RenderCamera` | View state | `Position`, `Target`, `Up`, `FieldOfViewYDegrees`, `Near`, `Far`, `Aspect`; `FromOrbit` |
| `RenderSkeleton` | Fixed joint data for a skinned scene | `JointNames`, `Parent`, `InverseBind`, `RestLocal` |
| `RenderPose` | Per-frame animation state | `ClipName`, `TimeSeconds`, `Frame`, `SkinMatrices` |
| `RenderAnimationClip` | Clip identity and length | `Name`, `DurationSeconds`, `Frames`, `Kind` (`skeletal`, `material`, `pattern`) |
| `RenderScene` | One loaded model or map scene | `Id`, `Name`, `Source`, `SourceSha256`, `SourceCommit`, `BoundsCenter`, `BoundsRadius`, `Parts`, `Materials`, `Textures`, `Animations`, `Skeleton`; optional native scene data `DeclaredBounds`, `UpScale`, `NativeVersion`, `NativeVertexCount`, `NativePolygonCount`, `NativeQuadCount`, `HasEmbeddedTextures`, `SiblingTexture`, `PaletteNames`, `Palettes`, `TexelBlock`, `PaletteBound`, `PaletteConflict`, `Provenance` |
| `RenderFrameOptions` | One frame request | `Width`, `Height`, background RGB, `DrawTextured`, `HonorDoubleSided`, `AlphaBlending`; slice 3 fallback opt-ins `FallbackTwoSidedWhenBlank`, `FallbackIgnoreAlphaWhenBlank`, `FallbackTurnedYawWhenBlank`, `TurnedYaw` |
| `RenderFrameResult` | One frame result and counters | `Width`, `Height`, `PixelsRgba`, `DrawCalls`, `Triangles`, `Vertices`, `PartsDrawn`, `PartsCulled`, `PartsHidden`, `CpuMilliseconds`; slice 3 `HasVisibleGeometry`, `UsedIgnoreAlphaFallback`, `UsedNativeOpacityDisabledFallback`, `UsedTwoSidedFallback`, `UsedTurnedYawFallback`, `RenderAttempts` |
| `RenderUploadStats` | One-time scene upload result | part/material/texture counts, vertex/index/texture bytes, upload milliseconds, texture decode milliseconds |
| `IRenderBackend` | Backend interface | `Name`, `Kind`, `IsInitialized`, `HasScene`, `Initialize`, `DescribeDevice`, `UploadScene`, `RenderFrame(camera, options, pose)`, `ReleaseScene`, `Dispose` |
| `IRenderSceneUpdateBackend` | Optional incremental update interface | `UpdateScene(scene)` applies changed materials, textures and per-vertex UVs without re-uploading unchanged buffers; falls back to `UploadScene` when structure changes |

### Geometry and texture hand-off for Agent 1

This is the part of the contract Agent 1's portable representation must line up with:

- **Geometry**: triangle lists only, already expanded from native quads/strips by the loader.
  `RenderPart.Vertices` holds one `RenderVertex` per vertex and `RenderPart.Indices` indexes
  them (three indices per triangle). Positions and normals are single-precision floats in the
  existing decoded model space (right-handed, +Y up); UVs are two floats in native texture
  space (origin top-left, V down). Vertex `Color` is (1,1,1,1) today; native colour tracks are
  not per-vertex data. Vertex colours, normals and UVs are copied exactly as decoded; no
  decimation, welding, re-ordering or UV flipping. For skinned animated models the exported
  positions are the raw bind positions (`DqixModelMesh.BindPositions`), not the rest-posed
  part positions; the pose matrices place them (see skeleton below).
- **Textures**: `RenderTexture` carries `Width`, `Height`, straight-alpha RGBA8888
  (`PixelsRgba`, top row first), wrap flags `RepeatS/RepeatT/MirrorS/MirrorT`, a `Name`
  (the resolved file name) and the verified `Sha256` of the source PNG. The adapter swaps R/B
  from the software path's BGRA buffer and never resamples, pads, mipmaps or filters. A
  missing texture binding is the magenta marker (`#FF00FF`) with `Disposition =
  "missing-texture"`, never a guessed image. Texture alpha classification is shared with the
  preview through `DqixModelRasterizer.RenderCore` (slice 3): a drawable `NativeAlpha==0` part
  is `Hidden`; `NativeAlpha` 1..30 with alpha evidence scales texel alpha and is `Blend`;
  `part.HasAlpha` is `Blend`; everything else is `Opaque`. The earlier export-only
  `DqixExportMaterialAlpha.Classify` MASK/all-hidden rule did not match preview frames.
- **Materials**: one `RenderMaterial` per unique (material name, texture, RGBA, alpha mode,
  double-sided) combination. Flat colour materials use expanded native RGB555 in
  `DiffuseColor`; textured materials use white × texture; `NativeOpacity` stays on the part.
  UV scale/translate and rotation fields exist for material animation; the static adapter
  writes identity (1,1 / 0 / 0) because BTA0/BTP0 animation is evaluated by the CPU software
  path today and re-exported per frame by the viewport bridge for material-animated models.
- **Legend (dispositions)**: `textured`, `flat-color`, `missing-texture`; hidden parts stay in
  `RenderScene.Parts` with `Visible=false` or `AlphaMode=Hidden` so fidelity checks can count
  them.
- **Skeleton (for Agent 1 / 3)**: `RenderSkeleton.JointNames`, `Parent` (-1 root),
  `InverseBind` and `RestLocal` in the same row-vector `Matrix4x4` convention. `RestLocal` of a
  root joint already includes the loader's `JointStaticAbove` transform. `RenderPose.
  SkinMatrices` are the final object-space skin matrices: `inverseBind * world` from
  `DqixModelSkin.ComputeSkinMatrices`, then multiplied by `InstanceWorld` so raw bind positions
  map directly to the same world the software renderer draws. `SkinJointIndices` and
  `SkinWeights` carry up to five native influences per vertex (array length tells 4 or 5 per
  vertex; the loader already normalised the weights; slice 3 exports all five instead of
  renormalising top four, which changed posed silhouettes).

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
Current behaviour (slice 3):

- **Default / `Auto` / `software`**: the existing software rasterizer (`DqixModelRasterizer`)
  is the default for the desktop model viewport and the reference for all comparisons.
- **`DQIX_RENDER_BACKEND=opengl`**: the model viewport (`DqixModelBrowser` in
  `src/DqixDesktop/Models/DqixModelPreview.cs`) renders through `DqixGpuViewport` ->
  `OpenGLRenderBackend` (hidden WGL window + offscreen FBO, no visible window). The bridge
  uploads the verified mesh as a contract scene once per model, uploads skin matrices per frame
  for skeletal animation, copies the RGBA result into the existing BGRA frame and reuses the
  existing bitmap/surface presentation. `GpuStatus` reports the device in use.
- **Clean fallback**: if context creation, shader setup, scene upload or a frame throws, the
  bridge records the reason in `GpuStatus` and the viewport renders that frame with the
  software path; it never crashes or leaves a blank viewport. Blank-model fallbacks now run
  inside the GPU backend's attempt chain (normal, native opacity off, ignore alpha, two-sided
  repeats; the preview keeps ownership of the edge-on camera turn and the first-clip pose
  fallback). A blank frame after the chain stays a GPU frame and is handed to the preview's
  blank-rest logic, not to software. Material animation (BTA0/BMA0/BTP0): the preview still
  evaluates the frame on the CPU with `DqixModelSkin.ApplyMaterialAnimation`, then updates only
  changed materials, pattern textures and UVs in place through `IRenderSceneUpdateBackend`
  (`UpdateScene`); vertex/index buffers and unchanged textures stay on the GPU and skeletal
  skinning stays on the GPU. `GpuStatus` says "CPU material evaluation + incremental scene
  update". This is still CPU evaluation, not a GPU material shader.
- The bench probe (`tools/DqixRenderBench`) accepts `--backend opengl` and rejects `software`
  (exit 3) because the software path is the existing `DqixModelRasterizer`, measured by the
  baseline script.

## OpenGL backend (`src/DqixRendering.OpenGL`)

Implemented and executed on Windows:

- Offscreen OpenGL 3.3 context through a hidden WGL window (never shown, 1x1, `WS_POPUP`) and a
  framebuffer object; PNG output through `Dqix.Rendering.PngWriter` with no System.Drawing.
  The context seam is `IGlContext` (`Create`, `MakeCurrent`, `GetProc`, `IsCurrent`) so a second
  platform context can be added without touching the renderer.
- Persistent vertex and index buffers uploaded once per scene (`UploadScene`); camera movement
  and repeated frames only change uniforms and draw. The vertex format is 20 floats per vertex:
  position 3, normal 3, UV 2, colour 4, skin joints 4, skin weights 4 (the last two are zero for
  static parts).
- **GPU skeletal skinning**: skeleton uploaded with the scene (inverse bind and rest local,
  root `JointStaticAbove` baked in); `RenderPose.SkinMatrices` are uploaded per frame into a
  small RGBA32F bone texture (texture unit 1, fetched with `texelFetch` in the vertex shader);
  skinned parts apply four weighted bone matrices and skip the rest-pose bounding-sphere cull
  because their bounds move with the pose. With no pose the rest matrices from the skeleton are
  used.
- GPU texture cache: one texture object per `RenderTexture`; nearest filtering; clamp, repeat
  and mirrored-repeat wrap modes from the texture flags.
- Depth test, per-part backface culling with double-sided override, alpha cut-out via
  `discard`, back-to-front blended parts with depth write off, and opaque-part batching sorted
  by material.
- Per-part bounding-sphere frustum culling for static parts against the six clip-space planes
  of the view-projection matrix (culled parts are counted in `RenderFrameResult.PartsCulled`).
- UV scale/translate per material, flat colour and missing-texture materials, and frame
  counters in `RenderFrameResult` (`DrawCalls`, `Triangles`, `PartsDrawn`, `PartsCulled`,
  `PartsHidden`). `OpenGLRenderBackend.BoneCount` reports uploaded joints.
- **Reusable frame result and readback**: `RenderFrame` returns one reusable
  `RenderFrameResult` and reuses its managed pixel buffers and one native `glReadPixels` buffer
  across frames. Callers must copy pixels before the next `RenderFrame` call (the viewport
  copies into its own BGRA frame, the bench writes its PNG after the loop). After the one-time
  allocation for a new frame size, per-frame managed allocation is near zero (measured in the
  slice 2 report).

Not yet in this slice:

- GPU material/pattern animation (BTA0/BMA0/BTP0) and the software rasterizer's blank-model
  fallbacks (ignore-alpha retry, turned-yaw edge-on camera, first-clip pose) inside the GPU
  backend; the viewport handles blank frames by falling back to software for that frame.
- Spatial partitioning, instanced rendering, asynchronous scene preparation, occlusion
  culling, per-pixel lighting and map scene streaming. Map scenes are uploaded once as a static
  multi-part scene (frame-0 evaluated geometry); map animation stays on the software path.
- Wiring the GPU path into the WinForms map viewport (`DqixMapViewPanel`) and the Avalonia
  shell. The model viewport is wired behind `DQIX_RENDER_BACKEND=opengl`; maps are measured
  through the bench at real map-canvas resolution.
- Exact pixel parity with the software rasterizer. Both use nearest sampling and the same
  camera; the OpenGL path uses the GPU's polygon rasterisation and fixed-point vertex
  transform, so edge pixels and tie cases can differ. Parity is reported as a measurement, not
  claimed as identical.
- Linux execution. The EGL context is a design target only; see
  `docs/workbench/rendering-egl-design-2026-12-29.md`. It is unexecuted and no Linux rendering
  is claimed. GLX is not in the critical path.

## Neutral scene file (`.dqixscene`) and pose file (`.dqixposes`)

- `Dqix.Rendering.RenderSceneBinary` writes and reads one binary file (magic `DQIXSCN1`,
  version 1, little-endian): scene metadata, bounds center/radius, materials, RGBA8888
  textures, parts (vertices, indices, optional skin joint/weight arrays), clip metadata and an
  optional skeleton (`JointNames`, `Parent`, `InverseBind`, `RestLocal` as 16 floats per
  matrix). `tools/DqixRenderBench/adapter/DqixRenderSceneAdapter.cs` exports a verified model
  (`ExportScene`, with skin/skeleton when the model has clips and a usable skeleton) or a
  frame-0 evaluated map part list (`ExportMapScene`). No ROM-derived file is committed.
- `.dqixposes` (magic `DQIXPOS1`, version 1, little-endian): `int version=1`, `int frameCount`,
  `int jointCount`, then `frameCount * jointCount * 16` float32 values, row-major (M11..M44,
  translation in M41..M43, 16 floats per joint per frame). Frames come from
  `DqixModelSkin.SkinMatricesToFloats`, which applies the same clip-0, 60 fps, smooth timing
  and `InstanceWorld` transform the software loop uses, so the GPU's last frame matches the
  software last frame for the same clip time. The bench cycles frames when `--poses` is given.

## Slice 3 optional contract fields (Agent 1 gaps)

All fields below are additive with defaults that mean "not provided"; existing consumers and
old v1 `.dqixscene` files still work. The trailing scene-file extension block (`DXS2` magic
`0x32535844`, extension version 1) carries them when present; the reader parses it only when
bytes remain.

- **`RenderScene`**: `DeclaredBounds` (6 floats: x/y/z min and size), `UpScale`,
  `NativeVersion`, `NativeVertexCount`, `NativePolygonCount`, `NativeQuadCount`,
  `HasEmbeddedTextures`, `SiblingTexture`, `PaletteNames`, `Palettes`, `TexelBlock`,
  `PaletteBound`, `PaletteConflict`, `Provenance`.
- **`RenderPart`**: `NativeDrawOrdinal`, `NativeShapeIndex`, `NativeNodeIndex`,
  `NativeMaterialIndex` (scalar = value when exactly one native draw maps to the part, else -1),
  and per-draw arrays `NativeDrawOrdinals`, `NativeShapeIndices`, `NativeNodeIndices` in native
  render-script order. `SkinJointIndices`/`SkinWeights` export 5 influences per vertex when
  native data has 5 (4 accepted by the backend for older scenes).
- **`RenderMaterial`**: evaluated material/animation state `ApplyMaterial`, `MaterialR/G/B`,
  `ApplyAmbient`, `AmbientR/G/B`, `EmissionR/G/B`, `SpecularR/G/B`, `NativeAlpha`,
  `ApplyNativeOpacity`, `IntrinsicAlphaMode`; native raw words and palette binding
  `DiffuseAmbient`, `SpecularEmission`, `PolygonAttr`, `TextureParameters`, `TextureMask`,
  `PaletteName`, `PaletteBase` (raw bits carried unchanged; zero/empty means not provided).
- **`RenderTexture`**: `Format`, `Parameters`, `OriginalWidth`, `OriginalHeight`,
  `PaletteIndex`, `PaletteCount`, `Bank`, `Provenance` (defaults `Format=-1`, `PaletteIndex=-1`,
  empty strings).
- **`RenderFrameOptions`**: `FallbackTwoSidedWhenBlank`, `FallbackIgnoreAlphaWhenBlank`,
  `FallbackTurnedYawWhenBlank`, `TurnedYaw`; **`RenderFrameResult`**: `HasVisibleGeometry`,
  `UsedIgnoreAlphaFallback`, `UsedNativeOpacityDisabledFallback`, `UsedTwoSidedFallback`,
  `UsedTurnedYawFallback`, `RenderAttempts`.
- **Update interface**: `IRenderSceneUpdateBackend.UpdateScene(RenderScene)`; the OpenGL backend
  implements it. It keeps unchanged vertex/index buffers and textures and accepts 4- or
  5-influence skin arrays.

## Performance rules

- One upload per scene for static geometry and maps. A camera move or skeletal pose frame must
  not re-run model decoding, texture decoding or vertex/index upload; material-animated
  viewport meshes use incremental `UpdateScene` (changed materials, pattern textures and UVs
  only; CPU evaluation remains).
- Frame readback must reuse one result and one native buffer; per-frame managed allocation is
  measured by the probe (`allocatedBytesPerFrame`).
- The adapter and backends expose per-stage timings; `dashboard/performance.json` records the
  numbers with hardware, scene identity, resolution and commit.
- Cached model/map switching is measured by the host (load from verified cache), not estimated.
  Pattern-frame PNGs are reused from the verified cache on a cache hit instead of being decoded
  and PNG-encoded again.
