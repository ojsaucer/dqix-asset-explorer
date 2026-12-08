# Asset coverage release gate

**Decision:** Do not claim asset-coverage completion yet. The current record has
one explicit blocker and several gates that still require final-build evidence.

## Status summary

| Gate | Status | What must be true before release |
|---|---|---|
| Real asset counts | **Pending** | A fresh, identified checkpoint must produce nonzero, reproducible counts for every covered family and reconcile asset, occurrence, supported, metadata-only, unsupported, corrupt, and assembly-required totals. The recorded baseline is 15,961 assets, 20,954 occurrences, 1,446 sprite sources, 268 maps, 539 font entries, and 53 symbol identities; the synthetic acceptance matrix is not evidence of these counts. |
| Player evidence fixture | **Pending** | Run the committed fixture through validation and preview, showing explicit accepted/rejected parts, skeleton compatibility, transforms, animation decisions, provenance, confidence, and reason codes. Candidate slot mappings must remain candidate/inferred unless independently evidenced; no invented complete player is acceptable. |
| Audio decoder | **Blocked** for native audio; **Pass** for bounded PCM WAV handling | Native SDAT/sequence/bank playback has no approved decoder. Release needs either an explicitly approved, deterministic decoder with corruption/unsupported behavior and disposal coverage, or a documented decision to ship metadata-only native audio. The bounded PCM WAV slice validates/plays WAV and reports unsupported pause, but does not close the native-decoder blocker. |
| UI integration | **Pending** | Audio and Player Preview must be integrated into the actual shell, with real counts, explicit controls, visible unsupported/assembly-required rows, empty states, provenance, and predictable state across search, selection, tab changes, and first launch. The integration proposal alone is not acceptance evidence. |
| Regression, cancellation, disposal | **Pending** | Final-build tests must pass schema/contract and acceptance suites, corrupted-input and empty-result cases, prompt cancellation without stale publication, repeated tab switching, keyboard behavior, audio stop/dispose, and no resource/session leaks. |
| Manual review | **Pending** | On the exact final bytes, a reviewer must record build identity, real display scale, screenshots/logs, and Pass/Fail/Skipped results for audio, player preview, counts, keyboard/accessibility, resize, and visual behavior. Automated green results or an interim packet do not substitute for this review. |

## Required completion record

Completion may be claimed only when every row above is **Pass**, or the native
audio row has an explicit owner-approved **metadata-only** scope that removes the
decoder requirement without implying playback. The record must link the final
checkpoint/build hashes, count report, player fixture output, decoder decision,
UI evidence, test results, and manual-review packet. Any **Pending** or
**Blocked** item remains a release gate, not a known limitation that can be
silently carried into the completion claim.

## Evidence rules

- Counts must come from a real ROM/checkpoint run; zero-filled or synthetic
  matrices are fixtures only.
- Player evidence is metadata-only unless its provenance and confidence support
  the stronger claim; explicit selections and rejection reasons must remain
  visible.
- Unsupported formats, corrupt rows, and assembly-required assets remain in the
  inventory and totals rather than being dropped.
- Re-run the complete gate set after runtime or UI changes; prior candidate-build
  performance, palette, or manual results do not transfer automatically.
