# Thumbnail stand pose, 0/50/80 rule and ev effect fixes (2026-12-27)

Agent 1 work report. Branch `work/agent1-equipment-item-naming-2026-12-26`: one commit on top of
release head `d79938a` (`d79938a8df74737fe20cc773cb3fd2a8ef8197b9`), pushed once to `gitlab-dqix`
fast-forward only; no merge.

## Summary

- Thumbnails now try 0%, 50% and 80% of the chosen clip with real material transparency. They use
  the first frame that draws visible pixels. If all three are blank, they use the existing fallback
  path: other clips at 0/50/80, then ignore-alpha on the chosen clip's 80% frame, then rest pose
  ignore-alpha. Models without a clip try material frames at 0/50/80.
- A clip named exactly `"stand"` (ordinal comparison, no substring or case fold) is the thumbnail
  pose. Native evidence: `s000.chr` member `stand.nsbca` has NSBCA animation name `stand`; apicula
  emits DAE clip name `stand`; the product reads clip `Name == "stand"`. `ThumbnailRasterVersion`
  is `dqix-model-raster-11` (was `dqix-model-raster-10`).
- All 15 failing model contexts in the three error groups now load: 12 self-intersecting/touching
  concave quads (4 effects, 8 maps) and 3 huge finite inverse-bind numbers (3 effects). Probe
  counts: 15/15 load.
- `ev999993200` did not lose its clip and the clip was decoded correctly. It has no skeletal motion
  (5 joints, constant scale tracks); its animation is BTA0 U translation plus BMA0 alpha on four
  materials whose material flag bit 0 is clear. The product ignored BTA0 scale/translation on those
  non-extension materials. The preview now applies the native BTA0 SRT rule.
- No file in these 15 groups is genuinely malformed. The files hold valid native quads that the
  hardware draws as a source-order quad fan, or neutral bind matrices that apicula scaled up by its
  1e-6 zero-scale clamp. The product checks were too strict.
- No ROM was read. No ROM-derived data, prepared workspace file or cache is committed.

## Completed

### 1. Thumbnail 0/50/80 pose rule and exact `stand` clip

Files: `src/DqixDesktop/Models/DqixModelPreview.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs`,
`Test-DqixModelThumbnails.ps1`, `scripts/Test-DqixThumbnailTransparency.ps1`, `tests/registry.json`.

- `DqixModelSkin.ThumbnailClipIndex(mesh)` returns the index of the clip whose `Name` equals
  `"stand"` with `StringComparison.Ordinal`; otherwise it returns `DefaultClipIndex(mesh)` (first
  clip, or -1 when no clip exists).
- `DqixModelSkin.ClipFractionTime(mesh, clipIndex, fraction)` returns 0, 50% or 80% of the clip's
  last sample time. `DqixModelSkin.MaterialFrameAtFraction(mesh, fraction)` returns the matching
  BTA0/BMA0/BTP0 frame index. `FirstClipFallbackTime` and `DefaultClipIndex` keep their old results.
- `RenderModelThumbnailCore`:
  - Clip model: chosen clip at 0%, 50%, 80% with real transparency and its native material frame.
  - If all three frames are blank: other clips at 0/50/80 with real transparency; then the chosen
    clip at 80% with ignore-alpha/two-sided/turned-yaw options; then rest pose with those options.
  - No-clip model with material animation: rest pose, then material frames at 0/50/80 with real
    transparency, then ignore-alpha on the 80% material frame.
- Native name evidence (probe5, repeated in probe12): `data\chara_sub\s000.chr` contains
  `stand.nsbca`; the NSBCA animation name is exactly `'stand'` (10 frames, 15 tracks); apicula DAE
  clip is `name='stand'`; the product mesh clip is `Name='stand'`. `s001.chr` clips are
  `[stand, walk]`; `s000.chr` clips are `[sit, stand, walk]` even though the package holds
  `[hold.nsbca, sit.nsbca, stand.nsbca, walk.nsbca]`.
- Holdout proof for the exact rule: `data\chara_sub\s129.chr > s129.nsbmd` has a `stand.nsbca`
  animation member, but its loaded clip name is `fall`. The exact name check does not select it as a
  stand model, so its thumbnail pose stays unchanged.
- 758 of 8,804 index contexts have a same-container `stand.nsbca` animation member (mostly
  `data\chara_sub`). Probe13 loaded 754 of them; 753 have an exact `Name == "stand"` clip (582 have
  stand not first, 171 have stand first). The other 4 are the known converter no-output models
  `z038a`, `z038a_f`, `z038c`, `z038c_f` (`data\pack_lv5\enemy.gp2`; apicula opcode 0x48 refusal).
- Changed pose count: **572 of 754 loaded stand contexts** change pose versus the old first-clip
  0/50 rule. 535 change from `appear` at frame 0 to `stand` at frame 0; 26 from `run`; 6 from
  `sit`; 2 from `in`; 1 each from `ren_in`, `out`, `c03gu_in`. One of the 572,
  `s011f08.chr > s011f08.nsbmd`, changes from old `run@0.5-ignore` to new `stand@0.8-ignore` (the
  80% fallback). 44x44 pixel SHA-256 changed for 529 of the 572; 43 pose changes draw the same
  44x44 pixels. 171 stand-first models keep the same pose, 10 models whose stand clip draws no
  pixel at any real frame fall back to the other clip (`r_up@0.5`, unchanged), and `s129` stays on
  `fall@0`.
- Named examples: `s000.chr > s000.nsbmd` old `sit@0` -> new `stand@0`;
  `s003.chr > s003.nsbmd` old `sit@0` -> new `stand@0`;
  `s009.chr > s009.nsbmd` old `in@0` -> new `stand@0`;
  `s011f08.chr > s011f08.nsbmd` old `run@0.5-ignore` -> new `stand@0.8-ignore`.

### 2. `ev` / effect failures: causes and fixes

Files: `src/DqixDesktop/Models/DqixModelGeometry.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs`.

#### 2a. Self-intersecting / touching planar quads — 12 models

- Named models (direct read count of non-simple quads in parentheses): effects `ev040100100` (1),
  `ev165300200` (1), `ev208910000` (1), `kadai1_okayama` (4); maps `B03M0200` (1),
  `B06M0400` (1), `F07M02G2` (1), `H07M0000` (1), `S01M01E2` (1), `X03M0105` (1), `X04M0006` (1),
  `X05M10E8` (1). Two of the 12 also have a normal concave quad that already worked (`B03M0200`,
  `kadai1_okayama` has 4 self-crossing quads).
- Exact cause: the NSBMD has a valid 4-vertex quad. The hardware quad primitive always splits it on
  the source 0-2 diagonal (`DqixModelResources.EmitRun` primitive 1 emits `(0,1,2)` and `(0,2,3)`).
  In `ev040100100.nsbmd` shape 10 quad 3, node 11 has Y scale 0, so two native vertices project to
  one sliver and the converted planar quad becomes a near-touching bowtie. Some map quads are
  folded or touch a non-adjacent edge in the source data. The product's planar concave check
  rejected every self-crossing or touching quad and had no native fan path for them.
- Fix: `ConcaveTriangles` now returns the native source-order fan `(0,1,2),(0,2,3)` when either
  diagonal pair intersects or touches (`SelfIntersectingQuads++` on `DqixModelMesh`). Non-warped
  concave quads that do not self-intersect keep the interior-diagonal rule; warped concave quads
  keep the existing preview fan. No triangulation is guessed: the fan is the native DS rule.
- Probe result: all 12 convert and load. `ev040100100` clip is 41 frames, rate 60, 18 tracks;
  frame 0 alpha is 0 and draws no pixels; 50% frame renders 226 pixels at 44x44 with 322.17 units
  first-part max vertex motion; 80% frame renders 228 pixels. `ev055000900` 50% frame renders 619
  pixels with 365.32 units first-part max vertex motion.

#### 2b. "Invalid finite COLLADA number" — 3 models

- Named models and exact values: `ev055000900` max `142304651.95264491` (2 tokens),
  `et1031` max `182405741.66835305` (3 tokens), `ev180001700` max `142542602.5390625` (1 token).
  All tokens are in `controller-bind-poses-array` (`INV_BIND_MATRIX`); geometry and animation arrays
  stay below 1e8.
- Exact cause: nodes with zero scale at rest are clamped by apicula to 1e-6 in node matrices. The
  neutral inverse-bind matrix therefore holds finite values around 1e8. The product rejected every
  COLLADA number with `Math.Abs(v) >= 1e8`, including `INV_BIND_MATRIX`.
- Fix: `Numbers` / `Source` take a bound (default `1e8`); only the `INV_BIND_MATRIX` call uses
  `1e12`. The neutral bind residual check `< 0.0002` is unchanged and proves each bind is neutral.
  Probe residuals: `ev055000900` 5.68e-14, `et1031` 3.73e-9, `ev180001700` 2.84e-14.

#### 2c. `ev999993200` animation

- Clip data is not lost and not mis-decoded: product read gives 1 clip `ev999993200`, 22 frames
  (0..21), rate 60, duration 0.35 s, 5 tracks; 4 parts, 168 triangles, 192 vertices, 5 joints, 8
  material tracks (4 BTA0 UV + 4 BMA0 colour/alpha). Skeletal tracks are constant scale only; the
  model has no skeletal motion natively.
- Real animation is material animation on `Material9`, `Material10`, `Material13`, `Material15`
  (matching NSBMD material names): BTA0 channel 3 U translation moves from 0 to 4096 fx16 (4096 =
  1.0) over 21 distinct samples; BMA0 alpha is 0 at frame 0 and 31 at frames 1..21; diffuse is
  0x7FFF.
- Exact cause: all four materials have addressing `Flags = 0x1FCE` (bit 0 clear). The product
  `ApplyMaterialAnimation` gated per-frame scale/translation behind `ResolveTextureTransform`, which
  requires bit 0 set (`extensions`). Native Nitro SDK source (`RushRE/SonicRushAdventure-Decomp`
  commit `0ad6611d3b6e76c694f7cd381fe09e93ecc0f22d`, `lib/NitroSystem/src/g3d/sbc.c`, `nsbta.c`,
  `anm.c`, recorded in `docs/workbench/effect-visibility-material-animation-2026-12-24.md` lines
  375-392): flag bit 0 is `NNS_G3D_MATFLAG_TEXMTX_USE`; `sbc.c` skips only the static texture matrix
  when it is clear, but `nsbta.c` always writes animated scale/rotation/translation and sets
  `TEXMTX_SET` for every named material. So BTA0 animation on a flag-bit-0-clear material must
  apply.
- Fix: `DqixModelSkin.ApplyMaterialAnimation` keeps the extension path unchanged. When bit 0 is
  clear and the transform is resolved, it sets the texture transform from the BTA channels with
  fx16 units: `UMultiplier=S`, `VMultiplier=T`, `UOffset=-U*S`, `VOffset=1-T+V*T` (same signs as
  `ResolveTextureTransform`), checks finite values, then applies rotation as before. Rest UV
  restore is unchanged.
- Probe result (44x44, 0/50/80 rule): frame 0 transparent (0 px, alpha 0, UV0 `0.2143,0.9271`);
  50% frame 10 renders 403 px, UV0 `-0.2357,0.9271`, alphas 31; 80% frame 16 renders 421 px, UV0
  `-0.5357,0.9271`. The UV now scrolls with the clip; before the fix UV0 stayed constant.

### 3. Tests updated and added

- `Test-DqixModelThumbnails.ps1`: raster version 11; exact `stand` selection, no case-fold or
  substring, 0/50/80 clip times, material frame fractions 0/7/12.
- `scripts/Test-DqixThumbnailTransparency.ps1`: raster version 11; 16-frame material track maps
  0/50/80 to 0/7/12 and the 80% frame draws visible pixels after alpha-0 frames.
- `scripts/Test-DqixModelGeometryPreview.ps1`: planar bowtie and touching edge use the native
  0-2 fan and set `SelfIntersectingQuads`; huge neutral inverse bind (`1e7` scale, translation
  `-2e9`) loads; non-neutral huge bind still rejects; geometry position `1e9` still rejects
  (`Invalid finite COLLADA number`); non-extension BTA0 scale/U translation applies to UV and rest
  restore returns source UV.
- `scripts/Test-DqixGeometryRecovery.ps1`: bowtie and touching fixtures assert the native fan and
  `SelfIntersectingQuads` (suite needs fixture arguments and is not in the 153-suite gate list; it
  was not run standalone here).
- `tests/registry.json`: note updated to raster 11 and 80% material frame.

## Verified

All commands ran on Windows PowerShell 5.1 `-STA` with `DQIX_COMPILE_CACHE` set. "Passed" means the
suite exited 0 and reported its checks. Real model checks used a copy of the prepared workspace in
`%TEMP%` and a probe cache inside that copy (`VIEWER_USER_DATA\agent1-r2-probe`); no prepared data
was changed in the project workspace.

| Check | Result | Notes |
| --- | --- | --- |
| `scripts/Test-DqixThumbnailTransparency.ps1` | Passed: 13 checks | Final code. |
| `scripts/Test-DqixModelGeometryPreview.ps1` | Passed: 58 checks | Final code. |
| `Test-DqixModelViewportResize.ps1` | Passed: 161 checks | Final code, includes dual BTA0/BMA0 track check. |
| `Test-DqixModelThumbnails.ps1` | Passed: 198 checks | Final code. |
| Direct DAE read of 15 failing conversions (probe10) | Passed: 15/15 load | 12 quad models, 3 bind-number models. |
| Product load + 44x44 render of 15 contexts (probe9, fresh cache) | Passed: 15/15 load | All 15 render a thumbnail frame after the clip/material rule. |
| `ev040100100` / `ev055000900` clip frames (probe9) | Passed | 44x44 50% frame visible 226 / 619 px; first-part vertex motion 322.17 / 365.32 units. |
| `ev999993200` clip frames (probe9) | Passed | 22 frames, 5 joints; UV0 changes across 0/50/80; 50% 403 px, 80% 421 px. |
| Stand-context measurement (probe13) | Completed | 758 contexts; 754 loaded; 753 exact `stand`; 572 changed pose; 529 changed pixels. |
| Full gate `tests/Run-DqixFullGate.ps1` with `DQIX_COMPILE_CACHE` | Passed: 141 passed, 0 failed, 12 skipped, 0 no-code (exit 0) | 153 suites, 15 min 6 s (17:03:45-17:18:51); Release build 28.8 s; log `%TEMP%\agent1-r2\gate.log`. The 12 skips are the same missing ROM/optional-fixture suites as before (PreviewBackground, SymbolNativeAudit, OptionalFonts, FontSealedExport, MapGeometryContract, GpcVerifier, Obg, OverlayEvidence, PlayerPreviewRealSample, PlayerPreviewWorkspaceInventory, TextureCoverage, TextureEvidence). |

## Measurements

| Item | Value |
| --- | --- |
| Index contexts | 8,804 |
| Contexts with `stand.nsbca` animation member | 758 |
| Stand contexts loaded / failed load | 754 / 4 (`z038a`, `z038a_f`, `z038c`, `z038c_f`, converter no output) |
| Loaded stand contexts with exact clip `Name == "stand"` | 753 |
| Exact stand clip not first / first | 582 / 171 |
| Stand contexts with thumbnail pose changed vs old first-clip 0/50 rule | 572 of 754 loaded (all with stand clip not first) |
| Stand contexts with 44x44 thumbnail pixel change | 529 of 572 changed-pose models |
| Stand contexts unchanged pose | 171 stand-first + 10 other-clip fallback + 1 non-exact `s129` |
| Stand fallback at 80% ignore-alpha | 1 (`s011f08`, old `run@0.5-ignore` -> new `stand@0.8-ignore`) |
| Self-intersecting/touching quad models fixed | 12 (4 effects, 8 maps; 15 non-simple quads total) |
| Huge finite inverse-bind models fixed | 3 (max values 1.43e8, 1.82e8, 1.43e8) |
| `ev999993200` clip | 22 frames, rate 60, 0.35 s, 5 constant skeletal tracks, 8 material tracks |
| `ev999993200` 0%/50%/80% 44x44 pixels | 0 / 403 / 421 px; UV0 U `0.2143` / `-0.2357` / `-0.5357` |
| `ev999993200` clip frame count | 22 frames (0..21), same as NSBCA and DAE in this probe |

## Defects

Fixed in this commit:

- Thumbnail recipe had no 80% check and no exact `stand` clip preference; raster version was 10.
- Planar self-intersecting/touching quads were refused even though native quads always use the
  source-order 0-2 fan (12 models).
- `INV_BIND_MATRIX` used the 1e8 geometry number bound; apicula's 1e-6 zero-scale clamp makes valid
  neutral bind values up to about 1.82e8 (3 models).
- BTA0 scale/translation was ignored on non-extension materials (`Flags & 1 == 0`), so
  `ev999993200` material UV animation did not move.

Open or out of scope:

- `DqixAnimationFormats.ReadBma` in `src/DqixDesktop/DqixModelResources.cs` (All Files/export
  decoder, not the preview decoder) still reads BMA0 from `MAT0` base `0x14` instead of the
  animation record `0x44`, and computes `lastInterp/step + 1` (23 samples for `ev999993200` instead
  of 22). The preview path uses `DqixAreaScenes.ReadMaterialTracks`, which is correct; this was
  left unchanged to keep the commit scoped.
- The 4 `z038a*`/`z038c*` models still fail with converter no output (apicula opcode 0x48); they
  are in the known E3 bucket and one of them (`z038a` family) holds a `stand.nsbca` member.
- The 155 Empty geometry models and 1 derived-cache-limit model are unchanged and out of scope.
- A full 8,804-row clean-cache thumbnail sweep was not run here. Non-stand models affected by the
  new 80% rule or the non-extension BTA fix were not counted across the full index. The rule and
  BTA fix are covered by synthetic tests; the stand subset was measured directly.

## Remaining

- Agent 2 merges this branch into `release/v1.0-integration`.
- Rerun the full 8,804-row thumbnail sweep on the merged release to confirm 0 blank regressions and
  to count all non-stand 80%/BTA thumbnail changes.
- Optional follow-up: fix `DqixAnimationFormats.ReadBma` (export decoder) with a focused test.
- Optional follow-up: apicula zero-scale clamp output for inverse bind (product now accepts it).

## Integration

- Base: `d79938a8df74737fe20cc773cb3fd2a8ef8197b9` (release head). Branch:
  `work/agent1-equipment-item-naming-2026-12-26`, one commit alone on top of base. Push:
  fast-forward once to `gitlab-dqix`; no force-push; no merge.
- Files: `src/DqixDesktop/Models/DqixModelGeometry.cs`,
  `src/DqixDesktop/Models/DqixModelPreview.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs`,
  `Test-DqixModelThumbnails.ps1`, `scripts/Test-DqixGeometryRecovery.ps1`,
  `scripts/Test-DqixModelGeometryPreview.ps1`, `scripts/Test-DqixThumbnailTransparency.ps1`,
  `tests/registry.json`, and this report.
- `tests/workbench/helper-port-drift.json` is not changed: none of the six tracked helpers changed.
- No ROM-derived data, prepared workspace file, cache, log or binary is staged. Full gate build
  outputs under `src/DqixDesktop/bin` and `obj` are gitignored.

## Next action

Agent 2 merges `work/agent1-equipment-item-naming-2026-12-26` and reruns the full thumbnail sweep.
Then run the later native-thumbnail directive from Master.

## Blockers

None.
