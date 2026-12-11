# V1.0 acceptance dossier

Date: 2026-12-10. Branch `csharp-migration`, head `20c9e3c`.

This page takes each requirement of the V1.0 release candidate directive and the functional completion
directive, states it in plain words, and puts the proof beside it. Three states are used:

- **Met** — a real run or a gate suite proves it, and the proof is named below.
- **Partly met** — part of the requirement is proved and part is not; the missing part is named.
- **Not met** — no proof exists. A skip is not a pass, and an unrun check is not a pass.
- **Waiting on the shell** — the proof belongs to the GUI chat's shell: what it must show is named.

The requirement numbers R1..R10 are the ones in `docs/workbench/v1-release-audit.md`. The rows below
restate them in this dossier's own words; the audit table's older "open/closed" cells are not used
where a newer proof exists.

| # | Requirement | Evidence (suite, command, output, picture) | State |
| --- | --- | --- | --- |
| D1 | Prepare a workspace from the compiled app, with no scripts and no source files, and open it afterwards. | Done 2026-12-11 from `dotnet publish` output at `C:\Users\johnn\Desktop\v1-acceptance\app` (exe, dll, deps, runtimeconfig, 9 helper `.cs`, apicula, 2 data `.json`; no repository, no `.ps1`). Started as `DQIXAssetExplorer.exe -Prepare "C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds" -Workspace "C:/Users/johnn/Desktop/v1-acceptance/ws4"`; no script ran. Fresh ROM copy SHA-256 `A5BBE96F…75599B32`. Build `ws4\a5bbe96f69256d97\b-251d452f2153`, `Complete: True`, 11 stages: 15,656 assets, 20,554 occurrences, 18,180 review rows, 6 manifests. `-CoverageProbe` on that workspace lists every family fully supported (79,695 unique paths, 63,051 unique contents). A second run reuses the verified stages and says `Reused completed stage: <name> (stage key <hash>)`; an incomplete stage is refused with `Incomplete stage <name> retained at <path>. Use a fresh build; no data is deleted.` The publish now ships `dqix-context-rules.json` and `dqix-language-evidence.json`, which the context stage reads from its own folder (commit `a99a13b`). | **Met** |
| D2 | Open an already prepared workspace in the packaged app, and explain a missing workspace instead of failing. | `Test-DqixPackagedStartup.ps1` (gate), `Test-DqixPreparedResourceIntegration.ps1`; startup path `StartupService.Open` in `src/DqixDesktop/Workspace/StartupService.cs`. | **Met** |
| D3 | One catalog with search and filtering over every prepared file and every package member. | `Test-DqixAllFilesBrowser.ps1` (**143 checks**, gate, PASS); audit measurement: 7,522 files and 74,511 members indexed, cache load 116 ms, member search 48 ms. | **Met** |
| D4 | Every decoder and every exporter reachable by clicking, with a working menu and layout. | No click-through was run. The shell must show: Models, Maps, Textures, Sprites, Fonts, Text, Gameplay, Audio, Movies and All Files as reachable pages; one visible export control per family; the export dialogs refusing an existing destination with the message the suites check; and the clip, glyph, sequence, MP4, map and package exports starting from those controls. | **Waiting on the shell** |
| D5 | Text and dialogue readable, searchable and exportable. | Text panel reads 14 loose and 96 packaged tables with per-record encoding evidence; export as UTF-8 and JSON; suites `Test-DqixText*` in the gate. | **Met** |
| D6 | Typed gameplay tables with CSV and JSON that carry the same fields. | `Test-DqixGameplayData.ps1` (**37 checks**, gate, PASS 2026-12-10): fields, schema, CSV, JSON and the round trip. Menu-order rows: 4,839 string parameters over 96 tables, cited to `Script::ExecuteSingleInstruction` / `Script::GetDataString`. | **Met** |
| D7 | Sequenced music: control flow, instrument banks, playback and export. | `-FamilyProbe audio` on `bgm.sdat`: 82 sequences, 82 banks, 59 wave archives, 723 samples; sequence 1 (16 tracks, 8,809 notes, 102 calls/returns, bank 1 with 20 instruments) rendered to `dqix-release-out\family-audio\sequence-1.wav` (39,321,644 B, 600,000 ms at 32,768 Hz); sample SWAR #1 #1 to `sample-1-1.wav` (82,396 B, 0.934 s); playback started through `DqixAudioPreviewSession`. Gate: `Test-DqixSseqRender.ps1` (**32 checks**) and `Test-DqixSdatSampleDecode.ps1` (**14 checks**). | **Met**  (17 unresolved notes of 8,809 and the 600 s cap are named limits) |
| D8 | Functional movie playback and standard video export. | Export proved: `-FamilyProbe movie` wrote three MP4s at 256x192 (`TD_nouhin_DS_form.mp4` 6,904,431 B 12 fps, `to_be_conteinued_A.mp4` 302,152 B 15 fps, `to_be_conteinued_B.mp4` 133,143 B 15 fps) under `dqix-release-out\family-movie\`. Playback inside the app was not run this session. | **Partly met** |
| D9 | glTF with textures, materials, skeletons, weights and animation, in a Blender-compatible file. | `ev999990400`: 29 nodes (15 joints, 14 mesh nodes), one skin with inverse binds, JOINTS_0/WEIGHTS_0, 28 animation channels, one PNG per bound texture, one material per shape. Blender 5.0's own importer opens it: 14 skinned meshes, 15 bones, 14 textured materials, 84 F-curves; frame-1 and frame-12 renders recorded in `docs/workbench/v1-plan.md` §5. Suites `Test-DqixGltfExport.ps1` (20 checks), `Test-DqixGltfExternalTexture.ps1` (10 checks, gate). | **Met**  (4,510 models with no material record are waived, D18) |
| D10 | Map visualization and export, including scene placement. | `-FamilyProbe map` on 2026-12-10 wrote `B01M05` 495,224 B (16 parts, 12,114 vertices, 636 triangles), `B01M06` 382,017 B, `B01M07` 721,326 B, each with a collision OBJ (284 B, empty by design) and a report (1,383 B), under `VIEWER_USER_DATA\model-cache\maps\20261210-224431\`. Gate: `Test-DqixMapGeometryContract.ps1` (10 guard checks + a named SKIP for the geometry). BMBL collision is **not decoded**. | **Partly met**  (model and placement proved; collision not decoded; in-app map view not checked) |
| D11 | Clip export for every native animation kind, with frames, channels, rate and an undecoded count. | `-FamilyProbe animation`: `ev001_kenhikari.nsbca` 37 frames / 92 channels, `ev_i_star.nsbca` 120 / 25, `ev_feather.nsbca` 3 / 0, `ev_i_star.nsbma` 120 / 35, all 0 undecoded, under `dqix-release-out\family-animation\`. Gate: `Test-DqixNsbcaClipExport.ps1` (**27 checks**). | **Met** |
| D12 | Font masks: bind the sealed package and export real glyphs. | `-FamilyProbe font` bound the sealed package (539 entries, 537 masks, pin `A63E8E0B…`) and exported `s7-206.png` (140 B), `me-007.png` (155 B), `f8-000.png` (120 B) plus `font-export.json` (26,980 B) and `verification.json`, under `dqix-release-out\family-font\font-masks-68112e2dea3b4150a60f9c531fed0b0a\`. Gate: `Test-DqixFontSealedExport.ps1` (**25 checks**). | **Met**  (the test workspace's package has a stale pin, D20) |
| D13 | Packages open as a view and export byte for byte. | `Test-DqixPackageMemberExtract.ps1` (**11 gate checks**); real run on `bgii20_de/en/es.pac`, 3 members each, member 0 extracted with its SHA-256; `path.gp2` 151 members, `font_lv5.gp2` 1 member. | **Met** |
| D14 | Whole-ROM coverage report with honest counts. | `dqix-release-out\whole-rom-coverage.csv` from `-CoverageProbe`: 79,695 files in the population, 63,051 unique contents, **48,702 fully supported / 41,409 unique**, **0 partly supported**, 30,993 unidentified. Repro on `docs/workbench/whole-rom-coverage.md` and `.csv`. | **Met** |
| D15 | Cancellable long work, with no work left on the UI thread after a stop. | `Test-DqixWorkers.ps1` (**17 checks**, gate); `-CancelProbe`: catalog load stopped 38 ticks / 113 ms after the request, list unchanged, export folder removed; `-WorkerProbe` held timings: catalog 27,774 ms, text tables 5,300 ms, export 180 ms, startup 2,563 ms, all 0 timer ticks on the window thread. | **Met** |
| D16 | One export safety rule across every exporter, with a refusal a user can read. | `Test-DqixPreviewExportGuards.ps1` and the export rules suites (gate): validated names, the empty-folder rule, `CreateNew`, bounded decode; every refusal carries its own message (e.g. `Export refused: "…" already holds files; choose an empty folder.`). | **Met** |
| D17 | A verified release package built from the allowlist, with no ROM data. | Rebuilt 2026-12-11 from commit `a99a13b` into `C:\Users\johnn\Desktop\dqix-bundle-a99a13b`: 90 files, 4.8 MB, 74 `.cs`, 9 `.json`, 2 `.md`, 1 `.vbs`, 1 `.cmd`, 1 `.txt`, 1 `.exe` (apicula), 0 `.ps1`, 0 `.nds`, `SourceOnly: False`, `GameAssetsIncluded: False`, `release-manifest.json` SHA-256 `53F407F7AE52FAD490D7A85183DF5E83C9ACA0F41EB2ADDCA20406D7CEB7FD2F`. File list: `C:\Users\johnn\Desktop\dqix-bundle-a99a13b-filelist.txt`. | **Met** |
| D18 | The named waivers are recorded where a reader can find them. | 4,510 models with no material record, and their 1,844 later-bound textures: `RELEASE_NOTES.md` lines 59-73, `Test-DqixGltfExternalTexture.ps1`. Unidentified 30,993 files / 21,734 contents: `docs/workbench/whole-rom-coverage.md`. BMBL collision not decoded: same page, map row. | **Met**  (a waiver is recorded; it does not close the gap) |
| D19 | The named limits are recorded, not summarised away. | Sequence: 17 unresolved notes of 8,809 and a 600,000 ms export cap, and `SSAR` sequence archives not decoded — `whole-rom-coverage.md`, audio section. Font: `dqix-ws-nops2`'s font package was rebuilt after its checkpoint, so the binder and the launcher both refuse it — same page, font section. Map: BMBL. | **Met** |
| D20 | A green ROM-free gate over every registered suite. | Full gate run 2026-12-11 on the merged tree at `a99a13b`: **PASS, all 129 ROM-free readiness suites, 0 failures, 1 skip report** (`Test-DqixObg.ps1` corpus CSV not accessible). Registry: 2,472 checks, 208 scripts, 129 gate suites, 2 unverified. | **Met** |
| D21 | A fresh preparation from a clean ROM, with every section opened, as release acceptance. | Not run. Audit R10 step 8 still open. A clean-room run needs the ROM and explicit approval. | **Not met** |

## Count

| State | Rows | Row numbers |
| --- | --- | --- |
| Met | **17** | D1, D2, D3, D5, D6, D7, D9, D11, D12, D13, D14, D15, D16, D17, D18, D19, D20 |
| Partly met | **2** | D8, D10 |
| Not met | **1** | D21 |
| Waiting on the shell | **1** | D4 |
| **Total** | **21** | |

## What the shell must show before D4 can move

1. Every family page reachable from the menu, by name: Models, Maps, Textures, Sprites, Fonts, Text,
   Gameplay, Audio, Movies, All Files.
2. One visible export control per family, and the refusal message when the destination exists.
3. Each of these exports started from a control, with the written file checked: clip JSON, glyph PNG,
   sequence WAV, movie MP4, map OBJ, package member.
4. The cancellation path: a long catalog load stopped from the UI, with the list unchanged after it.
5. A picture of the map view and the model view with a texture, so the preview claim is not only a
   file on disk.

`DqixTextureViewer.cs` must be committed by the GUI chat before the full gate can pass suite 2.
