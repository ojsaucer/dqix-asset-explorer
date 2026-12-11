# Gameplay records and their links (COV-03)

Run on 2026-12-11 with the v4 census and the typed exporters. Every link below is made by a
value the decoder read, not by a name match. No community value and no invented name is
used.

## Links that resolve

| Link | Rows | Evidence | Result |
|---|---:|---|---|
| Drop record -> item | 263 x 5 languages = 1,315 | record id word, low 16 bits; checked against the item-name id column of the same language (`DqixItemIds`) | 1,315 in range and in the column, 0 failures |
| Placement record -> item | 747 x 5 = 3,735 | same rule | 3,735 in range and in the column, 0 failures |
| Description -> item | 5,890 | `itemexpl` (id, offset) record; item id joined to the name table | 5,890 joined, 1,178 per language |
| Recipe result -> item | 470 | recipe record value 1 = result id | every result id in the 1,178-name table |
| Recipe ingredient -> item | 1-3 per recipe | recipe record values 2/3, 4/5, 6/7 = id/count | every non-empty ingredient id in the table |
| Item name -> item id | 5,890 | `itemname_<lang>.nat`: u16 count, 16-byte records, id at +0x0C | 1,178 ids per language |

The drop and placement export is `tests/export/tables/DqixItemSideExport.cs`
(`records 5050, in range 5050, in id column 5050, failures 0`). The description join is in
`DqixTextExport` (`itemexpl 5890 joined 5890`). The recipe joins are in
`tests/tables/alchemy/DqixAlchemyQuestTable.cs` and `docs/workbench/alchemy-quests-table-2026-12-11.md`.

## Item ids and their range

The drop and placement ids lie in 12,170 to 22,290. The item-name id column has 1,178 ids
per language. All 5,050 side-table rows resolve in that column; no row needed a fallback
to another language.

## Links that do not resolve

| Record | Why no link | What is missing |
|---|---|---|
| Spell | `data/data/prm/spelltable.bin` (227,874,304; head `0xAF000000`) and `data/data/bin/spell.dat` are in the census as `text`, but no framing closes on them: the text reader refused them | a record layout for the spell table; then a spell id can join a name and an effect, not an item or a monster |
| Skill | `data/data/prm/skilltable.bin` (227,823,104; head `0x21010000`), `sklname.gp2` and `str_sklc.gp2` exist, but no record layout is proved | a record layout for the skill table; `skl_art` is animation art (154 x 16), not skill records |
| Quest -> item / monster / map | 203 quest message rows carry a quest number and 11 text offsets; no item, monster or map id is decoded | a quest record table. `questidtbl.bin`, `questorder3.bin` and `questcancel.bin` stay raw |
| Monster -> item (drop join) | the drop table is keyed by item id only; no monster id column is proved | a monster drop table layout |

These stay visible as unlinked records. No row is given a guessed target.

## Limits

- A link is not a semantic claim about the game: it says the id resolves to the same item
  id column, nothing more.
- The spell and skill tables stay refused, so COV-03 cannot claim those two links.
