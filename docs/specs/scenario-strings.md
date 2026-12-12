# `scenario-script` strings: extraction and what it proves

Reader: `tests/readers/scripts/DqixScenarioStrings.cs`, run by
`tests/readers/scripts/Invoke-DqixScenarioStrings.ps1 -Census <census.csv> -RomPath <rom> -TextBankCsv
<text-banks.csv> -Out <dir>`. Read-only, and it touches no product code.

## The cell

The row is a stream of **8-byte cells**. A cell is text when every byte is printable ASCII
(`0x20..0x7E`), or when a printable run of 2 or more bytes starts the cell, holds a letter, and the
rest of the cell is `0x00` padding. A **full** cell (8 printable bytes, no padding) continues into the
next cell, so cells join until a padded cell ends the line. Measured on the sample rows: text never
runs more than one cell without a NUL, so 8 bytes is the cell width.

A line must also read as text: 3 or more letters, a space or a markup tag or a `\` escape, and no run
of one repeated character longer than half the line. That last test throws out padding tables such as
`UUUUUUUUTU`, which are printable but are not text.

Markup is kept as written: `<ADD>`, `<SHOP=15>`, `<END>`, `<IF_MA...>`, `<:u>` = ü, `<^e>` = ê,
`<,c>` = ç, `<:a>` = ä, and `\n` as two characters. **No character is invented** from a tag: the tag is
the evidence.

## Result on all 15,071 rows

| measure | value |
|---|---|
| rows read | **15,071** |
| rows with at least one string | **13,457** |
| strings extracted | **94,797** |
| characters extracted | **801,046** |
| rows with no string | 1,614 |
| longest string | 216 characters |
| strings per row, average | 6.29 |

A read-back of the longest line: ` Flegming// Plut<^o>t que de sortir de la ville<` — readable French
with a circumflex markup. Others read back as `n Zugrif` (a cut `Kein Zugriff`), `se puede`,
`2Ap.nsc.` (not text), so the line shape is **not** reliable everywhere.

## Why no row is promoted

The text is real, but the line break is not proved: a padded cell ends a line, and the next line of the
same sentence can start in a later cell, so a sentence comes out in pieces. A decoder that guesses the
join would invent a sentence boundary. So the family stays `unchecked`, and these 94,797 strings are a
**measured reading aid**, not a decode.

## The opcode table: candidates, nothing named

`opcode-first-bytes.csv` counts the first byte of every cell that is **not** text.

| first byte | cells | rows |
|---|---|---|
| `0x00` | 193,119 | 14,999 |
| `0x20` | 97,107 | 13,308 |
| `0x65` | 69,747 | 12,237 |
| `0x61` | 61,934 | 11,559 |
| **`0x01`** | **60,488** | **12,904** |
| **`0x10`** | **51,392** | **12,704** |
| `0x69` | 48,939 | 10,940 |
| `0x6F` | 46,951 | 10,626 |
| **`0xFF`** | **45,116** | **8,303** |

`0x00` is padding and the printable bytes (`0x20`, `0x65` = `e`, `0x61` = `a`, …) are text cells that
the line test rejected, so neither is an opcode. The only non-printable bytes that recur across
thousands of files are **`0x01`, `0x10` and `0xFF`**.

**No opcode is named.** A first byte of a cell is not an argument count, and no source consulted names
these codes. Naming them needs the argument layout, which this pass does not have.

## Two outputs, two names

| output | file | what it is | basis |
|---|---|---|---|
| raw cells | `cells.csv` | one line per cell run, broken at every padded cell | **measured**: 94,797 cells lines from 13,457 rows, 801,046 characters |
| joined lines | `joined-lines.csv` | a line runs across padded cells until a non-text cell | **not proved**: 78,489 lines from 13,491 rows, 852,128 characters |

The user can see which one is a reading aid: `cells.csv` never invents a join, `joined-lines.csv` does.

## The join, measured

A **join** is a padded cell followed by another text cell: **23,561 joins** across the family. Of those,
sample size 200 where **both** sides already read as text, read back:

| left | right | joined |
|---|---|---|
| `ata cou` | `ld not b` | `ata could not b` |
| `reen. W` | `ho knows` | `reen. Who knows` |
| `enza pe` | `rdere or` | `enza perdere or` |
| `ch dein` | ` Gl<:u>c` | `ch dein Gl<:u>c` |
| `'e> sur` | ` la cart` | `'e> sur la cart` |

Every sampled join rebuilds a word or a phrase, so the join is a **real boundary inside a cell**, not a
guess between unrelated data. It stays `not proved` because the join is measured, not explained: no
field says where a cell ends.

## Opcode lead layouts: no byte reaches 90 percent

For each lead byte, the two bytes that follow it, over every non-text cell:

| lead | top layout | cells | rows with that layout | rows with the lead | share |
|---|---|---|---|---|---|
| `0x01` | `0x0A 0x00` | 544 | 424 | 12,904 | **3.3%** |
| `0x10` | `0x0B 0x01` | 4,285 | 3,023 | 12,704 | **23.8%** |
| `0xFF` | `0xFF 0xFF` | 19,392 | 1,221 | 8,303 | **14.7%** |

The highest share is `0x10` at **23.8 percent**, so **no layout holds on 90 percent of the rows** and
the measurement stops here. The rest of each byte's layouts are scattered: `0x01` has 8 layouts under
4 percent each, and `0xFF` has `0x30 0x01` at 5.7 percent and `0x70 0x01` at 4.6 percent. Nothing is
named, and no argument width is claimed.

## Cell-type census (all 15,071 rows)

Every 8-byte cell in every row, by what it starts with:

| cell type | cells | share |
|---|---|---|
| text | 132,115 | **4.8%** |
| `0x01`-led | 60,488 | 2.2% |
| `0x10`-led | 51,392 | 1.9% |
| `0xFF`-led | 45,116 | 1.6% |
| **other** | **2,465,397** | **89.5%** |
| total | 2,754,508 | 100% |

The three leads I measured cover only 5.7% of the cells: **89.5% of cells start with some other byte**,
so the opcode space is wider than the three candidates. That is the reason the opcode meaning is left
unproved, and it is the last measurement this family gets.

## Delivered part of this family: the text

The strings are the deliverable. `cells.csv` and `joined-lines.csv` carry 94,797 and 78,489 readable
lines with markup kept as written, and 13,457 and 13,491 of the 15,071 rows produce at least one line.
**The opcode meaning is not proved** and is not claimed anywhere in this document or in the matrix.

## In the prepared workspace: `SCRIPT_STRINGS`

Stage `strings` (directory `SCRIPT_STRINGS`, upstream `extraction`) runs
`Export-DqixScriptStrings.ps1` over `UNPACKED` and writes:

| file | columns | basis |
|---|---|---|
| `cells.csv` | `source_path, member, row, cell_index, text` | measured: a cell run ends at a padded cell |
| `joined-lines.csv` | `source_path, member, row, start_cell, end_cell, text` | not proved: a line runs across padded cells |
| `refusals.csv` | `source_path, member, reason` | the sources this pass could not open |
| `summary.json` | counts, and the basis line for each output | — |

`source_path` is relative to `UNPACKED` (`data/data/scenario/C01B0.gp2`), `member` is the member name
inside the package (`120_it.bin`), and `row` is 1-based. Markup is kept as written. **No cap is applied.** A raw run holds every character up to the padded cell that ends it, and a
joined line runs to the end of its source. A display limit belongs in the page, not in the data: if a
line is long, the page wraps it.

Scope: the stage reads `.gp2` packages and loose `.bin` files under `scenario`, `event` and
`evspt_lv5`, and takes only members whose name ends in a language tag (`_en`, `_fr`, `_de`, `_it`,
`_es`) before `.bin`. That is the name shape of every census `scenario-script` row. The 632 rows under
`pack`, `bin` and `pack_lv5` are left out: those folders also hold text banks, and only the census
separates them.

Measured on a prepared workspace (`b-251d452f2153`): 1,570 sources, 1,477 packages, 45,915 members
read, 91 loose files, **2 sources refused** (`D06G0.gp2`, `X04P0.gp2`: a package with no members),
212,991 raw cells (**69,246,996 characters**) and 193,158 joined lines. Read-back from the workspace output:
`..<END>*: Ma tu riesci a vedermi...?\nSenti<,> non <`e> che per caso t<1>interessi di alchimia...?<PAGE>*: ...`
— the Italian shopkeeper text, with `<PAGE>` and `<END>` kept.
## File sizes after the caps were removed

Measured with the same 1,570 sources and the caps removed:

| file | bytes |
|---|---|
| `cells.csv` | 80,693,802 |
| `joined-lines.csv` | 80,350,445 |
| `refusals.csv` | 182 |
| `summary.json` | 524 |

The two CSVs are large because they now hold every character. No text is truncated.

## First real preparation build (2026-12-12)

A full preparation was run into a temporary workspace (`%TEMP%\a03-prep`, build `b-8cfaa7e078e8`) and the
stage wrote `SCRIPT_STRINGS` end to end, through the application's own preparation path.

| item | value |
|---|---|
| stage time | **56.4 s** (action), 56.5 s total |
| `cells.csv` | 80,693,802 B |
| `joined-lines.csv` | 80,350,445 B |
| `refusals.csv` | 182 B |
| `summary.json` | 524 B |
| total | 161,044,953 B in 4 files |

The counts in that build are the same as the measured run: 1,570 sources, 1,477 packages, 45,915
members, 91 loose files, 2 refused, 212,991 cells, 69,246,996 characters, 193,158 joined lines.

The stage first failed in a real build with `Cannot add type. The type name 'DqixExportRules' already
exists.` The preparation runs every stage in one PowerShell session, so a type another stage compiled is
already loaded. The script now compiles only the types that are absent; two runs in one session were
proved to work.