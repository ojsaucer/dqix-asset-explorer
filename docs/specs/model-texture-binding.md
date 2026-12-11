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
3. **A bank elsewhere in the prepared workspace** that carries the exact name, and only when exactly
   one bank carries it. A name that two or more banks carry is **ambiguous**: those texels are not
   bound, because the rule cannot choose between them.
4. **Only the names asked for are attached.** A bank's other textures are never copied into the
   model. (Before this rule the explorer attached the whole bank, and 2,456 models then resolved
   names against texels no rule chose. That was the defect this page fixes.)
5. **No name, no image.** A material whose texture cannot be bound stays untextured, is counted, and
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
| Models with at least one bound texture | 4,082 | **7,936** of the 12,948 mesh-bearing |
| PNG images written | 9,162 (model3 run) | **24,514** |
| Models that lost a texture they had | - | **0** |
| Models still untextured | 8,866 | **5,012** |
| Texture names refused as ambiguous | not counted | 5,181 of 11,019 |

No model gained a texture from a name that two banks carry. No model lost an image it had before.

## What remains open

- **Ambiguity is the main limit.** 5,181 of 11,019 texture names (47.0%) sit in two or more banks,
  so a name alone cannot choose. The game never faces this because one zone's texture arena is live;
  the explorer holds the whole workspace. The next rule needs the archive relationship: which bank was
  loaded with which model, from the map or actor load record.
- The game's attach is all-or-nothing for a model (it returns false when one name is missing). This
  explorer binds the names it can and reports the rest. That is a deliberate difference, and it never
  invents a texture.
- The decompiled `Zone3D` texture loaders are not in the commit read here, so the zone-level bank
  list is unproven. It is named as the next research step, not as a rule.
