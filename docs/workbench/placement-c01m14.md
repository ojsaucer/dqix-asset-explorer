# Placement on a second area with non-zero coordinates: C01M14 (2026-12-11)

> Historical record, written 2026-12-11. The manual `Get-DqixAreaModelManifest.ps1`
> command below was the method then; current preparation and startup build
> `AREA_MODEL_MANIFEST` automatically in C# (merged at `bd7d3d8`), and the script
> remains an optional wrapper. See
> [area-model-manifest-2026-12-15.md](area-model-manifest-2026-12-15.md).

## What was unpacked and what it used

- Workspace: `C:\Users\johnn\Desktop\dqix-wt\a03-ws2`
- Area: `data/data/map/C01M14`
- `C01M14.ambl` 72,720 bytes at ROM offset 89,204,736, SHA-256 `a22384a4...`
- `C01M14.amdj` 69,828 bytes at ROM offset 89,277,952, SHA-256 `d9e50ad8...`
- Bytes used: 142,548. Both copied bytes hash to the census SHA-256.
- The ROM was opened read-only. Nothing from the unpacked tree is committed.

The area was picked from a read-only scan of every `.amdj` census row, not by guessing:
`C01M14` has 27 placements, 8 of them with non-zero coordinates, and 27
declarations in its one matched script. The scan reads only census byte ranges.

## Placement records

- Group: `C01M1400` at (0, 0, 0); script `C01M1400.bmdj` matches the group name.
- Placements decoded: 27 of 27.
- Declarations: 27 (16 models, 2 packages, 9 collisions), 18 stored `BMD0` models,
  0 unattached, 0 missing members, 0 unavailable records, 0 blocked areas.
- Parent links: 18 placements with parent `-1`; 9 collision placements parented to the
  9 prop models at key 7, 9, 11, 13, 15, 17, 19 and 21, each with position (0, 0, 0)
  relative to its parent.
- Flags: 15 on all 27 placements.
- Non-zero placements: 8 (the `C01M14D1..D8` props).
- Coordinate ranges (X, Y, Z, as stored float32, no scaling applied):

| axis | minimum | maximum |
| --- | --- | --- |
| X | -14.1938 | 15.6941 |
| Y | 0 | 0.0999 |
| Z | -21.2998 | -2.5999 |

- Join rate: 27 of 27 placements resolve to a declaration (100%); 18 of 18 non-collision
  declarations have a stored `BMD0` model (100%); 27 of 27 placement links (100%).
- Refusals: 0.

## Coordinate frame

Measured properties:

- Scale: none. The position arguments carry the float type bits (value 2 in the two-bit
  type map); the loader reads them as IEEE float32 and multiplies by nothing. The numbers
  above are the stored numbers.
- Origin: area-local. The only scene group is at (0, 0, 0), so no group offset applies to
  this area; placements are relative to the group.
- Axis roles: Y is the vertical axis. Every ground prop has Y = 0.0999 or Y = 0, while X
  and Z spread over about 30 units.
- X is horizontal and symmetric: `C01M14D1` is at X = -0.8115 and `C01M14D2` at
  X = +0.8115, with equal Y (0.0999) and equal Z (-10.45). This is a measured mirror pair,
  not a name-based guess.
- Z is the other horizontal axis; the props spread from -2.5999 to -21.2998.

Counted gap: the axis handedness, the rotation order and any world offset cannot be checked
against an independent source. The repository holds no second source of map-space positions
(no landmark table, no map-space reference data), so the frame is not proved beyond what the
stored numbers and the mirrored pair show. Exact missing measurement: one known map-space
position for a named placement, from a source other than this script.

## NPC relationships

- Character ids found: 0.
- Placement names in this area fall into four kinds only: model (`C01M14D*`), collision
  (`C01A14D*`), package (`C01M14G*`) and texture bank names (`C01M14T1`, `C01M14T2`, from
  BMDJ `0x70`).
- Counted refusal, unchanged: a placement record (`0x6F00`, 14 arguments) has key, resource,
  position, parent, rotation, scale and flags only. It has no character id, no talk id and
  no name column. Exact missing measurement: a decoded record that pairs a character id
  with a placement key or a position, or a spawned-actor opcode whose arguments carry both.
  This area does not contain it, so 0 characters are placed and 0 are claimed.

## Commands and outputs

- `unpack.ps1` (temporary, outside the repository) copied the two census ranges and checked
  both SHA-256 values.
- `Get-DqixAreaModelManifest.ps1 -UnpackedDirectory .../a03-ws2/UNPACKED -Areas C01M14`
  wrote `dqix-area-model-manifest.json`: 1 area surveyed, 1 supported, 0 blocked.
## Correction, 2026-12-12: the area holds 48 placements, not 27

The manifest reads the AMDJ scene script (`C01M1400.bmdj`, opcode `0x6F`) only. The AMBL
scene script of the same area (`C01M1400.bmbl`) holds a second placement dialect, the
`0x73`/`0x74` pair: **21 more placements**, each `0x73` with nine arguments followed
immediately by its `0x74`. So the area has 27 + 21 = **48 placements**.

The measured facts above stay correct for the dialect they describe: 27 of 27 `0x6F`
placements join to a declaration and 18 of 18 to a stored `BMD0` model. The 21 `0x73`
placements use positions in the same area-local frame and the same units (for example
`9.5, 0, -23` and `-5.014, 0.8, -21.35`), and they carry no resource name, so no model join
is claimed for them.

The full corpus count is in `docs/workbench/placement-dialects-2026-12-12.md`: 5,652 `0x6F`
records and 2,301 `0x73`/`0x74` pairs over 669 areas.
