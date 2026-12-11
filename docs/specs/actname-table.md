# actname

Table id: `data/data/prm/actname.nat`, one file, 9,557 B stored as it lies (no LZ10 prefix).

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 682 in bits 0-11, text size 4,097 in bits 12-31 | **proved by the length sum** |
| 0x04 | 8 x 682 | record: two u32 words | stride proved; first word raw |
| 5,460 | 4,097 | NUL-terminated UTF-8 names | proved |
| 9,557 | | the text area ends exactly on the file end | proved |

`4 + 682 x 8 = 5,460`, and `5,460 + 4,097 = 9,557`.

## Counts

682 records of 8 bytes, 337 strings in the tail, one member.

## Records

The second word lands on a string start for **380 of 682** records; those rows carry the text at
`5,460 + word`. The other 302 do not land, so their text stays empty rather than guessed. The first
word is raw; the first records read `(0, 0)`, `(1, 57)`, `(2, 0)`, `(3, 1)`, `(4, 2)`, `(5, 1)`.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 682 rows for this family, 380 with a text.
