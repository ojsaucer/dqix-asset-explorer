# Asset coverage diagnostic player preview — implementation plan

Status: design-only. This plan translates the frozen equipment inventory index and
player preview contracts into a bounded UI slice. It does not authorize decoder,
slot-semantic, skeleton, or assembly changes.

## 1. Scope and invariants

- Add a diagnostic **Player Preview** surface to the existing shell; preserve the
  existing navigation and per-tab state model.
- Consume the immutable inventory snapshot (`indexId`, `sourceSetHash`, rows sorted
  by deterministic `rowId`). Reject a malformed or hash-mismatched snapshot rather
  than silently dropping rows.
- Keep every candidate visible, including `unknown`, `non-3d`, incompatible,
  incomplete, malformed/quarantined, and assembly-required rows. These rows are
  inspectable but cannot be composed as valid 3D parts.
- UI selection is explicit and user-provenance only. The UI never infers a slot,
  model, skeleton, transform, decoder, animation association, or compatibility.

## 2. Bounded screen design

### Inventory pane

1. Show an index banner: `indexId`, `sourceSetHash`, generated time, coverage counts,
   and a blocking incomplete/stale warning when applicable.
2. Provide normalized filters for slot/status, numeric kind, 3D status,
   compatibility, native signature, archive/member, provenance, trace, and text.
   Filters are AND across fields and OR within a field; `unknown` is selectable.
   Hashes/IDs use exact matching; names/paths use case-insensitive substring search.
3. Use a virtualized, scrollable list with stable 1-based positions, deterministic
   `rowId` keys, retained keyboard focus, and page/cursor loading. Appending a page
   must not reorder visible rows. Display matching count and active filters.
4. Each row shows display name (or an explicit unknown label), candidate kind,
   semantic status/slot, 3D status, compatibility, provenance/confidence, and a
   reason badge. Do not substitute friendly labels for raw status.
5. Detail view exposes raw NAT words, runtime traces, GP2 names/hashes, rendering
   references, compatibility decisions, rejection reason, and provenance.

### Explicit part-selection pane

- “Add part” opens the filtered inventory list; only the selected row’s stable
  identity and source hashes are copied into a binding. There is no auto-fill,
  auto-slot, filename-prefix rule, ordering rule, or hidden default.
- Show selected bindings as editable rows: `PartId`, source hash, offsets,
  scale components, and material binding. Add/remove and transform edits are
  user actions; zero scale is rejected by the frozen validator.
- Require an explicit `TargetSkeletonId` and `ConfigurationId`. A missing target,
  unresolved resource, unknown/non-3D row, or incomplete index disables Compose
  for that binding while retaining it and its diagnostic reason.
- Compose calls `DqixPlayerPreviewValidator.Compose(configuration,
  skeletonCompatibilityCallback)`. Render `AcceptedParts`, `RejectedParts` with
  reason/detail, provenance, confidence, and `RestPoseStatus` verbatim.

## 3. Preview controls and lifecycle

- Render the composed scene through the existing preview renderer/model path. Do
  not add a second renderer or implement compatibility in the view.
- Camera controls are bounded `Reset`, `Fit`, orbit drag, and wheel zoom. Reuse the
  existing center/radius/distance/yaw/pitch camera state and its pitch/distance
  clamps; persist camera state per preview selection where the shell already
  persists view state.
- Animation is opt-in. Present only clips supplied by the core adapter/evidence,
  with explicit name, ordinal/source, and confidence. “Rest pose” is the default;
  selecting a clip sets `UseAnimation` and `AnimationClipId`. No BCFG ordinal or
  same-container relationship is inferred in the UI.
- Show `AcceptedAnimations`, `RejectedAnimations`, `RestPoseStatus`, and
  `CaptureFrame()` diagnostic text. An unsupported or rejected clip remains listed.

### Cancellation and disposal

- Each inventory load, compose, render, and export receives a linked
  `CancellationToken` and a shell background-operation handle.
- On filter/selection/configuration replacement, cancel the prior operation. Apply
  results only when the operation is not cancelled and `IsStale(token)` is false.
  Stale results must never replace current rows or camera/pose state.
- On tab deactivation, cancel pending work, stop rendering/export, and dispose
  scene/session/bitmaps/streams. On activation, restore state and explicitly resume
  only the current preview. Repeated tab switches must be leak-free.
- Cancellation and disposal are normal diagnostic outcomes with visible status,
  not exceptions shown as a blank pane.

## 4. PNG/GIF export

- Enable still export only for the current accepted scene. Capture the current
  pose, selected animation state, and camera recipe through `DqixPreviewExport`;
  write PNG plus verification/sidecar metadata containing source hashes, index
  identity, configuration, camera, and limitations.
- Enable GIF export only when an animation clip is explicitly selected and at least
  one part is accepted. Use `DqixAnimatedExport` with bounded dimensions, FPS, and
  frame count (the existing 3,600-frame maximum); freeze camera and configuration
  during sampling, then restore prior state.
- Validate destination/protected roots before either export. Use an incomplete
  marker and preserve diagnostic failure output. Report GIF as derived/approximate
  timing; do not claim native timing or offer animated WebP without a separately
  approved encoder dependency.

## 5. Dependencies and ownership

- Frozen inventory schema/validator and a loader that verifies schema, row IDs,
  source hashes, raw records, joins, and coverage/unjoined counts.
- `DqixBrowserShellModel`/`DqixBrowserState` for tab state, paging, stale-result
  checks, cancellation, and background-operation lifetime.
- `DqixPlayerPreviewConfiguration`, `DqixPlayerPreviewPartBinding`,
  `DqixPlayerPreviewScene`, rejection records, and
  `DqixPlayerPreviewValidator` plus a core-supplied compatibility callback.
- Existing model renderer/camera operations and `DqixPreviewExport` /
  `DqixAnimatedExport`; no UI decoder or new camera/renderer.
- Synthetic inventory, compatibility, animation, malformed-index, cancellation,
  and export fixtures. UI work is blocked until these adapters and reason codes
  are available; missing capabilities must render as unsupported, not guessed.

## 6. Acceptance tests

1. A complete fixture loads with the exact source hash, deterministic order, count,
   virtual scrolling, keyboard focus retention, paging, and stable selection.
2. Incomplete, stale, malformed, duplicate, hash-mismatched, unknown, non-3D,
   and incompatible rows remain visible with explicit reasons; Compose/export is
   disabled where required and no slot/decoder inference occurs.
3. Adding/removing two parts produces only the explicit bindings; zero scale,
   missing target skeleton, and incompatible skeleton are rejected by the frozen
   validator and shown in `RejectedParts`.
4. Rest pose, a user-selected supported clip, and a rejected/unsupported clip show
   the expected accepted/rejected animation lists and diagnostic text.
5. Reset, Fit, orbit, and zoom respect camera bounds; a PNG contains the selected
   pose/camera and verified sidecar; a bounded GIF has the requested frame count,
   loops, and restores pre-export state.
6. Replacing a filter or selection cancels the prior operation; delayed stale
   results never overwrite current state, and cancellation returns promptly.
7. Twenty tab switches and dispose-during-load/export leave no live sessions,
   streams, bitmaps, or background operations; empty results show an explicit
   empty state. Record build identity, fixture, actions, result, and screenshot/
   log evidence for each case.
