# Group 13 — Small containers, text defines, and the placement script

**Count:** 20 files, 667,347 bytes. Three parts, all named.

| Extension | Files | Bytes | First four bytes | What it is |
| --- | ---: | ---: | --- | --- |
| `.nsarc` + `.gp1` | 7 + 4 | 550,274 together | `NARC` / `GPC1` | Nitro archive and the first version of the game's own package container |
| `.sadl` | 4 | 115,511 | `#def` | plain text sound definitions |
| `.bpos` | 5 | 1,562 | `0x10200400` (LZ10) | the group-2 script container with place-id strings |

(`.MBK` and `.MAP` are counted under group 8, where the experiment on them is written up.)

## Containers under an extension the family map does not list — 11 files

`.nsarc` files are `NARC`: `treasure.nsarc`, `actdef.nsarc`, `btarc.nsarc`, `icon.nsarc`,
`actetc.nsarc`, `actskl.nsarc`. `.gp1` files are `GPC1`: `ev99_liner.gp1`, `ev99_ship.gp1`.

`DqixGpcVerifier.Read` already accepts `GPC1` and `GPC2`; `DqixAssetContainers` already opens `NARC`.
The family map lists `.gp2` but not `.gp1`, and does not list `.nsarc` at all.

**Why it matters more than 11 files:** `treasure.nsarc` is the parent of 268 scenario dialogue
members (group 1), so naming this container also names a parent.

**Experiment:** add the two extensions and open the 11 files. Every one already has a reader.
**Result:** the test is the magic, and the magic is present; nothing else is needed.

## Sound definitions in plain text — 4 files

`UNPACKED/data/data/sound/{se_btl,se_norm,bgm,sound_data}.sadl` begin `#`, and the lines are ASCII
`#define NAME<tab>number`: `#define WAVE_bt 100`, `#define SY_002`, `#define SP_t2520N`.

**What it is:** the sound driver's symbol list — the names the waves and sequences have inside
`SDAT`. **What it is not:** audio data, and not an `SDAT` (the three `SDAT` files here are separate).

**Unlock:** the audio viewer can show names instead of indices, for 4 files. No experiment needed:
the first byte is `#`.

## `.bpos` — experiment run: named as the script container

I decompressed the five files with LZ10 and read the header words.

**Result: all 5 decode to exactly 1,056 bytes, and the payload is the group-2 script container.**
Header `19 | 960 | 90 | 18`, then opcode rows start at `0x10` (`7d 00 01 01` … `7e 00 0b …`), and the
string pool at offset 960 holds place ids: `W01A`, `W02A`, `W03A`, `E01A`, `R01A`, `R02A`, `R03A`.
Word 1 (960) is the string-pool offset: 1,056 − 960 = 96 bytes of names.

So `.bpos` is not a new format at all. It is `.bmdj`'s container with place-name arguments, LZ10
wrapped, one per area, beside the area's `.ambl`. The repository's own table already calls BPOS
"placement-feature data", which the strings are consistent with; what the `0x7d`/`0x7e` opcodes do is
not decoded.

**State: named.** **What it is not:** not geometry, not a table of coordinates, and not a new format.
**Unlock:** 5 files, plus one more area-script role for the group-2 disassembler.
**Next experiment:** decode the `0x7e` row's eleven arguments and check whether each one index the
string pool in order. If it does, `.bpos` gives a named place list per area for free.
