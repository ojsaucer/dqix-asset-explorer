# Two placement dialects, and the count of every placement in the game (2026-12-12)

Driver: `tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1`.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1 -RomPath <rom> -Out <dir>

It reads the census by header name, copies only the named byte range of every `.amdj` and
`.ambl` occurrence into memory, decodes the NARC, the LZ10/LZ11 member and the scene script,
and writes `area-script-instructions.csv`, `link-regions.csv`, `link-transitions.csv`,
`map-start-points.csv` and `area-script-summary.json`.

Nothing is unpacked to disk and no ROM-derived file is committed. Two areas had owner
approval for unpacking (`B01M05`, `C01M14`); this pass reads every area in memory instead,
the same way the earlier area pick was made.

## Corpus result

| | |
|---|---:|
| Area files decoded | **1,350** (669 `.amdj`, 681 `.ambl`) |
| Scene instructions | **26,817** |
| Distinct opcodes | 17 |
| Files refused | **0** |
| Areas with a placement | 669 |
| Placement records, total | **7,953** |

Every file closes: the instruction count, the string start and the argument block agree on
every member, so no file needed a fallback.

## Dialect A: `0x6F` in the AMDJ scene script

| | |
|---|---:|
| Records | 5,652 |
| Source | `.amdj` only, 5,652 of 5,652 |
| Arguments | 14 (5,577), 13 (69), 7 (6) |

This is the dialect `DqixAreaModelManifest` reads, and the one both approved areas decode.

## Dialect B: `0x73` with `0x74` in the AMBL scene script

| | |
|---|---:|
| `0x73` records | **2,301** |
| `0x74` records | **2,301** |
| `0x73` immediately followed by `0x74` | **2,301** |
| `0x73` not followed by `0x74` | 0 |
| `0x74` with no `0x73` before it | 0 |
| Areas that carry this dialect | 381 |
| `0x73` argument count | 9, on 2,301 of 2,301 |
| `0x74` argument counts | 0, 1, 3, 4, 5, 6, 7, 8, 9, 10, 14, 15, 21, 22, 23, 24 |

The 2,301 count is the owner's accepted figure, reproduced here by an independent walk of
every area file. This pass does not re-open that proof; it adds the join and the corpus count.

`0x73` argument roles, measured:

| argument | role | range over 2,301 |
|---:|---|---|
| 0 | object kind, 12 values | 0 to 12 |
| 1, 2, 3 | position X, Y, Z, float32 | X -142.5 to 161.5, Y -5.2 to 119.1, Z -108.8 to 90.5 |
| 4, 5, 6 | three more numbers, unnamed | 0 to 100, 1 to 80, -1 to 110 |
| 7, 8 | two angles in radians, unnamed | 0 to 6.2832 each |

The position arguments carry the float type bits and no scale factor, the same rule as
dialect A. Y reaches 119.1 in the corpus; most records are near a floor. That upper end is
reported as stored, not explained.

`0x74` has **16 different argument counts**, so it has no single id column. Its shapes are
reported, not named.

## The two approved areas, recounted

| area | placements `0x6F` (AMDJ) | placements `0x73` (AMBL) | total |
|---|---:|---:|---:|
| `B01M05` | 9 | 0 | 9 |
| `C01M14` | 27 | **21** | **48** |

`C01M14` holds 21 more placements than the area manifest reports, because the manifest reads
the AMDJ dialect only. The earlier "27 of 27" result is correct for that dialect and is
incomplete for the area. See the correction appended to `placement-c01m14.md`.

## `0x72`: the only named positions in area data

| | |
|---|---:|
| Records | 978 |
| Arguments | 25 (all) |
| Named target | 371 distinct strings, on 978 of 978 |
| Targets that are an area in the scan | **364** of 371 |
| Targets that are not an area | 7 (`F47`, `F55`, `M03M05`, `M07M07`, `O00`, `S09M03`, `X04M02`) |
| Connections whose target names this area back | 297 of 961 |

Argument 8 is a string on every record: the name of another area. Arguments 1 to 3 are a
position and arguments 11 to 13 are another position triple, repeated three times in the
record.

### This does not close the coordinate frame

The frame gap stays counted. Two reciprocal pairs were read to test whether the triple is the
same doorway seen from the other area, which would give one frame relation per pair:

- `C01M18` to `C01M20`: own position (-1.711, 2.061, -21.758) against the other file's triple
  (-0.480, 0.070, -3.520); the reverse record gives own (-1.790, 0, -3.678) against triple
  (-4.160, 0.300, -21.540). Z agrees within 0.22; X differs by 1.31 and 2.45; Y differs.
- `C02M02` to `C02M05`: own (10.870, 2.012, -0.013) against triple (9.970, 0.580, -1.500);
  the reverse record gives own (9.995, 0, 3.081) against triple (10.800, 1.170, 2.920). Here
  X agrees within 0.09 while Z differs by 2.9 and 4.6.

No axis agrees in both pairs, so the triple is not the counterpart position and no offset,
handedness or rotation order follows from it. The frame therefore keeps its counted gap with
the same missing measurement: **one known map-space position for a named placement, from a
source other than these scripts** — a screenshot with coordinates, a printed map, or the game
code that applies the placement transform.

## NPC relationships: measured negative, still refused

- Scene instructions that name a character archive (`.chr`, `.gp2`, `mp*`): **0 of 26,817**.
  Area scripts name model stems (`.imd`) and area names only.
- Placements that carry a character id or a character name: **0 of 7,953**.
- `0x74` argument shapes: 16, so no single id column exists to join on.
- Character archives do exist: 899 occurrences under `data/data/chara/`, named
  `mpNNNN….chr`, but nothing in map space names one.

Missing measurement, unchanged and now narrower: a decoded table or opcode that maps a
placement, or the model name it resolves to, to a character id or name. The model half is
proved (9 of 9 and 27 of 27 model joins); the character half has no source in the game data
that this pass can name.

## App and registry

- `DqixAreaModelManifest` reads `0x6F` from the `.bmdj` only. It reports 27 placements for
  `C01M14` where the area holds 48. The dialect B reader is the work item in the handoff.
- New driver, ROM-reading, not a root `Test-Dqix*.ps1`: register
  `tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1` with the other reader drivers.
## Frame check against the area cast, 2026-12-12

The area cast (`docs/specs/area-cast.md`) is the only game data that pairs a character with a
map and a position: 3,382 placement records over 197 maps in 74 archives, 3,381 of them joined
to a character.

The check this would allow — one character's cast position against the same character's
`0x73`/`0x74` placement — cannot be made. A `0x73` record is a region (type, centre, size, two
angles) and carries no character: 0 of 2,301 records do. A character is placed only by its
area's `place.bin`. There is no shared key.

The frame therefore stays a counted gap, with a sharper missing measurement: **one map's extent
in map units** — the bounding box of its collision mesh or of its models — against which the
cast positions (x −95.9 to 80.4, y −5.8 to 104.5, z −96 to 63.6) and the doorway arrivals can
be tested for scale, origin and axis order. The high Y tail is in both files (cast to 104.5,
`0x73` centres to 119.1), which is consistent with one frame but does not prove it. No offset,
factor or axis order is claimed.

## Cast reader, handoff item

New driver `tests/readers/cast/Invoke-DqixCastTables.ps1` (ROM-reading, not a root
`Test-Dqix*.ps1`). It writes `cast-characters.csv`, `cast-placements.csv`, `cast-records.csv`
and `cast-summary.json`.

- 74 archives, 0 refused, 1,401 characters (981 named), 3,382 placements (2,672 with a
  position), 197 maps.
- Columns for the viewer: `area, character_id, drawn_as, label, asset_name, unnamed_slot`
  (the driver's headers are `flag` and `kind` for the last two; the spec's words are better),
  and for placements `area, map_id, character_id, x, y, z, facing, tag, shape, index`.
- The manifest should show a per-area cast count and placement count beside the placement
  counts, as a third number that is not merged with them: a character placement is not a map
  object placement.
- This is the join the COV-05 NPC refusal was waiting on: a character id now has a name, a map
  and a position. The map half still has no map-code join, because the map list
  (`data/data/map/maplist9.bin`) is not decoded yet. That join is what a viewer needs to show a
  character in a map.
