# `.npc` scenario archives

`.npc` is not a format of its own: it is a **NARC container**, and its members are script tables. Status:
container and members measured (2026-12-11).

## 1. Container

74 files in `data\data\scenario`, one per area script set (`C01.npc`, `D03.npc`, ...). The layout is the
NARC layout in `narc-census.md`: `NARC`, order `0xFFFE`, version `0x0100`, size, then `BTAF`, `BTNF`,
`GMIF`.

Every measured archive holds **two members**, named after the archive stem:

| Member | Content (from the name; the records are unread) |
| --- | --- |
| `<stem>npc.bin` | NPC definitions |
| `<stem>place.bin` | NPC placements |

The roles come from the member names. The instructions parse, but what each opcode means is not
proved, so the two roles stay a naming claim.

## 2. Measured case

`data\data\scenario\C01.npc`, SHA-256
`eca158f7b60f4b75a238253662ade7f0695f82cab61856f84afc92cd084b6e4a`:

| Measure | Value |
| --- | --- |
| members | 2 |
| `C01npc.bin` | 2,848 bytes, SHA-256 `47892dd2c667908b342e45948dbcd3443476c70fa1408412bb834bc1ab286028`, **88 instructions** |
| `C01place.bin` | 16,128 bytes, SHA-256 `aae1e477c5c441da754f1771c4bb42a1524093673c20020734a5eb0128bc6cf9`, **481 instructions** |

Both members parse with the script reader, which is the same encoding as `bmdj.md` §3: a count, a
string-pool offset and length, then instructions of opcode, argument count, 2-bit tags and 4-byte
arguments. All 148 members of the 74 archives read.

Three members are small and look like LZ because their first byte is `0x10` or `0x11`. They are not:
`D14npc.bin` (512 bytes, first word 17), `S06npc.bin` (512 bytes, 16) and `S12place.bin` (608 bytes,
16) are plain scripts whose first byte is the low byte of the count. Read raw first, and they read.

## 3. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixNarcCensus.ps1 -ListArchive "<ws>\...\scenario\C01.npc"
```

Expected: `2 members`, `C01npc.bin`, `C01place.bin`.

## 4. Unproved

- What each opcode means in these two tables. The reader proves the framing, not the semantics.
- Whether a `.npc` can hold more or fewer than two members.
- How a placement refers to a definition: by name, by index, or through a string.

## For the port

Read `.npc` with the NARC reader, then read both members with the script reader. Keep the instruction
stream and the strings; do not guess opcode meaning. The app does not read `.npc`; the census and the
script reader cover every step.

## What a viewer needs

A list of NPCs per area needs the definitions and the placements, both of which decode. To place one on
a map, a viewer needs the position arguments inside the `0x7d`-style placement records, and those are not
named yet.
