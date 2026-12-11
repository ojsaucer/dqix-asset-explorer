# The `.col2` record layout

Target of this pass: a record layout for the collision body that explains every section of every one
of the 1,178 `.col2` files, and the wording that the map report gets wrong about `BMBL`.

**Result in one line:** the header, the triangle list (section 1) and the last block (section 5) are
**proven on 1,178 of 1,178 files**; sections 2, 3 and 4 are **not** proven, and five candidate layouts
for them fail. Nothing here is named from a hunch: every claim below carries the count it was tested
on.

## 0. Start point: what the earlier pass left

I did not re-run the settling experiment. I took these results as given and re-checked them in the same
pass so the counts below rest on one traversal:

| Earlier result | Re-checked this pass |
| --- | --- |
| 1,178 of 1,178 decode as LZ10, first word `3` | confirmed: 1,178/1,178 decode, word `0` is `3` in 1,178/1,178 |
| word `0x24` = 60 | confirmed: 1,178/1,178 |
| offsets ascending | confirmed and strengthened: `60 <= w(0x28) <= w(0x2C) <= w(0x30) <= w(0x38) <= fileLength` in **1,178/1,178** |
| section 1 is 6-byte triples in only 206 of 1,178 | reproduced exactly: section 1 is divisible by 6 in **206/1,178** |
| `C01A0000.col2` section 1 = 12,124 B, values −17,149 … 26,691 | confirmed: −17,149 … 26,691 is the range of the whole decoded file |
| "not a vertex triple stream" | **withdrawn** — it is a vertex stream, in records of 28 bytes, not 6 (section 2) |

## 1. The header, 60 bytes

| Offset | Type | Meaning | Count |
| --- | --- | --- | --- |
| `0x00` | `u32` | resource type, `3` | 1,178/1,178 |
| `0x04` | `u32` | 0…5, not decoded | 6 distinct values |
| `0x08`–`0x18` | — | not decoded. Values reach `4.3e9`; they are not offsets, not counts, and not floats | — |
| `0x14` | `u32` | **triangle count** (`n1`) | proven, section 2 |
| `0x1C` | `u32` | 12, 18, 59, 42 … — looks like two grid dimensions | not proven |
| `0x20` | `u32` | second of the pair at `0x1C` | not proven |
| `0x24` | `u32` | **60**: section 1 starts here, so this is the header size | 1,178/1,178 |
| `0x28` | `u32` | offset of section 2 | ascending, 1,178/1,178 |
| `0x2C` | `u32` | offset of section 3 | ascending |
| `0x30` | `u32` | offset of section 4 | ascending |
| `0x34` | `u32` | **record count of section 5** | proven, section 4 below |
| `0x38` | `u32` | offset of section 5; the file ends after it | 1,178/1,178 |

So the body is: a 60-byte header, five sections, and nothing after the last one. Sections are
`[60, w28) [w28, w2C) [w2C, w30) [w30, w38) [w38, fileLength)`.

## 2. Section 1 is a triangle list of 28-byte records — proven

**The divisor test:** `section1 length == w(0x14) * 28` in **1,178 of 1,178** files. That is the hard
rule met on the first try, for the whole group.

The record:

| Offset | Type | Field |
| ---: | --- | --- |
| `+0` | `i16[3]` | vertex 0, `(x, y, z)` in 8.8 fixed point |
| `+6` | `i16[3]` | vertex 1 |
| `+12` | `i16[3]` | vertex 2 |
| `+18` | `i16[3]` | **face normal**, 12.12 fixed point |
| `+24` | `u32` | 4 bytes, **not decoded** |

Three independent tests, over **109,122 records** in all 1,178 files:

1. **The normal is a unit vector.** `|field(+18)|` lies in 3900…4300 (that is 0.952…1.050, where 4096
   = 1.0) in **108,471 of 109,122** records — 99.40%. The remaining 651 are the degenerate triangles
   below, whose normal is zero.
2. **The winding agrees with the normal.** For each record I crossed `(v1 − v0) × (v2 − v0)` and took
   the cosine with `field(+18)`. Cosine above 0.2: **108,471**. Cosine below −0.2: **0**. In between:
   **0**. The other **651** records have zero area. So the three vertices are in drawing order and the
   fourth triple is the face normal of that triangle — not a fourth vertex, not a plane equation.
3. **One file drawn.** I rasterised the 433 triangles of `C01A0000.col2` in the **x–z plane**, filled,
   shaded by the normal's `y` (floors pale, walls dark), and looked at the picture. It is a coherent
   area footprint: one large pale region with a cut corner at the top left, a step and a notch on the
   right, and a narrow dark strip along the middle-left edge. `F05A0000.col2` (973 triangles) draws a
   second coherent footprint with a small step on the left and a corner bite at the bottom right. Two
   different areas, two different shapes, no scatter. The numbers are geometry.

**Units.** The vertices are 8.8 fixed point: `1/256` world units. Four measurements support it:

1. `y` is the small axis and the height axis. `C01A0000.col2` spans `x −43.86…48.63`, `y −5.34…16.01`,
   `z −66.99…75.90` after dividing by 256. A width of 92 and 143 world units is the same order as the
   model bounds the exporter records for `B01M05` (`−140…140` in `x` and `z`, `−4.85…60.63` in `y`),
   and a floor at `y ≈ 1.8` sits inside the model's own vertical range. Dividing by 16 gives 1,480 and
   2,286 units — 10 to 16 times too wide. Dividing by 4096 gives 5.8 and 8.9 — too small for a town.
2. In `F05A0000.col2` the extreme values are `−32768` and `27136`, which are exactly `−128.0` and
   `106.0` at 1/256. Round numbers at 256, not at 16.
3. The 651 zero-area records carry a zero normal, so the file contains its own degenerate entries and
   they are not a scale artefact.
4. `y = 452` at the start of `C01A0000.col2` is `1.77` at 1/256 — the height of a floor, which is what
   a collision file stores per triangle.

**Why the earlier pass said "not a vertex triple stream".** Its sample values were
`2877, 452, 2894 | 6092, 452, -7673 | -3028, 452, -2483`. Those nine words are **exactly one record**:
three vertices of a horizontal triangle at `y = 452` (1.77 world units). The repeated `452` is the
floor's height, not a per-word field. The `6`-byte reading fails because the record carries one more
triple (the normal) and a 4-byte tail.

## 3. Section 5 is an 8-byte record list — proven

`last section length == w(0x34) * 8` in **1,178 of 1,178** files. The count at `0x34` is 1 in 1,037
files, and 2…4 in the rest. The records are two `u32` (the first is non-zero, the second is `0` in
every sample I printed). **Meaning not decoded**; the count and the stride are proven, the payload is
not. Example: `C01A0000.col2` ends with one record `23254, 0`; `F05A0000.col2` with four:
`5153,0 | 4129,0 | 2305,0 | 0,0`.

## 4. Sections 2, 3 and 4 — not proven

All five candidate layouts fail. The table is the whole point of this page.

| # | Candidate | Result |
| ---: | --- | --- |
| 1 | **2-byte counter before each section**: `len == 2 + count*stride` | **0 of 1,178** for every stride 2, 4, 6, 8, 10, 12, 14, 16 — on all three sections |
| 2 | **4-byte counter before each section** | 0 of 1,178 for sections 2 and 4. Section 3 reports 379 "hits", and they are not counts: those 379 files hold a section 3 of exactly four zero bytes (an **empty** section), where `4 + 0*stride == 4` is true for every stride |
| 3 | **per-section element size in the header**: `len == headerWord * stride`, all 12 non-offset words × strides 2…32 | best for section 2: `w(0x20) * 4`, **543/1,178**; section 3: `(w(0x20)+0)*(w(0x34)+1)*2`, **532/1,178**; section 4: `w(0x14)*w(0x1C)*2`, **520/1,178**. That is 46%, 45% and 44% — under half, so not a layout |
| 4 | **32-bit words as pairs of 16-bit magnitudes** | section 4 read as 3,398 `u16` pairs: first ≤ second in only **61.1%**. The highest values reach `32767` and the median maximum is about `8192`, so the pairs are not index ranges either |
| 5 | **a plane/quad list rather than triangles** | **refuted by test 2 above**: 108,471 of 109,122 records are triangles whose winding matches their normal, and 651 are degenerate. A list of planes would not carry per-triangle normals that agree with a cross product |

What the three sections *do* show, stated as measurements and not as a layout:

| Observation | Count |
| --- | --- |
| length is a multiple of 4 | **1,178/1,178 for each of the three** — so each is a whole number of 4-byte words, padded to 4 |
| length is a multiple of 8 | section 2: 293, section 3: 374, section 4: 584 — so the element is 4 bytes, not 8 |
| an empty section is stored as four zero bytes | section 3: **380** files, section 2: 1 file, section 4: 2 files |
| one byte of the section takes many values, so it is not a per-cell enum | section 2: 53 distinct byte values, section 3: 256, section 4: 256 |
| section 3 words do not decrease in 90% of their words | 606 of 677 files with more than one word — an index or offset list, not coordinates |

So the honest statement is: sections 2–4 are 4-byte-aligned payloads whose element count is **not
stored in the 60-byte header** and is not derivable from any header word. They are not proven, and I
do not name them.

**What would settle sections 2–4.** One of three things:

1. The loader's code for the type-3 resource. The repository already pins the rodata that builds the
   `ARC:/<name>.col2` path (`DqixModelResources.cs`, around line 2270). The function beside it reads
   the 60-byte header; its argument order would name the sections.
2. Two `.col2` files for the same area across ROM revisions. Sections 1 and 5 would differ in the same
   way, and the section whose bytes shift with the other two is the index into section 1.
3. A file with `w(0x34) = 0` or one section empty *and* a second section empty. I did not find such a
   pair; the 380 empty section-3 files all still carry sections 2 and 4.

## 5. What is ready to implement now

A collision OBJ can be written from section 1 alone, with no unknown field used:

- read `n1` at `0x14`, read `n1` records of 28 bytes at `60`;
- `x y z` = `i16 / 256`, `y` is up, winding is counter-clockwise as stored;
- write one triangle per record; the normal at `+18` is a free per-face normal for the OBJ;
- skip the 651 zero-area records (they carry a zero normal) and say how many you skipped;
- the 4 bytes at `+24` stay unread — nothing else depends on them.

The two pictures of this pass were drawn exactly that way, which is the check that the reading holds
for a whole file and not just for a record.

## 6. The wording about `BMBL`

The report says, in six places, that the collision surface **is** the `BMBL` block. That is wrong, and
it is wrong in a way that hides the work: `BMBL` is a **script** in the area archive. `DqixAreaModelManifest`
reads it for `0x65` scene groups (a name and a position) and `0x6c` resource keys (texture banks). It
carries no vertex, no triangle and no count of either. The geometry is in the area's **`.col2`**
resource, the one the model names through the `ARC:/<name>.col2` path.

**The correct sentence:**

> The collision surface is the area's `.col2` resource, not the `BMBL` block. `BMBL` is the area
> script that names the resources; the geometry is in `.col2`, as 28-byte triangle records.

**The short form for the status line:**

> Geometry export writes the placed models only; the collision surface is the area's `.col2` file,
> which is not decoded yet.

**Places to change, with the current text.** I did not edit any of these: this pass is research only.

| File | Line | Current text |
| --- | ---: | --- |
| `DqixMapGeometryExport.cs` | 79–80 | `The collision surface is the BMBL block, which this loader reports but does not decode` |
| `DqixMapGeometryExport.cs` | 143–144 | `The collision surface is the BMBL block,\r\n# which this tool does not decode` |
| `DqixMapGeometryExport.cs` | 178 | `Collision is the BMBL block, which this tool reports but does not decode` |
| `DqixAreaScenes.cs` | 1837 | `the collision surface (BMBL) is not decoded` |
| `DqixAreaScenes.cs` | 1973 | `collision (BMBL) is not decoded, so the collision file is empty` |
| `docs/workbench/feature-status.md` | 311–313 | `the collision surface is the BMBL block, this loader reports its resource count` |
| `docs/workbench/v1-plan.md` | 102–103 | `The collision surface is not in the map archives of this ROM` — false: it is in `.amdj` as `.col2` |
| `docs/workbench/whole-rom-coverage.md` | 113 | `the BMBL block is not decoded` |
| `Test-DqixMapGeometryExport.ps1` | 103 | `The BMBL collision surface is not decoded by this tool` |
| `tests/registry.json` | 1491 (`Note`) | `the collision surface is BMBL, which this tool does not decode` |
| `Test-DqixUiSmoke.ps1` | 67–68 | asserts the two UI strings verbatim, so it must change **with** `DqixAreaScenes.cs` |

The last row is a trap: the smoke test matches the exact sentence `Geometry export writes the placed
models only; the collision surface (BMBL) is not decoded` and the exact phrase
`Model geometry only: collision (BMBL) is not decoded`. Change the UI without the test and the gate
fails; change the test to accept anything and the check stops checking. Change both, in one commit.
