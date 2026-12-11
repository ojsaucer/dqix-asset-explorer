# Tables the script reader refuses

Six files are refused by the script reader. This spec says what each one really is, and — where the
picture does not fit a simple layout — says so and stops. Measured 2026-12-11. No layout below is
invented; every field named here is one the bytes show. The three `.dat` files that used to be refused
are solved and stay in section 1, because the failed guess is worth keeping.

## 1. `spell.dat`, `spell2.dat`, `battleaction.dat`: solved, they are PACs

**These three are no longer refused.** They are Level-5 PAC containers (`pac.md`, section 5). The record
name sits at the start of each 80-byte record, the payload follows it, and every payload is a script:

| File | Records | Payloads that parse as scripts | Bytes |
| --- | --- | --- | --- |
| `bin\spell.dat` | 14 | 14 | 6,368 |
| `bin\spell2.dat` | 14 | 14 | 6,368 |
| `bin\battleaction.dat` | 53 | 53 | 20,032 |

One caution for a reader: the bytes after the name's NUL are **not** zero. The same template text sits
there in every record (`\resource\`, then CP932 bytes, then `\out\sp409.bact`). The name ends at the
first NUL.

**The earlier guesses.** A list of NUL-separated resource paths was tested and failed. Split on NUL and
count:

| File | Bytes | Parts after NUL split | Parts that look like a name/path | Parts ending `.bact` |
| --- | --- | --- | --- | --- |
| `bin\spell.dat` | 6,368 | **2,467** | 76 | 30 |
| `bin\spell2.dat` | 6,368 | **2,467** | 76 | 30 |
| `bin\battleaction.dat` | 20,032 | **7,697** | 343 | 108 |

A list of 30 or 108 paths does not give 2,467 or 7,697 parts. Most parts are binary: the first 64 bytes
of `spell.dat` read `sp0100.bact\0resource\act\spex\x01 7\0ut\sp0133.bact\0#$%&'()*+,-./0123P\0\0\0`, and
from byte 72 the bytes are small little-endian numbers and opcode-like pairs (`01 00 00 ff 1d 00 01 01
41 42 0f 00 ...`).

The names are **record labels**, not paths. Each one names its own record inside the `.dat`. Measured
against 35,418 distinct member names from 123 `.pac` files, 4,129 NARCs and 1,671 GPC2 archives
(`Measure-DqixBactResolution.ps1`), **20 of the 53** `battleaction.dat` names also exist in
`data\skill\actspl.nsarc` (84 members). The other **48** names have no member in any container, and they
need none, because the payload is inside the `.dat`. The 48 are listed in
`docs\workbench\battleaction-index-test.md`, section 4. That question is closed.

`battleaction.dat` does **not** index `actspl.nsarc` by position: **1 of 53** positions agree. The 20
shared names do ascend in the same order, which fits a filtered copy, not an index.

**Verdict: a container of scripts, with a name per record. Read it with the PAC reader, then read each
member as a script.** The two `spell` files are the same size and shape; only record 0 differs
(`sp0100.bact` against `sp0009.bact`).

## 2. `mapname.bin`: names are there, the mapping is not

8,771 bytes, SHA-256 `9d15e0df53039a1dbfe1e622b6501857c107521b9743a4bfccce850a214bffd1`. Names are
Shift-JIS and readable: `デバッグフロア N`, `ベッドテスト`, `モンスターモデフ…`. The first word is `01 00`.
Records do **not** have a constant shape: some are preceded by two `u16` words (`08 00 0c 00` + 12
bytes), some by three (`03 00 08 00 14 00` + 20 bytes), and the length word matches the text byte
count in some records (12, 20) but is 2 short in others (14 against 16 bytes of text, where the text
ends in an ASCII space and `N`).

**Rule proved: `u16 id, u16 8, u16 length, text`, read from byte 0.** It walks the whole file to
8,771 in **463 records**, with no header, no terminator, no padding and no special case
(`mapname.md`). The earlier reading failed because it started at byte 2 and took a trailing `u16` that
belongs to the next record.

The same name string also sits in the pool of `bin\debugstr.bin`, a 464-byte script with 20
instructions, so the names are real game text. But the byte that would link a name to a map id is not
identified.

**Verdict: 463 records of `u16 id, u16 8, u16 length, text`, walked to the last byte. The id is not a
map-file id: 0 of 463 names and 0 of 62 high ids were found in any `.ambl` script, and the 16-byte
`.bmbl` header, its padding, its pool, the `.bmdj` header and the `.dat` member hold no name id either.
The map-file link is closed as absent; see `mapname.md` §6.**

## 3. `mons_dmy.bin`: a `u16` array, and one value that matches

| Measure | Value |
| --- | --- |
| size | 1,316 bytes |
| SHA-256 | `d6d8e8ac9f3775ca0953b31924baec72ef89be446433ae2785b4ea4716587ec9` |
| elements | **658** (`1316 / 2`, exact) |
| first values | `438, 1, 2, 3, 4, 5, 6, 7` |
| largest value | 10,280 |

The first element, **438**, is the record count of a file already measured independently:
`prm\mon_btldata.nat` is 57,820 bytes, and `132 × 438 + 4 = 57,820` exactly. So `mons_dmy.bin` opens with
the monster record count, and that count agrees with the monster table's own size.

The count splits the array exactly: **1 + 438 + 219 = 658**. The two blocks behave differently.

| Range | Count | Min | Max | Distinct | Order |
| --- | --- | --- | --- | --- | --- |
| `v[1..438]` | 438 | 1 | 900 | 438 | non-decreasing, `1, 2, 3 …` with gaps (index 65 is 75) |
| `v[439..657]` | 219 | 2,056 | 10,280 | 38 | not sorted (`4108, 3088, 3088, 5136 …`) |

The first block is 438 distinct values in ascending order, so it reads as a sorted id list. The second
block repeats 38 values across 219 slots, so it does not read as ids. Why 219, and what the second block
holds, is not proved.

**Three tests on the second block, all measured** (`Probe-DqixMonsDmyBlocks.ps1`):

| Test | Result |
| --- | --- |
| Can a block-2 value index block 1 (0- or 1-based)? | **0 of 219** — no value is below 2,056 |
| Is block 2 the same kind of number as block 1? | **no** — 0 of 219 values fall in the block-1 range 1..900 |
| Is it one value per second monster? | **not proved** — the split fits 219 = 438 / 2, but block 1 has 220 even values, not 219, and only 22 of 109 neighbouring block-2 pairs are equal |

All 38 distinct block-2 values are multiples of 4, from 2,056 to 10,280. That reads as a byte offset or
flag set, not an id. The index idea is rejected by range, so the second block stays unproved.

**Verdict: `u16` array of 658 elements in two blocks after the count; 438 matches the monster count; the
second block is not an index and not the same id space; its meaning is unread.**

## 4. `pack_lv5\fd_*.bin`, `fi_*.bin`: a text header, then numbers

All four start with a version string and a NUL, then fixed-point `u32` words (or `u16` pairs in `fd`).
They are now specified in `font-banks.md`, with both headers, every offset, the glyph record and the
sheet rule read from the shipped decoder and checked on all four files.

**Verdict: two headers, one glyph set. Read them with `font-banks.md`; do not read them as scripts.**

## 5. Reproduce

```powershell
$b = [IO.File]::ReadAllBytes('<ws>\...\bin\spell.dat')
(($b -split 0).Count)                       # NUL parts, 2467
([DqixGraphics]::ReadPac($b)).Count         # records, 14
[IO.File]::ReadAllBytes('<ws>\...\prm\mons_dmy.bin').Length / 2   # 658
```

`DqixGraphics` comes from `CompileAll2.ps1`; the census script splits the three `.dat` files this way.

## 6. Unproved

- The template text after the record name in the three `.dat` files (`pac.md`, section 5).
- What the `id` in `mapname.bin` selects, and why 47 texts carry more than one id.
- What the 438 values and the 219 values after the count in `mons_dmy.bin` mean.
- The two high flag bits, the `u16` key and the `+3` byte of the `fi` tables (`font-banks.md`, section 6).

## For the port

Read none of these as a script. `mons_dmy.bin` can be shown as a `u16` array with its count and the
block boundary. `mapname.bin` can be shown as a list of names with no ids. The three `.dat` files are
containers: split them with the PAC reader, then read each member as a script.

## What a viewer needs

A name table view for `mapname.bin` needs the record boundary rule, which is not proved. A `u16` list
view for `mons_dmy.bin` is honest today.
