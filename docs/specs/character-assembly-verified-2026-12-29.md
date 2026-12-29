# Character assembly, equipment and animation evidence

Status: Phase 0â€“2 research on the USA YDQE ROM. This document separates verified
relationships from candidate joins; a member name or companion label does not by
itself establish an in-game character identity or animation meaning.

ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
The ROM was opened read-only. ROM-derived assets and images are not committed.

## Phase 0: internal audit

### Existing knowledge and UI path

| Area | Existing implementation/evidence | Status and gap |
| --- | --- | --- |
| Character archive sets | `DqixPlayerStage0Catalog` pairs exact `d_`/`p_` model names; USA archives contain 1,385 `chara_pd` and 1,373 `chara_pc` members. | Verified exact archive/member identities. `d_` and `p_` are rig namespaces here, not verified gender labels. |
| Body/skeleton | `chara_pd` traced body `d_b090` has 21 native nodes; `chara_pc` `p_b090` has 14. Joint order differs. | Verified two incompatible rig forms. Sex/build/body shape mapping is unknown. |
| Head/face/hair | Stage 1 uses `d_f004`/`p_f004`, `d_h030c`/`p_h030c`, and the paired hair textures. Runtime batch and native bounds support the role; bone `head` placement is inferred. | Face/hair asset roles corroborated; exact per-appearance selection and texture palette selection are not a complete customization map. |
| Hair/hat visibility | Stage 1 preview hides hair when optional `d_m304`/`p_m304` hat is selected. | Preview behavior exists. No controlled USA item-to-slot trace proves this specific hat binding; candidate. |
| Weapon placement | `wpnpos.bin` parser has 12 kinds Ã— 2 placements; sword and chara_pd hand path have native/decomp evidence. | Sword object/resource association verified. Several placements remain inferred by bone slot. |
| Shield placement | Controlled USA trace maps Rusty Shield to `p_s009.nsbmd`, runtime object 29. | Resource/object verified. `weaponL` (pd) and `arm1L` (pc) bone attachment remain candidates; shield is absent from `wpnpos.bin`. |
| Equipment item semantics | `DqixSemanticEquipmentItems` reads item/graphic/stat tables and creates semantic-index item relationships. | Connected to semantic index generation; it does not prove a rendered appearance or attachment for each item. |
| Player preview assembly | `DqixPlayerStage0Panel`, `DqixPlayerStage0Catalog`, and `DqixPlayerStage1Catalog` compose controlled base, legwear/arms, head, weapon and shield resources; Stage 2 builds named clip lists and rejects track-count mismatches. | A diagnostic Player Preview is wired from `DqixTextureViewer`; it is not a general item-driven equipment assembly pipeline. Semantic-index equipment relationships are not consumed by the preview. |
| Generic assembly schemas | `DqixPlayerAssemblyEvidence` and `DqixPlayerPreviewSession` expose status/compatibility/configuration contracts. | Useful seams, but current sample catalog is separate and its inferred values are not generated from the semantic index. |
| Existing specifications | Equipment table, player assembly, animation inventory, compatibility plan, and runtime equipment receipts are in `docs/specs/` and `docs/workbench/`. | Evidence exists in several chronological documents; some older animation text is superseded by the later trace receipts. This file records the current bounded view. |

### Assembly dependency graph

```text
USA ROM YDQE
  â”œâ”€ chara_pd.gp2 â”€ native menu/standing body + optional face/hair/gear + md BCFG/BCA
  â”œâ”€ chara_pc.gp2 â”€ native field body + optional face/hair/gear + nested motion packs
  â”œâ”€ chara_mp.gp2 â”€ shared field/battle motion packs (NARC members)
  â”œâ”€ wpnpos.bin â”€ weapon kind and two placement records (not a shield table)
  â””â”€ item tables â”€ item ID/stat/graphic key; runtime join still needed per slot

Native model -> native node/skeleton -> compatible animation -> pose sample
       â””-> item/resource selection -> runtime object -> attachment point -> rendered configuration
```

The viewer preview currently joins members by its explicit catalog and exact
archive membership. It does not derive a complete per-character appearance record
from the item's graphic words or the game's appearance/slot tables.

## Phase 1: companion sandbox research

Primary page: <https://companion.birabittoh.duckdns.org/games/dq9/sandbox>.
The HTTP page is a client-rendered shell; the shipped JavaScript bundle exposes
the sandbox's categories and localized selection labels. The computer/browser
host was unavailable in this session, so the interactive 3D selector and its
live data were not visually inspected. Its catalog API returned HTTP 401 from
the command-line request; no API data is treated as observed.

The selector labels in the public bundle include: Stand, Equipment pose, Run,
Walk, Appear, Attacking, Critical hit, Point-blank strike, Attacking in
overworld, Casting a spell, Breathe, Psyche up, Call for help, Defend, Cover an
ally, Sidestep, Hurt, Flee, Die, Use an item, Step back, Counter, Dance, Sleep,
Tripped, Laughing, Dodge, Climb a ladder, Harvest, Push, Open a chest, Start of
a battle, and Try other clothes on. These prove that the companion presents
human-readable choices in its sandbox. They do not prove that the USA ROM has
the same resource, that the resource targets either local skeleton, or that a
game event invokes the label.

Source repositories and licensing:

| Source | URL | License/status | Use in this audit |
| --- | --- | --- | --- |
| Recomp Companion | <https://github.com/birabittoh/recomp-companion> | No repository license file/SPDX declaration found; treat code as all-rights-reserved. | Source for companion architecture/UI only; no code copied. |
| DQ9Recompiled | <https://github.com/birabittoh/DQ9Recompiled> | MIT | Independent game implementation/reference; facts only. |
| DQIX decompilation | <https://github.com/DQIX/dqix-decomp> | The Unlicense | USA loader/runtime behavior and symbol evidence. |
| DQIX wiki | <https://github.com/DQIX/wiki> | No repository license file/SPDX declaration found. | Format/gameplay research; EU claims require USA checks. |

No external source is a runtime dependency. Companion-derived wording remains a
research label and the Explorer stays offline at runtime.

## Phase 2: USA ROM hypotheses and evidence

### Rig and skeleton compatibility

The archive pair is an exact-name pair set, not evidence that the member prefixes
mean gender. The measured pair count is 768 exact `d_<suffix>`/`p_<suffix>` BMD
pairs across the character archives. Two player body rigs have different node
counts and different node order beginning at node 4.

| Source | Target | Result | Evidence |
| --- | --- | --- | --- |
| `chara_pd` (21 nodes) | `chara_pd` (21) | Compatible | Stage 2 native animation parsing and pose application path; known `md0201m` sample has 21 tracks. |
| `chara_pc` (14 nodes) | `chara_pc` (14) | Compatible | Stage 2 native motion-pack clips; known `stand`/`walk` samples have 14 tracks. |
| `chara_pd` (21) | `chara_pc` (14) | Incompatible | Joint count differs; order also differs from node 4. Cross-rig animation application is rejected. |
| `chara_pc` (14) | `chara_pd` (21) | Incompatible | Joint count differs; order also differs from node 4. Cross-rig animation application is rejected. |

These are rig compatibility findings, not male/female compatibility rows. Actual
body-shape/gender labels remain unknown. Rigid weapon/shield meshes have their
own one-node model skeletons; their parent attachment compatibility is not
established by equal node counts.

### Equipment attachment map

Classification is for the named controlled sample where one exists. It is not a
claim that every item in a category behaves identically.

| Class | USA evidence | Effect classification | Attachment status |
| --- | --- | --- | --- |
| Weapon | Rusty Sword -> `p_w024.nsbmd`, runtime object 28/draw record `0x4e3a`; `wpnpos.bin` records placements by weapon kind. | Separate geometry: verified for this sample. | Runtime object verified. Per-rig bone/transform depends on the weapon kind; some preview placement choices remain inferred. |
| Shield | Rusty Shield -> `p_s009.nsbmd`, runtime object 29/draw record `0x5211`. | Separate geometry: verified for this sample. | Object verified; exact shield-to-bone join not traced. `weaponL` on pd and `arm1L` on pc are candidates. |
| Helmet | Alefgard helm loads `p_h030b.nsbmd`, `p_h030a.nsbtx`, `p_m193.nsbmd` on objects 21, 22, 27. | Geometry plus textures/additional geometry: verified for this sample. Preview hides hair when hat is toggled. | Head slot lookup exists in overlay 23; exact helm item-to-slot call is not traced. Candidate. |
| Torso | Dragon warrior armour -> `p_b162.nsbmd`, object 0. | Separate geometry replaces/updates the body draw: runtime load verified; replacement semantics for all torso items remain unproven. | Body object verified; per-model skeleton/attachment details not enumerated. |
| Gloves | Dragon warrior gloves -> `p_g286.nsbtx`, object 23. | Texture/material change, no independent geometry in this sample. | Runtime resource/object verified; material-to-part mapping needs per-item inspection. |
| Legwear | Dragon warrior trousers -> `p_b209.nsbmd` and `p_p256.nsbmd`, objects 0 and 19. | Body geometry plus separate legwear geometry in this sample. | Resource/object verified; exact replacement/overlay rule not generalized. |
| Footwear | Celestial shoes -> `p_r120.nsbtx`, object 25. | Texture/material change, no independent geometry in this sample. | Runtime resource/object verified; material binding not generalized. |
| Accessory | Strength ring (USA `itemdt_d_en.nat`, entry 0) has graphic key `c000` for both selector values; neither `p_c000` nor `d_c000` model/texture member exists in the corresponding player archives. | No player-rig model or texture resource for this item: verified by the item table + archive scan. This supports a no-3D-change hypothesis; no runtime frame-difference trace was captured. | No item-to-object attachment is established. |

Interpretation boundary: the trace proves resource paths and numeric task/object
indices. It does not prove that an index has the semantic name used by one draw
local: the existing USA reconciliation documents conflicts for the sword,
shield, and helm indices. For those classes, â€œattachedâ€ means a controlled
resource load/draw at the recorded object index, not a verified bone name. No
class has a verified bone attachment in this audit. For other classes, the
table proves the observed resource/object outcome for the named sample; it does
not establish universal replacement/visibility rules.

Unresolved priorities: trace the controlled shield model through its attachment
call and capture the selected native bone; trace Alefgard helm's item record to
the overlay head slot and determine whether `p_m193` is a second wearable layer
or shared head geometry. A texture-only item is not counted as a non-visible
equipment change. The required no-visual-effect item remains unverified.

### Animation identity table

The six columns are independent evidence flags. `Y` means the condition has
evidence for the USA player assets; `N` means that evidence is absent. `Named`
can be supplied by the companion even when every ROM relationship is unknown.

| Companion label | Available | Compatible | Associated | Invoked | Named | Verified | USA evidence / limit |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Equipment pose | Y | ? | candidate | N | Y | N | `md0201m.bcfg` has `stand_cm`; no selection or pose capture for this record. |
| Stand | Y | Y (pd and pc preview rigs) | Y | Y | Y | Y (viewer sample) | BCFG `stand`; selected in runtime trace; Stage 2 accepts and previews it on both player rigs. Game-pose identity remains unverified. |
| Walk | Y | Y (pc preview rig) | Y (queued field motion pack) | N | Y | Y (viewer sample) | `mp0201ne.chr` has BCFG `walk` + `walk.nsbca`; field selection call not captured. |
| Run | Y | Y (pc preview rig) | Y (`mp0201n.chr`) | Y | Y | Y (viewer sample) | BCFG `run` + `run.nsbca`; runtime selection was traced twice. |
| Attack | Y | Y (pc preview rig) | candidate | N | Y | Y (viewer sample) | USA `mp0201be.chr` has `attack1a.nsbca` and BCFG; the real Stage 2 viewer receipt rendered and inspected the 19-frame, 14-track lunge on `chara_pc`. This verifies the clip on the preview rig and its visual action label, not gameplay invocation. `mp0201.bact` also names `attack1a`; no battle invocation was traced. |
| Cast | Y | ? | candidate | N | Y | N | `mp0201bm.chr` BCFG says `magic`; candidate mapping to companion Cast. |
| Defend | Y | ? | candidate | N | Y | N | `mp0201b.chr` BCFG says `guard`; candidate mapping to companion Defend. |
| Use item | Y | ? | candidate | N | Y | N | `mp0201bi.chr` BCFG says `item`; candidate mapping to companion Use an item. |
| Hurt / take damage | Y | ? | candidate | N | Y | N | `mp0201b.chr` BCFG says `damage`; candidate mapping to companion Hurt. |
| Dodge | Y | ? | candidate | N | Y | N | `mp0201b.chr` BCFG says `slip` and `sidestep`; exact companion Dodge crosswalk is candidate. |
| Die | Y | ? | candidate | N | Y | N | `mp0201b.chr` BCFG says `death`; candidate mapping to companion Die. |
| Dance | Y | ? | candidate | N | Y | N | `mp0201b.chr` BCFG says `dance`; no runtime invocation or pose receipt. |
| Climb | Y | ? | candidate | N | Y | N | `mp0201ne.chr` BCFG has `hasigo_in`, `hasigo_loop`, `hasigo_out`; candidate mapping to ladder climb. |
| Harvest | Y | ? | candidate | N | ? | N | `mp0201ne.chr` has `hirou` (pick up/obtain); it is not promoted as Harvest. |
| Open chest | Y | ? | candidate | N | ? | N | `mp0201ne.chr` has `takara` (treasure); it is not promoted as Open chest. |
| Battle intro | Y | ? | candidate | N | ? | N | `mp0201s.chr` BCFG says `start`; exact battle-intro meaning is not established. |

Companion names counted: 16/16. A USA BCFG/NSBCA member with a plausible
resource name exists for 16/16, but this is availability only. Compatible:
4/16 (stand, walk, run, attack) in the Stage 2 preview. Associated: 3/16 supported
(stand, walk, run) plus 1/16 candidate (attack via BACT), for 4/16 with an
association claim at some confidence. Invoked: 2/16 (stand, run). Named:
13/16, with Harvest, Open chest and Battle intro unknown. Independently
viewer-validated: 4/16 (stand, walk, run, attack); viewer playback does not promote
the game-event invocation flag. This is a bounded player motion-pack inventory,
not proof that every action is used by gameplay or that every clip targets both
player rig forms.

## Representative ROM regression sample

`tests/characters/Invoke-CharacterAssemblyRomRegression.ps1` reads the exact
YDQE ROM read-only, verifies archive hashes, decodes the two character GPC2
archives and nested motion-pack NARCs, and checks 12 explicit resource
configurations, not 12 identified characters. The set includes both rig forms, head/face/hair, weapon, shield,
helmet, torso, legwear and texture-only glove/footwear samples plus the traced
cold-start party batch. It separately validates Strength ring's `c000` key and
absence of player-rig model/texture members. The cold-start batch is not
identified as a named story character; the required named story sample remains
a blocker rather than an invented identity.

Machine-readable rows: `data/character-assembly-index.json`. The test emits its
receipt under the system temp directory; no ROM member or image is written into
the repository.

## Phase 3 boundary and remaining gaps

- Decode and test the appearance-to-equipment slot table against the item graphic
  records, then tie that result to one-step runtime draw traces.
- Capture the shield and helmet attachment bones and one accessory with a
  controlled visible and non-visible comparison.
- Establish actual body-type/gender semantics and one named story character from
  USA data/runtime evidence; `chara_pd` and `chara_pc` are rig labels only.
- Crosswalk the companion's 16+ names to USA BCFG/resource/script rows and
  independently sample each claimed compatible animation.
- Consolidate the older staged evidence receipts after their assertions are
  checked against the same ROM. No shared contract was changed in this phase.

## Follow-up gap closure

- **Named story character:** the USA ROM has a Hero-role animation set: `chara_mp.gp2!mp0200n.chr`, `mp0200b.chr` (containing `mp0200.bact`), and `mp0200be.chr` (with `attack1a.nsbca`). The ROM test now decodes and checks those members. This establishes a role-labelled motion set, not a fixed proper name or a complete assembled character. No USA preset/story record currently joins a character name to exact `chara_pc`/`chara_pd` body, face, hair, and equipment members. A decoded preset or runtime trace with both identity and member list is missing.
- **Body types:** **Unknown.** USA evidence distinguishes the 21-node standing/menu `chara_pd` rig from the 14-node field `chara_pc` rig. `md0200m`/`md0200w` animation variants and male/female equipment eligibility establish gender-coded data elsewhere, but do not map either rig form to a body type or gender.
- **Shield and helmet attachment:** **Unknown for both named bones.** USA ARM9 and decomp evidence shows `func_ov017_021917f0` attaches objects to selected bones; the ARM9 has named slots `head`, `waist`, `chest`, `arm1L`, `arm1R`, `leg1L`, and `leg1R`. `wpnpos.bin` supplies weapon-kind placements, and shield placements are absent. Existing shield evidence joins `p_s009.nsbmd` to runtime object 29, not to its parent model or bone. Helmet evidence joins `p_h030b.nsbmd`, `p_h030a.nsbtx`, and `p_m193.nsbmd` to objects 21/22/27; it does not prove `head` attachment, and draw-local names conflict with load-kind indices. To prove either attachment, capture a hash-bound base model and equipment load, join the runtime context to its named bone query and attachment call, and repeat a one-item-only change while recording the resolved matrix and parent bone.
- **Companion sandbox retry:** the page returned HTTP 200, but only a 1,448-byte client-rendered shell. The interactive catalog remained unavailable; the catalog API returned HTTP 401. The already recovered bundle labels remain UI labels only and no live catalog data is claimed.

The machine-readable index records the Hero-role motion set as `verified-motion-set-only`, the body-type result as unknown, and shield/helmet bones as unknown. The focused USA ROM regression passes with 15 resource configurations across both rig forms; this count is configurations, not identified characters.
## USA static preset and source review

The static ROM check now closes the named-character record link. FAT `1493` is `data/data/bin/presetdt.gp2` (archive SHA-256 `ce9ccd72c6685f383634f19165b9f8bbff9ec92fa2d6018608870e142047dcac`); member `presetdt_en.bin` has SHA-256 `2ceaeace2ea1d364c3250f62016be228782f60c75cfc3a4d757d23a4bfc9de75`. Its tagged table has 12 `0x6a` character rows. The USA row at index 9 names Erinn and carries gender value 1, arms 14622, torso/armour 13622, no legwear, face 9031, hair 9011, no gloves, footwear 17140, headgear 12432, no weapon, shield, or accessory. The USA regression now reads this table directly from the pinned ROM, asserts the row values and hashes, and checks the member mappings below.

| Preset value | Character member mapping | Status |
| --- | --- | --- |
| arms 14622 | `p_a622.nsbtx`; `d_a622.nsbmd` | USA member presence verified |
| torso 13622 | `p_b622.nsbmd`; `d_b622.nsbmd` | USA member presence verified |
| face 9031 | `p_f011.nsbmd`; `d_f011.nsbmd` | USA member presence verified |
| hair 9011 + headgear 12432 | style 11 with variant `c`: `p_h110c.nsbmd`; `d_h110c.nsbmd` | USA members verified; variant rule corroborated by DQ9Recompiled `HairLetter` |
| footwear 17140 | `p_r140.nsbtx`; `d_r140.nsbmd` | USA member presence verified |
| headgear 12432 | `p_m432.nsbmd`; `d_m432.nsbmd` | USA member presence verified |
| legwear, gloves, weapon, shield, accessory | preset values are `-1` | explicitly none in this preset |

The preset records the named character and selected appearance/equipment IDs; it does not encode archive prefixes as gender. The field/walking `chara_pc` members are the `p_` variants and the standing/equipment `chara_pd` members are the `d_` variants. Those are two rig-use contexts, not male/female body types. The player rig samples establish 14 native nodes for the field form and 21 for standing/equipment form. The exact node list of each Erinn-specific body model was not independently decoded in this regression.

### Character creation data boundary

USA-targeted Overlay 9 code identifies gender, body, hair, hair colour, face, eyes and skin as creation-state fields. Its body choice table is at virtual address `0x0218AA70` in USA Overlay 9 (load address `0x021842A0`, ROM offset `0x0218AC98`, table ROM offset `0x02191468`). The table has ten rows, each two signed 16-bit fields: width and height. The USA ROM regression reads and checks the table bytes directly.

| Gender selector | Choice index | Width (s16) | Height (s16) |
| ---: | ---: | ---: | ---: |
| 0 | 0 | 3340 | 4879 |
| 0 | 1 | 6679 | 6938 |
| 0 | 2 | 8734 | 9253 |
| 0 | 3 | 8739 | 4890 |
| 0 | 4 | 3855 | 4112 |
| 1 | 0 | 4625 | 4883 |
| 1 | 1 | 4883 | 5395 |
| 1 | 2 | 7963 | 6429 |
| 1 | 3 | 7193 | 8991 |
| 1 | 4 | 8996 | 8481 |

The Overlay 9 editor stores the gender selector in `cc+0xDA3` and the per-gender body choice in `cc+0xDA4+g`; the choice index ranges 0–4. When an existing character is loaded into the editor, the initializer reads its signed width/height at `character+0x488+0x18/+0x1A`, compares each of the five rows for that gender using `abs(rowWidth-width)+abs(rowHeight-height)`, and saves the closest row index. Face and hair selectors are stored at `cc+0xDA6+g` and `cc+0xDAC+g`; their model IDs are converted through the lookup function `func_ov009_02188b14` to appearance model slots 2 and 3. The source table for those face/hair maps was not separately decoded.

This table proves the two gender selectors and five size choices per selector. It does not map either selector or size choice to `chara_pc` or `chara_pd`; those prefixes remain field/walking versus standing/equipment rig forms. The separate `GetBodySize` reference to `data_020e6d98` concerns generated-character dimensions and is not the Overlay 9 choice table above. `bin/charapreset.bin` is present in the USA data (13,072 bytes, SHA-256 `401b398049a27a14b20a20b12a8f466f2e030bfd0b0b4b6fdef8b4d975ae67ee`), but its 30 opcodes are not interpreted as a rig mapping.

Static result: gender/body/face/hair are creation inputs, and a body-size lookup exists, but the USA choice-table rows and their mapping to the two model-set prefixes are unproven. `chara_pc` and `chara_pd` remain rig-use contexts; mapping either to one of the game's body or gender choices remains **Unknown**. No missing field is inferred from Erinn's preset gender value.

### Static attachment source audit

| Source | What it adds | Boundary |
| --- | --- | --- |
| [ZevyaDev/dqix-decomp](https://github.com/ZevyaDev/dqix-decomp) and [DQIX/dqix-decomp](https://github.com/DQIX/dqix-decomp) | Generic `Object3D`/`Model3D` sources provide named-bone lookup and numeric matrix attachment mechanics; USA overlay symbol/configuration files are present. | Their public source trees do not contain the target Overlay 17 equipment attach/load functions or a decoded shield/headgear-to-bone table. |
| [DQ9Recompiled](https://github.com/birabittoh/DQ9Recompiled/tree/main/src/hooks) | `appearance_edit.cpp` identifies gender, five body width/height choices per gender, face/hair choice maps and the appearance record fields. `detailed_parts.h` maps the worn slots to torso/legs/face/hair/hands/feet/head/weapon/shield, derives `d_m` headgear and `d_h` hair members, and gives the shield root offset comment “from the arm to weaponL.” `outfit_figures.cpp` gives the part reload order and `figure_model.h` remaps named skeleton joints. | This is corroborating recompiled implementation, not the missing original USA item-load caller. Its `weaponL` shield placement is a candidate for the original attachment path. The headgear slot is identified as `kHead`, but its original parent bone call is not shown. |
| [Dragon-Quest-IX-Modern](https://github.com/recompsmith/Dragon-Quest-IX-Modern) | Checked its hook list and USA symbol/config paths. | No equipment slot-to-bone implementation or preset parser was present in the inspected tree. |
| [dqix-enhanced](https://github.com/sackchief/dqix-enhanced) | Checked its presets/equipment documentation and code tree. | It contains UI presets and cheats, not the original character part loader or bone mapping. |

The USA load loop's numeric task order is `[0,19,20,21,22,23,25,27,28,29]`; the static draw locals name several of those objects, but the prior reconciliation records name/path conflicts. The USA `wpnpos.bin` is 832 bytes and has 12 weapon-kind entries with two placements each; the seven name-resolved slots are `head`, `waist`, `chest`, `arm1L`, `arm1R`, `leg1L`, and `leg1R`. This path is weapon placement only. It does not supply shield or helmet rows.

### Emulator trace feasibility

Read-only inventory found melonDS 1.1 at `C:\Users\johnn\Desktop\melonDS-1.1-windows-x86_64\melonDS.exe` and two DeSmuME DQIX state-slot files (`.ds1`, 2,564,798 bytes; `.ds2`, 2,636,828 bytes). No DeSmuME executable was found in the checked install locations. The upstream melonDS 1.1 source has no Lua scripting interface; its Qt frontend CLI accepts ROM, boot and fullscreen options, and the tree contains GDB-stub code but no integrated scripted memory-hook interface for this installed frontend. ROM/state compatibility was not tested. No emulator was launched because the available setup does not provide the required no-window scripted trace path.

**Still unproven in original USA code:** for the shield, `func_ov017_0218eafc`/the corresponding load-to-draw path does not yet join `p_s009.nsbmd` (runtime object 29) to a named parent bone. The recompilation's `weaponL` offset is not that join; `func_ov017_021917f0` plus `wpnpos.bin` resolves weapon placements only. For headgear, the same Overlay 17 parent-bone join from headgear model/object 27 to `head` is missing. The Overlay 9 numeric `EquipmentMapping` at `0x0218AAC8` has seven key/destination pairs but no semantic slot names. The runtime evidence needed for promotion is a hash-bound base model and equipment load, the exact parent Object3D/model context, the named bone lookup and attachment call, and one repeated change of only that item recording the resolved matrix. No emulator run was started: the repository has an old trace, but no deterministic scripted save state and no no-interaction trace harness for this case. Such a capture would need a prepared save state, a scripted emulator compatible with the existing hooks, and scripted item-state changes; it must not depend on manual play or Jay's screen.
