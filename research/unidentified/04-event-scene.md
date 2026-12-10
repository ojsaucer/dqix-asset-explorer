# Group 4 — Event scene scripts (`.stb`)

**Count:** 736 files, 13,148,024 bytes.
**First four bytes:** `53 42 32 00` — the text `SB2` then a zero byte (`0x53423200`) in 736 of 736.
**State:** explained as the non-textual half of an event; the block table is not decoded.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/scenario/*.gp2` (GPC2) | most | `ev01130.stb` in the same asset folder as `ev01130_en.bin` |
| `data/evspt_lv5/*.gp2`, `data/bin/*.gp2`, `str_ol.gp2`, `str_ql12.gp2` | rest | |

The strongest structural fact is the folder: an event id has a `.stb` and five language `.bin`
siblings in the same extracted asset folder. Example folder `a003679`: `ev01130.stb`,
`ev01130_de.bin`, `ev01130_en.bin`, `ev01130_es.bin`, `ev01130_fr.bin`, `ev01130_it.bin`. The
`.bin` siblings are group 1; the group-1 page shows they hold the dialogue.

## What the parent says about the member

The parent is a GPC2 archive; the member name is the event id and `ev` prefix the game uses. No
type field exists in the container. The evidence that this is the same event as the dialogue files
is the shared id and the shared folder.

## Evidence

1. **A four-character magic that is not a Nitro magic.** `SB2\0`, constant in all 736 files. It is
   not in the Nitro set (`NARC`, `BMD0`, `BTX0`, `BCA0`, `RECN`, `RNAN`).
2. **A left-to-right offset table.** Word 1 at `0x04` takes exactly two values across the whole
   group: `5,376` in 522 files and `4,756` in 118 (also `3,464` in 41, `72` in 27, `5,064` in 8,
   `296` in 2). A word that takes a handful of fixed values and is followed by ascending offsets
   is a table size, not a length.
3. **It names motions.** 650 of 736 contain a motion name the animation family already uses:
   `stand`, `walk`, `run`. Example: `ev29190.stb` holds `stand` runs and the model paths
   `chara_sub/s055.chr` and `event_lv5/ev29190s057.chr`.
4. **It names effect and character models.** 481 of 736 contain a `.chr` path (`effect/…`,
   `chara_sub/…`, `event_lv5/…`), which are members of `data/chara` and `data/effect` — families
   the workspace already extracts.
5. **It carries fade commands as plain names.** `ENOFADE` and `EFADE` appear next to the offsets.

## What it is, and what it is not

**It is** the staging half of an event: which actors exist, which model each uses, which motion
plays, and fade commands, keyed to the event id whose dialogue sits beside it.

**It is not** a dialogue file (no `<END>`/`<PAGE>` markup, no per-language split), not a model, and
not the script container of group 2 (`SB2\0` is not the 16-byte script header, and no `0x71`/`0x66`
opcode row is at offset 16).

## What a reader gains

A preview of an event's staging — actors, models, motions, fades — linked to the dialogue of the
same id. That is the first time an event becomes a thing a user can look at rather than a folder of
unrelated files.

## The one experiment that settles it

Walk the offset table. Read the offsets after word 1 up to the end of the table, and check that
each points at a record start and that the last record ends at the file end. If the table is
consistent, the block layout is known and the name strings are the arguments of those records.
