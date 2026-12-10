# Group 1 — Scenario dialogue scripts (`.bin`)

**Count:** 23,555 files, 48,738,314 bytes (76% of the unidentified files).
**First four bytes:** a small word, seen as `0x01000000`, `0x02000000`, `0x03000000` … up to
`0x1B000000` and higher.
**State:** named and proven for 22,114 files. 250 are empty placeholders, 163 are NARC containers,
655 match the layout but carry no readable text, and 373 do not match at all.

| Bucket | Files | Bytes | Evidence |
| --- | ---: | ---: | --- |
| Dialogue, readable text at word 1 | 22,114 | 43,588,064 | text and markup at the declared offset |
| Layout matches, no readable text | 655 | 827,840 | header shape only |
| Other | 373 | 4,034,718 | coded streams, see below |
| 16-byte placeholder | 250 | 4,000 | a 16-byte content shared by 250 paths |
| `NARC` container under a `.bin` name | 163 | 283,692 | magic `NARC` at offset 0 |
| **Total** | **23,555** | **48,738,314** | |

## Where they sit

| Parent | Members | Note |
| --- | --- | --- |
| `UNPACKED/data/data/scenario/*.gp2` (983 archives, `C01B0.gp2` …) | 19,472 | one archive per chapter or quest id |
| `data/scenario/treasure.nsarc` (NARC) | 268 | |
| `data/pack_lv5/path.gp2` | 151 | 163 of these are the `NARC` sub-bucket |
| `data/bin/menu/*.gp2` (`bm_dama`, `bm_lui`, `bm_shop`, …) | ~100 | `*_txt.bin` / `*_wnd.bin` pairs |
| `data/evspt_lv5/*.gp2`, `data/bin/bstr.gp2`, other small archives | rest | |

## What the parent says about the member

The parent is a GPC2 container. Its member table gives each member a name CRC, a stored offset and a
stored length, and the archive carries a name block. The member names are the game's: a three-digit
id and a language tag — `001_en.bin`, `026_de.bin`, `073_es.bin`, `ev01350_de.bin`. 165 to 430
members per scenario archive, split into five language sets. The container records no format code;
the name is the only per-member type field.

The extension map is why these were unidentified: `DqixResourceCatalog.FamilyOf` calls a file text
only when the name contains `str_` or the extension is `.mes`.

## Evidence

1. **The bytes are text with the game's own control markup.** 21,547 files carry at least one
   `<TOKEN>`. The tokens are dialogue control, not decoration: `<PAGE>` 24,473, `<END>` 21,493,
   `<LEADER>` 5,359, `<N_TURN>` 5,354, `<Cap>` 4,596, `<ADD>` 4,494, `<HERO>` 3,608,
   `<IF_MALE>` 3,060, `<ELSE_NOT_MALE>` 2,915, `<ENDIF_MALE>` 2,823, `<IF_HERO_MALE>` 1,910,
   `<END_R_TURN>` 1,826, `<ss>` 1,536, `<IF_SOLO>` 1,072. The `IF_…`/`ELSE_…`/`ENDIF_…` triplets make
   dialogue text conditional, which no plain string table does.
2. **The language tag is real.** Every id has one member per language (`de`, `en`, `es`, `fr`, `it`)
   and each holds the same scene in that language. `073_es.bin` and `073_en.bin` carry the same
   treasure-chest scene.
3. **The header declares where the text starts.** Word 1 at `0x04` points inside the file in 22,772
   of 23,554 files, and a printable byte stands at that offset in 22,737. Word 1 is a multiple of 16
   in 22,958 files, and 22,114 of those have a printable run of 20 or more bytes there.
4. **Word 2 is a length.** Word 1 + word 2 lands within 32 bytes of the file end in 23,344 files.
5. **The records are opcode rows.** Between offset `0x10` and word 1 the layout is `u16 opcode,
   u8 argument count, u8 packed types`, then 4-byte arguments — the same framing the repo already
   documents for `.bmdj` (`DQIX-SCENE-AREA-RESEARCH.md`). The dialogue opcodes are small (`0x01`,
   `0x02`, `0x64`, `0x66`) and are not the scene opcodes.

## What it is, and what it is not

**It is** the game's dialogue: one chunk per scene or quest segment, one copy per language, a record
table that points at a text block, and a text block in the game's markup.

**It is not:**
- not a `str_*.bin` string table. Those exist here, are already counted as text, and use the
  `0x12000C0C` header.
- not graphics or audio: no `BTX0`, `BMD0`, `BCA0`, `SWAV` or `MODS` bytes start any member.
- not a plain-text file: a plain Shift-JIS text file has no record table and no `0x30`-style table
  size.

## What a reader gains

A text export of every localized dialogue line, with the speaker opcode, the conditional branches
and the markup kept, in the CSV/JSON/UTF-8 shape the text family already exports. This is the
largest single gain left in the coverage report: 22,114 files, 43.6 MB.

The conditional tokens also give something no other family has: an authoring view. A reader can show
which lines appear only for a male hero, or only in single-player, without running the game.

## The one experiment that settles the rest

Walk the 16-byte record rows between `0x10` and word 1 for one file and check that every record's
arguments point inside the text block at (word 1, word 2). If they do, the record layer is solved
and the exporter is a loop.

## The three leftovers

- **655 files** match the header shape and have no readable text at word 1. Either the text is not
  ASCII, or the chunk holds only records. **Partly explained.**
- **373 files** do not match the shape. 163 are `NARC` containers under a `.bin` name (from
  `path.gp2`); the rest are coded streams with no header word, such as `shipMPos.bin`.
  **Unexplained.** Experiment: take the 210 non-NARC members of `path.gp2` and diff two that carry
  the same map id.
- **250 files** are 16 bytes, and one content is held by 250 paths (`ev01350_de.bin`): an empty
  scenario chunk, not a broken file. **Explained.**
