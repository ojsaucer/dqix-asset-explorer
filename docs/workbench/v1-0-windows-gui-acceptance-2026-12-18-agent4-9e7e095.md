# Windows GUI acceptance report: integration exe 9e7e095 (V1.0, Agent 4, 2026-12-18)

Exe: `C:\ci\artifacts\DQIXAssetExplorer-9e7e0957d728.exe` (300,217,174 bytes,
SHA-256 `3c29b9bcebd6bd120802f38592a1308af9461bab9af48190a54d1119cecf7f89`,
version `0.8.0+9e7e0957d728`, canonical `9e7e0957d728c99dba0b3d8c1fc8f0529f2ae28d`).
No exe was built. The 96,568/96,568 raw-export hash verification is untouched
(only `MetadataStage.cs` changed in product code; no export, hash or
verification path was modified).

Workspace: fresh `C:\Users\johnn\Desktop\v1-acceptance\v10-fresh-9e7e095-2026-12-18`
(workspace `a5bbe96f69256d97`, build `b-251d452f2153`, 104,031 entries, 27
categories, 12/12 stages, validate and selfcheck passed; this session did not
re-prepare it).
Evidence: `C:\Users\johnn\Desktop\v1-acceptance\v10-gui-a4-2026-12-18\`
(`app\`, `scripts\`, `evidence\`, `screenshots\`, `exports\`). Branch
`work/agent4` off `9e7e095`.
Register: `docs/workbench/v1-0-gui-defect-register-2026-12-18-agent4-9e7e095.md`.
Method: PowerShell 5.1 UIA + Win32 messages on Windows; no physical mouse or
keyboard. Host CPU load was 100% during the later runs (19:00-02:30), so timings
in those runs are upper bounds.

## Completed

- Verified the exe copy (size + SHA-256), its `--version` output (6,056 ms) and
  that it runs from a folder that holds only the exe (portable copy, 6,499 ms,
  no extracted side files).
- Ran ten scripted real-window sessions against the fresh 9e7e095 workspace:
  `Run-NavProbe.ps1`, `Run-Small.ps1`, `Run-Extract.ps1`, `Run-Exports.ps1`,
  `Run-Exports2.ps1`, `Run-Cancel2.ps1`, `Run-Startup.ps1`, `Run-Main.ps1`,
  `Run-Viewers.ps1` (stopped by harness), `Run-CloseDiag.ps1`, plus
  `Run-Viewers2.ps1` and `Run-Viewers3.ps1` (see the run table in Verified).
- Covered all 22 All Files destinations, representatives of all 27 families
  (22 destinations + 8 extra family rows + 3 unsupported rows), generic
  inspector range/extract, nested package navigation (All Files and Packages
  tab), sprite and game font export/preview, batch export, cancellation,
  duplicate rows, protected destination refusal, folder-dialog cancel, startup
  (cold, warm, portable, no-workspace), workspace integrity before/after, and
  process cleanup.
- Fixed the root cause of the 68 blocked metadata rows (D below) with a
  regression test and registry entry.
- Updated the defect register with 9e7e095 fix status and evidence, and added a
  pointer in the e6aa2bb register.

## Verified

### Run table

| Script | Result file | Outcome |
| --- | --- | --- |
| `Run-NavProbe.ps1` | `evidence\gui-nav-results.tsv` | 16/16 sections switch (PASS); `N-CLOSE` FAIL (see D-03) |
| `Run-Small.ps1` | `evidence\gui-small-results.tsv` | 3/3 PASS: T1 unknowns-only, T2 Game Fonts return, T-CLOSE |
| `Run-Extract.ps1` | `evidence\gui-extract-results.tsv` | 5 PASS (`E1-GENERIC-EXTRACT`, `E2-DIALOG-CANCEL`, `E2-SINGLE-EXTRACT`, `E4-BATCH-EXPORT`, `E-CLOSE`); `E3-DUPLICATES` labelled FAIL by a harness file-count assertion, product output correct (2 data files + manifest, see below) |
| `Run-Exports.ps1` | `evidence\gui-exports-results.tsv` | UIA export buttons not found (D-04 evidence); `X-CLOSE` PASS |
| `Run-Exports2.ps1` | `evidence\gui-exports2-results.tsv` | 4 PASS via Win32 buttons (`X4-SPRITE-PNG`, `X4-RETURN-ALLFILES`, `X5-GAMEFONT-ORIGINAL`, `X5-GAMEFONT-SHEET`), `X4-SPRITE-GIF` disabled by design, `X4-SPRITE-PREVIEW` files confirmed on disk, `X-CLOSE` PASS |
| `Run-Cancel2.ps1` | `evidence\gui-cancel2-results.tsv` | 2 PASS: `C1-SELECT` 500 rows, `C2-BATCH-CANCEL` cancelled after 0 of 500 with 0 files and no manifest; `C-CLOSE` PASS |
| `Run-Startup.ps1` | `evidence\gui-startup-results.tsv` | 9 PASS: copy hash, version original/portable, no extra processes, cold start, extract dir, warm start x2, workspace integrity, final processes; no-workspace launch INFO |
| `Run-Main.ps1` | `evidence\gui-main-results.tsv` | 22 destinations: 19 opened (4 as section pages, 15 in tabs), 3 FAIL (all D-01: Text, Models, Audio); 8 family rows: 5 opened, 3 FAIL (2 harness UIA timeouts under load, 1 D-01 collision); 3 unsupported observed; nested PASS; package tab member FAIL (D-01); `S9-CLOSE-MAIN` FAIL (D-03) |
| `Run-CloseDiag.ps1` | `evidence\gui-closediag-results.tsv`, `evidence\close-trace.log` | 16 sections visited; first `WM_CLOSE` closed cleanly: `FormClosing reason=TaskManagerClosing cancel=False` then `Dispose disposing=True` 0.6 s later; harness shot step failed because the window was already gone (`C-ERROR`, harness label), `C-KILL` clean, 0 left |
| `Run-Viewers2.ps1` | `evidence\gui-viewers2-results.tsv` | 8 PASS (`W1-MODELS-OPEN`, `W1-MODEL-INDEX`, `W1-MODEL-PREVIEW`, `W1-MODEL-ANIM-PLAY`, `W1-MODEL-GLTF`, `W1-MODEL-REPEAT`, `W2-AUDIO-OPEN`, `W2-AUDIO-ARCHIVE-LOAD`, `W2-AUDIO-SEQUENCE-LOAD`, `W-CLOSE`), 2 harness-labelled FAIL (`W2-AUDIO-PLAY` stale regex, product status `Playing decoded stream`; `W2-AUDIO-SEQUENCE-PLAY` deliberate refusal because `Sequence 0` of `bgm.sdat` names no used bank) |
| `Run-Viewers3.ps1` | `evidence\gui-viewers3-results.tsv` | 3 PASS (`Z1-KEY-DOWN`, `Z4-D05-UIA-SECTION`, `Z-CLOSE`), 2 FAIL from harness limits (`Z2-MAPS-OPEN` MapViewStatus not found in UIA, `Z3-CELL-PLAY` CellPlay stayed disabled); `Z4-REPEAT-SWITCH` INFO |

### All 22 All Files destinations (`Run-Main.ps1` S4)

| Destination | Resource | Result | Time |
| --- | --- | --- | --- |
| D01 Text | `triggerD06.bin` | FAIL, D-01 refusal | 969 ms |
| D02 Animations | `fat:5540!2` BMA0 | OPENED, Animations tab, scan status shown | 1,765 ms |
| D03 Models | `F07M5200.nsbmd` | FAIL, D-01 refusal | 1,784 ms |
| D04 Packages | `fat:42` `bg_cm_ec.gp2` | OPENED, Packages tab (1 member `bg_cm_ec.pac`, 15,134 stored / 22,288 decoded / 15,192 file bytes) | 15,540 ms |
| D05 Textures | `fat:42!0!6` `cm_win_clear_chara.bncg` | OPENED, Generic inspector (new fallback; was refused on e6aa2bb) | 2,710 ms |
| D06 Maps | `fat:6457!60` OBG minimap | OPENED section Maps | 4,100 ms |
| D07 Scripts | `fat:5957!0` `M09M15E1.bmed` BMED, REFUSED tag | OPENED Scripts, 4 instruction rows | 1,229 ms |
| D08 Sprites | `fat:35` `al_qu.spr` | OPENED section Sprites | 4,020 ms |
| D09 BattleActions | `fat:1480` BACT | OPENED Battle actions | 1,578 ms |
| D10 EventScripts | `fat:6555` `cmtClear.stb` SB2 | OPENED Event scripts, 6 instruction rows | 1,375 ms |
| D11 DataTables | `fat:1481` `expadj.nat` NAT | OPENED Data tables, 3 rows | 1,903 ms |
| D12 Cell | `fat:1451` RECN | OPENED Sprite preview | 3,033 ms |
| D13 EffectTables | `fat:3241!1` BEFF | OPENED Effect tables | 1,881 ms |
| D14 ScreenLayers | `fat:1145` LI5 | OPENED Screen layers | 2,021 ms |
| D15 Fonts | `fat:6447!79` MES | OPENED section Fonts | 4,530 ms |
| D16 ScriptDAT | (see TSV) | OPENED | see TSV |
| D17 Movies | (see TSV) | OPENED | see TSV |
| D18 GameFonts | (see TSV) | OPENED section Game fonts | see TSV |
| D19 SoundDefines | (see TSV) | OPENED | see TSV |
| D20 Audio | `bgm.sdat` | FAIL, D-01 refusal | 1,430 ms |
| D21 LooseBIN | (see TSV) | OPENED | see TSV |
| D22 GenericInspector | `overlay_0007.bin` | OPENED Generic inspector | 2,576 ms |

Tally: 19 opened, 3 FAIL (all D-01). The remaining rows are recorded in
`evidence\gui-main-results.tsv` with tab, status and timing.

### 27 family representatives and unsupported rows

Across the 22 destinations and the 8 extra family rows, all 27 categories
(`27 categories` in the fresh inventory: text, model, audio, animation, font,
battle-action, event-script, data-table, cell, effect-table, screen-layer,
script-dat, movie, game-font, sound-define, loose-bin, generic-inspector,
unknown, map, minimap, texture, collision, sprite, package, and the remaining
sections covered by the destinations above) were exercised. Extra rows:

| Row | Resource | Result |
| --- | --- | --- |
| F22 unknown | `mons_dmy.bin` | FAIL, harness UIA timeout `0x80131505` under 100% host load (known 35.9 s outlier on e6aa2bb); not a product error message |
| F23 map | `B01M3700.bmbl` | FAIL, harness UIA timeout under load; Maps section itself opens (D06) |
| F24 texture | `p_a617.nsbtx` | OPENED Generic inspector | 
| F25 cell-animation | `tmap_field_obj.NANR` | OPENED Sprite preview |
| F26 | `obj_minimap.NCLR` | OPENED Generic inspector (was refused on e6aa2bb) |
| F27 | `C01M0001.MBK` | OPENED Generic inspector |
| F28 rom-region | `region:banner` | OPENED Generic inspector |
| F29 collision | `C01A20D2.col2` | FAIL, D-01 refusal in Maps |
| Refused script | `D04M02E1.bmed` (within `D04M02E1.mse`) | OBSERVED: REFUSED tag in details, still opens Scripts tab |
| Wrapper-only | `B00M0000.bats` LZ10 from `ats_B.ambl` | OBSERVED: `[WRAPPER-ONLY]` note, opens Scripts tab, 3,497 ms |
| Unreferenced gap | `gap_0x04D539FC.bin` | OBSERVED: `All Files: No panel for this format yet (unreferenced): gap_0x04D539FC.bin - Unknown entry: no viewer can be chosen for it.` |

Family row tally: 5 opened, 3 FAIL (2 harness timeouts, 1 D-01). Unsupported
rows: 3/3 observed with the expected messages.

### Generic inspector, nested packages, exports

- `E1-GENERIC-RANGE`: metadata, bounded hex `0x00000000-0x0000002F (48 bytes)`
  for `fat:42!0!6`, range call `hex0Len=144`.
- `E1-GENERIC-EXTRACT` PASS: `overlay_0007.bin`, 20 bytes, SHA-256
  `07d1d94d7d3269a1155925f01090a020e40387e8e8998fc3b4a1a3c633ca4d46`, matches
  inventory; written to `exports\extract-2026-12-18\generic`.
- `S6-NESTED-ALLFILES` PASS: `fat:42` -> 1 child `bg_cm_ec.pac` (`{9 children}`)
  -> 9 children; breadcrumbs `All entries / bg_cm_ec.gp2 [fat:42] /
  bg_cm_ec.pac [fat:42!0]`; `Parent folder` returns 1 child; status texts count
  visible children.
- `S6-PKG-TAB`: Packages tab opened `bg_cm_ec.gp2`; member `bg_cm_ec.pac` listed
  and selectable; `Open member` FAIL with D-01 refusal.
- `E2-DIALOG-CANCEL` PASS: folder dialog closed, no file written, status kept.
- `E2-SINGLE-EXTRACT` PASS: `al_qu.spr`, 494 bytes, SHA-256
  `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4`, in
  `exports\extract-2026-12-18\single`.
- `E2-PROTECTED`: destination set to the workspace root: `wrote 0 file(s) ... 1
  failure(s): fat:35: Export refused: ... is inside a protected location ...`;
  workspace unchanged.
- `E3-DUPLICATES`: two rows named `cm_win_clear_chara.bncg` from
  `bg_cm_ec.gp2!bg_cm_ec.pac` and `bg_cm_hc.gp2!bg_cm_hc.pac`; both extracted
  (`detailsDuplicateOf=True`), 2 data files with equal SHA-256 + 1 manifest =
  3 files; harness labelled FAIL only because it counted the manifest as a data
  file (harness assertion patched afterwards; product behaviour correct).
- `E4-BATCH-EXPORT` PASS: 4 sound defines from selection -> 4/4 SHA-256 matched
  + `extraction-manifest.txt` in `exports\extract-2026-12-18\batch-sound`.
- `E5-BATCH-CANCEL` OBSERVED-COMPLETED: Cancel not reachable by UIA
  (`cancelHwnd=0`); 500 files written in 20,586 ms after folder accept.
- `C2-BATCH-CANCEL` PASS via Win32 Cancel: `cancelAtMs=3359`; status `wrote 0
  file(s) to ...\exports\cancel2-2026-12-18\batch; cancelled after 0 of 500
  file(s)`; 0 files, no manifest.
- `X4-SPRITE-PNG` PASS: `current.png` 303 bytes SHA-256
  `d02279de11ae97088910ae765b1cebdd577161ca7859aba901368de9abcdb842`,
  `assembled-export.json`, `verification.json` under
  `exports\exports2-2026-12-18\sprite-png\assembled-66e9a69306ec45fb85c76b8a43e52cf7\`;
  `INCOMPLETE.txt` seen transiently during the write.
- `X4-SPRITE-PREVIEW`: files confirmed on disk under
  `exports\exports2-2026-12-18\sprite-preview\preview-620b388d670e44479d533bfdde39b65a\`:
  `preview.png` 303 bytes SHA-256 `d02279de...` (same as current PNG),
  `preview-export.json` 893 bytes SHA-256
  `2422ee52a64be9ba86b1a51b7098c409f9151d63aadb25e7d021e70fc974b3a0`,
  `verification.json` 123 bytes SHA-256
  `60066af032d4b893377b71933d84355f9a1a5f24a39a8a5431df1ee5cb715fe2`.
  The harness read the status after 1.2 s, before the worker finished; no error.
- `X5-GAMEFONT-ORIGINAL` PASS: `fi_me.bin` 3,473 bytes SHA-256
  `d4801e978bd6925ecc6371c460f8aac0201eb8f59a014fe4065231eb78b9b66f`,
  `fd_me.bin` 2,416 bytes SHA-256
  `96ace349b86b5fa6799ef74cd023281fb499c41126a0fc6e358225a53333897f`,
  `font.json` 25,759 bytes SHA-256
  `8f4b5ee165d721a91f831bc8c347b49944f4b5d2e654d0ea26f3753b1f3baefe`.
- `X5-GAMEFONT-SHEET` PASS: 244 files, `font.json` SHA-256 `8f4b5ee1...`.
- Export directory organisation: viewer exports go to
  `<chosen>\<kind>-<hash>\`; All Files extractions to
  `<chosen>\data\data\...\file` plus `extraction-manifest.txt`; collision
  behaviour: unique folder per chosen destination, no overwrite of existing
  files (repeat with same folder refused duplicate writes only where protected).

### Known defects retest on 9e7e095

| Defect | Status on 9e7e095 | Evidence |
| --- | --- | --- |
| D-01 staged member refused | STILL OPEN; `fd9f90d` is an ancestor but GUI routes still take `session.Extract` | `gui-main-results.tsv` S4-D01/D03/D20, S5-F29, S6-PACKAGE-TAB; `gui-viewers-results.tsv` V1/V3 |
| D-02 Game Fonts return | FIXED | `gui-small-results.tsv` T2 PASS; `gui-exports2-results.tsv` X4-RETURN-ALLFILES PASS; observation O-07 stale status text |
| D-03 slow `WM_CLOSE` | STILL OPEN (intermittent) | `Run-Main` S9 FAIL (20 s, killed), `Run-NavProbe` N-CLOSE FAIL (15 s, killed); `Run-CloseDiag` closed cleanly in <1 s with trace `FormClosing cancel=False`, `Dispose` +0.6 s; focused runs close clean (`Run-Small`, `Run-Extract`, `Run-Exports2`, `Run-Cancel2`, `Run-Startup`, `Run-Viewers2`, `Run-Viewers3` Z-CLOSE PASS after 11.5 min) |
| D-04 export/Cancel buttons not reachable by UIA | STILL OPEN (partial) | `Run-Exports` X1/X3 not found; `Run-Extract` E5 `cancelHwnd=0`; Win32 works (`Run-Exports2`, `Run-Cancel2`); Models `Export glTF...` IS found and enabled by UIA (`Run-Viewers2` W1-GLTF-BUTTON); map export buttons not reached (O-17) |
| D-05 section switch hang | NOT REPRODUCED | `Run-NavProbe` 16/16 PASS (Win32); `Run-Main` UIA InvokePattern OK; `Run-Viewers3` Z4-D05-UIA-SECTION PASS (invoke 1,005 ms, switch 2,544 ms, responding) |

### Startup, workspace and cleanup

- P0 copy SHA match; P1 version original 6,056 ms, portable copy 6,499 ms, 0
  stray processes.
- Cold start: window 72 s, inventory +41.38 s, app load 4,557 ms, WS 478.8 MB,
  closes clean. Warm 1: window 91 s, inventory +37.49 s, app load 7,436 ms, WS
  496.6 MB, clean. Warm 2: window 49 s, inventory +14.75 s, app load 3,772 ms,
  WS 483.5 MB, clean.
- Portable run (`DOTNET_BUNDLE_EXTRACT_BASE_DIR` set): window 89 s, inventory
  +27.06 s, app 3,726 ms, folder unchanged, clean.
- No-workspace launch: main shell opens, window 141 s (INFO; no start-screen
  text observed, sections present), closes clean.
- Workspace integrity: 4 tracked workspace files UNCHANGED after the startup
  battery; final process check 0 processes.
- No app processes remain after any run (`Get-A4OwnedPids` / `left=0`).

## Remaining

- D-01 root-level route fix (owning agent; see register for trace hint), then a
  new exe retest.
- D-03: reproduce with trace on a second long session and bound the shutdown
  wait (owning agent); the failed sessions showed killed=1 after 15-20 s, the
  traced diagnostic closed in under 1 s, so the trigger is not yet isolated.
- D-04: expose Sprite/Game fonts/Packages export buttons and batch Cancel to
  UIA (`AccessibleObject` / `AutomationProperties`) or document Win32-only
  access. Note: `Export glTF...` on Models IS found and enabled by UIA
  (`W1-GLTF-BUTTON`), so the gap is specific to the Sprite/Game fonts/Packages
  controls and batch Cancel. Retest map export and Packages exports.
- Run a fresh preparation with the fixed `MetadataStage.Signature` to confirm
  21,171 mapped / 0 blocked (needs a new exe build; not done here).
- Re-check under idle host load: F22 `mons_dmy.bin`, F23 `B01M3700.bmbl` open
  times and Packages tab switch time (15.5 s under load).
- Map 2D preview, 3D map scene load, `Export map image...` and `Export map
  geometry...` are NOT verified on 9e7e095 this session. In `Run-Viewers3.ps1`
  the harness looked for UIA AutomationId `MapViewStatus` for 120 s after the
  Maps section click (`clicked=True`) and did not find it. The Maps section
  itself opens (4,100 ms in Run-Main; 1,978 ms in the repeat switch). It is a
  harness control-lookup failure; whether the label is behind an unselected
  sub-tab or not exposed by UIA was not determined. A map test must open the
  Maps (derived preview) tab and use the right control.
- Cell animation playback is NOT verified on 9e7e095. In `Run-Viewers3.ps1`
  Z3-CELL-PLAY the row `tmap_ufix_obj.NCER` was selected and `CellPlay` was
  found, but the button stayed disabled for 30 s. `CellPlay` is enabled only
  for a valid type 1 cell sequence with more than one frame and a cell view;
  this run did not record whether the open failed after the Maps step or the
  sequence itself is not playable. Animations section playback was only
  opened (V4-ANIM-OPEN, 16,551 clip rows); Models clip playback is verified.
- Remembered viewer settings: code-inspected only (`DqixViewerPreferences`
  stores `Dark` and `MapAreaAutoSelect` in workspace `workspace.json`, fallback
  `VIEWER_USER_DATA\viewer-preferences.json`); no real-window toggle/restart
  test was run.
- 125% and 150% display scaling, physical keyboard/mouse focus order, and a
  fresh-preparation timing run were not tested (need Jay's approval/screen).

## Measurements

Fresh preparation stage timings from `v10-fresh-9e7e095-2026-12-18\evidence\prepare.out.txt`
(workstation, for context only; measured before this session):
textures 1,116.4 s; library 538.7 s; candidates 397.7 s; 2d 191.0 s;
checkpoint 90.3 s; inventory 86.5 s; metadata 15.8 s; symbols 8.6 s; maps 3.2 s;
context 2.6 s.

GUI measurements on this host (load caveat; see per-run notes):

| Measurement | Value | Source |
| --- | --- | --- |
| Cold startup | window 72 s; inventory +41.38 s (harness) / app load 4.56 s; WS 478.8 MB | `gui-startup-results.tsv` P2 |
| Warm startup | window 49-91 s; inventory +14.75-37.49 s (harness) / app load 3.77-7.44 s; WS 483.5-496.6 MB | P3 |
| Clean startup at 100% load later | window 45 s; inventory +15.92 s; app load 3.83 s | `gui-main-results.tsv` S0 |
| Window appearance at 100% load | 89-266 s; inventory +27-65 s (harness); app load 3.7-7.4 s | Startup P5, Main S0, Viewers V0, CloseDiag C0 |
| Section switch (Win32 BM_CLICK) | All Files 793 ms; Textures 1,538; Sprites 2,883; Maps 5,618; Models 5,664; Player Preview 1,421; Fonts 2,198; Symbols 1,292; Audio 4,253; Animations 1,140; Movies 2,121; Text 1,505; Gameplay 783; Packages 15,608; Game fonts 797; Research 1,360 | `gui-nav-results.tsv` |
| All Files open in viewer (tab) | 20.9 s page 2 of 209 (paging 16,009 ms for jump to last); unknowns-only 500 rows 5,130 ms; category/format filters <2 s | `gui-main-results.tsv` S1 |
| Resize | 1024x700 -> list 320x325; 1600x950 -> 869x575; max 1936x1048, 0 ms wait | S2 |
| Batch export 4 sound defines | folder accept 3,094 ms; 4 files + manifest | `gui-extract-results.tsv` E4 |
| Batch export 500 rows | selectMs 29,327; accept to finish 20,586 ms (~24 files/s) | E5 |
| Batch cancel | cancel at 3,359 ms after accept; 0 of 500 written; status at 0 files | `gui-cancel2-results.tsv` C2 |
| Generic inspector open | 2,576-3,614 ms | S4-D22, S5-F24/F26/F27/F28 |
| Sprite current PNG export | 303-byte PNG + 2 JSON files; folder accept time not recorded separately | `gui-exports2-results.tsv` X4 |
| Game font original / sheet | original 3 files; sheet 244 files | X5 |
| Memory after navigation | 419.1 MB at start; 495.7 MB after Animations clip list; 611.2 MB after 16-section visit; 750.6 MB working set while visiting sections under load | `gui-viewers-results.tsv`, `gui-closediag-results.tsv` C1 |
| Models section open / index ready | 16,057 ms to panel; 34,403 ms index wait | `gui-viewers2-results.tsv` W1 |
| First model preview | `eb0000.nsbmd` selection to ready 4,078 ms; WS 534.6 MB (596.3 MB after export) | W1-MODEL-PREVIEW, W1-MODEL-REPEAT |
| Repeated model preview | 12,931 ms after glTF export (same model, loaded assets) | W1-MODEL-REPEAT |
| Model clip switch + playback | `eb0000 (11 frames, 0.167 s)` -> playing, frame 1/11, 73,589 ms (includes UIA combo selection under 100% CPU; upper bound) | W1-MODEL-ANIM-PLAY |
| Model glTF export | 10,300 ms to status; 6,574 B JSON + 3,936 B bin + 2 PNG (690 B, 400 B) | W1-MODEL-GLTF |
| Audio section open / archive load | 11,449 ms open; `bgm.sdat` 9,711 ms, 726 parts; WS 686.2 MB | W2-AUDIO-OPEN, W2-AUDIO-ARCHIVE-LOAD |
| Audio playback | stream started (`Playing decoded stream: ... 8.5 s`, duration `8.5 s / 8.5 s`) within 25,511 ms poll under load | W2-AUDIO-PLAY |
| Audio sequence load / play | 82 sequences; `Sequence 0` load 5,211 ms, Play enabled; preview refused (no used bank in SDAT record) | W2-AUDIO-SEQUENCES/LOAD/PLAY |
| Keyboard in All Files | search `sadl` 4 rows; VK_DOWN moved selection 0 -> 1 to `se_btl.sadl` | `gui-viewers3-results.tsv` Z1-KEY-DOWN |
| Repeated section switching (9 sections) | Textures 2,918 ms; Sprites 3,112; Maps 1,978; Models 16,628; Fonts 4,650; Audio 6,126; Animations 2,593; Packages 31,003; Game fonts 1,623; memory 438.1 -> 530.7 MB | Z4-REPEAT-SWITCH, Z-MEM |
| UIA InvokePattern section switch (D-05 retest) | `SectionFonts`: invoke returned 1,005 ms; switch 2,544 ms; responding True | Z4-D05-UIA-SECTION |
| Model texture loading / map scene loading / Cell playback | NOT verified: harness could not find `MapViewStatus`; `CellPlay` stayed disabled (see Remaining) | Z2, Z3 |

Bottlenecks identified before any optimization:

1. Preparation stage textures is 1,116 s and candidates 398 s (the long poles
   of fresh prep); not touched here.
2. Startup inventory on the GUI is dominated by host load and the ~15-65 s
   harness wait; the app's own timer is 3.7-7.4 s.
3. Packages section switch is 15.6 s (largest section time) and the Packages
   tab scan runs synchronously enough to delay first paint.
4. Animation clip list has 16,551 rows for the Animations section; UIA full
   enumeration stalls the harness (not necessarily the UI thread) - needs a
   Win32/list-level check.
5. No optimization was made: this task is measurement and defect reporting
   only. No correctness or integrity change was made.

## Notes from the Master's review (recorded, not fixed)

1. The cross-area texture-bank fallback was removed. An area whose model names
   a bank stored in another area's AMBL now stops with `Missing BMBL shared
   texture bank`. Agent 2's five tested scenes do not include that case. It
   needs a real check.
2. `ExportScene` deletes the whole destination folder when an export fails,
   including an empty folder that existed before the call. This should be
   reviewed against the export-folder contract.

Both are notes in the register for the owning agents; this branch makes no
code change for them.

## Defects

Register:
`docs/workbench/v1-0-gui-defect-register-2026-12-18-agent4-9e7e095.md`.

| ID | Severity | State on 9e7e095 |
| --- | --- | --- |
| D-01 | Critical | OPEN (fix `fd9f90d` in history does not cover GUI open routes) |
| D-02 | High | FIXED (verified) |
| D-03 | Medium | OPEN (intermittent close; trace diagnostic clean) |
| D-04 | Medium | OPEN |
| D-05 | Low | NOT REPRODUCED |
| D-68 | n/a (prep) | ROOT CAUSE FOUND + FIXED ON BRANCH + TEST PASS; exe verification needs rebuild |

New defect/observation entries: O-07 stale All Files status after Game fonts
return; O-08 100% host load caveat; O-09 Generic inspector fallback new on
9e7e095 (improvement); O-10 F22/F23 UIA timeouts under load; O-11 transient
`INCOMPLETE.txt` and delayed sprite preview completion; O-12 predictable export
folder structure; O-13 harness limits. None is a new product regression except
as listed.

## Integration

Branch `work/agent4`, rebased onto canonical `9844b970c143a59f7ddefea6589ec6adf55b620a`
(merges Agent 2 map scene work and Agent 3 viewer work) with the metadata fix
`922ff3d` and these docs replayed. Base for the GUI tests was `9e7e095`; the
exe under test was not rebuilt.
Files changed (staged individually):

| File | Change |
| --- | --- |
| `src/DqixDesktop/Preparation/MetadataStage.cs` | `Signature` uses separate `existing` out local so cached null no longer poisons palette signature checks (68 blocked -> expected 0) |
| `tests/v1-01/Test-DqixMetadataPaletteSignature.ps1` | new regression test (compiles real `MetadataStage.cs`; 8 checks PASS) |
| `tests/v1-01/DqixJsonSerializerShim.cs` | test shim for the snippet harness |
| `tests/registry.json` | registered the new test (`Area: general`, `Classification: rom-free`, gate false, Evidence PASS 2026-12-18) |
| `docs/workbench/v1-0-gui-defect-register-2026-12-18-agent4.md` | pointer to the 9e7e095 register |
| `docs/workbench/v1-0-gui-defect-register-2026-12-18-agent4-9e7e095.md` | new 9e7e095 retest register |
| `docs/workbench/v1-0-windows-gui-acceptance-2026-12-18-agent4-9e7e095.md` | this report |

No ROM, assets, workspace, receipts, screenshots or exe binaries are committed.
Checks run: `Test-DqixMetadataPaletteSignature.ps1` PASS (8 checks);
`Test-DqixTestRegistry.ps1` PASS after the rebase onto `9844b97`: 3,053 checks
(268 scripts, 13 drivers, 139 gate suites, 5 unverified). The exe was not
rebuilt; `9e7e095` remains the exe under test.

## Next action

1. Owner fixes D-01 on the GUI route (`AllFilesPage` -> `ExtractStaged` /
   `ExtractStagedMember`) and D-03 shutdown bound; new exe from the branch with
   the `MetadataStage.Signature` fix.
2. Re-run fresh preparation and check `TEXTURE_METADATA\summary.json` for
   21,171 mapped read-only, 0 blocked.
3. Re-run `Run-Main.ps1`, `Run-NavProbe.ps1`, `Run-Extract.ps1`,
   `Run-Exports2.ps1`, `Run-Viewers2.ps1`, `Run-Viewers3.ps1` on that exe; add
   UIA exposure for the D-04 controls.
4. Re-measure startup, section switch and F22/F23 under idle host load.

## Blockers

- No exe build in this task, so the metadata fix cannot be verified through a
  fresh preparation or through the 68 rows in the GUI.
- D-01/D-03/D-04 are outside this branch's scope (GUI open route and control
  accessibility need product code changes in the viewer, not small docs/test
  edits); exact evidence is in the register for the owner.
- The host ran at 100% CPU from before the Viewers run onward (window up to
  266 s); timing numbers taken then are upper bounds. Physical keyboard/mouse
  and display scaling need Jay's screen.

## Viewer run detail (`Run-Viewers2.ps1`, 02:30:43-02:41:38)

- Models section via left navigation (`W1-MODELS-OPEN` 16,057 ms, WS 588.2 MB):
  index wait 34,403 ms; selected `eb0000.nsbmd` from `btarc.nsarc`, preview
  ready 4,078 ms after selection, status explains preview-only approximation,
  clips `Rest pose (no clip)` and `eb0000 (11 frames, 0.167 s)`; clip play
  PASS (`Playing 'eb0000' (frame 1/11).`, button changed to `Pause`, 73,589 ms
  including UIA combo interaction); `Export glTF...` PASS 4 files with SHA-256
  (`eb0000.gltf` `c73f711c...`, `eb0000.bin` `9d2527b8...`, `images\eb0000_3.png`,
  `images\eb0000_4.png`), status 7 nodes / 3 meshes / 1 skin / 4 joints /
  48 vertices / 24 triangles / 1 animation / 2 images / 3 materials;
  repeat preview PASS 12,931 ms.
- Audio section via left navigation (`W2-AUDIO-OPEN` 11,449 ms, 3 rows, WS
  686.2 MB): `bgm.sdat` load PASS 9,711 ms, 726 parts; play part `STRM #0`
  (PCM8, 32728 Hz, 2 channels, 278,188 samples, 8.5 s) -> status `Playing
  decoded stream: ... (8500 ms, 32728 Hz).`, duration `8.5 s / 8.5 s`; harness
  labelled it FAIL because it matched an old string `Playing PCM WAV` (O-14);
  82 sequences listed, `Sequence 0` load PASS 5,211 ms, Play enabled, status
  says `Sequence 0 of bgm.sdat names no used bank`; preview click -> clear
  refusal `Sequence preview refused: Sequence 0 names no used instrument bank
  in its SDAT record.` (deliberate, O-15); `W-CLOSE` PASS clean, 0 left.
- Memory: 481.7 MB start -> 588.2 MB after Models panel -> 534.6 MB preview ->
  596.3 MB after model work -> 686.2 MB after Audio open -> 683.7 MB after audio.

## Viewer run detail (`Run-Viewers3.ps1`, 02:41:43-02:53:26)

- `Z0-START`: window 134 s, inventory +57.59 s, WS 437.6 MB.
- `Z1-KEY-DOWN` PASS: All Files search `sadl` gave 4 rows; `WM_KEYDOWN
  VK_DOWN` moved the list selection from index 0 to 1 (`se_btl.sadl`).
- `Z2-MAPS-OPEN` FAIL (harness): Maps section click was posted
  (`clicked=True`), then the harness looked for UIA AutomationId
  `MapViewStatus` for 120 s and did not find it. This is a harness control
  lookup failure, not a product error message. The Maps section itself opens
  (Run-Main S4-D06 4,100 ms; NavProbe 5,618 ms; Z4 repeat switch 1,978 ms).
  Because the step stopped there, the 2D map preview, the 3D map scene load,
  map image export and map geometry export were NOT verified on 9e7e095 in
  this session. The status label exists in source (`DqixAreaScenes.cs`,
  `DqixMapViewPanel`: `Name = "MapViewStatus"`); whether it sits on an
  unselected sub-tab page or UIA does not expose it was not determined.
- `Z3-CELL-PLAY` FAIL (harness/route): the harness selected
  `tmap_ufix_obj.NCER` and clicked `OpenInViewer`; `CellPlay` was found but
  stayed disabled for 30 s. Cell playback is unverified; the run did not
  record whether the open failed after the Maps step or the sequence is not a
  playable multi-frame type 1 cell.
- `Z4-REPEAT-SWITCH` INFO: 9 sections cycled once: Textures 2,918 ms; Sprites
  3,112; Maps 1,978; Models 16,628; Fonts 4,650; Audio 6,126; Animations 2,593;
  Packages 31,003 (!); Game fonts 1,623; memory 438.1 -> 530.7 MB.
- `Z4-D05-UIA-SECTION` PASS: UIA `InvokePattern` on `SectionFonts` returned in
  1,005 ms, switch 2,544 ms, `responding=True`; `Z-MEM` 530.9 MB. D-05 is not
  reproduced.
- `Z-CLOSE` PASS: `clean=True killed=0 left=0` after the 11.5-minute session.
