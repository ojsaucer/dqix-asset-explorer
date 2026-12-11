# actdt_b

Table id: `data/data/prm/actdt_b.gp2!actdt_b_<lang>.nat` (de, en, es, fr, it). Five members, each a
GPC2 member decoded by the frozen census reader.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0). The test closes on the member length in all five languages.

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11, text size in bits 12-31 | **proved by the length sum** |
| 0x04 | 60 x count | record, **60 bytes each** | stride proved; fields raw |
| 4 + 60 x count | text size | NUL-terminated UTF-8 names | proved (the area ends exactly at the member end) |

Same framing as `actdt_a` (`docs/specs/actdt-a-table.md`), a different record count and a different
tail.

## Counts

| Member | Length | Count | Text size | 4 + 60 x count | Closes |
|---|---:|---:|---:|---:|---|
| actdt_b_en.nat | 41,053 | 618 | 3,969 | 37,084 | yes |
| actdt_b_de.nat | 41,667 | 618 | 4,583 | 37,084 | yes |
| actdt_b_es.nat | 42,029 | 618 | 4,945 | 37,084 | yes |
| actdt_b_fr.nat | 41,770 | 618 | 4,686 | 37,084 | yes |
| actdt_b_it.nat | 44,509 | 618 | 7,425 | 37,084 | yes |

618 records per language, 3,090 records in total.

## What the tail holds

Real game names in the member's language: English starts `Attack`, `Defend`, `Frizz`, `Frizzle`,
`Kafrizz`, `Crack`; German starts `Angriff`, `Abwehr`, `Fauch`, `Zischel`; French starts `Attaque`,
`D<'e>fense`, `Flamme`. The English tail holds 318 strings, German 317, Spanish 316, French 315,
Italian 505, which is fewer strings than records. No record is given a name.

## Records

Every record is exported as raw hex with its first two u32 words. The first 48 bytes of the first
English record read `00000000 01000000 0019000A 00000100 F83BFF01 0000805C 20000240 00000000
01042000 05107000 0824C008 9B000008`. The fields stay raw: no game-code evidence names them yet.

## Not proved

Every field inside the 60 bytes, the binding from a record to a tail name, and the tail ordering.
The tail holds fewer strings than records, so one name per record is ruled out by the count alone.

## Export

Same tool and output as `actdt_a`: `%TEMP%\a03-stride\stride-records.csv` and
`stride-proof-summary.json`.
