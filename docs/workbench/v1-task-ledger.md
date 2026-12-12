# V1.0 central task ledger

Held by Agent 04 (master: shell, performance, acceptance, merges).
Directive: `dqix-v1-definitive-2026-12-11.md`, issued by the owner 2026-12-11.
Branch: `csharp-migration`. Last integration commit: `9992341` (basket schema 2 in, Workers suite 32 checks).

This is the one page that lists every open requirement. One row per requirement: what it is, who owns
it, its evidence label, and what is still missing. A row moves only when new evidence exists; the old
line is kept and marked superseded, never deleted.

Label order, weakest to strongest (directive section 10):

`unrun` < `skipped` < `failed` < `implemented` < `synthetic-test verified` < `real-resource verified` <
`complete-corpus verified` < `compiled-GUI verified` < `external-consumer verified`.

A build is not evidence of a working window. A valid file is not evidence of a faithful preview.

## 0. Owner rules that bind every turn

| Rule | Set by | In force |
| --- | --- | --- |
| Never open the Explorer window for the owner, and never leave one open on his desktop. An automated run may start a window only if that run closes it. Open the window only when the owner asks. | Owner, 2026-12-11 | yes |
| A number taken while the preparation or the gate holds the machine states that load beside the number. | Owner, 2026-12-11 | yes |
| An empty register cell is a refusal to claim. Fill it from our own run only, never from another project's claim. | Owner, 2026-12-11 | yes |
| A helper that exists twice must change in both copies in one commit, and `tests/workbench/helper-port-drift.json` is refreshed in that same commit. The five pairs are `DqixModelResources`, `DqixTextureCatalog`, `DqixTextureExport`, `DqixTextureViewer`, `DqixViewerStartup`. | Agent 04, after the gate-full6 failure | yes |
| No full gate after every merge. Run the suites a change touches, alone. Run one full gate only when the tree is stable: no agent has an unmerged turn in flight and no shared file is about to be edited. Say when that is. | Owner, 2026-12-11 | yes |

## 1. Gate state

| Run | Tree | Result | Note |
| --- | --- | --- | --- |
| `gate-full3.log` | `b04afd4` | `SLICE SUMMARY suites=129 pass=128 fail=1 skip=0 no-code=0` | Only `Test-DqixWorkers.ps1` failed: it expected 3 delivered files, the export basket delivers 4 with `basket.json`. |
| `gate-full2.log` | `1f3c196` | `suites=129 pass=118 fail=11 skip=0 no-code=0` | All 11 causes fixed; see commit `afeeff8` and the 11-suite rerun (`gate-retest.log`, 10 pass 1 fail). |
| `gate-full4.log` | `4b7bf0d` | **no summary** | The machine went offline at 00:16:48 after 40 of 129 suites, all `exit 0`. A dead run gives no verdict. |
| `gate-full5.log` | `9992341` | `SLICE SUMMARY suites=129 pass=128 fail=1 skip=0 no-code=0` | Ended 02:01. The one failure, `Test-DqixModelGeometryPreview.ps1 exit 1`, **rerun alone in a quiet gap: PASS 43 checks, exit 0**, so it was load from the clean-room prepare and this branch's builds, not a defect. |
| `gate-full6.log` | `a224a71` | **abandoned, one real failure** | First gate on the merged tree. `Test-DqixHelperDrift.ps1 exit 1` at 02:02:40: the texture controls had landed in the compiled `src/DqixDesktop/DqixTextureViewer.cs` only, so the loose shipped copy lacked them. Fixed in `1be6dc0`, both copies in step, reviewed drift record refreshed; drift rerun **PASS 18 checks**. The run was stopped because its tree no longer exists. |
| `gate-full7.log` | `1be6dc0` | **running** | Gate on the fixed merged tree. |
| Reference workspace for every later number | `C:\Users\johnn\Desktop\v1-acceptance\ws-clean\a5bbe96f69256d97\b-251d452f2153` | **active** | Built from `v1-acceptance\rom\dqix.nds` (SHA-256 `a5bbe96f…59b32`), started 01:49, activated 09:11:50Z (02:11 local). Pointer `prepared-workspace.json` in the ROM scope. Headless `-SelfCheck` on it: **14 of 16 PASS** — all ten original sections open and all five control sets pass; Animations and Movies fail with `Unknown library section`. Every later number names this path. |
| `Test-DqixWorkers.ps1` alone | `9992341` | `exit 0`, 32 checks | Includes the new schema-2 pin check. A scratch copy with one extra byte in `gameplay.json` exits 1. |

Rule kept: a suite passes only on its own exit code 0. A skip is counted as a skip, never a pass.

### 1.1 Reference machine

Measured from the machine itself on 2026-12-11 with `Get-CimInstance` and `dotnet --version`:

| Item | Value |
| --- | --- |
| Model | Acer Nitro AN515-54 |
| CPU | Intel Core i7-9750H, 2.60 GHz, 6 cores, 12 threads |
| RAM | 15.8 GB |
| Drive | Kingston RBUSNS8154P3512GJ1, SSD, 477 GB |
| Windows | Windows 11 Home, build 26300, 10.0.26300 |
| .NET | 10.0.405 (`%LOCALAPPDATA%\dotnet10\dotnet.exe`) |
| PowerShell | 5.1.26100.10248 |

Every performance number in this ledger is "measured on the reference machine". A number taken while
four agents work is not a reference number: the load at the time is written beside it, and the
reference number is taken in a short quiet gap. Gate suite durations in the logs are load-affected and
are not performance results.

## 2. Claims in older documents that this ledger supersedes

The history stays where it is. The line below is the current reading.

| Document | Old claim | Current reading |
| --- | --- | --- |
| `v1-acceptance-dossier.md` D20 | "Full gate run … PASS, all 129 … 0 failures" (written before real exit codes existed) | Superseded. The first run with real codes was 118/129; the best real run is 128/129; the green run is still unproven. |
| `whole-rom-coverage.md` | The family buckets grade a whole family from the files a probe touched | Superseded as a method by its own header. The page is kept for its file counts and its family proofs. |
| `whole-rom-coverage.md` audio rows | "sequence-1.wav 39,321,644 B, 600,000 ms, 8,809 notes, 6,233 voices"; "SSAR not decoded" | Superseded by the real render: 88,931,982 B, 1,356,990 ms, 8,792 voices, 17 unresolved notes; the export ceiling is 1,800,000 ms and it refuses instead of truncating; SSAR is decoded (819 records used in `se_norm`, 1,081 in `se_btl`, 812 and 2,513 unused; no `SSBR` in the retail SDATs). |
| `whole-rom-coverage.md` maps | "Collision not decoded" | Superseded by D10: all 1,178 `.col2` decode, 109,122 triangles, 158,412 cells. The `.col2` surface is still not hosted in the Maps panel. |
| `feature-status.md` header | "Nothing in this repository is in this state [real-data verified] yet" | Stale. Many rows below it carry real-run numbers (5,148 BCA0 clips, 2,101 samples, 1,495 NSBTX). The table, not the header, is current. |
| `docs/workbench/per-resource-capability.md` | Cited by the directive and by `whole-rom-coverage.md` as the coverage source | **The file does not exist in this tree** (checked 2026-12-11). Coverage has no per-resource page yet; Agent 03 owes it. |
| `gui-pass-checklist.md` | Describes the legacy PowerShell launcher window | Not the product. The product is `DQIXAssetExplorer.exe` (`src/DqixDesktop`). The checklist is still usable as a manual probe list. |

## 3. Open requirements

Owner: 01 = infrastructure and safety, 02 = visual assets, 03 = coverage and game data, 04 = master/shell.

| # | Requirement | Owner | State | Evidence | Still missing |
| --- | --- | --- | --- | --- | --- |
| L1 | One user-defined workspace; no AppData, LocalAppData or system TEMP writes | 01 | implemented | `WorkspaceLocator`, `Get-DqixUserDataRoot`, directive section 4A list of known violations | Move the model index cache out of LocalAppData (Agent 04 takes it when 01 lands the contract); movie conversion `Path.GetTempPath`; archive-member temp dirs; GUI self-test output in TEMP; diagnostic probes beside the exe. Filesystem trace on a clean machine: unrun. |
| L2 | One self-contained executable, no install, no PowerShell, no loose sources | 01 | implemented | `dotnet publish` output used for D1 (exe, dll, deps, runtimeconfig, 9 helper `.cs`, ffmpeg + licence) | Single-file `PublishSingleFile` + native bootstrap, embedded dependencies, extraction only inside the workspace, licence and source-availability records. No single-file build has been made. |
| L3 | Transactional preparation and recovery | 01 | synthetic-test verified | `Test-DqixPreparationContracts.ps1`, `Test-DqixPreparationIncremental.ps1`, `Test-DqixPreparationTransaction.ps1` (all exit 0) | Interrupt test on a real preparation; measured reuse on a real build. |
| L4 | One export safety contract with verified baskets | 01 | synthetic-test verified | `DqixExportRules` schema 2 (Bytes + SHA256, damaged report names file and field); `tests/v1-01/Test-DqixExportBasket.ps1` 82 checks (reported by Agent 01, 2026-12-11); `Test-DqixWorkers.ps1` 32 checks | User-facing refusal text review in the running window; intentional export inside `Exports` allowed (contract says so; not exercised in the app). |
| L5 | 100% discovery of ROM files with stable identities and ancestry | 03 | real-resource verified (one corpus) | 79,695 files in the population, 63,051 unique contents, 6,107 contents on several paths (2026-12-10 probe) | Reconciled denominator: 30,993 files (21,734 unique) have no family. Per-resource census from the real ROM filesystem, not from workspace files. |
| L6 | Every extracted resource browsable and natively exportable | 03 | real-resource verified in part | `All Files` indexes 7,522 files and 74,511 members (`Test-DqixAllFilesBrowser.ps1` 143 checks); package member export; batch extract | Unreadable archives reported with reasons; pagination beyond the current bound; a per-resource report that proves each file, not a family. |
| L7 | Per-resource capability outcomes instead of family buckets | 03 | unrun | No page exists | Write `per-resource-capability.md`: identity, format, bytes available, native export, structural decode, preview, converted export, limit, evidence, failure reason. |
| L8 | Textures and sprites complete | 02 | complete-corpus verified | 2,226 banks → 46,146 PNGs; 1,526 sprite files → 4,592 frames; packed banks and wide v4 sprites accepted | NCER/NANR beyond block offsets; screen-layer and effect resources; transparency and 2D composition review in the window. |
| L9 | Models: static, rigid and skeletal export, no refusals dumped into static geometry | 02 | real-resource verified in part | 13,114 model occurrences, 4,210 glTF exports, 1,367 with textures, 8,738 refused from unresolved skin blends, 160 with no shapes, 6 zero-entry pairing dictionaries | Resolve skin blends from command and decomp evidence; zero-entry dictionaries; 4,510 models with no material record (named waiver, owner must approve); Blender import of the new exports. |
| L10 | Animations: inspect, play, export every native kind | 02 | real-resource verified | 5,148/5,148 BCA0 parsed; clip JSON for BCA0/BMA0/BTA0/BTP0; `Test-DqixNsbcaClipExport.ps1` 27 checks | A dedicated Animations viewer; timeline scrubbing; unsupported channels surfaced; playback speed. |
| L11 | Maps: textured preview, placement, real collision, navigation | 02 | real-resource verified in part | 3 real map exports (B01M05/06/07); 1,178 `.col2` decoded (109,122 triangles, 158,412 cells) | `.col2` not connected to the ordinary map viewer and exporter; collision OBJ is still a 284 B comment file; minimap toggle; textured OBJ/MTL for maps. |
| L12 | Fonts and interface resources | 02 | real-resource verified | Sealed package bound; three glyph PNGs; `Test-DqixFontSealedExport.ps1` 25 checks; 28 font files | Verified vs inferred glyph mapping shown; batch export; interface assets beyond the three banks; one prepared workspace (`dqix-ws-nops2`) refuses its rebuilt package (named). |
| L13 | Dialogue text complete | 03 | real-resource verified in part | 23,214 of 23,675 BIN candidates read; instruction-only records visible; UTF-8/JSON/CSV export; 80 assertions | Every refusal separated into dialogue, container, binary or empty; language filter; cross-language navigation in the window. |
| L14 | Gameplay databases with real records | 03 | implemented | `Typed rows` page; 4,839 string parameters over 96 tables; `Test-DqixGameplayData.ps1` 37 checks | Items, equipment, monsters, drops, skills, spells, recipes, vocations from decomp structures. Today the rows are script parameters. |
| L15 | Audio and video complete | 03 | real-resource verified | 82 sequences, 82 banks, 59 wave archives, 723 samples; sequence 1: 8,809 notes, 8,792 voices, 88,931,982 B, 1,356,990 ms; `Test-DqixSseqRender.ps1` 40 checks, `Test-DqixSdatSampleDecode.ps1` 14 checks; 6 movies → MP4 | About 1,900 sound-effect sequence entries and shared sequence pools not yet exercised; 17 unresolved notes; MIDI fidelity; external processes must use Agent 01's runtime paths. |
| L16 | Remaining formats: NAT, BACT, STB, BMDJ, BEFF, LIA, MBK/MAP, NPC/placement, compression variants | 03 | unrun | Not started | Every named family needs structural inspection, references and export, or an owner-approved limitation. |
| L17 | Coverage accounting that reconciles | 03 | failed as a claim | 48,702 "fully supported" from a sample-based bucket | Replace with per-resource outcomes and a reconciled denominator. A 100% claim needs both. |
| L18 | Unified interface: every viewer reachable by normal navigation | 04 | implemented | Tabs in `src/DqixDesktop/DqixTextureViewer.cs`: Textures (with Sprites), Maps, Models, Fonts, Symbols, Audio, Player Preview, All Files, Text, Strings, Typed rows, Research. **Animations and Movies pages are built on branch `v1/04-shell`** (`Shell/AnimationsPage.cs`, `Shell/MoviesPage.cs`, navigation rows, menu items, `SectionCheck`), build clean, not merged and not opened | Collision is not in the Maps panel; nothing is `compiled-GUI verified`; the two new pages wait for a prepared workspace that the app accepts (L26). |
| L19 | Viewer controls audited one by one | 04 | implemented in part, two viewers asserted | Section 4 of this page. **Models**: orbit, pan (middle or Shift drag), zoom, fit, reset, lighting, wireframe, rest-pose skeleton, all eight asserted by `SectionCheck` (branch `v1/04-shell`). **Textures and sprites**: zoom list, Fit, pixel-accurate 1:1, padding 0/8/16/32 px, Ctrl+wheel zoom, pan by drag or scrollbars, frame scrubber, play, speed, transparency background, all eight asserted. Palette selection is absent with its reason in the report: the catalog carries no per-texture palette set. **Archive and file**: clickable ancestry path from ROM down to the file, with native id, size and streamed SHA-256, plus member rows, search, family filter, paging, raw hex, byte range, extract selected, raw export, member export, movie play and MP4 export, twelve tokens. **Audio**: play, pause, stop, volume on the waveOut device, seek that bumps the generation first, duration readout, repeat, WAV/sequence WAV/MIDI export, ten tokens | Dialogue and gameplay, and font viewers still need their control pass. The section check is 12 sections plus 4 control results. Movie seek and volume stay absent: `DqixMoviePlayer` exposes neither. |
| L20 | Performance measured on a reference machine | 04 | real numbers, incomplete | D15: catalog 27,774 ms, text 5,300 ms, export 180 ms, startup 2,563 ms, 0 UI-thread ticks; D3: 7,522 files + 74,511 members indexed, cache load 116 ms, member search 48 ms | Shell interactive within 3 s, catalog within 5 s (27.8 s catalog load is above target), cached search 150 ms, cached preview 250 ms, uncached 2 s, 30 FPS 3D, cancel ack 250 ms. Record cold preparation, cold indexing, warm startup separately. |
| L21 | Models-window render and capture stall | 04 | failed | Previous agent proved a spawned process outside the interactive session cannot paint | Fix with a scheduled task `/IT` picture run, or another interactive-session method; record the method and result. |
| L22 | Layout, themes, DPI, error text, help | 04 | implemented in part | Dark mode toggle, resizable panes, status lines, tooltips | Validate 1920x1080 and 1366x768 at 100/125/150%; no clipped controls; one presentation standard; visible focus; layout settings kept in the workspace. |
| L23 | Acceptance tests through real navigation | 04 | synthetic-test verified in part | `Test-DqixResearchGuidance.ps1` 75 checks, `Test-DqixKeyboardEditing.ps1` 22 checks, `Test-DqixUiSmoke.ps1` unverified | One automated interaction test per viewer, plus full-window screenshots reviewed for real content. |
| L24 | Clean-room run from a clean ROM, every section opened | 01/04 | **approved, running** | Owner approved one fresh preparation on 2026-12-11; `DQIXAssetExplorer.exe -Prepare` into `v1-acceptance\ws-clean` started 01:49 (log `dqix-release-out\prepare-ws-clean.log`). That folder is the Phase D clean-room workspace | Every viewer, export, dependency, portability and performance requirement checked in that workspace, receipt in the dossier. |
| L25 | Release documentation describes real function | 04 | implemented in part | Dossier rows, this ledger | `RELEASE_NOTES.md` and `README.md` review against real function; no copied copyrighted assets. |
| L26 | The compiled app opens a prepared workspace | 01/04 | **fixed, proved on a real build** | Two causes, both real. The activation pointer was only written when a run reported complete in that process; the fresh prepare wrote it (`Activated build b-251d452f2153`). Then discovery still refused the build: `BuildActivation` read `stage-textures.json` (14.6 MB) through a 2 MB bound and called a complete build damaged. Fixed in `a8ea621` with an explicit 64 MB bound for records the build wrote itself. `-Repair` now reports `current` and the checkpoint is found | Nothing left in the locator. A stage record larger than 64 MB would still be refused, and that is intended. |
| L32 | The compiled app opens a prepared workspace, old row kept | 01 | superseded by the row above |
| L33 | Animations and Movies reachable by `NavigateTo` | 04 | traced, not fixed | `NavigateTo` rejects both names: `Unknown library section`. Adding them while `sectionStates` stays 10 throws `IndexOutOfRange` inside navigation. Widening `sectionStates` and the name array to 12 throws `IndexOutOfRangeException` from the constructor; the stack names line 1274, which is a field line, so that line number is stale and the real index site is still to find | Find the ten-length list the constructor indexes by section, widen it with the two sections, and rerun `-SelfCheck` until it reads 16 of 16. The workaround was reverted, so the app starts and the check stands at 14 of 16. | `-SelfCheck` exited 2 on `ws4` and `dqix-ws-nops2` because neither build holds `prepared-workspace.json` (0 hits by `find`). Cause in source: `PrepareService.cs:113` calls `PreparationTransaction.Activate` only `if (run.Complete)`; a build finished by a resumed or separate path never gets a pointer, and `CheckpointLocator` then refuses data that is usable. The owner refused a locator relaxation | Agent 01 writes the pointer whenever the build's own receipt says complete, on every completion path. The clean-room prepare of `ws-clean` (started 01:49) exercises the `Complete` path and should print `Activated build …`; if it does not, the pointer write itself is the defect. |
| L27 | NARC signature group in the unidentified bucket | 03 | **active, owner ruled** | 1,195 files carry the `NARC` signature and are counted as unidentified because the census family rule did not classify them; the container reader already opens them | Step one of decision 2: classify by signature in the census rule and rerun it. No reverse engineering. |
| L28 | A model binds its texture by the game's own rule | 02 | **active, owner ruled** | 4,510 models have no material record; 8,738 exports refused for skin expressions | Language-independent specification of the binding plus one reproducible case, from `Modern/tools/npc3d/nsbmd.py`, `RenderCommands.cpp`, `BoneMatrix.h`; then rerun the model corpus and recount refusals. No guessed pairing. |
| L29 | The unidentified families are grouped and counted | 03 | **active, owner ruled** | 30,993 unidentified files, 21,734 unique contents; largest groups `0x01000000` (6,586), `0x02000000` (3,762), `0x04000000` (1,979), `0x03000000` (1,930), `NARC` (1,195), `0x06000000` (1,119) | Group by extension, signature, compression, ancestry and structure, biggest family first; reconcile with the older coverage stats. 39% is not accepted. |
| L30 | All 1,900 sound-effect entries play and export | 03 | **active, owner ruled** | 819 used `se_norm`, 1,081 used `se_btl` records decoded; no play, WAV or MIDI proved | Bind entries to their sequences and banks, render a sample of at least 100, export WAV and MIDI, count refusals by reason, add a ROM-free suite with a synthetic SSAR. Ships in V1.0. |

## 4. Viewer capability contract

Read from source on 2026-12-11 (`src/DqixDesktop/DqixTextureViewer.cs` and the viewer classes it hosts).
"Present" means a control exists in the compiled shell's source. No window has been watched, so every
row is at most `implemented`; nothing here is `compiled-GUI verified`.

### 4.1 Viewers that exist

| Viewer | Where it lives today | Present controls (source evidence) | Missing against the directive | Not applicable, and why |
| --- | --- | --- | --- | --- |
| Textures | section 1, main tab | search, filters (hide sprite/model/map users), selection column, thumbnail column, palette column, grid layout toggle, dark mode, PNG export, batch select | zoom, pan, fit, pixel-accurate 1:1, transparency background choice | frame selection and playback speed (a texture has one image) |
| Sprites / composed 2D | Textures tab, `browseMode` = Sprites | frame list, preview, play, pause, slower, faster, normal, PNG, animated GIF, "select images used by this sprite", "show related sprite" | scrubbing slider, transparency background, frame stepping | palette selection is inherited from the texture page |
| Models | section 4, "3D models" | model list, counts (nodes/shapes/materials), skinned render, pose clip list, play pose, OBJ/glTF export, clip JSON export, thumbnails | orbit, pan, zoom, reset, fit, lighting toggle, wireframe, skeleton display, animation timeline scrub, playback speed, missing-material report | none |
| Animations | no page of its own; inside Models and Player Preview | clip list, play/pause of a pose | dedicated page, timeline, speed, channel inspection table, export controls in one place | none |
| Maps and collision | section 3, "Maps (derived preview)" | map search, map list, tile number, "show original tile", "open matching 3D area", area-variant choice, minimap evidence opening | minimap panel inside the viewer, model visibility toggle, collision visibility toggle, placement inspection, geometry export from the panel | collision simulation is out of scope (directive 12); drawing and export are in scope and missing |
| Audio | "Audio" tab | archive list, row list (codec, duration), play, pause, stop, WAV export, native member export | seek, timeline, volume, repeat, per-row filter, playback position | none |
| Movies | no page; All Files row plus export | description (frames, size, rate, codec), keyframe slice export, frame-table JSON, MP4 export | in-app player page with play/pause/seek/duration/volume; full-window playback review | none |
| Fonts and interface | "Fonts", "Game fonts", "Battle UI" tabs | bank list, glyph sheet, single glyph PNG export | searchable glyph grid, magnification, glyph information, mapping confidence, batch export | none |
| Text / dialogue | "Text" tab | table list, search, typed rows, encoding evidence, UTF-8/JSON/CSV export | language filter, cross-language navigation, original-markup display | none |
| Gameplay databases | "Strings" and "Typed rows" pages | string table list, search, typed row grid, CSV/JSON export | real record tables (L14) | none |
| All Files, archives, packages | "All Files" tab | catalog list, member list, hex view, batch extract, member export, package summary, family filter | sortable columns, back/forward history, open-in-specialist-viewer link, export progress for big batches | none |
| Player preview | "Player Preview" tab | controlled sample list, render, play | equipment and assembly controls (post-V1.0 by owner decision) | character customisation is post-V1.0 (directive 12) |
| Research | "Research" tab | proposals, review, import/export, source investigation | none required by V1.0 | none |

### 4.2 Present everywhere, or not

| Shared control | State |
| --- | --- |
| Search and filter | present in Textures, Maps, Text, All Files, Audio, Research |
| Sorting | present only where a grid supplies it; not audited per viewer |
| Selection counts | present in Textures ("Selected images: N") |
| Back and forward | present inside Research only; not in the asset pages |
| Keyboard navigation | Ctrl+1..6 switch Textures..Symbols; Ctrl+Backspace in text fields; no page-wide list navigation |
| Loading and cancellation states | present (worker status lines, cancel buttons, cancel ack text) |
| Understandable errors | present (named failure text per preview) |
| Persistent preferences | dark mode and grid layout; kept where is not yet verified (must be the workspace, L1/L22) |
| Consistent export confirmation | present (status line names the written files) |

### 4.3 Order this list drives

Phase B (function): collision in the Maps viewer, Animations page, Movies page, model orbit/zoom/lighting/wireframe/skeleton, glyph grid, real gameplay tables, remaining formats.
Phase C (polish and speed): DPI and layout validation, one presentation standard, back/forward, sorting, measured targets in L20, the Models stall in L21.

## 5. Branch and merge state

| Branch | Head | State | Plan |
| --- | --- | --- | --- |
| `csharp-migration` (integration) | this commit | Agent 04 branch, pushed | Carries sections L18, L19, catalog, NARC reader, coverage and the script reader port. This turn merged `v1/02`, `v1/03`, `v1/04` (already an ancestor), `v1/05-multimedia` and `v1/06` into this branch, and hosts the cell view in the Sprites tab. It also owns `src/DqixDesktop/Program.cs` (self-test crash exit and report guard), `src/DqixDesktop/Shell/DqixWindowTheme.cs` (no dark handle on spinners) and the S03 assertion in `Test-DqixAreaScenes.ps1`. |
| `origin/v1/01-infrastructure` | `ab51307` | specs, tests, runtime layout, single-file build | **Merged** at `173d59b` (see §5.28). It also changes the viewer, `Program.cs`, `DqixModelResources` and `DqixMovieTools`, so it is not docs-only. The merge brought 11 unregistered `tests/v1-01/` suites, a converter-file requirement, and a drift refresh. |
| `origin/v1/02-catalog` | `99fbe7e` | merged in `b1a609b` | Cell reader, cell view, pattern attach, and the same-pixel carrier rule. Conflicts resolved by union in `CompileAll2.ps1`, `DqixPreparationStages.ps1` and `dqix-release-files.json`; the viewer kept this branch's cell hosting. |
| `origin/v1/03-census` | `718afdd` | merged in `a8f931d` | No conflicts. |
| `origin/v1/04-shell` | `e25d5d5` | already an ancestor | The audio transport was in this branch before this turn. |
| `origin/v1/05-audio-port` | `a832ea0` | merged in `b04afd4` | — |
| `origin/v1/05-multimedia` | `96d5bb6` | merged in `d313dda` | One file, `DqixAudioInventory.cs` (+6). |
| `origin/v1/06-desktop` | `cee818a` | merged in `3943cf2` | Conflicts: the viewer's capture path (kept the screen capture and the no-picture Models row), the smoke panel list (kept `Texture zoom` and `Selection change` plus the bare-run Models skip), and the helper-drift baseline (regenerated). |
| `master` | `715a28a` | release line | — |
| `dotnet10-compat` | `24484d1` | research | — |
| `gui-consolidation` | `cf1c59d` | merged to origin | — |
| `research/unidentified` | `7f0c996` | research | — |

Order for the one tree: `v1/02` → `v1/03` → `v1/04` → `v1/05-multimedia` → `v1/06` → this branch, because the
viewer file is shared by 02, 04, 05 and 06 and this branch's changes are the smallest set on top.
Every merge step must re-run `Test-DqixNarc.ps1`, `Test-DqixTextureCoverage.ps1` and
`Test-DqixUiSmoke.ps1`, and `Test-DqixVerifiedLeaf.ps1` at the end: NARC member names are now read from
the archive, so a merge that keeps an old placeholder name in a test will fail there and not in the
build. The smoke suite is the only one that looks at what the window draws, so it catches a viewer merge
that binds but paints nothing.

Merge rule: one tree per gate run. No merge while a gate is running.

## 6. Owner decisions needed

Four limits are open. **None is waived and none is approved.** Each one has a short statement with
numbers, the reason the current evidence cannot resolve it, the estimated cost of a fix and what the
user loses, in `v1-owner-limit-decisions.md`.

| Limit | Ledger row | Numbers |
| --- | --- | --- |
| Models whose texture cannot be bound | L9 | 4,510 models with no material record; 1,844 textures unbound |
| Files with no family | L5, L7 | 30,993 files, 21,734 unique contents |
| Sound-effect sequence entries not played or exported | L15 | 1,900 used records (819 `se_norm`, 1,081 `se_btl`) |
| Clean-room acceptance run | L24 | one 20-40 minute preparation, then every viewer by hand |

The reference machine question is settled: see section 1.1.

## 7. How this page is updated

Every agent adds a row or updates a state with its evidence date and the command or file that proves it.
A state may go up only with new evidence. When a claim in an older document changes, add a line to
section 2 and leave the old text in place.

## 5. Numbers from the accepted workspace

Workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-clean\a5bbe96f69256d97\b-251d452f2153`.
Gap of 2026-12-11 02:25. Load at both ends: **no gate, no prepare, no other DQIX process**.

| Quantity | Value | How |
| --- | --- | --- |
| Warm startup, run 1 | **9,578 ms — above the 3,000 ms target** | `-ValidateOnly`, warm cache |
| Warm startup, run 2 | **8,601 ms — above the 3,000 ms target** | same, second run |
| Prepared catalog | **54,147 ms — above the 5,000 ms target** | `-CatalogProbe`, warm cache |

Not yet taken, because no switch measures them: shell interactive, cached search, cached preview,
first uncached preview. D15's older catalog figure was 27,774 ms; this measurement is 54,147 ms on a
different workspace and is the number that stands.

### 5.1 Catalog stage table, 2026-12-11 02:40

Same workspace. **Load: 312 processes on the machine** (a stray PowerShell and a Roslyn compiler
among them), so this run is a **loaded** run and its numbers are not comparable with the quiet
54,147 ms above. `-CatalogProbe` prints each stage:

| Stage | Value | Above 5,000 ms target |
| --- | --- | --- |
| Locating the workspace | under 1 ms | no |
| First paint of the empty page | **322 ms** | no |
| Walk of the workspace | **53,168 ms** for 129,369 files | yes |
| Index and record reads (`Classify`) | **154,753 ms** for 129,369 reads | yes |
| Sort of the resource list | 186 ms | no |
| Tree and list fill | 438 ms | no |
| Whole load | **208,546 ms** | yes |
| Whole probe process | **210,746 ms** | yes |

The classify stage was 74% of that loaded run. The head-read counters then showed why: **74,580
head reads, 49,162 of them PNG, log, JS or JSON files that no content rule can ever name**, and those
reads cost only 54 ms in total. The rest of the classify cost was per-entry string work.

### 5.2 Classify rule fix, loaded runs side by side (2026-12-11 02:55)

Same workspace both times. **Rows: 129,369 before, 129,369 after — the count did not change, so no
resource became undiscoverable.**

| Stage | Before (308 procs) | After (318 procs) | Above 5,000 ms target |
| --- | --- | --- | --- |
| Walk | 34,840 ms | **32,618 ms** | yes (both) |
| Classify | 11,656 ms | **3,838 ms** | no |
| Head reads | 74,580 (54 ms) | **24,899 (5 ms)** | no |
| Sort | 266 ms | 143 ms | no |
| Tree and list fill | 419 ms | 471 ms | no |
| Whole load | 47,188 ms | **37,078 ms** | yes (both) |

Both runs are loaded runs; the machine held 300 or more processes each time. The gain comes from
skipping 49,681 head reads that could never have named a family, and it is measured **under load**.

### 5.3 The walk, fixed by reading the directory once (2026-12-11 03:15)

The old walk asked for each file's facts twice: `File.GetAttributes` and `new FileInfo(path).Length`.
`DirectoryInfo.EnumerateFiles` fills size, time and attributes from the directory read itself, so the
walk now costs one directory enumeration. Rows: **129,369 before, 129,369 after**.

| Stage | Before (318 procs) | After (310 procs) | Above 5,000 ms target |
| --- | --- | --- | --- |
| **Walk** | **32,618 ms** | **4,127 ms** | no longer |
| Classify | 3,838 ms | 4,893 ms | no |
| Head reads | 24,899 (5 ms) | 24,899 (19 ms) | no |
| Sort | 143 ms | 199 ms | no |
| Tree and list fill | 471 ms | 489 ms | no |
| Whole load | 37,078 ms | **9,717 ms** | **yes** |

The walk fell **8 times**, and it is measured **under load**. The catalog is still above its 5,000 ms
target, and classify is now the largest stage.

### 5.4 Startup table, 2026-12-11 03:18 (load: 308 processes, loaded run)

`-StartupProbe` printed each step from process start to a shown section. **Retired 2026-12-12:** it hung
for 400 s with an empty log, and `-PerformanceProbe` replaced it. The table is kept as the last
reading, not as a command to run:

| Step | Value | Above 3,000 ms target |
| --- | --- | --- |
| Process start to probe entry | 220 ms | — |
| Startup open, warm cache | **2,595 ms** | — |
| Window created | **1,856 ms** | — |
| First paint | **2,178 ms** | — |
| All Files section shown (not the list fill) | 268 ms | — |
| Sum of the steps | **7,117 ms** | **yes** |

The 9.6 s warm startup is therefore not one slow loop: it is 2.6 s of startup open, 1.9 s of window
construction and 2.2 s to the first paint. Diagnosis, before any change:
- **Startup open (2,595 ms):** reads the checkpoint, then verifies every catalog input by SHA-256.
  The cost is hashing the manifest files, and hashing is this tool's identity guard. Not changed.
- **Window created (1,856 ms):** the constructor builds every tab and control up front.
- **First paint (2,178 ms):** the first section draws, and it waits for its own content first. That is
  the "window that waits for the catalog before painting" case, and it is the one to attack.

### 5.5 Classify: the rule is not the cost (2026-12-11 03:35, load 303-315 processes)

`-CatalogProbe` now runs the same 129,369 paths through the name rule alone, with no entry objects:
**156 ms**. Head reads: **36 ms**. So the family decision costs about 0.2 s of a 7.9 s load, and the
`classify` line in the stage table is **not** the rule: it is per-entry bookkeeping, including the
stopwatch this instrumentation itself added per entry. That line is therefore not trustworthy until
it is measured cleanly, and no further work goes into the rule.

The name rule no longer lowers the whole path; it takes the extension alone. Rows: **129,369 before
and after**.

### 5.6 No workspace index

### 5.7 Clean phases, and where the classify time really goes (2026-12-11 04:05, load 316 processes)

The stage table now uses two passes with one clock each and no clock inside a measured span.

| Stage | Value |
| --- | --- |
| Walk (directory read, 129,369 files) | 4,610 ms |
| Classify (second pass) | **4,883 ms** |
| Name rule alone, timed outside the load | **104 ms** |
| Head reads | 24,899 costing 257 ms |
| Sort | 108 ms |
| Tree and list fill | 342 ms |
| Whole load | **9,950 ms — above the 5,000 ms target** |

The rule and the head reads are under 500 ms together, so no more work goes into them.

### 5.9 What the classify pass is not (2026-12-11 04:30, load 318 processes)

| Candidate cause | Measured |
| --- | --- |
| The name rule | **97 ms** for 129,369 paths |
| Head reads, I/O | **169 ms**, and **1,565,137 bytes over 24,899 files = 62.9 bytes per file** |
| Garbage collection | 20 gen0, 1 gen1, 0 gen2 collections in the pass |

The open-per-file theory is disproved: an open plus a 64-byte read costs about 7 microseconds here.

### 5.10 CPU time beside wall time (2026-12-11 04:55, load 311-312 processes)

Two runs in the same shape. CPU time is `Process.TotalProcessorTime` at each phase boundary.

| Stage | Run A wall / CPU | Run B wall / CPU |
| --- | --- | --- |
| Walk, 129,369 files | 5,165 / **5,375 ms** | 6,199 / **6,265 ms** |
| Classify, second pass | 5,802 / **5,828 ms** | 7,747 / **7,406 ms** |
| Sort | 223 ms | 501 ms |
| Tree and list fill | 520 ms | 1,064 ms |

CPU time is close to wall time in every stage, so the process is **running**, not waiting in a queue;
the load inflates both. The per-entry work is counted exactly as expected: **name rule calls 129,369,
extension strings 129,363, head reads 24,899, table tests 24,710, dictionary inserts 24,899** — and
the same name rule, timed alone in the same process, is **183 ms**. So the cost is inside the
classify pass but outside the work listed above, and the next step is one timer per block inside
`Classify`, not another theory.

### 5.12 Found it: one file open costs 208 microseconds (2026-12-11 05:20, load 310 processes)

Timer per block inside `Classify`, over two passes of the same entries in one process:

| Block | Count | Time |
| --- | --- | --- |
| Name rule | 258,738 calls | 430 ms |
| Extension | 258,726 strings | 50 ms |
| **Head read (open + 64 bytes)** | **49,798** | **10,375 ms — 208 µs each** |
| Table test | 49,420 | 123 ms |

First pass 5,841 ms, the same pass again 5,223 ms: only 10% cheaper, so this is **not** first-touch
virus scanning. Every open costs about **208 µs**, every time. The earlier `head reads 228 ms` line was
wrong: it truncated each read to whole milliseconds, so almost every read recorded as 0 ms. The block
timer is the number to trust.

The consequence is the design change: the load must open **no asset files**. Head-based labels belong
at selection and preview, cached after they are proved.

### 5.13 The Models capture hang, from a managed stack (2026-12-11 03:18)

Reproduced with `-SelfTest -Models`, then `dotnet-stack report` on the stuck Windows process. Stack
kept at `C:\Users\johnn\Desktop\dqix-release-out\model-stack.txt`.

- **Main thread (0x37A4):** `Thread.Sleep` inside `DqixTextureViewer.PumpUntil`, called from
  `DqixTextureViewer.ModelStep` and `RunSelfTest`. The bounded wait never releases.
- **Worker thread (0x47D8), burning CPU:** `DqixNsbmd.DecodeTexels` → `DqixNsbmd.ReadTex0` →
  `DqixNsbtxLibrary.Index` → `DqixModelResources.TryExternalTexture` → `ResolveBindings` →
  `LoadCore`.
- **No dialog, no paint lock, no GDI frame on the stack.** The dialog fix is not what this path needed.

The cause is a wait whose condition never arrives, because the load worker is still inside texture
decoding and library indexing. Two changes follow: `Index` must be built once per library rather than
once per binding, and `PumpUntil` must fail out with a clear error instead of waiting without end.

### 5.11 Rule: cross-turn comparison

A wall-clock stage number taken under load is **never compared across turns** unless the process
count is within ten. The 9,950 ms and 12,719 ms catalog loads were taken at 316 and 318 processes but
with different work in flight, and are not trended together. The rest of
the classify pass is the `.bin` table test (`DqixTextTableHead.IsTable`) over 23,675 `.bin` files;
that is the next thing to measure, and it is **not** the name rule.

### 5.8 Startup open: hashing against reading (2026-12-11 04:10)

The startup manifests are **158,351,597 bytes** of JSON. Measured with the same files and the same
SHA-256:

| Work | Value |
| --- | --- |
| Reading all manifests | 555 ms |
| Hashing all manifests | **1,780 ms** |
| Startup open total | 2,595 ms |

So about **two thirds of the open is hashing**, and the big records (`stage-textures.json`,
`stage-library.json`, `stage-2d.json`) are hashed **whole** on every start. The identity is accepted
as it stands this turn; a cheaper identity that still catches a real change is open for discussion.

A saved index was considered and rejected. After the walk fix, a full directory read yields path,
size, time and attributes of 129,369 files in **4.1 s**, so validating an index costs about what the
walk costs, and a check of folder write times alone cannot see a file that was touched in place. Do
not add an index without beating these numbers.

### 5.14 One NARC, one parser: coverage and reader agree (2026-12-11 04:12)

The coverage classifier had its own NARC parser, and on the accepted pack `eb0000.chr` it refused the
file while the catalogue reader listed four members. Coverage now runs the reader's test (stamp plus
`0xFFFE` at `0x04`), keeps its own strict chunk arithmetic, and takes the member list from
`NarcReader.Read`. One log, same pack (`eb0000.chr`, 4,480 bytes,
sha256 `6f01b75e8c859c8ffbc16eccec71a87c43097d1058c21a754bf47538e8a28c00`):

| Source | Count | Ancestry | Member SHA-256 |
| --- | --- | --- | --- |
| Coverage tree | 4 | `@system\eb0000.chr/member0` … | 29270ce5…, eda23be4…, 28cc4e23…, 7d3a1803… |
| Reader | 4 | container/member, offsets 136, 216, 556, 804 | same four hashes, same lengths 80, 340, 248, 3,676 |

The coverage Detail is now `VerifiedMemberCount=4`; before the change the same file had no members.

### 5.15 Coverage progress and cancel (2026-12-11 04:12)

`DqixCoverage.Run` prints one line per pack (`Pack 567/3000: UNPACKED\pack1507.chr`) and takes a
`CancellationToken`. The audit script passed `Write-Verbose` as its progress callback, so a normal run
printed nothing at all; it now writes to the host and accepts `-CancelAfterSeconds`.

- 3,000-pack fixture, `-CancelAfterSeconds 2`: stopped at pack 567 after **6.6 s** wall, exit 1, no
  `coverage.csv`, `blockers.csv` or `summary.json`. The operation was canceled; nothing was written.

### 5.16 The `-SelfTest` hang is a GDI+ failure, not the model decoder (2026-12-11 04:11)

A managed stack on the stuck process (`dotnet-stack report`, Windows PID 20592, 76 s and 104 s after
start) shows the main thread inside `Application.OnThreadException` → `Form.ShowDialog`: an invisible
modal box at the off-screen window position, which is the hang. `Program.cs` installed the no-dialog
handler only on `Application.Run`, so `-SelfTest` never reached it.

With `Application.SetUnhandledExceptionMode(ThrowException)` set at the top of `SelfTest`, the same run
prints the real failure and exits:

```
System.Runtime.InteropServices.ExternalException (0x80004005): A generic error occurred in GDI+.
  at System.Drawing.Graphics.FillRectangle(Brush, Rectangle)
  at System.Windows.Forms.SplitContainer.RepaintSplitterRect()
  at System.Windows.Forms.SplitContainer.ResizeSplitContainer()
  ... Control.OnResize ... WndProc ... DqixTextureViewer.RunSelfTest
```

It reproduces with **no** `-Model` argument: the run dies while the window is shown at
`(-20000, -20000)`, before any panel is walked, so no picture is produced. The model decode path is
not the cause of this stop. Next experiment: create the self-test window without a negative screen
position and see whether the splitter repaint still fails.

### 5.17 Known failure at this commit: Test-DqixTextureCoverage (2026-12-11 04:14)

`Test-DqixTextureCoverage.ps1` stops at the first `ProvenanceBindings` assert with
`The property 'Kind' cannot be found on this object` (StrictMode, `$ancestorBindings[0].Kind`), so the
binding list is empty for `nested.bin > inner.bin > image.foo`. It fails the **same way with this
turn's work stashed** at `d4ede6c`, so it is a defect from an earlier commit and not from the NARC
change. It is unfixed.

### 5.18 The self-test window position is not the GDI+ cause (2026-12-11 04:40)

Experiment: `RunSelfTest` showed the window at `(0, 0)` with `Opacity = 0` and `ShowInTaskbar = false`
instead of `(-20000, -20000)`. Same failure, same frame:

```
ExternalException (0x80004005): A generic error occurred in GDI+
  at Graphics.FillRectangle(Brush, Rectangle)
  at SplitContainer.RepaintSplitterRect()
  at SplitContainer.ResizeSplitContainer()   <- during Show, before any panel is walked
```

So the screen position is **not** the cause, and neither is the model decoder. The change was reverted:
no behaviour is kept without a proof. The failure happens while the window builds its controls, so the
next experiment is to build the controls with `CreateControl()` before `Show()` and see whether the
splitter still paints into a half-created window.

### 5.19 NARC member names come from the archive, and that fixed ProvenanceBindings (2026-12-11 04:44)

The reader ignored the name table, so every member was `member<index>`, while coverage's own parser
demanded a `#` placeholder and refused real archives. A NARC member therefore had no name and, more
importantly, no index in the shared-root chain, so `ProvenanceBindings` stayed empty for
`verified.gp1 > decompressed.gpc1 > ev999993200.chr > ev999993200.nsbmd` and the suite stopped at
`The property 'Kind' cannot be found on this object`.

`NarcReader.Read` now walks the BTNF tree (directory offsets, `0xF000` subdirectory codes, per-directory
file ids) and returns the real names. A table that does not parse cleanly leaves every name empty, and
the label is `member<index>` again. `eb0000.chr` now reads:

| Member | Bytes | Offset | SHA-256 |
| --- | --- | --- | --- |
| `eb0000.bcfg` | 80 | 136 | 29270ce5… |
| `eb0000.nsbca` | 340 | 216 | eda23be4… |
| `eb0000.nsbma` | 248 | 556 | 28cc4e23… |
| `eb0000.nsbmd` | 3,676 | 804 | 7d3a1803… |

Coverage lists the same four, with the same bytes and the same hashes. One separator fact for the
merge: coverage composes a NARC child as `container/name`, then normalises the ledger source to
`container\name` and keeps the composed spelling as a source alias. The tests now expect both
spellings in their own places.

### 5.20 Test state after the name fix (2026-12-11 04:47)

| Suite | Result |
| --- | --- |
| `Test-DqixTextureCoverage.ps1` | **PASS: 254 checks** (failed before with `Kind`) |
| `Test-DqixNarc.ps1` | **PASS: 15 checks** |
| `Test-DqixVerifiedLeaf.ps1` | **PASS: 70 assertions** |
| `Test-DqixAreaScenes.ps1` | compiles again, fails `S03 combined native material and UV tracks are attached` — the same assertion fails with this branch's `DqixAreaScenes.cs` stashed, so it is not from the script reader change |
| `Test-DqixSavedSelections.ps1` | **PASS: 115 checks** after the helper-list repair (§5.22) |
| `Test-DqixZoneObjectResources.ps1` | **PASS: 25/25 checks** after the helper-list repair (§5.22) |

`Initialize-DqixSymbolsHelpers.ps1` had no `DqixNarc.cs`, so every suite that used it failed to compile
since the NARC reader landed. It now lists `DqixNarc.cs` and `DqixLzDecompressor.cs`, which the area
reader needs.

### 5.21 The script reader takes its bound from the file (2026-12-11 04:52)

`DqixAreaScenes.ReadScript` now follows Agent 01's rule (`v1/01-infrastructure`, `d9947f3`):

- a declared count is accepted only when `count * 4` fits between offset 16 and the end of the file;
  the refusal names the count, the file size and the largest count that would fit;
- the file is read raw first, and an LZ10 or LZ11 wrapper is tried only after a raw failure, only when
  the declared decoded size is 32 bytes to 8 MiB and differs from the stored length; both reasons are
  reported when both fail.

Probe on synthetic scripts (Release helper set, this branch):

| Case | Result |
| --- | --- |
| 16 instructions, first word `0x10` (looks like an LZ10 stamp) | 16 instructions, read raw |
| the same bytes in a literal-block LZ10 wrapper | 16 instructions after expansion |
| declared count 9,999,999 in a 64-byte file | refused: `Declared scene count 9999999 does not fit in 64 bytes (largest fitting count 12).` |
| 40 instructions, count equal to the file bound | 40 instructions |

### 5.22 The two short helper lists and the `CreateControl()` experiment (2026-12-11 15:55)

`Test-DqixSavedSelections.ps1` and `Test-DqixZoneObjectResources.ps1` compiled a list that stopped
before the Models and Player Preview helpers, so `Add-Type` stopped at `DqixPlayerPreviewBrowser`. Both
lists now bind the same player-preview tail the other suites use. Measured on this branch:

| Suite | Result |
| --- | --- |
| `Test-DqixSavedSelections.ps1` | **PASS: 115 passed, 0 failed** |
| `Test-DqixZoneObjectResources.ps1` | **PASS: 25/25** |

Experiment: `RunSelfTest` now calls `CreateControl()` before `Show()`, so every control handle exists
before the window is shown (this file is the .NET port only; the PowerShell-bound root copy has no
self-test). Release build `C:/Users/johnn/AppData/Local/Temp/dqix-build-check`, 8 warnings, **0 errors**.

The splitter stop is **gone**. Same command as before, accepted workspace
(`a5bbe96f69256d97`), exit **0**, and the run now writes pictures `01-library`, `02-texture`, `03-maps`,
`04-audio`, `05-all-files`. Before this change the same command produced **0** pictures.

The run then stops at the **Models window capture** (`06-models.png` is not written, no report file):

```
System.InvalidOperationException: Visual Style handle creation operation did not succeed.
  at System.Windows.Forms.VisualStyles.VisualStyleRenderer.OpenThemeData(HWND, String)
  at System.Windows.Forms.VisualStyles.VisualStyleRenderer.DrawBackground(HDC, Rectangle, Rectangle, HWND)
  at System.Windows.Forms.UpDownBase.OnPaint(PaintEventArgs)
  at System.Windows.Forms.Control.OnPrint(PaintEventArgs)      <- WM_PRINTCLIENT from DrawToBitmap
```

This is a new, different stop: a `NumericUpDown` spinner is asked to paint into a bitmap through
`WM_PRINTCLIENT`, and the theme handle for that window cannot be opened. This is a forced paint of a
control the theme has not dressed, not a layout or splitter fault. The exception text comes from the
process's own handler (`ThrowException` in `SelfTest`), so no stack sample was needed.

`RunSelfTest` exists only in the port, so the reviewed port diff grew by the 3 new lines (2,062 →
2,065 in the same 91 hunks). `tests/workbench/helper-port-drift.json` was refreshed with
`-EmitBaseline` in this commit; only the `DqixTextureViewer.cs` row changed.

Two ways out, for the owner to pick (no further work on this window until then):

1. **Capture the whole window** with `PrintWindow` (or a screen `BitBlt` of the window rectangle), so no
   control on an unselected tab is asked to paint into a bitmap.
2. **Keep `DrawToBitmap`** and skip child controls whose handle is not created in `CaptureControl`,
   and list each skipped control in the step detail, so a skip is reported and never counted as a pass.

### 5.23 The self-test runs to a report; the spinner's dark theme was the crash (2026-12-11 09:10)

Owner picked way 2. Work and measurements on the Release build in
`C:/Users/johnn/AppData/Local/Temp/dqix-build-check`, accepted workspace (`a5bbe96f69256d97`):

| Change | Result |
| --- | --- |
| `-SelfTest` crash leaves a report and exits 1 | measured: `APP_EXIT=1`, `report.txt` written with the exception |
| Report missing counts as failure | guard added before the success return |
| `Capture` hides one spinner at a time and names the one that lets the print finish | in place; **no skip occurred** in the run below, so the skip text is unproven |
| `-SelfTest` full run | **44 pictures**, one report, exit 1; every panel and library section PASS except `Models (texture binding)` |

The stop was **not** in the capture. The Models tab paints its spinner on screen, and the spinner's own
`OnPaint` threw the theme exception. `DqixWindowTheme.ApplyToControlTree` had put the dark theme handle
on `NumericUpDown`; uxtheme has no dark spin class, so `OpenThemeData` fails. The spinner is now left
out of that list and keeps the system colours, which the dark-theme note already recorded as its
behaviour. `Test-DqixDarkMode.ps1`: **PASS 33 assertions**.

Remaining self-test failure, now visible because the run completes: `Models (texture binding)` reports
`3 part(s), 0 with a texture, 0 flat` without a `-Model` argument. The step is unchanged; it is not a
capture problem.

### 5.24 The S03 assertion was wrong, the scene was right (2026-12-11 09:03)

Probe on `UNPACKED/data/data/map/S03.amdj` (this branch, Release helpers): `ColorTracks=1`,
`UVTracks=5`, 54 states. The one pattern state is `Mat_s03m00fir_` and it carries **no** material
track; the single nsbma track is on `Mat_s03m00lgt01_` (73 frames) and the nsbta tracks start on
`Mat_s03m00wtr01_`. The old assertion selected the first pattern state and then required a colour
track on it, so it could never pass on this data.

Agent 02's single attach path `DqixModelPatternAttach.Attach` (`origin/v1/02-catalog`,
`DqixModelResources.cs`) attaches pattern clips and their keys to a mesh; it carries no UV or colour
track, so it is not involved in this failure. Nothing was taken from that branch.

The assertion now checks the counts, the part name that carries each track, the track's display name
and the nsbma frame count. A 16-byte track name has no terminator, so its display name ends in `-`
while the part keeps the exact native name; both are asserted. `Test-DqixAreaScenes.ps1`: **PASS 59
area scene checks**.

`Test-DqixDarkMode.ps1` also had a short helper list and stopped at `NarcReader`; it now binds
`DqixNarc.cs` and `DqixLzDecompressor.cs`.

### 5.25 A skip is named, not a pass; the NARC stamp branch and the `.dat` walk landed (2026-12-11 09:43)

Machine load at every number below: 302 processes, 2026-12-11 09:43–09:54. Build: Release, 9 warnings,
0 errors. Workspace: accepted `a5bbe96f69256d97` (`b-251d452f2153`).

| Run | Result |
| --- | --- |
| `-SelfTest` bare (no `-Model`) | exit 0, **43 pictures**, one report; `Models (texture binding)` row is `SKIP` and reads `not run: no -Model argument was given, so the tab opened no model`; `Skipped steps` lists that one name; `Result: PASS - 43 passed, 0 failed, 1 skipped` |
| `-SelfTest -Model ev001_kenhikari.nsbmd` | exit 1, `Result: FAIL (1) - 43 passed, 1 failed, 0 skipped`; the model step ran (`opened ev001_kenhikari.nsbmd; 13 part(s), 0 with a texture`) |
| `Test-DqixUiSmoke.ps1` bare, on the Release build | **PASS 30**; the suite now checks the `SKIP` row, its reason and the skipped-steps list instead of a Models pass, and leaves the Models pass check to the `-Model` branch |
| `Test-DqixNarc.ps1` | **PASS 15** |
| `Test-DqixAssetContainers.ps1` | **PASS 28** (the helper list now binds `DqixNarc.cs`; `ReadPac` needs it) |
| `Test-DqixHelperDrift.ps1` | **PASS 18**, record refreshed (`DqixTextureViewer.cs` 2,137 lines in 91 hunks, `ef6d8d0b…`) |

A step now carries `Skipped` beside `Passed`. It is counted on its own, printed as `SKIP`, never as
`PASS`, and its name appears under `Skipped steps`. The bare run is a serviceable run, but the model
path is not proven by it, and the report says so in one line.

Agent 01's two items are now in this tree:

1. **`NARC` stamp branch.** `DqixGraphics.ReadPac` already sent a NARC-stamped file to `NarcReader`; this
   turn completes the row. `NarcMember` now carries `NameBytes` and `RecordOffset`, and the `ReadPac` row
   fills `NameBytes`, absolute `DataOffset`, `Stride` and `Unknown` like a PAC row. `DqixCoverage` writes
   `RawNameBytesBase64` at the name's own length, never padded to 64. Probe over every `.pac` in the
   accepted workspace: **126 files, 682 members, 0 refusals**; the three NARCs are `event_lv5\inevent.pac`
   2, `scenario\flditem.pac` 126 and `tmap\param.pac` 13 — **141 members**. The three `.dat` archives read
   with no change: 14, 14 and 53 records.
2. **The script walk.** `tests/v1-01/Measure-DqixScriptOpcodeCensus.ps1` is taken from
   `v1/01-infrastructure` `e1d9b56`. A `.dat` is tried as a PAC first and each member is read as a script.
   Measured here: `.bin split: total 161, script 155, text 0, opaque 6`; `.dat split: containers 3,
   member scripts 81`; `script files parsed: 1806, instructions: 64317`; `refusals by name: 6` (the six
   named tables: `mapname.bin`, `fd_me.bin`, `fd_s7.bin`, `fi_me.bin`, `fi_s7.bin`, `mons_dmy.bin`).

The `-Model` run still fails, and the cause is in the opened-file path, not in the capture: a file opened
with `-Model` is registered as a loose context, and `RegisterLooseModel` attaches no clips and no
textures ("its siblings are only linked when the catalog has them"). So `TexturedMaterials` is 0 for any
`-Model` file, and the step's `textured > 0` condition cannot pass that way. That is the remaining
defect; no guess was made to turn it green.

### 5.26 An opened model binds its own TEX0, the cell view is hosted, and the five V1 branches are merged (2026-12-11 11:23)

Machine load at every number below: 302 processes, 2026-12-11 10:20-11:23. Build: Release, 10 warnings,
0 errors. Workspace: accepted `a5bbe96f69256d97` (`b-251d452f2153`).

**The opened-model fix.** The previous diagnosis was incomplete: the accepted workspace has **0**
occurrence rows whose `ReplacementMetadata` names an `.nsbmd`, so a loose context has no admitted source
row to match, and the model's own TEX0 was never used. `ResolveBindings` now has a loose branch: it
decodes the exactly-one texture and palette each native material names, from the same hash-checked bytes,
and binds those pixels. No library PNG is compared, because the library holds no row for that file.

| Run | Result |
| --- | --- |
| `-SelfTest -Model ev001_kenhikari.nsbmd` (before) | exit 1, 43 passed, 1 failed; `13 part(s), 0 with a texture` |
| `-SelfTest -Model` same file (after) | exit 0, **46 passed, 0 failed, 0 skipped**; `13 part(s), 13 with a texture`; render `06-models-render.png` viewed: the sparkle model is drawn with its own texture |
| model index in that run | **8,789 context(s)**, rebuilt in **34.7 s** and saved (v1/06's disk cache) |

**The sprite view.** `DqixNitroCellView.cs` is in the tree, and the Sprites tab hosts it. A `Cell bank`
box lists the workspace's `.NCER` files on first open; a package is bound only when it holds exactly one
`.NCGR`, `.NCLR` and `.NANR`, and the control gets `Bind` then `ShowFrame(sequence, 0)`. `Test-DqixNitroCell.ps1`
is **PASS 352** (it also proves the control's frame, refusal and pixel behaviour on the real `titleget`
package). The combo selection itself was **not clicked in a window**, so the host path is compiled and
the control is proven, but the click is unverified. `Step()` is not on a timer: the window shows frame 0.

**The merge.** `v1/02` (19b0130, then tip 99fbe7e), `v1/03`, `v1/04` (already an ancestor),
`v1/05-multimedia`, `v1/06` were merged in the owner's order into `csharp-migration`. The three suites
were run after each step (load 302 throughout):

| Step | NARC | Texture coverage | UI smoke |
| --- | --- | --- | --- |
| before merge (df7b163) | 15 | 254 | 30 |
| `v1/02` 0436cbe | 15 | 254 | 30 |
| `v1/03` a8f931d | 15 | 254 | 30 |
| `v1/04` (no-op) | 15 | 254 | 30 |
| `v1/05-multimedia` d313dda | 15 | 254 | 30 |
| `v1/06` 3943cf2 | 15 | 254 | **69** |
| `v1/02` tip b1a609b | 15 | 254 | **69** |

Final-tree suites: `Test-DqixVerifiedLeaf.ps1` **70**, `Test-DqixNitroCell.ps1` **352**,
`Test-DqixAssetContainers.ps1` **28**, `Test-DqixPreparationIncremental.ps1` **403**,
`Test-DqixTestRegistry.ps1` **2,541 (218 scripts, 130 gate suites, 2 unverified)**,
`Test-DqixHelperDrift.ps1` **18** with the record regenerated (`DqixTextureViewer.cs` now 2,615 differing
line(s) in 139 hunks, `492c90dd…`).

Merge decisions that need to be known:

1. `v1/06` replaced the whole-window Models picture with a named skip; that is kept. The Model step still
   waits 120 s for the index (this branch's bound), not the branch's 900 s.
2. The smoke panel list takes `Texture zoom` and `Selection change` from `v1/06` and keeps this branch's
   bare-run Models skip. Its render picture check moved into the `-Model` branch, because a named skip
   produces no render.
3. `ZoomTools` keeps this branch's named controls (`TextureZoom`, `TextureFit`, `TextureToOneToOne`,
   `TexturePadding`) and takes `v1/06`'s out-parameter so the zoom box follows a restored section.
4. `CompileAll2.ps1`, `DqixPreparationStages.ps1` and `dqix-release-files.json` were resolved as unions,
   so `DqixNarc.cs`, `DqixAreaModelManifest.cs`, the collision helpers and `DqixNitroCellView.cs` are all
   listed once.

Remaining defects: the cell view shows frame 0 only and its combo was not clicked; the capture
trial-hide path is still unproven (no skip occurred in any run); the `-Model` smoke run was stopped by the
295 s command bound, so only the `-Model` self-test covers that branch. `v1/01-infrastructure` is at
`ab51307` (one commit past the copied census script); it carries docs and tests only and is not merged.

### 5.27 The ROM-free release gate found three defects the merge left behind (2026-12-11 18:54)

Machine load: 301-302 processes, 2026-12-11 12:00-18:54. Workspace: accepted `a5bbe96f69256d97`
(`b-251d452f2153`). Build: Release, 10 warnings, 0 errors.

The gate was run on the merged tree for the first time, and it failed three times before it passed.

**1. `DqixGameplayGrid.ShowRows(rows, cap)` ignored `cap`.** The hard limit was 20,000, so a 20,000-row
request with `cap` 400 showed 20,000 rows and `Test-DqixWorkers.ps1` failed on "the grid takes the large
row set". The cap is now stored beside the loaded rows (`viewCap`, clamped to 20,000) so the family and
search rebuilds keep it. `Test-DqixWorkers.ps1` **PASS 32**.

**2. 25 scripts compile `DqixGraphics.cs` without `DqixNarc.cs`.** `DqixGraphics` now calls `NarcReader`
in `IsNarc`/`Read`, so every one of those lists failed to compile; `Test-DqixGraphicsAdmission.ps1` failed
on the first. `DqixNarc.cs` was added to each list (single-path calls became two paths).

**3. Lists that compile `DqixModelResources.cs` missed `DqixAreaModelManifest.cs`, `DqixLzDecompressor.cs`,
and the lists with the viewer or the browser missed `DqixNitroCell.cs` and `DqixNitroCellView.cs`.**
`DqixModelResources` references the manifest type and the decompressor, and `DqixAllFilesBrowser` reads
`DqixNitroResource`. The missing files were added to the helper lists the suites use, and to
`Initialize-DqixSymbolsHelpers.ps1` / `Initialize-DqixViewerStartup.ps1`. A blanket insertion into the
application-only list in `DqixPreparationStages.ps1` was reverted: that list may only name
release-allowlisted files, and `DqixAreaModelManifest.cs` is not in `dqix-release-files.json`.

| Run (accepted workspace where a workspace is read) | Result |
| --- | --- |
| `Test-DqixPublicReadiness.ps1` before the fixes | failed at GraphicsAdmission, then PreviewBackground, then PreparationIncremental |
| `Test-DqixPreparationIncremental.ps1` after the revert | **PASS 403** |
| `Test-DqixFonts.ps1` | **PASS 566** |
| `Test-DqixPreviewBackground.ps1` | **PASS 92** |
| `Test-DqixWorkers.ps1` | **PASS 32** |
| `Test-DqixGraphicsAdmission.ps1` | **PASS 17** |
| `Test-DqixPublicReadiness.ps1` final | **exit 0, all 130 ROM-free suites**; registry report **2,541 checks (218 scripts, 130 gate suites, 2 unverified)**; 1 skip: `Test-DqixObg.ps1` cannot read the research CSV outside the repo |
| final-tree `Test-DqixNarc.ps1` / `Test-DqixTextureCoverage.ps1` / `Test-DqixUiSmoke.ps1 -Workspace ws-clean` | **15 / 254 / 69** |
| `Test-DqixHelperDrift.ps1` | **PASS 18**, record unchanged (2,615 line(s) in 139 hunks for the viewer) |

Remaining defect from this pass: `dqix-release-files.json` does not list `DqixAreaModelManifest.cs`, yet
`CompileAll2.ps1` and the viewer compile it. The gate does not check that pairing, so a packaged release
built from that JSON alone would miss the file. This is recorded, not fixed, because the release set is
the owner's list.

### 5.28 The cell view is driven from the self-test, v1/01 is merged, and the release list is complete (2026-12-11 20:10)

Machine load: 301-303 processes, 2026-12-11 18:54-20:10. Workspace: accepted `a5bbe96f69256d97`
(`b-251d452f2153`). Build: Release, 10 warnings, 0 errors. Branch: `csharp-migration`.

**1. The cell view in a running window, without a mouse.** `RunSelfTest` now has a `Cell view` step. It
opens Sprites, calls `LoadCellBanks`, chooses the first combo item whose package holds exactly one
NCGR/NCLR/NANR, and lets the combo's own `SelectedIndexChanged` call `ShowCellBank`. It waits for frame
0, reads the control's composed bitmap through its private `picture` field, and compares that bitmap's
size with the NCER entry it decodes independently. It also counts opaque pixels and saves
`02c-cell-view.png`. `Test-DqixUiSmoke.ps1` asserts the row's bank name, the composed size and pixel
count, the saved picture, and that the picture differs from the other panels.

| Run (accepted workspace) | Result |
| --- | --- |
| direct `-SelfTest` | `Cell view PASS chose TEXTURE_2D\pac\d0000069\entry_00002\inst_obj.NCER (1 of 138 bank(s)); frame 0 shows cell 0, 16x16 pixel(s), 92 opaque pixel(s) composed in the control's 16x16 picture` |
| the saved picture, viewed | a yellow cell on the dark surface, with its caption; not a text-only control |
| `Test-DqixUiSmoke.ps1 -Workspace ws-clean` | **74 assertions**, 10 panel pictures, 22 workspace pairs, **186 s** |
| `Test-DqixUiSmoke.ps1 ... -Model ev001_kenhikari.nsbmd` | **77 assertions**, exit 0, **176 s**, 13 of 13 parts textured |

**2. The `-Model` branch had a real failure, and its check was wrong.** The first full `-Model` run
failed `06-models-render.png is saved and not empty`: the render is real but only **2,437 bytes**,
because a small model on a dark floor compresses below the old 5,000-byte threshold. The check now reads
the PNG: it must be **256x192** and hold **8 or more** sampled colours. The observed picture is 256x192
with **27** colours, and the -Model run passes.

**3. `v1/01-infrastructure` merged at `ab51307` (`173d59b`).** The owner's description was "docs and
tests only"; the branch also carries the runtime layout, the single-file build and model-converter
resolution. Conflicts: `Program.cs` (kept the self-test exception guard and took `Open(args, true)`),
`DqixMovieTools.cs` (kept the one-argument and cancel overloads over v1/01's staged-part body; one
`ExportMp4` overload was duplicated and one name `ffmpeg` was missing), `RELEASE_NOTES.md` (kept this
branch's current notes plus a single-file section), and the opcode census script (took v1/01's
233-line version). Suites after the merge:

| Suite | Result |
| --- | --- |
| `Test-DqixNarc.ps1` | **15** (1.3 s) |
| `Test-DqixTextureCoverage.ps1` | **254** (4.9 s) |
| `Test-DqixUiSmoke.ps1` | **74** (186 s) |

What the merge broke, and the fix:

1. `DqixModelResources` now requires a converter file in its constructor. `Test-DqixDarkMode.ps1` and
   `Test-DqixThumbnailShutdown.ps1` build model options for theming and thumbnails only, so each now
   names a placeholder file that no conversion reads. DarkMode **33**, ThumbnailShutdown **63**.
2. The merged viewer references the player-preview and movie helpers; two thumbnail suites compiled
   without them. Their lists now carry the canonical helper set (17 + 12 files added).
3. `Test-DqixTestRegistry.ps1` found **11** `tests/v1-01/Test-Dqix*.ps1` scripts v1/01 shipped without
   a registry row. They are registered as `unverified` with the blocker that they never ran on this
   branch. Registry now **2,637 checks, 230 scripts, 130 gate suites, 14 unverified**.
4. The helper-drift record was stale after the merge and the new cell step: `DqixTextureViewer.cs` is
   now **2,716 differing line(s) in 141 hunks**, hash `16da6bf2…`; the record is regenerated and
   `Test-DqixHelperDrift.ps1` passes its **18** checks.

**4. The release-file gap is closed.** `DqixAreaModelManifest.cs` is in `dqix-release-files.json` and
classified application-only in `DqixPreparationStages.ps1`, because no preparation stage reads it
(`Test-DqixPreparationIncremental.ps1` **404**). `Test-DqixReleaseSafety.ps1` now asserts the two
counts: **90** root `.cs` files the desktop project compiles = **80** shipped + **3** `Test-*.cs` + **7**
analysis-only helpers (`DqixAdditiveCohort`, `DqixContactSheet`, `DqixContextRefinement20261012`,
`DqixCoverage`, `DqixSymbolNativeAudit`, `DqixTextureGapAnalysis`, `DqixTextureRoundTrip`); any other
unshipped helper fails the gate. ReleaseSafety **113** checks (6.4 s).

**5. The capture trial-hide case is named and unproven.** `Test-DqixCaptureTrialHide.ps1` checks five
source facts (the skip list, the visible handled spinners, the one-at-a-time hide, the named skip text,
the throw when nothing helps) and prints `UNPROVEN`. Its registry row is `unverified`, `Gate: false`,
with the precondition: `DrawWindow` must throw while printing, with a visible `UpDownBase` spinner. No
argument or hook produces that throw, and every capture so far painted on the first try.

**Gate after all of it:** `Test-DqixPublicReadiness.ps1` **exit 0**, all **130** ROM-free suites, one
skip (`Test-DqixObg.ps1` cannot read the research CSV outside the repo).

Branch heads: `csharp-migration` **9fa8023**; `v1/02-catalog` **e8820f6** is **not merged** (Agent 02 is
still working, by the owner's instruction); `v1/03-census` 718afdd, `v1/04-shell` e25d5d5,
`v1/05-multimedia` 96d5bb6, `v1/06-desktop` cee818a are merged; `v1/01-infrastructure` ab51307 is now
merged.

### 5.29 v1/02 is merged, the two media sections are reachable, and the model index cache was lying (2026-12-11 23:40)

**1. `v1/02-catalog` `08e5bfb` is merged** (`c81f81a`), without its `DqixTextureViewer.cs` or
`DqixNitroCellView.cs` (Agent 02 says both are stale there). The helper-list conflict kept this side's
superset. Loose own-TEX0 binding and area-archive binding both survive. After the merge: NARC **15**
(0.9 s), TextureCoverage **254** (3.6 s), UI smoke pass (183 s), gate **exit 0** with 130 suites,
**2,637** registry checks and one named skip (`Test-DqixObg.ps1`).

**2. The 11 `v1/01` suites got their first real run.** Ten now pass with receipts; one stays
`unverified`:

| Suite | Result |
| --- | --- |
| `Test-DqixAdopt.ps1` | checks 20 failed 0; the real workspace was not adopted |
| `Test-DqixExtractionBase.ps1` | checks 10 failed 0 |
| `Test-DqixLauncherRecovery.ps1` | checks 8 failed 0 |
| `Test-DqixMovieOneFile.ps1` | checks 15 failed 0; MP4 6,904,431 B, 99.67 s, export+playback 7,000 ms, 45 frames painted |
| `Test-DqixMovieStaging.ps1` | checks 13 failed 0 (stub answers the capability probe; real `.mods`) |
| `Test-DqixNarcBtp0.ps1` | 12 checks, exit 0, `-Unpacked` from `b-251d452f2153` |
| `Test-DqixNoTempExtraction.ps1` | checks 3 failed 0 |
| `Test-DqixRuntimeLayout.ps1` | 30 checks, exit 0 (failed first on the LocalAppData cache) |
| `Test-DqixSingleFile.ps1` | exit 0, three launches from an empty folder |
| `Test-DqixSingleFileLaunch.ps1` | checks 20 failed 0 in 4,492 ms |
| `Test-DqixWorkspaceContract.ps1` | **unverified**: 51 checks passed, then the settings folder check failed |

The single-file suites run against `artifacts\DQIXAssetExplorer.exe` (136,742,912 bytes), built by
`Build-DqixSingleFile.ps1` on this tree. `Test-DqixMovieStaging.ps1` and `Test-DqixMovieOneFile.ps1`
now take the movie path as a parameter and find it under the accepted workspace; their hard-coded
`dqix-ws-nops2` path does not exist on this machine.

**3. Two real defects were found by the runs and fixed.**

- `DqixModelIndexCache` wrote the model index to `LocalAppData`, which `Test-DqixRuntimeLayout.ps1`
  has forbidden since v1/01. It now writes to `<workspace>\Cache\ModelIndex`.
- The index footer ended the file with a newline, but `Read` looked for the footer after the **last**
  newline, so the footer was always empty and every run rejected the cache and rebuilt it. Measured on
  the integrated tree: **39.1 s** rebuild (run 1) and **32.6 s** again (run 2, cached file present,
  8,789 contexts). After the fix: **1.4 s from the saved index**; the whole self-test fell from 178 s
  and 144 s to **111 s**, 47 passed / 0 failed / 0 skipped, 13 of 13 parts textured.

**4. Animations and Movies are reachable.** `Shell/AnimationsPage.cs` and `Shell/MoviesPage.cs` were in
the tree since v1/04 but no tab, nav entry or menu item hosted them. They are now ordinary tabs
(`AnimationsTab`, `MoviesTab`), nav rows under a **Media** family, and Navigate menu items. A tab click
scans once. `SectionCheck` fails a media name whose page is not in its tab, and the self-test now
reports all **12** sections PASS; UI smoke adds one assertion per media section.

**5. Still open.** `Test-DqixWorkspaceContract.ps1` cannot pass on the accepted workspace: the contract
maps legacy `Settings` to a workspace-level `preferences` folder and writes a flat name, but the
accepted workspace keeps `preferences` inside `VIEWER_USER_DATA`. A nested map is not expressible and
the read-only workspace was not changed. Collision has no panel of its own; the Maps geometry export
writes the area `.col2` as a separate OBJ and its line says the surface is not decoded.

**Next cycles.** GUI-02–04: cross-link identity between Maps/Models/Animations (an area's model and
clip in one view), Sprites cell bank browsing beyond one bank, Movies page still needs a real FFmpeg
probe line in the status. PERF-02: the index build itself is still 33–39 s on a cold workspace; the
file list is 8,790 sources and a narrower first pass (area archives first) would cut it. QA-01:
machine-load noise, repeat timings. QA-02: reuse the accepted workspace; one unverified suite above.
