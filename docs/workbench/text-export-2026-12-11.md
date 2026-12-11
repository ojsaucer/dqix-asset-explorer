# Text export, 2026-12-11

One export writes every string the two proved framings already read, so a user can open the game's
text without a viewer. Run on the retail ROM, exit 0.

```
powershell -File tests/export/text/Invoke-DqixTextExport.ps1 -RomPath <rom> -Out %TEMP%\a03-textexport
```

Tool: `tests/export/text/DqixTextExport.cs`. It reuses the verified container resolver
(`tests/perfile/DqixPerFilePass.cs`, `Resolve`) and the two framings in
`tests/readers/datatables/DqixDataTables.cs` (`Tagged`); it adds no third framing. The ROM is
opened read-only and nothing is written outside the output folder.

Outputs in `%TEMP%\a03-textexport\`: `texts.csv`, `texts.json`, `texts-summary.json`.

## Files

| | |
|---|---:|
| `data-table` occurrences walked | 303 |
| Files read (a framing closed the whole byte range) | **167** |
| Files refused | 136 |
| of the 136: item and monster files already specced (itemname, itemdt*, mon_data, mon_list, mon_btldata) | 67 |
| of the 136: families with no proved layout (itemexpl 10, skl_art, item_tmn, enchab, mon_trv1/2, itemplace2, itemdrop2, actdt_a/b, actname, itembtlprm, strstd, ...) | 69 |

## Strings

| | |
|---|---:|
| Rows in `texts.csv` | **10,643** |
| Rows in `texts.json` | **10,643** (checked with `ConvertFrom-Json`) |
| UTF-8 text bytes | 475,401 |
| Longest single text | 1,176 bytes |
| Distinct texts | 9,014 |
| Rows that repeat a text already present | 1,629 |

The repeats are real: `DUMMY` appears 49 times across `strbtl` and `actmsg` in five languages,
`Mahatma` 10 times across `ttlname0` and `ttlname1`, and an empty string 46 times (an empty title is
a real value). No row is merged.

## Per family and language

| Family | Rows | de | en | es | fr | it | (no language) |
|---|---:|---:|---:|---:|---:|---:|---:|
| actmsg | 2,950 | 590 | 590 | 590 | 590 | 590 | |
| ttlname1 | 2,215 | 443 | 443 | 443 | 443 | 443 | |
| ttlname0 | 2,215 | 443 | 443 | 443 | 443 | 443 | |
| itm_mob | 1,530 | 306 | 306 | 306 | 306 | 306 | |
| actexp | 1,165 | 233 | 233 | 233 | 233 | 233 | |
| article | 326 | 67 | 37 | 38 | 63 | 121 | |
| bstr | 125 | 25 | 25 | 25 | 25 | 25 | |
| strbtl | 80 | 16 | 16 | 16 | 16 | 16 | |
| `data/data/bin/res` (resource names) | 23 | | | | | | 23 |
| `data/data/prm/item_fn_div.nat` | 9 | | | | | | 9 |
| qtutomsg | 5 | 1 | 1 | 1 | 1 | 1 | |
| **total** | **10,643** | 2,124 | 2,094 | 2,095 | 2,120 | 2,178 | 32 |

`article` is the one uneven family: the Italian copy holds 121 entries, English 37. The count is
the file's own entry count, not a fixed 326 divided by five, and nothing is padded.

## Verification

The tool re-reads a spread sample straight from the cached member bytes and compares the exported
text with the bytes at the recorded offset: **61 rows checked, 61 matched**. `Import-Csv` and
`ConvertFrom-Json` both return 10,643 rows, so the CSV and the JSON agree.

Spot checks a reader can repeat: `ttlname0` Italian id 3 = `Eroe supremo`; `bstr` English 503 starts
`//Zoma// <LEADER>!<PAGE>//Zoma// Why do you struggle to live?`.

## Columns, for the master

`text_id, text, language, family, file, member, source_path, offset, bytes`

- `text_id` is the game's own key: the bstr number at +0x04, or the bank entry's id.
- `offset` is the text's byte offset inside the member (the bstr text is at 12; a bank text is
  `text base + entry offset`).
- `bytes` is the UTF-8 byte length of the text as stored.
- `language` comes from the member name suffix (`en`, `fr`, `de`, `it`, `es`); it is blank when the
  name has none, and no language is guessed.
- Strings are kept exactly as stored: `<PAGE>`, `<LEADER>`, `<1>`, `<ALL_RECOVER=1,1,999>`,
  `//Name//` and the literal backslash-n control are not cleaned, translated or unescaped.

## What is not exported, and why

- The 74 families with no proved layout. Their strings are not readable yet, so they are absent
  rather than guessed.
- The unindexed leading text in `qtutomsg` (recorded as unindexed in `docs/specs/string-bank.md`).
- Any translation: the five language copies are exported side by side, each as stored.
- No UI was viewed. This is a file export only.
## Second pass, later the same day: the two item text tables are in

`itemexpl` and `item_tmn` were refused by the two framings above, so the exporter now also carries
the two item framings (same columns, same exact-string rule). Run again on the retail ROM, exit 0.

| | |
|---|---:|
| `data-table` occurrences walked | 303 |
| Files read | **177** (167 with the old framings, 10 with the item framings) |
| Files refused | 126 |
| Rows in `texts.csv` | **16,888** |
| UTF-8 text bytes | 837,215 |

| Family | Rows |
|---|---:|
| the ten families of the first pass | 10,643 |
| `itemexpl` | **5,890** (1,178 in each of five languages) |
| `item_tmn` | **355** text rows (71 names in each of five members) |

### How the rows are keyed

- `itemexpl`: `text_id` is the **item id** the record carries (the join key), `text` the description,
  `language` from the member name.
- `item_tmn`: `text_id` is `tail:<n>`, the name's position in the tail, because the record-to-name
  order is not proved. The member holds **70 records but 71 names**, so no name is claimed by a
  record.

### Checks

- **Join to the item ids, by count:** every `itemexpl` row's `text_id` was looked up in the
  item-name id column of the same language (`tests/readers/refused/DqixItemIds.cs`, 1,178 ids per
  language). **5,890 of 5,890 rows joined**, 1,178 in each language. The `item_tmn` records carry
  **350 of 350** ids inside that column.
- **Re-read from the ROM bytes:** each of the 10 item members was sliced from the ROM again by its
  census span, decoded again, and every row compared byte for byte. **6,245 of 6,245 rows matched**
  over 10 members.
- The spread sample of the older rows still runs: 39 rows checked, 39 matched (the step is larger
  now that the file holds more rows).

### Item-name count, corrected

`docs/specs/items-table.md` gives the u16 at `+0x00` as the record count. That is true for the
English member (1,178) only: German, French and Italian read **50,330**, Spanish **17,562**. The id
column at `+0x0C` still walks **1,178** ids in every language before the ids leave the item range,
and every tail holds at least one name per id, so the id column is used and the head word is not.
The correction is appended to `docs/specs/items-table.md`.
## Re-run on the v4 census (2026-12-11, second cycle)

Same tool and ROM, census `%TEMP%\a03-census-v4\census.csv`. Exit 0. The 303 text-bearing
occurrences were walked again; the earlier note's numbers were for the first pass and the
item framings were added after it.

| Measure | Value |
|---|---:|
| Text-bearing occurrences walked | 303 |
| Files read (a framing closed the byte range) | 177 |
| Files refused, each with a cause | 126 |
| Rows in `texts.csv` | 16,888 |
| Rows in `texts.json` | 16,888 |
| Distinct texts | 15,187 |
| Rows that repeat a text | 1,701 |
| Text bytes | 837,215 |
| Longest text | 1,176 bytes |
| Rows with a native `<...>` marker | 2,017 |
| Rows with a raw control byte | 0 |
| CSV size | 2,950,842 bytes |
| JSON size | 4,919,143 bytes |
| Verification checks | 39 of 39 matched |
| Item rows re-read from the ROM | 6,245 of 6,245 |
| Item explanation joins | 5,890 of 5,890 |

Languages: en 3,343; fr 3,369; de 3,373; es 3,344; it 3,427; no language 32.

Rows exported against rows found: **16,888 strings from the 177 files whose framing closed**.
The 126 refused files are counted, not exported; their causes are in the summary and are
the two framing rules' own messages (no id/offset table and no bstr head, shorter than a
string-table header, or bytes after the bstr text).

Every row keeps `source_path`, `member`, `offset` and `bytes`, so a string navigates to its
resource. The CSV and JSON are complete and searchable as plain text. The encoding is the
stored bytes presented as UTF-8 CSV/JSON; a `language` column comes from the member name
or the file path, and the control markers stay as written (`<1>`, `<...>`), not expanded.
