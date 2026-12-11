# Script and placement viewers (COV-05), re-run on the v4 census

Run on 2026-12-11 against the retail ROM with
`%TEMP%\a03-census-v4\census.csv`. All readers are read-only and write only to their output
folder. No script is executed and no complete interpretation is claimed.

## 1. Script files resolved

`tests/readers/script/Invoke-DqixScriptShapes.ps1` (74.7 s): **1,724 occurrences resolved,
1,724 SHA-256 matched, 0 unresolved**, 1,413 LZ10 members and 311 stored members, 186 shapes.
The family is 1,721 `script` occurrences plus 3 `minimap-manifest` rows.

## 2. Instruction lists: the SB2 bank

`tests/readers/event/Invoke-DqixEventScript.ps1`, family `event-script`:

| Measure | Value |
|---|---:|
| Occurrences | 736 |
| Parsed | 734 |
| Refused, named | 2 |
| Instructions | 1,125,728 |
| Strings | 17,382 |
| String references | 1,531 |
| Null references | 0 |
| Unresolved references | 0 |

The two refusals keep their cause: `data/data/scenario/title_gyalel.stb` has opcode 0x4b40
claiming 76 arguments, so the walk crosses `entry_offset`; `inevent.stb` is inside a file
that is not a GPC2 container, so the member cannot be reached by that path. In the earlier
run the reader used a fixed CSV column index and read zero rows against the new census;
it now reads the header by name.

The opcode walk (`tests/readers/opcodes/Invoke-DqixOpcodeNames.ps1`) walks the same 736
files with the published 3-word instruction shape: 2,489 sections, **646,542 instructions,
0 invalid operands**, 19,962 shape-A code bytes, 1,939,626 shape-B words. The two
instruction counts come from different walks (whole section list vs. the published shape)
and are reported apart, not merged.

Named event opcodes: 23. Raw event opcodes: 1. Calls 20,335, jumps 4,493, compares 3,212,
engine invocations 77,825. An unknown instruction stays in the count and keeps its raw
opcode; none is given a name.

## 3. Battle-action instructions

`Invoke-DqixBattleActionTable.ps1`: 930 occurrences, 930 resolved with SHA, 930 parsed,
1,868 sections, 115,107 records. The tag walk reports 26,556 records, 21 named tags and 98
raw tags. Earlier bounds checks pass 67,665 of 67,665 records.

## 4. Screen layers

`Invoke-DqixScreenLayers.ps1`: 38 occurrences, 38 resolved with SHA, 0 LZ10, 930 members
parsed, 1,868 sections, 115,107 records, 930 `ok`, 0 refused.

## 5. Placement coordinates

The scene loader (`DqixAreaScenes.Load`) decodes BMDJ opcode `0x6f` in four dialects (7,
10, 13 or 14 typed arguments) into key, resource, position, parent, scale, rotation and
flags. The same rule builds `DqixAreaModelManifest.PlacementRecord`.

**Not run headless this cycle.** The loader takes an unpacked area directory (the AMBL +
AMDj pair), and preparation of that directory is owner-gated and was not started. The
count of `.bmdj` files and their shapes is in the script census (the bmdj shape rows in
`script-shapes`), but no coordinate is claimed from that census. What would settle it: an
unpacked area directory, or an approval to prepare one.

## 6. Maps and NPC relationships

- Maps: the 6 movie-free map archives are not needed here; the census names every `.ambl`
  and `.amdj` occurrence. No new map decode was made this cycle.
- NPC relationships: **not decoded**. No reader here finds an NPC identity, and an event
  string is text, not an NPC id. The census has 1,724 script occurrences and 736 SB2
  banks; none carries a verified NPC table. This stays unknown rather than guessed.

## 7. Limits

- No execution and no comprehensive interpretation.
- 2 SB2 refusals, each with its cause; 13 battle-action occurrences unresolved in the
  opcode walk (917 of 930 resolved there) while the battle-action reader itself resolves
  930 of 930. The difference is the opcode walker's tag reading, not the record table.
- Placement coordinates and NPC relationships remain open as stated above.
