# mon_moddata

Table id: `data/data/prm/mon_moddata.nat`, one file, 28,036 B stored as it lies.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 438 in bits 0-11, text size 0 in bits 12-31 | **proved by the length sum** |
| 0x04 | 64 x 438 | record, **64 bytes** | stride proved; fields raw |

`4 + 438 x 64 = 28,036`, which is the whole file. The head's text size is 0 and the file has no text
area.

## Counts

438 records of 64 bytes, one member.

The record count 438 equals the monster table's entry count (`docs/specs/monsters-table.md`). That
is an observation, not a proved join: nothing in the bytes says the rows are in monster order, so no
monster is attached to a row.

## What is raw

All 64 bytes of every record. The first record reads `01000800 02000700 0A000700 00001000 7D7D7D7D
7D7D7D7D 64646464 64...`; every field stays raw.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 438 rows for this family, none with a text.
