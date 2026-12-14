# Group 7 — Nitro cell and cell-animation resources (`.ncer`, `.nanr`)

**Count:** 246 files, 75,442 bytes.

| Extension | Files | Bytes | First four bytes | Reversed |
| --- | ---: | ---: | --- | --- |
| `.ncer` | 138 | 58,204 | `RECN` | `NCER` |
| `.nanr` | 108 | 17,238 | `RNAN` | `NANR` |

**State:** named and **proven**. These are the standard Nintendo DS cell and cell-animation
resources, stored with big-endian section tags.

## Where they sit

| Parent | Files |
| --- | ---: |
| `TEXTURE_2D/pac/…` (2D screen packages, extracted members) | 242 |
| `UNPACKED/data/data/ani/` (loose) | 4 |

Names are the game's: `obj_minimap.NCER`, `tmap_field_obj.NCER`, `inst_obj.NCER`,
`tmap_ufix_obj.NANR`.

## The experiment, and its result

I reversed the four magic bytes on a copy and parsed the file as `NCER`/`NANR` with the published
section order. The check was: magic reverses, size word at `0x08` equals the file length, header size
is `0x10`, and the block table tiles the file exactly with no gap and no overrun.

**246 of 246 pass every part.** The block tags are `CEBK` (cell bank), `LABL` (labels) and `UEXT`
for every `.ncer`; `ABNK` (animation bank), `LABL` and `UEXT` for every `.nanr`. No other tag
appears in either group.

The rule that falls out of it: **only the four-character tags are stored the other way round.** The
version word after the magic (`FF FE 00 01` = `0x0100FEFF`) and every numeric field are ordinary
little-endian. That is why a signature test reads `RECN`/`RNAN` and never recognises the file.

## What it is, and what it is not

**It is** the cell layout — `NCER`: which rectangles of which image make a sprite frame — and the
cell animation — `NANR`: the frame sequence and where each frame sits — for the 2D screens and tile
objects.

**It is not** an image. A `.ncer` holds no pixels: it indexes tiles that live in a separate `.ncgr`,
with a palette in a `.nclr` — both already classified as texture members here. A `.nanr` holds no
image and no audio.

The labels inside confirm the pairing: `inst_obj.NANR` carries the single label `CellAnime0`, and its
animation section opens with the count word `1`. That count equals the label count in 94 of 108
`.nanr` files (the 14 others have one more label than animations), so it is consistent with an
animation count but is **not** proven as one. For `.ncer` the same test does **not** hold (2 of 138),
so the cell count is not proven either. I do not state either number as a fact.

## What a reader gains

The missing link in the 2D path. Today the sprite preview shows frames from `.spr` sources and the
texture family shows tiles, but nothing composes a screen: the composition data is exactly
`NCER` + `NANR`. Decoding these two also makes the `.lia` group (10) meaningful, and it needs no new
format reverse-engineering — it is a port of a documented Nitro reader plus one tag swap.

## What is left

Only the section bodies: the `CEBK` cell records and the `ABNK` animation records. The experiment:
decode the `CEBK` of `inst_obj.NCER` (the smallest, 367 bytes, one `LABL` entry) and check that the
cell rectangles stay inside the `.ncgr` tile grid of the same package.
