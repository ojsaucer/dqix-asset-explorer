# Asset coverage UI integration proposal (Worker E)

Status: proposal only. Consumes frozen APIs; no code changes in this document.

## Scope

Add two surfaces to the existing viewer without changing navigation architecture:

- **Audio** section (tab `AudioTab`)
- **Player Preview** diagnostic tab (tab `PlayerPreviewTab`)

No decoder, skeleton, or assembly logic lives in the UI. All behavior is delegated to the frozen core APIs below.

## Frozen APIs consumed

- Audio: `DqixAudioInventory`, `DqixAudioInventoryScanner`, `DqixAudioPreviewSession`, `DqixAudioPreviewResult`, `DqixAudioPreviewStatus`
- Capability taxonomy: `DqixAssetCapability` reason codes (`metadata-only`, `corrupt-input`, `unsupported-signature`, `unsupported-format`, `pause-unsupported`, `disposed`, etc.)
- Player preview: `DqixPlayerPreviewConfiguration`, `DqixPlayerPreviewPartBinding`, `DqixPlayerPreviewScene`, `DqixPlayerPreviewRejection`, `DqixPlayerPreviewValidator`
- Shell/state: `DqixBrowserShellModel`, `DqixBrowserState`, `DqixBrowserItemDescriptor`, `IDqixBrowserAdapter`

## Audio section

- Bind a grid to `List<DqixAudioInventory>` from `DqixAudioInventoryScanner.Scan(bytes, sourceHash)`.
- Columns: AssetId, Signature, Container, classification flags, PreviewStatus, ReasonCode, Detail, Provenance, Confidence.
- Controls call only `DqixAudioPreviewSession.PlayWav`, `Stop`, `Pause`, `Dispose`, `ValidatePcmWav`; UI never parses WAV bytes or infers playability from signatures.
- Pause always displays the returned `pause-unsupported` reason instead of simulating pause.
- Empty result state shows "no rows matched" and no exception.

## Player Preview tab (diagnostic)

- Explicit inputs only: ConfigurationId, TargetSkeletonId, AnimationClipId, UseAnimation, Provenance, Confidence.
- Parts grid edits `DqixPlayerPreviewPartBinding` rows (PartId, SourceHash, offsets, scales, MaterialBinding); add/remove is user-driven.
- Compose calls `DqixPlayerPreviewValidator.Compose(configuration, skeletonCompatibilityCallback)`. The compatibility callback is supplied by the core adapter; the UI does not implement skeleton logic.
- Render AcceptedParts, RejectedParts (reason/detail), AcceptedAnimations, RejectedAnimations, RestPoseStatus, and `CaptureFrame()` diagnostic text.
- No automatic part selection, slot semantics, or hidden defaults; missing parts are reported, not invented.

## State, search, tabs, pause, cancellation, stale results

- Append the two tabs to the existing `InspectorTabs`; keep `SelectedIndexChanged` handling and `UpdatePreviewPauseState()` as-is.
- Preserve per-section state via `DqixBrowserState.Clone()` / `DqixBrowserShellModel` (query, filter, sort, page, scroll, selected/loaded identity).
- On tab deactivation stop audio playback and dispose the session; on activation resume previews via `ResumePreviews()`.
- Background scans/compose use `CancellationToken` plus `browserShell.BeginBackgroundOperation()`; discard results where `IsStale(token)` is true.
- Unsupported and assembly-required rows remain visible and counted.

## Tests

- Synthetic fixtures for audio rows and player configurations.
- Cancellation returns promptly and publishes no stale results.
- Disposed audio session reports `disposed`.
- Empty results and repeated tab switching do not crash or leak.
- Keyboard, disposal, and accessibility coverage for both tabs.