# Assembled player character viewer: research report

Date: 2026-12-23.
Branch: `work/v1-player-assembly-research`, based on `release/v1.0-integration`
at `a46d6a189ddd8e44961bb250e3181e1110d5332b`.
Scope: research only. No application code, ROM byte, or extracted asset was
changed. The only file written is this report.

Sources used, in this order:

1. This repository's Player Preview code and prior player research
   (`docs/workbench/ASSET-COVERAGE-PLAYER-*.md`, `ASSET-COVERAGE-NATIVE-*.md`,
   `items-table-2026-12-11.md`, `equipment-table-2026-12-11.md`).
2. Jay's other repositories: the pinned USA decomp checkout
   (`dq9recomp/dqix-decomp`, USA symbols and sources cited by address below) and
   the reference wiki/format notes in
   `3ds-dq9/DQ9-Modern-3DS-main/references/wiki/` (read on the European release,
   `YDQP`; the page says "EU only" where it was not checked on USA).
3. Measurements I ran on the retail USA ROM
   (`Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`,
   268,435,456 bytes) using the prepared census
   (`%TEMP%\a03-census-v3\census.csv`), the existing table outputs
   (`%TEMP%\a03-tables\items\items.csv`, `equipment.csv`), the prepared workspace
   `DQIX_DATA/evidence/` and the ARM9 image from the decomp checkout.

Status words used below: **proven** (direct USA runtime trace or exact USA data
measurement), **rule-confirmed** (confirmed naming/table rule from the reference
repository and matching USA files, but not traced item by item), **candidate**
(useful association, not proved), **unknown**.

## Completed

### 1. Blank base character

- **There is no hero-only or party-only base model.** Hero and party members
  use the same two model archives on the USA ROM:
  - `chara_pc.gp2` (walking rig, member prefix `p_`): 1,373 members,
    796 BMD0, 551 BTX0, 26 NARC; SHA-256
    `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`.
  - `chara_pd.gp2` (standing/equipment rig, member prefix `d_`): 1,385 members,
    1,117 BMD0, 207 BTX0, 27 BCA0, 28 BCFG, 6 NARC; SHA-256
    `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`.
- **Skeletons (native object lists, exact reports in
  `DQIX_DATA/evidence/native-player-model-info/`):**
  - `chara_pc` 14-object rig, shown by `p_b209.nsbmd`: `root`, `p_b209`,
    `waist`, `chest`, `arm0L`, `arm1L`, `arm0R`, `arm1R`, `head`, `usiro`,
    `leg0L`, `leg1L`, `leg0R`, `leg1R`.
  - `chara_pd` 21-object rig, shown by `d_b209.nsbmd`: `root`, `d_b209`,
    `waist`, `chest`, `arm1L`/`arm2L`/`arm3L`, `weaponL`, `arm1R`/`arm2R`/`arm3R`,
    `weaponR`, `head`, `manto1`, `leg1L`/`leg2L`/`leg3L`, `leg1R`/`leg2R`/`leg3R`,
    `skirt`.
- **The game's default party builder uses `presetdt.gp2`** (12 presets; USA file
  present: 5,228 bytes, SHA-256
  `ce9ccd72c6685f383634f19165b9f8bbff9ec92fa2d6018608870e142047dcac`). The
  relevant decomp/prior notes are in
  `ASSET-COVERAGE-ITEM-NAT-SLOT-RESEARCH.md` and `ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md`.
  I did not decode the preset records in this pass. `charapreset.bin` is also on
  the USA ROM (13,072 bytes, SHA-256
  `401b398049a27a14b20a20b12a8f466f2e030bfd0b0b4b6fdef8b4d975ae67ee`).
- **Running-game trace already shows a full dressed character on `chara_pd`:**
  the cold-start batch at frame 1659 loaded `d_b209.nsbmd` (body, item 13209
  "Pallium Regale"), `d_p228.nsbmd` (legwear, item 16228 "tantric trousers"),
  `d_f004.nsbmd` (face), `d_h030c.nsbmd` + `d_h030a.nsbtx` (hair model and
  texture), `d_g029.nsbmd` (gloves), `d_r303.nsbmd` (footwear), `d_m304.nsbmd`
  (headgear), `d_w026.nsbmd` (weapon), `d_s190.nsbmd` (shield), and
  `md0201m.nsbca`. That is a runtime proof that the engine loads a complete
  standing figure from `chara_pd`; it is not a proof of a blank default outfit.
- **Blank base candidates (not proved):** the archives hold non-item parts
  `p_b090.nsbmd`, `p_p090.nsbmd`, `p_a090.nsbtx` in `chara_pc` and
  `d_b090.nsbmd`, `d_p090.nsbmd`, `d_a090.nsbmd` in `chara_pd`. `p_p090`/
  `d_p090` are described as the no-item underclothes in the reference wiki
  (`Character-Parts.md`); that meaning is **candidate** on USA. Also present:
  `p_b000`/`d_b000` and 36 unmatched `p_b` models.
- **Can the viewer load a bare base character now? Not as an assembled
  character.** The Player Preview tab exists (`DqixTextureViewer.cs:2194`,
  `:2381-2423`, `:7456`) and the workspace has all 1,913 player BMDs converted
  to DAE (`player-model-samples-full-v2`: 796/796; `player-model-samples-full-pd-v2`:
  1,117/1,117). But:
  - the inventory index marks every row `threeDStatus = unknown` (5,938 of
    5,938) and only 2 rows are promoted in memory (Rusty Sword, Rusty Shield);
  - the render adapter places each selected part at its own origin with
    optional offset/scale; it does not attach parts to a rig
    (`DqixPlayerPreviewRenderAdapter.cs`);
  - converted skeletons are **per-part subsets with generic names**
    (`joint0`, `joint1`, ...), not the native rig names (see Measurements);
  - no animation is applied and GIF capture is blocked
    (`DqixPlayerPreviewBrowser.cs` `RequestCapture`).

### 2. Equipment slots and placements

- **Eight equipment categories exist in the item tables (USA measured):**
  weapons 268, shields 45, body/armour 183, legwear 85, headgear 132, gloves 78,
  footwear 101, accessories 52; **944 items** total (same counts as the
  equipment table run of 2026-12-11). The four-bit category value 0..7 is the
  in-RAM item entry's category and the equipment menu treats values <= 7 as
  equipment (`ASSET-COVERAGE-ITEM-NAT-SLOT-RESEARCH.md`).
- **No separate slot table for 3D models exists in the item record.** The
  runtime builds the model file name from an item value with the format string
  `p_%c%03d%s%s.%s` at USA ARM9 `0x020f0d0a`; the parser is
  `func_02072e94.cpp` (USA `0x02072e94`, suffix table `0x020e8834` = `nsbmd`,
  suffix override `0x020f0d04` = `nsbtx`, letter table `0x020e883c`). The
  category-to-letter mapping and `%03d` = item id modulo 1000 is **rule-confirmed**
  by the reference `Character-Parts.md` and matches the USA archives:
  - head `m`, body/armour `b`, arms (no item) `a`, gloves `g`, legwear `p`,
    footwear `r`, weapons `w`, shields `s`, faces `f` (0x233c root), hair `h`
    (0x2328 root).
  - USA runtime proof for two items: Rusty Sword entry `+0x18 = 0x4E38`
    (20024) generated `p_w024.nsbmd`; Rusty Shield `+0x18 = 0x5211` (21009)
    generated `p_s009.nsbmd` (`ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md`).
- **Runtime party slots (index `idx`):** base/shadow `idx*12+0x13`, weapon
  `+0x14`, shield `+0x15`, head `+0x1b`, accessory `+0x1c`, extra `+0x1d`
  (`func_ov017_0218eafc`). `BuildOffsetTable02072e34` maps task kind 0..9 to
  objects `0, 19, 20, 21, 22, 23, 25, 27, 28, 29`. Direct load/draw proof exists
  only for Rusty Sword (object 28) and Rusty Shield (object 29); the other five
  controlled rows are observed resource paths with unresolved slot names.
- **Male/female:** there are **no separate male/female body or equipment
  models** (no sex suffix or duplicate family in either archive). Sex is an item
  restriction: USA measured 823 items allow both sexes, 40 male-only, 81
  female-only, 0 neither. Faces and hair are the exception in numbering: the
  USA creation code writes `models[2] = face + 0x233c` and
  `models[3] = hair + 0x2328` per gender
  (`src/Combat/Overlay_9/func_ov009_02188ee8.cpp:457-467`). The reference wiki
  gives male `p_f004` vs female `p_f014` for the same face choice; the exact
  sex offset table is **candidate**. `chara_pc`/`chara_pd` hold 24 face models
  (`p_f000`..`p_f023`), 121 hair models (24 styles, variants `a`-`e`, style 01
  also `f`), and 207 hair textures.
- **Grip and hand attach points:**
  - USA has `/data/bin/wpnpos.bin` (832 bytes, SHA-256
    `7215342746f9915c12d27bb78bcf08a1ab57655a54867fcd54cf37ab948c183d`, ROM
    offset 78,555,136). It holds 12 tag-100 records, one per weapon kind 0..11,
    each with two placements (bone slot, two `fx16` offsets, two turns). Layout
    is read in the reference `Weapon-Positions.md` on EU; USA code anchors are
    `PrepareAndRunBufferedScript02099f6c` / `InitEntryFromVariantStream02099ef4`.
  - The seven named bone slots are looked up by name in the USA function
    `FillNameBytes02053e10` (`0x02053e10`) from USA ARM9 strings at
    `0x020f048a`..`0x020f04ad`: `head`, `waist`, `chest`, `arm1L`, `arm1R`,
    `leg1L`, `leg1R`.
  - The attach routine is `func_ov017_021917f0` (USA `0x021917f0`): attach the
    object to the chosen bone, set offset and rotation. It is per **weapon kind**
    (offset and turn from `wpnpos.bin`), not per item. The shield is not in
    `wpnpos.bin`.
  - `chara_pc` has forearm bones `arm1L`/`arm1R` and `usiro` but no hand bone;
    `chara_pd` has `weaponL`/`weaponR` and three arm bones per side. Which
    placement is the back and which the hands is **candidate** in the reference
    (`Weapon-Positions.md`). Faces, hair and headgear hang from `head`
    (**candidate**; modelled around the head origin).

### 3. Equipment model matching (real USA ROM counts)

I joined all 944 equipment-table rows to item ids in `items.csv` by name
(normalising `<1>` to an apostrophe): **944/944 joined**. I then applied the
rule `p_<letter><item_id % 1000>.nsbmd` (`chara_pc`) and
`d_<letter><item_id % 1000>.nsbmd` (`chara_pd`) and counted exact member
matches in the census member list.

| Category | Items | `chara_pc` model | `chara_pd` model | Matched by rule | No own-number model |
|---|---:|---:|---:|---:|---:|
| head | 132 | 119 | 119 | 119 | 13 |
| body/armour | 183 | 156 | 156 | 156 | 27 |
| gloves | 78 | 0 (texture only) | 62 | 62 | 16 |
| legwear | 85 | 77 | 77 | 77 | 8 |
| footwear | 101 | 0 (texture only) | 87 | 87 | 14 |
| weapon | 268 | 175 | 175 | 175 | 93 |
| shield | 45 | 35 | 35 | 35 | 10 |
| accessory | 52 | 0 | 0 | 0 | 52 |
| **Total** | **944** | **562** | **711** | **711** | **233** |

- **711 of 944 items (75.3%) match a model at their own number.** Of these,
  **2 are proven by a controlled USA runtime trace** (Rusty Sword -> `p_w024`/
  `d_w024`, Rusty Shield -> `p_s009`/`d_s009`); the other **709 are
  rule-confirmed matches** (confirmed naming rule + exact member presence, not
  traced per item). **233 of 944 (24.7%) cannot be matched yet**: 52 accessories
  have no `p_c`/`d_c` model in either archive, and 181 items in seven categories
  have no part at their own number. The reference wiki also records missing
  own-number parts and says the fallback mapping has not been found.
- **Textures:** in `chara_pc`, gloves (63 `p_g*.nsbtx`) and footwear (89
  `p_r*.nsbtx`) are textures only, applied to the body/legs models; in
  `chara_pd` they are models (`d_g*`, `d_r*`) plus hair textures. Body items
  whose own-number arm texture `p_a<nnn>.nsbtx` exists: 156/183.
- **Accessories** have no 3D part; they remain icon/stat-only unless a
  model is found elsewhere (not found here).

### 4. Posing and animation

- **`chara_pc` has no BCA0/NSBCA and no BCFG.** It has 26 `.chr` motion
  packs inside `chara_pc.gp2` (`mp0200n.chr`/`mp0200ne.chr` through
  `mp0213n.chr`/`mp0213ne.chr`; no 0202) and, loose under `data/data/chara/`,
  13 `mp02XXbe.chr` files (0200, 0201, 0203..0213), 142 `ms*.chr`, 64
  `sg*.chr`, 42 `sp*.chr`, `ws_ouen.chr` and `palette.bin`. The `.chr` files
  are NARC containers (`signature NARC`); their inner members are not decoded in
  this pass. The `n`/`ne`/`be` suffixes are **candidate** meanings (stand/walk/
  attack) from the reference wiki.
- **`chara_pd` has 27 NSBCA and 28 BCFG:** 13 pairs `md0200`..`md0213` (no
  0202) for `m` and `w`, plus `d_hane.nsbca`/`d_hane.bcfg` and `d_leg.bcfg`
  (no paired NSBCA). BCFG files are 96 bytes. `md0201m.bcfg` decodes to clip
  names `stand` and `stand_cm`; the runtime selected `stand` and `run` by name
  and proved create/add/apply success
  (`ASSET-COVERAGE-PLAYER-ANIMATION-INVENTORY.md`). `run` is not among the
  `chara_pd` NSBCA names; its file association is **unknown**.
- **Per-weapon attack sets are a motion-pack rule, not a per-item clip list.**
  The USA ARM9 holds `mp%02d%02d` at `0x020f0cf4` and `FormatEffectStats02072c9c`
  (`0x02072c9c`) computes the two numbers. The reference wiki: first number is
  the body's motion set, second is the weapon's motion set (1 swords, 3 hammers,
  4 knives, 5 wands, 6 spears, 7 axes, 8 boomerangs, 9 bows, 10 whips, 11
  staves, 12 claws, 13 fans; 0 bare-handed; 2 on body pieces). On USA the
  equivalent weapon stats word is in the equipment table; the mapping is
  **candidate** until checked against `mp%02d%02d` packs.
- **Can the existing 3D viewer play them on a base character now? No.**
  - Models tab pose path exists: `DqixModelSkin.Pose(mesh, clipIndex, seconds)`
    (`DqixModelRaster.cs:1415`) and `DqixModelPreview` playback controls
    (`ApplyPose`, `:5004`). It poses skinned meshes whose DAE has clips.
  - Animation attach is same-container only and only when the container has
    exactly one BMD0 (`DqixModelResources.cs:797-825`). `chara_pd` holds 1,117
    models, so all its NSBCAs are withheld; `chara_pc` holds no NSBCA. The full
    player sample manifests were converted without animations
    (`Build-DqixPlayerEquipmentModelSamples.ps1` runs Apicula without
    `--all-animations`).
  - Player Preview is rest-pose only; the animation combo shows `stand`/`run`
    but never sets evidence, and GIF is rejected/placeholder
    (`DqixPlayerPreviewBrowser.cs`).
  - Frame capture helpers (`DqixPlayerAnimationSampler`,
    `DqixPlayerAnimationCapture`) are contracts and deterministic sampling over
    a supplied renderer; they do not supply game animation data.
- **What accurate hand and weapon placement needs:**
  1. A canonical rig per archive: native bone names -> per-part converted joint
     indices (today every DAE has generic `joint0`..`jointN` and subsets).
  2. One posed scene, not separate parts at origin: merge base body/legs (and
     arms) into the rig, then attach each rigid part through its bone's world
     matrix, or bake the same transform into the rendered part.
  3. The weapon placement table (`wpnpos.bin`, per weapon kind) plus a decision
     on placement (hand or back).
  4. Shield/head/hair/face attachment bones, which are not in `wpnpos.bin`.
  5. A clip source for the chosen rig: `chara_pd` standing loops, or the
     `chara_pc` motion packs (requires decoding the `.chr` containers).

### 5. The clickable picker

- **The existing viewer already has 3D part picking.** `DqixModelPicker.Pick`
  (`DqixModelRaster.cs:1112-1159`) does a CPU ray/triangle test over
  `IList<DqixModelPart>`, taking the same `DqixModelCamera`, NDC coordinates and
  aspect as the renderer, and returns the nearest part index. `DqixModelPreview`
  uses it from `HitPartAt`/`SelectPartAt` (`DqixModelPreview.cs:976-1008`), maps
  the mouse from the software viewport or the stored DS screen, and highlights
  the selected part through `DqixModelRasterOptions.HighlightPart`
  (`DqixModelRaster.cs:70,716`).
- **Recommended approach for the player viewer:** keep the CPU rasterizer and
  reuse `DqixModelPicker.Pick` on the assembled part list. It fits because
  `DqixPlayerPreviewRenderAdapter.RenderRestPose` already builds a
  `List<DqixModelPart>` and a `DqixModelCamera` from the selection and session
  camera in the same way. It needs:
  1. the adapter to expose or return the composed parts, camera, viewport size
     and a `(partIndex -> slot)` map (today it returns only a `Bitmap`);
  2. every assembled part and rigid attachment to carry its equipment row ID and
     slot (`weapon`, `shield`, `head`, `body`, `hands`, `feet`, `accessory`);
  3. mouse pixel -> NDC conversion for the picker bitmap aspect, matching the
     fit used in `RenderRestPose`;
  4. picking after `DqixModelSkin.Pose` so posed positions are tested (the
     pose writes into `part.Positions`, which the picker reads);
  5. a blank background: the rasterizer draws a solid frame colour and the
     current canvas is dark `#1C202A`; a blank (white or transparent) frame
     colour is a view option, not new rendering code;
  6. a slot-to-catalogue panel filtered by item category and own-number part
     match, with unknown/unrenderable rows shown as disabled with reasons.
- An ID-buffer pass is not needed; it would add a second render path to keep in
  sync with the software rasterizer.

### 6. Staged plan

**Stage 0 — first piece: blank base character with one correctly placed item.**
Recommendation: use the `chara_pd` rig (it has `weaponL`/`weaponR`, the
standing loops, and models for every wearable part including gloves and
footwear).
- Base: `d_b090` + `d_p090` + `d_a090` (blank candidates), or the verified
  traced character `d_b209` + `d_p228` if Jay prefers a known-dressed base.
  **ROM data proves** these files exist on USA and convert to DAE. **Decision
  from Jay:** blank underclothes base (candidate) or a proved traced base.
- Item: one weapon, `d_w024` (Rusty Sword). **ROM data proves** the item id
  20024 -> `d_w024` rule and the sword is a one-piece rigid model; the
  placement table exists. **Missing proof:** native bone name -> converted joint
  index and the chosen placement (hand vs back) for weapon kind 0.
- Output to show: base figure with the sword attached at the selected bone with
  the `wpnpos.bin` offset and turn, on a blank background.
- The smallest proof step before wiring UI: build one canonical rig from
  `d_b090`/`d_p090` native joint names and rest transforms, or reconvert the
  selected parts into one DAE with a name-preserving skeleton. This choice
  (parse native NSBMD joints or extend conversion) is a **decision for Jay**;
  it decides all later stages.

**Stage 1 — all slots.** Add the other model families through the same rig:
headgear `m`, face `f`, hair `h`, body/armour `b`, legwear `p`, gloves `g`,
footwear `r`, shield `s`. **ROM data proves** the own-number matches above and
the item category table. **Decision for Jay:** what to do for the 233 items
without an own-number model (52 accessories have no 3D model at all) and for
14xxx arms textures that come with body pieces.

**Stage 2 — animations.** Start with `chara_pd` standing loops
`md0200`..`md0213` (`m`/`w` pairs) because the files and `stand` name are
already traced; then decode the `chara_pc` `.chr` motion packs for walk/run and
the per-weapon `mp%02d%02d` sets. **ROM data proves** the file sets, the
`mp%02d%02d` format string, the `stand`/`run` selection, and that
`DqixModelSkin.Pose` can apply a clip on a poseable mesh. **Decision for Jay:**
which rig animation target (walking `chara_pc` needs the `.chr` NARC decode
first; standing `chara_pd` is smaller).

**Stage 3 — click picker.** Add ray-triangle picking through
`DqixModelPicker.Pick` on the assembled parts, highlight the slot, and open the
slot's item list. **ROM data proves** the picker and highlight already work in
the Models tab. **Data needed:** part-to-slot tags from the assembly and the
camera/parts exposed by the render adapter.

## Verified

- Branch created from `gitlab-dqix/release/v1.0-integration` at `a46d6a1`;
  working tree clean before and after this report; only this file added.
- USA ROM census read directly: `chara_pc.gp2` and `chara_pd.gp2` member counts,
  signatures, offsets and SHA-256 match the hashes already recorded in
  `ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md`.
- 944 equipment rows joined 944/944 to item ids by normalised name; counts per
  category match `equipment-table-2026-12-11.md` (268/45/183/85/132/78/101/52).
- Exact member-name matching in both archives gave the 562/711/233 counts in
  the table above; breakdown per category checked twice in the same run.
- Sex flags counted from the USA equipment table: 823 both, 40 male-only,
  81 female-only, 0 neither.
- USA ARM9 strings read at the decomp addresses: `p_%c%03d%s%s.%s`
  (`0x020f0d0a`), `nsbmd` (`0x020f0d04`), `nsbtx` (`0x020e8834`),
  `mp%02d%02d` (`0x020f0cf4`), and the seven attach bone names
  (`head`, `waist`, `chest`, `arm1L`, `arm1R`, `leg1L`, `leg1R` at
  `0x020f048a`..`0x020f04ad`).
- USA `wpnpos.bin` present in the census: 832 bytes, SHA-256
  `72153427...`, 12 occurrences of tag 100; layout is from the reference wiki.
- Prepared workspace `DQIX_DATA/evidence` read: index 5,938 rows (3,170 item,
  2,758 resource, 10 trace-only; 5,928 slot unknown; 5,938 3D status unknown; 10
  display names), sample manifests 796/796 and 1,117/1,117 converted,
  skeleton report 1,913 rows, skeleton comparison 996 rigid / 894 mismatch /
  22 structural candidate / 1 base, compatibility `unknown` on all 1,913,
  native info for 14 traced models.
- Code references read in this checkout: `DqixPlayerPreview*.cs`,
  `DqixModelPicker` and `DqixModelSkin.Pose` in `DqixModelRaster.cs`,
  `DqixModelPreview.cs` picking and pose calls, `DqixModelResources.cs`
  same-container animation rule, `DqixTextureViewer.cs` Player Preview wiring.
- Not verified: I did not re-run the emulator trace, did not decode
  `presetdt`/`charapreset`, did not decode the `.chr` NARC movement packs, and
  did not build or open the app.

## Remaining

- Native bone name -> converted joint index mapping for both rigs.
- Canonical base rig and rest/bind transforms that let a skinned base and rigid
  attachments share one pose.
- Blank base identity proof on USA (`p_b090`/`p_p090`/`d_b090`/`d_p090`/`d_a090`).
- Decode `presetdt_en.bin` (12 presets) and `charapreset.bin` if default party
  outfits are wanted as starter characters.
- Decode `.chr` movement packs (`mp02XXn/ne/be`) for stand/walk/run/attack clip
  names and map weapon motion sets to `mp%02d%02d`.
- Fallback mapping for the 181 items with no own-number part, and a policy for
  the 52 accessories with no 3D model.
- Shield attachment bone and offsets (not in `wpnpos.bin`).
- Sex offset table for faces/hair numbers on USA.
- Updates to the equipment inventory index so model matches and slot fields
  enter the shipped index (today it is the 2026-10-22 snapshot with all
  `unknown`).

## Measurements

| Item | Measured value |
|---|---:|
| `chara_pc.gp2` members | 1,373 (796 BMD0, 551 BTX0, 26 NARC) |
| `chara_pd.gp2` members | 1,385 (1,117 BMD0, 207 BTX0, 27 BCA0, 28 BCFG, 6 NARC) |
| Equipment items (8 categories) | 944 |
| Items joined to item id | 944 / 944 |
| Model match in `chara_pc` | 562 / 944 |
| Model match in `chara_pd` | 711 / 944 |
| Model match in either archive | 711 / 944 (75.3%) |
| Proven by USA runtime trace | 2 (Rusty Sword, Rusty Shield) |
| Rule-confirmed matches | 709 |
| No own-number model yet | 233 / 944 (24.7%) |
| No-model breakdown | weapon 93, accessory 52, body 27, gloves 16, footwear 14, head 13, shield 10, legwear 8 |
| Sex restriction | 823 both, 40 male-only, 81 female-only, 0 neither |
| Face models / hair models / hair textures | 24 / 121 / 207 |
| Player BMDs converted to DAE | 1,913 / 1,913 |
| Converted joint counts | 1 joint: 996; multi-joint: 917 (8: 300, 9: 263, 10: 149, 6: 85, 12: 40, 11: 37, 5: 13, 4: 12, 13: 10, 7: 5, 3: 2) |
| Skeleton comparison vs `d_b209` | rigid-attachment-candidate 996, structural-mismatch 894, structural-candidate 22, base 1; compatibility unknown 1,913 |
| `chara_pd` animation files | 27 NSBCA, 28 BCFG (13 `m`/`w` pairs + `d_hane`, `d_leg`) |
| `chara_pc` motion files | 26 in-archive `.chr` + 13 loose `mp02XXbe.chr`, 142 `ms*`, 64 `sg*`, 42 `sp*` |
| `wpnpos.bin` | 832 bytes, 12 tag-100 records (weapon kinds 0..11) |
| Inventory index rows | 5,938 (3,170 item, 2,758 resource, 10 trace-only) |
| Rows with 3D status other than unknown | 0 |
| Rows with a display name | 10 |
| Promoted samples in Player Preview | 2 (Rusty Sword, Rusty Shield) |

## Defects

No code defect was found in this research pass; no code was changed.

Data and model gaps that must be fixed before "game-accurate" assembly:

1. **Generic joint names and per-part joint subsets.** The converted DAEs name
   joints `joint0`..`jointN`; `d_b209` has 21 native objects but 11 converted
   joints, `d_b090` 8, `d_p090` 8, `d_a090` 9, `p_b090` 8, `p_p090` 6. No
   native name can be attached to a converted joint yet. This is the main
   blocker for correct placement and posing.
2. **Multi-model container withholds all `chara_pd` animations.** The Models-tab
   same-container rule (`DqixModelResources.cs:797-825`) cannot attach the 27
   NSBCAs because the archive has 1,117 models.
3. **Player Preview renders at origin.** `RenderRestPose` applies only the
   binding offset/scale; it has no bone attach, so two selected parts overlap
   rather than assemble.
4. **Player Preview cannot expose composed parts.** Picking data (parts, camera,
   part-to-slot map) is discarded after rendering a bitmap.
5. **The shipped workspace index has no model/slot matches.** All 5,938 rows
   have unknown 3D status and 5,928 have unknown slot; only the 2 controlled
   samples are selectable.
6. **Item-to-part gaps.** 233 items have no own-number part (including all 52
   accessories). Do not silently render an empty model.

## Integration

- **Player Preview tab** (`DqixTextureViewer.cs:2194, 2381-2423, 7456`): already
  loads `evidence/index/equipment-inventory-index.json` and the
  `player-model-samples-*-v2` manifests from `DQIX_DATA`; keep it as the home
  for the assembled viewer.
- **Existing pieces to reuse, not replace:**
  - `DqixModelPicker.Pick` + `DqixModelRasterOptions.HighlightPart` for clicks;
  - `DqixModelSkin.Pose` for clip sampling and posed positions;
  - `DqixModelRasterizer` / `DqixModelFrame` for blank-background rendering;
  - `DqixPlayerPreviewRenderAdapter` (extend to assembly with rig transform and
    part-to-slot map);
  - `DqixExplicitMeshProvider` / `DqixExplicitMeshManifest` for hash-bound DAE
    loading;
  - `DqixPlayerPreviewSession` camera (bounded yaw/pitch/distance) and
    `DqixPreviewExport` for PNG/GIF.
- **Data to add to the workspace pipeline:** a player assembly manifest (rig
  bones with native names/rest transforms, part-to-bone assignment, per-part
  slot and row ID, model match rule result) and decoded animation manifests
  (`md*` BCFG/NSBCA mapping; `.chr` motion packs when decoded). Neither is
  committed here; both should be generated from the user's ROM like the existing
  `player-model-samples-*-v2` evidence.
- **Rule to keep:** unknown/candidate rows stay visible but not assembled; only
  proven or explicitly user-selected parts render.

## Next action

Build the **Stage 0 proof**: one blank base character on the `chara_pd` rig with
one `d_w024` weapon attached at the correct bone and offset, on a blank
background.

1. Pick the base: blank `d_b090` + `d_p090` + `d_a090` (candidate) or traced
   `d_b209` + `d_p228`. Ask Jay.
2. Extract the native joint list and rest transforms for the chosen base from
   the `chara_pd` archive members and map native names (`weaponR`, `head`, ...)
   to the converted joint arrays, or reconvert the base parts into one DAE with
   preserved joint names. Ask Jay which route (native parser vs reconversion) is
   preferred.
3. Parse the USA `wpnpos.bin` record for weapon kind 0 (swords) and attach
   `d_w024` to the chosen placement bone (hand vs back is a decision).
4. Add part-to-slot tags, camera exposure and a pick call to the player preview
   render adapter, then wire the ray picker.

Jay's decisions needed before or during Stage 0: target rig (`chara_pd`
standing vs `chara_pc` walking), base body choice, skeleton route, and
hand-vs-back weapon placement.

## Blockers

- **Decision:** target rig (`chara_pd` vs `chara_pc`) and base body
  (blank underclothes candidate vs traced dressed base).
- **Decision:** how to get native bone names/rest transforms into the viewer
  (parse NSBMD directly vs reconvert player parts with name-preserving
  skeletons).
- **Decision:** weapon placement (hand vs back) and what to show for the 233
  items with no model (52 accessories have no 3D part).
- **Evidence gap:** native bone -> converted joint mapping and the per-part
  skeleton subset rule.
- **Evidence gap:** `.chr` movement pack contents (walk/run/attack names) and
  the `mp%02d%02d` motion-set check on USA.
- **Not a blocker for Stage 0:** the app build and test suite were not run in
  this research pass; the report is documentation only.
