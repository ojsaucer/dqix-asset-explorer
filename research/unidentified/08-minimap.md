# Group 8 — Minimap tiles and placement (`.obg`, `.bmmp`)

**Count:** 551 files, 3,466,992 bytes.

| Extension | Files | Bytes | First four bytes | Page |
| --- | ---: | ---: | --- | --- |
| `.obg` | 268 | 3,414,816 | a bitfield word, `0x201C00F7` / `0x101000F7` … | this page |
| `.bmmp` | 283 | 52,176 | script container (`0x10xxxxxx` LZ10, first opcode `0x69`) | group 2 |

**State:** `.obg` explained by the repository's own working preview; `.bmmp` explained by group 2.
Neither has a magic in the file, so both stayed unidentified.

## Where they sit

One parent for both: `data/pack_lv5/minimap.gp2` (GPC2). The members are named by map or area id —
`C01M0001.obg`, `C01M1401.obg`, `barhp.obg`, `barmp.obg`, `name0.obg`, and `C01.bmmp`,
`C01M14.bmmp`, `M09.bmmp`. Beside them sit three more members: `C01M0000.MBK`,
`C01M0001.MBK` and `C01M0000.MAP` (group 13, unexplained).

## What the parent says about the member

GPC2 table: name CRC, offset, stored length, plus the name block. The name carries the map id and
the extension. `bmmp` members also appear one level up, keyed by area (`C01`, `M09`), which is what
a placement list for an area would look like.

## Evidence

1. **The repository already previews `.obg`.** `docs/workbench/fresh-user-acceptance-2026-10-20.md`
   (§ Maps) records `data\pack_lv5\minimap.gp2 > barhp.obg` selected and
   `C01M0001.obg` "previewed at 200 x 248 with 719 tiles". `docs/workbench/completion-status.md`
   says the same for `C01M0001.obg`, and `DqixAreaScenes`/`DqixMapGeometryExport` carry the source
   pattern `^data\pack_lv5\minimap\.gp2 > [^>]+\.obg$`. A file the tool renders is not an unknown
   file.
2. **The count matches the report's own unresolved-source count.** The same acceptance doc says
   "`TEXTURE_EXPORT` contains **268** `.obg` files" — the exact count this pass found.
3. **The first four bytes are a bitfield, not a magic.** The top values `0x201C00F7` (18),
   `0x101000F7` (9), `0x201C0089` (14), `0x10100089` (7) share a `0x…00F7` / `0x…0089` tail and vary
   in the high half. A magic would not change across a group; a size or flag field does. A small
   file (80 bytes) shows the word, then a run of offsets and then a short table, which is what a
   tile grid with a header looks like.
4. **`.bmmp` is the placement half.** `C01.bmmp` decodes to a script whose string block holds
   `minimapbg2`, `C01M0001`, `C01M03` — map ids from the same archive as the `.obg` tiles.

## What it is, and what it is not

**It is** the minimap: `.obg` the tile grid of one map, `.bmmp` the list that says which tiles or
resources go where for the area.

**It is not** a 3D map mesh (those are `.nsbmd` under `data/map`), not a texture (`BTX0`), and not
a package. It is also not a shortcut to the main map geometry: the minimap is a separate 2D
artefact with its own grid.

## What a reader gains

The minimap is already the most visible working feature of the map path. Naming this group in the
coverage report moves 268 files out of "unidentified" without a line of new code, and gives the
minimap a stated relationship to the area ids the map exporter already uses.

## What still keeps it unidentified in the report

There is no signature to test: the family map is extension-based and has no `.obg`, and the first
four bytes are not a constant. A magic list will never catch it; only the name rule
(`*.obg` under `minimap.gp2`) will.

## The one experiment that settles it

Reproduce the tool's own 200 × 248 × 719-tile result for `C01M0001.obg` from the bytes alone and
write the tile table out. If the header word's low byte and the offset run give the same grid, the
file format is documented rather than merely rendered.
