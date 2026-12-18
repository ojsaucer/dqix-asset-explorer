# Windows GUI defect register: integration exe 9e7e095 (V1.0, Agent 4, 2026-12-18)

Scope: real Windows GUI run of the integration exe from canonical `9e7e095`
(`DQIXAssetExplorer.exe`, 300,217,174 bytes, SHA-256
`3c29b9bcebd6bd120802f38592a1308af9461bab9af48190a54d1119cecf7f89`,
version `0.8.0+9e7e0957d728`).
Exe copy: `C:\Users\johnn\Desktop\v1-acceptance\v10-gui-a4-2026-12-18\app\DQIXAssetExplorer.exe`.
Fresh workspace: `C:\Users\johnn\Desktop\v1-acceptance\v10-fresh-9e7e095-2026-12-18\workspace\a5bbe96f69256d97`
(build `b-251d452f2153`, 104,031 entries, 27 categories).
Evidence root: `C:\Users\johnn\Desktop\v1-acceptance\v10-gui-a4-2026-12-18\`
(`evidence\`, `screenshots\`, `exports\`, `scripts\`).

This register replaces the e6aa2bb retest list. The earlier e6aa2bb register is
in `v1-0-gui-defect-register-2026-12-18-agent4.md`. No exe was built for this
task. Method: PowerShell 5.1 UI Automation plus Win32 messages (no physical
mouse or keyboard). The host was at 100% CPU load for the later runs of this
session, so absolute times in those runs are upper bounds (see the report).

Severity: Critical = blocks a required v1 workflow; High = breaks a main
workflow with a workaround or blocks a large part of the catalog; Medium =
wrong or missing behavior with a workaround; Low = cosmetic or limited.

## Fix status on branch work/agent4-gui-fixes (from 8859a5e)

D-01, D-03 and D-04 were fixed on branch `work/agent4-gui-fixes`, created from
canonical `8859a5e4a67528529e542826899d4a671d9e8714`. The fixes were proved on a
fresh non-packaged build (`DQIXAssetExplorer.exe`,
`src\DqixDesktop\bin\Release\net10.0-windows\win-x64\`,
`0.8.0+local-fixes.8859a5e4a67528529e542826899d4a671d9e8714`, built with
`-p:SourceCommit=local-fixes`). No packaged exe was built. No Agent 1
(`DqixModel*`) or Agent 3 texture-viewer file was changed. Fix evidence root:
`C:\Users\johnn\Desktop\v1-acceptance\v10-gui-a4-fixes-2026-12-18\`
(`evidence\`, `exports\`, `scripts\`); the shell probe was driven by PowerShell
5.1 UI Automation and Win32 messages against the real window.

| ID | Severity | Status on fix build | Cause | Fix | Evidence |
| --- | --- | --- | --- | --- | --- |
| D-01 | Critical | FIXED - verified | `DqixAllFilesStore.MaterializeRow` checked `insideWorkspace` against the data workspace the GUI passes (the prepared build folder `<root>\b-251d452f2153`), but the viewer stages under the runtime root `<root>\Staging\members\<guid>`. `insideWorkspace` was false, so the store called `session.Extract` and the protected-location rule refused the stage file. | `src/DqixDesktop/Shell/AllFilesPage.cs`: new `StageWorkspace(directory)` finds the protected root that owns `<root>\Staging\members\<guid>` through `DqixExportRules.ProtectedRoots()`. `MaterializeRow` uses `stageRoot ?? workspace` and sends only that exact stage folder through `ExtractStaged`; a non-stage folder inside any workspace and a stage folder with a non-guid name are still refused. `session.Extract` still refuses. | Fresh-build GUI (`evidence\gui-fixverify-results.tsv`): `D01-TEXT` PASS (Strings tab, `triggerD06.bin`), `D01-MODELS` PASS (3D models tab, `F07M5200.nsbmd`), `D01-AUDIO` PASS (Audio tab, `bgm.sdat`), `D01-PKGMEMBER` PASS (Packages tab opened `bg_cm_ec.pac`: 9 members, 21,472 bytes decoded, no refusal). Collision route (`evidence\gui-d01collision-results.tsv`): `D01-COLLISION` PASS, `C01A20D2.col2` opened the Maps collision view (`Collision C01M20 / C01A20D2.col2: ... 2 triangle(s), 2 cell(s)`, `Maps: 3D C01M20 collision C01A20D2.col2 selected.`), no refusal, `C-CLOSE PASS clean=True killed=0 left=0`. Regression test `tests\v1-01\Test-DqixStagedMemberAccess.ps1` PASS, 33 checks (`evidence\test-staged-member-access.log`), including build folder as workspace, runtime stage open/read, refused build folder itself and refused non-guid stage. |
| D-03 | Medium | FIXED - clean closes verified; active-worker cancel not re-hit | Close preflight called `DqixModelBrowser.BeginCloseDrain()`, which pauses scheduling and drains the thumbnail stores, but does not cancel the model index/preview worker (`DqixModelPreview.cs` counts it in `ActiveWorkers`, not in a thumbnail store). On `9e7e095` and in the fix-branch repro the close waited the 5 s timer for that worker and finished at `close.complete t=4648` and `t=5023` (one tick below the limit that abandons the close with `Shutdown incomplete...`). | `src/DqixDesktop/DqixTextureViewer.cs` (and the root provenance copy): `PrepareThumbnailClose` now calls the public `ModelBrowser.CancelPending()` after `BeginCloseDrain()` and records `modelCancelledForClose`; `ResumeThumbnailClose` restarts model discovery only when the close is refused (research lease) or times out and the Models section is active. No `DqixModel*` file was edited. | Pre-fix repro traces (`evidence\closetrace-closerepro-models500.log`, `closetrace-closerepro-models3000.log`): `modelWorkers=1` stayed active for 4.6-5.0 s, `close.complete t=4648` / `t=5023`. Post-fix traces (fresh build): `formClose` to `Dispose` was 0.505 s (`closerepro-fix-models500`), 0.295 s (`closerepro-fix-models3000`), 0.318 s (`closerepro-fix-cold3000` with model cache removed), 0.838 s (`closerepro-fix-loaded500` with 4 CPU load processes) and the full 8-minute `fixverify` session closed with `V-CLOSE PASS clean=True killed=0 left=0` and no second WM_CLOSE. In all post-fix repro runs `close.prepare` already read `modelWorkers=0` (index finished before the queued WM_CLOSE was handled), so the active-worker path was not re-hit after the fix. No ROM-free repo test covers the close path (it needs the live form and worker); the GUI repro scripts in `evidence` parent `scripts\` are the regression harness. |
| D-04 | Medium | FIXED - verified | The app copy of `DqixPixelCanvas` (`src/DqixDesktop/DqixTextureViewer.cs`) overrode `WndProc` for `WM_GETOBJECT` and returned a custom raw UIA provider (`UiaRootObjectId = -25`, `DqixCanvasUiaProvider`, `IDqixRawElementProvider`). That replaced the canvas window's accessibility node and stopped the UIA tree after the canvas, so every control added after it was missing from UI Automation: sprite tools and export buttons, shared actions, game font tools. The Packages buttons were actually reachable on `9e7e095` (`evidence\gui-probe-d04-results.tsv` X2 all PASS); the register's old `files=0` for Packages was a harness read-before-write timing error, not a UIA defect. | Removed the `WndProc` override, the raw provider and `DqixCanvasUiaProvider`; `DqixPixelCanvas.CreateAccessibilityInstance()` returns `DqixCanvasAccessibleObject : Control.ControlAccessibleObject` (Name = `AccessibleName` or `Name`, Role Pane, screen client bounds). No Agent 3 texture-viewer logic changed. | Old-exe dumps (`evidence\tree-tree-sprite-uia.txt` 705 elements, `tree-tree-gamefont-uia.txt` 49) end at the canvas. Fresh-build dumps: Sprite 762 elements, includes `ExportCurrentSpritePng`, `ExportAnimatedGif`, `ExportPreview`; Game fonts 81 elements, includes `ExportGameFontOriginal`, `ExportGameFontSheet`, `GameFontBank`, `GameFontText`, `GameFontStatus`. Fresh-build GUI (`gui-fixverify-results.tsv`): Sprite buttons 3/3 PASS, Game fonts 2/2 PASS, Packages 3/3 PASS; UIA-invoked exports wrote identical bytes to the earlier Win32 proof (`exports\fixverify-2026-12-18\sprite-png\...\current.png` 303 bytes SHA-256 `d02279de...`, `sprite-preview\...\preview.png` + `preview-export.json` + `verification.json`, `gamefont-original\...\fi_me.bin` 3,473 bytes SHA-256 `d4801e97...`, `fd_me.bin` SHA-256 `96ace349...`, `font.json` 25,759 bytes SHA-256 `8f4b5ee1...`). Batch Cancel: `AllFilesCancelExtract` was found in the UIA tree under `AllFilesNavBar` while extraction ran (`D04-CANCEL-UIA PASS uiaNav=True navMs=13157 cancelGoneAfter=True`), but the 500-file extraction finished before the UIA click landed, so functional cancel still rests on the earlier Win32 handle proof (`Run-Cancel2.ps1`). Regression test `tests\v1-01\Test-DqixCanvasAccessibility.ps1` PASS, 7 checks (`evidence\test-canvas-accessibility.log`). |

Note on D-04 export timing: the `D04-*-EXPORT` rows in `gui-fixverify-results.tsv`
record `files=0` because the harness counted the folder 1 s after the folder dialog
closed. The files listed above appeared in the same folders after the run; the
export handlers ran through the UIA-invoked buttons.

After the commit, the branch was rebased onto the latest `gitlab-dqix`
`release/v1.0-integration` (`133543813b7135bd026fa54d2ee9c7cc3e3e5858`, which
merged Agent 3's texture-viewer changes). The rebase was clean. On the rebased
tree the desktop project builds again (0 errors) and `Test-DqixStagedMemberAccess.ps1`
(33 checks), `Test-DqixCanvasAccessibility.ps1` (7 checks) and
`Test-DqixTestRegistry.ps1` (3,059 checks, 269 scripts) PASS
(`evidence\test-*-postrebase.log`). The GUI window evidence above was captured on
the pre-rebase build from `8859a5e` with the same fix code.

## Defect status on exe 9e7e095

| ID | Severity | Status on 9e7e095 | Area | Summary |
| --- | --- | --- | --- | --- |
| D-01 | Critical | OPEN - fix in history does not cover the GUI route | All Files open/export staging | Staged members under `<workspace>\Staging\members\<guid>\` are still refused as a protected location for Text, Models, Audio, collision and Packages member open. `fd9f90d` is an ancestor of `9e7e095`, and its regression test passes (`tests\v1-01\Test-DqixStagedMemberAccess.ps1`), but the real window still emits the session export refusal. |
| D-02 | High | FIXED - verified | All Files return from Game fonts | After opening `fi_me.bin` from All Files, the All Files section returns with its list, search box and status. |
| D-03 | Medium | OPEN | Shutdown | `WM_CLOSE` is not clean after a long mixed session (20 s and 15 s waits, process killed). Short and focused sessions close cleanly. |
| D-04 | Medium | OPEN | UIA accessibility | Sprites, Game fonts, Packages export buttons and the batch Cancel button are still absent from the UIA tree; Win32 clicks work. |
| D-05 | Low | NOT REPRODUCED | Section switching | All sections switch and stay responsive with Win32 `BM_CLICK` and with UIA `InvokePattern`. |

## D-01 detail (Critical, still open on 9e7e095)

Exact text (fresh workspace, Text row `triggerD06.bin`):

`All Files: Open failed: Export refused: the resource export file name "C:\Users\johnn\Desktop\v1-acceptance\v10-fresh-9e7e095-2026-12-18\workspace\a5bbe96f69256d97\Staging\members\940df49175cb46098c2c515dcda0aa32\triggerD06.bin" is inside a protected location "C:\Users\johnn\Desktop\v1-acceptance\v10-fresh-9e7e095-2026-12-18\workspace\a5bbe96f69256d97". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.`

This wording is `DqixExportRules.RequireNewFile(..., "resource export file name")`
called from `DqixResourceSession.Extract`, not the `ExtractStaged` rule added by
`fd9f90d`.

| Row | Resource | Category | Route | Result | Evidence |
| --- | --- | --- | --- | --- | --- |
| Text | `triggerD06.bin` | text | All Files > Open in viewer | FAIL, same text, `openMs=969` | `evidence\gui-main-results.tsv` S4-D01-Text |
| Models | `F07M5200.nsbmd` | model | All Files > Open in viewer | FAIL, same text, `openMs=1784` | S4-D03-Models |
| Audio | `bgm.sdat` | audio | All Files > Open in viewer | FAIL, same text, `openMs=1430` | S4-D20-Audio |
| Collision | `C01A20D2.col2` | collision | All Files > Open in viewer | FAIL: `All Files: Maps: collision C01A20D2.col2 refused: Export refused: ... is inside a protected location ...`, `openMs=1649` | S5-F29-collision-COL2 |
| Package member | `bg_cm_ec.pac` (in `bg_cm_ec.gp2`) | package | Packages tab > Open member | FAIL: `Packages: bg_cm_ec.pac could not be read: Export refused: ... Staging\members\e26ee30834984fdfb5f4ec55aecf78b5\bg_cm_ec.pac is inside a protected location ...` | S6-PACKAGE-TAB |

The same rows also failed through the viewer script: `evidence\gui-viewers-results.tsv`
V1-MODEL-OPEN and V3-AUDIO-OPEN.

Code facts: `AllFilesPage.cs` has the `fd9f90d` fix (`DqixAllFilesStore.MaterializeRow`
passes the stage folder to `DqixResourceSession.ExtractStaged` when the target is
inside the workspace). The real window still reaches `DqixResourceSession.Extract`
with the stage path, so the workspace comparison in the open route does not
take the staged branch. The owning agent should trace `workspace` passed to
`AllFilesPage.MaterializeRow` from the viewer's `OpenMember(row)` fallback
(and the package panel member-open path) in a real build.

Impact on this exe: all five routes above remain blocked. The Models and Audio
sections still work from the left navigation (`Run-Viewers2.ps1`: `W1-MODELS-OPEN`
PASS, model `eb0000.nsbmd` previewed and exported to glTF; `W2-AUDIO-OPEN` PASS,
`bgm.sdat` parts listed, stream playback started).

## D-02 detail (High, fixed and verified)

- `Run-Small.ps1` T2-GAMEFONTS-BACK PASS: after `fi_me.bin` opened the Game fonts
  page (49 UIA descendants), `SectionAllFiles` returned All Files
  (120 descendants, `AllFilesSearch` present and on-screen).
- `Run-Exports2.ps1` X4-RETURN-ALLFILES PASS: after the Sprite page
  (`al_qu.spr`), All Files search was present again.
- Minor observation O-07: after the return, the shared status line still shows
  the previous Game fonts message (`All Files: Game fonts: fi_me.bin shows bank
  me.`). The list, filters and page label are correct.

## D-03 detail (Medium, open)

| Run | Session content | Wait | Result |
| --- | --- | --- | --- |
| `Run-Main.ps1` | 22 destinations, 8 family rows, 3 unsupported rows, nested packages, filters, paging, resize | 20 s | `S9-CLOSE-MAIN FAIL clean=False killed=1 left=1` |
| `Run-NavProbe.ps1` | all 16 navigation sections visited once | 15 s | `N-CLOSE FAIL clean=False killed=1 left=0` |
| `Run-Small.ps1` | search, unknowns-only, Game fonts round trip | 20 s | `T-CLOSE PASS clean=True killed=0 left=0` |
| `Run-Extract.ps1`, `Run-Exports2.ps1`, `Run-Cancel2.ps1`, `Run-Startup.ps1`, `Run-Viewers.ps1` (killed by harness) | focused tasks | 20-25 s | clean (`Run-Viewers` was stopped by the harness during the long Animations list; no close result) |
| `Run-CloseDiag.ps1` | 16-section visit, then `WM_CLOSE` with `DQIX_VIEWER_TRACE` | 12 s | CLEAN: trace `02:30:16.469 FormClosing reason=TaskManagerClosing cancel=False`, `02:30:17.104 Dispose disposing=True`; harness shot step failed because the window was already gone (`C-ERROR`), `C-KILL clean=True left=0` |
| `Run-Viewers2.ps1` | Models section (preview, clip play, glTF export), Audio section (`bgm.sdat`, play, sequences) | 20 s | `W-CLOSE PASS clean=True killed=0 left=0` (11 min session) |
| `Run-Viewers3.ps1` | keyboard walk, Maps section, Cell row, 9-section repeat switch, UIA section invoke | 20 s | `Z-CLOSE PASS clean=True killed=0 left=0` (11.5 min session); `Z2-MAPS-OPEN` FAIL (harness), `Z3-CELL-PLAY` FAIL (CellPlay disabled), see O-17/O-18 |

Close path in source (`src/DqixDesktop/DqixTextureViewer.cs`): `FormClosing`
calls `PrepareThumbnailClose()`. When `ThumbnailWorkIsQuiescent` is false it
cancels the close, disables the window, starts a 25 ms timer and waits up to
5 s; if workers still do not drain it re-enables the window and shows
`Shutdown incomplete: model workers did not stop within 5 seconds. Viewer and
research lease retained; retry close when idle.` The diagnostic run records the
trace (`evidence\close-trace.log`) and the exact status text after the first
`WM_CLOSE`.

## D-04 detail (Medium, open)

| Control | UIA result | Win32 fallback result |
| --- | --- | --- |
| Sprites page `ExportCurrentSpritePng`, `ExportAnimatedGif`, `ExportPreview` | Not in UIA tree (`Run-Exports.ps1` X1-* `button not found`) | `Run-Exports2.ps1` X4-SPRITE-PNG PASS: `current.png` 303 bytes SHA `d02279de11ae97088910ae765b1cebdd577161ca7859aba901368de9abcdb842`; X4-SPRITE-GIF disabled by design; X4-SPRITE-PREVIEW files appeared after the 1.2 s status read (`preview.png` + `preview-export.json` + `verification.json` under `sprite-preview\preview-620b388d670e44479d533bfdde39b65a`) |
| Game fonts `ExportGameFontOriginal`, `ExportGameFontSheet` | Not in UIA tree (`Run-Exports.ps1` X3-* `not found`) | `Run-Exports2.ps1` X5-GAMEFONT-ORIGINAL PASS (3 files: `fi_me.bin` 3,473 bytes SHA `d4801e978bd6925ecc6371c460f8aac0201eb8f59a014fe4065231eb78b9b66f`, `fd_me.bin` SHA `96ace349b86b5fa6799ef74cd023281fb499c41126a0fc6e358225a53333897f`, `font.json` 25,759 bytes SHA `8f4b5ee165d721a91f831bc8c347b49944f4b5d2e654d0ea26f3753b1f3baefe`); X5-GAMEFONT-SHEET PASS (244 files) |
| Packages page exports | UIA clicks produced no files (`Run-Exports.ps1` X2-* `OBSERVED-NOFILES`) | Not repeated in Win32 run this session; earlier e6aa2bb Win32 run passed |
| Map `Export map image...` / `Export map geometry...` | Not reached: harness could not find `MapViewStatus` in UIA (`Run-Viewers3.ps1` Z2-MAPS-OPEN) | Not run; map preview and map export are unverified on 9e7e095 (O-17) |
| Models page `Export glTF...` | UIA found and enabled (`Run-Viewers2.ps1` W1-GLTF-BUTTON `uiaFound=True enabled=True`) | `W1-MODEL-GLTF` PASS: `eb0000.gltf` 6,574 bytes SHA-256 `c73f711cd5aac986f0ed3e01f03b11519e8721958a6cb21ee27866950545d6be`, `eb0000.bin` 3,936 bytes SHA-256 `9d2527b8ed84a6cc71152207b0ecc4c40001903ecba7cc8fa2418fa70d67581d`, `images\eb0000_3.png`, `images\eb0000_4.png` in `exports\viewers2-2026-12-18\model-gltf\`; status 7 nodes, 3 meshes, 1 skin, 4 joints, 48 vertices, 24 triangles, 1 animation, 2 images, 3 materials |
| Batch Cancel during 500-file export | UIA `cancelHwnd=0` (`Run-Extract.ps1` E5-BATCH-CANCEL `OBSERVED-COMPLETED`, 500 files + manifest) | `Run-Cancel2.ps1` C2-BATCH-CANCEL: Cancel clicked by handle, final `All Files: Extraction: wrote 0 file(s) to ...\cancel2-2026-12-18\batch; cancelled after 0 of 500 file(s)`, `files=0`, `manifest=False` |

Visible Win32 buttons on the Sprites page for `al_qu.spr`:
`Export current PNG... | Export animated GIF... | Export glTF... | Export selected PNGs... | Export preview...`
(`evidence\gui-exports2-results.tsv` X4-SPRITE-BUTTONS). The status line and
screenshots look normal; keyboard and mouse use were not physically tested.

## D-05 detail (Low, not reproduced)

- `Run-NavProbe.ps1`: all 16 section buttons switched with `BM_CLICK`; click to
  first response 267-15,093 ms (Packages 15,608 ms total; Maps 5,618; Models
  5,664; Audio 4,253; Sprites 2,883; all others under 2,200 ms). No stall.
- `Run-Main.ps1` drives every destination through UIA `InvokePattern` on
  `OpenInViewer` without a hang (22 destinations + 8 family rows).
- `Run-Viewers3.ps1` `Z4-D05-UIA-SECTION` PASS: UIA `InvokePattern` on `SectionFonts` returned in
  1,005 ms, the section switch took 2,544 ms, `responding=True`. `Z4-REPEAT-SWITCH`
  then cycled 9 sections: Textures 2,918 ms, Sprites 3,112, Maps 1,978, Models
  16,628, Fonts 4,650, Audio 6,126, Animations 2,593, Packages 31,003 (!),
  Game fonts 1,623; memory 438.1 -> 530.7 MB after 9 switches; `Z-MEM` 530.9 MB.
  D-05 is not reproduced by Win32 `BM_CLICK` or by UIA `InvokePattern`.

## D-68 detail in the preparation metadata stage (not a GUI defect)

The fresh 9e7e095 preparation (`v10-fresh-9e7e095-2026-12-18`) finished 12 of
12 stages and validate/selfcheck passed, but `TEXTURE_METADATA\summary.json`
reported 21,171 rows: 21,103 mapped read-only and 68 blocked. All 68 blockers
are `Palette needs its exact decoded-resource mapping.` They are not one-off
bad assets:

- 68 rows are nitro-texture rows whose `PaletteSource` differs from `Source`
  (shared palette). They span 23 palette files / 41 source files and 5 archive
  sources: `btarc.nsarc` 32, `chara_pc.gp2` 12, `chara_pd.gp2` 12,
  `ev155000420.chr` 10, `icon.nsarc` 2.
- Cause: `MetadataStage.Signature(Cache cache, string path)` in
  `src/DqixDesktop/Preparation/MetadataStage.cs` reused the `out signature`
  variable in the second `TryGetValue` (cache lookup). On a miss the failed
  lookup set `signature` to null and cached null, so every palette signature
  check failed. Rows with `PaletteSource == Source` (20,866) fell back to the
  decoded mapping silently and succeeded.
- The earlier `e6aa2bb` workspace with 0 blocked was prepared by the older
  PowerShell script `Add-DqixReplacementMetadata.ps1` (double-backslash JSON
  style), not by the C# port, so it never hit this helper.
- Fix on branch `work/agent4`: `MetadataStage.Signature` now uses a separate
  `existing` local like the `Hash` and `Resource` helpers. Regression test
  `tests\v1-01\Test-DqixMetadataPaletteSignature.ps1` compiles the real
  `MetadataStage.cs` and calls the private helper: 8 checks PASS; registry
  `Test-DqixTestRegistry.ps1` PASS after the rebase onto `9844b97`: 3,053 checks
  (268 scripts, 13 drivers, 139 gate suites, 5 unverified).
- Not yet verified end-to-end on the exe: that needs a new build from this
  commit (out of scope here; the exe was not built). Expected result: 21,171
  mapped read-only, 0 blocked.

## Viewer run detail (`Run-Viewers2.ps1`, 02:30:43-02:41:38)

Models section (left navigation; the All Files route is blocked by D-01):
`W0-START` window 187 s, inventory +16.02 s, WS 481.7 MB; `W1-MODELS-OPEN` PASS
16,057 ms, WS 588.2 MB; `W1-MODEL-INDEX` PASS 34,403 ms; `W1-MODEL-PREVIEW`
PASS `eb0000.nsbmd` (`data\bin\btarc.nsarc > .svn\text-base\eb0000.chr.svn-base`),
4,078 ms from selection to ready, WS 534.6 MB; clips `Rest pose (no clip)`,
`eb0000 (11 frames, 0.167 s)`; `W1-MODEL-ANIM-PLAY` PASS, playing `eb0000`, frame
1/11, button `Pause`, switch 73,589 ms (includes UIA combo interaction under
load); `W1-GLTF-BUTTON` UIA found/enabled; `W1-MODEL-GLTF` PASS 4 files above,
10,300 ms status; `W1-MODEL-REPEAT` PASS 12,931 ms (repeat preview of the same
model after export); WS 596.3 MB after model.

Audio section: `W2-AUDIO-OPEN` PASS 11,449 ms, WS 686.2 MB, status
`STRM #0: PCM8, 32728 Hz, 2 channel(s), 278188 sample(s), 8.5 s, one-shot`;
`W2-AUDIO-ARCHIVE-LOAD` PASS `bgm.sdat` 9,711 ms, 726 parts;
`W2-AUDIO-PLAY` labelled FAIL by the harness (it matched the old text
`Playing PCM WAV`), product status `Playing decoded stream: STRM #0: PCM8,
32728 Hz, 2 channel(s), 278188 sample(s), 8.5 s, one-shot (8500 ms, 32728 Hz).`
and duration `8.5 s / 8.5 s`, so the stream did play; `W2-AUDIO-SEQUENCES`
82 entries; `W2-AUDIO-SEQUENCE-LOAD` PASS `Sequence 0` 5,211 ms, Play enabled,
status explains `Sequence 0 of bgm.sdat names no used bank`;
`W2-AUDIO-SEQUENCE-PLAY` FAIL is a deliberate product refusal with a clear
reason: `Sequence preview refused: Sequence 0 names no used instrument bank in
its SDAT record.` Sequence playback with a banked sequence was not
demonstrated; WS 683.7 MB after audio; `W-CLOSE` PASS clean.

## Notes from the Master's review (not fixed in this branch)

- Cross-area texture-bank fallback removed: an area whose model names a bank
  stored in another area's AMBL now stops with `Missing BMBL shared texture
  bank`. Agent 2's five tested scenes do not include that case. It needs a real
  check on the GUI and in the scene export before v1.
- `ExportScene` deletes the whole destination folder when an export fails,
  including an empty folder that already existed before the call. This is
  destructive on failure; review it for the export-folder contract (do not
  leave the product deleting a user folder it did not create).

These are notes for the owning agents only; no code was changed for them.

## Observations (not defects)

- O-07: All Files status line keeps the last Game fonts message after returning
  from that page (see D-02).
- O-08: Host CPU load was 100% for the later runs (19:00-02:30 local). Window
  appearance slowed to 89-260 s and harness inventory wait to 27-65 s while the
  app's own inventory timer stayed 3.7-7.4 s. Times in those runs are upper
  bounds, not product regressions.
- O-09: Behaviour change on 9e7e095: texture rows that were refused on e6aa2bb
  now open the Generic inspector (bytes, offset/length, Extract original
  bytes...): `cm_win_clear_chara.bncg` (`fat:42!0!6`), `p_a617.nsbtx`
  (`fat:6449!1111`), `obj_minimap.NCLR` (`fat:1405`). That is the generic
  inspector fallback added by `9eec1e0`; it is an improvement, not a defect.
- O-10: `mons_dmy.bin` (unknown) and `B01M3700.bmbl` (map BMBL) hit UIA
  operation timeouts (0x80131505) during `Run-Main.ps1` under 100% host load.
  e6aa2bb already had `mons_dmy.bin` as a 35.9 s slow outlier. Not re-tested at
  idle; keep as watch item.
- O-11: Sprite PNG export briefly leaves `INCOMPLETE.txt` beside `current.png`
  in the export folder while finishing, then renames/writes the final files.
  The preview export finished after the harness 1.2 s status read; all three
  files are present.
- O-12: Export folder structure stays predictable:
  `<chosen folder>\<export-kind>-<hash>\<files>` for viewer exports, and
  `<chosen folder>\<relative source path>` + `extraction-manifest.txt` for All
  Files extractions.
- O-13: `Run-Main.ps1` S5-F22/F23 and `Run-Viewers.ps1` V2/V4 were limited by
  the UIA harness (42 s control wait, 16,551-item UIA list enumeration under
  100% CPU), not by a product error message. Follow-up runs use section
  navigation and Win32 list messages.
- O-14: `W2-AUDIO-PLAY` harness false FAIL: the automation matched `Playing PCM
  WAV` while the product status is `Playing decoded stream: ...` with duration
  `8.5 s / 8.5 s`.
- O-15: `Sequence 0` of `bgm.sdat` has no used instrument bank, so the product
  explains that preview is not possible and WAV export runs to the end. Clean
  empty-capability state, not an error dialog.
- O-16: `W1-MODEL-INDEX` takes 34.4 s on this host before the Models list is
  usable after the section click; the preview itself is 4.1 s after selection.
- O-17: `Run-Viewers3.ps1` Z2-MAPS-OPEN FAIL is a harness lookup failure, not
  proven product failure: the harness searched by UIA AutomationId
  `MapViewStatus` for 120 s after the Maps section click (`clicked=True`). The
  Maps section itself opens (S4-D06 4,100 ms; NavProbe 5,618 ms; Viewers3
  repeat switch 1,978 ms). The status label in `DqixAreaScenes.cs`
  (`DqixMapViewPanel`) sets `Name = "MapViewStatus"`, but it was not in the UIA
  tree in this run (possibly a hidden sub-tab page or UIA not exposing the
  label). Because the harness stopped at that control, the 2D map preview, the
  3D map scene load, `Export map image...` and `Export map geometry...` were
  NOT verified on 9e7e095 in this session.
- O-18: `Run-Viewers3.ps1` Z3-CELL-PLAY: the harness selected
  `tmap_ufix_obj.NCER` from All Files and opened it, the `CellPlay` button was
  found, but it stayed disabled for 30 s ("Button is disabled: CellPlay"); the
  cell animation playback path was therefore not verified. `UpdateCellPlaybackControls`
  enables it only for a valid cell sequence of type 1 with more than one frame
  and a cell view; this run did not record which of those conditions failed or
  whether the open route (after the Maps step) succeeded. Cell playback is
  unverified on 9e7e095.
- O-19: Packages section switch took 31,003 ms in the Viewers3 repeat switch
  (9 sections, 100% host CPU); Models 16,628 ms. The same run showed D-05 UIA
  switch at 2,544 ms for Fonts.
