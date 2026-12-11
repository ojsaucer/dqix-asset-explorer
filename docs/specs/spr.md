# `.spr` sprite files

Format note for the game's own sprite files: **1,300** of them in the workspace (the great majority
under `data\data\ani`), the largest family with no reader. Status: **header and size measured on four
files; the record layout is not decoded.**

## 1. What the bytes show

Every file starts with a 32-byte head and then a block that looks like 4-bit pixels. The tail holds
ASCII labels: the bytes `73 70 72 00 00` (`"spr"`) appear near the end of the smallest files, followed
by small counts.

Head of `al_qu.spr` (494 bytes), 0x00 to 0x1F:

`01 00 03 00 18 00 18 00 04 00 00 00 00 00 00 00 01 00 01 00 00 00 00 00 00 00 00 00 00 00 00 00`

| Offset | Size | Value in `al_qu` | Value in `win0` | Value in `waku` |
| --- | --- | --- | --- | --- |
| 0x00 | 2 | 1 | 1 | 1 |
| 0x02 | 2 | 3 | 3 | 3 |
| 0x04 | 2 | 24 | 8 | 128 |
| 0x06 | 2 | 24 | 8 | 192 |
| 0x08 | 4 | 4 | 1 | 2 |
| 0x0C | 4 | 0 | 0 | 0 |
| 0x10 | 2 | 1 | 0 | 4 |
| 0x12 | 2 | 1 | 0 | 4 |
| 0x14 | 12 | zeros | zeros | zeros |

The words at 0x04 and 0x06 scale with the picture, so they are width and height in pixels. The rest is
not named here.

## 2. Sizes

| File | Size | Width × height | 4bpp bytes | Size − pixels |
| --- | --- | --- | --- | --- |
| `al_qu.spr` | 494 | 24 × 24 | 288 | 206 |
| `win0.spr` | 214 | 8 × 8 | 32 | 182 |
| `d_b000.spr` | 494 | 24 × 24 | 288 | 206 |
| `waku.spr` | 12,478 | 128 × 192 | 12,288 | 190 |

The remainder is 182 to 206 bytes and does not grow with the picture, so it is a fixed set of tables,
not more pixels. Those tables hold the `"spr"` labels seen at the tail.

## 3. Measured anchors

| File | Size | SHA-256 |
| --- | --- | --- |
| `data\data\ani\al_qu.spr` | 494 | `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4` |
| `data\data\ani\win0.spr` | 214 | `28d775c1875d2cf500d133f306dc35a6487369657bffe46eca3179e9d0a763ae` |
| `data\data\ani\waku.spr` | 12,478 | `8b57b4d5a5e1973685265b7c2f0f0c3494b68d30fb43c7ea5987e09625dd102e` |
| `data\data\ani\d_b000.spr` | 494 | `aae85ae0a35bfedfcedbaa0c4fca44249c8dbef7f43495725fbf02a261eec343` |

## 4. What would prove it

A reader that produces one picture and one palette, and the name table that ties a file to the menu
element it draws. The `"spr"` label and the two 1s in the tail are the first clue: the tail is likely a
name plus a count of frames or layers.

## 5. Unproved

- Every field after the width and height.
- Where the palette lives, if there is one.
- The tail tables and the `"spr"` label.
- Whether a file holds one picture or several.

## For the port

Keep `.spr` opaque. The measured head is enough to show a size, nothing more. The app does not read
`.spr`.

## What a viewer needs

A picture needs the pixel block, a palette and the placement table. Only the pixel block and the size
are identified today, so a viewer can show a file name and its dimensions, not an image.
