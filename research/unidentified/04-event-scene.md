# Group 4 — Event scene scripts (`.stb`)

**Count:** 736 files, 13,148,024 bytes.
**First four bytes:** `53 42 32 00` — the text `SB2` then a zero byte (`0x53423200`) in 736 of 736.
**State:** the role is named; the block layout is **not** decoded.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/scenario/*.gp2` (GPC2) | most | `ev01130.stb` beside `ev01130_en.bin` |
| `data/evspt_lv5/*.gp2`, `data/bin/*.gp2`, `str_ol.gp2`, `str_ql12.gp2` | rest | |

An event id has a `.stb` and five language `.bin` siblings in the same extracted asset folder.
Example `a003679`: `ev01130.stb`, `ev01130_de.bin`, `ev01130_en.bin`, `ev01130_es.bin`,
`ev01130_fr.bin`, `ev01130_it.bin`. The `.bin` siblings are group 1, and group 1 shows they hold the
dialogue of that event.

## Evidence that stands

1. **A four-character magic that is not a Nitro magic.** `SB2\0`, constant in all 736. Not `NARC`,
   `BMD0`, `BTX0`, `BCA0`, `RECN` or `RNAN`.
2. **A header of fixed words.** `SB2\0`, then a word that takes two values across the group (`5,376`
   in 522 files, `4,756` in 118; also `3,464`, `72`, `5,064`, `296`), then `0x58`, `0x40`, `3`, then
   a zero run to `0x40`.
3. **It names motions.** 650 of 736 contain a motion name the animation family already uses
   (`stand`, `walk`, `run`).
4. **It names effect and character models.** 481 of 736 contain a `.chr` path under `effect/`,
   `chara_sub/` or `event_lv5/`.
5. **It carries fade commands as plain names:** `ENOFADE`, `EFADE`.

## The experiment, and its result

I tested whether the file is a table of offsets into its own string pool: a count at `0x10`, then
that many ascending `u32` offsets, with the first offset pointing just past the table.

**Result: no.** Zero of 736 files fit that shape. A weaker version — any header word that equals the
offset just past a following string — holds in only 166 of 736, which is about what chance gives in a
file full of small numbers. The `.stb` body is therefore neither a flat offset table nor a
count-plus-offset table, and the `5,376`/`4,756` pair is not a table size.

So the byte layout stays open. What is proven is the role, and it is proven by the folder and by the
names, not by the header.

## What it is, and what it is not

**It is** the staging half of an event: which actors exist, which model each uses, which motion plays,
and fade commands, keyed to the event id whose dialogue sits beside it.

**It is not** a dialogue file (no `<…>` markup, no per-language split), not a model, and not the
group-2 script container (`SB2\0` is not the 16-byte script header, and no `0x66`/`0x71` opcode row
sits at `0x10`).

## What a reader gains

A preview of an event's staging — actors, models, motions, fades — linked to the dialogue of the same
id. That is the first time an event becomes something a user can look at instead of a folder of
unrelated files.

## The one experiment that settles it

`ev01130.stb` and `ev01140.stb` are both 9–10 KB from the same chapter. Diff them and map the byte
offsets where the first model name appears. If the name offsets move with the file but the words
before them do not, the header holds sizes; if they move together, the header holds offsets counted
from the start of the name block. Either answer gives the base of the name table, which is the piece
the last attempt lacked.
