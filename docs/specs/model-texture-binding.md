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
| Models with a texture image (13,162 files, 6 refused, 160 node trees) | 9,727 | **11,036** of 12,996 mesh-bearing |
| Models that gained an image | - | **1,309** |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 3,269 | **1,960** |

Scale note: the export CSV this page quoted before holds 13,108 accepted rows, 48 fewer than the
`.nsbmd` files read here, and both readings have 160 node trees. The untextured counts are therefore
the same in both sets (3,269 mesh-bearing before the copy rule, 1,960 after), and the 1,309 gained are
the same models, so the CSV terms read 9,679 to 10,988 with an image of 12,948.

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
model stores one bank, so exactly one candidate exists and no ranking is possible or needed. This is a
**reading of the loader, not a decompiled fact**: the loader that would pick between two stored banks is
not in the reference commit. It applies only where the area stores exactly one bank; an area with two or
more banks stays refused until that loader is decompiled, and the explorer never counts textures or
picks the first.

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

**`C01`, refused, two candidates.** `C01.ambl` stores two banks and record 0 of `C01M00D1` has mask 0,
so two candidates remain and the model stays refused with the count 2.

**`B01M08`, refused, bank not stored.** Record 1 of `B01M0800.bmdj` names `B01M0801` with mask 1, but
that bank is not a member of `B01M08.ambl` ("BMDJ texture bank is not loaded by AMBL"), so the model
stays refused instead of taking the area's bank.

### Corpus result of the area rule

| Reading | Before the area rule | After |
| --- | --- | --- |
| Models with at least one bound texture | 7,936 | **9,679** |
| PNG images written | 24,514 | **41,684** |
| Models that gained at least one image | - | **2,823** |
| Models that lost an image | - | **0** |
| Models still untextured | 5,012 | **3,429** |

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
model that binds one of its names draws an image. The 1,936 mesh-bearing models that remain (3,269
minus 1,309) need the game's own choice between banks, which is a loader change.

## What remains open

- **Files with no material.** 160 accepted models declare no material record, so no texture can apply;
  they are node trees with no mesh.
- **Ambiguous names with no settling record.** 1,936 models name at least one texture whose carriers
  hold different pixels, and their area record is refused or absent, so no rule picks a bank. 1,309
  more were fixed by the copy rule above.
- **Refused area records.** 589 model records sit in areas that store two banks with a zero mask, 88 sit
  in areas that store none, 24 name a bank the archive does not load, and 7 model names are named with
  different banks by two areas. All stay refused with the cause and the candidate count.
- **The area loader that chooses between two stored banks is not decompiled.** The file exists at the
  reference commit (`DQIX/dqix-decomp` `6bc290369117830e839bd363ca1536858c89d98b`,
  `src/World/Zone3D.cpp`), but it holds only `Zone3D::SwitchZone`: it queued the map list and reset the
  texture arena, and the functions that read `<area>.ambl` and `<area>.amdj` are not written yet. The
  string table beside it names the work: `"%s/%s.ambl"`, `".nsbtx"`, `".bmbl"`, `".bmdj"`, and the
  record names `Z0%dM0100` to `Z0%dM0103`. So the missing rule belongs in `src/World/Zone3D.cpp` in the
  AMBL and AMDJ load handlers, and until it is there a zero-mask model in a two-bank area stays refused
  rather than guessed.
- The game's attach is all-or-nothing for a model (it returns false when one name is missing). This
  explorer binds the names it can and reports the rest. That is a deliberate difference, and it never
  invents a texture.
