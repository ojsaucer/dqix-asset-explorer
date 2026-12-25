# Phase 4 independent Windows acceptance QA — Agent 4, third piece (2026-12-25)

Read-only QA of the Phase 1/2 release exe `C:\ci\artifacts\DQIXAssetExplorer-bcf814361045.exe`
(built from `bcf814361045`; release head `869db79` adds only the Phase 2 record). No product
source or test was edited. No exe was built. Real GUI windows were opened and driven on Jay's
desktop with UI Automation, native Win32 messages and mouse/keyboard input; screenshots were
inspected by eye. ROM, the accepted workspace `C:\Users\johnn\Desktop\1TestBuild` and the QA temp
workspace were kept read-only except for the documented restore of `1TestBuild` and the QA temp
workspace's own files.

- QA branch: `work/q4-stabilization-qa` (previous commits `ba5fb96`, `560ff98`; base `869db79`).
- Exe: 301,138,774 bytes, SHA-256
  `a48965929c46234e379df0c89cc485f6a776a81cce93ee1128d2d6a88b96a056`,
  ProductVersion `0.8.0+bcf814361045.bcf8143610457cdc9b0e200eb74f1e50373c8c62`
  (`wac-07-results.tsv` INFO row).
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, read-only, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`; ROM folder holds only
  `dqix.nds` (checked again at closeout).
- Workspaces: accepted `C:\Users\johnn\Desktop\1TestBuild`; QA temp copy
  `C:\Users\johnn\AppData\Local\Temp\q4-wac2-ws\ws\a5bbe96f69256d97` (inventory 104,031 rows).
- Host: 1920x1080 physical, display scaling 150% (`GetDpiForWindow=144`); app default window
  1350x850 at 285,115; minimum 980x650; maximized 1942x1102.
- Screenshots: 88 PNG files in `J:/q4-stabilization-qa/screenshots-2/`.
- Raw text evidence: `J:/q4-stabilization-qa/wac2/evidence/`; committed text copy under
  `docs/workbench/evidence/phase4-third-piece-2026-12-25/`.

Result words: **PASS**, **FAIL**, **NOT RUN**. A partial observation is not a pass.

| Row | Directive check (short) | Result | Main evidence |
| --- | --- | --- | --- |
| WAC-07 | Export destination guard (re-run) | PASS | ROM env-only start; inside ROM folder, ROM folder and its parent refused with the ROM named read-only; normal single and batch write with manifest; ROM folder only `dqix.nds`, SHA unchanged; clean close (`wac-07-results.tsv`) |
| WAC-08 | Layout at 100%, 125%, 150% | FAIL (150%); 100%/125% NOT RUN | 150% at 1350x850 and 980x650: filter labels and hex toolbar/bound note fit, but the bottom viewer status line is clipped at both sizes; at 980x650 Sort/page controls sit under the scrollbar, details pane 18 px, hex box 23 px (`wac-08-results.tsv`, `WAC-08-150-1350x850.png`, `WAC-08-150-980x650.png`). 100%/125% only by an invalid probe (ancillary, not a pass) |
| WAC-09 | Resize, menu walk, cancellation, repeats, close during work, Player Preview | PASS (with notes) | 16 viewer sections, view toggles, About, Prepare a ROM dialog, 3 repeat rounds, close during inventory load 1.445 s; Data > Gameplay after Animations under the 3-minute criterion (loaded ~31 s; one transient nonresponsive sample at 10.5 s, defect Q4-3P-03); Text order menu recheck and Player Preview states PASS (one-off QA-workspace first-open rejection noted, not reproduced) |
| WAC-03 | Generic inspection and raw export | PASS | 27 metadata lines / 24 fields, hex 20 bytes; first raw export 20 bytes exact SHA-256; same-folder repeat refused by name, file unchanged (`wac-03-repeat4-results.tsv`, `WAC-03-repeat3-first.png`, `WAC-03-repeat3-refused.png`) |
| WAC-10 | Large inventories/resource lists responsive | PASS | Paging 2010 ms, page first 1996 ms, search 1961 ms, reset 2075 ms; wheel after click scrolls the list (native scroll pos 0 → 36 after 12 notches, PageDown moves selection, wheel up back to 0); inventory-load progress text and close during load observed; batch progress/Cancel in WAC-07 (`wac-03-results.tsv`, `wac-retest3-results.tsv`, `WAC-10-scroll-*.png`) |
| WAC-11 | Fresh portable preparation | NOT RUN | Fresh ROM preparation (~100 min, fresh destination) not approved; unchanged from first piece |
| WAC-12 | Receipt/pkg verify | NOT RUN | Receipt, `dist/artifact.json` and verify-stage log are not on this host; unchanged |

WAC-01, WAC-02, WAC-04, WAC-05 and WAC-06 passed in earlier pieces and were not re-run.

## Completed

- Closed the leftover app from the previous session's Player Preview run (0 `DQIX*` processes
  before starting; the exited run had already closed itself).
- Fixed the native Player Preview script (`Run-Wac2-PreviewNative.ps1`): it now identifies the
  Rig combo by its items (`standing / menu rig`), the Sword combo by `In hand`/`On back`, the
  Clip combo by `.gp2`, and waits for the rig selection without enumerating clip items. Ran it
  on the QA workspace (`-Tag qa`, then `-Tag qa2`) and on `C:\Users\johnn\Desktop\1TestBuild`
  (`-Tag 1TestBuild -RestoreBackup`), one app at a time.
- Repaired the `1TestBuild\startup-cache` folder ACL: my first restore recreated the folder with
  the inherited Desktop permissions (including `JAY\CodexSandboxUsers`), so the app showed its
  cache-permission prompt on start ("Cannot use the cache ... It is not private or current-user
  owned"). The folder is now protected and grants Full control only to `NT AUTHORITY\SYSTEM`
  and `JAY\johnn` (owner `JAY\johnn`), matching the app's own rule; `Repair-CacheAcl.ps1`. The
  restore function now preserves the folder ACL on restore (`Get-Acl`/`Set-Acl`).
- Retested WAC-03 same-folder repeat with a reliable picker accept: toolbar Export >
  `Extract original bytes...`, dialog `Select Folder`, folder typed into native edit
  `Edit#1152` (`WM_SETTEXT`), accept by `BM_CLICK` on `Button#1` "Select Folder"
  (`Run-Wac2-03Repeat4.ps1`).
- Retested WAC-10 wheel scroll after clicking the list, using native `GetScrollInfo` positions
  plus screenshots, and keyboard PageDown (`Run-Wac2-Retest3.ps1`).
- Rechecked the Text order menu selection after the page finished loading
  (`Run-Wac2-Retest3.ps1`); the `TextOrder` combo is hidden by design
  (`DqixTextureViewer.cs:7636-7638`), so order was read from the record rows and status line
  and from screenshots.
- Removed one QA-created stray file: a harness mistake in `Run-Wac2-Retest2.ps1` accepted the
  folder dialog with its default folder and wrote `C:\Users\johnn\Documents\overlay_0007.bin`
  (20 bytes, SHA-256 `07d1d94d...ca4d46`); it was created at 21:54 on 2026-12-24 by that run
  and was deleted by QA. No other file outside QA folders was written.
- Closeout: 0 `DQIX*` processes; no Explorer window opened; `1TestBuild` restored identical to
  its pre-run backup; QA workspace and `J:/q4-stabilization-qa` evidence intact; ROM folder only
  `dqix.nds` with the expected SHA-256.

## Verified

### Player Preview — what shows on open, `chara_pc`, `On back` (`wac-preview-*-native-results.tsv`)

What shows on open (heading/status read from screenshots; combo state read natively):

- Heading `Player Preview - assembled chara_pd / chara_pc`; sub-heading
  `Stage 2 assembled preview (chara_pd / chara_pc)` with the description line; controls `Rig`,
  `Sword`, `Clip`, `Pause`, `Smooth motion` (checked), `Speed` (`1x`), `Render`, `Rotate left`,
  `Rotate right`, `Zoom +`, `Zoom -`, and `Yaw/Pitch/Distance`; `Show diagnostic preview` is
  unchecked. Below the canvas is a record text with hashes and evidence. The default small
  window cuts the long description/record text (it is a scroll/clipped label area, not a render
  fault); the maximized window shows the full record.
- Default state (both workspaces): `Rig = chara_pd (standing / menu rig)`,
  `Sword = In hand`, `Clip = [proved] md0201m (stand) 8f/21t chara_pd.gp2!md0201m.nsbca`.
  The canvas shows the assembled character with the Rusty Sword in the right hand.
- On `1TestBuild` the first default-window screenshot (`WAC-Preview-1TestBuild-open-default.png`)
  shows the canvas still empty while the bottom bar reads `Indexing model files...`; the
  maximized shot taken 2 s later (`WAC-Preview-1TestBuild-pd-inhand.png`) shows the drawn
  character with the sword in hand.

States seen on `1TestBuild` (each with a screenshot inspected by eye):

| State | Rig combo | Sword combo | Clip combo | What the canvas shows | Shot |
| --- | --- | --- | --- | --- | --- |
| Default, maximized | `chara_pd (standing / menu rig)` | `In hand` | `[proved] md0201m (stand) 8f/21t chara_pd.gp2!md0201m.nsbca` | chara_pd figure, sword in right hand | `WAC-Preview-1TestBuild-pd-inhand.png` |
| Rig → chara_pc | `chara_pc (walking rig)` | `In hand` | `[proved] stand 9f/14t chara_mp.gp2!mp0201n.chr!stand.nsbca` | chara_pc figure, sword in right hand; record: `Hand -> bone arm1R ... placement 2 (Hand, inferred from the forearm slot): bone slot 4 (arm1R, forearm on the 14-bone chara_pc rig), offset (-2.4, -0.4, 0), turn (0, 0, 0) rad` | `WAC-Preview-1TestBuild-pc-inhand.png` |
| chara_pc + sword → On back | `chara_pc (walking rig)` | `On back` | same chara_mp stand clip | chara_pc figure, sword no longer in the hand; blade visible along the body/back; record: `Back -> bone chest ... placement 1 (Back, inferred from the chest slot): bone slot 2 (chest), offset (-4.5, 4.7, -3), turn (1.57, 0, 1.01) rad` | `WAC-Preview-1TestBuild-pc-onback.png` |
| Rig back → chara_pd, sword still On back | `chara_pd (standing / menu rig)` | `On back` | `[proved] md0201m (stand) 8f/21t chara_pd.gp2!md0201m.nsbca` | chara_pd figure, sword not in hand, blade behind; record `Back -> bone chest ... bone slot 2 (chest), offset (-4.5, 4.7, -3)` | `WAC-Preview-1TestBuild-pd-onback.png` |

After the last state the sword was set back to `In hand` (combo read confirmed `In hand`).

QA workspace (`WAC-Preview-qa2-*.png`, `WAC-Preview-qa2-pc-inhand.png`, `-pc-onback.png`):
second run shows the same four states and visuals as `1TestBuild` (rig switch changed the clip
to the chara_mp stand clip; sword in hand vs. off the hand at the back), with the same
heading/controls.

One-off first-run observation on the QA workspace (`WAC-Preview-qa-*.png`,
`wac-preview-qa-native-results.tsv`): in the first QA-workspace run the Rig combo changed to
`chara_pc (walking rig)` in 127 ms and the Sword combo changed to `On back` (833 ms), but the
Clip combo stayed on `[proved] md0201m (stand) ... chara_pd.gp2!md0201m.nsbca` and the stage
showed `Stage 2 render rejected: Clip "md0201m" belongs to chara_pd (chara_pd.gp2); never apply
it to the chara_pc rig: the bone order differs from index 4.` The canvas kept the chara_pd
image (scaled to the larger canvas), so in that run the chara_pc render and the chara_pc
`On back` visual were **not** seen. It did not reproduce: `1TestBuild` first open and the QA
workspace second run (`qa2`) both switched cleanly. Recorded as an observation for the owner,
not counted as a defect. The `chara_mp.gp2`/`chara_pd.gp2`/`chara_pc.gp2` files are
byte-identical between the two workspaces (sizes 643064/3743344/1765772, SHA-256 prefixes
`ea1d0961`/`4a12bb78`/`7e1e8d0a`).

`1TestBuild` backup/restore: backup `VIEWER_USER_DATA` 3 files, `startup-cache` 2 files
(`preview-backup-1TestBuild`). After the run 46 new/changed files were under `VIEWER_USER_DATA`
(45 player-preview cache files plus `preferences\shell-layout.json`), startup-cache diff 0.
Restore check: `VIEWER_USER_DATA_identical=True startup-cache_identical=True`. An independent
re-check after the run matched the backup tree: `VIEWER_USER_DATA` 3 files
(`preferences\shell-layout.json` 328 B, `preferences\viewer-preferences.json` 60 B,
`selections\.saved-selections.lock` 0 B) and `startup-cache` 2 files (`build.lock` 0 B,
`catalog.bin` 126,426,301 B) with identical hashes.

### WAC-03 — same-folder repeat export (`wac-03-repeat4-results.tsv`)

- Generic inspector for `overlay_0007.bin`: status
  `Generic inspector: fat:7 | Bytes 0x00000000-0x00000013 (20 bytes) of 0x00000014`; metadata
  27 lines / 24 fields and bounded hex 20 bytes also recorded in `wac-03-results.tsv` (this exe).
- First export to a fresh folder `...\exports\wac-03-repeat4\same-folder` through the toolbar
  Export menu item `Extract original bytes...` (UIA invoke + mouse). Dialog `Select Folder`,
  controls found: `Edit#1152` and `Button#1 [Select Folder]`; edit set with `WM_SETTEXT`
  (read back equal to the folder), `BM_CLICK` on the button; dialog closed in 168 ms.
  Result: `overlay_0007.bin` 20 bytes SHA-256
  `07d1d94d7d3269a1155925f01090a020e40387e8e8998fc3b4a1a3c633ca4d46`; status
  `Generic inspector: Extraction: wrote 1 file(s) to ...\same-folder`. PASS.
- Same-folder repeat: the dialog opened again (edit empty), the same folder was typed and
  `Select Folder` clicked; dialog closed in 154 ms. Status:
  `Generic inspector: Extraction: wrote 0 file(s) to ...\same-folder; 1 failure(s): fat:7: Export refused: "...\same-folder\overlay_0007.bin" already holds overlay_0007.bin; choose a new name.`
  No follow-up dialog. The folder still holds exactly one file with the same size and SHA-256.
  PASS — the refusal shows and the file stays unchanged.
- Earlier `WAC-03-repeat-refused.png` (20:45) and `WAC-03-repeat2-*.png` (21:47–21:54) were
  harness artifacts, not product results: the old helper typed the folder into the wrong field
  (`No items match your search.`) and the UIA-only helper accepted the dialog with its default
  folder. Do not use those images as failure evidence; the closing evidence is
  `WAC-03-repeat3-first.png` and `WAC-03-repeat3-refused.png`.

### WAC-10 — large-list scrolling after click (`wac-retest3-results.tsv`)

- Timings on the 104,031-row inventory (`wac-03-results.tsv`, this exe): pageNext 2010 ms,
  pageFirst 1996 ms, search `al_qu.spr` 1961 ms, reset 2075 ms, all below 3000 ms; responsive.
- Scroll retest on the reset list (`AllFilesList`, rect 306,434 788x454, 500 rows, Page 1 of
  209): click at (700,638) selected the row under the cursor
  (`All Files: selected fat:8 | overlay | code | identified/confirmed`). Native vertical scroll
  position: 0 before click, 0 after click, **36** after mouse wheel down 12 notches (view moved
  from row `overlay_0000.bin` to `arrow0.spr`, 12 × 3 rows; screenshot
  `WAC-10-scroll-1-after-wheel.png`), **23** after PageDown (selection moved to
  `overlay_0023.bin` and the view snapped to it; `WAC-10-scroll-2-after-pagedown.png`), **0**
  after wheel up 12 notches (`WAC-10-scroll-3-after-wheel-up.png`). Responsive throughout.
  PASS. (The earlier "wheel did not scroll" result came from reading UI Automation list children,
  which do not change with scroll; native scroll position and screenshots show the scroll.)
- Inventory-load progress text (`All Files: loading ...universal-inventory.json on a worker...`)
  and a clean close during that load in 1445 ms: `wac-09-close-results.tsv`. Batch progress and
  Cancel: `wac-07-results.tsv` / first-half evidence.

### WAC-09 — Text order menu after page load (`wac-retest3-results.tsv`)

- On the Strings page only three combos are visible: `TextFilter = All rows`,
  `TextSort = File order`, `TextLanguage = Workspace language`. `TextOrder` ("Menu order
  (instructions)" / "File order (string block)") is hidden by design in the viewer
  (`DqixTextureViewer.cs:7636-7638`: `Controls.Find("TextOrder", true)[0].Visible = false`), so
  the order is changed only through `Text > Text > Menu order (instructions)` and
  `Text > Text > File order (string block)`.
- After the page finished loading (tab `Strings/StringsPage`, status `Load text tables
  finished.`, TextStatus reached `str_fms_de.bin: 29 string(s)...` on the first table view):
  default record rows are menu order (`str_fms_de.bin #0 opcode 101 p0 @0 [string start; ASCII
  (proven)] 2010/04/08 22:40:23`; `#1 opcode 100 p0 @20 ... 090610`).
  `Text > Text > File order (string block)` changed the rows to file order
  (`str_fms_de.bin [0] [ASCII (proven)] 2010/04/08 22:40:23`, `[1] ... 090610`) and the status
  to `str_fms_de.bin: 29 string(s), 30 record(s), ASCII block; menu order is
  Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84.`
  `Text > Text > Menu order (instructions)` returned the rows to the menu-order opcode form
  with the same status. Responsive. PASS (`WAC-09-text-order-A-default.png`, `-B-file.png`,
  `-C-menu.png`). The earlier `WAC-09-fin-results.tsv` textOrder FAIL was a harness lookup by
  AutomationId, now superseded.

### WAC-08 — layout at 100%, 125% and 150% (FAIL at 150%; 100%/125% NOT RUN)

- 150% at 1350x850 (`WAC-08-150-1350x850.png`, `wac-08-results.tsv`): filter labels fit; hex
  toolbar labels `Offset`, `Length`, `Hex bytes` and the bound note fit; the bottom viewer
  status line is clipped by the window edge.
- 150% at 980x650 (`WAC-08-150-980x650.png`): filter labels and hex toolbar/bound note fit;
  Sort and page controls sit under the vertical scrollbar (`AllFilesNavBar` 938 px wide in a
  938 px pane with the nav bar at y 405-441; UIA reports the buttons beyond the pane edge);
  details pane 18 px high; hex box 23 px high; bottom status line clipped.
- 100% and 125%: **NOT RUN** with the real host scaling (host fixed at 150%). The old probe
  captures (`WAC-08-100-*.png`, `WAC-08-125-*.png`, `wac-08-probe-*.out/err.txt`) render the
  window into a scaled bitmap (list pane collapsed, navigation hidden) and are ancillary only;
  they are not a pass.
- Sources for the 150% defects: `src/DqixDesktop/DqixTextureViewer.cs:9010` (viewer status
  line), `src/DqixDesktop/Shell/AllFilesPage.cs:1024` (nav bar layout). Defect Q4-2H-02 is
  reopened.

### WAC-09 — walk, toggles, modals, repeats, close (`wac-09-*.tsv`)

- Resize/min/max/restore responsive: 1024x700 stayed 1024x700; 900x650 and 760x560 were
  clamped to 980x650; maximized 1942x1102; restored 1350x850 at 285,115 (`wac-09-results.tsv`).
- 16 viewer sections PASS: All Files, Textures, Sprites, Battle UI, Fonts, Maps, Models, Player
  Preview, Animations, Audio, Packages, Movies, Research (`wac-09-walk2-results.tsv`); Text
  6.3 s and Game fonts 4.9 s (`wac-09-walk3-results.tsv`); Data > Gameplay
  (`wac-09-gameplay2-results.tsv`). `wac-09-results.tsv` has harness FAILs for Battle UI and for
  Text in walk2 (menu open timing); both passed in walk2/walk3 reruns.
- Data > Gameplay after 3D > Animations: click returned in 3976 ms; one nonresponsive sample at
  10.5 s (`firstNotRespondingMs=10547`); desktop shots at 15.5 s and 30.8 s show the Gameplay
  page painted, later shots show it complete; responsive at every sample from 9.3 s through
  184.1 s; CPU stopped climbing at 93.8–94 s, working set 561–562 MB. Under the 3-minute
  criterion this is PASS; the single freeze sample is defect Q4-3P-03.
  (`WAC-09-data-gameplay-loading.png`, `-loaded.png`, `-3min.png`, `-notresponding.png`; the
  raw `wac-09-gameplay2-results.tsv` row says FAIL only because the script required zero
  nonresponsive samples.)
- View toggles: Grid layout, Dark theme, Details, Focus preview, Inspector panel, Reset layout
  and About PASS with screenshots (`WAC-09-view-*.png`). Reset layout reported the checks
  `Grid layout=Off; Dark theme=Off; Details=On; Focus preview=Off; Inspector panel=On` after
  the reset — Details stays On (defect Q4-3P-02), and the status/message says the layout was
  reset.
- Run self-test: menu entry started a child (pid 24160), created
  `Diagnostics/selftest-20261224-204241` with 7 shots (01-library.png, 02-texture.png,
  02b-texture-zoom2x.png, 02c-cell-view.png, 03-maps.png, 04-audio.png, 05-all-files.png) and no
  `report.txt` when QA stopped the child at 45 s — partial, not a pass.
- File > Prepare a ROM dialog opened (title `Choose your Dragon Quest IX (USA) ROM`), closed
  responsive, no workspace files added (`WAC-09-file-prepare-dialog.png`). File > Export selected
  PNGs and File > Source and workspace repair opened no dialog within 6 s and stayed responsive
  (`WAC-09-file-export-selected-status.png`, `WAC-09-file-repair-status.png`); status lines only.
- Repeated viewer switching 3 rounds PASS (search and selection restored each round, one
  process), clean close PASS (`wac-09-fin-results.tsv`).
- Close during inventory load PASS: status `All Files: loading ... on a worker...`, closed in
  1445 ms, 0 left (`wac-09-close-results.tsv`, `WAC-09-close-during-load.png`).
- Stale section heading: after Packages the heading still read `Audio - native export and
  bounded WAV`; after Research it still read `Movies - MODS container, player and MP4 export`;
  after Game fonts it still read `Text - strings with encoding evidence` (defect Q4-3P-01).

### WAC-07 — destination guard re-run (`wac-07-results.tsv`)

- Started with only the ROM environment variable; workspace temp copy; ROM folder before and
  after only `dqix.nds` (SHA-256 `a5bbe96f...5599b32`).
- Inside ROM folder (`...\rom\qa-empty-probe`), ROM folder (`...\rom`) and ROM parent
  (`...\v1-acceptance`) all refused with
  `Export refused: the resource export file name "..." is in the ROM folder or a parent folder
  of the ROM folder "C:\Users\johnn\Desktop\v1-acceptance\rom" (a protected location). The ROM
  folder and the folders above it are read-only; choose a destination outside them.` No file
  written (`wrote 0 file(s)`); probe folder absent afterwards.
- Normal single export `al_qu.spr` 494 bytes SHA-256 `3151196a...f2c9a4`; batch of 4 `.sadl`
  files plus `extraction-manifest.txt` 447 bytes; staging clean (`members` only). Single export
  still writes no manifest (existing Q4-2H-04). Clean close, 0 left.

## Remaining

- WAC-08: 100% and 125% real host scaling (display settings change and sign-out); 150% clipping
  fix and retest.
- WAC-09: self-test completion (`report.txt`) was not observed; child stopped at 45 s.
- WAC-11: fresh ROM preparation (~100 min, fresh destination) not approved; first launch after
  fresh preparation not observed. NOT RUN.
- WAC-12: receipt / `dist/artifact.json` / verify-stage log not on this host. NOT RUN.
- Player Preview: the one-off QA-workspace first-open "Stage 2 render rejected: Clip md0201m
  belongs to chara_pd" observation did not reproduce; owner may want to review first-open clip
  catalog handling when the player-preview cache is empty.
- WAC-07: existing Q4-2H-04 (single export writes no manifest) remains open.

## Measurements

- Exe: 301,138,774 bytes, SHA-256 `a48965929c46234e379df0c89cc485f6a776a81cce93ee1128d2d6a88b96a056`.
- Startup window: 24–79 s across runs (QA 68 s / 28 s / 28 s, 1TestBuild 47 s, 79 s in a failed
  run, retests 24–40 s). Inventory load 3.8–5.7 s, 104,031 entries, 209 pages of 500.
- Player Preview: menu open 5.5–11.4 s; rig published 8.7–22.0 s after the menu click (total
  14.2–32.9 s); rig switch 127–274 ms (ready 62–227 ms); sword switch 833–885 ms; rig back
  849–1125 ms.
- Text page: open 6.3 s; Game fonts 4.9 s; `Load text tables finished.` observed after the
  first wait poll; order clicks settled within 1.3 s.
- WAC-10: pageNext 2010 ms, pageFirst 1996 ms, search 1961 ms, reset 2075 ms; wheel 12 notches
  = 36 rows (scroll pos 0 → 36); PageDown moved selection `overlay_0008.bin` → `overlay_0023.bin`
  (pos 36 → 23); wheel up 12 notches → pos 0.
- WAC-03: picker accept 168 ms (first) and 154 ms (repeat) after clicking `Select Folder`;
  export status settled within ~1.2 s; refused repeat wrote 0 files.
- Data > Gameplay after Animations: first not-responding sample 10.5 s; page painted by 15.5 s,
  loaded by ~31 s; responsive at all samples from 9.3 s to 184.1 s; CPU 61.9 s → 94 s plateau;
  working set 523 → 562 MB.
- Close during inventory load 1445 ms; clean close after each run (0 left).
- `1TestBuild`: 46 new/changed `VIEWER_USER_DATA` files after the Preview run (45 player-preview
  cache files + `preferences\shell-layout.json`), startup-cache diff 0; restored 3 + 2 files
  identical.
- Host shared with other work; timings are host-load dependent.

## Defects

| ID | Severity | Defect (product unless stated) | Evidence / file and line |
| --- | --- | --- | --- |
| Q4-2H-02 (reopened) | High | 150% scaling: the bottom viewer status line is clipped at 1350x850 and at 980x650; at 980x650 the Sort/page controls sit under the scrollbar, the details pane is 18 px high and the hex box 23 px high. Filter labels and the hex toolbar/bound note fit at 150%. | `WAC-08-150-1350x850.png`, `WAC-08-150-980x650.png`, `wac-08-results.tsv`; `src/DqixDesktop/DqixTextureViewer.cs:9010`, `src/DqixDesktop/Shell/AllFilesPage.cs:1024` |
| Q4-3P-01 | Low | Section heading stays stale after opening Packages (shows `Audio - native export and bounded WAV`), Research (shows `Movies - MODS container, player and MP4 export`) and Game fonts (shows `Text - strings with encoding evidence`). The pane content and tab are correct. | `WAC-09-nav-packages.png`, `WAC-09-nav-research.png`, `WAC-09-nav-game-fonts.png`; `wac-09-walk2-results.tsv`, `wac-09-walk3-results.tsv` |
| Q4-3P-02 | Low | View > Reset layout reports checks `Grid layout=Off; Dark theme=Off; Details=On; Focus preview=Off; Inspector panel=On` after the reset; Details stays on. | `WAC-09-view-reset.png`, `wac-09-walk3-results.tsv`; `src/DqixDesktop/DqixTextureViewer.cs:9258-9274` (`ResetShellLayout` lacks `SetDetails(false)`) |
| Q4-3P-03 | Medium | Data > Gameplay opened after 3D > Animations has one nonresponsive sample at 10.5 s after the click; the page paints by ~15.5 s, completes by ~31 s and is responsive from 9.3 s through 184.1 s. Passes the 3-minute criterion but the freeze is real. | `wac-09-gameplay2-results.tsv` (`firstNotRespondingMs=10547`, samples), `WAC-09-data-gameplay-loading.png`, `WAC-09-data-gameplay-loaded.png`, `WAC-09-data-gameplay-3min.png`, `WAC-09-data-gameplay-notresponding.png` |
| Q4-2H-04 (open from second half) | Medium | Single-row extract writes no manifest (single folder holds only `al_qu.spr`); batch writes `extraction-manifest.txt`. | `wac-07-results.tsv` `normalSingle` line |

Observation (not classified as a defect): Player Preview on the QA workspace showed
`Stage 2 render rejected: Clip "md0201m" belongs to chara_pd ... never apply it to the chara_pc
rig` on the first open after the rig was switched to chara_pc; the Clip combo kept the chara_pd
clip. It did not reproduce on `1TestBuild` or on the QA workspace second run. Evidence:
`WAC-Preview-qa-pc-inhand.png`, `WAC-Preview-qa-pc-onback.png`, `wac-preview-qa-native-results.tsv`.

Harness notes (not product defects): (a) the old WAC-03 repeat failures were caused by the
folder-picker accept and one harness run wrote `C:\Users\johnn\Documents\overlay_0007.bin`
(removed by QA); (b) the WAC-08 100%/125% probe uses a bitmap scale-down, not real host
scaling; (c) the earlier WAC-09 `textOrder` FAIL used an AutomationId lookup for a combo that is
hidden by design; (d) the `wac-retest`/`wac-retest2` scripts had harness errors (hidden extract
button, hidden TextOrder combo, a local variable name that collided with `$script:Shots2`),
superseded by `wac-retest3-results.tsv` and `wac-03-repeat4-results.tsv`; (e) the
`startup-cache` ACL on `1TestBuild` was recreated by my first restore and repaired (private to
`JAY\johnn` and SYSTEM).

## Integration

- Branch `work/q4-stabilization-qa`, commit on top of `560ff98` (base `869db79`), pushed with
  `--force-with-lease` to both `origin` and `gitlab-dqix`; both remotes were checked with
  `git ls-remote` and match the local head.
- Committed: this report and text evidence under
  `docs/workbench/evidence/phase4-third-piece-2026-12-25/` (`wac-07-results.tsv`,
  `wac-08-results.tsv`, `wac-08-probe-100/125.out/err.txt`, `wac-09-results.tsv`,
  `wac-09-walk2-results.tsv`, `wac-09-walk3-results.tsv`, `wac-09-fin-results.tsv`,
  `wac-09-gameplay2-results.tsv`, `wac-09-close-results.tsv`, `wac-03-results.tsv`,
  `wac-retest3-results.tsv`, `wac-03-repeat4-results.tsv`,
  `wac-preview-qa-native-results.tsv`, `wac-preview-qa2-native-results.tsv`,
  `wac-preview-1TestBuild-native-results.tsv`, `wac-preview-1TestBuild-probe.tsv`). No
  screenshots, ROM-derived data or full inventory dumps are committed; screenshots stay in
  `J:/q4-stabilization-qa/screenshots-2/`.
- No product source, test or build was changed. `1TestBuild` is restored (3 + 2 files identical
  to its backup) with its `startup-cache` folder private to the user; the QA temp workspace and
  `J:/q4-stabilization-qa` evidence are intact; 0 `DQIX*` processes remain; ROM folder holds only
  `dqix.nds` with the expected SHA-256.

## Next action

1. Product owner fixes Q4-2H-02 (150% status-line clipping and 980x650 Sort/page controls,
   details/hex heights) and retests WAC-08 at 150%; reviews Q4-3P-01, Q4-3P-02, Q4-3P-03 and the
   open Q4-2H-04 manifest item.
2. Jay runs the real 100% and 125% display-scaling checks (needs display settings change and
   sign-out), and approves a fresh destination for WAC-11 fresh ROM preparation (~100 min).
3. Jay provides the receipt / `dist/artifact.json` / verify-stage log for WAC-12, and, if
   wanted, runs View > Run self-test to completion to capture `report.txt`.

## Blockers

- Host display scaling is fixed at 150% for this session; WAC-08 100% and 125% stay NOT RUN.
- Fresh ROM preparation (~100 min) needs explicit approval and a fresh destination; WAC-11
  stays NOT RUN.
- The signed build receipt/`dist/artifact.json` and verify-stage log are not on this host;
  WAC-12 stays NOT RUN.
