# Group 6 — Motion and monster archives (`.cmot`, `.mon`)

**Count:** 1,225 files, 30,018,288 bytes.

| Extension | Files | Bytes | First four bytes |
| --- | ---: | ---: | --- |
| `.cmot` | 624 | 14,185,792 | `0x10xxxxxx` (LZ10) in 312, `NARC` in 312 |
| `.mon` | 601 | 15,832,496 | `NARC` in 601 |

**State:** explained. Both are containers of already-supported resources.

## Where they sit

| Parent | Members |
| --- | --- |
| `data/pack_lv5/enemy.gp2` (GPC2, 601 unknown members of 601) | one `.mon` per monster |
| `data/pack_lv5/enemy.gp2` and the character model packages | `.cmot` beside `.cchr` and `.bact` |

## What the parent says about the member

`enemy.gp2` is GPC2. Its table gives each member a name CRC, an offset and a length, and the name
block gives the name (`z000a.mon`, `sp390.bact`, …). The game builds the monster name at runtime
with `sprintf(file, "%s.mon", modelName)` and then finds the `.cchr` model, the `.cmot` motion and
the `.bact` action inside (`research-pilot-audit.md` §5.2, overlay 14 strings). The parent does not
record a type; the member name and the game's own loader decide it.

## Evidence

1. **`.cmot` is a NARC.** 312 files start `NARC` directly. The other 312 are LZ10, and all of them
   decode to a payload whose first four bytes are `NARC` (decoded and checked file by file).
2. **The NARC member table names the motion clips.** `b003a.cmot` decodes to a NARC whose `BTNF`
   name block holds `attack1a.nsbca`, `damage.nsbca`, `death.nsbca`, `skill1.nsbca`, and whose
   `GMIF` member data begins `BCA0`. So this is a NARC of Nitro skeletal animations, a family the
   report already counts as fully supported.
3. **`.bact` names the same clips.** `z000a_f.bact` (group 3) references `attack1a`, the same name
   as a `.cmot` member. The two groups describe the same action set from two sides.
4. **`.mon` is a NARC in all 601 files**, and the repo's model path already resolves
   `<stem>.mon` inside `enemy.gp2` (`DqixModelResources.ResolveMonsterModel`).

## What it is, and what it is not

**It is** a container: `.cmot` holds the motion clips for one model, `.mon` holds a monster's model
package. Both are NARC (byte-for-byte the standard Nitro container the package family already
opens), with `.cmot` sometimes additionally LZ10-wrapped.

**It is not** a model itself and not a new format. The `0x10` prefix that puts `.cmot` in the
"unidentified" signature list is the same wrapper the model family uses; the payload inside is a
plain NARC.

## What a reader gains

Two things at once, with almost no new code: monster motion export through the existing
`BCA0` clip writer, and one package view that shows model plus motion plus actions for a monster.
The repository already builds glue that is missing only these two extensions: `DqixAssetContainers`
opens NARC, `DqixAnimationFormats.ReadNsbca` writes the clip.

## The one experiment that settles it

Open three `.mon` members with the existing package reader and list their member families. If each
contains a `.cchr` (or `BMD0`) member and a `.cmot`, the monster package claim is proved on real
bytes and the model, motion and action groups join into one chain.
