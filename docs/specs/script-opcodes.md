# Script opcodes across the corpus

Every generic script the reader can parse, counted by opcode. This is a **frequency table, not a naming
table**: a count says which opcodes matter, and one sample argument shows the shape, but no opcode gets a
meaning here. Status: measured 2026-12-11 over the whole workspace.

## 1. The `.bin` split, by rule

161 files end in `.bin`. Each one is classified by these rules, in this order:

| Rule | Test | Count |
| --- | --- | --- |
| **script** | The reader parses it and the parsed instruction count equals the file's declared count. LZ10/LZ11 members are expanded first. | **152** |
| **text** | More than 70% of the first 4 KiB are printable ASCII or line breaks. | **0** |
| **opaque** | Anything else. | **9** |

The nine opaque files, by name: `bin\mapname.bin`, `bin\percol.bin`, `map\ineventdata3.bin`,
`pack_lv5\fd_me.bin`, `pack_lv5\fd_s7.bin`, `pack_lv5\fi_me.bin`, `pack_lv5\fi_s7.bin`,
`prm\mons_dmy.bin`, `scenario\str_inn.bin`.

**No `.bin` in this workspace is text by that rule.** The five `.bin` files in `event\` (`eventbattle.bin`,
`eventlist6.bin`, `evl_quest.bin`, `evl_quest_d.bin`, `evlist6_d.bin`) all parse as scripts. The event
language files named in `stub-events.md` are **members of `.gp2` archives**, not loose `.bin` files.

## 2. Corpus

| Measure | Value |
| --- | --- |
| script files parsed | **1,719** |
| instructions | **62,089** |
| refusals | **15**, all by name in §5 |

What the 1,719 files are: 152 loose `.bin`, 2 `.dat`, 148 `.npc` members, and the members of the 681
`.ambl` and 669 `.amdj` archives, which are LZ10 or LZ11 wrapped and are expanded before the read.

## 3. The top twelve opcodes

The sample is the first instruction of that opcode that the census met, with its arguments as the reader
prints them. A blank argument is an empty string in the file; decimals are floats.

| Opcode | Count | One sample |
| --- | --- | --- |
| `0x66` | 9,562 | `1, 0, 10, 121, 199, 10, 190` |
| `0x65` | 6,246 | `2009/04/13 19:48:16` |
| `0x6c` | 6,009 | `B01M05T1, ` |
| `0x01` | 5,896 | `67` |
| `0x6f` | 5,652 | `0, 0, 0, 0, 0, -1, , 1, 1, 1, 0, 0, 0, 63` |
| `0x67` | 5,583 | `MonsterBattleRoadII, 3, 1, ACEA64AE4AC351A3E8C4A135E4C28D4A, 10.168.10.2, 52009` |
| `0x03` | 2,746 | `113, 0, , n028a, 0` |
| `0x74` | 2,301 | `2` |
| `0x73` | 2,301 | `0, -7.729, 0.16, -2.044, 1, 1, 1, 0, 0` |
| `0x05` | 2,017 | `1, 1, 1, 19, 99, 1, 2, 125, 113` |
| `0x68` | 1,490 | `0, 22000, 22010, 22122, 22018, 22070, 22093, 22099, 22071, 22039, ...` |
| `0x6e` | 1,422 | `0, 0, 0, 0` |

## 4. What the table shows, and what it does not

**Shows:** `0x6c` carries a member name (`B01M05T1`), which the area reader already reads as a texture
bank. `0x73` and `0x6f` carry short runs of floats, which is the shape of a placement. `0x66` and `0x05`
carry long integer runs, which is the shape of a record.

**Does not show:** one meaning per number. `0x65` carries a **date string** in `charapreset.bin` and a
**scene name** in a BMBL. The same opcode number does different work in different tables, exactly as the
published script disassembler says. So a name must be proved per family, never once for all.

## 5. Refusals, by name

| File | Reason |
| --- | --- |
| `bin\battleaction.dat` | declared count over the reader's limit |
| `bin\mapname.bin` | declared count over the reader's limit |
| `bin\percol.bin` | LZ11 back-reference out of bounds |
| `bin\spell.dat` | declared count over the reader's limit |
| `bin\spell2.dat` | declared count over the reader's limit |
| `map\ineventdata3.bin` | LZ11 back-reference out of bounds |
| `pack_lv5\fd_me.bin` | declared count over the reader's limit |
| `pack_lv5\fd_s7.bin` | declared count over the reader's limit |
| `pack_lv5\fi_me.bin` | declared count over the reader's limit |
| `pack_lv5\fi_s7.bin` | declared count over the reader's limit |
| `prm\mons_dmy.bin` | declared count over the reader's limit |
| `scenario\str_inn.bin` | LZ10 size out of range |
| `D14.npc/D14npc.bin` | LZ11 back-reference out of bounds |
| `S06.npc/S06npc.bin` | LZ10 size out of range |
| `S12.npc/S12place.bin` | LZ10 size out of range |

Three of these are inside `.npc` archives, so those three archives are partly unread. Six of the nine
opaque `.bin` files appear in this list; the other three fail the parse and the text rule without a
specific reason.

## 6. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixScriptOpcodeCensus.ps1
```

Expected first lines: `.bin split: total 161, script 152, text 0, opaque 9` and
`script files parsed: 1719, instructions: 62089`.

## 7. Unproved

- Every opcode name. This table counts and shows shapes only.
- Why the 12 "count over limit" files fail: a different header, a compressed layer, or a real table that
  is not a script.
- Whether the LZ bounds failures are damaged bytes or a wrapper the decompressor does not cover.

## For the port

Read a script with the reader, count opcodes into a table like this one, and keep the argument list. Do
not switch on an opcode number without a per-family proof. The twelve opcodes above cover most of the
corpus, so a port that renders `0x6c` names and `0x73` floats shows something useful early.

## What a viewer needs

A script view needs the opcode count, the argument list and, once proved, a name per opcode in that
family. The counts in §3 tell it which twelve rows to put first.
