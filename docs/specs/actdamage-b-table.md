# actdamage_b

Table id: `data/data/prm/actdt_b.gp2!actdamage_b.nat`, one member, **860 bytes** as stored.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 107 in bits 0-11, text size 0 in bits 12-31 | **proved by the length sum** |
| 0x04 | 8 x 107 | record: two u32 words | stride proved; both raw |

`4 + 107 x 8 = 860`, which is the whole member, and the head's text size is 0.

The family is kept apart from `actdamage_a` (`docs/specs/actdamage-a-table.md`) because it is a
different member in a different package with a different count; only the frame is the same.

## Counts

107 records of 8 bytes, one member, no text area.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 107 rows for this family, none with a text.
