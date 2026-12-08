# Player preview / equipment semantics research

Date: 2026-10-22. Scope: USA extraction and checked-out decomp at
`%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022`. No ROM, asset, or
application source was changed. Status words below are **proven**, **inferred**,
**candidate**, or **unknown**; “unknown” is intentional.

## Evidence table

| Topic | Conclusion/status | Exact evidence |
|---|---|---|
| Character-creation inputs | **Proven:** gender plus per-gender body, hair, hair color, face, eyes, skin; USA state 1..7 writes these fields. | `dqix-decomp/src/Combat/Overlay_9/func_ov009_02188ee8.cpp:440-470`, USA function address `0x02188ee8`; `CharacterCreationUI.h:134-143` (also `vocation`, `sex`). |
| Creation model relationships | **Proven:** face choice becomes `models[2] = ... + 0x233c`, hair becomes `models[3] = ... + 0x2328`; color fields are copied to appearance. | `func_ov009_02188ee8.cpp:457-467`, `0x02188ee8`; `func_ov009_02188ee8.cpp:217-231` has the corresponding alternate build. Exact table contents behind `func_ov009_02188b14` remain **unknown**. |
| Height/width | **Proven:** random/recruit creation chooses a body-size table row and stores two dimensions. | `dqix-decomp/src/Combat/Main/func_0201099c.cpp:319-327`, `0x0201099c`; `GetBodySize` indexes `data_020e6d98` (USA). |
| Equipment ID array | **Proven:** appearance has ten `short` equipment IDs; generated characters replace indices 2 and 3 with ranges `0x233c..` and `0x2328..`. | `func_0201099c.cpp:17-26,370-379`, `0x0201099c`. The ten semantic labels are **unknown**. |
| Item table | **Proven:** USA loads an item container from a GP2 referenced by `data_020f2a38`/`data_020f2a30`; IDs are looked up by key. | `func_0201099c.cpp:414-435`, `0x0201099c`; symbols `data_020f2a30`/`data_020f2a38` at `config/usa/arm9/symbols.txt:7565-7567`. The pointed path bytes are not decoded here. |
| Appearance-to-record slot mapping | **Proven:** eight slots use a table of `(appearanceIndex, recordIndex)` pairs; no labels are present in the decomp. | `func_0201099c.cpp:154-157,227-232,460-465`, `0x0201099c`; USA table symbol `data_020e6d74` is referenced by relocs at `config/usa/arm9/relocs.txt:1210-1211` (table contents still **unknown**). |
| Equipment category | **Proven:** runtime treats categories `<= 7` as equipment in the menu refresh. **Unknown:** which numeric value means weapon, shield, armor, etc. | `dqix-decomp/src/Combat/Overlay_0/EquipmentRefresh.cpp:11-18,47-77`, USA `0x02171c04`; category is a 4-bit field. |
| Runtime object indices | **Proven:** for party member `idx`, base/shadow is `idx*12+0x13`, weapon `+0x14`, shield `+0x15`, head `+0x1b`, accessory `+0x1c`, extra `+0x1d`. | `dqix-decomp/src/Combat/Overlay_17/func_ov017_0218eafc.cpp:43-46,77-90`, USA `0x0218eafc`. This is an object graph mapping, not proof of item-table category labels. |
| Attachment/bones | **Proven:** Object3D attaches children by numeric bone or resolves a named bone through the parent model; weapon/head/etc. are drawn after querying bone matrices. | `dqix-decomp/src/World/Object3D.cpp:1823-1847`; `func_ov017_0218eafc.cpp:97-126`. Per-part skeleton IDs and required bone names are **unknown**. |
| Player archives | **Proven/measured:** `chara_pc.gp2` has 1,373 members (796 `.nsbmd`, 551 `.nsbtx`, 26 `.chr`), SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`; `chara_pd.gp2` has 1,385 (1,117 `.nsbmd`, 207 `.nsbtx`, 28 `.bcfg`, 27 `.nsbca`, 6 `.chr`), SHA-256 `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`. | `%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022\player-archive-inventory.json:3-59`; extracted USA files are `files/data/pack_lv5/chara_pc.gp2` and `chara_pd.gp2`. |
| Prefixes and member order | **Proven only as names:** examples include `p_w025.nsbmd`, `p_p235.nsbmd`, `p_h175a.nsbtx`; the fixture explicitly records slot/skeleton as unknown. | `player-archive-member-inventory.json:1-36`; `player-candidate-fixture.json:7-24,27-42`, candidate fixture hash `7e1e8d...`. Prefix/letter semantics are **candidate**, not a slot map. |
| Model/texture pairing | **Proven:** native BMD0 and BTX0 members exist, and the fixture records no established relationship. Runtime model loading can load an `.nsbmd`; texture staging is part of model load. | `player-candidate-fixture.json:9-24`; `Object3D.h:223-231`; `Object3D.cpp:1117-1134`. Exact texture-to-model material references require parsing each model. |
| Animation package | **Proven:** `.bcfg` supplies named records (start/end/frame rate); type-1 package searches up to four extension types per record name and creates animation data against the loaded model. | `BCFG.h:6-7,32-42,58-67`; `Object3D.cpp:1111-1147,1198-1308`; archive counts above. Clip names and player package association are **unknown** until BCFG members are parsed. |
| Animation selection/time | **Proven:** selection by name (`MaybeSetRegularAnimation`) and by BCFG index exist; normalized time is settable for package types 0 and 1. | `Object3D.cpp:1335-1432,1480-1528`; `Object3D.h:255-276`. This is sufficient for a clip browser once compatible packages are identified. |
| Camera rotation | **Proven:** creation preview owns camera storage and rotates the character toward a target angle; left/right input changes Y rotation. | `CharacterCreationUI.h:113-116`; `func_ov009_02188604.cpp:36-110`, USA `0x02188604`. A general orbit/zoom camera API is **unknown**. |
| PNG/GIF export | **Proven in the workbench:** still PNG capture/reload/hash and animated GIF frame sampling/encoding exist, but they require a caller-supplied bitmap renderer. | `DqixPreviewExport.cs:69-117`; `DqixAnimatedExport.cs:50-115`. Game-model rendering into those callbacks is not proven. |

## Candidate slot map (do not promote without tests)

| UX slot | Evidence-qualified mapping |
|---|---|
| Body/base | **Candidate:** base player object (`+0x13`) and creation body/height/width. No archive member or item ID is proven to be body. |
| Head/face | **Candidate:** face model is appearance `models[2]` / ID range rooted at `0x233c`; runtime separately draws `headId = idx*12+0x1b`. Exact asset family and face-vs-head distinction are **unknown**. |
| Hair | **Candidate:** hair model is appearance `models[3]` / ID range rooted at `0x2328`; hair color is a palette/appearance field. Archive member mapping is **unknown**. |
| Weapon | **Proven runtime slot:** object `idx*12+0x14`; item-category numeric value and archive member mapping **unknown**. |
| Shield | **Proven runtime slot:** object `idx*12+0x15`; category/member mapping **unknown**. |
| Armor / foot / hand | **Unknown:** no cited source labels these categories or maps them to the ten appearance IDs. Treat as unresolved, not as `p_a`, `p_b`, etc. |
| Accessory / extra | **Proven runtime object roles:** `+0x1c` accessory and `+0x1d` extra are drawn conditionally; their item IDs and archive semantics are **unknown**. |
| Non-3D categories | **Candidate/unknown:** category values above 7 are excluded from the equipment menu path, but their meanings are not established; icons, sprites, and palette-only items need separate classification. |

## Equipment inventory strategy

1. Inventory every member of both GP2s by native signature, exact member hash, and archive hash (the existing measured inventory is a starting point, not semantic truth).
2. Parse the USA item table reached by `data_020f2a38`/`data_020f2a30`; emit `(itemId, category, model/resource key)` and join it to the eight `data_020e6d74` slot-map pairs.
3. For each resolved resource key, parse NSBMD material/name lists and BTX references; retain many-to-one texture relationships and reject missing references.
4. Validate each candidate by instrumented runtime capture: set one item ID at a time, observe changed object index/category, and compare the rendered object. This is the smallest experiment that can prove armor/foot/hand semantics.
5. Keep a tri-state result per item: `renderable-compatible`, `renderable-incompatible`, `non-3D/unknown`; never classify from filename or GP2 order.

## Animation strategy

Use the base player model as the target skeleton, parse player `.bcfg` records, and expose only records whose required `.nsbca`/other animation data loads and whose model accepts it. Select by BCFG name, set normalized time for scrubbing, and sample fixed timestamps for GIF. If no player BCFG is associated with the chosen model, offer rest pose only and report the missing association.

## Blockers

- The item-table path/data and USA slot-map table contents are not decoded in the checked-out source.
- No proven mapping exists from archive prefixes (`p_`, `d_`) or the ten appearance indices to armor, foot, hand, or body.
- Skeleton identity, bone names, skinning compatibility, and model/texture references are not present in the measured JSON fixture; fixture explicitly says `unknown`.
- General orbit/zoom and a standalone renderer are not supplied by the decomp evidence; existing export APIs only encode caller-produced bitmaps.
- “Every item” includes non-3D entries and must not be silently rendered as empty geometry.

## Recommended next tools/experiments

1. Write a read-only GP2/NARC + NSBMD/BTX/BCFG inspector that emits member hashes, model names, materials, textures, bones, and clip names.
2. Resolve the two USA data symbols by reading the ROM/data bytes at `0x020f2a30`, `0x020f2a38`, `0x020e6d74`, and the referenced item archive; cite bytes and hashes.
3. Build a one-item runtime probe around the equipment refresh path and object indices `+0x13..+0x1d`; test one known weapon and one known shield first.
4. Parse one `.bcfg` plus all same-name animation members and verify a single clip on the base model before bulk indexing.
5. Add an off-screen renderer adapter that returns a bitmap to the existing PNG/GIF services; test camera rotation and frame determinism separately.

## Feasibility assessment

**Partial feasibility proven; requested “every 3D item by correct slot” UX is not yet feasible to claim complete.** Character creation, runtime weapon/shield/head/accessory object roles, named animation selection infrastructure, camera rotation in the creation preview, and PNG/GIF encoding are available or evidenced. Complete coverage requires the smallest unresolved chain—decode item/slot tables, establish model/texture and skeleton compatibility, then validate each item by runtime probe. Until that chain is measured, implement only a provenance-labelled candidate browser with explicit unknown/rejected states, not a supposedly complete equipment catalog.

Character-creation overlay evidence adds another concrete layer: the USA menu character struct stores `equipment[7]`, while a separate `EquipmentMapping` table maps key indices to equipment destinations before copying item records. This proves the creation UI has a seven-entry equipment record path, but the mapping table contents and labels are not yet decoded. It should be the next static target alongside the eight-entry runtime slot map.

### Decoded USA equipment mapping table

Using the extracted Overlay 9 base address `0x021842a0`, `data_ov009_0218aac8` resolves to file offset `0x6828`. The seven `EquipmentMapping` entries decode to:

```text
keyIndex -> destination
0 -> 0
1 -> 1
4 -> 5
5 -> 6
6 -> 7
7 -> 8
8 -> 9
```

This matches the first seven `(appearanceIndex, recordIndex)` pairs in the main USA slot map. The numeric mapping is **proven**; semantic labels for destinations 0, 1, 5, 6, 7, 8, and 9 remain **unknown**. This is the first concrete mapping suitable for a one-item runtime probe.

## Runtime validation protocol

Use a clean save/state and one controlled change at a time. In DeSmuME, set a breakpoint on USA `func_ov017_021b38c8` (`0x021b38c8`) and/or the resource path builder `func_02072e94` (`0x02072e94`). Record the party index, `kind` argument, resolved `p_%c%03d%s%s.%s` path, item key, category, and resulting object index. Then repeat with exactly one item changed.

For the first pass, validate one known weapon and one known shield. Expected object roles are proven at `func_ov017_0218eafc.cpp:80-83`: weapon `idx*12+0x14`, shield `idx*12+0x15`, head `idx*12+0x1b`, accessory `idx*12+0x1c`, extra `idx*12+0x1d`. A pass requires the changed item to alter only the expected resource/object path and produce a compatible model; otherwise record rejected/unknown.

Capture the model/texture hashes loaded by each task, the target bone index/name, and the before/after rendered object. This is the smallest runtime experiment that can promote a numeric mapping to a semantic slot. It must be repeated for armor, foot, and hand before exposing those UI slots.

## First runtime item correlation

The DeSmuME Lua trace captured the controlled Rusty Sword change:

- visible item: `Rusty Sword`;
- party index: `0`;
- runtime kind/index: `8`;
- parsed entry pointer: `0x020F570C`;
- entry `+0x18`: `0x00004E38`;
- generated path: `p_w024.nsbmd`;
- archive: `chara_pc.gp2`;
- native signature: `BMD0`;
- member SHA-256: `d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c`.

This is **candidate** weapon evidence because the visible UI selection and
runtime path agree, but runtime kind `8` has not yet been independently promoted
to the weapon slot. The corresponding shield trace is the next confirmation.

## Weapon and shield runtime pair

The DeSmuME trace captured two controlled changes:

| Visible item | Kind | Entry +0x18 | Generated path | Member SHA-256 | Status |
|---|---:|---:|---|---|---|
| Rusty Sword | 8 | `0x00004E38` | `p_w024.nsbmd` | `d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c` | candidate weapon |
| Rusty Shield | 9 | `0x00005211` | `p_s009.nsbmd` | `0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6` | candidate shield |

Both are from `chara_pc.gp2` (archive SHA-256
`7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`). The
visible item names and generated paths agree, but the numeric kind-to-object
relationship still needs reconciliation with the object-table loader before
promotion to proven semantic slots.

## Complete seven-slot runtime trace

The accumulated DeSmuME Lua trace now captured all seven controlled changes:

| Visible item | Kind | Entry `+0x18` | Generated resource(s) |
|---|---:|---:|---|
| Rusty Sword | 8 | `0x00004E38` | `p_w024.nsbmd` |
| Rusty Shield | 9 | `0x00005211` | `p_s009.nsbmd` |
| Alefgard helm | 3/4/7 | `0x0000232B` / secondary | `p_h030b.nsbmd`, `p_h030a.nsbtx`, `p_m193.nsbmd` |
| Dragon warrior armour | 0 | `0x0000336A` | `p_b162.nsbmd` |
| Dragon warrior gloves | 5 | `0x00003BB6` | `p_g286.nsbtx` |
| Dragon warrior trousers | 0/1 | `0x00003399` / secondary | `p_b209.nsbmd`, `p_p256.nsbmd` |
| Celestial shoes | 6 | `0x000042E0` | `p_r120.nsbtx` |

The full hash-bound table is retained outside the source tree at
`%LOCALAPPDATA%\Temp\opencode\asset-coverage-runtime-validation-20261022\all-equipment-runtime.json`.
These are strong candidate mappings: visible menu selections now correlate to
actual runtime resource paths and extracted member hashes. Numeric kind values
remain separate from semantic slot labels until the object-table relationship is
fully reconciled.

## Direct weapon/shield draw proof

The expanded Lua trace now maps loaded resources to actual draw objects. During
controlled equipment runs, object 28 draws the sword record while object 29 draws
the shield record:

| Visible item | Resource | Load kind | Draw object | Draw record | Result |
|---|---|---:|---:|---|---|
| Rusty Sword | `p_w024.nsbmd` | 8 | 28 | `0x00004E3A` | **proven runtime weapon role** |
| Rusty Shield | `p_s009.nsbmd` | 9 | 29 | `0x00005211` | **proven runtime shield role** |

This resolves the earlier conflict: the source local names attached to objects 28
and 29 are misleading for this observed runtime path. Promotion uses controlled
visible changes, generated resource paths, object-table identity, and draw
records—not those local variable names.

## Direct model-load proof

The `Object3D::SetModelFromFile` trace hook directly associated the controlled
resources with runtime objects:

| Visible item | Resource | Native bytes | Direct object | Status |
|---|---|---:|---:|---|
| Rusty Sword | `p_w024.nsbmd` | BMD0, 1,748 bytes | object 28 | **proven runtime weapon object** |
| Rusty Shield | `p_s009.nsbmd` | BMD0, 936 bytes | object 29 | **proven runtime shield object** |

This closes the previous timing ambiguity. The decomp variable names for these
objects are not used as semantic evidence because they conflict with the direct
controlled runtime load results.

## Complete direct model-load mapping

The final `Object3D::SetModelFromFile` trace directly associated all remaining
controlled resources:

| Visible item | Direct runtime object(s) | Native resource(s) |
|---|---|---|
| Rusty Sword | 28 | `p_w024.nsbmd` BMD0, 1,748 bytes |
| Rusty Shield | 29 | `p_s009.nsbmd` BMD0, 936 bytes |
| Alefgard helm | 21, 22, 27 | `p_h030b.nsbmd` BMD0, `p_h030a.nsbtx` BTX0, `p_m193.nsbmd` BMD0 |
| Dragon warrior armour | 0 | `p_b162.nsbmd` BMD0, 8,696 bytes |
| Dragon warrior gloves | 23 | `p_g286.nsbtx` BTX0, 260 bytes |
| Dragon warrior trousers | 0, 19 | `p_b209.nsbmd` BMD0, `p_p256.nsbmd` BMD0 |
| Celestial shoes | 25 | `p_r120.nsbtx` BTX0, 260 bytes |

The resource-to-object relationships are now **proven runtime observations**.
The user-facing semantic labels are proven for the controlled visible changes,
while texture-only rows and multi-resource rows remain explicitly represented.

## First runtime animation association

The cold-start runtime loader trace captured a player resource batch at frame 1659:

```text
data/pack_lv5/chara_pd.gp2
  d_b209.nsbmd
  d_p228.nsbmd
  d_f004.nsbmd
  d_h030c.nsbmd
  d_h030a.nsbtx
  d_g029.nsbmd
  d_r303.nsbmd
  d_m304.nsbmd
  d_w026.nsbmd
  d_s190.nsbmd
  md0201m.nsbca
  md0201m.bcfg
```

The archive is hash-bound to `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`.
The animation members are BCA0/BCFG with hashes
`e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a` and
`10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c`.

This is a **candidate runtime package association**, stronger than same-stem
filename evidence because all members were queued in one runtime batch. It is
not yet a proven animation compatibility result: the selected BCFG clip,
skeleton comparison, successful animation application, and normalized pose
capture remain to be tested.
