# MBK map blocks

Format note for map blocks. Status: **unmeasured.** No `.mbk` file and no member starting with `MBK`
exists in the prepared workspace. This file records what a map actually is and what is still missing.

## 1. What a map is here

`data\data\map` holds area pairs, not blocks:

| File | Content |
| --- | --- |
| `B01M05.ambl` | NARC: shared texture banks (`.nsbtx`), `.bmbl` group script |
| `B01M05.amdj` | NARC: `.bmdj` placement script plus the `.nsbmd`/`.nsbta` models it names |

A block in the game's own terms is a collision or terrain record. The workspace holds those inside the
area archives and the map data that the app already reads for symbols and scenes; it does not hold a
standalone `MBK` file.

## 2. Measured anchor

`B01M05.amdj`, 17,308 bytes, SHA-256
`5a5c50691728b2eaa1d1af3c038b7f79059e2ac6e1957a948fac44334126d8bf`, with 12 members
(`B01M0500.bmdj`, 10 `.nsbmd`, 2 `.nsbta`). Its script rules are in `bmdj.md`.

## 3. What would prove it

A block record with a grid, a width and a height, and a per-cell value that matches the collision a
player meets on screen. A NARC member whose stamp is `MBK` would be the first place to look; none was
found.

## 4. Unproved

- Whether a block format exists under another name (`MBK` may be a tool label, not a stamp).
- The unit of one block cell.

## For the port

Read maps as areas: an `ambl` plus an `amdj` pair, with the BMDJ placement script. Do not write a block
reader against a name that no file carries. The app reads area archives for scenes and symbols; it has
no block grid.
