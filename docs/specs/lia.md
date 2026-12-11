# LIA layout screens

A LIA file is a menu layout: which layers a screen shows and where each one sits. Status: **header
measured; the layer records are not decoded.** The app has no LIA reader, so this is a layout note.

## 1. Where it lives

Eight files under `data\data\ani`: `lay_dama`, `lay_eq`, `lay_glist`, `lay_iie`, `lay_iiu`, `lay_mm`,
`lay_rb`, `lay_sml`. Each is one screen (status, item list, mini-map, equipment and so on).

## 2. Header, as the bytes show

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | `LI5\0`. |
| 0x04 | 4 | Word, `0x1C` in the measured file. |
| 0x08 | 4 | Bytes `NDS\0`. |
| 0x0C | 4 | Word, `0x24C` in the measured file. |
| 0x10 | 4 | Word, `0x4CC`. |
| 0x14 | 4 | Word, `0x50C`. |
| 0x18 | 4 | Word, `0x14`. |

The three words at 0x0C, 0x10 and 0x14 look like section offsets in a file that is only 1,324 bytes
long, and the word at 0x18 is a small count. No field is named here, because nothing decodes them yet.

## 3. Measured case

`data\data\ani\lay_dama.lia`:

| Measure | Value |
| --- | --- |
| size | 1,324 bytes |
| SHA-256 | `6ba8a7dddaad42aa06644d76b0d38f999755e473c41e90ebdefd53c95aa48e68` |
| header 0x00-0x3F | `4c 49 35 00 1c 00 00 00 4e 44 53 00 4c 02 00 00 cc 04 00 00 0c 05 00 00 14 00 00 00`, then zeros |

## 4. What would prove it

A layout record that can be drawn and is seen to match the game screen: for each layer, a position, a
size, and the graphic and palette it uses. Until that exists, no field is named.

## 5. Unproved

- Every field after the `LI5\0` stamp.
- How a layer points at a texture (`NCGR`) and a palette (`NCLR`).
- Whether the file holds its own fonts or references the menu font.

## For the port

Keep the file opaque and store the header words as they are. A later reader can grow from that
without guessing. The app does not read LIA at all.

## What a viewer needs

To draw a screen, a viewer needs the layer list with a rectangle and a graphic for each layer, plus the
palette bank and the tile data. The name pattern (`lay_mm` = mini-map) says which screen each file
holds, so a viewer could show a file name today and a picture only after the layer record is proved.
