# Canonical item index contract (2026-12-29)

File: `data/items-recipes/item-recipes-index.json` on `work/agent4-items-2026-12-29`.

**Source rule:** this index is the one canonical source for item, recipe, shop and
equipment/tool metadata. Do not copy, fork or overwrite it. Agent 3's shell must read this
file from the release branch and tolerate the fields below. The Agent 3 copy is an older
subset (755,780 bytes, 152 assertions); the canonical index is 1,377,715 bytes with 165 assertions.

## Top-level fields

- `schema` — `"dqix-item-recipes-index-1"`
- `generated` — generation date string
- `branch` — source branch name
- `rom_sha256` — source USA ROM SHA-256
- `note` — numeric/verified-only note
- `counts` — object of all item/recipe/shop/asset-role counts
- `categories` — array of 9 category objects (`letter`, `name`, `count`, `table_offset`, `table_size`, `member`)
- `items` — array of 1,178 item objects
- `recipes` — array of 470 recipe objects
- `recipe_books` — array of 58 book-shelf placement objects
- `shops` — array of 37 shop objects
- `shop_stock` — object of shop-stock and purchase facts
- `alchemy_behavior` — object of alchemy chance and alchemirable facts
- `equipment_style` — object of Style finding and trace target
- `equipment_visual_effect` — object of visual selector/graphic-word rule and samples
- `equipment_asset_roles` — object of equipment archive roles
- `tools_asset_roles` — object of tool archive roles and icon coverage
- `validation` — object of independent item/recipe/shop spot checks

## Per-item fields

- `id`, `cat`, `record` — item id, category letter, record index
- `sell` — **ROM sell price: raw `u16` at item record `+0x06`; not `buy / 2`**
- `code`, `buy` — raw `+0x08` buy code and decoded buy price (`-1` when code is `0`, no shop buy price)
- `sort_category`, `subtype`, `bag_order`, `alpha_rank`
- `attack`, `defence`, `block`, `evasion`, `critical`, `deftness`, `agility`, `magical_might`
- `weapon_kind`, `vocations_mask`, `coup_bonus`, `male`, `female`
- `style`, `style_status`
- `visual_effect` — object (`field_offset`, `file_offset`, `graphic_word`, `letter`, `male_graphic`, `female_graphic`, `male_model`, `female_model`, `male_icon`, `female_icon`)
- `asset_role`, `asset_role_status`, `asset_evidence` — role string, status string, and object (`selector_bases`, `field_model_members`, `field_texture_members`, `menu_model_members`)
- `tool_icon` — null or icon evidence object
- `recipes_made`, `recipes_used`, `recipe_book_placements`, `shop_placements` — arrays

All arrays may be empty. Consumers must ignore unknown added fields and never write back a
subset. Proof rows in this index: copper sword `20004` sell `15`, bamboo lance `20500` sell `8`,
oak staff `20403` sell `12`, plain clothes `13005` sell `3`.
