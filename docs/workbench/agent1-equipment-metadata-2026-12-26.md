# Agent 1: equipment sorting/filtering metadata and gap closure, 2026-12-26

Status: **implemented and measured on the prepared workspace**; no UI change, no exe build.
Branch `work/agent1-equipment-item-naming-2026-12-26` at base `6b566f9`.
Generator: `DqixSemanticIndexGenerator/1.2`. SchemaVersion stays **1**.

## 1. Deliverables

- Extended index: 2,560 entities (438 monsters unchanged, 944 equipment, 1,178 items).
- Manifest `EquipmentItemCoverage` adds `NewFields`, `Section6Metadata` (field confidence
  counts, vocation compatibility by category, character restriction breakdown, shared model
  group count, sell-price refusal and before/after counts) and the updated gap list.
- New metadata keys on every entity, with evidence and confidence per field:
  `TechnicalFilename`, `TechnicalFilenameConfidence`, `TechnicalFilenameStatus`,
  `TechnicalFilenameReason`; `VocationCompatibility`, `VocationCompatibilityStatus`,
  `VocationCompatibilityConfidence`, `VocationCompatibilityReason`;
  `CharacterRestrictions`, `CharacterRestrictionsStatus`, `CharacterRestrictionsConfidence`;
  `SharedModelGroupConfidence`; `PriceConfidence`, `PriceStatus`; `UsedByWordRaw`.
- Code: `src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs` (fields, counts, manifest
  section), `src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs` (material-binding null
  handling, generator 1.2).
- Tests: `tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1` now 46,958 checks;
  `scripts/Test-DqixSemanticIndex.ps1` checks the new metadata and exact counts.
- Relationship manifest updated: `docs/workbench/agent1-equipment-item-relationship-manifest-2026-12-26.json`.

## 2. Section 6 fields and confidence

All 944 equipment definitions. Item entities that duplicate gear carry the same metadata
objects; tool items carry the equipment fields null with explicit `unresolved` status.

| Field | Confidence counts (equipment definitions) | Evidence and meaning |
| --- | --- | --- |
| In-game name | verified 944 (4,720 localized name entries: 944 per language) | `itemname_<lang>.nat` by item id; markup decoded, raw stored name in evidence. |
| Technical filename | verified 5, inferred 706, unresolved 233 | Primary own-number model: field `p_` member first, else menu `d_` member. Verified only for the 5 runtime-traced model links; inferred by the confirmed naming rule and exact member presence; null with `TechnicalFilenameReason` when no own-number part exists. |
| Equipment category | verified 944 | `itemdt_{w,s,b,u,h,a,l,d}_<lang>.nat` category table (weapon 268, shield 45, body 183, legwear 85, head 132, gloves 78, footwear 101, accessory 52). |
| Weapon type | inferred 268, not applicable 676 | Stored weapon kind minus 1 in 1..12; published subtype order (`Item-Kinds.md`). |
| Attack | verified 944 | Stats record word 5 bits 0-9; published rows checked in `docs/workbench/equipment-table-2026-12-11.md`. |
| Defense | verified 944 | Stats record word 5 bits 10-19; same proof rows. |
| Price (buy) | verified 831, unresolved 113 | Buy price from price code and word (`0xFFFF`=2w, `0xFFFE`=2w+1, `0xFFFD`=2w-1, `0xFFFC`=10w, literal otherwise). Code `0` (113 equipment rows) means no shop price, `Price` null, raw `PriceWord`/`PriceCode` kept. This is not a sell price. |
| Vocation compatibility | inferred 631, unresolved 313 | Stats word 4 bits 0-11; bit `v-1` is vocation `v` in level-table order (warrior, priest, mage, martial artist, thief, minstrel, gladiator, armamentalist, paladin, sage, luminary, ranger). Applied to categories 2..7 only (body 183, legwear 85, head 132, gloves 78, footwear 101, accessory 52 = 631). Weapons (268) and shields (45) carry mask 0 and are `null` + `unresolved`: USA ARM9 `0x020dd4c4` uses vocation skill trees for them; per-item skill-tree compatibility is not in the table. |
| Character restrictions | inferred 944 | Stats word 4 bit 27 = sex 0 (male) may wear, bit 28 = sex 1 (female) may wear; bit 29 = sex lock not lifted by accessory 18048; bit 29 of the preceding word = protagonist-only refusal `0x100`. Measured: 823 both, 40 male-only, 81 female-only, 0 neither; 20 sex-locked; 8 protagonist-only. Counts match the EU tables' published counts; bit meanings cited from USA ARM9 `0x020dd4c4` and `0x020dd6f8` (`references/wiki/Items.md`, `Character-Presets.md`). |
| Associated model availability | verified 5, inferred 706, no-dedicated-model 233 | Existing model classes: 562 field `p_` links, 711 menu `d_` links; 52 accessories have no `p_c`/`d_c` family and 181 gear items in seven categories have no own-number part. No `shared-visual-asset` or `ambiguous` primary class. |
| Shared-model grouping | inferred 0, unresolved/null 944 | No two item ids resolve to the same own-number model member on this data, so 0 groups; grouping for the 181 no-own-number items is not established and remains null with confidence null. |

Missing own-number equipment by category: accessory 52, body 27, footwear 14, gloves 16,
head 13, legwear 8, shield 10, weapon 93 (233 total; 181 excluding accessories).
Missing icon counts are unchanged: equipment 753 linked / 191 missing; items 985 linked / 193 missing.

## 3. Gaps closed and remaining

Closed: the two embedded-texture material-binding parse failures.
`equipment:13028` menu `d_b028.nsbmd` and `equipment:20812` field `p_w812.nsbmd` both have
material index 0 with no texture-list reference (an untextured material); the existing static
binding reader returned null name bytes and the generator called `DisplayName` unconditionally.
The generator now records such a binding with an empty name and reason instead of failing the
whole model. Both models parse with no unresolved relation: `d_b028` exposes TEX0 entries
`d_b028_00` and `d_b028_01`; `p_w812` exposes TEX0 entry `p_w812_00`. No link was invented for
material 0.

| Count | Before (1.1) | After (1.2) |
| --- | ---: | ---: |
| Equipment entities with unresolved relations | 246 | 244 |
| Item entities with unresolved relations | 480 | 478 |
| Manifest unresolved list entries | 480 | 478 |
| Embedded-texture material-binding parse failures | 2 | 0 |
| VocationCompatibility null-unknown | 944 | 313 (weapons + shields); 631 inferred |
| CharacterRestrictions null-unknown | 944 | 0 (944 inferred) |
| TechnicalFilename absent | 944 | 0 (5 verified, 706 inferred, 233 explicit unresolved) |
| SharedModelGroup groups | 0 | 0 (944 null/confidence null) |
| Missing own-number equipment model | 233 | 233 |
| Equipment icons linked / missing | 753 / 191 | 753 / 191 |
| Item icons linked / missing | 985 / 193 | 985 / 193 |

Remaining (not guessed):
- 233 equipment definitions have no own-number model (52 accessories have no model family;
  181 have no part). `references/wiki/Character-Parts.md` says the fallback mapping to another
  item's part has not been found. The `itemdt` record `+0x10` model selection is established for
  face and hair items in the combined table only (`Single-Questions.md`), not for gear, and the
  combined `itemdt` layout stays refused by the repo's NAT table reader; no model link was added.
- 191 equipment and 193 item icons have no `d_<letter><nnn>.spr` member. `Item-Icons.md` says
  their icon is not established; whether the item record names an icon is not proved. No icon
  link was added.
- 234 tools have no 3D model family in `chara_pc`/`chara_pd`.
- `itemdt_b_es.nat` names block holds 180 names for 183 entries; names are joined from
  `itemname_es.nat` by item id.
- 3 shared visual asset candidates remain `ambiguous` (hair family for `12193`, body family for
  `16256`).

## 4. Sell price

Sell price stays out of the index and metadata. `docs/specs/item-prices.md` and
`tests/tables/itemprices` derive sell as `buy / 2` (rounded down), while
`references/wiki/Items.md` reads item record `+0x06` as the shop's selling price
(copper sword 15, not 75; bamboo lance 8; no-shop items still have a value).
Neither rule is proved from native shop code in this workspace. What would settle it:
disassemble/decompile the USA shop buy/sell handler that consumes `shopdata1.bin` values
0/8/20/21, or run a controlled USA runtime trace of the gold delta for a known item and compare
it with the item record `+0x06` word and with `buy / 2`. The manifest records this under
`Section6Metadata.SellPrice`.

## 5. Commands and measurements

```powershell
$ws = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'
$inv = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'

powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Build-DqixSemanticIndex.ps1 -Workspace $ws -InventoryPath $inv -Force
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixEquipmentItemSemanticIndex.ps1 -IndexDir "$ws\SEMANTIC_INDEX"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Test-DqixSemanticIndex.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Test-DqixSemanticIndex.ps1 -Workspace $ws -InventoryPath $inv
```

Measured (headless; GUI not opened, no exe built):
- Generator: `complete SchemaVersion=1 Entities=2560 VerifiedNames=12795 Inferred=13627 Ambiguous=6 Unresolved=5 Equipment=944 Items=1178 SourceFingerprint=90c42a7cf3529b884dce7f2d46e6a20cdc1372cc71261d78a7f3ee2555634248`.
- Workspace `SEMANTIC_INDEX\semantic-index.json`: 40,690,029 B, SHA-256
  `fe970f6b66d6383c58e2f3e50c6f171c3650d99d0807b5078def006bddf3d5f6`. This is a
  point-in-time observation: `GeneratedUtc` `2026-12-26T13:56:35.4142299Z` is inside the file,
  so every rebuild has a different hash. The index lives in the workspace and is not committed.
- Workspace `SEMANTIC_INDEX\semantic-index.manifest.json`: 162,741 B, SHA-256
  `ffde33e43d7fcd6bd14dea3f7420b1848d95eb5d7f55abcdebdcd5162c44c60c`. Point-in-time
  observation with `GeneratedUtc` `2026-12-26T13:56:37.8239169Z`; not committed.
- Reproducible facts: entities 2,560 (438 monsters, 944 equipment, 1,178 items); verified names
  12,795; inferred relationship rows 13,627; ambiguous 6; monster unresolved 5; equipment 960
  verified rows; items 2,138 verified rows; source fingerprint
  `90c42a7cf3529b884dce7f2d46e6a20cdc1372cc71261d78a7f3ee2555634248`.
- `tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1`: PASS, 46,958 checks on the
  workspace index.
- `scripts/Test-DqixSemanticIndex.ps1` gate mode: PASS, 8 synthetic contract checks.
- Real-workspace contract test (incremental + recovery): PASS in 0 exit code, output
  `validated entities=2560 monsters=438 equipment=944 items=1178 verifiedNames=12795 inferred=13627 ambiguous=6; incremental: unchanged; recovery: rebuilt identical content except GeneratedUtc and manifest verified`.
  Measured wall time was not printed by that script. No full GUI or runtime probe was run.

## 6. Section 9 discipline table

| Reference and revision | Finding | Applicability | Licensing | Independent verification | Resulting functionality |
| --- | --- | --- | --- | --- | --- |
| `docs/specs/equipment-table.md`, `docs/specs/item-prices.md`, USA prepared `itemdt_*_en.nat` measured 2026-12-26 | Category table, record id/price/stats layout; attack, defence and buy price rules | 944 equipment definitions, 1,178 items | Repository specs and code; no external code copied | Generator validates `64N+100+L`, ids, prices and per-language equality; tests assert copper sword, leather armour, herb, exact counts | Category, Attack, Defense, Price, WeaponType metadata and sort/filter values |
| `references/wiki/Items.md` (`DQ9-Modern-3DS-main` `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`); USA ARM9 decomp addresses `0x020dd4c4`, `0x020dd6f8` cited by the wiki; `dqix-decomp` checkout `6bc290369117830e839bd363ca1536858c89d98b` symbols present | Vocation mask word4 bits 0-11 applies to categories 2..7, bit `v-1`; weapons/shields use skill trees; sex bits 27/28, sex-lock bit 29, protagonist-only bit 29 of preceding word | 631 mask rows inferred; 313 weapons/shields unresolved; 944 restriction objects | Wiki read-only reference; `dqix-decomp` is public domain (Unlicense text); no wiki text or code copied into tracked files | USA byte counts reproduce EU published counts exactly: 823 both / 40 male-only / 81 female-only / 0 neither, 20 sex-locked, 8 protagonist-only, 631 non-zero masks; tests assert leather `0xff3` (10 vocations), accessory `0xfff` (12), Rusty Sword unresolved, and exact counts | `VocationCompatibility` and `CharacterRestrictions` metadata with evidence and confidence |
| `references/wiki/Character-Parts.md`, `Single-Questions.md`, repo `v1-player-assembly-research-2026-12-23.md` | Model part naming `p_`/`d_<letter><nnn>.nsbmd`; fallback mapping for missing parts not found; `+0x10` model selection is face/hair only in combined `itemdt` | 944 equipment; 5 verified / 706 inferred / 233 unresolved | Wiki read-only; `DQ9-Modern-3DS-main` local checkout has no root LICENSE file found, no text/assets copied; repo research docs | Exact archive member presence and hash inventory check; preserved Rusty Sword/Shield hashes; tests assert counts and unresolved messages; no model link added for the 181 | `TechnicalFilename`, `ModelAvailability`, `SharedModelGroup`, unresolved model records |
| USA BMD0 bytes of `chara_pd.gp2!d_b028.nsbmd` and `chara_pc.gp2!p_w812.nsbmd`; `DqixTextureEvidence` static material bindings | Material index 0 in both models has no texture-list reference (untextured material), which the reader exposes as null name bytes | 2 equipment entities and their item twins | Repository native parser; no external code copied | Direct binding probe: `d_b028` 4 bindings (1 untextured, 3 textured), `p_w812` 2 bindings (1 untextured, 1 textured); tests assert no parse-failure unresolved and texture dependencies present | Material-binding parse failures closed; unresolved entities 246/480 to 244/478; no texture link invented |
| `references/wiki/Item-Icons.md`; prepared `data/data/ani` inventory | `d_<letter><nnn>.spr` rule links 985 of 1,178 items; missing icon mapping and record icon field are not established | 191 equipment / 193 item icons missing | Wiki read-only reference; no text/assets copied | Exact inventory member presence and hash; tests assert 753/191 and 985/193 and explicit unresolved messages | `ItemIcon` links unchanged for established rows; missing rows stay null + unresolved |
| `docs/specs/item-prices.md` vs `references/wiki/Items.md`; `DQ9Recompiled` `318c1745b40a8fc78ede15d34385930025ccc0e3` noted as prior conflict reference | Buy/2 vs record `+0x06` selling price | All priced items | Repo spec; wiki read-only; DQ9Recompiled GPL-3.0 not copied | Conflict verified from both sources; no native shop handler proof available in workspace; manifest records refusal and settlement test | Sell price omitted; `SellPrice` manifest entry records status, reason and what would settle it |

No ROM-derived asset file is committed. No Agent 2 file was changed. GUI checks were not run.
