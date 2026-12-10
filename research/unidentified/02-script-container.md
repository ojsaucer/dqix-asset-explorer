# Group 2 — The scene script container (`.bmdj`, `.dat`, `.bmed`, `.bmmp`)

**Count:** 1,719 files, 358,216 bytes.

| Extension | Files | First four bytes | What the payload is |
| --- | ---: | --- | --- |
| `.bmdj` | 754 | `0x10xxxxxx` (LZ10) in all 754 | script, first opcode `0x71` in 745 |
| `.dat` | 670 | `0x10xxxxxx` (LZ10) in 654, raw in 16 | script, first opcode `0x66` in 649 |
| `.bmmp` | 283 | `0x10xxxxxx` (LZ10) in 279 | script, first opcode `0x69` in all 279 |
| `.bmed` | 12 | `0x0F000000` / `0x0E000000` (raw) | script, first opcode `0x66` in 11 |

**State:** explained. The container is already documented in this repo; the coverage report counts
these files as unidentified only because none of the four extensions is in the family map.

## Where they sit

| Extension | Parent | Note |
| --- | --- | --- |
| `.bmdj` | `data/map/*.amdj` (NARC) | resource declaration and placement scripts, one per model group |
| `.dat` | `data/map/*.ambl` (NARC) | area scripts; the smallest are 41 stored bytes → 48 decoded bytes |
| `.bmmp` | `data/pack_lv5/minimap.gp2` (GPC2) | minimap resource and placement scripts |
| `.bmed` | `data/map/*.mse` (NARC), beside `.cmed` | map event scripts |

Names are the game's own: `B01M0500.bmdj`, `C01.bmmp`, `F20M00E1.bmed`.

## What the parent says about the member

The parents are NARC containers (`BTAF`/`BTNF` tables) or the GPC2 minimap package. Their tables
give the member name and the index; the name carries the map or area id and the extension. Nothing
in the parent declares the payload type, so the only type evidence is the payload itself.

## Evidence

1. **The first four bytes are LZ10.** Type byte `0x10` plus a 24-bit decoded size. `DqixLzDecompressor`,
   `Export-KnownCompressed.ps1` and `DQIX-SCENE-AREA-RESEARCH.md` all name this exact scheme; the
   same doc records `B01M0500.nsbmd` starting `10 0c 52 00` and decoding to `BMD0`.
2. **The payload is the script container** documented in `DQIX-SCENE-AREA-RESEARCH.md` §3: a
   16-byte header, then `u16 opcode`, `u8 argument count`, packed two-bit argument types, and
   4-byte-aligned arguments with a string table. The doc also says the 0x71 opcode "occurs in 745
   scripts" — my own pass over the 754 `.bmdj` payloads found `0x71` first in exactly 745 and
   `0x6a` in the other 9. That independent agreement is the proof that the reader above is the
   right one.
3. **`B01M0500.bmdj` decodes to 944 bytes beginning `17 00 00 00 30 03 00 00 75 00 00 00 09 00 00 00`,
   then the opcode rows `71 00 01 02` with a float argument `1.2` followed by `6a 00 01 01`** —
   the resource-key and resource-list opcodes from the doc's table.
4. **`.bmmp` names minimap resources.** `C01.bmmp` decodes to opcode rows starting `69`, `64`,
   `6a`, `65`, `66`, and its string block holds `minimapbg2`, `C01M0001`, `C01M03`. Those are map
   ids from the same archive that holds the `.obg` tiles (group 8).
5. **`.bmed` names its model and its copy mode.** `F20M00E1.bmed` decodes to opcode rows and the
   strings `F20M00E1.chr` and `copy`.

## What it is, and what it is not

**It is** one container format used by several roles: scene placement (`.bmdj`), area script
(`.dat`), minimap placement (`.bmmp`), map event (`.bmed`). The container is proven; the role
differs by opcode use and by parent.

**It is not** a model (`BMD0`), a texture bank (`BTX0`) or a package (`NARC`/`GPC`). The LZ10
wrapper is the same one the model family already uses, which is why the report's signature column
shows `0x10xxxxxx` for both — the signature alone cannot tell a compressed model from a compressed
script. The payload can.

## What a reader gains

A disassembler for one format unlocks four artefact kinds at once: which models and textures a map
area instantiates (`.bmdj`, 754), the area's scripted behaviour (`.dat`, 670), where each minimap
resource is placed (`.bmmp`, 283) and what happens in a map event (`.bmed`, 12). It also explains
the 4,510 models the report lists as having no material record: the material and texture-bank
choice is declared in these scripts, not in the model.

## The one experiment that settles it

Run the documented opcode table over all 1,719 decoded payloads and print every opcode the table
does not handle, with its argument types. `0x71` (745 scripts) is already known to be missing from
the table. If the unhandled set is small and stable, the scripts are readable today; if it is
large, the opcode table needs the ARM9 handler table re-read first.
