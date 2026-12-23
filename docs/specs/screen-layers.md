# Screen layers: NCGR, NCLR, NSCR

How a DS tile layer is built from a character bank, a palette bank and a screen map. Status: NCGR and
NCLR are implemented and measured on retail files; **NSCR is not measurable in this ROM** — no `RCSN`
stamp exists in the prepared workspace, so its rules come from the DS documentation and the reader, not
from a member.

## 1. The shared Nitro header

All three are block containers:

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | Stamp, stored reversed (`RGCN`, `RLCN`, `RCSN`). |
| 0x04 | 2 | `0xFEFF`. |
| 0x06 | 2 | Version, `0x0100` or `0x0101`. |
| 0x08 | 4 | File size. |
| 0x0C | 2 | Header size, 16. |
| 0x0E | 2 | Block count. |
| 0x10 | 8 × n | Block: stamp and size, data follows. |

Blocks must be contiguous and must cover the file exactly; an unknown or duplicate block is refused.

## 2. NCGR (character bank)

Block `RAHC`: height (u16), width (u16), format (u32), mapping (u32), flags (u32), tiles (u32 size and
u32 offset at +16/+20).

- Format `3` is 4 bits per pixel, format `4` is 8.
- Flag low byte `1` means linear; bit 8 means a VRAM transfer.
- Mapping is one of `0`, `0x10`, `0x100010`, `0x200010`, `0x300010`.
- A tile is 8×8. Tiled order: `tile * 64 + y * 8 + x`; linear order uses the declared width.
- `0xFFFF` dimensions mean "not declared", and the reader uses a 32-tile display row.

## 3. NCLR (palette bank)

Block `TTLP`: format (u32), extended (u32), byte count (u32), offset (u32). A 4bpp bank is 16 colors,
an 8bpp bank 256; each color is BGR555.

Optional block `PMCP` (compressed palettes): bank count (u16) and an index table of u16 bank numbers at
the offset at +4. The reader refuses a bank count that does not match the color data, and a length that
is neither the actual nor the documented complementary size.

## 4. NSCR (screen map)

Block `NRCS`: width (u16), height (u16), mode (u16), format (u16), entry bytes (u32), then the entries.

- Width and height are pixels and must be multiples of 8.
- Mode 0 to 2; format 0 to 2. Affine format 1 needs mode 1 (one 256-color palette).
- Format 0 entries are 2 bytes, stored in **32×32-tile panels**, not whole-image rows. Format 1 is one
  byte per tile; format 2 is two bytes per tile in plain order.
- An entry: tile index bits 0-9, horizontal flip bit 10, vertical flip bit 11, palette bank bits 12-15.
- Drawing: for each entry, take the tile from the NCGR, the 16-color bank named by bits 12-15 from the
  NCLR, and draw 8×8 at the entry position. Index 0 is transparent.

Source: the DS hardware documentation and the tinke/NitroPaint readers the code cites
(`DqixGraphics.ReadNscr`).

## 5. Measured files

| File | Size | SHA-256 | Result |
| --- | --- | --- | --- |
| `data\ani\tmap_field_obj.NCGR` | 1,584 | `0344a79ee27a505bd334923556310de11ecbeec8f2fa55cc238a9385dcc5ee82` | 48 tiles, 4bpp, mapping `0x10`, tiled |
| `data\ani\tmap_field_obj.NCLR` | 552 | `e144a003080748400915cd9c0557bbc6100f424d04235ecbb4faaa6397ecb035` | 16 banks, 4bpp |
| NSCR | — | — | **none in this ROM** |

NCGR header, 0x00-0x1F:
`52 47 43 4e ff fe 01 01 30 06 00 00 10 00 01 00 52 41 48 43 20 06 00 00 ff ff ff ff`.
The version is `0x0101`, and both dimensions are `0xFFFF`, so the reader derives a 32×2 display grid.

## 6. The absence of NSCR, and this game's own screen files

A scan of the whole `UNPACKED` tree found **zero** files or members containing the `RCSN` stamp: not at
file level, not in 24,679 NARC members, not in `.pac`, not in `.gp2`. The game does not use Nitro screen
maps.

It uses three files of its own, beside the Nitro ones in the same `.pac`:

| File | Stamp | Holds |
| --- | --- | --- |
| `.bncg` | `CHAR` | tiles |
| `.bncl` | `PALT` | 256 colors, BGR555 |
| `.bnsc` | `SCRN` | a screen of tile entries |

The published rules (DQIX wiki, `Menu-Backgrounds.md`, confirmed there on 690 screens of the European
release and drawn against screenshots):

| Field | `.bncg` | `.bncl` | `.bnsc` |
| --- | --- | --- | --- |
| +0x04 | tile count u16 | unknown u32 | width in tiles u16 |
| +0x06 | width u16 | — | height in tiles u16 |
| +0x08 | height u16 | colors' size u32 | unknown u16 |
| +0x0A | `0x7C00` (4bpp) or `0x7C01` (8bpp) | — | unknown u16 |
| +0x0C | tiles' size u32 | colors | entries' size u32 |
| +0x10 | tiles | — | entries, row by row |

A screen entry is the DS text-background entry: tile bits 0-9, horizontal flip bit 10, vertical flip
bit 11, palette bits 12-15. A 4bpp tile is 32 bytes and its low nibble is the left pixel.

In this workspace the PAC members hold **149 `SCRN`, 96 `CHAR` and 83 `PALT`**. No count here is 38, so
the catalog's "screen-layer" label does not name this family either; see
`docs/workbench/narc-reader-change-list.md`.

## 7. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$t = [DqixGraphics]::ReadNcgr([IO.File]::ReadAllBytes('<ws>\...\ani\tmap_field_obj.NCGR'))
$p = [DqixGraphics]::ReadNclr([IO.File]::ReadAllBytes('<ws>\...\ani\tmap_field_obj.NCLR'))
$t.Count; $t.Bits; $p.Banks.Count
```

Expected: `48`, `4`, `16`.

## 7a. Composition proved on real screens

Tool: `tests/v1-01/Invoke-DqixBnscCompose.ps1` (compose one screen, or `-All` for the workspace).

| Measure | Value |
| --- | --- |
| `ani\bg_btl3.pac` / `bg_bt.bnsc` | 256×192, 768 tiles, 464 flipped tiles, `bg_bt.bncg` + `bg_bt.bncl` |
| `ani\bg_iilist.pac` / `bg_iilist.bnsc` | item-list parchment: a sack, seeds, a bottle and coins are visible |
| every `.bnsc` in the workspace | **149 composed, 0 failed**, 1,832 flipped tiles in total |

I looked at both PNGs. The battle background is an ornate gold lattice and the item list shows
recognisable objects, so the tile grid, the palette and the flip bits all land on the right pixels. A
wrong nibble order or a wrong flip direction would show as torn or mirrored glyphs, and neither is
visible.

Bits exercised by that run: tile index (0-9), horizontal flip (10), vertical flip (11), palette bank
(12-15), 4bpp nibble order, both tile edges. Bits **not** exercised: 8bpp tiles and the 256-colour
palette path, because no measured pack needed them; the `.bnsc` +0x0A word, which this tool never
reads.

## 8. Unproved

- NSCR: every rule in §4 is untested against a member, because this ROM has none.
- `.bnsc` 8bpp and 256-colour screens: not exercised by the 149 composed screens.
- `.bnsc` +0x0A and `.bncl` +0x04: not read, not explained.
- Which `.bncg` a `.bnsc` uses when its pack holds two; the published note says every one of its 659
  screens fits the largest.
- Sprite composition from NCER cells onto a screen is described in `ncer.md` and is not done by the app.

## For the port

A native implementation must keep the tile index, the two flip bits and the palette bank from the
screen entry, and must draw index 0 as transparent. It must not merge banks or reorder tiles. The app
decodes all three formats and draws a cell into a bitmap; it composes no full screen.

## What a viewer needs

To draw a layer: the tiles (`.bncg` or NCGR), the palette (`.bncl` or NCLR) and the entries (`.bnsc` or
NSCR) with their order. For a game screen, the `.lia` layouts would say where each screen sits, and they
are not read (`lia.md`). A viewer can draw a `.bnsc` whole today from the three files in its pack,
without LIA.
