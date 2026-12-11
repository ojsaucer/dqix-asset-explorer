# Group 5 — Collision resources (`.col2`)

**Count:** 1,178 files, 2,749,192 bytes.
**First four bytes:** `0x10xxxxxx` — LZ10 in 1,178 of 1,178.
**Decoded payload:** first word `3` in 1,178 of 1,178.
**State:** **named, and the whole body is decoded** — header, triangle list, the 4-byte tail of each
record, and the three cell-lookup arrays. Every claim meets the divisor test on 1,178 of 1,178 files.
The layout, the decomp source lines and every test count are in
[`14-col2-record-layout.md`](14-col2-record-layout.md).

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/map/*.amdj` (NARC) | most (29 in `C04.amdj`, 16 each in `Z03M01.amdj` and `Z04M01.amdj`, …) | `C01A0000.col2`, `C01A00D1.col2` |
| `data/map/*.ambl`, `data/map/*.mse` | rest | |

Names are the game's area and collision ids. The fourth name character is `A` for a collision path,
the rule `InitializeZoneResourceNode` uses (`DQIX-SCENE-AREA-RESEARCH.md` §2 step 5), and the loader
builds the path `ARC:/<name>.col2` from the pinned rodata (`DqixModelResources.cs`, line 2270).

## The body

A 60-byte header, then five sections, then the end of the file. No trailing bytes.

| Section | Bytes | Content |
| --- | --- | --- |
| 1 | `28 × w(0x14)` | triangle records: three vertices, a face normal, then six 4-bit corner indices and two flag fields |
| 2 | `align4(cells)` | one `u8` per grid cell: how many triangles the cell holds |
| 3 | `2 × cells` | one `u16` per grid cell: where its triangles start in section 4 |
| 4 | `2 × entries` | the `u16` index list into section 1 |
| 5 | `8 × w(0x34)` | 8-byte records; count and stride proven, payload not decoded |

`cells` and `entries` are not stored as numbers — they are the section lengths. The game's own reader
(`func_0204c030`) does the same: it walks `unknown_8_[cell]`, `unknown_c_[cell]` and
`unknown_10_[start + n]`.

## Evidence

1. **Every file is LZ10.** Type byte `0x10` and a 24-bit decoded size; all 1,178 decode with zero
   failures. `C01A0000.col2` is 9,844 stored bytes → 15,388 decoded; the smallest is 136 bytes and the
   largest 66,396.
2. **The decoded first word is `3`**, which matches `DQIX-VIEWER-README.md`. The claim holds for all
   1,178, not one sample.
3. **The role is already in the repo's own table.** `DQIX-SCENE-AREA-RESEARCH.md` §1 lists
   `COL2 | 1,178 | Collision resources, not visible scene meshes`.
4. **The header is 60 bytes and the five sections tile the file.** `w(0x24) = 60` in 1,178 of 1,178;
   `60 <= w(0x28) <= w(0x2C) <= w(0x30) <= w(0x38) <= fileLength` in 1,178 of 1,178.
5. **Section 1 is a triangle list.** `length == w(0x14) × 28` in 1,178 of 1,178. The game's unpacker
   (`UnpackCollisionTriangle_02031188`, `func_02031188.cpp:23-28`) puts shorts 0–2, 3–5 and 6–8 in the
   three vertices and 9–11 in the normal. Over 109,122 records the fourth triple is unit length in
   108,471 (99.40%) and the winding agrees with it in 108,471 and disagrees in 0; the other 651 are
   degenerate. Drawn in the x-z plane, two files show coherent area footprints.
6. **The cell lookup is settled.** Every index in section 4 is below the triangle count in 1,178 of
   1,178, the non-empty cells form a contiguous partition of that list in 1,178 of 1,178, and the list
   holds the sum of the cell counts or that sum plus one in 1,178 of 1,178.
7. **Units are not 1/256.** The vertices are multiplied by `1 << w(0x04)` (`func_0204c030.cpp:173`,
   `func_02018fbc.cpp:46-50`), so `world = v × 2^shift / 4096`. The shift is 0 in 667 files and 1…5 in
   the rest.

## Corrections to this page's earlier versions

- The first version called the first section "signed 16-bit data … coordinate pairs and their
  reflections". The unit is 28 bytes, not 6, and the fourth triple is the face normal.
- The second version called the 4 bytes at `+0x18` "not decoded". They are six 4-bit indices into the
  record's 12 shorts plus a visited bit and a 7-bit value — `func_0204c030.cpp:28-51` and `:42-49`.
- The second version said the vertices are 8.8 fixed point at 1/256. That was fitted to the one file
  whose shift is 4; the real rule is `v << shift` with a per-file shift.
- The second version left sections 2–4 open after five failed guesses. The loader code settles them,
  and the tests above pass on the whole group.

## The BMBL comparison, and why it does not apply

The plan was to match the `.col2` body against the area's `BMBL` counts. That comparison is **not
available**: `BMBL` is a script, not a geometry block. `DqixAreaModelManifest` reads it for `0x65`
scene groups and `0x6c` resource keys. It carries no triangle or vertex count.

The map exporter's sentence — "the collision surface is the BMBL block" — is wrong in ten places. The
corrected sentence and the order to change them are in
[`15-bmbl-wording-fix.md`](15-bmbl-wording-fix.md).

## What it is, and what it is not

**It is** the collision geometry for one map area: LZ10-wrapped, a 60-byte header, a triangle list with
per-face normals, and a staggered cell grid that maps a position to the triangles that touch it.

**It is not** a visible mesh: the map exporter's model OBJ comes from `.nsbmd`, never from a `.col2`,
and the repo's own table says the same.

## What a reader gains

Collision geometry as a second OBJ beside the model OBJ, with no unknown field used, and — because the
cell lookup is now decoded — a real collision query (which triangles are near this point), which is
what the map view would need to draw a walkable surface.

## What is still not known

- The 7-bit value at `+0x1B` bits 1–7 of each triangle. The collider copies it out per hit; no code read
  shows what the caller does with it.
- The 8-byte records of the last block. Count and stride proven; the collider never reads them.
- The word at `0x18` (cell size) and the 2 bytes at `0x1A`, which the collider skips.

## Why the report counts it as unidentified

The extension map has no `.col2`. `DqixResourceCatalog.FamilyOf` returns `unknown` even though
`DqixAreaScenes` and `DqixMapGeometryExport` both name it. A family-map gap, not an evidence gap.
