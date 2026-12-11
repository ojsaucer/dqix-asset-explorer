# `.bin` tables and scripts

`.bin` is a **name, not a format**. 161 files carry it, and they fall into at least two kinds: the
generic script table, and plain text with a small header. Status: the script kind is measured and
parses with the existing reader (2026-12-11).

## 1. Where they are

| Folder | Count |
| --- | --- |
| `scenario` | 83 |
| `bin` | 38 |
| `prm` | 20 |
| `event` | 5 |
| `pack_lv5` | 4 |
| `map` | 4 |

Event language files (`event\ev01130_en.bin` and its siblings) are the text kind: a small control table
then ASCII strings, described in `stub-events.md`.

## 2. The script kind

A `.bin` table that begins with the generic script header reads as one script:

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | Instruction count. |
| 0x04 | 4 | String-pool offset. |
| 0x08 | 4 | String-pool length. |
| 0x0C | 4 | Word, small. |
| 0x10 | — | Instructions. |

The instruction encoding is the one in `bmdj.md` §3 and is not repeated here. The same reader
(`DqixAreaScenes.ReadScript`) parses it.

## 3. Measured tables

| File | Size | Instructions | Opcodes |
| --- | --- | --- | --- |
| `bin\charapreset.bin` | 13,072 | 30 | `0x64` 1, `0x65` 29 |
| `bin\apinfo.bin` | 144,496 | 4,012 | `0x64` 1, `0x65` 1, `0x66` 4,009, `0x67` 1 |
| `scenario\C01npc.bin` (inside `C01.npc`) | 2,848 | 88 | see `npc.md` |
| `scenario\C01place.bin` (inside `C01.npc`) | 16,128 | 481 | see `npc.md` |

`apinfo.bin` is the largest measured table at 4,012 instructions: 4,009 of them are the same opcode,
which is what a per-record table looks like.

## 4. Reproduce

```powershell
. .\CompileAll2.ps1
([DqixAreaScenes]::ReadScript([IO.File]::ReadAllBytes('<ws>\...\bin\charapreset.bin'))).Count
```

Expected: `30`.

## 5. Unproved

- The opcode meanings. Only the framing and the count are proved.
- Which of the 161 files are text and which are scripts, file by file. This spec proves the four above.
- Whether a table can start with a different header word and still be a script.

## For the port

Try the script reader first: a clean parse to the declared count is the test. If it fails, treat the file
as text or as opaque bytes. Do not force a script reading on a text file. The app reads none of these
today; the census and the script reader can.

## What a viewer needs

A table viewer needs the instruction list with opcode and arguments, and a name for each opcode once one
is proved. Today it can show the argument list, which is already useful for these tables.
