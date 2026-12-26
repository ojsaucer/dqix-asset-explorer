# Independent final acceptance, candidate 0a822d4 (Agent 4, 2026-12-25)

Candidate: `release/v1.0-integration` head
`0a822d4863bc03797924ee70a099331ec4aac07b`, then docs commit
`a1d8d1a6cd2832eb86f3a0d8b949f58343466e8d` (BUILD-RECEIPT, STATUS, closeout).

Exe validated: `C:/ci/artifacts/DQIXAssetExplorer-0a822d4863bc.exe`,
301,228,886 bytes, SHA-256
`9b63231e488b972863d429aed6715eca150555eb5468eb52203ac124fb2600a3`,
ProductVersion `0.8.0+0a822d4863bc.0a822d4863bc03797924ee70a099331ec4aac07b`,
FileVersion 0.8.0.0.

**Release recommendation: acceptable for release on every check I could run
(no failing check at 100% scaling; all 19 suites I re-ran pass). One open
defect stands at 150% scaling on a 1366x768 screen (D-1), measured before the
host dropped to 100%; Jay's 150% window check and the manual items below
decide it. I did not see a visible window at any time.**

Host notes (read first):

- I was not allowed to open the Explorer window on Jay's screen, so every
  product observation here is headless (exe headless modes, in-process tests
  with off-screen forms, and the product's own off-screen `-SelfTest`
  pictures). WAC rows that need a visible window are NOT RUN (section
  Remaining).
- The session display changed by itself during my run: the 19:03-19:14
  headless batch drew and measured at 150% (1920x1080, DPI 144); at 19:19
  `GetDpiForSystem` was 96 and the screen 1280x720. I did not change display
  or session settings. All suite runs (from 19:17:25) and later checks ran at
  100%. The 150% results below cannot be re-run by me.
- No product source was changed. Read-only worktree
  `C:/Users/johnn/Desktop/dqix-wt/agent4-final-0a822d4` (detached at 0a822d4)
  ran the suites and compiled the product classes my converted-export harness
  drives. My own harness scripts live under `J:/v1-final-0a822d4-2026-12-25/`.
- Evidence: `J:/v1-final-0a822d4-2026-12-25/` and text copies under
  `docs/workbench/evidence/phase4-rc-0a822d4-2026-12-25/` (no pictures, no
  ROM-derived files committed).
- QA workspace used: `C:/Users/johnn/AppData/Local/Temp/q4-wac2-ws/ws/a5bbe96f69256d97`
  (build `b-251d452f2153`). ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`,
  268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.

## Completed

- Verified exe size, SHA-256, version strings by my own check; `-Version` on
  the artifact and on a lone copy in an empty temp folder; no side file
  written; `dist/artifact.json` and `dist/DQIXAssetExplorer.exe` hash agree.
- Read the gate log `gate-0a822d4.log` (host JAY, 18:15:26-18:26:38,
  EXIT=0, 671,204 ms, "all 151 ROM-free readiness suites completed with 15
  skip report(s); 12 suite(s) logged skipped") and `BUILD-RECEIPT.md` at
  a1d8d1a. I did not re-run the full gate.
- Checked the remotes: `origin` and `gitlab-dqix`
  `refs/heads/release/v1.0-integration` = a1d8d1a.
- Audited the test diffs `24d3836..0a822d4` (6 test scripts, 7 source files,
  `helper-port-drift.json`).
- Re-ran 19 test suites in the 0a822d4 worktree (list and counts under
  Measurements; all pass; one suite needed one dataset number adapted, D-5).
- Ran the exe headless: `-Version`, lone copy, `-ConverterProbe`,
  `-PerformanceProbe`, `-GameplayProbe`, `-ShellProbe` (1350x850 and 980x650
  off screen), `-Gltf` on the D4 input, full `-SelfTest` (46 pictures),
  `-ValidateOnly` and `-SelfCheck` on the prepared data root, and the plain
  refusal checks (`Check-DqixRefusalWording.ps1`, 6 of 7 pass).
- Checked the converted-export path on real rows against the compiled
  0a822d4 product code: `Export converted...` button, Export-menu catalog and
  label, details-panel line for a supported row and a refused row, all 13
  resolved converters on real rows (single export + `provenance.json` +
  file hash check, no `.dqix-partial-*` left), batch export (6 rows, 5
  `.converted` folders, 1 refusal, `converted-export-manifest.txt`), repeat
  export refusal for single and batch.
- Ran the first-time-user walk headless on the exe and read the walk from the
  product-rendered pictures and `Test-DqixStartScreen.ps1` (16 checks).

## Verified

### Test assertions (task 1)

`git diff --numstat 24d3836 0a822d4` changed 6 test scripts (no other test
file): `Test-DqixModelThumbnails.ps1` (+9/-0), `Test-DqixModelViewportResize.ps1`
(+9/-0), `scripts/Test-DqixModelAutoLoad.ps1` (+9/-0),
`scripts/Test-DqixNavigationDpi.ps1` (+4/-0),
`scripts/Test-DqixGameplayData.ps1` (+10/-4),
`scripts/Test-DqixPlayerStage0Assembly.ps1` (+26/-3).

- The three DPI scripts add the same 9-line harness block before any control
  exists (`SetProcessDpiAwarenessContext(-1)` and
  `SetCompatibleTextRenderingDefault($false)`). No assertion added, changed
  or removed.
- `Test-DqixNavigationDpi.ps1` adds one new assertion only (`File > All Files
  retries the already-shown page in place when it is not loaded`,
  `LoadAttempts -gt before`). Nothing removed.
- `Test-DqixPlayerStage0Assembly.ps1`: 3 existing Assert lines kept and
  strengthened (they now also require the evidence text to name `0x21e5870` /
  `0x21fdcef` / `missing dependency` / `d_s009` / `p_s009` / `d_m304`), plus
  2 new layout assertions at 1350x850 with 1.5x font. Nothing removed or
  weakened.
- `Test-DqixGameplayData.ps1`: one assertion deliberately replaced. Removed:
  `the bounded grid accessibility reports no row children and no next sibling`
  (`GetChildCount() -eq 0`, no child 0, no Next). In its place, 4 assertions
  (1..64 visible row children, the row exposes 10 typed cells with header
  names and values, row navigation stops at the window edge, the table has no
  next sibling). The comment block above it was rewritten to match. This is
  part of the bounded row accessibility change in `DqixGameplayData.cs`
  (`AccessibleRowLimit = 64`, `AccessibleFallbackRows = 8`), not an
  unexplained relaxation: the old test required zero rows; the new test
  bounds rows to 64, requires their cells, and forbids walking past the
  window. DataGridView row tree is still not exposed.
- No other assertion changed or disappeared in the four scripts the task
  named. Raw diff: `docs/workbench/evidence/phase4-rc-0a822d4-2026-12-25/test-assertion-audit/`.

### Exe identity (task 2)

Own check: 301,228,886 bytes; SHA-256 `9b63231e...2600a3`; ProductVersion
`0.8.0+0a822d4863bc.0a822d4863bc03797924ee70a099331ec4aac07b`; FileVersion
0.8.0.0. `-Version` on the artifact: exit 0, 3.7 s, prints its own path, SHA-256
and version. Lone copy in an empty temp folder: exit 0 (direct run
`lone-exit=0`), prints its own path and hash, folder holds only the exe before
and after. `dist/artifact.json` (Commit 0a822d4, Bytes 301228886, Sha256
9b63231e..., VersionReport 0.8.0+0a822d4...) agrees; `dist/DQIXAssetExplorer.exe`
has the same SHA-256. `-ConverterProbe` and `-ValidateOnly` with no
`-Workspace` resolve a default workspace `C:/Users/johnn/Desktop/1TestBuild`
(no DQIX_WORKSPACE variable is set in process, User or Machine env; the
folder exists); note D-7.

### Suites re-run at 0a822d4 (all pass)

| suite | result | time |
|---|---|---|
| allfiles-synthetic | PASS 497 checks | 30.5 s |
| startscreen (`Test-DqixStartScreen.ps1`) | PASS 16 checks | 3.1 s |
| gameplaydata | PASS 56 checks | 16.7 s |
| modelfviewport | PASS 159 checks | 103.3 s |
| modelautoload | PASS 302 checks | 60.7 s |
| modelthumbs | PASS 190 checks | 17.3 s |
| navigationdpi | PASS 34 assertions | 36.6 s |
| playerstage0 | PASS 146 statements | 11.8 s |
| releasesafety | PASS 136 checks | 17.7 s |
| buildidentity | PASS 4 checks | 2.6 s |
| packagedstartup | PASS (dependency closure verified) | 10.0 s |
| exportdestination | PASS (single write, repeat refused) | 3.0 s |
| exportsafety | PASS 22 checks | 3.1 s |
| allfilesbrowser | PASS 213 assertions | 20.8 s |
| modelviewercontrols | PASS 46 checks, 0 failed | 259.4 s |
| exportthroughput | PASS 11 assertions, 38.3 ms/asset | 30.7 s |
| converteddef | PASS 132,552 checks; rows 104,031; yes 95,564; no 739; not_run 0; n/a 7,728; package_yes 8,191; preview_yes 8,191 | 76.8 s |
| containers (`tests/agent4/Verify-DqixContainerIndependent.ps1`) | PASS 369 checks (adapted precondition, D-5) | see log |
| allfiles-real (`Test-DqixAllFilesPage.ps1`, real data) | PASS 502 checks | 131.3 s |

The ledger numbers from `converteddef` equal the prompt's ledger counts
(95,564 / 739 / 7,728) and the All Files real counts equal the baseline
(total 104,031; unknown 8,574; wrapper-only 504; refused 309; 209 pages; 500
rows/page). Note that the DPI-pinned suites ran at a 100% host, so they show
no regression at 100% but do not by themselves prove the 150% case.

### Converted export (task 4)

Real inventory, compiled 0a822d4 product code, off-screen form hosting the
real `Dqix.Working.AllFilesPage`; 27 PASS lines, 0 FAIL
(`converted/converted-check-results.tsv`).

- Button: `ExportConverted` exists, text `Export converted...`, disabled with
  no selection, enabled on a converted-capable row; the button is page-hidden
  and the Export menu owns it: `IsPageHidden('ExportConverted')` true,
  `MenuLabel('ExportConverted','Export converted...')` = `Export converted...`,
  `IsExportButton` true, and `EnabledExportButtons(page)` returns
  `ExtractSelectedFiles, ExportConverted` on the capable row. The viewer
  builds one `ExportMenu_<Name>` item per enabled export button with
  `MenuLabel(...)` and `TriggerExportControl` on click (source read at
  `DqixTextureViewer.cs` 11075-11094). NOT RUN: opening the Export menu in a
  visible window and clicking the item.
- Details panel: for `fat:1475!34!1` the line reads
  `Converted export: animation clip, LZ10-aware with map BTA0 decoder (JSON) [animation-clip]`;
  for refused row `fat:6457!39` it reads
  `Converted export: none - No confirmed converted export route for family
  "minimap-manifest" and format "MBK".` and `CanExportConverted` is false.
- Converter matrix: `ResolveExportRoute` over 104,031 real rows resolves 13
  converters, not 12: animation-clip, bcfg-clips, bncg-tile, bnsc-screen,
  code-array, mes-sheet, nat-string, nat-table, ncgr-cells, nds-banner,
  screen-layer, tdata-section, text-table. (The test script
  `Test-DqixAllFilesPage.ps1` `routeCases` lists 12 and omits `nat-table`,
  which is proved by the data-table dispatch proof.) A real row passed for
  every one of the 13: single export wrote the files plus `provenance.json`
  (Kind `dqix-converted-export`, ResourceId, Converter, SourceSHA256 = row
  SHA-256, Files with name/bytes/SHA-256 all matching on disk), no
  `.dqix-partial-*` folder left. `bncg-tile` passed on the 68th real candidate
  after 67 honest refusals ("Ambiguous palette bank binding ... 16 banks",
  "Missing or ambiguous BNCL palette pairing"); `ncgr-cells` passed on
  `fat:103!0` (16 cell PNGs).
- Batch: 6 rows (code-array, screen-layer, animation-clip, text-table,
  tdata-section, one refused MBK row) -> Total=6 Written=5 Refused=1 Failed=0
  Cancelled=no; 5 folders `<SafeRelativePath>.converted` each holding
  `provenance.json`; manifest header `Kind=dqix-converted-export-batch`,
  Destination, Status=complete, Total=6, Written=5, Refused=1, Failed=0,
  Cancelled=no; 5 `PASS` lines and 1 `REFUSED` line naming the row and the
  reason. Repeat batch into the same folder: Written=0, Failed=1, message
  `Export refused: "... already holds files; choose an empty folder."`.
  Repeat single export: refused, `already holds files`.
- Refused single export writes nothing (folder not created).
- NOT RUN: clicking `Export converted...`/the menu item in the viewer, and
  the folder-browser dialog that follows (needs a visible window and a click).

### Refusal wording (WAC-05 support)

`Check-DqixRefusalWording.ps1` against the artifact (headless exe modes):
6 of 7 cases pass with one plain sentence and exit 2: read-only export
destination, used export destination, damaged model, missing workspace at
startup, corrupt checkpoint at startup (with `Diagnostics/refusal.txt`), and
non-private cache. Case F-03 (unreadable `prepared-workspace.json`) fails,
see D-2. NOT RUN: windowed refusal dialogs.

### WAC-01 to WAC-12

| item | result | evidence / reason |
|---|---|---|
| WAC-01 exe | PASS | own SHA-256/size/version, `-Version`, lone copy, receipt and `dist/artifact.json` agree, commit 0a822d4 named in version, not 90af26dd |
| WAC-02 All Files | PASS (headless scope) | real page 502 checks: 104,031 entries, 209 pages, load 5,828 ms; browser 213; synthetic 497; probe pictures 1350x850 and 980x650 "no clipping found". NOT RUN: real clicks in a visible window |
| WAC-03 inspect/raw export | PASS (headless scope) | All Files page details/hex/range/extract checks in the 502/497/213 suites; exportdestination 33; exportsafety 22. NOT RUN: Show bytes, range error, Extract single in a visible window |
| WAC-04 27 families | PASS (routing and reader scope only) | containers 369 (NARC 6,049; PAC 466; CountOffset 5/85; GPC1 2 + 4 child NARC); All Files route checks; `-Gltf` d4 output same hashes as a5ace9f (gltf 2,243 B, bin 10,472 B, 1 of 1 mesh textured); gameplayprobe 110 tables / 6,451 rows. NOT RUN: opening the 27 representatives in a visible window |
| WAC-05 unsupported/refusals | PASS (headless scope; one wording defect D-2) | markers/reasons/hex and named refusals in All Files suites; converted-refusal line names reason; refusal wording 6/7; no dead end found in headless paths. NOT RUN: windowed dialogs and wording |
| WAC-06 nested containers | PASS (with D-5 precondition adapted) | 369 checks include NARC/PAC/CountOffset/GPC1 routing, 5 samples, 82 members, 20 extracted, scan cache. The shipped verifier fails on the dataset file count first (D-5). NOT RUN: opening nests in a visible window |
| WAC-07 batch export | PASS (headless scope) | exportdestination 33, exportsafety 22, All Files page single/batch/cancel/manifest/duplicate/limit checks, throughput 11. NOT RUN: the same actions by click in a visible window |
| WAC-08 100/125/150% scaling | PARTIAL / NOT RUN (physical) | NOT RUN: changing scaling to 100/125/150% and sign-out (display change, Jay). At 150%, before the host changed, the product's own `-SelfTest` failed its two 1366x768 texture-preview checks (D-1); 1920x1080 rows passed at 150%. At 100% all re-run DPI suites pass (navigationdpi 34, modelfviewport 159, modelautoload 302, modelthumbs 190, playerstage0 146) |
| WAC-09 resize/cancel/switching | PASS (headless scope) | modelviewercontrols 46 (incl. close during playback), navigationdpi 34, playerstage0 146, shellprobe both sizes, All Files Cancel. NOT RUN: resize/restore and repeated viewer switching in a visible window |
| WAC-10 large inventory | PASS (baseline measurements) | real load 5,828 ms, 209 pages, 500 rows/page, full real suite 128.0 s; throughput 38.3 ms/asset; gameplay grid 400 of 6,451 rows held typed. NOT RUN: interactive scroll/search timing in a visible window |
| WAC-11 clean portable | PARTIAL | lone copy `-Version` exit 0, no side file; prepared data root: `-ValidateOnly` "startup ok (Ready)" 48.1 s, `-SelfCheck` "all sections opened" 65.8 s; missing folder one plain sentence exit 2; parent folder still resolves. NOT RUN: fresh-ROM preparation (needs an approved destination, Jay), first visible window from a fresh folder, observation that no dialog appears, close process check |
| WAC-12 final artifacts | PARTIAL | receipt md, `dist/artifact.json`, `dist` exe hash, gate log EXIT=0; packagedstartup, buildidentity 4, releasesafety 136 pass; 0 DQIX processes after all runs. NOT RUN: CI pipeline logs (not on this host; prompt and closeout state 3248487183 and 3248526257 success, not re-read), the packaging verify log, and the final post-GUI-run process/exe/ROM hash snapshot |

### First-time-user walk from a prepared data root (task 5, headless)

What a new user meets, from the product's own renderings and headless runs:

1. Start: the exe runs without a console. With no prepared workspace the first
   window is the workspace picker (RomPicker, title "DQIX Asset Explorer -
   prepare a workspace"): workspace path box with Browse..., ROM path box with
   Browse..., Prepare (disabled until a supported ROM is chosen), Start
   (disabled until a prepared workspace is found), a stage list, a status
   line, Close. `Test-DqixStartScreen.ps1` passes 16 checks (no folder
   browser opens by itself, workspace field and Browse exist, prepared
   workspace reuse, refusals). Picture: `11-first-launch.png` from the 150%
   SelfTest.
2. Prepared data root (QA workspace): the picker status reads
   `Prepared workspace found: <ws> (Start opens it).` and Start opens the
   viewer directly. Headless: `-ValidateOnly -Workspace <root>` printed
   `Cache: ... state=warm`, `Resolved rows: 268, map rows: 268`,
   `startup ok (Ready)` in 48.1 s; `-SelfCheck -Workspace <root>` printed
   `PASS: section opens: ...` for each section and `SELF-CHECK: all sections
   opened` in 65.8 s.
3. All Files: the page shows "All Files - searchable catalog and export",
   filter row, table, progress bar with Cancel, and the status line
   `All Files: loading ... on a worker ...` then `All Files: loaded 104,031
   entries from universal-inventory.json in ... ms; unknown 8,574,
   wrapper-only 504, refused 309.` (probe picture, and the selftest picture
   after load).
4. Dead ends checked: missing folder -> `The workspace folder is not there:
   <path>. Choose a folder that exists, then run again.` (exit 2, no stack);
   wrong level (the parent of the hash folder) -> still finds the prepared
   build and prints `startup ok (Ready)` (no dead end); no `-Workspace` ->
   uses the default `C:/Users/johnn/Desktop/1TestBuild` and prints `startup
   ok (Ready)` (88.6 s, D-7). A refused row never dead-ends: its details line
   says `Converted export: none - <reason>` and the export button stays
   disabled for it.
5. Observations at 150% (not a dead end, but visible): in
   `11-first-launch.png` the picker's intro text is clipped, the status line
   is cut and the Close button is partly outside the drawn form (D-3). In the
   QA workspace the checkpoint points at the old `v1-acceptance` path, so the
   repair status is `Relocated` (D-4).
6. NOT SEEN: any click, dialog or first-run screen in a visible window; the
   picker at 100% scaling.

## Remaining (NOT RUN, with reason)

- Any check that needs a visible Explorer window on Jay's screen: window
  clicks, menu open, dialogs, screenshots at 100%/125%/150%, resize/restore,
  viewer switching, 27 family representatives, nested-container opening by
  click. Reason: hard rule to keep the window off Jay's screen.
- WAC-08 physical scaling changes (100%, 125%, 150%) and sign-out. Reason:
  display change on Jay's host, Jay's manual item. Also the host moved to 100%
  by itself (see Host notes), so the 150% SelfTest failures (D-1) could not be
  re-measured or narrowed.
- WAC-11 fresh-ROM preparation into a new folder. Reason: needs Jay's
  approved destination.
- WAC-12 pipeline logs and packaging verify log: not on this host. Reason:
  only the gate log, receipt md, closeout doc and `dist/artifact.json` are
  local; I read those, I did not re-read CI pipelines.
- The full gate (`Test-DqixPublicReadiness.ps1`): not re-run. Reason: 671,204
  ms at 151 suites; I read its log and re-ran 19 suites.

## Measurements

- Exe: 301,228,886 bytes; `-Version` 3.7 s; lone copy 4.0 s.
- Gate log (read): 151 suites, 139 ran, 12 skipped, 0 failed, 671,204 ms,
  18:15:26-18:26:38, EXIT=0.
- `-ConverterProbe` 4.0 s. `-PerformanceProbe` 83.8 s, measured at 150% with
  light commands of mine concurrent (do not compare as a quiet-host number):
  workspace_open 49,380 ms; startup.checkpoint 538; startup.catalog 3,835;
  startup.library 12,669; startup.area_manifest 26,826; startup.model_options
  3,110; startup.font_bind 776; startup.catalog_hash 1,076;
  startup.catalog_cache_read 2,684; inventory_load 2,775 ms (104,031
  entries); window_cold_start "not measured: needs window".
- `-GameplayProbe` 16.4 s: tables 110; rows 6,451; unknown meaning 0; refused
  tables 0; CSV and JSON identical; panel tables 5; grid 400 of 6,451 rows
  held, typed.
- `-ShellProbe` 81.7 s, off screen: 1350x850 toolbar 67 px, 980x650 toolbar
  130 px (wrapped), status 56 px, both sizes "Problems: no clipping found".
- `-Gltf` d4: 5.2 s; gltf 2,243 B sha `3f32b1f1...`, bin 10,472 B, bundle
  782 B, png 1,395 B; 1 image, 1 material, 1 of 1 mesh textured.
- `-SelfTest` (150%, 1920x1080 session, QA workspace): 480,393 ms; 47 passed,
  3 failed, 1 skipped; 46 pictures. Passed rows include Models, Models
  controls, First launch, Window layout (map view 230 px, inspector 1302 px)
  and the 1920x1080 rows. Failed rows: Workspace Textures (1366x768: 50 px of
  a 160 px preview), Window 1366x768 (46 px of 160 px), Workspace repair
  (Relocated). Skipped: Models (texture binding) (no `-Model`). Compared with
  the a5ace9f run (49 passed, 1 failed, 1 skipped at 100%): the same rows
  passed then (map view 371 px).
- Suites: table above. Real All Files page: load 5,828 ms; 209 pages; 500
  rows/page; total 128,030 ms; counts 104,031 / 8,574 / 504 / 309. Container
  review: scanMs 1,930; cachedPanelMs 1,332; scanCachedMs 1,487;
  inventoryLoadMs 5,150; panelContainers 5,928. Converted export: page load
  5,764 ms; 27 PASS lines; batch 5 written / 1 refused of 6.
- First-run: prepared `-ValidateOnly` 48.1 s; `-SelfCheck` 65.8 s; missing
  folder 0.27 s; wrong level 47.5 s; no args 86.6 s.
- Process check: 0 DQIX processes at the end of the run.

## Defects

D-1 (open, 150% only; WAC-08/09). At 150% display scaling on a 1366x768
screen the product's own SelfTest fails: the texture preview is clipped to
50 px of a 160 px canvas (Window/Textures rows at 1366x768) and the map
preview in the window layout row is 46 px tall (371 px at 100% in a5ace9f).
The toolbar wraps to two rows at 150%. Both rows pass at 1920x1080 at 150%
and the same SelfTest rows passed at 100% for a5ace9f. Measured 19:09-19:17
while the host was at 150%; cannot be re-run now (host at 100%). Pictures:
`J:/v1-final-0a822d4-2026-12-25/evidence/headless/selftest/shots/20-workspace-01-textures-1366x768.png`,
`10-window-layout.png`, `23-window-1366-light.png` (not committed).

D-2 (minor; WAC-05). With `prepared-workspace.json` present but not readable
by the user, `-ValidateOnly -Workspace <ws>` prints `No prepared workspace
was found.` and `-SelfTest -Workspace <ws>` prints `SELFTEST FAIL: no
prepared workspace` (both exit 2). The rule's plain sentence (`Cannot read
<path>. Access is denied. Choose a folder you can read, then run again.`) is
not printed, so the message names neither the file nor the action. The other
6 refusal cases print the full plain sentence. `Check-DqixRefusalWording.ps1`
result: 6 of 7 cases meet the rule. NOT CHECKED: the visible window's dialog
for this condition (headless modes only were exercised).

D-3 (minor, 150% only). The first-launch picker picture drawn at 150% shows
clipped intro text, a truncated status line and a partly cut Close button.
The SelfTest "First launch" step checks only that controls exist and Start is
disabled, so it passes. Needs Jay's 150% window/dialog check.

D-4 (fixture, not product). SelfTest "Workspace repair" fails on the QA
workspace because its checkpoint stores the old `v1-acceptance` paths
("Relocated"); a normal start on the same workspace succeeds ("startup ok
(Ready)").

D-5 (test dataset precondition). `tests/agent4/Verify-DqixContainerIndependent.ps1`
hard-codes the accepted workspace's UNPACKED file count (7,521 files). This QA
workspace's UNPACKED has 6,060 files; candidates (5,928 = 5,797 high + 131
rare) are identical. The shipped script therefore fails at that precondition
line before the substantive checks. I ran a copy with only that one number
changed (7,521 -> 6,060; the copy differs in one line); all 369 checks pass.

D-6 (documentation/count). The converter list in the description and in
`Test-DqixAllFilesPage.ps1` `routeCases` has 12 converters; the code resolves
13 (`nat-table` extra; proved separately by the data-table dispatch proof and
by my real-row run). Not a behavioural defect.

D-7 (note). `-ConverterProbe` and `-ValidateOnly` with no `-Workspace` resolve
`C:/Users/johnn/Desktop/1TestBuild` as the workspace although no
DQIX_WORKSPACE/DQIX_DATA variable is set for process, user or machine. The
folder exists and starts "Ready". I did not investigate where the default is
documented.

D-8 (my harness, not the product). My batch scripts lost `Start-Process`
exit codes; the line `VERSION-LONE FAIL` in `final-headless-results.tsv` and
the blank `exit=` fields are that bug. Direct run of the lone copy gave
`lone-exit=0`, and the out text is the result I report.

## Integration

- Not integration code; verification only. Branch `release/v1.0-integration`
  untouched; the 0a822d4 worktree is clean; the main worktree is untouched.
- This report and its text evidence belong on `work/q4-stabilization-qa`
  (previous report at fcb24a5).
- The session display changed 150% -> 100% during my run; I did not do it.

## Next action

Jay must do these himself, in this order:

1. 150% window check on his screen: open the exe at 150% and check the
   texture preview at 1366x768 (D-1), the first-launch picker (D-3) and the
   four main sections. Decide whether D-1 blocks release; I cannot re-measure
   it now that the host is at 100%.
2. 100% and 125% scaling change plus sign-out, then repeat the default-window
   check (WAC-08).
3. WAC-11: fresh-ROM preparation into a new empty destination folder outside
   the repo, then first launch from the fresh folder (observe no error dialog,
   All Files default, close cleanly, no leftover process).
4. WAC-12 receipt: read the CI pipeline logs and packaging verify log for
   0a822d4 / a1d8d1a on the build host, and take the final process, exe and
   ROM hash snapshot after the GUI run.

Optional: accept D-2 (plain sentence for an unreadable pointer in the two
headless modes) as is or send it back for a wording fix; decide whether D-5
(wrong file count hard-coded in the container verifier) should be updated to
read the workspace count instead of a constant.

## Blockers

- No visible Explorer window on Jay's screen: all window checks and
  screenshots are NOT RUN.
- Host display is at 100% (1280x720) now; 150% checks/measurements cannot be
  repeated by me.
- Fresh-ROM destination needs Jay's approval.
- CI pipeline logs and the packaging verify log are not on this host.

---

## What I did, and what I need from Jay

I verified the test-assertion claim by diffing the six changed test scripts
against 24d3836 (no assertion removed; one earlier stricter Gameplay grid
assertion replaced by four bounded-row assertions that match the product
change; PlayerStage0 strengthened plus two new layout checks; three DPI
scripts harness-only; one new navigation assertion). I checked the exe's
size, SHA-256 and version strings myself, ran it alone in an empty folder,
and confirmed the receipt, `dist/artifact.json` and the gate log. I re-ran 19
suites at 0a822d4 (all pass; the container verifier needed one dataset number
adapted, D-5) and the headless exe probes, including the full `-SelfTest`
(47 passed, 3 failed at 150%: two 1366x768 texture-preview clipping rows and
one relocated-checkpoint row). I drove the compiled 0a822d4 converted-export
path on real rows: button, Export-menu catalog and label, details line, all
13 converters with `provenance.json` and file-hash checks, batch
`.converted` folders with `converted-export-manifest.txt`, and repeat-export
refusals — 27 PASS lines, 0 FAIL. I ran the first-time-user walk headless on
the prepared data root and the refusal-wording check (6 of 7; one wording
defect, D-2). I did not open any window on your screen and changed no product
code.

What I need from Jay: the four manual items under Next action (150% window
check on D-1/D-3; 100%/125% scaling change and sign-out; WAC-11 fresh-ROM
destination; WAC-12 pipeline/verify logs and final snapshot), and a yes/no on
whether D-1 blocks the release.
