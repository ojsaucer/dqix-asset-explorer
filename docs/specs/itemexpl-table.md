# Item explanation table (itemexpl)

Table id: `data/data/prm/itemexpl.gp2!itemexpl_<lang>.nat` (languages de, en, es, fr, it). The same
five members also appear in `data/data/prm/iteminfo_<lang>.gp2` with identical bytes; the reader
reads the `itemexpl.gp2` copy only, so no row is counted twice.

Proved on the retail USA ROM, 2026-12-11, by
`tests/readers/refused/Invoke-DqixRefusedFamilies.ps1` (exit 0).

## Layout

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| 0x00 | 4 | head: record count in bits 0-11; bits 12-31 not read | count proved; high bits raw |
| 0x04 | 8 x count | record: u32 item id, u32 text offset | proved |
| 4 + 8 x count | — | text area | proved |

The item id is the same id the item-name table uses (0x2F8A is the wonder helm in both). The text
offset is relative to the text area. Each text is NUL-terminated UTF-8 with the game's own control
markers left in place (`<,>` is a comma, `<1>` an apostrophe).

## Counts

| Language | Records |
|---|---:|
| en | 1,178 |
| de | 1,178 |
| es | 1,178 |
| fr | 1,178 |
| it | 1,178 |
| total | 5,890 |

The count equals the item-name record count in every language, and every id falls inside the item
id range 0x2F8A-0x5712.

## Checks a reader can repeat

Five rows from the English member, matched against the item-name table:

| Item id | Item name | Description read from the table |
|---:|---|---|
| 12170 | wonder helm | A holy helm that holds off confusion<,> illusion and poison. |
| 12171 | heavenly helm | A godly guard against confusion<,> illusion<,> poison and death. |
| 12180 | raging bull helm | Horned headgear for the wild at heart. |
| 12181 | minotaur helm | Hardcore horned headgear for the real wild card. |
| 12182 | great helm | A hat made of a magical metal that<1>s stouter than steel. |

## Export

`%TEMP%\a03-refused\refused-families.csv` and `.json`, columns
`family, language, item_id, value, extra, text, member, source_path`. Rows with `family=itemexpl`
carry the description in `text` and the text offset in `value`.

## Not proved

The high 20 bits of the head, and whether the text offsets are sorted by anything other than the
writer's own order.
