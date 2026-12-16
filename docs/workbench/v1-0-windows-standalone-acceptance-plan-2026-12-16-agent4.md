# V1.0 standalone Windows product acceptance plan (Agent 4, 2026-12-16)

Status: **Planned; not executed.** This document is the acceptance plan and
checklist for the standalone Windows product review. No exe was built or
packaged, no clean-environment run was performed, no window was opened, and
`accept:release` was not run. Tag `v1.0.0` is not moved. Jay's desktop,
accepted workspace and ROM were not touched.

Inputs reviewed at canonical `release/v1.0-integration` head
`add919b5bcd68ae4545c72757e74419bd6472402` (13:46 MST refetch; the
prior note at `24f2be7` was superseded by the latest canonical). This plan was
updated on branch `v1/18-ux-audit-and-acceptance-ready` from that head with the
source-level UX audit and the runnable checklist/runner:

- [v1-0-ux-audit-2026-12-16-agent4.md](v1-0-ux-audit-2026-12-16-agent4.md) (findings, fixes and open defects)
- [v1-0-portable-exe-installation-first-launch-2026-12-16-agent4.md](v1-0-portable-exe-installation-first-launch-2026-12-16-agent4.md) (install/first launch)
- [v1-0-acceptance-checklist-2026-12-16-agent4.md](v1-0-acceptance-checklist-2026-12-16-agent4.md) (A4-01..A4-38 split and exact commands)
- `tests/workbench/Invoke-DqixAcceptance.ps1` (headless runner; not in `tests/registry.json` or the gate)

The second pass (`d2c82bc`) on the same branch closes R1, R2, R4 and R5 and
records R6 (All Files default) as intended per Jay. The third pass implements
the R3 decision (protect the ROM's parent folder and the exact ROM when named
by `-RomPath` or `-Prepare`) and adds permanent regression tests for R1-R5.
Release compile with the pinned SDK `10.0.405` passes with 0 errors; no exe
build yet.

## 1. What needs a fresh build from Master

The latest accepted portable exe cannot test the current integrated product:

| Item | Source | What it proves / does not prove |
| --- | --- | --- |
| Latest accepted exe | `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, 299,869,014 B, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, source `6b50b5e5dd60` | Accepted for the 2026-12-15 GUI items only; predates the 2026-12-16 viewer/All Files changes |
| Tag `v1.0.0` exe | `DQIXAssetExplorer-300922a95bf6.exe` from pipeline `3208493497`, source `300922a` | Older than the accepted exe and predates the same 2026-12-16 changes |
| Canonical reviewed | `add919b5` | Latest canonical at 13:46 MST refetch; includes the 10 product files changed since `6b50b5e` (All Files default, viewer routing, animation/text/script previews). This branch (`v1/18-ux-audit-and-acceptance-ready`) adds the small UX fixes and the docs/runner listed at the top. Master must choose the final build commit after the current merge round. |

Current source defaults the shell section to `All Files` (`DqixShellLayout.cs`
`Section = "All Files"`), and the main form's `Shown` handler navigates to
`All Files` when it is not already active. The current canonical also routes
font/cell/minimap/collision/movie rows to viewers, adds animation frame
previews and the packaged text reader, adds the script/table preview panel,
and changes sprite preview checks. None of that is in the accepted
`6b50b5e` exe.

Pending branches that Master may or may not merge before building:
`v1/14-viewer-gap-closeout` (`7227bf9`), `v1/15-battle-action-viewer`
(`55b4a59`), `v1/16-event-script-viewer` (`7f1181c`), and
`v1/16-qa-realdata-viewer-proof` (`662b05c`, docs/QA). Master must choose the
exact target commit after those merge decisions.

What Master/Jay must provide before this plan runs:

1. One self-contained single-file Windows x64 exe built from the chosen clean
   canonical/tag commit, with a recorded pipeline/job ID, `dist/artifact.json`,
   size, SHA-256 and ProductVersion/`-Version` output.
2. A fresh `package:portable` run on that commit (automatic only on a tag;
   optional manual Play on `release/v1.0-integration` or the default branch
   under the current rules). This task did not build or trigger it.
3. Confirmation of the intended ROM copy and a fresh clean-room root path;
   never reuse the accepted workspace for writes.

Do not represent `6b50b5e5dd60` acceptance as acceptance of the current All
Files default, new viewer routing, animation/text/script previews or other
post-`6b50b5e` code.

## 2. Acceptance environment and preconditions

- Windows 10 or Windows 11 x64, standard user, clean profile or clean VM with
  no repository, no source files, no .NET SDK, no Git, no helper scripts and no
  network access for the run.
- Copy only the new exe into a fresh folder outside the repository. Record
  `Get-Item` size/last write time and `Get-FileHash -Algorithm SHA256` before
  launch. Confirm it matches the build receipt and `-Version`.
- Use a read-only retail ROM copy (expected 268,435,456 B, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` for the
  current QA ROM, or the owner's chosen copy) and a new empty workspace root.
  Never write to the ROM or the accepted workspace
  `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.
- Reserve about 4 GB free disk and enough time for fresh preparation
  (prior fresh runs took about 33-41 minutes). Take before/after snapshots of
  the exe folder, Desktop, Documents, `%LOCALAPPDATA%`, `%TEMP%`, ROM hash and
  accepted-workspace checkpoint hash.
- No DQIX app process may already be open. Record start/end time, machine,
  free space, OS/DPI and all commands. Keep logs inside the new root.
- A visual/on-screen observer is required for the UI items; a headless pass is
  not manual acceptance. Every unobserved item is `NOT TESTED`, not pass.

## 3. Acceptance checklist

Each row is pass/fail/NOT TESTED with observed evidence and exact exe/commit.
Do not promote a headless result to manual acceptance.

### 3.1 Startup

| ID | Check | Pass criteria |
| --- | --- | --- |
| A4-01 | Single-exe startup in a clean folder | Exe starts with no missing-runtime/DLL dialog; no .NET SDK or repo needed; `-Version` exits 0 and matches recorded commit/size/SHA-256 |
| A4-02 | Window opens to a usable state | Main window appears without an error dialog; title, navigation and workspace/status identify the chosen workspace; no write beside the exe. First-run picker choice is stored in `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` (documented user-data record), never beside the exe; an older beside-exe record is still read if present |
| A4-03 | Missing or invalid workspace | Launch with a missing workspace path and with a corrupt/unreadable checkpoint or malformed JSON checkpoint in a scratch root; headless prints one plain sentence naming the path and next step, no stack trace, exit code 2; malformed checkpoint writes `Diagnostics\refusal.txt` when a workspace is open; windowed startup shows the same plain sentence in one dialog and exits 2 after OK; crash fallback writes diagnostics only to the documented workspace Diagnostics folder |
| A4-04 | Cold/warm startup feedback | Measure startup open and first usable section; busy/loading state is visible; opening an existing prepared workspace needs no folder picker; no lingering process after close |

### 3.2 Default All Files experience

| ID | Check | Pass criteria |
| --- | --- | --- |
| A4-05 | Default section on fresh profile | With no saved layout, the app opens **All Files** as the active section (heading includes `All Files - searchable catalog and export`); shared Textures/Sprites filters are not shown; All Files search and filters are visible |
| A4-06 | Saved layout predictability | All Files on every launch is intended per Jay (R6, not a defect); with a saved layout pointing to another section, record that All Files is the observed default; navigation remains possible with one click |
| A4-07 | Loaded inventory identification | On the canonical inventory, status names `universal-inventory.json`, total 104,031 entries and unknown/wrapper-only/refused counts; page label starts at `1-500 of 104031`; 209 pages at 500 rows; row labels and details show resource id, path, format, size, hash and status |
| A4-08 | Missing inventory state | With no `UNIVERSAL_INVENTORY\universal-inventory.json`, status names the workspace and exact expected path; `Build inventory...` appears only when the ROM is in the session (`DQIX_ROM`/`DQIX_ROM_PATH`) and file exists; with no ROM, message tells how to prepare or set a workspace; no empty blank page |
| A4-09 | Build inventory action | When offered, `Build inventory...` reports progress off the UI thread, then loads the generated inventory or gives a clear failure naming the expected file; do not claim this was clicked unless observed |
| A4-10 | Pagination and breadcrumbs | `>`, `<`, `>|`, `|<` update page label and rows correctly; nested container open shows child rows and breadcrumb path; `Parent folder`/`All entries` returns; selection and hex work |
| A4-11 | Search and filters | Typing search updates visible rows/status responsively; category, format, extension, container, status, extraction and Unknowns-only filters work; Reset filters restores all rows; empty result shows `No entry matches the current scope and filters.` or equivalent clear empty state |
| A4-12 | Unknown / wrapper / refused rows | Refused/wrapper-only/unknown rows remain visible with `[REFUSED]`/`[WRAPPER-ONLY]`/`[UNKNOWN]` markers and reasons; details do not pretend a refused row decoded; hex still shows raw bytes where available |

### 3.3 Viewer navigation and consistency

| ID | Check | Pass criteria |
| --- | --- | --- |
| A4-13 | Complete navigation vocabulary | All reachable sections are present with consistent names: Textures, Sprites, Maps, Models, Fonts, Symbols, Audio, Player Preview, All Files, Text, Animations, Movies; active section is visibly marked; no stale renamed labels or duplicate sections |
| A4-14 | Open from All Files routes correctly | Double-click/Enter/Open in viewer opens the matching existing panel for supported rows (including newly routed font, cell, minimap, collision, movie and script/table rows); unsupported rows show a precise `No viewer for ...` / `No panel for ...` reason and do not crash or use a generic fallback |
| A4-15 | Return state | Returning from a viewer to All Files preserves scope, breadcrumbs, filters, search and page; switching sections preserves each section's state where designed; no unexpected reset |
| A4-16 | Consistent controls | Each viewer has a clear selection/navigation/search/export control set with consistent labels and placement; controls shown only when applicable; keyboard tab order/focus stays usable |
| A4-17 | Asset identity | Selected item name/id, source path, format, size/hash or status are visible in the same readable region; no ambiguous unnamed selection; long paths/names remain readable or accessible via tooltip/details |

### 3.4 Loading and error states

| ID | Check | Pass criteria |
| --- | --- | --- |
| A4-18 | Long-operation feedback | Inventory load, inventory build, batch extraction and exports show progress/status; UI stays responsive; Cancel is visible and works; closing during export waits/cancels instead of silently losing work |
| A4-19 | Batch extraction cancel | Start batch extraction (up to 500 rows), observe progress bar and Cancel; completed files and manifest rows are kept; no partial/temp leftovers outside the chosen destination; UI reports written/failed/cancelled counts |
| A4-20 | Error wording and recovery | Check missing file/folder, unreadable JSON/inventory, wrong hex offset/length, read-only folder, existing destination/file, protected destination and junction/reparse path; each failure names the path/problem and next action in plain language; no stack trace in the UI; app stays open where recoverable |
| A4-21 | Empty and unavailable states | Empty search/filter, empty section/library, unavailable font/package or missing prepared data show a useful explanation and next step, not a blank pane or silent failure |
| A4-22 | Crash diagnostics | Only if deliberately probed in a scratch workspace: startup error writes the documented `Diagnostics\startup-error.txt` (or documented fallback when no workspace); record path and verify no unwanted files are left |

### 3.5 Export destination and containment

| ID | Check | Pass criteria |
| --- | --- | --- |
| A4-23 | User-selected destination only | Every export (All Files single/batch, texture/sprite/font/model/map/audio/movie/GLTF/text/research) writes only under the folder the user selects; status names the destination and result; no file appears beside the exe, on Desktop/Documents, in system `%TEMP%` or in `%LOCALAPPDATA%` except the documented `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` picker record, diagnostics and self-test fallback; stale basket partials are swept on the next export attempt for that destination |
| A4-24 | Protected-location refusal | Attempt exports into the ROM folder, prepared data workspace/build, application folder and a prepared build, launching with `-RomPath <rom>` and separately with `-Prepare <rom>`; workspace/build/app folders are refused with protected-location wording naming the path; the exact ROM file is refused; the ROM's parent folder (and destinations below it) is refused when the ROM is named by either argument; another folder on the same drive remains allowed unless inside another protected root (R3 decision implemented) |
| A4-25 | Existing destination refusal | Export once into an empty folder, then export again into the same folder and attempt to write a duplicate filename; refusal says the folder/file already holds content and no overwrite occurs; hash and timestamp of the first file stay unchanged; sentinel file is untouched |
| A4-26 | Single and batch All Files extraction | Single row writes one file with matching size/SHA-256 and success status; batch writes rows under relative paths plus `extraction-manifest.txt` with one line per written file and hash/resource id; duplicate basenames do not overwrite; >500 rows is refused with the limit |
| A4-27 | Export cleanup and feedback | On cancel/failure, partial staging folders/files inside the destination are removed appropriately (or documented `INCOMPLETE.txt`/manifest remains honest); no staging leftovers remain after success; progress/status reports success/failure counts and hash verification |
| A4-28 | Workspace containment | Runtime/tool/contract/cache writes stay inside the selected workspace (`Runtime\tools`, `Runtime\bundle`, `Runtime\code`, `Runtime\contract`, `VIEWER_USER_DATA`, `UNIVERSAL_INVENTORY`, stage folders); both viewer preferences live in `workspace.json` `Preferences` when that contract exists; `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` is the documented first-run choice record; before/after snapshot shows no other outside writes; reparse-point/UNC paths are refused |

### 3.6 Portable exe dependencies and runtime requirements

| ID | Check | Pass criteria |
| --- | --- | --- |
| A4-29 | Self-contained dependency closure | Single exe in an empty folder runs on clean Windows x64 without .NET SDK/installed runtime, Git, repository scripts or network; no sibling DLL/deps/runtimeconfig/helper source is required |
| A4-30 | Embedded tools and contracts | On first use, apicula, ffmpeg, helper code and contract JSON materialize into the workspace `Runtime\...` with expected hashes/permissions; license/third-party notices are present; ffmpeg from PATH is not used as a fallback; apicula failure is refused clearly |
| A4-31 | Runtime prerequisites | Confirm Windows 10/11 x64 support, per-monitor DPI manifest behavior, long-path awareness, write permission requirement on workspace, ~4 GB disk need, and clean refusal for read-only/unsupported paths; record any missing runtime requirement |
| A4-32 | Version/hash traceability | `-Version` reports ProductVersion/commit and SHA-256 matching the build receipt and exe file; `-ValidateOnly` and `-SelfCheck` exit 0 on a fresh workspace with `startup ok (Ready)` and `SELF-CHECK: all sections opened`; no FAIL text |

### 3.7 Clean-environment acceptance procedure

This is the plan only; do not execute it without Master/Jay approval.

| Step | Action | Pass criteria |
| --- | --- | --- |
| A4-33 | Record clean root and isolation snapshot | New empty root; snapshot exe folder, Desktop, Documents, LocalAppData, Temp, ROM hash and accepted-workspace checkpoint before run; no DQIX process running |
| A4-34 | Verify inputs | New exe size/SHA-256/`-Version` match; ROM size/hash match and remain read-only |
| A4-35 | Fresh preparation from ROM | `-Prepare <rom> -Workspace <fresh ws> -NoOpen` exits 0, `Complete: True`, no `INCOMPLETE.txt`, 12 executed stages (no reused donor stage), 16,026 assets / 21,042 occurrences, 104,031 inventory entries, 0 missing-tool rows (record actual counts; differences are findings); checkpoint validated |
| A4-36 | Headless validation and probes | `-ValidateOnly` and `-SelfCheck` exit 0 as above; `-PerformanceProbe` exit 0 with fixed metrics recorded (window-only metrics may be `not measured: needs window`); MovieBatch 6 of 6 MP4 with reference hashes and 0 staging leftovers; MoviePlay 1196 frames at 12 fps in about 100 s (not ~6 s) |
| A4-37 | On-screen clean-room review | With an observer on the fresh workspace, complete sections 3.1-3.6: window opens without error, default All Files loads 104,031 rows/209 pages, hex/detail/search/filter/unknown/refused, extract/hash, viewer routing, Movies play ~100 s, Fit/Fill/1:1, splitter persistence, Export selector `256x192`/`768x576`, clean close; every item observed or `NOT TESTED` |
| A4-38 | Isolation and closeout | Re-hash exe and ROM unchanged; accepted-workspace checkpoint unchanged; no new files beside exe in Desktop/Documents/LocalAppData/Temp except documented workspace paths, the documented `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` picker record, documented diagnostics/self-test fallback or user-chosen export; no DQIX process left; write result.md with PASS/FAIL/BLOCKED/NOT TESTED per ID and keep logs |

### 3.8 UX requirement traceability

| Requirement | Covered by | Evidence to record |
| --- | --- | --- |
| Predictable navigation | A4-05, A4-06, A4-13, A4-15 | Default section, saved layout behavior, section reachability, return state |
| Consistent viewer controls | A4-14, A4-16, A4-17 | Control inventory per viewer, labels, enabled states, keyboard focus |
| Clear asset identification | A4-07, A4-12, A4-17 | Row markers, details fields, name/id/path/format/size/hash |
| Useful empty states | A4-08, A4-11, A4-21 | Exact messages for missing inventory, no matches, unavailable section |
| Informative errors | A4-03, A4-20, A4-22 | Plain sentence, path, next action, no stack trace, diagnostics path |
| Responsive search and filtering | A4-11, A4-18 | Observed update time, UI responsiveness, reset behavior |
| Reliable export feedback | A4-19, A4-23-A4-28 | Progress/cancel, success counts, hash check, refusal wording, containment snapshot |
| Consistent layout and terminology | A4-13, A4-16, A4-17 | Section names, headings, label vocabulary, clipping/overflow at normal window size |

### 3.9 UX audit findings and outstanding UX defects (2026-12-16)

The full source-level audit with file/line evidence is in
[v1-0-ux-audit-2026-12-16-agent4.md](v1-0-ux-audit-2026-12-16-agent4.md).
Status at canonical `add919b5`: no fresh exe, no GUI run.

Fixed on this branch (audit section 1 has exact lines and checks):

- F1-F3 (first pass): All Files member copies stage under
  `<workspace>\Staging\members` (not `%TEMP%\dqix-open`) and are released on
  audio open failure; the self-test map-export folder is removed after
  capture.
- F4/F5 (first pass, extended in second pass): headless and windowed startup
  refusals (missing workspace, corrupt checkpoint, malformed checkpoint JSON,
  IO/permission errors) use one plain sentence and exit code 2; no stack trace
  in the message; detail goes to workspace `Diagnostics\refusal.txt`; the
  no-workspace message names the documented user-data crash/choice folder.
- F6 (R1): first-run folder-picker choice writes
  `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json`, never beside the exe;
  existing beside-exe records are still read; `-Workspace` writes no record.
- F7 (R2): the next export attempt for a destination sweeps stale
  `<destination>.partial-<id>` folders (before existing-destination/file
  refusal), leaving other destinations and journal-less folders alone. A
  hard-kill partial remains until the next attempt for that destination; no
  startup disk scan was added.
- F8 (R5): windowed corrupt-checkpoint/startup refusal now shows the same
  plain sentence in one dialog and returns exit 2 after OK; malformed JSON
  (`System.Text.Json.JsonException`) is included. Headless behavior was run
  against the compiled Release exe; windowed dialog is compiled and must be
  observed in A4-03.
- F9 (R4): both viewer preferences (`DarkMode`, `MapAreaAutoSelect`) are saved
  in `workspace.json` `Preferences` when the contract exists; legacy
  `viewer-preferences.json` is still read and written only as fallback.
- F10 (R3): the ROM file and its parent folder are protected through
  `DqixExportRules.ProtectRom` when the ROM is named by `-RomPath` or
  `-Prepare`; other folders on the same drive stay allowed. Permanent tests
  cover the rule and the startup wiring.

No open UX defect remains from this audit. R3 is implemented as decided:
the ROM's parent folder is refused as an export destination, the exact ROM
stays refused, and other folders on the same drive remain usable.

R6 is intended, not a defect: Jay directed All Files as the default tab going
forward, so every launch opens All Files even with a saved layout; record this
in A4-05/A4-06 as intended.

Cosmetic terminology notes: legacy title `DQIX private library - original images
and previews` (tests assert it); nav/tab/heading `Battle UI` vs `Symbols`
(tests assert `Battle UI`); extra reachable nav families (`Gameplay`,
`Packages`, `Game fonts`, `Research`) missing from A4-13's vocabulary list;
minor panel-label and workspace-wording differences. Details and lines are in
audit section 3. A4-13 should record `Battle UI` as the observed label unless
the tests, plan and product copy are changed together.

## 4. Coverage terminology and known limits

- 104,031 is the Universal Inventory row count, not 104,031 fully supported
  assets. Inventory, extraction, preview, export and verification coverage are
  separate measures; every percentage must name its denominator.
- The 2026-12-16 viewer coverage matrix and audit remain the reference for
  which families have preview/viewer support; unsupported or partial rows are
  not promoted by this plan.
- The ROM-free gate has 14 skip reports from 13 suites; a skip is not a pass.
  The known skips are recorded in the Agent 3 report and gate output.
- Prior clean-room step 8 (on-screen) on the `6b50b5e5dd60` fresh workspace is
  NOT TESTED; Jay's 2026-12-15 checklist pass was on his own PC and does not
  close the new fresh-workspace step 8 or this fresh-build plan.
- Known product limits previously recorded: 219 of 669 3D maps unlinked;
  4,510 models with no material record waived; schema v1 summary lacks some
  accounting fields; one movie decoder; exFAT/power-loss not tested; portable
  paths use absolute/relocated rules documented in startup audit. Re-check
  whether any changed since `6b50b5e` before acceptance.
- No clean room, exe build, GUI click-through, network download or
  `accept:release` was performed by this task.

## 5. Tests executed for this task

- Pinned SDK Release compile:
  `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release`
  (SDK `10.0.405`): Build succeeded, 0 errors, 11 pre-existing warnings. Re-run
  after the `JsonException` refusal fix: succeeded, 0 errors, 11 warnings.
  Re-run after the R3 parent-folder protection and testability changes:
  succeeded, 0 errors, 11 warnings.
- First-pass checks: `Test-DqixExportDestination.ps1` PASS (24);
  `Test-DqixAllFilesPage.ps1` PASS (305); docs stage PASS (372 tracked
  markdown files); `Invoke-DqixAcceptance.ps1` parser syntax check PASS (not
  executed: needs a fresh exe).
- Second-pass focused checks:
  - `Test-DqixExportDestination.ps1`: PASS, 24 checks.
  - `Test-DqixExportSafety.ps1`: PASS, 22 assertions.
  - `tests/v1-01/Test-DqixExportBasket.ps1`: PASS, 90 checks.
  - `Test-DqixAllFilesPage.ps1`: PASS, 305 checks.
  - `Test-DqixDarkMode.ps1`: PASS, 33 assertions.
  - `Test-DqixMapAreaAutoSelect.ps1`: PASS, 25 assertions.
  - Ad-hoc R2 check: existing-destination retry sweeps its stale partial
    folder, leaves another destination's partial and the existing file alone;
    PASS (4 checks).
  - Ad-hoc R1 check (temporary .NET 10 harness with `WorkspaceLocator.cs`,
    `RuntimeLayout.cs`, `WorkspaceContract.cs`, `AtomicFile.cs` and
    `DqixJsonSerializer.cs`): user-data folder shape, `WriteRecord`/`ReadRecord`,
    `ReadSavedWorkspace` and `Resolve` beside-exe fallback, empty-folder refusal;
    PASS (7 checks).
  - Ad-hoc R4 check on compiled `WorkspaceContract.cs`: read/add/update both
    preference fields in `workspace.json` `Preferences`, valid JSON, preserved
    contract fields, schema-2 and missing-file refusal; PASS (11 checks).
  - Compiled Release exe headless check: missing workspace -> exit 2, plain
    sentence, no stack; malformed checkpoint JSON -> exit 2, plain sentence,
    no stack, workspace `Diagnostics\refusal.txt` written; PASS (7 checks).
  - `Test-DqixNavigation.ps1`: FAIL before exercising changed code because the
    real checkpoint under `DQIX_DATA/...` is absent on this checkout;
    recorded as an environment failure, not a pass.
- Third-pass R3 and permanent regression checks:
  - `Test-DqixExportDestination.ps1`: PASS, 33 checks (was 24; +9 R3 rules and
    `ProtectExports` wiring).
  - `tests/v1-01/Test-DqixExportBasket.ps1`: PASS, 99 checks (was 90; +9 R2
    retry-sweep checks).
  - `tests/v1-01/Test-DqixWorkspaceContract.ps1`: PASS, 99 checks (was 73; +26
    R1 record/fallback and R4 `Preferences` checks; real workspace section ran
    read-only).
  - `Test-DqixExportSafety.ps1`: PASS, 22 assertions (unchanged).
  - `Test-DqixAllFilesPage.ps1`: PASS, 305 checks (unchanged).
  - `Test-DqixDarkMode.ps1`: PASS, 33 assertions (unchanged).
  - `Test-DqixMapAreaAutoSelect.ps1`: PASS, 25 assertions (unchanged).
  - `tests/qa/Check-DqixRefusalWording.ps1` against the compiled Release exe
    and synthetic model: PASS, 5 of 5 cases (F-05a, F-05b, F-07, R5a missing
    workspace, R5b corrupt checkpoint).
  - Docs stage: PASS (372 tracked markdown files).
- Permanent test placement: R2 in `Test-DqixExportBasket.ps1`; R3 in
  `Test-DqixExportDestination.ps1`; R1 and R4 contract/locator checks in
  `Test-DqixWorkspaceContract.ps1`; R5 headless refusal cases in
  `tests/qa/DqixRefusalCases.ps1` (run by `Check-DqixRefusalWording.ps1`, with
  the existing A4-03 runner check).
- Still only ad-hoc or not run: R1 folder-picker UI and the windowed R5 dialog
  need a window click/observer and were not observed; the earlier ad-hoc
  Release exe headless check remains historical evidence. Still needs the fresh
  portable exe and Jay's screen: A4-03 windowed refusal, A4-24 on-screen
  protected-destination attempts (including the ROM parent folder), the other
  on-screen checklist items, and the full acceptance runner.
- No clean-environment run, no portable-exe package, no GUI run, no
  `accept:release`, no tag move.

## 6. Exact next action

1. Choose the final target commit after Agent 1's merges; R3 is now decided and
   implemented on this branch.
2. Authorize one fresh self-contained portable exe build from that commit (tag
   or manual `package:portable` run), with receipt/pipeline ID recorded; the
   branch already passes the pinned SDK Release compile.
3. After the fresh exe exists, execute this plan on a fresh clean root with an
   observer for the on-screen items; record every result as PASS, FAIL,
   BLOCKED or NOT TESTED. Until then keep the release status uncertified, do
   not run `accept:release`, and do not move `v1.0.0`.
