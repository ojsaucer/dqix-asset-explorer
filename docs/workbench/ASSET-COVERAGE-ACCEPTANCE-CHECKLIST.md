# Asset coverage acceptance checklist (manual)

Status: Worker F manual verification for audio and player preview tabs. No ROM or game-state mutation.
Evidence root: `docs/workbench/`, test output, and reviewer screenshots.

## Baseline commands

- [ ] Run `Test-DqixAssetCoverageAcceptance.ps1`; expected `ASSET COVERAGE ACCEPTANCE PASSED` (exit 0).
- [ ] Run `Test-DqixAssetCoverageSchemas.ps1` and `Test-DqixAssetCoverageContracts.ps1`; expected both PASS.
- [ ] Launch viewer with the documented checkpoint; record build/version and data root in evidence.

## Audio tab

- [ ] Recognized audio rows are listed with signature, container, classification, preview status, reason code, provenance, and confidence. Evidence: screenshot plus row count.
- [ ] Metadata-only rows show a non-playable status and a stable reason code; no playback is claimed from signature alone. Evidence: screenshot of one metadata-only row.
- [ ] PCM WAV validation accepts a valid mono/stereo 8/16-bit WAV and reports sample rate, channels, and duration. Evidence: test output / UI result.
- [ ] Corrupt or non-WAV input is rejected with `corrupt-input` or `unsupported-signature` and the row remains visible. Evidence: rejected result text.
- [ ] Unsupported formats report `unsupported-format` deterministically; pause reports `pause-unsupported` rather than being simulated. Evidence: result text.
- [ ] Play/stop completes without blocking the UI; repeated play/dispose does not leak handles or crash. Evidence: manual timing and Task Manager/process observation.
- [ ] Empty audio result state renders without crash and states that no rows matched. Evidence: screenshot.

## Player preview tab

- [ ] Configuration controls accept explicit part IDs, transforms, material bindings, skeleton ID, clip ID, and provenance/confidence labels. Evidence: screenshot.
- [ ] Compatible parts are accepted and listed in `AcceptedParts`; incompatible or missing parts are listed in `RejectedParts` with reason codes. Evidence: scene diagnostic text.
- [ ] Skeleton compatibility is validated before attachment; incompatible part/clip is rejected, not silently dropped. Evidence: rejection list.
- [ ] Animation clip attaches only when explicitly selected or evidence supports it; otherwise it is rejected with a reason. Evidence: accepted/rejected animation list.
- [ ] Transform validation rejects zero-scale or invalid transforms without mutating other parts. Evidence: rejection result.
- [ ] Provenance and confidence are shown for every accepted/rejected part and animation. Evidence: screenshot.
- [ ] No automatic equipment semantics or hidden part selection occurs. Evidence: reviewer inspection of controls.

## Cold start

- [ ] Fresh launch reaches the main shell with Audio and Player Preview tabs available. Evidence: screenshot.
- [ ] Asset rows load without requiring a prior cached result; counts match the prepared checkpoint. Evidence: status bar / diagnostics.
- [ ] No unhandled exception or blank tab on first tab activation. Evidence: diagnostics log path.

## Cancellation

- [ ] Cancelling a preview or scan returns control promptly and leaves the UI responsive. Evidence: observed cancellation time.
- [ ] Cancelled operation does not publish stale results into the grid or preview. Evidence: before/after row comparison.
- [ ] Disposed audio session reports `disposed` on further play attempts. Evidence: result text.

## Repeated switching

- [ ] Switching between Audio and Player Preview tabs repeatedly does not crash or leak resources. Evidence: 20-cycle observation.
- [ ] Selection, filters, and preview state are preserved or reset predictably on each switch. Evidence: screenshot sequence.
- [ ] No render artifact appears between preview and library grids. Evidence: screenshot.

## Corrupted inputs

- [ ] Corrupt WAV, corrupt model geometry, and corrupt player part input each produce a categorized reason code. Evidence: result text.
- [ ] Corrupt rows remain visible with their reason code and are counted in coverage totals. Evidence: coverage report row.

## Empty results

- [ ] Empty search/filter shows an explicit empty state and no exception. Evidence: screenshot.
- [ ] Empty player configuration reports missing parts rather than rendering an invented player. Evidence: rejection list.
- [ ] Counts remain consistent when zero rows are returned. Evidence: coverage report.

## Unsupported rows remain visible

- [ ] Every unsupported or assembly-required asset remains in the inventory/coverage report. Evidence: row count before and after.
- [ ] `Unsupported`, `MetadataOnly`, and `AssemblyRequired` counts are retained separately. Evidence: `DqixAssetCoverageReport` / accumulator output.
- [ ] No asset is silently dropped because it cannot render. Evidence: total count unchanged.

## Sign-off

- [ ] All checks above pass, or each failure is recorded with defect ID, reproduction, and owner.
- [ ] Known limitations are updated in `docs/workbench/` before release.