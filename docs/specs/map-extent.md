# Map extent and the coordinate frame

Status of the frame: **counted, not closed.** This file records what was measured on the USA
release, what it proves, and the one measurement still missing.

Reader: `tests/readers/map/Invoke-DqixMapExtent.ps1` (read-only).
Inputs: the ROM through the census byte ranges, `cast-placements.csv` from
`tests/readers/cast/Invoke-DqixCastTables.ps1`, and `link-transitions.csv` from
`tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1`.

## 1. The `.col2` parse is checked against its own header

A `.col2` member stores a header box (`s16[6]` at `+0x08`), a triangle count (`+0x14`), and an
offset to the triangles (`+0x24`). Each triangle is 28 bytes: three `s16[3]` vertices, a
normal, and an attribute word.

The reader computes the box of every triangle vertex and checks the header box against it. The
header box must **enclose** every vertex; it is allowed to be snapped outward, so equality is
counted apart from enclosure. On all **53 members** of the six archives below it encloses, and
is **exact on 51**:

| area | map id | collision members | triangles | `shift` per member | encloses | exact |
|---|---|---|---|---|---|---|
| `C01` | 100 | 11 | 453 | 0 ×9, 2, 3 | 11 / 11 | 11 |
| `C01M14` | 114 | 9 | 512 | 0 ×8, 2 | 9 / 9 | 9 |
| `C01M15` | 115 | 4 | 105 | 0 ×3, 2 | 4 / 4 | 4 |
| `M01` | 1100 | 13 | 475 | 0 ×10, 1, 2, 3 | 13 / 13 | 11 |
| `M02` | 1200 | 6 | 436 | 0 ×5, 3 | 6 / 6 | 6 |
| `C02` | 200 | 10 | 620 | 0 ×8, 1, 3 | 10 / 10 | 10 |

A wrong triangle offset or stride cannot pass this check: the box is read from one place, the
vertices from another, and they have to agree. The two loose boxes are in `M01` and are the
outward snapping the earlier corpus already saw on 140 of its 1,178 files.

## 2. The LZ10 members decode and the units are 1/4096

Every collision member of these archives is LZ10 (`0x10`), and each decodes to a whole number
of header plus triangles. Measured on the door volumes of `C01M14`: a quad is stored
**3,585 × 7,710** in the two axes it spans. At **1/4096** that is **0.875 × 1.88** — a doorway.
The same divisor puts the eight doorways of `C01M14`'s link table (centre spacing 5 to 20 map
units) in the same range as the quads' own sizes, and it is the only divisor tried that does.

So: **one stored unit is 1/4096 of a map unit**, the same units the cast positions and the
doorway arrivals are written in.

## 3. The stored box is mesh-local, not map extent

The stored vertices do **not** sit in the map's space. Every door quad of `C01M14` starts at
**0** on two axes and runs outwards:

| member | triangles | header box (stored) |
|---|---|---|
| `C01A14D1.col2` | 4 | `0,0,0 .. 3585,7710,0` |
| `C01A14D2.col2` | 4 | `-3585,0,0 .. 0,7710,0` |
| `C01A14D5.col2` | 2 | `-5943,0,0 .. 0,7781,0` |
| `C01A14D6.col2` | 4 | `-2972,0,0 .. 0,7781,5147` |
| `C01A14D7.col2` | 2 | `-4927,0,-3322 .. 0,7781,0` |

Their centres land within one map unit of each other, while the eight doorway records that lead
out of `C01M14` stand 5 to 20 units apart. A mesh's box therefore gives its **size**, not its
**place**: the place comes from the archive's manifest, which the same cartridge reads.

## 4. The extent as the files store it (no placement applied)

Union of every collision member of the archive, in stored units, no transform:

| map | stored x | stored y | stored z | in map units at 1/4096 |
|---|---|---|---|---|
| `C01` | −11229 .. 12448 | −3903 .. 7509 | −21989 .. 19430 | 5.8 × 2.8 × 10.1 |
| `C01M14` | −20621 .. 17620 | −4096 .. 7781 | −31200 .. 16313 | 9.3 × 2.9 × 11.6 |
| `C01M15` | −10340 .. 16918 | −4096 .. 8192 | −31792 .. 16433 | 6.7 × 3.0 × 11.8 |
| `M01` | −17920 .. 31151 | −6144 .. 8192 | −11629 .. 25600 | 12.0 × 3.5 × 9.1 |
| `M02` | −12288 .. 11264 | −4096 .. 10445 | −12800 .. 21504 | 5.8 × 3.5 × 8.4 |
| `C02` | −12288 .. 13824 | −4096 .. 12288 | −28672 .. 28672 | 6.4 × 4.0 × 14.0 |

These are the extents of the meshes **in their own frames**, and the numbers check out as
rooms and door sets. They are **not** one box on the ground: two meshes both start at their
own origin, so the union mixes local frames.

## 5. The frame test, and why it does not close

The test asks whether one axis order, one sign and one divisor puts a map's cast positions and
the doorway arrivals that lead into it inside the collision box, on six maps at once. All six
orders and all eight sign combinations are scored, at every divisor from 1 to 32,768.

| result | count |
|---|---|
| mappings that hold every point on all six maps up to divisor 64 | **48 of 48** |
| mappings with a unique tightest divisor shared by all six maps | **0** |
| tightest divisor per map | 256 (`C01`, `C01M14`, `M01`, `M02`), 512 (`C01M15`, `C02`) |
| axis order that is tightest per map | not the same one on any two maps |

**No mapping is picked.** The box is not the map's footprint (section 3), so a mapping that
"fits" any of these boxes proves nothing. The frame stays counted.

## 6. The measurement that is missing

The map's footprint needs each mesh **placed**: the `.bmdj` manifest declares the meshes
(`0x6C`: key, name, flags, mask) and places them (`0x6F`: key, resource, position at slots
2–4, then up to two more vectors). A mesh's place is its `0x6F` position, in map units; its
extent is its own stored box at 1/4096. The union of placed boxes is the map's extent, and only
that box can be tested against the cast and the arrivals.

`DqixAreaModelManifest.cs` already reads `0x6C` and `0x6F` and keeps the position; it does not
keep the rotation and scale vectors. Both are needed for the extent, and neither is proved
here.

## Reproduce

```bash
powershell -NoProfile -File tests/readers/cast/Invoke-DqixCastTables.ps1 -RomPath <rom> -Out <cast-out>
powershell -NoProfile -File tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1 -RomPath <rom> -Out <link-out>
powershell -NoProfile -File tests/readers/map/Invoke-DqixMapExtent.ps1 -RomPath <rom> \
    -CastPlacements <cast-out>/cast-placements.csv \
    -LinkTransitions <link-out>/link-transitions.csv \
    -Areas C01,C01M14,C01M15,M01,M02,C02 -Out <extent>
```

The reader writes `map-boxes.csv`, `frame-candidates.csv`, `frame-tightest.csv`,
`frame-common.csv` and `frame-report.txt`. It exits 0 only when every area in the list has an
archive, an archive with collision members, members whose header box equals their vertex box,
and a maplist entry.
