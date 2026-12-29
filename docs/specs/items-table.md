# Items table

Settled on the USA ROM (`YDQE`) by `tests/tables/items/Invoke-DqixItemsTable.ps1` and
`tests/tables/items/DqixItemsTable.cs`; updated 2026-12-29 from the verified pass in
`docs/specs/item-recipes-verified-2026-12-29.md` and
`tests/tables/itemsrecipes/Invoke-DqixItemRecipeIndex.ps1`. Every offset below is a USA
measurement, and a field that the USA bytes do not prove is marked raw/Unknown.

## Table ids

| Id | Member | Decoded bytes | Count |
|---|---|---|---:|
| `data/data/prm/itemname.gp2!itemname_en.nat` | English item names | 56,756 | 1,178 records |
| `data/data/prm/itemsort.gp2!itemsort_en.bin` | item id, bag order, alphabetical rank, category, subtype | 33,056 | 1,178 tag-0x67 records (+3 meta) |
| `data/data/prm/itemdt.gp2!itemdt_en.nat` | combined item data | 101,500 | 1,423 records (1,178 named + 245 unnamed) plus stats/gap/extra/names blocks |
| `data/data/prm/itemdt_<c>.gp2!itemdt_<c>_en.nat` | per-category item data | varies | w 268, s 45, b 183, u 85, h 132, a 78, l 101, d 52, t 234 |
| `data/data/prm/itemdt_def.gp2!itemdt_def.nat` | definition table for the 245 unnamed ids | 15,780 | 245 records |

All are GPC2 packages; each member is a compressed stream with a 4-byte prefix (`method` in the low
3 bits, decoded length in the high 29) that the frozen census reader unpacks.

## itemname: proved

| Offset | Size | Field | State |
|---:|---:|---|---|
| 0x00 | 2 | record count, 1,178 | proved (matches record and string counts) |
| 0x02 | 2 | 2,369 (USA English) | raw / Unknown |
| 0x04 | 16 x count | records | proved |
| 0x04 + 16n + 0x00 | 4 | singular name offset | proved |
| +0x04 | 4 | plural name offset | proved; 67 records point to an empty plural string at pool offset 801 (e.g. id 12192 Ragnar's helm) |
| +0x08 | 4 | grammar word (u32; 0x00041041 on the first records) | raw / Unknown |
| +0x0C | 2 | **item id** (u16, high half zero) | proved |
| 4 + 16 x count | — | NUL-terminated UTF-8 string block at 18,852 | proved |

String offsets count from the start of the string block, `4 + 16 x count` (18,852 here). The block
begins `copper sword`, so the base is proved by the first record's name, not only by arithmetic.

## itemsort: item id join proved, other fields partly proved

A tagged data table: 4-byte header (count 1,181), then records of
`tag u16, count u8, type bytes, count x u32` and a 4-byte gap, then a string pool at offset 33,024.

- The 1,181 header records are **3 meta records** (tags `0x65`, `0x64`, `0x66`) plus **1,178
  tag-0x67 records with 5 values**, one per `itemname` id.
- **Value 0 is the item id**: all 1,178 values join `itemname` (1,178/1,178). The earlier statement
  that value 0 was `0xFFFFFF01` on every record is corrected.
- Value 1 is bag order: values 1..1178 except 727 and 728, plus 9998 (mimic stone id 22125) and
  9999 (blarney stone id 22126); meaning Corroborated from Item-Kinds.
- Value 2 is a permutation of 1..1178 and is the alphabetical rank used by recipe field 19
  (470/470 order match); meaning Corroborated.
- Value 3 is category: counts 268, 45, 183, 85, 132, 78, 101, 52, 146, 88; every record's value
  matches its item table category (weapons 0, shields 1, body 2, legwear 3, head 4, gloves 5,
  footwear 6, accessories 7, tools split 8/9).
- Value 4 is subtype: 31 distinct values 0..29 and 31 (30 absent); matches recipe field 15 on
  469/470 rows (the mismatch is recipe 285 leather kilt id 16095: recipe subtype 16, itemsort 17).

Full evidence and the field-by-field classification are in `item-recipes-verified-2026-12-29.md`.

## itemdt: records and blocks

**Per-category records.** Each record is **32 bytes**, and the id is at **record + 4** as a u16:
record base is four bytes before the id. The wonder helm id `0x2F8A` sits at byte 2,020 of the
combined table (record starts at 2,016), and the next record (heavenly helm, `0x2F8B`) starts at
2,048. `itemdt_h_en` shows the same: id at 36, record at 32. The per-category files carry a 32-byte
head, so their first record starts at 32. Per-category layout:

- eight equipment tables: `64N + 100 + L == file length` (N 32-byte records at 32, N 32-byte stats
  entries at 32N, 100-byte gap, L names block);
- tools table: `32N + 100 + L == file length` (no stats table);
- record fields: `+0x00/+0x02` actions (252 = none), `+0x04` id, `+0x06` sell price word,
  `+0x08` buy price or code (`0xFFFF` x2, `0xFFFE` x2+1, `0xFFFD` x2-1, `0xFFFC` x10, literal value,
  `0` = no shop buy price), `+0x0A` zero, `+0x10` next record's name offset, `+0x15` bits 1–3
  rarity (Corroborated); other bytes Unknown. See `item-prices.md` and
  `item-recipes-verified-2026-12-29.md`.

**Combined table `itemdt_en.nat` (101,500 bytes; 1,423 records).** The record count is the head u16
at `+0x00` low 12 bits: **1,423**, not 3,171 raw 32-byte slots. The blocks are:

| Range in decoded member | Size | Content |
|---|---:|---|
| 0..31 | 32 | head |
| 32..45,567 | 1,423 x 32 = 45,536 | 1,423 records at `32 + 32i`; ids 994..22,290; **1,178 named** (first 12 bytes identical to per-category records) + **245 unnamed** |
| 45,536..75,743 | 944 x 32 = 30,208 | 944 equipment stats entries (8 categories concatenated); begins at `32 x 1,423`, overlapping the last record's 32 bytes; weapon entries 1..267 duplicate `itemdt_w` |
| 75,744..75,843 | 100 | gap, Unknown |
| 75,844..83,683 | 245 x 32 = 7,840 | extra 245 x 32 block, Unknown (not item ids) |
| 83,684..101,499 | 17,816 | names block (`+0x08` L = 17,816), 1,178 NUL-terminated names |

Each named record has only the first 12 bytes (actions, id, sell, buy, +0x0A) identical to its
per-category record; bytes 12..31 differ on 911 named records (mostly the next-name offset, plus
other metadata). The 245 unnamed ids are 994, 1000, 1042.., 8001, 8010, 8042.., ..., 14,794; they
have no `itemname` rows and are not reachable by name.

**`itemdt_def.nat` (15,780 bytes).** Head count 245; layout `64 x 245 + 100 = 15,780` (names length
0); 245 records at 32 + 32i. Its ids are exactly the 245 unnamed combined ids; all 245 records
differ from the combined records, mainly the u16 at record `+0x0C` (id 994: 159 here vs 1,103 in
combined). Purpose and header fields are Unknown.

## Exported columns (items.csv, items.json)

`item_id, name, plural, grammar, raw_0x10, name_offset, plural_offset, record_index, source_path`

Only `item_id`, `name`, `plural`, `name_offset`, `plural_offset`, `record_index` and `source_path`
are proved; `grammar` and `raw_0x10` are exported as raw. The CSV/JSON exporter is unchanged; the
newer decoded index is `data/items-recipes/item-recipes-index.json`, verified by
`tests/tables/itemsrecipes/Invoke-DqixItemRecipeIndex.ps1`.

## Proofs on the retail ROM

| Id | Name | How it is checked |
|---|---|---|
| 0x2F8A | wonder helm | record 0 of the name table; the DQIX wiki also gives 0x2F8A for record 0 |
| 0x2F8B | heavenly helm | record 1; the next 16-byte record |
| 0x55F0 | medicinal herb | matches the published item id 0x55F0 for the herb in ID-ordered lists |
| 0x55F4 | antidotal herb | the next herb in the same block |
| (string 0) | copper sword | first string of the block at 18,852, which proves the string base |
| item 20004 | copper sword record | w record 44 at 1,440: id 20004, sell 15, code `0xFFFC`, buy 150 |

## What is not proved

- The 0x02 count field and the grammar word (`+0x08` u32) in itemname.
- `itemsort` meta records, bag/alphabetical meaning (Corroborated only), subtype labels.
- Item record `+0x0A` meaning, `+0x0C..+0x0F`, and metadata bytes except the next-name offset and
  rarity; the last record's metadata tail; combined metadata-tail differences.
- The combined 100-byte gap, the extra 245 x 32 block, and the purpose of the 245 unnamed ids /
  `itemdt_def.nat`.
- Equipment stats words 0–2, word 3 top bits, word 4 bits 12–15, word 5 bits 20–29, and the
  100-byte gap; see `equipment-table.md`.
- The five-language itemname count rule: the correction below still applies.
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
