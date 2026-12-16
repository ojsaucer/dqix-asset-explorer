# V1.0 standalone Windows product acceptance plan (Agent 4, 2026-12-16)

Status: **Planned; headless dry-run done on 2026-12-16.** This document is the
acceptance plan and checklist for the standalone Windows product review. It was
updated on branch `v1/19-acceptance-readiness` from `7b00e53`. The pinned SDK
Release compile and `Invoke-DqixAcceptance.ps1 -DryRun` passed; no fresh portable
exe was built or packaged, no clean-environment run or fresh preparation was
performed, no window was opened for this pass, and `accept:release` was not run.
Tag `v1.0.0` is not moved. Jay's desktop, accepted workspace and ROM were not
touched.

Inputs reviewed at canonical `release/v1.0-integration`: `707bc85` before round
4, then `fcf8ad4` at 15:24 MST after round 4 merged `7b00e53`, `f4d2c3f`,
`4355eeb` and `f35dca9`. Both canonical pipelines are green: IID 181 for
`707bc85` and IID 185 for `fcf8ad4` (finished `22:33:13Z`, gate job 346.0 s).
This plan was updated with the source-level UX audit and the runnable
checklist/runner:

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
| Canonical reviewed | `707bc85` before round 4; `fcf8ad4` at 15:24 MST after round 4 | Round 4 merges `27bf985`, `8a43b0f`, `b6602d3`, `76280f8` plus `fcf8ad4` now include `7b00e53`, `f4d2c3f`, `4355eeb` and `f35dca9`. Canonical pipelines IID 181 (`707bc85`) and IID 185 (`fcf8ad4`) are green (IID 185 gate job 346.0 s). Master must choose the final build commit after checking any later fixes. |

Current source defaults the shell section to `All Files` (`DqixShellLayout.cs`
`Section = "All Files"`), and the main form's `Shown` handler navigates to
`All Files` when it is not already active. The current canonical also routes
font/cell/minimap/collision/movie rows to viewers, adds animation frame
previews and the packaged text reader, adds the script/table preview panel,
and changes sprite preview checks. None of that is in the accepted
`6b50b5e` exe.

Round 4 branches are now merged into canonical (`7b00e53`, `f4d2c3f`,
`4355eeb`, `f35dca9`). Do not treat old `6b50b5e` acceptance or the pre-round-4
canonical pipeline as covering `fcf8ad4`; Master must choose the exact final
commit and provide one fresh portable exe from it.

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

### 3.0 Readiness after the headless dry-run (2026-12-16 15:18 MST)

Every A4 check below is marked with one primary state: **Passes headless now**
(with its result), **Needs the fresh exe**, or **Needs Jay's screen** (with the
exact thing to look at or click). Rows with both a headless and an on-screen
part keep the on-screen action here; the full command table is in the
acceptance checklist. The dry-run used the pinned SDK Release compile, not a
portable exe; it makes no preparation and does not replace a manual pass.

| ID | Readiness now | Result or exact thing Jay must look at or click |
| --- | --- | --- |
| A4-01 | Needs the fresh exe | Dry-run matched `-Version` format, path and SHA-256; copy single exe alone into an empty folder and start it |
| A4-02 | Needs Jay's screen | After the fresh exe: open the window, check no error dialog, All Files, title/nav/workspace, folder-picker record, and no new file beside the exe |
| A4-03 | Passes headless now | Dry-run: missing workspace and corrupt checkpoint exit 2 with one plain sentence. Windowed part: launch the corrupt scratch workspace, see one plain dialog and exit 2 after OK |
| A4-04 | Needs the fresh exe | Full run measures headless open; Jay watches startup/loading, closes, and checks Task Manager for no leftover process |
| A4-05 | Needs Jay's screen | Fresh profile: see All Files active, heading, shared filters hidden, All Files search/filter controls visible |
| A4-06 | Needs Jay's screen | Close/reopen with a saved layout: see All Files default (R6 intended) and one click to another section |
| A4-07 | Needs the fresh exe | A4-35/A4-36a give canonical counts; Jay inspects All Files status, page label and row details |
| A4-08 | Needs Jay's screen | Launch scratch workspace without inventory; see exact path/workspace message, Build inventory visibility, no blank page |
| A4-09 | Needs Jay's screen | With ROM in session, click Build inventory...; watch progress and result |
| A4-10 | Needs Jay's screen | Click `>`, `<`, `>|`, `|<`, open a container, use Parent folder/All entries, select a row, click Show bytes |
| A4-11 | Needs Jay's screen | Type in Search, try every filter, click Reset filters, type a no-match query |
| A4-12 | Needs Jay's screen | Find REFUSED/WRAPPER-ONLY/UNKNOWN rows; check markers, reasons and raw hex |
| A4-13 | Needs Jay's screen | Walk every left-nav entry/menu; check active mark, Battle UI label and extra families |
| A4-14 | Needs Jay's screen | Double-click/Enter/Open in viewer on supported rows; try an unsupported row |
| A4-15 | Needs Jay's screen | Set All Files filters/search/page/breadcrumb, open a viewer, return; switch sections and return |
| A4-16 | Needs Jay's screen | Inspect controls/labels/placement in each viewer; tab through controls |
| A4-17 | Needs Jay's screen | Select items in the listed viewers; check name/id/path/format/size/hash/status and long paths |
| A4-18 | Needs Jay's screen | Trigger load/build/batch/export; watch progress/Cancel; try close during export |
| A4-19 | Needs Jay's screen | Select up to 500 rows, click Extract selected..., click Cancel during batch |
| A4-20 | Needs Jay's screen | Probe missing/unreadable/read-only/existing/protected/junction errors in UI; check wording/no stack/app stays open |
| A4-21 | Needs Jay's screen | Trigger empty search/section/unavailable Fonts/Packages/Game fonts/missing data |
| A4-22 | Passes headless now | Dry-run: `-DiagnosticProbe` exit 11; `Diagnostics\startup-error.txt` inside scratch workspace |
| A4-23 | Passes headless now | A4-28 snapshot dry-run passed; Jay exports every family to fresh folders, inspects destinations/status and retries a hard-kill basket partial |
| A4-24 | Needs Jay's screen | Headless rule closed by `Test-DqixExportDestination.ps1` 33 PASS; launch with `-RomPath` and separately `-Prepare`; attempt exports into ROM parent folder, subfolder, exact ROM, workspace/build, app folder, prepared build, and another same-drive folder (must stay allowed) |
| A4-25 | Needs Jay's screen | Export twice to same folder/duplicate filename with sentinel; check refusal/no overwrite |
| A4-26 | Needs Jay's screen | Extract one row, batch rows, inspect manifest, try >500 rows |
| A4-27 | Needs Jay's screen | Cancel/fail an export, inspect destination and `<ws>\Staging`, run a success export |
| A4-28 | Passes headless now | Dry-run: no new DQIX names outside fresh root on a quiet host; Jay inspects runtime/preferences/staging and tries junction/UNC |
| A4-29 | Needs the fresh exe | Copy single exe alone to an empty folder and start it; Release compile folder needs sibling DLL/deps/runtimeconfig |
| A4-30 | Needs the fresh exe | Fresh prep materializes tools/contracts at pinned hashes; Jay checks notices/labels and missing-tool refusal |
| A4-31 | Needs Jay's screen | Record OS/DPI/free space/write permission/long path; try read-only/unsupported path |
| A4-32 | Needs the fresh exe | Fresh prepared workspace: `-ValidateOnly` and `-SelfCheck`; dry-run confirmed `-Version` format |
| A4-33 | Needs the fresh exe | Full run creates fresh root/logs snapshots; observer records before/after |
| A4-34 | Needs the fresh exe | Verify fresh exe receipt/hash/version and ROM hash/read-only; dry-run confirmed `-Version` format |
| A4-35 | Needs the fresh exe | Fresh `-Prepare` with approval: 12 executed stages, 16,026 assets/21,042 occurrences, validated checkpoint/inventory |
| A4-36 | Needs the fresh exe | Fresh prepared workspace: PerformanceProbe, ConverterProbe, MovieBatch (6/6) and MoviePlay (~100 s) |
| A4-37 | Needs Jay's screen | On fresh workspace: window opens All Files 104,031 rows/209 pages; look/click hex/detail/search/filter/unknown/refused, extract/hash, viewer routing, Movies ~100 s, Fit/Fill/1:1, splitter persistence, Export selector `256x192`/`768x576`, clean close |
| A4-38 | Needs the fresh exe | Full closeout hashes/snapshot/result.md; dry-run A4-38-dry passed exe unchanged and 0 processes; Jay confirms no process after close |

R1-R5 closure by permanent tests: R1 and R4 `tests/v1-01/Test-DqixWorkspaceContract.ps1` 99 PASS; R2 `tests/v1-01/Test-DqixExportBasket.ps1` 99 PASS; R3 `Test-DqixExportDestination.ps1` 33 PASS; R5 `tests/qa/Check-DqixRefusalWording.ps1` 5/5 plus headless A4-03 dry-run. A4-03 and A4-24 stay on the on-screen list.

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
- Fourth pass (`v1/19-acceptance-readiness` from `7b00e53`):
  - Pinned SDK Release compile (`10.0.405`): Build succeeded, 0 errors, 11
    pre-existing warnings.
  - `Invoke-DqixAcceptance.ps1 -DryRun` against the Release compile: PASS 4 of
    4 in `headless-results.tsv` (`A4-03` missing/corrupt checkpoint exit 2 plain
    sentence; `A4-22` exit 11 and scratch `Diagnostics\startup-error.txt`;
    `A4-28` no new DQIX names outside root on a quiet host; `A4-38-dry` exe hash
    unchanged and 0 processes). `-Version` dry-run matched format, path and
    SHA-256. The first dry-run failed `A4-28` because another DQIX test on the
    shared host created `%TEMP%\dqix-build-identity-*` and `dqix-queue-*`
    during the snapshot; it passed on the quiet rerun.
  - `Test-DqixNavigation.ps1`: without a checkpoint exits 0, prints one plain
    `SKIPPED: ...` line and runs the three synthetic library checks (summary
    `SyntheticAssertions: 3`); with `-Workspace` and with `DQIX_WORKSPACE` it
    enters the real-checkpoint checks as before. On the available QA checkpoint
    copy it reached 5 assertions and failed the existing Textures 100-thumbnail
    assertion; the checkpoint hash was unchanged. This suite is not in the gate.
  - `Test-DqixNavigationDpi.ps1`: PASS 25 assertions (gate suite unchanged;
    synthetic fixture only, no checkpoint needed).
  - Skip wording touched (no checks added or removed):
    `Test-DqixPreviewBackground.ps1` 88 assertions PASS;
    `Test-DqixGpcVerifier.ps1` 17 assertions PASS; `Test-DqixObg.ps1` 1,220
    synthetic assertions PASS; `Test-DqixOverlayEvidence.ps1`,
    `Test-DqixTextureCoverage.ps1` and `Test-DqixTextureEvidence.ps1` exit 0
    with named `SKIP` lines; `Test-DqixOptionalFonts.ps1` 21 assertions PASS
    with 2 named-reason skips. Each retains its old skip report (14 reports
    from 13 suites); only `Write-Output`/summary wording changed so full
    reasons are visible.
  - `Test-DqixTestRegistry.ps1`: PASS 2,971 checks (257 scripts, 11 drivers,
    139 gate suites, 5 unverified). Count was 2,973 before because removing the
    stale `Blocker` field drops that entry's two Blocker-only conditional
    assertions; the test script is unchanged.
  - Docs stage: PASS (372 tracked markdown files).
  - Not run: full ROM-free gate rerun after these edits, full
    `Invoke-DqixAcceptance.ps1` run (needs fresh exe and ROM preparation),
    fresh preparation, GUI click-through, `accept:release`, tag move.

## 6. Exact next action

1. Master checks the round 4 canonical pipeline (`fcf8ad4` or later) and
   chooses the final target commit.
2. Authorize one fresh self-contained portable exe build from that commit (tag
   or manual `package:portable` run), with receipt/pipeline ID recorded; the
   branch already passes the pinned SDK Release compile.
3. After the fresh exe exists, follow the exact ordered fresh-exe command list
   in section 2b of
   [v1-0-acceptance-checklist-2026-12-16-agent4.md](v1-0-acceptance-checklist-2026-12-16-agent4.md)
   (copy, prepare, headless checks, then the on-screen checklist with Jay).
   Keep A4-03 windowed refusal and A4-24 protected destinations on the screen
   list and record every result as PASS, FAIL, BLOCKED or NOT TESTED. Until then
   keep the release status uncertified, do not run `accept:release`, and do not
   move `v1.0.0`.
