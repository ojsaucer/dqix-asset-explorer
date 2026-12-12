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
