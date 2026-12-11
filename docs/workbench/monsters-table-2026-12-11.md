# Monsters table pass

Run on 2026-12-11 against the retail USA ROM, read-only. Tool `tests/tables/monsters/DqixMonstersTable.cs`,
driver `tests/tables/monsters/Invoke-DqixMonstersTable.ps1`, exit 0. Outputs in `%TEMP%\a03-tables\monsters\`.
The full layout is in `docs/specs/monsters-table.md`.

## Numbers actually observed

| | |
|---|---:|
| `mon_data_en.nat` records | 438 |
| `mon_btldata.nat` records | 438 |
| `mon_list_en.nat` records | 345 |
| Rows joined by monster number | 438 |
| Rows with no battle data | 0 |
| Distinct internal numbers | 438 |
| Distinct bestiary numbers (`kind`) | 308 (0..307, all values used) |
| Rows with `kind` 0 | 9 |
| Rows that share a `kind` with another row | 130 extra rows over 57 kinds |
| CSV / JSON rows | 438 / 438 |
| Family values seen | 0:31, 1:52, 2:25, 3:15, 4:18, 5:11, 6:43, 7:9, 8:24, 9:34, 10:25, 11:18, 12:22, 13:111 |

Length checks that prove the strides: `4 + 438 x 28 + 8,784 = 21,052` (mon_data), `4 + 438 x 132 =
57,820` (mon_btldata), `4 + 345 x 32 + 5,445 = 16,489` (mon_list).

## What is proved, and how

- Record counts and strides: the file length equals the head count times the stride plus the string
  block in all three files, with no remainder.
- Join: all 438 `mon_data` records find a `mon_btldata` record with the same number.
- `kind` is the bestiary number: slime 1, she-slime 14, metal slime 46, drackyma 54, beakon 70,
  blastoad 180. Each matches a published bestiary number and its published EXP, gold, HP, MP, ATK,
  DEF and AGI (see the spec's proof table).
- Drop ids and steps: slime 22000/22087 at steps 1/2 = medicinal herb 1/8 and slimedrop 1/16; metal
  slime 22001/22045 at steps 4/6 = strong medicine 1/64 and seed of life 1/256.
- Names and codes: the English member is chosen by the GPC2 name CRC, and the names are English
  (`slime`, `she-slime`, `metal slime`, `drackyma`, `beakon`, `blastoad`).

## What stays raw

- Family enum names (the numbers 0..13 are proved, the names are not from this table), radius, height,
  battle size, the action picker and mask at +0x10, +0x14, +0x24, +0x27, +0x28, +0x68, +0x82, and the
  6 action numbers at +0x18 (inferred by the published layout, not proved here). They are not exported.
- Element order inside `resistances_21`: the 22 bytes are exported as bytes; which element each index
  is was not proved from this table, only stated by the published wiki.
- `mon_list` +0x0E and +0x10..+0x1F.
- The 9 rows with `kind` 0 and the 130 variant rows: they are data, not errors, but the game's reason
  for each variant was not proved.

## Column list for the master (viewer)

`monster_number, name, code, level, family, metal, kind, radius_1024, height_fx32, battle_size_4096,
hp, mp, attack, defence, agility, experience, gold, drop_1, drop_2, drop_chance_step_1,
drop_chance_step_2, resistances_21`

Sort by `kind` to get bestiary order; `monster_number` is the file order. Rows with the same `kind`
are variants and must not be collapsed without showing the variant count.

## Limits

- The published layout comes from a European-release reading (DQIX wiki). It held on the USA bytes for
  every field exported here, but the doc says "not established" for fields this pass also did not prove;
  those stay raw.
- The application's own monster preview was not run; this is a table reader and exporter.
- No ROM or prepared-workspace write; the three source files were copied to `%TEMP%` from the census
  offsets (227386368/57820, 227444224/59036, 227503616/45232) before reading.
