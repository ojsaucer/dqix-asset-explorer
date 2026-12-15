# Universal resource inventory: integration requirements

Date: 2026-12-15. Status: Phase 1 design note from Agent 1 (integration, CI and release integrity)
to Agent 2 (inventory owner). No inventory code, parser or UI is in this note. Phase 1 target: one
universal resource inventory and an All Files browser; specialized feature expansion is stopped.

## Ownership and one model

Agent 2 owns resource discovery, the inventory model, its output schema and the All Files browser.
Agent 1 owns the integration seam: preparation/build wiring, schema versioning, deterministic
pipeline output, receipt and hash checks, CI gate entry and release evidence. The inventory must
extend or replace the existing catalog path, never add a second resource model, duplicate parser,
duplicate lookup table or parallel resource list.

## Required contract

### 1. Stable resource and occurrence IDs

- Every resource and every occurrence has a deterministic ID, stable for the same ROM content and
  canonical source across runs, rebuilds, machines, cultures and sorted/unordered input order.
- IDs do not depend on a build-folder name, workspace root, absolute host path, timestamp, random
  GUID, array position or source enumeration order.
- Separate resource identity (the logical content) from occurrence identity (a source location). One
  resource in two containers keeps one stable resource ID and two stable occurrence IDs.
- Define the ID inputs in the schema and version them. Refuse ID collisions; never merge two
  resources silently.
- Unsupported, unopened or corrupt resources get IDs too. No resource may vanish because its format
  is unknown.

### 2. Metadata

- The output carries a schema version, kind and the ROM/build identity it describes.
- Minimum per-resource fields: resource ID, occurrence ID, canonical source path, size, SHA-256,
  format/classification, support state, parser/decoder state, provenance and original-byte export
  availability. Unknown values are explicit (`unknown`/`null` with a reason), never guessed.
- Keep states distinct: discovered, identified, structurally decoded, previewable, exportable,
  refused/failed, unknown. Never infer support from a file extension.
- Every occurrence, including unknown ones, keeps a raw-byte export path in the same model.
- If CSV/TSV views are added, derive them from the same model; do not maintain a second copy.

### 3. Deterministic output

- Order with an explicit key (for example resource ID, then occurrence source ordinal), never
  filesystem enumeration order or culture-dependent sorting.
- No timestamps, random values, usernames, machine names, absolute workspace paths or temp paths in
  normalised inventory output. Use fixed line endings and documented encoding.
- Two runs on the same ROM, build, schema and code must produce byte-identical output with the same
  SHA-256.
- Incremental preparation keys must hash every input that affects the inventory; a code or schema
  change must change the key and must not silently reuse old output.
- The schema validator and determinism check run in the ROM-free gate (or a registered
  `real-checkpoint` suite with the cost stated); a skip is not a pass.

### 4. Source locations

- Each occurrence names its full source chain: ROM and outer container, nested member names or
  indices, offset and length in the canonical container, and any transformation such as LZ10
  decompression. It must be sufficient to reslice the raw bytes and re-check the content hash.
- Locations are relative to the ROM/workspace, never absolute host paths. Duplicate and shadow
  members remain separate occurrences; none are dropped.
- An unopened or corrupt container is preserved as an opaque entry with its raw location, hash and
  refusal reason when readable; the reason is recorded, not discarded.
- A test must slice the ROM/container from recorded locations and compare the SHA-256 with the
  inventory row.

### 5. Build, receipt and release integration

- One inventory writer and reader. Its output path, size, SHA-256 and schema version are recorded in
  the preparation/build receipt; missing, stale or mismatched output fails closed.
- The inventory participates in the existing preparation identity and stage receipt system. An
  inventory change that alters prepared data changes the relevant stage key.
- The inventory contract must not break existing prepared workspaces without an explicit schema or
  build-key change and a clear re-prepare message.
- The All Files browser reads this one model. It must show unknown resources with their raw export
  and source location, without a separate index.

## Acceptance evidence for the first Phase 1 slice

- One inventory produced from the clean reference build; schema validation passes.
- Two runs on the same commit/build produce byte-identical output and the same SHA-256.
- Counts reconcile with the existing catalog and ROM population; unknown/refused fixtures remain
  present; a raw export round-trips to the recorded hash.
- A registered gate or real-checkpoint test covers the contract, and the ROM-free gate result is
  recorded with the exact commit.
- The build receipt records the inventory path, size, hash, counts and schema version. Limits stay
  named; a skip or decoder output is never presented as proof.

## Non-goals

No new decoder or parser rewrite, no specialized feature expansion, no upload/distribution
experiment, and no clean-room run without Jay's approval.
