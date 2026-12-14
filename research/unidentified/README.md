# The unidentified files — index

Research notes on the 30,993 files in the prepared workspace that
[`docs/workbench/whole-rom-coverage.md`](../../docs/workbench/whole-rom-coverage.md) reports as
`unidentified` (21,734 unique contents, 838,020,105 bytes).

Date: 2026-12-11. Read-only work: nothing in the workspace was written, moved or re-encoded, and no
ROM-derived bytes are committed here. Every number comes from one pass over the same population the
coverage report uses. The experiments are logged one by one in [`experiments.md`](experiments.md).

## Top line

| | Files | Bytes |
| --- | ---: | ---: |
| Unidentified in the coverage report | 30,993 | 838,020,105 |
| **Explained by these notes** | **30,887** | **837,825,432** |
| **Still unexplained** | **106** | **194,673** |

The unexplained remainder is two things: 103 `.beff` effect tables (47,428 bytes) and the three
`.MBK`/`.MAP` minimap files (147,245 bytes). Every group page's count and byte total adds up to
30,993 and 838,020,105 exactly; [`groups.csv`](groups.csv) carries the same two columns.

## Implementation specs

Ready for the agent who writes the reader:

| Spec | Covers | Files |
| --- | --- | ---: |
| [`specs/dialogue-text-tables.md`](specs/dialogue-text-tables.md) | the `.bin` text tables: byte layout, the record rule with its `align4` padding, the 194-token vocabulary, 9 acceptance rules, the existing CSV/JSON export, 6 fixtures | 23,555 |
| [`specs/nitro-cell-and-animation.md`](specs/nitro-cell-and-animation.md) | `.ncer`/`.nanr`: header, block table, the cell grid, the animation bank, 9 refusal rules, JSON export, 5 fixtures | 246 |

## The groups, ranked by what a reader would unlock

Counts are disjoint and add up to 30,993. `Signature` is the first four bytes as the coverage report
shows them.

| # | Group | Files | Bytes | Signature | State | Page |
| ---: | --- | ---: | ---: | --- | --- | --- |
| 1 | Dialogue and label text tables (`.bin`) | 23,555 | 48.7 MB | `0x0n000000` (record count) | **named and proven**: 22,736 pass the full rule, 33 Shift-JIS, 325 instruction-only, 163 NARC, 42 binaries, 250 empty, 5 tiny, 1 mismatch | [01](01-scenario-dialogue.md) |
| 2 | Scene script container (`.bmdj` `.dat` `.bmmp` `.bmed`) | 1,719 | 0.36 MB | `0x10xxxxxx` (LZ10) → 16-byte script header | named: the repo documents the opcode set | [02](02-script-container.md) |
| 3 | Monster and motion archives (`.mon` `.cmot`) | 1,225 | 30.0 MB | `NARC`, or `0x10xxxxxx` → `NARC` | named: containers of known resources | [06](06-motion-and-monster-archives.md) |
| 4 | Collision resources (`.col2`) | 1,178 | 2.7 MB | `0x10xxxxxx` → payload word `3` | **named and decoded**: header, `28 × w(0x14)` triangles, and the three cell-lookup arrays; every test passes on 1,178/1,178 | [05](05-collision.md), [14](14-col2-record-layout.md) |
| 5 | Battle action lists (`.bact`) | 930 | 1.1 MB | `0x0F000000` / `0x1B000000` … (count) | class named; record layer open | [03](03-battle-action.md) |
| 6 | Event scene scripts (`.stb`) | 736 | 13.1 MB | `SB2\0` | role named; block layout open | [04](04-event-scene.md) |
| 7 | Game data tables (`.nat`) | 303 | 3.9 MB | no magic | class named; no single layout | [09](09-data-tables.md) |
| 8 | Tool output, not a ROM resource | 287 | 732.9 MB | `{"Sc`, `wind`, `[`+CRLF | not a ROM resource | [12](12-not-rom-resources.md) |
| 9 | Subversion leftovers, not a ROM resource | 284 | 0.18 MB | `K 25`, `NARC` | not a ROM resource | [12](12-not-rom-resources.md) |
| 10 | Minimap tiles and attachments (`.obg` `.MBK` `.MAP`) | 271 | 3.6 MB | bitfield word; `0xA5…`, `0xA3…` | `.obg` **proven** (268/268); `.MBK`/`.MAP` unexplained | [08](08-minimap.md) |
| 11 | Nitro cell and cell animation (`.ncer` `.nanr`) | 246 | 75 KB | `RECN` / `RNAN` (= reversed `NCER` / `NANR`) | **proven** (246/246) | [07](07-nitro-cell.md) |
| 12 | Effect tables (`.beff`) | 103 | 47 KB | `0x24000000` (the word 36) | **unexplained**; nine sections mapped | [10](10-screen-layer-and-effect.md) |
| 13 | NPC and map event archives (`.npc` `.mse` `.cmed`) | 98 | 0.49 MB | `NARC` | named by their member names | [11](11-npc-and-map-events.md) |
| 14 | Screen layers (`.lia`) | 38 | 81 KB | `LI5\0` | named (magic, blocks, role) | [10](10-screen-layer-and-effect.md) |
| 15 | Containers under an unlisted extension (`.nsarc` `.gp1`) | 11 | 0.55 MB | `NARC` / `GPC1` | named by magic | [13](13-small-containers.md) |
| 16 | Placement scripts (`.bpos`) | 5 | 1.6 KB | `0x10200400` (LZ10) → script header | named (script container, place ids) | [13](13-small-containers.md) |
| 17 | Sound definitions (`.sadl`) | 4 | 0.12 MB | `#def` | named: plain text | [13](13-small-containers.md) |

`.bmmp` (283 files) appears on the group 2 page and on the minimap page; in this table it is counted
once, under group 2.

## What the experiments changed

Two experiment passes. Two groups were named outright and proven (`.ncer`/`.nanr`, `.obg`), two more
were named from their own bytes (`.bpos`, and the `.bin` family, which turned out to be the format the
repository already reads), and three earlier claims were withdrawn and are now stated as open.

| Group | Before | After |
| --- | --- | --- |
| `.bin` | 18,517 dialogue, 5,038 unknown | **solved**: the record walk with `align4` lands on the string block in 22,769 of 22,770 files. 22,736 pass the string-count rule, 33 are Shift-JIS, 325 are instruction-only, 163 NARC, 42 binaries, 250 empty, 5 tiny, 1 mismatch |
| the 655 "layout only" `.bin` | "no text" | 622 are name tables (`Aquila`, `Oskar`, `Dr. Flegmer`), 33 are Shift-JIS tables. The "no text" split was a 20-character threshold, not a struct |
| `.ncer` / `.nanr` | "standard Nitro magic, reversed" | **proven**: 246/246 reverse to `NCER`/`NANR`, size word equals the file length, blocks `CEBK`/`ABNK` + `LABL` + `UEXT` tile every file exactly; 138/138 agree on `cellArrayOffset = 24` |
| `.obg` | "rendered by the tool" | **proven**: 268/268 decode to the repo's layout; `C01M0001.obg` = 25 × 31 tiles, 719 tiles, 24,598 bytes |
| `.bpos` | unexplained | named: LZ10 → 1,056 bytes → the group-2 script container with place-id strings |
| `.MBK` / `.MAP` | "maybe the minimap raster" | refuted: 14,444 bytes against 24,598, and the body is a coded manifest whose names are split into pieces |
| `.beff` | "offset table at 0x24" | `0x24` is a table **size**; the nine offsets are section starts at fixed positions; still unexplained |
| `.col2` body | "named; header measured; body not decoded" | **fully decoded, from the loader code**: section 1 is `28 × w(0x14)` triangles (109,122 in all; winding agrees with the normal 108,471 times, 0 disagreements, 651 degenerate), section 2 a `u8` per-cell count, section 3 a `u16` per-cell start, section 4 a `u16` triangle index list. The index bound, the contiguous cell partition and the count sum pass 1,178/1,178. Units are `v << shift / 4096`, not 1/256 — that claim is withdrawn |
| `.bact` records | "looks like the script framing" | failed 0/930; the record layer is a third shape and stays open |
| `.stb` blocks | "offset table" | failed 0/736; only 166/736 have any header word equal to a string offset |
| `.nat` layout | "matches the itemdt shape" | 3/303 fit; 37 use a keyed offset table; the rest are unmatched |

## What this changes about the report

These are findings about the method, not about the game.

1. **The family map is extension-based, so a known format with an unlisted extension is
   "unidentified".** `.col2`, `.bmdj`, `.obg`, `.ncer`, `.nanr`, `.cmot`, `.mon`, `.nsarc`, `.gp1` —
   and now the whole `.bin` text family — are decoded somewhere in this repository and all count as
   unidentified. The 23,555 `.bin` are read by `DqixTextTable` already.
2. **The population rule catches the tool's own index.** It excludes four named inventories, `.png`
   and `.log`, but the library writes `assets.csv`, `assets.json` and 194 `assets-*.js` files inside
   `TEXTURE_LIBRARY/`, which is a population root. Those 287 files are 87% of the unidentified
   *bytes*. The genuine unidentified byte total is about 105 MB, not 838 MB.
3. **A four-byte signature cannot see the largest two groups.** Both the text tables and the LZ10
   groups start with a small integer or an `0x10` type byte, so the signature column shows hundreds of
   near-identical values and no magic.

## The best next target

**Group 5 first, because it now blocks an acceptance row: write the `.col2` triangle OBJ.** The layout
is proven and needs no unknown field — `n1` at `0x14`, `n1` records of 28 bytes at `60`, world
`v × 2^shift / 4096` with the shift at `0x04`, winding as stored, the normal at `+18`. The cell lookup
(sections 2–4) is decoded too, so the map view can ask which triangles are near a point. That is row
D10's geometry half, and it is a reader job, not a research job. See
[`14-col2-record-layout.md`](14-col2-record-layout.md) §7.

**Group 11, the `CEBK` tile array: one experiment, one file, and it gates the 2D family.**

The cell grid is proven (138/138), but the bytes after the entry array are not. `tmap_field_obj.NCER`
is 191 bytes: 7 cells of `1 × 6`, 56 entry bytes, 56 tile-array bytes. Count the tiles in its sibling
`.ncgr` with the existing Nitro reader. 7 × 6 = 42 against 56 bytes settles the unit, and with it the
sprite and screen composition the tool cannot do today.

**Second target, group 1 routing (23,555 files):** the reader exists. The work is a family-map entry, a
relaxed first-byte test, an "instruction only" path, and file-order export — all specified in
[`specs/dialogue-text-tables.md`](specs/dialogue-text-tables.md).

**Third target, group 2 (1,719 files):** a disassembler for the script container the repo already
documents resolves scene placement, area scripts, minimap placement, map events and `.bpos` place
lists at once.

## Every remaining group, and the experiment that would settle it

| Group | Experiment |
| --- | --- |
| `.ncer` tile array | count the tiles of the sibling `.ncgr` for `tmap_field_obj.NCER` and compare 42 tiles with 56 bytes |
| `.nanr` arrays | decode `arrayA`/`arrayB` for the 14 files with two sequences and one with `variant = 6` |
| `.beff` (103) | read the nine sections as tables and the tail as floats; diff `b006020.beff` (456 B) against `ev_feather.beff` (416 B), whose first seven sections are at identical offsets |
| `.MBK`/`.MAP` (3) | find the coding: a correct decoder yields whole names and ends at the last byte |
| `.bin` opcodes | match `026_en.bin`'s four non-string parameters (`145`, `2`, `1`, `193`) to the loader's script table |
| `.bact` rows | diff `sp253.bact` and `sp254.bact`, which differ by one action |
| `.stb` blocks | diff `ev01130.stb` and `ev01140.stb` and map where the name offsets move |
| `.col2` last block | diff two areas whose last block differs and map the 8 bytes to the zone's warp or spawn data |
| `.nat` layout | find the record stride of `mon_btldata.nat` by divisibility plus a value-range test |
| `.lia` | compose one screen from its extracted cells at the declared positions |

## How these notes were made

- One read-only pass over `UNPACKED/`, `TEXTURE_2D/`, `TEXTURE_LIBRARY/`, `TEXTURE_EXPORT/`,
  `SYMBOL_LIBRARY_ROM/`, `TEXTURE_METADATA/`, `TEXTURE_CONTEXT/` and `FONT_MASK_LIBRARY/`, with the
  population rule and the family map re-implemented exactly as `CoverageProbe` and
  `DqixResourceCatalog.FamilyOf` define them. The totals reconcile to the file: 79,695 in the
  population, 30,993 unidentified, 838,020,105 bytes.
- Parent identification uses `TEXTURE_EXPORT/files.csv` (asset id → `Source`, signature, entry count)
  and `catalog-members-1.tsv` (the game's member names). Neither is quoted or copied here.
- LZ10 decoding follows `DqixLzDecompressor.DecompressLz10` field for field; all 1,178 `.col2`,
  754 `.bmdj`, 654 `.dat`, 312 `.cmot`, 279 `.bmmp` and 5 `.bpos` files decoded without a failure.
- The `.bin` record walk was checked twice: the first version failed because it left out the
  `align4` padding and is withdrawn in [`experiments.md`](experiments.md).
- No script, note or temporary file was written inside the prepared workspace.

## Files in this folder

| File | Contents |
| --- | --- |
| [`README.md`](README.md) | this index |
| [`groups.csv`](groups.csv) | every group: count, bytes, signature, state, unlock, experiment |
| [`experiments.md`](experiments.md) | both experiment passes: what was tried, what it returned, what changed |
| [`specs/dialogue-text-tables.md`](specs/dialogue-text-tables.md) | implementation spec: the `.bin` text tables |
| [`specs/nitro-cell-and-animation.md`](specs/nitro-cell-and-animation.md) | implementation spec: `.ncer` and `.nanr` |
| [`01-scenario-dialogue.md`](01-scenario-dialogue.md) | the `.bin` text tables, their buckets and their 194 tokens |
| [`02-script-container.md`](02-script-container.md) | the 16-byte script container and its four roles |
| [`03-battle-action.md`](03-battle-action.md) | `.bact` action lists |
| [`04-event-scene.md`](04-event-scene.md) | `.stb` event staging |
| [`05-collision.md`](05-collision.md) | `.col2` LZ10 collision and its 60-byte header |
| [`06-motion-and-monster-archives.md`](06-motion-and-monster-archives.md) | `.cmot` and `.mon` NARCs |
| [`07-nitro-cell.md`](07-nitro-cell.md) | `.ncer` and `.nanr`, proven |
| [`08-minimap.md`](08-minimap.md) | `.obg` proven, `.MBK`/`.MAP` refuted as rasters |
| [`09-data-tables.md`](09-data-tables.md) | `.nat` record tables |
| [`10-screen-layer-and-effect.md`](10-screen-layer-and-effect.md) | `.lia` layers, `.beff` (unexplained) |
| [`11-npc-and-map-events.md`](11-npc-and-map-events.md) | `.npc`, `.mse`, `.cmed` |
| [`12-not-rom-resources.md`](12-not-rom-resources.md) | tool output and Subversion leftovers |
| [`13-small-containers.md`](13-small-containers.md) | `.nsarc`, `.gp1`, `.sadl`, `.bpos` |
| [`14-col2-record-layout.md`](14-col2-record-layout.md) | the `.col2` layout from the loader code: header, triangle record, cell lookup, and every test with its count |
| [`15-bmbl-wording-fix.md`](15-bmbl-wording-fix.md) | the `BMBL` wording note: the exact sentence, the ten places, and the commit order |

## Related reading in the repository

- `docs/workbench/whole-rom-coverage.md` — the report these notes explain.
- `DQIX-SCENE-AREA-RESEARCH.md` — the script container, the area member table and the COL2 role.
- `docs/workbench/research-pilot-audit.md` — `.cchr`, `.cmot` and `.bact` in the game's own loader.
- `docs/workbench/ASSET-COVERAGE-NAT-ITEM-FIELD-JOIN-RESEARCH.md` — the `.nat` arithmetic.
- `DqixModelResources.cs` (`DqixTextTable`, line 5766) — the reader these `.bin` files need.
- `DqixGraphics.cs` (`DqixObg`) — the minimap layout, verified against the loader at `0203BB3C`.
- `docs/workbench/catalog-notes.md` — why a name alone proves nothing.
