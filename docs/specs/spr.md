# `.spr` sprite sheets

Sprite sheets: villagers, monsters on the field, pots and barrels, and every item icon. Status:
**decoded and drawn** (2026-12-11). The layout follows the DQIX wiki `Sprites.md`, confirmed there on
1,314 of 1,316 European sheets, and is re-proved here on this ROM.

## 1. Layout

Little-endian.

| Offset | Type | Meaning |
| --- | --- | --- |
| 0x00 | u16 | Frame count. |
| 0x02 | u16 | Version, `3`. |
| 0x04 | — | The frames, back to back. |

A frame:

| Field | Type | Meaning |
| --- | --- | --- |
| width | u16 | Pixels. |
| height | u16 | Pixels. |
| part count | u16 | Parts in the frame. |
| zero | u16 | `0` on every measured frame. |

A part:

| Field | Type | Meaning |
| --- | --- | --- |
| x, y | s16 each | Top-left corner inside the frame. May be negative. |
| width power | u16 | Width is `8 << power`, so 8, 16, 32 or 64. |
| height power | u16 | Same for height. |
| pixels | `w*h/2` bytes | 4bpp, one row at a time, low nibble is the left pixel. |

After the last frame: a u32 colour count, then that many BGR555 colours. **Index 0 is transparent.** A
pixel index past the count draws nothing. Bit 15 of a colour is ignored.

After the palette: animation names and records, not read here.

## 2. The frames are not one image

A sheet is a list of frames built from parts, not a strip of equal tiles. The header's second word is
the version, not a stride; the frame header's word at +6 is zero; and the parts carry their own sizes.
That is why the part walk lands exactly on the palette count word.

## 3. Measured and drawn

| File | Frames | Frame 0 | Parts | Colors | SHA-256 |
| --- | --- | --- | --- | --- | --- |
| `data\ani\d_w004.spr` (copper sword) | 1 | 24×24 | 4 | 16 | `9143daed2da402912e2624ec73fdca8202cc4c3ac910c3a36ff885be3f564687` |
| `data\ani\d_i001.spr` (medicinal herb) | 1 | 24×24 | 4 | 16 | `0d52ce58fe11acf2d249de454ccc5c9fc4018ca0d409bb260619ee76d7168db1` |
| `data\ani\n012g.spr` (villager) | 16 | 32×40 | 2 | 16 | `d02a9d903e31b3002d98b8bf29b4280c3ccc26493b5eae9379a80d39ddf6b6dd` |

I drew all three and looked at them:

- the copper sword is a brown-hilted blade across the icon, tip down-left;
- the herb is green leaves over a tan root with two red berries;
- the villager is an old woman in a purple and blue robe, head and body in the right places.

Two icons and one character: a wrong part position, a wrong nibble order or a wrong palette would show
as a torn or headless figure, and none does.

## 4. Batch

`tests\v1-01\Invoke-DqixSprCompose.ps1 -All` walks every sheet in `data\ani`:

| Measure | Value |
| --- | --- |
| sheets composed | **1,297** |
| sheets refused | 1 (`n001a_test.spr`, version 4 — an unused test sheet) |
| frames walked | 4,259 |
| sheets in the workspace | 1,300 (1,298 in `data\ani`, 2 elsewhere) |

## 5. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Invoke-DqixSprCompose.ps1 -File "<ws>\...\ani\d_w004.spr" -Out "$env:TEMP\sword.png" -Scale 8
```

Expected: `frame 0 24x24 parts 4 colors 16 frames 1`.

## 6. Unproved

- The animation records (names, steps, order, duration, frame). The wiki marks `order` and the duration
  unit as inferred; nothing here touches them.
- Whether a pixel index past the palette count should be transparent or the previous colour; the tool
  draws nothing.
- `n001a_test.spr` (version 4) and the two `.spr` files outside `data\ani`.
- Bit 15 in a palette colour is ignored, not explained.

## For the port

A native implementation must place each part at its signed position, draw 4bpp with the low nibble on
the left, and treat palette index 0 as transparent. It must not treat a sheet as one image or infer a
pitch. The app does not read `.spr` yet; the test script is the only reader.

## What a viewer needs

Frame 0 alone gives every 24×24 item icon, and a frame index gives each walk step of a villager. A
viewer needs a frame picker, the palette already in the file, and nothing else.
