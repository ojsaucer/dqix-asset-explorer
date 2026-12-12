# Release readiness statement: DQIX Asset Explorer 1.0.0

Date: 2026-12-12. Author: Agent 4, independent QA. Branch `v1/04-qa`.
Artifact tested: 136,742,912 bytes, SHA-256
`93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0`, product version
`1.0.0+c81f81a4`.

## Verdict

**Not ready for a public beta.** The published artifact cannot open any prepared workspace (P0), and
two P1 defects remain open. Both classes block a public beta by the agreed rule.

The code behind the artifact is in much better shape than the artifact proves. The ROM-free gate is
119 of 119, the data-bound gate runs 4 of 12 suites with 8 deferred, the launcher suite passes 20 of
20 checks, and every export kind was read back by another program. None of that closes a P0 that a
first-time user meets at the first start.

## What the beta would ship with, if the P0 and the P1s were fixed

| Area | Evidence | State |
|------|----------|-------|
| ROM-free gate | 119 suites, 119 pass, 0 fail, 4 skip reports | pass |
| Data-bound gate | 12 suites: 4 pass, 8 deferred, 0 fail | pass on what ran |
| Launcher behaviour | `Test-DqixSingleFileLaunch.ps1`: 20 checks, 0 failed, 7.4 s | pass |
| glTF export | 3 nodes, 2 meshes, 1 skin, 20 vertices, 2 materials, 2 of 2 textured; parses as glTF 2.0 | pass |
| PNG export | 32x32 and 32x16 sRGB, decoded by ImageMagick | pass |
| WAV export | 983,084 bytes, `pcm_s16le 32768 Hz mono 15.00 s`, VLC exit 0 | pass |
| MP4 export | 133,143 bytes, 256x192, 15 fps, 19.00 s, VLC exit 0 | pass |
| CSV export | 79,366 rows x 14 columns read in Excel | pass |
| JSON text | glTF has no BOM; checkpoint parses in PowerShell | pass with P3 |
| First run | blocked: the artifact cannot open a workspace | blocked |
| Visual, 1280x720 and 1920x1080 | both clean, status `9416 / 9416 unique PNGs` | pass (folder build) |
| Visual, 125 and 150 percent | `-ScaleProbe` on `v1/04-shell` @ `e8d56d5`: 45 lines, 0 findings | supporting only, not the artifact |
| Visual, 2560x1440 | the screen is 1920x1080; the window was clamped to 1940x1100 | blocked |
| Blender import | no Blender on this machine; download refused | blocked, owner batch |
| Public testing pack | read as a tester; two wrong instructions fixed | pass |

## Rows that block a public beta

| ID | Severity | Row | Evidence |
|----|----------|-----|----------|
| QA-03 | **P0** | The artifact refuses every prepared workspace because the launcher puts its runtime inside the workspace and the guard rejects it. | Refused twice; screenshot `v1-acceptance\evidence\1280x720.png`; same workspace opens with the folder build. |
| F-03 | **P1** | An unreadable `prepared-workspace.json` or checkpoint throws `UnauthorizedAccessException`, exit 127, with no plain refusal. | Two files, two runs. |
| QA-23 / F-05 | **P1** | An export into a folder that cannot be written, or that already holds files, throws an unhandled exception with a stack trace, exit 127. | `-Gltf -Out <denied folder>`; second export into a used folder. |

These three stay open until a new artifact shows them gone. No row is closed on the strength of a
source change alone.

## Known issues a tester could accept in a beta

| ID | Severity | Issue | Why a tester can live with it |
|----|----------|-------|-------------------------------|
| F-01 | P2 | A workspace on the Desktop cannot receive the launcher payload. | Use a folder outside the Desktop; the app says so. |
| F-02 | P2 | A workspace with an inherited access rule for another local group is refused as not private. | A workspace made by the tool itself does not carry that rule. |
| F-06 | P2 | After preparation the window asks the user to restart. | The pack says what to do; the wait is paid once. |
| F-04 | P3 | `checkpoint\viewer-checkpoint.json` starts with a UTF-8 BOM; `System.Text.Json` rejects it, PowerShell accepts it. | The file is app-internal and the app reads it. |
| F-07 | P2 | A model with damaged bytes stops `-Gltf` with an unhandled `InvalidDataException` and exit 127; no partial export is written. | The sentence names the fault, and a ROM from a normal dump does not carry it. It should be one plain sentence, so fix it with the P1 exception work. |

## Limits of this statement

- Every artifact-dependent row is **blocked, not passed**: fresh-user flow (4 rows), artifact
  exports, artifact visuals, and both P1 re-tests.
- The 125 and 150 percent numbers come from a build of `v1/04-shell`, not from the artifact.
  The 2560x1440 size was clamped by the screen, and 125/150 percent captures need a sign-out.
- The Blender import is in the owner's single test batch.
- `-ExportChecks` is broken (silent, no output, no temp folder in three runs); it is reported to
  Agent 3 and is not used as evidence.
- The self-test reports `A wait of 120000 ms ended before its condition arrived.` That is the map
  picker's two-minute limit, not a proven hang.
- **The self-test is unexplained.** Five runs after the 02:23 run printed nothing and wrote no
  `SELFTEST.txt`, on two workspaces, with and without another instance. The bisect did not answer:
  a build at `b29cadf` (before `711abf6` added `AutoFlush = true`) answers
  `SELFTEST FAIL: no prepared workspace`, exit 2, on both workspaces, because it does not know this
  workspace layout. A build of the shell head with and without `AutoFlush = false` also refused the
  same way, and the integration tree at `437244b` has no `AutoFlush` line at all while its build is
  the silent one, so that line is excluded. Nobody should read this row as passed.
- One viewer from 2026-12-11 14:37 is still open on the owner's desktop: process 20916, elevated,
  waiting on a `Browse For Folder` dialog, with no readable command line. A normal stop is denied and
  the elevation request timed out, so a clean self-test run is still owed.
- The launch suite passes 20 checks, not the 22 the matrix row first expected; the suite contains 20.

## Counts

26 rows: **10 pass, 6 fail, 6 blocked, 2 deferred, 2 partial**. P0 open: 1. P1 open: 2. P2 open: 2
(F-01, F-06, plus F-07), P3 open: 1.

`v1/04-qa` head at the time of writing is recorded in the commit that adds this file.
