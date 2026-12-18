# Windows GUI acceptance defect register: v0.8 exe e6aa2bb (V1.0, Agent 4, 2026-12-18)

> Retest on integration exe `9e7e095`: see
> `v1-0-gui-defect-register-2026-12-18-agent4-9e7e095.md`. That register is the
> current state (D-01 still open, D-02 fixed, D-03/D-04 open, D-05 not
> reproduced). The sections below record the e6aa2bb findings only.

Scope: real Windows GUI run of the portable exe built from `e6aa2bb`
(`DQIXAssetExplorer.exe`, 300,155,734 bytes, SHA-256
`9dcab5ab687214849ddc79fc12d346ac3af57d2a77c64b412babb79b86bd1ac8`).
Evidence root: `C:\Users\johnn\Desktop\v1-acceptance\v1-gui-a4-2026-12-18\`
(`evidence\`, `screenshots\`, `exports\`, `scripts\`).
This exe predates canonical `9a34283` and its merged viewer fixes (including
`fad8181` "Fix animation layout, cell playback and All Files return"). Defects
below are open for this exe. Re-test on the new exe when Jay provides it.

Severity: Critical = blocks a required v1 workflow; High = breaks a main
workflow with a workaround or blocks a large part of the catalog; Medium =
wrong or missing behavior with a workaround; Low = cosmetic or limited.

## Open defects

| ID | Severity | Status | Area | Summary |
| --- | --- | --- | --- | --- |
| D-01 | Critical | Open | All Files open/export staging | Staged member files under `<workspace>\Staging\members\<guid>\` are refused by the protected-location guard. Text, Models, Audio, collision and Packages member open fail from All Files. |
| D-02 | High | Open | All Files return from Game fonts | After opening `fi_me.bin` (Game fonts) from All Files, All Files does not come back. The UIA tree drops from 619 to 49 elements, controls are missing and the app must be closed and restarted. |
| D-03 | Medium | Open | Shutdown | `WM_CLOSE` does not exit the app within 15-25 s after a long mixed session. Short sessions close cleanly. The harness killed the process. |
| D-04 | Medium | Open | UIA accessibility | Export buttons on the Sprites and Game fonts pages, and the batch Cancel button, are visible Win32 buttons but are not reachable through the UIA tree. Automation needed a Win32 fallback. |
| D-05 | Low | Not reproduced | Section switching | First pass: section switching with UIA `Invoke` left the app non-responsive for more than 4 min. A second probe with Win32 `BM_CLICK` switched all 17 sections in 0.8-20.7 s with no stall. Root cause not confirmed. |

## D-01 detail (Critical): staged members refused as protected location

Opening a resource from All Files that the app stages under the workspace
fails with this status text (exact text from the TSV):

`Export refused: the resource export file name "C:\Users\johnn\Desktop\v1-acceptance\v110-exe-alone-2026-12-17-0915\fresh-root\ws\a5bbe96f69256d97\Staging\members\<guid>\<file>" is inside a protected location "C:\Users\johnn\Desktop\v1-acceptance\v110-exe-alone-2026-12-17-0915\fresh-root\ws\a5bbe96f69256d97". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.`

Rows observed to fail (all from the All Files catalog of the existing workspace):

| Resource | ResourceId | Category | Viewer | Evidence |
| --- | --- | --- | --- | --- |
| `triggerD06.bin` | not recorded in TSV | text | Text | `screenshots\dest-01-text.png`; `evidence\gui-main2pass-results.tsv` S4-D01-Text |
| `F07M5200.nsbmd` | not recorded in TSV | model | Models | `screenshots\dest-03-models.png`; `evidence\gui-main2pass-results.tsv` S4-D03-Models |
| `bgm.sdat` | `fat:7507` (from inventory candidate list) | audio | Audio | `screenshots\dest-20-audio.png`; `evidence\gui-main2-results.tsv` S4-D20-Audio |
| `C01A20D2.col2` | not recorded in TSV | collision | Maps collision | `screenshots\fam-29-collision-col2.png`; `evidence\gui-main2-results.tsv` S5-F29-collision-COL2 |
| `bg_cm_ec.pac` (member of `bg_cm_ec.gp2`) | `fat:42` / child `fat:42!0` | package | Packages tab, "open member" | `screenshots\nested-04-package-member-open.png`; `evidence\gui-main2-results.tsv` S6-PACKAGE-TAB |

Observed error for the Packages member: `Packages: bg_cm_ec.pac could not be
read: Export refused: ... Staging\members\31717dcdac3f483380010bf299bcd2c0\bg_cm_ec.pac
is inside a protected location ...`.

Impact size in this workspace inventory: text 49,041 rows, model 8,822 rows,
audio 3 rows, collision 1,178 rows. Not every row in those categories was
tried; at least one representative row per listed viewer failed the same way.
The All Files list, catalog, filters, generic inspector, extraction and
package export basket still work.

Workaround: none inside this exe for these All Files routes. The direct
viewers can still be opened from the left navigation, but the All Files
resource-to-viewer workflow is blocked for these rows.

## D-02 detail (High): All Files does not return from Game fonts

Steps:
1. Open the app with the existing workspace.
2. Search `fi_me.bin` in All Files and select the row.
3. Click "Open in viewer". The Game fonts page opens and shows bank `me`,
   text "DRAGON QUEST IX", and the buttons "Export original bytes..." and
   "Export glyphs as PNG..." (`screenshots\viewer-03-game-fonts.png`,
   `screenshots\small-02-gamefonts-open.png`).
4. Click "All files" (`SectionAllFiles`) and try to select the All Files tab.

Observed in two sessions (`evidence\gui-small-results.tsv` T2-GAMEFONTS-BACK,
`evidence\gui-main-pass2.log` after D18):
- UIA descendant count before open: 619; after open: 49.
- `SectionAllFiles` click posted, but the All Files search box is not found
  and the tab cannot be selected. Status text is empty.
- In pass 2 every later All Files step failed with "All Files view not
  available" / "Control not found: AllFilesSearch".
- Window close: in the focused retest (`T-CLOSE`) the app closed cleanly. In
  the main pass 2 and pass 3 sessions the close took longer than 20 s and the
  process was killed (see D-03).

The screenshot of the Game fonts page looks normal. The defect is visible in
the UIA tree and in the navigation result. The merged viewer fix `fad8181` is
not in this exe, so re-test on the new exe.

## D-03 detail (Medium): shutdown delay after long sessions

| Run | Session content | Wait | Result |
| --- | --- | --- | --- |
| `Run-Main.ps1` pass 2 | 18 destinations, dialogs, Maps, Animations, Sprites, Game fonts | 20 s | `clean=False`; process tree killed (`evidence\main-pass2.log`) |
| `Run-Main2.ps1` pass 3 | 4 destinations, Packages tab, nested package, families | 20 s | `clean=False killed=1 left=0` (`evidence\gui-main2-results.tsv` S9-CLOSE-MAIN) |
| `Run-NavProbe.ps1` | all 17 sections visited once | 15 s | `clean=False killed=1 left=0` (`evidence\gui-nav-results.tsv` N-CLOSE) |
| `Run-Startup.ps1` | 5 launches, All Files only | 20 s | all clean (`clean=True killed=0 left=0`) |
| `Run-Extract.ps1`, `Run-Exports.ps1`, `Run-Exports2.ps1`, `Run-Cancel2.ps1`, `Run-Small.ps1` | focused tasks | 20-25 s | all clean |

Exact cause not confirmed. The pattern fits background work (Animations clip
scan, Packages map scan, file staging) that is still active at close.
Workaround: wait, or end the process. No exported file was lost in the runs.

## D-04 detail (Medium): UIA tree missing visible controls

- On the Sprites page (`al_qu.spr`), UIA did not find
  `ExportCurrentSpritePng`, `ExportAnimatedGif` or `ExportPreview`
  (`evidence\gui-exports-results.tsv` X1 skips). A Win32 child-window scan on
  the same window found visible buttons: `Export current PNG...`,
  `Export animated GIF...`, `Export glTF...`, `Export selected PNGs...`,
  `Export preview...` (`evidence\gui-exports2-results.tsv`
  X4-SPRITE-BUTTONS). Win32 clicks drove the PNG and preview exports.
- On the Game fonts page, UIA did not find `ExportGameFontOriginal` or
  `ExportGameFontSheet`; Win32 clicks drove both exports (X5 results).
- During a 500-file batch, UIA `FindFirst` for `AllFilesCancelExtract`
  returned nothing while status text showed `extracting 198 of 500 file(s)`
  (`evidence\gui-cancel-results.tsv`). The Win32 scan found a visible,
  enabled `Cancel` button at 1,764 ms and `BM_CLICK` cancelled the batch
  (`evidence\gui-cancel2-results.tsv`).
- Impact: screen-reader users and UIA-based tools cannot use these controls.
  Mouse and keyboard use looked normal in screenshots, but no physical
  click/keyboard test was done.

## D-05 detail (Low, not reproduced): section switch non-responsive

First pass (`evidence\main-pass1.log`, `gui-main-results-pass1.tsv`): UIA
`InvokePattern` on section buttons made the app non-responsive for more than
4 min (CPU climbing, `PrintWindow` hung). No per-section log exists for that
pass. The later probe (`Run-NavProbe.ps1`, `evidence\gui-nav-results.tsv`)
used `PostMessage BM_CLICK` and waited for responsiveness: all 17 sections
passed within 0.8-20.7 s (slowest Packages 20,671 ms, Models 6,763 ms). Cause
not confirmed; keep as a watch item on the new exe.

## Refusals and limitations (by design, not defects)

| Item | Observed behavior | Evidence |
| --- | --- | --- |
| Textures `p_a617.nsbtx` (BTX0) | Refused with reason: `Textures: p_a617.nsbtx is not in the canonical image library: Texture 'p_a000_00' has no unambiguous material/pattern palette reference in its source context.` | `evidence\gui-main2-results.tsv` S5-F24; `screenshots\fam-24-texture-btx0.png` |
| Textures `cm_win_clear_chara.bncg` (BNCG) | Refused: `Textures: cm_win_clear_chara.bncg is a BNCG texture member; no canonical image matches this source in TEXTURE_LIBRARY.` | `evidence\gui-main2pass-results.tsv` S4-D05; `screenshots\dest-05-textures.png` |
| Textures `obj_minimap.NCLR` (NCLR) | Refused: `Textures: obj_minimap.NCLR is an NCLR palette member; it has no standalone canonical image in TEXTURE_LIBRARY.` | `evidence\gui-main2-results.tsv` S5-F26; `screenshots\fam-26-texture-member.png` |
| Gap row `gap_0x04D539FC.bin` | Status: `All Files: No panel for this format yet (unreferenced): gap_0x04D539FC.bin - Unknown entry: no viewer can be chosen for it.` | `evidence\gui-main2-results.tsv` S5-GAP; `screenshots\unsupported-03-gap.png` |
| Refused row `D04M02E1.bmed` | Details show `REFUSED: refused: type byte is not LZ10.` "Open in viewer" still switched to the Scripts tab; no error text was captured after that. Check if this is intended tolerant behavior. | `evidence\gui-main2-results.tsv` S5-REFUSED; `screenshots\unsupported-01-refused.png` |
| Wrapper-only `B00M0000.bats` | Marked `[WRAPPER-ONLY]`; opened the Scripts tab and rendered script rows. | `evidence\gui-main2-results.tsv` S5-WRAPPER-ONLY; `screenshots\unsupported-02-wrapper-only.png` |
| Sprite `al_qu.spr` GIF | "Preview only - This animation has an unsupported frame sequence"; `Export animated GIF...` is disabled. | `screenshots\viewer-01-sprites.png`; `evidence\gui-exports2-results.tsv` X4-SPRITE-GIF |

## Other observations (not defects)

- O-01: Launch with no `-Workspace` argument and `DQIX_ROM` set in the
  environment did not show a start screen. The app loaded the existing
  workspace: status `All Files: loaded 104,031 entries from
  universal-inventory.json in 4246 ms; unknown 8,574, wrapper-only 504,
  refused 309.` (`screenshots\startup-01-start-screen.png`). A true
  "no existing workspace" start was not tested because moving or hiding the
  prepared workspace and starting preparation need Jay's approval.
- O-02: The baseline workspace inventory differs from older canonical notes:
  71,842,784 bytes vs 71,842,366 bytes; refused 309 vs 296. The exe loaded it
  and exported matching hashes. Confirm which inventory is the accepted
  baseline.
- O-03: Startup time on this host varies a lot with load: window seen after
  42-177 s across 12 launches. The app-reported inventory load is stable at
  3.6-8.8 s. See the report for the controlled series.
- O-04: The harness route model expected `mons_dmy.bin` to open Generic
  inspector. The GUI opened it in Loose BIN (`Loose BIN/LooseBinTab`) and
  parsed rows, but the open took 35,936 ms against 1,300 ms for `mapname.bin`.
  `shipMPos.bin` was not opened.
- O-05: Unknowns-only filter was read as 0 rows in pass 2. Retest with a
  longer settle wait passed: 500 rows, Page 1 of 18, status `All Files: 8,574
  of 104,031 entries | page 1-500 of 8574 | unknown 8,574 | refused 309`,
  but the list needed about 16 s to populate on the loaded host
  (`evidence\gui-small-results.tsv` T1-UNKNOWNS-ONLY).
- O-06: The harness folder-picker automation added 3-13 s per dialog. Export
  file times were therefore not used as product latency values. Files
  appeared within about 1-2 s after dialog close in the single, package,
  sprite and font exports; preview files appeared after the 10 s wait in the
  harness.
