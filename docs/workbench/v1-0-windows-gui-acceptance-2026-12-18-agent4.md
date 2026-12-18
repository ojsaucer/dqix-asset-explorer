# Windows GUI acceptance report: v0.8 exe e6aa2bb (V1.0, Agent 4, 2026-12-18)

## Completed

I ran the real Windows GUI of the available portable exe on Jay's PC. No exe
was built for this task. The exe was copied to
`C:\Users\johnn\Desktop\v1-acceptance\v1-gui-a4-2026-12-18\app\DQIXAssetExplorer.exe`.

| Item | Value |
| --- | --- |
| Source exe | `C:\ci\artifacts\DQIXAssetExplorer-e6aa2bb94bc5.exe` |
| Exe size / SHA-256 | 300,155,734 bytes / `9dcab5ab687214849ddc79fc12d346ac3af57d2a77c64b412babb79b86bd1ac8` |
| `-Version` output | `DQIX Asset Explorer 0.8.0+e6aa2bb94bc5.e6aa2bb94bc577ec6849a02622a10ecd339eeabb`, path and SHA-256 as above; exit 0 |
| ROM env `DQIX_ROM` | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` |
| Workspace | `C:\Users\johnn\Desktop\v1-acceptance\v110-exe-alone-2026-12-17-0915\fresh-root\ws\a5bbe96f69256d97` (build `b-251d452f2153`) |
| Inventory loaded | 104,031 entries; status `unknown 8,574, wrapper-only 504, refused 309` |
| Display at test time | 1920x1080, real 96 DPI = 100% (`GetDeviceCaps` 96,96; `GetDpiForWindow` 96) |
| Method | PowerShell UI Automation plus Win32 messages. No physical mouse or keyboard. Every app process was started and stopped by the harness. |
| Final process check | 0 `DQIXAssetExplorer` processes left. No Explorer windows opened. |
| Branch / base | `work/agent4`, rebased on `origin/release/v1.0-integration` `9a34283` |

Work done through the GUI:
- Start with an existing workspace (portable single-exe copy, cold and warm
  bundle extraction), `-Version`, a run with no `-Workspace` argument, a
  portable run with default extraction, and the `-version` / folder / workspace
  integrity checks.
- All Files: load, search, no-match message, 27 category options, 52 format
  options, sample filters (sprite 1,526 rows; NARC 6,049 rows; texture-member
  500 rows on page 1 of 12), reset, paging (209 pages of 500; last page 31
  rows), unknowns-only retest (500 rows, page 1 of 18), three window sizes
  (1024x700, 1600x950, maximized 1936x1048).
- 22 destination checks (D01-D22): 21 specialized viewer destinations and the
  Generic inspector. Result: 18 opened, 3 failed (staged-member protected
  location), 1 refused with a named reason.
- 8 extra family representatives (F22-F29): 5 opened, 2 refused with named
  reasons, 1 failed (staged-member protected location).
- 3 unsupported rows: refused row, wrapper-only row, and unreferenced gap row.
- Nested package navigation in All Files and in the Packages tab.
- Duplicate handling with the 9 `cm_win_clear_chara.bncg` rows.
- Raw export from the Generic inspector, All Files single and batch
  extraction, cancellation, protected destination error, duplicate export,
  Packages original/members/member export, Sprite PNG/preview export, and Game
  fonts original/glyphs export.
- 17-section switch probe with responsiveness timing.
- Representative rows of all 27 inventory `ResourceCategory` values were
  driven: 37 distinct resources were opened, selected for extraction, or
  exported. See `scripts\coverage.py` and `evidence\gui-main2pass-results.tsv`,
  `evidence\gui-main2-results.tsv`, `evidence\gui-extract-results.tsv`.

## Verified

### Destination results (D01-D22)

| ID | Viewer | Resource | Category | Result |
| --- | --- | --- | --- | --- |
| D01 | Text | `triggerD06.bin` | text | FAIL: staged member refused as protected location (D-01) |
| D02 | Animations | `D12M0200.nsbma` | animation | Opened tab in 1,196 ms; clip catalog still scanning in worker at capture; no frames/export tested |
| D03 | Models | `F07M5200.nsbmd` | model | FAIL: staged member refused (D-01) |
| D04 | Packages | `bg_cm_ec.gp2` | package | Opened tab (5,152-11,227 ms); shows 1 member `bg_cm_ec.pac`, 15,134 stored / 22,288 decoded / 15,192 file bytes |
| D05 | Textures | `cm_win_clear_chara.bncg` | texture-member | REFUSED with name and reason (no canonical image) |
| D06 | Maps | `marker1.obg` | minimap | Opened Maps section; preview grid shown; map view "Preparing a map view" at capture |
| D07 | Scripts | `M09M15E1.bmed` | script | Opened tab in 783 ms; `Parsed M09M15E1.bmed: 4 instruction row(s) rendered.` |
| D08 | Sprites | `al_qu.spr` | sprite | Opened Sprites section (open time not recorded separately); preview-only note for unsupported frame sequence; 4 images |
| D09 | Battle actions | `defaultaction.bact` | battle-action | Opened tab in 700 ms |
| D10 | Event scripts | `cmtClear.stb` | event-script | Opened tab in 751 ms |
| D11 | Data tables | `expadj.nat` | data-table | Opened tab in 1,141 ms; `Parsed expadj.nat: 3 row(s) rendered.` |
| D12 | Cell | `tmap_ufix_obj.NCER` | cell | Opened via Sprites/Cell bank; `Frame 0 of 1 shows cell 0 ... 12 object(s), 152x24 pixel(s)` |
| D13 | Effect tables | `ev_feather.beff` | effect-table | Opened tab in 871 ms; header offsets shown |
| D14 | Screen layers | `lay_mm.lia` | screen-layer | Opened tab in 712 ms; layer rows shown |
| D15 | Fonts | `font10msg.mes` | font | Opened Fonts section in 2,311 ms |
| D16 | Script DAT | `p_500.dat` | script | Opened Script DAT tab in 792 ms; level rows shown |
| D17 | Movies | `TD_nouhin_DS_form.mods` | movie | Opened tab in 2,898 ms; `1196 f 12 fps 00:01:39.666 MODSN3 256x192 Mobiclip` |
| D18 | Game fonts | `fi_me.bin` | unknown | Opened Game fonts section; bank `me`, text `DRAGON QUEST IX`, 242 glyphs, 0.8-2.3 s. All Files return failed afterwards (D-02) |
| D19 | Sound defines | `bgm.sadl` | sound-defines | Opened tab in 2,377 ms; 258 rows rendered (`Parsed bgm.sadl: 258 row(s) rendered.`) |
| D20 | Audio | `bgm.sdat` | audio | FAIL: staged member refused (D-01) |
| D21 | Loose BIN | `mapname.bin` | unknown | Opened tab in 1,300 ms; parsed rows shown (`0x0000 ... 20000`) |
| D22 | Generic inspector | `overlay_0007.bin` | code | Opened tab in 1,322 ms; metadata, bounded hex, range and Extract controls |

D02, D04, D07, D09-D11, D13-D14, D16-D17, D19, D21-D22 show tabbed inspector
panes. D06, D08, D12, D15, D18 show full section pages (no inspector tab).
Screenshots: `screenshots\dest-01-text.png` through
`screenshots\dest-22-generic-inspector.png`.

Destination tally: 18 opened (of which 4 section pages and D02 partial scan
at capture), 3 failed, 1 refused. 22 rows tested.

### Family extras and unsupported rows

| ID | Resource | Category | Result |
| --- | --- | --- | --- |
| F22 | `mons_dmy.bin` | unknown | Opened Loose BIN tab, rows parsed; open 35,936 ms (slow outlier, see O-04) |
| F23 | `B01M3700.bmbl` | map | Opened Maps section in 1,823 ms |
| F24 | `p_a617.nsbtx` | texture | REFUSED: `not in the canonical image library: Texture 'p_a000_00' has no unambiguous material/pattern palette reference in its source context.` |
| F25 | `tmap_field_obj.NANR` | cell-animation | Opened in 1,908 ms in the Sprites page (Sprite preview tab) |
| F26 | `obj_minimap.NCLR` | texture-member | REFUSED: `NCLR palette member; it has no standalone canonical image in TEXTURE_LIBRARY.` |
| F27 | `C01M0001.MBK` | minimap-manifest | Opened Generic inspector in 687 ms (256 bytes shown of `0x386C`) |
| F28 | `banner.bin` | rom-region | Opened Generic inspector in 729 ms (256 bytes shown of `0x840`) |
| F29 | `C01A20D2.col2` | collision | FAIL: staged member refused (D-01) |

Unsupported rows:
- `D04M02E1.bmed` (script, refused row): details show `REFUSED: refused:
  type byte is not LZ10.` Open in viewer still switched to the Scripts tab
  (`evidence\gui-main2-results.tsv` S5-REFUSED; `screenshots\unsupported-01-refused.png`).
- `B00M0000.bats` (wrapper-only LZ10): row marked `[UNKNOWN] [WRAPPER-ONLY]`
  with wrapper note; opened Scripts tab in 1,161 ms and rendered rows
  (`S5-WRAPPER-ONLY`; `screenshots\unsupported-02-wrapper-only.png`).
- `gap_0x04D539FC.bin` (unreferenced gap, 4 bytes): status `All Files: No panel
  for this format yet (unreferenced): gap_0x04D539FC.bin - Unknown entry: no
  viewer can be chosen for it.` Hex range control still works
  (`S5-GAP`; `screenshots\unsupported-03-gap.png`).

Family tally: 8 extra rows: 5 opened, 2 refused, 1 failed. 3 unsupported
rows handled as listed. Family coverage: 27 of 27 categories have at least
one representative row driven.

### Nested package navigation

- All Files: open children on `bg_cm_ec.gp2` (`fat:42`) -> 1 child
  `bg_cm_ec.pac` (PAC, package, `{9 children}`). Open children on
  `bg_cm_ec.pac` -> 9 children, leaf row visible. Breadcrumbs: `All entries`,
  `bg_cm_ec.gp2 [fat:42]`, `bg_cm_ec.pac [fat:42!0]`, `Parent folder`.
  `Parent folder` returned to the gp2 scope (1 child). `All entries` crumb
  returned to a filtered list of 11 rows (`All Files: 11 of 104,031 entries |
  page 1-11 of 11`, search text still active). Result: PASS
  (`evidence\gui-main2-results.tsv` S6-NESTED-ALLFILES; screenshots
  `nested-01-gp2-children.png`, `nested-02-pac-children.png`). The harness
  marked this FAIL only because its text match expected `under bg_cm_ec.gp2`
  instead of `under data/data/ani/bg_cm_ec.gp2`; the drill-down itself worked.
- Packages tab: `bg_cm_ec.gp2` shows 1 member `bg_cm_ec.pac` (selected).
  Opening that member FAILED with the protected-location error (D-01)
  (`evidence\gui-main2-results.tsv` S6-PACKAGE-TAB;
  `screenshots\nested-03-package-tab.png`, `nested-04-package-member-open.png`).

### Duplicates, extraction, batch export and cancellation

| Check | Result | Detail |
| --- | --- | --- |
| Generic inspector range / hex | PASS | `overlay_0007.bin`; 0x00000000-0x00000013 of 0x14; hex shown for ranges 0 and 16 |
| Generic extract | PASS | 1 file, `overlay_0007.bin`, 20 bytes, SHA `07d1d94d7d3269a1155925f01090a020e40387e8e8998fc3b4a1a3c633ca4d46` = inventory SHA |
| Duplicate search | PASS | 9 rows named `cm_win_clear_chara.bncg` across containers |
| Duplicate export (2 selected) | PASS | 2 files with path-preserving names under `duplicates\` (for example `data\data\ani\bg_cm_ec.gp2!bg_cm_ec.pac!cm_win_clear_chara.bncg`) plus `extraction-manifest.txt`; each 48 bytes SHA `ad31f4068cf5968f4f308fc637f1a3b7e43fc533dcb3f48c95dad85ac5787101` |
| Single export `al_qu.spr` | PASS | 494 bytes, SHA `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4` = inventory SHA |
| Folder dialog Cancel | PASS | Dialog closed, state and status unchanged |
| Protected destination | PASS (error handling) | Destination inside workspace: `Extraction: wrote 0 file(s) to ...\ws\<hash>\Diagnostics; 1 failure(s): fat:35: Export refused: ... is inside a protected location ...`; no file written |
| Repeat export to same folder | INFO | No new files and no overwrite (single stayed 1 file, duplicates stayed 3 files). The explicit refusal message was not captured; recheck later |
| Batch export 4 sound defines | PASS | `bgm.sadl` SHA `0a9f4863744fb7717f20c3717a38e916d4764d6a6ff5a826e3a3762d1c763e2b`, `se_btl.sadl` `8787e1b7972656acd7b910177a1a9d96696fd9ff222185f321d9c4cfd3e53688`, `se_norm.sadl` `5af7d6a17f5dcc74742bf1a5b92d732479f858f94efb79c1a065f817bd710175`, `sound_data.sadl` `5c11a11973a81cf03f7f42ef51328c24a0f440ea28560c9020d7cf01d2b28496`; 4 of 4 match; plus manifest (5 files) |
| Batch export 500 texture-member rows | PASS (completion only) | `wrote 500 file(s)` plus manifest (501 files); status seen at `extracting 198 of 500 file(s)`; UIA did not find the Cancel button (`evidence\gui-cancel-results.tsv`) |
| Batch cancel (Win32 Cancel click) | PASS | 500 selected; Cancel clicked at 1,764 ms after dialog close; status `All Files: Extraction: wrote 0 file(s) to ...\cancel2-2026-12-18\batch; cancelled after 0 of 500 file(s)`; 0 files, no manifest (`evidence\gui-cancel2-results.tsv`; `screenshots\export-06-batch-cancel2.png`) |

### Viewer exports

| Check | Result | Files written |
| --- | --- | --- |
| Sprite `al_qu.spr`: "Export current PNG..." | PASS | `sprite-png\assembled-aacc...\current.png` 303 bytes SHA `d02279de11ae97088910ae765b1cebdd577161ca7859aba901368de9abcdb842`; `assembled-export.json` 15,060 bytes; `verification.json` 489 bytes (`Status: verified-native-assembled-png-and-bound-source-metadata`) |
| Sprite: "Export animated GIF..." | SKIP | Button is disabled for this row (unsupported frame sequence, preview only) |
| Sprite: "Export preview..." | PASS (files seen after harness wait) | `sprite-preview\preview-42741cae...\preview.png` 303 bytes, same SHA `d02279de...`; `preview-export.json` 893 bytes; `verification.json` 123 bytes |
| Packages: original export | PASS | `pkg-original\bg_cm_ec-original-b025...\bg_cm_ec.gp2` 15,192 bytes SHA `e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d`; `package.json` 607 bytes |
| Packages: members export | PASS | `pkg-members\bg_cm_ec-members-4bad...\bg_cm_ec.pac` 22,288 bytes SHA `caef29efbd790df4a4bd6a4c29d494e774e8edf5c870dec57f65b93ede8fe414`; `package.json` 617 bytes |
| Packages: single member extract | PASS | `pkg-member\bg_cm_ec-member-e1a1...\bg_cm_ec.pac` 22,288 bytes, same SHA `caef29ef...` |
| Game fonts: "Export original bytes..." | PASS | `gamefont-original\font-original-ed0a...\fi_me.bin` 3,473 bytes SHA `d4801e978bd6925ecc6371c460f8aac0201eb8f59a014fe4065231eb78b9b66f`; `fd_me.bin` 2,416 bytes SHA `96ace349b86b5fa6799ef74cd023281fb499c41126a0fc6e358225a53333897f`; `font.json` 25,759 bytes SHA `8f4b5ee165d721a91f831bc8c347b49944f4b5d2e654d0ea26f3753b1f3baefe` |
| Game fonts: "Export glyphs as PNG..." | PASS | `gamefont-sheet\font-sheet-e8a8...\`: 244 files (`glyphs.json` plus glyph PNGs, each PNG about 130-175 bytes) |
| Text, Animation clip JSON, Movie MP4, Script DAT/table CSV | Not exercised | Text and Audio viewers are blocked by D-01 in this exe; Animations clip scan was still running at capture; Movies MP4 and Save-file-dialog exports were not automated this run. The CSV/JSON dialogs are standard save dialogs; no evidence for them |

### Usability and startup

| Check | Result | Detail |
| --- | --- | --- |
| Search and select | PASS | `al_qu.spr`: 1 row, selected `fat:35`, SHA shown matches; no-match text `No entry matches the current scope and filters.` |
| Filters | PASS | 27 categories + `(all categories)` = 28 combo items; 52 format items. sprite 1,526 rows; NARC 6,049 rows; texture-member Page 1 of 12 (500 rows) |
| Unknowns-only | PASS on retest | 500 rows, Page 1 of 18, status `All Files: 8,574 of 104,031 entries | page 1-500 of 8574 | unknown 8,574 | refused 309`; needed ~16.2 s to populate (O-05) |
| Paging | PASS | Page 2 of 209; next/last (208, 31 rows on last page); 16.4 s for the full paging sequence under load |
| Resizing | PASS | 1024x700 -> list 320x325; 1600x950 -> list 869x575; maximized 1936x1048; responsive after each |
| Section switching (17 sections) | PASS with Win32 click | All responsive; 0.8-20.7 s per switch (slowest Packages 20.7 s, Models 6.8 s; all others under 3.5 s) (`evidence\gui-nav-results.tsv`) |
| Game fonts -> All Files return | FAIL (D-02) | UIA descendants 619 -> 49; `SectionAllFiles` posted; All Files search absent; tab stays on Game fonts (`evidence\gui-small-results.tsv` T2; `screenshots\small-02-gamefonts-open.png`, `small-03-gamefonts-back.png`) |
| Startup with existing workspace | PASS | See Measurements; loaded 104,031 entries, 500 rows on page 1 of 209 |
| Startup with no `-Workspace` | INFO | App auto-loaded existing workspace; no start screen (O-01; `screenshots\startup-01-start-screen.png`) |
| Startup with no existing workspace | NOT TESTED | Needs a clean profile or hidden/moved workspace; out of approved scope |
| Clean portable execution | PASS | Single exe copy in its own folder (SHA equal); `-Version` and a full run worked; folder listing unchanged (only `DQIXAssetExplorer.exe`); no side files |
| User-selected export directory | PASS | All exports went to explicitly chosen folders under `exports\<run>-2026-12-18\`; app created subfolders and manifests inside them |
| Existing workspace compatibility | PASS | Loaded the older workspace and exported matching hashes; key workspace files unchanged after 5 launches (P6) |
| 100% scaling | PASS (observed) | Real display is 96 DPI = 100%; all screenshots at this setting |
| 125% / 150% scaling | NOT TESTED (blocked) | Needs a Windows display-scaling change; not approved. Do not change it |

## Remaining

- 125% and 150% display scaling: blocked until Jay approves the display
  setting change.
- Startup with a truly empty/no workspace (start screen): not tested; the app
  found the existing workspace.
- Fresh workspace preparation timing: not rerun. Needs explicit approval.
  Prior notes cite about 38 min for the recent preparation run; that number
  is not from this run.
- Recheck of the `9b3d60b` startup improvements and the merged viewer fixes
  (including `fad8181`): this exe is from `e6aa2bb`. It predates both. A new
  exe from merged canonical is needed.
- Not exercised in this run: Animation clip JSON export, Movie MP4 export,
  Text/Script/movie CSV/JSON save-dialog exports, `shipMPos.bin` Loose BIN
  row, Text/Audio viewer content (blocked by D-01), Maps full load and
  preview timing, Animations full clip list after the background scan, the
  explicit refusal message on repeat export to the same folder.
- Visual review: I viewed key screenshots (sprites, game fonts, animations,
  sound defines, start screens). I did not view every screenshot image by
  eye.

## Measurements

All times are seconds or milliseconds on the real host, which was loaded with
other high-CPU processes. Startup varies with host load even for the same exe
and workspace.

### Startup and portable (controlled series, portable single-exe copy, existing workspace)

| Run | Bundle extraction | Window visible after | App-reported inventory load | Harness inventory ready after window | Working set | Clean close |
| --- | --- | --- | --- | --- | --- | --- |
| P2 cold | Fresh empty dir; 5 bundle files extracted | 85 s | 8,755 ms | 47.31 s | 500.5 MB | 7.2 s clean |
| P3 warm-1 | Same dir reused | 83 s | 7,456 ms | 30.99 s | 470.8 MB | 7.9 s clean |
| P3 warm-2 | Same dir reused | 77 s | 6,289 ms | 20.16 s | 517.7 MB | 3.3 s clean |
| P5 portable | Default temp extraction base | 42 s | 5,752 ms | 16.10 s | not recorded | clean |
| P4 no `-Workspace` | Same dir reused | 82 s | 4,246 ms (screenshot) | n/a (not waited) | n/a | 3.7 s clean |
| `-Version` original / portable | n/a | n/a | n/a | 6,818 ms / 8,973 ms wall, exit 0 | n/a | 0 processes |

The app-reported load (3.6-8.8 s across all runs) is inside the inventory
load line itself. The "harness ready" column includes UI Automation polling
and host delay after the window was found, so it is larger than the
app-reported timer.

Uncontrolled launches (same exe, warm `bundle-extract-main2` unless noted):
Main pass 2 window 73 s; Main2 pass 3 (fresh `bundle-extract-main2`) window
177 s, inventory 19.51 s; Extract window 48 s, inventory 11.32 s; Exports run 1
window 51 s, run 2 window 65 s; Exports2 window 89 s, inventory 13.51 s;
Cancel window 43 s, inventory 11.84 s; Cancel2 window 92 s, inventory 2.98 s;
NavProbe window 56 s, inventory 17.56 s; Small window 68 s, inventory 32.33 s.
Range for window visible: 42-177 s across 12 launches.

### Other timings

| Measurement | Result |
| --- | --- |
| Workspace preparation | NOT RERUN (needs approval; prior ~38 min noted in earlier docs) |
| Inventory load (app timer) | 3,576 ms (pass 2); 4,246 ms; 5,752 ms; 6,289 ms; 7,456 ms; 8,755 ms |
| Viewer open, tabbed inspector (ms) | Battle actions 700; Event scripts 751; Scripts 783; Script DAT 792; Effect tables 871; Data tables 1,141; Animations 1,196; Loose BIN `mapname.bin` 1,300; Generic inspector `overlay_0007.bin` 1,322; Sound defines 2,377; Movies 2,898; Packages 5,152 (later) to 11,227 (first); Generic `C01M0001.MBK` 687; Generic `banner.bin` 729; Cell-animation `tmap_field_obj.NANR` 1,908 |
| Viewer open, section pages (ms) | Models section 6,763; Sprites section 1,589; Textures section 1,293; Maps section 2,938; Fonts 2,311-3,462; Player Preview 1,328; Audio section 2,944; Packages section 20,671; Game fonts section 876; Research 1,659; Loose BIN `mons_dmy.bin` 35,936 (outlier) |
| Resource preview | Not timed separately from open. Contents seen at capture: Data table 3 rows; Sound defines 258 rows; Scripts 4 rows; Movies 1196 frames/Mobiclip; Cell 152x24; Game fonts bank me; Maps view was still "Preparing a map view"; Animations catalog still "scanning"/"loading the clip catalog" at capture |
| Single export | File present within about 1.2 s after folder dialog close: Generic 1 file; All Files `al_qu.spr` 1 file; duplicates 2 files + manifest; Packages original/members/member each 1 package file plus JSON; Sprite PNG; Game fonts original. Folder dialog automation alone took 3-13 s and is not product time |
| Batch export | 4 sound defines + manifest: written before the 1.2 s status read after dialog close. 500 texture-member rows + manifest: status `extracting 198 of 500` seen, complete `wrote 500 file(s)` in under ~20 s from dialog close. Cancel: accepted at 1,764 ms after dialog close, result `cancelled after 0 of 500 file(s)` |
| Search/filter | Search select under 2 s; filter 500-row pages visible; unknowns-only list needed ~16.2 s to populate on loaded host |
| Dialog cancel / protected error | Dialog cancel immediate; protected destination error shown with 0 files and 1 failure |

## Defects

Full register with exact messages, evidence files and severity:
`docs/workbench/v1-0-gui-defect-register-2026-12-18-agent4.md`.

| ID | Severity | Summary |
| --- | --- | --- |
| D-01 | Critical | Staged members under `<workspace>\Staging\members\<guid>\` are refused as "inside a protected location". Blocks All Files open/export for Text (`triggerD06.bin`), Models (`F07M5200.nsbmd`), Audio (`bgm.sdat`), collision (`C01A20D2.col2`), and Packages member open (`bg_cm_ec.pac`). Exact error text and 5 evidence rows in the register. |
| D-02 | High | After opening Game fonts from All Files, All Files does not return; UIA tree drops 619 -> 49 controls; restart needed. Reproduced twice. Matches area of merged viewer fix `fad8181` (not in this exe). |
| D-03 | Medium | `WM_CLOSE` does not exit within 15-25 s after long mixed sessions (2 main passes and NavProbe); process killed. Short sessions close cleanly. |
| D-04 | Medium | Visible export buttons on Sprites and Game fonts pages, and the batch Cancel button, are not reachable through UIA. Win32 child-window fallback worked. |
| D-05 | Low | First pass UIA `Invoke` section switch hung >4 min; not reproduced with Win32 click (all 17 sections responsive). |

Refusals by design: Textures BTX0 `p_a617.nsbtx`, BNCG `cm_win_clear_chara.bncg`,
NCLR `obj_minimap.NCLR`; unreferenced gap row; sprite GIF disabled for
unsupported frame sequence. See the register.

## Integration

- Branch `work/agent4` rebased on `origin/release/v1.0-integration` `9a34283`
  before this commit. Canonical now includes the speed work `9b3d60b` and the
  viewer fixes (including `fad8181`). The tested exe `e6aa2bb` is older than
  both.
- Output parity: every extracted/exported file that has an inventory SHA
  matched: `overlay_0007.bin`, `al_qu.spr`, `cm_win_clear_chara.bncg`,
  `bgm.sadl`, `se_btl.sadl`, `se_norm.sadl`, `sound_data.sadl`. Sprite PNG
  and preview PNG are the same bytes (`d02279de...`) and carry
  `verified-native-assembled-png-and-bound-source-metadata`. Package original
  is 15,192 bytes, package member 22,288 bytes (matches the viewer's decoded
  size). Game font `fi_me.bin` is 3,473 bytes with `fd_me.bin` pair and
  `font.json`; glyph sheet has 244 files.
- Existing workspace compatibility: `prepared-workspace.json`,
  `rom-identity.json`, `b-251d452f2153\UNIVERSAL_INVENTORY\universal-inventory.json`,
  `b-251d452f2153\preparation-run.json` are byte-identical before and after
  5 portable launches; top-level workspace folders are unchanged (runtime
  folders `Runtime`, `Staging`, `Diagnostics`, `startup-cache`,
  `VIEWER_USER_DATA` already existed). No workspace file was deleted.
- Portable execution: single exe copy (300,155,734 bytes, same SHA-256),
  `-Version` works, full run works, export folder and app folder unchanged,
  0 processes left.
- No ROM preparation, clean-room run or release build was started. No ROM or
  asset was committed. All export outputs and screenshots stay outside the
  repo under `C:\Users\johnn\Desktop\v1-acceptance\v1-gui-a4-2026-12-18\`.

### Evidence locations

- Evidence root: `C:\Users\johnn\Desktop\v1-acceptance\v1-gui-a4-2026-12-18\`
- TSVs: `evidence\gui-main2pass-results.tsv`, `gui-main2-results.tsv`,
  `gui-extract-results.tsv`, `gui-exports-results.tsv`,
  `gui-exports2-results.tsv`, `gui-cancel-results.tsv`,
  `gui-cancel2-results.tsv`, `gui-startup-results.tsv`,
  `gui-nav-results.tsv`, `gui-small-results.tsv`
- Logs: `evidence\main-pass2.log`, `main2-stdout.log`, `extract-stdout.log`,
  `exports-stdout.log`, `exports2-stdout.log`, `cancel2-stdout.log`,
  `startup-stdout.log`, `nav-stdout.log`, `small-stdout.log`
- Screenshots: `screenshots\` (dest-01..22, fam-22..29, unsupported-01..03,
  nested-01..04, export-*, generic-*, viewer-01..05, startup-01/02, nav-*,
  small-01..03, acc-01..05, feat-*)
- Exports: `exports\extract-2026-12-18\`, `exports\exports-2026-12-18\`,
  `exports\exports2-2026-12-18\`, `exports\cancel-2026-12-18\`,
  `exports\cancel2-2026-12-18\`
- Scripts (reproduction): `scripts\GuiLib.ps1`, `Run-Main.ps1`,
  `Run-Main2.ps1`, `Run-Extract.ps1`, `Run-Exports.ps1`, `Run-Exports2.ps1`,
  `Run-Startup.ps1`, `Run-Cancel.ps1`, `Run-Cancel2.ps1`,
  `Run-NavProbe.ps1`, `Run-Small.ps1`, `coverage.py`

## Next action

1. Fix D-01 on canonical: do not stage All Files members inside the protected
   workspace root, or pass the staging path as an allowed transient location.
   Re-test the 5 listed routes and their exports.
2. Confirm D-02 against the merged viewer fix `fad8181` on the new exe.
3. Look at D-03 shutdown delay and D-04 UIA exposure. The Cancel button and
   export buttons need a UIA-visible path.
4. Jay or the build agent: give me the new exe from merged canonical. Then I
   will re-run the startup checks for `9b3d60b`, the viewer-fix spot checks,
   the scaling checks after display approval, and the untested exports
   (animation clip JSON, movie MP4, CSV/JSON, Text/Audio after D-01).

## Blockers

- 125% and 150% display scaling: requires changing Windows display settings.
  Not approved. Not tested.
- New exe for `9b3d60b` and viewer-fix recheck: not available yet. Blocked on
  the merged canonical build Jay approved.
- True "startup without an existing workspace": blocked. Moving or hiding the
  prepared workspace, or starting preparation, needs explicit approval.
- Fresh workspace preparation timing: not rerun; needs explicit approval.

## Reproduction commands

Run from an elevated-free Windows PowerShell 5.1 prompt. Git Bash mangles
backslashes, so use `powershell.exe` with the `.ps1` files. Each script starts
its own app process and closes it.

```powershell
# Evidence and harness folder
$A = 'C:\Users\johnn\Desktop\v1-acceptance\v1-gui-a4-2026-12-18'

# Destination and family checks (long; ~10 min each on a loaded host)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Main.ps1"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Main2.ps1"

# Extraction, duplicates, generic inspector, batch
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Extract.ps1"

# Viewer export checks
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Exports.ps1"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Exports2.ps1"

# Batch cancellation (Win32 Cancel click)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Cancel2.ps1"

# Startup, portable copy, no -Workspace, workspace integrity
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Startup.ps1"

# Section switch probe and unknowns-only / Game fonts return retest
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-NavProbe.ps1"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$A\scripts\Run-Small.ps1"

# One-failure spot check (D-01 Text): start exe with -Workspace, search triggerD06.bin, select row, click "Open in viewer"
& "$A\app\DQIXAssetExplorer.exe" -Workspace 'C:\Users\johnn\Desktop\v1-acceptance\v110-exe-alone-2026-12-17-0915\fresh-root\ws\a5bbe96f69256d97'
```

The scripts set `DQIX_ROM=C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`
and use `bundle-extract-main2` for warm starts.

## Asks for Jay

1. Approve the display-scaling change, or send a tester who can set 125% and
   150% and repeat the resize and viewer checks.
2. Send the path of the new exe built from merged canonical (`9a34283` or
   later) so I can recheck `9b3d60b` startup and the viewer fixes (`fad8181`),
   and confirm D-01 and D-02 are closed.
3. Approve a fresh-workspace preparation timing run, or state that prior
   preparation numbers are accepted.
4. Confirm whether the older workspace inventory (71,842,784 bytes, refused
   309) is an accepted baseline for acceptance, or whether a canonical fresh
   workspace is required.
5. Decide whether D-03 (shutdown delay) and D-04 (UIA tree gaps) are
   release-blocking for v1.0.
