# Group 8 — Minimap tiles and attachments (`.obg`, `.bmmp`, `.MBK`, `.MAP`)

**Count:** 554 files, 3,614,237 bytes across the four extensions on this page; 271 of them are the
index's disjoint count for this group (268 `.obg` plus the 3 `.MBK`/`.MAP`).

| Extension | Files | Bytes | First four bytes | State |
| --- | ---: | ---: | --- | --- |
| `.obg` | 268 | 3,414,816 | bitfield word, no magic | **named and proven** |
| `.bmmp` | 283 | 52,176 | script container (`0x10xxxxxx` LZ10, first opcode `0x69`) | named (group 2) |
| `.MBK` | 2 | 65,602 | `0xA500C7D2`, `0xA5003868` | **unexplained**, narrowed |
| `.MAP` | 1 | 81,643 | `0xA3013EE7` | **unexplained**, narrowed |

One parent for all four: `data/pack_lv5/minimap.gp2` (GPC2).

## `.obg` — experiment run: decoded from the bytes

I decoded `C01M0001.obg` with the layout `DqixObg` documents (8-byte header, `u32` tile count at 4,
16-colour palette at 8, 4bpp tiles from 40, screen entries after the tiles).

**Result: 268 of 268 files validate exactly** — mode 0, tile count 1–1024, and a computed length that
equals the file length with no slack. `C01M0001.obg` is 24,598 bytes = 25 × 31 tiles with 719 tiles,
which is the repo's own "200 × 248 with 719 tiles" figure produced from the bytes alone (25 × 8 = 200,
31 × 8 = 248).

So this group is not merely "rendered by the tool": the tile bank, palette, screen grid and entry
bounds all check out. `DqixObg` also records where the layout came from — the game's own loader at
`0203BB3C`.

**What it is:** the minimap tile grid for one map. **What it is not:** a 3D map mesh (those are
`.nsbmd` under `data/map`) and not a texture bank.

**Unlock:** the minimap becomes a documented export, not a special case. The tiles and the grid can
leave the tool as PNG and JSON, and the grid joins the area ids the map exporter already uses.

## `.MBK` — experiment run: refuted as the raster

I compared `C01M0001.MBK` (14,444 bytes) against the decoded `.obg` of the same id (24,598 bytes).

**Result: they are not the same content, and the `.MBK` is not a picture.**

- The sizes differ by 10 KB, against a fixed 32 bytes per tile — a packed raster of the same grid
  would still hold 719 tiles plus a 775-entry screen.
- The file holds **area file names**: `C01M0001.bmdj`, `TEX02.nsbtx`, `A0010.col`, and the build
  machine's path prefix `p\src\data\`.
- It also holds literal fragments of a model and of a texture bank: `BMD0`, `MDL0`, `polymsh` at one
  offset, `TEX0`/`BTX0` in `.MAP`.
- Neither fragment sits at a valid block boundary: the word after `BMD0` gives a size of
  3,254,784,020 against 14,275 remaining bytes. So they are literals inside a coded stream, not real
  blocks.
- The stream is not LZ10 or LZ11 (no `0x10`/`0x11` type byte) and not the GPC method-1 framing the
  repo decodes (the first word would give compression type 5, which is not defined). It keeps long
  literal runs separated by short control gaps: 1 byte between runs 226 times, 2 bytes 124 times,
  3 bytes 88 times in `C01M0001.MBK`.

**What it is not, with evidence:** not the minimap raster, not an image, not a `NARC`, not a script.
**What it probably is:** a coded manifest of the area's resources that also carries a model and a
texture bank. That is consistent with the bytes and is not proof.

**State: unexplained.** The one experiment: find the coding. The names and their order are stable
enough to test a candidate decoder — a correct one must produce `C01M0001.bmdj` and `TEX02.nsbtx` as
whole strings and must end exactly at the last byte. `C01M0000.MBK` (51,158 bytes) and
`C01M0000.MAP` (81,643 bytes) carry the same prefixes, so one decoder covers all three files.

## `.bmmp` — named by group 2

`C01.bmmp` decodes to a script whose string block holds `minimapbg2`, `C01M0001`, `C01M03` — map ids
from the same archive as the `.obg` tiles. The first opcode is `0x69` in all 279 decodable files.
So the placement half of the minimap is a script; what `0x69` does is not decoded.

## `.MBK`/`.MAP` — the second experiment: what the manifest's strings order in

I took the printable runs of both files in byte order and read the bytes between them.

**`C01M0001.MBK` (14,444 bytes), first runs:** `C01M0001.bmdj`, `p\src\`, `\dat`, then `BMD0`,
`MDL0L`. **`C01M0000.MBK` (51,158 bytes):** ` C01M0`, `.bmdj`, `p\src\`, `\data\`, `&A0010.col`,
`&TEX02.nsbtx`.

**Result 1: the strings are not a list of whole names.** In `C01M0000.MBK` the name is cut in two
(`C01M0` then `.bmdj`) and so is the path (`p\src\` then `\data\`); in `C01M0001.MBK` the same name
appears whole. The bytes at the cut are control bytes of a coded stream, not padding.

**Result 2: the order inside the file is name, then path, then resources.** The hexdump at offset 8
of `C01M0001.MBK` reads `38 68 00 90 00 00` then `C01M0001.bmdj` `00` `p\src\` `00` `02 30 31` `00`
`04 78 01 37` `00` `\dat`. So one area's own file name comes first, then the build path in pieces
with the numeric path elements encoded (`02` `30 31` = "01"), then the area's members (`A0010.col`,
`TEX02.nsbtx`), then the embedded `BMD0`/`MDL0` fragments.

**Result 3: there is nothing to check that order against.** `catalog-members-1.tsv` holds no
`minimap.gp2` row, so the archive's own member order is not available here. That is the gap: a
decoder can be tested for whole names and for landing on the last byte, but not yet for member
order.

**State: still unexplained, now with a described record shape** (area name, coded path, resource
names, embedded blocks). It is not a raster, not a `NARC`, not an image, and not a script.

## Ranking note

This page covers 554 files, but the index's disjoint table counts only 271 here: the 283 `.bmmp` are
counted once, under group 2, because their format is the script container. The 268 `.obg` and the
3 `.MBK`/`.MAP` are counted here.
