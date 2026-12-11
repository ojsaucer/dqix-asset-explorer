# Alchemy table

Settled on the USA release (`YDQE`) from the retail ROM only. Every offset below was read from the
bytes; a field is called **proved** only when the game's own text confirms it, and **raw** when the
bytes are carried without a meaning.

## Where it lives

`data/data/bin/recipe.gp2`, a GPC2 container of 58,124 B at ROM offset 78,144,512. It holds five
members, `recipe_de.bin`, `recipe_en.bin`, `recipe_es.bin`, `recipe_fr.bin`, `recipe_it.bin`; the
English one is at container offset 11,720 (ROM 78,156,232), stored 41,392 B.

A GPC member starts with a 4-byte prefix: the low 3 bits are the method (1 = LZ, the same
back-reference form as LZ10), the rest is the decoded length. `recipe_en.bin` has method 1,
decoded length 41,392. The five members have the same stored size; only the English one was read.

## Table

A tagged data table.

| offset | size | meaning |
|---:|---:|---|
| +0x00 | 4 | record count, 471 |
| +0x04 | 4 | string-table offset, 41,392 (= file size: there is no string table) |
| +0x08 | 4 | string-table size, 0 |
| +0x0C | 4 | string count, 0 |
| +0x10 | — | records to the string-table offset |

Record framing, proved by walking to the string-table offset with no remainder:

| offset | size | meaning |
|---:|---:|---|
| +0x00 | 2 | tag |
| +0x02 | 1 | value count |
| +0x03 | ceil(count / 4) | one two-bit type field per value, four to a byte |
| pad | to 4 | the values start on a 4-byte boundary |
| +... | 4 × count | values, `u32` each, little endian |

A `0xFFFF` word with type `0xFF` is filler and is skipped. The stream ends at the string-table
offset. Reading the type area as part of a 4-byte header desynchronises the walk; the walk above
lands exactly on 41,392 from 471 records.

Two record shapes:

| tag | records | values | meaning |
|---|---:|---:|---|
| `0x66` | 1 | 1 | the recipe count, 470 |
| `0x67` | 470 | 20 | one recipe |

## Fields of a `0x67` record

| value | field | status |
|---:|---|---|
| 0 | recipe number | **proved**: 470 distinct, 1 to 471 with 359 the only gap, as the published list states |
| 1 | result item id | **proved**: all 470 join `itemname_en` to a name |
| 2, 3 | ingredient 1 item id, count | **proved**: recipes 1 to 5 match the published recipe list |
| 4, 5 | ingredient 2 item id, count | **proved** the same way; 0 = the slot is unused |
| 6, 7 | ingredient 3 item id, count | **proved** the same way; 0 = the slot is unused |
| 8 | unknown small number | raw |
| 9 | success percent | **proved** by the distribution 448 × 100, 17 × 10, 5 × 20 and the 22 alchemiracle recipes |
| 10, 11, 12, 13 | unknown | raw; 100, 40/50, 300, 999/700 and 0/1 appear here |
| 14 | result item category | raw in this pass (a published note says it matches `itemsort`; not rechecked here) |
| 15 | result item subtype | raw for the same reason |
| 16 | alchemiracle follow-up recipe | INFERRED: 22 rows carry a number, the other 448 carry `0xFFFFFFFF` |
| 17 | fallback recipe | INFERRED, same 22 rows |
| 18 | display rank, by type | raw |
| 19 | display rank, by name | raw |

`0xFFFFFFFF` in values 16 and 17 is the "no recipe" sentinel and is exported as `-1`.

## Item names

The join uses `data/data/prm/itemname.gp2` member `itemname_en.nat` (container offset 26,332,
stored 56,756 B, GPC method 1, decoded 56,756).

| offset | size | meaning |
|---:|---:|---|
| +0x00 | 2 | record count, 1,178 |
| +0x02 | 2 | unknown (2,369 here) |
| +0x04 | 16 × count | records |
| +... | — | NUL-terminated UTF-8 names, offsets count from here |

Record `k` at `4 + 16k`: `u32` singular-name offset, `u32` plural-name offset, `u32` grammar word,
`u32` item id. Record 0 is id `0x2F8A` and its singular name is `wonder helm`; the id band runs
`0x2F8A` (12,170) to `0x5712` (22,290). The name string carries the game's inline control markers,
for example `warrior<1>s sword` where `<1>` is an apostrophe.

## Rows

470 recipes. Exported columns, in this order:

`recipe_number, result_item_id, result_name, ingredient_1_id, ingredient_1_name, ingredient_1_count,
ingredient_2_id, ingredient_2_name, ingredient_2_count, ingredient_3_id, ingredient_3_name,
ingredient_3_count, success_percent, result_category, result_subtype, alchemiracle_recipe,
fallback_recipe, rank_by_type, rank_by_name`

Proof rows (result and ingredients match the published list at
`https://github.com/DQIX/wiki/blob/main/Alchemy-Recipes.md`):

| # | makes | ingredients from the ROM |
|---:|---|---|
| 1 | warrior's sword | 1× soldier's sword + 1× raging ruby + 1× warrior's helm |
| 2 | steel broadsword | 1× iron broadsword + 1× iron ore + 1× lava lump |
| 3 | gigasteel broadsword | 1× steel broadsword + 2× iron ore + 1× Hephaestus' flame |
| 4 | Fizzle foil | 1× rapier + 3× narspicious + 1× mythril ore |
| 5 | aurora blade | 1× cautery sword + 3× brighten rock + 1× holy water |

## Not proved

- Values 8 and 10 to 13, the display ranks 18 and 19.
- Categories 14 and 15 were not rechecked against `itemsort` on this release.
- The five language members were not compared byte for byte.
