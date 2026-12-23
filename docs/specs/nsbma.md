# NSBMA (BMA0) material colour animation

Format spec for material colour and polygon alpha over time. Status: implemented and verified on a retail
member (2026-12-11). This is the format apicula does not read at all.

## 1. Container and MAT0

`BMA0` header, same 16-byte shape as `BCA0`: stamp, `0xFEFF`, version 1, file size equal to the real
length, header size `0x10`, section count, section offsets. The one section is `MAT0`; its size is at
+4. The animation dictionary sits at `MAT0 + 8`.

**Animation record.** Stamp `M\0AM`, frame count (u16) at +4, then a material dictionary at +8 whose
entry size is `0x14`: five u32 info words per material.

| Word | Channel |
| --- | --- |
| 0 | diffuse |
| 1 | ambient |
| 2 | emission |
| 3 | specular |
| 4 | polygon alpha |

**Info word.** Bit 29 set means constant: the value is in the low 16 bits. Bit 29 clear means sampled:
the low 16 bits are an offset relative to the `MAT0` section, bits 16 to 28 hold the last interpolated
frame, and bits 30 and 31 hold a step code, where the step is `1 << code`.

- A colour sample is 2 bytes, BGR555, expanded to three bytes of RGB.
- An alpha sample is 1 byte.
- A sampled channel stores one value every `step` frames, up to and including the last interpolated
  frame. The tool exports the stored samples, not a blended value.

## 2. Measured case

Member `ev001_kenhikari.nsbma` of `data\effect\ev001_kenhikari.pac`:

| Measure | Value |
| --- | --- |
| decoded size | 1,096 bytes |
| SHA-256 | `2e94a479541e21b2b8cb05ff79041a128025e8c788753d4d16de626a7462f422` |
| header 0x00-0x1F | `42 4d 41 30 ff fe 01 00 48 04 00 00 10 00 01 00 14 00 00 00 4d 41 54 30 34 04 00 00 00 01 28 00` |
| magic / order / version | `BMA0` / `0xFEFF` / 1 |
| declared size | 1,096 = real length |
| header size / sections | 16 / 1 |
| `MAT0` offset / size | 20 / 1,076 |
| frames | 37 |
| channels | 65 (13 materials × 5 words) |
| unsupported channels | 0 |
| `Material13` diffuse | constant `255, 255, 255` |
| `Material13` ambient | constant `74, 74, 74` |
| `Material13` emission, specular | constant `0, 0, 0` |

## 3. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$pac = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes('<workspace>\...\effect\ev001_kenhikari.pac'))
$b = ($pac | Where-Object { $_.Name -eq 'ev001_kenhikari.nsbma' }).Data
$c = [DqixAnimationFormats]::Read('nsbma', $b, 'ev001_kenhikari.nsbma')
$c.Frames; $c.Channels.Count; ($c.Channels | Where-Object { $_.Unsupported }).Count
```

Expected: `37`, `65`, `0`.

## 4. Unproved

- The runtime blends between stored samples. That blend is not in the file, and the tool does not invent
  it: an exported clip holds the stored samples only.
- GBATEK's page for this format is speculative; the field order above comes from the game's own data and
  from the reader's accepted files, not from a vendor document.
- The rate and playback are not in the file.

## For the port

A native implementation must apply colour and polygon alpha per material per frame, and must choose and
state its own blend between stored samples, because the file holds samples only. The app exports the
stored samples without blending.
