# GUI acceptance — 2026-12-15

Status: **Manually Accepted on `6b50b5e5dd60` for the 13-step GUI checklist, the All Files missing-inventory message and "Build inventory..." button, the batch extract progress bar and Cancel, and the 31 new `.dat` map links in the 2D to 3D map selector** (Jay, 2026-12-15 19:52 America/Denver, his own PC, exe `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`). His words: "it works correctly"; he confirmed "yes" that he checked all four items. **Real-data Verified (headless clean-room steps 0-7 and 9 on `6b50b5e5dd60`; earlier on `4aeaaaf46111`)**, **not Certified**. Clean-room step 8 (on-screen) on the fresh clean-room workspace from `6b50b5e5dd60` (and the earlier one from `4aeaaaf46111`) is NOT TESTED; `accept:release` did not run. Visual/layout and dialog behavior outside those four items still need another pass if Jay wants one.

## What was checked without a visible window

- Headless checks below used exe `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`:
  SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`,
  299,823,958 bytes; `-Version` reported
  `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413`.
- Jay passed the 13-step manual GUI checklist on exe
  `C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe`, SHA-256
  `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`, 299,832,150 bytes.
  That exe had the F1 fresh-preparation defect: Nitro candidates were missing from a fresh
  workspace.
- Current integrated exe for a fresh manual pass:
  `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, SHA-256
  `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, 299,869,014 bytes;
  `-Version` reports `1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8`.
  It comes from canonical head `6b50b5e`, which merges the clean-room QA report, desktop
  All Files/batch fixes (`4549dcb`) and 31 new `.dat` map-code links (`ba58aba`) on top of
  `4aeaaaf`. Pipeline gate PASS (139 suites, 0 failures, 14 skip reports). Jay ran this exact
  exe himself on his own PC on 2026-12-15 19:52 (America/Denver) and said "it works correctly";
  he confirmed "yes" that he checked all four items: (1) All Files shows the missing-inventory
  message and the "Build inventory..." button on a workspace with no inventory; (2) batch extract
  shows a progress bar and Cancel works; (3) the 31 new `.dat` map links show in the 2D to 3D
  map selector; (4) all 13 steps of the checklist below pass on this build. Scope: those four items only. A headless clean-room run on this exe from fresh root `cleanroom-6b50b5e-2026-12-15` passed steps 0-7 and 9; step 8 on-screen is NOT TESTED; the agent did not open a window.
- Previous integrated exe `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe`, SHA-256
  `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`, 299,844,438 bytes;
  `-Version` reports `1.0.0+4aeaaaf46111.4aeaaaf4611172e74b819e1c00d21f970e151869`. It comes
  from head `4aeaaaf` and merges the loader-linked 3D map selector (`a77e3a3`) plus the F1
  apicula fix (`ceefbbd`/`e0faa89`). Jay manually passed the map selector on this exact exe
  with "Working perfectly!". That is a narrower check, not the 13-step checklist below.
  Clean-room headless steps passed on this exe from fresh root `cleanroom-2026-12-16-agent4`
  (16,026 assets / 21,042 occurrences, 104,031 inventory entries; validate/selfcheck exit 0;
  MovieBatch 6 of 6); step 8 (on-screen) on that fresh root is NOT TESTED and is one of the
  items still needing Jay.
- Previous exe `C:\ci\artifacts\DQIXAssetExplorer-e0faa896b350.exe`, SHA-256
  `9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9`, 299,832,150 bytes,
  proved the F1 fresh-preparation fix (16,026 assets / 21,042 occurrences) on a new real-ROM
  workspace. Its code is included in `4aeaaaf46111`.
- Headless `-Stage inventory` reproduced the canonical 104,031-entry inventory
  from the real ROM (exit 0, 168.9 s; see
  [all-files-acceptance-2026-12-15.md](all-files-acceptance-2026-12-15.md)).
- Headless latest-exe `-PerformanceProbe` loaded the canonical inventory and the
  All Files first page: `load.inventory_load` 4,600 ms, `load.all_files_first_page`
  3,573 ms (500 rows), `load.all_files_page_change` 6 ms; exit 0.
- Off-screen host driver (real compiled `AllFilesPage` and its live WinForms
  controls; form parked at `-20000,-20000`, not shown on the desktop): 26 required
  controls found in the live control tree; missing controls list empty; control
  report includes `RowsPerPage=500` and `OpenDispatch=OpenMember`. Real-data checks
  covered selection and the 24 metadata fields, `[UNKNOWN]` / `[WRAPPER-ONLY]` /
  `[REFUSED]` markers and refusal reason, breadcrumbs, page buttons state via
  methods, hex pane label/content, range error status, `OpenSelected` through a
  real `OpenHandler`, the no-panel message when no handler is set, and extraction
  status/failure lists. See `acceptance-run1/allfiles-acceptance-receipt.json`.
- No window was shown to the user and no app process was left running. The
  agent session cannot see the app window; no screenshots were captured.
- Repaired 2026-12-15: the checklist temp workspace had directory junctions, and
  the full viewer rejects reparse points during startup (`Reparse-point path
  rejected: ...\ws\UNPACKED`, then `...\ws\TEXTURE_EXPORT`). The temp workspace was
  converted to real folders (sound and small metadata files copied; prepared for
  the All Files checklist). Its inventory file is unchanged, SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`. On exe
  `178ddad67bda` with `-Workspace ...\ws -SelfCheck`: exit 0 and all sections opened.

## What was not verified visually

Pixel layout at 1360/1500 px widths and DPI scaling, fonts/colors, focus and
keyboard navigation, mouse double-click behavior, `FolderBrowserDialog`
destination picking, actual dialog wording/truncation, title bar/splash/startup
visuals, ROM preparation UI, workspace picker, and clicking through the latest exe
GUI for extraction/hash checks. The manual checklist below covers these in a few
minutes.

## Items that still need a GUI look from Jay

- **Clean-room step 8** on fresh root
  `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-6b50b5e-2026-12-15\ws` (from `6b50b5e5dd60`):
  window opens, All Files 104,031 rows / 209 pages and hex, search/filter, unknown/refused
  details, extract/hash, Movies six rows and play ~100 s, Fit/Fill/1:1, splitter persistence,
  Export selector `256x192`/`768x576`, clean close. NOT TESTED. Jay's 13-step checklist pass on
  `6b50b5e5dd60` does not close this clean-room step. The earlier fresh root
  `cleanroom-2026-12-16-agent4\ws` (from `4aeaaaf46111`) is superseded; step 8 there was also
  NOT TESTED.
- Optional Movies-cycle visual re-check on `6b50b5e5dd60` (or `4aeaaaf46111`): the Movies cycle
  was accepted on `aed6aa4c3d63` only; headless MovieBatch/MoviePlay pass on `6b50b5e5dd60` and `4aeaaaf46111`.

Accepted on `6b50b5e5dd60` by Jay on 2026-12-15 19:52: the 13-step checklist below, the All Files
missing-inventory message and "Build inventory..." button, the batch extract progress bar and
Cancel, and the 31 new `.dat` map links in the map selector. The map selector on `4aeaaaf46111`
was accepted earlier ("Working perfectly!"). See
`docs/workbench/v1-acceptance-ledger-2026-12-16-agent4.md`.

## Manual review checklist for Jay

Use the **repaired temp evidence workspace**
`C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\ws`, not the accepted
read-only workspace. It has the canonical inventory
(`UNIVERSAL_INVENTORY\universal-inventory.json`, SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`) and real
folders, not junctions. No inventory stage re-run is needed. This workspace is for
the All Files checklist, not the full texture library. The app may write its cache
in the temp workspace only. `DQIX_ROM` is needed because the All Files tab reads the
ROM path from `DQIX_ROM` / `DQIX_ROM_PATH` at startup (there is no ROM picker on the
All Files tab).

Status: this checklist was passed by Jay on `6b50b5e5dd60` on 2026-12-15 19:52, and earlier on
`178ddad67bda`. It is kept below as the reference for another pass.

Open PowerShell and run:

```powershell
$env:DQIX_ROM = 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds'
& 'C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe' -Workspace 'C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\ws'
```

1. **Startup:** the main window opens with no error dialog. The status/workspace
   shows the temp workspace path, not the accepted workspace. Close any startup
   hint if present; confirm the left navigation includes **All Files**.
2. **Open All Files:** click **All Files** in the left navigation (or the All Files
   tab). Wait for loading to finish (a few seconds). Expected status: `All Files:
   loaded 104,031 entries from universal-inventory.json ...; unknown 8,574,
   wrapper-only 504, refused 309.` Expected page label: `1-500 of 104031`. Take a
   screenshot of this loaded page if convenient.
3. **Paging:** click `>` once; the label must read `501-1000 of 104031`. Click `<`
   once to return to `1-500 of 104031`. Click `>|`; the last page must read
   `104001-104031 of 104031` (31 rows). Click `|<` to return to page 1.
4. **Search:** in the Search box type `nsbmd`; expect the status/filtered count
   **8,827** of 104,031 (case-insensitive; try `NSBMD` too). Clear the box; expect
   all 104,031 back.
5. **Filters:** set the format filter to **NARC**; expect **6,049**. Click **Reset
   filters**. Tick **Unknowns only**; expect **8,574** and rows marked `[UNKNOWN]`.
   Click **Reset filters**. Set category to **model**; expect **8,822**. Reset.
6. **Nested navigation:** search `bg_cm_ec.gp2`, select the row
   `data/data/ani/bg_cm_ec.gp2` (`ResourceId fat:42`); the right details panel must
   show `DetectedFormat: GPC2`, size 15192, SHA-256
   `e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d`, and all 24
   metadata fields. Click **Open children** (or double-click the row): one row
   `bg_cm_ec.pac [fat:42!0]` appears; the breadcrumb reads `All entries >
   bg_cm_ec.gp2 [fat:42]`. Double-click that child: 9 rows appear under
   `bg_cm_ec.pac [fat:42!0]`, all with parent `fat:42!0`. Click **All entries** in
   the breadcrumb. Take a nested screenshot if convenient.
7. **Selection, metadata, hex:** search `al_qu.spr`, select `fat:35` (
   `data/data/ani/al_qu.spr`). Details must show SPR, size 494, SHA-256
   `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4`. The hex pane
   must show lines starting with `00000000` and a label naming `(494 bytes) of
   0x000001EE`. Set Offset `16`, Length `32`, click **Show bytes**; the label must
   start `Bytes 0x00000010-0x0000002F (32 bytes)` and the first line must start
   `00000010`. Then set Offset `999999`, Length `32`, click **Show bytes**; the hex
   pane must show `Hex unavailable: Offset is past the end of the resource.`
   Restore Offset `0`, Length `256`.
8. **Unknown / wrapper / refused display:** search `D04M02E1.bmed` and select
   `fat:5473!0`; details must show `[REFUSED]`, `REFUSED: refused: type byte is not
   LZ10.`, format BMED, size 160; the hex pane still shows raw bytes. Search
   `B00M0000.bats` and select `fat:4974!0`; details must show `[WRAPPER-ONLY]` and
   format LZ10. Search `0000.bin` and open `fat:7514!0` (CountOffset, 17 children)
   by **Open children**; its details show `DetectedFormat: CountOffset`.
9. **Single extraction and hash:** select `fat:35` again. Click **Extract
   selected...**, choose a new empty folder outside the workspace, for example
   `C:\Users\johnn\Desktop\v1-acceptance\a3-manual-out-2026-12-15\single`. Expect
   `al_qu.spr` (494 bytes) in that folder and a success status (1 written).
   In PowerShell:
   `Get-FileHash 'C:\Users\johnn\Desktop\v1-acceptance\a3-manual-out-2026-12-15\single\al_qu.spr' -Algorithm SHA256`
   must show `3151196A8AE97B413EC9D5850E001A3EA298FC5777959A40FE3EE8EFC1F2C9A4`.
   Click **Extract selected...** again and choose the **same** folder: expect a
   refusal (`already holds`/`already exists`), and the file's hash and timestamp
   must be unchanged.
10. **Refused destination:** click **Extract selected...** and choose the temp
    workspace root `...\a3-acceptance-2026-12-15\ws`. Expect an export refusal
    naming a protected location; no new file may appear in the workspace.
11. **Batch extraction:** reset search/filters to page 1, select 3 rows with
    Ctrl/Shift-click, click **Extract selected...**, and choose a new empty folder
    outside the workspace. Expect files under their relative paths plus
    `extraction-manifest.txt`; the manifest has one line per written file with a
    SHA-256 and resource id. Click **Extract selected...** again into the same
    folder: expect `destination already holds extraction-manifest.txt` and no
    overwrite.
12. **Duplicate filename and overwrite:** search `cm_win_clear_chara.bncg`; two
    rows share that filename (`fat:42!0!6` and `fat:47!0!6`). Extract the first
    into a new folder; then extract the second into the **same** folder. Expect a
    refusal (`already exists`/`already holds`) and the first file unchanged. Also
    verify a sentinel file named `al_qu.spr` with known text in a new folder is
    not overwritten when extracting `fat:35` there.
13. **No-panel / viewer dispatch (optional):** select `fat:35` and click **Open in
    viewer**; either the matching panel opens or the details/status shows
    `No panel for this format yet (...)`; the app must not crash. Close the app
    when done.

Please reply with pass/fail per number, and especially whether the layout, text,
and dialogs are readable at your normal window size. If you prefer, I can launch
the app on your desktop for this review on your approval; I did not leave it open.
