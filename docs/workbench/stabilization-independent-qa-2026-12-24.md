# Stabilization independent QA — Agent 4, Phase 4 (2026-12-24)

Read-only QA on the latest integration head. No product files were edited. No GUI window was opened.
No executable was built. ROM-derived data stays outside the repository under `J:/q4-stabilization-qa/`.

Reviewed head: `072647399bf2f2b34692d6400027d62185f7f1a9` on `gitlab-dqix` `release/v1.0-integration`
(merge of `a7cab42` `work/v1-model-browser-layout`).
`origin/release/v1.0-integration` still points at `a3340cb8192bce98b395579456d0bff37c27de01`.
Worktree and branch: `work/q4-stabilization-qa`, created from `0726473`.
Workspace copy: `J:/q4-coverage/ws-copy/b-0cf8eb52468f` (accepted copy; legacy layout, no `workspace.json`).
ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, read-only, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
Headless binary used for timing: `C:/ci/artifacts/DQIXAssetExplorer-281adb4bcdbc.exe`,
version `0.8.0+281adb4bcdbc.281adb4bcdbc3d38184ea8e877fbff784e6f3295`, SHA-256
`f2ba7ef7be4fcf66d6a029a23629deff6a02372d658b1d5716c3dd5f746e1185`.
This binary is from `281adb4`, not from `0726473`; no portable exe exists for `0726473` yet.

Result labels used below: **Automated** = real PowerShell tests or export scripts run at `0726473`;
**Headless** = `-PerformanceProbe` / `-Version` with no window; **Manual** = observed with a GUI window.
No manual result exists in this half.

## Completed

- Checked both remotes and created `work/q4-stabilization-qa` at `0726473`; kept product code read-only.
- Read pipeline `#586` (IID `586`, global id `3243860534`, SHA `281adb4`) trace and artifacts.
- Read pipeline `#588` (IID `588`, global id `3244929452`, SHA `0726473`) jobs, trace, gate archive and JUnit.
- Confirmed the 149 vs 151 suite difference from git history, the gate list and `tests/registry.json`.
- Ran exports at `0726473` on the J: copy:
  - Map scene `C01M14` (`Invoke-DqixMapSceneExport.ps1 -InProcess`).
  - Package common-format ZIP proofs (2 rows: `fat:41`, `fat:42`).
  - Model samples, all 6 defaults (`Export-DqixModelSamples.ps1`).
  - Coverage-completion proof for 6 family rows (battle-action, collision, event-script, script, unknown, font).
  - Fresh data-table export for `itemdt_a_de.nat` with `DqixNatPreviewPanel`.
  - Fresh texture-member PNG for `bg_bt.bnsc` with `DqixTextureMemberPreviewPanel`.
- Wrote and ran an independent verifier (`verify-exports.mjs`): **Automated**, 307 checks passed, 0 failed.
  Log: `J:/q4-stabilization-qa/logs/verify-exports.log`; summary:
  `J:/q4-stabilization-qa/proofs/independent-verification.json`.
- Ran containment and cancellation checks (see Verified).
- Measured headless startup and responsiveness with an idle machine (see Measurements).
- Wrote this report on `work/q4-stabilization-qa`; no production files touched.

## Verified

### 1. Pipeline and suite count (Automated / artifact inspection)

- **151 is correct.** At `0726473`:
  - `scripts/Test-DqixPublicReadiness.ps1` lists **151** suites.
  - `tests/registry.json` has **286** tests; **151** have `Gate: true`.
  - The gate list and the registry gate names match one-to-one (no extra or missing names).
  - At `a4e56ba` (when the pin was set to `149`) the gate list had 149 entries.
  - `git diff a4e56ba..0726473 -- scripts/Test-DqixPublicReadiness.ps1` adds only two entries:
    `Test-DqixExportMenu.ps1` (fe3670d) and `Test-DqixPlayerStage0Assembly.ps1` (c433b07).
  - Therefore the stale value is `ExpectedSuiteCount = 149` in `ci/Run-DqixPipeline.ps1` line 74.
    The comment block above the pin is also stale. Master (Agent 1) owns this fix.
- Pipeline `#586` (`281adb4`):
  - Jobs: `docs:check` success, `smoke:runner` success, `validate:repository` success,
    `build:desktop` success, `test:rom-free-gate` failed, `package:portable` skipped,
    `build:linux-portable` manual.
  - Gate summary: `gate FAIL: exit 0, 151 suite result(s), 0 failed suite(s), 14 skip report(s)`.
    The gate itself passed 151 suites with 0 failures. The pipeline failed only on the pin error:
    `the gate ran 151 suites, the pipeline pins 149`.
  - Evidence: `J:/q4-stabilization-qa/pipeline-586/artifacts/dist/gate-summary.txt`.
- Pipeline `#588` (`0726473`):
  - Jobs: `docs:check` success, `smoke:runner` success, `validate:repository` success,
    `build:desktop` success, `test:rom-free-gate` failed, `package:portable` skipped,
    `build:linux-portable` manual.
  - Gate summary: `gate FAIL: exit 1, 139 suite result(s), 1 failed suite(s), 14 skip report(s)`.
  - JUnit shows the failed testcase is `Test-DqixViewerStartup.ps1` with message `exit code 2`
    and body `60 startup assertions passed: C:\Users\johnn\AppData\Local\Temp\dqix-t\vs\r37551191`.
    JUnit totals: tests=147, failures=1, errors=0, skipped=12.
  - Pipeline `#588` stopped before the 151-suite pin check. The stale pin remains a blocker.
  - Local rerun of `scripts/Test-DqixViewerStartup.ps1` at `0726473` passed: 60 assertions,
    exit 0. The runner failure did not reproduce in one local run.
  - Gate summary's "First failing line" quotes `Exception calling "Load" ... Kind: wrong`.
    That line is an expected negative-test print from `Test-DqixAllFilesPage.ps1`, not the
    `Test-DqixViewerStartup.ps1` failure. This is a misleading diagnostic (see Defects).
  - Evidence: `J:/q4-stabilization-qa/pipeline-588/artifacts/dist/gate-summary.txt`,
    `J:/q4-stabilization-qa/pipeline-588/junit.xml`.
- Skip reports are not passes.
  - `#586` has 14 skip reports from 12 suites: `Test-DqixPreviewBackground`,
    `Test-DqixSymbolNativeAudit`, `Test-DqixOptionalFonts`, `Test-DqixFontSealedExport`,
    `Test-DqixMapGeometryContract` (2), `Test-DqixGpcVerifier`, `Test-DqixObg`,
    `Test-DqixOverlayEvidence`, `Test-DqixPlayerPreviewRealSample`,
    `Test-DqixPlayerPreviewWorkspaceInventory`, `Test-DqixTextureCoverage` (2),
    `Test-DqixTextureEvidence`.

### 2. Actual exported files and source matching (Automated)

Independent verifier result: **307 pass, 0 fail** across models, map, packages, coverage outputs,
data-table outputs, texture-member PNG, ledger totals and workspace layout.
Source hashes were compared with the workspace `TEXTURE_EXPORT/files.csv` and the coverage ledger.

- **Models — 6 samples, all OBJ, glTF 2.0, GLB 2.0 and PNG files opened and parsed.**
  Each OBJ vertex/face index is valid; each MTL material and texture exists; every glTF accessor,
  bufferView, index and skin is in range with finite positions; every GLB header, chunk length,
  JSON chunk and embedded PNG is valid; parsed counts equal `samples.json` and OBJ summary.

  | Model (source) | Triangles | Materials | PNGs | Joints | Animation | Source SHA |
  |---|---:|---:|---:|---:|---|---|
  | `T00GDS01` (`a001449/files/T00GDS01.nsbmd`, files.csv `a008184`) | 10 | 1 | 1 | 1 | none | `1406f2a2...` |
  | `ev155000800` (`a003034/files/ev155000800.nsbmd`, files.csv `a013902`) | 1,321 | 28 | 7 | 23 | 1 clip, 29 channels | `b37e9fb3...` |
  | `s106` (`a002036/files/s106.nsbmd`, files.csv `a009827`) | 236 | 2 | 2 | 1 | none | `24de1cbf...` |
  | `eb0000` (files.csv `a061362`) | 24 | 3 | 2 | 4 | 1 clip, 4 channels | matches files.csv |
  | `B01M1601` (files.csv `a061543`) | 16 | 1 | 0 | 1 | none | matches files.csv |
  | `S04M0003` (files.csv `a066829`) | 104 | 3 | 1 | 1 | none | matches files.csv |

  glTF/GLB counts equal the OBJ counts for all six. Files are under
  `J:/q4-stabilization-qa/exports/models-all/`. `B01M1601` and `S04M0003` export under
  the source file name `decoded.*`, as recorded in `samples.json`.

- **Map scene `C01M14`** (`fat:5357` `C01M14.ambl`, `fat:5358` `C01M14.amdj`; collision members
  `C01A1400`..`C01A14D8` in `assets/a005324/files/`):
  - glTF 2.0 parses; buffer `C01M14.bin` is 1,853,300 B and matches `byteLength`.
  - 30 nodes, 27 meshes, 147 materials, 77 images, 81 texture references.
  - All 77 PNGs open and decode (CRC, inflate, scanlines); accessors and indices are valid.
  - 91,546 vertices and 2,889 triangles in the glTF = 90,010 model vertices / 2,377 model
    triangles + 1,536 collision vertices / 512 collision triangles. Scene `Counts.Triangles=2377`
    is model-only; the 512 collision triangles are included in the glTF.
  - Source archives and all 9 collision member hashes match `files.csv` and `scene.json`.
  - `Missing`: 2 `package-state` entries (`C01M14G1`, `C01M14G2`); 0 missing markers,
    0 missing resources.
  - Files: `J:/q4-stabilization-qa/exports/maps/areas/C01M14/`.

- **Packages — 2 ZIPs** (`J:/q4-stabilization-qa/exports/packages/zips/`):
  - `00001-fat_41.zip` (`data/data/ani/bg_btl3.pac`, PAC, 19,597 B, SHA
    `dd1d9a22fa0f0e87a4fe02848ae2e86312c9f8afce64ebe321f22d03b00cf4b8`): 13 members plus
    `manifest.json`; every entry CRC and size pass; every member SHA matches the manifest and
    the 13 ledger child rows (`fat:41!0`..`fat:41!12`); `unzip -t` passes.
  - `00002-fat_42.zip` (`data/data/ani/bg_cm_ec.gp2`, GPC2, 23,475 B, SHA
    `1b567c7a1d6067369f5d0e4d81f59de62946164a6d6eaf30fa5d54051b3eaccb`): 1 member
    `bg_cm_ec.pac` (22,288 B decoded); SHA matches manifest and ledger `fat:42!0`; `unzip -t` passes.
  - Source archive SHA and size match `files.csv` (`a000007` for `bg_btl3.pac`).

- **Coverage-completion outputs** (5 pass, 1 refused, 0 failed; `J:/q4-stabilization-qa/proofs/coverage-manifest.tsv`):
  - `fat:1469!0` `data/data/bin/actdef.nsarc!default.bact` (BACT): CSV and JSON parse; 596 records;
    every CSV row matches JSON index/offset/section and argument text.
  - `fat:3713!0` `data/data/event/ev01130.gp2!ev01130.stb` (SB2): JSON and TXT parse; 329 code lines.
  - `fat:4989!0` `data/data/map/B01M05.amdj!B01M0500.bmdj` (BMDJ): JSON and TXT parse; 23 instructions.
  - `fat:5337!0` `data/data/map/C01.amdj!C01A0000.col2` (COL2): OBJ parses; 1,299 vertices,
    433 finite faces = header 433 triangles.
  - `fat:6447!6` `data/data/pack/font.gp2!font12eventN.mes` (MES): PNG opens at 207x116 with
    2 distinct colors (5,471 B).
  - `fat:1475!52` `data/data/bin/btarc.nsarc!.svn/entries` (unknown): refused as `svn-metadata`;
    no output file, consistent with ledger preview=no, export=no, common=no.
  - Every pass output SHA matches its manifest `output_sha256`; every source SHA matches ledger.

- **Data tables**:
  - Fresh head export of `fat:6475!1` `data/data/prm/itemdt_a.gp2!itemdt_a_de.nat`:
    78 rows x 21 columns; CSV cells equal JSON rows; source SHA
    `f3d212408d30bacc07bd0ba6227595d7844e1e5657550829ac820468caf5f2a4`.
  - Fresh CSV SHA `9a550f52a6b58758adc9bc0979b58c800499d7316833a7b1688f6a1413d7d494` and JSON SHA
    `8f52e318c031453266c4fd7d1066b7fa2b5ee0d4e61151ffc320ad8cc33700dc` are byte-identical to the
    accepted Agent 1 outputs `dt-011-itemdt-a-de.csv` and `.json`.
  - All 46 passing CSV and JSON files in `C:/Users/johnn/Desktop/v1-acceptance/agent1-datatable-common-2026-12-23`
    parse and match plan row/column counts and source SHA. The 14 refused plan rows have no files.

- **Texture member**:
  - Fresh `DqixTextureMemberPreviewPanel.ShowMember` on `fat:41!2` `bg_bt.bnsc` from
    `UNPACKED/data/data/ani/bg_btl3.pac` returned ok and wrote a 256x192 PNG (14,483 B, 13 distinct
    colors, SHA `b179131e74ccd1fb171170c5d500c0aee06801dc11272994f9dec0513103f25f`).
  - Panel-reported hash equals the file SHA. Member SHA `0a2d2e1d...` matches the ledger row and
    the `bg_bt.bnsc` entry in `00001-fat_41.zip`.

- **Ledger totals at head** (verified from `docs/workbench/coverage-ledger.csv`):
  - 104,031 rows.
  - `preview=yes`: 82,963.
  - `converted_export=yes`: 83,579.
  - `converted_export_common_format=yes`: 93,585.
  - `converted_export_common_format=no`: 2,983.
  - `not_applicable`: 7,463 (the gap/unreferenced rows).
  - Sums match: 93,585 + 2,983 + 7,463 = 104,031. These match Jay's counts at `281adb4`.
  - I did not independently recompute the 55,295 unique non-gap hashes or the gap-region split.

### 3. Preview vs export for the same resources (Automated, ledger vs actual output)

| Resource ID | Family | Ledger preview | Ledger converted_export | Ledger common-format | Actual result at head |
|---|---|---|---|---|---|
| `fat:1469!0` | battle-action | yes | yes | yes | CSV + JSON pass, 596 records |
| `fat:3713!0` | event-script | yes | yes | yes | JSON + TXT pass, 329 instructions |
| `fat:4989!0` | script | yes | yes | yes | JSON + TXT pass, 23 instructions |
| `fat:5337!0` | collision | yes | yes | yes | OBJ pass, 433 triangles |
| `fat:6475!1` | data-table | yes | yes | yes | Fresh CSV/JSON pass, identical to accepted |
| `fat:41` | package | yes | no | yes | ZIP pass, 13 members |
| `fat:6447!6` | font | yes | no | yes | PNG pass, 207x116 |
| `fat:41!2` | texture-member | no | no | yes | Fresh `ShowMember` PNG pass, 256x192 |
| `fat:1475!52` | unknown | no | no | no | Refused as svn-metadata; no output |
| `fat:1483!27` | model | no | yes | yes | Model export pass (model source `T00GDS01.nsbmd`) |
| `fat:5357` / `fat:5357!0` | package / map | yes / no | no / no | yes / yes | Area map scene export pass (30 nodes, 27 meshes) |

Findings:
- `preview` and `converted_export` in the ledger are narrower than the actual viewer/export surface.
  A `converted_export=no` row can still have a working common-format export (`fat:41`, `fat:6447!6`).
- The ledger `preview` column says `no` for `fat:41!2` even though the headless texture-member
  preview produces a valid PNG. It also says `no` for model rows such as `fat:1483!27`, while model
  export works. Model and map preview evidence is tracked outside this column.
- The map scene is an area export over the `.ambl`/`.amdj` package pair, not a row-level
  `converted_export` on the `BMBL` member.

### 4. Workspace containment and batch-export cancellation (Automated)

- **Static workspace check on the accepted J: copy**:
  - `preparation-identity.json`: Kind `dqix-preparation-identity`, SchemaVersion 1, ROM SHA matches
    the read-only ROM, Build `b-0cf8eb52468f`, DataFingerprint starts `0cf8eb52468f`.
  - All 12 stage directories (`UNPACKED`, `FONT_MASK_LIBRARY`, `SYMBOL_LIBRARY_ROM`,
    `TEXTURE_EXPORT`, `TEXTURE_2D`, `TEXTURE_MAPS`, `TEXTURE_WRAPPED`, `TEXTURE_CANDIDATES`,
    `TEXTURE_CONTEXT`, `TEXTURE_METADATA`, `TEXTURE_LIBRARY`, `checkpoint`) are relative paths
    and resolve inside the workspace root.
  - `Staging` has 0 files after all QA runs.
  - Copy is legacy layout: no `workspace.json` and no `prepared-workspace.json`.
    `Runtime/` contains local code, contracts and tools inside the workspace root.
  - No full filesystem watcher was used; "no writes outside" is based on the guarded operations
    below and on directing all QA outputs/caches to `J:/q4-stabilization-qa/`.

- **Real-data batch cancel and containment — Automated, head script**
  (`J:/q4-stabilization-qa/logs/containment/real-cancel.log`, 12 checks passed):
  - Loaded real inventory (104,031 rows) and used rows `fat:0`, `fat:1`, `fat:2`
    (`overlay/overlay_0000.bin`..`overlay_0002.bin`).
  - `Dqix.Working.DqixAllFilesStore.ExtractBatch` with cancellation after row 1:
    `Written=1`, `Failures=0`, `Total=3`, `Cancelled=true`,
    summary `Extraction: wrote 1 file(s) ...; cancelled after 1 of 3 file(s)`.
  - Destination held exactly 2 files: `overlay/overlay_0000.bin` (SHA `da7ed929...` matches the
    inventory) and a one-line `extraction-manifest.txt` naming `fat:0` and its SHA. Rows 2 and 3
    were not written.
  - Destination inside the workspace (`J:/q4-coverage/ws-copy/b-0cf8eb52468f/Staging/qa-refuse`)
    was refused for all 3 rows with `Export refused ... inside a protected location ...`.
    The folder was not created and `Staging` stayed empty.

- **Automated suite checks** (logs in `J:/q4-stabilization-qa/logs/containment/`):
  - `Test-DqixAllFilesPage.ps1` (default **synthetic gate fixture**, no ROM): **360 checks pass**,
    exit 0. Includes batch over-limit refusal, async batch progress/cancel controls, and
    cancellation after row 1 of 3 keeping the first file and its one-row manifest, plus
    "Workspace file count is unchanged after all extractions". It proves the synthetic path,
    not real data.
  - `Test-DqixExportSafety.ps1`: **22 assertions pass**, exit 0. Refuses empty destinations,
    existing files, destinations inside the prepared workspace, and sources outside their root.
  - `Test-DqixExportDestination.ps1`: **33 checks pass**, exit 0. 3 exporters ran twice into one
    destination; the second export is refused and the destination is unchanged; traversal names
    and file/folder conflicts are refused.
  - `Test-DqixPreviewExportGuards.ps1`: **8 checks pass**, exit 0. Protected folders and junction
    reparse destinations are refused before capture.
  - `Test-DqixProtectedInputs.ps1`: **13 passed**, exit 0. Covers workspace-relative and external
    absolute receipt paths.
  - `Test-DqixWorkspaceContract.ps1 -WorkspacePath <J: copy>`: 91 PASS lines, then **failed**
    `FAIL: its settings folder is there`, exit 1. The test expects `preferences` and `startup-cache`
    folders in the real legacy workspace; the accepted copy has `Cache` and `VIEWER_USER_DATA` but
    not those two empty folders. Earlier contract, adoption and containment assertions passed.
  - `Test-DqixAllFilesPage.ps1` in **real-data mode** failed early at
    `FAIL: Valid workspace keeps the lazy placeholder at startup check`, exit 1. The accepted J:
    copy has no `UNIVERSAL_INVENTORY/universal-inventory.json`; the inventory lives in
    `C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/`.
    This is a fixture gap, so the real-data cancel/containment result was obtained with the
    separate real-data script above.
  - `Test-DqixViewerStartup.ps1`: **60 assertions pass**, exit 0 locally at `0726473`.

## Remaining

- **No fresh verification this half for these families** (ledger counts only):
  - audio: 3 SDAT rows (MIDI/WAV not re-exported; `Invoke-DqixSoundCommonFormatProof.ps1` not run).
  - movie: 6 rows.
  - BTX0 texture rows: 1,495 rows (only the texture-member PNG above was fresh).
  - minimap (268), minimap-manifest (3), sprite (1,526), text (49,041), effect-table (107),
    screen-layer (38), cell (138), cell-animation (108), animation (15,065), code (42),
    raw/system rows, sound-defines (4), rom-region (1), unreferenced (7,463).
- **Windowed and manual checks not done** (no GUI window allowed in this half):
  - window cold start, model preview first frame, texture page timing;
  - all 12 acceptance scenarios for the portable exe (fresh preparation, existing workspace
    reopening, interrupted preparation recovery, invalid/missing ROM, batch export/cancel,
    export destination handling, model textures/animation, map scene export, empty/refused states,
    keyboard navigation, high-DPI layout, window close during background operations).
- **Headless timing binary is `281adb4`, not `0726473`.** The current head has no portable exe;
  `package:portable` was skipped in `#586` and `#588`.
- **Ledger unique-hash count not recomputed.** 55,295 unique non-gap hashes and the 96,568
  non-gap definition remain Jay's earlier evidence; I verified row totals and family flags.
- **Persisted stage receipt values are not live timings.** `-PerformanceProbe` prints
  `load.prep_stage.*` from `stage-*.json` receipts (for example 2D 258,801 ms). Those values
  describe an earlier preparation run, not this QA run.

### Reproducible limitations and resource IDs

- Skipped gate suites and missing fixtures (from `#586` gate summary, same skipped testcases in `#588`):
  - `Test-DqixPreviewBackground.ps1`: `scripts/UNPACKED/data/data/pack_lv5` absent.
  - `Test-DqixSymbolNativeAudit.ps1`: real ROM absent at runner checkout path.
  - `Test-DqixOptionalFonts.ps1`: private `FONT_MASK_LIBRARY` absent.
  - `Test-DqixFontSealedExport.ps1`: `FONT_MASK_LIBRARY` and
    `UNPACKED/data/data/pack_lv5/fi_s7.bin` absent.
  - `Test-DqixMapGeometryContract.ps1`: no prepared map assets; map scene covered by
    `tests/v1-01/Test-DqixMapSceneExport.ps1` (not run in this pass).
  - `Test-DqixGpcVerifier.ps1`: `scripts/UNPACKED/data/data/effect/ev99_liner.gp1` absent.
  - `Test-DqixObg.ps1`: `scripts/regional-map-evidence/obg-source-layout-proof.csv` absent.
  - `Test-DqixOverlayEvidence.ps1`: `scripts/UNPACKED/y9.bin` absent.
  - `Test-DqixPlayerPreviewRealSample.ps1`: `DQIX_DATA/evidence/player-model-samples-full-v2/manifest.json` absent.
  - `Test-DqixPlayerPreviewWorkspaceInventory.ps1`: `DQIX_DATA/evidence/index/equipment-inventory-index.json` absent.
  - `Test-DqixTextureCoverage.ps1`: `scripts/TEXTURE_EFFECTS/assets/a000005/files/ev999993200.nsbmd` absent.
  - `Test-DqixTextureEvidence.ps1`: `scripts/UNPACKED/data/data/ani/arrow0.spr` absent.
- Stale proof script:
  `tests/coverage/Invoke-DqixDataTableCommonFormatProof.ps1` fails at head with
  `expected 60 open data-table rows, got 14` because the ledger now has 46 common-format data-table
  rows and 14 refused/no rows. Reproduce from the QA worktree with `-Workspace <J: copy>`.
  Fresh and accepted outputs were verified directly instead.
- Workspace contract fixture: legacy accepted copy lacks `preferences` and `startup-cache`, so
  `tests/v1-01/Test-DqixWorkspaceContract.ps1` stops at that real-workspace assertion.
- Real-mode All Files fixture: accepted copy lacks
  `UNIVERSAL_INVENTORY/universal-inventory.json`; the inventory is an external reconciliation file.
- Ledger preview under-reporting: `fat:41!2` (`bg_bt.bnsc`) and model rows such as `fat:1483!27`
  show `preview=no` while headless preview/export works.
- `#588` ViewerStartup failure: runner exit code 2 after 60 assertions passed. Local run passed;
  the failed suite stdout is not in the JUnit artifact, only the failure message.

## Measurements

All numbers are **Headless** on the idle machine unless marked. Log:
`J:/q4-stabilization-qa/logs/probe-idle.log`.

Method:
- Binary: `C:/ci/artifacts/DQIXAssetExplorer-281adb4bcdbc.exe` (`281adb4` build; see header).
- `-Version` five consecutive cold process runs, measured with millisecond clock.
- One idle `-PerformanceProbe` run, exit 0, total wall 33,734 ms:
  - `-Workspace J:\q4-coverage\ws-copy\b-0cf8eb52468f`
  - `-Inventory C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
  - `-CacheDirectory J:\q4-stabilization-qa\cache\warm` (warm catalog cache)
  - `-ColdCache J:\q4-stabilization-qa\cache\cold-idle` (fresh empty cache folder)
  - `-Out J:\q4-stabilization-qa\probe\idle`
  - `-Model J:\q4-coverage\ws-copy\b-0cf8eb52468f\TEXTURE_EXPORT\assets\a001449\files\T00GDS01.nsbmd`
- Host and storage: Windows host, accepted workspace on `J:`; timings include J: read latency.
  No other QA job was running during this run.
- Earlier runs under heavy parallel export load (`probe-run1.log`, `probe-run2.log`) measured
  `load.workspace_open` 63,716 ms and 18,404 ms. Those are contended numbers and are not used
  as the baseline.

| Measure | Result |
|---|---:|
| `-Version` runs (5) | 2,629 / 2,647 / 2,662 / 2,592 / 2,556 ms |
| `-Version` min / mean / max | 2,556 / 2,617 / 2,662 ms |
| `load.workspace_open` (warm cache) | 7,790 ms |
| `load.startup.checkpoint` | 308 ms |
| `load.startup.catalog` | 1,636 ms |
| `load.startup.library` | 1,878 ms |
| `load.startup.area_manifest` | 1,640 ms |
| `load.startup.model_options` | 989 ms |
| `load.startup.catalog_hash` | 464 ms |
| `load.startup.catalog_cache_read` | 1,126 ms |
| `load.catalog_build` (fresh cold cache) | 9,369 ms |
| `load.inventory_load` (104,031 rows) | 1,700 ms |
| `load.all_files_first_page` (500 rows) | 1,641 ms |
| `load.all_files_page_change` | 4 ms |
| `load.all_files_search` (8,827 matches) | 76 ms |
| `load.all_files_filter` (6,049 matches) | 11 ms |
| `load.all_files_selection` | 7 ms |
| `load.all_files_open_in_viewer` | 0 ms |
| `load.all_files_nested_navigation` | 24 ms |
| `load.area_3d` | 1,530 ms |
| `load.map_2d` | 1 ms |
| `load.model` (T00GDS01) | 16 ms |
| `load.export` (glTF) | 81 ms |
| `load.export_verify` | 1 ms |
| `load.movie` | 18 ms |
| `load.audio` | 16 ms |
| `load.archive_expand` | 5 ms |

Not measured (reported by the probe with reasons):
- `load.window_cold_start`, `load.model_preview_first_frame`, `load.texture_page`:
  `not measured: needs window`.
- `load.inventory_build`, `load.all_files_hex`, `load.all_files_export_single`,
  `load.all_files_export_batch`, `load.all_files_hash_verify`:
  `not measured: pass -Rom <file>` (not passed in this run).
- Manual UI responsiveness (click, scroll, window resize, high-DPI): not measured; no GUI window.

## Defects

1. **Stale suite-count pin masks a passing gate.**
   `ci/Run-DqixPipeline.ps1:74` has `ExpectedSuiteCount = 149`; the gate list and registry both
   have 151. This is the only cause of pipeline `#586` failure. The comment above the pin is also
   stale. Owner: Agent 1 / Master.
2. **Pipeline `#588` failed on `Test-DqixViewerStartup.ps1` (exit code 2) after 60 assertions
   passed.**
   JUnit records the failure; local rerun at `0726473` passed (60 assertions, exit 0). This is
   unreproduced in one run, likely runner/environment flake, but it blocks `package:portable`.
   `package:portable` skipped in both `#586` and `#588`; no portable exe for `0726473`.
3. **Gate failure summary reports the wrong first failing line.**
   `#588` gate summary quotes an expected negative-test exception from `Test-DqixAllFilesPage.ps1`
   (`Kind: wrong`) instead of the failed `Test-DqixViewerStartup.ps1`. JUnit identifies the real
   failed suite. This slows triage.
4. **Stale data-table common-format proof script.**
   `tests/coverage/Invoke-DqixDataTableCommonFormatProof.ps1` expects 60 open rows and fails with
   `expected 60 open data-table rows, got 14` at head (46 pass, 14 refused in the ledger).
5. **Workspace contract proof fails on the accepted legacy workspace copy.**
   `tests/v1-01/Test-DqixWorkspaceContract.ps1` expects `preferences` and `startup-cache`;
   accepted copy has `Cache` and `VIEWER_USER_DATA`. 91 checks pass, then it fails at
   `its settings folder is there`. No data was written or lost.
6. **Ledger preview column under-reports real preview coverage.**
   `fat:41!2` (`bg_bt.bnsc`) is `preview=no` but fresh texture-member preview succeeds;
   model rows such as `fat:1483!27` are `preview=no` while model preview/export works.
   This is evidence-metadata accuracy, not a viewer failure.
7. **Origin remote is stale.**
   `origin/release/v1.0-integration` is `a3340cb`; `gitlab-dqix/release/v1.0-integration` is
   `0726473`. Any user or job using `origin` gets an older head. Push to origin is needed.
8. **Real-mode All Files test fixture missing from accepted workspace copy.**
   `Test-DqixAllFilesPage.ps1 -Rom ... -Workspace J:copy` stops at
   `Valid workspace keeps the lazy placeholder at startup check` because
   `UNIVERSAL_INVENTORY/universal-inventory.json` is not inside the copy. Synthetic gate mode
   passes 360 checks; real-data cancel/containment was proven by the separate head script.

## Integration

- Branch `work/q4-stabilization-qa` created from `0726473` and pushed to `origin` and
  `gitlab-dqix`. Only `docs/workbench/stabilization-independent-qa-2026-12-24.md` is added.
- No production files modified. No exe built. `master` worktree not touched.
- Pipeline `#586` (IID 586, global `3243860534`): failed on stale pin; gate itself passed
  151 suites, 0 failed, 14 skip reports; `package:portable` skipped.
- Pipeline `#588` (IID 588, global `3244929452`): failed on `Test-DqixViewerStartup.ps1`
  (exit 2) at 139 suite results; `package:portable` skipped; pin issue still unfixed.
- Integration head `0726473` is on `gitlab-dqix` only; `origin` stays at `a3340cb`.
- QA evidence root outside repo: `J:/q4-stabilization-qa/` (exports, probes, cache, logs, proofs,
  pipeline 586/588 artifacts). ROM-derived files are under `J:/q4-coverage/ws-copy/` and this
  evidence root, not in the repository.

## Next action

1. Agent 1 / Master: change `ExpectedSuiteCount` from 149 to 151 in `ci/Run-DqixPipeline.ps1:74`
   and update the comment. Verify the gate list and registry still agree at 151.
2. Agent 1 / Master: rerun the gate on `Test-DqixViewerStartup.ps1` to check the exit-code-2 flake;
   capture the suite stdout and fix the gate failure-line extraction (report the suite name and
   line that matches JUnit, not a benign negative-test exception).
3. Push the integrated head to `origin` as well as `gitlab-dqix`.
4. Produce a green pipeline for the integrated head and attach the portable Windows exe artifact.
5. Optional cleanup before the next evidence cycle: refresh the data-table proof script for 46/14
   rows; align the accepted workspace copy or the workspace-contract test fixture; record
   texture-member/model preview results in the ledger definitions.
6. Jay: send the green pipeline ID, integrated head SHA, and portable Windows exe path when ready.
   QA will then run the 12 acceptance scenarios with a GUI window, including keyboard navigation,
   high-DPI layout and window close during background operations.
7. QA follow-up in the second half: test audio MIDI/WAV, movie, BTX0 texture, minimap and remaining
   family exports fresh if still in scope; rerun `-PerformanceProbe` against the head exe.

## Blockers

- No green pipeline for `0726473`. The stale 149 pin is still in the tree; `#588` also failed on
  `Test-DqixViewerStartup.ps1` exit code 2.
- No portable Windows exe for `0726473`; `package:portable` was skipped in `#586` and `#588`.
- `origin/release/v1.0-integration` is stale at `a3340cb`.
- Phase 2 acceptance testing is blocked until a green pipeline and portable exe for the integrated
  head exist. Manual UI checks (12 scenarios) wait for that and for an allowed GUI window.
