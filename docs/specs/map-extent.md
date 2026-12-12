# Map extent and the coordinate frame

Status of the frame: **counted, and closed out for now.** This file records what was measured
on the USA release, what it proves, and the one measurement that would close it.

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

## 2. The unit: stored × 2^shift ÷ 4096

One stored unit is **1/4096 of a map unit**, and the mesh is stored scaled by **2 to the power
of `shift`**. Both parts are measured.

- **1/4096.** A `C01M14` door volume is stored **3,585 × 7,710** across the two axes it spans.
  At 1/4096 that is **0.875 × 1.88** map units — a doorway. No other divisor tried puts a door
  in that range while keeping the map's eight doorways (5 to 20 units apart) apart.
- **2^shift.** The door volumes are stored at `shift` 0, so they cannot show it. The main
  collision meshes are stored at `shift` 2 or 3, and only the factor gives them map size:
  `C01M16` (one mesh, `shift` 3) is **3.1 × 1.9 units without the factor and 25 × 15 with
  it**, and its six cast positions need the larger box. `C02`'s main mesh (`shift` 3) reads
  51 × 106 units with the factor.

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
record names a parent. A mesh can have more than one instance: `M01A0000` is placed three
times.

**The check: a placed door volume must stand on a doorway record.** A doorway record (`0x73`,
type 2) holds a door's centre in the map's own units, from a different file:

| area | door volumes placed | doorway records | within 1.5 units | mean distance | farthest |
|---|---|---|---|---|---|
| `C01` | 10 | 11 | 10 | 0.849 | 1.153 |
| `C01M14` | 8 | 8 | 8 | 0.540 | 1.068 |
| `C01M15` | 3 | 3 | 3 | 0.244 | 0.288 |
| `M01` | 10 | 10 | 7 | 2.094 | 6.824 |
| `M02` | 5 | 5 | 5 | 0.416 | 0.460 |
| `C02` | 6 | 8 | 6 | 0.603 | 0.812 |
| **total** | **42** | **45** | **39** | — | — |

A mean error under one map unit is under the door's own half width (0.875). The rule is proved
on **39 of 42** placed door volumes, on six maps.

## 4. Placing a mesh with no named instance: what was tried

The `.bmbl` group record `0x65` was tried first, as the map's own position. **It does not
place anything:** on `C01`, `C02` and `M01` its arguments 0 to 3 are **all zero**, and argument
4 is only the group's name (`C01M0000`, `C02M0000`, `M01M0000`). The group is a name, not a
position, on these three archives.

What the bytes show instead: the meshes that have no named instance are the last few of each
archive (`C02A0000`, `C02A00D5`, `C02A00D6`, `C02A00S1`; `C01A00E1` and one more in `C01`;
`M01A00E1` and `M01A00S1`). `C02` places 6 of 10 members and `C01` 9 of 11 and `M01` 11 of 13.
`C02`'s own `.bmdj` names two instances `world_root`, which is not a mesh name, and neither
carries a position of its own. **No position is supplied for these meshes, and none is
guessed.**

## 5. The placed boxes

Placed box = union over instances of (instance position + local box × 2^shift ÷ 4096).

| map | placed x | placed y | placed z | unplaced x | unplaced y | unplaced z |
|---|---|---|---|---|---|---|
| `C01` | −14.46 .. 16.06 | −0.10 .. 3.75 | −28.90 .. 20.30 | −2.74 .. 3.04 | −0.95 .. 1.83 | −5.37 .. 4.74 |
| `C01M14` | −20.14 .. 17.21 | −4.00 .. 3.55 | −30.47 .. 15.93 | −5.03 .. 4.30 | −1.00 .. 1.90 | −7.62 .. 3.98 |
| `C01M15` | −10.10 .. 16.52 | −1.00 .. 4.00 | −31.05 .. 16.05 | −2.52 .. 4.13 | −1.00 .. 2.00 | −7.76 .. 4.01 |
| `C01M16` | −7.00 .. 18.00 | −2.00 .. 5.00 | −39.00 .. −24.00 | −0.88 .. 2.25 | −0.25 .. 0.63 | −4.88 .. −3.00 |
| `M01` | −35.00 .. 36.65 | −3.00 .. 5.00 | −22.00 .. 24.00 | −4.38 .. 7.61 | −1.50 .. 2.00 | −2.84 .. 6.25 |
| `M02` | −24.00 .. 22.00 | −0.50 .. 7.00 | −25.00 .. 42.00 | −3.00 .. 2.75 | −1.00 .. 2.55 | −3.13 .. 5.25 |
| `C02` | −16.19 .. 11.72 | −1.39 .. 3.40 | 4.14 .. 33.91 | −3.00 .. 3.38 | −1.00 .. 3.00 | −7.00 .. 7.00 |

## 6. The frame test: no frame

Every axis order (six) and sign combination (eight) is scored at every divisor from 1 to
32,768, with the placed box grown by 0, 1 and 2 map units.

| question | result |
|---|---|
| mappings that hold every cast point and arrival on three maps, margin 0 | **none** |
| the same at margin 1 and margin 2 | **none** |
| maps where one mapping holds every cast point **and** every arrival, any margin, any divisor | **0 of 7** |

Best per map at margin 0, divisor 1, over all 48 mappings:

| map | cast inside | arrivals inside | order and signs of that best row |
|---|---|---|---|
| `C01` | 5 of 35 | 12 of 15 | `201` / `+--` |
| `C01M14` | **13 of 13** | 4 of 11 | `012` / `-+-` |
| `C01M15` | 4 of 8 | 1 of 1 | `021` / `++-` |
| `C01M16` | 0 of 6 | 1 of 1 | `021` / `-+-` |
| `M01` | 40 of 82 | 8 of 9 | `021` / `++-` |
| `M02` | **19 of 19** | 1 of 9 | `210` / `-+-` |
| `C02` | 0 of 46 | 8 of 10 | `021` / `---` |

Two maps hold all their cast points, under **different** orders, and **no** map holds its
arrivals. **No mapping is picked.**

## 7. The one measurement that would close it

**The arrival axis order, decided against the doorway records.** An arrival is a spot just
inside a door, and the map's own `0x73` type-2 records give the door centres in the same
units. Matching each arrival into a map to the nearest of its doorways — the same cross-file
check that proved the placement — fixes which stored slot is the ground axis and which is the
height, and its sign, without the collision box.

That check will also explain the arrival records that read `(0, 18, -1)` and `(0, 39, -1)`,
which put a large number where the ground coordinate goes and `-1` where the height goes.

The frame work stops here. Nothing on the frame is claimed beyond the rules proved above.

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
