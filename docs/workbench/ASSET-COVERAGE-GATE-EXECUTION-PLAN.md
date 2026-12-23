# Asset coverage gate execution plan

Date: 2026-10-22  
Status: execution plan; asset-coverage completion is **not** claimed.

This plan converts the current asset-coverage work into a sequence of reviewable gates.
It is intentionally narrower than the general release-gate plan: it covers capability
diagnostics, audio visibility/preview, player assembly diagnostics, and their integration
into the existing viewer.

## Review of current work

### Complete enough to advance

- Capability taxonomy and adapter exist for the covered asset families.
- Coverage accounting retains `Viewable`, `MetadataOnly`, `Unsupported`, `Corrupted`,
  and `AssemblyRequired` separately.
- Audio inventory contracts and native-signature classification exist.
- Bounded PCM WAV validation/playback exists through the approved local API.
- Player assembly/preview configuration, compatibility validation, explicit bindings,
  accepted/rejected parts, and animation diagnostics exist.
- Synthetic schema, contract, matrix, WAV, player-composition, and acceptance tests pass.

### Not yet complete

- No fresh real-data count report reconciles all covered asset families.
- No hash-bound real or approved synthetic player fixture has been executed through a
  preview render and captured as evidence.
- Native SDAT/sequence/bank playback is not implemented or approved.
- Audio and Player Preview are still a proposal, not actual shell integration.
- Final-build cancellation, stale-result, tab-switching, disposal, leak, and keyboard
  evidence is missing for the new surfaces.
- Manual review of the exact integrated build has not occurred.
- Automatic equipment semantics remain unproven and must not be implemented implicitly.

## Gate status

| Gate | Name | Current status | Exit owner |
|---|---|---|---|
| G0 | Scope and worktree freeze | Ready | Coordinator |
| G1 | Contracts and synthetic foundations | Pass | Workers A/B/C/D/F |
| G2 | Real inventory and coverage counts | Pending | Worker F |
| G3 | Player evidence fixture | Pending | Worker C, then D |
| G4 | Audio scope decision | Pending | Owner + Worker B |
| G5 | Actual shell integration | Pending | Worker E |
| G6 | Integrated regression and resource safety | Pending | Worker F + E |
| G7 | Manual acceptance | Pending | Owner/reviewer |
| G8 | Asset-coverage closeout decision | Blocked until G2–G7 | Coordinator + owner |

The broader release gates in `RELEASE-GATES-2026-10-22.md` remain separate. Passing this
plan does not close palette proof, clean-room, publication, or the existing manual release
gates.

## G0 — scope and worktree freeze

**Purpose:** prevent parallel work from changing the target while evidence is collected.

### Coordinator actions

1. Record the current commit/worktree identity and list existing modified/untracked files.
2. Declare the asset-coverage file set:
   - `DqixAssetCapability.cs`
   - `DqixAssetCapabilityAdapter.cs`
   - `DqixAssetCoverage.cs`
   - `DqixAudioInventory.cs`
   - `DqixPlayerAssemblyEvidence.cs`
   - `DqixPlayerPreview.cs`
   - their focused tests and asset-coverage documents.
3. Keep the main viewer unchanged until G5.
4. Create an evidence directory outside the source bundle for logs, counts, fixtures,
   screenshots, and hashes.

### Exit evidence

- Worktree snapshot.
- Frozen file list.
- Evidence-root path.
- Explicit statement that no ROM writing or replacement/export is authorized.

## G1 — contracts and synthetic foundations — PASS, verify once

**Purpose:** confirm the foundation before spending time on real-data and UI work.

### Run

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixAssetCoverageSchemas.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixAssetCoverageContracts.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixAssetCoverageMatrix.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixAssetCapabilityAdapter.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixAudioWavPlayback.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixPlayerPreviewComposition.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixAssetCoverageAcceptance.ps1
```

### Exit criteria

- All commands exit 0.
- Reason codes are stable and additive.
- Unsupported/corrupt/assembly-required rows remain represented.
- No claim is made that synthetic fixtures prove real asset coverage.

## G2 — real inventory and coverage counts

**Worker:** F, with A available for taxonomy defects.  
**Can run in parallel with:** B’s audio relationship research and C’s player research.

### Task

Run the coverage scanner against one identified, fresh prepared checkpoint. Produce
reconciled totals by family and status:

```text
assets
occurrences
viewable
metadata-only
unsupported
corrupted
assembly-required
```

The report must include source/checkpoint identity, inventory hash, schema version, and
the exact command line. It must not replace unknown rows with zeroes.

### Exit criteria

- Every covered family has a nonzero or explicitly justified zero count.
- Sum of status buckets reconciles with the input population.
- Re-running against unchanged inputs produces byte-identical report content apart from
  explicitly excluded timestamps.
- Any newly discovered reason class is returned to Worker A; it is not patched locally.

### Stop condition

If the prepared checkpoint cannot provide the required native inventory, record the exact
missing input and mark G2 blocked. Do not manufacture a real-count report from synthetic
fixtures.

## G3 — player evidence fixture

**Workers:** C first, D second.  
**Dependency:** G1; D may not claim completion before C publishes the fixture.

### C task — evidence and fixture

1. Select one minimal player-part set from the available archives.
2. Record every member path, native signature, decoded hash, texture/material dependency,
   skeleton ID, transform, and evidence status.
3. Mark slot semantics as `proven`, `inferred`, `candidate`, or `unknown`.
4. Include one intentionally rejected part or missing dependency.
5. Include one animation decision: accepted, explicitly user-selected, or rejected.

### D task — execution

1. Load the fixture through the preview validator/scene API.
2. Validate skeleton compatibility and transforms.
3. Produce a rest-pose capture if composition succeeds.
4. Produce a frame capture only if the animation is compatible and explicitly permitted.
5. Emit accepted/rejected lists with reason codes and provenance.

### Exit criteria

- Fixture is reproducible from recorded hashes and source paths.
- No part is silently dropped.
- Empty/incomplete configuration reports missing parts.
- Incompatible skeletons, invalid transforms, and unsupported animation bindings reject
  deterministically.
- No complete equipment semantics are claimed.

### Stop condition

If no compatible assembly can be proven, close G3 as “diagnostic validation only” with a
precise blocker. Do not assemble visually similar models into a claimed player.

## G4 — audio scope decision

**Workers:** B + owner decision.  
**Dependency:** G1; relationship research may run before this gate.

### B task

1. Complete the native signature/container inventory.
2. Separate direct samples, streams, sequences, banks, and related resources.
3. Document whether an approved local decoder exists for each class.
4. Keep the PCM WAV slice as a bounded capability; do not present it as native SDAT
   support.

### Owner decision — choose exactly one

**Option A — metadata-only native audio (recommended unless a decoder is already approved)**

- All recognized native audio remains browseable.
- Native playback is explicitly unavailable with stable reasons.
- PCM WAV playback remains supported as a separate bounded format.
- No decoder is added.

**Option B — approved native decoder**

- Name the decoder and license/runtime constraints.
- Pin its version/hash.
- Define corruption, missing-bank, unsupported, stop, dispose, and cancellation behavior.
- Add deterministic tests before UI integration.

### Exit evidence

- Signed/recorded owner decision.
- Audio relationship report.
- Updated release gate row.
- No “playable” status based only on `SDAT`, `SSEQ`, `SBNK`, or similar signatures.

## G5 — actual shell integration

**Worker:** E.  
**Dependencies:** G2 count format, G3 scene/fixture interface, G4 audio decision.

### Task

Implement only the two bounded surfaces described in
`ASSET-COVERAGE-UI-INTEGRATION-PROPOSAL.md`:

- Audio section/tab.
- Diagnostic Player Preview tab.

The UI must call core APIs; it must not parse audio, infer slot semantics, or implement
skeleton compatibility. Preserve existing navigation, shell state, cancellation guards,
and pause behavior.

### Required visible behavior

- Real asset rows and counts.
- Metadata-only, unsupported, corrupt, and assembly-required rows remain visible.
- Audio playback controls reflect the selected G4 scope.
- Player parts and clips are explicitly selected.
- Accepted/rejected parts and animations are visible.
- Provenance and confidence are visible.
- Empty states are explicit and nonfatal.
- No animated thumbnails or equipment auto-selection.

### Exit criteria

- Fresh first activation works.
- Existing sections still work.
- Search/filter/selection state behaves predictably.
- Background operations use cancellation and stale-result rejection.
- The integration has focused synthetic tests before real-data review.

## G6 — integrated regression and resource safety

**Workers:** E + F.  
**Dependency:** G5 implementation complete.

### Automated checks

Run the asset-coverage suites again, plus:

- compile/build verification;
- shell binding/UI integration tests;
- corrupt audio/model/player inputs;
- empty search and empty player configuration;
- cancellation during scan/compose/preview;
- rapid selection changes and stale-result rejection;
- 20 Audio/Player Preview tab switches;
- audio stop, dispose, repeated play, and post-dispose calls;
- keyboard/accessibility checks;
- existing workbench acceptance and release-safety suites.

### Exit criteria

- No unhandled exception.
- No stale result replaces a current selection.
- No leak or worker remains active after disposal.
- Coverage counts remain unchanged when unsupported rows are displayed.
- Existing model/texture/sprite/map behavior has no regression.

## G7 — manual acceptance on exact integrated bytes

**Owner/reviewer:** not delegated to synthetic tests.  
**Dependency:** G6 pass and a frozen build/checkpoint.

Use `ASSET-COVERAGE-ACCEPTANCE-CHECKLIST.md` and record:

- exact build/source hash;
- checkpoint/data-root identity;
- display scale and window state;
- screenshots of Audio and Player Preview;
- real row counts;
- Pass/Fail/Skipped for audio, player, empty states, corruption, cancellation,
  repeated switching, keyboard/accessibility, resize, and visual artifacts;
- reproduction and owner for every failure.

The pre-existing render-artifact gate remains open unless the exact state is reproduced,
fixed, or explicitly accepted by the owner with a documented limitation.

## G8 — closeout decision

The coordinator updates:

- `ASSET-COVERAGE-CLOSEOUT-AUDIT.md`;
- `ASSET-COVERAGE-RELEASE-GATE.md`;
- `ASSET-COVERAGE-ACCEPTANCE-CHECKLIST.md`;
- the coverage report and evidence index.

### Closeout choices

1. **Complete:** G2–G7 pass and G4 has an approved native decoder or metadata-only
   native-audio decision.
2. **Diagnostic release:** Audio is metadata-only, player preview is explicit/manual,
   and owner approves those limitations; no native playback or automatic equipment claim.
3. **Blocked:** any missing real counts, fixture evidence, UI evidence, regression result,
   or manual review remains open.

Do not use “synthetic tests pass” as a substitute for G2, G3, G5, or G7.

## Worker handoff order

### Start now

- A: remain on call for taxonomy changes only.
- B: finish audio relationship report and prepare G4 decision.
- C: produce the hash-bound player fixture.
- F: run G2 real-count baseline.

### After G3/G4 inputs exist

- D: execute the player fixture and freeze scene evidence.
- E: implement the two actual tabs.

### After integration

- F: run G6 regression and update the acceptance packet.
- Owner/reviewer: run G7 manually.
- Coordinator: make G8 decision and update closeout documents.

## Definition of done for this plan

The plan is complete only when the closeout document links the final build/checkpoint,
real count report, player fixture evidence, audio decision, integrated UI evidence,
regression results, and manual review. Until then, the correct project status is:

> Asset-coverage contracts and synthetic foundations pass; real-data, integrated UI, and
> final acceptance gates remain open.
