# Phase 4 independent Windows acceptance QA — Agent 4, second half (2026-12-24)

Read-only QA of the green Phase 1 head `0330660334e3` (pipelines #590/#591) and the
portable exe `C:\ci\artifacts\DQIXAssetExplorer-0330660334e3.exe`. No product file was
edited. No exe was built. Real GUI windows were opened and driven on Jay's desktop with
UI Automation and screenshots. ROM and prepared workspaces were kept read-only; one
accidental write into the ROM parent folder by the app (a product defect, see Defects)
was removed by QA and the ROM folder was restored before closeout.

- QA branch: `work/q4-stabilization-qa` (first-half report commit `8b2a979`, based on
  integration head `6a0eda9`; exe under test built from `0330660334e3`, pipeline #590).
- Exe: 301,118,294 bytes, SHA-256
  `560281c80f0dad055d653709fc8252fce62713163f3a0df553a77085df38129e`,
  ProductVersion `0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222`,
  `apicula` present (62 occurrences).
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, read-only, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
  last write 2026-12-10T16:28:50.
- GUI workspace: QA temp copy of the fresh v1.1 workspace
  `C:\Users\johnn\AppData\Local\Temp\q4-wac-ws\ws\a5bbe96f69256d97`
  (inventory 104,031 rows). J: workspaces were never opened or edited by this run.
- Screenshots: 65 PNG files in `J:/q4-stabilization-qa/screenshots/`.
- Raw text evidence: `J:/q4-stabilization-qa/wac/evidence/` and
  `J:/q4-stabilization-qa/logs/viewer-startup-runs/`; committed text copy under
  `docs/workbench/evidence/phase4-second-half-2026-12-24/`.

Result words: **PASS**, **FAIL**, **NOT RUN**. A partial observation is not a pass.

| Row | Directive check (short) | Result | Main evidence |
| --- | --- | --- | --- |
| WAC-01 | Latest integrated executable | PASS | Pipeline #590/#591 facts, exe size/SHA-256/version, `-Version` from exe-alone copy, window opens in 27-40 s and is responsive |
| WAC-02 | All Files navigation and selection | PASS | 104,031 entries, 209 pages; paging, search, all six filters + Unknowns-only, Reset, selection, details, open supported row |
| WAC-03 | Generic inspection and raw export | NOT RUN (partial) | 24 metadata fields + Named reason, bounded hex, 3 plain range errors, raw export exact 20 bytes with destination status and repeat to a second folder; missing: same-folder repeat refusal in Generic inspector |
| WAC-04 | Representative resources from all 27 families | PASS | 27 rows: 26 opened, 1 blocked with named refusal; 26 screenshots + tsv |
| WAC-05 | Unsupported resources and named refusals | PASS | REFUSED, WRAPPER-ONLY, UNKNOWN, gap and generic rows show markers, reasons and raw hex; exact gap sentence; no crash |
| WAC-06 | Nested-container navigation | PASS | GPC2, PAC, NARC, GPC1, CountOffset children, breadcrumbs, Parent folder, All entries, leaf details/hex restored to 209 pages |
| WAC-07 | Batch export and destination behavior | FAIL | Single/batch/duplicate/cancel/sibling/protected-workspace verified; ROM parent folder export was NOT refused (wrote `al_qu.spr`); single export wrote no manifest |
| WAC-08 | Layout at 100%, 125% and 150% | FAIL | 150% observed: default and minimum-size windows show clipped labels/text; 100% and 125% screenshots not run |
| WAC-09 | Resizing, navigation, cancellation, repeated switching | FAIL | Resize/min/max/restore and 9 menu entries passed; Data > Gameplay became unresponsive >2.5 min and was killed; remaining walk not run |
| WAC-10 | Large inventories/resource lists responsive | NOT RUN (partial) | Timings measured and interactive; missing large-list scroll test and inventory-load progress/Cancel observation |
| WAC-11 | Clean portable execution from a fresh folder | NOT RUN (partial) | Exe-alone copy, `-Version`, fresh empty-workspace start screen, no side file beside exe; missing fresh ROM preparation and first launch after preparation |
| WAC-12 | Verify final exe and packaging artifacts | NOT RUN (partial) | Exe/ROM hashes unchanged, no DQIX process left, exe-alone folder clean; missing receipt/`dist\artifact.json`, verify-stage log, visual notices |

## Completed

- Read pipeline #590 (`3245082936`, SHA `0330660334e3`) and #591 (`3245117210`,
  SHA `6a0eda9`): gate jobs `19299235954` and `19299458173` success, each
  `PASS gate passed 151 suites with 14 skip report(s)`; #590 `package:portable`
  `19299235955` success (8 checks PASS, save artifact PASS); #591 package manual, not
  run. Facts in `pipeline-590-591-facts.txt`.
- Ran the fixed `scripts/Test-DqixViewerStartup.ps1` 5 times at `6a0eda9`: all 5
  exited 0 with 61 startup assertions passed (logs committed under
  `viewer-startup-runs/run1.log` .. `run5.log`). Temp roots: `r0313b071`, `r827041a4`,
  `r0865b914`, `rd9ba44cd`, `r6e286eb1`.
- Ran the 12 WAC scenarios in real GUI windows, one app instance at a time:
  `Run-WacCore.ps1` (WAC-01..05, WAC-06 first pass, WAC-12 desktop-only),
  `Run-Wac03Export.ps1` / `Run-Wac03Final.ps1` (WAC-03 raw export retest),
  `Run-Wac02Filter.ps1` and `Run-WacRecheck.ps1` (WAC-02 filters, WAC-06, WAC-08,
  WAC-10), `Run-WacExport.ps1` and `Run-Wac07Cancel.ps1` (WAC-07),
  `Run-WacNav.ps1` (WAC-09), `Run-WacClean.ps1` (WAC-11, WAC-12).
- Captured 65 screenshots in `J:/q4-stabilization-qa/screenshots/`: main window,
  WAC-02 search/reset/open/five filters, WAC-03 generic inspector/export, 27 WAC-04
  family shots, five WAC-05 class shots, five WAC-06 nested shots, five WAC-07
  export shots, WAC-08 150% layout, WAC-09 resize/maximized/hung shots, WAC-10
  large inventory, WAC-11 start screen.
- Found and corrected QA harness issues before classifying: (a) All Files export and
  Generic inspector extract buttons are hidden from the page by design
  (`DqixExportMenuCatalog.PageHidden`, `src/DqixDesktop/DqixTextureViewer.cs:27-77`,
  hidden by `HideFromPage` around lines 110-124) and are reached through the toolbar
  `Export` menu; the first WAC-03 missing-button FAIL was withdrawn after the menu
  path exported the exact 20 bytes; (b) combo filtering works through UIA expand and
  desktop list item selection; (c) WAC-06 returns to `Page 1 of 209` after the search
  box is cleared; (d) WAC-10 timings need a selected row before `OpenInViewer`;
  (e) WAC-07 batch cancel needed the cancel button handle read after extraction
  started.
- WAC-07 ROM-parent incident: the app exported `al_qu.spr` into
  `C:\Users\johnn\Desktop\v1-acceptance\rom` instead of refusing. QA deleted that
  single stray file immediately; the folder was checked back to one file `dqix.nds`,
  ROM SHA-256 unchanged. Recorded as defect Q4-2H-01.
- Fixed only the QA temp workspace copy ACL on `startup-cache` (inherited
  `BUILTIN\Administrators` ACE blocked the app's private-cache check). J: workspaces
  and product files untouched.
- Confirmed at closeout: 0 `DQIX*` processes, no Explorer window opened, no product
  files changed in `git status`.

## Verified

### WAC-01 — latest integrated executable (PASS)

Pipeline #590 built and packaged the exe from `0330660334e3`; pipeline #591 gate is
green at `6a0eda9` with the same 151-suite result. Exe size, SHA-256, file version and
`-Version` match on the original and on the single copied exe
(`J:\q4-stabilization-qa\wac11\only-exe\DQIXAssetExplorer.exe`). The copied exe
`-Version` exited 0 with stdout naming its own path and SHA-256. The main window
opened after 27-40 s (usual 28-30 s), title
`DQIX private library - original images and previews`, responsive; real inventory
loaded 104,031 entries. Receipt file itself is not on this host; that missing evidence
is recorded under WAC-12.

### WAC-02 — All Files navigation and resource selection (PASS)

- File > All Files reachable; 104,031 entries; 209 pages of 500; page 209 has 31 rows.
- Paging: Page 1 -> Page 2 -> Page 209 -> Page 208 -> Page 1 all changed rows/labels.
- Search `al_qu.spr`: 1 row, selection details 681 chars, hex 314 chars;
  `Open in viewer` opened `Sprite preview`.
- Filters exercised through the real combo boxes: Category (28 items -> sprite:
  1,526 rows, Page 1 of 4), Format (52 -> `#def`: 3 rows), Extension (52 -> `(none)`:
  6 rows), Container (8,193 items, selection changed results), Status (4 ->
  identified: 34,650 rows), Extraction (3 -> on-demand: 96,510 rows), Unknowns only
  (8,574 rows, Page 1 of 18).
- Reset filters: label `Page 1 of 209`, status
  `All Files: 104,031 of 104,031 entries | page 1-500 of 104031 | unknown 8,574 | refused 309`.
  The UIA list child count read 1000 briefly at reset; the visible label/status and
  the recheck run were correct (rows 500 after reload).
- No dead end: supported row opens named viewer; representative unsupported rows
  show named refusal or Generic inspector (WAC-04/WAC-05).
- Evidence: `wac-core-results.tsv`, `wac-02filters-results.tsv` (summary committed),
  `wac-recheck-results.tsv`; screenshots `WAC-02-all-files-search.png`,
  `WAC-02-all-files-reset.png`, `WAC-02-open-in-viewer.png`,
  `WAC-02-filter-*.png`, `WAC-02-unknowns-only.png`.

### WAC-03 — Generic inspection and raw export (NOT RUN, partial)

Observed for `overlay_0007.bin` (fat:7, overlay/overlay_0007.bin, 20 bytes):

- Generic inspector tab opened (1,592 ms); metadata file `generic-metadata.txt` has
  26 lines: 24 inventory fields (ResourceId, OriginalFilename, OriginalPath,
  ResourceCategory, DetectedFormat, DetectionConfidence, IdentificationStatus,
  ParsingStatus, ExtractionAvailability, Layer, SourceContainer, ParentResourceId,
  Offset, Size, CompressedSize, DecompressedSize, ChildCount, Depth, SHA256,
  Signature, ParseMessage, DuplicateOf, WorkspacePath, Note) plus `Named reason:
  No viewer for code entries yet.`
- Bounded hex: label `Bytes 0x00000000-0x00000013 (20 bytes) of 0x00000014`, 144
  chars; range 0/16 also worked.
- Offset/length errors are plain: `Length must be positive.`,
  `Offset is past the end of the resource. (Parameter 'offset')`,
  `Offset must not be negative.`
- Raw export through toolbar Export > `Extract original bytes...` wrote
  `overlay_0007.bin` 20 bytes, SHA-256
  `07d1d94d7d3269a1155925f01090a020e40387e8e8998fc3b4a1a3c633ca4d46`; status
  `Generic inspector: Extraction: wrote 1 file(s) to ...\exports-wac03\first`.
  A second export to a second folder produced the same byte count and SHA-256.
- Missing item: same-folder repeat refusal in the Generic inspector was not observed.
  Later scripted menu opens did not open the Export menu (UIA saw only the main menu
  bar), so this one sub-check stays NOT RUN. Existing-destination refusal was observed
  for the same extraction writer from All Files in WAC-07 (`already holds al_qu.spr`).
- Evidence: `wac-03generic-results.tsv`, `wac-03export-results.tsv`,
  `wac-03final-results.tsv`, `generic-metadata.txt`, `generic-uia-controls.txt`;
  screenshots `WAC-03-generic-inspector.png`, `WAC-03-generic-export.png`,
  `WAC-03-generic-export-done.png`.

### WAC-04 — representative resources from all 27 families (PASS)

27 families attempted; 26 opened (including Generic-inspector fallback with named
reason for texture, code, minimap-manifest and rom-region) and 1 blocked with the
named gap refusal. No exception and no dead end. Full row identity, paths, details
and pane text are in `wac-core-results.tsv`; one screenshot per family:

| Family | Representative | Route/tab or named result | Screenshot |
| --- | --- | --- | --- |
| texture | `p_a617.nsbtx` | Generic inspector, named texture-library refusal fallback | `WAC-04-texture.png` |
| minimap | `marker1.obg` | Maps (derived preview) | `WAC-04-minimap.png` |
| model | `F07M5200.nsbmd` | 3D models | `WAC-04-model.png` |
| text | `triggerD06.bin` | Strings | `WAC-04-text.png` |
| animation | `D12M0200.nsbma` | Animations | `WAC-04-animation.png` |
| package | `bg_cm_ec.gp2` | Packages (1 member) | `WAC-04-package.png` |
| texture-member | `obj_minimap.NCLR` | Texture members (NCLR swatch 128 colors) | `WAC-04-texture-member.png` |
| sprite | `al_qu.spr` | Sprite preview | `WAC-04-sprite.png` |
| collision | `C01A20D2.col2` | Maps (derived preview) | `WAC-04-collision.png` |
| map | `B01M3700.bmbl` | Maps (derived preview) | `WAC-04-map.png` |
| data-table | `itemdt_a_de.nat` | Data tables | `WAC-04-data-table.png` |
| cell | `tmap_ufix_obj.NCER` | Sprite preview | `WAC-04-cell.png` |
| cell-animation | `tmap_field_obj.NANR` | Sprite preview | `WAC-04-cell-animation.png` |
| unknown | `mons_dmy.bin` | Loose BIN | `WAC-04-unknown.png` |
| script | `B01M0500.bmdj` | Scripts | `WAC-04-script.png` |
| battle-action | `defaultaction.bact` | Battle actions | `WAC-04-battle-action.png` |
| event-script | `cmtClear.stb` | Event scripts | `WAC-04-event-script.png` |
| effect-table | `ev_feather.beff` | Effect tables | `WAC-04-effect-table.png` |
| code | `overlay_0007.bin` | Generic inspector | `WAC-04-code.png` |
| screen-layer | `lay_mm.lia` | Screen layers | `WAC-04-screen-layer.png` |
| font | `font10msg.mes` | Fonts | `WAC-04-font.png` |
| movie | `TD_nouhin_DS_form.mods` | Movies | `WAC-04-movie.png` |
| sound-defines | `bgm.sadl` | Sound defines | `WAC-04-sound-defines.png` |
| audio | `bgm.sdat` | Audio | `WAC-04-audio.png` |
| minimap-manifest | `C01M0001.MBK` | Generic inspector, named reason | `WAC-04-minimap-manifest.png` |
| rom-region | `banner.bin` | Generic inspector, named reason | `WAC-04-rom-region.png` |
| unreferenced | `gap_0x04D539FC.bin` | Blocked, stays All Files: `All Files: No panel for this format yet (unreferenced): gap_0x04D539FC.bin - Unknown entry: no viewer can be chosen for it.` | `WAC-04-unreferenced.png` |

### WAC-05 — unsupported resources and named refusal messages (PASS)

- REFUSED `D04M02E1.bmed`: details marker `[REFUSED]` and `REFUSED: refused: type byte
  is not LZ10.`; raw hex available (314 chars shown); Scripts tab displayed 11
  instruction rows; screenshot `WAC-05-refused.png`.
- WRAPPER-ONLY `B00M0000.bats`: marker `[UNKNOWN] [WRAPPER-ONLY]`, reason
  `WRAPPER-ONLY: decoded to unknown payload; bytes remain available.`, raw hex shown;
  screenshot `WAC-05-wrapper-only.png`.
- UNKNOWN `mons_dmy.bin`: marker `[UNKNOWN]`; stayed on All Files with status
  `All Files: fat:6512 | Bytes 0x00000000-0x0000003F (64 bytes) of 0x00000524` and
  64-byte hex; screenshot `WAC-05-unknown.png`. (The same row opened Loose BIN in
  WAC-04.)
- Gap `gap_0x04D539FC.bin`: exact named refusal in status (see WAC-04 table), raw
  4-byte hex `FF FF FF FF`; screenshot `WAC-05-gap.png`.
- Generic fallback `overlay_0007.bin`: opened Loose BIN tab showing structured rows
  and raw hex; screenshot `WAC-05-generic.png`. (Same row opened Generic inspector in
  WAC-03 and WAC-04-code; both routes give bytes, no dead end. Route difference is
  noted for owner review.)
- Evidence: `wac-core-results.tsv` WAC-05 lines; no crash or process leak in the run.

### WAC-06 — nested-container navigation (PASS)

- GPC2 `bg_cm_ec.gp2`: 1 child `bg_cm_ec.pac` (`{9 children}`); drilled to 9 PAC
  children; selected leaf `cm_win_clear_chara.bncg`, details show ResourceId
  `fat:42!0!6` and path
  `data/data/ani/bg_cm_ec.gp2!bg_cm_ec.pac!cm_win_clear_chara.bncg`.
- PAC `bg_btl3.pac`: 13 children; breadcrumb
  `All entries > bg_btl3.pac [fat:41] > Parent folder`.
- NARC `actdef.nsarc`: 1 child `default.bact`; breadcrumb
  `All entries > actdef.nsarc [fat:1469] > Parent folder`; Up/back returned.
- GPC1 `ev99_liner.gp1`: 2 children (`ev999993200.chr`, `ev999993210.chr`, NARC).
- CountOffset `tdata_fr.pac`: 17 children; breadcrumb
  `All entries > tdata.gp2 [fat:7514] > tdata_fr.pac [fat:7514!0] > Parent folder`.
- Parent folder, Up and All entries worked. In the recheck, after clearing the search
  box, All entries returned to `Page 1 of 209`, 500 rows and status
  `All Files: 104,031 of 104,031 entries | page 1-500 of 104031 | unknown 8,574 | refused 309`.
- Evidence: `wac-core-results.tsv` WAC-06 lines, `wac-recheck-results.tsv`;
  screenshots `WAC-06-nested-container.png`, `WAC-06-PAC.png`, `WAC-06-NARC.png`,
  `WAC-06-GPC1.png`, `WAC-06-CountOffset.png`.

### WAC-07 — batch export and destination-folder behavior (FAIL)

Verified good:

- Folder dialog Cancel: dialog closed, status unchanged.
- Single export `al_qu.spr` to `...\exports-wac07\single`: 494 bytes, SHA-256
  `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4`, status
  `All Files: Extraction: wrote 1 file(s) to ...`.
- Repeat to same folder refused with named reason: `wrote 0 file(s) ... 1 failure(s):
  fat:35: Export refused: "...\al_qu.spr" already holds al_qu.spr; choose a new name.`
  Existing file unchanged.
- Protected workspace refused: `... is inside a protected location ... Choose a
  destination outside the ROM, the data workspace, the application folder and any
  prepared build.` No file written in workspace.
- Same-drive sibling folder `...\ws-sibling-export` allowed; file written correctly.
- Duplicate basenames (`cm_win_clear_chara.bncg` in `bg_cm_ec.gp2` and
  `bg_cm_hc.gp2`): 9 rows named, 2 selected; wrote 2 files under distinct relative
  paths (`data\data\ani\bg_cm_ec.gp2!bg_cm_ec.pac!cm_win_clear_chara.bncg` and
  `...bg_cm_hc.gp2!bg_cm_hc.pac!cm_win_clear_chara.bncg`), both 48 bytes SHA-256
  `ad31f4068cf5968f4f308fc637f1a3b7e43fc533dcb3f48c95dad85ac5787101`, no overwrite,
  plus `extraction-manifest.txt` (294 bytes) with both entries.
- Batch sound-defines: 4 rows selected -> 4 files under `data\data\sound\...`
  plus manifest 447 bytes, staging clean (only `members` directory).
- Batch cancel on 500 texture-member rows (Page 1 of 12): cancel pressed; final
  status `All Files: Extraction: wrote 117 file(s) to ...\batch-cancel; cancelled after
  117 of 500 file(s)`; 118 files on disk including `extraction-manifest.txt` (17,374
  bytes); staging before and after only `members` directory.
- Bound check: page maximum 500 rows selected (500 rows/page; >500 rows cannot be
  selected on one page). The app accepted the 500-row selection and completed/cancelled
  batch behavior above. Explicit >500 refusal path was not reachable through the UI.

Failures / gaps:

- **ROM parent folder not refused (FAIL):** choosing
  `C:\Users\johnn\Desktop\v1-acceptance\rom` wrote `al_qu.spr` (494 bytes) with status
  `wrote 1 file(s) to ...\rom`; folder file count went 1 -> 2 and the stray file was
  removed by QA. This violates the directive criterion "protected locations and ROM
  parent folder are refused". See Defect Q4-2H-01.
- **Single export wrote no manifest:** the single folder contains only `al_qu.spr`
  (`NO-MANIFEST-FOUND`); batch paths write `extraction-manifest.txt`. The directive
  criterion says single and batch extract write a valid manifest. See Q4-2H-04.
- Harness count check for duplicates reported FAIL because it expected 2 files but
  the folder also holds the manifest (3 entries); the actual duplicate behavior
  passed on the file list and manifest.

Evidence: `wac-export-results.tsv`, `wac-07cancel-results.tsv`;
screenshots `WAC-07-main.png`, `WAC-07-single-export.png`,
`WAC-07-duplicate-basenames.png`, `WAC-07-batch-export.png`,
`WAC-07-batch-cancel.png`.

### WAC-08 — layout at 100%, 125% and 150% scaling (FAIL)

- Host physical display 1920x1080; app main window `GetDpiForWindow = 144`
  (150% scaling); default window physical 1350x850.
- 150% screenshot `WAC-08-layout-150.png` shows clipping at default window size:
  filter combo text clipped (`(all categorie`, `(all format`, `(all exten`), hex
  toolbar label clipped at the right (`Hex byte...`), bound note clipped
  (`...resource-relativ`), and the second bottom status line cut by the window edge.
- At the enforced minimum size (980x650; see WAC-09) `WAC-09-resize-small-900x650.png`
  shows the filters wrapped to a second row, the right details/hex tool row clipped
  at the right (`Hex byte`, bound note), and the bottom status lines clipped.
- Missing items: 100% and 125% full-window screenshots and inspection were not run;
  changing Windows display scaling needs display settings/sign-out. Partial
  observation is not a pass, and the observed 150% clipping already fails the "no
  clipping or unreachable control" criterion.

### WAC-09 — window resizing, navigation controls, cancellation and repeated switching (FAIL)

Observed:

- Resize: requested 1024x700 stayed 1024x700; requested 900x650 and 760x560 were
  clamped by the app to 980x650 (minimum usable size), responsive=True. Key controls
  reported inside window bounds by UIA at minimum and at 1024x700; visual clipping at
  980x650 remains (see WAC-08). Maximized to 1942x1102 physical, responsive, then
  restored to 1350x850 at 285,115. Screenshots `WAC-09-resize-minimum-1024x700.png`,
  `WAC-09-resize-small-900x650.png`, `WAC-09-resize-smaller-760x560.png`,
  `WAC-09-maximized.png`.
- Menu walk passed for 9 entries with correct tab and heading:
  File > All Files (`All Files/AllFilesTab`); 2D > Textures > Open Textures
  (`Preview`, `Textures - original images`); 2D > Sprites > Open Sprites
  (`Sprite preview`); 2D > Fonts > Open Fonts (`Fonts/FontTab`); 2D > Battle UI >
  Open Battle UI (`Battle UI/SymbolTab`, `Battle UI - explicit palette contexts`);
  3D > Maps > Open Maps (`Maps (derived preview)/MapTab`); 3D > Models > Open Models
  (`3D models/ModelTab`); 3D > Player Preview > Open Player Preview
  (`Player Preview/PlayerPreviewTab`); 3D > Animations > Open Animations
  (`Animations/AnimationsTab`). Each responsive, 4.8-14.0 s per walk step.
- **Then Data > Gameplay > Open Gameplay (after Animations) made the app
  unresponsive:** at 17:28:21 and 17:28:59 the process reported `Responding=False`;
  CPU climbed 243.3 s -> 273.6 s in 38 s; working set 669 MB; no result row was
  produced. Desktop capture at 17:28:59 (`WAC-09-hung-data-gameplay.png`) shows the
  app repainted with `Text - strings with encoding evidence` / Gameplay data strings
  table and status `Gameplay load finished.`, yet Windows still reported not
  responding immediately before QA killed PID 17704. Recovery time after 2.5 min is
  unknown. See Defect Q4-2H-03.
- Not run after the stall: remaining Data menus (Audio, Packages, Movies, Research),
  Text > Text and Game fonts, View toggles, repeated viewer-switching rounds,
  File modal entries (Prepare a ROM, Export, Source/workspace repair), View
  Run self-test/About dialogs, close-during-work. Batch progress/Cancel was observed
  from WAC-07 (`extracting 74 of 500`, cancel after 117). Partial checks are not a
  pass.
- Evidence: `wac-nav-results.tsv` (FAIL row for Data > Gameplay plus manual
  observation rows).

### WAC-10 — large inventories and large resource lists stay responsive (NOT RUN, partial)

Measured on the real 104,031-row inventory in `wac-recheck-results.tsv`:
startup window 28 s; inventory ready 8.02 s after window; load 4,387 ms; page next
1,830 ms; page first 1,821 ms; search `al_qu.spr` 1,513 ms; selection + details
619 ms; reset 2,026 ms; Unknowns-only filter 1,704 ms; find row 2,433 ms; open
`al_qu.spr` 3,687 ms to `Sprite preview`; status/label responsive. Export progress
and cancel observed in WAC-07. Missing items: large resource-list scrolling could not
be driven through UIA (`ScrollPattern` unsupported on `AllFilesList`; not observed
with wheel/keyboard) and inventory-load progress/Cancel was not observed during the
4-5 s load. So WAC-10 is NOT RUN (partial), not a pass.

### WAC-11 — clean portable execution from a fresh folder (NOT RUN, partial)

- Single exe copy `J:\q4-stabilization-qa\wac11\only-exe\DQIXAssetExplorer.exe`:
  size 301,118,294, SHA-256 matches expected; folder before and after held only
  `DQIXAssetExplorer.exe`; `-Version` exit 0 with path and SHA-256, no stderr, no side
  file.
- Fresh empty workspace launch with isolated `LOCALAPPDATA` and no `DQIX_ROM`: the
  app opened its start screen after 1 s, title
  `DQIX Asset Explorer - prepare a workspace`, with workspace field filled with the
  test empty workspace and Prepare/Start controls; screenshot
  `WAC-11-exe-alone-empty.png`. Closing was clean (`clean=True`, 0 processes).
- The launch created `Runtime\code` and `Runtime\contract` files inside the chosen
  empty workspace (12 files in `Runtime\code` and `Runtime\contract`, listed in
  `wac-clean-results.tsv`); no files were added
  beside the exe. Isolated LOCALAPPDATA held only `Microsoft\Windows\Caches` folders.
- Missing items: fresh ROM preparation from the prepare dialog was NOT run (about
  100 min preparation and a fresh destination; not approved in this run) and first
  launch after fresh preparation was therefore not observed. The start screen is not
  an error dialog but the All Files default after prepared first launch remains
  unverified.

### WAC-12 — verify the final exe and packaging artifacts (NOT RUN, partial)

Observed closeout: main exe size 301,118,294 and SHA-256
`560281c80f0dad055d653709fc8252fce62713163f3a0df553a77085df38129e` unchanged;
ROM `dqix.nds` 268,435,456 bytes SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
last write 2026-12-10T16:28:50 unchanged; 0 `DQIX*` processes left; exe-alone
folder only the exe; no visible Explorer window. WAC-12 desktop-only line recorded
private bytes 902,832,128, no network socket or admin prompt observed.
Missing items: signed build receipt/`dist\artifact.json` (no `**/*artifact*.json`
found in the worktree), verify-stage log for `0330660334e3`, and visual
notices/license confirmation. Partial closeout is not a pass.

### Fixture-gap classifications

1. **`Test-DqixWorkspaceContract` missing `preferences` in the legacy accepted copy —
   fixture defect.** `tests/v1-01/Test-DqixWorkspaceContract.ps1:325` asserts
   `its settings folder is there` and requires root `preferences`.
   `src/DqixDesktop/Workspace/WorkspaceContract.cs:78` sets
   `LegacySettings = "preferences"`, `:114` resolves `paths.Settings = FolderOf(...)`,
   and `:464-472` returns `root\legacy` only if that folder exists, otherwise the
   contract folder. The accepted legacy copy
   `J:/q4-coverage/ws-copy/b-0cf8eb52468f` has no root `preferences` (first-half run:
   91 PASS then fail at `its settings folder is there`; older layout keeps preferences
   under `VIEWER_USER_DATA\preferences`). Test and contract agree on the current
   layout; the legacy copy is the wrong fixture for this assertion. Run on a
   current-layout/fresh v1.1 workspace, or update the fixture/expectation owner.
2. **Real-mode All Files needs `UNIVERSAL_INVENTORY\universal-inventory.json` —
   test/fixture defect, not a product defect.**
   `scripts/Test-DqixAllFilesPage.ps1:753` asserts the lazy startup placeholder
   (`open this tab`) for `$validStartupPage` after `SetWorkspace($Workspace)` but it
   never calls `SetInventoryPath($Inventory)`. Product
   `src/DqixDesktop/Shell/AllFilesPage.cs:708-719` resolves
   `UNIVERSAL_INVENTORY\universal-inventory.json` under the workspace
   (`InventoryPath` at `:1245-1248`); `MissingInventoryMessage()` at `:1422` and the
   startup check at `:1453-1457` show the missing-inventory message when that
   in-workspace file is absent. The test's explicit `-Inventory` override
   (`scripts/Test-DqixAllFilesPage.ps1:597-621`) configures the test loader, not the
   page object, so a workspace without the in-workspace inventory fails the
   placeholder assertion even with `-Inventory`. Product behavior matches the
   workspace contract (fresh v1.1 workspace with in-workspace inventory passes);
   fix is to run real-data mode on a prepared workspace that has
   `UNIVERSAL_INVENTORY\universal-inventory.json` (or wire explicit inventory into
   the page test fixture).
3. **Generic inspector extract / All Files export controls missing from page UIA —
   harness gap, not a product defect.** `GenericInspectorExtract` (source
   `src/DqixDesktop/Shell/AllFilesPage.cs:2511,2542`) and All Files export buttons are
   listed in `DqixExportMenuCatalog.PageHidden` (`src/DqixDesktop/DqixTextureViewer.cs:27-77`)
   and hidden on the page by `HideFromPage` (~`:110-124`), then exposed in the
   toolbar `Export` menu. `generic-uia-controls.txt` has 0 `Extract` matches by
   design. Access through the Export menu passed raw export (WAC-03) and all
   All Files extracts (WAC-07).

### ViewerStartup fix, five runs at `6a0eda9`

All five runs of the fixed `scripts/Test-DqixViewerStartup.ps1` exited 0 with 61
startup assertions passed:

| Run | Exit | Assertions | Temp root | Log |
| --- | ---: | ---: | --- | --- |
| 1 | 0 | 61 | `C:\Users\johnn\AppData\Local\Temp\dqix-t\vs\r0313b071` | `viewer-startup-runs/run1.log` |
| 2 | 0 | 61 | `C:\Users\johnn\AppData\Local\Temp\dqix-t\vs\r827041a4` | `viewer-startup-runs/run2.log` |
| 3 | 0 | 61 | `C:\Users\johnn\AppData\Local\Temp\dqix-t\vs\r0865b914` | `viewer-startup-runs/run3.log` |
| 4 | 0 | 61 | `C:\Users\johnn\AppData\Local\Temp\dqix-t\vs\rd9ba44cd` | `viewer-startup-runs/run4.log` |
| 5 | 0 | 61 | `C:\Users\johnn\AppData\Local\Temp\dqix-t\vs\r6e286eb1` | `viewer-startup-runs/run5.log` |

## Remaining

- WAC-03: same-folder repeat refusal of Generic-inspector raw export (Export menu
  opening was unreliable in later scripted retests); all other WAC-03 items observed.
- WAC-08: 100% and 125% full-window screenshots and layout inspection (needs Windows
  display scaling change and sign-out); 150% clipping needs product fix and retest.
- WAC-09: Data > Audio, Packages, Movies, Research; Text > Text and Game fonts; View
  toggles; repeated viewer-switching rounds; File modal entries (Prepare a ROM,
  Export, Source and workspace repair); View self-test/About; close during work.
- WAC-10: large resource-list scrolling measurement (UIA ScrollPattern unsupported);
  inventory-load progress/Cancel observation during load.
- WAC-11: fresh ROM preparation from the prepare dialog and first launch after
  preparation (fresh destination, about 100 min, explicit approval needed).
- WAC-12: signed build receipt/`dist\artifact.json`, verify-stage log for
  `0330660334e3`, visual notices/license confirmation.
- WAC-07: explicit >500-row selection is not reachable through the page UI (500 rows
  per page, page maximum selected); owner to confirm the UI bound is intended or
  expose a >500 test path. Single-row manifest behavior needs owner decision/fix.
- Close-during-work behavior in WAC-09 and the intermittent close delay noted in
  Defects need retest after fixes.

## Measurements

- Exe: 301,118,294 bytes; SHA-256
  `560281c80f0dad055d653709fc8252fce62713163f3a0df553a77085df38129e`;
  version `0.8.0+0330660334e3.0330660334e35682f7f56c4eb6707819c7b8c222`;
  `apicula` 62 occurrences.
- Host: physical screen 1920x1080; display scaling 150% (`GetDpiForWindow=144`,
  registry `LogPixels=144`, `AppliedDPI=96`; non-DPI-aware PowerShell sees
  virtualized 1280x720/96 dpi); app default window physical rect 1350x850 at 285,115,
  logical 900x567; enforced minimum window 980x650 physical; maximized 1942x1102
  physical at -11,-11.
- Startup: main window first appears 27-40 s across runs (core 28 s, recheck 28 s,
  WAC-03 export 27 s, WAC-07 27 s and 30 s, nav 29 s, WAC-03 final retries 29/32/33/40 s);
  exe-alone start screen 1 s. Inventory ready 7.7-8.65 s after window; inventory load
  4,009-4,867 ms; 104,031 entries, 209 pages of 500 (last page 31), unknown 8,574,
  wrapper-only 504, refused 309.
- WAC-02: paging next 3,975 ms first run; last page 3,003-4,643 ms; search + select
  `al_qu.spr` 6,608 ms; open sprite 4,292 ms.
- WAC-03: generic inspector open 1,592 ms; metadata 26 lines/729 chars; hex 20 bytes
  (144 chars); export dialog 3,127 ms; 20-byte file SHA-256
  `07d1d94d7d3269a1155925f01090a020e40387e8e8998fc3b4a1a3c633ca4d46`.
- WAC-04: 26 opened, 1 blocked, 0 exceptions; 27 screenshots; representative opens
  19,650-37,871 ms (includes script search/selection/poll).
- WAC-07: single export dialog 3,132 ms; repeat refusal 3,047 ms; duplicate folder
  3 files (2 assets + manifest) 48 bytes each; batch sound 4 files + manifest
  447 bytes; batch cancel select 500 rows 20,408 ms, dialog 1,013 ms, cancel found at
  6,294 ms, 117 of 500 files written plus manifest 17,374 bytes, staging only
  `members`; batch sound staging only `members`.
- WAC-08/09 layout: 150% default 1350x850 and minimum 980x650 clipping; resize
  requests 900x650 and 760x560 clamped to 980x650; menu walk 4,779-13,990 ms per
  entry; 9 entries passed.
- WAC-09 unresponsive event: `Responding=False` at 17:28:21 (CPU 243.3 s) and
  17:28:59 (CPU 273.6 s) after opening Data > Gameplay; working set 669 MB; killed
  PID 17704 at about 17:29.
- WAC-10 timings: window 28 s; inventory ready 8.02 s; load 4,387 ms; page next
  1,830 ms; page first 1,821 ms; search 1,513 ms; selection + details 619 ms; reset
  2,026 ms; Unknowns-only 1,704 ms; find row 2,433 ms; open sprite 3,687 ms.
- CPU/host shared; timings are host-load dependent and not quiet-machine release
  measurements.
- Closeout: no DQIX processes left; exe and ROM hashes unchanged; WAC-09 desktop
  capture private bytes 902,832,128.

## Defects

| ID | Severity | Defect (product unless stated) | Evidence / file and line |
| --- | --- | --- | --- |
| Q4-2H-01 | High | ROM parent folder export is not refused. Selecting `C:\Users\johnn\Desktop\v1-acceptance\rom` wrote `al_qu.spr` (494 bytes) with status `wrote 1 file(s)`. QA removed the stray file; ROM folder back to `dqix.nds` only, SHA unchanged. | `src/DqixDesktop/Core/DqixResourceAccess.cs:149-150` only checks `destination == romFullPath`, not the ROM parent directory. `wac-export-results.tsv` `romParent` line. |
| Q4-2H-02 | High | 150% layout clipping at default 1350x850 and minimum 980x650: truncated filter combo labels, clipped hex toolbar label and bound note on the right, clipped bottom status lines; filters wrap at minimum size. | `WAC-08-layout-150.png`, `WAC-09-resize-small-900x650.png`; `src/DqixDesktop/Shell/AllFilesPage.cs:1013-1018` fixed combo widths and right-panel layout; visual inspection. |
| Q4-2H-03 | High | Opening Data > Gameplay after 3D > Animations left the window unresponsive for more than 2.5 minutes with CPU still climbing (243.3 s -> 273.6 s); killed PID 17704. Capture shows the Gameplay strings page painted with `Gameplay load finished.` while Windows still reported not responding. Recovery unknown. | `wac-nav-results.tsv` rows; `WAC-09-hung-data-gameplay.png`. |
| Q4-2H-04 | Medium | Single-row extract writes no manifest (single folder has only `al_qu.spr`), although the directive criterion expects a valid manifest for single and batch extract; batch writes `extraction-manifest.txt`. | `src/DqixDesktop/Shell/AllFilesPage.cs:2248-2258` (`ExtractSingle`) versus `:882,931` (`ExtractBatch` manifest); `wac-export-results.tsv` single line `manifest=[NO-MANIFEST-FOUND]`. |
| Q4-2H-05 | Low/Medium | Close after heavy All Files filtering occasionally did not complete within 15 s and needed a kill (`CLOSE FAIL clean=False killed=1 left=0` in the core run and the filter run); other runs (recheck, export, cancel, clean, WAC-03 export) closed clean. | `wac-core-results.tsv`, `wac-02filters-results-summary.tsv`; intermittent, cause not identified. |
| Q4-2H-06 | Low/Info | Same row `overlay_0007.bin` opened Generic inspector in WAC-03/WAC-04 but Loose BIN in WAC-05; both routes show bytes and no dead end. Owner to confirm intended route. | `wac-core-results.tsv` WAC-04/WAC-05 lines; `generic-metadata.txt`. |

Fixture/test defects (not product): (a) `Test-DqixWorkspaceContract.ps1:325` versus
legacy accepted copy lacking root `preferences`
(`WorkspaceContract.cs:78,114,464-472`); (b) `Test-DqixAllFilesPage.ps1:753` startup
placeholder assertion versus in-workspace inventory requirement
(`AllFilesPage.cs:708-719,1245-1248,1422,1453-1457`). Details in Verified.

Harness note: the initial "GenericInspectorExtract button absent" FAIL was a harness
gap, not a product defect — the button is intentionally hidden from the page and
moved to the Export menu (`DqixTextureViewer.cs:27-77`); the menu path exported the
exact bytes.

## Integration

- Branch `work/q4-stabilization-qa` contains first-half report commit `8b2a979` and
  this second-half report plus text evidence. Base integration head `6a0eda9`;
  pipeline #590 exe `0330660334e3`, pipeline #591 gate green at `6a0eda9` (151
  suites, 14 skip reports).
- Both remotes (`origin` and `gitlab-dqix`) receive branch
  `work/q4-stabilization-qa` with the report and text evidence; no product files,
  generated binaries, screenshots or full inventory dumps are committed. Raw
  screenshots and full logs remain under `J:/q4-stabilization-qa/`.
- No product source, test, registry, ledger or release file was edited. The QA temp
  workspace copy ACL change is outside the repository and J: workspaces were
  untouched. Closeout process count is 0 `DQIX*`; the stray ROM-folder export was
  removed and ROM hash verified.

## Next action

1. Product owner fixes Q4-2H-01 (protect the ROM directory as well as the ROM file),
   Q4-2H-02 (150% layout: combo widths, right hex toolbar/bound note, status bar
   clipping), Q4-2H-03 (Data > Gameplay responsiveness after Animations), Q4-2H-04
   (single-export manifest decision/fix), and Q4-2H-05 (close latency).
2. Retest WAC-07 destination cases (especially ROM parent folder), WAC-08 150% and
   complete 100%/125% with approved host display changes, and finish WAC-09 menu walk
   plus WAC-03 same-folder repeat and WAC-10 scroll measurement.
3. QA/test owner corrects the two fixture gaps: use a current-layout workspace with
   root `preferences` for `Test-DqixWorkspaceContract.ps1:325`, and use a prepared
   workspace with in-workspace `UNIVERSAL_INVENTORY\universal-inventory.json` (or wire
   explicit inventory into the page fixture) for `Test-DqixAllFilesPage.ps1:753`.
4. Get approval and a fresh destination for WAC-11 fresh ROM preparation (~100 min),
   then complete first launch after preparation and WAC-12 receipt/artifact/verify-log
   closeout.

## Blockers

- Host display scaling is fixed at 150% for this session; WAC-08 100% and 125%
  full-window checks need display settings change and sign-out.
- Fresh ROM preparation (~100 min) needs explicit approval and a fresh destination;
  WAC-11 fresh-preparation and post-preparation first launch stay unverified.
- Signed build receipt/`dist\artifact.json` and verify-stage log for `0330660334e3`
  are not present on this host; WAC-12 stays partial.
- Data > Gameplay unresponsiveness (Q4-2H-03) blocks completion of the remaining
  WAC-09 menu walk and repeated viewer-switch rounds.
- Generic inspector Export-menu opening was unreliable in later scripted retests,
  leaving the same-folder repeat sub-check of WAC-03 unobserved (overwrite refusal is
  covered for All Files extraction in WAC-07).
