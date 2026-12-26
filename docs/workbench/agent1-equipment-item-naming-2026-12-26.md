# Agent 1: equipment and item naming in the semantic index, 2026-12-26

Status: **implemented and measured on the prepared workspace**; no UI change, no exe build.
Branch `work/agent1-equipment-item-naming-2026-12-26` off `release/v1.0-integration` `abed381`.
Generator: `DqixSemanticIndexGenerator/1.1`. SchemaVersion stays **1**.

## 1. What changed

- `src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs` (new) and
  `src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs` (now a partial class, generator 1.1):
  add 944 `equipment:<5-digit id>` and 1,178 `item:<5-digit id>` entities next to the unchanged
  438 monsters. Equipment items also appear as `item:<id>` with a `verified` `equipment` link.
- Inputs: `itemname_<lang>.nat` (5 languages), `itemdt_{w,s,b,u,h,a,l,d}_<lang>.nat`,
  `itemdt_t_<lang>.nat`, `chara_pc.gp2`, `chara_pd.gp2`; all read with the existing
  `DqixGpcVerifier` archive reader and layouts in `docs/workbench/nat-data-tables-2026-12-17.md`
  and `DqixGameplayData.cs`. No new archive/table parser for a table that already had a reader.
- Each entity records: 5 verified localized names from `itemname` by item id (stored raw name kept
  in evidence; display markup decoded, including `<oe>`/`<OE>`, `<,>`, `<6>`/`<9>`, `<66>`/`<99>`);
  internal item id and equipment entry index; category and, for weapons, weapon type from the
  stats kind field (stored kind = subtype + 1, order in `references/wiki/Item-Kinds.md`);
  appearance/model-selection fields; field (`p_`, `chara_pc`) and menu (`d_`, `chara_pd`) model
  links; embedded TEX0 texture links (existing `ParseBmd`/`DqixTextureEvidence`, containing model
  ResourceId, role `embedded-texture`); external NSBTX texture links (`p_g`/`p_r`/`p_a`);
  item icon (`d_<letter><nnn>.spr`); gameplay record link and stats/price fields; evidence and
  confidence per link.
- Confidence: `verified` only for direct runtime-traced mappings already in
  `docs/workbench/ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md` (7 mappings, including
  the preserved Rusty Sword and Rusty Shield with their SHA-256), and for table/name/join
  evidence. Own-number model, icon and most texture links are `inferred` from the proved naming
  rule and exact archive member presence. Shared visual assets observed in the same controlled
  runtime changes are extra `other` links with confidence `ambiguous`.
- Preserved mappings: Rusty Sword `20024 -> p_w024.nsbmd`
  (`d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c`) and Rusty Shield
  `21009 -> p_s009.nsbmd` (`0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6`)
  stay `verified`; the inferred menu links never overwrite the field links.
- No relationship is inferred from visual resemblance, filename similarity or record order.
- Price: buy price from the price code and word (`0xFFFF`=2w, `0xFFFE`=2w+1, `0xFFFD`=2w-1,
  `0xFFFC`=10w, literal code otherwise; code 0 means no shop price, `Price` null). `PriceWord`
  and `PriceCode` are kept raw. Sell price is not asserted: repo spec and reference wiki disagree.
- Contract: no version bump. SchemaVersion 1 already defines `equipment`/`item` entity types,
  relationship types and equipment metadata keys. This change uses them and adds extra established
  metadata allowed by amendment 3 (`ModelSelection`, `ModelVariants`, `ModelLinks`,
  `TextureDependencies`, `ItemIcon`, `SharedVisualAssets`, `SharedModelGroup`,
  `SharedModelItemIds`, `UnresolvedRelationships`, raw stats fields). Manifest keeps all monster
  fields (`DistinctModelCodes` 312, `MonListCrossCheck`, monster `Unresolved` 5) and adds
  `EquipmentItemCoverage`. Three evidence TSVs are added under `evidence/`.

## 2. Before / after coverage

Before this change the index had 438 monsters, 312 model codes, 2,185 verified names; there were
no equipment or item entities, names, model/texture/icon links or gameplay records in the index.

After (measured on the prepared workspace, ROM SHA-256 `a5bbe96f...`):

| Set | Definitions | Names per language (de/en/es/fr/it) | Verified model | Inferred model | Ambiguous model | Shared-visual-asset model | No dedicated model |
| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: |
| Equipment | 944 | 944 each | 5 | 706 | 0 | 0 | 233 |
| Items | 1,178 | 1,178 each | 5 | 706 | 0 | 0 | 467 |
| Monsters (unchanged) | 438 | 2,185 total (helper 0900 blank) | 438 | — | — | — | — |

- Total entities 2,560; verified names 12,795; inferred relationship rows 13,627; ambiguous
  relationship rows 6 (3 shared visual asset candidates x equipment+item entity); monster
  `Unresolved` stays 5. Relationship rows by type/confidence are in the relationship manifest:
  equipment has 3,988 inferred rows (icons 753, models 1,268, textures 1,967) and 960 verified
  rows (944 gameplay-record + 5 model + 11 texture); items have 2,138 verified rows (1,178
  gameplay-record + 5 model + 11 texture + 944 `equipment` links) and 4,220 inferred rows
  (icons 985, models 1,268, textures 1,967).
- Categories with no dedicated model (equipment): accessory 52, body 27, footwear 14, gloves 16,
  head 13, legwear 8, shield 10, weapon 93; items add tool 234 (all tools).
- Icons: equipment 753 linked / 191 missing; items 985 linked / 193 missing.
- Shared visual assets: 152 links per set (149 gloves/footwear own-number `p_g`/`p_r` textures on
  the shared rig + 154 body `p_a` arms textures are recorded per item; 3 runtime-traced ambiguous
  candidates: `12193` hair model/texture, `16256` body model). They sit beside the primary model
  link, so a shared field texture does not make an item look model-less when it has a menu model.
- Many-to-many: 562 items have both field (`p_`) and menu (`d_`) model links; the same model
  resource id appears on `equipment:<id>` and `item:<id>`. No two item ids share an own-number
  model member in this data (0 shared model groups); the schema and code still group shared
  members if found.
- Explicit unresolved records: 246 equipment and 480 item entities have at least one unresolved
  relation; full 480-entry list is in the workspace manifest `EquipmentItemCoverage.Unresolved`;
  the relationship manifest lists the IDs by gap.

## 3. Commands and measurements

```powershell
$ws = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'
$inv = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'

# Build the index (writes $ws\SEMANTIC_INDEX\)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Build-DqixSemanticIndex.ps1 -Workspace $ws -InventoryPath $inv -Force

# Contract test: synthetic ROM-free gate mode
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Test-DqixSemanticIndex.ps1

# Contract test: real workspace (generates to temp, checks contract, incremental, recovery)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Test-DqixSemanticIndex.ps1 -Workspace $ws -InventoryPath $inv

# Agent 1 equipment/item test on the generated index
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixEquipmentItemSemanticIndex.ps1 -IndexDir "$ws\SEMANTIC_INDEX"

# Coverage numbers printed from the generated manifest
py -c "import json; m=json.load(open(r'$ws\SEMANTIC_INDEX\semantic-index.manifest.json',encoding='utf-8')); print(json.dumps(m['EquipmentItemCoverage'], indent=1))"
```

Measured output (automated/headless, not manual GUI):
- Generator: `complete SchemaVersion=1 Entities=2560 VerifiedNames=12795 Inferred=13627 Ambiguous=6 Unresolved=5 Equipment=944 Items=1178 SourceFingerprint=bf8848e2a74edbf34a08639b7e4a89203c2ab2c73ce708f498091b60b6a14e3d`.
- The generated index is not committed; it lives in the workspace `$ws\SEMANTIC_INDEX` and is rebuilt for each workspace. A file SHA-256 includes the `GeneratedUtc` timestamp, so it changes on every rebuild even when the content counts are identical. Treat any file hash as a point-in-time observation, not reproducible evidence.
- Reproducible facts for the 1.1 run: 2,560 entities (438 monsters, 944 equipment, 1,178 items); 12,795 verified names; 13,627 inferred and 6 ambiguous relationship rows; 5 monster unresolved entries; `semantic-index.json` 37,160,931 B; `semantic-index.manifest.json` 95,235 B; source fingerprint `bf8848e2a74edbf34a08639b7e4a89203c2ab2c73ce708f498091b60b6a14e3d`.
- The 1.1 workspace files were overwritten by the 1.2 run (index `GeneratedUtc` 2026-12-26T13:56:35.4142299Z; manifest `GeneratedUtc` 2026-12-26T13:56:37.8239169Z). The earlier 1.1 file SHA-256 values are withdrawn: no committed copy exists and their generation UTC time was not recorded with them.
- `tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1`: PASS, 42,511 checks.
- `scripts/Test-DqixSemanticIndex.ps1` gate mode: PASS, 8 synthetic contract checks.
- Real workspace contract test: PASS, `validated entities=2560 monsters=438 equipment=944
  items=1178 verifiedNames=12795 inferred=13627 ambiguous=6; incremental: unchanged; recovery:
  rebuilt identical content except GeneratedUtc and manifest verified`.
- No GUI was opened; no exe was built. Automated/headless results only.

## 4. Relationship manifest

`docs/workbench/agent1-equipment-item-relationship-manifest-2026-12-26.json` holds source and
output hashes, coverage per language and class, relationship counts by type/confidence,
preserved and traced mappings, shared asset counts, unresolved IDs by gap and rule gaps. It has
no ROM name dump and no absolute machine path. Commit `66cd4f9` updated it to generator 1.2;
the output hashes in it are point-in-time hashes of the workspace files, not committed files.

## 5. Remaining gaps

- 233 equipment definitions have no own-number `p_`/`d_` model: 52 accessories have no model
  family; 181 have no own-number part. Shared model assignment is not established.
- 234 tools have no 3D model family in `chara_pc`/`chara_pd`; icon and gameplay records only.
- 191 equipment and 193 item icons have no `d_<letter><nnn>.spr` member; not guessed.
- 2 embedded texture checks failed material binding parse at 1.1 (`equipment:13028` menu `d_b028.nsbmd`;
  `equipment:20812` field `p_w812.nsbmd`); closed in generator 1.2 (`66cd4f9`).
- `itemdt_b_es.nat` names block holds 180 names for 183 entries; names are joined from
  `itemname_es.nat` by item id instead.
- 3 shared visual asset candidates remain `ambiguous` (hair family for `12193`, body family for
  `16256`).
- Not run: runtime re-probe of the 7 traced mappings or a ROM-wide load probe; GUI/display checks;
  exe build. Those results from earlier research are cited, not re-observed in this turn.
