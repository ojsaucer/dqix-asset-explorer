# Resource census, 2026-12-11 (read from the ROM itself)

Owner directive 2026-12-11, Agent 03. Tool: `tests/census/Invoke-DqixRomCensus.ps1` with
`tests/census/DqixRomCensus.cs`. Run output: `census-summary.json` and `census.csv` (one row per
occurrence). These files are not committed; every number below is the run's own output.

ROM: `Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`,
SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, 268,435,456 bytes,
game code `YDQE`. Same ROM as the prepared workspace `a5bbe96f69256d97`. Nothing was read from a
prepared workspace and nothing was written to the ROM.

## Why this replaces the older counts

The 2026-12-10 page counted 154,232 workspace files, then a "ROM population" of 79,695. That
population held the ROM's own files **and** members the tool had already extracted into
`TEXTURE_2D/` and `TEXTURE_EXPORT/`. This census reads the ROM bytes only. It counts two layers:

- **A. ROM filesystem**: every FAT entry, named from the FNT or the overlay tables.
- **B. Archive members**: every member of the NARC, GPC1/GPC2 and PAC containers found in A,
  recursively to depth 3.

## Top line

| | Count |
| --- | --- |
| Occurrences, both layers | **70,211** |
| ROM filesystem (A) | 7,516 |
| Archive members (B) | 62,695 |
| Unique contents (SHA-256 of the resource's own bytes) | **54,463** |
| Duplicate occurrences hidden (occurrences minus unique) | 15,748 |
| Bytes | 487,482,319 |
| Empty resources | 0 |
| Containers opened | 5,924 |
| Containers refused | 10 |
| Unidentified format | 557 |

Population A: 7,481 FNT-named files, 35 overlays, 0 unnamed, 6,980 unique contents, 536 duplicate
occurrences, 255,277,289 bytes. Population B: 62,695 members, 47,526 unique, 15,169 duplicate
occurrences, 232,205,030 bytes; 28,651 stored compressed inside a GPC2 stream; 2,164 members are
themselves containers.

The extractor also writes five non-FAT regions (header, arm9, arm7, y9, y7). They are listed
separately and add 5 files to what a user sees on disk.

## Families, by occurrence (both layers)

Unique per family is the count inside that family; the same bytes can occur in two families, so the
family uniques add to more than the 54,463 union.

| Family | Occurrences | Unique | Bytes | Native reader | Preview | Converted export |
| --- | --- | --- | --- | --- | --- | --- |
| text | 24,009 | 15,791 | 49,305,868 | yes | yes | yes |
| animation | 14,846 | 11,335 | 32,265,527 | yes | yes | yes |
| model | 8,787 | 8,716 | 54,507,250 | yes | yes | yes |
| package | 8,089 | 7,443 | 198,860,554 | yes | yes | yes |
| texture-member | 4,865 | 3,086 | 11,286,607 | yes | yes | yes |
| script | 1,724 | 1,334 | 359,778 | no | no | no |
| sprite | 1,526 | 1,486 | 5,992,160 | yes | yes | yes |
| texture | 1,492 | 1,340 | 28,231,463 | yes | yes | yes |
| collision | 1,178 | 1,178 | 2,749,192 | yes | no | no |
| battle-action | 930 | 620 | 1,132,288 | no | no | no |
| event-script | 736 | 731 | 13,148,024 | no | no | no |
| map | 664 | 664 | 194,123 | yes | yes | yes |
| unknown | 557 | 162 | 1,436,780 | no | no | no |
| data-table | 303 | 289 | 3,943,149 | no | no | no |
| minimap | 268 | 263 | 3,414,816 | yes | no | no |
| effect-table | 102 | 77 | 47,012 | no | no | no |
| screen-layer | 38 | 17 | 80,844 | no | no | no |
| cell | 33 | 33 | 12,359 | yes | no | no |
| font | 25 | 25 | 104,700 | yes | yes | yes |
| cell-animation | 23 | 14 | 3,673 | yes | no | no |
| movie | 6 | 6 | 10,960,996 | yes | yes | yes |
| sound-defines | 4 | 4 | 115,511 | no | no | no |
| audio | 3 | 3 | 69,182,400 | yes | yes | yes |
| minimap-manifest | 3 | 3 | 147,245 | no | no | no |

Cell grew from 3 to 33 and cell-animation from 2 to 23 when PAC members were read.

## Two denominators, always printed

| Capability | All occurrences | Without 284 version-control leftovers and 35 overlays |
| --- | --- | --- |
| Denominator | 70,211 | 69,892 |
| Original bytes, raw export | 70,211 (100%) | 69,892 (100%) |
| Native reader | 65,814 (93.7%) | 65,795 (94.1%) |
| Preview | 64,312 (91.6%) | 64,293 (92.0%) |
| Converted export | 64,312 (91.6%) | 64,293 (92.0%) |
| No native reader | 4,397 (6.3%) | 4,097 (5.9%) |

The excluded set: 284 files inside `.svn` directories (all tagged "not a game resource:
version-control leftover" in the CSV and kept in the population) and 35 ARM9 overlays. The 259
`.svn-base` count from the first run became 278 plus 6 other `.svn` files when PAC members were
added. Nothing is deleted or hidden.

Capability is per occurrence, but the reader/preview/export flag still comes from the family's
proven path in `DqixCapabilityLedger`. A true per-file proof needs the readers run on every
occurrence and has not been done. What is per file today: family, structure result, size and hash.

## The 4,397 occurrences with no native reader

| Family | Occurrences | Unique | What each needs |
| --- | --- | --- | --- |
| script | 1,724 | 1,334 | A reader. The LZ10 wrapper is checked; the container opcode table is documented but not implemented. Format spec first, then a decoder that lists references. |
| battle-action | 930 | 620 | A reader and research. The record layer is not decoded; script framing fails on 0 of 930. |
| event-script | 736 | 731 | Research. The `SB2\0` header is known; the block layout fails the offset-table test. |
| data-table | 303 | 289 | Research, per table family. No single record layout; external `runtime/*.c` references apply (next task). |
| effect-table | 102 | 77 | Research. `0x24` is a table size, not a table start. |
| screen-layer | 38 | 17 | Research. The `LI5\0` header is known; the body is not decoded. |
| sound-defines | 4 | 4 | A reader. Plain `#define` text; a small parser and a text view are enough. |
| minimap-manifest | 3 | 3 | Research. The `.MBK`/`.MAP` coding is not found. |
| unknown | 557 | 162 | Rules, not a reader, for 319 of them (see below). |

Unknown breakdown: 284 version-control leftovers, 251 `.bin` members that hold 2 unique contents
(repeated placeholders), 16 other `.bin`, 6 with no extension.

## Refused structures: 1,141 occurrences

| Family | Occurrences | Reason |
| --- | --- | --- |
| animation | 478 | Declared size differs from the bytes present (member padding or wrapper). |
| package | 351 | Includes the 10 refused `.pac` files, packed `.gp1`, and GPC2 containers the reader refuses. |
| script | 311 | Not LZ10, or the payload is shorter than the 16-byte script header. |
| sound-defines | 1 | No `#def` header. |

## What this run corrected from the 2026-12-11 first report

1. **`.pac` is a real container, not a mislabelled bare member.** It is the named-entry chain the
   application reads with `DqixGraphics.ReadPac`; spec in `docs/specs/pac-named-entry-chain.md`.
   127 `.pac` files exist. 147 `.pac` containers were opened in total (some are GPC packs and some
   sit inside other archives) and give 725 member occurrences; 10 `.pac` files are refused with
   their own reason ("PAC filename lacks a NUL terminator" on `data/data/effect/ev*.pac`).
2. **The family rule is right; the reader and the structural check are what fail.** The browser
   reports every `.pac` as "refused: no NARC or GPC1/GPC2 magic", so the archive panel offers no
   member list although a PAC reader exists.
3. **`ReadPac` refuses valid files that have zero padding after the terminator.** `bg_btl3.pac` ends
   with 1,392 zero bytes after its 80-byte terminator and is refused by the current rule.

## Reconciliation with the 2026-12-10 coverage page

| Old figure | Today | Explanation |
| --- | --- | --- |
| 154,232 workspace files | n/a | Workspace total, not a resource count. |
| 79,695 "ROM population" | 70,211 occurrences | Old population included already-extracted members under `TEXTURE_2D`/`TEXTURE_EXPORT` and library copies; this count is ROM-only. |
| 63,051 unique contents | 54,463 | Same cause: tool-extracted copies of the same bytes were counted as extra contents. |
| 48,702 "fully supported" | 64,312 preview, 64,312 export | The old bucket graded a family from a probe sample. This count grades every occurrence by its family's proven path and its own structure result. Not the same test; the old number cannot be compared as if it were. |
| 30,993 "unidentified" | 557 | The old label came from extension and name only. Reading the first bytes resolves text tables, PAC members and texture members; 319 of the 557 are code or version-control leftovers. |

## Limits of this run

- Per-file preview and export were not run. Capability is per occurrence but family-derived.
- All Files member reachability was not tested; no GUI run was made.
- Font: 25 occurrences; the ledger's font pin note still applies.
- The 6 other `.svn` files (entries, format, all-wcprops) are counted as version-control leftovers
  by path.

## Reproduce

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/census/Invoke-DqixRomCensus.ps1 `
  -Rom "<USA ROM>.nds" -Out "<empty output folder>" -Members
```

CSV columns: layer, path, container, member_name, member_index, offset, size, sha256, signature,
family, structure, note.
