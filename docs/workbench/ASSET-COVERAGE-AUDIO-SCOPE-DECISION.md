# Audio scope decision

Decision: ship metadata browsing for native audio and bounded PCM WAV playback;
defer native SDAT sequence/bank synthesis until a decoder is explicitly
approved.

## In scope

- Recognized audio inventory rows with signature, container, classification,
  reason, provenance, and confidence.
- Bounded uncompressed mono/stereo 8/16-bit PCM WAV playback.
- Deterministic empty, corrupt, unsupported, stop, and disposal behavior.

## Out of scope for this milestone

- Native SDAT sequence playback.
- SSEQ/SSAR/SBNK/SWAR synthesis or undocumented game-state reconstruction.
- Treating a native signature as proof of playability.

This decision allows Audio UI integration without inventing native playback
semantics. Native decoder research is a separate workstream.
