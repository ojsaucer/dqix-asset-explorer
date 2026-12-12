# Capability matrix: one row per resource

Reader: `tests/readers/coverage/Invoke-DqixCapabilityMatrix.ps1` (read-only).
Output: `capability-matrix.csv` (**75,342 rows**: 70,211 census occurrences + **5,131 SDAT
entries**), `capability-by-family.csv`, `capability-totals.json`.
Measured 2026-12-12 on the USA release, ROM SHA-256 `a5bbe96f…59b32`, against the fixed census from
`release/v1.0-integration` (`2f0864f`). The census rows and the SDAT rows are counted apart and never
added into one claim: 70,211 + 5,131 = 75,342.

## Fields

The eight directive fields, plus two honesty columns:

| field | values | how it is filled |
|---|---|---|
| `discovered` | yes | the row is in the census, so it exists in the ROM |
| `identified` | yes, no | `no` only for `family = unknown` |
| `structurally_decoded` | yes, no, not proved, unchecked | see the rule below |
| `previewable` | not tested, no | **not tested** for every family with a viewer surface; **no** for bytecode, tables and wrappers. I checked no image, so nothing is claimed |
| `original_byte_exportable` | yes | R6 proved all 7,516 stored files are on disk by path; the census gives each member's offset and size |
| `standard_format_exportable` | yes, no, not tested | yes only with a measured run (`docs/specs/export-fidelity.md`) |
| `fidelity_limits` | text | what the export loses, per family |
| `refusal_reason` | text | census reason, plus the measured class |
| `decode_basis` | measured here, census rule, field checks only, – | who proved it: this agent, or the census rule |
| `claim_basis` / `evidence` | text | the run and the count behind a `yes` |

The `structurally_decoded` rule:

- census `ok` or `wrapped` → **yes**, basis *census rule*
- census `unchecked` → **unchecked**
- census `refused` and the row is one of the 478 valid LZ10 → **yes**, basis *measured here*
- census `refused` and one of the 3 `.dat` PAC chains → **yes**, basis *measured here*
- census `refused` and one of the 2 PAC-shaped `.pac` → **not proved** (field checks pass, the name is not text)
- census `refused` and bit-length pattern, plain table, GPC magic, unexplained → **no**
- census reads it and the chain refuses it (30 `.gp2` members with `NARC` at offset 5) → **not proved**
- the 3 physical `.pac` with `NARC` at offset 0 → **yes**, basis *census rule* (the census reads them as a NARC)

## Totals

| field | count |
|---|---|
| rows | 75,342 (70,211 census + 5,131 SDAT) |
| `identified` = yes | 74,906 |
| `structurally_decoded` = yes | **56,407** |
| `structurally_decoded` = not proved | **1,469** (map 664, texture-member-no-shape 463, texture-member-lz10 132, texture-member-wrapper 91, text 83, package 32, effect-table 4) |
| `structurally_decoded` = no | 656 |
| `structurally_decoded` = unchecked | **16,810** |
| `standard_format_exportable` = yes | 29,388 |
| `standard_format_exportable` = not tested | 30,024 |
| `standard_format_exportable` = no | 15,930 |
| families | **35** |

## By family

| family | rows | decoded yes | not proved | no | unchecked | std format |
|---|---|---|---|---|---|---|
| text | 24009 | 8855 | 83 | 0 | 15071 | not tested |
| animation | 14846 | 14846 | 0 | 0 | 0 | not tested |
| model | 8787 | 8787 | 0 | 0 | 0 | not tested |
| package | 8089 | 7587 | 32 | 347 | 123 | no |
| audio-entry | 5131 | 5131 | 0 | 0 | 0 | yes |
| texture-member-table | 2519 | 2519 | 0 | 0 | 0 | not tested |
| script | 1724 | 1416 | 0 | 308 | 0 | no |
| sprite | 1526 | 1448 | 0 | 0 | 78 | not tested |
| texture | 1492 | 1492 | 0 | 0 | 0 | yes |
| collision | 1178 | 1178 | 0 | 0 | 0 | no |
| texture-member-no-shape | 1136 | 0 | 463 | 0 | 673 | not tested |
| battle-action | 930 | 930 | 0 | 0 | 0 | no |
| event-script | 736 | 736 | 0 | 0 | 0 | no |
| map | 664 | 0 | 664 | 0 | 0 | no |
| texture-member-narc | 595 | 595 | 0 | 0 | 0 | not tested |
| unnamed-bytes | 436 | 0 | 0 | 0 | 436 | no |
| data-table | 303 | 0 | 0 | 0 | 303 | yes |
| minimap | 268 | 268 | 0 | 0 | 0 | no |
| texture-screen | 147 | 147 | 0 | 0 | 0 | not tested |
| texture-member-lz10 | 132 | 0 | 132 | 0 | 0 | not tested |
| text-unnamed | 121 | 121 | 0 | 0 | 0 | no |
| effect-table | 102 | 0 | 0 | 0 | 102 | no |
| texture-char | 95 | 95 | 0 | 0 | 0 | not tested |
| texture-member-wrapper | 91 | 0 | 91 | 0 | 0 | not tested |
| texture-palette | 82 | 82 | 0 | 0 | 0 | not tested |
| texture-rect | 68 | 68 | 0 | 0 | 0 | not tested |
| screen-layer | 38 | 38 | 0 | 0 | 0 | no |
| cell | 33 | 33 | 0 | 0 | 0 | no |
| font | 25 | 0 | 0 | 0 | 25 | no |
| cell-animation | 23 | 23 | 0 | 0 | 0 | no |
| movie | 6 | 6 | 0 | 0 | 0 | no |
| sound-defines | 4 | 3 | 0 | 1 | 0 | no |
| audio | 3 | 3 | 0 | 0 | 0 | no |
| minimap-manifest | 3 | 0 | 0 | 0 | 3 | no |

## Sampled three per family

Reader: `tests/readers/coverage/Invoke-DqixFamilySamples.ps1`. It takes up to three rows per
family (sorted by path, so the choice is repeatable), reads the first 4,096 bytes at the true ROM
offset, and applies the same four probes to every row: LZ10 decode, `NARC` at 0/3/5, `GPC1`/`GPC2`
at 0/5, and the size-x8 wrapper. **72 rows over 24 families.**

| family | probe result (3 rows unless noted) |
|---|---|
| map | **LZ10 decodes (3/3)** |
| event-script | size-x8 wrapper (3/3) |
| collision | LZ10 decodes (2), no probe fits (1) |
| text | size-x8 wrapper (2), no probe fits (1) |
| font | size-x8 wrapper (2), no probe fits (1) |
| unknown | printable text (2), no probe fits (1) |
| package | `GPC2`@0 (1), size-x8 wrapper (1), no probe fits (1) |
| minimap-manifest | no probe fits (2), size-x8 wrapper (1) |
| data-table, effect-table, battle-action, script, model, animation, audio, movie, sound-defines, texture, minimap, sprite, texture-member, cell, cell-animation, screen-layer | no probe fits (3/3) |

What this adds and what it does not:

- **The size-x8 wrapper is wider than `.pac` and `.bmmp`**: it also covers text, font, event-script
  and one package row. This is a pointer for the next pass, not a decode claim.
- **`map` and `collision` rows are LZ10-packed**, which the census marks `unchecked`. That is a
  rule the census is missing, not a property of a single file (3 of 3 and 2 of 3 rows).
- **"no probe fits" is a result, not a failure.** For `audio` the first bytes are an SDAT header, for
  `script`/`model`/`animation` they are a packed or structured head that these four probes do not
  test. The rows stay `unchecked`.
- These 72 rows are **not** promoted to `decoded`. They change `claim_basis` from "one example" to
  "three sampled rows", which is the point of the exercise.

## Text family first pass

Reader: `tests/readers/coverage/Invoke-DqixTextFamilyPass.ps1`, all **24,009** `text` rows:

| class | rows |
|---|---|
| no probe fits (first 8 bytes are neither text nor the wrapper) | **17,857** |
| size-x8 wrapper | **6,112** |
| mostly printable | 30 |
| LZ10 head (`0x10`) | 6 |
| printable | 4 |

Extensions: `.bin` 23,215, `.mes` 504, `.nat` 290. The 17,857 are mostly id/offset pairs inside a
string bank, which is the shape the text export already reads (177 of 303 files); this pass proves
that most text rows are **bank records, not strings**, which is why the family counted as "24,009
resources" is really a much smaller number of string-bearing files.

## Families whose claim rests on fewer than three measured examples

**20 of 24 families.** The only families with three or more measured examples are `text` (177),
`data-table` (5,050), `animation` (478 decoded LZ10 rows) and `package` (121 PAC chains).

The 20 thin families are: `model`, `texture-member`, `script`, `sprite`, `texture` (1 example),
`collision`, `battle-action`, `event-script`, `map`, `unknown`, `minimap`, `effect-table`,
`screen-layer`, `cell`, `font`, `cell-animation`, `movie`, `sound-defines`, `minimap-manifest`,
`audio`.

For these, the row states the census rule's result and nothing more. A family claim is not
extended from one case: `texture` says **yes** on the strength of one checked PNG, and the spec
says so instead of implying a family-wide proof. Since the sampling pass, every one of these now
has **three sampled rows** with a named probe result (see above); `texture` is the only family
whose standard-format claim still rests on a single checked file.

## Five families, sampled in depth

`docs/specs/family-deep-samples.md`: 24 rows each for `sprite`, `texture-member`, `map`,
`battle-action` and `cell`.

- `battle-action` is **fully decoded**: the existing reader parsed **930 of 930** rows (1,868
  sections, 115,107 records).
- `map` is **LZ10 24/24**; the payload under the LZ10 layer is not decoded.
- `texture-member` is **three Nitro 2D payloads under one name**: `SCRN` 14, `PALT` 5, `CHAR` 5.
- `cell` is `NCER` 24/24 and already `ok` in the census.
- `sprite` has a 16-bit header and **no stamp**; the app loader exists but I did not run it, so
  **0 of 1,526** rows are promoted.

A sampled row is promoted on its own probe only. That is why `map` shows 24 of 664 and not 664.

## Full passes, not samples, for four families

`docs/specs/family-deep-samples.md`:

- **sprite**: the app loader (`ae419aa`) loaded **1,448 of 1,526**. The 78 that refused are wrapped;
  75 hit the loader's own exponent bound and 3 kept a SHA mismatch.
- **texture-member** is split by its real payload: `NARC`@5 595, `SCRN` 147, `CHAR` 95, `PALT` 82,
  `RLCN`/`RGCN` 68, LZ10 132, wrapper 91, **no shape 3,655**.
- **text**: only **31 of 24,009** rows pass a string-bank test; 6,112 are wrappers; **17,866 have no
  shape the tests prove**.
- **map**: **664 of 664 are LZ10** and decode; the payload is a small u32 table (`9, 144, 18, 2`,
  decoded sizes 160–400 B). Wrapper proved, payload **not proved**.

So a wrapper is now counted as what it is: `not proved`, never `decoded`.

## Text banks, no-stamp rows, and the small families

- **text bank reader** (`Invoke-DqixTextBankReader.ps1`): four framings tested on all 24,009 rows.
  `bstr` **8,421**, count + text offset **434**, wrapper 83, **none 15,071**. The bin layout's text is
  real: `apinfo.bin` → `2009/04/13 …`, `btlsys.bin` → `data/bin/lev…`, `charaview4.bin` → `Load…`.
  See `docs/specs/text-bank-reader.md`.
- **no-stamp rows** (`Invoke-DqixNoShapeTests.ps1`): of the 3,655 texture-member rows with no stamp,
  **2,519** are a count-at-zero table (decoded), 461 a u16 table, 670 nothing, 1 an offset table.
  See `docs/specs/no-shape-tests.md`.
- **small families**: `unknown` 557 is **printable text 23 of 24** — a naming defect, not a byte
  problem. `font` and `package` are mostly wrappers. `data-table` and `effect-table` fit no probe.

## The old `unknown` family, and the rows that are not text at all

- **`unknown` 557 is now split.** The text framing proved **121** rows (`bstr` 80, count + text
  offset 41) and they carry the family name **`text-unnamed`**, decoded. The other **436** fit no
  framing and carry **`unnamed-bytes`**, `unchecked`: the name says only that the bytes are unnamed,
  so `identified` is `no` for them.
- **The 15,071 `text` rows with no fit are not text.** Every one of them sits under `scenario/`
  (12,089), `event/` (1,798), `evspt_lv5/` (552), `pack/` (295), `bin/` (217) or `pack_lv5/` (98).
  On a sample of 200, the u32 at +4 ends in `0xFF` (an opcode marker), and 193 of 200 carry a short
  printable run. They are **script bytes with inline strings**, so they stay `unchecked` as text,
  and their `decode_basis` says so.

## `scenario-script`: the 15,071 rows are script bytes, not text

The 15,071 `text` rows that no framing fits are renamed **`scenario-script`**. They all sit under
`scenario/` 12,089, `event/` 1,798, `evspt_lv5/` 552, `pack/` 295, `bin/` 217, `pack_lv5/` 98. A
whole-family pass found: `SB2` magic **0 of 15,071**, markup tag 13,550 (90%), a printable run of 8 or
more 14,619 (97%). The head `01 <u16> 00 00` holds on 6,661 (44%), so the head is not a proved field.

They are **not** the `event-script` shape. `event-script` 736 rows all start with `SB2\0` and use a
fixed `0x40` header with an id/offset table; no `scenario-script` row has the magic, and its head is
the 4 bytes `01 <u16> 00 00`. The existing `event-script` reader refuses them, so this family needs
its own reader. The check did **not** save a reader. See `docs/specs/scenario-script.md`.

`text` is now 8,938 rows (8,855 decoded, 83 wrappers) and `scenario-script` is 15,071 `unchecked`.

## `.beff`: four 580-byte rows carry the same record shape

A search of all 102 `.beff` rows for another 580-byte file found **`z023120.beff`**. The layout
`4 + 36 * 16 = 580` now holds on **4 of 4** 580-byte rows, so those 4 move from `unchecked` to
**`not proved`** (record boundary proved, fields not). The other 98 rows are other sizes and stay
`unchecked`. See `docs/specs/nat-beff-study.md`.

## Table families: three readers, no row promoted

`Invoke-DqixTableReaders.ps1` ran over every row of `data-table` (303), `effect-table` (102) and
`minimap-manifest` (3). **No row passed.** The shapes are written in `docs/specs/table-readers.md`:
`.nat` is a u24 count + flag byte + fixed records + a text block; `.beff` is a fixed-record table
with a small header; the two `.MBK`/`.MAP` rows are raw tile and map data.

A second pass (`Invoke-DqixFitSearch.ps1`) searched every row for a counted record table (header `h`,
u32 count, `count` records of stride `s`, optional text tail). A fit was found for **9 of 102**
effect rows and **6 of 303** data rows, but with three and five different `(h, stride)` pairs, so no
pair is the family layout. Arithmetic fit is not proof and nothing was promoted.

## Refusal total

**1,105**, measured on the fixed census from `release/v1.0-integration` (`2f0864f`), all classified,
0 failures. The 36 rows that moved out are named in `docs/specs/refusals.md`. Both repos quote 1,105.

## Audio: the population the census cannot see

The family `audio-entry` holds **5,131** entries parsed out of the three SDAT files by the app's own
reader: 82 sequences, 1,398 sequence archives, 1,480 banks, 67 wave archives, 2,101 samples and 3
streams. Counts and the 17-note finding: `docs/specs/sdat-inventory.md`. Before this, the matrix
said "audio: 3 rows", which was three files standing for the whole soundtrack.

## What this matrix does not say

- It does not say a decoded family is *understood*. `package` rows are decoded as containers; the
  meaning of their payloads is in `docs/specs/refusals.md`.
- It does not say a preview exists. `previewable` is **not tested** wherever a viewer surface
  exists, because I did not look at one image.
- It does not add the populations together. 70,211 is occurrences; physical files are 7,516.
## Names measured on the two biggest unchecked blocks (2026-12-12)

Both blocks were sampled by extension and by head bytes: 120 rows each, read from the ROM.

`texture-member-no-shape`, 673 unchecked rows. The extension says what they are:

| extension | rows | what the sample shows |
|---|---|---|
| `.bcfg` | 640 | head `01 03 00 00 05 05 00 00 00 50 00 03` on 111 of 120 sampled rows; a binary config, no framing fits |
| `.bncg` | 15 | Nitro cell graphics, unstamped |
| `.bnsc` | 12 | Nitro cell screen, unstamped |
| `.bncl` | 6 | Nitro cell palette, unstamped |

The 640 `.bcfg` rows now carry the family name **`bcfg-config`**, still `unchecked`, with the basis
"binary config, head 01 xx 00 00; no framing fits". The name comes from the extension in the census
and the head measured in the ROM. No field is named.

`unnamed-bytes`, 436 unchecked rows:

| path shape | rows | what the sample shows |
|---|---|---|
| `.svn/` inside the archive | 139 | SVN repository files (`svn:mime-type`, `.svn/entries`), not game resources |
| `.bin` under `evspt_lv5` | 291 | event script bytes; head `84 00 00 00 81 00 00 10` on the sample, no text framing fits |
| no extension | 6 | unnamed |

The 139 SVN rows now carry the family name **`svn-metadata`**, still `unchecked`, with the basis
"SVN repository file inside the archive (.svn/), not a game resource". The 291 `.bin` rows keep the
name `unnamed-bytes`: their framing is not proved, so nothing is promoted.

Family count: 35 to **37**. Rows 75,342, totals unchanged: decoded 56,407, not proved 1,469, no 656,
unchecked 16,810.

## Resource kinds kept apart (RES-01)

The report never adds these numbers into one claim. Each is counted once, in its own unit:

| kind | count | unit |
|---|---|---|
| physical stored files in the ROM | 7,516 | file path |
| census occurrences (nested members included) | 70,211 | occurrence |
| SDAT audio entries | 5,131 | sound entry |
| source-control remnants inside the archives (`.svn/`) | 139 | occurrence |
| archive reads the census refuses | 1,105 | occurrence |
| generated workspace output | not a ROM resource | stage output |

The 139 `.svn` occurrences are in the total because they are really in the archive, but they are named
`svn-metadata` and carry the refusal reason "not a game resource". Executable code and metadata are
counted in the census as their own families and never as game assets.

## Units table, kept as rows move (2026-12-12)

| kind | count | state |
|---|---|---|
| rows in the matrix | 75,342 | 70,211 census occurrences + 5,131 SDAT entries |
| decoded | 56,407 | unchanged this turn |
| not proved | 1,469 | unchanged |
| no | 656 | unchanged |
| unchecked | 16,810 | unchanged |
| families | 37 | unchanged |
| refused archive reads | 1,105 | largest class bit-length-prefixed 628, header law proved |
| `.bcfg` census rows | 3,714 | 29 contain `BCA0` inside, 0 start with it; no field named |