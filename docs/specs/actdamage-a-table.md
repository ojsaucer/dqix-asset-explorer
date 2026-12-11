# actdamage_a

Table id: `data/data/prm/actdt_a.gp2!actdamage_a.nat`, one member, **140 bytes** as stored.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 17 in bits 0-11, text size 0 in bits 12-31 | **proved by the length sum** |
| 0x04 | 8 x 17 | record: two u32 words | stride proved; both raw |

`4 + 17 x 8 = 140`, which is the whole member, and the head's text size is 0.

## The first byte is a count, not an LZ flag

The member starts with `0x11`, which is also the LZ11 prefix. It is not compressed: decoding it as
LZ11 fails its back-reference bounds, and the byte is the record count 17 (bits 0-11 of the head).
The proof tool therefore tries the stream first and falls back to the bytes as they stand; the
framing test decides, and it closes on the raw bytes.

## Counts

17 records of 8 bytes, one member, no text area.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 17 rows for this family, none with a text.
