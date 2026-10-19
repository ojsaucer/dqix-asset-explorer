# Research/decomp pilot audit (Wave 0, task D2)

Status: discovery report, no runtime edits. Created 2026-10-18.

## 1. Scope and method

This audit supports the verified monster/bestiary research pilot (work package L1)
and the offline decomp reference importer (I1). It is a read-only review of local
evidence inputs and the pinned decomp metadata. It does not change runtime code,
does not publish game bytes, and does not claim maintainer acceptance.

Inputs reviewed:

- `DqixAssetLinks.cs` and `dqix-asset-links.json`
- `dqix-decomp-leads.json`
- `DqixTextureEvidence.cs`
- `DqixSymbols.cs`
- `DqixModelResources.cs`
- `Get-DqixMonsterModelEvidence.ps1`
- `DqixOverlayEvidence`/runtime resource evidence usage referenced by the above
- Local unpacked ROM inputs under `UNPACKED/` (read only; hashes/paths are treated as
  private/local evidence and are not reproduced here)
- Release-bundle copies were not used as authority; root files were reviewed.

A local `ZevyaDev/dqix-decomp` checkout is **not present** in this repository. All
decomp statements below are taken from the committed evidence JSON and source
comments, not from direct source inspection.

## 2. Pinned configuration and commit state

The repository contains two related but not identical pin statements. This must be
resolved by the integrator before L1 consumes decomp references.

| Source | Repository / branch | Pinned commit | Notes |
|---|---|---|---|
| Plan D2 (`DQIX-PORTABLE-RESEARCH-WORKBENCH-PLAN.md`) | `ZevyaDev/dqix-decomp`, `decomp-matching` | `0b9299991f2a03717689e531c64804f909bafd98` | Planning baseline. |
| `dqix-asset-links.json` | `decomp-matching` (implied) | `9d6df1df52c08f9e07cf39deb357c38e1c7e0037` | Current local evidence pin. |
| `dqix-decomp-leads.json` | `https://github.com/ZevyaDev/dqix-decomp`, `decomp-matching` | `9d6df1df52c08f9e07cf39deb357c38e1c7e0037` | Previous pin `bde5d45becd39067f75b57466d9560b5826e0769`; main branch `da1ff96a145e44f96d90644d924540ae14006297`. |
| `Get-DqixMonsterModelEvidence.ps1` | `decomp-matching` | `bde5d45becd39067f75b57466d9560b5826e0769` | Older monster-evidence script pin. |
| `DqixModelResources.cs` comments | `decomp-matching` | `bde5d45...` | Older comment pin. |

Additional decomp-lead facts:

- The latest reviewed delta adds 192 commits and 2072 changed paths over the previous
  pin. The change is dominated by Overlay 31 (network/wireless) matching, regional
  EUR/JPN porting, and a build reorganization that promotes parked `sdk_o2` NSBXX
  texture/animation helpers into `src/NitroSDK/Main` as named functions.
- No new asset-linkage headers or structures were added by that delta; NSBXX
  texture-pairing logic is unchanged after relocation.
- `dqix-decomp-leads.json` records `VerifiedNativeBlockerResolution` for texture
  admission, but those are texture-library concerns, not monster-ID resolution.

Conclusion: the pilot must cite an explicit commit in every code reference and must
not silently mix `0b929999...`, `bde5d45...`, and `9d6df1df...`. The recommended
pilot pin is the newest local evidence pin, `9d6df1df52c08f9e07cf39deb357c38e1c7e0037`,
with the plan's `0b929999...` treated as a stale planning value until reconciled.

## 3. Pinned config and asset-link schema

### 3.1 `DqixAssetLinkManifest` (schema version 1)

`DqixAssetLinks.cs` defines and loads `dqix-asset-links.json`:

- `SchemaVersion` (must equal 1)
- `DecompBranch`, `DecompCommit`
- `Purpose`
- `ResolvedStrings[]`: `Address`, `Value`, `Role`, `Evidence`
- `ResolvedTables[]`: `Name`, `Address`, `Role`, `Entries[]` (`Mask`, `Extension`, `Slot`)
- `LinkageChains[]`: `Id`, `Topic`, `Source`, `Unresolved`, `Steps[]`
- `SupportingStructures[]`: `Name`, `Source`, `Fields`
- `Limitations[]`
- `DecoderNote` (present in JSON; not in the C# class, so ignored by the serializer)

Loader behavior:

- `Load`/`LoadAssetLinks` throws if the file is missing or schema version is not 1.
- `ResolvedStringsByAddress` builds a case-insensitive dictionary keyed by address.
- `ChainsById` builds an ordinal dictionary keyed by chain id.
- `ResolveChainId` does a case-insensitive substring match against `Topic` and
  `Source`. This is a convenience matcher, not a verified per-asset relation.
- `ResolveChainIds` assigns `ChainId` to `DqixTextureEvidence.StaticMaterialBinding`
  objects by trimming the binding's model name and matching it against chain topic/source.

### 3.2 Chain inventory

Five chains are present:

1. `monster-to-model` — Monster bestiary to model file.
2. `zone-object-to-model` — Zone/overlay object to model file.
3. `texture-to-model` — TEX0 texture to model/material linkage.
4. `animation-to-material` — Animation track to material/bone linkage.
5. `gp2-extraction` — Single-member GP2/GPC archive extraction.

The monster chain is the pilot's primary code path. Its source references are
`include/Resource/MonsterDefinition.h` and
`src/Combat/Overlay_14/func_ov014_021850cc.cpp`.

### 3.3 Supporting structures

Nine structures are listed: `MonsterDefinition`, `FontBankLoader`, `FontGlyphTable`,
`GlyphMetrics`, `GlyphBitmapContext`, `MessageSystem`, `BmdjSceneElement`,
`ZoneTerrainGrid`, and `Bounds3D`. Only `MonsterDefinition` is directly relevant to
the monster pilot.

### 3.4 Known limitations recorded in the manifest

- The item/field sprite filename template `/data/ani/d_%c%03d.spr` is resolved to
  USA ROM rodata, but the SPR parser function is still not matched/public C++.
- Enemy/material palette association is not established by the decomp; it is evidenced
  only by source SHA and visual review in the project pipeline.
- No ROM or extracted assets are uploaded; values are verified locally against the
  pinned USA binary.

## 4. Symbol, delink, and relocation formats

### 4.1 `DqixSymbols.cs` (texture symbol manifests, not monster IDs)

`DqixSymbols.cs` defines a separate symbol library:

- `DqixSymbolFile { Id, Path, SHA256 }`
- `DqixSymbolContext { Id, Status, Png, SHA256, RgbaSHA256, ... }`
- `DqixSymbolEntry { Id, Family, LayoutFingerprint, UnresolvedReason, Index, Width, Height, SourceIds, Contexts }`
- `DqixSymbolManifest { SchemaVersion, Kind, Producer, Coverage, SyntheticFixture, Sources, Evidence, Entries }`
- `DqixSymbolProof { SchemaVersion, Kind, EntryId, ContextId, BindingSHA256, SyntheticFixture }`

This is a texture/symbol evidence system. It is useful for palette/context proof but
does not define monster IDs or model-name mappings. The pilot should reuse its
provenance and proof style, but should not conflate symbol IDs with monster IDs.

### 4.2 Decomp relocation format relevant to monsters

From `dqix-decomp-leads.json` and `dqix-asset-links.json`:

- `MonsterDefinition` (new at the previous pin) contains `name`, `modelName`, and
  `monsterId`, plus `(USA/EUR) localizedText`.
- The record is relocated by `RelocateThreeFields_0206ef48` over a
  `Header0206f0f8 + records + string pool`.
- Record size is 28 bytes for USA/EUR and 20 bytes for JPN.
- The header/records/string-pool layout is the relocation format the pilot must
  eventually parse if it wants numeric monster IDs. The repository does not currently
  parse `mons_info2.nat` or `MonsterDefinition` records.

### 4.3 Static material binding format (`DqixTextureEvidence.cs`)

Monster/model texture linkage in the current code is represented by static material
bindings extracted from Nitro `BMD0`/`BTX0` files:

- Binding fields: `BlockOffset`, `ModelIndex`, `MaterialIndex`,
  `ModelNameBytes`, `TextureNameBytes`, `PaletteNameBytes`, `Reason`, `ChainId`.
- Names are fixed 16-byte raw NSBXX names. `ReadTrimmedName` trims trailing NULs
  for display; `RawNameEquals` compares all 16 bytes.
- `Reason` records missing/conflicting references:
  - `conflicting-material-index-lists`
  - `material-has-no-texture-list-reference`
  - `material-has-no-palette-list-reference`
  - empty string when both texture and palette references exist.
- `ChainId` is assigned by `DqixAssetLinks.ResolveChainIds`, which is a name-based
  convenience match against asset-link chain topic/source text.

This is a good evidence substrate, but it is not yet a verified monster-to-texture
edge. It proves that a model file references a texture/palette name; it does not
prove that the model is used by a particular monster.

### 4.4 Delink/relocation evidence availability

No decomp checkout is present, so delinked object files, relocation maps, and
per-function source ranges cannot be inspected directly. The available evidence is
limited to:

- committed JSON leads,
- source file/line citations in those JSON files,
- local binary verification against the pinned USA ROM.

L1 must therefore treat decomp citations as immutable references and must not
require a checkout for normal browsing.

## 5. Representative monster ID trace

### 5.1 Identity levels

The pilot must distinguish these levels. They must not be collapsed into one ID.

| Level | Current representation | Status |
|---|---|---|
| Numeric monster ID | `MonsterDefinition.monsterId` / bestiary index | Not parsed locally; only referenced by decomp. |
| Monster record | `MonsterDefinition` (`name`, `modelName`, `monsterId`, localized text) | Layout known from decomp; not decoded locally. |
| Model name stem | ASCII alphanumerics/underscore, e.g. observed `.mon` stems | Resolvable to archive member by filename construction. |
| Archive member | `data/pack_lv5/enemy.gp2 > <stem>.mon` | Verifiable with GPC2 reader (601 `.mon` members observed). |
| Parsed model | `.mon` NARC containing BMD0 model and BCA0/animation data | Parsed by existing model pipeline; member identity is byte-exact. |
| Texture binding | 16-byte raw TEX0/material names | Readable from BMD0/BTX0; association must be evidenced. |
| Game context | Bestiary, battle, field, companion archives | Partially known from overlay strings. |

### 5.2 Code path (monster-to-model)

From `dqix-asset-links.json` chain `monster-to-model`:

1. `MonsterDefinition` carries `name`, `modelName`, `monsterId`, and USA/EUR
   `localizedText`.
2. The record table is relocated by `RelocateThreeFields_0206ef48` over
   `Header0206f0f8 + records + string pool`.
3. The bestiary (Overlay 14) loader builds a filename from `modelName` via
   `sprintf(file, "%s.mon", modelName)` (resolved overlay string at `ov014:0x02189661`).
4. It loads `data/pack_lv5/enemy.gp2` (resolved overlay string at `ov014:0x02189668`).
5. `FindFilesInNarcBySubstring` locates `.cchr` (model), `.cmot` (motion), and `.bact`
   (action/script) members.
6. `Object3D::LoadFromCCHROrCMOTArchive` loads the model from `.cchr` and motion from
   `.cmot`; actions from `.bact`.
7. Companion data is loaded from:
   - `data/prm/mons_info2.nat`
   - `data/prm/itemname.gp2` / `itemname_<LG>.nat`
   - `data/prm/mon_trv%d.gp2` / `mon_trv%d_<LG>.nat`
   - `data/ani/bg_si.gp2` / `bg_si_<LG>.pac`

`DqixModelResources.ResolveMonsterModel` mirrors steps 3-4 as pure filename
construction. It accepts only ASCII alphanumerics/underscore and returns
`data/pack_lv5/enemy.gp2 > <stem>.mon`. It does not verify member existence; that
remains the GPC2 reader's responsibility, as implemented in
`Get-DqixMonsterModelEvidence.ps1`.

### 5.3 Texture path

From chain `texture-to-model`:

- NSBXX texture attachment is by name. `NSBXX_LinkTEX0ToMDL0` loops over every model
  in an MDL0 and attaches the TEX0 texture image and palette to each.
- Attachment uses 16-byte fixed NSBXX material name lists matched against TEX0
  texture/palette name lists.
- `AttachTextureImageToModelMaterials` writes texture image params and recomputes
  per-material scale.
- `AttachTexturePaletteToModelMaterials` writes palette VRAM offset.
- Detach functions reverse the process.
- Zone models share textures across a zone model list through
  `Model3D::ApplyTexturesFromModel` and `SetTEX0`.

For monsters, the current repository can read static material bindings from a model
file and can identify shared TEX0 associations with exact host/donor native SHA256
identity, but it does not yet trace a binding back to a monster ID or to the
bestiary record that selected the model.

### 5.4 Companion archives and shared resources

Observed companion archives in Overlay 14:

- `data/prm/mons_info2.nat` — monster info table (record layout not parsed locally)
- `data/prm/itemname.gp2` / `itemname_<LG>.nat` — localized item names
- `data/prm/mon_trv%d.gp2` / `mon_trv%d_<LG>.nat` — monster travel data
- `data/ani/bg_si.gp2` / `bg_si_<LG>.pac` — background sprites
- `data/prm/mon_btldata.nat` — monster battle data (from overlay 0)
- `data/prm/mon_moddata.nat` — monster model data (local file present)
- `data/prm/mon_data.gp2` / `mon_data_<LG>.nat` — monster data (from overlay 0)

Shared-resource patterns:

- Texture sharing across models is explicit in the decomp (`ApplyTexturesFromModel`,
  `SetTEX0`), but each runtime association needs specific evidence.
- Monster `.mon` packages can split idle/model data (`.cchr`) and battle motion
  (`.cmot`) across compressed sibling NARCs within the same package.
- Model files can reference textures by raw 16-byte name; the same texture name can
  appear in multiple models.
- Companion archives are language-tagged (`<LG>`), so regional assumptions affect
  every monster-related asset, not only text.

## 6. Gaps

1. **No numeric monster-ID resolver.** The repository never maps a bestiary/monster ID
   to `MonsterDefinition.modelName`. `ResolveMonsterModel` starts at the model-name
   stem and cannot go backwards to an ID.
2. **`MonsterDefinition` records are not decoded.** `mons_info2.nat` and
   `mon_moddata.nat` are present locally but are not parsed by any reviewed code.
   The 28-byte USA/EUR record layout is known only from decomp citations.
3. **No verified monster-to-texture edge.** Static material bindings and shared TEX0
   checks exist, but the pilot still needs an evidence-backed edge from a monster ID
   or bestiary record to a model and then to texture bindings.
4. **No verified monster-to-animation assignment beyond package membership.**
   `DqixModelResources` attaches animations only when a model is a verified member
   of the same `.mon` package. It does not map animation tracks to monster IDs.
5. **Commit pin mismatch.** Evidence files and the plan cite different commits.
6. **Regional coverage is USA-only.** Record sizes, localized text, language-tagged
   archives, and overlay runtime mapping are pinned to USA bytes.
7. **Enemy/material palette association is unresolved.** The decomp does not establish
   it; only source-hash and visual review do.
8. **Item/field sprite parser remains unresolved.** This is not a monster blocker,
   but it affects any pilot that includes field/battle sprites.
9. **No decomp checkout.** Source ranges cannot be re-verified locally.
10. **`ResolveChainId` is heuristic.** Substring matching against topic/source text
    must not be treated as a verified relation in L1.

## 7. Regional assumptions

- All local verification is against the USA ROM and its unpacked data.
- `MonsterDefinition` is 28 bytes for USA/EUR and 20 bytes for JPN.
- `(USA/EUR) localizedText` means the localized-text field is not present in JPN.
- Overlay 14 runtime mapping is pinned to origin `0x021842A0`, initialized size
  `21856`, stored size `14340`, with BLZ decoding and a specific overlay table record.
- Companion archives use `<LG>` language substitution and
  `StringReplaceLanguageTag` before lookup.
- The pilot must not claim EUR or JPN support until record parsing and archive
  resolution are tested for those regions.
- Regional porting is part of the latest decomp delta, so pin selection affects
  whether regional structures are available.

## 8. Minimal reviewed pilot list

This list is intentionally small and uses model-name stems as the public, non-game
identifier. It does not include numeric monster IDs, ROM hashes, or extracted bytes.
Entries are synthetic metadata/review candidates, not claims of upstream acceptance.

| Pilot ID | Monster/model candidate | Why included | Current evidence status |
|---|---|---|---|
| `M-PILOT-001` | `z000b` | Low-complexity base stem; common naming pattern. | Candidate only: archive member exists in `enemy.gp2`; no verified ID or texture edge. |
| `M-PILOT-002` | `z002a` | Adjacent base stem; tests numeric/letter variation. | Candidate only. |
| `M-PILOT-003` | `b005a` | `b`-prefix family; tests family separation. | Candidate only. |
| `M-PILOT-004` | `b007b` | Variant suffix and family separation. | Candidate only. |
| `M-PILOT-005` | `z065a_f` | `_f` suffix; tests variant handling. | Candidate only. |
| `M-PILOT-006` | `z056d` | Larger member; tests animation package membership. | Candidate only: `.mon` package must be checked for one `.cchr` and matching animation archives. |
| `M-PILOT-007` | `b104a` | Large member; tests model/texture binding extraction. | Candidate only: static material bindings should be extracted and reviewed. |
| `M-PILOT-008` | `b106a_f` | Large `_f` variant; tests shared TEX0 candidate. | Candidate only: candidate for shared-texture evidence review. |

Selection rules for the pilot:

- Use only model-name stems that are verified members of the pinned USA
  `data/pack_lv5/enemy.gp2`.
- Do not publish or commit ROM bytes, extracted models, textures, or private hashes.
- Record provenance as commit + source path + line range + local verification method.
- Separate "semantic confidence" from "byte/build validation" in all outputs.
- Mark unresolved monster IDs explicitly; do not infer a name from layout or visual
  similarity.
- Prefer a small set that exercises base/variant families, shared-texture candidates,
  and animation-package membership.

## 9. Fixture and publication constraints

- Public fixtures must be synthetic or approved metadata only. The monster pilot
  should ship synthetic fixtures that model the record/archive/binding shapes without
  game data.
- Private ROM-derived evidence (hashes, member lists, decoded strings) may be used
  locally but should not be committed unless reviewed for publication.
- `dqix-monster-model-evidence.json` outputs are generated local artifacts and should
  remain outside public release bundles unless explicitly approved.
- No automatic upstream submission, rename, or code edit is permitted by this audit.

## 10. Recommended L1 contract inputs

L1 should consume:

- Pinned commit: `9d6df1df52c08f9e07cf39deb357c38e1c7e0037` (after reconciliation).
- Archive selector: `data/pack_lv5/enemy.gp2`.
- Member format: `{stem}.mon`.
- Companion archives: `mons_info2.nat`, `mon_moddata.nat`, `mon_btldata.nat`,
  `itemname.gp2`, `mon_trv%d.gp2`, `bg_si.gp2`.
- Evidence types:
  - archive member existence (GPC2 reader)
  - `.mon` NARC member identity (BMD0/BCA0)
  - static material binding extraction
  - shared TEX0 host/donor native SHA256 identity
  - animation package membership
- Required unresolved markers:
  - `monsterId` not yet decoded
  - texture edge not yet verified
  - palette association not yet verified
  - regional scope USA only

## 11. Open questions for the integrator

1. Reconcile the plan's `0b929999...` pin with the evidence files' `9d6df1df...` pin.
2. Decide whether L1 should parse `MonsterDefinition` records or remain at the
   model-name stem level for the first pilot.
3. Decide whether companion archive references belong in the first pilot or are
   deferred to a later bestiary pass.
4. Confirm whether any monster model stems may be published as synthetic fixture IDs.
