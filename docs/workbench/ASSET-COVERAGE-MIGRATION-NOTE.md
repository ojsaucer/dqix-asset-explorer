# Asset coverage additive-contract migration note

Status: migration guidance for the schema-version-1 asset-coverage contracts.

## Scope and compatibility

The following surfaces are additive diagnostics, not replacements for existing
asset results:

- `DqixAssetCapability` and `DqixAssetCoverageReport` / counts;
- `DqixAudioInventory` and `DqixAudioPreviewResult`;
- player assembly evidence and player preview configuration, scene, rejection,
  and frame-capture records.

Each durable record currently declares `schemaVersion: 1`. Existing producers
may continue returning their current rows and status strings. A consumer can
attach a capability, inventory, or preview diagnostic beside that result without
requiring the producer to understand the new fields. The aliases (`AssetCapability`,
`AudioInventory`, `AudioPreviewResult`, and player-preview aliases) are naming
compatibility only; they do not create a second schema.

These contracts do not authorize a decoder, automatic player-slot semantics,
new game-state claims, or a change to admission/rendering behavior. Audio
inventory is representational; the bounded playback slice is PCM WAV only and
reports unsupported formats or pause rather than simulating them. Player
composition accepts explicit, compatible parts and retains rejected parts and
clips.

## Versioning rules

Use the existing version policy:

1. Additive fields or records remain within major version 1. Older readers must
   ignore unknown fields and continue to read the fields they know.
2. A removed field, changed meaning, incompatible enum/value, or changed
   required invariant is breaking: increment the major schema version, provide a
   migration and backup plan, and update the compatibility fixtures.
3. Keep `schemaVersion` on every durable JSON record. Fixture changes require a
   fixture-version update when their compatibility expectations change.
4. Consumers must not invent reason codes, status values, provenance labels, or
   fields. Unknown failures retain their detail and use the documented stable
   fallback rather than being dropped.

Do not use an additive contract revision as a reason to rewrite old cache
entries. Read-only enrichment is compatible; a breaking interpretation is not.

## Unsupported-row preservation

Every source row remains listable, even when it cannot be previewed or
assembled. Preserve the original identity, status, and detail, then attach the
diagnostic record. In particular:

- map missing/invalid geometry, textures, materials, animation bindings,
  converter failures, corrupt input, unsupported signatures, missing related
  resources, and runtime assembly requirements to their stable reason codes;
- retain `Unsupported`, `MetadataOnly`, `Corrupted`, and `AssemblyRequired`
  separately in coverage totals;
- keep rejected player parts/animations with reason and detail;
- report deterministic audio failures (`unsupported-format`,
  `unsupported-signature`, `corrupt-input`, `pause-unsupported`, `disposed`,
  etc.) instead of hiding the row or claiming success.

An empty or unsupported result is still a result. Do not substitute a guessed
asset, placeholder relationship, or silently filtered row.

## Provenance labels

`provenance` and `confidence` describe evidence, not convenience. Use the
strongest supported label and preserve uncertainty:

- player evidence labels: `proven`, `inferred`, `candidate`, `unknown`;
- adapter-generated mappings default to `adapter` provenance and `inferred`
  confidence unless the caller supplies stronger evidence;
- scanned/measured data may use `scanned` or `measured`; explicit user choices
  use `user-selected`;
- `unknown` is preferable to an invented claim. A family or native signature
  identifies a format/source family, not game semantics.

Never promote an inferred, candidate, or visually similar relationship to
`proven` merely because a preview rendered.

## Consumer adoption without cache-identity changes

Adopt contracts at the result boundary:

1. Keep the existing `AssetId`, source hash, source bytes, decoder inputs, and
   cache lookup/write path unchanged.
2. Call the adapter after the existing status or bounded exception boundary;
   attach its record as diagnostic metadata and preserve the original row.
3. Aggregate capabilities only for reports/UI counts. Do not use diagnostic
   fields to silently admit, reject, rename, or substitute cached assets.
4. For audio, consume scanner/preview APIs rather than parsing bytes in the UI.
   For player preview, pass explicit parts/transforms and render accepted and
   rejected results without adding automatic defaults.
5. Do not add `schemaVersion`, reason code, provenance, confidence, preview
   status, UI state, timestamps, or generated report IDs to the existing cache
   identity. If an implementation needs enriched-cache invalidation, obtain a
   separately approved cache-schema change; this note does not authorize one.

The safe rollout is therefore additive read/attach/report behavior: old caches
remain valid, old producers remain usable, and unsupported evidence remains
visible while consumers learn the new contracts incrementally.
