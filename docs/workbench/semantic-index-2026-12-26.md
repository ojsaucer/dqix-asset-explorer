# Semantic index generator and monster coverage, 2026-12-26

Agent 1 delivery for the semantic-index phase. Contract response: **agreed with amendments**, see
`docs/workbench/agent1-semantic-contract-response-2026-12-26.md`. The generator writes only to the
prepared user workspace; no ROM-derived asset or index is committed to the repository.

## Files

- `src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs` — standalone read-only generator.
- `scripts/Build-DqixSemanticIndex.ps1` — `-Workspace <root> [-Out <dir>] [-InventoryPath <file>] [-Force]`.
- `scripts/Test-DqixSemanticIndex.ps1` — targeted contract, coverage, incremental and recovery test.
- `docs/workbench/agent1-semantic-contract-response-2026-12-26.md` — Phase A response.

No existing shared file, `Program.cs`, csproj, or `DqixSemanticIndex.cs` was changed. The generator
compiles with existing native helpers (`DqixGpcVerifier`, `DqixAssetContainers`, `DqixGp2Extractor`,
`DqixExportRules`, `DqixTextureEvidence`) under Windows PowerShell 5.1, without re-running preparation.

## Research and reuse

- Table/container layouts and the model chain were reused from the existing reader
  `tests/tables/monsters/DqixMonstersTable.cs`, `docs/specs/monsters-table.md`,
  `docs/workbench/monster-naming-pilot.md`, `DqixMonsterNamingPilot.cs` and
  `DqixMonsterRelationshipProvider.cs`. The pilot's source-bound combat loader chain is the
  provenance model for `mon_data code -> enemy.gp2 member -> .mon NARC -> .cchr/.cmot NARC -> BMD0`;
  the generator does not claim runtime execution, and it does not use a recomp runtime.
- `DqixTextureEvidence` supplies TEX0 texture entries, palette identities and exact material
  texture-name bindings.
- Owner research references used for record/name interpretation (DQ9 Modern 3DS checkout
  `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`):
  - `references/wiki/Monsters.md`: `mon_data`/`mon_btldata`/`mon_list` layouts, internal number,
    `kind`, codes, shared codes and `enemy.gp2` package structure.
  - `references/wiki/Articles.md`: name grammar word.
  - `references/wiki/Bitmap-Font.md`: every glyph name is the text markup tag (`<'e>`, `<1>`, ...).
  - `references/wiki/Event-Text.md`: accent tag families per language.
  - `references/wiki/Alchemy-Recipes.md`: `<1>` is an apostrophe and `<:u>` a diaeresis.
  - `Monsters.md` also records the `mon_list +0x0C` list number as the chest-table monster
    number, not an internal record number or bestiary number.

## Output and source binding

Workspace: `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`
(display-only path; generated files contain no absolute machine path).

- `SEMANTIC_INDEX/semantic-index.json` — SchemaVersion 1, 10,224,898 bytes, SHA-256
  `ab9cdc9e9ab2c81aea0bb0f166a41f807b57703725e7cb691bd71d8256b69725`.
- `SEMANTIC_INDEX/semantic-index.manifest.json` — `Status: complete`, same input hashes, output and
  evidence hashes.
- `SEMANTIC_INDEX/state.json` — incremental fingerprint state.
- `SEMANTIC_INDEX/evidence/monster-names.tsv` — 871,233 bytes, SHA-256
  `fec75cffec424fd548498f4c938c387711973f7456b02bd93106b6a29c6e9765`.
- `SEMANTIC_INDEX/evidence/monster-links.tsv` — 6,078,038 bytes, SHA-256
  `548a8b13e26496b40c6b546db854706f79050b00aa8f900d30b38b9c94ea5d50`.
- `SEMANTIC_INDEX/evidence/monster-models.tsv` — 66,405 bytes, SHA-256
  `466a7d8b98d004a01d5b2c47b7076390b7dfae10aa76826748d6bce2cb3c5c2b`.

`RomSHA256` is read from `checkpoint/viewer-checkpoint.json`:
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
Source fingerprint: `2967cfa2d1d209300c7ec7b011d897728554948215270a578c2c97285f311e36`.

Inputs hashed in `Source.Inputs`:

| Path | SHA-256 |
| --- | --- |
| `UNPACKED/data/data/prm/mon_data.gp2` | `3ad7e482584520e1d5c2b4befdad7788b90acd84130f7d7b83f5e3b989e5b559` |
| `UNPACKED/data/data/prm/mon_list.gp2` | `ca0aad1c052de3a545db1f1fd0a71c9fb03afc774be4420beebf643931204cc9` |
| `UNPACKED/data/data/prm/mon_btldata.nat` | `667160c25d266f4177814d7a7c8f2c990f9696602e96b15c836a1bb38e734421` |
| `UNPACKED/data/data/pack_lv5/enemy.gp2` | `859587b0e2c45ccb1bd866191f66a6ef2372d49270cffc334269dd962c34fa3a` |
| `checkpoint/viewer-checkpoint.json` | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| `inventory:universal-inventory.json` (explicit `-InventoryPath`) | `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee` |

## Monster coverage (438 definitions)

- 438 monster entities `monster:0001` .. `monster:0900` (monster numbers are the `mon_data`/`mon_btldata`
  internal numbers, not bestiary order). Entity array sorted by `EntityId` ordinal.
- Internal numbers kept separate: `Internal.MonsterNumber` = `mon_data +0x08` joined to
  `mon_btldata +0x00`; `Internal.BestiaryNumber` = `mon_data +0x10` (`kind`). `mon_list +0x0C` is
  recorded only as `Metadata.MonsterListNumbers`, never as bestiary or internal number.
- 2,185 verified name entries: five languages (`de,en,es,fr,it`) for 437 definitions. Definition
  `monster:0900` (`z060c`) stores an empty name in all five `mon_data` members. It is emitted as an
  entity with its model, textures, animations and battle stats, no guessed name, and five explicit
  `Metadata.UnresolvedRelationships` / manifest unresolved reasons. This is the only unresolved
  item (`UnresolvedCount: 5`, `Ambiguous: 0`).
- 312 distinct model codes resolve to the exact `<code>.mon` GPC member in `enemy.gp2`; all 438
  definitions get a verified package link, model link and gameplay-record link. Each `.mon`
  package was parsed through its NARC children and LZ10 `.cchr`/`.cmot` NARCs; all 438 definitions
  resolve to exactly one BMD0 model. The extra BMD0 in inventory belongs to an unused `_f` package
  with two models and is not assigned to any monster definition.
- 1,205 embedded TEX0 texture entries across the 438 definitions; 1,205 verified texture links.
  Texture resources use the containing BMD0 inventory id with `Role="embedded-texture"` and cite the
  TEX0 entry index, raw name, format, dimensions and material-binding count.
- 5,419 animation links (`inferred`): 4,231 BCA0, 107 BTA0, 205 BMA0 and 876 BCFG members in the
  monster's verified `.mon` package. Package membership is exact; runtime clip assignment is not
  traced, so these links stay inferred.
- 678 `variant` links (`verified`): equal `mon_data` code or equal bestiary kind. 183 definitions are
  in shared model-code groups (largest group 8); 185 are in multi-member bestiary groups; 308
  distinct bestiary numbers; 312 distinct model codes.
- Shared model metadata: `SharedModelGroup`, `SharedModelMonsterCount`,
  `SharedModelMonsterNumbers`, `SameBestiaryMonsterNumbers`, `VariantCount` (bestiary group size).
- Gameplay metadata from `mon_btldata`: `Hp`, `Mp`, `Attack`, `Defense`, `Agility`, `Experience`,
  `Gold`; `Family`, `Level`, `Metal` from `mon_data`. Proof rows still hold: slime 8 HP / 10 ATK /
  7 DEF / 2 EXP / 4 G; blastoad bestiary 180, 356 HP / 163 ATK / 160 DEF.
- Geometry from the BMD0 MDL0 header: vertex, polygon, triangle and quad counts, material count and
  model name. `GeometryComplexity` = `TriangleCount + 2 * QuadCount`.
- `RenderingSupport` and `ExportSupport` are `null`: per-model rendering/export was not tested here.
  No pink-exception rule, texture binding rule or palette rule was changed; the 117 pink models /
  183 materials remain documented exceptions.

## Names and markup handling

Names are stored raw in `evidence/monster-names.tsv`. Display names resolve only proved markup:
`<1>` apostrophe, `<ss>` ß, `<~n>` ñ, and the accent tags `<'>` acute, `` <`> `` grave, `<^>`
circumflex, `<:>` diaeresis, `<,c>` cedilla as established by the owner research glyph/table pages.
German grammar annotations `[gs]`, `[g']`, `[ges]`, `[adjf]`, `[adjm]`, `[adjn]`,
`[sgl_inf_1]`, `[sgl_inf_2]` are not part of the displayed name.

`mon_list` cross-check (345 records per language, 310 of 312 distinct codes matched; `b300a` /
monster 800 and `z060c` / monster 900 are absent from `mon_list`):

- `en`, `es`, `fr`, `it`: 310/310 matched codes have equal display names to `mon_data`.
- `de`: 286/310 equal after markup/annotation normalization; the remaining 24 show German grammar
  inflection in `mon_list` (for example `Garstige[adjm] Geist[ges]` in `mon_data` vs
  `Garstiger Geist` in `mon_list`). For matched codes the display name is therefore taken from the
  exact `mon_list` entry after markup decoding, with both stored strings retained in evidence;
  `mon_data` remains the raw name source. Missing-code names fall back to `mon_data` display.
- `z060c` is blank in every language and gets no verified name.

## Model and texture notes

- Geometry and texture counts come from the actual BMD0 bytes; material bindings come from
  `DqixTextureEvidence`'s exact raw-name pairing. No filename-similarity or record-order inference is
  used.
- One model, `z017b` (goodybag, monster 44), has non-ASCII raw TEX0 texture name bytes. It is kept
  as `raw16:<hex>` with 3/3 native material bindings matched; no ASCII name was guessed.
- Embedded textures repeat the BMD0 `ResourceId` under `Role="embedded-texture"` (contract amendment
  1). Resource paths use `UNPACKED/<inventory OriginalPath>` with forward slashes and `!` nesting.

## Incremental and recovery behaviour

- `state.json` binds `SchemaVersion`, generator version, ROM hash and every input hash. An unchanged
  rerun returns `unchanged` without rewriting the index or evidence.
- Every run first writes `manifest Status=incomplete` atomically, then builds into temporary files
  and replaces the index/evidence atomically. `Status=complete` and `state.json complete` are
  written only after the whole generation succeeds. A failed or interrupted run leaves
  `Status=incomplete`; the next run rebuilds instead of trusting the stale index.

## Measurements (this machine, Windows PowerShell 5.1)

- Full forced generation with PowerShell startup and `Add-Type` compile: 12.4 s.
- Incremental unchanged rerun (startup, compile, input hashing and state check): 5.0 s.
- Targeted test `scripts/Test-DqixSemanticIndex.ps1` (temp build, contract/coverage validation,
  incremental rerun, simulated incomplete marker rebuild, validation): 1 m 44.7 s, PASS.
- Output index: 10,224,898 bytes; manifest and evidence hashes above.
- Test command:
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Test-DqixSemanticIndex.ps1 -Workspace <workspace> -InventoryPath <inventory>`

## Not done / limits

- No `DqixSemanticIndex.cs` reader or GUI change: Agent 2 owns `Data/**` and `DqixSemanticIndex.cs`.
- Runtime animation assignment, field variants, rendering/export status, and pink-exception clearance
  were not established; those fields are null or inferred as stated.
- `tests/registry.json` and the full gate still need Agent 2 to add `Test-DqixSemanticIndex.ps1`.
- The canonical inventory is outside the prepared workspace, so the real run passed
  `-InventoryPath`; the contract default path is `<workspace>\UNIVERSAL_INVENTORY\universal-inventory.json`.
