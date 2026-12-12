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
| 5 | **WAV** | mono/stereo PCM, 16-bit, 32,768 Hz | `se_btl.sdat` → **3 effects rendered**, 192,836 bytes, sample rate 32,768 (`Invoke-DqixSoundEffectAudit`); one checked: `se_btl_SEQARC101_SE001.wav`, 53,098 B, `RIFF`/`WAVE`, fmt 1, **1 channel**, rate 32,768, 16-bit, data 52,930 B = 26,465 frames | it holds a **render**, not the game's mixer output: 17 notes of the first music track were `Unresolved` (no key range holds the key); a track render is large (**1,075,884 ms, 70,509,440 B** for music sequence 1), so the export has a ceiling and refuses instead of cutting |
| 6 | **MIDI** | one file per sound-effect entry | `se_btl.sdat` → **3 MIDI files, 314 bytes**, 0 over the ceiling (`Invoke-DqixSoundEffectAudit`) | it carries notes and times only: bank, envelope and sample data stay in the game, so a MIDI replay is not the same sound |
| 7 | **original bytes** | the stored file, unchanged | **7,516 of 7,516** file-table entries in `UNPACKED`, by path (R6) | it is not an export to a standard format; a reader is needed for each family, and a member is only addressable if its container is known |

## Where no standard format exists, and what we write instead

| family | why there is no standard format | what we write instead |
|---|---|---|
| containers: NARC, PAC, GP2 | a wrapper is not content; no interchange format describes "an NDS archive" | the member list (name, offset, size, SHA-256) plus each member at its original bytes |
| scripts, event scripts (`.dat`, `.gp2` members) | they are game bytecode for the DS ARM9; no public interchange format exists | the original bytes, and a read-only disassembly listing where a reader exists |
| collision grids | grid data with engine-specific semantics | original bytes |
| effects, battle-action tables | record layouts are partly proved | original bytes; CSV only when a table reader is run |
| animation (`.nsbca`, `.nsbta`, `.nsbma`) | the only standard form is a rigged animation in a 3D format, which needs the skeleton and the engine's channel order | original bytes; GIF export exists but belongs to Agent 4 and is **not tested** here |
| models (`.nsbmd`) | glTF cannot carry NDS SBC/NSBTA channels or the DS fixed-point matrix | glTF export exists but belongs to Agent 3 and is **not tested** here |
| audio inside SDAT (SSEQ, SSAR, SBNK, SWAR) | there is no interchange format for a DS sound archive; the standard form is a rendered audio file, which is a **render**, not the stored bytes | WAV (effects and sequences) and MIDI (effect entries), measured above. The scope decision (`docs/workbench/ASSET-COVERAGE-AUDIO-SCOPE-DECISION.md`) allows this and defers native sequence playback in the viewer |

## The audio gap, stated plainly

Audio lives in **3 physical SDAT files** (`bgm.sdat`, `se_btl.sdat`, `se_norm.sdat`) plus 4 `.sadl`
define files. The census lists **3 `audio` rows** and **4 `sound-defines` rows** and does not open
SDAT, so everything inside it is invisible to coverage counts: `se_btl.sdat` alone holds **936
archives, 1,081 used records, 2,513 holes and 497 distinct sequences**.

The app **does** write WAV (`Export WAV`, `Export sequence WAV...`) and MIDI. My earlier statement
"audio has no export at all this milestone; no WAV is written" was **wrong** and is withdrawn.

The remaining release gap is not the export, it is the coverage: the census under-counts audio by
thousands of records because it has no SDAT reader. That is a census matter for Agent 1.

## Rules this table keeps

1. **A derived file is never the original.** PNG, glTF and GIF are marked as derived; the original
   bytes stay in `UNPACKED` and are the identity anchor.
2. **A refusal is not a gap to fill by guessing.** The 126 refused text files stay refused and are
   counted; they are not partly written.
3. **A claim needs its run.** Each example above names the reader and the count. Where a run was not
   made by this agent, the row says **not tested** and names the owner.
