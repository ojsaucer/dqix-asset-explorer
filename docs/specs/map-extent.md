# Map extent and the coordinate frame

Status of the frame: **counted, not closed.** This file records what was measured on the USA
release, what it proves, and the measurements still missing.

Reader: `tests/readers/map/Invoke-DqixMapExtent.ps1` (read-only, PowerShell 5.1).
Inputs: the ROM through the census byte ranges (`.col2` and `.bmdj` members of
`<area>.amdj`, `maplist9.bin`), `cast-placements.csv` from
`tests/readers/cast/Invoke-DqixCastTables.ps1`, and `link-transitions.csv` plus
`link-regions.csv` from `tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1`.

## 1. The collision file (`.col2`)

Header: `u32` marker `3` at `+0x00`, `u32` shift at `+0x04`, `s16[6]` box at `+0x08`
(min x, y, z then max x, y, z), triangle count at `+0x14`, triangle offset at `+0x24`.
Each triangle is 28 bytes: three `s16[3]` vertices, a normal, an attribute word. Members are
LZ10 (`0x10`) and always decode to whole headers and triangles.

Checked: the header box **encloses** the box of the member's own vertices on **53 of 53**
members of the seven archives below, and is **exact on 51**. A wrong triangle offset or stride
cannot pass this: the box is read from one place and the vertices from another.

| area | map id | members | triangles | `shift` per member | encloses | exact |
|---|---|---|---|---|---|---|
| `C01` | 100 | 11 | 453 | 0 ×9, 2, 3 | 11 | 11 |
| `C01M14` | 114 | 9 | 512 | 0 ×8, 2 | 9 | 9 |
| `C01M15` | 115 | 4 | 105 | 0 ×3, 2 | 4 | 4 |
| `C01M16` | 116 | 1 | 123 | 3 | 1 | 0 |
| `M01` | 1100 | 13 | 475 | 0 ×10, 1, 2, 3 | 13 | 11 |
| `M02` | 1200 | 6 | 436 | 0 ×5, 3 | 6 | 6 |
| `C02` | 200 | 10 | 620 | 0 ×8, 1, 3 | 10 | 10 |

## 2. The unit: one stored unit is 1/4096 map units

A `C01M14` door volume is stored **3,585 × 7,710** across its two spanning axes. At **1/4096**
that is **0.875 × 1.88** map units — a doorway. No other divisor tried puts a door in that
range while keeping the eight doorways of the map (5 to 20 units apart) apart.

Measured, not taken from another release: the divisor that agrees with both the door size and
the doorway spacing is 4,096.

## 3. A collision mesh is local, and its place is a `0x6F` record

Every door volume of `C01M14` starts at **0** on two axes, so a stored box gives a mesh's
**size**, not its **place**. The place is in the `.bmdj` scene script:

| argument index | type | meaning |
|---|---|---|
| 0 | int | key |
| 1 | int | resource |
| 2, 3, 4 | float | position x, y, z, in map units |
| 5 | int | parent key, `-1` for none |
| 6 | string | instance name; empty on a plain transform node |
| 7, 8, 9 | float | second vector, present when the record has 10 or more arguments |
| 10, 11, 12 | float | third vector, present when the record has 13 or more |
| 13 | int | flags, present when the record has 14 |

**Proved rule.** A collision member's instance is the `0x6F` record whose name equals the
member's stem with index 3 read as `M` (`C01A14D1.col2` is placed by the record named
`C01M14D1`). Its place is that record's own position, or its **parent's** position when the
record names a parent. The mesh's own vertices are added at 1/4096 of a unit.

**The check: a placed door volume must stand on a doorway record.** A doorway record (`0x73`,
type 2) holds the centre of a door in the map's own units, from a different file and a
different table:

| area | door volumes placed | doorway records | within 1.5 units | mean distance | farthest |
|---|---|---|---|---|---|
| `C01` | 10 | 11 | 10 | 0.849 | 1.153 |
| `C01M14` | 8 | 8 | 8 | 0.540 | 1.068 |
| `C01M15` | 3 | 3 | 3 | 0.244 | 0.288 |
| `M01` | 10 | 10 | 7 | 2.094 | 6.824 |
| `M02` | 5 | 5 | 5 | 0.416 | 0.460 |
| `C02` | 6 | 8 | 6 | 0.603 | 0.812 |
| **total** | **42** | **45** | **39** | — | — |

A mean error under one map unit is under the door's own half width (0.875). The rule is
therefore proved on **39 of 42** placed door volumes, on six maps.

## 4. The boxes, with and without the placement

Placed box = union of (instance position + local box / 4096). Unplaced box = union of the raw
local boxes, for the record.

| map | placed x | placed y | placed z | unplaced x | unplaced y | unplaced z |
|---|---|---|---|---|---|---|
| `C01` | −14.46 .. 16.06 | −0.10 .. 3.75 | −28.90 .. 20.30 | −2.74 .. 3.04 | −0.95 .. 1.83 | −5.37 .. 4.74 |
| `C01M14` | −15.40 .. 15.69 | −1.00 .. 2.00 | −21.30 .. 3.98 | −5.03 .. 4.30 | −1.00 .. 1.90 | −7.62 .. 3.98 |
| `C01M15` | −2.52 .. 9.93 | −0.90 .. 2.10 | −7.76 .. 9.72 | −2.52 .. 4.13 | −1.00 .. 2.00 | −7.76 .. 4.01 |
| `C01M16` | −0.88 .. 2.25 | −0.25 .. 0.63 | −4.88 .. −3.00 | same | same | same |
| `M01` | −20.53 .. 28.00 | −2.00 .. 2.00 | −13.50 .. 5.26 | −4.38 .. 7.61 | −1.50 .. 2.00 | −2.84 .. 6.25 |
| `M02` | −13.05 .. 15.05 | −0.50 .. 5.05 | −19.18 .. 10.03 | −3.00 .. 2.75 | −1.00 .. 2.55 | −3.13 .. 5.25 |
| `C02` | −16.19 .. 11.72 | −1.39 .. 3.40 | 4.14 .. 33.91 | −3.00 .. 3.38 | −1.00 .. 3.00 | −7.00 .. 7.00 |

The placed boxes are maps: tens of units across, a few units tall.

## 5. The frame test, and why it does not close

Every axis order (six) and sign combination (eight) is scored at every divisor from 1 to
32,768, with the placed box grown by 0, 1 and 2 map units. A mapping "holds a map" when every
cast position and every doorway arrival into it is inside.

| question | result |
|---|---|
| mappings that hold every point on at least three maps, divisor 1, margin 0 | **none** |
| the same at margin 1 map unit | **none** |
| the same at margin 2 map units | **none** |
| best map, margin 2 | `C01`: 14 of 35 cast, 13 of 15 arrivals |

**No mapping is picked.** The placed box does not contain the cast cloud on any map yet, so the
frame stays counted. Two reasons are measured, not guessed:

1. **Not every collision mesh is placed.** `C02` places 6 of its 10 members, `C01` 9 of 11,
   `M01` 11 of 13. The main mesh of `C02` (`C02A0000`) has no `0x6F` record named
   `C02M0000`, so its place is unknown and the extent is short of it.
2. **The last two vectors are not established.** All 27 `0x6F` records of `C01M14`, and every
   record read here, carry `(1, 1, 1)` and `(0, 0, 0)`. Whether they are scale and rotation is
   not proved, and neither is applied.

## 6. The measurement that is still missing

The place of a collision mesh that no named `0x6F` record reaches, and the meaning of the
second and third vectors. With the main meshes placed, the union box would cover the map, and
the frame test could then decide. Until then, no axis order, sign or scale earns a place here.

## Reproduce

```bash
powershell -NoProfile -File tests/readers/cast/Invoke-DqixCastTables.ps1 -RomPath <rom> -Out <cast-out>
powershell -NoProfile -File tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1 -RomPath <rom> -Out <link-out>
powershell -NoProfile -File tests/readers/map/Invoke-DqixMapExtent.ps1 -RomPath <rom> \
    -CastPlacements <cast-out>/cast-placements.csv \
    -LinkTransitions <link-out>/link-transitions.csv \
    -LinkRegions <link-out>/link-regions.csv \
    -Areas C01,C01M14,C01M15,C01M16,M01,M02,C02 -Out <extent>
```

The reader writes `map-boxes.csv`, `frame-candidates.csv` and `frame-report.txt`, and exits 0
only when every area has an archive with collision and scene-script members, every collision
header box encloses its own vertices, and every area has a maplist entry.
