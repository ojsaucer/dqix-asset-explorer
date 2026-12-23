# BMDJ area placement script

A BMDJ member is the list of models an area places, and where each one sits. Status: implemented in
the area scene loader (`DqixAreaScenes.ReadScript`) and measured on a retail member (2026-12-11).

## 1. Where it lives

A map area is a pair of NARCs under `data\data\map`: `B01M05.ambl` (shared texture banks and groups)
and `B01M05.amdj` (models and scripts). `B01M05.amdj` holds 12 members; the first is
`B01M0500.bmdj`, and the rest are `.nsbmd`/`.nsbta` members it names. Member order is not significant;
the script is.

A member that starts with byte `0x10` is LZ10-compressed: bytes 1 to 3 hold the decoded length, and the
script must be decompressed before it is read. The measured member is compressed.

## 2. Script header (little-endian, decoded)

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | Instruction count, 23 in the measured member. |
| 0x04 | 4 | Offset of the string pool, from the start. `0x330` measured. |
| 0x08 | 4 | String pool length. `0x75` measured. |
| 0x0C | 4 | String count: equals the NUL count of the pool in **755 of 755** members (`Probe-DqixMapIdPlaces.ps1`). `9` in the measured member. |

## 3. Instructions

Instructions start at 0x10 and grow upward to the string pool. Each one:

| Offset | Size | Meaning |
| --- | --- | --- |
| +0 | 2 | Opcode. |
| +2 | 1 | Argument count. |
| +3 | ceil(count / 4) | Two-bit tag per argument, four tags per byte. |
| padded to 4 | | |
| then | count × 4 | Argument values, 4 bytes each. |

Tag `0`: a string offset into the pool (`-1` empty, other negatives null). Tag `1`: integer. Tag `2`:
32-bit float. Tag `3`: refused. Strings are Shift-JIS.

Opcodes the loader accepts:

| Opcode | Meaning |
| --- | --- |
| `0x6c` | Resource: key, name, flags, mask. |
| `0x6f` | Placement: key, resource, position, parent, scale, rotation, flags. |
| `0x70` | Group name. |
| `0x6d` | **Placement count**: one integer, equal to the number of `0x6f` rows in the same `.bmdj` in **751 of 751** rows (`Probe-DqixPlacementNonKey.ps1`, 2026-12-11). |
| `0x6a`, `0x6b`, `0x6e`, `0x71` | Accepted and carried, not interpreted. |
| `0x72` | Resource alternatives; refused by this loader. |

## 4. Measured member

`B01M0500.bmdj`, member 0 of `data\data\map\B01M05.amdj`:

| Measure | Value |
| --- | --- |
| stored size | 300 bytes |
| decoded size | 944 bytes |
| SHA-256 of the decoded script | `ad44decc831f40a8364c74aca46d6a1696e1cca868f74dd2d78da9a2656fd3db` |
| header | `17 00 00 00 30 03 00 00 75 00 00 00 09 00 00 00` |
| instructions | 23 |
| opcodes | `0x6a` 1, `0x6b` 1, `0x6c` 9, `0x6d` 1, `0x6e` 1, `0x6f` 9, `0x71` 1 |
| resources / placements | 9 / 9 |

Nine resources and nine placements, one each of the four table opcodes and one group name: this is a
typical small area group.

## 5. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixNarcCensus.ps1 -ExtractMember "<ws>\...\map\B01M05.amdj|B01M0500.bmdj|$env:TEMP\bmdj.bin"
. .\scripts\CompileAll2.ps1
$d = [DqixModelResources]::Lz10([IO.File]::ReadAllBytes("$env:TEMP\bmdj.bin"), [Threading.CancellationToken]::None)
$d.Length; ([DqixAreaScenes]::ReadScript($d)).Count
```

Expected: `944`, `23`.

## 6. Unproved

- The meaning of `0x6a`, `0x6b`, `0x6e`, `0x71`.
- Placement rotation order and units: the loader stores the three floats, and no renderer check was made.
- Whether `0x6f` may name a resource declared later in the same script.

## For the port

A native implementation must read the instruction stream in order, keep every placement keyed by its
id, and draw each resource at the parent chain the script gives. It must not reorder resources. The app
loads a group into a scene preview and writes geometry through the shipped converter; it no longer
renders a BMDJ itself.

## What a viewer needs

To draw an area, a viewer needs: the `amdj` and `ambl` archives, the group name from the `ambl` script,
the matching `.bmdj` member, the 9 resources bound to their `.nsbmd` members, the placement transforms,
and the shared texture banks. The app has that path; it stops at geometry export.
