# Group 1 — Dialogue and label text tables (`.bin`)

**Count:** 23,555 files, 48,738,314 bytes.
**First four bytes:** the `u32` record count — a small number, `0x0100000n` for 5,846 files.
**State:** **named and proven.** This is the format `DqixTextTable` already reads. 22,736 of the
23,555 pass its full rule. The spec for the agent who routes them is
[`specs/dialogue-text-tables.md`](specs/dialogue-text-tables.md).

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/scenario/*.gp2` (GPC2) | most | `026_en.bin` beside `ev01130.stb` |
| `data/bin/*.gp2`, `data/menu/*.gp2`, `data/str/*.gp2` | rest | `bm_dama_txt.bin`, `str_dc_en.bin` |

Names: event ids with a language suffix (`ev01310_de.bin`), place and NPC tables (`attnpc_de.bin`,
`H04place.bin`), menu screens (`bm_dama_txt.bin`, `bm_rri_en.bin`), and the `str_*` family the tool
already exports.

## The layout, proven

`0x00` record count · `0x04` string-block offset · `0x08` block size · `0x0C` declared string count,
then the instruction records, then the block of NUL-terminated strings, then 0–15 bytes of `FF`.

The record is the game's script instruction: `u16` opcode, `u8` parameter count, two bits of type per
parameter, parameters at `align4(3 + typeBytes)`, 4 bytes each, and the next record at
`align4(...)`. A parameter whose type bits are `00` is a byte offset into the string block.

## The experiment, and its result

I walked the records from `0x10` to the block offset with that rule.

**Result: 22,769 of 22,770 files land on the block offset with at most 16 bytes of slack**, and the
corpus carries 190,487 string parameters. `026_en.bin` is one record: opcode `2`, 5 parameters, and
the fifth is a string at offset `0`. The walk ends exactly at `0x30`, the block offset.

**A correction to the last pass.** I reported that no argument lands inside the string block
(0 of 22,114). That was my bug: I used `ceil(count * 2 / 8)` bytes of types but forgot the `align4`
padding, so every record after the first was off by 3–7 bytes. With the game's own alignment the walk
works. The claim is withdrawn; the table is now solved.

## The three buckets, settled

| Bucket | Files | What it is |
| --- | ---: | --- |
| Passes the full rule | 22,736 | text tables: dialogue, names, menu strings |
| Block starts with a Shift-JIS byte | 33 | text tables too — `presetdt_*.bin`, 44 Japanese strings. Only `Looks()` rejects them. |
| No string block (`word1 == length`, `word2 == 0`) | 325 | **instruction-only tables**: records with no text. 80 of them walk exactly with the rule over the whole file. `bm_dama_txt.bin` is 100 records of opcodes `0x64`–`0x67` and no strings. |
| `NARC` under a `.bin` name | 163 | containers, not tables (`C04P00.bin`, `D#P#.bin`, `F#P#.bin`) |
| `word0` is not a count | 42 | **not text at all**: `arm9.bin`, `arm7.bin`, `overlay_*.bin` (ARM code), `shipMPos.bin` |
| 16 bytes of `0x00` | 250 | empty members |
| Too small to be a table | 5 | under 32 bytes |
| String count disagrees | 1 | declares 3,152, holds 1,133 |

So the 655 "layout only" files are **not** unexplained: 622 are name tables and 33 are Shift-JIS
tables. The 373 "do not match" are 163 NARC, 325 instruction-only, 42 binaries, 250 empties, 5 tiny
and 1 mismatch — every one is named.

## The markup

The text is ASCII plus `<TOKEN>` markup stored **as literal bytes in the ROM**. I read `<PAGE>`,
`<1>` and `<,>` out of `UNPACKED/data/data/scenario/C01D0.gp2` directly.

**194 distinct tokens** over 22,248 files. The heavy ones: `<,>` 271,371, `<PAGE>` 190,526, `<1>`
178,245 (apostrophe), `<END>` 65,795, `<:u>` 35,539 (umlaut), `<CLOSE>` 23,805,
`<PAD_WAIT_NOCUR>` 23,750, `<HERO>` 20,110, `<Cap>` 17,924, `<IF_MALE>` 16,074,
`<ELSE_NOT_MALE>` 16,068, `<ENDIF_MALE>` 16,072. The full table is in the spec.

The conditionals are real and nest: `<IF_MALE>` / `<ELSE_NOT_MALE>` / `<ENDIF_MALE>`,
`<IF_HERO_MALE>`, `<IF_ALONE>`, `<IF_VOWEL_FR_HERO>` (French elision). A reader must not pick a
branch. The corpus also has authored typos (`<ELsE_NOT_MALE>`, `<END_IF_MALE>`, `<YEs>`, `<CAP>`), so
a strict vocabulary would drop real text.

## What a reader gains

The largest export family in the repository after the textures: every localized line, with the markup
kept, in the CSV/JSON/UTF-8 shape the tool's text export already writes. The work is routing and one
relaxed test, not a new parser.

## What is not known

The **meaning of each opcode**, and the **semantics of the non-string parameters** (speaker, portrait,
volume). The format is solved; its arguments are not. The one experiment: `026_en.bin`'s single record
carries `145`, `2`, `1`, `193` in its non-string slots — find those four values in the loader's script
table.
