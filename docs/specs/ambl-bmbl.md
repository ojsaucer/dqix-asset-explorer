# AMBL and BMBL: area groups and texture banks

An `ambl` archive names the groups in an area and the shared texture banks they use. It is the input
that a BMDJ script then fills. Status: implemented in the area scene loader and measured on a retail
area (2026-12-11).

## 1. The archive

`data\data\map\B01M05.ambl` is a NARC (see `narc-census.md` for the container rules) with three members:

| Member | Size | Content |
| --- | --- | --- |
| `B01M0500.bmbl` | 107 stored / 176 decoded | the group script, LZ10-compressed |
| `B01M0500.dat` | 41 stored / 48 decoded | LZ10 script: `0x66 (21)`, `0x68 (0)`, pool `T00` |
| `B01M05T1.nsbtx` | 17,269 | the shared texture bank |

A member that starts with `0x10` is LZ10: bytes 1 to 3 hold the decoded length.

## 2. The BMBL script

The script uses the same encoding as BMDJ (`bmdj.md` §3): count, string offset, string length, then
instructions of u16 opcode, u8 argument count, 2-bit tags and 4-byte arguments.

### 2.1 Header: 16 bytes, four words, no name id

Every word of the header is now measured on all **667** `.bmbl` members of the 681 `map\*.ambl`
archives (`tests\v1-01\Probe-DqixBmblHeader.ps1`):

| Offset | Size | Field | Measured |
| --- | --- | --- | --- |
| 0x00 | 4 | instruction count | 1 to 2,189 |
| 0x04 | 4 | string-pool offset | inside the file |
| 0x08 | 4 | string-pool length in bytes | equals the stored text plus its NULs |
| 0x0C | 4 | string count | equals the NUL count of the pool in **667 of 667** |

The header holds no other field. The `B01M0500.bmbl` header is `9, 144, 18, 2`: nine
instructions, pool at 144, 18 pool bytes, two strings. The pool is `B01M0500\0B01M05T1\0`.

Between the last instruction and the pool offset there can be **padding**: 0, 4, 8 or 12 bytes, always
`0xFF` (311 members 12 bytes, 189 members 4 bytes, 87 members 8 bytes, 80 members none, of the 667).
Both the instruction end and the pool offset are 4-byte aligned.

**No map name id is in the header.** A scan of every u16 and every u32 at every 2-byte offset of the
16 header bytes against the 461 ids of `mapname.bin` finds 314 u16 positions, and every one of them is
inside a known word: 225 on the string count, 86 on the pool offset, 3 on the pool length (the same 314
positions give the same result as u32). **No id of 19,999 or above is ever hit.** The
same scan on the 587 padding regions finds **0** hits, and the pool strings find **0** strings equal to
a `mapname.bin` text. Section 6 of `mapname.md` closes that question.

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
| `B01M0500.dat` | 41 stored, 48 decoded; 2 instructions `0x66 (21)`, `0x68 (0)`; pool `T00` |
| instructions | 9 |
| header | `09 00 00 00 90 00 00 00 12 00 00 00 02 00 00 00` |
| instructions span | 16 to 132, then 12 bytes `0xFF` padding |
| opcodes | `0x64` 1, `0x65` 1, `0x66` 1, `0x68` 1, `0x6a` 1, `0x6c` 1, `0x6e` 1, `0x70` 1, `0x7b` 1 |
| groups | 1, named `B01M0500`, position `0,0,0` |
| bank | `B01M05T1` |

One group, one bank, nine instructions: this is the smallest useful area shape, and it matches the nine
resources and nine placements that its `B01M05.amdj` companion declares.

## 4. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixNarcCensus.ps1 -ExtractMember "<ws>\...\map\B01M05.ambl|B01M0500.bmbl|$env:TEMP\bmbl.bin"
. .\scripts\CompileAll2.ps1
$d = [DqixModelResources]::Lz10([IO.File]::ReadAllBytes("$env:TEMP\bmbl.bin"), [Threading.CancellationToken]::None)
([DqixAreaScenes]::ReadScript($d)).Count
```

Expected: `176`, `9` for the decoded size and the instruction count.

## 5. Unproved

- The meaning of `0x64`, `0x66`, `0x68`, `0x6a`, `0x6e`, `0x70` and `0x7b`.
- Whether the header word at `0x0C` counts strings in a `.bmdj` too. Only `.bmbl` was measured (667 of 667).
- The `.dat` script. It reads as `0x66 (21)` and `0x68 (0)`; neither meaning is proved. All 657
  `.dat` members of the 681 `.ambl` archives expand and parse (1,325 instructions), so it is a script
  family, not one stray file.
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
