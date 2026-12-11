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
| 0x04 | 4 | Word, `0x1C` in all eight files. |
| 0x08 | 4 | Bytes `NDS\0`. |
| 0x0C | 4 | First section offset, relative to 0. |
| 0x10 | 4 | Second section offset. |
| 0x14 | 4 | Third section offset. |
| 0x18 | 4 | Word, `0x14` in all eight files. |

All eight files share the first nine bytes and the word at 0x18. The three offsets ascend and fit a
file that ends at most a few bytes after the third one, so the file is four sections: the header, then
three sections. For `lay_dama.lia` they are `0x1C`, `0x24C`, `0x4CC`, `0x50C`, and the file ends at
`0x52C` (1,324). The contents of the three sections are not decoded.

## 3. Measured case

`data\data\ani\lay_dama.lia`:

| Measure | Value |
| --- | --- |
| size | 1,324 bytes |
| SHA-256 | `6ba8a7dddaad42aa06644d76b0d38f999755e473c41e90ebdefd53c95aa48e68` |
| header 0x00-0x3F | `4c 49 35 00 1c 00 00 00 4e 44 53 00 4c 02 00 00 cc 04 00 00 0c 05 00 00 14 00 00 00`, then zeros |
| section starts | `0x1C`, `0x24C`, `0x4CC`, `0x50C` |

The eight screens, with their three section offsets:

| File | Size | 1st | 2nd | 3rd |
| --- | --- | --- | --- | --- |
| `lay_dama` | 1,324 | `0x24C` | `0x4CC` | `0x50C` |
| `lay_eq` | 1,282 | `0x24C` | `0x4A4` | `0x4E4` |
| `lay_glist` | 1,492 | `0x24C` | `0x56C` | `0x5AC` |
| `lay_iie` | 3,452 | `0x658` | `0xCE8` | `0xD28` |
| `lay_iiu` | 1,450 | `0x2A0` | `0x548` | `0x588` |
| `lay_mm` | 834 | `0x188` | `0x2F0` | `0x330` |
| `lay_rb` | 2,164 | `0x3F0` | `0x800` | `0x840` |
| `lay_sml` | 1,856 | `0x310` | `0x6D0` | `0x710` |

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
