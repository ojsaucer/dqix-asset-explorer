# Effect model visibility and material animation: read-only diagnosis (2026-12-24)

Agent 2 diagnosis for Jay's 2026-12-24 report ("some meshes lack proper material animation,
or elements that should be invisible are always rendered"). Read-only work: no product
source changed, no build run, no application window opened. Branch
`work/v1-effect-visibility-research`, base head `cd0b160` (release integration branch).

Evidence source: user's USA ROM, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, prepared read-only
workspace `v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f/UNPACKED/data/data`. No
ROM-derived asset is committed with this report.

## Completed

- Read the production reader, converter staging, preview and raster paths at `cd0b160`:
  `DqixModelResources.cs` (`LoadCore`, `MaterialAddresses`, `ResolveTextureTransform`,
  `ReadRenderCommands`, `DqixNsbmd`, `DqixNsbca`), `Maps/DqixAreaScenes.cs`
  (`ReadMaterialTracks`, `ReadPatterns`), `Models/DqixModelRaster.cs`
  (`ApplyMaterialAnimation`, `NativeOpacityEvidence`, `RenderChain`, `DrawTriangle`, `Pose`)
  and `Models/DqixModelPreview.cs` (material animation toggle, frame selection, rest state,
  blank-rest fallbacks).
- Full metadata scan of all 1,421 `data/effect/*.chr` containers and the unique nested
  containers in `bin/btarc.nsarc`: chunk signatures and model presence only. This is an
  inventory, not a count of hide mechanisms.
- Deterministic 31-model sample (20 evenly spaced animated containers, 8 pattern-bearing
  containers, targeted `eb0500.chr`, `b003000.chr`, `ev001_kenhikari.chr`, and
  `btarc.nsarc!eb0420.chr`; `eb0500` was already in the uniform set, so 3 targeted models
  were added) decoded through the production readers. Measured per model: chunks, nodes,
  materials, textures, SBC render script, BCA scale tracks, BMA alpha tracks, BTA UV tracks,
  material addressing flags, BTP pattern keys and texture alpha.
- Outside research checked against bytes: apicula viewer/converter support, Nitro SBC
  command 0x02 node visibility, NSBMD node flags, DS polygon alpha rules, Nds4j and noclip
  SBC handling, DQIX effect notes.

## Verified

### 1. Animation chunks the effect models carry (full inventory)

All 1,421 `data/effect/*.chr` containers hold one NARC with one BMD0 model. 1,417 carry at
least one animation chunk; 4 carry none. 1,365 BMD0 files embed TEX0; 56 do not. No container
has BVA0 (node visibility animation), and no container has a separate BTX0 member.

| Chunk combination (data/effect, 1,421 containers) | Containers |
|---|---:|
| BCA0 + BMA0 + BTA0 | 650 |
| BCA0 + BMA0 | 561 |
| BCA0 only | 155 |
| BCA0 + BMA0 + BTA0 + BTP0 | 22 |
| BCA0 + BMA0 + BTP0 | 18 |
| BCA0 + BTA0 | 10 |
| BCA0 + BTP0 | 1 |
| no animation chunk | 4 |

`btarc.nsarc` holds 12 unique nested effect containers after the 12 `.svn/text-base` copies
are removed: 7 BCA0+BMA0, 3 BCA0 only, 1 BCA0+BTP0 (`eb0420.chr`), 1 BMD0 only (`eb0410.chr`).

### 2. What our preview and raster apply, ignore or apply partly

| Chunk / script | Production code | What happens in the preview |
|---|---|---|
| NSBCA (BCA0) | `DqixNsbca.Read`; converter clip; `DqixModelSkin.Pose` | Applies joint SRT when a clip is selected. `SampleSmooth` returns the authored matrix verbatim at a frame; `Decompose` rejects a zero-scale row, so a zero-scale neighbour falls back to step (`DqixModelRaster.cs` ~1490-1590). Zero scale is preserved, not turned into NaN. |
| NSBMA (BMA0) | `DqixAreaScenes.ReadMaterialTracks(uv:false)`; attached after BTA0 in `DqixModelResources.LoadCore` (lines 2646-2663) | Decoded (5 channels, alpha is channel 4). Applied only when the Material animation box is on and `clipIndex >= 0`. For a material that also has a BTA0 track, the BTA0 track is first in `MaterialTracks`, so `FirstOrDefault(t => t.Material == part.MaterialName)` (`DqixModelRaster.cs` 1255) picks BTA0 and the BMA0 colour and alpha are dropped. When BMA0 is reached, alpha 0 still renders opaque (below). |
| NSBTA (BTA0) | `DqixAreaScenes.ReadMaterialTracks(uv:true)`; attached first; `ResolveTextureTransform` (`DqixModelResources.cs` 1301) | Applied only with material animation on and a skeletal clip selected. Scale and translate animate only when the material address flag bit 0 is set (`extensions = (mode.Flags & 1) != 0`); otherwise `UOffset = VOffset = 0` and `UMultiplier = Width / texture.Width`, so the BTA0 scale/translate values are overwritten but have no effect. Rotation is an approximate centre rotation (all sampled rotation channels are identity 0x10000000). |
| NSBTP (BTP0) | `DqixAreaScenes.ReadPatterns`; `DqixModelPatternAttach.Attach`; resolver in `LoadCore` lines 2664-2730 | Applied only with material animation on and a skeletal clip selected. Per-frame PNGs resolve only from the model's own TEX0, by exact texture and palette name. `ApplyMaterialAnimation` uses `PatternClips.FirstOrDefault()` and the first matching track. In the sample, all 10 pattern models had one pattern clip, all 58 tracks and all 202 texture references (46 different texture names) resolved. |
| NSBVA (BVA0) | not read | Not present in any of the 1,421 effect containers. Node visibility animation is not a mechanism in these files. |
| SBC render command 0x02 (node visibility) | `DqixModelResources.ReadRenderCommands` ~6538: `else if (command == 2) cursor += 2;` | The node ID and visibility byte are discarded. The converter (apicula `render_cmds.rs`) also discards 0x02. All shapes, including shapes on nodes marked not displayed, reach the preview. |
| Polygon alpha (base) | `PolygonAttr` bits 16-20 become `NativeAlpha` / `BaseNativeAlpha`; `DqixModelRaster.NativeOpacityEvidence` line 701 | Values 1..30 apply opacity only when the part has alpha evidence (part flag or bound texture has a texel below 255). Value 0 and value 31 both return false, so base alpha 0 is drawn fully opaque. |

### 3. How the game hides a mesh: mechanisms proven from the sampled bytes

DS polygon alpha is 0 = wireframe (interior transparent; GBATEK and NITRO manual), 1..30 =
translucent, 31 = solid. DQIX effect meshes use alpha 0 and alpha transitions as their main
show/hide control. The sampled models use these mechanisms:

1. **BMA0 polygon alpha reaches 0 to hide a material for part of the clip.** All 266 BMA0
   tracks in the 31-model sample reach alpha 0; 230 start at 0; 169 reach 31. Example
   `eb0500.chr`: both materials have 16-frame BMA0 alpha `[0 x12, 31, 20, 10, 0]`, with
   polygon base alpha 0. This matches the DQIX wiki `eb0500` description ("alpha 0 up to
   frame 11 and then 31, 20, 10 and 0"). Our raster draws alpha 0 opaque, so the trail is
   visible on every frame, and its BMA0 track is also shadowed by BTA0 (below).
2. **Base polygon alpha 0 at rest.** 232 of 293 materials in the sample have polygon base
   alpha 0 (23 of 31 models); `eb0500`, `b003000`, `ex0500` and `ana.chr` are all-0. At the
   default rest pose the preview restores `NativeAlpha = BaseNativeAlpha` and then treats 0
   as opaque, so meshes that are hidden at rest are drawn.
3. **BCA0 scale track goes to zero to hide a node's geometry.** 20 scale tracks in 4 of 31
   models reach exactly 0: `ev031600000.chr` (node 19 `_013_wa1`, frame 5/9),
   `ex0500.chr` (node 4 `mflash1`, frame 0/21), `em0010.chr` (12 `grid*` nodes, frames 21-23
   of 24), `em1630.chr` (6 `grid*` nodes, frames 21-29 of 31). All 20 target nodes that carry
   shapes. This is a real hide mechanism. The preview pose keeps zero scale (authored frames
   return the stored matrix; neighbours that fail decomposition fall back to step), so it is
   not a proven preview defect; a visual check is still listed under Remaining.
4. **SBC node visibility bit 0 hides a node's shapes statically.** 13 of 342 node draw
   commands in 2 of 31 models have visibility 0, and all 13 carry a shape: `em0010.chr` marks
   12 `dummy*` nodes not displayed; `em1010.chr` marks node 1 `_10_ba` not displayed. Nitro
   SDK docs for `NNS_G3D_SBC_NODE` say: "If the lower order bit is 1, the node will be
   displayed. If the bit is 0 the node will not be displayed. ... polygons in the node are
   displayed or not displayed." Children are independent; in `em0010` the hidden dummy nodes
   are parents of visible `grid*` nodes. Our reader and converter ignore 0x02, so these 13
   shapes are rendered. In `em0010` each hidden shape is one triangle with `Scene_Material`
   (flat, no texture, base alpha 0), so the preview draws black triangles that the game does
   not draw. In `em1010` the hidden shape is one textured triangle with `Scene_Material`
   (base alpha 31; its BMA0 alpha is 31 on frame 0 and 0 afterwards).
5. **NSBMD node flags do not hide nodes.** `nsbmd_docs` defines the 16-bit node flag as
   transform/pivot bits only (bits 0-10; bits 11-15 ignored). This matches the bytes: high
   "ignored" bits appear in 30 of 31 sampled models and have no visibility meaning.
6. **Not used as a hide mechanism in this sample:**
   - BTA0 texture scale zero: 0 of 65 BTA0 tracks reach zero in either scale axis.
   - BTP0 texture pattern swap to an empty or fully transparent texture: 0 of the 202
     pattern texture references (46 different texture names) are fully transparent; the 58
     tracks reference own TEX0 textures and palettes only. Pattern swaps are flipbook frames,
     not hides.
   - NSBVA visibility animation: no BVA0 in any effect container.
   - Rest-pose zero node scale exists in 3 models (`b015030.chr` and `z048210.chr` node
     `eff` = [0,0,0]; `ex0500.chr` `mflash1` = [0,0,1]). That is a geometry collapse, not
     alpha or a visibility flag.

### 4. Code causes that match the report

- **Alpha 0 is deliberately opaque.** `DqixModelRaster.NativeOpacityEvidence` (line 701)
  returns false for `NativeAlpha <= 0 || >= 31`. `DrawTriangle` (~1015) then multiplies
  pixel alpha only when `nativeOpacity` is true. `RenderChain` (~614) retries with native
  opacity off and, when the model is blank, with `ignoreAlpha` on (`FallbackIgnoreAlphaWhenBlank`
  is set in `DqixModelPreview.cs` line 610). The source comment states the intent: "NativeAlpha
  0 is treated as opaque; a zero must never make a model vanish". That rule protects against
  blank models, but it also defeats the main DQIX effect hide mechanism.
- **BTA0 shadows BMA0 on the same material.** `LoadCore` appends BTA0 tracks (lines 2646-2654)
  before BMA0 tracks (lines 2655-2663). `ApplyMaterialAnimation` selects one track per part:
  `var track = mesh.MaterialTracks.FirstOrDefault(t => Material == part.MaterialName)`
  (line 1255). A material with both tracks only ever runs its BTA0 UV branch; its BMA0 colour
  and alpha branch never runs.
- **Static SBC node visibility is dropped.** `ReadRenderCommands` consumes command 0x02 and
  advances the cursor without recording node or visibility. The pinned apicula converter
  likewise emits no node-visibility operation (`Op` has no node op), so the DAE and the
  preview contain all shapes.
- **BTA0 non-extension tracks are inert.** `ResolveTextureTransform` sets
  `extensions = (mode.Flags & 1) != 0`. When false it computes the static material scale
  (`Width / texture.Width`) and leaves offsets at 0, so the per-frame `ScaleX/ScaleY/TranslateX/
  TranslateY` set by `ApplyMaterialAnimation` (lines 1259-1261) do not change the UV result.
- **Material animation needs a skeletal clip and the toggle.** `DqixModelPreview` auto-enables
  the toggle when `MaterialTracks` or `PatternClips` exist (line 3363), but applies material
  animation only when `materialAnimation && clipIndex >= 0` (lines 4659, 4707, 5291). The
  default rest view (`clipIndex == -1`) calls `RestoreMaterialBase`, so it shows the unanimated
  base state. Material frames come from skeletal clip time; in this sample every BMA0, BTA0 and
  BTP0 clip had the same frame count as its BCA0 clip.

### 5. Outside research comparison

- **apicula** (`scurest/apicula`, pinned converter commit `3d4e91e`): converts NSBCA joint
  animations; its file-type wiki says NSBTP works only in the viewer ("you can't convert
  them"), NSBTA support is viewer-only and limited to UV offsets, and NSBMA/NSBVA are not
  documented or converted. Its `src/nitro/render_cmds.rs` treats 0x02 as Unknown with two
  parameters and returns no draw op. This agrees with our result: the DAE carries geometry and
  joint clips, while material and pattern animation must be applied by our own code.
- **Nitro SBC node visibility:** TWL SDK docs for `NNS_G3D_SBC_NODE` state that operand 2 bit
  0 = node displayed, 0 = node not displayed, and that the node's polygons are displayed or
  not displayed accordingly. DSHack NSBMD SBC table and Nds4j `HANDOFF-3D.md` give the same
  two operands (node ID, visibility). noclip's `nns_g3d/render.ts` parses the visibility byte
  but does not use it; apicula notes that changing the byte from 1 to 0 stops a model from
  drawing. No source treats it as a transform flag.
- **DS polygon alpha:** GBATEK and the NITRO Programming Manual define polygon alpha 0 as
  wireframe (interior transparent), 1..30 translucent, 31 solid; GBATEK's alpha-blending page
  adds that pixels with polygon alpha 0 are not rendered. This supports treating alpha 0 as
  hidden for effect meshes.
- **DQIX public notes:** the DQIX decompilation wiki documents NSBMA alpha writes and the
  `eb0500` example (alpha 0 through frame 11, then 31, 20, 10, 0; texture at scale (1, 1/2)
  sliding for the last four frames). That matches our decoded `eb0500` bytes exactly. No
  public DQIX or Nitro source found gives a rule for non-extension BTA material flags, so the
  `Flags & 1` gate remains a local rule that needs proof before changing.
- Sources: `https://github.com/scurest/apicula/wiki/FILETYPES`,
  `https://github.com/scurest/apicula/blob/master/src/nitro/render_cmds.rs`,
  `https://twlsdk.randommeaninglesscharacters.com/docs/twl/TwlSystem/g3d/sbc/SBC_NODE.html`,
  `https://wiki.dshack.org/Wiki.jsp?page=NSBMD`,
  `https://raw.githubusercontent.com/scurest/nsbmd_docs/master/nsbmd_docs.txt`,
  `https://github.com/turtleisaac/Nds4j/blob/main/HANDOFF-3D.md`,
  `https://github.com/magcius/noclip.website/blob/main/src/nns_g3d/render.ts`,
  `http://problemkaputt.de/gbatek-ds-3d-polygon-attributes.htm`,
  `http://problemkaputt.de/gbatek-ds-3d-toon-edge-fog-alpha-blending-anti-aliasing.htm`.

## Remaining

- **No full mechanism count.** The 1,421-container scan covers chunk presence only. The
  mechanism frequencies come from a deterministic 31-model sample, not a random sample and
  not a full count. Do not quote them as full-ROM totals.
- **No rendered frame was checked.** Per the read-only brief, no exe was built and no window
  was opened. The defects below rest on byte decodes plus code reading, not on observed
  pixels. A visual check of `eb0500`, `b003000`, `em0010`, `em1010` and `ex0500` is still
  needed after any fix.
- **SBC visibility in DQIX runtime.** The static visibility byte is proven. Game-side runtime
  overrides (BEFF scripts or callbacks) were not traced. `em1010` has a hidden node whose
  `Scene_Material` BMA0 alpha is 31 on frame 0 and 0 after; the byte says the node is not
  displayed, and the reason for the animated alpha is not proven.
- **Non-extension BTA rule.** Why 34 of 65 BTA0 tracks sit on materials with flag bit 0 clear
  is not proven. Do not enable that path without a Nitro SDK or visible-data proof.
- **Zero-scale BCA and pattern swap not seen in a renderer.** `DqixNsbca` and `Pose` code
  preserve zero scale, but no DAE or frame was inspected. The pattern PNG swap and cache-path
  rewrite were verified by code and name resolution only; multiple pattern clips per model
  were not present in the sample (all 10 had one clip), so the `FirstOrDefault()` risk for
  multi-pattern BTP0 files is unproven.
- Sample covers only effect-area models in `data/effect/*.chr` and `btarc.nsarc`; monsters,
  maps and character models were not sampled.

## Measurements

### Sample aggregate (31 models; not a full count)

| Measure | Count |
|---|---:|
| Sampled models with BCA / BMA / BTA / BTP / BVA | 31 / 27 / 18 / 10 / 0 |
| Materials (total) | 293 |
| Materials with polygon base alpha 0 / 31 / 1..30 | 232 / 54 / 7 |
| Models with at least one base-alpha-0 material | 23 / 31 |
| BMA0 tracks (total) | 266 |
| BMA0 tracks that reach alpha 0 / start at 0 / reach 31 | 266 / 230 / 169 |
| BMA0 tracks on materials whose texture has a texel below 255 | 266 |
| BMA0 tracks masked by a BTA0 track on the same material | 53 (17 models any, 6 models all) |
| BTA0 tracks (total) / bound and resolved | 65 / 65 |
| BTA0 tracks with extension flag bit 0 set (10 baked, 21 unbaked) | 31 |
| BTA0 tracks with flag bit 0 clear (scale/translate ignored) | 34 (12 models any, 8 models all) |
| BTA0 tracks with zero scale / non-identity rotation | 0 / 0 |
| BTP0 models / tracks / keys / pattern clips per model | 10 / 58 / 1,484 / 1 each |
| BTP0 texture references (46 different names): own TEX0 exact / palette names matched / fully transparent | 202 (46) / all / 0 |
| SBC node draw commands: visible / visibility 0 / unknown | 329 / 13 / 0 |
| Models with visibility-0 node draws / shapes on those nodes | 2 / 13 |
| BCA0 clips / scale tracks reaching 0 / models | 31 / 20 / 4 |
| Models with rest-pose zero node scale | 3 (3 nodes) |

All sampled BMA0, BTA0 and BTP0 tracks matched a model material name and had the same frame
count as the BCA0 clip.

### Sampled model table

Chunk names omit the trailing `0` (BCA = BCA0, and so on). Codes used in the last column:

- `BMA a0 n/m` = n of m BMA0 tracks reach alpha 0; `mask k` = k of those tracks share a
  material with a BTA0 track and are dropped even when animation is on.
- `BTA noext n/m` = n of m BTA0 tracks are on materials with flag bit 0 clear, so UV
  scale/translate animation is ignored.
- `SBC vis0 n` = n SBC node draws have visibility bit 0 (node hidden in game; its shapes
  still render in our preview).
- `BCA scale0 n` = n BCA0 scale tracks reach zero (preview pose keeps the zero scale).
- `base a0 n/m` = n of m materials have polygon base alpha 0 (rest state; drawn opaque).
- `rest scale0 name` = rest-pose node with a zero scale component.

| Model | Chunks | Hide mechanism(s) found |
|---|---|---|
| `ana.chr` | BCA,BMA | BMA a0 20/20; base a0 20/20 |
| `b015030.chr` | BCA | rest scale0 eff |
| `b100041.chr` | BCA | (empty model: 0 materials, 0 triangles) |
| `b109010.chr` | BCA,BMA,BTA | BMA a0 7/7, mask 7; BTA noext 3/7; base a0 7/7 |
| `eb0500.chr` | BCA,BMA,BTA | BMA a0 2/2, mask 2; base a0 2/2 |
| `em1010.chr` | BCA,BMA | BMA a0 18/18; SBC vis0 1; base a0 17/18 |
| `et0500.chr` | BCA,BMA,BTA | BMA a0 6/6, mask 2; base a0 6/6 |
| `et1250.chr` | BCA,BMA,BTA | BMA a0 8/8, mask 2; BTA noext 2/2; base a0 8/8 |
| `et2930.chr` | BCA,BMA,BTA | BMA a0 5/5, mask 1; BTA noext 1/1 |
| `ev031600000.chr` | BCA,BMA,BTA | BMA a0 7/7; BTA noext 2/2; BCA scale0 1; base a0 5/19 |
| `ev065100000.chr` | BCA,BMA,BTA | BMA a0 9/9, mask 3; BTA noext 3/6; base a0 6/12 |
| `ev145100120.chr` | BCA,BMA,BTA,BTP | BMA a0 8/8, mask 5; BTA noext 5/5; base a0 8/8 |
| `ev175000500.chr` | BCA,BMA,BTA | BMA a0 10/10, mask 4; BTA noext 1/11; base a0 10/17 |
| `ev291600100.chr` | BCA,BMA,BTA | BMA a0 12/12, mask 4; BTA noext 4/4; base a0 10/12 |
| `ex0500.chr` | BCA,BMA | BMA a0 12/12; BCA scale0 1; base a0 12/12; rest scale0 mflash1 |
| `z009010.chr` | BCA,BMA,BTA | BMA a0 2/2, mask 2; BTA noext 2/2; base a0 2/2 |
| `z030220.chr` | BCA,BMA | BMA a0 13/13; base a0 13/13 |
| `z048210.chr` | BCA | rest scale0 eff |
| `z061110.chr` | BCA,BMA,BTA | BMA a0 2/2, mask 2; BTA noext 2/2; base a0 2/2 |
| `z073000.chr` | BCA,BMA,BTA | BMA a0 2/2, mask 2; base a0 2/2 |
| `b018010.chr` | BCA,BMA,BTA,BTP | BMA a0 16/16, mask 2; base a0 16/16 |
| `em0010.chr` | BCA,BMA,BTP | BMA a0 10/10; SBC vis0 12; BCA scale0 12; base a0 11/11 |
| `em0610.chr` | BCA,BMA,BTP | BMA a0 12/12; base a0 13/13 |
| `em1630.chr` | BCA,BMA,BTP | BMA a0 16/16; BCA scale0 6; base a0 16/16 |
| `et1350.chr` | BCA,BMA,BTA,BTP | BMA a0 28/28, mask 1; base a0 28/28 |
| `ev145100110.chr` | BCA,BMA,BTA,BTP | BMA a0 8/8, mask 5; BTA noext 5/5 |
| `ev999993310.chr` | BCA,BMA,BTP | BMA a0 2/2 |
| `z011100.chr` | BCA,BMA,BTP | BMA a0 10/10; base a0 10/10 |
| `b003000.chr` | BCA,BMA,BTA | BMA a0 8/8, mask 8; BTA noext 4/8; base a0 8/8 |
| `ev001_kenhikari.chr` | BCA,BMA,BTA | BMA a0 13/13, mask 1 |
| `btarc.nsarc!eb0420.chr` | BCA,BTP | (pattern swap only; BCA has no scale track) |

### Targeted model evidence

| Model | Bytes and decoded values |
|---|---|
| `eb0500.chr` | 2 nodes, 2 shapes, 2 materials (`Material353/354`), 1 texture `sword_01` (32x64 A3I5, has alpha-0 texels). Polygon attr `0x100080C0`/`0x110080C0` (base alpha 0). BCA0 16 frames, 2 tracks, no scale track. BMA0 16 frames, both materials alpha `[0 x12, 31, 20, 10, 0]`; both masked by BTA0. BTA0 16 frames, scale (4096, 2048), V translate -2048..0, flags `0x1FCD` (extension bit set, baked scale, resolves). Matches the DQIX wiki example. |
| `b003000.chr` | 11 nodes, 8 shapes, 8 materials, 2 textures (32x64 A5I3), 240 triangles. BCA0 17 frames, 6 scale tracks (minimum 0.80, no zero). BMA0 17 frames, all 8 materials alpha 0 until frame 12/13, then e.g. 31, 20, 10, 0 or 31, 15, 0; all 8 masked by BTA0. BTA0 8 tracks: 4 ext flags `0x1FCD` (scale (4096, 2048), V translate -2804..0); 4 non-ext flags `0x1FCE` (V scale 4096..6827, ignored by the preview). SBC has 6 visible node draws. |
| `em0010.chr` | 29 nodes, 28 shapes, 11 materials, 9 own textures, 104 triangles. SBC: 28 node draws, 12 with visibility 0 (dummy nodes `dummy4`..`dummy15`, each owning a 1-triangle shape with flat `Scene_Material`, base alpha 0). BCA0 24 frames, 12 `grid*` scale tracks reach 0 at frames 21-23. BMA0 24 frames, 10 tracks, all reach 0. BTP0 1 pattern, 6 tracks, 24 frames, 21 texture references (7 different names), all own TEX0. Base alpha 0 on all 11 materials. |
| `em1010.chr` | 22 nodes, 19 shapes, 18 materials, 4 own textures. SBC: 19 node draws, node 1 `_10_ba` visibility 0 with shape 0 (`Scene_Material`, base alpha 31, BMA0 alpha 31 on frame 0 then 0 for 30 frames). BMA0 31 frames, 18 tracks, all reach 0. Base alpha 0 on 17 of 18 materials. |
| `ev001_kenhikari.chr` | 14 nodes, 13 shapes, 13 materials, 4 textures, 78 triangles. BCA0 37 frames, 13 scale tracks (minimum 0.20, no zero). BMA0 37 frames, 13 tracks, all reach 0; 1 masked by BTA0 (`Material2`, flags `0x1FC7`, extension set, unbaked). Many materials start at 31 and drop to 0 at frame 1, others fade in steps of 2-3. Base alpha 31 on all 13 materials. |
| `btarc.nsarc!eb0420.chr` | 1 node, 1 shape, 1 material, 4 own textures, 2 triangles. BCA0 9 frames, no scale track. BTP0 1 pattern, 1 track, 9 frames, 8 keys alternating `eb0420_21` and `eb0420_22`; both textures are own TEX0 and have some transparent texels but neither is fully transparent. No BMA0 or BTA0. |

## Defects

- **D1 (high): polygon alpha 0 never hides a part.** `DqixModelRaster.cs`
  `NativeOpacityEvidence` (line 701) returns false for 0, and `DrawTriangle` (~1015) leaves
  pixel alpha unchanged. This affects both rest base alpha 0 (232/293 sampled materials) and
  BMA0 alpha 0 (266/266 sampled BMA0 tracks pass through 0). The existing blank-model fallbacks
  (`RenderChain` ~614, `FallbackIgnoreAlphaWhenBlank` in `DqixModelPreview.cs` 610) can remain
  as the safety net for models whose every part is hidden.
- **D2 (high): BTA0 prevents BMA0 from running on the same material.** Track order in
  `LoadCore` (lines 2646-2663) plus the single `FirstOrDefault` at `DqixModelRaster.cs` 1255
  drops BMA0 colour and alpha on 53/266 sampled tracks; in 6 of 27 BMA models
  (`b109010`, `eb0500`, `z009010`, `z061110`, `z073000`, `b003000`) every BMA track is dropped.
- **D3 (medium): SBC node visibility 0 is ignored.** `ReadRenderCommands` discards command
  0x02, and apicula's converter does the same, so 13 hidden-node shapes in 2 of 31 sampled
  models are drawn (12 flat dummy triangles in `em0010`, 1 textured `Scene_Material` triangle
  in `em1010`).
- **D4 (medium, needs proof): BTA0 scale/translate animation is dropped for flag-bit-0-clear
  materials.** `ResolveTextureTransform` (line 1301) leaves offsets at 0 and static scale for
  34/65 sampled BTA tracks (12/18 BTA models), for example `b003000` materials 360/361/363/365
  (V scale 4096..6827). The gate may be correct (a real limitation of those material modes)
  or too strict; the exact rule is not proven.
- **D5 (low, unproven in sample): only the first pattern clip and first matching track are
  used.** `ApplyMaterialAnimation` uses `mesh.PatternClips.FirstOrDefault()` and
  `Tracks.FirstOrDefault(t => t.Material == part.MaterialName)`. All 10 sampled pattern models
  had one pattern clip, so no loss occurred there; multi-pattern effect containers could lose
  clips.
- **D6 (observation): rest view shows the unanimated base material state.** Material animation
  runs only when the toggle is on and `clipIndex >= 0` (`DqixModelPreview.cs` 4659, 4707,
  5291). For effect models, the base state is mostly hidden (alpha 0, zero scale), so the rest
  view shows hidden parts until D1 is fixed; after D1, an all-hidden rest pose will trigger
  the blank-rest fallback (`ApplyBlankRestFallbacks` line 5394) to show the first clip's mid
  pose.

## Integration

- Worktree: `C:/Users/johnn/Desktop/dqix-wt/v1-effect-visibility-research`, branch
  `work/v1-effect-visibility-research`, base `cd0b160`.
- Report-only change under `docs/workbench/`; no product source, test script, exe or asset is
  changed. No ROM-derived asset is committed. Temporary analysis scripts and JSON results
  stay in the system temp folder (`%TEMP%/effect-vis`) and are not in the repo.
- Commit on the branch only; push `work/v1-effect-visibility-research` to `gitlab-dqix`; do
  not merge.

## Next action

Recommended fix order (smallest, highest-impact first):

1. **Make polygon alpha 0 hide the part (D1).** Apply to both base alpha and BMA0 alpha; keep
   the blank-model fallbacks so an all-alpha-0 model still shows through a retry. Touches
   `src/DqixDesktop/Models/DqixModelRaster.cs` (`NativeOpacityEvidence` ~701, `DrawTriangle`
   ~1015, `RenderChain` ~614). Verify on `eb0500` (trail only on frames 12-14) and on an
   all-alpha-0 model at rest (must not vanish from the preview).
2. **Stop BTA0 from shadowing BMA0 (D2).** Select the UV track and the colour/alpha track per
   material separately (for example match material plus `t.UV`), instead of one first match.
   Touches `src/DqixDesktop/Models/DqixModelRaster.cs` (`ApplyMaterialAnimation` ~1255).
   Verify on `eb0500` and `b003000`.
3. **Honor static SBC node visibility 0 (D3).** Record node ID and visibility from command
   0x02 in `ReadRenderCommands`, map each shape draw to its current node, and skip shapes on
   visibility-0 nodes while keeping parent transforms for children. Touches
   `src/DqixDesktop/DqixModelResources.cs` (`ReadRenderCommands` ~6538),
   `src/DqixDesktop/Models/DqixModelGeometry.cs` (part visibility flag) and
   `src/DqixDesktop/Models/DqixModelRaster.cs` (skip hidden parts). Verify on `em0010` and
   `em1010`. The converter drops 0x02, so the mapping must come from the native render script.
4. **Prove the non-extension BTA rule before changing it (D4).** Collect Nitro SDK or game
   evidence for material flag bit 0 clear, then adjust `ResolveTextureTransform` and
   `ApplyMaterialAnimation` (`DqixModelResources.cs` ~1301, `DqixModelRaster.cs` ~1259) only if
   justified. Check `b003000` materials 360/361/363/365 as the test case.
5. **Check, do not pre-fix, the remaining items.** Look at a rendered frame of `ex0500` and
   `em1630` for BCA zero-scale hiding and at a multi-pattern BTP0 file for D5; decide whether
   the rest view should apply material frame 0 when the toggle is on (D6, preview lines
   4659/4707/5291). No code change is recommended for BCA zero-scale now.

Suggested order of files: `DqixModelRaster.cs` first (D1+D2 are one-file changes), then
`DqixModelResources.cs` + `DqixModelGeometry.cs` for SBC visibility, then the BTA proof.

## Blockers

- None for this diagnosis.
- Item 4 (non-extension BTA) is blocked on missing proof of the Nitro rule.
- Visual confirmation of the renderer symptoms and of BCA zero-scale is blocked by the
  read-only brief (no exe, no window); it needs a follow-up run by Jay or an authorized build.

## Follow-up 2026-12-24 (Agent 2)

### Item 4: Nitro proof for the non-extension BTA rule (recorded, no code change)

Nitro SDK source is available in the Sonic Rush Adventure decompilation
(`RushRE/SonicRushAdventure-Decomp`, commit `0ad6611d3b6e76c694f7cd381fe09e93ecc0f22d`,
`lib/NitroSystem/src/g3d/`). It gives this rule:

- Material flag bit 0 is `NNS_G3D_MATFLAG_TEXMTX_USE` (`lib/include/nnsys/g3d/binres/res_struct.h`).
- In `sbc.c`, `NNSi_G3dFuncSbc_MAT_InternalDefault` reads static material scale, rotation and
  translation and sets `NNS_G3D_MATANM_RESULTFLAG_TEXMTX_SET` only when `TEXMTX_USE` is set.
- The same function then calls `funcBlendMat` for the material animation. `anm.c`
  `NNSi_G3dAnmBlendMat` calls the animation function for every material the animation names,
  without a material flag test. `nsbta.c` `NNSi_G3dAnmCalcNsBta` always writes the animated
  scale, rotation and translation and always sets `NNS_G3D_MATANM_RESULTFLAG_TEXMTX_SET`.
- `sbc.c` then calls the texture matrix sender whenever `TEXMTX_SET` or `TEXMTX_MULT` is set.

Thus a material with flag bit 0 clear skips only its static texture matrix data. A BTA0
animation that names that material still sets and uses the animated texture matrix. The local
rule `extensions = (mode.Flags & 1) != 0` in `DqixModelResources.ResolveTextureTransform` is
therefore too strict for BTA0 animation (for example `b003000` materials 360/361/363/365).
This is recorded only; no code is changed for item 4 in this fix set.

### Item 5: Look results (no code change)

- **`ex0500` BCA zero scale.** Rest/frame 0/21 node 4 `mflash1` is zero scale: the flash burst
  is collapsed in the fallback image (only two white quads remain), while frame 2 shows the
  full burst. Base/BMA0 alpha 0 hides frames 0-1 and 11-20 in no-fallback renders; the preview
  active clip suppresses the ignore-alpha retry, so those frames are blank as the game hides
  them. Rest and thumbnail keep the ignore-alpha fallback (5684 px rest, 752 px thumbnail) and
  stay visible.
- **`em1630` BCA zero scale.** Frames 21-29 drop from 4041 px at frame 19 to 1066-1553 px
  because the `grid*` nodes collapse; frame 30 is alpha 0 (no-fallback 0 px, fallback 7683 px).
  Rest fallback is 4039 px and thumbnail is 379 px. The rest view keeps the base pose, not the
  first animated frame.
- **D5 multi-pattern BTP0.** All 42 BTP0 files in the effect folder and `btarc.nsarc` (41
  effect + 1 btarc) have exactly one PAT0 pattern clip. No multi-pattern sample exists in this
  ROM set, so the first-clip limit is not shown by a real model here.
- **D6 rest view.** The blank-rest fallback tries the first skeletal clip pose only when the
  rest render has no pixels. When a model is all-alpha-0 at rest, the ignore-alpha retry
  already draws opaque base geometry (`eb0500`, `ex0500`, `ev155000800`), so the rest view
  shows the unanimated base material, not material or pattern frame 0. An active clip view
  suppresses that retry and shows the hidden frame. This remains an observation only.
- **Pink fallback check.** Real missing-texture model `T01M0001.nsbmd` (from `T01.amdj`) still
  renders exact pink (230,65,175): 9498 px at rest and 587 px in the 44x44 thumbnail. Effects
  `z013010` and `ev155000800` have no missing texture; `z013010` renders 9649 px rest and 855
  px thumbnail, and `ev155000800` (28 parts, base alpha 0) keeps 5692 px rest and 536 px
  thumbnail through the fallback. Synthetic tests also confirm that a missing-texture part
  with NativeAlpha 0 stays opaque pink.
