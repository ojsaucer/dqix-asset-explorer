# NSBTA (BTA0) texture-coordinate animation

Format spec for texture scale, rotation and translation. Status: implemented and verified on a retail
member (2026-12-11). Scale and rotation stay undecoded, and this spec says so.

## 1. Container

`BTA0` header, same 16-byte shape as `BCA0`: stamp, `0xFEFF`, version 1, file size (must equal the real
length), header size `0x10`, section count, section offsets. The one section is `SRT0`, with its size at
+4. Section offset in the measured file: `0x14`.

## 2. SRT0

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 4 | `SRT0`. |
| +0x04 | 4 | Section size. |
| +0x08 | 4 | Animation dictionary offset (relative to `SRT0`). |

The dictionary is the Nitro one: dummy byte, count (u8 at +1), total (u16 +2), data offset (u16 +6), then
entry size and info size, the entries, and 16-byte names. The animation dictionary's entries are 4-byte
offsets.

**Animation record.** Each animation holds the frame count (u16) and a track dictionary at +8 whose entry
size is `0x28`. One entry is one material's five channels, 8 bytes each:

| Channel | Meaning | State |
| --- | --- | --- |
| 0 | texture rotation or scale | undecoded |
| 1 | texture rotation or scale | undecoded |
| 2 | texture scale | undecoded |
| 3 | U translation | decoded |
| 4 | V translation | decoded |

**Channel word.** keys (u16), flags (u16), payload (u32).

- Flag `0x1000`: sampled. `keys` equals the frame count; the payload is an offset from the animation
  start; each sample is a signed 1.10.5 fixed-point value (divide by 32).
- Any other flag: constant. The payload holds the value and no samples follow.

Channels 0 to 2 carry flags such as `0x2000` and `0x3000` in retail files. No published parser decodes
them, so the tool names them unsupported and passes the raw flag through. It does not write zero.

## 3. Measured case

Member `ev001_kenhikari.nsbta` of `data\effect\ev001_kenhikari.pac`:

| Measure | Value |
| --- | --- |
| decoded size | 244 bytes |
| SHA-256 | `31a91eb72e48e405eaacfb5b7b0443e259a5a6c481fac909e96603d9d36539b0` |
| header 0x00-0x1F | `42 54 41 30 ff fe 01 00 f4 00 00 00 10 00 01 00 14 00 00 00 53 52 54 30 e0 00 00 00 00 01 28 00` |
| magic / order / version | `BTA0` / `0xFEFF` / 1 |
| declared size | 244 = real length |
| header size / sections | 16 / 1 |
| `SRT0` offset / size | 20 / 224 |
| frames | 37 |
| channels | 5 |
| unsupported channels | 4 (flags `0x3000`, `0x3000`, `0x2000`, and the constant V) |
| target | `Material2` |
| U translation | sampled value `1900.8125` |

## 4. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$pac = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes('<workspace>\...\effect\ev001_kenhikari.pac'))
$b = ($pac | Where-Object { $_.Name -eq 'ev001_kenhikari.nsbta' }).Data
$c = [DqixAnimationFormats]::Read('nsbta', $b, 'ev001_kenhikari.nsbta')
$c.Frames; $c.Channels.Count
```

Expected: `37`, `5`.

## 5. Unproved

- The meaning of channels 0 to 2 is not proved. Published parsers do not decode them.
- The unit of a U or V translation is a texture-coordinate unit after the 1.10.5 divide; the tool does
  not say how a given renderer wraps it.
- Rate, blending between clips and playback are not in the file.

## For the port

A native implementation must apply the U and V samples per material per frame as a texture-coordinate
transform. Channels 0 to 2 must stay unknown, not zero. The app marks them unsupported and passes the
raw flag through.
