# Script opcodes across the corpus

Every generic script the workspace holds, read with a bound taken from each file, and counted by opcode.
This is a **frequency and shape table, not a naming table**: a count says which opcodes matter, a sample
shows the argument shape, and names are proved only where §5, §6, §6.1 and §6.2 say so. Measured 2026-12-11.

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

**The `.dat` member of an `.ambl` is also a script, not data.** All **657** of them start with `0x10`
(LZ10), all 657 expand, and all 657 read to their declared count: **1,325 instructions** in total.
`B01M0500.dat` is 41 stored and 48 decoded bytes: header `2, 32, 4, 1`, instructions `0x66 (21)` and
`0x68 (0)`, pool `T00`. An earlier reading called this member "a small data record, not decoded here";
it does not parse raw, so only the LZ path finds it. They are counted from §2 on.

## 2. Corpus

| Measure | Value |
| --- | --- |
| script files read | **2,463** |
| instructions | **65,642** |
| refusals | **6**, all by name in §4 |

The 2,463 are 155 loose `.bin`, 81 members of the three `.dat` containers, **657 `.dat` members of the
`.ambl` archives**, 148 `.npc` members, and the `.bmdj`/`.bmbl` members of the `.ambl` and `.amdj`
archives, which are LZ10 or LZ11 wrapped. Splitting the three `.dat` files added 81 files and 2,129
instructions and removed 3 of the 9 refusals; the 657 `.ambl` `.dat` members added 657 files and
1,325 instructions and no refusal.

**Read order matters.** A file is read raw first. Only when the raw read fails is an LZ wrapper tried,
and only when its declared size is plausible (32 bytes to 8 MiB, and not equal to the stored length).
Both reasons are printed when both fail. Before this rule, three files were lost to a false LZ match:
`scenario\str_inn.bin`, `bin\percol.bin` and `map\ineventdata3.bin` start with `0x10` or `0x11` as a
plain **count word** (16, 17, 17), not an LZ stamp, and they read raw.

## 3. The top twelve opcodes

The sample is the first instruction of that opcode the census met.

| Opcode | Count | One sample |
| --- | --- | --- |
| `0x66` | 10,230 | `1, 0, 10, 121, 199, 10, 190` |
| `0x65` | 6,264 | `2009/04/13 19:48:16` |
| `0x6c` | 6,009 | `B01M05T1, ` |
| `0x01` | 5,977 | `()` |
| `0x6f` | 5,652 | `0, 0, 0, 0, 0, -1, , 1, 1, 1, 0, 0, 0, 63` |
| `0x67` | 5,596 | `MonsterBattleRoadII, 3, 1, ACEA64AE4AC351A3E8C4A135E4C28D4A, 10.168.10.2, 52009` |
| `0x03` | 2,942 | `7, magic` |
| `0x74` | 2,301 | `2` |
| `0x73` | 2,301 | `0, -7.729, 0.16, -2.044, 1, 1, 1, 0, 0` |
| `0x05` | 2,033 | `0.04, 0.3, 1` |
| `0x68` | 2,147 | `0, 22000, 22010, 22122, 22018, 22070, 22093, 22099, 22071, 22039, ...` |
| `0x6e` | 1,422 | `0, 0, 0, 0` |

**The same number does different work in different families.** `0x65` carries a date string in
`charapreset.bin` and a scene name in a BMBL. A name therefore needs a proof per family.

These counts agree with `Measure-DqixOpcodeCoverage.ps1` below, on the same 2,463 scripts. Three rows
(`0x01`, `0x03`, `0x05`) were stale in an earlier version and are corrected here; `0x66` and `0x68` rose
when the 657 `.ambl` `.dat` scripts were added.

## 3.1 Coverage: which opcodes reach which scripts

A second run counts **scripts**, not instructions: an opcode's coverage is the number of scripts that
hold it at least once (`tests\v1-01\Measure-DqixOpcodeCoverage.ps1`). It reads the same 2,463 scripts
and 65,642 instructions, and finds **79** distinct opcodes.

| Opcode | Evidence | Scripts | Instructions | Where |
| --- | --- | ---: | ---: | --- |
| `0x6c` | proved: texture bank name | 1,422 | 6,009 | `.bmdj` 755, `.bmbl` 667 |
| `0x73` | proved: placement record | 381 | 2,301 | `.bmbl` 381 |
| `0x67` | proved: data row (§6.2) | 67 | 5,596 | `.bin` 52, `.bmbl` 15 |
| `0x74` | proved: placement body (§6) | 381 | 2,301 | `.bmbl` 381 |
| `0x03` | proved: bare-name reference (§6.1) | 229 | 2,942 | `.bin` 148 (the `.npc` members), `.dat` 81 |
| `0x12` | proved: stored model path, string form (§6.1) | 87 | 433 | `.bin` 57, `.dat` 30 |
| `0x65` | loader: area group | 715 | 6,264 | `.bmbl` 667, `.bin` 48 |
| `0x6f` | loader: placement (BMDJ) | 755 | 5,652 | `.bmdj` 755 |
| `0x70` | loader: group name | 1,182 | 1,197 | `.bmbl` 667, `.bmdj` 515 |
| `0x6a` | carried | 1,422 | 1,422 | `.bmdj` 755, `.bmbl` 667 |
| `0x6e` | carried | 1,422 | 1,422 | `.bmdj` 755, `.bmbl` 667 |
| `0x66` | carried | 1,384 | 10,230 | `.bmbl` 667, `.dat` member 652, `.bin` 65 |
| `0x64` | carried | 719 | 831 | `.bmbl` 667, `.bin` 52 |
| `0x68` | carried | 1,331 | 2,147 | `.bmbl` 667, `.dat` member 657, `.bin` 7 |
| `0x6b` | carried | 755 | 755 | `.bmdj` 755 |
| `0x6d` | proved in `.bmdj`: placement count (`bmdj.md` §3) | 770 | 770 | `.bmdj` 755, `.dat` member 15 |
| `0x71` | carried | 746 | 746 | `.bmdj` 746 |
| `0x7b` | carried | 509 | 509 | `.bmbl` 509 |
| `0x72` | source only (decomp table) | 421 | 978 | `.bmbl` 421 |

**The two placement names `0x6c` and `0x73` cover 1,422 scripts (57.7% of 2,463).** Those are exactly
every `.bmdj` and every `.bmbl`; `0x6c` alone reaches all 1,422, and `0x73` adds no script outside them.

**All nineteen names and carried meanings cover 2,385 scripts (96.8%).** The other **78** (3.2%) carry
none of the nineteen. `0x03` and `0x12` reach 229 of the former 307 (the 81 `.dat` container members and
the 148 `.npc` members); `0x12` adds no script outside `0x03`. The 657 `.dat` members of `.ambl` all
carry `0x66` or `0x68`.

The top unnamed opcodes by instruction count:

| Opcode | Instructions | Scripts | Where | One sample |
| --- | ---: | ---: | --- | --- |
| `0x01` | 5,977 | 158 | `.dat` 81, `.bin` 77 | `()` |
| `0x05` | 2,033 | 73 | `.bin` 63, `.dat` 10 | `0.04, 0.3, 1` |
| `0x06` | 575 | 59 | `.bin` 54, `.dat` 5 | `0.85, 1` |
| `0x08` | 572 | 94 | `.dat` 60, `.bin` 34 | `500` |
| `0x11` | 534 | 33 | `.bin` 33 | `131362, 1, 2, 118, 113, -0.04, 0.2, -9.6, 3.14` |
| `0x0e` | 374 | 44 | `.bin` 44 | `182, 0, 2, 125, 113, -3.36, 0.1, 3.88, 1.57` |
| `0x0b` | 369 | 55 | `.bin` 54, `.dat` 1 | `()` |
| `0x16` | 243 | 92 | `.dat` 81, `.bin` 11 | `4, 1` |
| `0x69` | 223 | 5 | `.bin` 4, `.dat` member 1 | `4230` |
| `0x04` | 209 | 52 | `.dat` 26, `.bin` 26 | `()` |

`0x03` and `0x12` are named in §6.1, `0x74` in §6, and `0x67` in §6.2. The leading unnamed opcode is
`0x01` (§6.1: all integer, no string); the next is `0x05` (9 integers + 4 floats). §6.3 groups the rest
by frequency and shape.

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

## 6. `0x73` and `0x74` in BMBL: one placement record, proved

I first guessed this was a BMDJ placement. It is not: **`.bmdj` holds 0 `0x73` and 0 `0x74`
instructions.** All **2,301** `0x73` and all **2,301** `0x74` are in `.bmbl`.

Every `0x73` has the same nine arguments: one integer id, three floats, three small integers
(`1, 1, 1`), and two more floats that are often `0` or `3.14159` (π). The first float triple reads as a
position: `0, -7.729, 0.16, -2.044` places object 0 at that point.

**The pair is strict.** 381 scripts hold a `0x73`, 381 hold a `0x74`, 381 hold both, and the counts are
equal in **381 of 381**. Every one of the 2,301 `0x73` instructions is **immediately followed** by a
`0x74`. So `0x74` is the body of the placement that `0x73` heads, and no other pairing exists.

**It is not "the same object id with a different second argument".** The `0x74` first argument equals
the `0x73` first argument in only **318 of 2,301** (13.8%), and the 0-based placement index in **323 of
2,301** (14.0%). `0x74` has its own shape: 0 arguments in 360, 1 in 812, and 3 to 24 in the rest (24
arguments in 415). What it carries (`tests\v1-01\Probe-DqixPlacementBody.ps1`):

| Test | Result |
| --- | --- |
| `0x74` first argument is a `0x6c` resource key of the same map's `.bmdj` | **1,795 of 1,941** with an argument (92.5%) |
| `0x74` string argument equals a map archive base name | **440 of 440** |
| `0x74` string argument equals an `.amdj` member name | 0 of 440 |
| `0x74` string argument equals a `.bmdj` `0x6c` resource name | 0 of 440 |

Two members, side by side (`Probe-DqixPlacementPair.ps1`). First `C01\C01M0400.bmbl`, 13 instructions:

| # | Opcode | Arguments |
| --- | --- | --- |
| 9 | `0x73` | `1, -8.14, 0.07, 0.634, 1, 1, 1, 0.959931, 0.959931` |
| 10 | `0x74` | `9` |
| 11 | `0x73` | `1, -7.629, 0.07, -0.139, 1, 1, 1, 0.959931, 0.959931` |
| 12 | `0x74` | `8` |

Then an excerpt of `C01\C01M0000.bmbl`, 42 instructions:

| # | Opcode | Arguments |
| --- | --- | --- |
| 11 | `0x73` | `0, -7.729, 0.16, -2.044, 1, 1, 1, 0, 0` |
| 12 | `0x74` | `2` |
| 15 | `0x73` | `1, -14.959, 0.18, -4.092, 1, 1, 1, 0, 0` |
| 16 | `0x74` | `1` |
| 17 | `0x73` | `2, 2.238, 0, 19.7, 1, 3, 1.5, 0, 4.694936` |
| 18 | `0x74` | `0, 2, 10, 0, C01M03, -1, -1, -3.6, 0.18, 2.27, 1.571, -1, -2.72, 0, 3, -2.72, 0, 3, -2.72, 0, 3, 0, 0, 0` |
| 21 | `0x73` | `2, -14.391, 0, 2.76, 1, 3, 1.3, 0, 1.500983` |
| 22 | `0x74` | `0, 14, 10, 0, C01M05, -1, -1, 6.24, 0, -0.6, -1.571, -1, 6.24, 0, -0.6, 6.24, 0, -0.6, 6.24, 0, -0.6, 0, 0, 0` |

**Proved:** `0x73` plus `0x74` is one placement record. `0x73` holds the id, position and scale; `0x74`
holds the object body: a resource key in 92.5% of cases, and a target **map archive name** in the 440
cases where it carries a string.
**Not proved:** what the other 7.5% of first arguments are, what the `1, 1, 1` triple means, and the
unit and order of the rotations. `O00` and `O01` have no `.amdj`, so 2 of the 667 `.bmbl` are outside
the resource-key test.

The body shapes are counted in `placement-shapes.md`: 0 arguments 360 records, 1 argument 812, 3
arguments 113, 4 arguments 45, 5 arguments 3, 6 arguments 22, 7 arguments 239, 8 arguments 2, 9
arguments 1, 10 arguments 204, 14 arguments 2, 15 arguments 58, 21 arguments 2, 22 arguments 5, 23
arguments 18, 24 arguments 415. Types come from the tag byte, and the 24-argument body carries the map
name at slot 4 in 415 of 415 records.

## 6.1 `0x01`, `0x03` and `0x12`: shape, and two names

`Measure-DqixOpcode0103.ps1` groups both opcodes over the 2,463 scripts.

| Measure | `0x01` | `0x03` |
| --- | --- | --- |
| instructions | 5,977 | 2,942 |
| scripts | 158 | 229 |
| families | `.bin` 77, `.dat` 81 | archive `.bin` 148 (the `.npc` members), `.dat` 81 |
| argument counts | 0 in 72, 1 in 10, 8 to 65 in the rest | 1 in 27, 2 in 196, 3 in 8, 5 in 1,401, 6 in 1,305, 7 in 5 |
| script position | first in all 158, last in 74 | first in 148, last in 78 |
| integer arguments | 70,622; 6,037 distinct; -1,007,681,536 to 1,671,823,360 | 7,127; 504 distinct; -20 to 50,523 |
| string arguments | **0** | 1,200 total, 324 distinct |
| string resolves to a map member | — | 0 of 1,200 |
| string resolves to a sprite or chara base name | — | **918 of 1,200** |

`0x01` is a variable-length integer block. It is the first instruction of every script that has it, and
it has no string argument. A resource-name reading is **rejected: 0 of 5,977**. Its values are packed
data, not ids: 6,037 distinct and far outside a 16-bit range.

`0x03` is a **bare-name reference**, proved from its 1,200 string arguments:

| Test | Result |
| --- | --- |
| string is a path or has a file extension | **0 of 1,200** |
| string is blank or a single space | 28 |
| non-blank string | **1,172** |
| archive-member string equal to a stored sprite or character base name | **918 of 1,041** |
| `.dat` string equal to any stored file | **0 of 159** |
| string equal to a map member | 0 of 1,200 |

The 159 `.dat` strings are action words (`magic` 24, `skill` 21, `magic_in` 18); the 92 distinct
unresolved archive names are animation words (`cut_01` 10, `b016a_f`, `b017a`, `death`, ...). So the name
is a **name reference, never a path**, with a different name space per family. What the unresolved
animation words select is not proved.

`0x12` has two forms. In a `.dat` member it is **one string**, and all **90** string arguments are `.chr`
paths that exist (57 distinct, `effect/ex0000.chr`, `chara/sp001p000a.chr`, ...): **90 of 90 resolve**, 0
fail. In an archive `.npc` member it is 1–3 integers and no string (288 ×`ii`, 54 ×`iif`, 1 ×`iii`). The
string form is a **stored model path**; the 343 integer-only records are not covered by that name.

## 6.2 `0x67`: a data row, and one network line

`0x67` is **not** a network call. It is the general "row of fields" opcode: **5,596** rows in **67**
scripts, each with 1 to 81 arguments. 2,602 rows carry a string. `Measure-DqixOpcode67.ps1` classifies
every string argument of every row:

| Test | Count |
| --- | --- |
| rows with a dotted IPv4 address | **1** of 5,596 |
| rows with a 12-hex-digit MAC address | **0** of 5,596 |
| rows with a 32-hex-digit (16-byte) value | **1** of 5,596 |
| rows with an address and that value | **1** |
| rows with none of the three | **5,595** |

The one address row is the whole network content of the script corpus. It is in `bin\apinfo.bin`, a file
whose name points at access-point information. That file holds 4,012 instructions: 4,009 numeric `0x66`
rows, one `0x65` date string, one `0x64` short string `090413`, and this single `0x67`:

```
MonsterBattleRoadII, 3, 1, ACEA64AE4AC351A3E8C4A135E4C28D4A, 10.168.10.2, 52009
```

That is one **connection record** of six fields: a server name, two small integers, a 16-byte value (the
shape of a WEP key; not proved), a **private** address, and a port. The rest of the file is numbers: its
only other strings are `2009/04/13 19:48:16` and `090413`, and the 4,009 `0x66` rows are integers only
(`1, 0, 10, 121, 199, 10, 190`). The scans are unique in the whole corpus: the dotted
address appears in **1** string argument, the 16-byte value in **1**, and no 12-digit MAC address appears
anywhere. `52009` is the only integer of 1024..65535 in a row that has an address.

**What the retail ROM still holds:** one developer connection record, a private `10.168.10.2`, and no
public address, next to the date strings `2009/04/13 19:48:16` and `090413`. That is dead configuration,
not game data.
What each field means is not proved.

Everything else is table data. The top strings are `None` 354, `0` 187, `Grotto` 140, `----` 139,
`Stornway` 58, `E36T86_<LG>.bin` 53, `data/scenario/cmtE36T86.stb` 53, `R01M0100` 46 and `Exterior` 35.
The rows are dominated by `prm\encbtl.bin` 1,527, `prm\encfld.bin` 1,044 and `map\maplist9.bin` 1,010,
with `bin\str_dbg_*_en.bin` and `scenario\questcancel.bin` next. So `0x67` encodes a data table row, and
the same opcode serves encounter tables, the map list and the debug string tables.

## 6.3 The unnamed opcodes: frequency and shape

`Measure-DqixUnnamedOpcodes.ps1` reads all 2,463 scripts and groups the **60** opcodes that no name
covers. The bands:

| Instructions | Opcodes (instructions / scripts) |
| ---: | --- |
| 1,000+ | `0x01` 5,977 / 158 |
| 300–999 | `0x05` 2,033 / 73, `0x06` 575 / 59, `0x08` 572 / 94, `0x11` 534 / 33, `0x0e` 374 / 44, `0x0b` 369 / 55 |
| 100–299 | `0x16` 243 / 92, `0x69` 223 / 5, `0x04` 209 / 52, `0x10` 163 / 6, `0x13` 153 / 98, `0x1a` 148 / 64, `0x02` 148 / 82, `0x0c` 119 / 70, `0x15` 115 / 60, `0x0f` 108 / 20, `0x07` 106 / 41 |
| 10–99 | `0x1d` 77 / 59, `0x1e` 77 / 59, `0x14` 76 / 33, `0x45` 49 / 39, `0x29` 47 / 17, `0x3d` 44 / 43, `0x3e` 44 / 43, `0x27` 38 / 14, `0x42` 36 / 35, `0x21` 36 / 27, `0x46` 35 / 28, `0x0d` 31 / 10, `0x43` 26 / 25, `0x41` 24 / 23, `0x2a` 24 / 12, `0x2c` 22 / 5, `0x33` 20 / 5, `0x34` 20 / 5, `0x0a` 19 / 7, `0x47` 18 / 17, `0x1f` 17 / 10, `0x3a` 15 / 15, `0x18` 14 / 14, `0x3f` 14 / 13, `0x24` 13 / 4, `0x4f` 13 / 13, `0x25` 13 / 4, `0x26` 12 / 3, `0x32` 12 / 9, `0x31` 12 / 9, `0x2b` 12 / 12, `0x44` 10 / 10 |
| 1–9 | `0x4e` 9 / 9, `0x2e` 6 / 3, `0x19` 5 / 5, `0x09` 5 / 2, `0x22` 5 / 5, `0x1b` 5 / 5, `0x23` 5 / 5, `0x36` 3 / 3, `0x2d` 3 / 3, `0x2f` 2 / 2 |

Total: **60** opcodes, **15,438** instructions (23.5% of 65,642), in **78** scripts (3.2% of 2,463) that
carry no named opcode. That is the real tail; the 7.5% figure belongs to the `0x74` bodies
(`placement-shapes.md` §6), not to the opcodes.

**Shape.** 51 of the 60 carry no string argument at all; their slots are integers or integers and
floats. The nine with a string are `0x69`, `0x13`, `0x15`, `0x14`, `0x21`, `0x33`, `0x2e`, `0x22` and
`0x36`. Four carry stored paths in some of their strings: `0x13` 56 of 116 (`event_lv5/*.chr`), `0x14` 49 of
49 (`effect/*.chr`), `0x21` 36 of 36 (`chara/*.chr`) and `0x22` 5 of 5 (`chara/*.chr`). `0x15` carries
bare animation words (`cut_01`); `0x33`, `0x2e` and `0x36` carry bare names with no extension; neither
they nor `0x15` resolve. `0x69` has 21 strings: 20 with an extension, 10 equal to a stored file name,
and 0 that resolve by full path.

**The largest group proved here is `0x03`** (2,942 instructions, §6.1): 1,172 non-blank strings are
bare names (28 are blank or a single space), none is a path, and 918 of the 1,041 archive-member names
resolve to a stored sprite or character base name. The second is `0x12` (433): all 90 strings are stored
`.chr` paths. No larger group has a content join: `0x01` (5,977) and `0x05` (2,033) carry no string at all (0 of 5,977 and 0 of 2,033), so
their arguments cannot be named by the `0x6c`/`0x67` string test.

## 7. Reproduce

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixScriptOpcodeCensus.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Probe-DqixScriptFamilies.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixOpcodeCoverage.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixOpcode67.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixUnnamedOpcodes.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Probe-DqixPlacementNonKey.ps1
```

Expected: `.bin split: total 161, script 155, text 0, opaque 6`; `.dat split: containers 3, member
scripts 81`; `script files parsed: 2463, instructions: 65642`; `refusals by name: 6`; `0x6c string
arguments: 716; names with a stored .nsbtx member: 707`; `files with 0x73, by member extension:
381 .bmbl`; `scripts read: 2463; refused: 6; instructions: 65642; distinct opcodes: 79`;
`scripts with 0x6c or 0x73 (proved names): 1422`; `scripts with any named opcode in the table below:
2385`; `0x67 instructions: 5596 in 67 scripts`; `with a dotted IPv4 address: 1`; `with a 12-digit MAC
address: 0`; `with none of the three: 5595`; `distinct dotted addresses: 1` (`10.168.10.2`).
`Measure-DqixUnnamedOpcodes.ps1` prints `scripts read: 2463; refused: 6; instructions: 65642`, then
`0x03: 2942 instructions in 229 scripts; string args 1200; base name hits 918`, and `0x12: 433
instructions in 87 scripts; string args 90 (all .chr 90); exact path 90`. `Probe-DqixPlacementNonKey.ps1`
prints `records with an argument whose first value is not a 0x6c key of the same map: 146`, `a 0x6d first
argument in the same map: 15 of 146`, `the 0x73 id immediately before it: 16 of 146`, `the 0-based
placement index: 0 of 146`, and `repeat groups whose paired 0x73 is also identical: 16 of 16`.

## 8. Unproved

- Every opcode name except `0x6c`, `0x73`, `0x74`, `0x67`, `0x03` and `0x12`, and the carried meanings;
all of those only to the level stated. `0x01`, `0x05` and the other 60 opcodes are unnamed (§6.3).
- `0x03`: what the 92 distinct unresolved archive names select, and the action words in `.dat`.
- `0x12`: the 343 integer-only records in archive `.npc` members, which the path name does not cover.
- `0x67`: what each of the six fields of the access-point row means, and what the 1-to-81 argument
  shapes select. It is named only as "a data row".
- `0x74`: the meaning of each shape from 1 to 24 arguments. The 146 non-key first values are closed as
  unexplained (`placement-shapes.md` §6.1); the 24-argument repeat is a data fact (§5.1).
- The `0x65` name "area group" and the `0x6f`/`0x70` names come from the loader, not from a measured
argument test, so they stay below `proved` in §3.1.
- The three data kinds behind the six refusals: one Shift-JIS name table, two font pairs and one `u16`
  array.
- Whether the nine unresolved `0x6c` names are broken references or live elsewhere.

## For the port

A script view needs only the reader: instruction list, argument list, opcode count. For placement, read
`0x73` and its `0x74` body from `.bmbl`: the body gives the resource key and, when it has a string, a
target map archive name. In a `.npc` script, `0x03` names a sprite or character base name. `0x67` is a
table row; the one row in `bin\apinfo.bin` with an address is a developer connection record and must not
be shown as game data. Do not switch on an opcode number outside its family.

## What a viewer needs

An area view can draw a dot at each `0x73` position today; the `0x74` body tells it which resource to
ask for, and a string in that body names another map archive, so an exit can be drawn as a link. The
last two floats of `0x73` can be ignored until one is proved. An access-point view can show the single
`apinfo.bin` connection record as dead debug data, marked as such.
