# Stabilization Phase 2: Player Preview merge and three QA defect fixes (WAC-07, WAC-08, WAC-09) (2026-12-25)

Phase 2 piece for Agent 1 / Master, from Jay's "DQIX Asset Explorer — Stabilization and
Quality Directive" (2026-12-24). Base: `release/v1.0-integration` at
`6a0eda9` (Phase 1 tip, code at `0330660`). Version stays **0.8.0**; no tag, no publish.

- **Player Preview merge:** `703c23d` (merge, `--no-ff`, of Agent 3's `a11ef27` on
  `work/v1-player-assembly-research`, base `0726473`).
- **Defect-fix merge:** `bcf8143610457cdc9b0e200eb74f1e50373c8c62` (merge, `--no-ff`, of work
  commit `3260312` on `work/v1-stabilization-ci`, base `703c23d`).
- **Final pipeline:** **#3245547212**, on `bcf8143610457cdc9b0e200eb74f1e50373c8c62`,
  **success** — https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3245547212
- **Portable exe:** `C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe`
- **Origin mirror:** `origin/release/v1.0-integration` = `bcf8143610457cdc9b0e200eb74f1e50373c8c62`.

## Completed

- **Reviewed Agent 3's Player Preview fix `a11ef27` against `0726473`** in
  `v1-player-assembly-research`: diff read in full (Player Preview resolves its own inputs on
  open; assembled `chara_pd` idle on first open; `chara_pd`/`chara_pc` switch; sword in hand or
  on back; manual inventory-index controls removed). No new gate suite joined, so
  `ExpectedSuiteCount` stays 151.
- **Ran the full ROM-free gate locally on `a11ef27`:** exit 0, `GATE-END|2026-12-24T18:05:14…|
  596740|JAY`, 151 suites, 139 ran, 12 skipped, 0 failed, 15 skip reports from 12 suites,
  registry `3277 test registry checks (286 scripts, 14 drivers, 151 gate suites, 5 unverified)`.
  Merged `--no-ff` into `release/v1.0-integration` as `703c23d`; pushed to `gitlab-dqix` and
  mirrored `origin`. Pipeline `3245499264` on `703c23d`: `test:rom-free-gate` success,
  `build:desktop` success, `validate:repository` success, `smoke:runner` success,
  `build:linux-portable` manual (not played); `package:portable` was left unplayed because
  the defect fixes followed immediately.
- **WAC-07 fix (ROM folder read-only):**
  - `src/DqixDesktop/Export/DqixExportRules.cs`: `ProtectRom` records the ROM file, its
    containing folder in a `RomFolders` list and the folder in the protected roots; `Reset`
    clears `RomFolders`. `EnsureAllowed` (file destinations pass their parent folder, folder
    destinations pass themselves) refuses any destination folder that is the ROM folder, a
    folder inside it, or one of its parent folders; this check runs before the allowed-root
    and generic protected-root checks so every refusal in or above the ROM folder carries the
    message `Export refused: the <what> "<path>" is in the ROM folder or a parent folder of
    the ROM folder "<rom folder>" (a protected location). The ROM folder and the folders above
    it are read-only; choose a destination outside them.` A ROM directly in a drive root is
    refused at the root itself, not across the whole drive; child folders beside the ROM
    folder remain allowed.
  - `src/DqixDesktop/Core/DqixResourceAccess.cs`: `DqixResourceSession.Extract` refuses the
    ROM file itself, any destination inside the ROM folder, and a destination folder equal to
    the ROM folder or any folder above it, using the session's own ROM path (so the refusal
    holds even when no startup registration ever named that ROM), with the same read-only
    message.
  - `src/DqixDesktop/Program.cs`: `ProtectExports` also registers a ROM named by the
    `DQIX_ROM` or `DQIX_ROM_PATH` environment variable through `ProtectRom` (the QA launch
    named the ROM only by environment, so no command-line ROM was registered before).
  - `src/DqixDesktop/Shell/AllFilesPage.cs`: `SetRomPath` calls `ProtectRom` for the ROM path
    given to the page.
- **WAC-08 fix (layout at 100%, 125% and 150%):**
  - `src/DqixDesktop/Shell/AllFilesPage.cs`: filter combo widths are measured from their
    selected text with `TextRenderer.MeasureText` (plus the drop-down arrow width, bounded for
    very long labels); `hexTools` wraps its controls and its row grows to the preferred
    height; the bound note (`AllFilesHexNote`) auto-sizes inside the right panel width; the
    bottom status label height is computed from its wrapped text; the filter row container
    height is computed from the wrapped flow layout preferred size; the right panel column is
    a 100% `TableLayoutPanel` column; layout is re-fitted on handle creation, resize, font
    change, combo font change, choice change and status text change.
- **WAC-09 fix (Data > Gameplay hang after Animations):**
  - Root cause: `DqixGameplayGrid.ApplyView` in `src/DqixDesktop/Data/DqixGameplayData.cs`
    added up to 20,000 rows one at a time to a non-virtual `DataGridView` on the UI thread
    (benchmark of 20,000 unbound rows: about 19.3 s of UI-thread work); `FillFamilies`
    triggered `family.SelectedIndexChanged`, causing up to three `ApplyView` calls per
    `ShowRows`; the member-index-ready path and `taskPoll` could start a second load. That
    matches QA's screenshot (`Gameplay load finished.` painted, window `Responding=False`,
    CPU 243 s → 273 s in 38 s) because the UI thread stayed busy building grid rows.
  - Fix in `src/DqixDesktop/Data/DqixGameplayData.cs`: the grid is now virtual
    (`VirtualMode`, `CellValueNeeded` on a `shown` row list), header clicks sort the `shown`
    list programmatically with `SortMode.Programmatic` and the sort glyph is set without
    re-adding rows; a `fillingFamilies` guard suppresses the family event during a fill so
    each `ShowRows` rebuilds the view once; worker summary updates are marshaled to the UI
    thread. Virtual benchmark: `RowCount=20000` in 27 ms, paint 0 ms, cell read works,
    unparented grid works.
- **Regression tests added or updated (no new gate suite; 151 suites unchanged):**
  - `scripts/Test-DqixAllFilesPage.ps1`: synthetic ROM moved into `<run>\rom\` so legal
    exports stay siblings; asserts `SetRomPath` registers the ROM folder and its parent as
    refused destinations, a sibling stays allowed, and `ExtractSingle` into the ROM folder and
    into its parent is refused with a read-only message and writes no file; layout matrix at
    100%, 125% and 150% font scale and both 1360x900 and 980x650 windows checks every filter
    control stays inside the filter rows with unclipped selected text, the hex toolbar wraps
    inside its panel, the bound note stays inside the right panel, and the bottom status line
    is at least its measured wrapped height and inside the page. Suite: 427 checks.
  - `scripts/Test-DqixExportDestination.ps1`: ROM folder and parent folder refused, a
    grandparent and top ancestor refused, a file directly in a parent of the ROM folder
    refused, a child folder beside the ROM folder allowed, no file created, `ProtectExports`
    registers `DQIX_ROM` and `DQIX_ROM_PATH`. Suite: 41 checks.
  - `scripts/Test-DqixResourceAccess.ps1`: synthetic ROM under `<tmp>\rom\`, exports under
    `<tmp>\out\`; session refuses extraction into the ROM folder and into its parent with a
    read-only message and writes nothing. Suite: 133 checks.
  - `scripts/Test-DqixGameplayData.ps1`: 20,000-row list (one row object reused); `ShowRows`
    + `DoEvents` under 3000 ms with `RowCount` and `ShownRows().Count` both 20,000; family
    filter change under 3000 ms with the family named in the summary; `ApplySort(8)` under
    3000 ms with the ascending glyph set; a second 20,000-row `ShowRows` (member-index reload
    path) under 3000 ms. Suite: 50 checks.
  - `scripts/Test-DqixPackageExport.ps1` and `scripts/Test-DqixTextureMemberExport.ps1`:
    synthetic ROM written under `<run>\rom\` so their export folders stay outside the ROM
    folder. Suites: 361 and 91 checks.
- **Local full ROM-free gate on the fix commit `3260312` (in `v1-stabilization-ci`):** exit 0,
  `GATE-END|2026-12-24T18:25:38…|590347|JAY`, 151 suites, 139 ran, 12 skipped, 0 failed, 14
  skip reports from 12 suites, registry 3277 checks.
- **Merged `--no-ff` into `release/v1.0-integration` as `bcf8143`, pushed to `gitlab-dqix` and
  mirrored `origin`.**
- **Pipeline `3245547212` on `bcf8143`: success.** `package:portable` played manually through
  the GitLab API (`19302004691`, 245.1 s), 8 checks PASS; exe saved at
  `C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe`.
- **Branches and worktrees cleaned:** `work/v1-stabilization-ci` and
  `work/v1-player-assembly-research` deleted locally and their worktrees removed;
  `work/v1-player-assembly-research` and `work/v1-model-browser-layout` deleted on
  `gitlab-dqix`.

## Verified

- **Pipeline `3245547212` jobs:** `smoke:runner` success 23.3 s, `validate:repository` success
  46.7 s, `build:desktop` success 61.0 s, `test:rom-free-gate` success 622.6 s (job
  `19302004690`), `package:portable` success 245.1 s (job `19302004691`),
  `build:linux-portable` manual (not played).
- **Pipeline test report:** 151 total, 139 success, 0 failed, 0 error, 12 skipped; suite wall
  sum 1,588.3 s. Gate summary artifact (`dist/gate-summary.txt`): `gate 151 suites,
  0 failure(s), 15 skip report(s), exit 0`, commit `bcf8143610457cdc9b0e200eb74f1e50373c8c62`.
  The pipeline counted 15 skip reports from the same 12 suites locally reported as 14 skip
  reports (`Test-DqixOptionalFonts.ps1` logs a skip line on the runner); **a skip is not a
  pass.**
- **Local focused suites after the fixes (final code):**
  - `Test-DqixAllFilesPage.ps1` exit 0, `PASS: 427 checks` (includes WAC-07 extraction
    refusals and the 100/125/150% × default/minimum layout matrix).
  - `Test-DqixExportDestination.ps1` exit 0, `PASS: 41 export destination checks`.
  - `Test-DqixResourceAccess.ps1` exit 0, `PASS: 133 resource access checks`.
  - `Test-DqixGameplayData.ps1` exit 0, `PASS: 50 gameplay-data checks` (includes the 20,000-row
    WAC-09 response checks).
  - `Test-DqixPackageExport.ps1` exit 0, `PASS: 361 package-export assertions`.
  - `Test-DqixTextureMemberExport.ps1` exit 0, `PASS: 91 texture-member export assertions`.
  - `Test-DqixWorkers.ps1` exit 0.
  - `tests/v1-01/Test-DqixStagedMemberAccess.ps1` exit 0, `PASS: 33 staged-member access
    checks`.
- **Package job artifacts:** receipt `dist/artifact.json` — Commit
  `bcf8143610457cdc9b0e200eb74f1e50373c8c62`, Bytes 301,138,774, Sha256
  `a48965929c46234e379df0c89cc485f6a776a81cce93ee1128d2d6a88b96a056`, VersionReport
  `0.8.0+bcf814361045.bcf8143610457cdc9b0e200eb74f1e50373c8c62`, DotnetSdk `10.0.405`,
  BuiltAtUtc `2026-12-25T01:42:50Z`. Package trace: `PASS size matches the receipt`,
  `PASS sha256 matches the receipt`, `PASS the receipt names HEAD bcf814361045`,
  `PASS the exe cites its own commit in ProductVersion`,
  `PASS the exe runs alone in an empty folder, exit 0, ProductVersion 0.8.0+bcf814361045.
  bcf8143610457cdc9b0e200eb74f1e50373c8c62`, `PASS the exe writes nothing beside itself`,
  `STAGE package: PASS (8 check(s))`, `SAVED C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe`.
- **Stored exe re-checked locally:**
  - `C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe` — 301,138,774 bytes, SHA-256
    `a48965929c46234e379df0c89cc485f6a776a81cce93ee1128d2d6a88b96a056`.
  - File metadata: ProductVersion
    `0.8.0+bcf814361045.bcf8143610457cdc9b0e200eb74f1e50373c8c62`; FileVersion `0.8.0.0`.
  - `-Version` on the stored exe: exit 0, same version text and same hash.
  - Copied alone into an empty temp folder: `-Version` exit 0, same version text and hash;
    the folder still held only `DQIXAssetExplorer.exe` after the run.
  - The exe bytes contain the embedded resource name `DQIXAssetExplorer.Tools.apicula.exe`
    (UTF-8 once, UTF-16 twice), so apicula is embedded.
- **ROM folder read-only state:** `C:\Users\johnn\Desktop\v1-acceptance\rom` holds only
  `dqix.nds` (268,435,456 bytes, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`); the QA stray
  `al_qu.spr` is gone. No prepared workspace, accepted workspace or ROM was changed.

## Remaining

- **QA defects not in this piece (unchanged, still open):** Q4-2H-04 (single export writes no
  `extraction-manifest.txt`), Q4-2H-05 (window close latency), Q4-2H-06 (route difference).
- **WAC-08 is fixed for font scaling in the headless page test, not visually confirmed on a
  real display at 100/125/150%.** A physical DPI check and full-window screenshots at 100%
  and 125% were not run; Jay does the visual checks. The layout test asserts measured sizes
  and containment (combos, hex toolbar, bound note, status), not rendered pixels.
- **WAC-09 stopped QA's walk:** the remaining entries after Data > Gameplay (Data > Audio,
  Packages, Movies, Research; Text > Text and Game fonts; View toggles; repeated viewer
  switching; File modal entries; View self-test/About; close-during-work) were not re-run.
  The WAC-09 test proves the Gameplay grid shows 20,000 rows, filters, sorts and reloads under
  3 s each on the UI thread; a live GUI walk on the new exe was not run.
- **WAC-07 regression check on the real exe** (launch with the ROM in `DQIX_ROM` only and try
  to export into the ROM folder and its parent) was not run live; it is covered by the
  synthetic tests against the same export rules, session and page code. The explicit
  >500-row selection path remains unreachable through the page UI (QA finding).
- **Local-ROM clean-room gate was not run** (per directive). `build:linux-portable` (manual)
  was not played. No tag, no publish, nothing public.
- **Skipped suites:** 12 suites (15 skip reports in the pipeline, 14 locally) remain skipped
  for missing ROM-derived fixtures; none was added and none counts as a pass.

## Measurements

| Item | Value |
| --- | --- |
| Base | `release/v1.0-integration` at `6a0eda9` (code `0330660`) |
| Player Preview merge | `703c23d` (merge of `a11ef27`, no new suite, pin stays 151) |
| Local gate on `a11ef27` | exit 0, 596,740 ms, 151 suites, 139 ran, 12 skipped, 15 skip reports |
| Pipeline on `703c23d` | `3245499264`, gate success, build success; package not played |
| Fix work commit / merge | `3260312` / `bcf8143610457cdc9b0e200eb74f1e50373c8c62` (`--no-ff`) |
| Files changed in `bcf8143` | 11 (5 product, 6 tests); +432 / −51 lines |
| Local gate on `3260312` | exit 0, 590,347 ms, 151 suites, 139 ran, 12 skipped, 14 skip reports |
| Registry | 3277 checks, 286 scripts, 14 drivers, 151 gate suites, 5 unverified |
| Final pipeline | `3245547212` on `bcf8143`, status success |
| Final jobs | smoke 23.3 s; validate 46.7 s; build:desktop 61.0 s; gate 622.6 s; package 245.1 s |
| Final gate summary | 151 suites, 0 failures, 15 skip reports from 12 suites, exit 0 |
| GitLab test report | 151 total, 139 success, 0 failed, 0 error, 12 skipped; 1,588.3 s |
| Focused suites | AllFilesPage 427; ExportDestination 41; ResourceAccess 133; GameplayData 50; PackageExport 361; TextureMemberExport 91; StagedMemberAccess 33; Workers exit 0 |
| WAC-09 benchmark | non-virtual 20,000 rows ≈19.3 s; virtual `RowCount=20000` 27 ms, paint 0 ms |
| WAC-09 test threshold | each of show / filter / sort / reload < 3000 ms with `DoEvents` |
| Exe path | `C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe` |
| Exe bytes | 301,138,774 |
| Exe SHA-256 | `a48965929c46234e379df0c89cc485f6a776a81cce93ee1128d2d6a88b96a056` |
| ProductVersion | `0.8.0+bcf814361045.bcf8143610457cdc9b0e200eb74f1e50373c8c62` |
| FileVersion | `0.8.0.0` |
| Exe commit | `bcf8143610457cdc9b0e200eb74f1e50373c8c62` |
| Receipt BuiltAtUtc | `2026-12-25T01:42:50Z` |
| apicula inside exe | resource name present (UTF-8 1, UTF-16 2 occurrences) |
| ROM folder | only `dqix.nds`, SHA-256 `a5bbe96f…599b32`, read-only in practice |
| Origin | `origin/release/v1.0-integration` = `bcf8143610457cdc9b0e200eb74f1e50373c8c62` |

## Defects

- **Fixed:** WAC-07 (ROM folder and parent folders were not refused; the QA GUI launch named
  the ROM only by environment and the session did not guard its own ROM folder), WAC-08
  (clipped filter labels, hex toolbar, bound note and status line at scaling), WAC-09
  (non-virtual Gameplay grid and repeated view rebuilds froze the UI thread after Animations).
- **Observed, not fixed (out of scope of this piece):** Q4-2H-04 single export manifest,
  Q4-2H-05 close latency, Q4-2H-06 route difference.
- **Skip count note:** the pipeline gate summary reports 15 skip reports from 12 suites;
  the same 12 suites logged 14 skip reports locally (`Test-DqixOptionalFonts.ps1` logs one
  skip line on the runner). No suite failed and no new skip was added. Skips are not passes.
- **Not verified live:** layout under real 100/125/150% display scaling and Gameplay
  responsiveness in the GUI were verified only through headless page/grid tests, not through
  a window.

## Integration

- **Files changed in `bcf8143`** (11 files):
  - Product: `src/DqixDesktop/Export/DqixExportRules.cs`,
    `src/DqixDesktop/Core/DqixResourceAccess.cs`, `src/DqixDesktop/Program.cs`,
    `src/DqixDesktop/Shell/AllFilesPage.cs`,
    `src/DqixDesktop/Data/DqixGameplayData.cs`.
  - Tests: `scripts/Test-DqixAllFilesPage.ps1`,
    `scripts/Test-DqixExportDestination.ps1`, `scripts/Test-DqixGameplayData.ps1`,
    `scripts/Test-DqixPackageExport.ps1`, `scripts/Test-DqixResourceAccess.ps1`,
    `scripts/Test-DqixTextureMemberExport.ps1`.
  - This doc: `docs/workbench/stabilization-phase2-2026-12-25.md`.
- **Branch flow:** `work/v1-player-assembly-research` (`a11ef27`) merged `--no-ff` as
  `703c23d`, pushed to `gitlab-dqix` and `origin`; short-lived `work/v1-stabilization-ci`
  (`3260312`) merged `--no-ff` as `bcf8143`, pushed to `gitlab-dqix` and mirrored `origin`.
  Work branches `work/v1-stabilization-ci`, `work/v1-player-assembly-research` and
  `work/v1-model-browser-layout` deleted; `work/q4-stabilization-qa` (Agent 4 QA evidence)
  kept.
- **Rules kept:** ROM and accepted/prepared workspaces read-only (ROM folder re-checked);
  no ROM-derived asset committed or uploaded (only `dist/artifact.json` uploaded by
  `package:portable`; exe saved on the runner under `C:\ci\artifacts`); version stays 0.8.0;
  no tag, no publish, no "1.0" ProductVersion text; no Explorer window opened; gate suite pin
  unchanged at 151.

## Next action

- Jay / Agent 4: run independent QA on `C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe`
  (SHA-256 `a48965929c46234e379df0c89cc485f6a776a81cce93ee1128d2d6a88b96a056`):
  WAC-07 export into the ROM folder and its parent with the ROM supplied only by environment
  (must refuse, write nothing, name the read-only ROM folder); WAC-08 window at 100%, 125%
  and 150% scaling and at the minimum 980x650 size; WAC-09 Data > Gameplay after Animations
  (window must stay responsive) and the remaining menu walk.
- Master: review QA findings after the re-run; Q4-2H-04, Q4-2H-05 and Q4-2H-06 remain open
  and are not part of this piece.
- Optional: play `package:portable` on any later integration head; `build:linux-portable`
  remains optional manual.

## Blockers

- None. Remaining checks are manual: the local-ROM clean-room gate (deliberately not run now)
  and live window/visual checks on Jay's desktop.
