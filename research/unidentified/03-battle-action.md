# Group 3 — Battle action lists (`.bact`)

**Count:** 930 files, 1,132,288 bytes.
**First four bytes:** a small count — `0x0F000000` (15, 223 files), `0x1B000000` (27, 65),
`0x1E000000` (30, 24), then 37, 47, 31, 25 and larger.
**State:** the class is named; the record layer is **not** decoded.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/pack_lv5/enemy.gp2` (GPC2) | 601 | `z000a_f.bact` beside `z000a_f.cchr` |
| `data/pack_lv5/*` model packages | rest | `b003b_f.bact` beside `b003b_f.cchr`, `sp253.bact` |

Names follow the model they belong to: the package's own stem plus `_f` where a female variant
exists. The sibling `.cchr` is the identified model member of the same package.

## Evidence that stands

1. **The decomp names it.** `research-pilot-audit.md` §5.2 step 5–6: `FindFilesInNarcBySubstring`
   locates `.cchr` (model), `.cmot` (motion) and `.bact` (action/script); "actions from `.bact`".
2. **The header declares a record count and a name block.** Word 0 is a count. Word 1 points at
   printable text in **all 930** files, and 852 of them contain a `.chr` model path there.
3. **The names resolve.** `z000a_f.bact` holds `effect/z037000.chr` and `attack1a`; `attack1a` is also
   a `.nsbca` member name inside the `.cmot` NARCs (group 6). `sp390.bact` holds
   `effect/eb3060.chr`, `effect/et2700.chr`, `chara/ms_tate.chr`, `skill`.
4. **It is not compressed.** No `0x10`/`0x11` type byte at offset 0 in any of the 930, so the LZ10
   reader must not be applied. `DqixModelResources` already says this in a comment.

## The experiment, and its result

I expected the records to use the group-2 script framing (`u16 opcode, u8 argument count, packed
2-bit types, 4-byte arguments`), because the row bytes looked like it (`14 00 02 01` followed by two
words).

**Result: it fails.** A walk from `0x10` with that framing reaches the name block in **0 of 930**
files. A fixed 8-byte row table also fails to land on the name block. So `.bact` rows are a third
shape: the first 4 bytes of many rows look like an opcode, a count and a type mask, and the argument
count does not follow the same packing rule.

What the same pass did establish: the table is one contiguous run from `0x10` to word 1, it holds a
whole number of rows in every file, and the name block after it holds the model and motion names the
rows refer to.

## What it is, and what it is not

**It is** the action list for a monster or character model: a record table that drives which model
or effect appears and which motion plays, by name.

**It is not** a motion list (that is `.cmot`, a NARC of `.nsbca`), not a model, and not a script in
the group-2 sense — the row framing is different, and the experiment proves it.

## What a reader gains

A named join the repo does not have: model → action → motion. The names in the block are the same
names the model and motion families use, so one decoder resolves the action chain and lets the player
and monster preview show what an attack actually plays.

## The one experiment that settles it

Take `sp253.bact` and `sp254.bact` from the same package and diff the rows. They differ in one
action and in one name (`effect/et2700` vs `effect/et2300`). If exactly one row differs, and that row
sits at the position the differing name suggests, the row→argument mapping is established for that
opcode and the rest follows by frequency.
