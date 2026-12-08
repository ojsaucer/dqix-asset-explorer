# Asset coverage and player preview — parallel execution plan

Status: planning only. This document defines worker boundaries; it does not authorize
implementation by itself.

## Objective

Increase the number of assets that can be inspected while preserving truthful provenance:

1. every unsupported asset has a useful, categorized reason;
2. sound resources can be inventoried and previewed where decoding is safe;
3. player parts can be investigated as runtime-assembled resources;
4. player animations can be tested against assembled parts;
5. a polished equipment/character-creator UI is built only after slot and assembly evidence exists.

## Rules for all workers

- Do not overwrite, reset, or reformat unrelated working-tree changes.
- Do not infer game semantics from filenames alone.
- Every inferred relationship must be labelled `inferred`, `candidate`, or `user-selected`.
- Preserve unsupported rows; never silently drop an asset because it cannot render.
- No ROM writing, replacement/export, or game-state mutation is in scope.
- No new external runtime dependency without an explicit decision gate.
- Do not redesign the main navigation or shared shell.
- Add focused synthetic tests and documentation for every new public contract.
- Stop and report if the work requires an unapproved format assumption or shared-schema change.

## Shared artifacts and ownership

| Artifact | Owner | Consumers | Rule |
|---|---|---|---|
| `DqixAssetCapability` schema | Worker A | B, C, D | Versioned; additive fields only |
| Audio inventory/provenance schema | Worker B | UI worker | No playback claim from signature alone |
| Player assembly evidence schema | Worker C | D, UI worker | Explicit confidence and source hashes |
| Player preview scene interface | Worker D | UI worker | Composes verified/user-selected parts only |
| UI integration | Worker E | all | Must consume frozen interfaces; no decoder logic |
| Acceptance matrix | Worker F | all | Records coverage and failure reasons |

Workers must publish schemas before implementing consumers. If a schema changes after a
consumer starts, the owner must provide a compatibility note and update the version.

## Parallel workstreams

### Worker A — capability and failure taxonomy

**Goal:** establish one vocabulary for why an asset is or is not previewable.

**In scope**

- Audit current model, texture, sprite, map, font, symbol, and animation result types.
- Define a small additive capability record containing:
  - asset identity and source hash;
  - asset family and native signature;
  - geometry/material/texture/animation availability;
  - preview status;
  - stable reason code;
  - human-readable detail;
  - provenance/confidence.
- Map existing exceptions and status strings into the taxonomy.
- Add synthetic tests for each reason class.

**Out of scope**

- New decoders.
- UI layout changes.
- Changing whether an asset is admitted.

**Deliverables**

- Versioned schema and adapter.
- Failure-reason catalog.
- Tests proving unsupported assets remain visible.
- Short migration note for existing model diagnostics.

**Done when**

- A failed model preview distinguishes at least missing geometry, invalid geometry,
  missing texture, unsupported material, missing animation binding, converter failure,
  and runtime-assembly-required.

### Worker B — audio inventory and preview spike

**Goal:** make all sound resources visible, then prove the smallest safe playback slice.

**In scope**

- Inventory audio signatures, containers, compressed members, and relationships.
- Identify which resources are directly playable versus sequence/bank/sample components.
- Define audio metadata and playback-result contracts.
- Implement metadata-only browsing for every recognized audio row.
- Prototype playback for one format only, selected by evidence and available local APIs.
- Add stop/pause/dispose behavior and deterministic failure reporting.

**Out of scope**

- Full SDAT music synthesis unless separately approved.
- Sound replacement/export.
- Guessing instruments, sequence-to-bank relationships, or filenames.
- Adding a third-party audio library without approval.

**Deliverables**

- `AudioInventory`/`AudioPreviewResult` schema.
- Signature and container inventory report.
- One bounded playback implementation or a documented blocker.
- Synthetic tests for valid, unsupported, corrupt, and missing-related-resource cases.
- UI-neutral API proposal.

**Done when**

- Every recognized audio asset is listable with a reason when it cannot play.
- Playback cannot block the UI or leak resources.
- The worker explicitly reports whether the next step is sample decoding, sequence
  synthesis, or relationship research.

### Worker C — player resource and runtime-assembly research

**Goal:** determine how player appearance is assembled without pretending that filenames
or archive membership prove slot semantics.

**In scope**

- Audit `chara_pc.gp2`, `chara_pd.gp2`, related player archives, textures, palettes,
  BCFG files, scripts, and existing decomp references.
- Group model parts by proven source relationships.
- Identify skeleton/bone compatibility and attachment transforms.
- Produce candidate slot mappings with evidence and confidence.
- Identify whether body, face, hair, equipment, and palette data are runtime-generated.
- Select a minimal assembly fixture using only explicitly selected/proven parts.

**Out of scope**

- Automatic semantic naming from visual appearance.
- Final equipment-screen UI.
- Automatic assignment of all 1,000+ multi-model archive members.
- ROM modification.

**Deliverables**

- Player assembly evidence manifest.
- Model/skeleton compatibility report.
- Candidate slot table with `proven`, `inferred`, `candidate`, or `unknown` status.
- One minimal assembled-player fixture, or a precise blocker.
- Research notes identifying the likely source of “empty” models.

**Done when**

- The project can explain at least the major empty-model categories.
- At least one assembly can be reproduced from hashes and explicit selections, or the
  missing runtime input is documented.

### Worker D — player scene and animation adapter

**Goal:** create a narrow composition API independent of the eventual UI.

**Start condition:** Worker C has published the assembly evidence schema and a fixture.

**In scope**

- Define `PlayerPreviewConfiguration` and `PlayerPreviewScene` interfaces.
- Compose multiple model parts with explicit transforms and material bindings.
- Validate skeleton compatibility before attachment.
- Reuse the existing software rasterizer and animation pose path.
- Attach known player clips only when the user selects them or evidence supports them.
- Expose deterministic frame capture and diagnostic provenance.

**Out of scope**

- Character-creator controls.
- Automatic equipment semantics.
- Blending, inverse kinematics, physics, or gameplay simulation.
- Replacing the existing single-model preview.

**Deliverables**

- Scene/configuration interfaces.
- One assembled fixture rendered in rest pose.
- One animation fixture, if skeleton compatibility permits it.
- Rejection reasons for incompatible parts/clips.
- Tests for order-independent validation, missing parts, and bad transforms.

**Done when**

- An assembled preview can be created without UI-specific code.
- The scene reports exactly which parts and animations were accepted or rejected.

### Worker E — bounded UI integration

**Start condition:** Workers A, B, and D have frozen public interfaces.

**Goal:** expose capabilities without moving decoding or research logic into the form.

**In scope**

- Add an Audio section using Worker B’s metadata/playback API.
- Add a diagnostic player-preview tab using Worker D’s configuration API.
- Provide explicit controls for selecting parts and animation clips.
- Show confidence, provenance, and blockers.
- Preserve existing search, tabs, cancellation, pause, and stale-result behavior.

**Out of scope**

- Full visual recreation of the in-game equipment screen.
- New navigation architecture.
- Hidden automatic selection of ambiguous parts.
- Making thumbnails animated.

**Deliverables**

- UI integration tests using synthetic fixtures.
- Keyboard, cancellation, and disposal coverage.
- Screenshots/manual checklist for audio and player tabs.
- Updated user-facing limitations.

### Worker F — acceptance and coverage accounting

**Goal:** prevent apparent progress from hiding reduced coverage or guessed relationships.

**In scope**

- Build an acceptance matrix by asset family, native signature, and preview state.
- Track counts for viewable, metadata-only, unsupported, corrupted, and assembly-required.
- Add regression tests for every prior rendering-error class.
- Test cold start, cancellation, repeated switching, corrupted inputs, and empty results.
- Compare coverage before and after each worker’s changes.

**Out of scope**

- Fixing implementation defects discovered in other workstreams.
- Declaring game-semantic proof.

**Deliverables**

- Machine-readable coverage report.
- Regression test additions.
- Manual verification checklist.
- Release gate with explicit known limitations.

## Dependency gates

### Gate 1 — contracts

Workers A and B may work in parallel. Worker C may research in parallel but must publish
its evidence schema before Worker D begins. No UI implementation begins before the
capability and audio contracts are frozen.

### Gate 2 — evidence

Worker D requires a real or synthetic player assembly fixture from Worker C. If no fixture
is possible, D implements validation and diagnostics only; it must not invent a complete
player from visually similar parts.

### Gate 3 — integration

Worker E integrates only frozen APIs. Any requested decoder or evidence change returns to
the owning worker rather than being implemented inside the UI.

### Gate 4 — acceptance

Worker F verifies that coverage increased, unsupported assets remain visible, and no
existing preview path regressed before the work is considered complete.

## Suggested execution batches

### Batch 1: parallel discovery

- A: capability taxonomy.
- B: audio inventory and decoder spike.
- C: player archive/assembly research.
- F: baseline coverage report.

### Batch 2: bounded foundations

- A: adapters and tests.
- B: audio metadata API and one playback path.
- C: assembly manifest and minimal fixture.
- D: scene interface and validation prototype.
- F: regression matrix updates.

### Batch 3: integration

- D: assembled rest pose and optional animation fixture.
- E: Audio tab and diagnostic Player Preview tab.
- F: cancellation, disposal, and coverage acceptance.

### Batch 4: decision point

Review evidence before authorizing the polished equipment UI. Choose one:

1. **Proceed:** slot semantics and assembly are sufficiently proven.
2. **Research further:** runtime tables or animation bindings remain unresolved.
3. **Keep diagnostic mode:** manual composition is useful but automatic equipment
   semantics are not justified.

## Explicit stop conditions

A worker must stop and report rather than expand scope when:

- a format requires a new external decoder;
- a relationship is supported only by filename similarity;
- a player part cannot be proven compatible with the target skeleton;
- audio playback requires synthesizing undocumented game state;
- a fix would alter existing cache identity or public schemas unexpectedly;
- the task would require changing the main viewer architecture.
