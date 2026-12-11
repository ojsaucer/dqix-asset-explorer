# Tables the script reader refuses

Nine files are refused by the script reader. This spec says what each one really is, and — where the
picture does not fit a simple layout — says so and stops. Measured 2026-12-11. No layout below is
invented; every field named here is one the bytes show.

## 1. `spell.dat`, `spell2.dat`, `battleaction.dat`: not a NUL list

The guess was a list of NUL-separated resource paths. **The guess fails.** Split on NUL and count:

| File | Bytes | Parts after NUL split | Parts that look like a name/path | Parts ending `.bact` |
| --- | --- | --- | --- | --- |
| `bin\spell.dat` | 6,368 | **2,467** | 76 | 30 |
| `bin\spell2.dat` | 6,368 | **2,467** | 76 | 30 |
| `bin\battleaction.dat` | 20,032 | **7,697** | 343 | 108 |

A list of 30 or 108 paths does not give 2,467 or 7,697 parts. Most parts are binary: the first 64 bytes
of `spell.dat` read `sp0100.bact\0resource\act\spex\x01 7\0ut\sp0133.bact\0#$%&'()*+,-./0123P\0\0\0`, and
from byte 72 the bytes are small little-endian numbers and opcode-like pairs (`01 00 00 ff 1d 00 01 01
41 42 0f 00 ...`).

Membership is now measured, over 35,418 distinct member names from 123 `.pac` files, 4,129 NARCs and
1,671 GPC2 archives (`Measure-DqixBactResolution.ps1`):

| File | Distinct `.bact` names | Resolve | Where |
| --- | --- | --- | --- |
| `bin\battleaction.dat` | 55 | **49** | `data\skill\actspl.nsarc` (`sp009.bact` … `sp912.bact`, 84 members) |
| `bin\spell.dat` | 16 | 0 | nowhere |
| `bin\spell2.dat` | 16 | 0 | nowhere |

`.bact` does not live in `.pac` at all: **0** `.bact` members in 123 Level-5 PAC files
(`pac.md`, section 5). The names in `battleaction.dat` are real and the NARC reader reaches them. The
names in `spell.dat` and `spell2.dat` (`sp0100.bact` and so on) are not this ROM's member names.

**Verdict: no layout found. Not a name list, and not a script. Do not guess.** The two `spell` files are
the same size and the same shape, which suggests one format, but nothing in the bytes says which. What
is proved is only that some of the names they contain are real member names, and some are not.

## 2. `mapname.bin`: names are there, the mapping is not

8,771 bytes. Names are Shift-JIS and readable: `デバッグフロア N`, `ベッドテスト`, `モンスターモデフ…`.
The first word is `01 00`. Records do **not** have a constant shape: some are preceded by two `u16`
words (`08 00 0c 00` + 12 bytes), some by three (`03 00 08 00 14 00` + 20 bytes), and the length word
matches the text byte count in some records (12, 20) but is 2 short in others (14 against 16 bytes of
text, where the text ends in an ASCII space and `N`).

The same name string also sits in the pool of `bin\debugstr.bin`, a 464-byte script with 20
instructions, so the names are real game text. But the byte that would link a name to a map id is not
identified.

**Verdict: a name table, not yet a map-id table. The id-to-name link is unproved, so no id is claimed.**

## 3. `mons_dmy.bin`: a `u16` array, and one value that matches

| Measure | Value |
| --- | --- |
| size | 1,316 bytes |
| elements | **658** (`1316 / 2`, exact) |
| first values | `438, 1, 2, 3, 4, 5, 6, 7` |
| largest value | 10,280 |

The first element, **438**, is the record count of a file already measured independently:
`prm\mon_btldata.nat` is 57,820 bytes, and `132 × 438 + 4 = 57,820` exactly. So `mons_dmy.bin` opens with
the monster record count, and that count agrees with the monster table's own size.

The values after it are **not** an ascending list: they climb briefly and then jump
(`7192, 4112, 4112, 4112, 3088, 2060, 3080, 5148` at the end, largest 10,280). The array could be pairs
(658 = 2 × 329) or bare ids; both fit the length and neither is proved.

**Verdict: `u16` array of 658 elements; 438 matches the monster count; the rest is unread.**

## 4. `pack_lv5\fd_*.bin`, `fi_*.bin`: a text header, then numbers

All four start with a version string and a NUL, then fixed-point `u32` words (or `u16` pairs in `fd`).
They are now specified in `font-banks.md`, with both headers, every offset, the glyph record and the
sheet rule read from the shipped decoder and checked on all four files.

**Verdict: two headers, one glyph set. Read them with `font-banks.md`; do not read them as scripts.**

## 5. Reproduce

```powershell
$b = [IO.File]::ReadAllBytes('<ws>\...\bin\spell.dat')
(($b -split 0).Count)                       # NUL parts, 2467
[IO.File]::ReadAllBytes('<ws>\...\prm\mons_dmy.bin').Length / 2   # 658
```

## 6. Unproved

- The layout of the three `.dat` files. Some of their names are real member names; the layout is not.
- The id field in `mapname.bin`, and every record boundary.
- What the 657 values after 438 in `mons_dmy.bin` mean.
- The two high flag bits, the `u16` key and the `+3` byte of the `fi` tables (`font-banks.md`, section 6).

## For the port

Read none of these as scripts. `mons_dmy.bin` can be shown as a `u16` array with its count. `mapname.bin`
can be shown as a list of names with no ids. The `.dat` files stay opaque until a layout is proved.

## What a viewer needs

A name table view for `mapname.bin` needs the record boundary rule, which is not proved. A `u16` list
view for `mons_dmy.bin` is honest today.
