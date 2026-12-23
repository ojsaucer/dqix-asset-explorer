# NSBTP (BTP0) texture pattern animation

Format spec for a texture flipbook: which texture and palette a material uses at each frame. Status:
measured on a retail member (2026-12-11), reached through a NARC inside a NARC.

## 1. Container

`BTP0` header, same 16-byte shape as `BCA0`: stamp, `0xFEFF`, version 1, file size (must equal the real
length), header size `0x10`, section count, section offsets. The one section is `PAT0`, size at +4.

## 2. PAT0

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 4 | `PAT0`. |
| +0x04 | 4 | Section size. |
| +0x08 | 4 | Animation dictionary offset. |

Animation dictionary: offset entries (4 bytes each), one per material.

**Animation record** (per material):

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 4 | Stamp `M\0PT`. |
| +0x04 | 2 | Frame count, 1 to 4096. |
| +0x06 | 1 | Texture name count. |
| +0x07 | 1 | Palette name count. |
| +0x08 | 2 | Offset to the texture name table. |
| +0x0A | 2 | Offset to the palette name table. |
| +0x0C | 4 | Track dictionary offset (8-byte entries). |

A track entry is: key count (u32), two bytes unused, key table offset (u16, relative to the animation
start). A key is 4 bytes: frame (u16), texture index (u8), palette index (u8).

**Rules.** Keys must ascend and stay below the frame count. Each index must be inside its name table.
Every material in one file must agree on the frame count. A key holds until the next key, so the reader
expands each track to one value per frame before export.

## 3. Where the members live

`BTP0` is not at file level and not inside `.pac` or `.gp2`. It sits inside `NARC` containers: the
seven `.nsarc` files in `data\bin` and the 2,683 `.chr` files in `data\chara` and `data\chara_sub`.
The census found **47** `BTP0` members in the prepared workspace, and they all live in NARCs.

## 4. Measured case

Member `eb0420.nsbtp` of `eb0420.chr`, which is a member of `data\bin\btarc.nsarc` (a NARC inside a NARC, depth 2):

| Measure | Value |
| --- | --- |
| decoded size | 220 bytes |
| SHA-256 | `230134b5ee8f015d3b6a4d5667e871eb545ad425ab5ec47c94519ba38a4b4913` |
| header 0x00-0x1F | `42 54 50 30 ff fe 01 00 dc 00 00 00 10 00 01 00 14 00 00 00 50 41 54 30 c8 00 00 00 00 01 28 00` |
| magic / order / version | `BTP0` / `0xFEFF` / 1 |
| declared size | 220 = real length |
| header size / sections | 16 / 1 |
| `PAT0` offset / size | 20 / 200 |
| frames | 9 |
| channels | 2 (texture and palette index) |
| target | `para_obj2` |
| texture names | `eb0420_21`, `eb0420_22` |
| texture index per frame | 0, 0, 1, 0, 1, 0, 1, 0, ... |

The palette index follows the texture index in this file, which is why the two channels look the same.

## 5. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixNarcCensus.ps1 -DumpBtp0 "$env:TEMP\btp0.bin"
. .\scripts\CompileAll2.ps1
$b = [IO.File]::ReadAllBytes("$env:TEMP\btp0.bin")
$c = [DqixAnimationFormats]::Read('nsbtp', $b, 'btarc.nsarc/eb0420.chr/eb0420.nsbtp')
$c.Frames; $c.Channels.Count
```

Expected: `9`, `2`.

## 6. Unproved

- The two unused bytes in a track entry are not explained.
- Only one member was measured. 46 more exist, and none is decoded into a picture here.
- Frame rate and playback are not in the file.

## For the port

Read the record as a per-material, per-frame pair of indices. A native implementation must apply the
key at or before the frame, not blend two keys, because the file stores discrete choices. The app
currently expands keys to one value per frame and exports them; it does not draw the result.
