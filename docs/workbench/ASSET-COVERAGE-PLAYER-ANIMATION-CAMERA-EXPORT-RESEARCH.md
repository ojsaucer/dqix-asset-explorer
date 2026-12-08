# Asset coverage: player animation, camera, and export research

Research-only receipt. This document records the current local implementation and does not
change code, ROM data, or assets. Evidence labels:

- **[Implemented]**: directly present in the current workspace source.
- **[Observed]**: prior conversion/inventory result recorded in local research.
- **[Gap]**: not proven or not implemented by the inspected source.
- **[Plan]**: minimal next implementation step, not a claim about current behavior.

## 1. Executive assessment

The player path is feasible for source-bound skeletal animation. The current index discovers
BCA0/NSBCA members, attaches them when the model is the sole model in the same container,
stages them by ordered index, invokes Apicula with `--all-animations`, and exposes named clips.
This is sufficient for a controlled player preview, but it is not authoritative game-time
selection: BCFG names can be extracted, while full BCFG action/index/timing semantics are not
decoded.

Orbit and zoom are already real camera operations in both the software renderer and retained
WPF fallback. PNG still export and animated GIF export are already wired. No local method for
animated WebP export was found; the comment mentioning ImageMagick is not an API.

## 2. Animation discovery and pairing

### 2.1 Inventory and source-bound evidence

- **[Observed]** `DQIX-MODEL-ANIMATION-RESEARCH.md:24-53` records 5,804 BCA0 rows,
  5,086 unique, and 1,743 containers containing both BMD0 and BCA0. Of those, 1,741
  containers have one model; `chara_pc.gp2` has 796 models and no animations, while
  `chara_pd.gp2` has 1,117 models and 27 animations.
- **[Observed]** The same receipt (`DQIX-MODEL-ANIMATION-RESEARCH.md:86-116`) says Nitro
  files do not encode the model-to-animation assignment. Same-container membership is
  evidence, not proof; multi-model containers and cross-container libraries remain ambiguous.
- **[Implemented]** `DqixModelResources.cs:26-37` defines `DqixAnimationMember` with path,
  SHA256, bytes, name, kind, zone mask, zone slot, and wrapper provenance.
- **[Implemented]** `DqixModelResources.cs:437-511` inventories BMD0/BCA0 relationships and
  records BCA0 as `nsbca`; `:602-611` attaches same-container animations only when the model
  match is unambiguous, otherwise records withheld counts.
- **[Implemented]** Pure animation libraries are retained for opt-in use through
  `DqixModelResources.cs:60-76`; cross-container attachment is explicitly marked tentative
  (`:1530-1534`, `:2017-2035`).

### 2.2 BCFG discovery, names, and index selection

- **[Implemented]** `DqixModelResources.cs:80-85` identifies BCFG as the game animation
  package path (mask `0x10`, slot `-1`) and explicitly says full timing/looping decode is not
  performed.
- **[Implemented]** `DqixModelResources.cs:85-123` reads BCFG clip count at `+12`, name-table
  offset at `+4`, and printable null/`0xFF`-terminated names. This supports discovery and
  diagnostic naming, not authoritative action lookup.
- **[Implemented]** The zone table at `DqixModelResources.cs:2086-2117` maps `0x1` to slot 0
  `nsbca`, `0x2` to slot 1 `nsbma`, `0x4` to slot 3 `nsbta`, `0x8` to slot 2 `nsbtp`, and
  `0x10` to slot `-1` `bcfg`.
- **[Implemented]** `DqixModelResources.cs:1345-1354` passes attached NSBCA files in list
  order and appends `--all-animations`; `:1612-1622` stages them as `anim-0.nsbca`,
  `anim-1.nsbca`, etc., with size/hash checks. The ordered hashes enter the cache identity at
  `:1627-1641`.
- **[Implemented]** Clip names used by the viewer come from COLLADA `animation_clip@name`:
  `DqixModelGeometry.cs:649-682`. Selection is exact-name based in
  `DqixModelPreview.cs:1550-1559`; the UI displays ordinal order and frame/duration details
  (`:319-321`, `:1660-1674`).
- **[Gap]** There is no evidence that BCFG name ordinal `N` is joined to staged `anim-N`, nor
  that BCFG timing, looping, action conditions, or player equipment state are decoded.
  `DqixModelResources.cs:80-84` is explicit about this limitation.

## 3. Skeleton and pose requirements

- **[Implemented]** Animated COLLADA requires a skin/influence set:
  `DqixModelGeometry.cs:586-597` rejects animation libraries without `InfluenceCount`.
- **[Implemented]** Joint names, inverse-bind matrices, rest locals, parent/static transforms,
  and up to five influences per vertex are retained at
  `DqixModelGeometry.cs:408-457` and `:483-503`.
- **[Implemented]** Each channel must target an active skin joint and `/transform`, with
  strictly increasing times from zero, 16-float matrix samples, and LINEAR markers:
  `DqixModelGeometry.cs:621-647`. Clip references and durations are validated at
  `:649-685`.
- **[Observed]** The converter emits NSBCA skeletal tracks at 60 FPS and preserves original
  clip names (`DQIX-MODEL-ANIMATION-RESEARCH.md:55-64`). Existing evidence calls timing
  approximate (`:182-191`).
- **[Implemented]** Pose support and smooth/step sampling are selected by
  `DqixModelPreview.cs:1618-1648`, `:1720-1743`, and `DqixModelSkin` calls; rest pose is the
  default and is not posed unless a clip is selected (`:39-42`, `:544-551` in the interface
  receipt `DQIX-MODEL-ANIMATION-PHASE1-INTERFACES.md`).
- **[Gap]** Nonunit skin weights remain a known production rejection in the older research
  record (`DQIX-MODEL-ANIMATION-RESEARCH.md:174-180`). Player models requiring unsupported
  weights or multiple/ambiguous model merges need explicit rejection, not silent fallback.

## 4. Camera orbit and zoom feasibility

- **[Implemented]** Camera state is center/radius/distance/yaw/pitch:
  `DqixModelPreview.cs:149-159`, and `BuildCamera()` exposes that state at `:1057-1060`.
- **[Implemented]** Mouse drag calls `Orbit(dx*0.01, dy*0.01)` and wheel calls `Zoom(0.85/1.15)`:
  `DqixModelPreview.cs:1041-1054`. Public operations are at `:1261-1269`.
- **[Implemented]** Pitch is clamped to `[-1.4,1.4]`; distance is bounded to
  `[radius*1.1, radius*20]`; `Fit()` uses viewport aspect and `ResetCamera()` restores the
  canonical yaw/pitch (`:1261-1290`). Both software and legacy WPF paths update camera state.
- **[Assessment]** Camera orbit/zoom is therefore feasible for player animation GIF/PNG
  capture without new camera infrastructure. Export currently freezes the camera recipe by
  reusing `BuildCamera()` for every sampled frame (`:1385-1397`).
- **[Gap]** There is no camera-orbit animation export recipe or multi-angle batch API. A
  rotating-camera export would be a separate feature from clip animation.

## 5. Existing PNG/GIF export APIs

- **[Implemented]** `DqixPreviewExport.ExportStill` is the shared PNG service:
  `DqixPreviewExport.cs:38-70` validates destinations; `:75-117` writes `preview.png`,
  reload-verifies dimensions, writes sidecar/verification JSON, and uses an incomplete marker.
- **[Implemented]** Model still export is `DqixModelPreview.ExportPreview` at `:1323-1348`.
  It renders current pose/camera settings, records the cache key, and labels the output
  “Derived render: not native export.”
- **[Implemented]** `DqixAnimatedExport.ExportGif` accepts an `AnimatedRecipe` and per-frame
  bitmap factory (`DqixAnimatedExport.cs:10-29`, `:50-59`), writes looping GIF frames with
  centisecond delays (`:67-115`, `:122-150`), and emits sidecar/hash verification.
- **[Implemented]** Model GIF export is `DqixModelPreview.ExportAnimatedPreview` at
  `:1351-1415`: selected clip required, 30-FPS default, max 3,600 frames, deterministic
  timestamps `i/fps`, pose/material application per frame, camera reused, and prior pose/play
  state restored.
- **[Gap]** No `ExportWebP`, animated-WebP encoder, or WebP verification API exists in the
  inspected C# source. `DqixAnimatedExport.cs:1-2` only comments that ImageMagick could be
  used externally; it does not implement that route.
- **[Gap]** GIF delay is uniform unless a caller supplies `FrameDelaysCentiseconds`; the model
  GIF caller does not supply variable delays. GIF is thus suitable for a bounded preview, not a
  lossless/native timing claim.

## 6. Minimal implementation sequence for a player-focused next slice

1. **[Plan]** Keep same-container, single-model NSBCA as the default player attachment tier;
   expose source path, SHA256, container, ordinal, and confidence in the UI.
2. **[Plan]** Add a BCFG association receipt: parse names/count (already available), then
   experimentally map BCFG ordinal/name to NSBCA member only when a decomp/runtime fixture
   proves the relation. Until then label it “name-only / unverified”.
3. **[Plan]** Add fixtures for one player model with one clip, multiple named clips, no skin,
   ambiguous multi-model container, and unsupported weights. Assert rejection reasons and exact
   name/ordinal behavior.
4. **[Plan]** Reuse `Orbit`, `Zoom`, `Fit`, `ExportPreview`, and `ExportAnimatedPreview`; do
   not add a second renderer or camera model. Freeze camera and pose state during export.
5. **[Plan]** If source timing is required, decode BCFG timing/loop data before changing GIF
   delays; otherwise retain the current “approximate timing / derived render” limitations.
6. **[Plan]** Treat animated WebP as a separate dependency/encoder project; do not claim it is
   available based on the ImageMagick comment alone.
