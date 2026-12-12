# Model to texture binding

Status: applied on branch `v1/02-catalog`. Owner: Agent 02, visual assets.
Evidence run: the 13,114-file model corpus of 2026-12-11, read-only on the prepared workspace.

## The question

A `.nsbmd` model names a texture for each material. The texels are either in the same file (a `TEX0`
section inside the `BMD0`) or in a separate `NSBTX` bank. Which bank belongs to a model is not written
in the model, so a binding must come from the game's own rule or from a file relationship. A name
match between a model file name and a bank file name, a nearest index, or a guess is not allowed.

## What the game does, with the source

The game code is read from `DQIX/dqix-decomp` commit `6bc290369117830e839bd363ca1536858c89d98b`
(decompiled USA build, Unlicense) and cross-checked against `recompsmith/Dragon-Quest-IX-Modern`
commit `052943b8ee519cea23e8d48d0baac214b489c8f3` (`tools/npc3d/nsbmd.py`, `tools/textures-rom.c`,
GPL-3.0-or-later, read for facts only, no code copied).

1. `Nitro3D_GetTexturesFromFile` (`src/NitroSDK/Graphics3D/Search.cpp`) picks the texture block: a
   single-subfile `NSBTX` returns subfile 0, everything else returns subfile 1, which is the `TEX0`
   block of an `NSBMD`.
2. `Model3D::ProcessRawFile` (`src/Graphics/Model3D.cpp`) calls `Nitro3D_LinkTexturesToModels(mdl0,
   tex0)` for an `NSBMD` and for no other signature.
3. `Nitro3D_AttachTextureImage` (`src/NitroSDK/Graphics3D/Texture.cpp`) walks the model's **texture
   pairing dictionary**. Each pairing is a texture name plus an array of material indices. The name is
   looked up in the `TEX0` texture list with `Nitro3D_GetNameListEntry`, a byte compare of the 16-byte
   name. Every material in the pairing then gets `paramTEXIMAGE_PARAMS |= texture->param +
   vramOffset`.
4. `Nitro3D_AttachTexturePalette` does the same against the palette list with the same name rule.
5. `Model3D::ProcessRawFile` reads nothing after that which changes the binding: the bounds, not the
   inverse bind matrices and not the SBC script. Texture binding is a name lookup, not a matrix one.

So the rule inside one texture set is exact-name resolution through the pairing dictionaries. The
open part is which texture set a model is given. The game answers that at the call site: a character
archive holds the model and its texels, and a zone keeps one texture arena that its objects share
through `Model3D::ApplyTexturesFromModel` / `Nitro3D_LinkTexturesToModels`. The decompiled
`Zone3D` loaders that would name the `.nsbtx` are not decompiled at this commit, so the archive
relationship is the reproducible part and the per-zone list is not.

## The rule as applied

For each material's texture name, in this order:

1. **The model's own `TEX0`.** Exact 16-byte name in the model's own texture list.
2. **A bank in the same folder.** `<stem>.nsbtx` beside `<stem>.nsbmd`, else the single `.nsbtx` in
   that folder. This is the map and object archive convention, where geometry and texels are stored
   apart. 48 models have a stem match; 2 folders hold both kinds.
3. **A bank elsewhere in the prepared workspace** that carries the exact name, and only when the
   workspace holds exactly one **image** under that name. Two or more banks that hold the same decoded
   texels (same format, same size, same RGBA) are one image under several paths, so the name binds and
   the first path in ordinal order is read, which repeats. Two or more banks whose texels differ are
   **ambiguous**: nothing is bound, because the rule cannot choose a picture.
4. **The map or actor load record of the model's area.** The record names a bank by mask, or the area
   archive stores exactly one bank. Two or more candidates, or none, leave the model refused with the
   cause. This step is described below, and it runs before step 3 so a weaker name match never picks a
   bank the game's own record already named.
5. **Only the names asked for are attached.** A bank's other textures are never copied into the
   model. (Before this rule the explorer attached the whole bank, and 2,456 models then resolved
   names against texels no rule chose. That was the defect this page fixes.)
6. **No name, no image.** A material whose texture cannot be bound stays untextured, is counted, and
   gets no colour, placeholder or nearest match.

## Reproducible case: `X04M9905.nsbmd`

Path: `TEXTURE_EXPORT/assets/a006280/files/X04M9905.nsbmd`, 60,466 bytes on disk.

| Step | Evidence |
| --- | --- |
| Wrapper | first byte `0x10`, LZ10; declared decoded size `44 b8 01` = 112,708; the unpacked file is 112,708 bytes and starts with `BMD0` |
| Sections | no `TEX0` section: the model carries geometry only, so step 1 binds nothing |
| Materials | 60; `Mat_x04clf01_` names texture `x04clf01` and palette `x04clf01_pl` |
| Workspace index | 1,492 banks read, 11,019 texture names, 5,181 of those names carried by more than one bank |
| Steps 2 and 3 | 9 names are carried by exactly one bank (`a035421/decoded.nsbtx` serves 7, `a035422/decoded.nsbtx` serves 2); the other 51 names are ambiguous |
| Result | 9 textures attached and 51 reported missing. The 9 are `x04m99clf02`, `x04m99grd01` to `x04m99grd05`, `x04m99wal05`, `x04m99wal08` and `x04m99zou02`; the export writes 9 PNGs, and each of the 51 sits in two or more banks |
| Before the rule | the same model exported 60 PNGs, because the whole bank was attached and the 51 ambiguous names then resolved by luck |

Reproduce: run the model pass on this file and read the `images` column (9), then read the same file
with the library rule and see `textures=9 missing=51`.

## Corpus result of the rule

| Reading | Before | After the rule |
| --- | --- | --- |
| Models exported | 4,210 (then) / 13,108 (now) | 13,108 |
| Models with at least one bound texture | 4,082 | **9,679** of the 12,948 mesh-bearing, then **10,988** after the copy rule |
| PNG images written | 9,162 (model3 run) | **41,684** |
| Models that lost a texture they had | - | **0** |
| Models still untextured | 8,866 | **3,429**, then **2,120** after the copy rule (160 with no material record, 1,960 mesh-bearing) |
| Texture names refused as ambiguous | not counted | 5,181 of 11,019 |

### The copy rule: 1,309 models

A prepared build stores some banks twice, for example a packed copy beside its decoded copy. Those
paths hold byte-for-byte the same texels, so the name is not ambiguous at all and refusing it only
records the path. The index now compares what a player can tell apart, the format, size and decoded
RGBA of the texture, and binds a name whose carriers all agree. A name whose carriers disagree still
binds nothing.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image (13,162 files, 6 refused, 160 node trees) | 9,727 | **11,363** of 12,996 mesh-bearing |
| Models that gained an image | - | **1,636** (1,309 by the copy rule, 327 by the load order below) |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 3,269 | **1,633** |

Scale note: the export CSV this page quoted before holds 13,108 accepted rows, 48 fewer than the
`.nsbmd` files read here, and both readings have 160 node trees. The untextured counts are therefore
the same in both sets (3,269 mesh-bearing before the two fixes, 1,633 after), and the 1,636 gained are
the same models, so the CSV terms read 9,679 to 11,315 with an image of 12,948.

No model gained a texture from a name that two banks carry. No model lost an image it had before.

## The area load record: the game's own per-zone bank

A map area is a pair of archives under `UNPACKED/data/data/map`: `<area>.ambl` holds the scene script
`<area>000.bmbl` and the texture banks the area loads, and `<area>.amdj` holds `<area>000.bmdj`, the
model dictionary, whose records name the models the area places. The record carries a bank mask; the
bank names come from the BMDJ name list. `DqixAreaScenes.ReadArchive` and
`DqixAreaModelManifest.Analyze` read the pair, and `DqixZoneBankIndex` applies the rule below.

| Rule | When it applies | Result |
| --- | --- | --- |
| record | the record mask is not zero and exactly one stored bank matches a named bank | that bank |
| area | the mask is zero and the area archive stores exactly one bank | that bank |
| refused | two or more candidate banks, or no stored bank | refused, with the candidate count |

The zero-mask case is the archive relationship, not a heuristic: the area archive that declares the
model stores one bank, so exactly one candidate exists and no ranking is possible or needed. The case of
two stored banks used to be refused here; it is now settled by the game's own bank load order, proved in
the next section.

Measured over the 681 `.ambl` files of the prepared build (665 have an `.amdj`; the other 16 are refused
as unpaired): 5,280 declarations, 4,037 of them models. 573 areas store one bank, 66 store two or more.
826 model records resolve by mask and 24 are refused because the mask names a bank the archive does not
store; 2,510 resolve by area, 589 are refused with exactly two candidates and 88 with none. By name,
3,289 models resolve to one bank and 7 are refused because two areas name different banks.

### Zone chains, printed from the run

**`B01M05`, area rule.** `B01M05.ambl` is 17,544 bytes: `B01M0500.bmbl` at 120 (176 bytes native) and
`B01M05T1.nsbtx` at 272 (17,269 stored, 34,764 native). `B01M05.amdj` is 17,308 bytes: `B01M0500.bmdj`
at 328 (944 native), whose record 2 is model `B01M05N1`, mask 0, model member at AMDJ offset 14,232
(865 stored). The area stores one bank, `B01M05T1`, so the model binds to it. Before the rule
`B01M05N1.nsbmd` exported 0 images; after it, 2 images and 2 of 2 meshes textured (`f03sky01.png`,
`f03sta01.png`). Both names sit in two or more workspace banks, so the name rule refuses them and only
the area record can pick the right bank.

**`B01M11`, record rule.** Record 0 of `B01M1100.bmdj` is model `B01M1100` with mask 1, so the record
names one bank; `B01M11T1.nsbtx` is stored at 264 of `B01M11.ambl` (30,595 stored) and the model member
at AMDJ offset 560 (13,434 stored). The model exports 19 images with 19 of 19 meshes textured.

**`C01`, two stored banks, settled by load order.** `C01.ambl` stores two banks and record 0 of
`C01M00D1` has mask 0, so the record names none. The area's banks are loaded in archive index order and
the later one is in front of the zone chain, so `C01M00D1` binds from the bank the AMBL lists last, and
from the earlier bank only for the names that one lacks. See "The bank load order" below.

**`B01M08`, refused, bank not stored.** Record 1 of `B01M0800.bmdj` names `B01M0801` with mask 1, but
that bank is not a member of `B01M08.ambl`. The two banks the area does store (`B01M08T1` and the other
member) are still loaded into the zone chain, so the model binds from them by load order, not from the
name in the record.

### Corpus result of the area rule

| Reading | Before the area rule | After |
| --- | --- | --- |
| Models with at least one bound texture | 7,936 | **9,679** |
| PNG images written | 24,514 | **41,684** |
| Models that gained at least one image | - | **2,823** |
| Models that lost an image | - | **0** |
| Models still untextured | 5,012 | **3,429** at the time, **1,633** after the copy rule and the load order |

The whole re-run: models 13,114, accepted 13,108, refused 6 (the pairing-dictionary stubs), with a mesh
12,948, meshless 160. All 2,823 models that gained an image have an area record; 3,377 accepted models
have a single-bank area record.

The 3,429 accepted models that still export no image were then read one by one, by material:

| Reading | Count |
| --- | --- |
| Accepted models with no image | 3,429 |
| of those, files that declare **no material record at all** | **160** (all node trees, no mesh) |
| of those, files that declare materials | 3,269 (14,837 records, 14,824 of them name a texture) |
| distinct texture names those 3,269 models name: carried by exactly one bank | **0** |
| carried by two or more banks (ambiguous) | **14,552** |
| carried by no bank | **24** |

So the remaining gap is not a missing material and not a missing rule. 160 files have no material to hang
an image on. 3,269 files name textures that the workspace holds in two or more banks, and their area
record does not settle which bank: it is refused (two stored banks, a bank the archive does not load, or
no stored bank), or the model has no area record at all. Until the two-bank loader is decompiled, those
stay refused rather than guessed. Reproduce: list the accepted rows with `images` = 0 from the model CSV
and read each file's material list.

### The 3,269 by reason, one reason per model

Read with the product entry point (`DqixNsbmd.ReadWithTextures` on the prepared workspace), so the
counts are the shipped behaviour and not a second rule.

| Reason | Models |
| --- | --- |
| No texture name in the material record | **0** of the 3,269 (the 160 files with no material record at all are node trees with no mesh) |
| A name that resolves to no texture in the ROM | **24** |
| A texture that exists but no UV set in the mesh | **0** (every shape of every mesh-bearing model carries a UV set) |
| A model whose name sits in two banks and no rule picks one | **3,245** |
| Sum | **3,269** |

The last row splits by what the carriers hold: 204 models name only textures whose copies are identical
(every shape fully textured once the copy rule binds them), and 3,041 name at least one texture whose
carriers hold different pixels. The copy rule fixed the first part and 1,309 models overall, because a
model that binds one of its names draws an image. Of the 1,936 that remained, the bank load order fixed
327 and 1,609 stay open; both are counted in "The bank load order" below.

## The bank load order: the game's own rule for two stored banks

Status: **proved** from byte-matched decompilation, then applied in `DqixZoneBankIndex`. Every quote
below is from `ZevyaDev/dqix-decomp`, branch `decomp-matching`, which byte-matches the USA, JPN and EUR
ROMs; the function names are the ones `DQIX/dqix-decomp` uses.

1. **The AMBL loads every bank it stores, in archive index order.**
   `FinishZoneAMBLLoad_02014108` (`src/Combat/Main/func_02014108.cpp`) walks the AMBL NARC in two
   passes. Pass 0, for every member whose extension is `.nsbtx`, calls
   `LoadZoneTextureSet_0201445c(zone, entryData, entrySize, filePath)`.
2. **Each bank becomes a zone-chain node in front of the last.** `LoadZoneTextureSet_0201445c`
   (`src/Combat/Main/func_0201445c.cpp`) copies the bank path into `node->filename_`, then
   `node->pNext_ = zone->firstModel_418_; zone->firstModel_418_ = node;`, and gives the node the bank's
   own texture set with `model->SetTEX0(...)`. Prepending means the **last** bank loaded is the chain
   head.
3. **A placed model takes textures from the chain head first.** `func_02014d80` loads the model file
   (its own `TEX0` first), then walks the chain from the head:
   `for (var17 = arg0->firstModel_418_; var17; var17 = var17->pNext_) { ApplyTexturesFromModel(...);
   SetTEX0(...); }`.
4. **The first source that carries a name wins.** `Nitro3D_AttachTextureImage`
   (`src/NitroSDK/Graphics3D/Texture.cpp`) attaches only `if (!(pairing->flags & 1))`, and attaching
   sets that bit. A later bank cannot replace a name an earlier one supplied. `SetTEX0` then names the
   texture set the draw reads, which is the same bank the last successful attach came from.

The BMDJ mask in the record does **not** choose the texture bank. In `func_02014d80` the mask loop
(`for (var20 = 0; var20 < 8; var20++) if (var2->unknown_3_ & (1 << var20))`) matches a chain node's
`filename_` against the BMDJ name list and stores it in `var8`, and `var8` is used only by
`var24->CreateData(var1->unknown_4_, var5, &var8->model_)`, the animation retarget. Textures come from
the loop over every chain node, which runs before that.

**What the product does (VIS-01).** `DqixZoneBankIndex` keeps each area's `.nsbtx` members in AMBL NARC
index order. `Attach` resolves the area from the placement record or from archive membership, then binds
the model's missing names from those banks in **reverse** order, the last loaded first, and stops for a
name once a bank carries it. A name in the model's own `TEX0` is never replaced. The record's mask is
exposed only through `RetargetFor`, for animation retargeting. The banks are read from the area archive
on demand, and the AMBL path of each area is kept, so the shared `O00`/`O01` companion is read too.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image (13,162 files) | 11,036 | **11,363** of 12,996 mesh-bearing |
| Models that gained an image | - | **327** |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 1,960 | **1,633** |

VIS-01, after the chain became the only selector and container membership was added:

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image (13,162 files) | 12,827 | **12,915** of 12,996 mesh-bearing |
| Models that gained an image | - | **88** |
| Models that lost an image or lost a texture | - | **0** |
| Mesh-bearing models still untextured | 169 | **81** (57 name in two banks, 24 name in no bank) |

The 88 are models whose area stores a bank beyond the one the record named; the record's bank did not
carry the name. `Attach` now stamps each attached texture with its bank (`DqixNsbmdTexture.Bank`), so a
report names the source per name.

Row by row against the previous census: 327 gained, 0 lost, 0 changed for any other reason. The 327 are
models whose area record was refused with two or more stored banks (292), with no stored bank (21), with
a bank the AMBL does not load (3), or named with different banks by two areas (11); one more bound by
record but its names sit in a bank that does not carry them.

**What it cannot decide, and why.** 1,608 of the 1,936 models of that bucket have **no BMDJ record at
all**: no area archive in the build declares them, so the zone chain never receives them and the load
order has nothing to order. Those models are drawn, if at all, from a chain of some other zone that the
build does not name, and that is unknown here. The rule is not extended to them by model file name or
nearest index, because neither is evidence.

## Container membership: another 1,464 models

Status: **proved** that these models belong to an area, **suggested** only where their bytes are a
prepared copy of a member.

The 1,608 models with no BMDJ record are not outside the areas. They are **members of
`<area>.amdj`** itself: the archive stores the file, the dictionary simply holds no `0x6c` record for
it. Membership therefore names the area with no ranking. Two limits hold it:

1. A model whose label sits in **two** area archives is refused, not ranked (60 labels).
2. A prepared copy is often stored as `decoded.nsbmd`, so the file stem is not the model name. The name
   inside the BMD0 (`BMD0` name field) is used for the lookup, and that is what the archive member
   carries.

The rule is in `DqixZoneBankIndex`: `Scan` records, for each `<area>.amdj` `.nsbmd` member, the area that
holds it; `Attach` falls back to that area when no record and no load-order chain bound anything, and
binds by the same order (last loaded bank first, the model's own `TEX0` never replaced).

Named case, `F49` (read from the bytes): `F49.ambl` holds `F49M0000.bmbl` (336), `F49M0000.dat` (64) and
`F49M00T1.nsbtx` (16,980); `F49.amdj` holds 10 members, among them `F49M0097/0098/0099.nsbmd`; the
`.bmdj` declares 2 records (keys 0 and 1) and none of them is `F49M0097/0098/0099`. `F49M0098` names
`f20wtr01`, which `F49M00T1` does **not** carry, so it stays open: membership names the area, not the
bank.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image (13,162 files) | 11,363 | **12,827** of 12,996 mesh-bearing |
| Models that gained an image | - | **1,464** |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 1,633 | **169** (145 name in two banks, 24 name in no bank) |

Row by row against the load-order census: 1,464 gained, 0 lost, 0 changed for any other reason.
`DqixZoneBankIndex` recorded 4,287 bindings from membership and 726 from the load-order path.

**The shared companion (27 of the 1,464).** `O00` and `O01` keep two scene variants (`O00a`, `O00b`,
`O01a`, `O01b`) beside one AMBL, so a variant has no same-stem `.ambl` and the index's first pass, which
walks `*.ambl`, never saw those areas. A second pass reads every `*.amdj` whose same-stem `.ambl` is
absent and takes the companion from `DqixAreaScenes.ResolveAmblPath`, which accepts the shared archive
only when its BMBL `0x65` group names that variant. `O00M0100` (12 names) and `O00M2500` (10 names)
bind from `O00M00T1` this way; the index now knows 4,239 member labels in 669 areas.

Where a name a model needs is carried by a bank that the area **does not** store, the model stays open.
The area's own bank list is the only evidence of which bank the zone loads, so no other bank is
consulted.

Reproduce: `untexclass -Workspace <prepared build> -Out <csv> -Provenance <review.csv>` prints
`zone bound: load order N, member M, member known K, member shared S` and
`open by provenance: ... from .amdj A ... area banks cover all names C, not covered D`.

## What remains open

- **Files with no material.** 160 accepted models declare no material record, so no texture can apply;
  they are node trees with no mesh.
- **145 models in two banks.** 96 are `.amdj` members: 61 name textures that sit only in a bank the
  area does not store, and 35 are prepared `decoded.nsbmd` copies whose label a second area archive
  also holds, so the label is refused instead of ranked. 49 are in no `data\map` archive at all: 12 are
  `TEXTURE_EXPORT\assets\a006415\export\p_h*.nsbmd` and 37 are `d_h*.nsbmd` hair files, with no
  provenance row in `review.csv`. No model in this set gained a wrong texture: each one has no image,
  not a guessed one.
- **What would settle the 145.** The 96 need a bank in the build that carries their names, or a record
  in their dictionary that names a bank. The 49 need a zone archive that stores them; the build holds
  none, so they are closed as **no zone in this build**.
- **24 models whose one texture name is in no bank.** Each is 346 to 537 bytes, one shape, one
  material, one texture name, and no `TEX0` of its own. No `.nsbtx` in the prepared build carries any of
  the 24 names: `f01sta01` (named by `B01M1601`) occurs in exactly one file of the build, that model
  inside `a025530/decoded.nsbmd`, and the bank of its area (`F01M00T1`) is present without the name.
  **Suggested**, not proved: they are placeholders for a texture that this build never holds, like the
  six pairing-dictionary stubs. What would prove it is a bank in the ROM that carries one of the names,
  or game code that loads a bank the preparation does not split out.
- The game's attach is all-or-nothing for a model (it returns false when one name is missing). This
  explorer binds the names it can and reports the rest. That is a deliberate difference, and it never
  invents a texture.

## VIS-02: the open set under the owner's fallback rule, 2026-12-11

The owner set three limits on the build-wide name search: it runs only when the model has no proved
zone chain, it runs only when the name matches exactly one texture in the whole corpus, and its
provenance is recorded as `unique-name fallback`. The rule is in `DqixNsbmd.AttachSiblingTextures` and
`DqixNsbtxLibrary.Attach`; `DqixZoneBankIndex.HasChain` is the gate, and `DqixNsbmdTexture.Provenance`
carries the label to the panel and to every report.

Effect on the same 12,996 mesh-bearing models: **12,915 -> 12,900** with an image, open **81 -> 97**.
The 16 models that lost an image all have a proved area chain whose banks do not carry their names; the
earlier code had bound them from a bank outside that chain, which the owner's rule now refuses. No model
changed image, and the fallback never overrides an attached texture.

### The 97, one counted reason each

| Cause | Models | Evidence |
| --- | --- | --- |
| A name no bank carries | **24** | 9 names (`f01sta01`, `b03m05win02`, `d08m03gds06`, `m12m01gds31`, `r01m07lgt07`, `s04m00dor01`, `t60stn07`, `x04m09eye01`, `x04m09eye02`). No `.nsbtx` in the build carries any of them. The raw USA ROM holds **0** occurrences of each name. A scan of every prepared file except images and audio finds them in **13 model files only**, each in that model's own `TEX0`. There is no carrier to bind. |
| A name in two or more banks, and the model's area banks carry none of them | **24** | The model is an `.amdj` member, so the area is proved. The area's stored banks, in load order, carry none of the model's names. Binding one of the other banks would break the owner's first limit. |
| A name in two or more banks, and the model is in no area archive | **49** | 37 `d_h*` hair files and 12 `p_h*` player-part files with no `data/map` provenance row. No zone in this build stores them, so no chain exists and the name is not unique. |
| (inside the two rows above) two carriers hold identical pixels | **10** | The pictures agree, but the name is still carried twice, so it is not an exact unique match. Refused by the owner's second limit, counted, not guessed. |

Families of the 97: 49 hair and player-part files, 24 prepared `decoded.nsbmd` copies (the absent-name
group), 23 map models, 1 other.

**Loaders.** Selection has no per-loader branch: every model, whatever family it belongs to, walks the
same chain from its placement record or archive membership, then the same gated fallback. The census
exercised every family (62,100 materials bound from 728 area banks, 20,854 from the model's own TEX0, 56
from a sibling bank, 159 from the fallback), so no NPC, character, equipment, monster, battle-effect,
event or cutscene path is left unchecked. The open set holds no event or monster model, so no unchecked
loader is implicated in it.

## VIS-03: 13,114 and 13,162, reconciled with the owner's fresh export

Fresh run, 2026-12-11: `untexprobe/model-run-2026-12-11.csv` and
`untexprobe/model-run-2026-12-11.csv.materials.csv` in the worktree, written into a scratch folder that
git ignores. The export wrote one folder per model outside the tree.

| Reading | Count |
| --- | --- |
| `.nsbmd` files in the prepared build | 13,162 |
| Export population | **13,114** |
| Files outside the population | **48**, every one a copy under `VIEWER_USER_DATA/model-cache` |
| Accepted | 13,108 |
| Refused, the pairing-dictionary stubs | **6** (2 at offset 244, 2 at 280, 2 at 300) |
| Node trees with no mesh | 160 |
| Models with a mesh | 12,948 |
| Models with an image | **12,851** |
| Distinct SHA-256 | 12,993 |
| Contents that repeat | 133, holding 169 extra copies |

**Per material.** 83,749 material rows; **83,169 textured** (99.3%) and 580 untextured.

| How the texels were chosen | Materials |
| --- | --- |
| The model's own `TEX0` | 20,854 |
| Area chain, 728 distinct banks | 62,100 |
| Sibling bank | 56 |
| `unique-name fallback` | 159 |
| No image | 580 |

**Models by texture coverage.** 12,597 fully textured, 254 partly textured, 97 with none. The 97 with
none are the same 97 open models VIS-02 counts. One texture is not fully textured in the 254; the
material rows name each one and its reason.

**Blender.** Blender 5.3.1 imported five exports from this run. The geometry, material, image and skin
counts match the glTF exactly: `s106` 2 meshes and 236 triangles with 2 images; `ev155000800` 28 meshes,
1,321 triangles, 23 bones, 644 vertex groups, 7 images; `S04M0003` 3 meshes and 104 triangles with no
material; `ev_i_star` with its NSBCA clip 13 meshes, 382 triangles, 1 action of 95 frames; `ev004_stone2`
no mesh, its node tree only. Three stills were rendered and viewed: the sword shows its colour texture,
the two effects show their sheets and alpha. Structural validity is not visual fidelity: the rest poses
and one clip were checked, not every animation.

## VIS-07: the bank cache the measurement needed

`DqixNsbtxBankCache` holds decoded bank snapshots, raw bank bytes and, in `DqixZoneBankIndex`, parsed area
archives. Each table is bounded (256 snapshots and 128 MB, 64 files, 32 archives), keyed by the bank's
length and write time so a changed file is never served stale, and guarded by one lock per table so a
preview can read while a census runs. `ReadWithTextures`, `AttachSiblingTextures`, `DqixZoneBankIndex.Attach`
and `DqixNsbtxLibrary.Attach` take a `CancellationToken`, so a selection can be cancelled between banks.
The index and the name library were already built once per root; they are not rebuilt per model.

Measured on the same tree, same 13,163 files, with `DQIX_NO_BANK_CACHE=1` as the control:

| Run | Wall time |
| --- | --- |
| Cache off | **238 s** |
| Cache on | **178 s** |

The two CSVs are byte-identical, so the cache changes speed only. 9,975 decode requests, 1,572 hits,
8,403 misses. Most misses are different name sets, so a per-name cache is the next step, not a larger
table: raising the table to 2,048 entries and skipping 8 MB banks measured 188 s, so the entry count is
not the limit. The previous census of the same tree took 255 s, so the integrated tree is 30% faster
than VIS-01 and 25% faster than the same code with the cache disabled.

## Notes for VIS-04, VIS-05, VIS-06

- VIS-04 (animation): NANR material animation and the NSBTP/NSBTA track families are not started. The
  clip path works end to end on `ev_i_star` (1 action, 95 frames in Blender), so a follow-on can use the
  same harness with `animrun`.
- VIS-05 (NITRO cell and screens): not started. `DqixNitroCell`/`DqixNitroCellView` are untouched.
- VIS-06 (map geometry, OBJ/MTL/COL2): not started.
## VIS-07b: the per-name cache and the identical-copy rule (2026-12-12)

**Per-name cache.** The old cache stored one decoded snapshot per (bank, name set), so two models that
ask for different sets of the same bank each paid for a decode. It is now two tables:

| Table | Key | Holds |
| --- | --- | --- |
| parsed bank | `source|stamp` | TEX0 dictionary and palettes, no texels |
| decoded texels | `parsed key | name # palette index` | one RGBA buffer per texture and palette |

`DqixNsbmd.ReadTex0` takes `bool decode = true`; the bank scan passes false and decodes only the names a
model actually asks for. `DqixNsbmd.PaletteFor` is public so the decode key can name the palette.

Measured on the same tree as VIS-07 (13,163 files, same machine):

| Run | Wall time |
| --- | --- |
| VIS-07 snapshot cache | 178 s |
| Per-name cache, archive copies not verified | **127 s** |
| Per-name cache with the identical-copy check over all area archives | 199 s and 265 s |

22,357 hits and 38,832 misses over 38,734 name decodes: the request count rose because resolution is now
per name, and the hit rate rose with it (22,357 of 38,734 requests hit, 58%, against 1,572 of 9,975 in
VIS-07). The 72 to 140 s difference is the archive scan below, not the cache: it opens and unwraps every
area archive a second time because the zone index's archive table is bounded at 32. Two runs of the same
code measured 199 s and 265 s, so the scan is between 0.4 and 1.5 times the cost of the whole cached run
and depends on the file cache. The cached decode itself is 51 s faster than VIS-07.

**The identical-copy rule.** A name that no proved chain bank carries may still bind from the build-wide
name index, but only when every candidate bank holds byte-identical data for that texture. Byte identity
is a SHA-256 over the stored texel bytes, the format and size, and the palette data the bank stores
(`DqixNsbtxLibrary.TextureStamp`). Candidates include loose `.nsbtx` files and every `.nsbtx` member of
every `.ambl` area archive, because the rule counts copies wherever they live.

- All candidates identical, two or more copies: bind, and label the texture
  `unique-name fallback (N identical banks)`.
- Any candidate different: refuse, no image, and the model stays in the open list with reason
  `two-bank, different content`.
- Under a proved chain only the identical-copy case may bind; a single bank elsewhere stays refused.

Reproducible test: `Test-DqixGltfExternalTexture.ps1`, 21 checks, including
`Under a proved chain one bank elsewhere is refused`,
`Under a proved chain two identical banks bind and carry the count`,
`The unique-name fallback stamps its provenance and its identical-copy count`, and
`Two banks carry the name with different texels, so no image is written`.

## The 95-frame action against 120 sampler frames (2026-12-12)

The 95 was a measurement error, not missing data. `ev_i_star` exports 120 keyframes over 0.0000 to
3.9667 s, which is 119 intervals at 30 fps; Blender imports glTF times as seconds and converts them to
frames at the scene's rate, which is 24 fps in a factory-startup file. 3.9667 s at 24 fps is 95.2 frames,
and the old check printed `int(range_end - range_start)` without the +1, so it printed 95. The exporter
and the sampler are right; the check compared frames from two rates.

Reproducible check (Blender 5.3.1):

```
blender.exe --background --factory-startup --python blender/frames.py -- <clip>.gltf
# FPS 24  action ev_i_star range 0.000..95.200 count 96  keypoints [120]
# FPS 30  action ev_i_star range 0.000..119.000 count 120 keypoints [120]
```

The validation harness now sets the scene rate to the glTF's own rate (30 fps, `DQIX_GLTF_FPS`) before it
imports, and counts keypoints rather than the range difference: `ev_i_star` reports
`action_frames 120`, 1 action, 13 meshes, 382 triangles, 13 bones, 169 vertex groups, 6 images.

## VIS-04: material animation, NSBTA and NSBTP (2026-12-12)

**The rule.** A material clip binds when it sits in the model's own folder. That folder is the container
the game loads the model from, so this is the same membership rule the texture chain uses. A track binds
to a material when the track's material name is in the model's material dictionary; a name that is not
there is kept and marked `"bound": false`, because the record proves the target name and nothing else.
A pattern key binds to a texture when that name is in the model's own TEX0; a key without it is marked
`"resolved": false` and writes no image.

**What is proved.** The track material name, the frame count and every channel value are the stored
BTA0/BTP0 values, decoded by `DqixAreaScenes.ReadMaterialTracks` and `ReadPatterns`, which the model
preview already uses. The rotation channel is sin in the low 16 bits and cos in the high 16 bits, 4096 =
1.0. The pattern key's texture and palette names are the stored PAT0 names.

**What stays raw.** The UV transform is not applied to the glTF. glTF 2.0 has no portable UV-SRT
animation channel, so a viewer shows the rest UVs and the frame table beside the glTF says what each
frame holds. Applying the SRT needs the material's wrap and address rule, which is the same limit
`DqixModelResources.MaterialFrame` records for the preview. NSBMA colour tracks are decoded by the same
reader but not in this pass. NANR cell animation is not in this pass: the prepared build holds 108
`.NANR` files under `TEXTURE_2D/pac`, and none is decoded yet.

**Export.** Each export writes `<model>.materials.json` beside the glTF:

```json
{"model": "b003000", "rule": "a clip binds when it sits in the model's own folder, ...",
 "proved": [...], "raw": [...],
 "materialTracks": [{"source": "b003000.nsbta", "material": "Material355", "frames": 17, "bound": true,
   "uv": true, "scaleX": [...], "scaleY": [...], "translateX": [...], "translateY": [...],
   "rotationSin": [...], "rotationCos": [...]}],
 "patternTracks": [{"source": "eb0420.nsbtp", "material": "para_obj2", "frames": 9, "bound": true,
   "keys": [{"frame": 1, "texture": "eb0420_21", "palette": "eb0420_21", "resolved": true,
   "image": "images/pattern_eb0420_21.png"}]}],
 "refused": []}
```

A model's pattern frames are also written as PNGs under `images/`, so the flipbook can be looked at
without the app.

**Corpus, prepared build `b-7cba6c682658`** (`animbin/animcensus.exe`, 105 s):

| Measure | Count |
| --- | --- |
| Model folders / models | 7,592 / 13,162 |
| Clip files inside a model folder | 2,186 |
| Models that read a clip | 718 |
| Folders with NSBTA / NSBTP | 692 / 48 |
| NSBTA tracks (bound to a material) | 3,397 (3,392) |
| NSBTA frames | 171,620 |
| NSBTP tracks / keys (texels in the model) | 244 / 5,172 (5,172) |
| Refused clips | 0 |
| Clip files with no model in their folder | 1,461 |

Two exports were checked by hand: `b003000` (8 NSBTA tracks, 136 frames, `translateY` moves 0 to -2804
and `scaleY` 2048 to 6827) and `eb0420` (1 NSBTP track, 9 frames, 8 keys alternating `eb0420_21` and
`eb0420_22`, both PNGs written).

**Reproducible test.** `Test-DqixGltfExternalTexture.ps1` now has 26 checks, five of them VIS-04:
`A material track writes its stored channels beside the glTF`,
`The SRT0 rotation is decoded as sin and cos, 4096 = 1.0`,
`The frame table says the UV transform stays raw`,
`A pattern key the model carries writes its pattern image`, and
`A pattern key the model does not carry writes no image`.

## The current per-material run (2026-12-12)

`model-run-2026-12-12.csv.materials.csv`, the same prepared build and the same exporter as VIS-02:
13,114 model rows, 12,948 of them with a material, 83,749 material rows, **83,256 textured** (was
83,169). Provenance: own TEX0 20,854; area chain 62,100 over 728 banks; sibling bank 56; unique-name
fallback 246, of which 238 carry the identical-copy count; no texture 493. Fully textured models
**12,625**, partly 238, none 85 (was 12,597 / 254 / 97). The six refused files are the three pairing
stubs at 244, 280 and 300 bytes, two materials each.
