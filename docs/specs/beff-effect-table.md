# BEFF effect table: evidence, not a proved layout

Status: **not proved.** This page records what the 102 retail `.beff` members do show, so Agent
01's reader can be checked against it, and so nobody invents a field name. It is not a format
claim.

## Where the files are

`data/data/effect/` and `data/data/bin/btarc.nsarc`: each `.beff` is a member of a `.chr` NARC
(for example `data/data/effect/b006010.chr!b006010.beff`, 448 B). Every one of the 102 members
resolves from the ROM and matches the census SHA-256 (102 of 102).

## What the bytes show on the retail USA ROM

| Fact | Value |
|---|---|
| Members | 102 |
| Size range | 416 to 580 bytes |
| Length divisible by 4 | 102 of 102 |
| Most common size | 456 B (79 members) |
| First 32 bytes | byte-identical in all 102 members |
| Words 0 to 7 (u32 LE) | 36, 52, 100, 108, 132, 136, 144, 156 |
| Variants in words 8 to 11 | 3 across the 102 members |
| Body positions holding the value 1 (from +0x20) | 2,667 |
| Those followed by a finite float | 2,667 (every one) |
| Those positions per file | 25 to 29 |

The body therefore contains a repeated one-key value block: a u32 `1` immediately followed by an
f32 value, and this never breaks in 2,667 occurrences. Float constants seen include 1.0, 0.5,
0.1 and 0.01. Which parameter each block sets is **not** known.

## Why no layout is claimed

1. No public source documents BEFF. Checked: `ojsaucer/DQIX-3DS` `docs/re/ASSET_FORMATS.md` (no
   BEFF section), `DQIX/dqix-decomp` `src/Graphics/AtmosphericEffect.cpp` (it loads map `.mse`
   archives with `.cmed` and `.bmed` members, not `.beff`), and `DQIX/dqix-script-disasm`
   (tagged scripts). No description of the emitter fields was found.
2. The 32-byte prefix is identical in files whose sizes differ by 164 bytes, so it cannot be a
   table of offsets into this file. It reads as a fixed prologue of eight words.
3. A count-plus-fixed-record framing does not fit: only 4 of 102 members satisfy any
   (header size, record size, count) combination, and those fits disagree with each other.
4. The block boundaries between the one-key runs are not established, so a record table would be
   a guess.

Naming those eight words, or the one-key block, would invent fields. They stay unnamed.

## Questions for the Agent 01 BEFF reader

1. Does the reader use the eight u32 words at 0x00 to 0x1C as fixed values (36, 52, 100, 108,
   132, 136, 144, 156), or as something else?
2. What are the three variants in words 8 to 11 (0x20 to 0x2C)?
3. How does the reader bound the body when the one-key blocks (u32 1 plus f32) are the only
   pattern that never breaks?
4. Where does the body start: 0x20, 0x24, or 0xCC? The bytes do not decide it alone.

## Checking a reader against this

`tests/readers/effects/Invoke-DqixEffectTables.ps1` re-reads all 102 members from the ROM, checks
the census SHA-256, dumps each member to `%TEMP%\a03-effects\raw\`, and writes
`effect-tables.csv` with the invariants above. A reader that disagrees with any of them is wrong
on the retail bytes; a reader that agrees still has to name its fields from the game code.
