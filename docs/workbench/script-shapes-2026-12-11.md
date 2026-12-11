# Script family: 186 byte-level shapes, two framings

Run on 2026-12-11 against the retail USA ROM. Tool `tests/readers/script/DqixScriptShapes.cs`,
driver `tests/readers/script/Invoke-DqixScriptShapes.ps1`. Exit 0, 72 s. Outputs in
`%TEMP%\a03-script\` (`script-shapes.csv`, `script-files.csv`, `tagged-files.csv`,
`tagged-records.csv`, `script-shapes-summary.json`, `tagged-summary.json`, `dump\`).

The occurrence bytes are read with `DqixPerFilePass.Resolve`, the container reader the per-file pass
already matched against the census SHA-256. The tool does not add a second container reader.

## What the family holds

| | |
|---|---:|
| Census `script` occurrences | 1,724 |
| Resolved, SHA-256 matching the census | 1,724 of 1,724 |
| LZ10 members (decoded before shaping) | 1,413 |
| Stored members | 311 |
| Byte-level shapes (extension + first 8 bytes + length bucket) | **186** |
| Layout framings those 186 shapes collapse to | **2** |
| Tagged tables | 1,708 files / 19,694 records |
| Not a tagged table | 16 files |

The census `script` family is a catch-all. 283 of its rows are the `.bmmp` minimap members that the
rule-gap pass already moved to `minimap` (`docs/workbench/rule-gaps-2026-12-11.md`); the shapes below
are the other 1,441 plus those 283, because the bytes are the same format.

| Extension | Occurrences | Parsed as tagged table |
|---|---:|---:|
| `.bmdj` (map `.amdj` members) | 754 | 754 |
| `.dat` (map `.ambl` members, `param.pac`, `bin`) | 670 | 654 |
| `.bmmp` (minimap) | 283 | 283 |
| `.bmed` | 12 | 12 |
| `.bpos` | 5 | 5 |

## Shapes

The 186 byte-level shapes differ only by extension, by the first bytes (which hold the record count
and the pool offset, so they differ per file) and by length bucket. When the framing is applied,
every one of them is the same tagged data table:

| Offset | Size | Meaning |
|---:|---:|---|
| 0x00 | 4 | record count |
| 0x04 | 4 | pool offset |
| 0x08 | 4 | pool size |
| 0x0C | 4 | extra word (meaning not established) |
| 0x10 | — | records: `u16 tag`, `u8 argc`, 2-bit types, `0xFF` padding to 4, then `argc` × `u32` |
| pool | pool size | NUL-terminated strings |

So the answer to "how many distinct payload shapes" is two framings: **tagged data table (1,708)**
and **not a tagged table (16)**. The 186 number is reported because it is what the bytes say before
the framing is applied; it is not 186 different formats.

## Tagged table results

- 19,694 records over 1,708 files, 16 distinct tags.
- The record walk lands exactly on the pool in 1,028 files; in all 1,708 the bytes between the last
  record and the pool are `0xFF` only.
- The pool ends inside the file in all 1,708; no file needed the 4-byte `extra` word.
- Every file has at least one string argument. The strings are the map's own model names
  (`B01M0500.imd`, `B01M05L1.imd`, `B01M05N1.imd`), so a reader can see what a table refers to.

Tag histogram (hex opcode: record count):

| Tag | Records | Tag | Records |
|---|---:|---|---:|
| 0x006F | 5,646 | 0x0071 | 745 |
| 0x006C | 5,627 | 0x0065 | 298 |
| 0x006B | 1,124 | 0x0064 | 298 |
| 0x006A | 994 | 0x0069 | 291 |
| 0x0066 | 951 | 0x0067 | 285 |
| 0x0068 | 940 | 0x007E | 90 |
| 0x006D | 848 | 0x007D | 5 |
| 0x0070 | 797 | — | — |
| 0x006E | 755 | total | 19,694 |

No tag is given a name. The opcode meanings are not established, so they stay hex.

## The 16 files that are not tagged tables

| Count | Paths | Cause |
|---:|---|---|
| 3 | `data/data/bin/battleaction.dat` (20,032 B), `spell.dat` (6,368 B), `spell2.dat` (6,368 B) | A name index, not a table: the file opens with the `.bact` member names (`sp0100.bact\0resource\act\...`). These belong to the battle-action family. |
| 13 | `data/data/tmap/param.pac!p_500..p_514.dat` | Fixed-size parameter blocks, 2,417 B each. Header is not `count/pool/size/extra` (first words `3a 20 00 00`, `ff 00 00 00`), there is no string pool, and no public layout describes them. Named reason, not a guess. |

## References used

- `birabittoh/DQ9Recompiled`, commit `96034110232421c8af8136cb1141ba2be06808df`, file
  `scripts/dq9_text_table.py`: the header and record framing, `0xFF` padding, the type bits.
- `recompsmith/Dragon-Quest-IX-Modern`, commit `052943b8ee519cea23e8d48d0baac214b489c8f3`, file
  `runtime/romdata.h`: "script records: u16 tag, u8 count, 2-bit types (0 a string, 1 a number,
  2 a float), then the words", and the `0xFFFF` end mark (not observed in our files).

Both are described as documentation of the format; no code was copied, and both claims were checked
on our bytes before use. The framing held on 1,708 of 1,724 files.

## Limits

- Tag meanings, type 3 and the `extra` word stay raw.
- The 13 `param.pac` files and the 3 `bin` name indexes have named causes, not layouts.
- The reader lists records and strings. It does not execute a script and it does not render a map.
