# strstd

Table id: `data/data/bin/strstd.gp2!strstd_<lang>.nat` (de, en, es, fr, it). Five GPC2 members.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; 5 of 5 members close).

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 81 in bits 0-11, text size in bits 12-31 | **proved by the length sum** |
| 0x04 | 8 x 81 | record: two u32 words | stride proved; first word raw |
| 652 | text size | NUL-terminated UTF-8 names | proved |

`4 + 81 x 8 = 652`, and `652 + textSize = length` in all five members.

## Counts

| Member | Length | Count | Stride | Text size | Strings |
|---|---:|---:|---:|---:|---:|
| strstd_en.nat | 2,877 | 81 | 8 | 2,225 | 80 |
| strstd_de.nat | 3,138 | 81 | 8 | 2,486 | 80 |
| strstd_es.nat | 3,062 | 81 | 8 | 2,410 | 80 |
| strstd_fr.nat | 3,501 | 81 | 8 | 2,849 | 80 |
| strstd_it.nat | 3,307 | 81 | 8 | 2,655 | 80 |

## Records and tail

The English tail starts `Nine`, `War`, `Pri`, `Mag`, `Mar`, `Thi`, `Vol`. The second word of every
record lands on a string start: **81 of 81 in all five languages**, at `652 + word`. The English
first records read `(0, 0)`, `(1, 5)`, `(2, 9)`, `(3, 13)`, `(4, 17)`, `(5, 21)`: a small integer
beside an offset that steps by 4.

The second word is therefore exported as a text offset for the rows that land on a start; the first
word stays raw and is not named (it is not a text offset and the bytes do not say what it counts).

## Export

`%TEMP%\a03-stride\stride-records.csv`, 405 rows for this family, of which 405 carry a text
(`text_at_offset`).
