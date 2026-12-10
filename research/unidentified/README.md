# The unidentified files — index

Research notes on the 30,993 files in the prepared workspace that
[`docs/workbench/whole-rom-coverage.md`](../../docs/workbench/whole-rom-coverage.md) reports as
`unidentified` (21,734 unique contents, 838,020,105 bytes).

Date: 2026-12-10. Read-only work: nothing in the workspace was written, moved or re-encoded, and no
ROM-derived bytes are committed here. Every number below comes from one pass over the same
population the coverage report uses.

## Top line

| | Files | Bytes |
| --- | ---: | ---: |
| Unidentified in the coverage report | 30,993 | 838,020,105 |
| **Explained by these notes** | **25,844** | **827,408,372** |
| — of those, from their own bytes (dialogue with the game's markup) | 18,517 | 38,322,816 |
| — of those, not ROM resources at all (tool output, Subversion leftovers) | 571 | 733,070,500 |
| — of those, from the container, the parent or an identified sibling | 6,756 | 56,015,056 |
| Still unexplained | 5,149 | 10,611,733 |

The unexplained remainder is three things: 5,038 `.bin` members of scenario archives that carry no
text markup (see group 1), the 103 `.beff` files (group 10) and 8 minimap attachments (group 13).
The group pages' file counts and byte counts add up to 30,993 and 838,020,105 exactly, group by
group; `groups.csv` carries the same two columns.

## The groups, ranked by what a reader would unlock

Counts are disjoint and add up to 30,993. `Signature` is the first four bytes exactly as the
coverage report shows them. The full machine-readable table, with the one experiment per group, is
[`groups.csv`](groups.csv).

| # | Group | Files | Bytes | Signature | State | Page |
| ---: | --- | ---: | ---: | --- | --- | --- |
| 1 | Scenario dialogue scripts (`.bin`) | 23,555 | 48.7 MB | `0x0n000000` (first word 1–255) | explained: 18,517 by content, 5,038 by container only | [01](01-scenario-dialogue.md) |
| 2 | Scene script container (`.bmdj` `.dat` `.bmmp` `.bmed`) | 1,719 | 0.36 MB | `0x10xxxxxx` (LZ10) → 16-byte script header | explained: the repo already documents the opcode set | [02](02-script-container.md) |
| 3 | Monster and motion archives (`.mon` `.cmot`) | 1,225 | 30.0 MB | `NARC`, or `0x10xxxxxx` → `NARC` | explained: containers of known resources | [06](06-motion-and-monster-archives.md) |
| 4 | Collision resources (`.col2`) | 1,178 | 2.7 MB | `0x10xxxxxx` → payload word `3` | explained: LZ10 wrapper, type-3 body | [05](05-collision.md) |
| 5 | Battle action lists (`.bact`) | 930 | 1.1 MB | `0x0F000000` / `0x1B000000` … (record count) | explained as a class, body undecoded | [03](03-battle-action.md) |
| 6 | Event scene scripts (`.stb`) | 736 | 13.1 MB | `SB2\0` | explained as an event's staging half, body undecoded | [04](04-event-scene.md) |
| 7 | Game data tables (`.nat`) | 303 | 3.9 MB | no magic (`0x8F05A584` …) | explained as a class, field names open | [09](09-data-tables.md) |
| 8 | Tool output, not a ROM resource | 287 | 732.9 MB | `{"Sc`, `wind`, `[`+CRLF | explained: it is the library's own index | [12](12-not-rom-resources.md) |
| 9 | Subversion leftovers, not a ROM resource | 284 | 0.18 MB | `K 25`, `NARC` | explained: build metadata shipped in the archives | [12](12-not-rom-resources.md) |
| 10 | Minimap tiles (`.obg`) | 268 | 3.4 MB | bitfield word, no magic | explained by the repo's own working preview | [08](08-minimap.md) |
| 11 | Nitro cell and cell animation (`.ncer` `.nanr`) | 246 | 75 KB | `RECN` / `RNAN` (= reversed `NCER` / `NANR`) | explained, not decoded | [07](07-nitro-cell.md) |
| 12 | Effect tables (`.beff`) | 103 | 47 KB | `0x24000000` (table size) | **unexplained** | [10](10-screen-layer-and-effect.md) |
| 13 | NPC and map event archives (`.npc` `.mse` `.cmed`) | 98 | 0.49 MB | `NARC` | explained by their member names | [11](11-npc-and-map-events.md) |
| 14 | Screen layers (`.lia`) | 38 | 81 KB | `LI5\0` | explained (magic, role), body undecoded | [10](10-screen-layer-and-effect.md) |
| 15 | Containers under an unlisted extension (`.nsarc` `.gp1`) | 11 | 0.55 MB | `NARC` / `GPC1` | explained by magic | [13](13-small-containers.md) |
| 16 | Sound definitions (`.sadl`) | 4 | 0.12 MB | `#def` | explained: plain text | [13](13-small-containers.md) |
| 17 | Minimap attachments and placements (`.MBK` `.MAP` `.bpos`) | 8 | 0.15 MB | `0xA500____`, `0xA3013EE7`, `0x10200400` | **unexplained** | [13](13-small-containers.md) |

`.bmmp` (283 files) appears on the group 2 page and on the minimap page; in this table it is counted
once, under group 2, to keep the totals exact.

## What this changes about the report

These are findings about the method, not about the game.

1. **The family map is extension-based, so a known format with an unlisted extension is
   "unidentified".** `.col2` (collision), `.bmdj` (scene script), `.obg` (minimap tiles), `.ncer`
   and `.nanr` (Nitro cell resources), `.cmot` and `.mon` (NARCs of known members), `.nsarc` and
   `.gp1` (containers the code already opens) are all decoded or rendered somewhere in this
   repository, and all count as unidentified. Together they are 3,951 files. `.obg` is the clearest
   case: the map preview works on those exact 268 files.
2. **The population rule catches the tool's own index.** It excludes four named inventories,
   `.png` and `.log`, but the library writes `assets.csv`, `assets.json` and 194 `assets-*.js`
   files inside `TEXTURE_LIBRARY/`, which is a population root. Those 287 files are 87% of the
   unidentified *bytes*. The genuine unidentified byte total is about 105 MB, not 838 MB.
3. **A four-byte signature cannot see the largest two groups.** Both the dialogue scripts and the
   LZ10-wrapped groups start with a small integer or an `0x10` type byte, so the signature column
   shows hundreds of near-identical values and no magic. A signature list will never find them;
   the discriminator is the parent archive plus a header field (record count at `0x00`, decoded
   size inside the LZ10 header).

None of this weakens the report's own rule — discovery is not support. It changes what the word
"unidentified" means: for most of these files the family *is* known and only the reader is missing.

## The best next target

**Group 1, the scenario dialogue scripts: 23,555 files and 76% of the unidentified files.**

One reader gives a whole new export family — every localized line of dialogue, with speaker opcode
and the game's markup kept, in the CSV/JSON/UTF-8 shape the text family already uses. Two facts make
it cheap: the header already says where the text starts (word at `0x04`, correct in 22,772 of
23,554 files) and how long it is (word at `0x08`, 23,344 files land within 32 bytes of the file
end), and the text itself needs no decoding beyond the accent escapes.

The one experiment: walk the 16-byte record rows between offset `0x10` and the text offset, and
check that every record's arguments land inside the text block. If they do, the record layer is
solved and the exporter is a loop over 19,472 scenario members plus 4,083 elsewhere.

**Second target, group 2 (1,719 files):** a disassembler for the script container the repo already
documents resolves scene placement, area scripts, minimap placement and map events at once, and it
is the missing link for the 4,510 models the report says have no material record.

## Every remaining group, and the experiment that would settle it

| Group | Experiment |
| --- | --- |
| `.bin` dialogue (5,038 without markup) | parse ten record tables; if opcodes are present and no text follows, they are a scenario chunk's non-text half |
| `.beff` (103) | resolve the offset table: first entry at `0x24`, last entry reaching the file end; then diff the two 580-byte files |
| `.MBK` `.MAP` `.bpos` (8) | decode `C01M0001.MBK` beside `C01M0001.obg` and compare rasters; decompress one `.bpos` and read word 0 |
| `.bact` records | diff two action lists that differ by one action (see group 3) |
| `.stb` blocks | walk the offset table after word 1 and check the last record ends at the file end |
| `.col2` body | match the type-3 body word count against the area's `BMBL` |
| `.nat` layout | apply the documented `0x3c` prefix and `0x20` slices to `mon_btldata.nat` |
| `.ncer` `.nanr` | reverse the tags and parse with the published Nitro section order |
| `.obg` grid | reproduce the tool's 200 × 248 × 719-tile result from the bytes alone |

## How these notes were made

- One read-only pass over `UNPACKED/`, `TEXTURE_2D/`, `TEXTURE_LIBRARY/`, `TEXTURE_EXPORT/`,
  `SYMBOL_LIBRARY_ROM/`, `TEXTURE_METADATA/`, `TEXTURE_CONTEXT/` and `FONT_MASK_LIBRARY/`, with the
  population rule and the family map re-implemented exactly as `CoverageProbe` and
  `DqixResourceCatalog.FamilyOf` define them. The totals reconcile with the report to the file:
  79,695 in the population, 30,993 unidentified, 838,020,105 bytes.
- Parent identification uses `TEXTURE_EXPORT/files.csv` (asset id → `Source`, signature, entry
  count) and `catalog-members-1.tsv` (the game's member names). Both are the tool's own inventories
  and are neither quoted nor copied here.
- LZ10 decoding follows `DqixLzDecompressor.DecompressLz10` field for field; all 1,178 `.col2`,
  754 `.bmdj`, 654 `.dat`, 312 `.cmot` and 279 `.bmmp` files decoded without a single failure.
- No script, note or temporary file was written inside the prepared workspace.

## Files in this folder

| File | Contents |
| --- | --- |
| [`README.md`](README.md) | this index |
| [`groups.csv`](groups.csv) | every group: count, bytes, signature, state, unlock, experiment |
| [`01-scenario-dialogue.md`](01-scenario-dialogue.md) | `.bin` dialogue scripts |
| [`02-script-container.md`](02-script-container.md) | the 16-byte script container and its four roles |
| [`03-battle-action.md`](03-battle-action.md) | `.bact` action lists |
| [`04-event-scene.md`](04-event-scene.md) | `.stb` event staging |
| [`05-collision.md`](05-collision.md) | `.col2` LZ10 collision |
| [`06-motion-and-monster-archives.md`](06-motion-and-monster-archives.md) | `.cmot` and `.mon` NARCs |
| [`07-nitro-cell.md`](07-nitro-cell.md) | `.ncer` and `.nanr` with reversed tags |
| [`08-minimap.md`](08-minimap.md) | `.obg` tiles and `.bmmp` placement |
| [`09-data-tables.md`](09-data-tables.md) | `.nat` record tables |
| [`10-screen-layer-and-effect.md`](10-screen-layer-and-effect.md) | `.lia` layers, `.beff` (unexplained) |
| [`11-npc-and-map-events.md`](11-npc-and-map-events.md) | `.npc`, `.mse`, `.cmed` |
| [`12-not-rom-resources.md`](12-not-rom-resources.md) | tool output and Subversion leftovers |
| [`13-small-containers.md`](13-small-containers.md) | `.nsarc`, `.gp1`, `.sadl`, and the unexplained 8 |

## Related reading in the repository

- `docs/workbench/whole-rom-coverage.md` — the report these notes explain, with its method and its
  own list of open limits.
- `DQIX-SCENE-AREA-RESEARCH.md` — the script container, the area member table and the COL2 role.
- `docs/workbench/research-pilot-audit.md` — `.cchr`, `.cmot` and `.bact` in the game's own loader.
- `docs/workbench/ASSET-COVERAGE-NAT-ITEM-FIELD-JOIN-RESEARCH.md` — the `.nat` arithmetic.
- `docs/workbench/catalog-notes.md` — why a name alone proves nothing.
