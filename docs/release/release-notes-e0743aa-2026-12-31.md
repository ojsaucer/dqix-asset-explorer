# Release integration update: DQIX Asset Explorer 0.8.0

Date: 2026-12-31. Target branch: elease/v1.0-integration. This update integrates the five
requested branch tips into the release line. The source integration point before this paperwork
refresh is $codeHead; the final head is the commit containing this update and is reported by
git rev-parse HEAD after commit. Gate and packaging status at authoring time: pending.

## Included changes

- Agent 1 7931df4: preserve native repeat and mirror texture addressing on placed map parts.
- Agent 3 83d347: fade the GPU floor disc fill to zero at its ring.
- Agent 2 9a64c5b: cache map scenes across selection and avoid redundant GPU material state updates.
- Agent 3 ce3ba2d: preserve material-animation clip identity and pass the active clip through cached playback.
- Agent 4 143e5a2: release paperwork and dashboard updates.

DqixAreaScenes.cs carries both Agent 1's repeat/mirror flags and Agent 3's clip identity.
OpenGLRenderBackend.cs carries both the radial disc fill fade and Agent 2's state update
reduction. These merged changes built neither a live-window acceptance result nor a gate result
at the time this note was written.

## Verification status

- ROM-free gate: pending on the final committed head.
- Portable single-file executable: pending; if the gate passes, it will be built from that exact
  head with version 0.8.0, apicula embedded and the ffmpeg payload embedded.
- Live-window acceptance: unverified. No app window was opened as part of this integration.
  Jay must check the Slime and F02 runbooks on his own display.
- No release tag or publication is included in this update.

The earlier elease-notes-c828bd7f-2026-12-31.md and existing runbook measurements describe
only the earlier c828bd7 baseline. They are not verification evidence for this integration.
