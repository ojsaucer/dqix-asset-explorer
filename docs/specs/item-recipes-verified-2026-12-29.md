# Items, recipes, shops and recipe books — USA verification (2026-12-29)

Agent 4, directive piece "Items, recipes and gameplay libraries", phases 0–2. All measurements below
are from the retail USA ROM (`YDQE`) at
`C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, read-only, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.

Branch: `work/agent4-items-2026-12-29`, started from `release/v1.0-integration` head `b244752`.
The existing `work/agent4-coverage-modding-2026-12-29` branch belongs to the accepted receipt
rebuild (`3b04bfa`) and carries the open `.svn` item-ledger question; this piece is unrelated to
that ledger, so a fresh branch was used. No merge to release.

Regression test: `tests/tables/itemsrecipes/Invoke-DqixItemRecipeIndex.ps1` with
`tests/tables/itemsrecipes/DqixItemRecipeIndex.cs`. It opens the ROM read-only, reads the fixed
container offsets recorded in the universal inventory, decodes the GPC2 members itself (methods 0
and 1), asserts the verified fields and checks the committed index.
Follow-up regression checks: `tests/tables/itemsrecipes/Invoke-DqixSemanticActionsRegression.ps1`
(22 checks, semantic `Actions0/1`) and `tests/tables/itemprices/Invoke-DqixItemPrices.ps1` (18 proof
rows, sell/buy formula). The shop handler and method-2 scenario tag evidence is documented in §9
with decoded hashes/addresses and scan counts; no ROM-derived data file was added.
Machine-readable index: `data/items-recipes/item-recipes-index.json` (numeric IDs and verified
fields only; item names, plurals, descriptions and book text stay in the ROM and are joined by ID at
run time). The index is deterministic; the test verifies it byte-for-byte after normalising line
endings, and `-WriteIndex` regenerates it.

## Evidence classes

| Class | Meaning in this document |
|---|---|
| **Verified** | Measured on the USA bytes and asserted by the regression test, or a USA-exact layout already asserted in an existing repo test and rechecked here. |
| **Corroborated** | USA values are measured, and the meaning agrees with an independent public source (companion, DQIX wiki, published guide/shop lists), but no USA consuming code or exhaustive counterexample proof was run in this pass. |
| **Candidate** | A layout or meaning fits the bytes but has not been disproved or independently confirmed. |
| **Conflicting** | The ROM or public evidence contradicts an existing repo spec/test or between public sources; the conflict is named. |
| **Unknown** | Bytes/fields are carried raw with no established meaning. |
| **Not applicable** | Field is absent for that table/row class. |

GPC2 method 3 (`iteminfo_en.gp2`, host of `itemdrop2`/`itemplace2`/`itm_mob`) was already verified
by `docs/specs/gpc-method-3.md` and the product `DqixGpcVerifier`; it is not changed here. All
containers newly decoded here are methods 0/1.

---

## Phase 0 — internal audit

### Existing specs and what they establish

| File | Audit result |
|---|---|
| `docs/specs/items-table.md` | **itemname** layout, count, id offset and first records: Verified and consistent. **itemsort** is left raw; its statement that value 0 is `0xFFFFFF01` on every record is **Conflicting** with the parsed tagged records (value 0 is the item id joined to `itemname` on 1,178/1,178 records). **itemdt** stride and id offset Verified; all other fields raw; the "3,171 slots of 32 bytes" count is **Conflicting** with the real structure (1,423 records, then stats, gap, extra block and names; see reconciliation). `itemdt_def.nat` raw. Superseded for itemsort/itemdt fields by this document. |
| `docs/specs/item-prices.md` | Table counts, head count rule, id and buy-code decoding: Verified. The sell rule **"sell = buy / 2 rounded down"** was **Conflicting** with the USA bytes and public prices: 114 of 849 priced rows disagree. Examples: copper sword 20004 sell word 15 (old rule 75), bamboo lance 20500 sell word 8 (old 42), halberd 20512 sell word 6600 (old fixed exception 6600 is right only because it was named), leather whip 20300 sell 48 (old 47), oak staff 20403 sell 12 (old 60), hero spear 20516 sell 18,000 (old 19,500), lightning conductor 20407 sell 7,800 (old 7,900). **Resolved in this follow-up:** `item-prices.md` and `DqixItemPrices.cs` now use the `+0x06` sell / `+0x08` buy formula; the proof table is corrected and the test passes 18/18 on the USA ROM. |
| `docs/specs/equipment-table.md` | Layout `64N+100+L == length`, entry order by names, attack/defence/block/weapon-kind anchors and the raw-word policy: Verified and re-asserted here on all 944 entries. Evasion/critical/deftness/agility/magical-might are already marked inferred there and are Corroborated here. |
| `docs/specs/alchemy-table.md` | Recipe framing, 470 rows, numbers 1..471 gap 359, ingredient/result joins, success distribution: Verified and re-asserted. Values 8 and 10–13 remain Unknown. Category/subtype (14/15) were "not rechecked"; now Verified 470/470 and 469/470 with one named mismatch (#285 leather kilt). Fields 16/17 were inferred; now Verified as 22 reciprocal pairs. Ranks 18/19: 19 order Verified, 18 remains Candidate. |
| `docs/specs/itemexpl-table.md` | Layout, 1,178 records, text pool at 9,428, id join and markup: Verified. New test confirms all 1,178 descriptions are non-empty and in itemname id order. High 20 head bits remain Unknown. |
| `docs/specs/itemdrop2-table.md`, `itemplace2-table.md`, `itembtlprm-table.md`, `item-tmn-table.md` | Framing and counts Verified by earlier tests (263 / 747 / 1,423×44 / 70 rows). Semantic fields (`value`, `extra`, all 44 `itembtlprm` bytes, `item_tmn` packed word and tail order) remain Unknown. Not re-decoded in the new test; the 1,423 count matches `itemdt` combined/def and `itembtlprm` but no relationship is claimed. |
| `docs/specs/quests-table.md`, `strstd-table.md`, `refused-tables.md` | Adjacent gameplay/refused-table records; no recipe/shop/recipe-book reader; no change. |
| Workbench records (`agent1-equipment-metadata-2026-12-26.md`, `item-prices-2026-12-11.md`, `items-table-2026-12-11.md`, `alchemy-quests-table-2026-12-11.md`, `item-side-tables-2026-12-11.md`, ASSET-COVERAGE item/NAT research) | Already record the sell-word conflict and `WouldSettle` (USA shop handler consuming `shopdata1.bin` values 0/8/20/21); no new resolution of that handler was possible in this pass. |

### Existing source readers and duplication

| Location | Audit result |
|---|---|
| `tests/tables/items/DqixItemsTable.cs` | Own frozen GPC1/GPC2 reader (methods 0/1), itemname parser, raw measurements of itemdt/itemdt_def/itemsort. Does not decode recipes, shops or books. |
| `tests/tables/itemprices/DqixItemPrices.cs` | Own itemname `Names()` copy; before this follow-up it computed `SellPrice = buy > 0 ? buy / 2 : -1` and its proof list expected wrong sell values for copper (75), bamboo (42), oak staff (60) and others. **Resolved in this follow-up:** sell = `+0x06` sell word for every row, code 0 exports `buy_price=0` (no shop buy price), proof values corrected, test passes 18/18 on the USA ROM. |
| `tests/tables/alchemy/DqixAlchemyQuestTable.cs` | Own `Unpack()`, `Tagged()` and `ReadItemNames()` copies; reads 470 recipes and quests. Fields 8, 10–13 and ranks are exported raw; no category/subtype cross-check with itemsort and no recipe-book join. |
| `tests/tables/equipment/DqixEquipmentTable.cs` | Reads equipment stats through a census CSV and its own GPC reader; 944 rows. Consistent with this document. |
| `src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs` | Large item/equipment semantic reader (itemname in five languages, per-category item tables, tools, model/icon links). It uses a 16-byte-earlier record base (`rec = 16 + 32*i`) so its `GraphicWord` at `rec+0x0C`, id at `rec+0x14`, price words at `rec+0x16`/`+0x18` resolve correctly. Before this follow-up its `Actions0`/`Actions1` at `rec+0x00`/`+0x02` read the preceding record's metadata word, not the action words (copper sword yielded 0/0 instead of 252/252). **Fixed in this follow-up:** `Actions0 = U16(rec+16)`, `Actions1 = U16(rec+18)`; no field name or type changed; 22/22 regression checks pass. No recipe, shop or recipe-book reader. Already carries the `WouldSettle` note for the shop handler. |
| `src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs` | Calls `AddEquipmentAndItems`; enforces `equipmentCount + toolCount == 1178` (944 equipment + 234 tools = 1,178 definitions). Summary prints `Equipment=944 Items=1178`, where `Items` is all item definitions, not the 234 tools. No recipe/shop/book coverage. |
| `src/DqixDesktop/Shell/DqixEquipmentItemPage.cs` | Equipment & Items page: names, filters/sorts, thumbnails, related resources, export selected set. No `Recipe`, `Alchemy`, `Shop` or `Bookcase` reference. |
| `src/DqixDesktop/Data/DqixGameplayData.cs` | Script/event preview grids and preview-export helpers; not an item/recipe/shop table reader. |
| `src/Dqix.Core` | **Absent** at `b244752`; `src/` holds `DqixDesktop`, `DqixLauncher`, `README.md` only. |
| `data/` | 12 JSON files (asset links, context rules, spawn/resource evidence, release files, etc.). None holds a recipe, alchemy or shop table, and none holds an item/recipe index. No item/recipe/shop JSON existed before this piece. |
| UI reachability | **Cannot reach:** recipes, alchemy, shop inventory/prices/shop locations, recipe books, alchemy-use links. Only equipment/item names, equipment stats and related model/texture/icon resources are reachable. No other UI file references `recipe.gp2`, `shopdata1.bin` or `htana*.gp2`. |

**Duplication found:** itemname is parsed in at least four readers (`DqixItemsTable`, `DqixItemPrices`,
`DqixAlchemyQuestTable`, `DqixEquipmentTable`) plus `DqixSemanticEquipmentItems`; GPC1/GPC2 reader
code exists in the items, alchemy and equipment test tools and in the semantic reader, and the new
test adds another copy; the tagged-table walker exists in the alchemy reader and is repeated in the
new test tool. Item knowledge is split across three overlapping specs
(`items-table`, `item-prices`, `equipment-table`). Recipes exist only in the alchemy test/spec; shops
and recipe books had no repo reader or spec before this pass.

---

## Phase 1 — companion research

Pages read on 2026-12-29:

- `https://companion.birabittoh.duckdns.org/games/dq9` (main navigation: Items, Alchemy, Quests,
  Vocations, etc.; footer `Companion 1425f20 · Shared module c32d868e938f`).
- `https://companion.birabittoh.duckdns.org/games/dq9/items` (category pages for Weapons, etc. with
  Attack and item links).
- `https://companion.birabittoh.duckdns.org/games/dq9/alchemy` (grouped recipe list, e.g. Steel
  broadsword = Iron broadsword ×1 + Iron ore ×1 + Lava lump ×1).
- Companion item detail pages for the validation items (description, stats, Buy/Sell, usable
  vocations, "How to get it" shops/drops/quests/alchemy, "Used in alchemy").

**What the companion proves:** it is an independent public presentation of the same item/recipe
facts; it gives searchable item prices, stats and recipe pairs. It does **not** prove USA offsets,
counts or field meanings.

**EU-build caveat:** the companion is tied to the Europe (`YDQP`) recompilation project, so every
value used here was checked against the USA `YDQE` ROM before it counted. Examples that match the
USA bytes: copper sword sell 15, bamboo lance sell 8 / buy 85, halberd sell 6,600, steel broadsword
sell 1,900, gigasteel broadsword sell 3,450, warrior's sword sell 3,700, wonder helm sell 26,000,
iron ore sell 120. The USA ROM differs from the EU wiki in one visible count: USA has **two** 500%
shops, EU wiki reports one.

### Source repositories, URLs and licenses

Recorded from the directive supplement and the pages/repositories read; no code was copied into
this repo or into the new test.

| Repository | URL | Pin / license record |
|---|---|---|
| birabittoh/DQ9Recompiled | https://github.com/birabittoh/DQ9Recompiled | MIT `LICENSE`; melonDS build under GPL-3.0 `LICENSE-GPL`; README names Europe `YDQP` SHA-1 `ff761d349709f329c8ac4bd0023fdce21861e8a1`; supplemental pin `96034110232421c8af8136cb1141ba2be06808df`. Companion build family / footer `1425f20`. |
| recompsmith/Dragon-Quest-IX-Modern | https://github.com/recompsmith/Dragon-Quest-IX-Modern | Files carry SPDX `GPL-3.0-or-later`; pin `052943b8ee519cea23e8d48d0baac214b489c8f3`. |
| ZevyaDev/dqix-decomp | https://github.com/ZevyaDev/dqix-decomp | Pin `a106274e8358f70e2f37ddad5edafc97205ac1cf`; license not re-verified this pass. |
| DQIX/dqix-decomp | https://github.com/DQIX/dqix-decomp | Pin `6bc290369117830e839bd363ca1536858c89d98b`; public domain / Unlicense per prior repo record. |
| ojsaucer/DQIX-3DS | https://github.com/ojsaucer/DQIX-3DS | Research reference; license not re-verified this pass. |
| sackchief/dqix-enhanced | https://github.com/sackchief/dqix-enhanced | Pin `2a0adfdd2507638d1b65762bb56b925ed3a79bce`; license not re-verified this pass. |
| DQIX community wiki | https://github.com/DQIX/wiki (`Items.md`, `Item-Kinds.md`, `Alchemy.md`, `Alchemy-Recipes.md`, `Bookshelves.md`, `Item-Descriptions.md`) | Documentation reference; EU observations explicitly labelled as `YDQP`; used only as hypotheses and rechecked on the USA ROM. |

**Explorer offline:** no runtime network access is added. The new test reads only the local ROM
file; the committed index contains no fetched companion data.

---

## Phase 2 — decoded tables and fields

### 1. Item names — `data/data/prm/itemname.gp2!itemname_en.nat`

Decoded length 56,756. Pool at `4 + 16 × 1,178 = 18,852`. Ids strictly ascending 12,170..22,290.

| Field | Offset | Class | Measurement |
|---|---|---|---|
| Record count | +0x00 u16 | Verified | 1,178 |
| Header word | +0x02 u16 | Unknown | 2,369; meaning not established |
| Singular name offset | record +0x00 u32 | Verified | relative to pool; all 1,178 names non-empty |
| Plural name offset | record +0x04 u32 | Verified | relative to pool; **67 records point to an empty string at pool offset 801** (e.g. id 12192 Ragnar's helm, id 12194 Erdrick's helmet); 1,111 non-empty plurals |
| Grammar word | record +0x08 u32 | Unknown | values include 0x00041041, 0x00041042, 0x04000000; meaning not established |
| Item id | record +0x0C u16 (high u16 zero) | Verified | 1,178 distinct ids, join to all item records |
| String block | 18,852..end | Verified | NUL-terminated UTF-8; `<1>` stored (means apostrophe per companion/game display: Corroborated) |
| Record 0 / 1 / last | — | Verified | id 12170 `wonder helm` / `wonder helms`; id 12171 `heavenly helm`; id 22290 `<6>Luminary<1>s Lore<9>` |

### 2. Per-category item tables — `prm/itemdt_<c>.gp2!itemdt_<c>_en.nat`

Counts: weapons `w` 268, shields `s` 45, body `b` 183, legwear `u` 85, head `h` 132, gloves `a` 78,
footwear `l` 101, accessories `d` 52, tools `t` 234. **Sum 1,178 = itemname count; every record id
joins itemname; 0 unmatched in either direction.**

Layout: 32-byte head; `N` 32-byte records at `32 + 32i` (`i = 0..N-1`), record id at `+0x04`;
for the eight equipment tables `64N + 100 + L == file length` (N stats entries at `32N`, 100-byte
gap, `L` names block); for tools `32N + 100 + L == file length` (no stats table). All nine
equations Verified by the test.

Record fields (record base = four bytes before id; `p = 32 + 32i`):

| Offset | Size | Field | Class | Evidence / counterexample |
|---:|---:|---|---|---|
| +0x00 | u16 | action 0 | Verified (values) / Corroborated (meaning) | copper sword 252, medicinal herb 22000 255, holy water 22018 259, chimaera wing 22019 261; 159 of 234 tools are 252,252; semantics (field action vs battle action ordering Candidate) from wiki Actions |
| +0x02 | u16 | action 1 | Verified (values) / Corroborated (meaning) | herb 255, holy water 260, wing 252; all weapons 252 |
| +0x04 | u16 | item id | Verified | 1,178 distinct joins |
| +0x06 | u16 | **sell price word** (gold a shop gives) | Verified | invariant across all 1,178 rows: every one of 330 shop-sold items has word > 0; all 140 word-zero items are unsold; 108 `0xFFFC` rows, 4 literal-buy rows and 2 `0xFFFD` rows equal sell=word while buy/2 fails (114 priced rows disagree with old rule). Public displays/guide agree. Native USA sell payout `func_ov003_02175d78` reads this raw word without the shop rate (§9). |
| +0x08 | u16 | **buy price or scale code** | Verified | 0xFFFF ×2 (731), 0xFFFE ×2+1 (4), 0xFFFD ×2−1 (2), 0xFFFC ×10 (108), literal value (4: 20407=15,800, 20500=85, 20512=11,200, 20516=39,000), 0x0000 no shop price (329). Native `GetItemBuyPrice_020de194` implements this table (plus unused 0xFFFB ×100); `GetShopItemPrice_ov003_02175898` scales by shop rate/100 (§9) |
| +0x0A | u16 | zero word | Unknown | 0 on all 1,178 records (measured), meaning not established |
| +0x0C | 4 bytes (`w3`) | index/word | Unknown | differs between per-category and combined tables on 678 records at bytes +0x0C..+0x0D; meaning not established |
| +0x10 | u32 | offset of **next record's** item name in the names block | Verified | matches by record order on 1,169 / 1,169 non-last records across all nine tables (e.g. copper sword record → 13 = offset of soldier's sword); last record has no next record |
| +0x14 | 4 bytes (`w4`/`w5`) | metadata; rarity byte +0x15 bits 1–3 | Unknown except rarity Corroborated | copper sword rarity bits = 1; wiki inferred rarity 0–5 from two equipment-screen captures; remaining bits/bytes unknown |
| +0x18 | 4 bytes (`w6`) | metadata | Unknown | varies by record |
| +0x1C | 4 bytes (`w7`) | metadata / graphic word | Unknown | varies by record; semantic reader uses the preceding record's +0x1C as the model/icon graphic word (Candidate relationship; model links are covered by Asset Coverage docs) |

**Disproved candidate layouts:** (a) "every record field is raw" — id/prices/next-name offset are
now verified; (b) "sell = buy/2" — disproved by 114 priced counterexamples. Five-anchor values:
copper sword 20004 sell 15 / buy 150; soldier's sword 20005 120 / 240; warrior's sword 20000 3,700 /
7,400; steel broadsword 20007 1,900 / 3,800; gigasteel broadsword 20008 3,450 / 6,900; wonder helm
12170 26,000 / no shop price.

_Semantic-reader note (fixed 2026-12-29):_ `DqixSemanticEquipmentItems` uses `rec = 16 + 32i`
(16 bytes before this record base). Its id (+0x14), sell word (+0x16) and code (+0x18) agree. Its
`Actions0/1` now read `U16(rec+16)` and `U16(rec+18)` (the record base `p = 32 + 32i` is `rec+16`),
so copper sword reports 252/252, lightning conductor 252/375, herb 255/255 and wing 398/398; no
field name or type changed. Regression: `Invoke-DqixSemanticActionsRegression.ps1`, 22/22 checks.

### 3. Equipment stats — tail of the eight equipment `itemdt_<c>_en.nat`

| Field | Location | Class | Measurement / anchor |
|---|---|---|---|
| Layout | `32N..64N`, gap 100, names `L` at `64N+100` | Verified | `64N+100+L == length` on all eight; 944 entries total |
| Entry order | entry k at `32N + 32k` | Verified | labels are names block order, not record order; entry 0 shares its first 32 bytes with the last record |
| Attack | word 5 bits 0–9 | Verified | copper 7, soldier's 13, warrior's 63, steel broadsword 45, gigasteel broadsword 62; plus rapier 19 / iron broadsword 27 / Fizzle foil 67 from existing spec |
| Defence | word 5 bits 10–19 | Verified | leather armour 6, heavy armour 35, iron helmet 11, gigasteel helmet 19, pot lid 1, flame shield 18 |
| Block chance (tenths of a percent) | word 6 bits 0–9 | Verified | bronze shield 5, silver platter 10, gold platter 20, steel shield 15; wiki cites USA code `func_02084ee8` |
| Evasion (tenths of a percent) | word 6 bits 10–19 | Corroborated | wiki cites USA code `func_02084f58`; not independently re-run here |
| Critical chance (tenths of a percent) | word 6 bits 20–29 | Corroborated | wiki inference from critical-acclaim description/capture |
| Deftness / agility / magical might | word 7 bits 0–9 / 10–19 / 20–29 | Corroborated | description-based inference; no USA code check in this pass |
| Weapon kind | word 3 bits 7–10 | Verified | weapons 1..12 (12 kinds), shields 13, else 0 per existing spec; test asserts weapons 1..12 and shields 13 |
| Vocation mask | word 4 bits 0–11 | Corroborated | wiki cites USA `0x020dd4c4` and vocation presets |
| Coup-de-grâce bonus | word 4 bits 20–26 | Corroborated | wiki cites USA `func_02085038`; five items |
| Sex bits | word 4 bits 27 male / 28 female, bit 29 cannot be lifted by 18048 | Corroborated | wiki cites USA `0x020dd6a0` code path |
| Word 0, words 1–2 | entry bytes 0–11 | Unknown | raw words |
| Word 3 top bits / word 4 bits 12–15 | — | Unknown | raw |
| Word 5 bits 20–29 | wands/staves only | Unknown | set on 24 wand/staff rows per wiki; meaning not established |
| 100-byte gap | `64N..64N+100` | Unknown | not read |

### 4. Bag/sort table — `prm/itemsort.gp2!itemsort_en.bin`

Tagged table; header count 1,181 = 3 meta records (tags 0x65, 0x64, 0x66) + 1,178 tag-0x67
5-value records. Pool holds date/version strings `2010/04/09 01:15:44` / `100407`.

| Value | Field | Class | Measurement |
|---:|---|---|---|
| 0 | item id | Verified | set equals itemname ids (1,178/1,178) |
| 1 | bag order | Corroborated | values: 1..1178 except 727 and 728, plus 9998 and 9999; 9998 = mimic stone 22125, 9999 = blarney stone 22126; meaning from wiki Item-Kinds |
| 2 | alphabetical rank | Corroborated | permutation of 1..1178; probe confirmed raw-name sort order; rank 19 of recipes follows this order |
| 3 | category | Verified | counts 268, 45, 183, 85, 132, 78, 101, 52, 146, 88; every record's value matches its item table category (weapons 0, shields 1, body 2, legwear 3, head 4, gloves 5, footwear 6, accessories 7, tools split 8/9); labels Corroborated |
| 4 | subtype | Verified | 31 distinct values 0..29 and 31 (30 absent); matches recipe field 15 on 469/470 rows |
| header meta | 0x65/0x64/0x66 values | Unknown | meta values not decoded |

### 5. Item descriptions — `prm/itemexpl.gp2!itemexpl_en.nat`

| Field | Class | Measurement |
|---|---|---|
| Head count low 12 bits | Verified | 1,178 (head u32 `0x1010D49A` low 12 bits = 1178) |
| Head high 20 bits | Unknown | raw |
| Record pairs at +4, 8 bytes each: item id, text offset | Verified | 1,178 records in ascending itemname id order; offsets relative to pool at 9,428 (`4 + 8×1178`) |
| Description strings | Verified | all 1,178 non-empty NUL-terminated UTF-8; e.g. 12170 starts `A holy helm that holds off confusion...`, 12180 starts `Horned headgear for the wild at heart.`; markup `<1>`/`<,>` meaning Corroborated |
| Max text end | Verified | within member length 75,233 |

### 6. Combined item table and definition table

**`prm/itemdt.gp2!itemdt_en.nat`** (101,500 B):

| Item | Class | Measurement |
|---|---|---|
| Head count `+0x00` low 12 bits | Verified | 1,423 records at `32 + 32i`; ids distinct 994..22,290 (min 994, max 22,290) |
| Named records | Verified | 1,178 ids join itemname; first 12 bytes (actions, id, sell, code, +0x0A) are byte-identical to the per-category record on 1,178/1,178 |
| Unnamed records | Unknown | 245 ids not in itemname: 994, 1000, 1042..1056, 8001, 8010, 8042.., ..., 14,794; 62 below 10,000 and 183 at/above 10,000; no name, not reachable by name UI |
| Names block | Verified | head `+0x08` L = 17,816; starts at 83,684 (= length − L); 1,178 names |
| Stats section | Verified | 944 entries ×32 = 30,208 bytes starting at `32×1423 = 45,536` (overlapping the last record's 32 bytes); weapon entries 1..267 at 45,568 duplicate `itemdt_w`; row 0 carries attack 7; categories concatenated in order w,s,b,u,h,a,l,d |
| 100-byte gap | Unknown | bytes 75,744..75,843 |
| Extra 245×32 block | Unknown | bytes 75,844..83,683, 7,840 B, 883 non-zero bytes; not item ids; pattern words `0x00A0A000`/`0x18000000`; purpose unknown |
| Record metadata tail differences vs per-category | Unknown | differs on bytes 12..31 for 911 named records (mostly +0x10 name offset because of global name block/order); e.g. copper/soldier buy/id/sell identical, tail differs |

**`prm/itemdt_def.gp2!itemdt_def.nat`** (15,780 B): head count 245, layout
`64×245 + 100 = 15,780` (names length 0), 245 records at `32 + 32i`. Its id set is exactly the 245
unnamed combined ids (0 names joined). All 245 records differ from the combined records, mainly in
the u16 at record +0x0C (e.g. id 994: def 159 vs combined 1,103; a few tail bytes also differ on
two records). Header fields and the rest of the 100+ bytes after the stats region are Unknown; the
table's purpose is Unknown.

### 7. Recipes and alchemy — `data/data/bin/recipe.gp2!recipe_en.bin`

41,392 B; tagged table; header 471 records = 1 tag-0x66 record (value 470) + 470 tag-0x67 records
of 20 values. Identical layout to `docs/specs/alchemy-table.md`; re-asserted in full.

| Value | Field | Class | Measurement |
|---:|---|---|---|
| 0 | recipe number | Verified | 470 distinct; 1..471 with **359** the only gap |
| 1 | result item id | Verified | 470 distinct results; all join itemname; 708 of 1,178 items have no recipe |
| 2, 3 | ingredient 1 id / count | Verified | non-empty id joins itemname; count ≥1; all 470 have ingredient 1; 4 rows have 1 ingredient total, 135 have 2, 331 have 3 |
| 4, 5 | ingredient 2 id / count | Verified | 0 = unused (4 rows); empty slots always trailing |
| 6, 7 | ingredient 3 id / count | Verified | 0 = unused (139 rows) |
| 8 | unknown small value | Unknown | 0 on 448 rows; 1..7 on the 22 alchemiracle upgrade rows only; meaning not established |
| 9 | success rate percent | Verified | 100 ×448, 10 ×17, 20 ×5 |
| 10 | unknown | Unknown | 100 ×448, 40 ×12, 50 ×10 |
| 11 | unknown | Unknown | 0 ×448, 300 ×22 |
| 12 | unknown | Unknown | 0 ×448, 999 ×17, 700 ×5 |
| 13 | unknown flag | Unknown | 0 ×131, 1 ×339 |
| 14 | result category | Verified | matches itemsort category on 470/470 rows (categories counts: weapons 185, body 70, head 51, tools/items 31, shields 30, accessories 30, gloves 25, footwear 25, legwear 23) |
| 15 | result subtype | Verified (stored) | matches itemsort subtype on 469/470; mismatch #285 leather kilt id 16095: recipe subtype 16, itemsort subtype 17 |
| 16 | alchemiracle follow-up recipe | Verified | set on 22 base rows; each points to the upgrade recipe; all 22 links reciprocal with field 17 |
| 17 | fallback recipe | Verified | set on the 22 upgrade rows; all 22 point back to the base row |
| 18 | rank by type | Candidate | 470 distinct values in 1..471 (337 absent); value layout verified, display-order meaning Candidate |
| 19 | rank by name | Verified | 470 distinct values in 1..471 (233 absent); sorting by field 19 gives the same result order as itemsort value 2 (alphabetical rank) on 470/470 |

Alchemiracle pairs (22 upgrades, 44 link values): 10% success ×17, 20% ×5; categories of the 22
upgrade rows: weapons 12, body 3, gloves 2, footwear 2, shields 1, head 1, legwear 1. Examples:
#17 supernova sword → #18 hypernova sword (fallback 17, 10%); #34 split-pot poker → #35 red-hot
poker (10%); #329 wonder helm → #330 heavenly helm (10%); #408 sentient sandals (20%).
The 143 recipes not taught by any book are distinct from the 327 taught (below).

### 8. Recipe books — `data/data/scenario/htana{C,D,H,M,R,S,X}.gp2`, English members

Seven containers (`htanaC/D/H/M/R/S/X.gp2`) each hold `htana<L>_en.bin` (plus it/fr/de/es). Each is a
tagged table with string pool at header `+0x04`. English totals: **163 tag-0x66 records = 58
recipe-book shelf placements + 105 plain books.**

| Field | Class | Measurement |
|---|---|---|
| v0 map id | Candidate | numeric values include 203, 209, 407, 408, 1302..1312, 4202, 50306, 50406, 16000+, etc.; not linked to a map table this pass |
| v1 shelf/case number | Candidate | numeric index of the shelf/bookcase in the map; meaning inferred |
| v2 recipe-book flag | Verified | 1 = recipe book (58 placements, values ≥7), 0 = plain (105, exactly 7 values) |
| v3 recipe book number | Verified | 1..55 with **8 absent**; 54 distinct book numbers; 4 numbers stand on two shelves: 2, 26, 39, 54 (each on maps 50306 and 50406) |
| v4, v5, v6 text offsets | Verified | offsets into string pool; 0xFFFFFFFF = absent; text0 plain/no-interest, text1 first-read, text2 already-known; markup meaning Corroborated |
| v7+ recipe numbers taught | Verified | 345 shelf placements, 327 distinct recipes, all exist in `recipe_en`; 0 invalid; 143 of 470 recipes not in any book |
| book 7 | Verified | htanaX map 4202 case 1, title contains `An Encyclopaedia of Steel Weapons`, teaches 7 recipes: 2, 19, 70, 82, 96, 111, 130 (first is **recipe 2 steel broadsword**) |
| other examples | Verified | book 23 (map 203 case 4) `Mortal Weapons` teaches 1,4,25,26,85,101; book 25 `An Encyclopaedia of Gigasteel Armour` teaches 190,309,219,361,290,387; book 38 `An Encyclopaedia of Gigasteel Weapons` teaches 3,20,71,83,97,112,131 |

USA counts match the EU wiki's 54 books/1–55 missing 8/327 recipes/four doubled shelves; USA adds
the explicit 105 plain-book count and 58 shelf placements.

### 9. Shops — `data/data/bin/menu/shopdata1.bin` (loose file, 3,776 B)

Tagged table; header `[40 records, pool 3744, pool size 27, strings 2]`; pool holds
`2009/03/11 20:20:41` and `090311` plus filler. Records: one each tag 0x65 [0], 0x64 [20],
0x66 [37], then **37 tag-0x67 records of 22 values**.

| Value | Field | Class | Measurement |
|---:|---|---|---|
| 0 | shop number | Verified | 37 values: 0..30 and 32..37 (31 absent); record order is not sorted: [32, 0, 1, 36, 2, 3, ...]; every one of the 37 values appears in a `<SHOP=n>` talk tag in scenario GPC2 method-2 members (§ below); 31 absent from both tables |
| 1 | unknown | Unknown | 1..5 with counts 11, 6, 11, 8, 1; meaning not established; needs consumer/schema evidence |
| 2–19 | 18 item slots | Verified | 0 = empty, trailing only; 559 non-empty slots, 107 empty; every non-empty id joins itemname and has a non-zero buy code; 330 distinct items sold; 0 unpriced, 0 sell-word-zero |
| 20 | price rate | Verified | 100 ×35, 500 ×2; 500% shops are numbers 12 (12 items) and 34 (6 items); copied from record +0x28 to RAM shop +0x86c by `LoadShop_ov003_02174a80` and consumed by `GetShopItemPrice_ov003_02175898` |
| 21 | shop kind | Corroborated | 0 weapons-only (8 shops, all category 0); 1 armour-only (10 shops, categories 1–6); 2 tools/accessories (10, categories 7–8); 3 mixed (6); 4 weapons+armour (2); 5 mixed incl. tools (1); partitions Verified by test, meaning from wiki/consumer branch not read |
| effective ask price = `floor(rate × buyPrice / 100)` | Verified | `GetShopItemPrice_ov003_02175898`: rate × buy then unsigned divide by 100; 100% = buy; 500% = 5 × buy; Dourbridge public list matches 12/12 rows (herb 8→40, magic water 500→2,500, bow tie 1,600→8,000); see handler proof below |
| sell payout = raw `+0x06` × quantity, capped at 9,999,999 gold | Verified | `func_ov003_02175d78` reads raw `ldrh r3,[r5,#0x1a]`, multiplies quantity, caps `0x98967f` minus gold; never reads shop+0x86c; rate does not scale payouts |
| header meta 0x65[0], 0x64[20], 0x66[37] | Unknown | meanings not established; needs table-format/schema evidence |

**USA shop handler decode (read-only BLZ + ARM disassembly).** Stored `arm9.bin` SHA-256
`c7e619bd6a3a59cc89d3f3a785ffb05aa78b67119cd8396868584fbcb0e2acae` decodes to 1,000,984 B
SHA-256 `1b6261a3775c70671d799446fbd3e2c673ff24f89420339d73f03b70312feac3`; stored overlay 3
SHA-256 `8125a0e6f29fae932828189cd0b8bd71b5933da6dbeab7a7412bdd6b4f6afea5` decodes to 185,792 B
SHA-256 `6bfbf97d0bad06a6cf5217ab1a097c7f26258321e61841ca00d02be3e363d142`.

- `GetItemBuyPrice_020de194` (ARM9 `0x020de194`): `ldrh r3,[r0,#0x1c]`; if word ≥ `0xFFFB`,
  index `0xFFFF - word` into table `0x020f2adc` and call with `ldrh r0,[r0,#0x1a]` (sell word).
  Table procs: `0xFFFF` → `lsl r0,#1` at `0x020de154`; `0xFFFE` → `2x+1` at `0x020de15c`;
  `0xFFFD` → `2x-1` at `0x020de168`; `0xFFFC` → `mul 10` at `0x020de174`; `0xFFFB` → `mul 100`
  at `0x020de184` (no USA item uses `0xFFFB`). A word below `0xFFFB` is returned as the literal
  buy price. `FindItemData_020dedd0` walks 32-byte records and reads the id at `+0x18` via
  `0x020de56c ldrsh r0,[r0,#0x18]`; the native `+0x1a`/`+0x1c` words are the file record `+0x06`/
  `+0x08` words from the `32 + 32i` file base.
- `LoadShop_ov003_02174a80` (overlay 3 `0x02174a80`) copies the rate from shop record `+0x28` to
  RAM shop `+0x86c`: `0x02174cdc add r0,sl,#0x800`; `0x02174ce4 ldrh r1,[r4,#0x28]`;
  `0x02174ce8 strh r1,[r0,#0x6c]`; kind byte `+0x2a` goes to `sl+0x870` at `0x02174cec..cf0`.
- `GetShopItemPrice_ov003_02175898` (`0x02175898`): returns 0 for item 0; calls
  `GetItemBuyPrice` (`0x021758b0`); `add r1,r4,#0x800`; `ldrh r2,[r1,#0x6c]` (`0x021758b8`, rate);
  `mov r1,#0x64`; `mul r0,r2,r0` (`0x021758c0`); `bl 0x0200d150` (`_u32_div_f`, `0x021758c4`).
  Result = `floor(rate × buyPrice / 100)`, unsigned 32-bit division with truncation.
- `func_ov003_02175924` (`0x02175924`, buy charge) calls `GetShopItemPrice` at `0x0217595c`,
  loads quantity `ldrb r2,[r1,#0x3c]` at `0x02175964`, multiplies at `0x0217596c`, compares party
  gold `[r4,#0xf6c]`, and subtracts at `0x0217597c`.
- `func_ov003_02175d78` (`0x02175d78`, sell payout) finds the item from `ldrsh r1,[r1,#0x3a]`, loads
  raw `ldrh r3,[r5,#0x1a]` at `0x02175db8`, multiplies quantity `ldrb ip,[r1,#0x3c]` at
  `0x02175db4`/`0x02175dc4`, caps using literal pool `0x98967f` at `0x02175dc0` (9,999,999 minus
  gold), and adds to party gold at `0x02175dd4..dc`. It never reads shop+0x86c.

**Rate proof examples.** 35 shops store 100 and ask exactly `buyPrice`; two shops store 500 and
ask `5 × buyPrice`. Shop 12 (Dourbridge Item Shop, 12 items) public prices match all 12 rows:
medicinal herb 8→40, antidotal herb 10→50, moonwort bulb 30→150, chimaera wing 25→125, holy water
40→200, angel bell 90→450, magic water 500→2,500, slime earrings 400→2,000, gold bracer 350→1,750,
gold ring 220→1,100, pink pearl 1,500→7,500, bow tie 1,600→8,000. Shop 34 (Gortress, 6 items)
gives herb 40, antidotal 50, wing 125, holy water 200, angel bell 450, magic water 2,500. Across
17 independent Thonky tables whose inventories match the binary shops, 257 of 258 price rows equal
the formula; the single mismatch is a public-table error (Bloomingdale Shoe Store lists Saintly
sollerets 2,300 while the ROM literal byte price is 2,600 and 100% gives 2,600; a separate GameFAQs
shop list prints 2,600). Thonky's Stornway Armour Shop table lists 17 of 18 ROM items (omits
Wayfarer's clothes) and is a partial list, not a price counterexample. Public Stornway post-game
lists give shop 37's 12 items and shop 35's 18 items at ROM 100% prices; public guides give shop
33's 18 items and shop 19's 12 items at ROM 100% prices.

**Method-2 scenario talk files and shop-number location bindings.**
`scripts/Export-DqixScriptStrings.ps1` decoded the scenario/event talk sources (1,570 sources =
1,477 packages + 91 loose files, 45,915 package members, 212,991 cells; 2 refused empty-member
packages `D06G0.gp2` and `X04P0.gp2`). A raw scan of decoded `.gp2` members for `<SHOP=n>` found
**1,370 tag hits = 274 per language × 5 languages (de, en, es, fr, it)** in **119 scenario packages**;
the scanned `event`, `evspt_lv5`, `pack`, `pack_lv5`, `bin` and `menu` trees had no tag hits. All
**37** shop numbers (0..30, 32..37) have tags; shop 31 is absent from both `shopdata1.bin` and the
talk files. Every location below is the maplist9 group (`data/data/map/maplist9.bin`, tag-0x67
records: category name value 2, map code value 4, sub-area value 5) taken from the talk package
filename prefix; the tag is in the shopkeeper's talk script in that area. Scenes = talk packages
containing the tag per language. All 37 area bindings are **Verified**; none are Unknown.

| Shop # | Talk group | maplist9 area | Scenes | Rate | Public inventory / price check | Class |
|---:|---|---|---:|---:|---|---|
| 0 | C01 | Stornway | 24 | 100 | Stornway Weapon Shop 18/18 items; 18/18 prices | Verified |
| 1 | C01 | Stornway | 3 | 100 | Stornway Armour Shop 17/18 items (public list omits Wayfarer's clothes); listed prices match | Verified |
| 2 | C01 | Stornway | 12 | 100 | Stornway Item Shop 6/6 items; 6/6 prices | Verified |
| 3 | M02 | Zere | 13 | 100 | Zere Item Shop 18/18 items; 18/18 prices | Verified |
| 4 | M03 | Coffinwell | 14 | 100 | Coffinwell Weapon Shop 18/18 items; 18/18 prices | Verified |
| 5 | M03 | Coffinwell | 14 | 100 | Coffinwell Armour Shop 18/18 items; 18/18 prices | Verified |
| 6 | M03 | Coffinwell | 14 | 100 | Coffinwell Item Shop 6/6 items; 6/6 prices | Verified |
| 7 | X02 | Alltrades Abbey | 4 | 100 | Alltrades Abbey Merchant 18/18 items; 18/18 prices | Verified |
| 8 | M05 | Porth Llaffan | 12 | 100 | Porth Llaffan Weapon and Armour Shop 18/18 items; 18/18 prices | Verified |
| 9 | M05 | Porth Llaffan | 12 | 100 | Porth Llaffan Item Shop 12/12 items; 12/12 prices | Verified |
| 10 | S08 | Slurry Quay | 12 | 100 | Slurry Quay Item Shop 18/18 items; 18/18 prices | Verified |
| 11 | M08 | Dourbridge | 3 | 100 | Dourbridge Weapon and Armour Shop 18/18 items; 18/18 prices | Verified |
| 12 | M08 | Dourbridge | 3 | 500 | Dourbridge Item Shop 12/12 items; 12/12 prices at 5x | Verified |
| 13 | M09 | Bloomingdale | 8 | 100 | Bloomingdale Weapon Shop 18/18 items; 18/18 prices | Verified |
| 14 | M09 | Bloomingdale | 8 | 100 | Bloomingdale Armour Shop 18/18 items; 18/18 prices | Verified |
| 15 | M09 | Bloomingdale | 8 | 100 | Bloomingdale Shoe Store 12/12 items; 11/12 prices (Thonky 2,300 vs ROM 2,600 on Saintly sollerets) | Verified |
| 16 | M09 | Bloomingdale | 8 | 100 | Bloomingdale Item Shop 12/12 items; 12/12 prices | Verified |
| 17 | C02 | Gleeba | 3 | 100 | tag + maplist only (Gleeba weapons by item kinds) | Verified |
| 18 | C02 | Gleeba | 3 | 100 | tag + maplist only (Gleeba armour) | Verified |
| 19 | C02 | Gleeba | 3 | 100 | Gleeba Item Shop 12/12 items; listed prices match 100% | Verified |
| 20 | M10 | Batsureg | 9 | 100 | tag + maplist only (Batsureg weapons) | Verified |
| 21 | M10 | Batsureg | 9 | 100 | tag + maplist only (Batsureg armour) | Verified |
| 22 | M10 | Batsureg | 9 | 100 | tag + maplist only (Batsureg item shop) | Verified |
| 23 | M11 | Swinedimples Academy | 3 | 100 | tag + maplist only (mixed academy shop, kind 5) | Verified |
| 24 | M12 | Wormwood Creek | 6 | 100 | tag + maplist only (Wormwood Creek weapons) | Verified |
| 25 | M12 | Wormwood Creek | 6 | 100 | tag + maplist only (Wormwood Creek armour) | Verified |
| 26 | M12 | Wormwood Creek | 6 | 100 | tag + maplist only (Wormwood Creek item shop) | Verified |
| 27 | M13 | Upover | 5 | 100 | tag + maplist only (Upover weapons) | Verified |
| 28 | M13 | Upover | 5 | 100 | tag + maplist only (Upover armour) | Verified |
| 29 | M13 | Upover | 5 | 100 | tag + maplist only (Upover item shop) | Verified |
| 30 | H08 | Lonely Coast (Interior) | 1 | 100 | tag + maplist; `H08Q0/003_en` says item shop; sells chronocrystal | Verified |
| 32 | M01 | Angel Falls | 13 | 100 | Angel Falls Item Shop 18/18 items; 18/18 prices | Verified |
| 33 | M08 | Dourbridge | 3 | 100 | Dourbridge Secret Shop 18/18 items; 18/18 prices | Verified |
| 34 | S07 | Gortress | 1 | 500 | tag + maplist; `S07L0/216_en` says item shop; 6 items at 5x | Verified |
| 35 | C01 | Stornway | 1 | 100 | Stornway post-game armour shop 18/18 items; 18/18 prices | Verified |
| 36 | C01 | Stornway | 10 | 100 | Stornway Armour Shop 17/18 public table items (omits Wayfarer's clothes; same 18-item list as #1); dialogue armour shop | Verified |
| 37 | C01 | Stornway | 1 | 100 | Stornway post-game weapon shop 12/12 items; 12/12 prices | Verified |

Notes: C01 `maplist9` contains Stornway and Stornway Castle; the Stornway town records include
Weapon Shop `C01M04`, Armour Shop `C01M07` and Item Shop `C01M08`, and the talk scripts name
Stornway. `C01Q0` is the post-game weapon/armour pair #35/#37 (public Weapon Shop 2 / Armor Shop 2
lists match all items and prices). C02 contains Gleeba and Mirage Mahal records; #17/#18/#19 match
Gleeba public shop lists. Shop 33's secret-shop dialogue (M08H0/K0/Q0, "mysterious shop") matches
public Dourbridge Secret Shop lists. Shop 34's `S07L0/216_en` dialogue says item shop and its record
stores 500. `H08` has one maplist9 record (Lonely Coast, Interior). Shop 31 is not a USA shop.
Residual shop Unknowns (not location bindings): value 1, kind semantics (Corroborated only) and header
meta tags 0x65/0x64/0x66; each needs consumer/schema evidence to promote.

---

## Unexplained bytes — complete Unknown inventory

| Table/region | Unknown bytes/fields |
|---|---|
| `itemname_en` | header +0x02 u16; record grammar word +0x08 u32; meaning of empty plural pointer convention |
| per-category item record | +0x0A u16 (zero on all rows); +0x0C..+0x0F index/word; +0x14..+0x1F metadata tail except rarity bits +0x15 bits 1–3 (rarity bits 0 and high nibble unexplained); last record's missing metadata tail |
| equipment stats | words 0, 1, 2; word 3 top bits; word 4 bits 12–15; word 5 bits 20–29 (wands/staves); 100-byte gap; entry 0 overlap uses one record's tail |
| combined `itemdt_en` | 100-byte gap (75,744..75,843); extra 245×32 block (75,844..83,683); metadata tails differing from per-category on 911 named records; purpose of 245 unnamed ids |
| `itemdt_def` | header fields; purpose; the differing +0x0C u16 and tail differences; bytes after the 245×245-byte record/stats regions (100-byte tail) |
| `itemsort_en` | meta records' values and pool strings' meaning; bag-order meaning (Corroborated) and special 9998/9999 policy; v4 subtype labels |
| `itemexpl_en` | head high 20 bits; text markup tag semantics |
| `recipe_en` | fields 8, 10, 11, 12, 13; rank-by-type display order meaning (values verified); why fields 8/10/11/12 co-vary with the 22 alchemiracle rows |
| `htana` books | map id meanings and shelf/case numbering (Candidate); plain-book text variations; book flag RAM address (not checked) |
| `shopdata1.bin` | value 1; header meta tags 0x65/0x64/0x66 meanings; shop kind semantics (Corroborated only). Rate arithmetic, sell payout and shop-number-to-area tags are now Verified (§9). |
| side tables (existing specs) | `itemdrop2`: value and extra bit, 7,520 B tail; `itemplace2`: value and extra bit, 11,586 B tail; `itembtlprm`: all 44 bytes of all 1,423 records; `item_tmn`: value, constant 0x0E, packed word, name-tail ordering |

---

## Count reconciliation against the app's 234 items and 944 equipment rows

| Category | Count / relation | Real mismatch example |
|---|---|---|
| Item names | 1,178 = 944 equipment + 234 tools; 0 unmatched | 944 = 268+45+183+85+132+78+101+52; 234 = tools table `itemdt_t`; sum 1,178 |
| Nine item tables | 1,178 records, 1,178 distinct ids, all join names | no missing/extra; example copper sword 20004 at w record 44 |
| Combined `itemdt_en` | 1,423 records vs 1,178 named → **245 unnamed** | ids 994, 1000, 1042..1056, 8001, 8042, 14,794; no name records; unreachable by name UI |
| `itemdt_def.nat` | 245 records = same 245 unnamed ids | id 994: combined word +0x0C 1,103, def 159; all 245 differ |
| Old "3,171 slots" claim | Actual file is 32 head + 1,423×32 records (45,568) + 944×32 stats overlapping 32 B (30,208) + 100 gap + 245×32 extra block (7,840) + 17,816 names = 101,500 | old arithmetic misread stats/gap/extra/names as records; e.g. copper record at 32+32×920 = 29,472 |
| `itemsort_en` | 1,181 header records = 3 meta + 1,178 tag-0x67; 0 id mismatch | bag order lacks 727,728 and carries 9998 mimic stone, 9999 blarney stone |
| `itemexpl_en` | 1,178 pairs = 1,178 names; 0 empty | id 12192 has description; 67 itemname plurals empty but descriptions all present |
| Equipment stats | 944 entries = 944 equipment rows; 234 tools have no stats table | tools layout 32N+100+L vs equipment 64N+100+L; weapon kind 1..12, shield 13 |
| Recipes | header 471 = 1 count record + 470 rows; numbers 1..471 missing 359 only; results 470 distinct | 708 of 1,178 items have no recipe; steel broadsword 20007 is result of #2 only and ingredient of #3 only |
| Recipe books | 163 records = 58 shelf placements (54 distinct book numbers 1..55 missing 8; 4 doubled) + 105 plain | book 2, 26, 39, 54 each stand on maps 50306 and 50406; 345 placements = 327 distinct + 18 repeats; 143 untaught |
| Shops | header 40 = 3 meta + 37 shop records; 37×18 = 666 slots = 559 non-empty + 107 empty; 330 distinct sold items | shop numbers 0..30,32..37 (31 absent) despite 37 records; record order [32,0,1,36,...]; 330 sold items are all priced; 140 sell-word-zero items are all unsold |

App comparison: `DqixSemanticIndexGenerator` enforces `equipmentCount + toolCount == 1178`
(944 + 234); it has **no** recipe, shop or recipe-book records, and none of the 245 unnamed combined
records. Its printed `Items=1178` is all item definitions, not the 234 tools; both counts reconcile
as above.

---

## Validation cases

### Attack anchors (weapon stats table, names order)

| Item | Id | Stats row | Stats offset in `itemdt_w_en` | Word 5 bits 0–9 | Expected |
|---|---:|---:|---:|---:|---:|
| copper sword | 20004 | 0 | 8,576 | 7 | 7 |
| soldier's sword | 20005 | 1 | 8,608 | 13 | 13 |
| warrior's sword | 20000 | 2 | 8,640 | 63 | 63 |
| steel broadsword | 20007 | 6 | 8,768 | 45 | 45 |
| gigasteel broadsword | 20008 | 7 | 8,800 | 62 | 62 |

All five Verified from USA bytes and asserted by the regression test; companion pages display the
same five values (checked against USA before counting).

### Steel broadsword recipe — forward and reverse trace

Recipe **#2** (`recipe_en.bin`): result **steel broadsword 20007** (category 0, subtype 0,
success 100%) = **iron broadsword 20006 ×1 + iron ore 22071 ×1 + lava lump 22093 ×1**. Taught by
recipe book **7** `An Encyclopaedia of Steel Weapons` (`htanaX` map 4202 case 1; book 7 also teaches
19, 70, 82, 96, 111, 130). Iron broadsword is not itself a recipe result (no row has result 20006);
iron ore stores sell word 120 / code 0, lava lump sell word 42 / code 0.

Forward: ingredients (20006, 22071, 22093) → recipe #2 → 20007. From 20007, the only forward
alchemy use is recipe **#3**: steel broadsword 20007 ×1 + iron ore 22071 ×2 + Hephaestus' flame
22077 ×1 → **gigasteel broadsword 20008** (100%, also in book 38), whose verified attack is 62.

Reverse: result 20007 → recipe #2 only → ingredients 20006, 22071, 22093; book 7 → recipe #2.
Ingredient reverse uses: iron broadsword 20006 is used in 2 recipes (#2 steel broadsword, #6
platinum sword); iron ore 22071 is used in 29 recipes (including #2, #3 ×2, #19 steel lance, #20
gigasteel lance, #70 spiked steel whip, #456 densinium ×3); lava lump 22093 is used in 13 recipes
(including #2, #10 fire blade, #19, #70, #82, #96, #102, #111). Steel broadsword 20007 is used in
1 recipe (#3). Every link is asserted by the test.

---

## Measurements (real denominators)

| Measure | Verified | Denominator | Notes |
|---|---:|---:|---|
| Identified items | 1,178 | 1,178 itemname records | 944 / 944 equipment rows + 234 / 234 tools; combined 1,423 / 1,423 slots identified by id (1,178 named + 245 unnamed) |
| Verified item fields | 13 | 28 documented item/equipment field definitions | 12 Corroborated, 2 Unknown, 1 Conflicting legacy sell rule (see ledger below) |
| Verified recipes | 470 | 470 recipe rows | result, ingredient ids/counts, success, category Verified on 470/470; subtype 469/470; book link 327/470; unknown field columns 0/5 Verified (5 Unknown) |
| Verified shop links | 559 | 559 non-empty shop item slots | 330 / 330 distinct sold items priced; 37 / 37 shop records; 37 / 37 shop-number-to-area bindings Verified via `<SHOP=n>` tags in scenario method-2 talks + maplist9 (0 Unknown); rate arithmetic Verified (`floor(rate × buy / 100)`, two 500% shops); sell payout = raw `+0x06` Verified |
| Verified recipe-book links | 345 | 345 book→recipe placements | 327 / 327 distinct taught recipes exist in `recipe_en`; 54 / 54 recipe book numbers resolved, 4 doubled shelves; 143 / 470 recipes untaught |
| Semantic action regression | 22 | 22 ROM assertions | `Invoke-DqixSemanticActionsRegression.ps1` passes (copper sword 252/252, lightning conductor 252/375, herb 255/255, wing 398/398, 234 tools); no field name/type change |
| Item price regression | 18 | 18 proof rows | `Invoke-DqixItemPrices.ps1` passes (1,178 records, 849 priced, 329 code 0); proof table corrected |
| Regression checks | 128 | 128 ROM assertions | plus 1 committed-index equality check in verify mode (129); `-WriteIndex` regenerates index; semantic and itemprice checks are separate above |

### Item/equipment field ledger (28 definitions)

| # | Field | Class |
|---:|---|---|
| 1 | item id | Verified |
| 2 | singular name | Verified |
| 3 | plural name | Verified |
| 4 | grammar word | Unknown |
| 5 | category (table + itemsort) | Verified |
| 6 | subtype (itemsort v4) | Verified |
| 7 | bag order | Corroborated |
| 8 | alphabetical rank | Corroborated |
| 9 | sell price word (+0x06) | Verified |
| 10 | buy code/literal (+0x08) | Verified |
| 11 | derived buy price | Verified |
| 12 | action words (+0x00/+0x02) | Verified |
| 13 | action meaning/ordering | Corroborated |
| 14 | rarity bits (+0x15 bits 1–3) | Corroborated |
| 15 | attack | Verified |
| 16 | defence | Verified |
| 17 | block chance | Verified |
| 18 | evasion | Corroborated |
| 19 | critical chance | Corroborated |
| 20 | deftness | Corroborated |
| 21 | agility | Corroborated |
| 22 | magical might | Corroborated |
| 23 | weapon kind | Verified |
| 24 | vocation mask | Corroborated |
| 25 | coup-de-grâce bonus | Corroborated |
| 26 | sex bits | Corroborated |
| 27 | stats raw words 0/1/2 | Unknown |
| 28 | legacy rule sell = buy/2 | Conflicting |

Totals: **Verified 13/28, Corroborated 12/28, Unknown 2/28, Conflicting 1/28.**

---

## Defects and conflicts

1. **`docs/specs/item-prices.md` and `tests/tables/itemprices/DqixItemPrices.cs` — Resolved (this
   follow-up).** The old rule `sell = buy/2` disagreed with the ROM on 114 of 849 priced rows. Both
   files now use sell = `+0x06` and buy = `+0x08` literal/code; the 18-row proof table and the six
   requested counterexamples are updated (copper sword 150/15, bamboo lance 85/8, oak staff 120/12,
   leather whip 95/48, hero spear 39,000/18,000, lightning conductor 15,800/7,800); plain clothes is
   30/3 (the old proof value 15 was wrong). The test passes 18/18 on the retail USA ROM.
2. **`docs/specs/items-table.md` — Resolved (this follow-up).** itemsort value 0 is the item id on
   1,178/1,178 records; combined `itemdt_en` has 1,423 records (1,178 named + 245 unnamed) with the
   944 stats entries, 100-byte gap, 245×32 extra block and 17,816-byte names block; the old "3,171
   slots" statement is corrected.
3. **`src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs` — Resolved (this follow-up).**
   `Actions0` and `Actions1` now read `rec+16` and `rec+18`; copper sword returns 252/252,
   lightning conductor 252/375, herb 255/255, wing 398/398. **No field name or type changed** (both
   remain `int`). Regression `Invoke-DqixSemanticActionsRegression.ps1`: 22/22 checks pass.
4. **No UI reach for recipes, alchemy, shops and recipe books.** Open: `DqixEquipmentItemPage` and
   the shell still have no recipe/alchemy/shop/book view (not touched in this follow-up; shell and
   rendering are out of scope).
5. **Duplication / missing shared readers.** Open: four test itemname/GPC readers and the semantic
   reader repeat logic; no shared library exists under `tests/`.
6. **Native consumer and shop rate — Resolved (this follow-up).** The USA ARM9 `GetItemBuyPrice` and
   overlay-3 `LoadShop`/`GetShopItemPrice`/buy-charge/sell-payout functions were BLZ-decoded and
   disassembled (§9). They prove buy code/literal pricing, `floor(rate × buy / 100)` ask with rate
   100/500, and raw `+0x06` sell payout unscaled by rate. The old "500% arithmetic Candidate" and
   "shop location bindings Corroborated only" are superseded: 37/37 bindings Verified by method-2
   scenario talk `<SHOP=n>` tags + maplist9; residual shop Unknowns are value 1, kind semantics
   (Corroborated only) and meta tags 0x65/0x64/0x66 (need consumer/schema evidence). USA has two
   500% shops vs EU wiki one (public count conflict; USA bytes win).
7. **`src/Dqix.Core` absent at b244752**; the audit could only cover `src/DqixDesktop` and
   `src/DqixLauncher` plus `tests/` and `data/`.

---

## Integration, next actions, blockers

- Deliverables on `work/agent4-items-2026-12-29`: accepted commit `deda5ad` plus this follow-up
  (spec fixes, semantic action fix and regression, corrected item-price test, shop handler and
  method-2 scenario evidence). No exe build, no full gate, no ROM writes, no ROM-derived assets
  committed; push to `gitlab-dqix` only, no merge.
- Remaining next actions (not defects in this piece): add recipe/alchemy/shop/book views if the UI
  owner wants them; classify the 245 unnamed combined item ids and the extra 245×32 block; resolve
  residual `shopdata1.bin` value 1 / kind semantics / header meta tags if a consumer or schema is
  found; pair `itemdrop2`/`itemplace2`/`itembtlprm` with items for drops/placement.
- Blockers: none. `src/Dqix.Core` is absent at this base; the two empty-member scenario packages
  (`D06G0.gp2`, `X04P0.gp2`) cannot be decoded by the reader and contain no members, but all 37
  shops have compliant tag evidence in other scenario packages.
