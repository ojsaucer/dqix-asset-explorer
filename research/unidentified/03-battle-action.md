# Group 3 — Battle action lists (`.bact`)

**Count:** 930 files, 1,132,288 bytes.
**First four bytes:** a small count — `0x0F000000` (15 records, 223 files), `0x1B000000` (27, 65),
`0x1E000000` (30, 24), then 37, 47, 31, 25 and larger.
**State:** explained as a class by the decomp and by the bytes. The record body is not decoded.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/pack_lv5/enemy.gp2` (GPC2) | 601 | `z000a_f.bact` beside `z000a_f.cchr` |
| `data/pack_lv5/*` model packages | rest | `b003b_f.bact` beside `b003b_f.cchr`, `sp253.bact` |

Names follow the model they belong to: the monster or character package's own stem plus `_f`
(female) where the model has one. The sibling `.cchr` is the identified model member of the same
package.

## What the parent says about the member

The parent is a GPC2 container; its table gives the member name, the stored offset and the stored
length, and a name CRC. The name is `sp253.bact`, `b003b_f.bact`. There is no type field. The
parent holds the model (`.cchr`), the motion archive (`.cmot`) and this action list together, so
the relationship is stated by co-location and by the shared stem, not by a field.

## Evidence

1. **The decomp names it.** `docs/workbench/research-pilot-audit.md` §5.2 step 5–6:
   `FindFilesInNarcBySubstring` locates `.cchr` (model), `.cmot` (motion) and `.bact`
   (action/script); `Object3D::LoadFromCCHROrCMOTArchive` loads model and motion, "actions from
   `.bact`". `DqixModelResources.cs` line 246 refuses to decompress `.bact` as geometry, i.e. the
   repo already treats it as a known non-model.
2. **The header declares a record count and a name block.** Word 0 is the record count.
   Word 1 points at printable text in **all 930** files (checked file by file). 852 of the 930
   contain a `.chr` model path in that block.
3. **The referenced names are real and resolvable.** `z000a_f.bact` holds `effect/z037000.chr` and
   `attack1a`. `attack1a` is also a member name inside the `.cmot` NARCs (group 6, where
   `attack1a.nsbca` was read from a member table). `sp390.bact` holds `effect/eb3060.chr`,
   `effect/et2700.chr`, `chara/ms_tate.chr`, `skill`.
4. **The records are a fixed 8-byte row after a 16-byte header**, with a `u16 opcode`, a `u8`
   argument count and one packed byte, then arguments — the same framing as the script container,
   with opcode values `0x10`–`0x45` and `0xFF` as a terminator byte.

## What it is, and what it is not

**It is** the action list for a monster or character model: a record table that drives which model
or effect appears and which motion plays, by name.

**It is not** a motion list (that is `.cmot`, a NARC of `.nsbca`), not a model, and not a
compressed file: no `0x10`/`0x11` type byte appears at offset 0 in any of the 930, so the LZ10
reader that handles the model family must not be applied here. `DqixModelResources` already says
this in a comment.

## What a reader gains

A named join that the repo does not have: model → action → motion. The names in the name block are
the same names the model and motion families use, so one decoder resolves the action chain and
lets the player and monster preview show what an attack actually plays.

## The one experiment that settles it

Handle one record. Take `sp253.bact` and `sp254.bact` from the same package (same parent, one
action different) and diff the record tables byte by byte. If one 8-byte record differs and the
only name difference is `effect/et2700` → `effect/et2300`, the record→argument mapping is
established for that opcode. Repeat for the opcode with the `skill` argument.
