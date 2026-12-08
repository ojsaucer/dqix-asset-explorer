# Player frame-capture contract

Frame capture is diagnostic only. A scene records the configuration identity,
accepted parts, rejected parts, accepted clips, rejected clips, rest-pose state,
provenance, and confidence.

`CaptureFrame()` must be deterministic for the same configuration and accepted
part order. A scene with at least one compatible part reports
`rest-pose-ready`; otherwise it reports `no-accepted-parts`.

Rejected parts and clips are retained with stable reason codes. Capture does not
imply that a slot has game-semantic meaning, and it must not mutate ROM, archive,
or game state.
