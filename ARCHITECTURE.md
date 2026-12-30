# ARCHITECTURE.md — DQIX Asset Explorer: technical direction

## Product shape
One portable Windows executable. It prepares the user's USA YDQE ROM into a local hash-scoped
workspace and browses, previews and exports assets fully offline. No required outside tools or
companion services. New code in C#. The C# app is the only product.

## One authoritative implementation
Each operation has one implementation: resource identification; archive extraction; native
decoding; geometry; texture and palette lookup; material binding; animation evaluation; scene
construction; semantic links; export conversion. Viewers, thumbnails, batch work, All Files and
exporters reuse it. Temporary compatibility code needs a named migration path. Independent check
implementations are allowed where they verify something real.

## Shared core and platforms
- Windows and Linux are both target platforms. The Avalonia shell is the future UI.
- Shared services go in platform-neutral libraries (prefer `net10.0`). Windows-only code sits
  behind adapters. Do not add WinForms, Windows dialogs or Windows-only path assumptions to
  Avalonia. Use native Avalonia facilities.
- Extraction from `DqixDesktop` is incremental, driven by what Avalonia needs. No wholesale
  rewrite. Keep workspace compatibility and avoid needless database regeneration.
- Keep the single Windows executable requirement. Do not change platform commitments alone.

## Apicula
Apicula stays bundled inside the exe. Prefer native decoding when verified. Keep Apicula as
per-resource fallback. Record fallback causes and counts. Remove Apicula only when native
functionality is proven equal and Jay approves.

## Rendering
- GPU (OpenGL) is the required production backend for interactive models and maps. Do not fall
  back to software silently; report a missing or failed GPU clearly.
- Software rendering stays inside for tests, parity checks and diagnostics. Do not expand it as a
  production path. Keep reference implementations until GPU parity is proven.
- A failed GPU path is a defect to fix, not an accepted state.

## Transparency and animation
- Native transparency by default. When alpha alone hides a valid model, allow an explicitly
  labelled visibility override. An override is never counted as native fidelity. Never apply an
  override to an exported asset silently.
- Models: loop Stand on load; else a verified idle clip; else the native resting pose. Every
  playable animation is one click away. Actions play once and return to Stand. Completion comes
  from real playback state. Camera framing stays put.

## Code health
Avoid growing huge multipurpose classes. Extract small, testable parts with clear owners and
shared contracts. Separate UI, data, rendering and export. Improve architecture in steps while
working on related code. Jay's approval is needed to replace the architecture itself.

## Data, cache and workspace
- Version database parts, preparation stages and cache keys separately. Invalidate only what
  changed. Prefer incremental repair over rebuild.
- Keep prior good data until new data is verified. Detect changed source files by content.
  Support recovery from an interrupted run. Never serve stale data silently.
- A full regeneration needs a stated reason why incremental repair will not work.
- Everything the app writes stays in the user-selected workspace or the named export folder.
  New containment exceptions need Jay's approval.

## Future ROM reconstruction (2.0) and preservation
Keep original resource identities, binary provenance, container membership, file order,
compression data, offsets, sizes, unknown fields and links between original and derived data.
Derived data must trace back to its source. No irreversible transforms in the authoritative data
layer. This does not authorize ROM editing or re-import. ROM and BIOS stay read-only.

## Git and build layout
GitLab is canonical through the SSH deploy key (`gitlab-dqix`). GitHub is an optional copy only,
never in the critical path or release validation. Record each exe with source commit, SHA-256 and
test results. Reproducible local portable build. No repo or platform migration without Jay.
