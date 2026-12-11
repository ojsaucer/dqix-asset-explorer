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

After the palette: the animation names, then the animation records.

**Names** sit in fixed-size slots written over a longer string, so fragments of that string (`eate an
Animation`) survive between names. A name is a run of `a-z`, `0-9` and `_` with at least one
underscore, or the single word `tsuboware` / `taruware`. The number of names must equal the number of
records; that equality is the check, not an assumed slot size.

**Records** are found by trying every even start after the palette and keeping the run that ends at the
end of the file (up to 16 trailing bytes), names a frame that exists at every step, and has a step
order inside its own step count. Each record:

```
u32 steps
u32 order[steps]     // the step that follows
u32 duration[steps]
u32 frame[steps]
```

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

## 3a. Animations, proved on the villager

`n012g.spr` parses to **12 animations**, and they match the published table exactly:

| Name | Steps | Order | Duration | Frames |
| --- | --- | --- | --- | --- |
| `walk_down` | 4 | 1,2,3,0 | 8,8,8,8 | 0,1,2,1 |
| `walk_left` | 4 | 1,2,3,0 | 8,8,8,8 | 6,7,8,7 |
| `walk_up` | 4 | 1,2,3,0 | 8,8,8,8 | 3,4,5,4 |
| `walk_right` | 4 | 1,2,3,0 | 8,8,8,8 | 9,10,11,10 |
| `stand_down` | 1 | 0 | 60 | 1 |
| `stand_l_down` | 1 | 0 | 60 | 12 |
| `stand_left` | 1 | 0 | 60 | 7 |
| `stand_l_up` | 1 | 0 | 60 | 14 |
| `stand_up` | 1 | 0 | 60 | 4 |
| `stand_r_up` | 1 | 0 | 60 | 15 |
| `stand_right` | 1 | 0 | 60 | 10 |
| `stand_r_down` | 1 | 0 | 60 | 13 |

Every `order` is the next step and the last step loops to the first: the loop reads as a cycle on all
twelve. I drew `walk_down` as a four-cell sheet in its own order, `0,1,2,1`, and looked: the figure
shifts stance between the two middle frames and returns, which is a walk, not a cut-out.

**Proved here:** the record layout, the step count, the `order` loop, the `duration` values as stored
(8 on a walk step, 60 on a stand), the `frame` values, and the name list.
**Not proved:** that a duration unit is 1/60 s (the file holds no unit), when a loop stops, and the
meaning of the trailing word some sheets carry after the last record.

## 4. Batch

`tests\v1-01\Invoke-DqixSprCompose.ps1 -All` walks every sheet in `data\ani`:

| Measure | Value |
| --- | --- |
| sheets composed | **1,298** |
| sheets refused | 2, both version 4: `n001a_test.spr` and `dqa_rox.spr` |
| frames walked | 4,260 |
| sheets in the workspace | 1,300 |

The version word is `3` on every readable sheet. The two refusals say `4`, so they are a second version
of the format, and they are left refused on purpose: one is a test sheet and the other has no reader
worth writing for two files. A refusal carries the file name and the version word, so it is visible,
not silent.

## 5. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Invoke-DqixSprCompose.ps1 -File "<ws>\...\ani\d_w004.spr" -Out "$env:TEMP\sword.png" -Scale 8
```

Expected: `frame 0 24x24 parts 4 colors 16 frames 1`.

## 6. Unproved

- The duration unit. The file stores a number and no unit; the wiki infers 1/60 s.
- When a looping animation stops, including when a breaking sheet's shards are removed.
- Version 4: what changed, and whether the two files are worth a reader.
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
