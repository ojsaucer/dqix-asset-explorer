# Group 1 — Scenario dialogue scripts (`.bin`)

**Count:** 23,555 files, 48,738,314 bytes (76% of the unidentified files).
**First four bytes:** a small word, seen as `0x01000000`, `0x02000000`, `0x03000000`,
`0x04000000` and so on up to `0x1B000000` and higher.
**State:** explained for 18,517 files by their content; the other 5,038 are explained only by the
container they came from and are listed separately at the end.

## Where they sit

| Parent | Members | Note |
| --- | --- | --- |
| `UNPACKED/data/data/scenario/*.gp2` (983 archives, `C01B0.gp2` …) | 19,472 | one folder per chapter or quest id |
| `data/scenario/treasure.nsarc` (NARC) | 268 | |
| `data/pack_lv5/path.gp2` | 151 | |
| `data/bin/menu/*.gp2` (`bm_dama`, `bm_lui`, `bm_shop`, …) | ~100 | 6–7 members each |
| `data/evspt_lv5/*.gp2`, `data/bin/bstr.gp2`, other small archives | rest | |

Each archive is extracted to `TEXTURE_EXPORT/assets/aXXXXXX/export/`, where `aXXXXXX` is the
tool's own asset id. `TEXTURE_EXPORT/files.csv` (the tool's inventory, not part of the population)
gives the source for that id: for example `a006488` → `data\scenario\C01B0.gp2`, signature `GPC2`,
165 entries.

## What the parent says about the member

The parent is a GPC2 container. Its own member table (read by `DqixGpcVerifier.Read`) gives each
member a name CRC, a stored offset and a stored length, and the archive carries a name block. The
member names are the game's: a three-digit id and a language tag — `001_en.bin`, `026_de.bin`,
`073_es.bin`, `ev01350_de.bin`. There are 165 to 430 members per scenario archive, split into
five language sets. The name is the only per-member type field; the container does not record a
format code.

The extension map is why these are unidentified: `DqixResourceCatalog.FamilyOf` calls a file text
only when the name contains `str_` or the extension is `.mes`. A scenario member carries neither.

## Evidence

1. **The bytes are text with the game's own control markup.** 18,517 of the 23,555 contain
   `<END>` or `<PAGE>`. The same files carry `<Cap>`, `<LEADER>`, `<N_TURN>`, `<ME_008>`, and
   European accent escapes such as `<:a>` and `<ss>`.
2. **The language tag is real.** Every id has one member per language (`de`, `en`, `es`, `fr`,
   `it`) and the text in each is the same scene in that language. Example: `073_es.bin` and
   `073_en.bin` carry the same treasure-chest scene.
3. **The header declares where the text starts.** Word 1 at offset `0x04` points inside the file
   in 22,772 of 23,554 files, and a printable byte stands at that offset in 22,737 of them. For the
   files checked by hand, word 1 = `0x30`, `0x40`, `0x50` for a first word of 1, 2, 3. So word 1 is
   a byte offset (32 + 16 × record count) and word 0 is a record count.
4. **Word 2 is a length.** Word 1 + word 2 lands within 32 bytes of the file end in 23,344 files.
5. **The records are opcode rows.** At the text offset the layout is `u16 opcode, u8 argument
   count, u8 packed types`, then 4-byte arguments — the same framing the repo already documents
   for `.bmdj` (`DQIX-SCENE-AREA-RESEARCH.md`, "16-byte header; u16 opcode and u8 argument
   count"). This is the same *shape*, not the same opcode table: the dialogue opcodes are small
   (`0x64`, `0x66`, `0x6a`) and are not the scene opcodes.

## What it is, and what it is not

**It is** the game's dialogue: one chunk per scene or quest segment, one copy per language, with a
table that points at a text block, and with the text block in the game's markup.

**It is not:**
- not a `str_*.bin` string table: those exist in this workspace, are already counted as text, and
  use a different header (`0x12000C0C`). This group's header is a record table plus a text block.
- not graphics or audio: no `BTX0`, `BMD0`, `BCA0`, `SWAV` or `MODS` bytes appear in the first
  four bytes of any member.
- not a Narration/`movielist.bin`-style loose text file: those are plain Shift-JIS with no record
  table.

## What a reader gains

A text export of every localized dialogue line in the game, with the speaker opcode and the markup
kept, in the same shape the text family already exports (CSV, JSON, UTF-8). This is the largest
single gain left in the coverage report.

## The one experiment that settles the rest

Decode one record table completely. Take `026_en.bin`, read words 0–3, walk the 16-byte records
between offset `0x10` and word 1, and check that every record's arguments point inside the text
block (word 1, word 2). If they do, the record layer is solved and the reader is a loop.

## The 5,038 without markup

Same parents, same names, no `<END>`/`<PAGE>`. They are listed in this group because the container
is the same, not because the content is proved to be dialogue. One of them, the 16-byte content
held by 250 paths (`ev01350_de.bin`), is a shared placeholder. **Unexplained.** The experiment:
parse the record table of ten of them; if the opcode stream is present but nothing is text, they
are the non-textual half of a scenario chunk.
