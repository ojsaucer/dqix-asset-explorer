# NSBCA (BCA0) skeletal animation

Format spec for skeletal clips: the container, the `JNT0` section, one animation per node, and the
rotation-as-index rule. Status: implemented and verified on a retail member (2026-12-11). The model it
binds to is `nsbmd.md`.

## 1. Container

Same 16-byte header as the model and texture containers, except the version is 1:

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | `BCA0`. |
| 0x04 | 2 | `0xFEFF`. |
| 0x06 | 2 | Version. Must be 1. |
| 0x08 | 4 | File size. Must equal the real length. |
| 0x0C | 2 | Header size, `0x10`. |
| 0x0E | 2 | Section count. |
| 0x10 | 4 × n | Section offsets. The first is `JNT0`; its size is at +4. |

## 2. JNT0

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 4 | `JNT0`. |
| +0x04 | 4 | Section size. |
| +0x08 | 4 | Animation dictionary offset (relative to `JNT0`). |

**Dictionary.** One dummy byte, count (u8, at +1), total size (u16, +2), Patricia tree, data offset
(u16, +6). At the data offset: entry size (u16), info size (u16), then the entries and their 16-byte
names. The animation dictionary's entries are 4-byte offsets; the Patricia tree is skipped.

**Animation.** Each entry points at an animation record in the same section. The record holds the frame
count, the track list, a pivot matrix table and a basis matrix table. Tracks, matrices and samples are
all bounded inside `JNT0`, so a truncated file is refused before any sample is read.

## 3. The rules that matter

- **A rotation is an index, not an angle.** Each rotation sample is a small integer that selects a
  matrix from the animation's pivot or basis table. The file stores no angle, so a reader that reports
  an angle invents one. The tool exports the index and the table it selects (`RotationIsPivot`).
- **Pivot matrices.** A pivot entry is 6 bytes: flags (u16), then signed 1.12.4 fixed-point values `a`
  and `sigma`. The low nibble picks one of the 3x3 matrix shapes; `a` and `sigma` fill two of its
  entries, the unit entry is `+1` unless flag `0x10` negates it, and the two derived values are
  `c = ±sigma` (negated by flag `0x20`) and `d = ±a` (negated by flag `0x40`). This matches the decomp
  `NSBXX.h` `PivotMatrix` and `GetMatrixFromIndex`. Example: shape 4 with `a = 0`, `sigma = 1`, no sign
  flags yields `[0 0 -1; 0 1 0; 1 0 0]`.
- **Basis matrices.** A basis entry is 10 bytes: five signed int16 words holding six 13-bit 1.0.12 values
  (decomp `NSBXX.h` `BasisMatrix.data[5]`). Rows 0 and 1 of the 3x3 matrix take six entries in order
  `[0][0], [0][1], [0][2], [1][0], [1][1], [1][2]`: the first five are the high 13 bits of the five words
  (`word >> 3`), and the sixth (`[1][2]`) is the five low 3-bit groups packed with `data[4]`'s low bits
  first, then `data[0]`..`data[3]`'s, read as a signed 13-bit value (`(short)(run << 3) >> 3`). Row 2 is
  the cross product of rows 0 and 1. The reader stores a pivot entry as the row-major listing
  `m0..m8`, and a basis entry as the column-major listing `m0,m3,m6,m1,m4,m7,m2,m5,m8`.
  `MatrixFromTRS` builds the WPF matrix with rows `(r0,r3,r6), (r1,r4,r7), (r2,r5,r8)`. On the retail
  `md0201m.nsbca` all 8 frames of pivot and basis matrices come out orthonormal with determinant +1.
- **Pivot padding.** The pivot table is padded to 4 bytes, so its byte size is not a multiple of six.
  The count that is read is the count the samples actually reference.
- **Channels.** A node track can carry translation, rotation and scale. A channel that stays constant
  is reported as constant, not as a one-frame sample.
- **Rate.** The file stores frames and no rate. The tool uses 60 Hz, the rate the rest of the codebase
  reads, and marks the rate as assumed.

## 4. Measured case

Member `md0210m.nsbca` of `data\pack_lv5\chara_pd.gp2`:

| Measure | Value |
| --- | --- |
| decoded size | 1,868 bytes |
| SHA-256 | `a968e84ed08cf77704ec6e6ce731078eb97cbef90c9df8a99ef34d3399c48069` |
| header 0x00-0x1F | `42 43 41 30 ff fe 01 00 4c 07 00 00 10 00 01 00 14 00 00 00 4a 4e 54 30 38 07 00 00 00 01 28 00` |
| magic / order / version | `BCA0` / `0xFEFF` / 1 |
| declared size | 1,868 = real length |
| header size / sections | 16 / 1 |
| `JNT0` offset / size | 20 / 1,848 |
| frames | 8 |
| exported channels | 92 (translation, rotation and scale per node) |
| node0 rotation indices | 0, 1, 1, 1, ... (indices into the matrix table) |

## 5. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$a = [DqixGpcVerifier]::Read([IO.File]::ReadAllBytes('<workspace>\...\pack_lv5\chara_pd.gp2'))
$b = ($a.Members | Where-Object { $_.Name -eq 'md0210m.nsbca' }).Data
$c = [DqixAnimationFormats]::Read('nsbca', $b, 'md0210m.nsbca')
$c.Frames; $c.Channels.Count
```

Expected: `8`, `92`.

## 6. Unproved

- The 60 Hz rate is an assumption. Nothing in the file states a rate.
- Blend behaviour between two clips (cross-fade weight, priority) is a runtime decision and is not in
  the file.
- No blending or cross-fade has been played back. Stage 1 samples one clip (`md0201m.nsbca`, frame 1)
  through the DAE skin and native-rig bone paths for the assembled player preview; the claim is that the
  clip decodes to the stored samples and matrices, not that a given engine draws every frame the same.

## For the port

A native implementation must keep each rotation sample as an index into the pivot or basis table and
choose the table from the per-frame flag. The app exports the index and the matrix, assumes 60 Hz and
does not blend two clips.
