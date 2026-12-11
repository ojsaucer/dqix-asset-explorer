# Alchemy and quests: 470 recipes and 203 quest rows proved on the USA ROM

Run on 2026-12-11 against the retail ROM, read-only. Tool:
`tests/tables/alchemy/DqixAlchemyQuestTable.cs`, driver
`tests/tables/alchemy/Invoke-DqixAlchemyQuestTable.ps1`, exit 0. Outputs in
`%TEMP%\a03-tables\alchemy\`.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/tables/alchemy/Invoke-DqixAlchemyQuestTable.ps1 `
  -Rom "<rom.nds>" -Out "$env:TEMP\a03-tables\alchemy"
```

## Table ids and ROM offsets

| Table | Id | ROM offset | Stored | Decoded |
|---|---|---:|---:|---:|
| Alchemy recipes | `data/data/bin/recipe.gp2` member `recipe_en.bin` | 78,144,512 + 11,720 | 41,392 | 41,392 |
| Item names (join) | `data/data/prm/itemname.gp2` member `itemname_en.nat` | 227,119,616 + 26,332 | 56,756 | 56,756 |
| Quest messages | `data/data/scenario/questmsg.gp2` member `questmsg_en.bin` | 202,147,328 + 54,064 | 129,920 | 129,920 |
| Quest number map | `data/data/scenario/questidtbl.bin` | 202,144,768 | 2,512 | raw |
| Quest givers | `data/data/scenario/questorder3.bin` | 202,418,176 | 10,656 | raw |
| Quest cancels | `data/data/scenario/questcancel.bin` | 202,140,160 | 4,352 | raw |

All three GPC2 members are method 1 behind a 4-byte prefix. The prefix reading is proved by the
decoded length landing on the record walk's end: 41,392 for the recipes, 56,756 for the names,
129,920 for the quest messages.

## Counts

| Table | Rows | What the bytes say |
|---|---:|---|
| Alchemy | **470** | header count 471 = 1 count record (tag `0x66`, value 470) + 470 recipes (tag `0x67`, 20 values) |
| Item names | **1,178** | ids 0x2F8A to 0x5712, one name record each; every recipe result joined |
| Quest messages | **203** | 185 rows number 0 to 184, 18 rows number 255 (placeholder); 196 carry a name |
| Recipe numbers | 470 distinct | 1 to 471, **359 the only gap**, as the published list says |
| Success values | 448 × 100%, 17 × 10%, 5 × 20% | the 22 non-100 rows are the alchemiracle recipes |
| Alchemiracle / fallback | 22 each | `0xFFFFFFFF` elsewhere, exported as `-1` |
| Ingredients | 139 rows use two or fewer, 4 use one | empty slots are a suffix |

## Layouts, one line each

- **Tagged table**: `u32` count, `u32` string-table offset, `u32` string size, `u32` string count,
  then records. Record: `u16` tag, `u8` value count, `ceil(count/4)` two-bit type bytes, pad to a
  4-byte boundary, `u32` values. `0xFFFF`/`0xFF` words are filler. Reading a fixed 4-byte header
  desynchronises the stream; the padded form lands exactly on the string table on both files
  (471 records to 41,392, 206 to 12,224).
- **Recipe record** (tag `0x67`, 20 values): 0 number, 1 result id, 2/3 ingredient 1 id/count,
  4/5 ingredient 2, 6/7 ingredient 3, 8 raw, 9 success percent, 10 to 13 raw, 14 category,
  15 subtype, 16 alchemiracle recipe, 17 fallback recipe, 18/19 display ranks.
- **Item name table**: `u16` count, `u16` unknown, then 16-byte records (`u32` singular offset,
  `u32` plural offset, `u32` grammar, `u32` id), names at `4 + 16 × count`. Control markers stay in
  the text: `warrior<1>s sword` holds an apostrophe as `<1>`.
- **Quest message record** (tag `0x67`, 13 values): 0 quest number, 1 name offset, 2 to 12 text
  offsets; `0xFFFFFFFF` = no text.

## Proof on the real ROM

Five recipes match the published list at
`https://github.com/DQIX/wiki/blob/main/Alchemy-Recipes.md`, word for word and count for count:

| # | makes | ingredients from the ROM |
|---:|---|---|
| 1 | warrior's sword | 1× soldier's sword, 1× raging ruby, 1× warrior's helm |
| 2 | steel broadsword | 1× iron broadsword, 1× iron ore, 1× lava lump |
| 3 | gigasteel broadsword | 1× steel broadsword, 2× iron ore, 1× Hephaestus' flame |
| 4 | Fizzle foil | 1× rapier, 3× narspicious, 1× mythril ore |
| 5 | aurora blade | 1× cautery sword, 3× brighten rock, 1× holy water |

Five quests match the numbered public list at
`https://dragon-quest.org/wiki/List_of_quests_in_Dragon_Quest_IX:_1-50`, by number, name and the
offer text stored in the ROM:

| # | name | text in the ROM |
|---:|---|---|
| 2 | Pleased as Punch | "A girl in the church in Stornway wants you to egg her on with an air punch." |
| 26 | Doug and the Sluggers | "Poor old Doug in Coffinwell has had his feelings hurt..." |
| 27 | Big-Headed Bard | "A poet in Coffinwell called Earnest wants... technicolour dreamcloth" |
| 28 | Desert Foxes | "According to the back of a sign you saw just outside Gleeba..." |
| 30 | Wrapper's Delight | "Mehdik, a guard from Gleeba, wants you to grab five grubby bandages..." |

## Exports

`alchemy.csv` (50,769 B) and `alchemy.json` (219,664 B); `quests.csv` (139,332 B) and
`quests.json` (169,060 B).

Alchemy columns: `recipe_number, result_item_id, result_name, ingredient_1_id, ingredient_1_name,
ingredient_1_count, ingredient_2_id, ingredient_2_name, ingredient_2_count, ingredient_3_id,
ingredient_3_name, ingredient_3_count, success_percent, result_category, result_subtype,
alchemiracle_recipe, fallback_recipe, rank_by_type, rank_by_name`.

Quest columns: `quest_number, name, text_1, text_2, text_3, text_4, text_5, text_6, text_7,
text_8, text_9, text_10, text_11`.

## For the master

Two column lists for the viewer, as above. The viewer should show `<1>` in a name as an
apostrophe and `<,>` as a comma, and must show the 18 placeholder quest rows (number 255) as
placeholders rather than as quests.

## Limits

- Categories 14 and 15 are not rechecked against `itemsort` on this release.
- Recipe values 8 and 10 to 13 and the ranks 18 and 19 stay raw.
- The meaning of quest text positions 1 to 11 is not proved; only the name position is.
- `questidtbl.bin`, `questorder3.bin` and `questcancel.bin` are read and their headers proved, but
  their record contents are not decoded here.
- The five language members of `recipe.gp2` were not compared; only English was read.
