# V1.0 runnable acceptance checklist (Agent 4, 2026-12-16)

Status: checklist and headless runner for the 38 checks A4-01..A4-38 in
[v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md](v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md).
Updated on branch `v1/20-navigation-checkpoint-diag` from `1246cfa`. The fresh
Release compile and headless dry-run ran on 2026-12-16; no fresh portable exe
exists yet, no clean-room run was performed, no exe was packaged, and
`accept:release` was not run. Canonical `release/v1.0-integration` pipelines IID
181 (`707bc85`) and IID 185 (`fcf8ad4`) are green per GitLab API at 22:34 UTC.
Former blocking product defect: the first Textures visit after startup showed
0 rows and no inspector. v1/21 fixes it with `nativeSectionRendered` in both
`DqixTextureViewer.cs` copies; the fix is merged into
`release/v1.0-integration` and covered by the navigation-DPI first-visit
regression check. Fresh-exe verification is still required; see
[navigation-checkpoint-diagnosis-2026-12-16.md](navigation-checkpoint-diagnosis-2026-12-16.md).
This artifact is **not** in `tests/registry.json` and is not part of the ROM-free
gate.

How the checks are split:

- **Headless (H)**: automated by `tests/workbench/Invoke-DqixAcceptance.ps1`
  and/or exact commands below; the agent can run these as soon as Master
  provides the exe and a fresh root.
- **On-screen (S)**: needs Jay or an observer at a visible window. A headless
  pass never counts as an on-screen pass.
- **Both (B)**: a headless evidence check plus an on-screen observation; both
  must be recorded.

## 1. Inputs and fresh root

Get from Master before starting:

1. The fresh single-file exe path, size, SHA-256 and commit/version from the
   build receipt (`-Version` must match).
2. A read-only ROM copy path (expected 268,435,456 bytes, SHA-256
   `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` for the
   QA ROM) and permission to use it.
3. A **new empty** root path outside the repository and outside Jay's accepted
   workspace, with about 4 GB free. Example: `C:\DQIX\acceptance-01`.
4. Jay or an observer available for the S checks.

Do not use `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\...` as the root or
workspace. Do not use `-Force` to clear a failed root; choose a new root.

Record before launch: OS/DPI, free space, exe size/hash, ROM size/hash/read-only
state, existing `DQIXAssetExplorer.exe` processes, and a snapshot of new
`dqix*` names in the exe folder, Desktop, Documents, `%LOCALAPPDATA%` and
`%TEMP%`. The headless script writes these logs under `<root>\evidence\`.

## 2. Run the headless half

From the repository checkout:

```powershell
$root = 'C:\DQIX\acceptance-01'
$exe = 'C:\path\from\Master\DQIXAssetExplorer.exe'
$rom = 'D:\roms\dqix.nds'
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixAcceptance.ps1 `
  -ExePath $exe -RomPath $rom -Root $root -ExpectedVersion '1.0.0+<commit>'
```

The script copies the exe alone to `<root>\app\DQIXAssetExplorer.exe`, creates
`<root>\ws` and `<root>\out`, runs the fresh preparation (unattended, up to
120 minutes), and executes the H checks below in order: A4-01, A4-29, A4-03,
A4-22, A4-35, A4-30, A4-04 (headless part), A4-32, A4-36a/b/c, A4-02
(headless part), A4-28 (snapshot part), A4-38. It exits 0 only if all its
checks pass and writes `<root>\evidence\headless-results.tsv`; every command's
stdout/stderr is in `<root>\evidence\*.out.txt` / `*.err.txt`.

If the script stops because preparation failed, record A4-35 as FAIL and every
later check as NOT TESTED; do not reuse `<root>`.

### 2a. Headless dry-run result (Release compile, not a portable exe)

Run on a fresh root with the pinned SDK Release compile on branch
`v1/20-navigation-checkpoint-diag` from `1246cfa`:

```powershell
$exe = 'C:\Users\johnn\Desktop\dqix-wt\v1-20-navigation-checkpoint-diag\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe'
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixAcceptance.ps1 `
  -DryRun -ExePath $exe -Root 'C:\Users\johnn\AppData\Local\Temp\dqix-accept-dryrun-<new>'
```

`-DryRun` makes no exe copy, no preparation and no probes that need a prepared
workspace; the normal run is unchanged. Result on a quiet host: **4 passed, 0
failed** in
`C:\Users\johnn\AppData\Local\Temp\dqix-accept-dryrun-v120-1\evidence\headless-results.tsv`:

- `A4-03` **PASS**: missing workspace exit 2 with a plain sentence; corrupt
  checkpoint exit 2 with a plain sentence.
- `A4-22` **PASS**: `-DiagnosticProbe` exit 11; `Diagnostics\startup-error.txt`
  inside the scratch workspace.
- `A4-28` **PASS**: no new DQIX names in Desktop, Documents, `%LOCALAPPDATA%` or
  `%TEMP%` outside the fresh root. On a shared host, another running DQIX test
  can create names during the snapshot; rerun when the host is quiet.
- `A4-38-dry` **PASS**: exe SHA-256 unchanged and 0 DQIX processes left.
- `-Version` dry-run check passed on format, path and SHA-256
  (`1.0.0+uncommitted.1246cfa5098679736755680ba7ba6fb0335bdcee`, sha256
  `16f0bb3e3d74c821ad0c723969aefbad4cc6bb0a26aa1364b63d2672a70b6b60`, 162,816
  bytes). The copied single-exe checks remain on the fresh-exe list.

Exact headless commands behind the script (for manual reruns in a fresh root;
quote paths with spaces):

```powershell
$exe = '<root>\app\DQIXAssetExplorer.exe'
$ws = '<root>\ws'
$rom = '<rom path>'
$out = '<root>\out'
& $exe -Version
& $exe -ValidateOnly -Workspace '<root>\scratch\missing-workspace'   # expect exit 2, plain sentence, no stack
& $exe -ValidateOnly -Workspace '<root>\scratch\corrupt-workspace'   # with a broken checkpoint: exit 2, plain sentence
& $exe -DiagnosticProbe -Workspace '<root>\scratch\diagnostic-workspace' # expect exit 11, Diagnostics\startup-error.txt
& $exe -Prepare $rom -Workspace $ws -NoOpen                           # expect exit 0, Complete: True
& $exe -ValidateOnly -Workspace $ws                                    # expect exit 0, startup ok (Ready)
& $exe -SelfCheck -Workspace $ws                                       # expect exit 0, SELF-CHECK: all sections opened
& $exe -PerformanceProbe -Workspace $ws -Inventory "$ws\<romhash16>\b-<id>\UNIVERSAL_INVENTORY\universal-inventory.json" -Out "$out\probe"
& $exe -ConverterProbe -Workspace $ws
& $exe -MovieBatch -Build "$ws\<romhash16>\b-<id>" -Out "$out\movies" -RomPath $rom
& $exe -MoviePlay "$ws\<romhash16>\b-<id>\UNPACKED\data\data\movie\TD_nouhin_DS_form.mods" -Out "$out\play"
```

## 2b. Fresh-exe phase: exact ordered command list

Run these commands in order from the repository checkout in Windows PowerShell.
Use a new root that does not exist yet. Stop at the first failure and do not
reuse that root.

```powershell
# Inputs from Master's build receipt; $root must not exist yet.
$root = 'C:\DQIX\acceptance-01'
$freshExe = 'C:\path\from\Master\DQIXAssetExplorer.exe'
$rom = 'D:\roms\dqix.nds'
$expectedVersion = '1.0.0+<commit>'
$acceptedCheckpoint = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json'

# 1. COPY, 2. PREPARE, 3. HEADLESS CHECKS: Invoke-DqixAcceptance.ps1 performs
# these three phases in this order on the one fresh root: copy the exe alone to
# $root\app, run -Prepare into $root\ws (up to 120 minutes), then run all
# headless A4 checks and write $root\evidence\headless-results.tsv. It exits
# non-zero on any failure.
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixAcceptance.ps1 `
  -ExePath $freshExe -RomPath $rom -Root $root -ExpectedVersion $expectedVersion -AcceptedCheckpoint $acceptedCheckpoint
if ($LASTEXITCODE -ne 0) { throw 'Headless acceptance failed; record results and stop.' }

# 4. ON-SCREEN CHECKLIST WITH JAY (only after the headless script exits 0).
$app = Join-Path $root 'app\DQIXAssetExplorer.exe'
$ws = Join-Path $root 'ws'
# 4a. Launch the main window on the prepared workspace and walk section 4
# items 1-7 in order (A4-02, A4-05..A4-21, A4-23..A4-28, A4-31, A4-37, A4-38
# screen parts). Close the window with X; -Wait returns after close.
Start-Process -FilePath $app -ArgumentList @('-Workspace', $ws) -Wait

# 4b. A4-03 windowed refusal: open the corrupt scratch workspace, observe one
# plain dialog, click OK, confirm exit 2.
Start-Process -FilePath $app -ArgumentList @('-Workspace', (Join-Path $root 'scratch\corrupt-workspace')) -Wait

# 4c. A4-24 protected destinations: launch with the ROM named by -RomPath,
# close; then launch with -Prepare on the prepared workspace, close. In both
# windows attempt exports into the ROM parent folder, a subfolder there, the
# exact ROM, workspace/build, app folder, prepared build, and another same-drive
# folder (that last folder must stay allowed).
Start-Process -FilePath $app -ArgumentList @('-Workspace', $ws, '-RomPath', $rom) -Wait
Start-Process -FilePath $app -ArgumentList @('-Workspace', $ws, '-Prepare', $rom) -Wait

# 4d. Confirm no viewer process remains, then write $root\result.md from
# section 5 with PASS/FAIL/BLOCKED/NOT TESTED for all 38 IDs.
Get-Process -Name DQIXAssetExplorer -ErrorAction SilentlyContinue
```

## 3. Full A4-01..A4-38 split

Legend: H = headless (script or exact command); S = on-screen only; B = both.
The "Record" column is the result to write in `result.md`: PASS / FAIL /
BLOCKED / NOT TESTED, with the evidence file or observation.

| ID | Mode | Status now (2026-12-16) | Action / exact command | Expected observation | Record |
| --- | --- | --- | --- | --- | --- |
| A4-01 | H | Needs the fresh exe (dry-run matched -Version format, path and SHA-256; copy-alone check waits for the fresh portable exe) | Script `A4-01`: copy exe alone, run `-Version` | Exit 0; `DQIX Asset Explorer 1.0.0+<commit>`; `path` is the copied exe; `sha256` matches file hash/receipt | |
| A4-02 | B (S primary) | Needs Jay's screen after the fresh exe (open window; check All Files, title/nav/workspace, folder-picker record and no new file beside exe) | Script `A4-02` checks the exe folder after headless runs. On screen: start `& $exe -Workspace $ws`; observe window; close; compare exe folder snapshot; if the folder picker was used, check `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` | Window opens to All Files without error dialog; title/nav/status identify the workspace; no new file beside exe; picker choice is stored in `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` (documented user-data record), never beside the exe; an older beside-exe record is still read | |
| A4-03 | B (H primary) | Passes headless now (dry-run: missing workspace and corrupt checkpoint exit 2, plain sentence); windowed dialog needs Jay's screen (launch corrupt scratch workspace, see one plain dialog and exit 2 after OK) | Script `A4-03`: `-ValidateOnly` with missing workspace and with corrupt checkpoint JSON in scratch roots. On screen: launch the corrupt scratch workspace in a window if testing windowed wording | Both headless refusals exit 2 with one plain sentence naming path/problem and next step, no stack trace, no crash dialog, and corrupt checkpoint writes workspace `Diagnostics\refusal.txt`; windowed startup shows the same plain sentence in one dialog and exits 2 after OK (record observed windowed result; do not claim it without observing) | |
| A4-04 | B | Needs the fresh exe (headless open timing on fresh workspace); Jay's screen for loading view, close and Task Manager | Script `A4-04`: time `-ValidateOnly` open. On screen: start the windowed app on the prepared workspace, watch startup/first section, close, check Task Manager | Existing prepared workspace opens without a folder picker; loading/status feedback is visible; no lingering `DQIXAssetExplorer.exe` after close; record times | |
| A4-05 | S | Needs Jay's screen after the fresh exe (fresh profile: All Files default, heading, shared filters hidden, All Files controls visible) | Start `& $exe -Workspace $ws` with no saved layout (fresh profile/root) | Active section is **All Files**; heading includes `All Files - searchable catalog and export`; shared Textures/Sprites filters hidden; All Files search/filter controls visible | |
| A4-06 | S | Needs Jay's screen after the fresh exe (reopen with saved layout: All Files default and one-click navigation) | Close once to save layout; or with a saved `shell-layout.json` pointing to another section, reopen; then click All Files in the left nav | All Files on every launch is intended per Jay (R6, not a defect); record the observed All Files default with a saved layout; one click reaches other sections | |
| A4-07 | B | Needs the fresh exe (A4-35/A4-36a inventory counts); Jay's screen to inspect All Files status, page label and row details | Script `A4-35`/`A4-36a` checks inventory and counts. On screen: inspect status on All Files | Canonical inventory: status names `universal-inventory.json`, 104,031 entries and unknown/wrapper-only/refused counts; page label starts `1-500 of 104031`; 209 pages; row details show id/path/format/size/hash/status | |
| A4-08 | S | Needs Jay's screen after the fresh exe (launch scratch workspace with no inventory: check path/workspace message, Build inventory visibility, no blank page) | Point at a scratch workspace with no `UNIVERSAL_INVENTORY\universal-inventory.json`; launch with `-Workspace`; also try without `DQIX_ROM`/`DQIX_ROM_PATH` | Status names exact expected path and workspace; `Build inventory...` appears only with a ROM in the session; without ROM the message says how to prepare/set a workspace; no blank page | |
| A4-09 | S | Needs Jay's screen after the fresh exe (click Build inventory... with ROM in session; observe progress and result) | On missing-inventory scratch workspace with `DQIX_ROM` set to the ROM, click `Build inventory...` (only if offered) | Progress off UI thread; then inventory loads or a failure names the expected file; record click and result; do not claim pass if not clicked | |
| A4-10 | S | Needs Jay's screen after the fresh exe (click paging, open container, Parent folder/All entries, select row, Show bytes) | In All Files click `>`, `<`, `>\|`, `\|<`; open a container row; use `Parent folder`/`All entries`; select a row and click `Show bytes` | Page label and rows update; nested rows and breadcrumbs show path; parent/all returns; selection details and bounded hex work | |
| A4-11 | S | Needs Jay's screen after the fresh exe (type Search, test filters, click Reset filters, type no-match) | Type in Search; test category, format, extension, container, status, extraction, Unknowns only; click Reset filters; type a no-match query | Rows/status update responsively; filters work; Reset restores all; no-match shows `No entry matches the current scope and filters.` or equivalent | |
| A4-12 | S | Needs Jay's screen after the fresh exe (find REFUSED/WRAPPER-ONLY/UNKNOWN rows; check markers, reasons and raw hex) | Find refused/wrapper-only/unknown rows; check markers, details, reasons, and hex on a refused row | `[REFUSED]`/`[WRAPPER-ONLY]`/`[UNKNOWN]` markers and reasons visible; details do not pretend decoding; raw hex works where available | |
| A4-13 | S | Needs Jay's screen after the fresh exe (walk every left-nav entry/menu; check active mark, Battle UI label and extra families) | Walk every left-nav entry and menu item; note active marking and labels | Reachable sections: Textures, Sprites, Maps, Models, Fonts, Symbols/Battle UI, Audio, Player Preview, All Files, Text, Animations, Movies plus Gameplay, Packages, Game fonts, Research (C3); active visibly marked; record label mismatches C2/C4, no duplicate stale sections | |
| A4-14 | S | Needs Jay's screen after the fresh exe (double-click/Enter/Open in viewer on supported rows; try an unsupported row) | From All Files open supported rows (font, cell, minimap, collision, movie, script/table, texture, model) via double-click, Enter, Open in viewer; try an unsupported row | Supported rows open matching panel; unsupported rows show precise `No panel for this format yet (...)` reason; no crash or generic fallback | |
| A4-15 | S | Needs Jay's screen after the fresh exe (set All Files filters/search/page/breadcrumb, open viewer, return; switch sections) | Set All Files filters/search/page/breadcrumb, open a viewer, return to All Files; switch sections and return | All Files scope, filters, search, page and breadcrumbs preserved; each section's state preserved where designed; record any reset | |
| A4-16 | S | Needs Jay's screen after the fresh exe (inspect controls/labels/placement; tab through each viewer) | In each viewer inspect selection/search/export controls, enablement, placement, labels; tab through controls | Clear selection/nav/search/export set; controls appear only when applicable; keyboard focus/tab order usable; record naming differences C2/C4 | |
| A4-17 | S | Needs Jay's screen after the fresh exe (select items in listed viewers; check identity fields and long paths) | Select items in Textures, Sprites, Maps, Models, Fonts, Audio, Text, Animations, Movies, All Files | Name/id, source path, format, size/hash or status visible in same readable region; long paths readable or available in details/tooltip | |
| A4-18 | S | Needs Jay's screen after the fresh exe (trigger load/build/batch/export; watch progress/Cancel; close during export) | Trigger inventory load, inventory build, batch extraction and an export; watch progress/status; attempt close during export | Progress/status shown; UI responsive; Cancel visible/works; closing waits or cancels instead of silently losing work | |
| A4-19 | S | Needs Jay's screen after the fresh exe (select up to 500 rows, Extract selected..., click Cancel during batch) | In All Files select up to 500 rows, Extract selected..., pick a fresh empty folder, click Cancel during batch | Progress bar/Cancel visible; completed files and manifest rows kept; no temp/partial leftovers outside chosen folder; status reports written/failed/cancelled counts | |
| A4-20 | S | Needs Jay's screen after the fresh exe (probe missing/unreadable/read-only/existing/protected/junction errors in UI; check wording/no stack) | Probe missing file/folder, unreadable JSON/inventory, wrong hex offset/length, read-only folder, existing destination/file, protected destination, junction path | Each failure names path/problem and next action in plain wording; no stack trace in UI; app stays open for recoverable errors | |
| A4-21 | S | Needs Jay's screen after the fresh exe (trigger empty search/section/unavailable Fonts/Packages/Game fonts/missing data) | Trigger empty search, empty/unavailable section, unavailable Fonts/Packages/Game fonts, missing prepared data | Useful explanation and next step, not blank pane or silent failure; check Symbols/All Files/attachments | |
| A4-22 | B (H primary) | Passes headless now (dry-run: -DiagnosticProbe exit 11, Diagnostics\startup-error.txt inside scratch workspace); optional windowed probe not needed | Script `A4-22`: `-DiagnosticProbe -Workspace <scratch diag ws>`. Optionally probe windowed crash in a scratch root | Exit 11; `<scratch>\Diagnostics\startup-error.txt` exists with forced-crash stack; no `startup-error.txt` beside exe; document `%LOCALAPPDATA%` fallback only when no workspace exists | |
| A4-23 | S + H snapshot | Passes headless now (A4-28 snapshot dry-run); Jay's screen to export every family to fresh folders and inspect destinations/basket retry | Script snapshot checks `A4-28`; on screen export from All Files single/batch, texture/sprite, font, model, map, audio, movie, GLTF, text, research; record each destination; after a hard-kill basket attempt, retry the same destination | Every export writes only under the folder selected; status names destination/result; no files beside exe, Desktop, Documents, system TEMP or LocalAppData except the documented user-data workspace-choice record, diagnostics and self-test fallback; stale basket partial is swept on the next export attempt for that destination; record ROM-folder result under A4-24 | |
| A4-24 | S | Needs Jay's screen (headless rule closed by Test-DqixExportDestination.ps1 33 PASS; launch with -RomPath and separately -Prepare; attempt exports into ROM folder/subfolder/exact ROM/workspace/build/app folder/prepared build and another same-drive folder) | Launch with `-RomPath <rom>` (and separately with `-Prepare <rom>`) and attempt exports into the ROM folder, a subfolder inside it, the exact ROM file, prepared workspace/build, application folder and prepared build from the relevant UI; also try another folder on the same drive | Workspace, prepared build and application folder are refused with protected-location wording naming path; exact ROM file is refused; the ROM's parent folder and destinations inside it are refused when the ROM is named by `-RomPath` or `-Prepare`; another folder on the same drive is allowed unless inside another protected root (R3 decision implemented; permanent rule tests in `Test-DqixExportDestination.ps1`) | |
| A4-25 | S | Needs Jay's screen after the fresh exe (export twice to same folder/duplicate filename with sentinel; check refusal/no overwrite) | Export once into an empty folder, again into same folder / duplicate filename; keep a sentinel file | Refusal says folder/file already holds content; no overwrite; hash/timestamp of first file unchanged; sentinel untouched | |
| A4-26 | S | Needs Jay's screen after the fresh exe (extract one row, batch rows, inspect manifest, try >500 rows) | In All Files extract one row, then batch rows; inspect files and `extraction-manifest.txt`; try >500 rows | Single file size/SHA matches and status reports success; batch uses relative paths + manifest with hash/resource id per line; duplicate basenames do not overwrite; >500 refused with limit | |
| A4-27 | B (H part + S) | Needs Jay's screen after the fresh exe (cancel/fail export, inspect destination and <ws>\Staging, run success export) | Script checks self-test/temp snapshots; on screen cancel/fail an export and inspect destination and `<ws>\Staging`; run a successful export | On cancel/failure, no misleading complete result: kept files match manifest, no staging leftovers in workspace/selected destination after success; progress/status reports counts and hash verification; report any `INCOMPLETE.txt`/manifest behavior observed | |
| A4-28 | B (H snapshot + S) | Passes headless now (dry-run: no new DQIX names outside fresh root on a quiet host); Jay's screen to inspect <ws> runtime/preferences/staging and try junction/UNC | Script `A4-28` snapshots after runs; on screen inspect `<ws>\Runtime`, `VIEWER_USER_DATA`, `UNIVERSAL_INVENTORY`, `Staging` and `workspace.json` after a preference save; try a junction/UNC destination | Writes stay inside selected workspace (`Runtime\tools`, `Runtime\bundle`, `Runtime\code`, `Runtime\contract`, `VIEWER_USER_DATA`, `UNIVERSAL_INVENTORY`, staging); both viewer preferences live in `workspace.json` `Preferences` when the contract exists; `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` is the documented first-run choice record; no other outside writes; junction/UNC paths refused | |
| A4-29 | H | Needs the fresh exe (copy single exe alone to empty folder; Release compile folder needs sibling DLL/deps/runtimeconfig) | Script `A4-29`: copied single exe alone in empty folder, run `-Version` | No runtime/DLL/deps dialog; no .NET SDK/Git/repo/network needed; no sibling DLL/deps/runtimeconfig required | |
| A4-30 | B (H primary) | Needs the fresh exe (headless tool hashes/materialization after fresh prep); Jay's screen for notices/labels and missing-tool refusal | Script `A4-30`: check tools hashes/contracts/code after preparation; on screen check notices/license files and clear failure if tool missing | `apicula.exe` and `ffmpeg.exe` in `<ws>\Runtime\tools` match pinned hashes; contract JSON and helper code materialized; licenses/third-party notices present; ffmpeg from PATH not used; Apicula failure refused clearly | |
| A4-31 | S + recording | Needs Jay's screen after the fresh exe (record OS/DPI/free space/write permission/long path; try read-only/unsupported path) | Record OS/DPI, free space, write permission on workspace, long path behavior; try read-only/unsupported path | Confirm Windows 10/11 x64, per-monitor DPI, long-path awareness, ~4 GB disk, write requirement; read-only/unsupported paths get clean refusal; record missing runtime requirement | |
| A4-32 | H | Needs the fresh exe (fresh prepared workspace: -ValidateOnly and -SelfCheck; dry-run confirmed -Version format) | Script `A4-32`: `-Version`, `-ValidateOnly`, `-SelfCheck` | `-Version` commit/hash matches receipt; `startup ok (Ready)`; `SELF-CHECK: all sections opened`; no `FAIL` text; exit 0 | |
| A4-33 | H + S | Needs the fresh exe (full run creates fresh root/logs snapshots; dry-run confirmed snapshot logging; observer records before/after) | Script creates fresh root and logs snapshots; observer records before/after exe folder, Desktop, Documents, LocalAppData, Temp, ROM hash, accepted-workspace checkpoint | New empty root outside repo; no existing DQIX process; snapshots recorded; no accepted workspace touched | |
| A4-34 | H | Needs the fresh exe (verify fresh exe receipt/hash/version and ROM hash/read-only; dry-run confirmed -Version format) | Script verifies exe hash/version and ROM hash/read-only state | Exe hash/version match receipt; ROM size/hash match and remains read-only | |
| A4-35 | H | Needs the fresh exe (fresh -Prepare with approval; 12 executed stages, 16,026 assets/21,042 occurrences, validation) | Script `A4-35`: fresh `-Prepare <rom> -Workspace <ws> -NoOpen` | Exit 0; `Complete: True`; no `INCOMPLETE.txt`; 12 executed stage receipts (no reused donor); `Status: validated`, `ArtifactValidated: true`, 16,026 assets / 21,042 occurrences; inventory exists; record actual counts and any difference | |
| A4-36 | H | Needs the fresh exe (fresh prepared workspace: PerformanceProbe, ConverterProbe, MovieBatch, MoviePlay) | Script `A4-36a/b/c`: `-ValidateOnly`, `-SelfCheck`, `-PerformanceProbe`, `-ConverterProbe`, `-MovieBatch`, `-MoviePlay` | Validate/SelfCheck exit 0 as A4-32; PerformanceProbe exit 0 with fixed metrics (`PERF\|` lines; window-only metrics may be `not measured: needs window`); ConverterProbe finds tools; MovieBatch 6 of 6 MP4 with reference hashes and `staging leftovers: 0`; MoviePlay 1,196 frames at 12 fps in about 100 s (not ~6 s) | |
| A4-37 | S | Needs Jay's screen (fresh workspace: window/All Files 104,031 rows/209 pages, hex/detail/search/filter/unknown/refused, extract/hash, viewer routing, Movies ~100 s, Fit/Fill/1:1, splitter, Export 256x192/768x576, clean close) | With Jay/observer on the fresh workspace, start `& $exe -Workspace $ws` and complete sections 3.1-3.6 (A4-02..A4-31): window, All Files, hex/detail/search/filter/unknown/refused, extract/hash, viewer routing, Movies ~100 s, Fit/Fill/1:1, splitter persistence, Export selector `256x192`/`768x576`, clean close | Every item observed or marked NOT TESTED; do not promote headless results; record screenshots/notes and every failure with A4 ID | |
| A4-38 | H + S | Needs the fresh exe (full hashes/snapshot/result.md; dry-run A4-38-dry exe unchanged and 0 processes); Jay's screen to confirm no process after close | Script `A4-38` checks exe/ROM/accepted hashes and no DQIX process; observer confirms isolation snapshot after closing the window | Exe and ROM hashes unchanged; accepted workspace unchanged; no new files beside exe in Desktop, Documents, LocalAppData or Temp except documented workspace paths, the documented `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` folder-picker record, documented diagnostics/self-test fallback or user-chosen export; no DQIX process left; write `result.md` with PASS/FAIL/BLOCKED/NOT TESTED per ID and keep logs | |

## 3a. R1-R5 closed by permanent tests (2026-12-16)

| Item | Permanent evidence (this branch) | Result | Still on-screen |
| --- | --- | --- | --- |
| R1 user-data workspace record and beside-exe fallback | `tests/v1-01/Test-DqixWorkspaceContract.ps1`: 99 PASS checks, including user-data `workspace.json` write/read shape, beside-exe fallback, real-workspace read-only section and locator compile | Closed by test | Folder-picker click and record check stay in A4-02/A4-28 |
| R2 stale basket partial sweep on retry | `tests/v1-01/Test-DqixExportBasket.ps1`: 99 PASS checks, including retry sweep for existing folder/file destination, untouched neighbor partial and files | Closed by test | Export basket retry observation stays in A4-23 |
| R3 ROM parent-folder protection | `Test-DqixExportDestination.ps1`: 33 PASS checks, including exact ROM, parent and nested refusal, sibling folder allowed, no dirs created, `-RomPath`/`-Prepare` wiring | Closed by test | Protected-destination export attempts stay in A4-24 |
| R4 viewer `Preferences` migration and legacy fallback | `tests/v1-01/Test-DqixWorkspaceContract.ps1`: 99 PASS checks, including optional `Preferences` and legacy `viewer-preferences.json` fallback | Closed by test | Preference save in UI stays in A4-28 |
| R5 plain refusal wording and diagnostics | `tests/qa/Check-DqixRefusalWording.ps1`: 5 of 5 cases PASS (F-05a, F-05b, F-07, R5a missing workspace, R5b corrupt checkpoint); headless `A4-03` dry-run PASS | Closed by test and headless dry-run | Windowed refusal dialog stays in A4-03 |

## 4. On-screen launch and closeout script (Jay/observer)

Run only after the headless preparation has finished (or let the windowed ROM
picker prepare from scratch). Use a fresh root, never Jay's accepted workspace.

```powershell
$exe = '<root>\app\DQIXAssetExplorer.exe'
$ws = '<root>\ws'
Start-Process -FilePath $exe -ArgumentList @('-Workspace', $ws)
```

Check in this order and record each A4 ID as you go:

1. Window opens without error; default section **All Files** (A4-02, A4-05,
   A4-06).
2. All Files inventory count/page/status; search/filters; unknown/refused rows;
   hex; single/batch extraction and Cancel (A4-07..A4-12, A4-18, A4-19,
   A4-25..A4-27).
3. Left navigation and menu: every section, Symbols/Battle UI and the extra
   families, active mark, viewer routing from All Files, unsupported-row
   wording, state preserved on return (A4-13..A4-17).
4. Empty/error/recovery states and attachment-unavailable cases (A4-03
   windowed refusal dialog on a corrupt scratch workspace, A4-08, A4-20,
   A4-21).
5. Export every family into a fresh user folder; inspect the folder, exe
   folder and workspace; test protected destinations, existing destinations,
   junction/UNC (A4-23, A4-24, A4-28). For A4-24 launch with `-RomPath <rom>`
   and separately with `-Prepare <rom>`, then attempt exports into the ROM
   parent folder, a subfolder below it, the exact ROM, the workspace/build,
   the app folder, a prepared build, and another folder on the same drive
   (that last folder must stay allowed).
6. Movies: play, observe pacing (~100 s for TD), Fit/Fill/1:1, splitter
   persistence, export selector `256x192`/`768x576`, clean close (A4-16,
   A4-37).
7. After close: check Task Manager for leftover `DQIXAssetExplorer.exe`, hash
   the exe/ROM, compare snapshots, and write `result.md` (A4-33, A4-34,
   A4-38).

## 5. Result record

Create `<root>\result.md` (or a lab notebook entry) with a table of all 38 IDs
and columns: `ID | Result | Evidence (file or observation) | Notes`. Allowed
results are `PASS`, `FAIL`, `BLOCKED`, `NOT TESTED`. Keep:
`<root>\evidence\headless-results.tsv`, `*.out.txt`, `*.err.txt`, the on-screen
notes/screenshots, and the before/after hashes. Do not mark A4-37 or any S-only
item pass from headless evidence.
