# Resource census, 2026-12-11 (read from the ROM itself)

Owner directive 2026-12-11, Agent 03. Tool: `tests/census/Invoke-DqixRomCensus.ps1` with
`tests/census/DqixRomCensus.cs`. Machine-readable result: `census-summary.json` and `census.csv`
beside the run output. These files are not committed; the numbers below are the run's own output.

ROM: `Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`
SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, 268,435,456 bytes,
game code `YDQE`, title `DRAGONQUEST9`. This is the same ROM as the prepared workspace
`a5bbe96f69256d97`.

## Why this census replaces the old counts

The old top line (154,232 files in the workspace, 79,695 in the "ROM population") came from a scan of
the prepared workspace. It mixed three things: the ROM's own files, members the tool had already
extracted out of containers into `TEXTURE_2D/` and `TEXTURE_EXPORT/`, and tool output it could not
separate. This census reads the ROM bytes only. It never reads the prepared workspace.

Two populations are counted:

- **A. ROM filesystem**: every FAT entry, one row per occurrence, named from the FNT or from the
  ARM9/ARM7 overlay tables. 7,516 occurrences, 0 unnamed.
- **B. Archive members**: every member of the NARC and GPC1/GPC2 containers found in A, recursively
  (depth 3). 62,191 occurrences from 5,800 containers, 0 containers refused.

Both layers: **69,707 occurrences, 54,035 unique contents, 15,672 duplicate occurrences hidden,
485,460,022 bytes**. The extractor also writes five non-FAT regions (header, arm9, arm7, y9, y7);
they are reported separately in `Regions` and add 5 files to what a user sees on disk.

## Population A: the ROM filesystem

| | Count |
| --- | --- |
| FAT entries | 7,516 |
| Named from the FNT (data tree) | 7,481 |
| Named from an overlay table | 35 |
| Unnamed | 0 |
| Unique contents (SHA-256 of the file's own bytes) | 6,980 |
| Duplicate occurrences (occurrences minus unique contents) | 536 |
| Bytes | 255,277,289 |
| Unique bytes | 236,512,003 |
| Empty files | 0 |
| Path collisions | 0 |

Families, by occurrence:

| Family | Occurrences | Unique | Bytes |
| --- | --- | --- | --- |
| package | 5,925 | 5,411 | 166,909,035 |
| sprite | 1,300 | 1,281 | 2,898,790 |
| text | 156 | 156 | 2,177,660 |
| event-script | 46 | 46 | 1,392,672 |
| unknown | 41 | 38 | 1,330,696 |
| data-table | 10 | 10 | 245,020 |
| screen-layer | 8 | 8 | 13,854 |
| texture-member | 8 | 8 | 15,748 |
| movie | 6 | 6 | 10,960,996 |
| sound-defines | 4 | 4 | 115,511 |
| audio | 3 | 3 | 69,182,400 |
| cell | 3 | 3 | 1,073 |
| script | 3 | 3 | 32,768 |
| cell-animation | 2 | 2 | 218 |
| battle-action | 1 | 1 | 848 |

179 sprite files start with byte `0x10` and were tried as LZ10 wrappers. They are not containers,
so no member is expected from them; the census makes no claim about the sprite reader.

## Population B: archive members

| | Count |
| --- | --- |
| Containers opened (ROM-level NARC + GPC1/GPC2) | 5,800 |
| Containers refused | 0 |
| Member occurrences | 62,191 |
| Unique contents | 47,076 |
| Duplicate occurrences hidden | 15,115 |
| Bytes (decoded native bytes) | 230,182,733 |
| Members stored compressed in a GPC2 stream | 28,651 |
| Empty members | 0 |
| Members that are themselves containers | 2,164 |

Members by family:

| Family | Occurrences | Unique | Bytes |
| --- | --- | --- | --- |
| text | 23,853 | 15,635 | 47,128,208 |
| animation | 14,846 | 11,335 | 32,265,527 |
| model | 8,785 | 8,714 | 54,502,922 |
| texture-member | 4,473 | 2,736 | 9,309,169 |
| package | 2,164 | 2,032 | 31,951,519 |
| script | 1,721 | 1,331 | 327,010 |
| texture | 1,492 | 1,340 | 28,231,463 |
| collision | 1,178 | 1,178 | 2,749,192 |
| battle-action | 929 | 619 | 1,131,440 |
| event-script | 690 | 685 | 11,755,352 |
| map | 664 | 664 | 194,123 |
| unknown | 516 | 124 | 106,084 |
| data-table | 293 | 279 | 3,698,129 |
| minimap | 268 | 263 | 3,414,816 |
| sprite | 159 | 141 | 3,051,832 |
| effect-table | 102 | 77 | 47,012 |
| screen-layer | 30 | 9 | 66,990 |
| font | 25 | 25 | 104,700 |
| minimap-manifest | 3 | 3 | 147,245 |

## Identified and unidentified

- Identified format, both layers: 69,150 occurrences (99.2%).
- Unidentified: **557 occurrences, 162 unique contents summed per layer** (the same bytes may occur in both layers).
  - ROM layer, 41 occurrences: 35 are ARM9 overlays (code, not a resource format) and 6 are data
    `.bin` files (`mapname.bin`, `fd_me.bin`, `fd_s7.bin` and three more) with no known rule.
  - Member layer, 516 occurrences:
    - 259 `.svn-base` files inside archives: Subversion control files shipped in the game's own
      archives. Not game resources. They inflate the denominator and should be excluded by rule.
    - 251 `.bin` members that hold only **2 unique contents**. They are repeated placeholders, not
      251 unknown formats.
    - 6 members with no extension.

## Capability, both layers

Capability is family-level, taken from the application's own proof ledger
(`DqixCapabilityLedger.CreateDefault`). It is **not** a per-file measurement in this run. The
occurrence counts are this census's.

| Capability | Occurrences | Share |
| --- | --- | --- |
| Original bytes present, raw export | 69,707 | 100% |
| Native reader / structural decode | 65,310 | 93.7% |
| Interpreted preview | 63,859 | 91.6% |
| Converted export | 63,859 | 91.6% |
| No native reader | 4,397 | 6.3% |

The 4,397 with no native reader: script 1,724, battle-action 930, event-script 736, data-table 303,
effect-table 102, screen-layer 38, sound-defines 4, minimap-manifest 3, unknown 557.

Legitimately not convertible: 294 occurrences. 35 ARM9 overlays plus the 5 non-FAT regions are
machine code; 259 `.svn-base` files are not game resources. No file is empty.

## Defects this census proved

1. **127 `.pac` files are mislabelled "package".** The family map calls them packages by extension,
   but their bytes start with the member's own name, for example `bg_rrb_win.bncg`,
   `obj_topmenu.NCER`, `ev_i_star.nsbmd`. They are bare named members, not NARC or GPC containers.
   The structural check refuses all 127, and no archive reader opens them. They are the largest
   single reason a `.pac` shows no members.
2. **The old denominator was not the ROM's.** 79,695 counted tool-extracted copies and could not be
   reproduced from the ROM. The ROM's own population is 69,707 occurrences.
3. **251 repeated `.bin` members** hold 2 contents. A per-file "unidentified" label overstates them
   by 249 occurrences.

## What this run did not measure

- Whether every member is reachable individually in All Files. That needs a GUI run against a
  prepared workspace and was not done in this turn.
- Per-file preview and export success. Only family-level capability is reported.
- Font: 25 member occurrences, all inside one bank. The ledger's font note (pin drift) still applies.

## Reproduce

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/census/Invoke-DqixRomCensus.ps1 `
  -Rom "<USA ROM>.nds" -Out "<empty output folder>" -Members
```

The tool writes `census.csv` (one row per occurrence: layer, path, container, member name, member
index, offset, size, SHA-256, signature, family, structure, note) and `census-summary.json`.
It writes nothing to the ROM and nothing to a prepared workspace.
