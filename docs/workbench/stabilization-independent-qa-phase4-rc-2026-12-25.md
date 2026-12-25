# Independent RC validation, head 46e4381 (Agent 4, 2026-12-25)

Candidate: `release/v1.0-integration` head `46e43819acef8e6a5e2c0168d7d5281fc1f9e0e3`
(46e4381) on `gitlab-dqix` and `origin`. The head merges four viewer fixes
(Q4-2H-02 150% clipping, Q4-3P-01 stale headings, Q4-3P-02 Reset layout
Details, Q4-3P-03 Data > Gameplay freeze) on top of `869db79`.

Exe validated: `C:/ci/artifacts/DQIXAssetExplorer-46e43819acef.exe`,
301,151,062 bytes, SHA-256
`7618159dd89e477492b4b98dffd6cb1ffaa43a0158f442f0da9d1be7a7ce1cf5`,
ProductVersion `0.8.0+46e43819acef.46e43819acef8e6a5e2c0168d7d5281fc1f9e0e3`.
`-Version` prints the same path, hash and version, also when a copy of the exe
runs alone in an empty folder (no side file is written). The package:portable
job 19308606310 on the release pipeline succeeded (runner log, 252.4 s) and
wrote this exe at 04:55.

Host: Windows, 1920x1080 display at 150% (DPI 144), Jay's screen (approved
until 13:00). QA workspace:
`C:/Users/johnn/AppData/Local/Temp/q4-wac2-ws/ws/a5bbe96f69256d97`
(build `b-251d452f2153`). Evidence: `J:/q4-rc-2026-12-25/` and the text files
under `docs/workbench/evidence/phase4-rc-2026-12-25/`.

## Host state (important for every timing)

The shared host was **not idle** during most of this session. Gate suites
(`./scripts/Test-Dqix*.ps1`), a GUI suite
(`./scripts/Test-DqixModelViewerControls.ps1`), Agent 2's coverage proof
(`tests/coverage/Invoke-DqixRemainingFamiliesProof.ps1`) and pipeline polling
ran at the same time. The runner's gate test also ran during the headless
batch. All GUI timings are therefore **upper bounds on a busy host**, not
target verdicts. No clean idle window was available in this turn.

## Completed

- Read the diff and confirmed the four fixes exist at 46e4381 (done in the
  previous turn; not repeated).
- ROM-free gate on 46e4381 in the QA worktree: **PASS**, exit 0, 151 suites,
  15 skip reports from 12 suites (`gate-46e4381.log`,
  `gate-46e4381-summary.txt`). The earlier afc7e8b gate failed at
  `Test-DqixHelperDrift.ps1`; 46e4381 fixed it.
- Suite registry: 286 tests (151 gate, 135 non-gate).
- Recorded exe identity (size, SHA-256, version, alone-copy run).
- GUI checks on Jay's screen at 150%: section headings, Reset layout, layout at
  1350x850 and 980x650, Animations, Data > Gameplay after Animations, Player
  Preview first load, rig / clip / sword switch, All Files paging, search,
  extraction of four on-demand inventory members.
- Headless RC batch on this exe: `-Version`, alone copy, `-ShellProbe` at real
  150%, `-SelfTest`, `-PerformanceProbe` warm and cold, `-GameplayProbe` twice,
  `-MovieProbe` twice, `-FamilyProbe cell` twice, `-FamilyProbe audio` twice,
  third-party decode and parse checks.
- glTF exports opened in a separate third-party editor (Blender 5.0.1 through
  `bpy`, Cycles CPU render): a model from the inventory, a map scene, and a
  model from chara_pd.gp2 with its clip.
- Text evidence copied and this report committed on `work/q4-stabilization-qa`.

## Verified

### Four fixed defects at 150% (DPI 144), 1350x850 and 980x650

| Defect | Result | Evidence |
| --- | --- | --- |
| Q4-2H-02 clipping at 150% | **PASS** | `-ShellProbe` at real 150%: "Problems: no clipping found" at both 1350x850 and 980x650 (`shellprobe-150.out.txt`, probe-1350x850.png, probe-980x650.png). GUI: status text 26 px high inside a 33 px StatusArea at 1350x850; nav bar children all inside the window at both sizes; "Open children" and "Open in viewer" wrap and stay visible at 980x650 (`WAC-08-150-1350x850.png`, `WAC-08-150-980x650.png`, `wac-08.log`). |
| Q4-3P-01 stale headings | **PASS** | Headings change with each section: Packages "Packages - one .gp2 as a unit", Research "Research - notes, citations and code references", Game fonts "Game fonts - prepared fi/fd bank pair", Text "Text - strings with encoding evidence", All Files "All Files - searchable catalog and export" (`RC-heading-*.png`, `rc-fixes-results.tsv`, `rc-fixes2-results.tsv`, `rc-fixes3-results.tsv`). |
| Q4-3P-02 Reset layout Details | **PASS** | Before: Grid layout=On, Dark theme=On, Details=On, Details pane shown. After View > Reset layout: Grid layout=Off, Dark theme=Off, Details=Off, Details pane gone; status "Layout reset: window, panes, navigation and display are back to the default." (`RC-reset-before.png`, `RC-reset-after.png`, `rc-reset-results.tsv`). Note: the after screenshot was captured 1.5 s after reset and shows an earlier page repaint; recapture on an idle host. |
| Q4-3P-03 Data > Gameplay freeze | **FAIL** | See Defect D1. From 3D > Animations the window stays responsive for about 76 s after the Data > Gameplay click, then stops responding; after 150 s the grid has not loaded and the client area is black. |

### Gameplay viewer load from Data > Gameplay

- Animations opens from 3D > Animations (menu 11.2 s on the busy host), stays
  responsive (0 non-responding samples), list holds 16,551 clips and the clip
  preview is drawn (`RC-gameplay-animations-complete.png`).
- Then Data > Gameplay > Open Gameplay: **FAIL** (D1). Time to interactive was
  not reached: no "Gameplay rows:" text in 150 s, window not responding from
  about t=76 s. Killed after more than 4 minutes.
- Headless `-GameplayProbe` (no Animations page open) **PASS** twice: 19.6 s and
  23.4 s; 110 tables, 6,451 rows, 0 unknown meanings, 0 refused tables; grid
  400 of 6,451 rows; CSV reads back identical; JSON rebuilt from CSV is
  byte-identical (`gameplayprobe-1.out.txt`, `gameplayprobe-2.out.txt`).

### Player Preview first load (VIEWER_USER_DATA/player-preview moved aside)

No manual inventory index was loaded. The app built its own cache on first open
(46 new files under `VIEWER_USER_DATA/player-preview`, removed again by the
backup restore). `chara_pd` opened first with sword In hand and clip
`[proved] md0201m (stand) 8f/21t chara_pd.gp2!md0201m.nsbca`
(`WAC-Preview-rc-open-default.png`).

| Step | Measured | Result |
| --- | --- | --- |
| Open Player Preview to first idle frame (run 1, heavily loaded) | menu 11.2 s + ready 28.6 s = 39.8 s | ready, chara_pd |
| Open Player Preview to first idle frame (run 2) | menu 7.4 s + ready 14.7 s = 22.1 s | ready, chara_pd |
| Rig switch chara_pd to chara_pc | published 321 ms (408 ms on the second attempt) | PASS, under 500 ms |
| Sword In hand to On back on chara_pc | 854 ms | PASS, under 1 s |
| Clip change on chara_pd: md0201m to md0200m | published 100 ms | PASS (`WAC-Preview-rc2-clip-change-pd.png`) |
| Clip change on chara_pc to chara_pd clip `d_hane` | refused at once | by design: "Clip "d_hane" belongs to chara_pd ... never apply it to the chara_pc rig: the bone order differs from index 4" (`WAC-Preview-rc-clip-change.png`) |
| Close | clean, 0 processes left | PASS |

`rc-preview-rc-native-results.tsv`, `rc-preview-rc2-native-results.tsv`.

### Export consistency and third-party editors

- Same asset twice, byte comparison:
  - MP4 movie export (`to_be_conteinued_A.mods`): 289,084 B, 256x192 at 15 fps;
    two runs 2/2 files identical; ffmpeg decodes both (exit 0).
  - Cell family (obj_def.NCER): 2 cell banks proved, 1 refused, 6 PNG frames;
    two runs 16/16 files identical; ImageMagick identifies all PNGs.
  - Audio family: sample-1-1.wav 82,396 B (0.934 s) and sequence-1.wav
    70,509,440 B; two runs 2/2 files identical; ffmpeg decodes all WAVs.
  - Gameplay export: 4 files per run; CSV, JSON and schema identical; only
    `basket.json` differs (Destination path and CreatedUtc time).
  - Model glTF through PerformanceProbe: 3 files (T00GDS01.gltf, .bin, images)
    and `export_verify` PASS.
- Third-party parse: .NET JSON parse of gameplay.json (2,598,882 B) and cell
  animation JSON; CSV 6,451 rows x 10 columns (`thirdparty-46e4381.tsv`).
- glTF in Blender (separate third-party editor):
  - **Model T00GDS01.gltf**, exported by the app from the inventory member
    `T00GDS01.nsbmd` (def_icon.pac, SHA-256 `1e551c62...`): 3 meshes, 90
    triangles, 1 bone, 2 materials, 2 images (T00GDS01.png 34x34, T00GDS03.png
    34x18, both packed), base colour linked to an image texture, UVs inside
    0..1. Render: a red and gold treasure chest with the texture mapped to its
    faces. **Textures and UVs correct** (`T00GDS01-blender.png`,
    `T00GDS01-blender.json`).
  - **Map B01M05.gltf** (`-MapScene B01M05`): scene nodes 12, meshes 4,
    materials 16, images 16, 16 model parts, 12,114 vertices, 636 triangles,
    0 missing components. Blender: 4 meshes, 16 images, 16 materials; terrain
    UVs tile (0..12, 0..21), prop UVs inside 0..1. Render: a green island with
    a lake and paths, all textures placed correctly. **Textures and UVs
    correct** (`B01M05-blender.png`, `B01M05-blender.json`, `map-B01M05.out.txt`).
  - **Model and animation from chara_pd.gp2** (extracted members
    `d_h050a.nsbmd`, `d_h050a.nsbtx`, `d_hane.nsbmd`, `d_hane.nsbca`):
    exit 0 for both. **Model d_h050a** (`-Gltf d_h050a.nsbmd`, no texture
    argument): 2 nodes, 1 mesh, 1 skin, 1 joint, 164 vertices, 102 triangles,
    0 images, 1 material without texture. Blender: 2 meshes, 182 triangles,
    1 bone, 1 UV layer, **no images**; render is a white untextured hair
    piece. The UV layer exists, but the model is exported **untextured** (D4).
    **Animation d_hane** (`-Gltf d_hane.nsbmd -Clip d_hane.nsbca`): 10 nodes,
    2 meshes, 8 joints, 40 vertices, 22 triangles, 1 animation `d_hane` with
    11 channels, 2 images (`images/d_b007_01.png`, `images/d_b007_02.png`),
    2 materials both with a base colour texture. Blender: 3 meshes, 102
    triangles, 8 bones, 2 packed images, 2 materials, 1 action, 3 UV layers;
    render shows the two striped ear/wing pieces and the ring with the texture
    mapped correctly. **Textures, UVs and the action are right**
    (`d_hane-blender.png`, `d_hane-blender.json`, `gltf-anim.out.txt`,
    `gltf-model.out.txt`).

### Extraction of on-demand inventory members (All Files)

On the RC exe, All Files > Export > "Extract selected..." wrote the exact
member bytes for four on-demand members of `data/data/pack_lv5/chara_pd.gp2`:

| Member | Bytes | SHA-256 |
| --- | --- | --- |
| d_h050a.nsbmd | 2,900 | 4c32bcfd64c4bff3c36aaa984f18e2e64b7a52a95032a01fe6069eaab2a3ea6d |
| d_h050a.nsbtx | 2,244 | cb40d6cc0137c2a3918067d2812f1a4e9222e7efb321eef5b988fef3e3b4d680 |
| d_hane.nsbmd | 5,800 | e1eb61d2dac5a7aac71b581bc09fb42016c5b28439c67fd7849ab718bb923b64 |
| d_hane.nsbca | 896 | 140d621caeee89224e55b720e5fda2f7626d58cd4a66202a25e1ce848e2a1d50 |

Status line: "All Files: Extraction: wrote 1 file(s) to ..."
(`rc-extract4-results.tsv`). The nav bar button `ExtractSelectedFiles` was not
found by UIA in two runs; the Export menu item works.

### Built-in self-test

**FAIL** after 222.9 s: `Result: FAIL - Waited 120000 ms for the model index to
finish, and it did not arrive.` Seven screenshots written (01-library,
02-texture, 02b-texture-zoom2x, 02c-cell-view, 03-maps, 04-audio,
05-all-files); no skipped steps listed. Same failure as the previous exe
(bcf814361045) on this host. See Defect D2.

### Skipped gate suites and reasons (12 suites, 15 skip reports)

| Suite | Reason |
| --- | --- |
| Test-DqixPreviewBackground | font mask bank absent |
| Test-DqixSymbolNativeAudit | no ROM; 3 tamper cases |
| Test-DqixOptionalFonts | FONT_MASK_LIBRARY absent (2 skipped) |
| Test-DqixFontSealedExport | no ROM-prepared font data |
| Test-DqixMapGeometryContract | no map assets or converter (2) |
| Test-DqixGpcVerifier | ev99_liner.gp1 absent |
| Test-DqixObg | proof CSV absent |
| Test-DqixOverlayEvidence | y9.bin absent |
| Test-DqixPlayerPreviewRealSample | sample bundle absent; no DQIX_PLAYER_PREVIEW_WORKSPACE (2) |
| Test-DqixPlayerPreviewWorkspaceInventory | equipment index absent |
| Test-DqixTextureCoverage | ev999993200.nsbmd missing |
| Test-DqixTextureEvidence | arrow0.spr absent |

## WAC results

| ID | Check | Result | Measurement / reason |
| --- | --- | --- | --- |
| WAC-01 | Latest integrated executable | **PARTIAL** | Exe identity, `-Version` (path, SHA-256, version) and alone-copy run verified. Build receipt to compare against is missing on this host (WAC-12). |
| WAC-02 | All Files navigation and selection | **PARTIAL** | 104,031 entries, 209 pages; next page -> "Page 2 of 209" in 2,865 ms, first page 2,927 ms; search "slime" -> 4 rows, first row 2,482 ms (3,820 ms with status update); Reset filters used; open in viewer and extraction by name work. Filters, 24-field details and dead-end sweep not re-run on this head. |
| WAC-03 | Generic inspection and raw export | NOT RUN this round | Repeat/refusal raw export not re-run on 46e4381. The extraction above shows exact member bytes are written. |
| WAC-04 | Representative resources, 27 families | **PARTIAL** | Headless family proofs: cell (2 banks, 6 PNG frames), audio (2 WAV), movie (MP4), model glTF, map scene, animation clip export, gameplay data. Full 27-family GUI walk not re-run. |
| WAC-05 | Unsupported resources, named refusals | NOT RUN this round | Not re-run on 46e4381. |
| WAC-06 | Nested container navigation | NOT RUN this round | Not re-run on 46e4381. |
| WAC-07 | Batch export, destination behavior | NOT RUN this round | Chosen-folder extract of four members verified; repeat/guard/Rom-folder cases not re-run. |
| WAC-08 | Layout at 100%, 125%, 150% | **PARTIAL** | 150%: PASS (ShellProbe "no clipping found" at both sizes; GUI screenshots at 1350x850 and 980x650). 100% and 125%: **NOT RUN** - needs Jay to change display scaling and sign out. |
| WAC-09 | Resize, navigation controls, Preview | **FAIL** | Headings, Reset layout, Player Preview first load, rig/clip/sword switch PASS. Data > Gameplay from Animations hangs (D1). Full menu walk, Cancel, close during work not re-run. |
| WAC-10 | Large inventories responsive | **FAIL** | Inventory 3.4 to 5.7 s, paging 2.9 s, search 2.5 to 3.8 s on the busy host. Data > Gameplay freeze unexplained (D1). |
| WAC-11 | Fresh portable preparation | **NOT RUN** | Needs an approved isolated destination from Jay (~100 min). |
| WAC-12 | Receipt, packaging, verify artifacts | **NOT RUN** | No build receipt, `dist/artifact.json` or verify-stage log for this candidate on this host. Pipeline fact only from the runner log: job 19308606310 `package:portable` succeeded (252.4 s); `C:/ci/builds/fRxsGaO6U` holds no receipt. No verify job ran for this pipeline on this runner. |

## Measurements

Targets from the directive, measured on a **busy shared host**.

| Target | Measured | Target | Verdict on this host |
| --- | --- | --- | --- |
| Warm startup, window shown | 36, 48, 57, 60, 68, 89, 99, 140 s across launches (first launch of the exe 155 s) | under 10 s | not met |
| Inventory load | 3,460 ms warm probe; 4,396 ms ShellProbe; 5,170 ms cold probe; 3,430 to 5,744 ms in GUI status line | under 3 s | close, not met |
| Workspace open (headless) | 29,361 ms warm; 21,889 ms cold (catalog build 27,851 ms extra) | - | - |
| All Files first page | 4,476 ms warm; 5,602 ms cold | - | - |
| Search | 143 ms headless (8,827 matches); 193 ms cold probe; 2,482 to 3,820 ms GUI | under 500 ms | headless PASS, GUI not met |
| Pagination | 10 ms headless; 12 ms cold probe; 2,865 / 2,927 ms GUI (page label) | under 500 ms | headless PASS, GUI not met |
| Gameplay viewer (headless probe) | 19.6 s and 23.4 s whole probe incl. export | under 5 s | - |
| Gameplay viewer from Data > Gameplay (GUI) | not reached; freeze after ~76 s (D1) | under 5 s | FAIL |
| Character preview first open | 39.8 s (run 1) and 22.1 s (run 2), menu + build + first frame | under 5 s | not met on busy host |
| Rig switch | 321 ms (408 ms second) | under 500 ms | PASS |
| Clip switch | 100 ms | - | PASS |
| Equipment (sword In hand/On back) switch | 854 ms | under 1 s | PASS |
| Close | 820 ms? no - measured clean closes: 994 ms, 1,291 ms, 1,392 ms, 2,222 ms, 5,816 ms, 8,208 ms | under 2 s | mixed, mostly PASS |

Headless probes ran with gate tests active on the host, so even those numbers
are upper bounds. The clearest figures for a quiet host will come from a rerun
when no other test runs.

## Defects

**D1 - Data > Gameplay after the Animations page does not load and the window
stops responding (Q4-3P-03 still reproduces on a busy host; WAC-09 / WAC-10
FAIL).**

Steps: start the exe with the QA workspace; wait for "All Files: loaded
104,031 entries"; 3D > Animations > Open Animations; wait for the clip list
(16,551 items) and preview; Data > Gameplay > Open Gameplay.

Timings (run `rc-gameplay2`, host busy with about 10 other test processes):
- Animations: menu 11.2 s; window responsive throughout; list complete.
- Gameplay menu action began 05:30:03 and returned at 05:30:54 (51.3 s).
- t=0 to 76 s after the click: responsive (11 samples, CPU 219 to 244 s).
- Harness UIA read blocked for 68 s (t=75,981 to 144,440 ms).
- t=144,440 to 149,781 ms: not responding; poll ended at 150,092 ms with no
  "Gameplay rows:" text, tab not switched, `RC-gameplay-grid.png` shows a black
  client area with only the title bar.
- Left alone until 06:35:23 (over 4 minutes after the click): still Not
  Responding, CPU 438 s. Killed.
- First attempt (`rc-gameplay`, host busier): UI Automation threw "Could not
  open the process token" 96 s after the click; the close call did not complete
  within 20 s and the process was killed.

Not reproduced headless: `-GameplayProbe` twice in 20 to 23 s with the full
grid (400 of 6,451 rows). So the hang needs the Animations page open first (or
the GUI path). Host load may make it worse; the freeze is still real on this
run.

**D2 - Built-in self-test does not reach completion on this host.**

`-SelfTest` ends at the model index step after 222.9 s with `Result: FAIL -
Waited 120000 ms for the model index to finish, and it did not arrive.`, after
7 screenshots. Same failure on the previous exe. The model index is slow on
the busy host (Models page tests by other agents also ran); the self-test uses
a fixed 120 s wait.

**D4 - CLI `-Gltf` on an extracted model member does not pair the sibling
`.nsbtx`.** `d_h050a.nsbmd` exported with 0 images and an untextured material,
although `d_h050a.nsbtx` (same base name) sits in the folder. The inventory
route (T00GDS01) and the map route export textures. This limits the CLI
`-Gltf <nsbmd>` path; a GUI model export of the same member was not re-run on
this head.

**D3 - Timing targets are not met on the loaded host.** Startup to window
(36 to 140 s), inventory (3.4 to 5.7 s), GUI search (2.5 to 3.8 s) and GUI
paging (2.9 s) exceed targets on this host. No quiet-host numbers exist yet;
do not read these as product regressions until rerun on an idle host.

## Remaining (not run, with reason)

- WAC-08 at 100% and 125%: needs a display change and sign-out from Jay.
- WAC-11 fresh ROM preparation (~100 min): needs an approved isolated
  destination from Jay.
- WAC-12 receipt / `dist/artifact.json` / verify-stage log: not on this host;
  could not be fetched from the pipeline (no GitLab API access here).
  `C:/ci` holds only artifacts, builds and toolcache; the runner working copy
  has no receipt.
- WAC-03, WAC-05, WAC-06, WAC-07 and the full 27-family walk: not re-run on
  46e4381 in this turn.
- GUI model export of a textured inventory member (e.g. d_h050a with its
  NSBTX): only the CLI `-Gltf` model path was run.
- Clean Reset layout after-screenshot on an idle host.
- Quiet-host repeat of startup, inventory, search, pagination, close and the
  Gameplay GUI load and self-test.

## Integration

- No product code changed. Report and text evidence committed on
  `work/q4-stabilization-qa` (worktree
  `C:/Users/johnn/Desktop/dqix-wt/q4-stabilization-qa`), pushed to `origin`.
  Text only; no screenshots, ROM assets or exported data are committed.
- The main worktree (`C:/Users/johnn/Desktop/dqix modding`) and Master's
  worktrees were not touched. QA workspace was restored to its prior state
  after the preview runs (`VIEWER_USER_DATA` identical, preview cache removed).
- No DQIX process is left running.

## Next action

1. Repeat the Data > Gameplay after Animations step on an **idle** host
   (quality of the freeze verdict and timings).
2. Repeat `-SelfTest` on an idle host; if the model index still exceeds 120 s,
   it is a self-test timeout defect.
3. Repeat the GUI timings on an idle host against the directive targets.
4. Recapture the Reset layout after-screenshot.
5. WAC-08 100%/125%, WAC-11 and WAC-12 when Jay can provide the scaling,
   destination and pipeline artifacts.

## Blockers

- Host was busy for the whole session (other agents' gate, GUI and coverage
  runs); timings are upper bounds.
- 100%/125% scaling needs a display change and sign-out.
- Fresh preparation needs an approved destination.
- Build receipt, `dist/artifact.json` and verify log are not on this host.

## One thing needed from Jay

An idle host for about 30 minutes (no gate, coverage or GUI tests from other
agents), so the timings and the Gameplay load / self-test can be measured
fairly. The scaling change and the fresh destination can follow after that.
