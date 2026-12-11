# tv

Table id: `data/data/bin/tv.nat`, one file, no language members, 52,483 B stored as it lies (no
LZ10 prefix: the first byte is `0x16`).

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 1 of 1 member closes).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 1,302 in bits 0-11, text size 10,815 in bits 12-31 | **proved by the length sum** |
| 0x04 | 32 x 1,302 | record, **32 bytes** | stride proved; fields raw |
| 41,668 | 10,815 | NUL-terminated UTF-8 words | proved |
| 52,483 | | the text area ends exactly on the file end | proved |

`4 + 1,302 x 32 = 41,668`, and `41,668 + 10,815 = 52,483`.

## Counts

1,302 records of 32 bytes, 1,284 strings in the tail, one member.

## Tail

The tail holds short words in several languages, kept as stored: `KZ`, `KAFFIR`, `SA`, `SS`,
`AIDS`, `ALLUMEUSE`. That reads like a word list, but the file name alone does not prove it, so the
family keeps its file name and the rows stay raw.

## Records

The 32-byte record is exported as raw hex with its first two words. Only 28 of the 1,302 records
have a second word that lands on a string start, so most rows carry no text; the rest of the record
is not read as an offset.

## Export

`%TEMP%\a03-stride\stride-records.csv`, 1,302 rows for this family, 28 with a text.
