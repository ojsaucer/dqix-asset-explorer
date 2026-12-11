# Group 5 — Collision resources (`.col2`)

**Count:** 1,178 files, 2,749,192 bytes.
**First four bytes:** `0x10xxxxxx` — LZ10 in 1,178 of 1,178.
**Decoded payload:** first word `3` in 1,178 of 1,178.
**State:** **named, and the triangle list is proven.** Section 1 is a list of 28-byte triangle records;
the header and the last block are proven; sections 2, 3 and 4 are **not** decoded.
The record layout, every test and the counts are on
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

| Section | Bytes | Proven content |
| --- | --- | --- |
| 1 | `28 × w(0x14)` | **triangle records** — three vertices and a face normal |
| 2 | multiple of 4 | not decoded |
| 3 | multiple of 4 | not decoded; empty (four zero bytes) in 380 files |
| 4 | multiple of 4 | not decoded |
| 5 | `8 × w(0x34)` | two `u32` per record; count and stride proven, meaning open |

The triangle record: `i16[3]` vertex 0, `i16[3]` vertex 1, `i16[3]` vertex 2 (all 8.8 fixed point),
`i16[3]` face normal (12.12 fixed point), then 4 bytes not decoded.

## Evidence

1. **Every file is LZ10.** Type byte `0x10` and a 24-bit decoded size; all 1,178 decode with zero
   failures. `C01A0000.col2` is 9,844 stored bytes → 15,388 decoded; the smallest is 136 bytes and the
   largest 66,396.
2. **The decoded first word is `3`**, which matches `DQIX-VIEWER-README.md`: the COL2 wrapper is a
   complete LZ10 stream yielding a native type-3 resource. The claim holds for all 1,178, not one
   sample.
3. **The role is already in the repo's own table.** `DQIX-SCENE-AREA-RESEARCH.md` §1 lists
   `COL2 | 1,178 | Collision resources, not visible scene meshes` — the same count this pass found.
4. **The header is 60 bytes and the five sections tile the file.** The word at `0x24` is `60` in
   1,178 of 1,178; `60 <= w(0x28) <= w(0x2C) <= w(0x30) <= w(0x38) <= fileLength` in 1,178 of 1,178.
5. **Section 1 is a triangle list.** `length == w(0x14) * 28` in **1,178 of 1,178**. Over the whole
   corpus that is 109,122 records. In 108,471 of them (99.40%) the fourth triple is a unit vector, and
   in those same 108,471 the cross product of the three vertices agrees with it. The other 651 records
   have zero area and a zero normal. The 8.8 fixed-point vertices draw a coherent area footprint in the
   `.xz` plane (two files rendered and looked at).
6. **The last block is 8-byte records.** `last section length == w(0x34) * 8` in 1,178 of 1,178;
   `w(0x34)` is 1 in 1,037 files.

## Corrections to this page's last version

- The earlier note said the first section is "signed 16-bit data … coordinate pairs and their
  reflections, not noise". That is true of the *vertices*, but it missed the record: the unit is 28
  bytes, not 6, and the fourth triple of each record is a normal, not a reflection.
- The earlier note kept the body at "undecoded". The geometry is now decoded; sections 2–4 are not.

## The BMBL comparison, and why it does not apply

The plan was to match the `.col2` body against the area's `BMBL` counts. That comparison is **not
available**: `BMBL` is a script, not a geometry block. `DqixAreaModelManifest` reads it for `0x65`
scene groups (a name and a position) and `0x6c` resource keys (texture-bank names). It carries no
triangle or vertex count, so there is nothing to compare.

This also means the map exporter's sentence — "the collision surface is the BMBL block" — is wrong,
and it is wrong in six places. The collision surface is the area's `.col2`. The corrected sentence and
the full list of places to change it are in
[`14-col2-record-layout.md` §6](14-col2-record-layout.md).

## What it is, and what it is not

**It is** the collision geometry for one map area: LZ10-wrapped, a 60-byte header, a triangle list with
per-face normals in 8.8 fixed point, and four more sections whose meaning is open.

**It is not** a visible mesh: the map exporter's model OBJ comes from `.nsbmd`, never from a `.col2`,
and the repo's own table says the same. It is not a malformed sprite — that diagnosis is already ruled
out in `DQIX-VIEWER-README.md`.

## What a reader gains

Collision geometry as a second OBJ beside the model OBJ, with no unknown field used: vertices at
`i16 / 256`, winding as stored, and the normal at `+18` as the face normal. The map export path, the
map id pairing (`.ambl` + `.amdj`) and the OBJ writer already exist. That is acceptance row D10's
geometry half.

## What is still not known

- Sections 2, 3 and 4. Five candidate layouts fail; the counts are in the layout page. The element
  count is not in the 60-byte header.
- The 4 bytes at the end of each triangle record. Their size is proven; their meaning is not. The low
  `u16` is a multiple of 3 in **every** one of the 109,122 records, there are only 63 distinct low
  values, and 1,848 distinct pairs — but nothing in the file indexes them, so I do not name them.
- The words at `0x08`–`0x18` of the header, which are neither offsets nor counts nor floats.

## Why the report counts it as unidentified

The extension map has no `.col2`. `DqixResourceCatalog.FamilyOf` returns `unknown` even though
`DqixAreaScenes` and `DqixMapGeometryExport` both name it. A family-map gap, not an evidence gap.
