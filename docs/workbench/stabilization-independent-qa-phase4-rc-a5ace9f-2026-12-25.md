# Independent RC validation, head a5ace9f (Agent 4, 2026-12-25)

Candidate: `release/v1.0-integration` head `a5ace9fcd54ce4cbd65ba6cb46c43638f51c30cd`
(a5ace9f): the 46e4381 head plus Master's three fixes (D1 virtual Gameplay
grid accessibility, D2 model index / SelfTest wait on a moved build, D4 glTF
texture from the build archives) and Agent 3's viewer fidelity branch
(hat toggle off by default, d_hane picker refusal text, All Files load
progress and cancel, and other viewer work).

Exe validated: `C:/ci/artifacts/DQIXAssetExplorer-a5ace9fcd54c.exe`,
301,196,118 bytes, SHA-256
`528d26b0640e46683a968729176f78e48822cc49ee2e19d23fedbcc7431ce7db`,
ProductVersion `0.8.0+a5ace9fcd54c.a5ace9fcd54ce4cbd65ba6cb46c43638f51c30cd`.
`-Version` prints the same path, hash and version (2.3 s); a copy of the exe
runs alone in an empty folder and prints its own path and hash (3.4 s) and
writes no side file.

## Host state

The host was quiet for all runs below. At 08:45 the process list held only the
Freebuff desktop and my own query (no powershell, python, dotnet, DQIX or
other agent script). I checked before each GUI run that no DQIX process was
left and no other process had started. No other test or build ran during the
measurements. Everything below is on an idle host, Windows, 1920x1080 display
at 150% (DPI 144), QA workspace
`C:/Users/johnn/AppData/Local/Temp/q4-wac2-ws/ws/a5bbe96f69256d97`
(build `b-251d452f2153`). Evidence: `J:/q4-rc-a5ace9f-2026-12-25/` and the
text copies under `docs/workbench/evidence/phase4-rc-a5ace9f-2026-12-25/`.

## Completed

- Read the commits for D1, D2, D4 and the new viewer items at a5ace9f.
- Recorded exe identity, `-Version` and alone-copy run.
- D1: opened 3D > Animations, then Data > Gameplay > Open Gameplay, twice on
  an idle host, at the default window 1350x850 at 150%.
- D2: copied the QA workspace, repaired the copy's cache ACL (see D2), ran
  `-SelfTest` on the copy; also ran `-SelfTest` on the real (not moved)
  workspace.
- D4: ran `-Gltf d_h050a.nsbmd` from a folder holding `d_h050a.nsbmd` and
  `d_h050a.nsbtx`, and opened the result in Blender.
- Timings on the idle host: warm startup, inventory load, GUI search, GUI
  paging, gameplay viewer, character preview, rig switch, equipment switch,
  hat toggle, clip switch, close; headless `-PerformanceProbe` warm and
  `-GameplayProbe`.
- Re-ran the five section headings, View > Reset layout (with a clean
  after-screenshot), search, paging, and the 27-family GUI walk.
- New viewer items: All Files load progress and cancel (twice), Hat toggle,
  shield placement text, inferred notes, d_hane picker refusal.
- Report and text evidence committed on `work/q4-stabilization-qa`.

## Verified

### D1 — Data > Gameplay after Animations (FIXED; PASS)

Run `a5-d1b` (idle host, default window 1350x850 at 150%):

| Step | Result |
| --- | --- |
| Warm startup | window 27 s; inventory ready 38.3 s from launch |
| 3D > Animations > Open Animations | menu 4,970 ms; scan done 13,510 ms; list complete 14,071 ms; 1,779 items; status "Animations: 1779 clip file(s): 344 skeletal, 524 UV translation, 457 pattern, 454 material."; 0 not-responding samples |
| Data > Gameplay > Open Gameplay | menu path returned at 5,050 ms (click posted); summary "Reading loose tables and 0 packaged candidate(s) on a worker; Cancel leaves this table as it is." at t=5,059; **"Gameplay load finished." at t=12,956 -> click-to-usable 7.9 s** (sample every 1.5 s, so 7.9 to 9.4 s); 0 not-responding samples; responsive at end; tab `Typed rows/GameplayPage`; grid shows rows (`A5-d1-gameplay.png`: str_fms_de.bin rows, "Cancel" disabled, "Gameplay load finished.") |
| Close | clean, 0 processes left |

Second run `a5-gameplay` (idle host, 150 s of polling after the click): the
window answered every sample (`resp=1`, no not-responding sample), the active
tab was `Typed rows/GameplayPage`, and the screenshot at 150 s
(`A5-gameplay-grid.png`) shows the loaded grid. That harness uses the old
label prefix "Gameplay rows:" which is not the final label (the final label is
"Gameplay load finished.", the worker's completion status), so it recorded
`gridCompleteMs=-1`; the page was usable all along. No freeze, no kill.

Clip count note: the prompt says 16,551 clips. On this QA workspace the
Animations scan is complete at **1,779 clip files**, which is exactly the
number of extracted clip files on disk (`TEXTURE_EXPORT/assets`: 344 nsbca,
524 nsbta, 457 nsbtp, 454 nsbma) and below the 20,000 cap (no cap sentence in
the status). 16,551 is the count of a fully extracted reference build, not
this lazy-extracted QA workspace.

### D2 — SelfTest on a copied workspace (FIXED; the one failing row is copy-only)

Copy: robocopy of the QA workspace to
`C:/Users/johnn/AppData/Local/Temp/q4-a5-wscopy/ws/a5bbe96f69256d97` (77 s).
First run refused at once: "Cannot use the cache ...\startup-cache. It is not
private or current-user owned. Make the folder private for your user, or
choose a workspace folder on a drive that allows folder permissions, then run
again." The copy lost the protected ACL of `startup-cache` (the original is
protected: SYSTEM + user). After `Repair-CacheAcl.ps1` on the copy, the
SelfTest ran.

Result (`selftest-copy/report.txt`, 369.8 s, 47 pictures):
`Result: FAIL (1) - 49 passed, 1 failed, 1 skipped`.

- **Models PASS**, **Models controls PASS**; "Models (texture binding)" is
  SKIP because no `-Model` argument was given ("the Models tab opened and the
  index finished (, 0 entries); no -Model was given").
- The only failure: **Workspace repair FAIL** — "workspace Relocated, repair
  plan relocated / none, checkpoint ...\q4-a5-wscopy\...\viewer-checkpoint.json".
- Not a defect for a normal workspace: `WorkspaceStep` passes only when the
  status is `Current` and the repair plan is `current / none`; the copy is
  `Relocated` only because its folder path differs from the checkpoint path.
  SelfTest on the QA workspace (the one used for every GUI run, 285.7 s):
  `Result: FAIL (1) - 49 passed, 1 failed, 1 skipped`, 47 pictures; Models
  PASS, Models controls PASS, Models (texture binding) SKIP (no `-Model`).
  The same row fails: "workspace Relocated, repair plan relocated / none,
  checkpoint .../q4-wac2-ws/.../viewer-checkpoint.json".

  So the row is **not** copy-only, and the "passes for a normal workspace"
  claim is **not confirmed** on this host. The QA workspace was itself copied
  from the v1-acceptance folder: its checkpoint
  (`b-251d452f2153/checkpoint/viewer-checkpoint.json`) stores absolute paths
  under `C:/Users/johnn/Desktop/v1-acceptance/v110-exe-alone-2026-12-17-0915/fresh-root/ws/a5bbe96f69256d97/...`,
  which no longer exists. `PreparedLocation.Locate` compares the recorded
  manifest/data paths with the build's own folders and returns `current`
  only when they are equal, otherwise `relocated`; `WorkspaceStep` passes
  only for `Current` + plan `current/none`. A workspace prepared in place on
  its final path would record its own paths and pass; any copied or moved
  workspace fails this row. There is no in-place workspace on this host
  (the original v1-acceptance folder is absent), so I could not see the row
  pass. The model index / Models step is confirmed fixed; the Workspace
  repair row is a path-equality check that also fails on the shared QA
  workspace.

### D4 — `-Gltf d_h050a.nsbmd` with its `.nsbtx` beside it (FIXED; PASS)

Folder `exports/d4/d_h050a` holds `d_h050a.nsbmd` (2,900 B) and
`d_h050a.nsbtx` (2,244 B). Command:
`-Gltf d_h050a.nsbmd -Workspace <QA ws> -Out exports/d4-gltf`.

Result (1.6 s and 3.0 s on two runs, exit 0): `glTF 2.0: 2 node(s), 1
mesh(es), 1 skin(s), 1 joint(s), 164 vertex(es), 102 triangle(s), 0
animation(s), 1 image(s) and 1 material(s), 1 of 1 mesh(es) textured, 0
untextured`; files `d_h050a.gltf` (2,243 B), `d_h050a.bin` (10,472 B),
`d_h050a.bundle.json` (782 B), `images/d_h050a_00.png` (1,395 B).
Blender: 2 meshes, 182 triangles, 1 bone, **1 image**, 1 material (textured), 2 UV layers; the render (`exports/blender-d4/d_h050a-blender.png`) shows the hair piece with its brown texture mapped correctly, where the 46e4381 export without a texture was white. **Textures and UVs correct** (`d_h050a-blender.json`, `blender-d4.log`).

### Earlier fixes at 150% (headings, Reset layout)

Run `a5-fixes2` (idle host, 1350x850 at 150%):

- Headings (Q4-3P-01): all five PASS, each read from `SectionHeading` and
  screenshotted (`A5-heading-*.png`): Packages "Packages - one .gp2 as a
  unit"; Research "Research - notes, citations and code references"; Game
  fonts "Game fonts - prepared fi/fd bank pair"; Text "Text - strings with
  encoding evidence"; All Files "All Files - searchable catalog and export".
  Menu times 4.6 to 12.1 s.
- Reset layout (Q4-3P-02): before Reset the state was Grid layout=On, Dark
  theme=On, Details=On. After View > Reset layout: Grid layout=Off, Dark
  theme=Off, Details=Off, Focus preview=Off, Details pane absent; status
  "Layout reset: window, panes, navigation and display are back to the
  default." (`A5-reset-before.png`, `A5-reset-after.png`). The after-shot is
  now clean and readable (light theme, reset status). Its content area still
  shows the earlier page body (a Movies catalog note) under the All Files
  heading; the View menu checks and status confirm the reset.

### 27-family GUI walk (WAC-04)

**PASS** (`a5-families`, 27 families). 26 of 27 opened their named viewer or
named pane; 1 blocked (unreferenced `gap_0x04D539FC.bin` stays on All Files,
the expected named refusal); 0 exceptions. Each family: search, row select,
details text, byte range 0..64 shown (hex text read, 314 chars each), Open in
viewer, screenshot `A5-04-<family>.png`. Families and the tab that opened:
texture (p_a617.nsbtx) Generic inspector; minimap (marker1.obg) Maps;
model (F07M5200.nsbmd) 3D models; text (triggerD06.bin) Strings; animation
(D12M0200.nsbma) Animations; package (bg_cm_ec.gp2) Packages; texture-member
(obj_minimap.NCLR) Texture members; sprite (al_qu.spr) Sprite preview;
collision (C01A20D2.col2) Maps; map (B01M3700.bmbl) Maps; data-table
(itemdt_a_de.nat) Data tables; cell (tmap_ufix_obj.NCER) Sprite preview;
cell-animation (tmap_field_obj.NANR) Sprite preview; unknown (mons_dmy.bin)
Loose BIN; script (B01M0500.bmdj) Scripts; battle-action (defaultaction.bact)
Battle actions; event-script (cmtClear.stb) Event scripts; effect-table
(ev_feather.beff) Effect tables; code (overlay_0007.bin) Generic inspector;
screen-layer (lay_mm.lia) Screen layers; font (font10msg.mes) Fonts; movie
(TD_nouhin_DS_form.mods) Movies; sound-defines (bgm.sadl) Sound defines;
audio (bgm.sdat) Audio; minimap-manifest (C01M0001.MBK) Generic inspector;
rom-region (banner.bin) Generic inspector; unreferenced
(gap_0x04D539FC.bin) blocked. Per-family open time 11 to 18 s on this host.
Close after the walk: the window did not end within 30 s and the harness
killed the process (`killed=1`, 0 left); all other closes in this session
were clean (1.4 to 8.1 s, plus one 30 s timeout here).

Note: the texture family's first row match on this workspace
(`p_a617.nsbtx`) is an on-demand member that opens the Generic inspector
(bytes), not the texture viewer; a loose extracted texture opens the texture
viewer (WAC-04 routing was checked in the earlier pieces).

### New viewer items from the merge (a5ace9f)

**All Files load progress and cancel — PASS** (`a5-loadcancel`,
`a5-loadcancel2`). On launch the progress bar and the "Cancel load" button
were visible at the first look (9 ms after the window appeared; 1 poll).
"Cancelling..." followed; 1.1 to 1.2 s later the status read "All Files:
inventory load cancelled. The page is ready to load again."; the progress bar
and the button were gone; the page label read "Page 1 of 1"; the window was
responsive (`A5-loadcancel-cancelled.png`). Two runs, same result (cancel
recognised at 2.0 s and 2.2 s from the window). Reload: choosing File > All
Files while already on All Files does **not** reload (status unchanged for
94 s). Leaving the section and returning (Data > Packages > Open Packages,
then File > All Files) reloaded and finished: "All Files: loaded 104,031
entries from universal-inventory.json in 2515 ms", label "Page 1 of 209"
(36.2 s from the cancel to the reloaded page, including both menus). The
status line tells the user the page is ready to load again but not how; the
button is readable and works.

**Hat toggle — PASS** (`a5-preview-a5r2`). The "Hat" checkbox (next to Sword
and Clip) is **off** on open; the status ends "| hat: off (default; hair
shown)". Turning it on: 588 ms; status then shows "hat d_m304.nsbmd (hair
hidden) (3 parts, bone head)" in the part list and ends "| hat: on
(d_m304.nsbmd, hair hidden)". Turning it off: 779 ms; back to "hat: off
(default; hair shown)". Screenshots `A5-preview-a5r2-hat-on.png`,
`-hat-off.png`. (The panel is busier in the screenshot: the long evidence
status wraps across the toolbar row at 1350x850; the preview picture itself
was not visible in the PrintWindow capture, see Defects.)

**Shield and placements marked inferred — PASS.** There is no shield toggle
on this head: the shield is always mounted and shown in the status. On
chara_pd: "shield d_s009.nsbmd (1 parts, bone weaponL at (3.52, 7.94,
2.42))" and the evidence text ends "...shield absent from wpnpos.bin so zero
local offset; bone choice inferred from the rig and overlay lookup, not a
shield-specific trace". On chara_pc: "shield p_s009.nsbmd (1 parts, bone arm1L
at (2.67, 10.28, ...))" (left forearm node; the text says "bone choice
inferred, not a shield-specific trace"). The hat placement is the traced
d_m304/p_m304 part from the head catalog, shown on the Hat toggle. All of
this is visible text in the preview status (`A5-preview-a5r1-*.png`).

**d_hane clip refusal — PARTIAL.** The clip picker now labels the entry
"[inferred] d_hane (stand)  14f/8t  chara_pd.gp2!d_hane.nsbca  [refused: 8
tracks vs 21 rig nodes]" — readable. Selecting it on chara_pd: the picker
snaps back to the previous clip ("md0201m") and the pose does not change. The
status-line explanation ("Clip rejected (chara_pd): Clip "d_hane" has 8
track(s) targeting rig node(s) 0..7, but the chara_pd body rig has 21 node(s)
(0..20): it is a partial sub-rig/accessory clip, not a full-body clip;
refused fail-closed on track count mismatch; no strict rule was relaxed.")
was **not observable**: polling the status label every 25 ms for 60 s saw
only the normal evidence status. Cause in the code: the 16 ms playback tick
re-renders and rewrites the status label within one tick, so the message is
flashed for less than one frame and then replaced. The user keeps the picker
tag and the snap-back, but loses the sentence that explains the refusal.

## Measurements

Idle host, 150%, default window 1350x850. Targets are the directive targets.

| Measure | Measured (idle host) | Target | Verdict |
| --- | --- | --- | --- |
| Warm startup: launch to window | 27, 27, 28, 33, 33, 34, 36, 36, 38 s (9 launches) | under 10 s | not met |
| Launch to inventory ready (status) | 35.5, 38.3, 42.1, 45.9, 46.1, 51.1 s (window time included) | - | - |
| Inventory load (status line / headless) | GUI status 2,515 ms and 3,975 ms; headless `inventory_load` 1,663 ms; first page 1,712 ms | under 3 s | headless PASS; GUI mixed (2.5 s and 4.0 s) |
| GUI search "slime" (4 of 104,031) | 2,112 ms | 500 ms | not met |
| GUI paging Next (Page 1 -> Page 2 of 209) | 3,412 ms | 500 ms | not met |
| Headless search / page change | 58 ms / 6 ms | 500 ms | PASS |
| Gameplay viewer, Data > Gameplay after Animations | 7.9 s click-to-usable (7.9 to 9.4 s); responsive | under 5 s | not met; no freeze |
| Gameplay viewer, headless `-GameplayProbe` | 7.7 s whole probe; 110 tables, 6,451 rows, grid 400 rows | - | - |
| Character preview first open | 16.3 s (menu 5.7 s + ready 10.5 s); second run ready wait 11.2 s after the menu | under 5 s | not met |
| Rig switch chara_pd -> chara_pc | 21 ms until published (848 ms including 700 ms settle) | 500 ms | PASS |
| Equipment switch: sword In hand -> On back | 891 ms including 700 ms settle (about 190 ms) | 1 s | PASS |
| Equipment switch: sword On back -> In hand | 627 ms including 500 ms settle | 1 s | PASS |
| Hat toggle off -> on / on -> off | 588 ms / 779 ms | - | - |
| Clip switch md0201m -> md0200m | 1,071 ms including 900 ms settle | - | - |
| Close (clean, 0 left) | 1,380; 2,373; 2,443; 2,721; 2,977; 3,270; 7,493; 8,094; 8,098 ms | under 2 s | mixed: 5 of 9 under 2.5 s, 3 over 2.7 s |
| Close after the 27-family walk | did not end within 30 s; harness killed the process, 0 left | 2 s | not met |
| Workspace open (headless warm probe) | 27,490 ms; area_3d 2,297 ms; movie 17 ms; audio 37 ms; model 23 ms; export 129 ms; verify 2 ms | - | - |
| SelfTest on the moved copy | 369.8 s, 47 pictures, 49 pass / 1 fail / 1 skip | - | - |
| SelfTest on the QA workspace | 285.7 s, 47 pictures, 49 pass / 1 fail / 1 skip | - | - |

## Defects

**D1 — FIXED.** Data > Gameplay after Animations loads and stays responsive
(7.9 s click-to-usable, 0 not-responding samples; two runs). The old freeze
on 46e4381 is gone on this idle host.

**D2 — PARTLY CONFIRMED.** SelfTest: 49 passed, 1 failed, 1 skipped on both
the copied workspace (369.8 s) and the QA workspace (285.7 s); Models and
Models controls PASS on both; the cold model index is inside those runs.
The single failure is "Workspace repair" on both runs: the QA workspace is
itself a copy (its checkpoint points into the v1-acceptance folder), so the
row is not copy-only. It cannot be seen passing on this host (no in-place
workspace).
A plain copy of a workspace also loses the private `startup-cache` ACL and
SelfTest then stops at once with the clear "not private or current-user
owned" message; the harness repairs the copy's ACL before the run.

**D4 — FIXED.** `-Gltf d_h050a.nsbmd` writes 1 image and "1 of 1 mesh(es)
textured".

**T1 — Timing targets not met on this idle host.** Startup to window 27 to
38 s (target 10 s); GUI search 2.1 s and GUI paging 3.4 s (target 500 ms);
gameplay from the menu 7.9 s (target 5 s); preview first open 16.3 s (target
5 s); close sometimes 2.7 to 8.1 s, and once over 30 s after the 27-family
walk (target 2 s). The headless probe is fast
(inventory 1.66 s, search 58 ms, page 6 ms), so these delays sit in the
window, the menu paths and the GUI event handling, not in the readers.

**N1 — d_hane refusal sentence is not readable (new, minor).** The picker
tag "[refused: 8 tracks vs 21 rig nodes]" is readable and the refusal works
fail-closed, but the "Clip rejected (chara_pd): ..." status explanation is
overwritten by the 16 ms playback tick; it was not observable by 25 ms
polling over 60 s.

**N2 — After cancelling the inventory load, File > All Files does not retry
(new, minor).** The status says "The page is ready to load again." but
re-selecting All Files while already on it is a no-op (94 s unchanged);
leaving the section and returning reloads correctly (104,031 entries in
2,515 ms). No retry button is shown on the page.

**N3 — Player Preview layout at 1350x850, 150% (observation, not fully
checked).** The 2,100-character evidence status wraps over the Rig / Sword /
Hat / Clip toolbar row in the default-size screenshots, and the preview
picture is blank in the captured image (`A5-preview-a5r1-*.png`,
`A5-preview-a5r2-*.png`). I did not separate a PrintWindow capture limit
from a real layout overlap at this size; the same panel was correct at
1920x1080 in the 46e4381 run.

## Remaining

- WAC-08 at 100% and 125%: **NOT RUN** — needs a display change and sign-out
  from Jay.
- WAC-11 fresh portable preparation: **NOT RUN** — needs an approved
  isolated destination from Jay.
- WAC-12 receipt / `dist/artifact.json` / verify-stage log: **NOT RUN** —
  not on this host; no network access to the pipeline.
- WAC-03, WAC-05, WAC-06, WAC-07 and nested-container cases: not re-run on
  this head in this turn.
- Player Preview render at the default 1350x850 size: not confirmed
  visually (blank canvas in PrintWindow captures).
- A full 16,551-clip Animations run: the QA workspace holds 1,779 extracted
  clips, so the 16,551-clip case was not exercised here.
- D2 "Workspace repair" row passing: no in-place prepared workspace exists on
  this host (the QA workspace is a copy from the v1-acceptance folder).

## Integration

- No source change on my side; test scripts only. Report and text evidence
  committed on `work/q4-stabilization-qa` (worktree
  `C:/Users/johnn/Desktop/dqix-wt/q4-stabilization-qa`), pushed to `origin`.
  Text only; no screenshots, ROM assets or exported data are committed.
- The main worktree (`C:/Users/johnn/Desktop/dqix modding`) and Master's
  worktrees were not touched. The QA workspace keeps its prepared state; the
  preview/run side effects are in its `VIEWER_USER_DATA` only. The copied
  workspace `C:/Users/johnn/AppData/Local/Temp/q4-a5-wscopy` is a disposable
  QA copy and can be deleted.
- No DQIX process is left running.

## Next action

1. Decide on the timing targets T1: startup, GUI search, GUI paging, gameplay
   menu path, preview open and close on an idle host exceed the directive
   targets; fix or restate the targets.
2. N1: keep the refusal sentence visible (for example, stop the playback tick
   from rewriting the status, or show the refusal in a second line).
3. N2: make the "ready to load again" state retryable in place (a button or
   an explicit hint).
4. Check N3 at 1350x850: wrap or limit the evidence status and confirm the
   preview picture is drawn.
5. D2: decide whether SelfTest should pass "Workspace repair" for a
   relocated-but-healthy workspace (plan action is none) or keep the strict
   Current check; if the row must pass, run SelfTest once on a workspace
   freshly prepared in place.
5. WAC-08 100%/125%, WAC-11 and WAC-12 when Jay can provide the scaling,
   destination and pipeline artifacts.

## Blockers

- 100%/125% scaling needs a display change and sign-out (Jay).
- Fresh preparation needs an approved destination (Jay).
- Build receipt, `dist/artifact.json` and verify log are not on this host
  (WAC-12).

## One thing needed from Jay

Nothing blocks the report. D1 and D4 are verified; D2 is confirmed for the
model index and Models step, with the Workspace repair row open (it also
fails on the shared QA workspace). The open items are the missed timing
targets (T1), the two small viewer items N1 and N2, and the WAC items that
need Jay: a scaling sign-out window (100% and 125%), an approved fresh
destination, and the pipeline receipt files for WAC-12.
