# Items table: what the USA ROM proves

Run on 2026-12-11. Tool: `tests/tables/items/DqixItemsTable.cs`; driver
`tests/tables/items/Invoke-DqixItemsTable.ps1` (exit 0). The driver copies the twelve item
packages out of the ROM into `%TEMP%\a03-tables\items\raw\` by their census offsets and never
writes to the ROM. Outputs: `items.csv`, `items.json`.

## Counts observed

| | |
|---|---:|
| Name records | 1,178 |
| Name table decoded bytes | 56,756 |
| Record size / first record | 16 B / offset 4 |
| String block base | 18,852 |
| Item id range | 0x2F8A to 0x5712 (12,170 to 22,290) |
| itemsort tag-0x67 records | 1,178 |
| itemdt_en slots of 32 B | 3,171 |
| itemdt record stride | 32, proved by two adjacent ids |

## Proofs a reader can check

| Id | Name | Check |
|---|---|---|
| 0x2F8A | wonder helm | first name record; the wiki gives 0x2F8A for record 0 |
| 0x2F8B | heavenly helm | next record, +32 bytes in itemdt |
| 0x55F0 | medicinal herb | the published herb id 0x55F0 |
| 0x55F4 | antidotal herb | next herb |
| (first string) | copper sword | proves the 18,852 string base |

Published sources used for the check only, never copied:
- DQIX wiki, `Items.md` (EU reading, offsets and counts) — https://github.com/DQIX/wiki/blob/main/Items.md
- ID-ordered herb list, `0x55F0` herb — https://ds-cheat.boy.jp/g/dq9.html

## Column list for the master

`items.csv`:
`item_id, name, plural, grammar, raw_0x10, name_offset, plural_offset, record_index, source_path`

Proved: `item_id`, `name`, `plural`, `name_offset`, `plural_offset`, `record_index`, `source_path`.
Raw: `grammar`, `raw_0x10`. A viewer that shows the raw two columns must label them raw.

## Raw, and said to be raw

- `itemsort`: 1,178 records of five u32 values with `0xFFFFFF01` first; its second value does not
  match the `itemname` id space, so no join is claimed.
- `itemdt`: stride and id offset proved; prices read 26,000 / 30,000 with 0 beside them for the two
  helms, which matches unsold alchemy gear, but no price list was checked. All itemdt fields stay raw.
- `itemdt_def.nat`, 15,780 bytes: not parsed.

The item-data join (id to price and to the itemsort values) is the next step, not part of this
delivery.
