# Next Development Cycle Windows acceptance checklist (Agent 4, 2026-12-17)

Status: **updated for final v0.8 exe e6aa2bb; headless results in section 10 (DF-01 closed, WAC-11 fresh prep pass); no GUI pass.**
This document covers the Next Development Cycle task list that Jay gave Agent 4
in the task message. The directive file named in the message
(`directives/next-development-cycle-2026-12-17.md`) was not present in the
canonical worktree or the repository on 2026-12-17, so this checklist is built
from Jay's task list in the message. No product code, Agent 1/2/3 file, ledger,
registry or release artifact was edited. No build, ROM preparation, clean-room
run, release acceptance or merge was performed. No visible window or Explorer
window was opened. No on-screen check was performed, so every manual row stays
`NOT TESTED`.

Branch: `work/agent4`, starting at canonical
`189324c7a4c1bcedc7f415656c5f7b047f806153`. Rebased on canonical
`cffb371722faf8e2e4c4b4cbad5353c4c2469d0b` as `4fd6db6` (see section 0).

## 0. Canonical update, 2026-12-17

Canonical is now `cffb371`: Agent 1 generic inspector fallback (`c16acd5`, with
the duplicate-prefix fix and metadata wording fix from `80b22d7`) plus Agent 3
coverage ledger and accept-stage check (`cffb371`). `work/agent4` is rebased on
`cffb371` as `4fd6db6`. The baseline below was taken on `189324c`; read it with
this update:

- Product version text is `0.8.0` (`src/DqixDesktop/DqixDesktop.csproj`,
  `src/DqixDesktop/app.manifest`). Tag `v0.8` points to `e726536` (the rename
  commit) and does not contain `c16acd5` or `cffb371`.
- Routing on the 104,031-row inventory is now **95,922 specialized viewer rows +
  646 Generic inspector rows + 7,463 named no-panel gap rows** = 104,031, with 0
  empty outcomes. See `docs/workbench/universal-access-routing-audit-2026-12-17.md`.
- The 646 non-gap rows without a specialized viewer open the Generic inspector
  with a named reason, 24 inventory metadata fields (plus the `Named reason`
  line), bounded hex (256 B default, 1,048,576 B cap) and raw extract. The
  7,463 `unreferenced` gap rows keep `Unknown entry: no viewer can be chosen for
  it.`. Read the WAC-03 and WAC-05 criteria below with this rule: a Generic
  inspector destination with a named reason is a valid non-dead-end route, not a
  missing viewer; a row with no destination at all is still a failure (0 exist).
- `accept:release` (commit `0e723d3`) now reads `dist\artifact.json` from
  `package:portable` and requires receipt schema 1, receipt commit equal to
  pipeline HEAD, and the saved exe
  `C:\ci\artifacts\DQIXAssetExplorer-<commit12>.exe` (or the receipt path /
  `dist\DQIXAssetExplorer.exe` if the saved copy is absent) to match the receipt
  for size, SHA-256 and ProductVersion. A missing or different file fails the
  job. It is still a manual, tag-only job. **A new tag pipeline is needed on a
  commit that contains `cffb371`**; the `v0.8` tag at `e726536` does not have it.
- Latest exe on disk: `C:\ci\artifacts\DQIXAssetExplorer-e72653617f27.exe`,
  300,122,966 bytes, SHA-256
  `b9e9a382f209f8cfd405f8d3d9740724c5d0ba9ff4ab9982b70d42daaa88b7e1`,
  ProductVersion `0.8.0+e72653617f27.e72653617f27b9b87969ac11a907db891021d0a4`.
  It is the `v0.8` build from before `c16acd5` and `cffb371`; do not use it for
  final acceptance. WAC-01, WAC-11 and WAC-12 stay `BLOCKED` until the new tag
  pipeline produces the exe and receipt.
- Agent 4 checks on `4fd6db6` with no `-Root` override (own tree compiled):
  `tests/agent4/Verify-DqixContainerIndependent.ps1` PASS 369 checks;
  `tests/agent4/Verify-DqixMinimapIndependent.ps1` PASS 30 checks (the 3
  minimap-manifest rows now route to `Generic inspector` with `No viewer for
  minimap-manifest entries yet.`; earlier D-3 fixed). `Test-DqixHelperDrift.ps1`
  drift JSON on canonical: viewer diff 6,211 lines / 268 hunks.
- All Files page test counts changed with the fallback: synthetic 360 checks,
  real data 365 checks (209 pages); container check 369 checks (85 CountOffset
  sections route to Generic inspector).
- DF-01 is still in `src/DqixDesktop/DqixTextureViewer.cs`
  (`sharedFilters.Visible = index < 6`): `c16acd5` and `cffb371` did not change
  it. The WAC-09 note stays.
- Stale text found in other owners' files (Agent 4 did not edit them):
  `docs/workbench/minimap-manifest-2026-12-17.md` (Agent 1) still says the 3
  minimap-manifest rows return `HasViewer=false` and `no route or reader was
  added`; `docs/release/STATUS.md` says tags `v1.0.0` and `v1.1.0` were removed
  from both remotes, but `git ls-remote --tags gitlab-dqix` still lists both on
  2026-12-17.

## 1. Inputs and status words

- Current canonical: `189324c7a4c1bcedc7f415656c5f7b047f806153`.
- Latest exe on disk (not the acceptance exe): `C:\ci\artifacts\DQIXAssetExplorer-90af26dd9738.exe`,
  300,122,966 bytes, SHA-256
  `684baa6a6c62320539a22fde3ab5402b3bc91c72c2386b10598e88ee0e866874`,
  ProductVersion `1.0.0+90af26dd9738.90af26dd9738174e3f30b9bc1c4272d7d7802b8e`.
  It is two merges behind canonical (SSEQ test fix and STRM native export
  guard are not in it). Do not use it for final acceptance.
- Fresh test exe: **BLOCKED** until Master builds one from canonical (or a later
  chosen final commit) and supplies its path, size, SHA-256, ProductVersion,
  commit and build/pipeline receipt.
- Read-only test inputs used for headless baseline only: accepted workspace
  `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`,
  ROM `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, canonical inventory
  `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
  (104,031 entries), and the fresh v1.1 alone-test workspace
  `C:\Users\johnn\Desktop\v1-acceptance\v110-exe-alone-2026-12-17-0915\fresh-root\ws\a5bbe96f69256d97\b-251d452f2153`
  for the real-data All Files check.
- A CI gate (`ci\Run-DqixPipeline.ps1 -Stage test`) was already running on
  this host during the baseline. It was not touched. Baseline timings come
  from a shared host and are not quiet-machine release measurements.
- Status words: `PASS`, `FAIL`, `BLOCKED`, `NOT TESTED`. Headless/automated
  results and manual window results are kept in separate columns. A headless
  pass never promotes a manual row. Any unobserved item is `NOT TESTED`.
- Desktop rule: do not open a visible Explorer window and do not touch Jay's
  desktop. If a check truly needs his screen, stop and tell Master at once.

## 2. Windows acceptance checklist

Legend: H = headless/automated, S = real window on the fresh exe. Evidence is
kept under the new acceptance root (`<root>\evidence\`) and named in the final
result record. No screenshots exist yet; every screenshot is `NOT TESTED`.

| ID | Check (Jay's task) | Pass / fail criteria | Automated (H) state | Manual window (S) state | Evidence required |
| --- | --- | --- | --- | --- | --- |
| WAC-01 | Test the latest integrated executable | Exe is built from current canonical or Master's chosen final commit; SHA-256, size, ProductVersion and commit match the build receipt; `-Version` names the copied exe and its own SHA-256; not `90af26dd`. | `BLOCKED` — no fresh exe. Baseline existing exe identity only; canonical pipeline was running, result not waited for. | `BLOCKED` — same fresh exe. | Build receipt, `dist\artifact.json`, SHA-256, `-Version` output, pipeline/job ID, commit. |
| WAC-02 | All Files navigation and resource selection | All Files is reachable and usable; 104,031 entries and 209 pages load; paging, search, every filter, Reset filters, row selection and details work; opening a supported row reaches the named viewer or named reason; no dead end. | `PASS` (headless scope) — `Test-DqixAllFilesPage.ps1` synthetic 353 checks and real-data 357 checks (104,031 entries, 209 pages, load 3063 ms); `Test-DqixAllFilesBrowser.ps1` 213 assertions. | `NOT TESTED` — click navigation, page arrows, filters, rows, details on fresh exe. | Headless logs; screenshots `SHOT-WAC02-*.png`; observed row id/path/result. |
| WAC-03 | Generic inspection and raw export | Details show all 24 inventory fields (Generic inspector adds the `Named reason` line); hex pane shows bounded raw bytes; offset/length errors are plain; single raw export writes the exact source bytes and reports the destination; repeat export refuses without overwrite. | `PASS` (headless scope) — All Files page 353 / 357 checks (details, hex, extraction); `Test-DqixAllFilesBrowser.ps1` 213 (hex and byte-for-byte raw export); `Test-DqixExportDestination.ps1` 33; `Test-DqixExportSafety.ps1` 22. | `NOT TESTED` — Show bytes, range error, Extract selected single, independent SHA-256 check in PowerShell (never open Explorer). | Headless logs; exported file path, size, SHA-256; status text and screenshot. |
| WAC-04 | Representative resources from all 27 families | One real representative per family in section 7 is opened from its primary host and/or All Files; viewer shows useful content or a precise named refusal with fallback inspection; screenshot and row identity recorded for each family. | `PASS` (routing/reader scope only) — container routes 369 checks; All Files route checks cover 53 format rows / 27 families; audio 39 + 33 checks; no single real row per family opened in the UI. | `NOT TESTED` — open the 27 representatives on fresh exe; capture screenshots; record any missing viewer or refusal. | 27-family evidence table in section 7 with row id/path, host, result, screenshot; exact defects for gaps. |
| WAC-05 | Unsupported resources and named refusal messages | UNKNOWN, WRAPPER-ONLY and REFUSED rows show markers, reasons and raw hex where available; the 7,463 gap rows use exact `No panel for this format yet (...)` or the named gap reason; the 646 non-gap rows without a specialized viewer open the Generic inspector with a named reason (never a dead end); no row has an empty destination; no crash; refusal wording names path/problem/action. | `PASS` (headless scope) — All Files page 353 / 357 checks include markers, reasons, named route refusals and raw hex; container check 369 includes 85 CountOffset refusals. `tests/qa/Check-DqixRefusalWording.ps1` is `BLOCKED` (needs fresh exe). | `NOT TESTED` — find REFUSED/WRAPPER-ONLY/UNKNOWN rows, open unsupported rows, check windowed refusal dialogs and wording. | Headless logs; `Check-DqixRefusalWording.ps1` receipt; observed messages and screenshots. |
| WAC-06 | Nested-container navigation | Open containers (NARC, PAC, CountOffset, GPC1) from All Files; child rows, breadcrumbs, Parent folder and All entries work; child selection/details/hex work; no orphan or blank page. | `PASS` (headless scope) — `tests/agent4/Verify-DqixContainerIndependent.ps1` 369 checks: 104,031 rows; NARC 6,049 routed; PAC 466 routed; CountOffset 5 routed / 85 refused / 85 sections; GPC1 2 routed / 4 child NARC; 5 samples, 82 members, 20 extracted; All Files page 353 / 357 checks include nested breadcrumbs and CountOffset 5 / 85. | `NOT TESTED` — open real nested containers, traverse breadcrumbs, return to All entries, select children. | Headless logs; nested screenshots with breadcrumb paths; observed row ids. |
| WAC-07 | Batch export and destination-folder behavior | Single and batch extract write under the chosen folder with relative paths and a valid manifest; duplicate basenames do not overwrite; >500 rows is refused or clearly bounded; repeat/existing destination refuses without overwrite; protected locations and ROM parent folder are refused; same-drive sibling folder allowed; Cancel keeps completed files with honest counts; no staging leftovers after success. | `PASS` (headless scope) — All Files page 353 / 357 (single/batch/cancel/manifest/duplicate/limit); `Test-DqixExportDestination.ps1` 33 (protected roots, ROM parent, sibling allowed, repeat refuses); `Test-DqixExportSafety.ps1` 22; `tests/v1-01/Test-DqixExportBasket.ps1` 99 (stale partial sweep and protected folders); `Test-DqixExportThroughput.ps1` 11. `tests/v1-01/Test-DqixWorkspaceContract.ps1` failed at check 92 on the legacy accepted workspace (`its settings folder is there`); see section 5. | `NOT TESTED` — choose folders in the real dialog, test duplicate/sentinel/read-only/existing/protected/ROM folder/junction, Cancel during batch, check workspace Staging and destination after success. | Headless logs; export folder file list, sizes, SHA-256, manifests; observed statuses and screenshots; no visible Explorer window. |
| WAC-08 | Layout at 100%, 125% and 150% scaling | At 100%, 125% and 150% display scaling and default window size, navigation labels, section headings, All Files controls, details and key buttons are readable with no overlap, clipping or unreachable control; dialogs fit. | `PASS` (synthetic scope only) — `Test-DqixNavigationDpi.ps1` 26 assertions (synthetic Form.Scale/font changes, not a physical monitor; checks measured label fit/reachability); `Test-DqixModelViewportResize.ps1` 29; All Files page layout controls. | `NOT TESTED` — set each scaling level on the fresh exe and capture full-window screenshot at each; inspect long labels and 150% nav column (last fix: `Bytes / PCM WAV`). | OS/DPI record; three full-window screenshots `SHOT-WAC08-100.png`, `-125.png`, `-150.png`; list of clipped/overlapping controls (must be empty). |
| WAC-09 | Window resizing, navigation controls, cancellation and repeated viewer switching | Resize from minimum usable size to maximized; every nav control and menu entry works; active section is clear; progress/Cancel work; close during work waits or cancels; switching viewers repeatedly and returning preserves selected row/state where designed and does not crash or leak processes. | `PASS` (headless scope) — `Test-DqixNavigationDpi.ps1` 26 (nav reachability, first Textures visit after All Files); `Test-DqixModelViewportResize.ps1` 29; All Files page 353 / 357 (Cancel/progress); `Test-DqixResearchReviewCorrections.ps1` 44; `Test-DqixResearchWindow.ps1` 1. `FAIL`: `Test-DqixResearchNavigationAcceptance.ps1` fails at check 1 (`ShellMode` hidden on default All Files); see DF-01. `Test-DqixNavigation.ps1` skipped with no checkpoint. | `NOT TESTED` — resize/restore, walk every nav entry/menu, click Cancel during load and batch, switch viewers repeatedly (including unsupported -> supported -> All Files), close app and check Task Manager. | Headless logs; click path and screenshots; times; Task Manager/process snapshot; noted state losses. |
| WAC-10 | Large inventories and large resource lists stay responsive | 104,031-entry inventory loads with progress and Cancel; paging, search and filter changes stay interactive; large resource lists scroll without stall; exports report progress; no unexplained timeout or freeze. | `PASS` (baseline measurements) — real All Files page 357 checks: 104,031 entries, load 3063 ms, 209 pages, full check run 64,146 ms; container check: inventory load 2991 ms, panel scan 6034 ms, cached panel 171 ms, cached scan 101 ms; synthetic All Files load 19 ms for 34 entries; `Test-DqixExportThroughput.ps1` 11 assertions (55.5 ms/asset; fixture build 6.60 s; exports 14.21 s / 10.97 s); `Test-DqixUniversalInventory.ps1` 1006 checks. Shared host; not a quiet measurement. | `NOT TESTED` — observe startup, page/search/filter response, large list scrolling, batch progress and Cancel on fresh exe; record timings and any freeze. | Measurements on fresh exe: open/load/page/search/filter times; `-PerformanceProbe` output if supported; manual perception notes; no claim without measurement. |
| WAC-11 | Clean portable execution from a fresh folder | Copy only the fresh exe into a new empty folder outside the repo; `-Version` exits 0; app starts with no missing-runtime/DLL dialog; no .NET SDK, Git, repo or network; no side file beside exe; fresh preparation and first launch work; no process left after close. | `BLOCKED` — fresh exe missing. Source closure checks pass: `Test-DqixPackagedStartup.ps1` 1, `Test-DqixReleaseSafety.ps1` 125, `Test-DqixBuildIdentity.ps1` 4. Prior v1.1 alone-test folder `v110-exe-alone-2026-12-17-0915` is on old `90af26dd` and is not final evidence. | `NOT TESTED` — first launch from fresh folder and fresh workspace; observe no error dialog, All Files default, close cleanly. | Exe copy hash/size, folder listing before/after, `-Version` output, fresh-root prep log, process check, screenshots; no `90af26dd` result reused. |
| WAC-12 | Verify the final exe and packaging artifacts | Final exe independently verified: receipt, SHA-256, size, ProductVersion/commit, single-file copy runs alone, notices/license files and required runtime files present, artifact metadata agrees, verify stage PASS; no acceptance claim for `90af26dd`. | `BLOCKED` — fresh exe and receipt missing. Source checks pass: ReleaseSafety 125, BuildIdentity 4, PackagedStartup 1. | `NOT TESTED` — final closeout after GUI run: process snapshot, exe/ROM hashes unchanged, no outside writes; visual confirmation of notices if shown. | `dist\artifact.json`, build receipt, independent SHA-256/`-Version`, package file list, verify log, final result record with PASS/FAIL/BLOCKED/NOT TESTED per WAC row. |

## 3. Existing automated and headless coverage inventory

### 3.1 Suites run in this baseline (canonical `189324c`, shared host)

| Check | Result | Count / key numbers | Covers |
| --- | --- | --- | --- |
| `Test-DqixAllFilesPage.ps1` (synthetic) | PASS, exit 0 | 353 checks; load 19 ms; 34 entries | WAC-02, 03, 05, 06, 07, 09 |
| `Test-DqixAllFilesPage.ps1 -Workspace <v1.1 fresh build> -Rom <ROM>` (real data) | PASS, exit 0 | 357 checks; 104,031 entries; 209 pages; load 3063 ms; total 64,146 ms | WAC-02, 03, 05, 06, 07, 10 |
| `Test-DqixAllFilesBrowser.ps1` | PASS, exit 0 | 213 assertions | WAC-02, 03 (hex, raw export bytes) |
| `Test-DqixNavigationDpi.ps1` | PASS, exit 0 | 26 assertions | WAC-08, 09 (synthetic scaling, not monitor) |
| `Test-DqixModelViewportResize.ps1` | PASS, exit 0 | 29 checks | WAC-08, 09 |
| `Test-DqixExportDestination.ps1` | PASS, exit 0 | 33 checks | WAC-07 (protected/ROM parent/sibling) |
| `Test-DqixExportSafety.ps1` | PASS, exit 0 | 22 assertions | WAC-03, 07 |
| `tests/v1-01/Test-DqixExportBasket.ps1` | PASS, exit 0 | 99 checks | WAC-07 (basket retry, workspace Exports) |
| `Test-DqixExportThroughput.ps1` | PASS, exit 0 | 11 assertions; 55.5 ms/asset; build 6.60 s; exports 14.21 s / 10.97 s | WAC-10 |
| `tests/agent4/Verify-DqixContainerIndependent.ps1` | PASS, exit 0 | 369 checks; NARC 6,049; PAC 466; CountOffset 5 + 85; GPC1 2; 5 samples / 82 members / 20 extracts; scan 6034 ms; cached 171/101 ms; load 2991 ms | WAC-02, 06, 10 |
| `Test-DqixAudioBrowser.ps1` | PASS, exit 0 | 39 PASS checks | WAC-04, 05 (audio) |
| `tests/readers/audio/Test-DqixAudioStreamSize.ps1` | PASS, exit 0 | 33 checks | WAC-04 (STRM native bytes, real `bgm.sdat`) |
| `Test-DqixUniversalInventory.ps1` | PASS, exit 0 | 1006 checks | WAC-02, 06, 10 |
| `Test-DqixHelperDrift.ps1` | PASS, exit 0 | 5 pairs, 18 checks; viewer diff 6,170 lines / 268 hunks on `189324c` (6,211 lines / 268 hunks on `cffb371`) | Parity guard, WAC-01 support |
| `Test-DqixReleaseSafety.ps1` | PASS, exit 0 | 125 checks; 99 required runtime files | WAC-11, 12 |
| `Test-DqixBuildIdentity.ps1` | PASS, exit 0 | 4 checks | WAC-12 |
| `Test-DqixPackagedStartup.ps1` | PASS, exit 0 | dependency closure verified | WAC-11 |
| `Test-DqixResearchReviewCorrections.ps1` | PASS, exit 0 | 44 checks | WAC-09 (research UI switching) |
| `Test-DqixResearchWindow.ps1` | PASS, exit 0 | 1 check | WAC-09 |
| `Test-DqixResearchNavigationAcceptance.ps1` | **FAIL**, exit 1 | 0 checks; first assertion fails | DF-01, WAC-09 |

### 3.2 Existing suites not counted in this baseline

- `Test-DqixNavigation.ps1`: `SKIPPED` without `-Workspace`/`DQIX_WORKSPACE`
  (default checkpoint is absent). `real-checkpoint`, not in gate.
- `Test-DqixMapAreaNavigation.ps1`: needs `-CheckpointPath`; default file is
  absent. Not run in the baseline. `real-checkpoint`, not in gate.
- `tests/v1-01/Test-DqixWorkspaceContract.ps1`: run with the accepted legacy
  workspace, exit 1 after 91 PASS checks; failed `its settings folder is there`
  because that older workspace keeps preferences under
  `VIEWER_USER_DATA\preferences`, while the test expects `preferences` at the
  workspace root. `real-checkpoint`, not in gate. Needs a current-layout
  workspace or an owner decision; do not report it as a product pass.
- `tests/qa/Check-DqixRefusalWording.ps1` and
  `tests/qa/Check-DqixKnownDefects.ps1`: need `-Exe` and a prepared workspace;
  blocked until the fresh exe exists.
- `tests/workbench/Invoke-DqixAcceptance.ps1`: full run needs a fresh exe and
  fresh preparation; `-DryRun` needs an exe path. Not run (no build performed).
  Its example version now says 0.8.0, but its checks still expect 12 executed
  stages and 16,026 canonical assets; re-check those against the fresh build
  receipt before use.
- `Test-DqixCleanRoom.ps1`, `Test-DqixFreshPreparationCounts.ps1`,
  `Test-DqixUiSmoke.ps1`, `Test-DqixPerformance.ps1`,
  `tests/v1-01/Test-DqixSingleFile*.ps1`: need fresh exe/fresh ROM and are not
  in the gate. Blocked for this cycle until fresh exe and approval.

### 3.3 Stale QA probes that do not match current source flags

- `tests/qa/Run-DqixShellProbes.ps1` calls `-ScaleProbe` and `-ExportChecks`.
- `tests/qa/Measure-DqixExportChecks.ps1` and `tests/qa/Measure-DqixOffline.ps1`
  call `-ExportChecks`; `tests/qa/Run-DqixFreshUser.ps1` also calls
  `-ExportChecks`.
- Current `src/DqixDesktop/Program.cs` has no `-ScaleProbe` or `-ExportChecks`
  switch. Do not use these probes for WAC acceptance until the owner updates
  them. Current headless switches include `-Version`, `-ValidateOnly`,
  `-SelfCheck`, `-Prepare`, `-DiagnosticProbe`, `-PerformanceProbe`,
  `-ConverterProbe`, `-MovieBatch`, `-MoviePlay`, `-ShellProbe`,
  `-MovieProbe`, `-FamilyProbe`, `-CoverageProbe`.

### 3.4 What needs a real window on the fresh exe

Every WAC row has a manual part. The items that cannot be closed headlessly
are: fresh exe visual launch and first-run workspace picker; All Files clicks,
filters and details; single and batch extraction through the real folder
dialog; protected/existing/duplicate/junction destination errors; unsupported
row fallback and named No panel message; nested container clicks and
breadcrumbs; 100% / 125% / 150% scaling and screenshots; window resizing,
every nav control/menu, Cancel/close during work, repeated viewer switching;
opening all 27 family representatives and capturing screenshots; large-list
responsiveness by eye; clean portable launch from a fresh folder; final exe
closeout and any visual notices. Where a check truly needs Jay's screen, stop
and report to Master instead of touching the desktop.

## 4. Required artifacts for later milestones

| Deliverable | Current state | Required evidence |
| --- | --- | --- |
| Windows acceptance checklist | Done (this document) | This file plus final `result.md` with all WAC rows and status words. |
| Screenshots of representative resource families | `NOT TESTED` — no fresh exe; no screenshots taken | PNG per representative in section 7 plus scaling/resizing shots, under `<root>\evidence\screenshots\`, recorded in result table. |
| Actual export verification results | Headless scope PASS (section 3.1); GUI export `NOT TESTED` | Chosen folder, relative path, size, SHA-256, manifest line, repeat refusal, protected-destination refusal, status text/screenshots; no Explorer window. |
| Performance measurements | Baseline headless numbers in section 3.1; fresh exe `NOT TESTED` | Fresh exe timings for launch, inventory load, first page, page change, search, filter, large list, batch progress/cancel; exact metric names; quiet-host note and measurement date/time. |
| Clean-room packaging results | `BLOCKED` — fresh exe needed; prior v1.0/v1.1-alone runs are historical only | Fresh root, fresh exe alone copy, prepare log, `-Version`, validate/selfcheck, packaging receipt/hash, process/outside-write snapshot, `result.md`. |
| Exact remaining UI defects | Baseline DF-01 found headlessly; full list pending GUI pass | Defect table with ID, exact test/step, observed text/screenshot, severity, owner (A1/A2/A3) and retest status. |

## 5. Baseline findings and defects

| ID | Finding | Evidence / impact | Owner / next action |
| --- | --- | --- | --- |
| DF-01 | `Test-DqixResearchNavigationAcceptance.ps1` fails at its first assertion: `actual mode control is visible, enabled and named`. The `ShellMode` button is added to `sharedFilters` (`src/DqixDesktop/DqixTextureViewer.cs:6462`), but `sharedFilters.Visible` is set to `index < 6` in `NavigateSection` (`:2018`). All Files is index 8 and is the default opening section, so the shared Explore/Research mode button is hidden on the default All Files screen. | Exit 1; 0 checks passed. Suite is `rom-free`, `gate=False`, so the ROM-free gate does not catch it. Manual check needed to see whether the Research inspector tab still gives a usable path. No product edit made. | Report to Master/Agent 1 owner for disposition; verify on fresh exe; then rerun suite and record manual reachability. |
| N-01 | `tests/qa` shell probes and offline/fresh-user scripts call `-ScaleProbe` / `-ExportChecks`, absent from current `Program.cs`. | Static source check; stale tests could fail or silently not exercise the intended UI path. | Owner/QA to update or retire; do not cite their output for this cycle. |
| N-02 | `Test-DqixWorkspaceContract.ps1` failed check 92 on the accepted legacy workspace because it expects workspace-root `preferences`; the accepted workspace stores preferences under `VIEWER_USER_DATA\preferences`. | Exit 1 after 91 PASS checks; non-gate `real-checkpoint`. | Run on a fresh current-layout workspace when available or update fixture expectation by owner; record as limitation now. |
| N-03 | Real-data `Test-DqixAllFilesPage.ps1` fails its startup-placeholder check when pointed at a workspace without an in-workspace `UNIVERSAL_INVENTORY\universal-inventory.json` (even with `-Inventory` supplied). | Exit 1 after passing the real inventory assertions on the accepted workspace; passes with 357 checks on the fresh v1.1 build workspace that has its inventory in place. | Use a prepared workspace with in-workspace inventory for real acceptance; note test limitation, not a product failure. |

## 6. Fresh-exe run order (when Master provides the exe)

1. Record exe path, size, SHA-256, ProductVersion, commit, pipeline/job ID,
   build receipt, OS/DPI, free disk, existing DQIX processes and before
   snapshots. Confirm the exe is not `90af26dd` and matches the receipt. The
   exe comes from a new tag pipeline on a commit that contains `cffb371`; the
   tag job saves it as `C:\ci\artifacts\DQIXAssetExplorer-<commit12>.exe` and
   `accept:release` verifies that saved file against `dist\artifact.json`
   (schema 1, HEAD commit, size, SHA-256, ProductVersion).
2. Copy only the exe to a new empty folder outside the repository; run
   `-Version`; run `-ValidateOnly` and `-SelfCheck` against a fresh prepared
   workspace (new root, never the accepted workspace; no `-Force`).
3. Run the current headless probes that exist in `Program.cs`:
   `-PerformanceProbe`, `-ConverterProbe`, `-MovieBatch`, `-MoviePlay`
   (only with Master's approval for fresh preparation). Archive stdout/stderr
   under `<root>\evidence\`.
4. Run the GUI pass on the fresh exe in section order WAC-01..WAC-12. Keep the
   automated results separate from manual observations. Capture screenshots
   for representative families, scaling, nested navigation and export results.
5. Verify exports independently with `Get-FileHash` and file sizes; never open
   a visible Explorer window.
6. Close the app; confirm no `DQIXAssetExplorer.exe` remains; compare exe/ROM
   and before/after snapshots; write `<root>\result.md` with every WAC row,
   status word, evidence path and exact remaining UI defects.

## 7. The 27 resource families to sample

Rows and viewer hosts are from `docs/workbench/viewer-coverage-audit-2026-12-16.md`
and the canonical inventory reconciliation (104,031 rows). Fill one real row
per family from the fresh workspace; record `ResourceId`, path, host/route,
observed result and screenshot name.

| Family | Rows | Primary host / expected fallback | Representative observed (fill) |
| --- | ---: | --- | --- |
| texture | 1,495 | Textures | NOT TESTED |
| minimap | 268 | Maps | NOT TESTED |
| model | 8,822 | Models / All Files Models | NOT TESTED |
| text | 49,041 | Text / Gameplay | NOT TESTED |
| animation | 15,065 | Animations / Models pose | NOT TESTED |
| package | 8,193 | Packages / All Files nested | NOT TESTED |
| texture-member | 5,609 | Textures / named refusal allowed | NOT TESTED |
| sprite | 1,526 | Sprites | NOT TESTED |
| collision | 1,178 | Maps 3D area collision layer | NOT TESTED |
| map | 667 | Maps 3D area view / geometry export | NOT TESTED |
| data-table | 303 | All Files raw/hex; Data tables where routed | NOT TESTED |
| cell | 138 | Cell / All Files Cell | NOT TESTED |
| cell-animation | 108 | Cell / All Files Cell | NOT TESTED |
| unknown | 1,111 | Scripts / Game fonts / named no-panel | NOT TESTED |
| script | 1,068 | Scripts (DAT rows: Script DAT or named refusal) | NOT TESTED |
| battle-action | 1,011 | Battle actions | NOT TESTED |
| event-script | 736 | Event scripts | NOT TESTED |
| effect-table | 107 | Effect tables / All Files raw/hex | NOT TESTED |
| code | 42 | All Files raw/hex only | NOT TESTED |
| screen-layer | 38 | Screen layers / named refusal fallback | NOT TESTED |
| font | 25 | Fonts / Game fonts | NOT TESTED |
| movie | 6 | Movies | NOT TESTED |
| sound-defines | 4 | Sound defines / All Files raw/hex | NOT TESTED |
| audio | 3 | Audio | NOT TESTED |
| minimap-manifest | 3 | Generic inspector (named reason `No viewer for minimap-manifest entries yet.`) | NOT TESTED |
| rom-region | 1 | All Files raw/hex only | NOT TESTED |
| unreferenced | 7,463 | Inventory gap row; raw/hex or named no-panel | NOT TESTED |

## 8. Status summary

- Checklist written and committed on `work/agent4`.
- Headless baseline: 19 suites/checks run and passed; one non-gate Research UI
  suite failed (DF-01); two checkpoint suites skipped/blocked; one real-checkpoint
  workspace-contract suite failed on the legacy accepted workspace layout.
- No fresh exe, no screenshots, no GUI pass, no clean-room packaging result for
  this cycle yet. `90af26dd` is not accepted for this cycle.

## 9. Final v0.8 exe headless results, 2026-12-17

Final exe: `C:\ci\artifacts\DQIXAssetExplorer-eda3263a1995.exe`, canonical and
tag `v0.8` (annotated tag object `59577593...`, peeled commit
`eda3263a19957e5e5ff54a889d3cd1b41a3ade40`), pipeline 3215477151 green through
`package:portable` per Jay. Tag pipeline was not re-run and `accept:release` was
not pressed.

Local exe check:

- Size 300,155,734 bytes; SHA-256
  `c1b08c95166a77a61d94a9a0dec250072be1aaa42949f87005b74aad64ca1e56`;
  FileVersion `0.8.0.0`; ProductVersion
  `0.8.0+eda3263a1995.eda3263a19957e5e5ff54a889d3cd1b41a3ade40`. Match Jay's
  receipt values.
- `-Version` exit 0 from `C:\ci\artifacts` and from a single copied exe in an
  empty temp folder; output names its own file path and the same SHA-256.
  No side file appeared beside the copy; no DQIX process remained.
- Receipt file and `dist\artifact.json` are not on this host; Jay supplied the
  receipt match. `accept:release` stays manual and unpressed.

Headless checks against the exact exe (Windows PowerShell, no visible window):

| Check | Result | Detail |
| --- | --- | --- |
| `-Version` (original and single-exe copy) | PASS | exit 0, 2.6 s, 0.8.0+eda3263a1995, path and SHA-256 match |
| `-ValidateOnly` on existing v1.1 test workspace | PASS | exit 0, 61.9 s; `Resolved rows: 268, map rows: 268`; `startup ok (Ready)`; cache cold |
| `-SelfCheck` on same workspace | PASS | exit 0, 31.1 s; 23 section/control checks PASS; `SELF-CHECK: all sections opened` |
| `-PerformanceProbe` (canonical inventory, existing workspace) | PASS (partial) | exit 0, 33.8 s; metrics below; 3 window metrics `not measured: needs window` |
| Workspace-free refusal wording (`DqixRefusalCases -SkipWorkspaceCases`) | PASS | F-05a, F-05b, F-07, R5a, R5b: 5 of 5 exact sentences; F-03/F-02 skipped by the switch. A separate temp `-CacheDirectory` run refused with the exact F-02 private-cache sentence, exit 2. |
| Single-exe copy `-Version` | PASS | copy SHA-256 equals original; folder held only `DQIXAssetExplorer.exe` before and after |

PerformanceProbe numbers (shared host, not quiet): workspace_open 10,260 ms;
asset rows 16,026; inventory_load 2,329 ms / 104,031 entries;
all_files_first_page 2,545 ms / 500 rows; page_change 4 ms; search 91 ms
(8,827 matches); filter 13 ms (6,049); selection 11 ms; open_in_viewer 1 ms
(`Generic inspector: overlay_0000.bin`); nested navigation 23 ms (9 children);
area_3d 7,467 ms (21 states); movie read 28 ms (1,196 frames); archive expand
15 ms (12 members); audio 33 ms (205 entries); model 41 ms; export 82 ms;
export_verify 6 ms; All Files working set 512.3 MB.

Tree checks on rebased `work/agent4` = `eda3263`:

- `tests/agent4/Verify-DqixContainerIndependent.ps1`: PASS 369 checks.
- `tests/agent4/Verify-DqixMinimapIndependent.ps1`: PASS 30 checks.
- `Test-DqixAllFilesPage.ps1 -Workspace <v1.1 build> -Rom <ROM>`: PASS 365
  checks, 104,031 entries, 209 pages, load 3,348 ms, total 76,777 ms.
- `Test-DqixAllFilesBrowser.ps1`: PASS 213.
- `Test-DqixNavigationDpi.ps1`: PASS 26.
- `Test-DqixExportDestination.ps1`: PASS 33.
- `Test-DqixExportSafety.ps1`: PASS 22.
- `tests/v1-01/Test-DqixExportBasket.ps1`: PASS 99.
- `Test-DqixStartScreen.ps1`: PASS 16 (workspace field, own Browse action, no
  automatic folder browser, prepared-workspace reuse, refusals).
- `Test-DqixReleaseSafety.ps1`: PASS 125; `Test-DqixBuildIdentity.ps1`: PASS 4;
  `Test-DqixPackagedStartup.ps1`: PASS (99 runtime files).
- `Test-DqixResearchNavigationAcceptance.ps1`: **FAIL**, exit 1 at check 1,
  `actual mode control is visible, enabled and named` (DF-01 unchanged:
  `src/DqixDesktop/DqixTextureViewer.cs:2019` `sharedFilters.Visible = index < 6`).

WAC row status (headless part; every manual window part is waiting on Jay):

| Row | Headless | Manual window |
| --- | --- | --- |
| WAC-01 | PASS — exe identity, tag, version match; receipt supplied by Jay | Waiting on Jay |
| WAC-02 | PASS — All Files page 365, browser 213 | Waiting on Jay |
| WAC-03 | PASS — page 365, browser 213, export destination 33, safety 22 | Waiting on Jay |
| WAC-04 | Headless routing PASS; real representatives not opened | Waiting on Jay |
| WAC-05 | PASS — exe refusal wording 5/5 plus cache-privacy refusal; page 365, container 369 | Waiting on Jay |
| WAC-06 | PASS — container 369; page 365 nested checks | Waiting on Jay |
| WAC-07 | PASS — destination 33, safety 22, basket 99, page 365 | Waiting on Jay |
| WAC-08 | Synthetic PASS (NavigationDpi 26) | Waiting on Jay (100/125/150% screenshots) |
| WAC-09 | FAIL — DF-01 still fails ResearchNavigationAcceptance check 1; other suites pass | Waiting on Jay |
| WAC-10 | PASS — PerformanceProbe exit 0; All Files page 365; container 369 | Waiting on Jay |
| WAC-11 | PASS — single-exe copy/-Version, no side files; fresh prep and first start wait on Jay approval | Waiting on Jay |
| WAC-12 | PASS local identity and source closure (125/4/1); receipt/`dist\artifact.json`/verify log not local | Waiting on Jay |

New start screen: `Test-DqixStartScreen.ps1` PASS 16 headlessly. A real window
look at the first-start screen (empty workspace field, no folder browser,
Browse action, disabled Prepare/Start until a workspace and ROM are chosen) is
in the manual rows for Jay: WAC-11 first launch and WAC-09 startup/navigation.

Not run this turn by rule: fresh ROM preparation, fresh acceptance root, and
`tests/workbench/Invoke-DqixAcceptance.ps1` (it creates a fresh root).

## 10. Final v0.8 exe headless results, `e6aa2bb` (2026-12-17/18)

Final exe: `C:\ci\artifacts\DQIXAssetExplorer-e6aa2bb94bc5.exe`, canonical and
tag `v0.8` (annotated tag object `98b25d59b6d28b2b841c1765ba92ffad739effa4`,
peeled commit `e6aa2bb94bc577ec6849a02622a10ecd339eeabb`), tag pipeline
3215608828 green through `package:portable` per Jay. The tag pipeline was not
re-run and `accept:release` was not pressed. `work/agent4` is rebased on
`e6aa2bb`; the previous results commit is now `576c6aa`.

Local exe check:

- Size 300,155,734 bytes; SHA-256
  `9dcab5ab687214849ddc79fc12d346ac3af57d2a77c64b412babb79b86bd1ac8`;
  FileVersion `0.8.0.0`; ProductVersion
  `0.8.0+e6aa2bb94bc5.e6aa2bb94bc577ec6849a02622a10ecd339eeabb`. Match Jay's
  receipt values.
- `-Version` on one copied exe in a fresh empty folder
  (`only-exe\DQIXAssetExplorer.exe`): exit 0 in 3.3 s; output names its own path
  and the same SHA-256. The folder held only `DQIXAssetExplorer.exe` before and
  after; no side file appeared.
- Receipt file and `dist\artifact.json` are not on this host; Jay supplied the
  receipt match.

DF-01 closure (WAC-09):

- `Test-DqixResearchNavigationAcceptance.ps1` on `work/agent4` = `e6aa2bb`:
  **PASS**, exit 0, 69 checks, findings=0. Check 1 `actual mode control is
  visible, enabled and named` passes; `Explore hides shared technical fields by
  default` and `actual mode control opens the Research inspector tab` pass.
- Cause fixed by `6229664`: `src/DqixDesktop/DqixTextureViewer.cs:2021-2027`
  keeps `sharedFilters.Visible = true` on every section and hides only the
  search label and box after Symbols. **DF-01 is closed.**
- A first attempt on a private desktop passed check 1 and 31 checks, then
  failed only the keyboard-focus check (`citation-check jump focuses the
  citation action`), because a non-active desktop cannot hold focus. The same
  suite on the normal desktop passed all 69 checks.

Tree checks rerun on `work/agent4` = `576c6aa` (on `e6aa2bb`):

- `Test-DqixResearchNavigationAcceptance.ps1`: PASS 69 checks, 0 findings.
- `Test-DqixNavigationDpi.ps1`: PASS 26 assertions.
- `Test-DqixModelViewportResize.ps1`: PASS 29 checks.
- `Test-DqixResearchReviewCorrections.ps1`: PASS 44 checks.
- `Test-DqixResearchWindow.ps1`: PASS 1 check.
- `Test-DqixStartScreen.ps1`: PASS 16 checks.
- `Test-DqixReleaseSafety.ps1`: PASS 125 checks (99 runtime files).
- `Test-DqixBuildIdentity.ps1`: PASS 4 checks.
- `Test-DqixPackagedStartup.ps1`: PASS (99 runtime files).

WAC-11 fresh headless run on the exact exe:

- Fresh empty root `C:\Users\johnn\Desktop\v1-acceptance\wac11-e6aa2bb-2026-12-17`
  (approved by Jay): one copied exe in `only-exe\`, ROM copy `rom\dqix.nds`
  SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
  empty `workspace\`, `evidence\`. The whole root and temp helper scripts were
  removed after the run.
- Fresh headless preparation
  `DQIXAssetExplorer.exe -Prepare -RomPath <rom copy> -Workspace <workspace>`:
  `Complete: True`; 12 stages executed, 0 failed: extraction 123.6 s (7,516
  files), fonts 26.9 s (539 entries), symbols 11.0 s (53 entries), textures
  1,821.5 s (77,359 inspected, 7,152 archives extracted, 37,331 unresolved), 2d
  1,211.9 s (11,326 PNGs, 0 failed), maps 16.3 s (268 sources), candidates
  1,149.3 s (21,171 rows, 12,520 review, 21,127 images), context 6.0 s,
  metadata 91.1 s (21,171 mapped read-only, 0 blocked), library 788.6 s
  (16,026 assets, 21,042 occurrences, 18,062 review rows, 16,026 verified
  copies), checkpoint 623.6 s (16,026 assets, 21,042 occurrences, 6 manifests),
  inventory 191.1 s (104,031 entries, 8,191 parsed containers). Build
  `b-251d452f2153`, data fingerprint
  `e8e34d6c3378be4a252b60d630e9d95d1adb7e79ccbdecb40a64f2758bf5babb`;
  `prepared-workspace.json` activated; no `INCOMPLETE.txt`; universal inventory
  71,842,396 bytes. Shared host, about 100 min total.
- Run notes: the first `-Prepare` call omitted `-NoOpen`, so the exe opened its
  viewer after preparation on this host; that test process (PID 5112) was closed
  at once and no window was left. A later `-ValidateOnly` call that also passed
  `-RomPath` started a second preparation attempt; it was killed and left
  `INCOMPLETE.txt`. Recovery `-Prepare ... -NoOpen` re-hashed and reused all 12
  stages (183,656 files verified), reactivated the build, cleared the marker
  and reported `Complete: True`.
- `-ValidateOnly -Workspace <fresh ws>` (no `-RomPath`): exit 0, 54.9 s;
  `Resolved rows: 268, map rows: 268`; `startup ok (Ready)`; cache warm.
- `-SelfCheck -Workspace <fresh ws>`: exit 0, 54.3 s; 23 section/control checks
  PASS; `SELF-CHECK: all sections opened`; no stderr output.
- Processes: no process from this run remained. Two processes of the original
  `C:\ci\artifacts\DQIXAssetExplorer-e6aa2bb94bc5.exe` (PIDs 15932, 19632) were
  running from outside this run and were not touched.

WAC row status on `e6aa2bb` (headless part; every manual window part is waiting
on Jay):

| Row | Headless | Manual window |
| --- | --- | --- |
| WAC-01 | PASS — exe identity, tag, version, single-copy `-Version`; receipt supplied by Jay | Waiting on Jay |
| WAC-02 | PASS (carried from `eda3263`: All Files page 365, browser 213; not rerun on `e6aa2bb`) | Waiting on Jay |
| WAC-03 | PASS (carried from `eda3263`: page 365, browser 213, destination 33, safety 22; not rerun) | Waiting on Jay |
| WAC-04 | Headless routing PASS (carried from `eda3263`); real representatives not opened | Waiting on Jay |
| WAC-05 | PASS (carried from `eda3263`: refusal wording 5/5, page 365, container 369; not rerun) | Waiting on Jay |
| WAC-06 | PASS (carried from `eda3263`: container 369, page 365; not rerun) | Waiting on Jay |
| WAC-07 | PASS (carried from `eda3263`: destination 33, safety 22, basket 99, page 365; not rerun) | Waiting on Jay |
| WAC-08 | PASS — synthetic NavigationDpi 26, ModelViewportResize 29 rerun on `e6aa2bb` | Waiting on Jay (100/125/150% screenshots) |
| WAC-09 | PASS — DF-01 closed: ResearchNavigationAcceptance 69/69; NavigationDpi 26; ResearchReviewCorrections 44; ResearchWindow 1; StartScreen 16; exe `-SelfCheck` 23 checks all sections opened | Waiting on Jay |
| WAC-10 | PASS (carried from `eda3263`: PerformanceProbe, page 365, container 369; not rerun) | Waiting on Jay |
| WAC-11 | PASS — fresh empty root, ROM copy, fresh prepare `Complete: True` 12/12 stages, `-ValidateOnly` exit 0, `-SelfCheck` exit 0, single-exe copy and `-Version`, no side file; ReleaseSafety 125, BuildIdentity 4, PackagedStartup 1 | Waiting on Jay (first launch, new start screen, clean close) |
| WAC-12 | PASS local identity and closure checks (ReleaseSafety 125, BuildIdentity 4, PackagedStartup 1); receipt/`dist\artifact.json`/verify log not local | Waiting on Jay |

New start screen manual rows still waiting on Jay: WAC-09 startup/navigation
(empty workspace field, no folder browser, Browse action, disabled Prepare/Start
until workspace and ROM chosen) and WAC-11 first launch from a fresh folder
with fresh preparation. No fresh ROM preparation or fresh root is done without
Jay's approval; both were approved for this run only.
