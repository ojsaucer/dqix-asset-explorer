# Script opcodes across the corpus

Every generic script the workspace holds, read with a bound taken from each file, and counted by opcode.
This is a **frequency and shape table, not a naming table**: a count says which opcodes matter, a sample
shows the argument shape, and names are proved only where §5 and §6 say so. Measured 2026-12-11.

## 1. The bound, and the `.bin` split

The reader no longer uses a fixed count limit. A declared count is accepted when `count * 4` — the
smallest possible instruction — fits between offset 16 and the end of the file. A count that cannot fit
is refused with the count and the largest count that would fit. The old fixed limit of 20,000 never
bound: the largest fitting count in the corpus is 2,189.

Each `.bin` file gets one of three classes, in this order:

| Class | Test | Count |
| --- | --- | --- |
| **script** | Reads to its declared count, raw or after LZ expansion | **155** |
| **text** | More than 70% of the first 4 KiB printable | **0** |
| **opaque** | Anything else, named | **6** |

The six opaque `.bin` files: `bin\mapname.bin`, `pack_lv5\fd_me.bin`, `pack_lv5\fd_s7.bin`,
`pack_lv5\fi_me.bin`, `pack_lv5\fi_s7.bin`, `prm\mons_dmy.bin`.

Three files that look like this family are **`.dat`**, not `.bin`, and they are containers, not scripts:
`bin\spell.dat`, `bin\spell2.dat` and `bin\battleaction.dat` are Level-5 PACs (`pac.md`, section 5).
Read with the PAC reader they hold **81 members**, and all 81 parse as scripts:

| File | Records | Payloads that parse |
| --- | --- | --- |
| `bin\spell.dat` | 14 | 14 |
| `bin\spell2.dat` | 14 | 14 |
| `bin\battleaction.dat` | 53 | 53 |

An earlier count of "152 script, 0 text, 9 opaque" put these three in the `.bin` bucket; they are not in
it. The `.bin` split is 155/0/6, and the `.dat` split is 3 containers and 81 member scripts.

## 2. Corpus

| Measure | Value |
| --- | --- |
| script files read | **1,806** |
| instructions | **64,317** |
| refusals | **6**, all by name in §4 |

The 1,806 are 155 loose `.bin`, 81 members of the three `.dat` containers, 148 `.npc` members, and the
`.bmdj`/`.bmbl` members of the `.ambl` and `.amdj` archives, which are LZ10 or LZ11 wrapped. Splitting
the three `.dat` files added 81 files and 2,129 instructions, and removed 3 of the 9 refusals.

**Read order matters.** A file is read raw first. Only when the raw read fails is an LZ wrapper tried,
and only when its declared size is plausible (32 bytes to 8 MiB, and not equal to the stored length).
Both reasons are printed when both fail. Before this rule, three files were lost to a false LZ match:
`scenario\str_inn.bin`, `bin\percol.bin` and `map\ineventdata3.bin` start with `0x10` or `0x11` as a
plain **count word** (16, 17, 17), not an LZ stamp, and they read raw.

## 3. The top twelve opcodes

The sample is the first instruction of that opcode the census met.

| Opcode | Count | One sample |
| --- | --- | --- |
| `0x66` | 9,578 | `1, 0, 10, 121, 199, 10, 190` |
| `0x65` | 6,264 | `2009/04/13 19:48:16` |
| `0x6c` | 6,009 | `B01M05T1, ` |
| `0x01` | 5,896 | `67` |
| `0x6f` | 5,652 | `0, 0, 0, 0, 0, -1, , 1, 1, 1, 0, 0, 0, 63` |
| `0x67` | 5,596 | `MonsterBattleRoadII, 3, 1, ACEA64AE4AC351A3E8C4A135E4C28D4A, 10.168.10.2, 52009` |
| `0x03` | 2,783 | `113, 0, , n028a, 0` |
| `0x74` | 2,301 | `2` |
| `0x73` | 2,301 | `0, -7.729, 0.16, -2.044, 1, 1, 1, 0, 0` |
| `0x05` | 2,023 | `1, 1, 1, 19, 99, 1, 2, 125, 113` |
| `0x68` | 1,490 | `0, 22000, 22010, 22122, 22018, 22070, 22093, 22099, 22071, 22039, ...` |
| `0x6e` | 1,422 | `0, 0, 0, 0` |

**The same number does different work in different families.** `0x65` carries a date string in
`charapreset.bin` and a scene name in a BMBL. A name therefore needs a proof per family.

## 4. Refusals, by name

| File | Reason |
| --- | --- |
| `bin\mapname.bin` | declared count `524289` does not fit in 8,771 bytes (largest 2,189) |
| `pack_lv5\fd_me.bin` | declared count `3157553` does not fit in 2,416 bytes (largest 600) |
| `pack_lv5\fd_s7.bin` | declared count `3157553` does not fit in 1,984 bytes (largest 492) |
| `pack_lv5\fi_me.bin` | declared count `3223089` does not fit in 3,473 bytes (largest 864) |
| `pack_lv5\fi_s7.bin` | declared count `3223089` does not fit in 3,128 bytes (largest 778) |
| `prm\mons_dmy.bin` | declared count `65974` does not fit in 1,316 bytes (largest 325) |

**Why they fail is now known, and it is not the count limit.** Their first word is text, not a number:

| File | What it holds |
| --- | --- |
| `mapname.bin` | a Shift-JIS name table: `01 00` count, then a `u16` field, a `u16` length and the text (`デバッグフロア N`) |
| `pack_lv5\fd_*.bin`, `fi_*.bin` | a font pair: version string, counts, then a glyph table (`font-banks.md`) |
| `prm\mons_dmy.bin` | a `u16` array: `0x01B6`, then `1, 2, 3, ...` |

The three `.dat` files are no longer refused: they are PACs and their 81 members read (section 1).
So the six remaining files are readable data of other kinds, not scripts. `refused-tables.md` carries
what each one holds: a `u16` array with a count that matches the monster table, and a Shift-JIS name
table with no proved id link.

## 5. `0x6c` in BMBL: a texture bank name, proved

Across the 667 archives whose `.bmbl` reads, `0x6c` carries **716 string arguments**. For **707** of
them, the name plus `.nsbtx` is a stored member of that same archive. Nine do not resolve:

`B01M73.ambl → B07M73T1`, `B01M75.ambl → B01M61T1`, `B02M02.ambl → B02M0200`, `B04M03.ambl → B04M04T1`,
`B08M03.ambl → B08M01T3`, and four more of the same shape.

**Proved:** `0x6c` names a texture bank, and the bank is stored in the same archive in 707 of 716 cases.
**Not proved:** where the nine other names live (a sibling archive is likely, a broken reference is also
possible).

## 6. `0x73` in BMBL: a placement, proved to shape

I first guessed this was a BMDJ placement. It is not: **`.bmdj` holds 0 `0x73` instructions.** All
**2,301** of them are in `.bmbl`, in **381** archives.

Every one of the 2,301 has the same nine arguments: one integer id, three floats, three small integers
(`1, 1, 1`), and two floats that are often `0` or `3.14159` (π). The first float triple reads as a
position: `0, -7.729, 0.16, -2.044` places object 0 at that point.

**Proved:** `0x73` is a `.bmbl` placement record of fixed shape, id first, then a three-float position.
**Not proved:** the meaning of the last two floats (a rotation is the likely one), the meaning of the
`1, 1, 1` triple, and the unit of the position.

## 7. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixScriptOpcodeCensus.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Probe-DqixScriptFamilies.ps1
```

Expected: `.bin split: total 161, script 155, text 0, opaque 6`; `.dat split: containers 3, member
scripts 81`; `script files parsed: 1806, instructions: 64317`; `refusals by name: 6`; `0x6c string
arguments: 716; names with a stored .nsbtx member: 707`; `files with 0x73, by member extension:
381 .bmbl`.

## 8. Unproved

- Every opcode name except `0x6c` and `0x73`, and both of those only to the level above.
- The three data kinds behind the six refusals: one Shift-JIS name table, two font pairs and one `u16`
  array.
- Whether the nine unresolved `0x6c` names are broken references or live elsewhere.

## For the port

A script view needs only the reader: instruction list, argument list, opcode count. For placement, read
`0x73` from `.bmbl` and show the id and the three floats. Do not switch on an opcode number outside its
family.

## What a viewer needs

An area view can draw a dot at each `0x73` position today; the id tells it which object to ask for, and
the last two floats can be ignored until one is proved.
