# Geometry and texture contract for Agent 1 (Agent 2 hand-off, 2026-12-29)

Status: hand-off requirements for Agent 1's portable geometry and texture representation.
This document does not change the approved contract in
`docs/workbench/rendering-contract-2026-12-29.md`; the types in `src/DqixRendering/RenderContract.cs`
stay as approved (net10.0, no Windows-only APIs, no dropped loader fields). Agent 1's core
must be able to feed the same `RenderScene` values that the Windows adapters fill today
(`tools/DqixRenderBench/adapter/DqixRenderSceneAdapter.cs` and `DqixGpuViewport.BuildScene` in
`src/DqixDesktop/Models/DqixModelPreview.cs`).

## What the rendering contract consumes

| Contract field | Source today | Requirement for Agent 1 |
| --- | --- | --- |
| `RenderPart.Vertices[i].Position` | `DqixModelPart.Positions` (static) or `DqixModelMesh.BindPositions` (skinned) | float32 model-space positions, right-handed, +Y up, decoded units, no decimation or reordering. For skinned meshes export the raw bind positions, not the rest-posed positions. |
| `RenderPart.Vertices[i].Normal` | `DqixModelPart.Normals` | float32 normals copied exactly when present. |
| `RenderPart.Vertices[i].Uv` | `DqixModelPart.UV` | two float32 values, native texture space, origin top-left, V down. Never flip V, wrap, swap or atlas-remap UVs. |
| `RenderPart.Vertices[i].Color` | `(1,1,1,1)` | no per-vertex colour today; native colour tracks are animation state, not vertex data. Keep the field. |
| `RenderPart.Indices` | `DqixModelPart.Indices` | triangle list, three indices per triangle, already expanded from native quads/strips. Out-of-range or incomplete triangles are dropped; degenerate runs with no triangle are counted, not silently turned into fake geometry. |
| `RenderPart.DoubleSided` | `DqixModelPart.DoubleSided` | verified material/polygon culling flag, unchanged. |
| `RenderPart.Visible` | `!DqixModelPart.HiddenByNodeVisibility` | hidden parts stay in the scene with `Visible=false`; do not delete them, so fidelity checks can count them. |
| `RenderPart.NativeOpacity` | `NativeAlpha` 0..31 | preserve the native 0..31 opacity; the renderer folds it into material alpha. |
| `RenderMaterial.DiffuseColor` | flat RGB555 expanded (`FlatR/G/B`) or white | flat colour materials carry expanded native RGB555; textured materials use white and sample the texture. |
| `RenderMaterial.Disposition` | adapter alpha/classification pass | one of `textured`, `flat-color`, `missing-texture`; hidden stays represented through `Visible`/`AlphaMode`. |
| `RenderMaterial.AlphaMode` | `DqixExportMaterialAlpha.Classify` | `Opaque`, `Mask`, `Blend` or `Hidden` using the shared rule (see below). |
| `RenderMaterial.DoubleSided`, `SourceMaterialName`, `Name` | part material data | preserved for batching and traceability. |
| `RenderMaterial.Texture` | verified resolved texture | index into `RenderScene.Textures`, or `-1` for flat colour. |
| `RenderTexture` | `DqixModelTexture` | `Width`, `Height`, straight-alpha RGBA8888 top-row-first `PixelsRgba`, wrap flags `RepeatS/RepeatT/MirrorS/MirrorT`, resolved `Name`, `Sha256` of the verified source PNG. Width/height must stay native (no resampling, padding, mipmaps or filtering). |
| `RenderScene` identity | caller | `Id`, `Name`, `Source`, `SourceSha256`, `SourceCommit`, bounds center/radius copied from verified data. |

## Alpha and missing-texture rules

These rules are shared with the software preview and the export path. Agent 1 must expose
the inputs, not change the rule:

- `Hidden`: hidden node visibility, or `NativeAlpha == 0`.
- `Mask`: resolved texture alpha is binary (only 0 and 255).
- `Blend`: partial texture alpha, animated opacity, or native polygon alpha 1..30 with real
  alpha evidence (`part.HasAlpha` or `tex.HasAlphaEvidence`).
- `Opaque`: everything else.
- A missing texture binding is the magenta marker `#FF00FF` with
  `Disposition = "missing-texture"`. Never substitute a guessed image or a blank texture.
- Texture alpha is inspected with the same texel test as `DqixExportMaterialAlpha.TextureStats`
  (any alpha, partial alpha, zero alpha); the adapter only swaps B and R from the software
  BGRA buffer.

## Skeleton and skin data

GPU skeletal skinning (slice 2) needs these per-mesh values from Agent 1's portable model:

- `JointNames`, `JointParent` (`-1` for root), `JointInverseBind`, `JointRestLocal`, and
  `JointStaticAbove` (the root rest local includes it).
- `BindPositions` shared by every drawable part, `InfluenceCount`, `InfluenceJoint` and
  `InfluenceWeight` (up to five influences per vertex stored at stride five), and
  `InstanceWorld`.
- `Clips` with name, duration and frame count. The current timing rule used by both the
  software loop and pose export is clip 0, 60 fps,
  `seconds = (frame / 60) % max(0.02, duration)`, `smooth = true`.
- `DqixModelSkin.Supported(mesh)` gates GPU skinning. A skinned part is usable on the GPU only
  when every drawable part has the full shared bind vertex count (and either the same normal
  count or no normals). When that does not hold, keep the data but let the renderer stay on the
  static/software path.
- Contract skin output: `RenderPart.SkinJointIndices` and `RenderPart.SkinWeights` are four per
  vertex, top four weights by value, renormalised to sum to 1. The fifth native influence is
  dropped only at this contract boundary; Agent 1 must keep all native influences in its core.
- Pose output: `RenderPose.SkinMatrices` are final object-space matrices
  (`inverseBind * world`, multiplied by `InstanceWorld`) so raw bind positions map to the same
  world the software renderer draws. `DqixModelSkin.SkinMatricesToFloats` is the reference.

## Material animation and map scenes

- **Material animation (BTA0/BMA0/BTP0)**: the current viewport evaluates the frame's material,
  UV and pattern state on the CPU with `DqixModelSkin.ApplyMaterialAnimation` before exporting
  the scene. `RenderMaterial` already carries `UvScaleX/Y`, `UvRotation`, `UvTranslateX/Y`; the
  static adapter writes identity. Agent 1 should expose the evaluated per-frame part/material
  state (or the tracks that produce it) without dropping the native track data. GPU material
  animation is not implemented in slice 2.
- **Map scenes**: `DqixRenderSceneAdapter.ExportMapScene` receives the frame-0 evaluated
  `DqixModelPart` list from `DqixAreaScenes` with explicit bounds. Map parts follow the same
  geometry/texture/alpha rules; maps have no skeleton. Pattern/UV/colour tracks stay with the
  software/evaluator side for now; their evaluated frame-0 state must be present in the parts.

## Agent 1 acceptance checks

1. Every model and map pick used by the baseline produces the same part count, vertex count,
   triangle count, texture count and texture pixel bytes (after the adapter's R/B swap) as the
   existing verified loaders; no texture is resampled or dropped.
2. Positions, normals and UVs compare bit-for-bit equal to the current loader output for static
   geometry; for skinned geometry `BindPositions` and all native influences survive in the core.
3. Every texture keeps its verified SHA-256, wrap/mirror flags and native dimensions; missing
   bindings stay `missing-texture` with the magenta marker.
4. Hidden parts and `NativeAlpha`/`NativeOpacity` survive; alpha classification matches
   `DqixExportMaterialAlpha.Classify` on the benchmark set.
5. Skeleton arrays and clip metadata match the current loader; pose export matches
   `SkinMatricesToFloats` within float32 rounding.
6. No ROM-derived pixels, scenes or caches are committed; only authored source/tests/docs.

## Known gaps in the current Windows adapter (not Agent 1 requirements)

- The viewport adapter (`DqixGpuViewport.BuildScene`) duplicates the scene-building code of
  `DqixRenderSceneAdapter`; it should be replaced by one shared adapter once Agent 1's core
  exists.
- Material-animated meshes re-export and re-upload the scene every frame in the viewport
  (measured slower than software playback in slice 2). This is a renderer limitation, not a
  reason to drop material data in the portable core.
- The GPU backend does not carry the software rasterizer's blank-model fallbacks and does not
  match software pixels exactly; parity numbers are measurements, not identity claims.
