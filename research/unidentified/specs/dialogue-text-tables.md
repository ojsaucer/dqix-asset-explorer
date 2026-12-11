# Spec — the dialogue and label text tables (`.bin`, 23,555 files)

For the agent who will write the reader. Every field below is measured on the files, not taken from a
guess. Where a field is not proven, this spec says so and says what the reader must do.

**Headline:** this format is **already implemented** in `DqixTextTable` (`src/DqixDesktop/DqixModelResources.cs`,
line 5766). Its reader, `DqixTextTable.Read`, passes 22,736 of the 23,555 files. The job is not to
write a new format reader. The job is:

1. route these `.bin` members to `DqixTextTable` (today they are counted as `unidentified`),
2. widen one acceptance test that rejects 33 Shift-JIS files,
3. handle the 325 files that declare **no string block** (the reader returns 0 strings today), and
4. keep the `<TOKEN>` markup verbatim — it is game data, not an artefact.

## 1. Byte layout

All integers are little-endian.

| Offset | Type | Field | Rule |
| ---: | --- | --- | --- |
| `0x00` | `u32` | `recordCount` | 1…65536. The number of instruction records in the record region. |
| `0x04` | `u32` | `blobOffset` | `>= 0x10` and `<= fileLength`. Where the string block starts. `== fileLength` means no block. |
| `0x08` | `u32` | `blobSize` | `0`, or `> 0` with `blobOffset + blobSize <= fileLength`. |
| `0x0C` | `u32` | `declaredStrings` | 0…65536. Must equal the number of strings found in the block. |
| `0x10` … `blobOffset` | — | record region | `recordCount` instruction records (section 2). |
| `blobOffset` … `blobOffset + blobSize` | `u8[]` | string block | NUL-terminated strings, back to back, no padding inside the block. |
| `blobOffset + blobSize` … `fileLength` | `u8[]` | tail | 0…15 bytes of `0xFF` (occasionally `0x00`). Not part of the table. |

Measured on 23,555 files: `0x04` is a multiple of 16 in 22,769; the tail is 0–15 bytes.

**Why the block is 16-aligned:** each instruction record is padded to 4 bytes, and the game's own
loader walks `recordCount` records and stops at `blobOffset`. The common 4-, 8- and 12-byte slack
before the block (3,783 / 5,205 / 9,117 files) is that padding, not a gap.

## 2. Instruction record

The walk is `Script::ExecuteSingleInstruction` (`0x020307D0`, as the repository already records).

| Offset in record | Type | Field | Rule |
| ---: | --- | --- | --- |
| `+0` | `u16` | `opcode` | Any value. `0x00` is legal. |
| `+2` | `u8` | `paramCount` | 0…128. Above 128 the record is invalid. |
| `+3` | `u8[]` | type bits | `ceil(paramCount * 2 / 8)` bytes. Two bits per parameter, lowest bits first: parameter `p` uses bits `2*(p%4)` and `2*(p%4)+1` of byte `p/4`. |
| `align4(3 + typeBytes)` | `u32[]` | parameters | `paramCount` words, 4 bytes each. |

- Type bits `00` = the value is a byte offset into the string block. `01`, `10`, `11` = a number or a
  flag; the reader must not treat it as an offset.
- Record length = `align4(paramsStart + 4 * paramCount)`.
- A string parameter value of `0xFFFFFFFF` (`-1`) is the shared empty string.
- Otherwise the value must be `< blobSize`. A value that lands on a string start is exact; a value
  inside a string is permitted (the game does that) and the reader must report which case it saw.

Measured: 22,769 of 22,770 walked files end at or before `blobOffset` with at most 16 bytes of slack;
190,487 string parameters exist across the corpus. In `031_en.bin` the records carry **no** string
parameter at all, so its two strings are unreferenced by the walk — the reader must still export them
(section 4).

## 3. Tokens in the string block

The text is ASCII plus `<TOKEN>` markup. The markup is **stored in the ROM as literal bytes** — I read
`<PAGE>`, `<1>` and `<,>` straight out of the `.gp2` archives in `UNPACKED/`. A reader must copy every
`<…>` token unchanged. It must never strip, translate or re-encode one.

Measured over the 22,248 files that carry a token: **194 distinct tokens**. They fall into five kinds.
Counts are occurrences, from the whole corpus.

| Kind | Tokens (count) |
| --- | --- |
| Glyph by index — a font glyph the ASCII range does not have | `<,>` 271,371 · `<1>` 178,245 · `<:u>` 35,539 · `<:a>` 26,661 · `<:o>` 19,288 · `<:>` 18,726 · `<66>` 16,073 · `<99>` 16,039 · `<9>` 7,202 · `<,c>` 6,484 · `<6>` 4,262 · `<,C>` 2,025 · `<:i>` 886 · `<:U>` 684 · `<:A>` 529 · `<:e>` 434 · `<:O>` · `<:I>` · `<ss>` · `<oe>` · `<x>` · `<G>` · `<O>` · `<LG>` |
| Stream control | `<PAGE>` 190,526 · `<END>` 65,795 · `<CLOSE>` 23,805 · `<PAD_WAIT_NOCUR>` 23,750 · `<PAD_WAIT>` 97 · `<WIN_ON>` 852 · `<WIN_OFF>` 852 · `<SHAKE>` 20 · `<snow>` 20 · `<EXC>` 908 · `<CEN>` 928 · `<CEN_ON>` 269 · `<CEN_OFF>` 10 |
| Player, party and actor substitution | `<HERO>` 20,110 · `<LEADER>` 15,637 · `<ACTOR>` 101 · `<TARGET>` 54 · `<ADDRESSEE>` 2,313 · `<LUIDA>` 80 · `<RIKKA>` 420 · `<BANK>` 80 · `<N_TURN>` 14,953 · `<R_TURN>` 6,070 · `<TURN_P>` 2,417 · `<END_R_TURN>` 12,668 · `<ADD>` 12,373 · `<DAMA>` 15 |
| Conditional branch | `<IF_MALE>` 16,074 / `<ELSE_NOT_MALE>` 16,068 / `<ENDIF_MALE>` 16,072 · `<IF_HERO_MALE>` 8,971 · `<IF_ALONE>` 2,868 · `<IF_SOLO>` 1,994 · `<IF_FEMALE_PARTY>` 1,532 · `<IF_ADDRESSEE_MALE>` 534 · `<IF_ACTOR_M/F/N>` 26 · `<IF_TARGET_*>` · `<IF_VOWEL_FR_*>` (French elision) 367 |
| Article and noun form | `<Cap>` 17,924 · `<val_1>` 1,638 … `<val_6>` · `<str_1>` 872 … `<str_9>` · `<SGL_I_NAME>` · `<PLR_I_NAME>` · `<DEF_ART_SGL_I_NAME>` 31 · `<INDEF_ART_SGL_I_NAME>` 178 · `<QES>` 105 · `<RENKIN>` 120 |

Two facts a reader must keep:

- The corpus contains **authored typos**: `<ELsE_NOT_MALE>` (6), `<END_IF_MALE>` (2), `<YEs>` (3),
  `<CAP>` and `<cap>` beside `<Cap>`. A strict vocabulary would reject real strings. The reader must
  accept any `<…>` run of 1–20 characters from `[A-Za-z0-9_,:]` and report it as an unknown token,
  not throw.
- Conditional blocks nest and must balance. A reader that extracts text must either keep both branches
  (with the token left in place) or refuse to flatten them. **v1 must not choose a branch** — the
  branch depends on party state at run time.

## 4. Acceptance rules, and what to do when one fails

Apply in order. Each failure names the rule in the message, and nothing is silently accepted.

| # | Check | On failure |
| ---: | --- | --- |
| 1 | `fileLength >= 0x20` | reject: `too short to be a text table`. The 250 files of exactly 16 bytes of `0x00` are reported as `empty member`, not as an error. |
| 2 | first four bytes are not `NARC` | hand off to the NARC reader (163 files). |
| 3 | `recordCount` in 1…65536 | reject as `not a text table` (42 files: `arm9.bin`, `arm7.bin`, `overlay_*.bin`, `shipMPos.bin`). |
| 4 | `0x10 <= blobOffset <= fileLength` | if `blobOffset == fileLength` and `blobSize == 0`: accept as **instructions only**, 0 strings (325 files, e.g. `bm_dama_txt.bin`). Everything else: reject. |
| 5 | `blobSize > 0` and `blobOffset + blobSize <= fileLength` | reject. |
| 6 | string count in the block `== declaredStrings` | reject and state both numbers (1 file: declares 3,152, holds 1,133). |
| 7 | **encoding**: pure ASCII → ASCII (proven). Any byte `>= 0x80`: strict UTF-8, else Shift-JIS, and say `guessed from the block` | do **not** reject. The current `Looks()` test demands an ASCII byte at `blobOffset` and drops 33 real tables whose first string is Japanese (e.g. `presetdt_*.bin`: 2,432 bytes, 18 records, 44 strings, Shift-JIS). Relax that one test to "the byte is not `0x00`". |
| 8 | the instruction walk ends at `blobOffset` with `0 <= slack <= 16` | accept, but set `InstructionsLand = false` and suppress menu order; still export the strings in file order. |
| 9 | a string parameter value is `-1` or `< blobSize` | mark that one slot `offset outside the data section`; keep the slot, keep the string. Do not throw. |

Global: the reader writes nothing into the workspace, and never re-encodes a string. The export is
UTF-8 with `\r\n`, exactly as `DqixTextActions.Export` already does.

## 5. Export shape

Use the existing text export. One table in, three files out. Do not invent a schema.

- `DqixTextActions.Export(path, destination)` writes `<stem>.txt` (one line per resolved string slot:
  `#<instruction> opcode <opcode> p<param> @<byteOffset>`, a tab, then the text), `<stem>.json`
  (`DqixTextRecords.Json`), and keeps the source bytes untouched.
- `DqixTextTable.Csv` is the table form: one row per slot with `table, recordCount, instruction,
  opcode, parameter, stringIndex, byteOffset, evidence, text`. `evidence` says `string start` or
  `inside a string (permitted)`, plus the encoding proof (`ASCII (proven)`, `UTF-8 (proven)`,
  `Shift-JIS (guessed from the block)`).
- When the walk resolves no string parameter (325 + 33 + 1 files), the export falls back to **file
  order**, one string per line, and the CSV leaves `instruction` and `parameter` empty. Say so in the
  summary line.

## 6. Fixtures, with expected values

| Path (in the prepared workspace) | Size | Header | Expected |
| --- | ---: | --- | --- |
| `TEXTURE_EXPORT/assets/a006488/export/026_en.bin` | 256 | `1 / 48 / 204 / 1` | 1 record: opcode `2`, 5 params, type bytes `55 00`, so param 4 is a string with value `0`. Instruction end `48` = block start, slack 0. 1 string, starts `*: I can<1>t fathom it.` and ends `<END>`. Tail 4 bytes `FF`. |
| `TEXTURE_EXPORT/assets/a006489/export/031_en.bin` | 464 | `2 / 64 / 390 / 2` | 2 records, both opcode `1`, 4 params, type byte `15`, so **no** string parameter. Walk ends at `56`, slack 8. 2 strings; the second starts `*: Sounds like that Wight Knight`. Export must fall back to file order. Tail 10 bytes `FF`. |
| `TEXTURE_EXPORT/assets/a001437/export/attnpc_de.bin` | 496 | `5 / 448 / 37 / 5` | 27 records of 16 bytes. 5 strings in a 37-byte block: `Aquila`, `Oskar`, `Dr. Flegmer`, `Noah`, `Thekla`. This is the shape of the 655 "short string" files: names, not sentences. |
| `TEXTURE_EXPORT/assets/a001462/export/bm_rri_en.bin` | 144 | `6 / 80 / 51 / 5` | 5 strings including `2010/04/08 23:05:00`, `090610`, `<val_1>`. A menu table, not dialogue. |
| `TEXTURE_EXPORT/assets/a001458/export/bm_dama_txt.bin` | 3,152 | `100 / 3152 / 0 / 0` | No string block: accept as instructions only, 0 strings, 100 records. |
| `presetdt_en.bin` (under `TEXTURE_EXPORT/assets/*/export/`) | 2,432 | `18 / 2048 / 370 / 44` | The block starts with a Shift-JIS lead byte. Must be accepted as Shift-JIS with 44 strings, not rejected. |

## 7. What is still not known (and must not be invented)

- The **meaning of each opcode**. `0x64`, `0x65`, `0x66`, `0x67` appear in menu tables; `1` and `2`
  in dialogue. Which opcode draws a page break, which sets a speaker, which plays a sound is not
  decoded. The markup tokens (`<PAGE>`, `<ME_008>`, `<SE_014>`) are the text-level controls and are
  enough for a readable export.
- Why 325 files declare `recordCount` but no strings. They are consistent with instruction lists whose
  text sits on another screen (the same asset folder holds `bm_dama_txt.bin` and `bm_dama_wnd.bin`).
  The reader must not call them broken.
- The record region's **semantics** (which slot is a speaker, a portrait, a volume). The one
  experiment: walk `026_en.bin`'s single record, whose four non-string parameters are `145`, `2`, `1`
  and `193`, and find those four values in the loader's script table.
