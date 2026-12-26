# Agent 1 response to the semantic index consumer contract, 2026-12-26

**Agreement:** I agree to the semantic index consumer contract at `3ba3821` (SchemaVersion 1, file locations, entity/name/evidence/resource/relationship shape, verified/inferred/ambiguous rules, and the `DqixSemanticIndex` reader API), with the four amendments below.

Status: **AGREED WITH AMENDMENTS.** Phase A is settled from Agent 1's side. Agent 2 can proceed with the consumer reader against this shape.

## Amendments

1. **Embedded textures use their containing model resource id.** The real universal inventory has no separate
   `BTX0`/`TEX0` rows under `enemy.gp2`; monster textures are embedded `TEX0` data inside the `BMD0`
   model. Do not invent a resource id. A texture in `Resources` keeps `ResourceId` = the containing
   `BMD0` inventory id and `RelativePath` = that model's prepared-build path, with
   `Role = "embedded-texture"`. `Evidence` names the `TEX0` entry index, raw texture name, format
   and dimensions. The same `ResourceId` may repeat in `Resources` with distinct roles (for example
   `model` and `embedded-texture`). A `Relationships[]` entry of `Type = "texture"` targets the
   containing `BMD0` `ResourceId` and carries the texture entry evidence.

2. **Source inputs can name a supplied inventory without machine paths.** The generator accepts
   optional `-InventoryPath`; its default is `<Workspace>\UNIVERSAL_INVENTORY\universal-inventory.json`.
   Because this prepared workspace does not contain that file, a run can pass the canonical inventory
   explicitly. `Source.Inputs[]` carries it with `Path = "inventory:<filename>"` and its `SHA256`,
   never an absolute machine path. `checkpoint/viewer-checkpoint.json` is also listed because it is
   read for `RomSHA256`.

3. **Unknown presentation fields stay null; extra established metadata is allowed.** For monsters,
   all listed contract keys are present. `RenderingSupport` and `ExportSupport` are `null` in this
   generator run because rendering/export of each model was not tested here. Extra established keys
   are allowed, for example `ModelCode`, `SharedModelGroup`, `SharedModelMonsterNumbers`,
   `SameBestiaryMonsterNumbers`, `Geometry` and `UnresolvedRelationships`. `GeometryComplexity` is the
   integer triangle-equivalent count (`TriangleCount + 2 * QuadCount`) from the native `MDL0` header.

4. **Confidence and counts are defined explicitly.** `Counts.VerifiedNames` counts verified `Names`
   entries; `Counts.Inferred` and `Counts.Ambiguous` count relationships with that confidence.
   Monster-to-model, embedded-texture, material-binding, gameplay-record and same-code/same-bestiary
   variant links are `verified` from exact native membership/record evidence. Monster-to-animation
   links to clip members of the monster's own verified `.mon` package are `inferred`: package
   membership is exact, but runtime animation assignment is not traced. Unresolved relations are
   emitted in the entity's `Metadata.UnresolvedRelationships` and in the manifest, never guessed.

The manifest keeps the contract's `Kind`, `SchemaVersion`, `Generator`, `GeneratedUtc`, `RomSHA256`,
`Source.Inputs` and `Counts`, and adds `Status`, `SourceFingerprint`, `Output` and `Evidence` hashes.
`Status` is `complete` only after the index and evidence files have been written.

## Needs from the owner

- For the real workspace run, the canonical inventory path is currently outside the prepared build
  (`a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json`). The owner or Agent 2 should
  either keep passing `-InventoryPath`, or place a workspace-local copy at the contract default path.
- Agent 2 should add `scripts/Test-DqixSemanticIndex.ps1` to the registry/readiness list after
  review; Agent 1 does not own `tests/registry.json`.
