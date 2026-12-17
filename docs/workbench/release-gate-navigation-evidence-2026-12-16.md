# Release-gate navigation evidence, 2026-12-16

Agent 1 (All Files, Inventory & Routing + main window) evidence for branch
`v1/22-navigation-gate-evidence` from `190c265`. This work does not build an exe,
does not move a tag, does not run `accept:release`, and does not merge.
The evidence comes from a temporary probe assembly that references the Release
`DQIXAssetExplorer.dll`, a private startup cache, and the prepared workspace
`C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658` (read only;
no app write to that folder). Temp workspaces and export folders were private
folders under `%TEMP%` and were deleted after each run.

## 1. Inputs and method

- Canonical inventory file: `universal-inventory.json` SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`,
  104,031 rows (unknown 8,574, wrapper-only 504, refused 309).
- ROM: `dqix.nds` SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Startup catalog: 3 tables, 15,680 library items, 1,381 sprites, 20,578
  occurrence rows. Private startup cache copy kept the reference cache
  untouched.
- Probe window: real `DqixTextureViewer` constructed with the prepared library,
  private temp selections, reference map/package/game-font panels, and the real
  inventory. `Viewer.Show()` ran in STA with message pumping. All target opens
  used `Viewer.OpenMember(row)` (the All Files open path), except menu checks
  used the menu item click path.
- Model sample used a private shadow workspace that rewrote the absolute
  reference paths to the temp workspace, with the target model asset folder
  copied and real bytes. The reference workspace was not modified. The shadow
  workspace had only the target asset folder, so the model index reported
  missing unrelated files; 8,804 contexts were still built and the target
  context loaded. A full index build on the real prepared workspace is still
  needed in the clean-room/real-window check.
- No screen pixels were inspected by a person for this report. All results
  below are object/state measurements and exported-file hashes from the probe.
  A real window on Jay's screen is still required for visual acceptance.

## 2. Release-gate boxes that touch navigation, All Files, routing, keyboard or window behavior

| # | Release-gate box | Evidence today | Still missing, including Jay's real window | Status |
| ---: | --- | --- | --- | --- |
| 1 | Complete inventory accounting traceable | All Files loaded the full inventory (104,031 / 104,031 visible, page 1-500; unknown 8,574; wrapper-only 504; refused 309) and showed the same summary in the shell status bar. Counts match the canonical file. | No new gap on this side. Full clean-room load of a fresh exe still belongs to Phase 4. | MET (accounting only) |
| 2 | Every entry documented routing outcome | Route classifier totals: 88,932 viewer routes and 15,099 no-panel routes across the 14 viewer targets. Real sample open for every target table below. No-panel row `fat:1475!52` returns a named reason. | Animation rows (15,065 rows; route count Models 23,887 = 8,822 model + 15,065 animation) route to Models and fail there (section 6). The ledger's 5 families / 455 no-viewer rows are unchanged. Per-entry route outcome is not complete. | NOT MET |
| 3 | All 27 families evidence-backed classification | Not changed here. Agent 2's coverage totals and `all-files-no-panel-audit-2026-12-16.md` counts were not edited. | Agent 2 / Master reconciliation. | Not owned here |
| 4 | Claimed viewers verified preview | Real-data open and decoded state for all 14 target routes: Textures, Sprites, Maps 2D and 3D, Models, Audio, Text, Packages, Game fonts, Cell, Scripts, Event scripts, Battle actions, Movies, Fonts MES. See matrix. | Fonts tab itself is unavailable in the default Program wiring (section 6), and Fonts MES is read-only. Models preview used the shadow workspace; run the full real-workspace index on Jay's machine. No human visual check of the rendered window at 100/125/150% DPI. | NOT MET (improved evidence) |
| 5 | Claimed exports tested | PNG preview exports wrote files for Textures, Sprites, Maps 2D, Maps 3D, Models, Event scripts and Battle actions; WAV for Audio; CSV/JSON for Text; original/members for Packages; original/sheet for Game fonts; MP4 for Movies (6,219,395 bytes). ExtractSingle wrote the original package and matched the row SHA. | Cell has no cell PNG export; Scripts has no export action; Fonts unavailable means no font preview export; Audio native export wrote 0 bytes for SDAT; model glTF from All Files depends on the staged-file fix and was tested only in the shadow workspace; all 27 families and 104,031-row export proof are not in this branch. | NOT MET |
| 6 | No critical navigation defects | Fixed safe defects: All Files Ctrl+F focus; All Files first-load UI block; 3D map row hidden by 2D auto-select filter; wrong preview export from Scripts/Cell tabs; staged model file released before glTF export. Required focused tests pass. | Animation-row routing defect, Fonts default wiring defect, Cell/Scripts missing export features, and menu status quirks remain. No fresh real-window acceptance exists on this head. | NOT VERIFIED (improved) |
| 7 | No unresolved critical regressions | Release build 0 errors; focused All Files, navigation-DPI, registry, helper-drift and keyboard tests pass on this branch (section 5). | Full 139-suite gate, merged-head pipeline, and clean-room regression run are outside this branch. | PARTIAL |
| 8 | GitLab CI required release jobs pass | Not run from this branch; remote pipeline result is unknown here. | Push pipeline and Master integration pipeline. | NOT MET (for this head) |
| 9 | Portable exe builds | Not done; no exe build in this task. | Phase 4 portable build. | NOT MET |
| 10 | Clean-environment Windows acceptance passes | Not done. The probe used this desktop and prepared reference workspace. | Clean-room first launch and critical workflow run on a fresh exe. | NOT MET |
| 11 | Install and first-launch instructions complete | All Files default and first-load timing measured in probe; startup default is All Files. | First-launch visual/focus check on Jay's screen: default tab visible on top, loading text read aloud/visible, close/back behavior, install folder paths. | NOT VERIFIED |
| 12 | Final coverage report and release notes published | Not changed here. | Master / Agent 2 / Agent 4. | NOT MET |

## 3. Fourteen viewer targets with real samples

Route counts: Audio 3; Battle actions 1,011; Cell 246; Event scripts 736;
Fonts 25; Game fonts 4; Maps 2,113; Models 23,887 (8,822 model + 15,065
animation); Movies 6; Packages 1,671; Scripts 1,559; Sprites 1,526; Text 49,041;
Textures 7,104; total viewer routes 88,932; no-panel 15,099.

| Target | Sample row -> file | Route/open result in main window | Tab selected | Export action tested | Result |
| --- | --- | --- | --- | --- | --- |
| Textures | `fat:6449!129` `p_h216a.nsbtx` | `Textures: p_h210a_00`; inspected asset `p_h210a_00_d96836b8fe9f1f6a` equals expected association; `InspectorReady=True`, native canvas present | Textures | `ExportTexturePreview` | PNG written, 570 bytes, SHA-256 `1fb0df8e778f59bed674a66c05480467457d46ee7ad84af31315ecc9731683ba`; matches displayed asset |
| Sprites | `fat:35` `al_qu.spr` | `Sprites: data\ani\al_qu.spr`; `SpriteReady=True` | Sprites | `ExportSpritePreview` | PNG written, 303 bytes, SHA-256 `d02279de11ae97088910ae765b1cebdd577161ca7859aba901368de9abcdb842` |
| Maps (2D) | `fat:6457!3` `T01M0401.obg` | `Maps: data\pack_lv5\minimap.gp2 > T01M0401.obg`; preview ready; status says Preview only, source-preview-only, 0 of 374 original tiles available, matching zone group T01M0400 in T01M04 | Maps / `MapTab` | `ExportMapPreview` | PNG written, 13,762 bytes, SHA-256 `646c3be3f48658e42e320187cf8da333d2e58c0e0e29b78fae69d134d8fe5d60` |
| Maps (3D) | `fat:4988!0` `B01M0500.bmbl` | `Maps: 3D B01M05`; selected `B01M05`; ready, 16 parts, 636 triangles, 9 placed objects, 0 untextured; 9,682 ms load; markers 0 | Maps / `MapTab` | `ExportMapView` | PNG written, 348,370 bytes, SHA-256 `d052df6e04e7d181060d8daea873ba7e62a177810492827c0eec1d8c4a83b4bc`. Failed before the route fix because a 2D minimap restricted the 3D picker |
| Models | `fat:1132!13` `T00GDS01.nsbmd` | `Models: T00GDS01.nsbmd`; context staged `T00GDS01.nsbmd`; result present; preview only status. Shadow-workspace index: 8,804 contexts, 58.9 s, missing unrelated shadow files warnings | Models / `ModelTab` | `ModelBrowser.ExportPreview(256x192)` | PNG written, 3,103 bytes, SHA-256 `1453a0543aaf25c9ecf44ed94b886199a8f7ae26ba8da69e5f4c313a978db3a8`. glTF result is in section 4 |
| Animations row | `fat:1475!34!1` `eb0000.nsbca` | Routed to `Models: eb0000.nsbca`; context empty; error `Converter produced no output directory.`; status `Preview unavailable — Converter produced no output directory.` | Models / `ModelTab` (wrong host) | Animations tab has its own export; All Files row has no working viewer action | DEFECT: animation row does not open the Animations tab (section 6) |
| Audio | `fat:7507` `bgm.sdat` | `Audio: bgm.sdat`; 726 parts; selected `STRM #0: PCM8, 32728 Hz, 2 channel(s), 278188 sample(s), 8.5 s, one-shot`; SDAT summary lists 82 sequences, 82 banks, 59 wave archives, 3 streams | Audio / `AudioTab` | `ExportSelectedWavTo` and `ExportSelectedNativeTo` | WAV written, 1,112,796 bytes, hash `438f46f5f22e314df0c3f491ccccde3063663e201fff83a5d573e1f8ec083ce2`; native export wrote 0 bytes (metadata-only stream) |
| Text | `fat:1470` `apinfo.bin` | `Text: apinfo.bin`; selected table `apinfo.bin`; status 5 strings, 4,012 records, ASCII block (direct open in fresh probe showed 1 table; after Text menu load it showed 111 tables / 6,456 strings) | Text / `TextTab` | `ExportCsvTo` and `ExportJsonTo` | CSV 510 bytes; JSON 1,186 bytes; files written |
| Packages | `fat:42` `bg_cm_ec.gp2` | `Packages: bg_cm_ec.gp2`; selected package path in `UNPACKED\data\data\ani`; panel status 1 member, 15,134 stored bytes, 22,288 decoded bytes | Packages / `PackageTab` (section shown as Text after open; menu leaves section All Files) | `ExportOriginalTo`, `ExportMembersTo` | Original: 2 files, 15,799 bytes, `bg_cm_ec.gp2` SHA `e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d`, equals row SHA. Members: 2 files, 22,905 bytes, `bg_cm_ec.pac` present |
| Game fonts | `fat:6452` `fd_me.bin` | `Game fonts: fd_me.bin shows bank me.`; selected bank me, 2 banks, 242 glyphs, preview present; status says 90 ASCII glyphs, 152 tag glyphs, 105 kerning pairs, PNG sheet export | Game fonts / `GameFontTab` | `ExportOriginalTo`, `ExportSheetTo` | Original: 3 files, 31,648 bytes, `fd_me.bin` SHA `96ace349b86b5fa6799ef74cd023281fb499c41126a0fc6e358225a53333897f`. Sheet: 244 files, 65,568 bytes, includes `glyphs.json` |
| Cell | `fat:102!0!2` `cm_cellobj_mainscr.NCER` | `Sprites: cell cm_cellobj_mainscr.NCER`; async resolve shows `TEXTURE_2D\pac\d0007575\entry_00002\cm_cellobj_mainscr.NCER: Frame 0 of 6 shows cell 0 (8 tick(s) at 60 Hz), 1 object(s), 16x16 pixel(s)`; cell view visible, frame 0; sprite PNG button disabled | Sprites (cell view overlay) | No cell PNG export exists. `ExportSpritePreview` now refuses with `The Sprite tab is showing a NITRO cell; cell PNG export is not wired yet, so no stale sprite is exported.` | DEFECT: no cell export; old path exported the stale sprite preview (see section 4 guard) |
| Scripts | `fat:4974!0` `B00M0000.bats` | `Scripts: B00M0000.bats - 9 instruction(s).`; `ScriptTab` parsed preview, 9 instructions | Scripts / `ScriptTab` | No export button on Script panel; menu preview export now states not wired for Scripts | Export action absent; read-only preview works |
| Event scripts | `fat:3713!0` `ev01130.stb` | `Event scripts: SB2 script... 3 section(s), 329 instruction(s), 14 distinct opcode(s), 14 string constants resolved 14 / unresolved 0...`; preview present | Event scripts / `EventScriptTab` | `ExportEventScriptPreview` | PNG written, 58,271 bytes, SHA-256 `046a617c45b0972bfc9926bc3ade1729468a7e5a571b99ae802abc6da5126e40` |
| Battle actions | `fat:1469!0` `default.bact` | `Battle actions: Battle action: 596 record(s), 38 section(s)...`; preview present | Battle actions / `BattleActionTab` | `ExportBattleActionPreview` | PNG written, 28,020 bytes, SHA-256 `7a5c60d971ad12c7b03232d9f1dd630175f4152f7f5bc7bb9cc94c6ba56ca0f6` |
| Movies | `fat:6441` `TD_nouhin_DS_form.mods` | `Movies: TD_nouhin_DS_form.mods`; movie list selected index 0; details path is the UNPACKED movie | Movies / `MoviesTab` | `DqixMovieTools.ExportMp4(...Native)` (same action as page export) | MP4 written, 6,219,395 bytes, 256x192 at 12 fps; path under export temp folder |
| Fonts | `fat:6447!6` `font12eventN.mes` | `Fonts: MES 12x12 fixed cell... 134 glyphs...`; `FontBrowser.MesLoaded=True`, display `font12eventN.mes`, 134 glyphs; status explains 18 record bytes per glyph, 0 raw-only, 0 duplicate keys | Fonts / `FontTab` | Fonts export unavailable because tab reports `Fonts unavailable: the optional font mask package is not installed in this workspace...` | MES read-only preview works; full Fonts tab/unavailable wiring defect (section 6) |

Additional All Files extraction check: `ExtractSingle(fat:42)` wrote 1 file
`bg_cm_ec.gp2`, 15,192 bytes, SHA `e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d`,
equal to the row SHA.

## 4. Navigation, menu tabs, All Files and keyboard behavior

### 4.1 Menu-reachable tabs (16 menu items, all clicked in the probe)

| Menu item | Section / tab after click | Status/result |
| --- | --- | --- |
| `NavTextures` | Textures (no inspector tab name) | empty status, 618 ms |
| `NavSprites` | Sprites | `Sprites: data\ani\al_qu.spr`, 757 ms |
| `NavMaps` | Maps / `MapTab` | map preview prompt + source index ready, 1,106 ms |
| `NavModels` | Models / `ModelTab` | index starts lazily; initial status `0 model files | page 1 of 1 | Preview only`, 992 ms; wait for index on real workspace |
| `NavFonts` | Fonts / `FontTab` | `Fonts unavailable: the optional font mask package is not installed in this workspace...`, 602 ms |
| `NavSymbols` | Symbols / `SymbolTab` | `Symbols unavailable: No optional symbol evidence package is configured.`, 636 ms |
| `NavAudio` | Audio / `AudioTab` | `Audio: native formats are metadata-only; PCM WAV playback is bounded.`, 1,023 ms |
| `NavPlayerPreview` | Player Preview / `PlayerPreviewTab` | `Player Preview: select a controlled 3D-compatible sample.`, 670 ms |
| `NavAllFiles` | All Files / `AllFilesTab` | `All Files: 104,031 entries: unknown 8,574, wrapper-only 504, refused 309; showing 104,031`, 265 ms (already loaded) |
| `NavText` | Text / `TextTab` | `Load text tables started.`, 513 ms |
| `NavGameplay` | Text / `TextTab` | `Gameplay data: typed string rows. The line under the title gives the read state.`, 451 ms |
| `NavAnimations` | Animations / `AnimationsTab` | Animations tab loaded 16,551 clips: 10,604 skeletal, 2,552 UV translation, 1,092 pattern, 2,303 material, 528 ms for navigation |
| `NavMovies` | Movies / `MoviesTab` | movies loaded 6 items; selected `TD_nouhin_DS_form.mods`, 651 ms |
| `NavPackages` | All Files / `PackageTab` | `Packages is open. Its own list, filters and exports are in the panel.`, 1,827 ms |
| `NavGamefonts` | All Files / `GameFontTab` | `Game fonts is open. Its own list, filters and exports are in the panel.`, 373 ms |
| `NavResearch` | All Files / `ResearchTab` | tab opens, but shell status still says `Game fonts is open...` (stale status; minor defect), 738 ms |

The Scripts, Event scripts and Battle actions tabs are also reachable from All
Files rows (not separate menu items) through `ScriptTab`, `EventScriptTab` and
`BattleActionTab`; all three opened correctly from `OpenMember`.

Animations tab checks: after loading 16,551 clips, selecting clip index 0
(`attack1a.nsbca`) showed `nsbca frame 0 of 19 - channel-graph (no sibling
.nsbmd model; decoded channel values, 57 channel(s))`; `DqixAnimationClipActions.Export`
wrote `clip.json`, 23,454 bytes, SHA-256
`620d200652bc7de4e0bc423716a270ce1340f8228b63101fcbc4819b1a688323`.
Animations rows opened from All Files do not use that tab (section 6).

### 4.2 Startup default state and All Files first-load timing

Before the fix (probe B4 on this desktop, real 104,031-row inventory):
`Show-returned 7,062 ms`; `Shown-handler-end 20,340 ms`; All Files selected
`20,594 ms`; inventory loaded `20,594 ms`; profile
`navigation.state-and-controls 12,141 ms`, `navigation.all-files-select 11,980 ms`
(the synchronous JSON load ran inside the tab Enter event on the UI thread).

After the fix (probe quick run, same library/inventory):
`Show-returned 6,075 ms`; `Shown-handler-end 8,629 ms`; All Files selected
`8,990 ms`; inventory loaded `15,565 ms`; load worker reported
`loadMs=4,503 ms`; profile `navigation.total 1,336 ms`,
`navigation.state-and-controls 982 ms`, `navigation.all-files-select 768 ms`.
The window opens, the All Files tab is selected quickly, and the JSON parse
runs on the worker; rows appear after the worker completes. Startup default is
All Files (`ActiveSection -eq 'All Files'`, tab `AllFilesTab`), with status
`All Files: loaded 104,031 entries from universal-inventory.json in ... ms;
unknown 8,574, wrapper-only 504, refused 309. | page=1-500 of 104031 |
visible=104031 | total=104031`.

Later model-mode probes measured `msToAllFiles=5,487 ms`, `msToLoaded=9,913 ms`,
`loadMs=3,036 ms`, `stateAndControls=460 ms` in the final run (the previous
run was 6,476 / 11,362 / 3,727 / 668 ms). These are this desktop's timings on a
warm private startup cache; a fresh exe and fresh cache on Jay's screen must
still be timed.

### 4.3 Search, filter, sort and paging (real inventory)

| Action | Result | Time |
| --- | --- | ---: |
| Search `nsbmd` | 8,827 rows, page 1-500 | 193 ms |
| Category `model` | 8,822 rows | 190 ms |
| Format `NARC` | 6,049 rows | 206 ms |
| Extension `.nsbmd` | 8,817 rows | 185 ms |
| Unknowns only | 8,574 rows | 175 ms |
| Combined model + `.nsbmd` | 8,817 rows | - |
| Sort Name A-Z | sorted true; first two rows `0.nsbca` (tie order) | 477 ms |
| Sort Size large to small | sorted true; first size 38,382,624 | 545 ms |
| Sort Path A-Z | sorted true | 531 ms |
| Sort Inventory order | restored true | - |
| Page next | 501-1000 of 104031 | - |
| Page back | 1-500 of 104031 | - |
| Page last | 104001-104031 of 104031; visible 104,031 after reset | - |

Then paging, filters and sort all operate on the single loaded inventory and
show the correct page rows without loading a second inventory.

### 4.4 Keyboard, double-click, back/breadcrumb and error speech

| Check | Result |
| --- | --- |
| Ctrl+F from All Files list | `allFilesSearchFocused=True`, list focus false, shared Search focus false. Fixed in both paired viewer copies; when section is not All Files, shared Search still takes focus (keyboard suite passes). |
| Ctrl+F select-all from All Files search | focused true, selected text `[alpha beta gamma]` |
| Ctrl+Backspace in All Files search | handled true; text `alpha beta `; caret 11; no DEL |
| Enter on selected row | handled true; invokes `OpenSelected`; unknown row message shown in status and details |
| Unknown row `fat:1475!52` | `No panel for this format yet (unknown): entries - Unknown entry: no viewer can be chosen for it.`; details contains `Open panel: ...`; status repeats message |
| Thrown open handler | `Open failed: probe refused open for fat:35`; status shows it; no silent failure |
| Double-click container `fat:42` | drills scope `fat:42`, visible 1 child, label `1-1 of 1`, status `All Files: 1 child entries under data/data/ani/bg_cm_ec.gp2...` |
| Back button | `AllFilesUp` present and disabled at top-level container; breadcrumb `All entries > bg_cm_ec.gp2 [fat:42]`; breadcrumb `AllFilesCrumbAll` returns to all (visible 11); `ShowAllEntries()` same |
| Double-click sprite row `fat:35` | opens Sprites `data\ani\al_qu.spr` |
| Search box focus/select after Ctrl+F | search selected; `AllFilesSearch` is the only focused editor |
| Startup shown with real data | default All Files tab, shell status matches page summary, no modal error from startup |

### 4.5 Safe fixes made in this branch

1. `src/DqixDesktop/DqixTextureViewer.cs` and paired root
   `DqixTextureViewer.cs`: Ctrl+F now targets the visible
   `AllFilesSearch` when `activeSection == 8`, otherwise the shared Search box.
   `SelectAll` runs on the chosen box. Fixed probe: `KEY_CTRLF_FROM_LIST` is
   true.
2. `src/DqixDesktop/Shell/AllFilesPage.cs`: `EnsureLoaded` now detects a shown
   host form when the page handle is not created yet (the tab Enter event fires
   before the first child handle). It starts the worker and marshals
   `ApplyInventory` through the page handle when created, or the host form's
   handle, so the UI thread does not parse JSON. Truly headless pages keep the
   synchronous entry path (All Files Page test passes). Fixed startup timings
   above.
3. `src/DqixDesktop/DqixTextureViewer.cs`: All Files branch selects
   `AllFilesTab` before `EnsureLoaded` (with trace scopes for evidence), and
   3D map opening calls `MapView.ShowAllMaps()` before matching candidates. A
   prior 2D minimap auto-select restricts the 3D picker; explicit All Files 3D
   open must widen it. Before fix `fat:4988!0` returned `Maps: no 3D map
   matches`; after fix `Maps: 3D B01M05` loaded 16 parts and exported.
4. `src/DqixDesktop/DqixTextureViewer.cs`: wrong-export guards. `RunExportPreview`
   refuses the Scripts tab with `Preview export is not wired for Scripts yet.`
   and the export menu item is disabled on `ScriptTab`; when the Sprite tab is
   showing a NITRO cell, sprite PNG buttons are disabled and
   `ExportSpritePreview` / `ExportCurrentSpritePng` refuse with a named message
   instead of writing the stale sprite preview. Paired root viewer has the same
   Scripts-tab menu guard. Probe: `EXPORT_CELL` returns the named exception, not
   a stale PNG.
5. `src/DqixDesktop/DqixTextureViewer.cs`: keep a model staged for an All Files
   open until another model is chosen or the window closes, instead of releasing
   it on `ModelLoaded`. This is needed for glTF export from the same context.
   Probe result after this change is recorded in section 4.6.
6. Trace scopes were added around startup theme tree and All Files tab/load
   phases; they are inert unless `DQIX_VIEWER_PROFILE` is set and provided the
   timings above.

### 4.6 Model shadow-workspace result

The model target opened and previewed (`T00GDS01.nsbmd`, result present,
preview PNG 3,103 bytes, SHA-256
`1453a0543aaf25c9ecf44ed94b886199a8f7ae26ba8da69e5f4c313a978db3a8`). The
shadow workspace index reported 8,804 contexts in 53.6 s and could not save the
list because unrelated shadow files were absent. After the staged-file fix,
`canGltf=True` and `ExportGltf` wrote `T00GDS01.gltf` (exists, SHA-256
`fb928a42ed5a78b419a810e5573d3a9ceec4c91cb304fc2a9ff467c3b895cb13`). Before
the fix the same route reported `The native model file is gone` and glTF export
failed. The reference workspace was never written.

## 5. Required checks on this branch

Run on this branch; Navigation DPI, keyboard and helper drift were rerun after
the final viewer edit:

| Check | Command / mode | Result |
| --- | --- | --- |
| Release build, pinned SDK | `"%LOCALAPPDATA%\dotnet10\dotnet.exe" build src/DqixDesktop/DqixDesktop.csproj -c Release --nologo` | 0 errors, 11 warnings on full compile; final incremental build 0 errors, 2 warnings (NU1510 only) |
| All Files Page | `Test-DqixAllFilesPage.ps1` (synthetic gate fixture) | PASS 323 checks, exit 0, 14 s |
| All Files Browser | `Test-DqixAllFilesBrowser.ps1 -TestRoot <fresh>` | PASS 213 assertions, exit 0, 28 s |
| Navigation DPI | `Test-DqixNavigationDpi.ps1 -TestRoot <fresh>` | PASS 25 assertions, exit 0, 29 s (final rerun passed) |
| Test registry | `Test-DqixTestRegistry.ps1` | PASS 2,973 checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified), exit 0, 7 s |
| Helper drift | `Test-DqixHelperDrift.ps1` | PASS 18 checks, exit 0 after baseline refresh; first run failed as expected before the refresh (`DqixTextureViewer.cs` 5,786 differing lines in 256 hunks, SHA `6c629a2b73b7a3e9`) |
| Keyboard editing | `Test-DqixKeyboardEditing.ps1 -TestRoot <fresh>` | PASS 22 assertions, exit 0, 14 s (final rerun passed) |
| Whitespace | `git diff --check` | clean, exit 0 |

The All Files Page check stays in synthetic gate mode because the required
real-data probes are recorded separately above. No test was skipped or weakened.

## 6. Defects and limits (not fixed here; ownership or scope)

1. **Animation rows route to Models and fail.** All 15,065 `animation`
   category rows are counted under the Models route. The sample
   `fat:1475!34!1` `eb0000.nsbca` opened Models, produced no context, and
   returned `Converter produced no output directory.` The Animations page has no
   public select-by-path API and `AnimationsPage.cs` is excluded by the task
   owner boundary, so this needs an Agent 1/Animation owner change (route or
   host API). This is a critical routing gap for the 15,065 rows.
2. **Fonts tab is unavailable in the default application wiring.** The prepared
   workspace has `FONT_MASK_LIBRARY` (schema 2, manifest SHA-256
   `401c1f5d609001236afd7f89f98b7b6b82327f53f39f6f6b5a8b7d728740c982` from
   the earlier inspection), but `Program.cs` does not set
   `Viewer.FontWorkspace` / `FontManifestSHA256`; `EnsureFonts` uses empty
   values. The Fonts tab shows `Fonts unavailable: the optional font mask
   package is not installed in this workspace...` and has no font preview
   export. The Fonts row still reads MES in the read-only MES panel (134
   glyphs). Needs Program/Startup wiring and checkpoint pin by the owning
   agent; the probe did not edit `Program.cs`.
3. **Cell view has no cell PNG export.** The Sprites tab can draw a cell frame
   (sample frame 0 of 6, 16x16), but no exporter exists for the cell picture.
   Before the guard, `ExportSpritePreview` exported the stale assembled sprite
   when a cell was shown; now it refuses explicitly and sprite buttons are
   disabled. A future cell export must use the bound cell raster, not the
   sprite document.
4. **Scripts tab has no export action.** The panel is read-only; menu preview
   export now refuses instead of exporting a stale sprite. Event scripts and
   Battle actions do have preview PNG exports and both wrote files.
5. **Audio native export writes 0 bytes for SDAT stream parts.** WAV export is
   valid (1,112,796 bytes) and native formats are metadata-only in the summary;
   the probe called the native export directly. Confirm the UI disables or
   labels native export for SDAT streams; no change made in Agent 2 audio code.
6. **Model Overview/index extraction needs a real-workspace run.** The model
   sample used a temp shadow workspace with absolute path rewrites because the
   reference workspace is read-only. The index had missing unrelated shadow
   files and rebuilt 8,804 contexts with warnings; target context still opened
   and previewed. A clean real workspace index and glTF export must be run on
   Jay's machine. Also `Program.cs`/StartupService model index cache behavior
   is not changed here.
7. **Menu/tab state quirks.** `NavPackages`, `NavGamefonts` and `NavResearch`
   leave `ActiveSection` as All Files while the target open for Packages/Game
   fonts shows section Text; `NavResearch` keeps the previous `Game fonts is
   open...` status. `NavModels` initially shows `0 model files` until the lazy
   index completes. These are minor but should be checked in a real window.
8. **Symbols and Player Preview are optional/controlled surfaces.** Symbols
   reports unavailable because no optional symbol evidence package is
   configured; Player Preview opens with a prompt to select a controlled
   3D-compatible sample. Neither is one of the 14 required viewer targets in
   this sample set.
9. **All Files startup still takes seconds to fill rows.** The fix removes the
   UI-thread JSON parse and makes the tab select quickly, but the worker load
   of 104,031 rows still takes about 3.7-4.5 s JSON plus apply on this desktop,
   so rows appear after the window is up. "Fast" must be judged on the fresh
   exe/real screen; no claim is made that the full 104,031-row list appears
   instantly.

## 7. What still needs a real window on Jay's screen

- First launch of the fresh exe with the prepared workspace: confirm All Files
  is visibly the default top tab, the window is interactive while the worker
  loads, and the row grid fills with 104,031 entries without a blank or hung
  window. Record wall time on the real cache (warm and cold).
- DPI check at 100%, 125% and 150%: navigation buttons, All Files filter row,
  splitter, list columns, details/hex pane, status text and scroll bars.
- Keyboard and focus check with a real keyboard and screen reader: Ctrl+F from
  list and from details, Ctrl+F from shared Search, Ctrl+Backspace, Enter open,
  Escape/close, double-click drill and open, Up/breadcrumb back, unknown-row
  and refused-open speech.
- Visual preview checks for all 14 targets: texture/sprite/map 2D/3D/model
  canvas, audio playback controls, text table rows, package members, game font
  sheets, cell frame, scripts/event/battle grids, movie playback, Fonts tab
  availability after wiring.
- Export save dialogs: confirm each button/dialog writes the displayed asset
  and the exported file opens; check model glTF, cell (once wired), Scripts
  (once wired), Fonts preview (once wired), Audio native gating and Movie MP4
  in a fresh folder.
- Clean-room first launch and install/first-launch instructions; full 139-suite
  gate and pipeline on the merged head.

## 8. Addendum after final build/probe

- Final Release build: exit 0, 0 errors. Full compile reported 11 pre-existing
  warnings; final incremental build reported 2 NU1510 warnings.
- Model probe B7: target opened and previewed; `canGltf=True`; glTF written
  (`T00GDS01.gltf`, SHA-256
  `fb928a42ed5a78b419a810e5573d3a9ceec4c91cb304fc2a9ff467c3b895cb13`).
  Animation row still fails in Models with `Converter produced no output
  directory.` (defect recorded in section 6).
- Helper drift baseline refreshed for `DqixTextureViewer.cs`: 5,786 differing
  lines in 256 hunks, SHA-256
  `6c629a2b73b7a3e90a2a06bcd09346d7c41cfbd2a642ecdcc61fee07264f3ffe`;
  `Test-DqixHelperDrift.ps1` passed 18 checks.
- Probe and test temp folders were removed after the final run; no output was
  written to the reference workspace.

## 9. Branch `v1/23-navigation-defect-fixes` addendum (Agent 1)

Branch from `44fedbb`; no merge, no exe build, no tag move, no
`accept:release`. The probe used the Release `DQIXAssetExplorer.dll`, private
temp selections, private cache copy, temp exports, the read-only reference
workspace `a5bbe96f69256d97/b-7cba6c682658`, the USA ROM with hash
`a5bbe96...59b32`, and the 104,031-row inventory. Startup catalog was built
from the real checkpoint in the probe so no startup write touched the
reference workspace.

### 9.1 Fixed in this branch

1. **Animation rows route to Animations and open with real output.**
   `DqixAllFilesRoute.Route` maps category `animation` and formats
   `BCA0`/`BMA0`/`BTA0`/`BTP0` to `Animations`; model `BMD0` stays `Models`.
   `OpenMember` dispatches `Animations` to `OpenAnimationRow`, which selects the
   matching clip by filename and row SHA-256 in the existing Animations page.
   Real row `fat:1475!34!1` (`eb0000.nsbca`, SHA
   `eda23be4...ffdb0`) opened in `AnimationsTab` with `ActiveSection=Animations`,
   `ModelBrowser=null`, and no `Converter produced no output directory.`
   message. Selected clip path was
   `TEXTURE_EXPORT\assets\a007990\files\eb0000.nsbca` (SHA match true); status
   was `Animations: eb0000.nsbca - nsbca frame 0 of 11 - posed-model (posed on
   eb0000.nsbmd)`; `RenderPreviewAt(0,240,180)` returned a 240x180 image in
   `posed-model` mode; clip JSON export wrote 1,623 bytes, SHA-256
   `6114180068fc1f5007e01aa442ce92a954081d8067a544eb6b384e324fc7e54f`.
   Regression checks were added to `Test-DqixAllFilesPage.ps1` for the real
   row and route; the synthetic route case now expects `Animations`.
2. **Fonts tab default wiring in `Program.cs`.** `AttachFontPackage` sets
   `FontWorkspace` from the startup library workspace and
   `FontManifestSHA256` from the verified `startup.Fonts` package pin; it is
   called in normal startup, self-test startup, and the shell probe. With the
   real font package and its actual pin
   `401C1F5D609001236AFD7F89F98B7B6B82327F53F39F6F6B5A8B7D728740C982`, the
   probe invoked the real `Program.AttachFontPackage` helper and measured
   `FontsAvailable=True`, 539 entries, `CanExport=True`, `PreviewReady=True`,
   and the full control report (glyph grid, zoom, bank, details, confidence,
   export, MES panel/grid). Opening real MES row `fat:6447!6`
   (`font12eventN.mes`) through `OpenMember` gave `MesLoaded=True`, display
   `font12eventN.mes`, 134 glyphs, `MesPreviewReady=True`, tab `FontTab`; the
   MES panel reported a 12x12 fixed cell, 2,752 bytes total, and 134/134 strict
   Shift-JIS keys.
3. **Menu and status state now match the shown panel.** `ActiveSection`
   reports `Packages`, `Game fonts`, `Research` when those attached tabs are
   selected instead of leaving `All Files`; `NavResearch` resets the status to
   `Research: notes, citations and code references. Drafts stay in this
   workspace.` The probe clicked `NavPackages`, `NavGamefonts` and
   `NavResearch`: sections and tabs matched (`Packages`/`PackageTab`,
   `Game fonts`/`GameFontTab`, `Research`/`ResearchTab`), and the Research
   status had no stale `Game fonts is open` text. Navigating back to Packages
   and Game fonts kept the matching section names.
4. **Models shows indexing instead of `0 model files`.** `UpdateModelPaging`
   now disables paging until the lazy index is ready and shows `Models: indexing
   model files...` while busy, or `Models: the model index is not ready. The
   Models panel has the reason.` when not busy; `IndexReadyChanged` refreshes
   paging and glTF state. Probe clicked `NavModels` without pumping: initial
   status was `Models: indexing model files...`, `HAS_ZERO_MODEL_FILES=False`,
   `IndexReady=False`, `Busy=True`.
5. **Audio native export UI guard for SDAT streams.** The viewer attaches a
   guard to the existing `ExportAudioNative` button. For a selected `STRM` or
   zero-byte part it sets text `Export native (metadata only)`, disables the
   button, and sets an accessible description explaining that WAV export is
   offered instead and native would write an empty file. Probe on real
   `bgm.sdat` (726 parts): default `STRM #0` was disabled with that label;
   selecting `SWAR #1 sample #0` enabled `Export native`; selecting the stream
   again disabled it. No Agent 2 audio code was changed.

### 9.2 Checks on this branch

- Release build of `src/DqixDesktop/DqixDesktop.csproj`: exit 0, 0 errors,
  11 pre-existing warnings.
- `CompileAll2.ps1`: exit 0 (`compile ok`).
- `Test-DqixAllFilesPage.ps1`: exit 0, PASS 325 checks (synthetic gate
  fixture; includes the real animation row route regression).
- `Test-DqixAllFilesBrowser.ps1`: exit 0, 213 all-files assertions passed.
- `Test-DqixNavigationDpi.ps1`: exit 0, 25 assertions passed.
- `Test-DqixTestRegistry.ps1`: exit 0, PASS 2,973 checks (257 scripts,
  11 drivers, 139 gate suites, 5 unverified).
- `Test-DqixKeyboardEditing.ps1`: exit 0, 22 assertions passed.
- `Test-DqixHelperDrift.ps1`: exit 0, 18 checks passed after refreshing the
  inspected `DqixTextureViewer.cs` baseline for this branch (5,881 differing
  lines in 264 hunks, SHA-256
  `e338dc69b410d575087d76f3aac73493500772a74322ebd55568ea0114a564c4`); the
  loose root helper snapshot was not mirrored.
- Docs check `ci/Run-DqixPipeline.ps1 -Stage docs`: exit 0, PASS 1 check
  (369 tracked markdown files).

### 9.3 What remains / blockers

- **Reference workspace font checkpoint pins are stale.** The checkpoint
  `checkpoint/viewer-checkpoint.json` pins font manifest
  `03EB131ED7BE81BB209956B27B857B13DE3394E60E9626EC7CE859629B653BE1`, but the
  real `FONT_MASK_LIBRARY/manifest.json` SHA-256 is
  `401C1F5D609001236AFD7F89F98B7B6B82327F53F39F6F6B5A8B7D728740C982` (old pin
  present true, matches actual false); the stage-fonts receipt pin is also
  stale. `StartupService.BindFonts` must refuse this mismatch, so `startup.Fonts`
  is null on that reference workspace and normal startup will report a
  verification failure rather than opening the Fonts package; do not weaken
  pin verification. Refresh the checkpoint font pins/receipt in preparation (or
  use a fresh workspace) and rerun startup. The Fonts tab open and MES result
  above were verified with the real package and actual pin passed through the
  real `Program.AttachFontPackage` helper.
- **Underlying audio native API still writes 0 bytes for streams.**
  `DqixAudioInventory.ReadStream` sets `stream.Size = 0`; the viewer guard
  prevents the UI from saving an empty file, but `DqixAudioBrowser.ExportSelectedNativeTo`
  can still write 0 bytes if called directly. Agent 2 owns that fix.
- **Model index full real-workspace run** was not completed here (the probe
  only checked the initial indexing state); clean-room index and glTF remain.
- **Visual/DPI/keyboard acceptance on a real window** is still required; this
  branch used object-state probes and focused tests only.
- **Helper drift:** the loose root `DqixTextureViewer.cs` is an older helper
  snapshot and was not updated with main-window fixes; the drift baseline was
  refreshed only for this branch's compiled viewer changes.

## 10. Round 7 integration note (2026-12-16)

Merged into `release/v1.0-integration` in round 7, in order:

- `v1/22-navigation-gate-evidence` `44fedbb` -> `7177327`: this report, Ctrl+F focus on the visible All Files search, All Files worker load, 3D map row routing, stale Scripts/Cell preview export guards, and staged model glTF lifetime.
- `v1/23-navigation-defect-fixes` `6ffda31` -> `e3fe60c`: animation rows route to Animations and select clips by filename+SHA; `Program.AttachFontPackage` sets `FontWorkspace`/`FontManifestSHA256`; `ActiveSection` reflects Packages, Game fonts and Research; Models indexing status; audio STRM native export is disabled and labeled metadata only.
- `v1/21-textures-first-render-fix` `4b6aa2e` -> `0346705`: `nativeSectionRendered` in both `DqixTextureViewer.cs` copies; first-Textures navigation-DPI regression check; navigation tests aligned to the accepted workspace.

Product-code conflicts resolved: `src/DqixDesktop/DqixTextureViewer.cs` kept the `try/catch ReleaseStage(directory)` guard for audio while calling `RefreshAudioNativeGuard()` only after a successful open; `src/DqixDesktop/Shell/AnimationsPage.cs` kept both `System.Security.Cryptography` and `System.Text`. Both viewer copies contain the v1/21 fix; the helper-drift check passes (`DqixTextureViewer.cs` 5,892 differing lines / 265 hunks / `694a672cca9fce50`).

Still open after round 7:

- Reference workspace font checkpoint pins are stale: checkpoint pins font manifest `03EB131E...`, real `FONT_MASK_LIBRARY/manifest.json` is `401C1F5D...`, so default startup on that workspace will not bind the Fonts package until the pins/receipt are refreshed.
- `DqixAudioInventory.ReadStream` still reports stream size 0, so a direct `DqixAudioBrowser.ExportSelectedNativeTo` call can still write 0 bytes. The UI button is disabled for those parts.
- Model index full real-workspace run, Cell cell-PNG export, Scripts export action, Symbols/Player Preview controlled surfaces, real-window checks and a fresh portable exe remain.
- Release gate stays open exactly as before; no box improves without evidence. The final-head pipeline result is in the final report.
