# actdt_a

Table id: `data/data/prm/actdt_a.gp2!actdt_a_<lang>.nat` (de, en, es, fr, it). Five members, each a
GPC2 member decoded by the frozen census reader.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0). The test closes on the member length in all five languages.

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11, text size in bits 12-31 | **proved by the length sum** |
| 0x04 | 60 x count | record, **60 bytes each** | stride proved; fields raw |
| 4 + 60 x count | text size | NUL-terminated UTF-8 names | proved (the area ends exactly at the member end) |

The test is `4 + 60 x count + textSize == member length` in every member, and the text area must be
NUL-terminated strings that end on the last byte of the member.

## Counts

| Member | Length | Count | Text size | 4 + 60 x count | Closes |
|---|---:|---:|---:|---:|---|
| actdt_a_en.nat | 5,097 | 63 | 1,313 | 3,784 | yes |
| actdt_a_de.nat | 5,182 | 63 | 1,398 | 3,784 | yes |
| actdt_a_es.nat | 5,359 | 63 | 1,575 | 3,784 | yes |
| actdt_a_fr.nat | 5,411 | 63 | 1,627 | 3,784 | yes |
| actdt_a_it.nat | 5,145 | 63 | 1,361 | 3,784 | yes |

63 records per language, 315 records in total.

## What the tail holds

Real game names, one per line, in the member's language: English starts `Heal`, `Midheal`,
`Moreheal`, `Fullheal`, `Multiheal`, `Squelch`; German starts `Heilung`, `Mittelheilung`,
`Mehrheilung`; French starts `Premiers secours`, `Soins partiels`, `Soins avanc<'e>s`. The English
tail holds 92 strings, German 86, Spanish 89, French 92, Italian 96, which is more strings than
records. The binding from a record to a name is therefore **not** proved, and no row is given a name.

## Records

Every record is exported as raw hex (columns `raw_hex`, `word0`, `word1` in
`%TEMP%\a03-stride\stride-records.csv`). The first record of the English member, as fifteen u32
words, reads `00000000 1E20C3F9 020E0408 0B000B00 01A40001 00004026 40200200 E7032800 2EB86001
167CF001 00001009 91000000 00000000 05000000 00000002`. No field is named: none of the fifteen
words has game-code evidence yet.

## Not proved

Every field inside the 60 bytes, the binding from a record to a tail name, and the meaning of the
high 20 bits of the head apart from the text size (which the sum proves).

## Export

`tests/readers/refused/DqixStrideProof.cs`, driver `Invoke-DqixStrideProof.ps1`, output
`%TEMP%\a03-stride\stride-records.csv` (columns `family, language, record, raw_hex, word0, word1,
text_at_offset`; `text_at_offset` is empty for this family) and `stride-proof-summary.json`.
