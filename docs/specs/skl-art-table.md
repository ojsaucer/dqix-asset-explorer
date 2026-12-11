# skl_art

Table id: `data/data/prm/skl_art.gp2!skl_art_<lang>.nat` (de, en, es, fr, it). Five GPC2 members.

Proved on the retail USA ROM, 2026-12-11, by `tests/readers/refused/Invoke-DqixStrideProof.ps1`
(exit 0; `skl_art` 5 of 5 members close). The standard head rule holds here:
count in bits 0-11, text size in bits 12-31.

## Layout

| Offset | Size | Meaning | State |
|---:|---:|---|---|
| 0x00 | 4 | head: 154 in bits 0-11, text size in bits 12-31 | **proved by the length sum** |
| 0x04 | 16 x 154 | record, **16 bytes** | stride proved; fields raw |
| 2,468 | text size | NUL-terminated UTF-8 names | proved |
| end | | the text area ends exactly on the member end | proved |

`4 + 154 x 16 = 2,468`, and `2,468 + textSize = length` in all five members.

## Counts

| Member | Length | Count | Stride | Text size | End | Strings |
|---|---:|---:|---:|---:|---:|---:|
| skl_art_en.nat | 4,397 | 154 | 16 | 1,929 | 2,468 | 151 |
| skl_art_de.nat | 4,539 | 154 | 16 | 2,071 | 2,468 | 151 |
| skl_art_es.nat | 4,694 | 154 | 16 | 2,226 | 2,468 | 151 |
| skl_art_fr.nat | 4,587 | 154 | 16 | 2,119 | 2,468 | 150 |
| skl_art_it.nat | 6,337 | 154 | 16 | 3,869 | 2,468 | 263 |

## Records and tail

The tail holds art names in the member's language: Spanish starts `Dragoestocada`,
`Estocada met<'a>lica`, `Estocada prodigiosa`; German holds `Gigaschlitzer`. A Spanish record reads
`00000000 0E000000 00000001 3F000000`, the next `0F000000 0E000000 00000001 40000000`.

No field inside the 16 bytes is named. The second word behaves like a text offset only in Italian
(154 of 154 land on a string start); in the other four members none do (0 of 154), so the field is
not an offset and is exported raw.

## Export

`%TEMP%\a03-stride\stride-records.csv` (columns `family, language, record, raw_hex, word0, word1,
text_at_offset`; 770 rows for this family) and `stride-proof-summary.json`.
