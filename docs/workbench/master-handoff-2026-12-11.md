# Handoff to the master, 2026-12-11

Five rules in master-owned files refuse resources that the bytes can already support. Each entry
gives the file, the rule to change, and the test that proves the change. The measurements behind
them are in `docs/workbench/rule-gaps-2026-12-11.md` (harness `tests/perfile/DqixRuleGaps.cs`,
run on the retail ROM, exit 0).

These unlock reachable resources, so they go ahead of cosmetic work.

## 1. LZ10 wrapper: 478 animation members

- **File:** `DqixAllFilesBrowser.cs`, `Nns` (around line 2207).
- **Rule:** remove the refusal "declared decoded size does not exceed the packed length". Accept a
  decoded size that is positive and bounded (4 MiB was the test bound), then check the decoded
  bytes carry a valid G3D header (`BTA0`/`BCA0`/`BMA0`, one section, section offsets in range).
- **Why:** 478 members (467 `.nsbta`, 10 `.nsbca`, 1 `.nsbma`, in 247 `.amdj`) are stored-byte
  LZ10 streams with no gain: 469 shrink-negative, 9 equal. All 478 decode to a valid G3D header.
- **Test:** `tests/perfile/Invoke-DqixRuleGaps.ps1` rule 1 reports 478 of 478 decoded and
  exported, 1,009,348 B. After the change, the app's own structure check must return the same 478.
  A ROM-free unit test for the new wrapper rule should land with the change.

## 2. PAC names: 342 chains, 1,471 members

- **File:** `DqixGraphics.cs`, `IsPac` and `ReadPac`.
- **Rule:** accept a NUL-terminated 64-byte name field of printable ASCII **or valid Shift-JIS
  lead+trail pairs**. Retail PAC names are Shift-JIS. Keep the existing chain checks (80-byte
  header, aligned step, terminator) and accept zero padding after the terminator.
- **Why:** 342 PAC chains are refused only by the ASCII test. The chain reads with 3 to 18 members.
- **Test:** `Invoke-DqixRuleGaps.ps1` rule 2: 342 chains, 1,471 members, 413 distinct payloads,
  7,484,900 B. The other 2 of the 344 census rows are empty GPC2 headers (28 B, count 0) and are
  not PAC chains.

## 3. `.bmmp` is minimap data: 283 occurrences

- **File:** `DqixAllFilesBrowser.cs`, `FamilyOf` (around line 3284).
- **Rule:** label `.bmmp` as `minimap`, not `script`.
- **Why:** 283 occurrences are minimap tables. 178 fit `count x 16` bytes; the other 105 have no
  proved layout and keep a named cause.
- **Test:** `Invoke-DqixRuleGaps.ps1` rule 3: 283 occurrences, before 0 in `minimap`, after 283.

## 4. `.sadl` text: the fourth sound-defines file

- **File:** `DqixAllFilesBrowser.cs`, the `sound-defines` case (around line 2333).
- **Rule:** accept a text file whose first line starts `#pragma` as well as `#define`.
- **Why:** `data/data/sound/sound_data.sadl` starts `#pragma once` and includes `bgm.sadl`. It is
  readable text, refused by a `#def` test.
- **Test:** `Invoke-DqixRuleGaps.ps1` rule 4: 4 of 4 readable, 0 failing.

## 5. Two proved containers: 7 files

- **File:** `DqixAllFilesBrowser.cs`, `Package` (around lines 2230-2248), plus a case in the
  structure check.
- **Rules:**
  - **count+offset container** (5 `data/data/tmap/param.pac!p_50*.dat`): u32 count 17, then 17
    ascending offsets from byte 4, payload from byte 72; 85 entries in total. Add the case and a
    structure-check branch.
  - **4-byte prefix before a GPC1** (2 files, `ev99_liner.gp1`, `ev99_ship.gp1`): the prefix
    decodes as method 1 (9,772 B and 10,756 B), then a GPC stream that decodes to `GPC1` with 2
    members each. Add the case.
- **Test:** `Invoke-DqixRuleGaps.ps1` rule 5: 5 containers, 85 entries, 2 prefixed GPC1s, all
  proved. The PAC structure-check case requested earlier is still needed for the 127 `.pac` files.

## Registry and gate request

`tests/audio/Test-DqixSoundEffectAudit.ps1` is ROM-free (13 checks, PASS, exit 0). Please add it to
`tests/registry.json` as a `rom-free` entry with `Gate: true`, and to
`Test-DqixPublicReadiness.ps1` with its PASS evidence. It needs no ROM and no workspace.

None of this turn's new scripts is a root `Test-Dqix*.ps1`, so the registry needs no other change.
The table and reader drivers need the ROM and stay outside the gate:

- `tests/perfile/Invoke-DqixRuleGaps.ps1`, `tests/perfile/Invoke-DqixPerFilePass.ps1`
- `tests/readers/script/Invoke-DqixScriptShapes.ps1`
- `tests/readers/battleaction/Invoke-DqixBattleActionTable.ps1`
- `tests/readers/event/Invoke-DqixEventScript.ps1`
- `tests/tables/*/Invoke-Dqix*Table.ps1`

## Columns for the viewer

As reported for items, equipment, monsters, alchemy, quests, and now prices and battle actions:

- Items: `item_id, name, plural, grammar, raw_0x10, name_offset, plural_offset, record_index, source_path`.
- Prices: `item_id, name, category, buy_price, sell_price, record_index, source_path`.
- Equipment: `category, entry_index, name, attack, defence, block_chance_tenth_pct, evasion_tenth_pct,
  critical_tenth_pct, deftness, agility, magical_might, weapon_kind, vocations_mask, coup_bonus,
  male_allowed, female_allowed, raw_word_0, raw_word_1, raw_word_2`.
- Monsters: `monster_number, name, code, level, family, metal, kind, radius_1024, height_fx32,
  battle_size_4096, hp, mp, attack, defence, agility, experience, gold, drop_1, drop_2,
  drop_chance_step_1, drop_chance_step_2, resistances_21`.
- Alchemy: `recipe_number, result_item_id, result_name, ingredient_1_id, ingredient_1_name,
  ingredient_1_count, ingredient_2_id, ingredient_2_name, ingredient_2_count, ingredient_3_id,
  ingredient_3_name, ingredient_3_count, success_percent, result_category, result_subtype,
  alchemiracle_recipe, fallback_recipe, rank_by_type, rank_by_name`.
- Quests: `quest_number, name, text_1 ... text_11`.
- Battle actions: see `docs/specs/battle-action-table.md`; the summary table is
  `action_file, section, record_index, tag, value_count, values, string_pool_offset`.
