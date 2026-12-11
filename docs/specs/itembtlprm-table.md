# itembtlprm

Table id: `data/data/prm/itembtlprm.nat`, one file, 62,616 B stored as it lies.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 1,423 in bits 0-11, text size 0 in bits 12-31 | **proved by the length sum** |
| 0x04 | 44 x 1,423 | record, **44 bytes** | stride proved; fields raw |

`4 + 1,423 x 44 = 62,616`, which is the whole file. The head's text size is 0 and the file ends
without a text area, so no string is read from it.

## Counts

1,423 records of 44 bytes, one member.

## What is raw

All 44 bytes of every record. No field is named; the first record is exported as raw hex and the
first two words are kept beside it.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 1,423 rows for this family, none with a text.
