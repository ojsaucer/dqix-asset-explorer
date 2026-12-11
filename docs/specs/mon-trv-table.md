# mon_trv1 and mon_trv2

Table ids: `data/data/prm/mon_trv1.gp2!mon_trv1_<lang>.nat` and
`data/data/prm/mon_trv2.gp2!mon_trv2_<lang>.nat` (de, en, es, fr, it). Ten members, each a GPC2
member decoded by the frozen census reader. The two families are kept separate here because they
hold different text, but they share one framing.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0). The test closes on the member length in all ten members.

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11, text size in bits 12-31 | **proved by the length sum** |
| 0x04 | 8 x count | record: two u32 words | stride proved; both words raw |
| 4 + 8 x count | text size | NUL-terminated UTF-8 descriptions | proved (the area ends exactly at the member end) |

The test is `4 + 8 x count + textSize == member length`, and the text area must be NUL-terminated
strings that end on the last byte.

## Counts

| Member | Length | Count | Text size | 4 + 8 x count | Closes |
|---|---:|---:|---:|---:|---|
| mon_trv1_en.nat | 38,608 | 345 | 35,844 | 2,764 | yes |
| mon_trv1_de.nat | 40,987 | 345 | 38,223 | 2,764 | yes |
| mon_trv1_es.nat | 38,192 | 345 | 35,428 | 2,764 | yes |
| mon_trv1_fr.nat | 41,784 | 345 | 39,020 | 2,764 | yes |
| mon_trv1_it.nat | 40,437 | 345 | 37,673 | 2,764 | yes |
| mon_trv2_en.nat | 39,202 | 345 | 36,438 | 2,764 | yes |
| mon_trv2_de.nat | 40,403 | 345 | 37,639 | 2,764 | yes |
| mon_trv2_es.nat | 40,191 | 345 | 37,427 | 2,764 | yes |
| mon_trv2_fr.nat | 42,281 | 345 | 39,517 | 2,764 | yes |
| mon_trv2_it.nat | 40,405 | 345 | 37,641 | 2,764 | yes |

345 records per member, 3,450 records in total.

## What the tail holds, and how far the offset is proved

The tail holds real monster descriptions in the member's language. The English `mon_trv1` tail starts
`Common monsters that are found all over the world. Their simple yet lovable form attracts many
admirers.`; the English `mon_trv2` tail starts `They<1>re unimpressive alone<,> but if a few of them
focus the force of friendship<,> they can make a miraculous metamorphosis.` Each member holds 307
strings.

The second u32 of a record behaves like a text offset: **3,430 of the 3,450** records have a second
word that lands on a NUL-terminated string start at `recordEnd + word`. The other **20** (2 per
member) point inside a text. The offset is therefore a measurement, not a proved field: a row
carries text only when the word lands on a start, and the 20 rows that do not keep their text empty.

The first u32 is raw. Its first two English records both read `(0, 35372)`, the next reads `(1, 0)`,
so a plain id column is not proved. Nothing is named.

## Export

`tests/readers/refused/DqixStrideProof.cs`, driver `Invoke-DqixStrideProof.ps1`, output
`%TEMP%\a03-stride\stride-records.csv` (columns `family, language, record, raw_hex, word0, word1,
text_at_offset`). 6,855 rows over the four families, of which 3,430 carry a text.

## Not proved

The meaning of either u32 word, the record order, and the 20 offsets that point inside a text.
