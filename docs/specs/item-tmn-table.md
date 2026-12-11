# item_tmn

Table id: `data/data/prm/item_tmn.gp2!item_tmn_<lang>.nat` (de, en, es, fr, it). English member
2,170 B decoded.

Proved on the retail USA ROM, 2026-12-11, by
`tests/readers/refused/Invoke-DqixRefusedFamilies.ps1` (exit 0).

## Layout

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11 (70); bits 12-31 = 0x416 = 1,046 = the trailing text size | both parts proved |
| 0x04 | 16 x count | record: u32 value, u32 constant 0x0E, u32 packed word (0x041041 or 0x041042), u32 item id | item id proved; rest raw |
| 4 + 16 x count | 1,046 B | 70 NUL-terminated item names | 70 names proved; row order not proved |

The item id at record +0x0C is inside the item range for 70 of 70 records. The packed word's low 16
bits are 0x1041 (4,161) on most records, which is the same value the item-name table stores as its
grammar word, but that is the only link found and it is not used as a name.

## The name tail does not align with the records

The tail holds 70 real names (`miracle sword`, `dragontail whip`, `fire claws`, `pro<1>s axe`).
They are **not** in record order: record 0's item id 12188 is the hallowed helm in the item-name
table, while the first tail name is the miracle sword. The tail is therefore exported as text per
row only where the reader has no better claim, and the spec does not assert that row `n`'s name is
name `n`. A later pass must find the ordering rule.

## Counts

70 records per language, 350 rows over 5 members.

## Checks

- 70 of 70 item ids in range in every language.
- Five names in the tail resolve to real items in the item-name table.
- Head text size 1,046 equals the member length minus the head and the record area exactly.

## Export

Rows with `family=item_tmn` in `%TEMP%\a03-refused\refused-families.csv` and `.json`; `text` holds
the tail name at the row's position, marked as unaligned in this spec.

## Not proved

The `value` field, the constant 0x0E, the packed word, and the tail ordering.
