# itemplace2

Table id: `data/data/prm/iteminfo_<lang>.gp2!itemplace2.nat` (de, en, es, fr, it). 17,566 B stored
per member, decoded by the reader's GPC2 path.

Proved on the retail USA ROM, 2026-12-11, by
`tests/readers/refused/Invoke-DqixRefusedFamilies.ps1` (exit 0).

## Layout

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11 | count proved; high bits raw |
| 0x04 | 8 x count | record: u32 value, u32 id word | proved |
| end of records | — | 11,586 B tail | raw |

The id word's low 16 bits are an **item id**: all 747 records land inside 0x2F8A-0x5712. Bit 16 is
set on 589 of the 747 and clear on the other 158; the other high bits are zero. The field is
exported as `item_id = word & 0xFFFF` and `extra = word >> 16`, so nothing is named that the bytes
do not show.

The first record is item 0x2F8A (wonder helm) with value 2,998 and `extra = 1`; the second is
0x2F8B (heavenly helm) with value 879. What the value counts is **not proved**: several readings fit
(a place, a count, a slot), and no public source describes this member. It stays `value`.

## Counts

747 records in each of four language members (de, es, fr, it; the English package has no
itemplace2 member), 2,988 rows, 23,904 B per member.

## Checks

- 747 of 747 ids in the item range, every language.
- Five rows: wonder helm 12170, heavenly helm 12171, raging bull helm 12180, minotaur helm 12181,
  great helm 12182: each with a value, and each id resolves to that name in the item table.
- The tail holds no ASCII text, so it is not part of this record grid.

## Export

Rows with `family=itemplace2` in `%TEMP%\a03-refused\refused-families.csv` and `.json`.

## Not proved

The meaning of `value`, the `extra` bit, the high head bits, the 11,586 B tail.
## Update, later on 2026-12-11: typed export and the English container

The values are now exported on their own, with the item id and the raw value as separate columns:
`tests/export/tables/DqixItemSideExport.cs` (exit 0), output
`%TEMP%\a03-itemside\item-side-tables.csv`, columns `family, language, record, item_id, raw_value,
raw_id_word, member, source_path`. See `docs/workbench/item-side-tables-2026-12-11.md`.

The in-range check is not a fixed range: the item-name id column of the same language is read first
(1,178 ids, 12,170 to 22,290), and every exported item id must sit inside it and be present in it.
**747 of 747 pass in each of the four readable members** (2,988 rows, 0 failures).

Correcting one line above: **the English package does hold `itemplace2`**, and its census SHA-256
(`e37cd8c3…`) is identical to the German one. It is not read because `iteminfo_en.gp2` uses a GPC2
decode method (3) that the frozen member reader does not decode, so the exporter reports the
container as refused. No row is copied between languages.
## Third pass, later on 2026-12-11: the English member is read

The English container was refused because one of its members (`itm_mob_en.nat`) uses GPC2 method 3
(Huffman). The method is now proved (`docs/specs/gpc-method-3.md`) and the reader decodes it through
the product reader `DqixGpcVerifier.Decode`. `tests/export/tables/Invoke-DqixItemSideExport.ps1`
now writes **747 English rows** as well: 5,050 rows in total, all in range and in their own language
column, 0 failures.

The English `itemplace2` bytes are identical to the German ones (SHA-256 `e37cd8c3…`), and the 747
English rows match the 747 German rows on `item_id`, `raw_value` and `raw_id_word`: **0
disagreements**.
