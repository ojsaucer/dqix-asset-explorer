# Animation in model exports: research and specification

Date: 2026-12-27. Author: Agent 3 (coverage ledger and CI).
Branch: `work/agent3-ledger-ci-2026-12-26`. Base: `7f5b15a5`.
`release/v1.0-integration` is at `dd89b9c4`. Agent 2 has not merged `7f5b15a5` yet, so
`dd89b9c4` is the parent of this branch head and the base stays `7f5b15a5`.

Request from Jay, 2026-12-27: "We're also going to need to add animations to exports as well, for
both mesh animations and material animations."

This is a research and specification document only. It changes no product code, no ledger and no
executable. It reads no ROM and holds no ROM-derived asset. All measurements below come from the
repository, from Jay's other repositories, or from public specifications.

## 0. Short answer

- **The request premise needs two corrections.**
  1. glTF and GLB already carry a skeletal clip. `DqixGltfExport` reads the clip selected in the
     model preview (native `DqixNsbca` reader) and writes one glTF animation with `STEP` samplers at
     **30 fps**. It is not the rest pose when a clip is selected. It is rest when no clip is
     selected. OBJ carries no animation.
  2. There is no format named "PTA0" in the code or in Jay's reference repositories. The preview
     note names `BTA0` (the `SRT0` section, NSBTA) for UV SRT and `BTP0` (the `PAT0` section, NSBTP)
     for pattern frames. NSBMA (`BMA0`, `MAT0` section) holds colour and alpha.
- **glTF 2.0 core** animates only node translation, rotation, scale and morph weights. That carries
  skeletal clips fully, and it is what Blender imports as Actions.
- **UV SRT and colour/alpha** need `KHR_animation_pointer` (ratified). It can animate
  `KHR_texture_transform` offset/rotation/scale and `baseColorFactor`/`emissiveFactor`. Blender 5.3
  imports these. Viewers without the extension ignore them.
- **Texture/pattern swap (BTP0) cannot be animated in glTF.** Texture index is immutable in the
  glTF Object Model. `KHR_materials_variants` is a static, viewer-chosen variant, not a timeline
  channel. The flipbook stays a sidecar (`.materials.json` + per-key PNG), with variants as an
  optional addition, or needs an atlas repack later.
- **OBJ cannot carry any animation.** It has no skin, hierarchy or time channel. Keep OBJ at rest
  pose and state the limit in the bundle and the export UI.
- **Recommended first implementation:** export all attached skeletal clips from the native reader at
  60 Hz with `LINEAR` interpolation (hemisphere-stable quaternions) instead of the current 30 Hz
  `STEP`; add `KHR_animation_pointer` channels for BTA0 UV SRT and BMA0 colour/alpha, merged into
  each skeletal clip animation; keep BTP0 as sidecar + PNG; leave OBJ static. See sections 5 to 8.

## 1. Sources used

Jay's standing rule applies: his other repositories are read first.

| Ref | Repository and pin | Files used |
| --- | --- | --- |
| R1 | `Code Projects/dq9recomp/dqix-decomp`, branch `decomp-matching`, commit `38774452e47100a53ec596ae530866bba62df386` (GitHub `ojsaucer/dqix-decomp`). Code is the USA release. | `include/Graphics/NSBXX/NSBXX.h` (`NSBXXAnimationJAC`, `MAM`, `MAT`, `MPT`), `include/Graphics/NSBXX/Animation.h`, `src/Graphics/NSBXX/JAC.cpp`, `MAM.cpp` (`GetColorFromMaterialAnimation`, `MAMAnimationProcessingCallback`), `MAT.cpp` (`SampleScalarFromMATTrack`, `SampleSinCosFromMATTrack`, `CalculateTextureTransformFromMAT`), `MPT.cpp`, `AnimationProcessing.cpp`, `Animation3D.cpp`, `PatternAnimation.cpp`, `RenderCommandProcs.cpp` (`CreateTextureMatrix_v0_*`, `_v2_*`). |
| R2 | `3ds-dq9/DQ9-Modern-3DS-main`, commit `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` (GitHub `ojsaucer/DQIX-3DS`). Measurements are from the European release (`YDQP`); code references are the USA decomp. | `references/wiki/NSBMD.md`, `references/wiki/NSBTA-and-NSBMA.md`, `references/wiki/NSBTP.md`, `docs/re/ASSET_FORMATS.md`. |
| R3 | Earlier research in this repository. | `docs/workbench/DQIX-MODEL-ANIMATION-RESEARCH.md`, `DQIX-MODEL-ANIMATION-PHASE1-PLAN.md`, `DQIX-MODEL-ANIMATION-PHASE1-INTERFACES.md`, `effect-visibility-material-animation-2026-12-24.md`, `model-export-obj-gltf-glb-2026-12-21.md`, `handoff-agent2-vis04-vis06.md` (VIS-04 decision, 2026-12-12), `docs/specs/nsbca.md`, `nsbma.md`, `nsbta.md`, `nsbtp.md`, `docs/workbench/coverage-ledger-summary.md` (schema 3). |
| R4 | Public specifications, read 2026-12-27. | Khronos glTF 2.0 specification and glTF 2.0 Asset Object Model (mutable and immutable property lists); `KHR_animation_pointer` README (ratified); `KHR_texture_transform` README; `KHR_materials_variants` README; Blender 5.3 manual "glTF 2.0" (published 2026-12-15); Blender glTF-Blender-IO importer (`animation_pointer.py`). |
| R5 | This repository code at `7f5b15a5`. Line numbers below are from `7f5b15a5`. | `src/DqixDesktop/DqixModelResources.cs` (`DqixNsbca` 8234, `DqixAnimationFormats` 3435, `DqixMaterialAnimation` 9843, `DqixGltfExport` 10072 (`ExportCore` 10162, `AnimationJson` 11160), `DqixNsbmdExport` 7099, model loading 2550-2720), `Models/DqixModelRaster.cs` (`ApplyMaterialAnimation` 1314, `DqixModelSkin.SampleRate` 1526, `InterpolateSmooth` 1716), `Models/DqixModelGeometry.cs`, `Models/DqixModelPreview.cs` (export calls 4810-4860), `Maps/DqixAreaScenes.cs` (`ReadMaterialTracks` 101, `ReadPatterns` 848), `Player/DqixPlayerStage1.cs`, `Export/DqixCovGapExports.cs`, `Shell/AnimationsPage.cs`, `DqixTextureViewer.cs`, `tests/workbench/blender/Validate-DqixModelExports.py`, `tests/workbench/blender/Export-DqixModelSamples.ps1`. |

The other repositories in the source register (`ZevyaDev/dqix-decomp-kit`, `DQIX/dqix-decomp`,
`recompsmith/Dragon-Quest-IX-Modern`, `birabittoh/DQ9Recompiled`, `sackchief/dqix-enhanced`) wrap or
duplicate R1 and R2. No rule in this document depends on them alone.

Format naming: in this document "NSBCA" names the format and "BCA0" its container signature. The
same pattern applies to NSBTA/BTA0, NSBMA/BMA0 and NSBTP/BTP0. "Skeletal clip" is the mesh
animation Jay asked about.

## 2. What animation data exists and what is decoded today

### 2.1 Corpus size (ledger schema 3)

Source: `docs/workbench/coverage-ledger.csv` and `coverage-ledger-summary.md` at `7f5b15a5`.

| Format | Rows | Unique files | Notes |
| --- | ---: | ---: | --- |
| BCA0 | 10,484 | 6,920 | skeletal clips |
| BMA0 | 2,322 | 2,235 | material colour and alpha |
| BTA0 | 1,685 | 1,638 | UV scale, rotation and translation |
| BTP0 | 574 | 555 | texture and palette pattern keys |
| BVA0 | 0 | 0 | absent on this release |
| Family `animation` | 15,065 | 11,348 | preview yes: 15,046; converted export yes: 15,046; failure: 19 |

The earlier 2026-10 research counted 5,804 BCA0 occurrences (5,086 unique), 1,602 BMA0, 691 BTA0,
46 BTP0 and 0 BVA0. It found 1,741 single-model containers with same-container BCA0 (1,925 clips)
and 897 animation-only containers (3,851 clips). The ledger schema 3 is the current measure.

### 2.2 Skeletal clips (NSBCA / BCA0)

**Format facts (R1 `JAC.cpp`, R2 `NSBMD.md`, `docs/specs/nsbca.md`).**

- Header `BCA0`; one `J\0AC` section; frame count 1 to 4096; tracks 1 to 256.
- A track has flags for "translation present", "rotation present", "scale present" and a `u8`
  target node index. Missing channels leave the node at its rest value.
- Translation and scale samples are fixed point 1.3.12 (4096 = 1.0). Rotation samples are indices
  into the pivot (6-byte) or basis (10-byte) matrix table. The exporter turns those matrices into
  quaternions.
- A curve header holds the start and end frame, the sample width (16 or 32 bit) and the rate:
  step = 1 << ((frameInfo >> 30) & 3), so 1, 2, 4 or 8 frames per sample. The reader expands
  samples to every integer frame and holds the value between samples.
- **The file has no frame rate.** 60 Hz is the established convention: apicula uses
  `FRAME_LENGTH = 1/60`, `DqixModelClip` times are `k / 60`, `DqixPlayerStage1.FrameRate = 60.0`
  (line 226) and `DqixAnimationFormats.Clip.FrameRate = 60`.
- R2 measured on the EU release that **2,654 of 6,230 animations end on a repeat of their first
  frame**. The value is not a convention; it varies per clip. This count is not re-measured on the
  USA release.

**Decoded in this codebase.**

1. Native reader `DqixNsbca.Read` (`DqixModelResources.cs` 8259) returns a list of
   `DqixNsbcaAnimation` (one BCA0 file can hold several clips). Each has `Frames`, `Tracks` with
   `Target` (node index), `HasTranslation`/`HasRotation`/`HasScale`, per-frame `TranslationX/Y/Z`,
   `RotationAt(frame, track)` and `ScaleX/Y/Z`. Used by `DqixAnimationFormats`, the Animations page,
   the texture viewer clip panel, `DqixModelPoseActions`, `DqixPlayerStage1.NativeLocalFramesAt`
   and `DqixGltfExport`.
2. Preview mesh clips: `LoadCore` stages same-container BCA0 members and calls apicula with
   `--all-animations` (line 2296, call near 2711). Apicula writes DAE clips at 60 Hz.
   `DqixModelGeometry` turns each DAE clip into a `DqixModelClip` (joint index, `Times` in seconds,
   `Frames` of local 4x4 matrices). `DqixModelPreview.Clips` lists these clips. The same DAE clip
   shape is built for player stage 2 (`DqixPlayerStage1.DaeModelClip`, 60 Hz).

**Where the preview reads it.** `DqixModelPreview` plays the selected `Clips` entry through
`DqixModelSkin.Pose` (default `smooth`: decompose each local matrix to TRS, linear for translation
and scale, shortest-arc slerp for rotation; the Stepped toggle holds the lower key).
`DqixModelSkin.SampleRate(clip)` gives the sample step (60). The mesh thumbnail uses the first clip
at its halfway frame. The material animation frame is `(int)(seconds * SampleRate(clip))`
(`DqixModelPreview.cs` 4696, 4724; thumbnail 3411).

**Same-container attach rule.** A container can attach skeletal clips only when it holds one model,
at most 64 members and at most 16 MB. The monster `.mon` package attaches skeletal clips and
withholds material, colour and pattern clips (`DqixModelResources.cs` 902-1050).

### 2.3 Material UV SRT (NSBTA / BTA0, `SRT0`)

**Format facts (R1 `MAT.cpp`, R2 `NSBTA-and-NSBMA.md`).**

- `BTA0` with one `SRT0` section; animation list; each animation has a frame count and a name list
  of tracks, one per material name.
- A track has five channels, eight bytes each (`keys` u16, `flags` u16, `payload` u32):
  0 = scale S, 1 = scale T, 2 = rotation, 3 = translate U, 4 = translate V.
- Scale samples are fixed 1.12 (4096 = 1.0). Rotation packs sine in the low 16 bits and cosine in
  the high 16 bits, each `fx16` (4096 = 1.0). `0x1000_0000` is sine 0, cosine 1: no rotation.
- Sampling metadata (SDK MAT sampler, copied in `DqixAreaScenes.ReadMaterialTracks(bytes, true)`):
  bit 29 = constant (payload is the value); bits 30-31 = sample every 1, 2 or 4 frames; bit 28 =
  `s16` samples; low 15 bits = end frame. Half-rate and quarter-rate in-between frames blend the
  two samples (half-way mean; quarter rate 3:1 toward the nearer sample). Past the end frame an
  in-between frame reads a sample near the end. `DqixAreaScenes.Scalar` implements this.
- Constant channels hold the payload. All channels are expanded to one value per frame.

**Decoded and read by the preview.**

- `LoadCore` attaches same-container BTA0 members (`context.MaterialAnimations`) and decodes them
  with `DqixAreaScenes.ReadMaterialTracks(bytes, true)` into `mesh.MaterialTracks` (UV tracks).
- `DqixModelSkin.ApplyMaterialAnimation(mesh, frame)` (1314) takes the **first** UV track whose
  material name equals the part's material name (case-sensitive `Ordinal`), per frame modulo the
  track's own frame count.
- The part must carry a resolved `Addressing` object. `ResolveTextureTransform` (1390) admits
  materials with no extensions, or with the proven type3 non-rotated TEXCOORD matrix mode
  (`flags & 1`, callback type 3, etc.). It computes `UMultiplier`, `VMultiplier`, `UOffset` and
  `VOffset` from material size, texture size, link scale, static scale and static translate.
- Per frame the preview writes the BTA0 channels 0 and 1 into `addr.ScaleX/Y` and channels 3 and 4
  into `addr.TranslateX/Y`, calls `ResolveTextureTransform` again, then builds the base UV
  `u * (UMultiplier / bakedFactorU) + UOffset`, `v * (VMultiplier / bakedFactorV) + VOffset`
  (`bakedFactor` applies only to materials with flags `(flags & 14) == 12`), and applies an
  approximate rotation around the texture centre (0.5, 0.5) in UV space:
  `rx = x*cos - y*sin`, `ry = x*sin + y*cos`, `x = u - 0.5`, `y = v - 0.5`, with
  `sin = sinRaw/4096`, `cos = cosRaw/4096` (no re-normalization).
- If the transform is unresolved, the part keeps its rest UVs. The preview applies the transform
  to the UVs; it does not resample the texture. Wrap mode is the material sampler mode from the
  model.
- `DqixAreaScenes.MaterialFrame` (line 6073) uses the same channels for the Animations page channel
  view and applies the transform only when a wrap rule is known.
- `DqixAnimationFormats` writes BTA0 to JSON clip files; `DqixTextureViewer` clip panel lists the
  clip and `DqixModelClipPanel` shows channels.

**Two unit conventions exist in the code (defect, section 9).**

- Game code (R1 `CalculateTextureTransformFromMAT`, `CreateTextureMatrix_v0/v2_*`): translation
  samples are `fx16` (4096 = 1.0). The preview feeds the raw channel values into the fx16 translate
  math of `ResolveTextureTransform`, so the preview follows the game.
- The `DqixAnimationFormats` BTA0 JSON reader (line 3642) and `DqixCovGapExports.ReadMapBtaClip`
  (lines 294-316) divide translation channels by 32 and call them "fixed 1.10.5". `docs/specs/nsbta.md` is older
  still: it says channels 0-2 are undecoded and gives 1.10.5 for translation. R2 notes that
  scurest's `nsbmd_docs` and apicula also read translations as 1.10.5 while the game reads them as
  `fx16`.
- The sidecar `DqixMaterialAnimation.Write` (10000) writes raw channel integers, so it is neutral.

### 2.4 Material colour and alpha (NSBMA / BMA0, `MAT0`)

**Format facts (R1 `MAM.cpp`, `NSBXX.h`; R2 `NSBTA-and-NSBMA.md`).**

- `BMA0` with one `MAT0` section, animation list, tracks named per material.
- A track is five words: diffuse, ambient, specular (reflection in R1), emission, alpha.
- Colours are BGR555 in a `u16`: bits 0-4 red, 5-9 green, 10-14 blue. Alpha is a `u8` 0 to 31
  (it goes into the polygon attribute alpha bits, 31 = opaque).
- Each word has its own sampling metadata: bit 29 constant, bits 30-31 step 1/2/4, bits 16-28 the
  "last frame" (on the cartridge it holds the frame count), low 15 bits the sample offset. The
  sampler (`GetColorFromMaterialAnimation`, `GetAlphaFromMaterialAnimation`, copied in
  `DqixAreaScenes.ColorSample`) interpolates red/blue and green fields separately with integer
  masks and alpha linearly.

**Decoded and read by the preview.**

- `LoadCore` attaches same-container BMA0 members (`context.ColourAnimations`) and decodes them
  with `DqixAreaScenes.ReadMaterialTracks(bytes, false)`.
- `ApplyMaterialAnimation` selects the first non-UV track per material and sets, per frame:
  diffuse (0) to `MaterialR/G/B`, ambient (1) to `Ambient*`, specular (2) to `Specular*`, emission
  (3) to `Emission*`, alpha (4) to `NativeAlpha`; each 5-bit value expands with
  `(n << 3) | (n >> 2)` (0..31 to 0..255). `Models/DqixModelRaster.cs` line 1431 and the R1
  `MAM.cpp` agree: **word 2 is specular/reflection, word 3 is emission**. The old comment at
  `DqixModelResources.cs` 3650 and `docs/specs/nsbma.md` list the words in the other order; the
  preview code follows the game.
- Colour animation runs only when the Material animation toggle is on and a clip is selected
  (`DqixModelPreview.cs` 4690-4726). With no skeletal clip, no material animation runs.
- `DqixPlayerStage1` applies the same colour sampler for the player preview.
- **Not exported today:** no BMA0 data reaches glTF, GLB or OBJ. `DqixMaterialAnimation.Scan`
  (9885) scans only `*.nsbta` and `*.nsbtp` beside the model file.

### 2.5 Pattern / frame switch (NSBTP / BTP0, `PAT0`)

**Format facts (R1 `MPT.cpp`, `PatternAnimation.cpp`; R2 `NSBTP.md`).**

- `BTP0` with one `PAT0` section, animation list (frame count, texture name list, palette name
  list), tracks named per material.
- A key is 4 bytes: frame u16, texture index u8, palette index u8 (`0xFF` keeps the palette).
- At frame `f` a material takes the **last key whose frame is not past `f`**
  (`NSBXX_PatternAnimation_GetKeyframe`; `DqixAreaScenes.ReadPatterns` implements the same rule).
- Texture and palette are resolved **by name in the model's own TEX0**. The game sets the
  material's width and height to the new texture's size (`SetMaterialTextureForRender`,
  `MPT.cpp`), so UV scaling can change with the key. R2: a map's pattern animation advances once
  per 17 ms.

**Decoded and read by the preview.**

- `LoadCore` attaches same-container BTP0 members (`context.PatternAnimations`), decodes them with
  `DqixAreaScenes.ReadPatterns`, decodes each key's pattern frame image to a cache PNG
  (`pattern-<...>.png`) and stores `DqixModelPatternClip` / `DqixModelPatternTrack` /
  `DqixModelPatternKey` (Frame, Texture, Palette, Path, TextureSHA256, UV) on the mesh.
- `ApplyMaterialAnimation` uses the **first** pattern clip and the first track whose material name
  matches the part; frame = `frame % clip.Frames`; last key not past the frame; swaps the part's
  `TexturePath` to the key's decoded PNG and, when `key.UV` has the part's UV count, swaps the UV
  list to the key's UVs. If no PNG exists it keeps the base texture.
- `DqixMaterialAnimation.Scan` also reads sibling `*.nsbtp` for the sidecar: keys with resolved
  texture, and one PNG per key in `images/` (`pattern_<texture>.png`).

### 2.6 Other animation data and gaps

- **BVA0** (visibility): ledger count 0 on this release. No reader.
- **`.bcfg`**: not decoded. Not an animation container.
- **Map scenes**: `DqixAreaScenes` holds scene-level BTA0/BMA0/BTP0 tracks and sibling `.nsbca`
  instances for map preview. Map sky BTA0 clips with 5,401 and 7,561 frames exist in the corpus
  (comment in `DqixCovGapExports.cs`). Map scene export is a separate pipeline and is out of scope
  here, except that the sampler functions are shared.
- **Effect models**: same-container material animation is how battle effects animate UVs, colour
  and trail frames (for example `eb0500`: 16 frames, two materials, alpha 0 until frame 11 then
  31, 20, 10, 0, texture sliding during the last four frames, R2).
- **apicula** (pinned commit `3d4e91e1`, exe SHA `b546d359`, from R3) reads NSBCA. It does not
  read NSBMA; for NSBTP it writes only frame PNGs; for NSBTA it writes `EXT_property_animation`
  into GLB only, which this repository does not use. Its DAE clips are the preview's skeletal
  source.

### 2.7 Summary table: data, preview, export

| Kind | Stored on | Preview read point | glTF/GLB export today | OBJ export today |
| --- | --- | --- | --- | --- |
| Skeletal (BCA0) | `mesh.Clips` (DAE, 60 Hz); `context.Animations`; native `DqixNsbca` | `DqixModelPreview` clip list, timer, `DqixModelSkin.Pose` (smooth default) | Selected clip only; native reader; 30 fps; `STEP`; one action per BCA0 member | None; rest pose |
| UV SRT (BTA0) | `mesh.MaterialTracks` (UV) | `ApplyMaterialAnimation` when toggle on and clip selected | None in glTF; raw sidecar `.materials.json` from folder scan; per-key PNGs | None |
| Colour/alpha (BMA0) | `mesh.MaterialTracks` (non-UV) | Same | None; not even in the sidecar | None |
| Pattern (BTP0) | `mesh.PatternClips` + PNG/UV per key | Same; last key not past frame; swaps PNG and key UVs | None in glTF; sidecar keys and `images/pattern_*.png` | None |

## 3. What exports carry today (detail)

### 3.1 glTF and GLB (`DqixGltfExport`)

- `DqixModelPreview.SelectedClipPath()` (4810) returns `CurrentContext.Animations[clipIndex].Path`
  for the clip chosen in the preview, or `null` for rest. `ExportGltf` (4817) and `ExportGlb`
  (4834) pass that path to `DqixGltfExport.Export` / `ExportGlb`.
- `ExportCore` (10162) reads the model and calls `DqixNsbca.Read` on the single clip path if one is
  given (line 10186). The native reader expands every track to one sample per integer frame.
- `Builder.AnimationJson` (11160):
  - one glTF animation per clip in that one file, named from the clip name or `clip<index>`;
  - time = frame / **30.0** seconds (so a 60 Hz clip plays at half speed), fixed regardless of the
    clip's source rate;
  - all samplers use `"interpolation": "STEP"`;
  - channels for the node index `track.Target` with path `translation`, `rotation` or `scale`
    when that channel is present; a track with a missing rotation matrix skips its whole rotation
    channel (a counter increments; there is no warning string);
  - a target node outside the model's node list skips the channel;
  - quaternion conversion (`Quaternion(float[] m)`, 10900) normalizes length. It does **not**
    enforce hemisphere continuity between keys. With `STEP` this is invisible; with `LINEAR` it
    would swing the long way on a sign flip;
  - when there are no channels the animation is dropped.
- Material animation: none in the glTF JSON. After writing the glTF or GLB, `ExportCore` (10278)
  calls `DqixMaterialAnimation.Scan(modelPath, model)` which reads sibling `*.nsbta` and
  `*.nsbtp` files in the model's folder, not the attached same-container members; it ignores
  `*.nsbma`; writes `images/pattern_<texture>.png` and `<stem>.materials.json` with raw channels
  and pattern keys. This happens for glTF **and GLB**: the pattern PNGs and the sidecar sit
  outside the GLB.
- The sidecar says: "the UV transform is not applied to the glTF: glTF 2.0 has no portable UV-SRT
  animation channel, so a viewer shows the rest UVs". The first half was true when the sidecar
  was added (2026-12-12, before `KHR_animation_pointer` was ratified). Section 4 updates it.
- A VIS-04 owner decision on 2026-12-12 said: do not bake per-frame materials and do not export
  NSBMA colour tracks in that pass. This document proposes changing that after Jay's new request.

### 3.2 OBJ (`DqixNsbmdExport`, line 7099)

- Writes `.obj`, `.mtl`, PNG textures, a manifest and `.skeleton.json` at rest pose. There is no
  animation data, no timeline sidecar and no material track output.

### 3.3 Blender validation today

`tests/workbench/blender/Validate-DqixModelExports.py` imports OBJ, glTF and GLB into Blender
5.3.1 headless and checks counts: for a sample with animations it checks only
`len(bpy.data.actions) >= gltf["animations"]` (lines 221-223 and 262-264). It does not check
times, channels, bone poses, material animation or OBJ static-ness.

## 4. What glTF 2.0 and Blender can carry

### 4.1 Core glTF 2.0 animation

- Core animation can target only node `translation`, `rotation`, `scale` and `mesh` morph target
  `weights`. That is enough for all skeletal (BCA0) data: the skeleton is a node tree, joints are
  nodes, and joint local TRS is exactly what glTF animates.
- Sampler input (time) accessors must be strictly increasing and start at 0 or later. Interpolation
  is `LINEAR`, `STEP` or `CUBICSPLINE`. For rotations, runtimes slerp; exporters must keep
  quaternion signs continuous between keys, otherwise a viewer that does not take the short path
  turns the long way.
- Several clips become several animations in one file. Blender 5.3 imports each glTF animation as
  an Action (and/or NLA tracks, depending on import options); animation names become Action names;
  the first animation plays automatically. Blender works in scene frames: the importer converts
  time in seconds to frames at the scene rate, so key times must be in seconds.
- Visibility: glTF has no visibility channel. The corpus hides parts with node scale 0 (mesh
  expression channels in `DqixGltfExport` already write scale). Scale 0 must be preserved as TRS;
  do not decompose such matrices through a path that rejects zero scale.
- Limit: BCA0 has no weights or morphs, so core glTF loses nothing for skeletal motion except
  loop handling (section 6) and authoring intent (the game picks clips by script; files contain no
  "play once/loop" flag).

### 4.2 `KHR_texture_transform`

- A static extension on a `textureInfo`: `offset` (float2), `rotation` (float, radians), `scale`
  (float2) and optional `texCoord`. It is written on the material's texture reference; wrap mode
  remains the sampler's `wrapS`/`wrapT` (`REPEAT`).
- glTF applies the transform to UV as `translation * rotation * scale`; rotation is about the UV
  origin (0, 0), not the texture centre. UV origin is top-left in glTF. That differs from the
  preview's DS rotation about (0.5, 0.5) and needs the offset correction given in section 5.3.
- Blender 5.3 imports `KHR_texture_transform` into a Mapping node (location X/Y = offset, rotation
  Z, scale X/Y) and exports a Mapping node back to it (manual, 2026-12-15). The Blender glTF
  importer/exporter handles only the Mapping node's point mapping.
- By itself it is static. It becomes animatable through `KHR_animation_pointer`.

### 4.3 `KHR_animation_pointer` (ratified)

- Animation channel target has `"path": "pointer"` and
  `"extensions": { "KHR_animation_pointer": { "pointer": "<JSON pointer>" } }`, and **no** `node`.
  The pointer is an RFC 6901 JSON pointer into the glTF asset and must resolve to an existing
  property. The extension is listed in `extensionsUsed`. Do not list it in `extensionsRequired`.
- The glTF Object Model marks each property mutable or immutable. Only mutable properties can be
  animated. The relevant material properties in the current Object Model:
  - mutable: `pbrMetallicRoughness/baseColorFactor` (float4), `metallicFactor`, `roughnessFactor`,
    `emissiveFactor` (float3), `normalTexture/scale`, `occlusionTexture/strength`, and for each
    texture slot `extensions/KHR_texture_transform/offset` (float2), `rotation` (float) and
    `scale` (float2); also `KHR_materials_specular` `specularFactor` and `specularColorFactor`;
  - **immutable:** the texture reference itself (`baseColorTexture.index`), which texture or
    material a primitive uses, node parents, mesh, skin, and so on.
- Consequences:
  - UV SRT (BTA0) maps to `KHR_texture_transform` offset/rotation/scale channels plus a static
    `KHR_texture_transform` base. Blender 5.3 imports these pointers (manual lists
    `KHR_animation_pointer` under import; the importer's `animation_pointer.py` maps material
    properties and TEX_TRANSFORM offset/rotation/scale to Mapping node inputs).
  - Colour and alpha (BMA0) map to `baseColorFactor` (diffuse RGB + alpha/31) and `emissiveFactor`
    (emission). `alphaMode` is a string and cannot be animated; a material whose alpha fades must
    be `BLEND` for the whole clip.
  - Ambient has no core material parameter. Specular has no core parameter either; it would
    need `KHR_materials_specular` (not part of the first implementation).
  - **Texture swap (BTP0) cannot be animated.** The texture index is immutable. No pointer path
    can change the image bound to a material at a time.
- Float properties allow `LINEAR`, `STEP` and `CUBICSPLINE`; integer and boolean properties require
  `STEP`. A property must not be targeted by more than one channel in the same animation.
- Viewers without the extension ignore the channel (the channel has no `node`), so the asset still
  loads in core viewers and shows the static base. Blender 5.3 **export** of pointer animation is
  labelled experimental ("some of the materials, light & camera property animations ... not all
  properties are supported yet") and works only in NLA Tracks and Scene animation modes, with the
  `export_pointer_animation` and `export_convert_animation_pointer` options. Our glTF file must
  therefore be the master: authoring edits made in Blender and re-exported may drop pointer
  channels.

### 4.4 `KHR_materials_variants`

- `primitive.extensions.KHR_materials_variants.mappings` lists `{material, variants[]}`; the root
  lists `variants[{name}]`. A viewer selects one variant; it is static selection, not time-driven.
- Blender 5.3 imports and exports it (manual lists both); the variant UI is enabled in Blender's
  preferences. Switching is manual per object/mesh by the user.
- It can show BTP0 key textures as named alternatives, one material per distinct texture/palette
  set, and the texture-size UV change can be stored as a static `KHR_texture_transform` per
  variant material. It does not play as an animation and it multiplies materials and images in
  the file.

### 4.5 Option not recommended for the first pass: atlas repack for flipbooks

- If all key textures of one pattern track fit one image, the exporter can repack them into an
  atlas and animate `KHR_texture_transform` offset/scale per frame to step through cells. This is
  true playback in glTF with pointer support.
- Limits: it re-encodes texels (palette and size differences, nearest sampling, padding), changes
  texture memory, fails when key sizes differ widely, and loses palette identity. The DS game
  itself swaps textures of different sizes and rescales UVs per key (`PatternKey.UV` in the
  preview). This is a later option only.

### 4.6 Blender import summary for our data

| Data | glTF transport | Blender 5.3 import | Result in Blender |
| --- | --- | --- | --- |
| Skeletal BCA0 | core node TRS channels, 60 Hz `LINEAR` | Action/NLA, armature pose animation | Plays on the timeline |
| UV SRT BTA0 | static `KHR_texture_transform` + `KHR_animation_pointer` on offset/rotation/scale | Mapping node keyed animation | Plays on the timeline (verify in the test plan) |
| Colour/alpha BMA0 | `baseColorFactor` + `emissiveFactor` pointers, `alphaMode: BLEND` | Base Color/Alpha/Emission keyed animation | Base colour, alpha fade and emission play; ambient and specular are not carried |
| Pattern BTP0 | none (sidecar + PNG); optional static variants | Manual variant switch if added | No timeline playback |
| OBJ | none | none | Rest pose only |

### 4.7 OBJ: what it cannot carry

Wavefront OBJ/MTL has no skin, no node hierarchy, no animation channels, no keyframes and no time.
`map_Kd` names one image per material. There is no portable way to put skeletal motion, UV SRT,
colour fades or texture frames into OBJ. Options are in section 8. Recommendation: keep OBJ at
rest pose and state plainly in the manifest, the export dialog and the status line that OBJ has no
animation and glTF/GLB must be used for it. An OBJ sequence (one OBJ per frame) is possible later
as an opt-in, but it does not carry skin weights and multiplies files by frame count.

## 5. Proposed scope for the first implementation

### 5.1 In scope

1. glTF and GLB: skeletal animation complete: all attached same-container clips, 60 Hz, `LINEAR`,
   hemisphere-continuous quaternions; selected clip first.
2. glTF and GLB: BTA0 UV SRT as `KHR_texture_transform` + `KHR_animation_pointer` channels.
3. glTF and GLB: BMA0 colour and alpha as `baseColorFactor` + `emissiveFactor` pointer channels,
   with `alphaMode: BLEND` for materials with an alpha track.
4. Merge material pointer channels into each skeletal clip animation (one Action in Blender).
5. Bind material clips from the same-container attached members (the preview's evidence), not
   from the folder scan; keep the folder scan only for standalone CLI export.
6. Sidecar `.materials.json`: keep as the neutral record; add BMA0 tracks, source member identity
   and the chosen unit statement; keep per-key PNGs.
7. OBJ: unchanged geometry; manifest, dialog and status say OBJ has no animation.
8. Update `docs/specs/nsbta.md` (stale: channels 0-2, units), `docs/specs/nsbma.md` (channel
   order) and the JSON clip export notes only where they feed this work; no ledger change.

### 5.2 Out of scope (first pass)

- Pattern flipbook playback in glTF (no transport). Optional `KHR_materials_variants`, atlas
  repack, and a Blender helper script are follow-ups (section 8).
- Ambient and specular material animation; `KHR_materials_specular`.
- Per-frame OBJ sequences.
- Morph targets and anything BCA0 does not store.
- Map scene export.

### 5.3 glTF skeletal animation (concrete)

- **Inputs.** Extend `DqixGltfExport.Export` / `ExportGlb` (or add an overload) to accept a list of
  clip files plus the attached material clips. From the preview, pass the clip order the preview
  uses (`CurrentContext.Animations`, which matches `mesh.Clips`) and the attached
  `MaterialAnimations`, `ColourAnimations`, `PatternAnimations` member paths. The single-clip
  parameter stays as the CLI/headless form. For each BCA0 file, `DqixNsbca.Read` returns every
  clip it holds; export one glTF animation per clip.
- **Sampling source.** Native `DqixNsbca` per-frame TRS at the source rate (60 Hz). This avoids the
  apicula DAE dependency in the exporter, works for clips not loaded in the preview, and keeps
  zero scales. The native reader already expands 1/2/4/8-frame samples to integer frames.
- **Time.** `t = k / 60.0` for `k = 0..Frames-1`; replace the hard-coded `rate = 30.0`.
  `Frames == 1` gives one key at time 0.
- **Interpolation.** `LINEAR` for translation, rotation and scale (matches the preview's smooth
  SRT: linear T and S, slerp R). A `STEP` export option mirrors the preview's Stepped toggle;
  default `LINEAR`.
- **Quaternions.** Convert each rotation matrix to a unit quaternion as today, then align sign
  with the previous key of the same channel: if `dot(q_prev, q) < 0`, negate `q`. Re-normalize.
  If the matrix is not a rotation (non-decomposable), emit the channel as computed and record it
  in the export warnings; do not drop the whole channel (the native data is TRS, not a matrix, so
  a missing rotation matrix index is the only case that skips a channel, as today, with a warning).
- **Channels.** One channel per present track property (translation, rotation, scale) targeting
  node `track.Target`. Nodes without a track keep rest TRS from the node list. A target outside
  the node count is skipped with a warning. Do not create empty animations.
- **Names.** `animation.Name` from the BCA0 dictionary, or `clip<index>` when empty. If two clips
  in the export share a name, prefix both with their source file stem. The selected clip stays
  first so existing behavior (first animation plays in Blender) is kept.
- **Loop / closing frame.** Keep all `Frames` keys. Do not auto-trim the repeated closing frame
  in the first pass. The stored data has the repeat in 2,654 of 6,230 EU clips (R2); trimming is an
  option (section 8), and no USA count exists yet.

### 5.4 glTF material animation (concrete)

**Binding.**

- The preview binds tracks by exact material name (first UV track per material, first non-UV track
  per material, first pattern clip, first track per material). The exporter must use the same
  selection so one property is targeted only once per animation.
- Input tracks come from the attached same-container members of the loaded model context
  (`.nsbta`, `.nsbma`; `.nsbtp` for the sidecar), decoded through `DqixAreaScenes.ReadMaterialTracks`
  and `ReadPatterns`. No folder-wide guess. Models loaded outside the preview fall back to the
  folder scan, and the manifest records which rule was used.

**BTA0 -> `KHR_texture_transform` + `KHR_animation_pointer`.**

- Only for materials whose addressing resolves the same way as the preview
  (`ResolveTextureTransform` succeeds with the same inputs). For other materials, omit the
  channels and add an export warning saying the preview also leaves the rest UVs there.
- Emit a static `KHR_texture_transform` on the material's `baseColorTexture` if any sampled frame
  differs from identity, or if a material is textured (the extension carries the base values).
  Emit three pointer channels per animated material in the merged animation:
  `/materials/<m>/pbrMetallicRoughness/baseColorTexture/extensions/KHR_texture_transform/offset`
  (float2), `.../rotation` (float), `.../scale` (float2). `extensionsUsed` adds
  `KHR_texture_transform` and `KHR_animation_pointer`.
- Per frame `f`, compute exactly what the preview computes:
  1. set `ScaleX = ch0[f]`, `ScaleY = ch1[f]`, `TranslateX = ch3[f]`, `TranslateY = ch4[f]`;
  2. call `ResolveTextureTransform` with the part's dimensions and texture parameters;
  3. let `bakedU = baked && ScaleX != 0 ? ScaleX / 4096.0 : 1.0` (and `bakedV`), with
     `baked = (flags & 1) != 0 && (flags & 14) == 12`;
  4. `a = UMultiplier / bakedU`, `b = VMultiplier / bakedV`, `c = UOffset`, `d = VOffset`;
  5. `sin = sinRaw / 4096.0`, `cos = cosRaw / 4096.0` from rotation channel 2; if the packed word
     is `0x1000_0000`, angle `theta = 0`; else `theta = atan2(sin, cos)`;
  6. preview final UV: `uv' = R(theta) * (diag(a, b) * uv + (c, d) - 0.5) + 0.5`, with
     `R(theta) = [[cos, -sin], [sin, cos]]`.
- KHR transform: `uv' = R(phi) * diag(sx, sy) * uv + o`. Match:
  `sx = a`, `sy = b`, `phi = theta`,
  `o = R(theta) * (c - 0.5, d - 0.5) + (0.5, 0.5)` (when `theta = 0`, `o = (c, d)`).
- Two checks are mandatory before merge because the KHR rotation convention and the stored
  sine/cosine pair can differ: (a) the sign of `phi` (the KHR spec rotation direction in the
  texture's UV convention, with top-left V), verified by a computed UV comparison and a Blender
  check; (b) the stored pair is used raw by the preview; if `sin*sin + cos*cos` differs from 1 by
  more than tolerance, scaling cannot reproduce anisotropic error. Record worst deviation; use
  `atan2` and accept the scale part as exact.
- Material frame for merged channels: at skeletal/sample frame `k` use `f = k % track.Frames`, the
  same as the preview at integer frames. Material-only animations (no skeletal clip) sample the
  material clip at its own `f = 0..Frames-1` at 60 Hz.
- All pointer targets are float properties, so `LINEAR` interpolation is allowed. The base UV
  unaffected channels keep the material's rest state when the extension is not supported.

**BMA0 -> `baseColorFactor` + `emissiveFactor`.**

- For each material with a bound colour track, emit pointer channels in the merged animation:
  - `/materials/<m>/pbrMetallicRoughness/baseColorFactor` (float4):
    RGB = `(diffuse & 31)`, `((diffuse >> 5) & 31)`, `((diffuse >> 10) & 31)` each expanded with
    `Expand5To8` and divided by 255 (same bytes the preview draws); alpha = `clamp(alpha, 0, 31) / 31.0`;
  - `/materials/<m>/emissiveFactor` (float3): emission word expanded the same way and divided by 255.
- Force `"alphaMode": "BLEND"` on every material with a BMA0 alpha channel so that the factor
  alpha takes effect (glTF ignores `baseColorFactor.a` in `OPAQUE`). Keep `doubleSided` as the
  exporter sets it today. When alpha is 0 the surface is transparent, matching the preview's
  fade-out (for example the `eb0500` trail).
- Ambient and specular channels are not carried. Write them to the sidecar with a note. Optional
  later: map specular to `KHR_materials_specular` `specularFactor`/`specularColorFactor` pointer
  channels (already mutable in the Object Model).
- Colour space: preview bytes are 8-bit sRGB-like values; Blender treats `baseColorFactor` as
  linear. First pass writes the same normalized bytes (no gamma conversion) so values are
  traceable; mark this as a visual-approximation risk in the manifest and test it in Blender.
  Jay can choose a gamma option later.

**Merged animation and Blender.**

- In Blender, one glTF animation = one Action. Merging BTA0/BMA0 pointer channels into each
  skeletal action means one Action drives bones, UV Mapping, Base Color, alpha and Emission
  together. Separate material-only animations appear when a model has no skeletal clip, named
  `<material clip>`.
- The exported file is the master. Blender's experimental pointer export may drop channels on
  re-export; document that in the sidecar and UI help.

### 5.5 Pattern (BTP0) in the first implementation

- No glTF animation channels.
- Keep the sidecar pattern keys and per-key PNGs. Fix the sidecar source to attached members; keep
  the key frame, texture name, palette name, resolved model texture and PNG path; add the key's UV
  rule note (the game and the preview apply `PatternKey.UV` when the key texture size differs).
- Option (section 8): add `KHR_materials_variants` with one material per distinct texture/palette
  set per pattern-bound material and a mapping on the primitive; static manual switch in Blender.
  Keep this out of the first merge until the Blender variant import check passes.
- GLB note: pattern PNGs and the sidecar stay outside the GLB today. If variants are added, their
  images embed in the GLB. Document this until then.

### 5.6 OBJ

- No change to geometry, MTL or PNGs. Write in the OBJ bundle manifest and show in the export
  UI/status: "OBJ carries the rest pose only. Use glTF or GLB for skeletal and material animation."

### 5.7 Files the later implementation will touch (this task does not touch them)

- `src/DqixDesktop/DqixModelResources.cs`: `DqixGltfExport` (`ExportCore`, `Builder.Build`,
  `AnimationJson`, `ChannelJson`, `Quaternion`, `Json` extensionsUsed), `DqixMaterialAnimation`
  (`Scan` inputs, `Write` BMA0/units), `DqixAnimationFormats` (BTA unit fix if Jay approves).
- `src/DqixDesktop/Models/DqixModelPreview.cs`: pass attached clips and material members to
  `ExportGltf`/`ExportGlb`; export dialog/status wording for OBJ; selected clip ordering.
- `tests/workbench/blender/Validate-DqixModelExports.py`: new checks (section 7).
- `tests/workbench/blender/Export-DqixModelSamples.ps1` and `scripts/Test-DqixGltf*.ps1`:
  synthetic and sample coverage.
- `docs/specs/nsbta.md`, `nsbma.md`, `model-texture-binding.md` (notes), `docs/workbench/` report.
- Drift: `DqixModelResources.cs` root and `src/DqixDesktop/DqixModelResources.cs` must stay
  identical; regenerate the helper drift baseline with the existing script only when code changes.
- No ledger schema or ledger row changes are needed: preview and converted-export coverage do not
  change by adding channels to an export that already exists.

## 6. Risks

| Risk | Effect | Mitigation |
| --- | --- | --- |
| Two skeletal sources (apicula DAE for preview, native reader for export) diverge | Exported motion differs from what the preview plays | Export from native per-frame TRS at 60 Hz; add a parity test that compares exported TRS against `DqixModelSkin.Pose` and against the native reader at authored frames. |
| 30 fps `STEP` today | Half-speed, jerky output in Blender | Switch to 60 Hz `LINEAR`; keep `STEP` as an option only. |
| Quaternion sign flips with `LINEAR` | Joint spins the long way between keys | Hemisphere alignment to the previous key, re-normalize; test the dot product between consecutive keys. |
| BTA0 translation units: game fx16 vs JSON 1.10.5 | UV scroll speed off by 128x if the wrong convention is used | Use the game/preview fx16 reading for glTF; fix the JSON notes/spec; test UV parity against the preview formula. |
| BTA0 rotation pair not unit length; KHR rotation sign/pivot | Tilted or reversed UV rotation in Blender | Use `atan2`, the centre-pivot offset formula, and a UV/render check in Blender; record worst norm deviation. |
| BMA0 word order inconsistency in old comment/spec | Emission and specular swapped in export | Follow the game order (word 2 specular, word 3 emission) and the preview code; correct the spec/comment. |
| `alphaMode` left `OPAQUE` | Fades and alpha-0 hides do nothing in glTF | Force `BLEND` for materials with a BMA0 alpha track; verify alpha 0 is invisible in Blender. |
| KHR_animation_pointer support outside Blender | Other viewers show static UVs/colour | `extensionsUsed`, not required; keep the sidecar as the neutral record; state the viewer requirement in the manifest/UI. Blender export of pointer animation is experimental. |
| `alphaMode`/colour space (8-bit vs linear factors) | Colours look brighter or darker in Blender than in the preview | First pass uses normalized preview bytes; record as approximation; offer a gamma option later. |
| Zero-scale TRS and missing rotation matrices | Dropped channels or rejected matrices | Export native TRS; never reject zero scale; skip only a missing rotation index, with a warning. |
| Duplicate clip names across containers | Action name collisions in Blender | Prefix with the source stem when names collide. |
| Folder scan binds the wrong sibling clip | A BTA0/BTP0 from another container in the same extracted folder applies to the model | Bind from attached same-container members; folder scan only as documented fallback. |
| Pattern texture size changes (`PatternKey.UV`) | Preview and game rescale UV per key; static glTF texture would be off | Not applicable to first-pass glTF (pattern is sidecar only); if variants/atlas are added, carry per-key UV transform per material. |
| GLB is not fully self-contained for patterns | Pattern PNGs + sidecar sit outside the GLB | Document; embed images when variants are added. |
| Large frame counts and many clips | Export time and file size grow (10,484 BCA0 rows; multi-clip containers; material clips up to 4,096 frames; map sky BTA0 up to 7,561 frames) | Bound material sampling by the merged clip duration; stream accessors as today; size warning in manifest; cap stays 4,096 for model material clips. |
| Loop hitch (repeated closing frame) | Visible double pose on wrap in Blender | Keep stored keys by default; add an opt-in trim option later after a USA measurement. |
| ROM-derived data or Blender runs in CI | Repo hygiene and gate break | Synthetic fixtures only in the repo; real-sample Blender runs are local, read-only, report outside the repo; no new ROM-free gate failure. |

## 7. Test plan

Headless first; Blender validation is needed for what only Blender can confirm.

### T1. Synthetic glTF JSON checks (no ROM, no Blender)

Extend the existing ROM-free glTF tests (`scripts/Test-DqixGltfExport.ps1`,
`Test-DqixGltfExternalTexture.ps1` style) with a synthetic BMD0 + BCA0 + BTA0 + BMA0 + BTP0 set.

- glTF JSON: `animations` count equals the number of clips; names and order; each sampler's input
  accessor is strictly increasing, starts at 0, last time = `(Frames - 1) / 60`; interpolation is
  `LINEAR` (and `STEP` in the option test); targets are existing nodes with the expected paths.
- Quaternion checks: unit length within 1e-5; consecutive dot product ≥ 0 (no sign flip).
- Material checks: `extensionsUsed` contains `KHR_animation_pointer` and `KHR_texture_transform`
  only when used; pointer channels have no `node`, valid RFC 6901 pointer, and resolve to an
  existing property; no property is targeted twice in one animation; `baseColorFactor` values equal
  the expected normalized diffuse/alpha words; `alphaMode` is `BLEND` when the alpha track exists;
  static `KHR_texture_transform` values match the formula at frame 0; material-only animation
  exists when no skeletal clip is given.
- GLB: parse the JSON chunk and BIN chunk; images used by materials are embedded; animations match
  the glTF form.
- Determinism: two runs on the same synthetic inputs give identical glTF JSON and BIN hashes.

### T2. Numeric parity (no ROM, no Blender; needs a prepared workspace for real samples)

- Skeletal: rebuild local TRS matrices from the exported accessors at every key and compare with
  the native clip at the same frame (tolerance 1e-4). Compare with `DqixModelSkin.Pose` world joint
  matrices at the same frames on a sample mesh (tolerance 1e-4; record worst deviation).
- Material UV: sample the exported `offset`/`rotation`/`scale` at frames and evaluate the KHR
  formula on the part's source UVs; compare with `ApplyMaterialAnimation`'s UVs at the same frames
  (tolerance 1e-4). Cover a rotating case, a translating case, a scale case and a combined case
  (for example an effect with BTA0; `eb0500` for translation; `ev001_kenhikari` for BTA0+BMA0).
- Colour: compare exported `baseColorFactor`/`emissiveFactor` with `ReadMaterialTracks(bytes,
  false)` values expanded with `Expand5To8`/255 and alpha/31 for every frame.
- Pattern sidecar: keys and PNGs come from attached members, not a folder scan; frame selection
  equals last key not past frame.

### T3. Blender headless validation (Blender 5.3.1)

Extend `tests/workbench/blender/Validate-DqixModelExports.py` and run it as today:
`blender.exe --background --factory-startup --python-exit-code 1 --python Validate-DqixModelExports.py -- <samples-dir> <report-dir>`.

- Import glTF and GLB; `len(bpy.data.actions)` equals the glTF `animations` count (not only ≥).
- For each Action: frame range in scene frames matches duration in seconds × scene fps (tolerance
  one frame); sample pose bone `matrix_local` (or `matrix_basis`) at the first, middle and last
  frames and compare with matrices computed independently from the glTF accessors in Python
  (tolerance 1e-3). This checks that Blender reads the times, channels and rotation signs as
  intended.
- Material pointer import: advance the scene frame to two times where the synthetic/reference
  frame table changes; evaluate the Mapping node's Location/Rotation/Scale inputs and the
  Principled BSDF Base Color/Alpha/Emission inputs on the evaluated material; assert the values
  change to the expected frame's values within tolerance. Record whether Blender 5.3.1 imports
  `KHR_animation_pointer` texture-transform and baseColorFactor channels for the imported file (the
  manual lists import support; the check is the proof).
- Render-independent: do not require a GPU render; node input comparison is enough. If an input
  cannot be read headless, record the check as not supported and report it (do not pass silently).
- OBJ: existing checks stay; add a check that the OBJ manifest states rest-pose-only and that no
  sibling `.materials.json` or animation file is claimed for OBJ.
- If variants are added: after import, switch variant and confirm the material's image name
  changes; else skip.

### T4. Real-sample validation (local, read-only workspace, not committed)

Use `tests/workbench/blender/Export-DqixModelSamples.ps1` and the read-only prepared workspace.
Candidate models from R3 and the ledger (confirm existence before the run; no asset is committed):

| Case | Why |
| --- | --- |
| `ev155000800` | Effect with one skeletal clip (29 channels, 28 materials): skeletal baseline. |
| `eb0000`, `eb0500` | `eb0500`: 16-frame BMA0+BTA0 trail with alpha 0→31→20→10→0 and sliding texture: fade and translate. |
| `ev001_kenhikari` | BCA0+BMA0+BTA0 same-container: merged animation (37 frames). |
| `em0010` | BCA0+BMA0+BTP0: colour plus sidecar pattern keys. |
| `eb0420` | BCA0+BTP0: skeletal plus pattern. |
| `b018010` | All four formats in one container: full merge. |
| A player model (`p_b209` with `md0201m.nsbca`) | Multi-clip model and player motion file; collision of clip names checked. |
| A monster package | Skeletal-only attach rule; material clips withheld. |

Acceptance: T1-T3 pass; each case imports in Blender with the expected number of Actions; the
first/last/mid pose and the material values at changed frames match the preview's values; no
warning about unresolved transforms that the preview resolves.

### T5. Manual Blender look (needed; not automatable)

Open the exported GLB in Blender 5.3.1 on a desktop session: play the timeline; check the skeletal
motion against three preview frames; check one UV scroll effect and one alpha fade effect; check
that the unsupported-pattern model shows the base texture and the sidecar opens with its key
sheet. Take screenshots to the system temp folder only. Report results; do not claim visual
success without this.

### T6. Regression

- Existing 6-model Blender suite (100 checks) unchanged and green.
- ROM-free gate scripts stay ROM-free; no test in the gate needs the workspace or Blender.
- No ledger change and no ledger row count change expected.
- If a helper changes, run `Test-DqixHelperDrift.ps1` and regenerate the baseline as the existing
  flow requires.

## 8. Options for Jay, with recommendations

| # | Decision | Options | Recommendation |
| --- | --- | --- | --- |
| 1 | Which skeletal clips go into one glTF/GLB | (a) all attached same-container clips, selected clip first; (b) selected clip only; (c) ask in the export dialog | **(a)**. All clips cost little more and Blender then shows every motion as an Action. (c) can be added later. |
| 2 | Sample rate and interpolation | (a) 60 Hz `LINEAR`; (b) 60 Hz `STEP` to match a stepped preview; (c) keep 30 Hz `STEP` | **(a)** as default, with a `STEP` checkbox that mirrors the preview's Stepped toggle; retire (c). |
| 3 | UV SRT transport | (a) `KHR_texture_transform` + `KHR_animation_pointer` in glTF, sidecar kept; (b) sidecar only with an external Blender script; (c) bake atlases | **(a)**. It opens and plays in Blender 5.3 and degrades to static in other viewers; the sidecar stays as the neutral record. |
| 4 | Colour/alpha transport | (a) `baseColorFactor` + `emissiveFactor` pointer channels with `BLEND`; (b) also map specular with `KHR_materials_specular`; (c) sidecar only | **(a)**. Ambient has no analog and is recorded; (b) is a small later addition; gamma handling (raw 8-bit vs sRGB-to-linear) is a sub-option to confirm after the Blender look. |
| 5 | Pattern flipbook | (a) sidecar + per-key PNG only; (b) add static `KHR_materials_variants` for each distinct texture/palette set; (c) atlas repack + pointer UV stepping; (d) Blender-only Python helper that keys the image | **(a)** in the first merge; **(b)** as the next small step after the Blender variant check; keep (c) for uniform small flipbooks only; (d) only if Blender users ask for playback. |
| 6 | Material timing | (a) merge BTA0/BMA0 channels into each skeletal clip animation; material-only animation when no skeletal clip; (b) separate glTF animations per material clip | **(a)**. It matches the preview (material frame follows skeletal time) and gives one Action in Blender. |
| 7 | Material clip binding | (a) attached same-container members; (b) folder scan of sibling `.nsbta`/`.nsbtp` | **(a)** from the preview; **(b)** only for standalone CLI export, reported in the manifest. |
| 8 | BTA0 translation unit | (a) game `fx16` (4096 = 1.0), matching preview and `ResolveTextureTransform`; (b) keep 1.10.5 in JSON/sidecar | **(a)** for glTF and the sidecar note; update the stale spec/JSON text. Raw sidecar integers stay unchanged either way. |
| 9 | OBJ | (a) rest pose only, say so in manifest/UI; (b) opt-in per-frame OBJ sequence; (c) no OBJ changes | **(a)** now; (b) only on request, as it has no skin and multiplies files. |
| 10 | Repeated closing frame | (a) keep all stored keys; (b) trim the last key when it equals the first; (c) option in the dialog | **(a)** now; measure the USA corpus first; then decide on (c). |

## 9. Open items and measurements needed

- USA release count of clips that end on a repeat of the first frame (R2's 2,654 / 6,230 is EU).
- Whether BTA0 rotation samples are unit-length pairs on the retail corpus (R2 and R1 do not state
  a guarantee). Measure before relying on `atan2` for exactness.
- USA confirmation of BMA0 word order (decomp and preview agree; the old repo spec differs).
- Whether `KHR_animation_pointer` channels for `KHR_texture_transform` and `baseColorFactor` import
  into Blender 5.3.1 headless as expected (T3 decides; the manual only lists support).
- Whether `KHR_materials_variants` is worth the material/image duplication for the pattern cases
  (T4/T5 and a size measurement).
- Map scene export animation is not covered here; the shared sampler should be reused when map
  scene glTF export is taken up.

## Completed

- Read the sources in Jay's other repositories (R1, R2), the earlier research in this repository
  (R3), the public glTF/Blender specifications (R4) and the current code (R5).
- Wrote this research and specification document only. No product code, no ledger change, no exe.

## Verified

- Branch base: `work/agent3-ledger-ci-2026-12-26` head `7f5b15a5`; `release/v1.0-integration` is
  at `dd89b9c4` (the parent of this branch head), so Agent 2 has not merged `7f5b15a5` yet and the
  base stays `7f5b15a5`. Confirmed with `git ls-remote gitlab-dqix` on 2026-12-27.
- Worktree clean before this document; the document is the only new file.

## Remaining

- Implementation of the scope in section 5 (separate task).
- Blender validation (T3) and manual Blender look (T5) have not been run: this is a document-only
  task. T1/T2 are test plans, not runs.

## Measurements

- Ledger schema 3: animation family 15,065 rows / 11,348 unique; preview 15,046; converted export
  15,046; failure 19; BCA0 10,484 / 6,920; BMA0 2,322 / 2,235; BTA0 1,685 / 1,638; BTP0 574 / 555;
  BVA0 0.
- Current glTF animation export: 30 fps (`rate = 30.0`), `STEP`, one selected clip, quaternions
  without hemisphere alignment. Not changed by this document.
- EU reference count: 2,654 of 6,230 clips end on a repeat of the first frame (R2).
- This document-only task made no build, no Blender run and no ROM read.

## Defects

Pre-existing findings recorded here; none is fixed by this document.

1. The `DqixAnimationFormats` BTA0 JSON reader (line 3642) and `DqixCovGapExports.ReadMapBtaClip`
   (line 315) present BTA0 translation samples as 1.10.5 (/32); the game and the preview use fx16. The JSON
   clip export therefore shows translation values 128 times smaller than the game's unit.
2. `docs/specs/nsbta.md` is stale: it says channels 0-2 are undecoded and gives 1.10.5 for
   translation. `ReadMaterialTracks` decodes all five channels.
3. `docs/specs/nsbma.md` and the comment at `DqixModelResources.cs` 3650 list word 2 as emission
   and word 3 as specular; the game (`MAM.cpp`) and the preview code use word 2 specular and
   word 3 emission.
4. glTF/GLB export animation runs at 30 fps with `STEP` and no quaternion sign alignment, while the
   preview plays at 60 Hz smooth. The selected clip is halved in speed and stepped.
5. `DqixMaterialAnimation.Scan` binds sibling `.nsbta`/`.nsbtp` from the model folder instead of
   the attached same-container members, and does not read `.nsbma`. A GLB also writes pattern
   PNGs and the sidecar outside the GLB file.
6. Pattern flipbook (BTP0) has no glTF animation transport; the sidecar text still says glTF has
   no portable UV-SRT channel, which `KHR_animation_pointer` now provides for UV SRT.

## Integration

- Document path: `docs/workbench/animation-export-research-2026-12-27.md`.
- Commit alone on `work/agent3-ledger-ci-2026-12-26` above `7f5b15a5`; push once to
  `gitlab-dqix`; no force-push.
- No product source, test, ledger or helper change; no drift baseline change.
- The implementation branch can follow sections 5 and 7; the ledger work stays untouched.

## Next action

- Jay: decide the options in section 8 (in particular 2, 3, 4, 5 and 8).
- Agent 2: merge `7f5b15a5` (and then this document commit) into `release/v1.0-integration`.
- Later implementation task: T1-T3 synthetic/headless checks first, then T4 local read-only
  samples and T5 manual Blender look.

## Blockers

- None for this document task.
- Implementation waits on Jay's choices in section 8; Blender validation needs Jay's local Blender
  5.3.1 and read-only workspace; no external service or credential is needed.
