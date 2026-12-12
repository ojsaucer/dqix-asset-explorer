# Release readiness statement: DQIX Asset Explorer 1.0.0

Date: 2026-12-12. Author: Agent 4, independent QA and release acceptance. Branch `v1/04-qa`.
This statement follows the Master Directive of 04:54, "Release Stabilization, Functional Closure &
Public Beta".

## Artifact identity for this statement

| Item | Value |
|------|-------|
| Product version | `1.0.0+c81f81a4` |
| Size | 136,742,912 bytes |
| SHA-256 | `93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0` |
| Source commit | `d170b84` (integration branch at the time the file was published) |
| Build environment | Windows 10/11 x64, .NET single-file publish, made by Agent 1 |
| Test environment | Windows, 1920x1080 at 100 percent scaling, 4 testers' machine (owner's machine), 6.4 GB free |
| Workspace | `%LOCALAPPDATA%\v1-acceptance\ws-clean`, build `a5bbe96f69256d97/b-251d452f2153` |

**Rule:** never mix evidence from two executables in one acceptance result. A row that came from a
folder build says `(folder build)` in the matrix, in this statement, and in the evidence index. A
folder build does not prove the artifact.

## Verdict

One-page sign-off sheet: `BETA-SIGN-OFF.md` (gate RED, 2 of 9, 2026-12-12).

**Not ready for a public beta.** The gate is red: 2 of 9 conditions pass. The packaged artifact does
not open a prepared workspace (P0), one P1 defect group remains open (F-08, with F-03 and F-05b), no
executable is verified, and the artifact's exports are not proven. The fresh-user run, offline use
and QA approval are blocked.

## Beta gate (directive conditions)

| Condition | State | Evidence |
|-----------|-------|----------|
| No known P0 | **fail** | P0: the packaged exe rejects the workspace its own launcher prepared inside it (QA-03). The guard fix is in source at `1a40b28`, and the next start then fails on the exception mode (**F-09**, P0) |
| No known P1 | **fail** | F-03 unreadable workspace metadata; F-05 read-only or used export destination. On folder build `292fc04e…` (source `437244b`) the read-only half is fixed and the crash is gone; the artifact still has both. |
| Fresh-user workflow end to end | **blocked** | First start cannot open a workspace; the rest of the path is proven (QA-20, QA-25, exports) |
| One verified executable | **fail** | The newest file is `93bd5d8a…` and it carries the P0; no fix has landed |
| Offline use | **partial** | Frames, decoders and exports run from the file and the workspace; no network call was seen in the measured paths. Not proven with the network cable out |
| Workspace confinement | **pass** | The guard refuses a workspace that holds the app's program folder; the P0 is the opposite fault, a guard that is too strict for the launcher layout |
| Working previews and exports | **pass (folder build)** | Texture, map, audio and all-files pages drew; glTF, PNG, WAV, MP4 and CSV were read back by other programs. Not yet proven on the artifact |
| Documented limits | **pass** | Public pack and this statement |
| QA approval | **not given** | Not given while a P0 and two P1s are open |
| Owner publication decision | pending | Owner's call after QA approval |

## How a start is proved

**A start path that opens no window is not the start path a user takes.** Both headless modes were
green while the real start failed: `-SelfTest` skipped the workspace guard (QA-03), and `-SelfCheck`
returns before the normal start sets its exception mode (F-09). So every guard or startup fix needs
one test through the real window. That test is `tests\qa\Compare-DqixStartPaths.ps1`: it starts the
normal path on a private desktop, prints the dialog text word for word, and runs `-SelfTest` on the
same workspace. A green `-SelfCheck` or `-SelfTest` is not that test.

## What a beta would ship with, and on which build

| Area | Evidence | Build | Delivered on the artifact? |
|------|----------|-------|----------------------------|
| ROM-free gate | 119 suites, 4 skip reports, `exit=0` (`public-gate-2026-12-12.txt`) | source tree | n/a |
| Data-bound gate | 12 suites: 4 passed, 8 deferred, 0 failed (`data-bound-gate-2026-12-12.txt`) | source tree | n/a |
| Launcher behaviour | 20 checks, 0 failed (`launch-suite-2026-12-12.txt`) | **artifact** | yes |
| glTF export | 3 nodes, 2 meshes, 20 vertices, 2 materials, 2 of 2 textured; hash `fb928a42…` | folder build | **no** |
| PNG export | 32x32 and 32x16 sRGB, decoded by ImageMagick | folder build | **no** |
| WAV export | 983,084 bytes, `pcm_s16le 32768 Hz mono 15.00 s` | folder build | **no** |
| MP4 export | 133,143 bytes, 256x192, 15 fps, 19.00 s | folder build | **no** |
| CSV export | `EXCEL rows=79366 cols=14` | folder build | **no** |
| JSON text | glTF has no BOM; checkpoint has a BOM (P3) | folder build | **no** |
| First run and reuse | blocked by the P0 | — | **no** |
| Visual 1280x720, 1920x1080 | pictures show `9416 / 9416 unique PNGs`, no clipping | folder build | **no** |
| Visual 125/150 percent | 45 page lines, 0 findings on `v1/04-shell` @ `e8d56d5` | shell build | **no** |
| Visual 2560x1440 | window clamped to 1940x1100 by a 1920x1080 screen | — | **no** |
| Blender import | not tested: no Blender on this machine | — | **no** |
| Public testing pack | read as a tester, two wrong instructions fixed | — | yes (document) |
| Synthetic dataset (QA-05) | 14 of 16 checks; 5 files, 2,868 bytes; real decode, glTF/PNG/OBJ/text and package paths | folder build `292fc04e…` | **no** (needs the artifact run) |

## Rows that block a public beta

| ID | Severity | Row |
|----|----------|-----|
| QA-03 | **P0** | The artifact refuses every prepared workspace because the launcher puts its runtime inside the workspace and the guard rejects it. |
| F-03 | **P1** | An unreadable `prepared-workspace.json` or checkpoint throws `UnauthorizedAccessException`, exit 127. |
| QA-23 / F-05 | **P1** | An export into a folder that cannot be written, or that already holds files, throws an unhandled exception with a stack trace, exit 127. On `437244b` the read-only case is fixed; the used folder gives the wrong sentence (F-08). |
| F-09 | **P0** | At source head `d8624d7` the viewer opens, then `Thread exception mode cannot be changed once any Controls are created on the thread.` blocks the start. No artifact has the guard fix; the next one must also carry this fix. |

## Known issues a tester could accept

| ID | Severity | Issue |
|----|----------|-------|
| F-01 | P2 | A workspace on the Desktop cannot receive the launcher payload. |
| F-02 | P2 | A workspace with an inherited access rule for another group is refused as not private; a plain copy needs the cache ACL set. |
| F-06 | P2 | After preparation the window says to restart. |
| F-07 | P2 | A model with damaged bytes stops the export with a stack trace; no partial export is written. On build `292fc04e…` it exits 2 with one sentence, but the sentence names a workspace, not the damaged file (see F-08). |
| F-08 | P1 | Four of five refusals name the wrong action or reason, or no path: read-only destination (correct), used folder, damaged model, unreadable pointer, non-private cache. Rule and the five sentences: `REFUSAL_RULE.md`. |
| F-04 | P3 | `checkpoint\viewer-checkpoint.json` starts with a UTF-8 BOM; `System.Text.Json` rejects it, PowerShell accepts it. |

## Limits of this statement

- Every artifact-dependent row is **blocked, not passed**.
- The scaling numbers come from a shell build, not the artifact.
- The self-test **stops with no diagnostics**: seven runs printed nothing and wrote no
  `SELFTEST.txt`. A build at `b29cadf` refuses the workspace (`no prepared workspace`, exit 2), and
  the integration tree has no `AutoFlush` line while its build is silent, so that line is excluded.
  This is a fault (D-6), not an unknown: a run that dies without a line cannot be told from a
  deadlock. Needs from Agent 1: one flushed line before each wait, the wait's condition and budget,
  and the elapsed time on timeout. This row is not passed.
- `-ExportChecks` is not evidence: on the newest build it prints five lines, then nothing for 15
  minutes (`Resolved rows: 268, map rows: 268`, no save folder, killed at the 900 s budget). Reported
  to Agent 3.
- One screen size was clamped by the monitor; Blender import is in the owner's test batch.
- The machine had 0 bytes free at one point, which stopped a gate run; with space cleared the gates
  pass. A fresh preparation needs about 10 GB; 43 GB is free now, but no new artifact exists.
- The fresh-user run is ready but **not passing**: `Run-DqixFreshUser.ps1` gives 2 pass, 0 fail and
  7 blocked on both folder builds, because the first window (`DQIX Asset Explorer - prepare a
  workspace`) needs a click. Needs from Agent 1: `-RomPath` skips the picker and prepares in the
  window, and one switch per user step (open model, open texture, play sound, export all).
- The synthetic dataset proves decode and export paths only. It holds no game asset, no map, no
  sequence, no movie and no window, so it cannot support QA-03, QA-10 to QA-13, QA-32, QA-40 or any
  artifact row.

## Counts

26 real-input rows: **10 pass, 6 fail, 6 blocked, 2 deferred, 2 partial**. Synthetic rows: **3 pass,
1 fail** (SYN-1 to SYN-4). P0 open: 2 (QA-03 in the artifact; F-09 at source head `d8624d7`).
P1 open: 3 (F-03, F-05, F-08). On the newest folder build the read-only half of F-05 is fixed and
F-03 no longer crashes; the remaining fault is the wording (F-08). P2 open: F-01, F-02, F-06, F-07.
Receipts: `C:\Users\johnn\Desktop\v1-acceptance\evidence`, indexed in `EVIDENCE_INDEX.md`.
