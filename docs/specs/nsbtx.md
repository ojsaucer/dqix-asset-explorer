# NSBTX (BTX0) texture bank

Format spec for the standalone texture bank. Status: implemented and verified on the retail members of
the supported ROM (2026-12-11). A model (`NSBMD`) can carry the same TEX0 block inside itself; this
spec covers the case where the texels live in their own file, which is how map archives store them.

Little-endian. Offsets are bytes from the start of the file unless the text says otherwise.

## 1. Container header

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | `BTX0`. |
| 0x04 | 2 | Byte-order marker `0xFEFF`. |
| 0x06 | 2 | Version. `1` in every file measured. |
| 0x08 | 4 | File size. Equals the real length; the reader refuses a mismatch. |
| 0x0C | 2 | Header size. `0x10`. |
| 0x0E | 2 | Section count, 1 to 16. |
| 0x10 | 4 × n | Section offsets. Each is read, bounds-checked, and its four bytes are compared with `TEX0`. |

At least one section must start with `TEX0`; the first such section is the texture section the reader
uses.

## 2. TEX0 section

Offsets are from the start of the `TEX0` word.

| Offset | Size | Meaning | Read by this tool |
| --- | --- | --- | --- |
| +0x00 | 4 | `TEX0`. | yes |
| +0x04 | 4 | Section size, at least 0x3C, must fit in the file. | yes |
| +0x0E | 2 | Texture dictionary offset, from the `TEX0` word. | yes |
| +0x14 | 4 | Texel block offset, from the `TEX0` word. | yes |
| +0x34 | 4 | Palette dictionary offset, from the `TEX0` word. | yes |
| +0x38 | 4 | Palette block offset, from the `TEX0` word. | yes |

### Texture dictionary

At `TEX0 + dictionaryOffset`:

| Offset | Size | Meaning |
| --- | --- | --- |
| +0 | 1 | Count of entries. |
| +1 | 3 | Not used. |
| +4 | 2 | Entry size. Must be `8`. |
| +6 | 2 | Names offset, from the dictionary start. |

Each entry is 8 bytes of parameters:

```
format   = (parameters >> 26) & 7
width    = 8 << ((parameters >> 20) & 7)      // 8, 16, 32, ... 1024
height   = 8 << ((parameters >> 23) & 7)
offset   = (parameters & 0xFFFF) * 8          // from the texel block
```

Texels start at `TEX0 + texelBlock + offset`. Names are NUL-separated and padded to 4 bytes; entry *i*
takes the *i*-th name.

### Palette

The palette dictionary at `TEX0 + paletteDictionaryOffset` has the same header shape, count byte at
+1, entry size `4` at the data offset, and 16-byte names after the records. Each 4-byte record holds a
u16 offset in 8-byte units **from the palette block base** (`TEX0 + paletteBlock`) and a u16 that is
zero in the measured files. The palette itself is 2-byte BGR555 entries starting at
`TEX0 + paletteBlock + (recordOffset << 3)`. A texture names no palette of its own: the model's
material pairing names both the texture and the palette, and that name is the binding.

## 3. Measured case

Member `p_h175a.nsbtx` of `data\pack_lv5\chara_pc.gp2` (SHA-256 of the archive
`7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`), decoded with
`DqixGpcVerifier.Read`:

| Measure | Value |
| --- | --- |
| decoded size | 1,220 bytes |
| SHA-256 of the decoded file | `aa67019ca9723f71c6d7dda16c0d1407a04f64ed38ce119e04968f8a1cd95067` |
| header bytes 0x00-0x1F | `42 54 58 30 ff fe 01 00 c4 04 00 00 10 00 01 00 14 00 00 00 54 45 58 30 b0 04 00 00 00 00 00 00 80 00 3c 00` |
| magic / order / version | `BTX0` / `0xFEFF` / 1 |
| declared size | 1,220 = real length |
| header size / section count | 16 / 1 |
| section 0 | offset 20, starts with `TEX0` |
| TEX0 size | 1,200 (1,220 − 20) |
| dictionary offset (+0x0E) | 60 |
| texel block (+0x14) | 144 |
| palette dictionary (+0x34) / block (+0x38) | 1,168 / 1,168 |

Second case, the hair bank `d_h030a.nsbtx` of `chara_pd.gp2` (SHA-256
`4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`), 2,244 bytes, SHA-256
`f4efd9bee9ade13402096602886b9bbc0d506d524571b0e1a8684163dc5860bb`: one `TEX0` at 0x14, texture
`d_h030a_00` (format 3, 64×64, texel block +0x90), palette dictionary +0x68 with one `d_h030a_00_pl`
record whose offset is 0, palette block +0x890. Reading the palette at `TEX0 + 0` (the old reader
bug) returned TEX0 header bytes as colours; at `TEX0 + 0x890` it decodes the brown gradient
`0443, 0443, 0864, ... 2D8F` (RGB 24,16,8 to 120,96,88).

## 4. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$a = [DqixGpcVerifier]::Read([IO.File]::ReadAllBytes('<workspace>\...\pack_lv5\chara_pc.gp2'))
$b = ($a.Members | Where-Object { $_.Name -eq 'p_h175a.nsbtx' }).Data
$n = [DqixNsbtx]::Read($b, 'p_h175a.nsbtx')
$n.Size; $n.SectionCount; $n.TexOffset
```

Expected: `1220`, `1`, `20`.

## 5. Limits

- Only the first `TEX0` section is used. No retail file measured has two.
- Formats 0 to 7 are accepted by the field rule; the decode of each format is the model reader's
  (`DqixModelResources`), and a format that does not decode is exported as a named missing image, never
  as a guess.
- Names are matched case-sensitively for the model-to-bank binding, because the game compares raw
  16-byte names.

## For the port

A native implementation must keep the texel block and the palette block separate, and index texels
through the palette named by the material, not by table order. Palette entry 0 is transparent only
where the format says so; the app does not invent it.
