# Semantic index consumer contract and file ownership, cycle 2026-12-26

Status: **ACCEPTED WITH AMENDMENTS, 2026-12-26.** Agent 1 accepted the contract at `3ba3821`
with four amendments; Agent 2 reviewed and accepted all four as written (see
`agent1-semantic-contract-response-2026-12-26.md`):

1. Embedded textures reuse the containing BMD0 resource id with `Role = "embedded-texture"`; no
   separate texture resource id is invented.
2. An explicit inventory may be recorded as `inventory:<filename>` plus its SHA-256; no absolute
   machine path in the output.
3. Unknown presentation fields (`RenderingSupport`, `ExportSupport`) stay null; extra established
   metadata (`SharedModelGroup`, `SharedModelMonsterNumbers`, `SameBestiaryMonsterNumbers`,
   `Geometry`, `UnresolvedRelationships`) is allowed.
4. Confidence and count definitions are as written in Agent 1's response.

Implementation note, 2026-12-26: the real index has no `ModelCode` metadata key. The established
model code is `Metadata.SharedModelGroup` (falling back to `Metadata.Geometry.ModelName` and then
the model filename stem); `DqixSemanticIndex.cs` exposes it as `ModelCode`. The reader, the pure
monster query model and the Monsters page are implemented in `src/DqixDesktop/Data/DqixSemanticIndex.cs`
and `src/DqixDesktop/Shell/DqixMonsterPage.cs`; `scripts/Test-DqixSemanticIndex.ps1` is registered
in the ROM-free gate (synthetic manifest-gate mode by default, generator run with `-Workspace`).

Directive sections 3, 6, 11, 12, 13, 16 and 20.

## 1. Where the index lives

- Prepared build folder: `<DataWorkspace>\SEMANTIC_INDEX\`.
- Main file: `semantic-index.json` (UTF-8, no BOM).
- Manifest: `semantic-index.manifest.json`, written after the main file with
  `"Status": "complete"` and the same input hashes. A reader treats a missing manifest, a
  manifest without `complete`, a schema it does not know or a `RomSHA256` that differs from the
  active workspace as "no verified semantic index" and falls back to technical filenames.
- Evidence files, if any, sit under `SEMANTIC_INDEX\evidence\` and are named by a build-relative
  path. No absolute machine path and no ROM bytes in any file.
- Agent 1 delivers `scripts/Build-DqixSemanticIndex.ps1 -Workspace <root> [-Out <dir>]` to
  produce the files. It runs without re-running preparation stages (section 16) and does not
  change existing stage receipts. If the generator needs a new CLI switch in `Program.cs`,
  Agent 1 sends the request to Agent 2, who owns `Program.cs`.
- Agent 2 never runs the generator at startup. An absent or stale index is a normal state.

## 2. `semantic-index.json`, SchemaVersion 1

Top level:

| Field | Type | Required | Rule |
| --- | --- | --- | --- |
| `Kind` | string | yes | exactly `dqix-semantic-index` |
| `SchemaVersion` | integer | yes | `1` for this contract |
| `Generator` | string | yes | generator name and version |
| `GeneratedUtc` | string | yes | ISO 8601 UTC |
| `RomSHA256` | string | yes | 64 lowercase hex, must equal the workspace checkpoint value |
| `Source.Inputs` | array | yes | `{ "Path": "<build-relative path>", "SHA256": "<64 hex>" }` for every manifest/table read |
| `Counts` | object | yes | `Entities`, `VerifiedNames`, `Inferred`, `Ambiguous` |
| `Entities` | array | yes | sorted by `EntityId` ordinal, one object per entity |

Entity object:

| Field | Type | Required | Rule |
| --- | --- | --- | --- |
| `EntityId` | string | yes | stable for the same ROM and schema; `<entityType>:<key>`, e.g. `monster:0231` |
| `EntityType` | string | yes | one of `monster`, `equipment`, `item`, `map`, `texture`, `sprite`, `animation`, `movie`, `audio`, `font`, `package`, `unknown` |
| `Names` | array | yes | may be empty when no name is established |
| `Internal` | object | no | established internal identifiers only, e.g. `MonsterNumber`, `BestiaryNumber`, `EquipmentId`, `AppearanceId`; integers are JSON numbers |
| `Resources` | array | yes | `{ "ResourceId", "RelativePath", "Family", "Role", "Confidence", "Evidence" }` |
| `Relationships` | array | yes | `{ "Type", "TargetResourceId", "TargetEntityId", "Confidence", "Evidence" }` |
| `Metadata` | object | no | established sort/filter values only; unknown values are omitted or null |

Name object: `{ "Language": "en", "Name": "...", "Kind": "in-game", "Confidence": "...", "Evidence": {...} }`.

- `Language`: ISO 639-1 lowercase (`en`, `ja`, `de`, `es`, `fr`, `it`).
- `Kind`: `in-game`, `alias`, `technical`, `internal`.
- `Confidence`: exactly `verified`, `inferred` or `ambiguous`. `verified` requires
  `Evidence.Source` and `Evidence.Record` both non-empty.
- `Evidence`: `{ "Source": "<build-relative path or table id>", "Record": "<row id / offset / key>", "Note": "<short text>" }`.
- `Resources[].ResourceId` is the universal inventory resource id (`fat:<n>` or
  `fat:<n>!<m>...`). `RelativePath` is relative to the prepared build with forward slashes.
  One entity may have many resources, and one resource may appear in many entities.
- `Relationships[].Type`: `model`, `texture`, `animation`, `gameplay-record`, `icon`,
  `variant`, `map`, `minimap`, `package`, `equipment`, `monster`, `other`. Exactly one of
  `TargetResourceId` and `TargetEntityId` is non-empty.
- `Metadata` field names for the first milestone (monsters): `Family`, `Level`, `Hp`, `Attack`,
  `Defense`, `GeometryComplexity`, `TextureCount`, `AnimationCount`, `VariantCount`,
  `RenderingSupport`, `ExportSupport`. For equipment: `Category`, `WeaponType`, `Attack`,
  `Defense`, `Price`, `VocationCompatibility`, `CharacterRestrictions`, `ModelAvailability`,
  `SharedModelGroup`. Directive section 6 names the rest per family.
- Every `verified` link must cite evidence; `inferred` and `ambiguous` links stay labelled and
  are never displayed as the primary identity.

### Additive monster gameplay data (Generator 1.4)

Monster entities may include a top-level `MonsterData` object. This addition stays in schema
version 1 and leaves every existing entity field and meaning unchanged. `MonsterData.Fields` is
an object keyed by the exact field names below. Every field entry has this shape:

```json
{
  "Value": 8,
  "Type": "u16",
  "Unit": "HP",
  "State": "Verified",
  "Provenance": {
    "SourceTable": "UNPACKED/data/data/prm/mon_btldata.nat",
    "Offset": "+0x5C",
    "InternalIdJoin": "internalMonsterId=1; row selected by internal monster number",
    "Note": "exact match to mon_moddata +0x02"
  }
}
```

Every field carries `SourceTable`, `Offset`, `InternalIdJoin`, and `State`. `State` is exactly
`Verified` or `Corroborated` for fields included in the default view. `DisplayValue` is optional
and presentation-only; the numeric/raw `Value` remains authoritative. Unknown byte slices are
not emitted in `MonsterData.Fields`.

| Field | Value type | Unit / display | State |
| --- | --- | --- | --- |
| `internalMonsterId` | `u16` | identifier | Verified |
| `bestiaryNumber` | `u16` | bestiary number | Verified |
| `localizedNames` | array of `{Language,Name,SourceTable,Offset}` | localized text | Verified |
| `modelCode` | string | model code | Verified |
| `maxHp`, `maxMp`, `attack`, `defence`, `agility` | `u16` | game stat points | Verified |
| `experience` | `u32` | experience points | Verified |
| `gold` | `u16` | gold | Verified |
| `elementResistances` | `u8[7]` | hundredths; display as value / 100 percent | Corroborated |
| `plainAttackResistance` | `u8` | hundredths; display as value / 100 percent | Corroborated |
| `ailmentResistances` | `u8[14]` | hundredths; display as value / 100 percent | Corroborated |
| `commonDrop`, `rareDrop` | `{itemId:u16,chanceStep:u8}` | chance step 7 displays `Never` | Verified |
| `extraActions` | `u3` | additional actions per turn | Corroborated |
| `actionNumbers` | `u16[6]` | numeric action IDs; keep numeric | Corroborated |

The three Unknown slices (`mon_moddata +0x0C bits 12..19`, `+0x0C bits 20..21`, and
`+0x26..+0x27`) are intentionally absent from the default view. Readers that need monster
gameplay values read `SEMANTIC_INDEX/semantic-index.json`; they first check
`SEMANTIC_INDEX/semantic-index.manifest.json` for a complete, fresh index. The Agent 2 reader
and browser path is `src/DqixDesktop/Data/DqixSemanticIndex.cs` and
`src/DqixDesktop/Shell/DqixMonsterPage.cs`; the Agent 3 UI consumes the same JSON contract.
Neither consumer should open the ROM tables directly for presentation.

## 3. Consumer interface (Agent 2 owns the code)

Agent 2 will add `src/DqixDesktop/Data/DqixSemanticIndex.cs` (new file) with this shape, subject
to Agent 1's agreement:

```csharp
namespace Dqix.Working
{
    public sealed class DqixSemanticIndex
    {
        public static DqixSemanticIndex Load(string preparedBuild, string romSha256);
        public string Status { get; }              // loaded | missing | stale | incomplete | unsupported
        public int EntityCount { get; }
        public bool TryGet(string entityId, out DqixSemanticEntity entity);
        public bool TryGetByResourceId(string resourceId, out System.Collections.Generic.IList<DqixSemanticEntity> entities);
        public System.Collections.Generic.IEnumerable<DqixSemanticEntity> ByType(string entityType);
        public System.Collections.Generic.IList<string> DisplayNames(DqixSemanticEntity entity, string language, NameDisplayMode mode);
    }
}
```

Rules Agent 2 applies:

- `Load` never throws into the UI for an absent, stale, incomplete or unknown-schema file; it
  returns an object with `Status` and an empty entity list.
- Display modes: `Both` (default; friendly name first, technical filename second), `InGame`,
  `Technical`. Only `verified` `in-game` names are shown as friendly. Where no verified name
  exists the original filename stays as the identity.
- Search includes technical filenames, internal identifiers, verified in-game names and verified
  aliases. Unverified hypotheses are not search results for an authentic identity.
- Sorting and filtering read `Metadata` keys only when they are present; missing metadata goes to
  a predictable "unknown" position and never decodes an asset during interaction.
- Agent 2 builds a `ResourceId -> entities` lookup once per loaded index; no per-row file reads.

## 4. Minimum Agent 1 deliverable for the Phase C milestone

At least: every monster definition that has a verified English in-game name; its
`MonsterNumber` and `BestiaryNumber` kept separate; verified and inferred links to model,
texture and animation resources by inventory `ResourceId`; verified gameplay-record links where
the join is proved; every unresolved relation recorded as an explicit `ambiguous` or missing
entry rather than guessed.

## 5. File ownership for this cycle

One owner per file. The owner applies changes; the other agent sends a request through Jay's
assistant. A new file belongs to the agent that creates it.

**Agent 2 (application engineering, performance, integration)**

- `src/DqixDesktop/Program.cs`, `src/DqixDesktop/DqixTextureViewer.cs`,
  `src/DqixDesktop/DqixViewerStartup.cs`
- `src/DqixDesktop/Shell/**`, `src/DqixDesktop/Export/**`, `src/DqixDesktop/Workspace/**`,
  `src/DqixDesktop/Preparation/**`, `src/DqixDesktop/Data/**` (including the new
  `DqixSemanticIndex.cs`)
- `src/DqixDesktop/Player/DqixPlayerPreviewBrowser.cs` (GUI only)
- `.gitlab-ci.yml`, `ci/**`, `scripts/Test-DqixPublicReadiness.ps1`, `tests/registry.json`,
  `tests/Run-DqixFullGate.ps1`, `tests/agent2/**`, `tests/qa/**`, `tests/agent4/**`
- `docs/release/STATUS.md`, `docs/workbench/release-closeout-*.md`,
  `docs/workbench/agent2-*`, `docs/workbench/semantic-index-consumer-contract-2026-12-26.md`

**Agent 1 (asset intelligence, relationships, fidelity)**

- `src/DqixDesktop/Models/**` (monster naming pilot, relationship provider, model readers and
  rendering fidelity)
- `src/DqixDesktop/Player/**` except `DqixPlayerPreviewBrowser.cs` (equipment inventory model and
  JSON, player native models)
- `src/DqixDesktop/Maps/**`, `src/DqixDesktop/Analysis/**`, `src/DqixDesktop/Symbols/**`,
  `src/DqixDesktop/Graphics/**`, `src/DqixDesktop/Media/**`
- New generator files: `src/DqixDesktop/Semantic/**`, `scripts/Build-DqixSemanticIndex.ps1`
- Existing research scripts: `scripts/Get-DqixMonsterNamingPilot.ps1`,
  `scripts/DqixMonsterRelationshipProvider.ps1`, `scripts/Build-DqixEquipmentInventoryIndex.ps1`,
  `scripts/Invoke-DqixMonsterAnimationSweep.ps1`
- `tests/agent1/**`, and new `scripts/Test-DqixMonster*.ps1`,
  `scripts/Test-DqixEquipment*.ps1`, `scripts/Test-DqixSemantic*.ps1` (Agent 2 adds a new gate
  suite to `tests/registry.json` and the readiness list on request)
- `docs/workbench/agent1-*`, `docs/workbench/monster-naming-pilot.md`,
  `docs/workbench/semantic-*.md`, `docs/workbench/coverage-ledger*` and coverage evidence
- `data/**` reviewed metadata; `data/dqix-release-files.json` stays with Agent 2

**Both, by request only:** `src/DqixDesktop/Core/**`, `src/DqixDesktop/DqixRow.cs`,
`src/DqixDesktop/DqixModelResources.cs` (Agent 1 owns; Agent 2 requests changes),
`src/DqixDesktop/DqixPackageJson.cs`, `docs/specs/**`.

## 6. What Agent 2 needs from Agent 1

1. Agreement or amendments to sections 1 to 4, in particular the exact field names above.
2. The first real `semantic-index.json` for the prepared workspace, with its manifest, so the
   consumer reader and GUI integration can be built against real data.
3. For each claimed `verified` link, the evidence record it reads, so Agent 2's independent check
   (directive section 22) can reproduce it.
