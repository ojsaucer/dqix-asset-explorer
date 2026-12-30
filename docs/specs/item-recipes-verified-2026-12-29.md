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
container offsets recorded in the universal inventory, decodes the GPC2 members itself (methods 0–3:
item tables use 0/1; chara archive metadata uses 1/3), asserts the verified fields and checks the
committed index.
Follow-up regression checks: `tests/tables/itemsrecipes/Invoke-DqixSemanticActionsRegression.ps1`
(22 checks, semantic `Actions0/1`) and `tests/tables/itemprices/Invoke-DqixItemPrices.ps1` (18 proof
rows, sell/buy formula). The shop handler and method-2 scenario tag evidence is documented in §9
with decoded hashes/addresses and scan counts; no ROM-derived data file was added.
This follow-up (accepted base `2cfac21`) adds USA handler proofs for shop stock loading/buying,
shop value 1, header meta tags 0x65/0x64/0x66, and alchemy chance/failure/recipe-book gate in
§9–§10. The index gains additive `shop_stock` and `alchemy_behavior` objects and additive `counts`
keys only; no existing key, field name or type changed.
Machine-readable index: `data/items-recipes/item-recipes-index.json` (numeric IDs and verified
fields only; item names, plurals, descriptions and book text stay in the ROM and are joined by ID at
run time). The index is deterministic; the test verifies it byte-for-byte after normalising line
endings, and `-WriteIndex` regenerates it.

Acceptance follow-up (base `8a49318`): the index adds per-item join fields on every item record
(`recipes_made`, `recipes_used`, `recipe_book_placements`, `shop_placements`) and a `success_range`
object on every recipe record. Existing keys and types are unchanged. The item/recipe regression
now runs 152 assertions in `-WriteIndex` mode (153 including the verify-mode committed-index check);
the semantic regression remains 22/22. No Avalonia shell or rendering file was edited.

Equipment Unknown follow-up (base `1dd1d7a`): the index adds per-item `style`, `style_status` and
`visual_effect` fields plus top-level `equipment_style` and `equipment_visual_effect` evidence
objects (additive; existing keys/types unchanged). The item/recipe regression now runs 157
assertions in `-WriteIndex` mode (158 including the verify-mode committed-index check); see §9.2.
The semantic regression remains 22/22. No Avalonia shell or rendering file was edited.

Archive asset-role follow-up (base `27822dc`): the index adds per-item `asset_role`,
`asset_role_status` and `asset_evidence` plus top-level `equipment_asset_roles` and additive
`counts` keys, all from the `chara_pc.gp2` / `chara_pd.gp2` member lists. Existing keys and types
are unchanged. The item/recipe regression now runs 161 assertions in `-WriteIndex` mode (162
including the verify-mode committed-index check); see §9.2. The semantic regression remains 22/22.
No Avalonia shell or rendering file was edited.

Tools and icon-coverage follow-up (base `b1ce7da`): the index updates every tool row to
`asset_role: "no_dedicated_model"`, `asset_role_status: "verified_archive_absence"` and adds per-tool
`tool_icon` objects plus top-level `tools_asset_roles` and additive `counts` keys, all from the
`chara_pc.gp2` / `chara_pd.gp2` member lists and the `data/ani` sprite file list. Existing keys and
types are unchanged. The item/recipe regression now runs 165 assertions in `-WriteIndex` mode (166
including the verify-mode committed-index check); see §9.2. The semantic regression remains 22/22.
No Avalonia shell or rendering file was edited.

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
containers newly decoded here are methods 0/1; the `chara_pc.gp2`/`chara_pd.gp2` member-list
checks in §9.2 also decode GPC2 metadata method 1 and table method 3.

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
| Word 0, words 1–2 | entry bytes 0–11 | Unknown (Style candidate) | raw words; 8 non-overlap rows carry word 0 bits 20–29, Noscar 18054 = 60; no decoded per-item Style field (§9.2) |
| Word 3 top bits / word 4 bits 12–15 | — | Unknown | raw |
| Word 5 bits 20–29 | wands/staves only | Unknown | set on 24 wand/staff rows per wiki; meaning not established |
| 100-byte gap | `64N..64N+100` | Unknown | not read |
| Item record visual selector | item record `+0x0C`, file offset `0x1C+32*record_index` | Verified | bits 0–9 male graphic, 10–19 female graphic, 20–27 record letter, 28–31 zero; decoded on all 944 equipment rows, 24 rows asserted, all 8 character-assembly models matched (§9.2) |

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
| 8 | chance stat case | Verified | 0 ×448 = fixed 100%; 1..7 ×22 on alchemiracle upgrade rows, selecting the protagonist stat read by `func_ov006_02153f24` (1 strength, 2 agility, 3 resilience, 4 deftness, 5 charm, 6 magical mending, 7 magical might; 8 max HP, 9 max MP also handled); counts 4, 3, 4, 3, 2, 3, 3; cases 8/9 unused |
| 9 | minimum chance percent (`minChance`) | Verified | 100 ×448, 10 ×17, 20 ×5; lower chance bound, not a fixed rate on the 22 upgrade rows |
| 10 | maximum chance percent (`maxChance`) | Verified | 100 ×448, 40 ×12, 50 ×10; upper chance bound |
| 11 | stat value at minimum chance (`statAtMin`) | Verified | 0 ×448, 300 ×22; at or below this stat the chance is field 9 |
| 12 | stat value at maximum chance (`statAtMax`) | Verified | 0 ×448, 999 ×17, 700 ×5; at or above this stat the chance is field 10 |
| 13 | unknown flag | Unknown | 0 ×131, 1 ×339; copied to struct `+0x10` bit20 but no verified alchemy handler reads it; needs consumer evidence |
| 14 | result category | Verified | matches itemsort category on 470/470 rows (categories counts: weapons 185, body 70, head 51, tools/items 31, shields 30, accessories 30, gloves 25, footwear 25, legwear 23) |
| 15 | result subtype | Verified (stored) | matches itemsort subtype on 469/470; mismatch #285 leather kilt id 16095: recipe subtype 16, itemsort subtype 17 |
| 16 | alchemiracle follow-up recipe | Verified | set on 22 base rows; each points to the upgrade recipe; all 22 links reciprocal with field 17 |
| 17 | fallback recipe | Verified | set on the 22 upgrade rows; all 22 point back to the base row |
| 18 | rank by type | Candidate | 470 distinct values in 1..471 (337 absent); value layout verified, display-order meaning Candidate |
| 19 | rank by name | Verified | 470 distinct values in 1..471 (233 absent); sorting by field 19 gives the same result order as itemsort value 2 (alphabetical rank) on 470/470 |

Index compatibility: existing recipe keys are unchanged; `success` (field 9) means minimum success
chance, and raw keys `unknown.v8`..`unknown.v13` stay in place though v8/v10/v11/v12 are now
Verified as chance stat, maximum chance, statAtMin and statAtMax; only v13 remains Unknown.

**Additive `success_range` for shell display.** Every recipe record also carries
`success_range: {min,max,fixed,stat,stat_id,stat_at_min,stat_at_max}`, derived from fields 8–12.
It gives the shell named values without reading `unknown.*`: `min` is field 9, `max` field 10,
`stat_id` field 8, `stat` the verified stat-case name (null for fixed rows), `stat_at_min` field 11,
`stat_at_max` field 12, and `fixed` is true when field 8 is 0. The 448 fixed rows have
`min=max=100`, `fixed=true`, `stat=null`, `stat_id=0`, thresholds 0. The 22 variant rows have
`fixed=false` and the real range. Regression checks every row (448 fixed + 22 variant) and the
three shell-sampled rows plus three more:

| Recipe | Result | Stat (field 8) | min..max | thresholds | Computed chance at min / mid / max |
|---:|---:|---|---|---|---|
| 18 (sampled) | 20029 | strength (1) | 10..40 | 300..999 | 10 / 25 / 40 at stat 300 / 650 / 999 |
| 35 (sampled) | 20523 | magical_mending (6) | 10..40 | 300..999 | 10 / 25 / 40 at stat 300 / 650 / 999 |
| 330 (sampled) | 12171 | resilience (3) | 10..50 | 300..999 | 10 / 30 / 50 at stat 300 / 650 / 999 |
| 51 (extra) | 19071 | deftness (4) | 10..40 | 300..999 | 10 / 25 / 40 at stat 300 / 650 / 999 |
| 307 (extra) | 16234 | magical_might (7) | 20..50 | 300..700 | 20 / 35 / 50 at stat 300 / 500 / 700 |
| 409 (extra) | 17417 | agility (2) | 20..50 | 300..700 | 20 / 35 / 50 at stat 300 / 500 / 700 |

Alchemiracle pairs (22 base rows point via field 16 to 22 variant rows that point back via field
17): base rows store chance stat 0 and 100/100 min/max; variant rows store min 10 (×17) or 20
(×5), max 40 (×12) or 50 (×10), statAtMin 300 (×22), statAtMax 999 (×17) or 700 (×5), and chance
stat 1..7. Variant rows have the same ingredient ids/counts as their base row and a distinct result;
categories of the 22 upgrade rows: weapons 12, body 3, gloves 2, footwear 2, shields 1, head 1,
legwear 1. Examples: #17 supernova sword → #18 hypernova sword (fallback 17, min 10%);
#34 split-pot poker → #35 red-hot poker (min 10%); #329 wonder helm → #330 heavenly helm (min 10%);
#408 sentient sandals (min 20%). None of the 44 pair rows is taught by any recipe book; the
learning source for the 22 base rows is Unknown (see §10). The 143 recipes not taught by any book
are distinct from the 327 taught (below). Chance formula, roll, failure result and recipe gate are
proven in §10.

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
| 1 | shop dialogue string-bank selector | Verified | 1..5 with counts 11, 6, 11, 8, 1; copied to RAM shop `+0x86e`, then LoadShop loads `data/bin/menu/str_s%02d.gp2` member `str_s%02d_<LG>.nat` with index `value1 - 1` (banks `str_s00`..`str_s04`) into the shop StringList at `+0xc`; see value-1 proof below |
| 2–19 | 18 item slots | Verified | 0 = empty, trailing only; 559 non-empty slots, 107 empty; every non-empty id joins itemname and has a non-zero buy code; 330 distinct items sold; 0 unpriced, 0 sell-word-zero |
| 20 | price rate | Verified | 100 ×35, 500 ×2; 500% shops are numbers 12 (12 items) and 34 (6 items); copied from record +0x28 to RAM shop +0x86c by `LoadShop_ov003_02174a80` and consumed by `GetShopItemPrice_ov003_02175898` |
| 21 | shop kind | Unknown (partitions Corroborated) | copied from record `+0x2a` to RAM shop `+0x870`; empirical partitions: 0 weapons-only (8 shops, category 0), 1 armour-only (10, categories 1–6), 2 tools/accessories (10, categories 7–8), 3 mixed (6), 4 weapons+armour (2), 5 mixed incl. tools (1); no USA consumer read of state `+0x870` was found, so runtime semantics stay Unknown and need a consumer or runtime trace |
| effective ask price = `floor(rate × buyPrice / 100)` | Verified | `GetShopItemPrice_ov003_02175898`: rate × buy then unsigned divide by 100; 100% = buy; 500% = 5 × buy; Dourbridge public list matches 12/12 rows (herb 8→40, magic water 500→2,500, bow tie 1,600→8,000); see handler proof below |
| sell payout = raw `+0x06` × quantity, capped at 9,999,999 gold | Verified | `func_ov003_02175d78` reads raw `ldrh r3,[r5,#0x1a]`, multiplies quantity, caps `0x98967f` minus gold; never reads shop+0x86c; rate does not scale payouts |
| header meta 0x65[0], 0x64[20], 0x66[37] | Verified | script opcodes: 0x65 = timestamp string offset 0 `2009/03/11 20:20:41`; 0x64 = date string offset 20 `090311`; 0x66 = int record capacity 37; see meta-tag proof below |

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

**Shop stock build and record → item-slot join (Verified).**

- `func_020725d8` linearly searches the 0x2c-stride shop-record array (capacity from tag 0x66 = 37)
  for the first signed short equal to the shop number returned by `func_0206f7f4(GetFacilityTags_0206f504(), 0)`.
  `LoadShop_ov003_02174a80` copies record `+0x04..+0x27` (18 signed shorts) to RAM `+0x848[0..17]`,
  maps slots `<= 0` to `-1`, zeroes `+0x836[0..17]`, and counts non-empty slots into `+0x835`.
  It sets `+0x834 = 0x63` (99), copies value 1 (`+0x02`) to `+0x86e`, rate (`+0x28`) to `+0x86c`,
  and kind (`+0x2a`) to `+0x870`.
- `021767ec` draws 6 rows per page from `+0x848[page*6 + row]` and `+0x835`; `021786bc` computes
  page count `(count + 5) / 6`; `02178548` selects a slot from `+0x848`. No handler writes `+0x848`
  again after LoadShop; `+0x836` is zeroed but never read or written elsewhere. Buy confirm
  `func_ov003_02178910` lines 589–659 reads chosen quantity `state+0x103c` (1..99), checks the 99
  bag/stack cap and gold, charges via `02175924` and adds the item via `02175cb0`; nothing decrements
  a slot count. Sell uses the bag path `0217599c` and is independent of stock.
- Therefore each non-empty slot is an **unlimited** item for sale; there is no per-slot quantity
  field, stock is not depleted by purchases, and the purchase amount cap is 99 per transaction.
  The **559 slots** are 559 non-empty shop-item entries (666 = 37 shops × 18 slots, 107 trailing
  empty slots). They cover 330 distinct items: 208 items are sold by exactly one shop, 122 by 2+
  shops, and no item repeats inside one shop. Multiplicity (shops selling the item → number of items):

| Shops selling item | 1 | 2 | 3 | 4 | 8 | 9 | 10 | 11 | 13 | 14 | 15 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Items | 208 | 89 | 22 | 3 | 1 | 1 | 1 | 1 | 1 | 1 | 2 |

  Widest distribution: items 22000 and 22019 in 15 shops; 22004 in 14; 22018 in 13; 22007 in 11;
  22015 in 10; 22257 in 9; 22010 in 8. Two pairs have identical full stock lists: shops **1 and 36**
  (18 items each) and shops **26 and 29** (12 items each); no other pair is identical.
- **Story/chapter and time-of-day variants:** no handler mutates a shop record or the copied slot
  list. Story or time changes select a different `<SHOP=n>` tag/shop number whose record is fixed.
  Shop 1's tags live in `C01C0/C01D0/C01E0` cell 021; shop 36's tags live in `C01C0/G0..Q0` cell 022
  (`C01C0/022_en` says "Only in the evenings"), and `C01Q0` adds post-game shops 35 (cell 023) and
  37 (cell 136). Shops 26 (`M12K0..Q0` cell 020) and 29 (`M13L0..Q0` cell 009) have equal lists in
  different towns. So stock cannot change by chapter within one shop number; story/time variants are
  separate records (which may hold equal or different lists). Which story flags activate each
  package/cell was not traced; that trigger schedule is Unknown.

**Value 1 proof (Verified).** `LoadShop` formats two strings with `value1 - 1`: overlay-3 bytes at
`0x02180b10` = `data/bin/menu/str_s%02d.gp2` and at `0x02180b2c` = `str_s%02d_<LG>.nat`, then calls
StringList `LoadFromFileEXT` into the shop's StringList at `+0xc`. `func_ov003_021760cc` reads that
same StringList (`arg0->unknown_c_`) for shop dialogue. Files `str_s00.gp2`..`str_s04.gp2` exist
(5 banks, values 1..5 map to `s00`..`s04`). **Proved: value 1 selects the shop dialogue string bank.**

**Header meta tags proof (Verified).** `shopdata1.bin` header is `[40 instructions, pool offset
3744, pool size 27, strings 2]`; pool bytes are `"2009/03/11 20:20:41\0"` and `"090311\0"`. The
instruction list starts with opcodes 0x65, 0x64, 0x66 (tag descriptor bytes pack two type bits per
param: type 0 = string pool offset, type 1 = int):

- **0x65** = one string param offset 0 → `2009/03/11 20:20:41`; handler `func_02072364` returns 1
  and ignores the arg (metadata table name at `02072620` includes `Timestamp`); **Proved: build
  timestamp metadata, no runtime effect.**
- **0x64** = one string param offset 20 → `090311`; handler `func_0207235c` returns 1 and ignores
  the arg (`02072618` includes `Date`); **Proved: date metadata, no runtime effect.**
- **0x66** = one int param 37; handler `func_0207236c` calls `func_020724f4(table, allocator, 37)`,
  allocates 37 records × 0x2c bytes and initializes each first short to `-1`; subsequent script
  parser `func_02072560` fills them from the 37 tag-0x67 records (22 int params each; defaults
  rate 100 / kind 0 if omitted, slot `-1` for absent/`<=0`), and `func_020725d8` searches those 37.
  **Proved: shop record capacity/count = 37.**

**Residual shop one-liners.** Shop record value 1: **Proved** (dialogue string-bank selector,
`str_s%02d.gp2` index `value1-1`). Header meta 0x65: **Proved** (timestamp metadata). Header meta
0x64: **Proved** (date metadata). Header meta 0x66: **Proved** (record capacity 37). Shop kind
`+0x2a`: **Unknown** — copied to RAM `+0x870` but no consumer read was found; empirical category
partitions are Verified only as correlations; needs a consumer branch or runtime trace.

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
Residual shop Unknowns (not location bindings): only shop kind semantics (copied to RAM `+0x870`,
no consumer found; partitions are Corroborated data only) and the untraced story/time trigger
schedule for package/cell tags. Value 1 and meta tags 0x65/0x64/0x66 are now Verified (§9 proofs).

### 9.1 Per-item join fields in the index — equipment join proof

The shell acceptance pass found 15 of 22 sampled Equipment rows with empty Recipes/Availability while
the Items record for the same id was complete. The old index had recipes, book shelves and shop
stock only as top-level arrays; item records carried no materialized joins. The index now adds four
additive fields to every one of the 1,178 item records, including all 944 equipment ids:

| Field | Type | Content |
|---|---|---|
| `recipes_made` | int[] | sorted recipe numbers whose result is this item |
| `recipes_used` | int[] | sorted recipe numbers using this item as an ingredient (deduplicated) |
| `recipe_book_placements` | object[] | `{book,recipe,file,map,case}` for each shelf placement teaching a made/used recipe; sorted and distinct |
| `shop_placements` | object[] | `{shop,slot,rate,kind}` for each shop slot selling this item; sorted by shop, slot |

Because the index has one record per item id, the equipment id record and the item id record are
the same record, so an equipment id now carries exactly the same four join arrays as its item id.
Existing item keys and types are unchanged. Total materialized links: 470 `recipes_made`, 1,267
`recipes_used`, 1,282 `recipe_book_placements`, 559 `shop_placements`; 681 items have a recipe or
book link. Before state was measured from `8a49318` (no join fields on any record); after counts are
from the regenerated index. All 22 sampled ids are equipment rows (`HasStats=true`, non-tool):

| Equipment ID | Before joins | After recipe links (made / used) | After book placements | After shop slots | Links restored |
|---:|---|---:|---:|---:|---:|
| 12170 | 0 (no fields) | 2 (1 / 1) | 0 | 0 | 2 |
| 12171 | 0 (no fields) | 1 (1 / 0) | 0 | 0 | 1 |
| 13001 | 0 (no fields) | 2 (1 / 1) | 2 | 1 | 5 |
| 15000 | 0 (no fields) | 0 (0 / 0) | 0 | 1 | 1 |
| 16094 | 0 (no fields) | 2 (0 / 2) | 2 | 1 | 5 |
| 17100 | 0 (no fields) | 0 (0 / 0) | 0 | 1 | 1 |
| 18000 | 0 (no fields) | 3 (1 / 2) | 2 | 0 | 5 |
| 18004 | 0 (no fields) | 8 (0 / 8) | 8 | 2 | 18 |
| 20004 | 0 (no fields) | 0 (0 / 0) | 0 | 2 | 2 |
| 20007 | 0 (no fields) | 2 (1 / 1) | 2 | 0 | 4 |
| 20024 | 0 (no fields) | 1 (0 / 1) | 0 | 0 | 1 |
| 20028 | 0 (no fields) | 2 (1 / 1) | 0 | 0 | 2 |
| 21000 | 0 (no fields) | 1 (0 / 1) | 0 | 1 | 2 |
| 21001 | 0 (no fields) | 1 (1 / 0) | 1 | 1 | 3 |
| 21009 | 0 (no fields) | 1 (0 / 1) | 0 | 0 | 1 |
| 12193 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| 13007 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| 13162 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| 15286 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| 16215 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| 16256 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| 17120 | 0 (no fields) | 0 (0 / 0) | 0 | 0 | 0 |
| **Total** | **0** | **26** | **17** | **10** | **53** |

15 rows carry links: 12 rows with 26 recipe links, 6 rows with 17 book placements, 8 rows with 10
shop slots; the other 7 rows correctly stay empty. New ROM assertions check the aggregate join
totals and every one of the 22 sampled row counts. The Avalonia Equipment record still needs Agent 3
to read/attach these additive fields by item id (shell and rendering were not edited here).

### 9.2 Equipment Style and visual effect (ROM evidence)

**Visual effect driver — Verified.** The field is the u32 at **item record offset `+0x0C`** (file
offset `0x1C + 32*record_index` in each `itemdt_<c>_en.nat` item member). Its layout:

| Bits | Meaning |
|---|---|
| 0–9 | male graphic number |
| 10–19 | female graphic number |
| 20–27 | record letter (ASCII code) |
| 28–31 | unused; 0 on all 944 equipment rows |

Proof: the 8 character-assembly sample items decode exactly to their known model bases through this
word, and the decoded number is read by `GetPreferredPackedField 0x020de234` and formatted into the
model/icon path by `0x02072e94` (existing native-behavior evidence). The index exports
`visual_effect` with `field_offset`, `file_offset`, `graphic_word`, `letter`, `graphic_male`,
`graphic_female`, `male_model` `p_<letter><nnn>`, `female_model`, `male_icon` `d_<letter><nnn>` and
`female_icon` for every item. All 944 equipment rows decode to the eight category letters:
`w` 268, `s` 45, `b` 183, `p` 85, `m` 132, `g` 78, `r` 101, `c` 52; bits 28–31 are 0 on all.
Eight assembly samples matched: rusty sword 20024 `p_w024`; rusty shield 21009 `p_s009`; Alefgard
helm 12193 `p_m193`; dragon warrior armour 13162 `p_b162`; dragon warrior gloves 15286 `p_g286`;
dragon warrior trousers 16256 `p_p256`; celestial shoes 17120 `p_r120`; strength ring 18000
`p_c000`. Fifteen more rows were checked against the raw record bytes (24 rows total): 8 weapons,
7 shields and 9 body rows; examples: copper sword 20004 word `0x07701004` male/female 4 -> `p_w004`;
soldier's sword 20005 `0x07701405` -> `p_w005`; steel broadsword 20007 `0x07701806` -> `p_w006`;
warrior's shield 21000 `0x07300000` -> `p_s000`; shell shield 21001 `0x07300401` -> `p_s001`;
tussler's top 13001 `0x06200401` -> `p_b001`; leather armour 13101 `0x06219465` -> `p_b101`;
Ragnar's armour 13193 `0x062304C1` -> `p_b193`; ascetic robe 13300 `0x0624B12C` -> `p_b300`.
The male and female numbers differ where the game has separate models: celestial suit 13007 has
male 7 -> `p_b007` and female 8 -> `p_b008`.

**Archive asset roles — Verified from `chara_pc.gp2` and `chara_pd.gp2` member lists.** For every
equipment row, the decoded male and female selectors `p_<letter><nnn>` were checked by exact member
name against the two USA player archives, read through the NDS FAT: `fat:6449` `chara_pc.gp2`
(SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`, 1,373 members) and
`fat:6450` `chara_pd.gp2` (SHA-256
`4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`, 1,385 members). Member names link
to the selector by exact base: field model `p_<letter><nnn>.nsbmd`, field texture
`p_<letter><nnn>.nsbtx`, menu model `d_<letter><nnn>.nsbmd`. The proof is exact membership in the
decoded archive member table, not name similarity or record order. The index emits per item
`asset_role`, `asset_role_status` and `asset_evidence` (`selector_bases`, `field_model_members`,
`field_texture_members`, `menu_model_members`), plus top-level `equipment_asset_roles` and additive
`counts` keys. Roles on all 944 equipment rows:

- `dedicated_model_present` 183: body rows (letter `b`); selector has `p_b<nnn>.nsbmd` in
  `chara_pc.gp2` and `d_b<nnn>.nsbmd` in `chara_pd.gp2` (the body slot has a model).
- `separate_geometry` 530: weapon/shield/head/legwear rows (letters `w`/`s`/`m`/`p`); selector has
  `p_<letter><nnn>.nsbmd` in `chara_pc.gp2` and `d_<letter><nnn>.nsbmd` in `chara_pd.gp2` (an added
  geometry model exists for the slot).
- `texture_only` 179: gloves/footwear rows (letters `g`/`r`); selector has only
  `p_g<nnn>.nsbtx` or `p_r<nnn>.nsbtx` in `chara_pc.gp2`, no `.nsbmd` there, and menu
  `d_<letter><nnn>.nsbmd` exists in `chara_pd.gp2`.
- `no_dedicated_model` 52: accessory rows (letter `c`); no `p_c<nnn>.*` member in `chara_pc.gp2`
  and no `d_c<nnn>.*` member in `chara_pd.gp2` (absence checked on both archives).

Unknown 0. The rule is asserted on all 944 rows (counts, member presence/absence, 892 menu models)
and on 32 new rows across all 8 letter classes (4 each), checked by exact name against the archive
member lists: w 19050/20103/20402/20619 -> `p_w050`/`p_w101`/`p_w402`/`p_w618`; s
21004/21092/21281/21298 -> `p_s004`/`p_s092`/`p_s281`/`p_s298`; b 13000/13161/13301/13515 ->
`p_b000`/`p_b161`/`p_b301`/`p_b515`; p 16093/16216/16243/16290 -> `p_p093`/`p_p216`/`p_p243`/
`p_p290`; m 12180/12296/12432/12797 -> `p_m180`/`p_m295`/`p_m313`/`p_m797`; g
15001/15023/15042/15108 -> `p_g001`/`p_g023`/`p_g091`/`p_g105`; r 17091/17119/17179/17395 ->
`p_r091`/`p_r119`/`p_r179`/`p_r391`; c 18001/18014/18027/18043 -> `p_c001`/`p_c014`/`p_c027`/
`p_c043`. These 32 rows were not used in the 8 assembly samples or the 24 selector-byte rows.

**Tool archive roles and icon coverage — Verified from `chara_pc.gp2`, `chara_pd.gp2` and `data/ani`.**
Tool rows use the same selector check with letter `i`: every tool selector is `p_i<nnn>`, checked by
exact member base in both 3D model archives. `chara_pc.gp2` and `chara_pd.gp2` have **0** `p_i`
members and **0** `d_i` members, so all 234 tool rows get `asset_role: "no_dedicated_model"` and
`asset_role_status: "verified_archive_absence"` (Unknown 0). Tool art is **2D sprite icons in
`data/ani`**, read as loose NDS FAT files through the FNT path list (7,481 named paths; 240
`d_i<nnn>.spr` sprites). Each tool item carries `tool_icon` with `archive`, `member`, `status`,
`file_id` and `nearest_members`. Coverage: **232 / 234** tool rows resolve their icon member in
`data/ani`; **2** are absent: tool 22125 `d_i125.spr` and tool 22126 `d_i126.spr`. Neither name is
present under a different name: no FNT path contains `i125` or `i126`. Closest neighbours by
number: for `d_i125.spr` `d_i124.spr`, `d_i123.spr`, `d_i127.spr`, `d_i122.spr`, `d_i128.spr`; for
`d_i126.spr` `d_i127.spr`, `d_i124.spr`, `d_i128.spr`, `d_i123.spr`, `d_i129.spr`. Eight `d_i`
sprites are **present but not referenced by any item**: `d_i127.spr`, `d_i128.spr`, `d_i215.spr`,
`d_i236.spr`, `d_i245.spr`, `d_i248.spr`, `d_i252.spr`, `d_i254.spr`. Present samples checked by name:
tool 22000 `d_i000.spr` FAT file 384, tool 22124 `d_i124.spr` FAT file 491, tool 22129 `d_i129.spr`
FAT file 494. Unknown 0; no missing icon is replaced with a guess.

**Style — documented fact; no per-item value in the item rows.** No per-item Style/charm value exists
in the `itemdt` item records or in the equipment stats rows. Style (charm) is a character stat in the
level-table column 5 (`str_sta` status order: charm; alchemy stat id 5). The static item fields
verified in §3 are attack, defence, block, evasion, critical, deftness, agility, magical might,
weapon kind, vocation mask, coup bonus and sex bits; no Style field is among them. Equipment rows
keep `style: null` and `style_status: "no_per_item_value"` (tools: `"not_equipment"`), and the
top-level `equipment_style` object records this fact and its trace target. Residual raw candidate:
8 non-overlap rows set stats word 0 bits 20–29; Noscar 18054 (`seriously supplements style`) stores
60 there. Word 0 is an unverified raw word; the runtime item record begins at word 3 (`0x020dd4c4`
proof), so this candidate is not a decoded item field and is not asserted as Style. If a later pass
must resolve it, trace **`0x02083e28`** (ARM9, size `0xc3c`, stat recompute) and reads of equipment
stats **word 0 bits 20–29** from the stats table; no value is guessed here. Assertion counts: 944
style rows remain null; 8 candidate rows and Noscar = 60 are asserted only as a trace lead.

---

## 10. Alchemy behaviour — USA handler proof

**Chance formula.** `func_ov006_02153f24` returns 100 when recipe field 8 is 0. Otherwise it reads
the protagonist stat selected by field 8 and computes
`var1 = (int)(((float)stat - statAtMin) * ((maxChance - minChance) / (statAtMax - statAtMin))) + minChance`
using fields 9–12, then clamps to 0..100 and finally clamps `<= minChance` to `minChance` and
`>= maxChance` to `maxChance`. Stat cases read protagonist `unknown_150_` (the `PartyMemberData`
stats seen in `func_02083e28`): 1 strength, 2 agility, 3 resilience, 4 deftness, 5 charm,
6 magical mending, 7 magical might, 8 max HP, 9 max MP. **No rank, skill, vocation, recipe count,
alchemy level or random value is read by this chance function**; rank fields 18/19 are not used.
The formula is asserted in the regression for recipe #2 (fixed 100) and samples of #18
(10/25/40 at stat 300/650/999) and #307 (20/35/50 at stat 300/500/700).

**Alchemiracle flow and roll.** The alchemy state machine `func_ov006_0215cc70` selects a recipe by
ingredients (`15fd60` → `02071da4`, batch count `+0x387`) and, in state 5, checks base row field 16
(`variantRecipeId`) > 0. If present it computes the chance of the **variant** recipe (overwriting
the initial 100 from the base row), rolls `NextRandomMax(GetBTRandom(), 10000) / 100 < chance`
(integer 0..99 vs chance percent), and sets success bit `0x40`. `func_ov006_0215a384` then loads
the **variant result** on success or the **base result** on failure into `state+0x17c`. If field 16
is 0 (normal recipe), state 5 skips the roll and goes through state 0x96 → 0x65 → 0x66 to craft the
base result directly. Success/failure therefore only exists for the 22 base alchemiracle rows.
The 470 rows split into 22 base alchemiracle rows (roll their variant's chance), 22 variant rows
(hidden from the menu because `baseRecipeId > 0` via sort helpers `0207214c`/`0207218c`), and 426
ordinary rows fixed at 100% with no roll. The 448 rows storing chance stat 0 are those 426 ordinary
rows plus the 22 base rows.

**Failure consumption and state.** `func_ov006_0215759c` adds `batchCount` result items
(`AddItem_0207d300`) and removes each ingredient (`RemoveItemFromBagsOrHeldItems`) for the recipe
counts 1/2/3, `batchCount` times; it takes **no success flag**, and is called from both the normal
craft state 0x66 and the variant confirm state 0xc. Therefore a variant failure consumes the
ingredients and yields the base result; success yields the variant result; both consume the same
ingredients. Cancel returns before `0215759c` and consumes nothing.

**Recipe state updates.** `func_ov006_02153cbc` sets `isMade=1, isKnown=1` on `arg1` and, if `arg2 > 0`,
sets `isKnown=1` on `arg2`; state is stored per recipe in GameState as `recipeId<<2 | isMade<<1 |
isKnown` (`GetAlchemyRecipeStates_020ac2d4`/`SetAlchemyRecipeStates_020ac104`). On variant success:
arg1 = variant recipe (made+known), arg2 = base recipe (known); on variant failure: arg1 = base
recipe (made+known), arg2 = -1; on normal craft: arg1 = recipe (made+known), arg2 = -1.

**Recipe book gate.** Unknown recipes are shown with placeholder string id 0x25 in the menu
(`func_ov006_0215f7e8` lines 166–186 via `02153c6c` state lookup), but confirm `func_ov006_0215dee8`
lines 243–248 returns immediately when `isKnown` is false, so an unknown recipe cannot be brewed.
Bookshelf interaction `func_ov017_021ac3b0` loads the book text script (`021acc8c`); for a recipe
book (`unknown_14_ == 1`), when global flag `0x777` is set and once-flag `0x114c + bookId` is clear,
it sets `isKnown=1` for each of its `unknown_16_` recipe ids (`unknown_c_` array) and then sets the
once flag. Global flag `0x777` is set unconditionally when the alchemy menu initializes
(`func_ov006_02157a60`, called from `func_ov017_021b1564`/menu init), so books teach only after the
alchemy menu has been opened once. Separately, main trigger action `0x0a1` (161) in
`func_02061c04` lines 802–813 marks a recipe `isKnown=1`; that is an alternate event/quest path.
All 58 shelf placements teach 327 distinct recipes, and **none of the 44 alchemiracle/fallback
rows is taught by any book**.

**Remaining alchemy Unknowns.** (1) Recipe field 13 (`+0x10` bit20) has no verified consumer.
(2) The learning source of the 22 base alchemiracle rows is not proven: no recipe book teaches
them and the trigger scripts were not exhaustively traced; needs script/initial-state evidence.
(3) Which of the 143 untaught recipes are learned by trigger action 0x0a1, events, or start state
is not exhaustively mapped. (4) The random generator seed/state behind `GetBTRandom` is not
specified here; the roll expression and 0..9999 bound are proved, not a deterministic sequence.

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
| `recipe_en` | fields 13 (struct `+0x10` bit20, no consumer found) and rank-by-type display order meaning (values verified); learning source of the 22 base alchemiracle rows and the 143 untaught recipes not exhaustively mapped. Fields 8–12 are Verified (§7/§10). |
| `htana` books | map id meanings and shelf/case numbering (Candidate); plain-book text variations; book flag RAM address (not checked) |
| `shopdata1.bin` | shop kind semantics (copied to `+0x870`, no consumer found; category partitions Corroborated only) and story/time package trigger schedule (not traced). Value 1 and meta tags 0x65/0x64/0x66 are Verified with stock/rate/payout/tag bindings (§9). |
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
| Verified recipes | 470 | 470 recipe rows | result, ingredient ids/counts, category Verified on 470/470; subtype 469/470; book link 327/470; fields 8/10/11/12 chance inputs Verified, field 13 Unknown (4 Unknown items remain: field 13, rank-by-type display-order meaning, untaught learning map, RNG sequence; see §10) |
| Verified alchemy behaviour | 22 / 22 | 22 alchemiracle base+variant pairs | chance formula, stat cases 1..9 mapping, 0..99 vs chance roll, failure consumes ingredients and yields base result, success yields variant result; 44 / 44 pair rows untaught by books; 22 / 22 variant rows share base ingredients and have distinct results |
| Verified shop links | 559 | 559 non-empty shop item slots | 330 / 330 distinct sold items priced; 208 in one shop / 122 in 2+; 0 duplicate within a shop; identical lists 1=36, 26=29; 37 / 37 shop records; 37 / 37 shop-number-to-area bindings; rate arithmetic Verified (`floor(rate × buy / 100)`, two 500% shops); sell payout = raw `+0x06`; stock unlimited with no slot quantity; value 1 string bank, meta 0x65/0x64/0x66 Verified; kind semantics Unknown |
| Verified recipe-book links | 345 | 345 book→recipe placements | 327 / 327 distinct taught recipes exist in `recipe_en`; 54 / 54 recipe book numbers resolved, 4 doubled shelves; 143 / 470 recipes untaught |
| Semantic action regression | 22 | 22 ROM assertions | `Invoke-DqixSemanticActionsRegression.ps1` passes (copper sword 252/252, lightning conductor 252/375, herb 255/255, wing 398/398, 234 tools); no field name/type change |
| Item price regression | 18 | 18 proof rows | `Invoke-DqixItemPrices.ps1` passes (1,178 records, 849 priced, 329 code 0); proof table corrected |
| Per-item join proof | 22 / 22 sampled equipment rows | 15 rows with links: 26 recipe, 17 book, 10 shop = 53 links materialized; 7 rows empty; 4 join fields on all 1,178 item records (944 equipment) |
| Success range proof | 6 / 6 sample rows | 3 shell-sampled (#18, #35, #330) + 3 extra (#51, #307, #409); 470 / 470 records carry `success_range` (448 fixed, 22 variant) |
| Visual effect driver | 944 / 944 equipment rows | one `visual_effect` object per item; 24 rows asserted across 8 weapons, 7 shields and 9 body pieces; all 8 character-assembly sample models matched; bits 0–9 male, 10–19 female, 20–27 letter, 28–31 zero |
| Style finding | 944 / 944 equipment rows | no per-item Style field in `itemdt` item/stats rows; all rows `style: null`; raw candidate Noscar word0 bits20–29 = 60 and 8 candidate rows recorded as trace lead only; trace target `0x02083e28` |
| Archive asset roles | 944 / 944 equipment rows | dedicated_model_present 183, separate_geometry 530, texture_only 179, no_dedicated_model 52, Unknown 0; `chara_pc.gp2` 1,373 and `chara_pd.gp2` 1,385 members hashed and checked; 32 new rows across all 8 letters checked by exact member name; 8 assembly samples and 24 selector rows preserved |
| Tool asset roles and icon coverage | 234 / 234 tool rows | no_dedicated_model 234, Unknown 0 (`0 p_i` and `0 d_i` members in `chara_pc.gp2`/`chara_pd.gp2`); `data/ani` FNT/FAT holds 240 `d_i<nnn>.spr` sprites; icons 232 present, 2 absent (`d_i125.spr`, `d_i126.spr`), 8 present but unreferenced; nearest neighbours and present samples asserted |
| Regression checks | 165 | 165 ROM assertions | plus 1 committed-index equality check in verify mode (166); `-WriteIndex` regenerates index; semantic and itemprice checks are separate above |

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
| 29 | visual selector item record +0x0C | Verified |
| 30 | per-item Style value | Not applicable (no per-item field; character stat recomputed at runtime `0x02083e28`) |
| 31 | archive asset role (selector member check) | Verified (944 / 944 equipment rows; 183 dedicated_model_present, 530 separate_geometry, 179 texture_only, 52 no_dedicated_model, 0 Unknown) |
| 32 | tool asset role and icon coverage | Verified (234 / 234 tools: no_dedicated_model 234, Unknown 0; 232 icons present, 2 absent, 8 unreferenced) |

Totals on the original 28 definitions: **Verified 13/28, Corroborated 12/28, Unknown 2/28,
Conflicting 1/28.** Added definitions 29 (visual selector), 30 (per-item Style), 31 (asset role) and
32 (tool asset role/icon coverage) are Verified, Not applicable, Verified and Verified; adjusted
32-definition totals: **Verified 16/32, Corroborated 12/32, Unknown 2/32, Conflicting 1/32, Not
applicable 1/32.**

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
6. **Native consumer, shop rate and residual shop fields — Resolved (this follow-up).** The USA
   ARM9 `GetItemBuyPrice` and overlay-3 `LoadShop`/`GetShopItemPrice`/buy-charge/sell-payout
   functions were BLZ-decoded and disassembled (§9). They prove buy code/literal pricing,
   `floor(rate × buy / 100)` ask with rate 100/500, raw `+0x06` sell payout unscaled by rate,
   unlimited stock copied from 18 record slots (no quantity/decrement), value 1 selecting the
   `str_s%02d.gp2` dialogue bank, and meta tags 0x65 timestamp / 0x64 date / 0x66 record capacity.
   Shop kind `+0x2a` remains Unknown (copied to RAM `+0x870`, no consumer read found; category
   partitions are Corroborated only). USA has two 500% shops vs EU wiki one (public count conflict;
   USA bytes win).
8. **Alchemy behaviour — Resolved (this follow-up).** USA overlay-6/17 and ARM9 handlers prove the
   interpolation chance formula and stat mapping, 0..99 random roll against variant chance, failure
   consuming ingredients and yielding the base item, success yielding the variant item, and the
   `isKnown` recipe-book gate with bookshelf flag 0x777; see §10. Remaining Unknowns are field 13,
   the learning source of the 22 base alchemiracle rows, the full untaught-recipe learning map, and
   the RNG sequence behind `GetBTRandom`. Index changes are additive only (`shop_stock`,
   `alchemy_behavior`, four new `counts` keys); no existing field must change for the Items UI.
7. **`src/Dqix.Core` absent at b244752**; the audit could only cover `src/DqixDesktop` and
   `src/DqixLauncher` plus `tests/` and `data/`.
9. **Acceptance follow-up: equipment join exposure and variant success range — Index part
   resolved (this follow-up).** The index now materializes per-item recipe/book/shop joins on every
   item record (all 944 equipment ids included) and exposes `success_range` on every recipe record;
   both changes are additive. The 22-row before/after counts are in §9.1 and the six-row range
   proof is in §7. The Avalonia shell still needs Agent 3 to read/attach these fields to Equipment
   detail records and display the range; shell and rendering files were not edited here.
10. **Equipment Style, visual effect and archive asset roles — Index part resolved (§9.2).** The index
    now carries the verified visual selector decoded from item record `+0x0C` for all 944 equipment
    rows (`visual_effect`, 24 asserted rows across weapons/shields/body, 8 assembly models matched)
    and documents Style as no per-item field in `itemdt` rows (`style: null`, `style_status`), with the
    unverified Noscar word0 candidate left Unknown. Archive asset roles are now verified on all 944
    equipment rows from exact member names in `chara_pc.gp2`/`chara_pd.gp2` (183
    dedicated_model_present, 530 separate_geometry, 179 texture_only, 52 no_dedicated_model, 0
    Unknown); 32 new rows across all 8 letter classes are asserted by name and the member lists are
    hashed. No shell or rendering edit; Agent 3 can consume the additive fields by item id.
11. **Tool icon absences and tool asset roles — Index part resolved (§9.2).** All 234 tool rows now
    carry `asset_role: "no_dedicated_model"` and `asset_role_status: "verified_archive_absence"`
    from exact selector checks (`p_i<nnn>` has 0 members in `chara_pc.gp2` and 0 `d_i<nnn>` members
    in `chara_pd.gp2`). Tool art is 2D icon sprites in `data/ani`. Coverage is 232 / 234 present and
    2 absent: `d_i125.spr` (tool 22125) and `d_i126.spr` (tool 22126); no FNT path contains `i125`
    or `i126`, so neither is present under another name. Nearest neighbours and the 8 present but
    unreferenced `d_i` sprites are recorded and asserted. The app missing-icon state is real archive
    absence; no member was invented. No shell or rendering edit.

---

## Integration, next actions, blockers

- Deliverables on `work/agent4-items-2026-12-29`: accepted commits `2cfac21`, `8a49318`,
  `1dd1d7a`, `27822dc` and `b1ce7da` plus this tools/icon follow-up (additive per-tool `tool_icon`,
  `asset_role`/`asset_role_status` for tools, top-level `tools_asset_roles` object, archive
  assertions on `chara_pc.gp2`/`chara_pd.gp2` and `data/ani`; regenerated index). No exe build, no
  full gate, no ROM writes, no ROM-derived assets committed; push to `gitlab-dqix` only, no merge.
- Equipment residual blocker: resolving the raw Noscar Style candidate needs a runtime trace of
  `0x02083e28` and equipment stats word 0 bits 20–29. Archive asset roles are closed for all 944
  equipment rows and all 234 tool rows (0 Unknown); no value was guessed. The two absent tool icons
  are archive absence, not an unknown.
- Remaining next actions (not defects in this piece): Agent 3 wires the additive per-item joins to
  Equipment detail records and displays `success_range` in the shell; add recipe/alchemy/shop/book
  views if the UI owner wants them; classify the 245 unnamed combined item ids and the extra
  245×32 block; resolve shop kind semantics (needs USA consumer read of `+0x870` or runtime trace),
  recipe field 13, learning source of the 22 base alchemiracle rows, and the story/time package
  trigger schedule; pair `itemdrop2`/`itemplace2`/`itembtlprm` with items for drops/placement.
- Blockers: none. `src/Dqix.Core` is absent at this base; the two empty-member scenario packages
  (`D06G0.gp2`, `X04P0.gp2`) cannot be decoded by the reader and contain no members, but all 37
  shops have compliant tag evidence in other scenario packages.
