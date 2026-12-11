# AMBL and BMBL: area groups and texture banks

An `ambl` archive names the groups in an area and the shared texture banks they use. It is the input
that a BMDJ script then fills. Status: implemented in the area scene loader and measured on a retail
area (2026-12-11).

## 1. The archive

`data\data\map\B01M05.ambl` is a NARC (see `narc-census.md` for the container rules) with three members:

| Member | Size | Content |
| --- | --- | --- |
| `B01M0500.bmbl` | 107 stored / 176 decoded | the group script, LZ10-compressed |
| `B01M0500.dat` | 41 | small data record, not decoded here |
| `B01M05T1.nsbtx` | 17,269 | the shared texture bank |

A member that starts with `0x10` is LZ10: bytes 1 to 3 hold the decoded length.

## 2. The BMBL script

The script uses the same encoding as BMDJ (`bmdj.md` §3): count, string offset, string length, then
instructions of u16 opcode, u8 argument count, 2-bit tags and 4-byte arguments.

Opcodes the loader reads:

| Opcode | Meaning |
| --- | --- |
| `0x65` | Group: at least 5 arguments; argument 4 is the group name, arguments 1 to 3 its position. |
| `0x6c` | Texture bank name list. |
| `0x64`, `0x66`, `0x68`, `0x6a`, `0x6e`, `0x70`, `0x7b` | Accepted and carried, not interpreted. |

Every `.nsbtx` member of the archive is also treated as a bank, even when `0x6c` does not name it,
because some areas ship a bank without listing it.

## 3. Measured area

`data\data\map\B01M05.ambl`, 17,544 bytes, SHA-256
`fe7aea94b26a3c9403dbe52b1d4e92f4a75dd3703a36ecb37c26a7bf7501e5e7`.

| Measure | Value |
| --- | --- |
| members | 3 |
| `B01M0500.bmbl` | 107 stored, 176 decoded, SHA-256 `00fcbdf82e8558b60ca46ef46f928396172da9b4acce0607bc5580d18db8d5c9` |
| instructions | 9 |
| opcodes | `0x64` 1, `0x65` 1, `0x66` 1, `0x68` 1, `0x6a` 1, `0x6c` 1, `0x6e` 1, `0x70` 1, `0x7b` 1 |
| groups | 1, named `B01M0500`, position `0,0,0` |
| bank | `B01M05T1` |

One group, one bank, nine instructions: this is the smallest useful area shape, and it matches the nine
resources and nine placements that its `B01M05.amdj` companion declares.

## 4. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixNarcCensus.ps1 -ExtractMember "<ws>\...\map\B01M05.ambl|B01M0500.bmbl|$env:TEMP\bmbl.bin"
. .\CompileAll2.ps1
$d = [DqixModelResources]::Lz10([IO.File]::ReadAllBytes("$env:TEMP\bmbl.bin"), [Threading.CancellationToken]::None)
([DqixAreaScenes]::ReadScript($d)).Count
```

Expected: `176`, `9` for the decoded size and the instruction count.

## 5. Unproved

- The meaning of `0x64`, `0x66`, `0x68`, `0x6a`, `0x6e`, `0x70` and `0x7b`.
- The `dat` member. It is 41 bytes and is not read by the loader.
- Whether a group may appear twice, or a bank may belong to two groups.

## For the port

A native implementation must take the group list and bank list from the BMBL script, load every
`.nsbtx` member of the archive, and then bind the BMDJ resources of that group to those banks by name.
It must not assume one group per archive. The app does this in its scene preview and stops at geometry
export.

## What a viewer needs

A map viewer needs the `ambl` (groups + banks), the matching `amdj` (resources + placements from
`bmdj.md`), and the `.nsbtx` banks themselves. With those three, a group can be drawn; the app already
walks that path for its preview.
