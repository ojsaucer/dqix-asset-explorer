# Audio inventory and preview spike (Worker B)

Status: metadata-only schemas implemented. No playback decoder has been approved.

## Schemas

- `DqixAudioInventory` (alias `AudioInventory`)
- `DqixAudioPreviewResult` (alias `AudioPreviewResult`)

## Position

All recognized audio assets can be represented with signature, container, direct-playability flags,
sequence/bank/sample classification, related resources, preview status, reason code, detail,
provenance, and confidence. Playback remains bounded and must report deterministic failures.
No third-party audio library or undocumented game-state synthesis is authorized by this change.
The next step is relationship research and an approved decoder spike.
The bounded playback slice now validates and plays uncompressed PCM WAV through
`System.Media.SoundPlayer`. It reports unsupported formats and corrupt input
deterministically and does not block the UI or leak resources. Pause is reported
as unsupported rather than simulated.

## Milestone scope decision (2026-10-23)

Ship native-audio metadata browsing and bounded PCM WAV playback only. Native
SDAT sequence/bank/sample synthesis is deferred until an explicit decoder is
approved; no native signature is treated as proof of playability. See
`ASSET-COVERAGE-AUDIO-SCOPE-DECISION.md`.
