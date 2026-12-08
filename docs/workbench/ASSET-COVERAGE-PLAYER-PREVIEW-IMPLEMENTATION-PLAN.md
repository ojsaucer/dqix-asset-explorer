# Player preview and equipment inventory implementation plan

Date: 2026-10-22  
Status: staged execution; complete character-creator support is not claimed.

## Product goal

Provide a diagnostic Player Preview surface that eventually supports character
creation, equipment browsing by proven slot, explicit item selection, camera
orbit/zoom, named animation selection/scrubbing, and PNG/GIF export.

The first release must remain truthful: unknown, candidate, incompatible, and
non-3D rows remain visible. No automatic slot inference is allowed.

## Current evidence

- Player GP2 archives and 2,758 member rows are hash-bound.
- Seven controlled equipment changes have runtime resource traces.
- Weapon and shield have direct resource-to-object draw evidence.
- Player runtime loads `md0201m.nsbca` and `md0201m.bcfg`.
- Runtime selects named `stand` and `run` clips.
- Inventory model, JSON loader, preview session, and export plumbing exist.
- Full compile and asset-coverage acceptance pass.

## Non-goals

- No ROM writing, replacement, or export.
- No automatic semantic naming from filenames or archive order.
- No native audio decoder work in this plan.
- No gameplay simulation, physics, IK, or equipment auto-selection.
- No dependency on no$gba; DeSmuME Lua is the approved research path.

## Workstreams and ownership

### Worker A — evidence and semantic promotion

Owns research documents and evidence manifests. Reconcile runtime kind/object/
draw roles for hat, chest, hands, legs, and shoes. Promote only rows with direct
load and draw evidence. Record unresolved conflicts as `unknown` or `candidate`.

**Output:** hash-bound semantic evidence manifest and promotion report.

### Worker B — item/NAT/index pipeline

Owns the NAT inspector, inventory-index generator, index schema, and tests.
Implement the generic NAT/container parser or document the exact blocker. Join
item records to runtime traces only through proven keys/offsets. Persist the
index inside the prepared workspace, not a private temp path.

**Output:** versioned inventory index, deterministic generator, validator, tests.

### Worker C — model and assembly compatibility

Owns model compatibility readers/reports and player assembly fixture files.
Parse traced BMD0/BTX0 material/name references; compare skeleton joints, order,
names, skin terms, and transforms; build one minimal rest-pose fixture from
explicitly selected parts; reject missing textures and incompatible skeletons.

**Output:** compatibility report and reproducible rest-pose fixture.

### Worker D — animation and capture

Owns animation inspection, clip evidence, and capture tests. Parse
`md0201m.bcfg`/`md0201m.nsbca`; verify `stand` and `run`; add normalized-time
sampling and deterministic frame hashes; validate PNG/GIF capture.

**Output:** animation compatibility manifest, frame samples, capture tests.

### Worker E — diagnostic Player Preview UI

Owns the new Player Preview control/tab only; no decoder or evidence logic.
Load the frozen index, show virtualized rows with status/provenance/confidence,
preserve unknown/non-3D rows, provide explicit selection and camera controls,
and consume only frozen preview/session APIs.

**Output:** bounded diagnostic tab and keyboard/cancellation/disposal tests.

### Worker F — integration and acceptance

Owns focused integration tests, coverage reports, and manual-checklist updates.
Test cold start, empty index, stale results, cancellation, disposal, repeated
switching, invalid rows, missing resources, and export failures.

**Output:** integrated acceptance report and release-gate update.

## File ownership rules

| Area | Owner |
|---|---|
| Inventory model, JSON adapter, index generator | Worker B |
| Preview/session/scene contracts | Worker C/D |
| Existing model renderer | Coordinator/Worker C, serially |
| Existing viewer/shared shell | Coordinator/Worker E, serially |
| Contract tests | Owning worker |
| Acceptance runner and gate documents | Worker F/coordinator |

No two workers edit the same file. Consumers start only after the owner
publishes the schema and compatibility note.

## Execution gates

### P0 — workspace and contracts

Freeze source/checkpoint identities, persist the inventory index in the prepared
workspace, and verify additive schema compatibility.

### P1 — semantic evidence

Weapon and shield remain proven. The remaining five controlled samples receive
proven/candidate/unknown status. No slot is promoted from filename or variable
name alone.

### P2 — rest-pose fixture

At least one reproducible assembly passes skeleton/transform validation. Missing
and incompatible parts remain visible as rejected rows.

### P3 — animation

At least one named clip applies to the selected base model. Normalized frame
capture is deterministic, and GIF export passes frame/hash/disposal tests.

### P4 — UI integration

The diagnostic tab consumes only frozen APIs. Existing tabs/search/cancellation
remain green. Unknown/candidate/non-3D rows are never silently assembled as
valid parts.

### P5 — acceptance

Full compile and workbench tests pass. The evidence report is hash-bound. Manual
review records exact build, data root, display scale, screenshots, keyboard
behavior, cancellation, repeated switching, and limitations.

## Parallel schedule

### Batch 1 — independent foundations

- A: semantic evidence promotion.
- B: NAT parser/index persistence.
- C: model compatibility fixture.
- D: animation package inspection.
- F: acceptance harness additions.

### Batch 2 — frozen contracts

The coordinator reviews and freezes the index, fixture, and animation manifests.
E begins UI only after the freeze.

### Batch 3 — integration

C/D integrate rest pose and animation capture. E integrates inventory/session
APIs. F runs cancellation, disposal, stale-result, and export tests.

### Batch 4 — decision

Choose **Proceed**, **Diagnostic release**, or **Research further** according to
the remaining evidence gaps. Do not call synthetic or candidate evidence complete.

## Definition of done

The full UX is complete only when every displayed equipment item has a proven or
explicitly non-3D classification, an assembled player is reproducible from
hashes, animations apply to the selected skeleton, and PNG/GIF captures are
deterministic. Until then, the product remains a diagnostic preview with
explicit evidence labels and blockers.
