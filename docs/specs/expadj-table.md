# expadj

Table id: `data/data/bin/expadj.nat`, one file, **16 bytes**, stored as it lies.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 3 in bits 0-11, text size 0 in bits 12-31 | **proved by the length sum** |
| 0x04 | 4 x 3 | three u32 words | stride proved; all three raw |

`4 + 3 x 4 = 16`, which is the whole file, and the head's text size is 0, so the file has no text
area.

## Bytes

`03000000 10270010 204E000C 00000008` — head 3, then `0x00102710`, `0x0C004E20`, `0x08000000`.

Three words are a thin proof: the sum closes, but with three records and one member, a second
reading of the same 16 bytes is possible. The frame is what is proved; the three words stay raw.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 3 rows for this family.
