# itemdrop2

Table id: `data/data/prm/iteminfo_<lang>.gp2!itemdrop2.nat` (de, en, es, fr, it). 9,628 B stored
per member.

Proved on the retail USA ROM, 2026-12-11, by
`tests/readers/refused/Invoke-DqixRefusedFamilies.ps1` (exit 0).

## Layout

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11 | count proved; high bits raw |
| 0x04 | 8 x count | record: u32 value, u32 id word | proved |
| end of records | — | 7,520 B tail | raw |

Same framing as `itemplace2`, and it passes the same checks: the low 16 bits of the id word are an
item id (263 of 263 in range), bit 16 is set on 182 and clear on 81, the other high bits are zero.

## Counts

263 records per language, 1,052 rows over four distinct containers, 8,416 B of records.

## Checks

- 263 of 263 ids in the item range, every language.
- First record item 0x2F94 (horned hat), value 2,812, `extra = 1`; then 0x2F97, 0x2F98, 0x2F9F.
- The tail holds no ASCII text.

## Export

Rows with `family=itemdrop2` in `%TEMP%\a03-refused\refused-families.csv` and `.json`.

## Not proved

The meaning of `value` (a drop source, a rate, a monster reference - none is proved), the `extra`
bit, the high head bits, the 7,520 B tail.
## Update, later on 2026-12-11: typed export and the English container

Exported on its own, with the item id and the raw value as separate columns:
`tests/export/tables/DqixItemSideExport.cs` (exit 0), output
`%TEMP%\a03-itemside\item-side-tables.csv`, columns `family, language, record, item_id, raw_value,
raw_id_word, member, source_path`. See `docs/workbench/item-side-tables-2026-12-11.md`.

In-range check: every item id must sit inside the item-name id column of the same language and be
present in it (1,178 ids, 12,170 to 22,290). **263 of 263 pass in each of the four readable members**
(1,052 rows, 0 failures).

The English package does hold `itemdrop2` with a census SHA-256 (`ffda6cef…`) identical to the
German one; it is not read because `iteminfo_en.gp2` uses a GPC2 decode method (3) that the frozen
member reader does not decode. The four readable members are byte-identical: 1 distinct member SHA
per family over the four members.
