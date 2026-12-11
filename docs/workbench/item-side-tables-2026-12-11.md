# itemplace2 and itemdrop2, typed export, 2026-12-11

The two item tables whose framing was proved but whose values were not. The export writes the item
id and the raw value as separate columns, and names nothing that the bytes do not show.

```
powershell -File tests/export/tables/Invoke-DqixItemSideExport.ps1 -RomPath <rom> -Out %TEMP%\a03-itemside
```

Tool `tests/export/tables/DqixItemSideExport.cs`, exit 0. Outputs `%TEMP%\a03-itemside\`:
`item-side-tables.csv`, `item-side-tables.json`, `item-side-summary.json`. The ROM is opened
read-only.

## Columns

`family, language, record, item_id, raw_value, raw_id_word, member, source_path`

- `item_id` = low 16 bits of the record's id word.
- `raw_value` = the record's first u32, **named raw** because its meaning is not proved (a place, a
  count and a slot all fit).
- `raw_id_word` = the whole second u32, kept so the high 16 bits stay inspectable.

## Numbers

| Family | Members | Records per member | Rows | Record area | Tail (raw) |
|---|---:|---:|---:|---:|---:|
| itemplace2 | 4 | 747 | 2,988 | 5,980 B | 11,586 B |
| itemdrop2 | 4 | 263 | 1,052 | 2,108 B | 7,520 B |
| total | 8 | | **4,040** | | |

The four readable members of each family are byte-identical: **2 distinct member SHA-256 values**
over the 8 members, one per family.

## The check that keeps every item id in range

The item-name id column of the same language is read first (`tests/readers/refused/DqixItemIds.cs`).
Its smallest and largest id give the range: **12,170 to 22,290** (0x2F8A to 0x5712), 1,178 ids in
each of the five languages. Every exported item id must sit inside that range **and** be present in
that column for its own language; one miss fails the run with exit 1.

Result: **4,040 of 4,040 in range, 4,040 of 4,040 in their own language column, 0 failures.**

Five rows a reader can repeat (German member): itemplace2 record 0 is item 12,170 (the wonder helm)
with `raw_value` 2,998; record 1 is 12,171 with 879; itemdrop2 record 0 is 12,180 with 2,812.

## The English container

`iteminfo_en.gp2` holds both members, with census SHA-256 values identical to the German ones
(`e37cd8c3…` for itemplace2, `ffda6cef…` for itemdrop2), but its GPC2 container uses a decode method
(3) that the frozen member reader does not decode, so the exporter reports it as refused instead of
reading it. No value is copied from one language to another: the four rows sets above are what was
read, and the English copy is covered by the identical bytes rather than by a duplicate row.

## What stays raw

`raw_value`, the high 16 bits of `raw_id_word`, the 11,586 B and 7,520 B tails, and the high 20 bits
of each head. No field is given a name.
