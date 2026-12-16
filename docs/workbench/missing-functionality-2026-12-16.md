# Missing Functionality Report - 2026-12-16 (head 24f2be7)

Audit branch `v1/17-viewer-export-audit`, audited head `24f2be7` (based on `gitlab-dqix/release/v1.0-integration`).
No product code changed; this report lists user-facing gaps found by evidence. No GUI screen was viewed;
preview claims are headless API/log evidence.

## 1. Built-but-unreachable viewer panels / wiring handoff to v1/06

The audit branch does not edit `DqixTextureViewer.cs`, `DqixAllFilesBrowser.cs` or `AllFilesPage.cs` (v1/06-owned).
The following built functionality is not reachable through the main window at the audited head:

| # | Built item | Location / branch | Headless/real evidence | What is missing for a user | Handoff |
|---:|---|---|---|---|---|
| 1 | Script preview panel `DqixScriptPreviewPanel` (also renders unknown `.bats`) | `DqixGameplayData.cs:969` on audited head | 1,055/1,068 script rows parsed/bitmap-rendered (13 DAT refused); 504/504 `.bats` parsed/rendered | No main-window instantiation/route; `DqixAllFilesRoute` returns no viewer for `script` and `unknown`; no export | v1/06: route `script` and `unknown` LZ10 `.bats` to the panel; add All Files open path; keep v1/06 files ownership |
| 2 | Packaged text-table reader `DqixGameplayGrid.LoadWorkspaceAsync` | `DqixGameplayData.cs:161` on audited head | Headless: 1,681 containers, 63,285 members, 47,286 accepted text tables, 282,917 rows, 0 refused, ~112 s | Main window calls `LoadDirectoryAsync` (`src/DqixDesktop/DqixTextureViewer.cs:6595` at audited head), so packaged text tables are not loaded in the GUI Gameplay grid; loose-only path is visible | v1/06: call `LoadWorkspaceAsync` from `DqixAllFilesCatalog.MemberIndexReady`/main window with progress+cancel; verify memory/time |
| 3 | Battle-action preview panel `DqixBattleActionPreviewPanel` | Branch `v1/15-battle-action-viewer` (`55b4a59`), **not in head `24f2be7`** | Branch log: 1,011/1,011 parsed, 0 refused, 117,236 records, 1,949 sections, 1,011 bitmaps, 997 hashes | Branch not merged; no panel or route at head; All Files returns no viewer; no export | Master merge v1/15; then v1/06 route `battle-action`; keep no-export gap documented |
| 4 | Event-script preview panel `DqixEventScriptPreviewPanel` plus base reader helper `DqixEventScriptPreview` | Panel on branch `v1/16-event-script-viewer` (`7f1181c`), **not in head**; head has reader helper only (`DqixGameplayData.cs:650`) | Branch log: 736/736 parsed, 0 refused, 646,542 instructions, 17,382/17,382 strings, 736 bitmaps, 735 hashes | Branch not merged; helper is not a panel; no window/route at head; All Files returns no viewer; no export | Master merge v1/16; then v1/06 route `event-script`; keep no-export gap documented |
| 5 | All Files route staleness fixed in base (no longer a gap) | `DqixAllFilesRoute` / `OpenMember` at head | Routes: font -> Fonts, minimap -> Maps, collision -> Maps 3D, cell/cell-animation -> Cell (Sprites panel), movie -> Movies, model/animation -> Models, audio/sequence -> Audio, text -> Text, sprite -> Sprites, texture/texture-member -> Textures, package -> Packages; data-table/script/event-script/battle-action/code/effect-table/screen-layer/minimap-manifest/sound-defines/rom-region/unreferenced/unknown -> none | Script/unknown/event/battle/data-table still have no route; matrix gap text was stale for the fixed routes | v1/06 keeps routing for script/event/battle/data-table if approved; this audit updated matrix evidence |

Note on `DqixAllFilesRoute` at audited head: for `script`, `event-script`, `battle-action`, `unknown`, etc.
it returns `None("No viewer for " + category + " entries yet.")`. For `data-table` it returns
`None("No viewer for data table (...) yet.")`. These are explicit no-viewer outcomes, not hidden failures.

## 2. Viewers that cannot export what they show

| Viewer/panel | What it previews | Export gap |
|---|---|---|
| Minimap / Maps OBG view | 268/268 OBG tile minimaps rendered (261 distinct hashes) | No OBG/minimap export code; "Export map image" elsewhere is area view, not OBG |
| Cell and cell-animation view (Sprites cell view) | NCER/NCGR/NCLR frames and NANR animations; 3 banks/18 PNG hashes | No cell/cell-animation exporter |
| Script preview panel (headless) | Script tables/bitmaps, 1,055/1,068 parsed | No script export |
| Unknown `.bats` view (headless via script panel) | 504/504 `.bats` bitmap/table | No export; 607 other unknown rows have no reader |
| Collision layer in Maps 3D | 1,178 validations, overlay/hover | No standalone collision export; collision OBJ only inside 3-map map export |
| Animations frame preview | Rendered posed/channel-graph frames | AnimationsPage exports clip JSON only; it cannot export the displayed frame image/video (no image/video exporter in that panel) |
| Pending battle-action panel (branch) | 1,011/1,011 records/bitmaps | No exporter on branch either |
| Pending event-script panel (branch) | 736/736 scripts/bitmaps | No exporter on branch either |
| Fonts glyph panel | Glyph masks; 3/25 rows proved | Can export glyph PNGs; it does not export MES metric rows shown as MES source rows |
| Map 3D area view | Area preview; real proof only 3 maps | Export code exists (OBJ/collision/JSON) but only 3/667 rows have proof; no BMBL-level per-row preview proof |
| Movie player | MODS preview decoder | MP4 export exists; meaningful in-app preview not verified on all 6; depends on FFmpeg |
| Audio panel | SDAT list/preview/playback | WAV/MIDI/native export exists; only 1/3 SDATs full-rendered/playback-proved |
| Data-table | No integrated viewer | CLI text exporter only (177/303 read, 126 refused); not reachable from GUI |

Also export coverage limits without a fully missing exporter: sprite 60 wide approved files not all frame-proved and
post-approval all-row export not re-run; model 6 refused; animation 478 refused + only 3 real clip exports;
text 795 refused + packaged text reader unwired; package 472/351 catalog refusals + no all-package proof;
font 3/25; texture-member no family-wide run; `texture` full app export run dated 2026-12-11 not fresh.

## 3. Remaining no-viewer resource families (not counting built-but-unreachable/pending)

| Resource family | Rows | Notes / classification |
|---|---:|---|
| data-table | 303 | Export only (CLI CSV/JSON reads 177/303, refuses 126); no integrated preview/viewer |
| effect-table | 107 | Unsupported; no reader/viewer/export |
| screen-layer | 38 | Unsupported; LI5 header known, body not decoded |
| sound-defines | 4 | Unsupported; 3 plain `#define` text + 1 SADL refusal; no parser/viewer/export |
| minimap-manifest | 3 | Unsupported; `.MBK/.MAP` coding not found |
| **Asset subtotal** | **455** | |
| code | 42 | Unsupported; non-asset platform code/data (overlays, images, tables) |
| rom-region | 1 | Unsupported; non-asset ROM banner region |
| unreferenced | 7,463 | Unsupported; inventory gap rows, not game assets |
| **Non-asset subtotal** | **7,506** | |
| **Total** | **7,961** | **7.652527% of 104,031 census rows** (7,961 / 104,031); 498 / 96,568 = 0.515683% of non-gap rows |

Not included in this table: script (1,068) and unknown (1,111) have headless panels but no route;
battle-action (1,011) and event-script (736) have pending branches not in the audited head;
texture-member (5,609) has a host reader but is Unverified; collision (1,178) has a route and only an
indirect map export.

## 4. External tool dependencies

| Tool / version | Pin evidence | Used by | Where present | Effect if missing |
|---|---|---|---|---|
| FFmpeg 4.4+ (bundled/pinned) | Size 139,274,240 B; SHA-256 `6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d` | Movie preview decode and movie MP4 export (`DqixMovieTools`) | Prepared workspace `Runtime/tools/ffmpeg.exe`; embedded in packaged exe; source tree `tools/ffmpeg/` has only LICENSE/README; env override `DQIX_FFMPEG` supported | Movies viewer/export unavailable; fresh probe used workspace copy and got decode exit 0 |
| Apicula build `3d4e91e` (Windows) | SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8` | Model preview/DAE pipeline and Maps area view load (`DqixAreaScenes.Load` startup binding verifies helper hashes) | Prepared workspace `Runtime/tools/apicula-latest-windows/apicula.exe`; packaged exe runtime | Area/model helper-dependent previews fail; fresh headless map probe failed because helpers were not startup-bound |
| Blender 5.3.1 | External application, no pin in repo | Not used at runtime; external consumer to validate exported glTF/OBJ | User machine / validation only | App export unaffected; glTF import test unavailable without Blender |
| `libMobiclip` | Not in tree or runtime | None found; historical references only | Not present | No impact; FFmpeg is the movie decoder |
| Windows / .NET Framework / Windows PowerShell 5.1 | Platform | Desktop WinForms app, helper compile, tests, Windows audio playback | Windows | App/tests do not run on non-Windows or PowerShell Core-only environments |
| User-supplied DQIX ROM (USA YDQE) | User input | Source of all assets | Not shipped | No real-data use; synthetic fixtures only |

## 5. Other missing functionality / open defects

1. **Font startup binding pin mismatch** on the reference workspace: `The checkpoint binds no font package.
   The font stage receipt differs from its checkpoint pin.` Direct library export works with the workspace manifest hash.
   Font preview/export evidence remains only 3/25 rows.
2. **Packaged text reader performance/wiring**: 47,286 tables took ~112 s headless with 0 refused; no
   progress/cancel integration into the main window yet. Needs v1/06 wiring and performance check.
3. **Sprite export acceptance conflict**: v1/10 acceptance says all 1,526 rows accepted incl. 60 wide approved,
   while older evidence records a 12-refused phase and 4,592 exported PNGs; full post-approval all-row export/hash
   pass is missing.
4. **Animation preview/export proof is sample-only**: 5 clips rendered + fresh 1; clip JSON exported on 3 real
   clips + fresh 1; 478 refused; no all-row frame-preview pass; no frame-image/video export from AnimationsPage.
5. **Map/collision proof sample-only**: 3 real maps exported/viewed; 667 rows; fresh headless map probe requires
   startup-bound area helper hashes; no standalone collision export or per-row collision route proof beyond validation.
6. **Cell proof sample-only**: 3 banks/18 frame PNGs, 1 NCAR-only package refused (`jr_cell_sub_obj`, 0 NANR);
   no export.
7. **Movie/audio proof gaps**: meaningful movie in-app preview not tested all 6; only 1/3 audio SDATs full-rendered
   and playback-proved; 17 unresolved bgm notes in recorded run.
8. **Text export/data-table**: 795 text files refused; data-table 126/303 refused; gameplay grid loose-only;
   per-row inventory join missing.
9. **Texture-member unverified**: 5,609 rows have no family-wide preview/export/verification run.
10. **Census proof staleness**: `DqixCensusRules.Proofs()` still lists 28 entries including `sequence` (0,0,0)
    and stale proof strings; `DqixCensusRules.cs` is not owned by this audit. Use "27 resource families" everywhere
    until corrected.
11. **Stale documentation**: archived `feature-status.md`, `completion-status.md`, older top lines in
    `per-resource-capability.md` and `viewer-frame-previews-2026-12-16.md` conflict with the audited head;
    this audit's matrix and status docs are the current source.
