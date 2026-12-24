# Agent 3 research: player character animations (`chara_pc` and `chara_pd`)

Read-only research report, 2026-12-24. No product code, ROM bytes, or extracted assets are added by this change.

- Worktree: `C:/Users/johnn/Desktop/dqix-wt/v1-player-anim-research`
- Branch: `work/v1-player-anim-research`
- Base: `release/v1.0-integration` at `7c7001e` (after Master merged Stage 1; `fa6b23d` was the older requested base).

Evidence labels:

- **[Measured]** read from the real USA ROM archive bytes, NARC members, or SHA-256 values.
- **[Decomp]** read from the local `dqix-decomp` checkout (`decomp-matching`, commit `38774452`).
- **[Trace]** read from the existing cold-start runtime trace `ddebugging/dqix-equipment-trace.log`.
- **[Inferred]** a conclusion from data plus code/trace, not a direct runtime observation.
- **[Gap]** not established by the inspected evidence.

## Bottom line

1. `chara_pc` is animated from the shared player motion archive **`data/pack_lv5/chara_mp.gp2`**, not from top-level `chara_pc.gp2`. `chara_pc.gp2` also contains 26 nested NARC motion packs (`mp02XXn.chr` / `mp02XXne.chr`, no `0202`) with clip data; Stage 1's "0 NSBCA, 0 BCFG" check looked only at top-level members of `chara_pc.gp2`.
2. The clip link is **BCFG record name → same-name NSBCA member inside the selected motion-pack NARC**. The motion-pack number is selected by item/combatant stats (`mp%02d%02d`), not by the `p_*` model member name. The 14-track clips target the 14-node `chara_pc` rig.
3. `chara_pd`'s 27 clips are **standing/menu-only**: 26 are 21-track `md0200..md0213` `m`/`w` standing loops and `d_hane.nsbca` is an 8-track accessory clip; every `chara_pd` BCFG record is only `stand` or `stand_cm`. No walk, run, attack, damage, or other field/battle clip exists in `chara_pd.gp2`.
4. Proven field walk clip: **`chara_mp.gp2` member `mp0201ne.chr` → `walk.nsbca`**, 9 frames, SHA-256 `9cd8fad874b7e686f85fa4f24c6aaa83a5bf3230f31c3bd9935db789a1bc8289`. Battle clip: **`chara/mp0201be.chr` (identical to `chara_mp.gp2` member 118 `mp0201be.chr`) → `attack1a.nsbca`**, 19 frames, SHA-256 `e2b3bb0c9d5418c997eb68cd45becbfda79230c63a0ba201e0562b333be4451d`. The battle clip is proven statically (script string + package + BCFG/NSBCA name match); its runtime selection in a battle was **not** captured by the existing trace.
5. Viewer: show `chara_pc` idle with **`chara_mp.gp2!mp0201n.chr!stand.nsbca`** (9 frames, 712 bytes, SHA-256 `ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7`, BCFG record `stand:1:9:0.1`). Keep this clip on the 14-node `chara_pc` rig. Never apply `chara_mp` clips to the 21-node `chara_pd` rig (or `md0201m.nsbca` to `chara_pc`) without remapping: both rigs share names for the first four nodes only, then their bone orders differ.

## 1. Files that animate `chara_pc`

### 1.1 `chara_pc.gp2` is not empty at the NARC level

**[Measured]** `data/pack_lv5/chara_pc.gp2`:

- SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`, 1,765,772 bytes, 1,373 top-level members.
- Top level: 0 `.nsbca`, 0 `.bcfg`. This is why Stage 1 reported rest pose.
- Top level also has **26 `.chr` NARC members**: `mp0200n`, `mp0200ne`, `mp0201n`, `mp0201ne`, `mp0203n`, `mp0203ne`, … `mp0213n`, `mp0213ne` (13 `n` and 13 `ne`; no `0202`). Inside those 26 NARCs are **131 NSBCA clips** and the same BCFG motion tables seen in `chara_mp.gp2`.
- The matching packs are byte-identical to `chara_mp.gp2`:
  - `chara_pc.gp2` member 915 `mp0201ne.chr`: 11,936 bytes, SHA-256 `0f1b65dad4413b98500235f684b83646940ba434abc8cd4191641a6f1eaeaa3a` = `chara_mp.gp2` member 92.
  - `chara_pc.gp2` member 978 `mp0201n.chr`: 5,752 bytes, SHA-256 `4c1889bdeb48aed7b5c7170477f51aa49210541b71c1067c3ba65c66b6059a1b` = `chara_mp.gp2` member 98.
- `mp0201ne.chr` inner `walk.nsbca` is 1,468 bytes, 9 frames, 14 tracks targeting nodes 0..13, SHA-256 `9cd8fad874b7e686f85fa4f24c6aaa83a5bf3230f31c3bd9935db789a1bc8289`. `mp0201n.chr` inner `stand.nsbca` is 712 bytes, 9 frames, 14 tracks targeting 0..13, SHA-256 `ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7`.

**[Inferred]** The game does not need the duplicate NARCs inside `chara_pc.gp2` for the traced party path: the trace queues the same packs from `chara_mp.gp2`. The nested copies are real and a viewer must not treat top-level "0 NSBCA" as "no animation data" in the archive.

### 1.2 The shared motion source: `data/pack_lv5/chara_mp.gp2`

**[Measured]** `data/pack_lv5/chara_mp.gp2`:

- SHA-256 `ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437`, 643,064 bytes, **137 top-level NARC `*.chr` members**.
- Probe totals: **441 NSBCA clips** and **13 `.bact` battle-action scripts**. One member, `mp0200sp.chr` (member 12, 696-byte NARC), is a lone BMD0 packet; the other motion packs carry a BCFG table.
- Pack families (all 14 tracks / targets 0..13 unless noted):
  - `n` and `wp…n`: `stand`, `run`, `attack0a` (some vary by body/weapon set). Example `mp0201n`: `stand` 9f / 712 B, `run` 13f / 1,956 B, `attack0a` 19f / 2,820 B.
  - `ne`: field/event clips `takara`, `hirou`, `walk`, `hasigo_in`, `hasigo_loop`, `hasigo_out`, `push_loop`. Example `mp0201ne`: `walk` 9f / 1,468 B, `takara` 14f / 2,156 B, `hasigo_in` 7f / 1,348 B, `hasigo_loop` 9f / 1,292 B, `hasigo_out` 11f / 1,948 B, `hirou` 11f / 1,788 B, `push_loop` 9f / 1,460 B. All 13 `ne` packs carry the same BCFG hash `3e297e9cd0c99fa203322e5866ecb502c6f7333a56205f12118e64f17dcdd4db` and `walk.nsbca` hash `9cd8fad8…`.
  - `b`: battle reaction/status clips `damage`, `death`, `guard`, `slip`, `smile`, `sleep`, `dance`, `sidestep`, `backstep`, `sake`, `counter` (+ `tenchi`/`tenchi_att` in `mp0211b`). Example `mp0201b`: `mp0201b.bcfg` hash `387079d1347139b716dd73b34704607132148c958637b95824ba6556c1584ad2`, plus `mp0201.bact` (below).
  - `be`: battle attack clips `attack1a` / `attack1b` (a few only `attack1a`). Example `mp0201be`: 2 NSBCA + BCFG, no NSBMD.
  - `bi`: `item` (13 packs); `bm`: `magic` (13); `s`: `start` (13); `n2`: `stand`, `run` (17 frames each; 2 packs); `f`: `stand`, `run` (13 `mp` + 13 `wp` packs); `sc`: `mp0200sc` BMD0 + 81-frame 4-track NSBCA with BCFG clips `1`, `2`, `3`; `bw`: `mp0208bw`, `mp0209bw`, `mp0210bw` weapon-object packs with 1–3 NSBCAs on 2/5/6 tracks and a BMD0 (weapon attachment/object, not body clips).
- The Hero body set `0200` has `mp0200n`, `mp0200b` (with `mp0200.bact`), and `mp0200be`; the party characters in the trace use sets `0201` and `0206`.

### 1.3 Runtime trace: `chara_mp` is queued with `chara_pc`

**[Trace]** The existing cold-start trace has 520 `GP2_QUEUE` events. 32 of them queue `chara_mp.gp2` members. Every motion-pair follows a `party-reload` batch that queues ten `chara_pc.gp2` model/texture members for the character:

- Character with `p_b209.nsbmd` + `p_w026.nsbmd` (frame 1119; also 1036, 1068, 1104, 1116, 1148, 1151, 1406, 1438, 1523, 1555): queues `chara_pc.gp2` parts, then **`chara_mp.gp2!mp0201n.chr`** and **`chara_mp.gp2!mp0201ne.chr`**.
- Character with `p_b174.nsbmd` + `p_w517.nsbmd` (frame 1135; also 1052, 1132, 1422, 1539): queues `chara_pc.gp2` parts, then **`chara_mp.gp2!wp0206n.chr`** and **`chara_mp.gp2!mp0206ne.chr`**.
- Character with `p_b173.nsbmd` + `p_w015.nsbmd` (frame 1151; repeats): queues `chara_mp.gp2!mp0201n.chr` and `chara_mp.gp2!mp0201ne.chr`.

**[Trace]** Animation selection observed by the hooks:

- 1,579 `ANIMATION_SELECT_NAME` events: `stand` 1,541 times with flags `0x10`, `stand` 36 times with flags `0x00`, and `run` 2 times with flags `0x10` at frames 1435 and 1449.
- 8 `ANIMATION_SELECT_INDEX` events, all `index=0`, flags `0` (1,587 select-family lines total); 172 `ANIMATION_CREATE`; 74 `ANIMATION_CREATE_RETURN`, every logged result `0x00000001`.
- 0 `ANIMATION_BCFG` / `ANIMATION_FILE` / `ANIMATION_TIME` events (those hook addresses did not fire in this trace).
- The field map `data/map/C01M09.ambl` is loaded at frame 1189 (also at 1106, 1476, 1894, etc). The two `run` selections occur after map load, in the field portion of the trace.
- The trace never selected `walk` by name and never entered battle. It proves the `chara_mp.gp2` packs are loaded for the `chara_pc` party objects and that `stand`/`run` clip-name selection occurs on the loaded player animation packages. It does not, by itself, record the `walk` or `attack1a` selection call.

### 1.4 Battle files

**[Measured]** Battle attack animation packs are in **`chara_mp.gp2!mp02XXbe.chr`** and as **13 loose files `data/data/chara/mp02XXbe.chr`** (`0200`, `0201`, `0203`..`0213`, no `0202`). All 13 loose files are byte-identical (same SHA-256) to the matching `chara_mp.gp2` member; each has BCFG + 1–2 NSBCA and **no NSBMD**.

Example `mp0201be.chr`:

- Loose file `data/chara/mp0201be.chr` and `chara_mp.gp2` member 118: 5,896 bytes, SHA-256 `7ea7564b5f8a82a38b7eda183c9899991fac275047bbd737e5d82ffccf07d99d`.
- Inner BCFG `mp0201be.bcfg`: 112 bytes, SHA-256 `783071c4b3bad12ce2b15ced840a102f609d2788330599f734e8435f5ddad028`, records `attack1a:1:19:0.25`, `attack1b:20:36:0.25`.
- Inner `attack1a.nsbca`: 2,988 bytes, 19 frames, 14 tracks targeting 0..13, SHA-256 `e2b3bb0c9d5418c997eb68cd45becbfda79230c63a0ba201e0562b333be4451d`.
- Inner `attack1b.nsbca`: 2,672 bytes, 17 frames, 14 tracks targeting 0..13, SHA-256 `b236d1827040f26a71035e66cd9693fe6f924e7f4867e68b4993bcf1ccaaf396`.

The player battle script is `chara_mp.gp2` member 62 `mp0201b.chr` (17,652 bytes, SHA-256 `1c370133d5990d502b5d70e1d098553b2d524e919ed5bdb21df1f96cdf936b71`). Its inner `mp0201.bact` (1,760 bytes, SHA-256 `7521d36b3b428d6d7a99965cb1225248238c1d9e8efe155569dee5f713019c76`) has string table `[chara/mp0201be.chr, attack1b, 0, attack1a, effect/et0030.chr, chara/ms01_hayabusa.chr, skill]`, with tag 18/33 naming `chara/mp0201be.chr` and tag 3 naming `attack1b` and `attack1a`. This matches the existing `docs/specs/battle-action-table.md` (13 `chara_mp.gp2!mp02xxb.chr!mp02xx.bact` scripts; Hero example `mp0200.bact` tag 18 `chara/mp0200be.chr` and tag 3 `attack1a`/`attack1b`). The tag meanings come from the DQIX wiki page recorded in that spec, not from decompiled tag-interpreter code here.

**[Decomp]** `Object3D::LoadFromCCHROrCMOTArchive` (`src/World/Object3D.cpp:1157`) accepts an animation-only NARC: the `.nsbmd` lookup at line 1163 is optional, then `.bcfg` is loaded (line 1189), each BCFG record is turned into `candidateName = "<record.name>.<ext>"` (line 1261) and looked up inside the same NARC (line 1321). This is consistent with loading the loose `chara/mp02XXbe.chr` package onto an already-loaded `chara_pc` body model.

**[Gap]** No existing trace covers a battle. So the battle chain is proven from data, script strings, loader code, and name matching, but not observed at runtime yet. Section 4 lists exactly what would close that gap.

## 2. How a `chara_pc` model matches its clip

### 2.1 Package choice: stat-derived motion-set number, not model name

- **[Decomp]** ARM9 has string `mp%02d%02d` at virtual address `0x020f0cf4` (file offset 986356; base address `0x02000000` from `arm9.yaml`). Adjacent strings are `%s%c` at `0x020f0cff`, `nsbtx` at `0x020f0d04`, and the model-part format `p_%c%03d%s%s.%s` at `0x020f0d0a`; `nsbmd` is at `0x020e8834`.
- **[Decomp]** `src/Combat/Main/FormatEffectStats02072c9c.cpp` (function `FormatEffectStats02072c9c`, line 49) calls `sprintf(buf, data_020f0cf4, val1, val2)`. `val1` and `val2` come from two 8-bit fields in the combatant/equipment table (`subA` at `+0x194`, `subB` at `+0x294`): `val1 = (innerA[1] << 12) >> 24`, `val2 = (innerB[1] << 12) >> 24`. Stage 0 identified these as the body motion set and weapon motion set.
- **[Decomp]** `src/Combat/Main/func_02072e94.cpp` builds model-part names with `sprintf(out, data_020f0d0a, (char)entry->field10High, value, letter, extra, suffix.text)` (line 85), using `nsbmd`/`nsbtx` suffix data. This is the `p_*` model path, separate from the motion package name.
- **[Trace]** The motion-pack pairs queued for each player character follow the equipped weapon/model set:
  - `p_b209` / `p_b173` with `p_w026` / `p_w015` → `mp0201n.chr` + `mp0201ne.chr`;
  - `p_b174` with `p_w517` → `wp0206n.chr` + `mp0206ne.chr`.
- **[Measured]** `mp0201n.chr` (member 98) and `mp0201ne.chr` (member 92) exist in `chara_mp.gp2`; `wp0206n.chr` (member 122, 5,468 bytes, SHA-256 `1ea2c848b7bb6b3ef2d46e44a97c72b00176b40adfb4e8c7c5fce029102739e8`) and `mp0206ne.chr` (member 59, 11,936 bytes, SHA-256 `0f565a17ebce56a2b78f7c0b48a659be08ca6446a2f6a449aa63fe3dab61f447`) exist too. `mp0206n.chr` (member 91, 5,440 bytes, SHA-256 `1094be989437150f451cc4adf025ea3068fb6146ac7bec794995c60b3408d36a`) and `wp0206n.chr` share the same `attack0a.nsbca` hash `f602269ee2c600fe52e0c49040985135d336222f43932293d514d3fe75dba50c` (17 frames); `mp0201n.chr` has a 19-frame `attack0a.nsbca` with SHA-256 `c34ff87f2ad682e138898400db048f24b2d558d337f14bb5fbff6e0eca6df72e`. `wp0201n.chr` and `wp0206n.chr` share `stand` SHA-256 `e28506cfe69d1067cd201d952f48241fac9d690ae55c486052571b4fd34c37e5` and `run` SHA-256 `4fc442de3a84fe52cd58935c5e9d1851040ff9039e0bae4f85fb384dc66c0a24`.

**Answer:** the package is selected by a **stat-derived motion-set index** (`mp%02d%02d`, with an appended suffix character such as `n`, `ne`, or `be`), not by the `p_*` model name and not by a BCFG clip name. The body mesh name (`p_b209`, `p_b173`, `p_b174`) and the body's `b###` code do not equal the motion-set digits; the trace shows different `p_b*` bodies using the same `mp0201n/ne` pair when their equipment motion set is `01`, and a `wp0206n/mp0206ne` pair when set `06`. The exact `%s%c` suffix decision and the `mp` vs `wp` prefix decision are **[Inferred]** from the ARM9 format strings, the pack inventory, and the trace pairs; the full caller of `FormatEffectStats02072c9c` that assembles the final `.chr` name was not decompiled in this pass.

### 2.2 Clip choice inside the package: BCFG name → same-name NSBCA

- **[Decomp]** `Object3D::LoadFromCCHROrCMOTArchive` (`src/World/Object3D.cpp:1157–1321`) loads `.bcfg` from the NARC, iterates `bcfgData.GetNumAnimations()` records, formats `candidateName = "%s.%s"` with `record->name` and `object3DsData.extensionLookup[j]`, and finds that member inside the same NARC. It builds an animation package of type 1 (`package->animationType = 1`).
- **[Decomp]** `Object3D::MaybeSetRegularAnimation(const char* animName, int flags)` (`src/World/Object3D.cpp:1381`) walks loaded packages, calls `bcfg->SearchAnimationByName(animName)` (`src/Resource/BCFG.cpp:176`), rejects a type-1 package whose `pAnim3Ds[index].data` is null, and sets the active package/record; the BCFG record supplies start/end/rate. `MaybeSetBCFGAnimation(int index, int flags)` (`src/World/Object3D.cpp:1480`) selects a record by ordinal. `Object3D::GetLoadedAnimationRecord(const char* targetName)` (`src/World/Object3D.cpp:1709`) searches loaded records by exact name.
- **[Measured]** BCFG files have no magic string: the first u32 is the script instruction count. Decoding via the `BCFG` script layout confirms:
  - `mp0201n.bcfg`: 128 bytes, SHA-256 `848deba278c05736a2ee145ee3793a0448c2fcf16d852993079de6e9eacb3437`, records `stand:1:9:0.1`, `run:10:22:0.4`, `attack0a:31:48:0.25`. Same NARC has `stand.nsbca` (9f), `run.nsbca` (13f), `attack0a.nsbca` (19f).
  - `mp0201ne.bcfg`: 240 bytes, SHA-256 `3e297e9cd0c99fa203322e5866ecb502c6f7333a56205f12118e64f17dcdd4db`, records `takara:37:50:0.15`, `hirou:52:63:0.15`, `walk:64:72:0.1`, `hasigo_in:73:79:0.2`, `hasigo_loop:79:87:0.2`, `hasigo_out:87:98:0.2`, `push_loop:98:99:0.1`. Same NARC has the seven matching NSBCA members.
  - `mp0201be.bcfg`: records `attack1a:1:19:0.25`, `attack1b:20:36:0.25`. Same NARC has `attack1a.nsbca` and `attack1b.nsbca`.
- **[Trace]** The trace's animation calls match this lookup: `ANIMATION_SELECT_NAME name=stand flags=0x00000010` occurs repeatedly after the party reload batches, and `name=run` at frames 1435/1449; `ANIMATION_SELECT_INDEX index=0` occurs 8 times. Whenever a player character is queued, the same-batch `chara_mp.gp2` packages (`mp0201n` + `mp0201ne`, or `wp0206n` + `mp0206ne`) contain BCFG records with those names.

**Answer:** inside the chosen motion-pack NARC the link is **BCFG record name → NSBCA member with the same stem**, and record ordinal is an alternate index. The BCFG does not contain bone names. Its NSBCA tracks address bones by **node index**: every body-oriented `chara_mp` clip probed has 14 tracks targeting indices 0..13, which matches the 14-node `chara_pc` rig; weapon-object packs (`mp0208bw`, `mp0209bw`, `mp0210bw`) have only 2/5/6 tracks and a separate BMD0.

### 2.3 Dynamic body name is not the link

The trace's ten-part `chara_pc.gp2` batch uses `p_<family><item>` names (`p_b209`, `p_p228`, `p_f004`, `p_h030c`, `p_m304`, `p_w026`, `p_s190`, etc.). Those names identify model part files, not clips. The same character model gets a motion pack chosen by its combatant/equipment motion set; the pack then selects a clip by BCFG record name. This is why a `p_*` model member with no BCFG/NSBCA next to it can still be animated.

## 3. `chara_pd`'s 27 clips: menu/standing only

**[Measured]** `data/pack_lv5/chara_pd.gp2` (SHA-256 `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`, 1,385 members):

- 27 NSBCA members:
  - 26 `md0200m/w`..`md0213m/w` clips (13 sets `m`/`w`, no `0202`), each **21 tracks targeting nodes 0..20** (e.g. `md0201m.nsbca` 1,812 bytes, 8 frames, SHA-256 `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a`).
  - 1 `d_hane.nsbca` (896 bytes, 14 frames, 8 tracks targeting 0..7, SHA-256 `140d621caeee89224e55b720e5fda2f7626d58cd4a66202a25e1ce848e2a1d50`).
- 28 BCFG members: 26 `md*` BCFGs + `d_hane.bcfg` + `d_leg.bcfg`.
- Every one of the 28 BCFGs decodes to only these two clip names: `stand` and `stand_cm`. Examples:
  - `md0201m.bcfg` (`10a7b72f…`): `stand:1:7:0.08`, `stand_cm:1:7:0.08`.
  - `md0201w.bcfg`: `stand:1:7:0.06`, `stand_cm:1:7:0.06`.
  - `md0200w.bcfg`: `stand:1:13:0.17`, `stand_cm:1:13:0.17`.
  - `d_hane.bcfg`: `stand:1:13:0.18`, `stand_cm:1:13:0.18`.
  - `d_leg.bcfg`: `stand:1:7:0.1`, `stand_cm:8:14:0.1`.
  - There is no `walk`, `run`, `attack*`, `damage`, `death`, `guard`, or other field/battle clip name.
- **[Trace]** Every `chara_pd.gp2` queue group (e.g. frames 1115, 1659, 2141) loads ten `d_*` model/texture members plus `md0201m.nsbca` and `md0201m.bcfg`; no `chara_mp.gp2` motion is queued for a `chara_pd` model. The trace's `run` selections at frames 1435/1449 must therefore resolve against another loaded package, not `chara_pd` (which has no `run` record).
- **[Decomp / prior Stage 0]** Overlay 23 is the `chara_pd` figure code: it formats `md%02d%02d%c.nsbca`/`.bcfg` and `d_%c%03d%s.%s` against `data/pack_lv5/chara_pd.gp2`; its draw path resolves standing-figure bones (`head`, `arm2R`, `arm2L`, `weaponR`, `weaponL`, `chest`).

**Answer:** `chara_pd`'s 27 clips are **menu/standing loops only** (`stand`, `stand_cm` on the 21-bone `chara_pd` rig, plus the 8-track `d_hane` accessory stand). They do **not** include field walk/run or battle motion.

## 4. Named clips and proof status

### 4.1 Field walk clip

| Field | Value |
|---|---|
| Archive | `data/pack_lv5/chara_mp.gp2` (SHA-256 `ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437`) |
| Member | `mp0201ne.chr` (member 92; 11,936 bytes; SHA-256 `0f1b65dad4413b98500235f684b83646940ba434abc8cd4191641a6f1eaeaa3a`) |
| Inner clip | `walk.nsbca` (BCA0) |
| Frames | **9** |
| Tracks / targets | 14 tracks, targets 0..13 |
| Clip SHA-256 | **`9cd8fad874b7e686f85fa4f24c6aaa83a5bf3230f31c3bd9935db789a1bc8289`** |
| Byte size | 1,468 bytes |
| BCFG | `mp0201ne.bcfg` (SHA-256 `3e297e9d…`), record `walk:64:72:0.1` |
| Duplicate | `chara_pc.gp2` member 915 `mp0201ne.chr` is byte-identical (same NARC hash); all 13 `ne` packs carry the same `walk.nsbca` hash |

**Proof:** measured bytes; BCFG record name `walk` matches member `walk.nsbca`; loader code binds BCFG name to same-name member (`Object3D.cpp:1261/1321`) and `MaybeSetRegularAnimation` searches BCFG names (`Object3D.cpp:1381/1397`); trace queues `chara_mp.gp2!mp0201ne.chr` with the `chara_pc` `p_b209`/`p_b173` body batches at frames 1119, 1151, 1406, 1438, etc.

**[Gap]** The existing trace selected `stand` and `run` by name; it never logged `walk` selection. The field walk clip is proven as the field pack's `walk` record/NSBCA and its pack is loaded at runtime, but direct runtime observation of `MaybeSetRegularAnimation("walk")` on a walking player is not in the current trace.

### 4.2 Battle attack clip

| Field | Value |
|---|---|
| Archive / file | `data/chara/mp0201be.chr` (loose file, 5,896 bytes, SHA-256 `7ea7564b5f8a82a38b7eda183c9899991fac275047bbd737e5d82ffccf07d99d`) = `chara_mp.gp2` member 118 (same SHA-256) |
| Source script | `chara_mp.gp2` member 62 `mp0201b.chr` (SHA-256 `1c370133d5990d502b5d70e1d098553b2d524e919ed5bdb21df1f96cdf936b71`) → inner `mp0201.bact` (1,760 bytes, SHA-256 `7521d36b3b428d6d7a99965cb1225248238c1d9e8efe155569dee5f713019c76`) |
| Inner clip | `attack1a.nsbca` (BCA0) |
| Frames | **19** |
| Tracks / targets | 14 tracks, targets 0..13 |
| Clip SHA-256 | **`e2b3bb0c9d5418c997eb68cd45becbfda79230c63a0ba201e0562b333be4451d`** |
| Byte size | 2,988 bytes |
| BCFG | `mp0201be.bcfg` (SHA-256 `783071c4b3bad12ce2b15ced840a102f609d2788330599f734e8435f5ddad028`), record `attack1a:1:19:0.25` |
| Sibling | `attack1b` 17 frames, 2,672 bytes, SHA-256 `b236d1827040f26a71035e66cd9693fe6f924e7f4867e68b4993bcf1ccaaf396` |

**Proof (static):** measured NSBCA/BCFG; `mp0201.bact` string table includes `chara/mp0201be.chr`, `attack1b`, `attack1a`; tag 18/33 references `chara/mp0201be.chr` and tag 3 references `attack1a`/`attack1b` per the published DQIX wiki script format (`docs/specs/battle-action-table.md`); all 13 `be` packs exist loose and inside `chara_mp.gp2` with identical hashes, and contain no `.nsbmd` (animation-only packages the loader supports); BCFG record names match same-name NSBCA members; tracks 0..13 match the 14-bone `chara_pc` rig.

**What is unknown:** The existing trace is cold-start/menu/field only. It contains no battle scene, no `mp0201be.chr`/`mp0201b.chr` queue, no `attack1a`/`attack1b` selection name, and no confirmation that `MaybeSetRegularAnimation` returned true or that `ANIMATION_CREATE`/`APPLY` ran on the player object with this clip. The BACT tag-3 interpreter was not decompiled here; tag semantics are from the wiki-based spec, not machine-code proof.

**What would prove it:** one runtime trace during a real battle with hooks on:
1. the queue of `chara_mp.gp2` member `mp0201b.chr` or the loose `chara/mp0201be.chr` package (and `.bact` string read/resolution),
2. `Object3D::MaybeSetRegularAnimation` recording the object pointer, clip name (`attack1a`/`attack1b`), flags, and return value on the player model,
3. `ANIMATION_CREATE` return `1`, `ANIMATION_ADD`/`ANIMATION_APPLY` on the same player object, and
4. a sampled pose / track evaluation showing 14 tracks applied to the player's 14-node rig.

## 5. Viewer recommendation for a `chara_pc` idle

Use the proven shared idle clip, not a rest pose and not a `chara_pd` clip:

- **Preferred clip:** `data/pack_lv5/chara_mp.gp2` member 98 `mp0201n.chr` → **`stand.nsbca`**
  - 712 bytes, 9 frames, 14 tracks targeting 0..13.
  - SHA-256 `ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7`.
  - BCFG `mp0201n.bcfg` (SHA-256 `848deba278c05736a2ee145ee3793a0448c2fcf16d852993079de6e9eacb3437`) record `stand:1:9:0.1`.
  - Runtime trace selected the name `stand` 1,577 total times (1,541 with flags `0x10`, 36 with flags `0x00`), and the trace queued `mp0201n.chr` with the `chara_pc` party batch.
  - Same bytes exist in `chara_pc.gp2` member 978 `mp0201n.chr`; a viewer may use that embedded copy when `chara_mp.gp2` is not supplied, but `chara_mp.gp2` is the runtime-queued source.
- **Also proven and usable for movement:** `mp0201ne.chr` → `walk.nsbca` (9f, SHA-256 `9cd8fad8…`) for field walk, and `mp0201n.chr` → `run.nsbca` (13f, 1,956 bytes, SHA-256 `169480a4340a277f69f9b48219379e93ed4f86b26c65c56d695f2d17ba998a65`, BCFG `run:10:22:0.4`, trace-selected at frames 1435/1449) for run.
- Do not substitute `wp0201n.chr` / `wp0206n.chr` `stand.nsbca` (`e28506cf…`) for the default idle; those are the weapon-pose variants and are not the clip the trace selected by name `stand` in the observed player batches.
- **Apply to the 14-bone `chara_pc` rig.** The measured native `p_b209` node order is: 0 `root`, 1 `p_b209`, 2 `waist`, 3 `chest`, 4 `arm0L`, 5 `arm1L`, 6 `arm0R`, 7 `arm1R`, 8 `head`, 9 `usiro`, 10 `leg0L`, 11 `leg1L`, 12 `leg0R`, 13 `leg1R`. NSBCA tracks target these node indices; the 14 tracks of `stand.nsbca` map 1:1 to these 14 native nodes. `p_b090` also has 14 native nodes per Stage 0; verify the chosen body's native node order before playback, and map by native node name/index from the NSBMD, not by DAE joint ordinal (`p_b090` DAE has only 8 joints and `p_p090` 6).
- **Bone-set mismatch with `chara_pd` (21 bones):** `chara_pd`'s `d_b209` node order is 0 `root`, 1 `d_b209`, 2 `waist`, 3 `chest`, 4 `arm1L`, 5 `arm2L`, 6 `arm3L`, 7 `weaponL`, 8 `arm1R`, 9 `arm2R`, 10 `arm3R`, 11 `weaponR`, 12 `head`, 13 `manto1`, 14 `leg1L`, 15 `leg2L`, 16 `leg3L`, 17 `leg1R`, 18 `leg2R`, 19 `leg3R`, 20 `skirt`. Its `md*` NSBCAs have 21 tracks targeting 0..20. The 14-track `chara_mp` clip cannot be dropped onto this rig: from index 4 onward the meanings collide (e.g. track 4 = `arm0L` on `chara_pc` vs `arm1L` on `chara_pd`; track 8 = `head` vs `arm1R`; track 9 = `usiro` vs `arm2R`; track 10 = `leg0L` vs `arm3R`; track 13 = `leg1R` vs `manto1`), and tracks 14..20 would have no source. Conversely `md0201m.nsbca` (21 tracks) must not be applied to `chara_pc`.
- Keep `chara_pd` on its own `md0201m.nsbca` `stand` loop for the 21-bone menu/standing figure; use `chara_mp.gp2` for the moving/field/battle `chara_pc` rig.

## Measurements summary

| Item | Value |
|---|---|
| `chara_pc.gp2` | SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`; 1,373 members; 0 top-level NSBCA/BCFG; 26 nested `mp02XXn/ne` NARCs; 131 NSBCA inside those NARCs |
| `chara_mp.gp2` | SHA-256 `ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437`; 643,064 bytes; 137 NARC members; 441 NSBCA; 13 BACT |
| `chara_pd.gp2` | SHA-256 `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`; 1,385 members; 27 NSBCA; 28 BCFG; only `stand`/`stand_cm` records |
| `mp0201n.chr` | `chara_mp` member 98; 5,752 B; SHA-256 `4c1889bdeb48aed7b5c7170477f51aa49210541b71c1067c3ba65c66b6059a1b` |
| `mp0201ne.chr` | `chara_mp` member 92; 11,936 B; SHA-256 `0f1b65dad4413b98500235f684b83646940ba434abc8cd4191641a6f1eaeaa3a` |
| `mp0201be.chr` | `chara_mp` member 118 / loose `data/chara/mp0201be.chr`; 5,896 B; SHA-256 `7ea7564b5f8a82a38b7eda183c9899991fac275047bbd737e5d82ffccf07d99d` |
| `mp0201n.chr!stand.nsbca` | 712 B; 9 frames; 14 tracks (0..13); SHA-256 `ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7` |
| `mp0201n.chr!run.nsbca` | 1,956 B; 13 frames; 14 tracks (0..13); SHA-256 `169480a4340a277f69f9b48219379e93ed4f86b26c65c56d695f2d17ba998a65` |
| `mp0201ne.chr!walk.nsbca` | 1,468 B; 9 frames; 14 tracks (0..13); SHA-256 `9cd8fad874b7e686f85fa4f24c6aaa83a5bf3230f31c3bd9935db789a1bc8289` |
| `mp0201be.chr!attack1a.nsbca` | 2,988 B; 19 frames; 14 tracks (0..13); SHA-256 `e2b3bb0c9d5418c997eb68cd45becbfda79230c63a0ba201e0562b333be4451d` |
| `mp0201b.chr!mp0201.bact` | 1,760 B; SHA-256 `7521d36b3b428d6d7a99965cb1225248238c1d9e8efe155569dee5f713019c76` |
| `md0201m.nsbca` | 1,812 B; 8 frames; 21 tracks (0..20); SHA-256 `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a` |
| Trace counts | 520 `GP2_QUEUE`; 32 `chara_mp`; 152 `chara_pc`; 132 `chara_pd`; 1,579 `ANIMATION_SELECT_NAME` (1,541 `stand` flags `0x10`, 36 `stand` flags `0`, 2 `run` flags `0x10`); 8 `ANIMATION_SELECT_INDEX`; 172 `ANIMATION_CREATE`; 74 `ANIMATION_CREATE_RETURN` (all `1`); 0 `ANIMATION_BCFG`/`FILE`/`TIME` |

## Limits and gaps

- No battle was traced. `attack1a`/`attack1b` runtime selection and successful pose application on the player object remain **[Gap]**.
- `walk` selection by name is not in the existing trace; only the field pack load (`mp0201ne.chr`) and the BCFG/NSBCA match are proven.
- The `mp` vs `wp` prefix rule and the `%s%c` suffix caller are not fully decompiled. The trace pairs and ARM9 strings are strong evidence, but not a line-by-line caller proof.
- The role of every pack family is not traced (`f`, `n2`, `sc`, `sp`, `bw` were not queued in this trace). `bw` packs have fewer tracks and a BMD0, so they are weapon-object clips, not body clips.
- Tag 3/18/33 semantics in `.bact` come from the earlier DQIX wiki–based spec, not a decompiled battle interpreter.
- No exe was built or opened; no viewer window was opened. This report is a read-only documentation change, so no test suite was run.
