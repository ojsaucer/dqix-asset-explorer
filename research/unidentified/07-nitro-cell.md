# Group 7 — Nitro cell and cell-animation resources (`.ncer`, `.nanr`)

**Count:** 246 files, 75,442 bytes.

| Extension | Files | Bytes | First four bytes | Reversed |
| --- | ---: | ---: | --- | --- |
| `.ncer` | 138 | 58,204 | `RECN` (`0x5245434E`) | `NCER` |
| `.nanr` | 108 | 17,238 | `RNAN` (`0x524E414E`) | `NANR` |

**State:** explained. These are two standard Nintendo DS 2D resource formats with a byte-order
quirk. Neither is decoded in this repository.

## Where they sit

| Parent | Files |
| --- | ---: |
| `TEXTURE_2D/pac/…` (2D screen packages, extracted members) | 242 |
| `UNPACKED/data/data/ani/` (loose) | 4 |

Names are the game's: `obj_minimap.NCER`, `tmap_field_obj.NCER`, `tmap_field_obj.NANR`,
`tmap_ufix_obj.NANR`.

## What the parent says about the member

The parent is a package (`GPC` or `NARC`) whose table gives the member name and its length. The
name carries the extension, and the extension is the same as the standard Nitro one, so the
container is naming the format here, unlike the groups where `bmdj`/`col2` names only say "scene
data".

## Evidence

1. **The magic is a standard Nitro magic with its bytes reversed.** `RECN` read backwards is
   `NCER`; `RNAN` read backwards is `NANR`. Both are documented Nitro 2D resource magics.
2. **The section tags are reversed the same way.** Inside `tmap_field_obj.NANR` the section tags are
   `KNBA` (reversed `ABNK`, the animation bank) and `LBAL` (reversed `ABLA`, the label block). The
   label text inside is normal ASCII: `cursol`, `CellAnim`.
3. **The rest of the header is normal little-endian.** After the four reversed magic bytes come
   `FF FE 00 01` (the standard version word) and, at offset `0x08`, a size word that equals the file
   length in every file checked: `0x2BB` = 699 bytes for `obj_minimap.NCER`, `0x6B` = 107 bytes for
   `tmap_field_obj.NANR`. Then `10 00 03 00` — header size `0x10`, three sections. So only the
   four-character tags are stored the other way round; the numeric fields are not.
4. **The repo already says these are outside its pass.** `DQIX-VIEWER-README.md` line 1091:
   "NCER/NANR, and `.lia` layouts are outside this pass".

## What it is, and what it is not

**It is** the cell layout (`NCER`: which rectangles of which image make a sprite frame) and the
cell animation (`NANR`: frame sequences, and where each frame sits) for the 2D screens and tile
objects.

**It is not** an image. A `.ncer` holds no pixels: it indexes tiles that live in a separate
`.ncgr`, with a palette in a `.nclr` — both of which this workspace already classifies as texture
members. A `.nanr` holds no image and no audio.

## What a reader gains

The missing link in the 2D path. Today the sprite preview shows frames from `.spr` sources, and the
texture family shows tiles, but nothing composes a screen: the composition data is exactly
`NCER` + `NANR`. Decoding these two makes the `.lia` group (10) meaningful as well.

## The one experiment that settles it

Reverse the four magic bytes of one `.ncer` and one `.nanr` copy in a temp folder and parse them
with the published Nitro NCER/NANR section order. The size word at `0x08` already equals the file
length; if every section tag reverses to `CEBK`/`LABL` (NCER) or `ABNK`/`ABLA` (NANR) and the
sections tile the file exactly, the byte-order rule is proved and the reader is a port.
