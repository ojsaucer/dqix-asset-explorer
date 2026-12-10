# Group 5 — Collision resources (`.col2`)

**Count:** 1,178 files, 2,749,192 bytes.
**First four bytes:** `0x10xxxxxx` — LZ10 in 1,178 of 1,178.
**Decoded payload:** begins with the word `3` in 1,178 of 1,178.
**State:** explained. The wrapper and the payload type are proved; the body is not decoded.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/map/*.amdj` (NARC) | most (29 in `C04.amdj`, 16 each in `Z03M01.amdj` and `Z04M01.amdj`, …) | `C01A0000.col2`, `C01A00D1.col2` … |
| `data/map/*.ambl`, `data/map/*.mse` | rest | |

Names are the game's area and collision ids: the fourth name character is `A` for a collision path,
which is the rule `InitializeZoneResourceNode` uses
(`DQIX-SCENE-AREA-RESEARCH.md` §2 step 5).

## What the parent says about the member

The parent is the area archive (`.amdj`), a NARC. Its member table gives the name and the index;
`BMBL` in the same archive carries the area metadata that says which groups to instantiate. The
`.col2` name itself is what selects the collision loader in the game's own dispatcher.

## Evidence

1. **Every file is LZ10.** Type byte `0x10` and a 24-bit decoded size; the pass decoded all 1,178
   with zero failures. `C01A0000.col2` is 9,844 stored bytes → 15,388 decoded.
2. **The decoded first word is `3`.** That matches the finding already recorded in
   `DQIX-VIEWER-README.md`: "the ambiguous COL2 wrapper was independently proven to be a complete
   482-byte LZ10 stream yielding a 776-byte native type-3 resource". My independent pass over all
   1,178 files gives the same type word, so the "type-3 body" statement holds group-wide, not for
   one sample.
3. **The role is already in the repo's own table.** `DQIX-SCENE-AREA-RESEARCH.md` §1 lists
   `COL2 | 1,178 | Collision resources, not visible scene meshes` — the same count my pass found.
4. **The map exporter already reports it as undecoded.** `whole-rom-coverage.md` says the collision
   OBJ is "empty with a comment, because the BMBL block is not decoded".

## What it is, and what it is not

**It is** the collision body for one map area, LZ10-wrapped, with a type word the runtime loader
checks.

**It is not** a visible mesh: the repo's own table says so, and the map exporter's model OBJ comes
from `.nsbmd`, never from a `.col2`. It is also not a malformed sprite — that diagnosis is already
ruled out in `DQIX-VIEWER-README.md`.

## What a reader gains

Collision geometry as a second OBJ beside the model OBJ. The map export path, the map id pairing
(`.ambl` + `.amdj`) and the OBJ writer already exist; only the collision body decoder is missing.
That turns an empty file with a comment into a usable navigation and placement check.

## The one experiment that settles it

Decode one type-3 body beside the `BMBL` of the same area. Take `C01A0000.col2` (the largest in
the group at 15,388 decoded bytes) and the `BMBL` member of `C01A.amdj`, and check whether the
body's word count matches the block's triangle or vertex count. If it does, the body is a triangle
or quad list and the OBJ writer can consume it directly.

## Why the report counts it as unidentified

The extension map has no `.col2`. `DqixResourceCatalog.FamilyOf` returns `unknown` for it even
though `DqixScene`/`DqixMapGeometryExport` and the research doc both name it. This is a family-map
gap, not an evidence gap.
