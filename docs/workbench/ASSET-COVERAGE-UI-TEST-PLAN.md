# UI test plan

Synthetic UI coverage should verify:

- Audio rows remain visible when playback is unsupported or corrupt.
- WAV play is asynchronous; stop and dispose release resources.
- Pause reports its bounded unsupported state honestly.
- Player parts require explicit selection and incompatible parts remain visible.
- Candidate/inferred provenance and confidence are displayed beside selections.
- Cancellation prevents stale audio/player results from replacing current state.
- Keyboard navigation works in both diagnostic sections.
- Repeated tab switching does not leak sessions or lose selections.
- Empty results show an explicit empty state rather than a blank failure.
- Existing search, tabs, and shared-shell behavior remain unchanged.

Each case records build identity, input fixture, action sequence, observed result,
and screenshot/log evidence. No UI test may infer decoder or slot semantics.
