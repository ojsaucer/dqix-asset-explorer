# Placement and NPC pass on one unpacked area: B01M05 (2026-12-11)

> Historical record, written 2026-12-11. The manual `Get-DqixAreaModelManifest.ps1`
> command below was the method then; current preparation and startup build
> `AREA_MODEL_MANIFEST` automatically in C# (merged at `bd7d3d8`), and the script
> remains an optional wrapper. See
> [area-model-manifest-2026-12-15.md](area-model-manifest-2026-12-15.md).

## What was unpacked and what it used

Owner approval: one area directory, inside the workspace, no full-ROM preparation.

- Workspace: `C:\Users\johnn\Desktop\dqix-wt\a03-ws`
- Area: `data/data/map/B01M05`
- `B01M05.ambl` 17,544 bytes at ROM offset 79,795,712, SHA-256 `fe7aea94...` (census row)
- `B01M05.amdj` 17,308 bytes at ROM offset 79,813,632, SHA-256 `5a5c5069...` (census row)
- Bytes used: 34,852 in total. Both stored SHAs equal the census SHA-256.
- The ROM was opened read-only. Nothing from the unpacked tree is committed.

## Placement records

The AMDJ is a 12-member NARC; member 0 is the 944-byte `B01M0500.bmdj` scene script
(LZ11, decompressed). The script holds 23 instructions with a 16-bit opcode word:

- 9 x `0x6F00` placements, 14 arguments, type map `0xA5`.
- 9 x `0x6C00` resource declarations, 4 arguments.
- `0x6500` group, `0x6A00`, `0x6B00`, `0x6D00`, `0x7100` as the loader's remaining opcodes.
- No `0x73`/`0x74` opcode exists in this area. The owner's `0x73`/`0x74` proof (2,301 of
  2,301) is accepted as evidence and was not re-opened.

Placement arguments, read with the loader rule `position = args 2..4`:

| key | resource | name | parent | flags | X | Y | Z |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 0 | 0 | B01M0500 | -1 | 15 | 0 | 0 | 0 |
| 1 | 1 | B01M05L1 | -1 | 46 | 0 | 0 | 0 |
| 2 | 2 | B01M05N1 | -1 | 33 | 0 | 0 | 0 |
| 3 | 3 | B01M05L2 | -1 | 34 | 0 | 0 | 0 |
| 4 | 4 | B01M05L3 | -1 | 38 | 0 | 0 | 0 |
| 5 | 5 | B01M05N2 | -1 | 33 | 0 | 0 | 0 |
| 6 | 6 | B01M05N3 | -1 | 40 | 0 | 0 | 0 |
| 7 | 7 | B01M05L4 | -1 | 14 | 0 | 0 | 0 |
| 8 | 8 | B01M05N4 | -1 | 1 | 0 | 0 | 0 |

- Records decoded: 9 of 9.
- Coordinates: every placement of this area is at the origin (0, 0, 0); the scene group
  `B01M0500` is also at (0, 0, 0). This area therefore has no non-zero coordinate to
  cross-check. That is a measured result for this area, not a dropped field.
- Map name join: 9 of 9 placements sit in the one matched group `B01M0500`, which carries
  the script `B01M0500.bmdj` (the group name is the map name of this archive).
- Model join: 9 of 9 placement resources resolve to a declared record and then to a stored
  `.nsbmd` with signature `BMD0`. 9 declarations, 9 stored models, 0 unattached models,
  9 placement links, 0 missing members, 0 unavailable records, 0 blocked areas.
- Join rate: 9 of 9 for group, name and model (100%). Refusals: 0.

## NPC relationships

- Placements whose resource name is `<area>N<k>`: 4 (`B01M05N1` .. `B01M05N4`).
- Characters identified: 0.
- Counted refusal: the `0x6F00` record carries key, resource, position, parent, rotation,
  scale and visibility only. It has no character id, talk id or name column, and no other
  decoded table in this area names a character. Exact missing measurement: a record that
  pairs a character or NPC id with a placement key. Each of the 4 NPC-shaped placements
  resolves to a model, so the model half is proved; the character half is refused with
  this cause.

## Commands and outputs

- `Get-DqixAreaModelManifest.ps1 -UnpackedDirectory .../a03-ws/UNPACKED -Areas B01M05`
  wrote `dqix-area-model-manifest.json` (Totals: 1 area, 1 supported, 9 declarations,
  0 blockers).
- Probe `bmdj-probe.ps1` (temporary, outside the repository) decoded the 16-bit opcode walk
  and the 14 arguments of each placement.
