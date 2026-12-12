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
## Reader families settled after the first handoff (2026-12-11, second pass)

**Data tables (303).** Not one structure: 70 file families. 167 read, 136 refused (74 with no
layout; the rest are item and monster files already specced). Two proved framings:

- `bstr` text, 125 files (`data/data/bin/bstr.gp2!bstr<NNN>_<lang>.nat`): 12-byte head, u32 number
  at +0x04 (matches the member name in 125/125), one NUL-terminated text at +0x0C, zero padding.
  Example `bstr503_en`: `//Zoma// Why do you struggle to live?<PAGE>`. Spec `docs/specs/bstr-table.md`.
- id/offset string bank, 42 files: head u32 count in bits 0-11, 8-byte entries `(u32 id, u32
  offset)`, text base `12 + 8K`, offsets relative to it. Families: ttlname0, ttlname1, actmsg
  (2,950), itm_mob (1,530), actexp (1,165), article, strbtl, qtutomsg, res, item_fn_div. Spec
  `docs/specs/string-bank.md`.

No layout yet for: itemexpl, strstd, skl_art, item_tmn, enchab, mon_trv1, mon_trv2, itemplace2,
itemdrop2, actdt_a/b, actdamage_a/b, actname, itembtlprm, tv, expadj, verinfo, mon_moddata,
mons_info2.

**Screen layers (38).** Layout proved on 38 of 38 (`LI5\0`, `NDS\0`, header 28, layer count at
+0x18 with 28-byte stride and `0x0C == 28 + 28 x count`, name block `32 x slots`, 16-bit tail).
9 distinct payloads. Spec `docs/specs/lia-screen-layer.md`. The 28-byte record has no named field
and the tail is not a layer index. Four questions for Agent 01 are in the spec: stride, name slots,
tail meaning, and which field is the sprite index.

**Effect tables (102, BEFF).** No layout proved and no second decoder written, by design. All 102
are `.beff` in `.chr` NARCs, 416 to 580 B, 79 are 456 B. A 32-byte prefix is byte-identical in all
102 (eight u32 words 36, 52, 100, 108, 132, 136, 144, 156) and a one-key value block starts at
+0x20 (2,667 positions holding 1, each followed by a finite float). No public source describes
BEFF. Raw members dumped to `%TEMP%\a03-effects\raw\` for A/B testing. Questions for Agent 01 are
in `docs/specs/beff-effect-table.md`.

**Param blocks (13).** `data/data/tmap/param.pac` (ROM 227,885,568, 31,748 B): 13 members
`p_500`-`p_508`, `p_511`-`p_514`, each 2,417 B. **99 records x 24 B** per file, 1,287 records total,
stride proved by a marker word `FF 00 00 00` at record +0x04 in 1,287 of 1,287 records, plus a
41-byte trailer in all 13. No field is named: no public source describes these blocks. Spec
`docs/specs/param-blocks.md`.

**Opcode and tag names.** `docs/workbench/opcode-names-2026-12-11.md` and the names table
`%TEMP%\a03-opcodes\opcode-names.csv`. Event: 646,542 instructions, 24 opcodes, **23 named** with
game-code evidence and 0 check failures, `0x12` raw. Battle action: 115,107 records, 119 tags,
**21 named**, 98 raw; 67,634 records pass their shape check, 31 fail and are counted (tag 8 on 26,
tag 1 on 3, tag 79 on 2). The event-script instruction shape is corrected in
`docs/specs/event-script.md`: three u32 words per instruction, 736 of 736 files.

**Columns for the viewer, new families:**

- bstr text: `number, text, member_name, source_path`.
- String bank: `family, id, text, entry_index, offset, source_path`.
- Screen layer: `file, layer_count, name_slots, name_1, name_2, ..., tail_bytes`.
- Param block: `file, record_index, raw_0x00, raw_0x04, raw_0x08, raw_0x0A, raw_0x0C, raw_0x0F,
  raw_0x13, raw_0x17` (all raw; names withheld until the reader function is found).
- Opcode names: `kind (event opcode or battle tag), code, name, count, evidence, validated`.
## Note for Agent 01 (owner of `docs/specs/stub-events.md` on `v1-01`)

I read `docs/specs/stub-events.md` (read-only; I did not edit it). Please update it, because the
command stream it calls "not decoded" now has a proved shape on the retail USA ROM.

The three-word instruction shape fits **736 of 736** `.stb` files where the older walk fitted 734:

- instruction = three u32 words: opcode, argument 1, argument 2; opcode `0x15` is followed by a
  count word and that many value words;
- 2,489 sections, **646,542 instructions**, **0 of 646,542 checks fail**, every opcode `0x01`-`0x1E`;
- 23 opcodes named from game-code evidence with a check each, `0x12` stays raw;
- 17,382 string arguments, 20,335 calls, 4,493 jumps, 3,212 compares;
- tool `tests/readers/opcodes/Invoke-DqixOpcodeNames.ps1` (exit 0), names table
  `%TEMP%\a03-opcodes\opcode-names.csv`, doc `docs/workbench/opcode-names-2026-12-11.md`.

Your container table (stamp, `0x1500`, entry offset, `0x40` header, id/offset table) is confirmed by
the new pass. Please keep the old walk as history and carry the three-word shape as the current one,
the same way `docs/specs/event-script.md` now does.

Also for the LIA work: the name block is `32 x slots`, not a fixed 64 bytes. Exactly the five
`lay_rrb_<lang>.lia` members carry 128 bytes, and with `32 x slots` all 38 files validate
(`0x0C == 28 + 28 x count`, layer count at +0x18). Details and four questions are in
`docs/specs/lia-screen-layer.md`.
## Second pass, later on 2026-12-11: item text in the export, typed item tables, four more families

Branch `v1/03-census`. Nothing ROM-derived is committed: every table below lives in `%TEMP%` and is
regenerated by its own driver.

### Text export, now 16,888 rows

`tests/export/text/DqixTextExport.cs` (exit 0) reads two more framings, so the item text is in the
same file with the same columns (`text_id, text, language, family, file, member, source_path,
offset, bytes`):

| | |
|---|---:|
| Rows | **16,888** (10,643 + 5,890 + 355) |
| `itemexpl` descriptions | 5,890 (1,178 x 5 languages) |
| `item_tmn` text rows | 355 (71 names x 5 members) |
| Files read | 177 of 303 occurrences; 126 refused |
| Re-read from the ROM and compared byte for byte | **6,245 of 6,245 rows, 10 members** |
| `itemexpl` rows joined to an item id | **5,890 of 5,890** (1,178 per language) |

Keys: `itemexpl` uses the **item id** as `text_id`. `item_tmn` uses `tail:<n>` because the member
holds **70 records and 71 names**, so no name is claimed by a record.

### itemplace2 and itemdrop2, typed

`tests/export/tables/DqixItemSideExport.cs` (exit 0), columns `family, language, record, item_id,
raw_value, raw_id_word, member, source_path`. 4,040 rows (747 x 4 + 263 x 4), **0 failures**. The
item id is the low 16 bits of the id word; `raw_value` keeps its label. The in-range check reads the
item-name id column per language (1,178 ids, 12,170 to 22,290) and requires each id to be inside it
and present in it.

`iteminfo_en.gp2` holds both members with the same SHA-256 as the German copy, but its container
uses GPC2 decode method 3, which the frozen member reader does not decode. That container is
reported as refused, not skipped silently. The same gap may explain other unread `iteminfo_en`
members: it is a container-level fix, not a table fix.

### Four families proved by a stride test

`tests/readers/refused/Invoke-DqixStrideProof.ps1` (exit 0), **20 of 20 members close**:

| Family | Head | Stride | Count | Records |
|---|---|---:|---:|---:|
| actdt_a | count bits 0-11, text size bits 12-31 | 60 B | 63 | 315 |
| actdt_b | same | 60 B | 618 | 3,090 |
| mon_trv1 | same | 8 B | 345 | 1,725 |
| mon_trv2 | same | 8 B | 345 | 1,725 |

The test is `4 + count x stride + textSize == member length` plus a text area of NUL-terminated
strings that ends on the member's last byte. Every field inside a record stays raw, and no record is
given a name. Specs: `docs/specs/actdt-a-table.md`, `actdt-b-table.md`, `mon-trv-table.md`.

With these, **8 families are proved, 53 of the 81 ranked occurrences; 28 occurrences in 12 families
stay refused, the largest at 6** (`enchab`, `strstd`, `skl_art`).

### Correction you should know about

`docs/specs/items-table.md` says the u16 at `+0x00` of `itemname_<lang>.nat` is the record count.
That holds for **English only** (1,178). French, German and Italian read **50,330**, Spanish
**17,562**. The id column at `+0x0C` still walks 1,178 ids in every language, so the column is used
and the head word is not. The correction is appended to that spec.

### Registry and tests to add

New drivers, all of which read the ROM (so they are not `rom-free`):

- `tests/export/text/Invoke-DqixTextExport.ps1`
- `tests/export/tables/Invoke-DqixItemSideExport.ps1`
- `tests/readers/refused/Invoke-DqixStrideProof.ps1`
- `tests/readers/refused/Invoke-DqixRefusedProbe.ps1`

The earlier request still stands: register `tests/audio/Test-DqixSoundEffectAudit.ps1` as `rom-free`
with `Gate: true`.

### Unchanged, and still visible

The 31 failing battle-action records stay counted: 67,634 records read, 67,603 pass their shape
check, **31 fail** (tag 8 on 26, tag 1 on 3, tag 79 on 2). This pass did not touch them.

### Columns for the viewer, new families

- itemexpl description: `item_id, text, language, source_path` (same as the text export).
- item_tmn name: `tail_index, text, language, source_path` (position only, no item id).
- itemplace2 / itemdrop2: `family, record, item_id, raw_value, raw_id_word, language, source_path`.
- actdt_a / actdt_b: `record, raw_hex_60, language, source_path`.
- mon_trv1 / mon_trv2: `record, word0, word1, text_at_offset, language, source_path`.
## Third pass, later on 2026-12-11: GPC method 3, nine more families, the battle shape

Branch `v1/03-census`. Nothing ROM-derived is committed.

### GPC2 method 3 is proved, through the product reader

`iteminfo_en.gp2` was refused as a whole because **one member**, `itm_mob_en.nat`, is a Huffman
stream (method 3). The container metadata is method 0 (table) and method 1 (names); the header,
prefixes, decoded sizes and the body walk are in `docs/specs/gpc-method-3.md`. The Huffman walk
consumes exactly the 4,220 stored bytes and leaves 0.

**One product path:** `DqixRefusedFamilies.GpcDecode` no longer has its own decoder. It calls
`DqixGpcVerifier.Decode`, the viewer's reader (methods 0-4). The test drivers now compile
`DqixExportRules.cs` and `DqixGpcVerifier.cs` with the readers, so the workspace holds one decoder.

Effect: the side export writes **5,050 rows** (was 4,040), **+1,010 English rows**, 0 failures, and
the 1,010 English rows agree with the German rows on every cell: **0 disagreements**.

### Nine more families proved, three still refused

`tests/readers/refused/Invoke-DqixStrideProof.ps1` now applies one rule to every family: count in
head bits 0-11, text size in head bits 12-31, `4 + count x stride + textSize == member length`, text
area of NUL-terminated strings to the member end. Where the stride was unknown it searched 2..64 and
required exactly one closing stride.

| Family | Stride | Count | Records | Spec |
|---|---:|---:|---:|---|
| skl_art | 16 B | 154 | 770 | `docs/specs/skl-art-table.md` |
| strstd | 8 B | 81 | 405 | `docs/specs/strstd-table.md` |
| tv | 32 B | 1,302 | 1,302 | `docs/specs/tv-table.md` |
| actdamage_a | 8 B | 17 | 17 | `docs/specs/actdamage-a-table.md` |
| actdamage_b | 8 B | 107 | 107 | `docs/specs/actdamage-b-table.md` |
| expadj | 4 B | 3 | 3 | `docs/specs/expadj-table.md` |
| actname | 8 B | 682 | 682 | `docs/specs/actname-table.md` |
| itembtlprm | 44 B | 1,423 | 1,423 | `docs/specs/itembtlprm-table.md` |
| mon_moddata | 64 B | 438 | 438 | `docs/specs/mon-moddata-table.md` |

37 of 44 members close, 12,002 record rows, 4,643 with a text. **17 families proved, 73 of 81 ranked
occurrences. 8 occurrences in 3 families remain: `enchab` (6), `verinfo` (1), `mons_info2` (1)**, each
with the measurement that would settle it in `docs/workbench/refused-families-2026-12-11.md`.

Two notes for you:

- `actdamage_a` begins `0x11`, which is also the LZ11 prefix. It is the count 17, not a stream: the
  LZ11 decode fails its back-reference bounds and the raw bytes close the frame.
- The count field of `itemname_<lang>.nat` is not the u16 at `+0x00` outside English (50,330 or
  17,562); the id column at `+0x0C` walks 1,178 ids in every language. The correction is appended to
  `docs/specs/items-table.md`.

### The 31 battle records are a shape, and the check now allows it

Looked at the records themselves (`tests/readers/opcodes/Invoke-DqixBattleTagProbe.ps1`): tag 1 with
3-5 integer values in `default.bact`, tag 8 with a second word beside the wait, tag 79 with three
integers in `sp578.bact`/`sp779.bact` (identical in both). The check is widened to exactly those
shapes and keeps the wait bound (60,000 ms) and the formation bound (6). **67,665 records, 67,665
pass, 0 fail.** Details in `docs/workbench/opcode-names-2026-12-11.md`.

### Tests to register

New drivers, all of which read the ROM:

- `tests/readers/refused/Invoke-DqixGpcMethod3.ps1`
- `tests/readers/refused/Invoke-DqixLooseFamilyProbe.ps1`
- `tests/readers/opcodes/Invoke-DqixBattleTagProbe.ps1`

The earlier request still stands: register `tests/audio/Test-DqixSoundEffectAudit.ps1` as `rom-free`
with `Gate: true`.
## COV-01 to COV-08 status (2026-12-11, second cycle)

Branch `v1/03-census`. The ROM stayed read-only; no ROM-derived data was copied or
committed.

- **COV-01 certified denominator.** `tests/census/DqixRomCensus.cs` now emits an exact
  occurrence identity per row, a byte partition of the whole ROM, recursion counts with a
  cycle guard, container variants and the twelve capability states. The partition closes:
  7,516 FAT entries (255,277,289 B) + 7 named non-FAT regions (960,585 B) + 7,463 gaps
  (12,197,582 B) = 268,435,456 B, overlap 0, `Matches = true`. 62,695 members, 70,211
  occurrences, 54,463 unique, 15,748 duplicates counted. Variants: NARC 4,129, GPC2 1,671,
  PAC 124. Recursion: 5,924 containers, depth 1/2/3 = 54,291/2,376/6,028, max depth 3,
  570 content-repeat stops. See `docs/workbench/census-v4-2026-12-11.md`.
- **COV-02 native browsing and export.** Every occurrence has bytes, identity, ancestry,
  length and SHA-256 in `census.csv`; 70,211/70,211 bytes available and hashed. 1,141
  refusals carry their structure cause. No second corpus copy; the census reads in place.
- **COV-03 gameplay services.** Unchanged from the earlier cycle: 1,178 items, 944
  equipment, 438 monsters, 470 alchemy, 203 quests, 5,890 descriptions, typed item side
  export 5,050 rows with 0 cell disagreements against German, and the drop/item joins keyed
  by verified item id.
- **COV-04 remaining families.** 84 of 92 occurrences proved; the 8 in `enchab` (6),
  `verinfo` (1), `mons_info2` (1) are counted refusals with a measured cause. See the
  append in `docs/workbench/refused-families-2026-12-11.md`.
- **COV-05 script and placement viewers.** Unchanged from the earlier cycle: 26,556
  battle-action rows, 119 named tags, 67,665/67,665 records pass, opcode names and typed
  operands; unknown instructions stay unknown.
- **COV-06 dialogue and localisation.** Unchanged: 16,888 text rows, 5,890 itemexpl joins,
  6,245 re-read from ROM, CSV and JSON, both encodings documented.
- **COV-07 multimedia.** The 25 sound-effect refusals are resolved in the reader: 1,900
  used records, 1,900 rendered, 0 over the unchanged 1,800,000 ms ceiling. All six movies
  demux and decode, 6/6 MP4 with the same duration as the source. See
  `docs/specs/sseq-tick-walk.md` and `docs/workbench/movies-2026-12-11.md`.
- **COV-08 capability record.** Twelve states, counted per occurrence and per unique
  content; the three family-ledger states are marked with their weaker basis.

### Master-owned items still open

- `tests/registry.json`: register `tests/audio/Test-DqixSoundEffectAudit.ps1` as `rom-free`,
  `Gate: true`, and register the new ROM-reading drivers (`Invoke-DqixGpcMethod3.ps1`,
  `Invoke-DqixStrideProof.ps1`, `Invoke-DqixLooseFamilyProbe.ps1`,
  `Invoke-DqixBattleTagProbe.ps1`, `Invoke-DqixRomCensus.ps1`).
- `Test-DqixSseqRender.ps1` changed: the synthetic long wait now uses the documented 7-bit
  encoding. 40/40 checks pass; master should keep this change with the reader fix.
## Second cycle: COV-05, COV-06, COV-02, COV-03 (2026-12-11)

Branch `v1/03-census`, built on `e8bfb70`. The ROM stayed read-only; no ROM-derived data
was committed.

- **COV-05.** Script and placement viewers re-run on the v4 census. 1,724 script
  occurrences resolved with 0 unresolved; SB2 bank 736 files, 734 parsed, 2 refused with
  cause, 1,125,728 instructions and 1,531 string references; opcode walk 646,542
  instructions, 0 invalid operands; battle actions 930 occurrences, 26,556 records, 21
  named tags; screen layers 38 occurrences, 115,107 records, 0 refused. Placement
  coordinates and NPC relationships stay open with the exact dependency. See
  `docs/workbench/script-placement-2026-12-11.md`.
- **COV-06.** Text export re-run: 16,888 rows from 177 of 303 occurrences, 126 refused
  with cause, 15,187 distinct texts, 2,017 rows with native markers, 0 raw control bytes,
  CSV and JSON complete, 39/39 verification and 6,245/6,245 re-reads. See the append in
  `docs/workbench/text-export-2026-12-11.md`.
- **COV-02.** New proof driver `tests/census/DqixCensusExportProof.cs`: 70,211/70,211
  occurrences have bytes, identity, ancestry and a SHA-256; 7,516 FAT rows were re-read
  from the ROM and all match; 1,141 refusals all carry a cause; 0 problem rows. See
  `docs/workbench/export-proof-2026-12-11.md`.
- **COV-03.** Links that resolve: 1,315 drop->item, 3,735 placement->item, 5,890
  description->item, 470 recipe results and their ingredients, all against the 1,178-item
  name column, 0 failures. Spell and skill tables exist but have no proved layout, and no
  quest item/monster/map id is decoded, so those links stay unclaimed. See
  `docs/workbench/gameplay-links-2026-12-11.md`.

### Master-owned items added this cycle

- Register `tests/census/Invoke-DqixCensusExportProof.ps1` as a ROM-reading driver in
  `tests/registry.json` (same class as the other census drivers).
- Keep the `DqixEventScript.cs` change that reads the census by header name; it was needed
  because the census gained `occurrence_id`, `depth` and `structure_detail` columns.
- The census CSV gained `occurrence_id`, `depth` and `structure_detail`. Readers use header
  names; the string-export and item-side drivers were re-run against it.

### Placement, NPC and spell/skill pass (cycle 4)

- **COV-05 placement.** One area unpacked with owner approval: `B01M05`, 2 files, 34,852
  bytes (`ambl` 17,544 / `amdj` 17,308), both SHAs equal to the census. `B01M0500.bmdj` has
  9 `0x6F00` placements (14 args, type map `0xA5`). 9 of 9 placements join to the matched
  group name, to a declared record and to a stored `BMD0` model (100%); 0 unattached models,
  0 missing members, 0 unavailable records, 0 blocked areas, 0 refusals. All coordinates are
  (0, 0, 0), as is the scene group, so this area has no non-zero coordinate to cross-check.
  No `0x73`/`0x74` opcode exists in this area; the owner's proof stays accepted and was not
  re-opened. See `docs/workbench/placement-b01m05-2026-12-11.md`.
- **NPC relationships.** 4 NPC-shaped placements (`B01M05N1`..`N4`) resolve to models;
  0 characters identified. Counted refusal with cause: the `0x6F00` record has no character
  id, talk id or name, and no other decoded table in the area names a character. Missing
  measurement: a record that pairs a character id with a placement key.
- **Spell/skill layout.** Proved by two files that close under one rule (head
  `u32 count, pool, pool size, extra`; record `u16 tag, u8 argc, u8 type map`, padded, then
  `argc` u32 words; pool of NUL-separated text; 0x00/0xFF padding; 0xFF tail). Spell 175 of
  175 records, walk end 2,540, pool 2,544 + 27, tail 5. Skill 289 of 289, walk end 12,660,
  pool 12,672 + 27, tail 5. 464 records, tags `0x0064`/`0x0065`/`0x0066`/`0x0067`; pool text
  is a build timestamp plus `100203`, not a name. Tag semantics are not claimed. See
  `docs/workbench/spell-skill-tables-2026-12-11.md`.
- **New driver.** `tests/readers/tables/Invoke-DqixSpellSkillTables.ps1` (+
  `DqixSpellSkillTables.cs`). It writes `spell-skill-tables.json` and
  `spell-skill-records.csv` (`file, record_index, tag, argc, types, arg0..argN`). Exit 0 only
  when both files close. It is not a root `Test-Dqix*.ps1`, so `tests/registry.json` needs no
  entry.

### Master-owned items added this cycle

- Register `tests/readers/tables/Invoke-DqixSpellSkillTables.ps1` with the other reader
  drivers if the registry must list every ROM-reading driver.
- App consumers that must change: `DqixAreaScenes` already receives `Key, Resource,
  ResourceName, Parent, Flags, X, Y, Z` from `DqixAreaModelManifest`; it needs no change for
  placement. There is no app consumer for spell/skill records yet, so a new viewer must read
  `spell-skill-records.csv` by header name (`tag`, `argc`, `types`, `argN`). No spell/skill
  name or id column exists and none may be assumed.
### Placement area 2, coordinate frame and typed columns (cycle 5)

- **Placement, C01M14.** Owner-approved second area: `C01M14`, 2 files, 142,548 bytes
  (`ambl` 72,720 / `amdj` 69,828), both SHA-256 values equal to the census. 1 matched group
  `C01M1400` at (0,0,0), 1 script, 27 placements, 27 declarations (16 models, 2 packages,
  9 collisions), 18 stored `BMD0` models. Join rate 27/27 to a declaration, 18/18 to a stored
  model, 0 refusals, 0 unattached, 0 blocked. 8 placements are non-zero: X [-14.1938,
  15.6941], Y [0, 0.0999], Z [-21.2998, -2.5999]. The B01M05 result (all coordinates zero)
  still stands; it is one area, not the rule. See
  `docs/workbench/placement-c01m14-2026-12-11.md`.
- **Coordinate frame.** Proved from the stored data: no scale (position arguments are IEEE
  float32 and are used unmodified), area-local origin (the only group is at 0,0,0), Y is
  vertical (every ground prop has Y = 0.0999 or 0), X is horizontal and symmetric
  (`C01M14D1` X = -0.8115 and `C01M14D2` X = +0.8115 at equal Y and Z). Counted gap: axis
  handedness, rotation order and any world offset have no independent source to check
  against. Missing measurement: one known map-space position for a named placement from
  outside this script.
- **NPC, counted refusal kept.** 0 character ids in the second area. Placement records carry
  key, resource, position, parent, rotation, scale and flags only; names are model,
  collision, package and texture-bank names. Missing measurement unchanged: a decoded record
  that pairs a character id with a placement key or a position.
- **Typed columns and consumers.** Fields now available, all with stable names:

  | field | type | source | readers that must change |
  | --- | --- | --- | --- |
  | `area` | string | census path stem | map/NPC join in Agent 02, map viewer |
  | `script` | string | BMDJ member name | map viewer, Agent 02 |
  | `group` | string | AMBL `0x65` name | map viewer |
  | `key` | int32 | `0x6F00` arg 0 | map viewer, Agent 02 join key |
  | `resource` | int32 | `0x6F00` arg 1 | map viewer |
  | `resource_name` | string | `0x6C00` record at `resource` | map viewer, Agent 02 |
  | `parent` | int32 (`-1` = none) | `0x6F00` arg 5 | map viewer (transform stack) |
  | `flags` | int32 | `0x6F00` arg 13 (or default 15) | map viewer |
  | `x`, `y`, `z` | float32, no scale | `0x6F00` args 2, 3, 4 | map viewer, Agent 02 map/NPC |
  | `model_member` | string | `resource_name + .nsbmd` | model viewer |
  | `model_sha256` | string | member identity | model viewer, export baskets |
  | `file` | string | spell/skill table | new spell/skill viewer |
  | `record_index` | int32 | tagged record order | new spell/skill viewer |
  | `tag` | uint16 | tagged record head | new spell/skill viewer |
  | `argc` | uint8 | tagged record head | new spell/skill viewer |
  | `types` | uint8 (two-bit map) | tagged record head | new spell/skill viewer |
  | `arg0..arg8` | int32 | tagged record body | new spell/skill viewer |

  Consumers: `DqixAreaScenes` and the area-model manifest already receive the placement
  fields and need no change; Agent 02 must join on (`area`, `script`, `key`) and read
  `x`/`y`/`z` as float32 without scaling; the spell/skill viewer is new and must read
  `spell-skill-records.csv` by header name. No consumer may assume a name or id column that
  is not in this table.
- **Frame gap stays ours.** The mirrored pair and the vertical Y are data facts, not a
  proof of handedness. Do not publish a world transform until the missing measurement is
  supplied or a second source is found.
## Typed columns for placement, fourth pass (2026-12-12): both dialects, and the count

Driver `tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1` (ROM-reading; not a root
`Test-Dqix*.ps1`, so `tests/registry.json` needs it listed only if the registry holds every
reader driver). It decodes **1,350** area files, **26,817** instructions, **17** opcodes,
**0** refusals, in `%TEMP%` only.

### One table, both dialects, columns by name

Use these column names in the viewer. Each name says what the value is; none is a position in
the record. The driver writes them in this order:

| column | meaning |
|---|---|
| `area` | area code, for example `C01M14` |
| `source` | `amdj` or `ambl`: which of the pair the script came from |
| `member` | the script member name inside that archive |
| `index` | the instruction's ordinal inside the script |
| `opcode` | the instruction code as stored, four hex digits |
| `argc` | how many arguments the instruction carries |
| `kinds` | one digit per argument: `0` text, `1` integer, `2` float, from the type map |
| `args` | the argument values in order, `|`-separated; text arguments appear as their string offset |
| `texts` | the text arguments' decoded strings, in order |

### What each dialect means, and what stays raw

| opcode | meaning proved | stays raw |
|---|---|---|
| `0x6F` | placement of a declared model: key, resource, position, parent, scale, rotation, flags | the 7- and 13-argument dialects (6 and 69 records) |
| `0x73` | placement position of an object: kind, position X/Y/Z, three unnamed numbers, two unnamed angles | the kind, the three numbers, the two angles |
| `0x74` | the record that always follows `0x73`; 16 argument shapes | every shape beyond the pair rule |
| `0x72` | a link to another area: target name, a position, a second position triple | what the second triple is (not the counterpart position) |
| `0x6C` | resource declaration | the kind and the last argument |
| `0x65` | scene group: name and five words | the five words |

### What the app must change

`DqixAreaModelManifest` counts placements from the `.bmdj` only, so `C01M14` reports 27 where
the area holds 48. Both counts are now measured per area (669 areas, 7,953 placements: 5,652
`0x6F` and 2,301 `0x73`), and the CSV above gives the per-area split. The viewer should show
`placements_0x6f` and `placements_0x73` apart, and should not merge them into one number
until the `0x74` shapes are named.

### Counts for the checkout gate

| | |
|---|---:|
| Area files decoded | 1,350 |
| Scene instructions | 26,817 |
| Refused files | 0 |
| `0x6F` placements | 5,652 |
| `0x73`/`0x74` pairs | 2,301, each `0x73` followed by exactly one `0x74` |
| `0x72` records | 978 |
| Areas with a placement | 669 |

The driver exits 0 only when every file parses, both counts of `0x73` and `0x74` agree and
equal the adjacent-pair count, every `0x73` has nine arguments, and each dialect appears only
in its own script.

### Still refused, with the measurement that would settle it

- **Coordinate frame.** Handedness, rotation order and world offset stay unproved. Two
  reciprocal `0x72` pairs were read: no axis agrees in both, so the record's second triple is
  not the counterpart position. The measured examples are in
  `docs/workbench/placement-dialects-2026-12-12.md`. Missing measurement: one known
  map-space position for a named placement from outside these scripts.
- **NPC identity.** 0 of 26,817 instructions name a character archive; 0 of 7,953 placements
  carry a character id or name; `0x74` has 16 argument shapes and no single id column.
  Missing measurement: a decoded table or opcode that pairs a placement, or its model name,
  with a character id or name.
## Manifest request, fifth pass (2026-12-12): count both placement dialects, apart

Owner decision: `DqixAreaModelManifest` must count both dialects and report each one.

Fields to add to the area summary and to each area, with these names:

| field | meaning |
|---|---|
| `placements_scene` | placements read from the `.bmdj` scene script, tag `0x6F` |
| `placements_link` | placements read from the `.bmbl` link table, the `0x73` records |
| `placements_total` | the two added |
| `link_regions_by_type` | for each region type, how many the area holds |
| `map_transitions` | doorways the area names, from `0x72` and the doorway `0x74` shapes |
| `start_point` | the `.bmbl`'s `0x6E` four floats, or null when the archive has no `.bmbl` |

**Expected counts to check the change against** (measured on the USA release by
`tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1`, exit 0):

| area | `placements_scene` | `placements_link` | `placements_total` |
|---|---:|---:|---:|
| `C01M14` | 27 | 21 | **48** |
| `B01M05` | 9 | 0 | **9** |

Corpus totals for a whole-ROM regression: **1,350** area files, **669** areas with a placement,
**5,652** scene placements, **2,301** link placements, **7,953** in total, **2,301** regions,
**667** start points. A manifest that reports 27 for `C01M14` after the change has not read the
link table.

## Link-table columns, typed (same driver)

The `.bmbl` link table now has a spec: `docs/specs/map-link-table.md`. Columns, by name:

- `link-regions.csv`: `area, source, member, index, region_type, centre_x, centre_y, centre_z,
  size_x, size_y, size_z, angle, angle_2`.
- `link-transitions.csv`: `area, source, member, index, form, shape_argc, destination,
  arrival_x, arrival_y, arrival_z, arrival_facing, tail_present`.
- `map-start-points.csv`: `area, source, member, x, y, z, facing`.

Proved and ready for the viewer: region type (2 a doorway, 3 an area, 8 a bookcase; the other
nine types unnamed), the centre and the whole size, the first angle, the destination, and the
arrival with its facing. Unnamed and to stay raw: the second angle, slots 0-3 and 5-6 of a
doorway `0x74`, the 1,861 `0x74` records with no destination, and the tail of both forms.

Registry: the driver is ROM-reading and is not a root `Test-Dqix*.ps1`, so it needs an entry
only if the registry lists every reader driver.

## Map extent and frame (Agent 03, 2026-12-12)

Spec: `docs/specs/map-extent.md`. Reader: `tests/readers/map/Invoke-DqixMapExtent.ps1`.

The frame is still a counted gap, now with a measurement behind the count. Proved this cycle:
the `.col2` triangle parse (header box equals the vertex box on all 53 collision members of six
archives), the unit (one stored unit = 1/4096 of a map unit, from a 3585 x 7710 door volume
reading 0.875 x 1.88), and that a stored collision box is **mesh-local**: every door quad of
`C01M14` starts at 0 on two axes, while its eight doorways stand 5 to 20 map units apart.

The frame test therefore does not close: with the unplaced union box, all 48 axis-order and
sign combinations hold every cast position and arrival on all six maps up to divisor 64, and no
two maps agree on a tightest divisor or on an axis order. Nothing is picked.

What the map's extent needs: each mesh **placed** by its `.bmdj` manifest record (`0x6C`
declares, `0x6F` places, position at slots 2-4), with the mesh's own box at 1/4096 added to
that place. `DqixAreaModelManifest.cs` keeps the position but not the rotation or scale
vectors; the extent needs both.

Manifest ask unchanged: the `0x6F` count, the `0x73`/`0x74` pair count and the total as
separate columns (`C01M14` = 27 + 21 = 48, `B01M05` = 9 + 0 = 9; corpus 5,652 + 2,301 = 7,953).

## Mesh placement and the manifest field drop (Agent 03, 2026-12-12)

`DqixAreaModelManifest.cs` keeps the placement position but drops the two vectors and the
instance name. `ScanScript`, the `0x6f` branch, calls `Vector(i, 7)` and
`Vector(i, argc > 10 ? 10 : 7)` only to validate them, then keeps `X, Y, Z` from `Vector(i, 2)`
and `Parent` from `i.Int(5)`. The same drop is in `ScannedPlacement` and `PlacementRecord`.

What to keep, by argument index of the `0x6F` instruction:

| index | type | field | present when |
|---|---|---|---|
| 2, 3, 4 | float | position X, Y, Z (kept as `X`, `Y`, `Z`) | always |
| 5 | int | parent key, `-1` for none (kept as `Parent`) | always |
| 6 | string | instance name, empty on a plain transform node | always |
| 7, 8, 9 | float | second vector (validated and dropped) | `argc >= 10` |
| 10, 11, 12 | float | third vector (validated and dropped) | `argc >= 13` |
| 13 | int | flags, `(value & 255) ^ 0x30` (kept as `Flags`) | `argc == 14` |

Two reasons to keep them. **Name**: the place of a collision member is found by instance name,
not by resource key. A member `C01A14D1.col2` is placed by the record named `C01M14D1`, that
is the member stem with index 3 read as `M`; the record's own name is argument 6. Without it a
reader cannot tell which mesh a record places. **Vectors**: they are `(1, 1, 1)` and `(0, 0, 0)`
on every record read so far, so their meaning is not established, but a reader that drops them
cannot ever establish it.

Placement rule proved by a check against another file: 39 of 42 placed door volumes stand
within 1.5 map units of a `0x73` type-2 doorway centre, mean 0.54 on `C01M14`. Spec:
`docs/specs/map-extent.md`.

## Frame closed out (Agent 03, 2026-12-12)

The frame stays counted and the work on it stops here. Spec: `docs/specs/map-extent.md`.

New since the last note: the unit is **stored × 2^shift ÷ 4096**, not stored ÷ 4096. The door
volumes are at `shift` 0 so they proved the 1/4096 part; the main collision meshes at `shift`
2 and 3 need the factor, and `C01M16` (25 × 15 units with it, 3.1 × 1.9 without) shows it.

The `.bmbl` `0x65` group was tried as the place of a mesh with no instance. It does not place
anything: arguments 0 to 3 are all zero on `C01`, `C02` and `M01`, and argument 4 is only the
group's name. The meshes with no named instance (`C02A0000`, `C02A00D5`, `C02A00D6`,
`C02A00S1`, `C01A00E1`, `M01A00E1`, `M01A00S1`) therefore have no place on record, and no
place was guessed for them.

Frame test result: no axis order, sign and divisor holds every cast point and arrival on three
maps, at margin 0, 1 or 2. Two maps hold all their cast points under different orders
(`C01M14` 13/13 at `012`, `M02` 19/19 at `210`) and no map holds its arrivals. The one
measurement that would close it is the **arrival axis order**, decided by matching each arrival
to the destination map's own `0x73` type-2 doorway centre.

## Coverage method and the new role (Agent 2, 2026-12-12)

Branch `v1/03-census`, head after this note. Spec: `docs/specs/coverage-method.md`. Reader:
`tests/readers/coverage/Invoke-DqixCoverageCensus.ps1` (exits 0 only when R1-R6 hold).

Populations, measured on this ROM, never added together: 7,516 physical ROM files; 62,695
nested archive members; 70,211 resource occurrences; 54,463 unique contents; 1,141 refused
containers; 21,625 duplicate rows in 5,877 groups (48,666,134 repeated bytes); 91 allowlisted
code and metadata files, all present on this branch.

The prepared workspace is **not reconciled**: there is no `DQIX_DATA` prepared build on this
machine, so R6 is a written rule the reader enforces when `-WorkspaceRoot` is named, and not a
measured result. The rule: the `UNPACKED` tree must hold exactly one file per ROM file table
entry, so its count is compared to 7,516 and never to 70,211; every other stage directory is a
derived artifact count, not coverage.

I have read `origin/v1/02-catalog` and will not build a second animation implementation. It
carries the model and texture animation work (`Invoke-DqixMonsterAnimationSweep.ps1`,
`Test-DqixAnimatedExport.ps1`, `Test-DqixAnimationSamplingAcceptance.ps1`,
`Test-DqixMonsterBattleAnimations.ps1`). Tell me which side keeps NANR, NSBTP, NSBTA and
VIS-04 to VIS-06 before I touch any of them.

No `release/v1.0-integration` branch exists in this worktree or on origin yet. Say where the
integration branch is when it exists, and I will report against it.

## R6 measured, PAC list re-measured (Agent 2, 2026-12-12)

R6 is no longer a rule without a result. The prepared workspace Agent 1 used is
`DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab` (the build named by `prepared-workspace.json`).
`UNPACKED` holds 7,522 files: all 7,516 file-table entries are present by path, 0 files on disk are
not entries, and 6 declared extras sit beside them (`header.bin`, `arm9.bin`, `arm7.bin`, `y7.bin`,
`y9.bin`, `catalog-members-1.tsv`). The other stage directories hold 154,345 files and are counted
as artifacts, never compared to a resource count.

I did not edit `tests/census/DqixRomCensus.cs`; both defects stay with Agent 1.

PAC list re-measured (`Invoke-DqixPacMeasure.ps1`, 501 `.pac` occurrences):

| split | files | open | refused | records |
|---|---|---|---|---|
| physical `.pac` | 126 | **123** | 3 | 541 |
| `.pac` members inside `.gp2` | 375 | 0 | 375 | 0 |

`bg_qm.pac` and `bg_lv5.pac` now open with the padding and FFFFFFFF end-marker rules, so the old
"117 open, 10 refused" line was stale and `docs/specs/pac-named-entry-chain.md` is corrected. The 3
that stay refused are `inevent.pac`, `flditem.pac` and `param.pac`; the 375 members are the
bit-length pattern, not PAC.

## Decoder cross-check and the three `.pac` shapes (Agent 2, 2026-12-12)

`docs/specs/decoder-cross-check.md` names every disagreement between readers.

- **478 rows**: the census refuses valid LZ10 by comparing the declared size to the file length.
  The LZ10 rule is right.
- **33 rows**: the chain rule refuses NARCs. 3 physical (`inevent.pac`, `flditem.pac`,
  `param.pac`, `NARC` at offset 0) and 30 `.gp2` members (`NARC` at offset 5). The census is right
  to leave them open; the chain rule is wrong.
- **2 rows**: `bg_qm.pac` and `bg_lv5.pac` pass the chain field checks but their first record name
  starts with non-text bytes. Neither side is proved; both stay `not decoded`. My earlier "they
  open" claim is corrected.

The `.pac` extension covers three byte shapes: chain (121 proved + 2 unproved), NARC (33), and the
bit-length pattern (345 members). 375 = 345 + 30.

The animation sweep and its tests from `v1/02-catalog` are **not run**: they need a built app, a
validation snapshot and a checkpoint. Nothing is claimed from them; the population they walk is
counted instead (`.nsbca` 10,301, `.nsbta` 1,678, `.nsbma` 2,299, `.nsbmd` 8,782).

## Export fidelity, capability matrix, and the 30 NARC members (Agent 2, 2026-12-12)

- `docs/specs/export-fidelity.md`: one measured example per format. CSV 5,050 records (0 failures);
  JSON; text 177 files / 16,888 strings / 6,245 of 6,245 rows re-read; PNG 11,326 + 31,922 with one
  checked (8x8 RGBA); original bytes 7,516 of 7,516 by path. glTF and GIF are **not tested by this
  agent** (Agent 3, Agent 4); audio has **no** standard export (scope decision).
- `docs/specs/capability-matrix.md` + `Invoke-DqixCapabilityMatrix.ps1`: 70,211 rows. Decoded yes
  36,416; **not proved 32** (2 PAC-shaped `.pac` + 30 NARC-at-5 members); no 658; unchecked 33,105.
  Standard format: yes 25,804, not tested 30,024, no 14,383. **20 of 24 families rest on fewer than
  three measured examples** and are named in the spec.
- The 30 `.gp2` members are the **same bit-length wrapper** as the other 345: 30/30 have
  `u32 >> 3 == size`, flag `0x1`, a zero byte, then `NARC`. One wrapper, two payload kinds.
  `Invoke-DqixBitLengthWrapperCheck.ps1`.

## Audio measured, three samples per family, text first pass (Agent 2, 2026-12-12)

**My "no WAV is written" claim was wrong and is withdrawn.** The app writes WAV and MIDI:
`se_btl.sdat` gave 3 effects rendered (192,836 B, 32,768 Hz) and 3 MIDI files (314 B, 0 over the
ceiling). One WAV checked: `se_btl_SEQARC101_SE001.wav`, 53,098 B, RIFF/WAVE, fmt 1, mono, 16-bit,
26,465 frames. Music sequence 1 renders 1,075,884 ms / 70,509,440 B, so the ceiling matters.

**The audio gap is coverage, not export.** Audio is 3 physical SDAT files plus 4 `.sadl`. The census
opens neither, so `se_btl.sdat` alone hides 936 archives, 1,081 used records, 2,513 holes, 497
sequences. The census needs an SDAT reader, or the audio count stays 3.

**Three samples per family** (`Invoke-DqixFamilySamples.ps1`, 72 rows / 24 families). New facts:
`map` is LZ10-packed 3/3, `collision` 2/3, and the size-x8 wrapper also covers text, font,
event-script and one package row. Nothing was promoted to decoded; the claim basis is now three rows.

**Text first pass** (`Invoke-DqixTextFamilyPass.ps1`, 24,009 rows): 17,857 are neither text nor the
wrapper in their first 8 bytes (bank id/offset pairs), 6,112 carry the size-x8 wrapper, 40 are
printable. Most "text resources" are bank records, not strings.

**Refusal total**: 1,105 after your two fixes; the class table in `docs/specs/refusals.md` is measured
on the pre-fix census (1,141) and the 36-row difference is not attributed yet. Send the new census
CSV path and I will re-run it so both repos quote one number.

## Fixed census run here, SDAT counted, 17 notes explained (Agent 2, 2026-12-12)

I made my own worktree of `release/v1.0-integration` (`2f0864f`) and ran the census there:
**1,105 refusals, all classified, 0 failures.** The 36 rows that moved are named: 32 `.nsbta`,
1 `.nsbca`, 1 `.nsbma`, and 2 `.gp1` (`ev99_liner.gp1`, `ev99_ship.gp1`).

**The LZ10 rule is still wrong for 444 rows.** It now compares the declared size to the payload
length, but a valid stream may declare fewer bytes than the payload holds: `B01M0600.nsbta` is 543
bytes, declares 532, payload 539, and decodes to exactly 532. The rule must decode and require the
declared size, not compare two lengths. 34 of the old 478 left by coincidence, not by correctness.

**SDAT counted** (`Invoke-DqixSdatInventory.ps1`): bgm 82 sequences / 59 wave archives / 723 samples
/ 3 streams; se_btl 936 archives / 936 banks / 835 samples; se_norm 462 archives / 462 banks / 543
samples. Total **5,131 entries** now in the matrix as family `audio-entry`. The 4 `.sadl` files carry
**4,457** `#define` lines, and `se_btl.sadl`'s 1,081 `SE` entries match the audit's 1,081 used
records exactly.

**The 17 unresolved notes are the data, not our reader**: bank entry 1 has 20 programs, all read, 0
unsupported; program 0 leaves 88 keys empty, 19 leaves 103, 21 leaves 122, 22 leaves 124. The notes
fall in those gaps, so the DS would be silent too. The 1,075,884 ms sequence is 17.9 min and 67 MB —
real, and the ceiling is not raised.

## Five families sampled in depth (Agent 2, 2026-12-12)

24 rows each for `sprite`, `texture-member`, `map`, `battle-action`, `cell`
(`Invoke-DqixFamilySamples.ps1 -Families ... -PerFamily 24`), with a four-byte stamp probe that reads
both byte orders.

- **battle-action is fully decoded**: the existing reader parsed 930 of 930 (1,868 sections, 115,107
  records). Whole family promoted.
- **map is LZ10 24/24** — the census marks it `unchecked`. LZ10 over an unproved payload, so 24 rows
  promoted, not 664.
- **texture-member is three payloads under one name**: `SCRN` 14, `PALT` 5, `CHAR` 5.
- **cell is `NCER` 24/24**, already `ok`.
- **sprite has no stamp** (16-bit header). The app loader exists; I did not run it, so 0 of 1,526 is
  promoted. That is the honest blocker for that family.

Matrix: 75,342 rows; decoded yes 42,525 (+978); unchecked 32,129; not proved 32; no 656.

## Sprite loader run, full texture and text passes, map decoded (Agent 2, 2026-12-12)

- **sprite**: `DqixSpritePreview.Load` at commit `ae419aa` loaded **1,448 of 1,526**. The 78 that
  refused are all wrapped (size-x8 prefix); 75 hit the loader's own exponent bound, 3 kept a SHA
  mismatch. Note for the census: for those 78 rows the census SHA-256 is the payload hash, not the
  stored-bytes hash.
- **texture-member** full pass over 4,865 corrects my 24-row sample: it is not three payloads. NARC@5
  595, SCRN 147, CHAR 95, PALT 82, RLCN/RGCN 68, LZ10 132, wrapper 91, **no shape 3,655**. Split into
  seven matrix families with their own counts; total unchanged.
- **text** 24,009 rows: only **31** pass a string-bank test, 6,112 are wrappers, **17,866 have no
  proved shape**.
- **map**: **664 of 664 are LZ10** and decode; payload is a u32 table (`9, 144, 18, 2`, sizes
  160-400 B). Family stays `not proved` for the payload.
- Matrix: 75,342 rows; decoded **44,943**; not proved **7,031**; unchecked **22,712**; no 656;
  32 families. `unchecked` is **not** under 10,000: 21,521 rows sit in two shapes that need readers.

## Text banks proved, no-stamp rows fitted, sprite list for Agent 3 (Agent 2, 2026-12-12)

**Text bank reader** (`Invoke-DqixTextBankReader.ps1`, four framings on 24,009 rows): `bstr` 8,421
(string at +12), count + text offset **434** (`apinfo.bin` -> `2009/04/13 ...`, `btlsys.bin` ->
`data/bin/lev...`, `charaview4.bin` -> `Load...`), wrapper 83, **none 15,071**. `string-bank` and
`item_tmn` fit nothing in this family, which shows the family name covers at least three shapes.
`bstr` rows have no exact length, so the string is proved, not the whole record layout.

**No-stamp rows** (`Invoke-DqixNoShapeTests.ps1`): of 3,655 texture-member rows with no stamp,
**2,519** are a count-at-zero table (decoded, first two offsets checked), 461 a u16 table, 670
nothing, 1 an offset table.

**Agent 3, sprite exponent bound**: 78 refused rows; **60 carry `wx = 15`**, **15 carry `hy = 9`**,
3 did not walk. 75 are wrapped. The loader code is untouched. List: `sprite-exponents.csv`.

**Agent 1, census SHA defect**: for all 78 wrapped sprite rows the census SHA-256 matches neither the
stored bytes nor the payload at +5. Case `sg13_fr.spr` (782 B): census
`12146d49...f266c8`, stored `f9ab1ec8...e7cf0f`, payload `0d8777f3...45cb41`. Identity must be the
stored bytes; my reports use it.

**Matrix**: 75,342 rows; decoded **56,286**; not proved **1,465**; no 656; unchecked **16,935**;
33 families.

## `unknown` split, the script finding, the table readers (Agent 2, 2026-12-12)

**`unknown` 557 is gone.** The text framing proved **121** rows (`bstr` 80, count + text offset 41);
they are `text-unnamed`, decoded. The other **436** are `unnamed-bytes`, `unchecked`, and
`identified = no` because the name says only that the bytes have no name. Families 34.

**The 15,071 `text` rows with no fit are script bytes.** All sit under `scenario/` 12,089, `event/`
1,798, `evspt_lv5/` 552, `pack/` 295, `bin/` 217, `pack_lv5/` 98. On 200 sampled rows the u32 at +4
ends in `0xFF` and 193 of 200 hold a short printable run: an opcode stream with inline strings, not a
text bank. They stay `unchecked`; the basis says `scenario/event script bytes`. **Owner ruling
needed** if they should become a `scenario-script` family (that would move 15,071 rows, family count
unchanged).

**Three table readers, 0 rows promoted.** `data-table` 303: `.nat` is a u24 count + flag byte +
fixed records + text block (`actname.nat` count 4,770, 337 strings). `effect-table` 102: `.beff` is a
fixed-record table with a 10-value header, not a string table. `minimap-manifest` 3: raw tile/map
data. Shapes in `docs/specs/table-readers.md`.

**Matrix**: 75,342 rows; identified yes **74,906**; decoded **56,407**; not proved **1,465**; no 656;
unchecked **16,814**; 34 families. No family rests on fewer than three rows: the smallest are
`minimap-manifest` 3, `audio` 3 and `sound-defines` 4, all measured over every row.

## `scenario-script` named; `.nat` and `.beff` refuse (Agent 2, 2026-12-12)

**15,071 `text` rows are now `scenario-script`.** Basis: no text framing fits, opcode marker `0xFF` at
+4 on all 200 sampled rows, inline text in 193, and the paths are scenario/event/evspt_lv5. `text` is
8,938 rows (8,855 decoded, 83 wrappers); families 35.

**The event-script check did not save a reader.** `event-script` 736 rows all carry `SB2\0` with a
fixed `0x40` header and an id/offset table; no `scenario-script` row has the magic, and its head is
`01 <u16> 00 00`. So the family needs its own reader; `docs/specs/scenario-script.md` records the
difference in a table.

**`.nat` width rule**: the body divides by a stride on 127 of 290 names, but the u24 count does not
relate to the body (actname: count 4,770, body 5,450), so divisibility alone proves nothing. The
exact-fit search found 6 of 303 rows, with five different `(h, stride)` pairs. **0 promoted.**

**`.beff`**: exact-fit search found 9 of 102 rows with three different layouts (`h12 s4`, `h0 s12`,
`h0 s16`), so no layout is the family rule. `em0200/em0210/em0220.beff` are 36 records of 16 bytes —
three files, under the three-example rule. **0 promoted.**

**Matrix**: 75,342 rows; identified 74,906; decoded **56,407**; not proved **1,465**; no 656;
unchecked **16,814**; 35 families.

## Scenario-script whole-family pass (Agent 2, 2026-12-12, second commit)

`Invoke-DqixScenarioPass.ps1` ran over all 15,071 rows: `SB2` magic **0**, markup tag **13,550** (90%),
printable run of 8 or more **14,619** (97%), head `01 <u16> 00 00` 6,661 (44%). The content is one
thing; the head is not a proved field. The matrix `decode_basis` for the family now says this.

## `.nat` field study and `.beff` 16-byte test (Agent 2, 2026-12-12)

**`.nat`**: on `itemplace2.nat` (17,566 B) and `itemdt_d_en.nat` (4,171 B) the first three bytes are
**8 x size + 1** (140,529 and 33,369), which is a size relation, not a record count. Their text tail is
not text (`A$'moG$/B/`, `catho`); `actname.nat` has flag 1 and a real tail (`Attack`, `Defend`). So the
family holds at least a text table and a bit-packed table, and the u24 gives no record width.
**0 of 303 promoted.**

**`.beff`**: `em0200/em0210/em0220.beff` are 580 B = 4-byte head + **36 records of 16 bytes**. As 8
u16 the record is the same rising list (36, 52, 100, ...). As 4 floats every record is 0 except the
last: **0.52, 0, 1, 1** (`em0200`) and **0.52, 0, 0.8, 0.8** (`em0220`). Whole-family float tests:
permissive (<=1e6, not NaN) passes 101 of 102, strict (0 or 1e-3..1e5, 10 percent non-zero) passes
**0 of 102**. Three files is under the three-example rule. **0 promoted.**

Docs: `docs/specs/nat-beff-study.md`.

## `scenario-script` strings extracted (Agent 2, 2026-12-12)

`tests/readers/scripts/DqixScenarioStrings.cs` reads all 15,071 rows as 8-byte cells: **13,457 rows
carry at least one string**, **94,797 strings**, **801,046 characters**, 1,614 rows none, longest 216.
Markup (`<ADD>`, `<SHOP=15>`, `<:u>` = ü, `<^e>` = ê, `\n`) is kept as written. Longest read-back:
` Flegming// Plut<^o>t que de sortir de la ville<`.

**No row promoted.** A padded cell ends a line but a sentence continues later, so the line break is not
proved and joining would invent a boundary. The strings are a measured reading aid, not a decode.

**Opcode table**: first byte of every non-text cell — `0x00` 193,119 cells/14,999 rows (padding), and
the only non-printable bytes that recur widely are `0x01` (12,904 rows), `0x10` (12,704) and `0xFF`
(8,303). **No opcode is named**: a cell's first byte is not an argument count, and no source names
these codes. Doc: `docs/specs/scenario-strings.md`.

## Cell joins, opcode leads, fourth .beff (Agent 2, 2026-12-12)

**Two string outputs.** `cells.csv` (raw, 94,797 lines, 801,046 chars, 13,457 rows) and
`joined-lines.csv` (line runs across padded cells, 78,489 lines, 852,128 chars, 13,491 rows, basis
`not proved`). Joins measured: **23,561** padded-cell-then-text borders; 200 sampled where both sides
read as text, and every one rebuilds a word: `ata cou`+`ld not b` = `ata could not b`,
`reen. W`+`ho knows` = `reen. Who knows`, `enza pe`+`rdere or` = `enza perdere or`.

**Opcode lead layouts: no byte reaches 90 percent.** `0x01` top `0x0A 0x00` 3.3% of 12,904 rows;
`0x10` top `0x0B 0x01` **23.8%** of 12,704; `0xFF` top `0xFF 0xFF` **14.7%** of 8,303. The highest is
23.8%, so the measurement stops and **nothing is named**.

**Fourth 580-byte `.beff`**: `z023120.beff` exists. `4 + 36*16` holds on 4 of 4 580-byte rows, so those
4 move to `not proved` (fields not proved). Its last record reads `0, 1.3, 1, 1` as floats.

**Matrix**: 75,342 rows; identified 74,906; decoded 56,407; not proved **1,469**; no 656; unchecked
**16,810**; 35 families.

## SCRIPT_STRINGS stage, cell-type census, 456-byte group (Agent 2, 2026-12-12)

**For Agent 1 (census / Text page)**: a new preparation stage `strings` writes the workspace directory
**`SCRIPT_STRINGS`** (registered in `DqixPreparationStages.ps1`, run from `Invoke-DqixRomPreparation.ps1`,
upstream `extraction`). It runs `Export-DqixScriptStrings.ps1` over `UNPACKED` and writes:
`cells.csv` (source_path, member, row, cell_index, text), `joined-lines.csv` (source_path, member, row,
start_cell, end_cell, text), `refusals.csv`, `summary.json`. The Text page and the export can offer
these two files as they are: the text is the delivered part, and the opcode meaning is not proved.
No ROM prep was run for this; the stage output was measured against the existing workspace
`ws/a5bbe96f69256d97/b-251d452f2153/UNPACKED`: 1,570 sources, 45,915 members, 267,583 cells, 307,080
joined lines, 2 refusals (`D06G0.gp2`, `X04P0.gp2`: package with no members).

**For Agent 3 (viewers)**: `cells.csv` and `joined-lines.csv` are RFC-4180 CSVs, UTF-8, comma, quoted
when needed. `row` is 1-based within its source. `cell_index`/`start_cell`/`end_cell` are 0-based 8-byte
cell numbers. `text` keeps the markup `<ADD>`, `<SHOP=15>`, `<END>`, `<PAGE>`, `<:u>`, `<^e>`, `<1>`,
and the two-character `\n`. A joined line stops after 64 cells; a raw run after 512 characters.

**Cell-type census (15,071 rows, 2,754,508 cells)**: text 132,115 (4.8%), `0x01` 60,488 (2.2%), `0x10`
51,392 (1.9%), `0xFF` 45,116 (1.6%), **other 2,465,397 (89.5%)**. The three candidates cover only 5.7%
of cells, so the opcode meaning stays unproved. Strings are this family's deliverable.

**456-byte `.beff` group (79 rows)**: all rows are the same size, so every `(head, stride)` that divides
456 fits all 79 — the test cannot choose, and `456 - 4` is not divisible by 16, so the proved 580-byte
shape does not hold. **0 promoted**; the 79 stay `unchecked`.
## Agent 2, 2026-12-12: caps removed, real preparation, two blocks sampled

- The two output files no longer truncate: a joined line runs to the end of its source and a raw run to
  its full length. Totals over the 1,570 sources: **212,991 cells (69,246,996 characters)**,
  **193,158 joined lines**. `cells.csv` 80,693,802 B, `joined-lines.csv` 80,350,445 B.
- One real preparation was run into a temporary workspace (`%TEMP%/a03-prep`), on the owner's approval,
  to have `SCRIPT_STRINGS` in a build end to end. The first attempt stopped on
  `Missing pinned converter: apicula.exe`; the pinned tool (SHA-256 `b546d359...597d8`) was copied from
  the main checkout into the worktree and the run repeated.
- Two unchecked blocks were sampled, 120 rows each: `texture-member-no-shape` is 640 `.bcfg` rows
  (head `01 03 00 00`), now named **`bcfg-config`**; `unnamed-bytes` holds 139 `.svn` repository files,
  now named **`svn-metadata`**. Both stay `unchecked`. Families 35 to 37; all other totals unchanged.
- `.beff` 456-byte group: stopped, as the owner directed. Equal sizes make the size test blind.

## Agent 2, 2026-12-12 (continued): reuse cost measured and fixed, first real strings build

- **Reuse cost.** An incremental run decided every finished stage was a hit, then spent the whole build
  time verifying it: `DqixPreparationFiles.Verify` re-hashes every output file and then walks the whole
  stage again, and `Hash` re-walked the whole ancestor directory chain for every single file. On this
  machine one full build does 4,408 s (73.5 min) of stage action over 154,000 files and 1.6 GB.
- **Fix, measured:** the ancestor check is now done once per directory per Verify/Capture call. Every
  file is still hashed and every ancestor is still refused if it is a reparse point; no check is dropped.
  Same stage, same hashes, measured twice in one sitting: **89.81 s before, 29.51 s after** (stage `2d`,
  13,337 files, 170,477,871 B). `Test-DqixPreparationIncremental.ps1` still passes: 422 checks.
- `DqixPreparationFiles.cs` is a declared dependency of the `checkpoint` stage only, so this change
  invalidates the checkpoint stage and nothing else.
- **First real SCRIPT_STRINGS build:** stage time 56.4 s, 4 files, 161,044,953 B
  (`cells.csv` 80,693,802, `joined-lines.csv` 80,350,445, `refusals.csv` 182, `summary.json` 524).
  Counts match the measured run: 212,991 cells, 69,246,996 characters, 193,158 joined lines.
- New spec `docs/specs/bcfg-family.md`: the consumer symbol is
  `Object3D::LoadFromCCHROrCMOTArchive(..., BCFG::AnimationRecord*)`, 29 of 640 `.bcfg` rows contain the
  raw `BCA0` magic, 532 are high-entropy with no magic, and no field is named.