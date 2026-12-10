# Group 5 — Collision resources (`.col2`)

**Count:** 1,178 files, 2,749,192 bytes.
**First four bytes:** `0x10xxxxxx` — LZ10 in 1,178 of 1,178.
**Decoded payload:** first word `3` in 1,178 of 1,178.
**State:** named as collision; wrapper and header measured; body undecoded.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/map/*.amdj` (NARC) | most (29 in `C04.amdj`, 16 each in `Z03M01.amdj` and `Z04M01.amdj`, …) | `C01A0000.col2`, `C01A00D1.col2` |
| `data/map/*.ambl`, `data/map/*.mse` | rest | |

Names are the game's area and collision ids. The fourth name character is `A` for a collision path,
the rule `InitializeZoneResourceNode` uses (`DQIX-SCENE-AREA-RESEARCH.md` §2 step 5).

## What the parent says about the member

The parent is the area archive (`.amdj`), a NARC. Its table gives the name and the index. The
`BMBL` block in the archive carries the area metadata that says which groups to instantiate.

## Evidence

1. **Every file is LZ10.** Type byte `0x10` and a 24-bit decoded size; all 1,178 decode with zero
   failures. `C01A0000.col2` is 9,844 stored bytes → 15,388 decoded; the largest is 66,396.
2. **The decoded first word is `3`.** That matches `DQIX-VIEWER-README.md`: "the ambiguous COL2
   wrapper was independently proven to be a complete 482-byte LZ10 stream yielding a 776-byte native
   type-3 resource". My pass over all 1,178 files gives the same type word, so the "type-3 body"
   statement holds group-wide, not for one sample.
3. **The role is already in the repo's own table.** `DQIX-SCENE-AREA-RESEARCH.md` §1 lists
   `COL2 | 1,178 | Collision resources, not visible scene meshes` — the same count this pass found.
4. **The body has a fixed 60-byte header.** The word at `0x24` is `60` in 1,178 of 1,178 files, and
   the word at `0x38` lands within 64 bytes of the body end in 1,173 files. Between them sit three
   more offsets (`0x28`, `0x2C`, `0x30`) that ascend. So the body is: 60-byte header, then sections at
   those offsets, and the last section runs to the end.
5. **The first section is signed 16-bit data.** After `0x3C` the words are small signed values (73%
   below 2048 in magnitude in the first 200 bodies), with repeating triples such as `-1434, -3072,
   -4096, 1434, 3072, 4096` — coordinate pairs and their reflections, not noise.

## The BMBL comparison, and why it does not apply

The plan was to match the `.col2` body against the area's `BMBL` counts. That comparison is **not
available**: `BMBL` is a script, not a geometry block. `DqixAreaModelManifest` reads it for `0x65`
scene groups (a name and a position) and `0x6c` resource keys (texture-bank names). It carries no
triangle or vertex count, so there is nothing to compare.

This also means the map exporter's sentence — "the collision surface is the BMBL block" — is a
statement about where the *loader* gets its collision data, not about a geometry table inside
`BMBL`. The geometry-shaped bytes are in `.col2`.

## What it is, and what it is not

**It is** the collision body for one map area: LZ10-wrapped, a 60-byte header, then sections whose
first is a signed 16-bit coordinate stream.

**It is not** a visible mesh: the map exporter's model OBJ comes from `.nsbmd`, never from a
`.col2`, and the repo's own table says the same. It is not a malformed sprite — that diagnosis is
already ruled out in `DQIX-VIEWER-README.md`.

## What a reader gains

Collision geometry as a second OBJ beside the model OBJ. The map export path, the map id pairing
(`.ambl` + `.amdj`) and the OBJ writer already exist; only the section decoder is missing. The header
is now measured, so the work is "read four offsets and one int16 stream", not "reverse a format".

## The one experiment that settles it

Decode section 1 of `C01A0000.col2` (the largest, 15,388 decoded bytes) as `int16` triples and check
that the section length is a whole number of triples and that the values fall inside the map's own
model bounds (the map exporter already prints those bounds). If they do, section 1 is a vertex list
and sections 2–4 are the index or face data.

## Why the report counts it as unidentified

The extension map has no `.col2`. `DqixResourceCatalog.FamilyOf` returns `unknown` even though
`DqixAreaScenes` and `DqixMapGeometryExport` both name it. A family-map gap, not an evidence gap.
