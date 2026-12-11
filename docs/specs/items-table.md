# Items table

Settled on the USA ROM (`YDQE`) by `tests/tables/items/Invoke-DqixItemsTable.ps1` and
`tests/tables/items/DqixItemsTable.cs`. The published layout this was tested against was read on
the EU release (`YDQP`) from the DQIX wiki, so every offset below is a USA measurement, and a field
that the USA bytes do not prove is marked raw.

## Table ids

| Id | Member | Decoded bytes | Count |
|---|---|---|---:|
| `data/data/prm/itemname.gp2!itemname_en.nat` | English item names | 56,756 | 1,178 records |
| `data/data/prm/itemsort.gp2!itemsort_en.bin` | bag order, alphabetical rank, category | 33,056 | 1,178 records |
| `data/data/prm/itemdt_en.nat` (in `itemdt.gp2`) | combined item data | 101,500 | 3,171 slots of 32 bytes |
| `data/data/prm/itemdt_<c>.gp2!itemdt_<c>_en.nat` | per-category item data | varies | head 32 B |
| `data/data/prm/itemdt_def.gp2!itemdt_def.nat` | language-free table | 15,780 | raw |

All are GPC2 packages; each member is a compressed stream with a 4-byte prefix (`method` in the low
3 bits, decoded length in the high 29) that the frozen census reader unpacks.

## itemname: proved

| Offset | Size | Field | State |
|---:|---:|---|---|
| 0x00 | 2 | record count, 1,178 | proved (matches record and string counts) |
| 0x02 | 2 | 2,369 (USA English) | raw |
| 0x04 | 16 x count | records | proved |
| 0x04 + 16n + 0x00 | 4 | singular name offset | proved |
| +0x04 | 4 | plural name offset | proved |
| +0x08 | 2 | grammar word (0x1041 on the first records) | raw |
| +0x0A | 2 | 4 on the first records | raw |
| +0x0C | 2 | **item id** | proved |
| 4 + 16 x count | — | NUL-terminated string block | proved |

String offsets count from the start of the string block, `4 + 16 x count` (18,852 here). The block
begins `copper sword`, so the base is proved by the first record's name, not only by arithmetic.

## itemsort: counted, values raw

A tagged data table: 4-byte header, then records of `tag u16, count u8, type u8, count x u32` and a
4-byte gap. There are exactly **1,178 tag-0x67 records with 5 values**, one per name record. Value
0 is `0xFFFFFF01` on every record read, value 1 starts at 20,004 and does **not** match the
`itemname` id space, values 2 and 3 count up differently per record, and value 4 is 0 on the
weapons read. No meaning is claimed for any of the five values.

## itemdt: stride proved, fields raw

Records are **32 bytes**, and the id is at **record + 4** as a u16: the wonder helm id `0x2F8A`
sits at 2,020, so its record starts at 2,016, which is 0 mod 32, and the next record (heavenly
helm, `0x2F8B`) starts at 2,048. `itemdt_h_en` shows the same: id at 36, record at 32. The
per-category files carry a 32-byte head, so their first record starts at 32.

Read fields of the wonder helm record (2,016): `FC 00 FC 00` (two u16 values 252), id `8A 2F`,
`90 65` (26,000), `00 00` (0), `65 02` (613), `97 23` (9,111), then a u32 at +0x10. The heavenly
helm record reads 30,000 at the same offset and 0 after it. These two numbers look like a sell
price with no shop price, which fits alchemy-only gear, but no price list was checked against them:
**every itemdt field is raw in this pass.** The record count of 3,171 is the slot count of the
101,500-byte member at 32 bytes, not a proved live-item count.

## Exported columns (items.csv, items.json)

`item_id, name, plural, grammar, raw_0x10, name_offset, plural_offset, record_index, source_path`

Only `item_id`, `name`, `plural`, `name_offset`, `plural_offset`, `record_index` and `source_path`
are proved. `grammar` and `raw_0x10` are exported because they are stable per record, and they are
named as raw.

## Proofs on the retail ROM

| Id | Name | How it is checked |
|---|---|---|
| 0x2F8A | wonder helm | record 0 of the name table; the DQIX wiki also gives 0x2F8A for record 0 |
| 0x2F8B | heavenly helm | record 1; the next 16-byte record |
| 0x55F0 | medicinal herb | matches the published item id 0x55F0 for the herb in ID-ordered lists |
| 0x55F4 | antidotal herb | the next herb in the same block |
| (string 0) | copper sword | first string of the block at 18,852, which proves the string base |

## What is not proved

- The 0x02 count field, the grammar word and `raw_0x10`.
- Every `itemsort` value and every `itemdt` field other than the 32-byte stride and the id offset.
- `itemdt_def.nat`: 15,780 bytes whose layout is not read here.
- The per-category live record counts (the head count field was not located).
## Correction, later on 2026-12-11: the count at +0x00 is proved for English only

`tests/readers/refused/DqixItemIds.cs` read all five `itemname_<lang>.nat` members. The u16 at
`+0x00` is the record count in the English member (1,178), but **not** in the others: German, French
and Italian read **50,330** there, Spanish **17,562**. The table above still holds for
`itemname_en.nat`; do not use `+0x00` as the count for the other four.

What still holds in every language: the id u16 at `+0x0C` walks **1,178** ids from the proved record
area before it leaves the item id range 0x2F8A-0x5712, and every tail holds at least one name per id
(2,246 names for English, 2,325 French, 2,086 German, 2,027 Spanish, 1,958 Italian: a singular and a
plural name per record, plus the extra names the tail holds). The five id columns are identical as
sets.

Used by `tests/export/text/DqixTextExport.cs` (the itemexpl join) and
`tests/export/tables/DqixItemSideExport.cs` (the item id range check).
