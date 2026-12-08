# Asset coverage closeout audit

Date: 2026-10-22  
Scope: current asset-coverage implementation and its declared closeout gates.  
Decision: **Do not claim asset-coverage completion.**

## Implemented

- **Capability taxonomy and adapter.** `DqixAssetCapability` and
  `DqixAssetCapabilityAdapter` provide additive status/reason/provenance metadata
  for model, texture, sprite, map, font, symbol, animation, audio, and player-part
  rows. Stable reasons include missing/invalid geometry, missing texture,
  unsupported material, missing animation binding, converter failure,
  runtime-assembly-required, corrupt input, and unsupported signature.
- **Coverage accounting.** `DqixAssetCoverage.cs` defines schema-versioned rows and
  totals for `Viewable`, `MetadataOnly`, `Unsupported`, `Corrupted`, and
  `AssemblyRequired`. `Build-DqixAssetCoverageReport.ps1` and
  `Populate-DqixAssetCoverageMatrix.ps1` retain unsupported rows and reconcile
  totals.
- **Audio inventory.** `DqixAudioInventory` and its scanner represent recognized
  signatures, containers, classifications, related resources, status, reason,
  provenance, and confidence. Native audio is not claimed playable from a
  signature alone.
- **Bounded WAV slice.** `DqixAudioPreviewSession` validates and plays uncompressed
  mono/stereo 8/16-bit PCM WAV through the local API; stop/dispose and deterministic
  corrupt/unsupported results exist. Pause reports `pause-unsupported`.
- **Player assembly/preview contracts.** Assembly evidence, compatibility,
  explicit part bindings, transforms, accepted/rejected parts and animation
  diagnostics are implemented. Candidate slot semantics remain labelled rather
  than inferred as fact; no complete player is invented.
- **Acceptance artifacts.** The machine-readable coverage schema, acceptance
  matrix test, manual checklist, integration proposal, and release gate are
  present under `docs/workbench/`.

## Verified

The following commands were run from the repository root on 2026-10-22; each
returned exit code 0:

| Test | Result |
| --- | --- |
| `Test-DqixAssetCoverageSchemas.ps1` | PASS |
| `Test-DqixAssetCoverageContracts.ps1` | PASS |
| `Test-DqixAssetCoverageMatrix.ps1` | PASS |
| `Test-DqixAssetCapabilityAdapter.ps1` | PASS |
| `Test-DqixAudioWavPlayback.ps1` | PASS |
| `Test-DqixPlayerPreviewComposition.ps1` | PASS |
| `Test-DqixAssetCoverageAcceptance.ps1` | PASS — `ASSET COVERAGE ACCEPTANCE PASSED` |

These are synthetic/contract tests. They verify schemas, reason mappings,
accounting, bounded WAV behavior, and explicit player validation; they do not
verify real-ROM counts, native SDAT playback, final-shell UI behavior, or human
visual review.

## Remaining plan gates

- **Real asset counts:** Run an identified fresh checkpoint and reconcile asset,
  occurrence, viewable, metadata-only, unsupported, corrupt, and assembly-required
  totals for every covered family. The synthetic matrix is not evidence of these
  counts.
- **Player evidence fixture:** Execute a committed real or approved synthetic
  fixture through validation/preview with hashes, skeleton compatibility,
  transforms, animation decisions, provenance, confidence, and reason codes.
- **UI integration:** Integrate Audio and Player Preview into the actual shell;
  prove real rows/counts, explicit controls, empty states, unsupported-row
  visibility, cancellation/stale-result handling, and predictable tab state.
- **Regression/cancellation/disposal:** Run final-build cases for corrupt inputs,
  empty results, prompt cancellation, repeated switching, keyboard behavior,
  audio stop/dispose, and resource/session leaks.
- **Manual review:** On exact final bytes, record build identity, scale,
  screenshots/logs, and Pass/Fail/Skipped results for audio, player preview,
  counts, accessibility, resize, and visual behavior.
- **Native audio decision:** Either approve and test a deterministic SDAT/
  sequence/bank decoder, or explicitly approve metadata-only native audio scope.

## Blocked / exact blockers

- **Native audio playback is blocked:** no approved decoder exists for SDAT,
  sequences, banks, or samples. The PCM-WAV slice does not close this blocker.
- **Completion claim is blocked by missing real-count evidence:** current passing
  coverage matrices are synthetic and cannot establish full asset-family coverage.
- **Completion claim is blocked by missing final UI evidence:** the UI document is
  a proposal, and the manual checklist remains unchecked; no evidence here proves
  Audio/Player Preview tabs in the actual final shell.
- **Player semantic claim is blocked:** archive membership and the current
  candidate/inferred categories do not prove equipment slots or runtime assembly.
  BCFG decoding and a hash-bound assembled fixture remain outstanding.
- **Release closeout is blocked:** the release gate requires every pending item to
  pass, or an owner-approved metadata-only native-audio decision; automated green
  synthetic tests alone are insufficient.

Source gate: `docs/workbench/ASSET-COVERAGE-RELEASE-GATE.md`.  
Manual evidence checklist: `docs/workbench/ASSET-COVERAGE-ACCEPTANCE-CHECKLIST.md`.

## Freeze reconciliation (2026-10-23)

- **Player Preview:** frozen as a diagnostic controlled-sample surface, not a
  complete equipment preview. Synthetic contracts pass; the real Rusty Sword
  render passes; weapon/shield runtime roles are proven individually; complete
  assembly and animation compatibility remain unproven.
- **G2:** `docs/workbench/ASSET-COVERAGE-G2-REAL-PREPARED-CHECKPOINT.json`
  records the identified validated checkpoint, 15,961 texture assets, 20,954
  occurrences, 15,961 viewable, zero metadata-only/unsupported/corrupted/
  assembly-required within that measured texture-library scope, and exact
  checkpoint/input hashes. It explicitly does not claim full non-texture
  catalog coverage.
- **G2 full-family receipt:** `docs/workbench/ASSET-COVERAGE-G2-FULL-FAMILY-RECEIPT.json`
  adds measured model (1,913), player-part (1,913 assembly-required), sprite
  (1,395 metadata-only), map (268 metadata-only), font (539; 537 viewable/2
  metadata-only), audio (3 metadata-only), and symbol (53 metadata-only)
  counts. Its family totals are deliberately non-deduplicated and each status
  basis is recorded in the receipt.
- **G3:** the sword/shield receipt records exact model/DAE/texture hashes and
  individual renderability, with assembly rejected for missing skeleton and
  unknown attachment evidence.
- **Audio:** scope is metadata browsing plus bounded PCM WAV playback. Native
  SDAT sequence/bank synthesis is deferred pending explicit decoder approval.
- **Audio surface:** the shell now has a dedicated Audio section with recognized
  native-format metadata rows, explicit unavailable status, WAV play/stop, and
  empty/corrupt/unsupported handling. No native sequence synthesis is present.
