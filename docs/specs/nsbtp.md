# NSBTP (BTP0) texture pattern animation

Format spec for a texture flipbook: which texture and palette a material uses at each frame. Status:
rules are implemented and the reader accepts retail files, but **no member was measured this session**,
so the numbers below are structural, not from a counted run.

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

`BTP0` is not at file level and not inside `.pac` or `.gp2`. A byte scan of `UNPACKED` found the stamp
in `data\bin\btarc.nsarc` and in `.chr` character archives (`data\chara_sub\s224a.chr`,
`data\effect\b018010.chr`). Those are `NARC` containers (`4E 41 52 43`, version `0x0100`), and the app
does not open NARC at file level yet. That is why this spec has no measured member.

## 4. Reproduce (when a member is available)

```powershell
. .\CompileAll2.ps1
$c = [DqixAnimationFormats]::Read('nsbtp', [IO.File]::ReadAllBytes('<path>\x.nsbtp'), 'x.nsbtp')
$c.Frames; $c.Channels.Count
```

## 5. Unproved

- No retail member was decoded this session. The reader's checks are the only evidence, and they come
  from files it accepted, not from a counted run in this report.
- The two unused bytes in a track entry are not explained.
- Frame rate and playback are not in the file.

## For the port

Read the record as a per-material, per-frame pair of indices. A native implementation must apply the
key at or before the frame, not blend two keys, because the file stores discrete choices. The app
currently expands keys to one value per frame and exports them; it does not draw the result.
