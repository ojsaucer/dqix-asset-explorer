# Export fidelity: what each export writes, and what it cannot do

Measured 2026-12-12 on the USA release, ROM SHA-256 `a5bbe96f…59b32`.
Every row has one measured example from a run of this branch. Nothing is claimed for an export
that belongs to another agent.

## Formats that exist, with a measured example

| # | format | what we write | measured example | what it cannot do |
|---|---|---|---|---|
| 1 | **CSV** | one row per record, named columns | `item-side-tables.csv`: **5,050 records**, all in range, **0 failures** (`Invoke-DqixItemSideExport`) | it widens records to columns, so a field whose meaning is unproved is written as a raw number, not a name; field order is not the stored order |
| 2 | **JSON** | the same records plus a method and count block | `item-side-summary.json` (schema 1, 5,050 records) and `texts-summary.json` (schema 2) | it does not hold the original bytes; the JSON is a reading of them |
| 3 | **CSV/JSON text** | one row per string with its address | `texts.csv` / `texts.json`: **303 files, 177 read, 126 refused, 16,888 strings, 837,215 bytes**, re-read from the ROM **6,245/6,245 rows** (`Invoke-DqixTextExport`) | it keeps the string bytes as stored, so control codes and framing bytes stay invisible in the cell; 126 files are refused and are not guessed |
| 4 | **PNG** | a derived image per texture | prepared build: **11,326 PNG** in `TEXTURE_2D`, **31,922** in `TEXTURE_LIBRARY`; one checked: `FONT_MASK_LIBRARY/masks/f8-000.png`, 120 B, PNG signature, IHDR **8×8, depth 8, RGBA** | it replaces the NDS palette and tile bytes; the original NCLR/NSCR bytes, palette order and both index values are lost; alpha is inferred from the color mode |
| 5 | **original bytes** | the stored file, unchanged | **7,516 of 7,516** file-table entries in `UNPACKED`, by path (R6) | it is not an export to a standard format; a reader is needed for each family, and a member is only addressable if its container is known |

## Where no standard format exists, and what we write instead

| family | why there is no standard format | what we write instead |
|---|---|---|
| containers: NARC, PAC, GP2 | a wrapper is not content; no interchange format describes "an NDS archive" | the member list (name, offset, size, SHA-256) plus each member at its original bytes |
| scripts, event scripts (`.dat`, `.gp2` members) | they are game bytecode for the DS ARM9; no public interchange format exists | the original bytes, and a read-only disassembly listing where a reader exists |
| collision grids | grid data with engine-specific semantics | original bytes |
| effects, battle-action tables | record layouts are partly proved | original bytes; CSV only when a table reader is run |
| animation (`.nsbca`, `.nsbta`, `.nsbma`) | the only standard form is a rigged animation in a 3D format, which needs the skeleton and the engine's channel order | original bytes; GIF export exists but belongs to Agent 4 and is **not tested** here |
| models (`.nsbmd`) | glTF cannot carry NDS SBC/NSBTA channels or the DS fixed-point matrix | glTF export exists but belongs to Agent 3 and is **not tested** here |
| audio (SSEQ, SSAR, SDAT) | audio export is out of this milestone's scope (`docs/workbench/ASSET-COVERAGE-AUDIO-SCOPE-DECISION.md`) | original bytes only; **no WAV is written** |

## Rules this table keeps

1. **A derived file is never the original.** PNG, glTF and GIF are marked as derived; the original
   bytes stay in `UNPACKED` and are the identity anchor.
2. **A refusal is not a gap to fill by guessing.** The 126 refused text files stay refused and are
   counted; they are not partly written.
3. **A claim needs its run.** Each example above names the reader and the count. Where a run was not
   made by this agent, the row says **not tested** and names the owner.
