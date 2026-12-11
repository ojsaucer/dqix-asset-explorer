# Spec — Nitro cell (`.ncer`) and cell animation (`.nanr`), 246 files

For the agent who will write the reader. The container is fully proven, the cell grid is proven, and
the tile storage and the animation frames are **not** decoded. This spec says so instead of filling
the gap with a guess.

**Headline:** 138 `.ncer` and 108 `.nanr` files. Read them as Nitro resources: the four tag bytes are
stored reversed, the size word equals the file length, and the block table tiles every file exactly
(246/246). That part is ready to implement today.

## 1. File header — 16 bytes, all little-endian

| Offset | Type | Field | Rule |
| ---: | --- | --- | --- |
| `0x00` | `u8[4]` | magic | Bytes read `RECN` (`.ncer`) or `RNAN` (`.nanr`). Reverse them to get `NCER` / `NANR`. Do not byte-swap anything else. |
| `0x04` | `u16` | byte-order mark | `0xFEFF` in every file (stored as `FF FE`). |
| `0x06` | `u16` | version | `0x0100` in every file. |
| `0x08` | `u32` | fileSize | Must equal the real file length. 246/246. |
| `0x0C` | `u16` | headerSize | `0x10` in every file. |
| `0x0E` | `u16` | blockCount | `3` in every file. |

## 2. Block table

Starts at `headerSize` = `0x10`. Each block:

| Offset | Type | Field |
| ---: | --- | --- |
| `+0` | `u8[4]` | tag, stored reversed (`KBEC` = `CEBK`, `LBAK` = `LABL`, `TEXU` = `UEXT`). Reverse it, then compare as ASCII. |
| `+4` | `u32` | blockSize, **including these 8 header bytes** |
| `+8` | `u8[blockSize - 8]` | body |

Walk until the file end. A correct parse ends exactly at `fileSize`.

| Block | Where | What is proven |
| --- | --- | --- |
| `CEBK` (cells) | `.ncer`, always first | the cell grid (section 3) |
| `ABNK` (animation) | `.nanr`, always first | sequence count and three array offsets (section 4) |
| `LABL` (labels) | second in both | body is 4 zero bytes then NUL-terminated names to the block end. `jr_cell_sub_obj.NCER` holds one name, `CellAnime0`. The count is **not** a `u16` at body+0 — that word is 0 in every fixture. Derive the names by splitting on NUL. |
| `UEXT` | last in both | body is 4 zero bytes. Store it, expose it, do not interpret it. |

Block sizes in the fixtures, usable as expected values:

| File | `CEBK`/`ABNK` | `LABL` | `UEXT` | file |
| --- | ---: | ---: | ---: | ---: |
| `obj_minimap.NCER` | 648 | 23 | 12 | 699 |
| `tmap_field_obj.NCER` | 144 | 19 | 12 | 191 |
| `jr_cell_sub_obj.NCER` | 48 | 23 | 12 | 99 |
| `tmap_field_obj.NANR` | 60 | 19 | 12 | 107 |
| `inst_obj.NANR` | 108 | 23 | 12 | 159 |

## 3. `CEBK` — the cell grid

Body offsets, measured on all 138 files:

| Body offset | Type | Field | Rule |
| ---: | --- | --- | --- |
| `+0` | `u16` | `cellCount` | 1…64. 2,493 cells in the group. |
| `+2` | `u16` | zero | `0` in 138/138. Read it, require 0, do not use it. |
| `+4` | `u32` | `cellArrayOffset` | `24` in 138/138. Offset of the entry array from the body start. |
| `+8` | `u32` | `mappingMode` | `0` in 128 files, `2` in 10. Meaning not decoded; expose it. |
| `+12` | `u32` | zero | 0 in 138/138. |
| `+16` | `u32` | zero | 0 in 138/138. |
| `+20` | `u32` | zero | 0 in 138/138. |
| `+24` | `u8[cellCount * 8]` | cell entries | see below |
| rest | `u8[]` | tile array | **not decoded** — section 5 |

Cell entry, 8 bytes:

| Offset | Type | Field | Evidence |
| ---: | --- | --- | --- |
| `+0` | `u16` | `tilesX` | 1…64. `obj_minimap.NCER` starts `1, 1, 1, 1`; `tmap_field_obj.NCER` is `1` seven times. |
| `+2` | `u16` | `tilesY` | 1…64. `obj_minimap.NCER` starts `5, 5, 23, 3`; `tmap_field_obj.NCER` is `6` seven times. |
| `+4` | `u32` | `tileOffset` | Non-decreasing across the array and inside the block in 133 of 138 files. `opening_cell.NCER` starts `0, 6, 12, 18, 24`. |

The entry array eats `cellCount * 8` bytes and fits inside the block in 138/138.

**What is not proven:** that `tilesX * tilesY` is the number of tiles a cell owns, and that
`tileOffset` counts those tiles. I tested it: `sum(tilesX * tilesY)` equals half the remaining bytes
in only 1 of 138 files. So the two fields behave like a cell grid and `tileOffset` rises with the
cells, but the tile storage is compressed, indexed, or counted in another unit. **Do not compute a
tile count from the entries.**

## 4. `ABNK` — the animation bank

Body offsets, measured on all 108 files:

| Body offset | Type | Field | Rule |
| ---: | --- | --- | --- |
| `+0` | `u16` | `sequenceCount` | 1 (94 files) or 2 (14 files). |
| `+2` | `u16` | variant | `1`, or `6` in `inst_obj.NANR`. Meaning not decoded. |
| `+4` | `u32` | `arrayA` | `24` in 108/108. |
| `+8` | `u32` | `arrayB` | `40` in 108/108. |
| `+12` | `u32` | `arrayC` | `48`, or `88` in `inst_obj.NANR`. |
| rest | `u8[]` | the three arrays | **not decoded** |

Each offset is relative to the body start, each is inside the block in 108/108, and they ascend. No
rule this spec can prove reads the bytes of the arrays. The reader must expose the three offsets, the
sequence count and the raw bytes of each array; it must not present frame timing.

## 5. What the reader must refuse, and what it must do instead

| # | Check | On failure |
| ---: | --- | --- |
| 1 | magic reverses to `NCER` or `NANR` | reject: name the four bytes. |
| 2 | `0xFEFF` at `+4` and `0x0100` at `+6` | reject: `not a Nitro resource`. |
| 3 | `fileSize == file length` | reject and state both. |
| 4 | `headerSize == 0x10` | reject. |
| 5 | every tag is four ASCII characters and `blockStart + blockSize <= fileLength` | reject at that block, name its offset. |
| 6 | the walk ends exactly at `fileLength` | reject: `blocks do not tile the file`. |
| 7 | `CEBK`: `+2`, `+12`, `+16`, `+20` are 0 and `cellArrayOffset == 24` | accept, but set `layoutUnexpected = true` and still list the entries when the array fits. |
| 8 | each cell entry has `tilesX` and `tilesY` in 1…64 and `tileOffset` inside the block | accept the file, skip the failing entry, count it in the summary. 5 of 138 files have at least one such entry. |
| 9 | `ABNK`: `+4 == 24`, `+8 == 40` and `arrayC` inside the block | accept, expose the arrays, mark the animation `undecoded`. |

The reader must never turn an entry into a tile count (section 3) and must never guess a frame
duration.

## 6. Export shape

Follow the existing 2D family: a JSON beside the file, a one-line summary, and a PNG only when a tile
encoder exists. Do not invent a container schema.

`<stem>.json`:

```json
{"file":"obj_minimap.NCER","magic":"NCER","version":256,"fileSize":699,"blocks":["CEBK","LABL","UEXT"],
 "cellCount":44,"mappingMode":0,"cellArrayOffset":24,
 "cells":[{"index":0,"tilesX":1,"tilesY":5,"tileOffset":0}],
 "tileArrayBytes":264,"tileArrayDecoded":false,
 "labels":["CellAnime0"],"uext":"00000000","state":"named"}
```

`<stem>.txt`: `obj_minimap.NCER: 44 cell(s), tile array not decoded, 1 label(s), mapping mode 0.`

`.nanr` writes the same JSON with `"sequenceCount"`, `"arrays":{"a":24,"b":40,"c":48}` and
`"animationDecoded":false`.

## 7. Fixtures, with expected values

| Path (in the prepared workspace) | Size | Expected |
| --- | ---: | --- |
| `UNPACKED/data/data/ani/obj_minimap.NCER` | 699 | `CEBK` 648 / `LABL` 23 / `UEXT` 12; 44 cells; `+2` 0, `+4` 24, `+8` 0; first entries `(1,5,0) (1,5,6) (1,23,12) (1,3,18)`; 352 entry bytes, 264 tile-array bytes; label `CellAnime0`. |
| `UNPACKED/data/data/ani/tmap_field_obj.NCER` | 191 | `CEBK` 144 / `LABL` 19 / `UEXT` 12; 7 cells, all `(1,6,n)` with `n` = `0,6,12,18`; 56 entry bytes, 56 tile-array bytes. |
| `TEXTURE_2D/pac/d0000070/entry_00002/jr_cell_sub_obj.NCER` | 99 | `CEBK` 48 / `LABL` 23 / `UEXT` 12; 1 cell `(1,6,0)`; 8 entry bytes, 8 tile-array bytes; label `CellAnime0`. |
| `UNPACKED/data/data/ani/tmap_field_obj.NANR` | 107 | `ABNK` 60 / `LABL` 19 / `UEXT` 12; `sequenceCount` 1, variant 1, arrays at `24, 40, 48`. |
| `TEXTURE_2D/pac/d0000069/entry_00003/inst_obj.NANR` | 159 | `ABNK` 108 / `LABL` 23 / `UEXT` 12; `sequenceCount` 1, variant 6, arrays at `24, 40, 88`. |

A reader that passes these five fixtures passes the group.

## 8. The one experiment that settles the tile array

Take `tmap_field_obj.NCER` (7 cells, every cell `1 × 6`, 56 bytes of tile array) and its sibling
`.ncgr` in `UNPACKED/data/data/ani/`. Count the tiles in the `.ncgr` character bank with the existing
Nitro reader. 7 × 6 = 42 tiles and 56 bytes, so the array is not one byte per tile. If the `.ncgr`
holds 42 tiles, the array is a coded index stream; if it holds 56, the array is one byte per block and
the cells overlap. Either answer fixes the unit.
