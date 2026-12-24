# Agent 2 v1 coverage reconciliation (2026-12-23)

Branch: `work/v1-coverage-reconciliation`, based on the release branch at
`af6e02a`. Goal: close the remaining common-format converted-export gaps for
battle-action, collision, event-script, script, unknown, map and font, measure
the open partial families, and leave no `not_run` row.

Pinned inputs (read-only):
- Inventory `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`,
  104,031 rows, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`.
- ROM `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Accepted workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.

## Completed

### Real converted exports added (all written by the app, verified on the real ROM)

- **battle-action (1,011 rows)**: CSV and JSON per row from the battle-action
  reader (`DqixBattleActionPreview.ExportCsvTo` / `ExportJsonTo`); 8-column CSV
  (`record,index,label,command,kind,value,width,mask` style schema in the
  manifest) and `dqix-battle-action-v1` JSON. Independent Python `csv`/`json`
  checks passed for every row. Outside programs: Microsoft Excel 16.0 (CSV),
  any JSON editor (JSON).
- **collision (1,178 rows)**: Wavefront OBJ in world space
  (`DqixCollision.ExportObjTo`, one `v` + `f` block per decoded triangle).
  Independent Python OBJ parser checked vertex/face indices, counts and bounds
  for every row. Outside program: Blender or any Wavefront OBJ editor.
- **event-script (736 rows)**: JSON (`dqix-event-script-v1`) and text
  (`#N S...` instruction lines) per row (`DqixEventScriptPreview`). Independent
  Python `json` and text checks passed for every row. Outside programs: any JSON
  editor and Notepad/VS Code (TXT).
- **script (1,068 rows)**: 1,055 script tables export JSON
  (`dqix-script-table-v1`) and text; 13 script `.dat` rows export CSV and JSON
  (`dqix-script-dat-v1`). Independent Python checks passed for every row.
  Outside programs: Microsoft Excel 16.0 (CSV), any JSON/text editor
  (JSON/TXT).
- **unknown (1,111 rows)**: 511 converted exports: 504 `.bats`/LZ10 rows export
  JSON and text; 3 loose BIN rows (`mapname.bin`, `mons_dmy.bin`,
  `shipMPos.bin`) export CSV and JSON (`dqix-loose-bin-v1`); 4 game-font bank
  rows (`fi_s7`, `fd_s7`, `fi_me`, `fd_me`) export a PNG sheet folder with
  glyph PNGs and `glyphs.json` via the existing `DqixGameFont.ExportSheet`.
  600 rows have named refusals with inventory offset, header bytes and format
  id: 250 `placeholder-16b`, 265 `svn-metadata`, 85 `tmap-tdata-countoffset`.
  Outside programs: Excel (CSV), JSON/text editors (JSON/TXT), any PNG image
  viewer/editor (PNG).
- **map (667 rows)**: 657 rows derive a glTF scene (`.gltf` + `.bin` + images)
  from the existing map-scene batch on a temporary copy of the workspace map
  tree; 669 batch areas wrote 536 `pass` + 123 `pass-missing` + 10 `fail`
  (expected refusals). Independent Python glTF/accessor checks passed on all
  657 area glTFs; Blender sample check passed on the first passing map glTF.
  Outside program: Blender (glTF importer). Remaining 10 refusals:
  2 `map-no-visible-model-geometry` (`M12M10`, `M12M11`) and
  8 `map-missing-shared-texture-bank` (`B01M73`, `B01M75`, `B02M02`,
  `B04M03`, `B08M03`, `D17M04`, `F21`, `H07`), each with exact inventory
  evidence.
- **font (25 rows)**: 24 rows export a MES glyph occupancy PNG sheet
  (`DqixMesFont.ExportPngTo`, validated for width/height, zlib stream and CRC);
  1 row is a named refusal `MES-zero-glyphs`: `font12eventP.mes`
  (`fat:6447!448`), inventory offset `1202788`, size 16, header
  `12 00 0C 0C 0C 00 00 00 10 00 00 00 10 00 00 00`, reason `MES declares 0
  glyphs`. Outside program: any PNG image viewer/editor.

### Proof manifests and generator updates

- Added `tests/coverage/Invoke-DqixCoverageCompletionProof.ps1` (real-ROM,
  read-only, regenerates without manual edits) and
  `tests/coverage/Verify-DqixCoverageCompletionOutputs.py` (independent
  standard-library checks for CSV, JSON, TXT, OBJ, glTF, MES/font PNG and game
  font banks; PNG CRC/zlib; Blender sample for map glTF).
- Proof outputs:
  `docs/workbench/export-coverage-completion-manifest-2026-12-23.tsv` (5,796
  rows: 5,185 pass, 611 named refusals, 0 failed) and
  `docs/workbench/export-coverage-completion-proof-2026-12-23.tsv`.
- Added `docs/workbench/export-partial-refusals-2026-12-23.tsv` with the
  measured refusal groups for the open partial families: text 1,452 no
  (794 record count outside 1..65536, 657 string block offset outside file,
  1 count mismatch), animation 19 (14 BTA0 frame count, 5 BTP0 no pattern
  tracks), cell 10 (5 static cell 0 has no objects, 5 affine object not drawn),
  sound-defines 1 (`sound_data.sadl` no `#def` header), model 1
  (`s043??01.nsbmd` member not found), texture-member 789 (224 NCGR no grid,
  126 BCFG header variants, 291 BNSC pairing, 148 BNCG palette), data-table 14
  (5 enchab, 5 itemdt, 1 itemdt_b_es, 1 itemdt_def, 1 mons_info2, 1 verinfo) and
  package 2 (zero-member GPC2 `fat:6638`, `fat:7487`). Agents 3 owns the
  texture-member, text, cell and data-table exporter fixes; those exporters were
  not edited.
- Updated `ci/Build-DqixCoverageLedger.ps1` to load and validate the completion
  manifest (5,796/5,185/611, six refusal groups, refusal offset/header/format
  evidence, family-specific independent check columns), apply it before
  package/data-table overrides, remove map/font `not_run`, add evidence sources
  and update summary notes.
- Updated `tests/coverage/Measure-DqixConvertedExport.ps1` with
  `-CompletionManifestPath` and the completion branch so measurement CSV/Markdown
  come from the same per-row proof.
- Updated `tests/coverage/Verify-DqixConvertedExportDefinition.ps1` and
  `tests/coverage/Verify-DqixCoverageLedger.ps1` for the new totals, map/font
  measurement and completion manifest/proof evidence.
- Updated `docs/workbench/manifests/README.md` with the completion manifest/proof
  contract and partial-refusal manifest.
- Added export methods to existing app files only: `DqixGameplayData.cs`
  (`DqixBattleActionPreview`, `DqixEventScriptPreview`, `DqixScriptPreview`,
  `DqixScriptDatPreview`, `DqixLooseBinPreview` and their panels),
  `DqixCollision.cs` (`ToObj`/`ExportObjTo`) and `DqixFonts.cs`
  (`DqixMesFont.RenderSheetBitmap`/`ExportPngTo`, panel export button). Updated
  `scripts/Test-DqixCollision.ps1` type list and exact RequiredControls
  assertions in the script DAT and loose BIN reader tests.
- Did not touch `ci/Run-DqixPipeline.ps1`, the model viewer, the map binding
  rules, the thumbnail path or `DqixTextureViewer.cs`.

## Verified

Proof run on the real ROM from the accepted workspace (read-only):
- Proof manifest: **5,796 rows, 5,185 pass, 611 refused, 0 failed**.
- Python independent verifier: all pass rows verified, 0 failures; Blender
  sample for map glTF passed.
- Refusal groups: `placeholder-16b` 250, `svn-metadata` 265,
  `tmap-tdata-countoffset` 85, `MES-zero-glyphs` 1,
  `map-no-visible-model-geometry` 2, `map-missing-shared-texture-bank` 8.
- Every refusal reason carries `inventory offset N, header <hex>, format id
  <id>` and is copied into the ledger `failure_reason` for its row.
- Ledger after regeneration: 104,031 rows, **93,585 yes, 2,983 no, 0 not_run,
  7,463 not_applicable**.
- Measurement CSV after regeneration matches the ledger for all 27 families,
  including map 657/10/0, font 24/1/0 and unknown 511/600.

## Measurements

### Per-family converted-export status (current common-format definition)

| Family | Total | Yes | No | Not_run | Not_applicable | Closed group format / outside program |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| animation | 15,065 | 15,046 | 19 | 0 | 0 | sequence PNG/JSON; PNG viewer/JSON editor (19 named refusals) |
| audio | 3 | 3 | 0 | 0 | 0 | WAV; audio player |
| battle-action | 1,011 | 1,011 | 0 | 0 | 0 | CSV + JSON; Microsoft Excel 16.0 / JSON editor (closed by this work) |
| cell | 138 | 128 | 10 | 0 | 0 | frame PNG; PNG viewer (Agent 3 owns 10 refusals) |
| cell-animation | 108 | 108 | 0 | 0 | 0 | sequence PNG; PNG viewer |
| code | 42 | 0 | 42 | 0 | 0 | none; no viewer yet (42 named refusals) |
| collision | 1,178 | 1,178 | 0 | 0 | 0 | Wavefront OBJ; Blender/OBJ editor (closed by this work) |
| data-table | 303 | 289 | 14 | 0 | 0 | CSV/JSON; Microsoft Excel 16.0 / JSON editor (Agent 3 owns 14 refusals) |
| effect-table | 107 | 107 | 0 | 0 | 0 | CSV/JSON; Excel/JSON editor |
| event-script | 736 | 736 | 0 | 0 | 0 | JSON + TXT; JSON editor / Notepad or VS Code (closed by this work) |
| font | 25 | 24 | 1 | 0 | 0 | PNG sheet; PNG viewer (closed by this work; 1 zero-glyph refusal) |
| map | 667 | 657 | 10 | 0 | 0 | glTF + bin + images; Blender glTF importer (closed by this work; 10 refusals) |
| minimap | 268 | 268 | 0 | 0 | 0 | PNG; PNG viewer |
| minimap-manifest | 3 | 0 | 3 | 0 | 0 | none; no viewer yet (3 named refusals) |
| model | 8,822 | 8,821 | 1 | 0 | 0 | glTF; Blender glTF importer (1 missing-member refusal) |
| movie | 6 | 6 | 0 | 0 | 0 | MP4; video player |
| package | 8,193 | 8,191 | 2 | 0 | 0 | ZIP + manifest.json; Windows Explorer/7-Zip (2 zero-member GPC2 refusals) |
| rom-region | 1 | 0 | 1 | 0 | 0 | none; no viewer yet (1 named refusal) |
| screen-layer | 38 | 0 | 38 | 0 | 0 | no common-format exporter yet (38 named refusals) |
| script | 1,068 | 1,068 | 0 | 0 | 0 | JSON/TXT (1,055) + CSV/JSON (13 DAT); JSON/text editor, Excel (closed by this work) |
| sound-defines | 4 | 3 | 1 | 0 | 0 | CSV/JSON; Excel/JSON editor (1 `sound_data.sadl` refusal) |
| sprite | 1,526 | 1,526 | 0 | 0 | 0 | PNG; PNG viewer |
| text | 49,041 | 47,589 | 1,452 | 0 | 0 | JSON/CSV/TXT; JSON/text editor, Excel (Agent 3 owns 1,452 refusals) |
| texture | 1,495 | 1,495 | 0 | 0 | 0 | PNG; PNG viewer |
| texture-member | 5,609 | 4,820 | 789 | 0 | 0 | PNG + BCFG clip-list CSV; image editor/Excel (Agent 3 owns 789 refusals) |
| unknown | 1,111 | 511 | 600 | 0 | 0 | BATS JSON/TXT, loose BIN CSV/JSON, font-bank PNG folder; JSON/text editor, Excel, PNG viewer (600 refusals) |
| unreferenced | 7,463 | 0 | 0 | 0 | 7,463 | gaps; not game assets |
| **Total** | **104,031** | **93,585** | **2,983** | **0** | **7,463** | |

### Comparison with the 18 December 2026 baseline

18 Dec baseline came from `docs/workbench/agent2-v1-completion-2026-12-18.md`
(converted-export manifest pass/refused; this was before Jay settled the
common-format definition, so it counted several partial/PNG-table outputs).
The branch-start reconciled ledger before this task had 88,400 yes / 7,476 no /
692 not_run / 7,463 not_applicable.

| Metric | 18 Dec baseline | Before this task | After this task | Change vs 18 Dec |
| --- | ---: | ---: | ---: | ---: |
| Converted-export yes | 83,579 | 88,400 | 93,585 | +10,006 |
| Converted-export no | 20,452 | 7,476 | 2,983 | -17,469 |
| Not_run | 0 (map/font recorded as refused "not measured": 692) | 692 | 0 | -692 measured as 681 pass + 11 refusal |
| Not_applicable | 7,463 | 7,463 | 7,463 | 0 |
| Total | 104,031 | 104,031 | 104,031 | 0 |

Closed groups: battle-action +1,011 yes, collision +1,178 yes, event-script
+736 yes, script +1,068 yes, unknown +511 yes / +600 refused (was 0 yes),
map 667 not_run -> 657 yes + 10 no, font 25 not_run -> 24 yes + 1 no. Remaining zero-export families: `code` 42, `minimap-manifest` 3,
`rom-region` 1 and `screen-layer` 38, all named refusals; `unreferenced` 7,463
are not_applicable.

## Remaining

### Remaining priorities

1. Agent 3: fix texture-member exporter (789 refusals: 4 groups), text exporter
   (1,452 refusals: 3 groups), cell exporter (10 refusals: 2 groups) and
   data-table exporter (14 refusals: 6 groups).
2. Agent 3 / map owner: resolve the 10 map refusals (2 areas with no visible
   model geometry, 8 areas missing the shared texture bank).
3. Unknown 600 refusals need new format proof for 16-byte placeholders (250),
   `.svn` metadata (265) and treasure-map `tdata` CountOffset sections (85).
4. Font 1 zero-glyph MES (`font12eventP.mes`) has no glyph mask to export.
5. Zero-export families with no viewer yet: code 42, screen-layer 38,
   minimap-manifest 3, rom-region 1.
6. Package 2 zero-member GPC2 headers, model 1 missing member, animation 19,
   sound-defines 1 remain named refusals with exact evidence.

## Defects

- No new defect in the coverage-completion scope; no app behavior changed except
  adding the new export methods/buttons and panel export methods.
- Measured existing reporting detail: animation/cell `failure_reason` values in
  the ledger wrap the reader message in the PowerShell
  `Exception calling ...` prefix (already noted on 2026-12-18); the partial
  refusal manifest records the normalized reader reason. This is existing
  failure-reason formatting, not a decoder failure.
- No defect was found in the map binding rules, model viewer, thumbnail path or
  pipeline script; those files were not changed.

## Integration

- Branch: `work/v1-coverage-reconciliation` based on `af6e02a`.
- Generator commands run from the repo root:
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Build-DqixCoverageLedger.ps1`,
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Measure-DqixConvertedExport.ps1 -RewriteLedger -UpdateSummary`.
- Proof script: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Invoke-DqixCoverageCompletionProof.ps1`.
- Verification: `tests/coverage/Verify-DqixConvertedExportDefinition.ps1`,
  `tests/coverage/Verify-DqixCoverageLedger.ps1`,
  `tests/coverage/Verify-DqixCoveredExportDefinition.ps1`.
- Release build: `$LOCALAPPDATA/dotnet10/dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64 --nologo`.
- Full gate: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Test-DqixPublicReadiness.ps1` (149 suites; results below).

### Full gate results

Full gate: **149 suites: 137 passed, 0 failed, 12 skipped**, exit code 0, gate elapsed 294,495 ms; 14 skip reports (a skip is not a pass). Release build: 0 errors, 13 warnings.

| Suite | Result | Wall ms | Skip reports | Exit code |
| --- | --- | ---: | ---: | ---: |
| Test-DqixKeyboardEditing.ps1 | passed | 11207 | 0 | 0 |
| Test-DqixResearchGuidance.ps1 | passed | 4746 | 0 | 0 |
| Test-DqixPreparationCleanup.ps1 | passed | 19592 | 0 | 0 |
| Test-DqixRomCheckpoint.ps1 | passed | 19178 | 0 | 0 |
| Test-DqixSymbols.ps1 | passed | 33899 | 0 | 0 |
| Test-DqixExportThroughput.ps1 | passed | 18444 | 0 | 0 |
| Test-DqixBundleReadiness.ps1 | passed | 5876 | 0 | 0 |
| Test-DqixViewerCheckpoint.ps1 | passed | 21200 | 0 | 0 |
| Test-DqixNavigationDpi.ps1 | passed | 25344 | 0 | 0 |
| Test-DqixAllFilesBrowser.ps1 | passed | 17715 | 0 | 0 |
| Test-DqixModelViewportResize.ps1 | passed | 46904 | 0 | 0 |
| Test-DqixMapAreaAutoSelect.ps1 | passed | 16921 | 0 | 0 |
| Test-DqixModelAutoLoad.ps1 | passed | 29323 | 0 | 0 |
| Test-DqixReleaseSafety.ps1 | passed | 11229 | 0 | 0 |
| Test-DqixEndToEndWorkflow.ps1 | passed | 11389 | 0 | 0 |
| Test-DqixModelThumbnails.ps1 | passed | 18395 | 0 | 0 |
| Test-DqixPreviewBackground.ps1 | skipped | 9003 | 1 | 0 |
| Test-DqixViewerResearchSelection.ps1 | passed | 13235 | 0 | 0 |
| Test-DqixTextureLibrary.ps1 | passed | 13027 | 0 | 0 |
| Test-DqixPackagedStartup.ps1 | passed | 6902 | 0 | 0 |
| Test-DqixTextureMemberExport.ps1 | passed | 6794 | 0 | 0 |
| Test-DqixAllFilesPage.ps1 | passed | 14685 | 0 | 0 |
| Test-DqixDurableJson.ps1 | passed | 10803 | 0 | 0 |
| Test-DqixSecondPersonReviewPacket.ps1 | passed | 9682 | 0 | 0 |
| Test-DqixResourceAccess.ps1 | passed | 8578 | 0 | 0 |
| Test-DqixProjectReconnect.ps1 | passed | 9870 | 0 | 0 |
| Test-DqixFontMasks.ps1 | passed | 10399 | 0 | 0 |
| Test-DqixDarkMode.ps1 | passed | 12442 | 0 | 0 |
| Test-DqixRomSymbols.ps1 | passed | 9843 | 0 | 0 |
| Test-DqixSchemaMigration.ps1 | passed | 9730 | 0 | 0 |
| Test-DqixSymbolNativeAudit.ps1 | skipped | 10148 | 1 | 0 |
| Test-DqixExternalDriveSimulation.ps1 | passed | 8346 | 0 | 0 |
| Test-DqixLockConcurrency.ps1 | passed | 10640 | 0 | 0 |
| Test-DqixExportDestination.ps1 | passed | 2035 | 0 | 0 |
| Test-DqixOptionalFonts.ps1 | skipped | 14273 | 1 | 0 |
| Test-DqixSpriteIdentity.ps1 | passed | 2600 | 0 | 0 |
| Test-DqixViewerShellBinding.ps1 | passed | 12203 | 0 | 0 |
| Test-DqixModelValidation.ps1 | passed | 5724 | 0 | 0 |
| Test-DqixExternalPathBundle.ps1 | passed | 7648 | 0 | 0 |
| Test-DqixTextureGapAnalysis.ps1 | passed | 5840 | 0 | 0 |
| Test-DqixResearchReviewCorrections.ps1 | passed | 7778 | 0 | 0 |
| Test-DqixHelperDrift.ps1 | passed | 8239 | 0 | 0 |
| Test-DqixGameplayData.ps1 | passed | 2353 | 0 | 0 |
| Test-DqixFontSealedExport.ps1 | skipped | 1405 | 1 | 0 |
| Test-DqixSdatSampleDecode.ps1 | passed | 1657 | 0 | 0 |
| Test-DqixSseqRender.ps1 | passed | 2417 | 0 | 0 |
| Test-DqixMapGeometryContract.ps1 | skipped | 1975 | 2 | 0 |
| Test-DqixNsbcaClipExport.ps1 | passed | 2011 | 0 | 0 |
| Test-DqixPackageMemberExtract.ps1 | passed | 1554 | 0 | 0 |
| Test-DqixPackageExport.ps1 | passed | 6063 | 0 | 0 |
| Test-DqixWorkers.ps1 | passed | 4242 | 0 | 0 |
| Test-DqixGltfExternalTexture.ps1 | passed | 4795 | 0 | 0 |
| Test-DqixLzDecompressor.ps1 | passed | 1194 | 0 | 0 |
| Test-DqixManagedImport.ps1 | passed | 3430 | 0 | 0 |
| Test-DqixPreparationContracts.ps1 | passed | 5630 | 0 | 0 |
| Test-DqixReproducibility.ps1 | passed | 3041 | 0 | 0 |
| Test-DqixPreparationIncremental.ps1 | passed | 65935 | 0 | 0 |
| Test-DqixResourceIncremental.ps1 | passed | 9393 | 0 | 0 |
| Test-DqixStageWiringLibrary.ps1 | passed | 10486 | 0 | 0 |
| Test-DqixStageWiringTextures.ps1 | passed | 10428 | 0 | 0 |
| Test-DqixStageWiringTwoD.ps1 | passed | 10743 | 0 | 0 |
| Test-DqixStageWiringCandidates.ps1 | passed | 11535 | 0 | 0 |
| Test-DqixPreparationRecovery.ps1 | passed | 6622 | 0 | 0 |
| Test-DqixGp2Extractor.ps1 | passed | 2684 | 0 | 0 |
| Test-DqixGpcVerifier.ps1 | skipped | 2487 | 1 | 0 |
| Test-DqixAudioBrowser.ps1 | passed | 5415 | 0 | 0 |
| Test-DqixAudioWavPlayback.ps1 | passed | 2843 | 0 | 0 |
| Test-DqixCoverageBaseline.ps1 | passed | 1535 | 0 | 0 |
| Test-DqixAssetCoverageContracts.ps1 | passed | 2813 | 0 | 0 |
| Test-DqixBrowserShellModel.ps1 | passed | 1683 | 0 | 0 |
| Test-DqixPlayerAnimationSampler.ps1 | passed | 1245 | 0 | 0 |
| Test-DqixAssetCapabilityAdapter.ps1 | passed | 1287 | 0 | 0 |
| Test-DqixAssetCapabilityShellBinding.ps1 | passed | 1512 | 0 | 0 |
| Test-DqixAssetCoverageMatrix.ps1 | passed | 1105 | 0 | 0 |
| Test-DqixGraphicsAdmission.ps1 | passed | 2355 | 0 | 0 |
| Test-DqixAssetCoverageSchemas.ps1 | passed | 3200 | 0 | 0 |
| Test-DqixCandidateContext.ps1 | passed | 969 | 0 | 0 |
| Test-DqixCandidatePerformanceContract.ps1 | passed | 3641 | 0 | 0 |
| Test-DqixDecompReference.ps1 | passed | 3623 | 0 | 0 |
| Test-DqixDecompUpstreamFormats.ps1 | passed | 2048 | 0 | 0 |
| Test-DqixDependenciesDefaults.ps1 | passed | 5775 | 0 | 0 |
| Test-DqixDiagnostics.ps1 | passed | 1138 | 0 | 0 |
| Test-DqixEquipmentInventoryJson.ps1 | passed | 1191 | 0 | 0 |
| Test-DqixEquipmentInventoryModel.ps1 | passed | 1069 | 0 | 0 |
| Test-DqixExplicitMeshProvider.ps1 | passed | 2604 | 0 | 0 |
| Test-DqixLanguageEvidence.ps1 | passed | 1681 | 0 | 0 |
| Test-DqixLibraryPipeline.ps1 | passed | 1566 | 0 | 0 |
| Test-DqixMonsterAnimationSweep.ps1 | passed | 4441 | 0 | 0 |
| Test-DqixMonsterNamingPilot.ps1 | passed | 5089 | 0 | 0 |
| Test-DqixMonsterRelationshipProvider.ps1 | passed | 1962 | 0 | 0 |
| Test-DqixObg.ps1 | skipped | 3062 | 1 | 0 |
| Test-DqixOverlayEvidence.ps1 | skipped | 920 | 1 | 0 |
| Test-DqixPlayerAnimationCapture.ps1 | passed | 1296 | 0 | 0 |
| Test-DqixPlayerCompatibilityReport.ps1 | passed | 1500 | 0 | 0 |
| Test-DqixPlayerModelContextResolver.ps1 | passed | 1355 | 0 | 0 |
| Test-DqixPlayerPreviewComposition.ps1 | passed | 1916 | 0 | 0 |
| Test-DqixPlayerPreviewIntegratedContract.ps1 | passed | 4196 | 0 | 0 |
| Test-DqixPlayerPreviewRealSample.ps1 | skipped | 1463 | 1 | 0 |
| Test-DqixPlayerPreviewRenderAdapter.ps1 | passed | 3305 | 0 | 0 |
| Test-DqixPlayerPreviewRenderService.ps1 | passed | 3120 | 0 | 0 |
| Test-DqixPlayerPreviewSamplesWorkspace.ps1 | passed | 1620 | 0 | 0 |
| Test-DqixPlayerPreviewSession.ps1 | passed | 1389 | 0 | 0 |
| Test-DqixPlayerPreviewUiContract.ps1 | passed | 2050 | 0 | 0 |
| Test-DqixPlayerPreviewWorkspaceInventory.ps1 | skipped | 1197 | 1 | 0 |
| Test-DqixPreparationCache.ps1 | passed | 2466 | 0 | 0 |
| Test-DqixRelocationSimulation.ps1 | passed | 5922 | 0 | 0 |
| Test-DqixRepairRestorePathLength.ps1 | passed | 1661 | 0 | 0 |
| Test-DqixResearchStore.ps1 | passed | 3583 | 0 | 0 |
| Test-DqixResearchWindow.ps1 | passed | 5062 | 0 | 0 |
| Test-DqixResearchWorkflow.ps1 | passed | 3222 | 0 | 0 |
| Test-DqixSkeletonAttachmentPromotion.ps1 | passed | 930 | 0 | 0 |
| Test-DqixRawNitroNames.ps1 | passed | 4177 | 0 | 0 |
| Test-DqixTextureCoverage.ps1 | skipped | 953 | 2 | 0 |
| Test-DqixTextureEvidence.ps1 | skipped | 763 | 1 | 0 |
| Test-DqixTransactionPathBudget.ps1 | passed | 4367 | 0 | 0 |
| Test-DqixVerifiedLeaf.ps1 | passed | 5538 | 0 | 0 |
| Test-DqixWorkbenchIntegration.ps1 | passed | 7303 | 0 | 0 |
| Test-DqixNarc.ps1 | passed | 1316 | 0 | 0 |
| Test-DqixTextureExportIdentity.ps1 | passed | 3979 | 0 | 0 |
| Test-DqixOwnerBundle.ps1 | passed | 3745 | 0 | 0 |
| Test-DqixOwnerBundleCollection.ps1 | passed | 5272 | 0 | 0 |
| Test-DqixRomInventoryReconciliation.ps1 | passed | 2265 | 0 | 0 |
| Test-DqixArchiveMemberReconciliation.ps1 | passed | 1871 | 0 | 0 |
| Test-DqixSoundInventoryEvidence.ps1 | passed | 4158 | 0 | 0 |
| Test-DqixModelInventoryEvidence.ps1 | passed | 2490 | 0 | 0 |
| Test-DqixAreaResourceInventory.ps1 | passed | 2354 | 0 | 0 |
| Test-DqixGraphicsFidelityInventory.ps1 | passed | 2362 | 0 | 0 |
| Test-DqixExtensionBreakdown.ps1 | passed | 2060 | 0 | 0 |
| Test-DqixUnknownQueue.ps1 | passed | 1640 | 0 | 0 |
| Test-DqixValidationProcess.ps1 | passed | 5752 | 0 | 0 |
| Test-DqixFileOwnership.ps1 | passed | 1547 | 0 | 0 |
| Test-DqixBuildIdentity.ps1 | passed | 2015 | 0 | 0 |
| Test-DqixRowOwnership.ps1 | passed | 1009 | 0 | 0 |
| Test-DqixPreviewExportGuards.ps1 | passed | 2154 | 0 | 0 |
| Test-DqixPreviewExport.ps1 | passed | 2277 | 0 | 0 |
| Test-DqixAnimatedExport.ps1 | passed | 2273 | 0 | 0 |
| Test-DqixViewerStartup.ps1 | passed | 5010 | 0 | 0 |
| Test-DqixProtectedInputs.ps1 | passed | 2032 | 0 | 0 |
| Test-DqixPreviewTiming.ps1 | passed | 2035 | 0 | 0 |
| Test-DqixModelGeometryPreview.ps1 | passed | 3590 | 0 | 0 |
| Test-DqixValidationSnapshot.ps1 | passed | 2606 | 0 | 0 |
| Test-DqixTextureRoundTrip.ps1 | passed | 4671 | 0 | 0 |
| Test-DqixAreaScenes.ps1 | passed | 2633 | 0 | 0 |
| Test-DqixResourcePackages.ps1 | passed | 5686 | 0 | 0 |
| Test-DqixUniversalInventory.ps1 | passed | 5607 | 0 | 0 |
| tests/audio/Test-DqixSoundEffectAudit.ps1 | passed | 3297 | 0 | 0 |
| Test-DqixDataTableExport.ps1 | passed | 2397 | 0 | 0 |
| Test-DqixTestOutputHygiene.ps1 | passed | 17831 | 0 | 0 |
| Test-DqixTestRegistry.ps1 | passed | 1913 | 0 | 0 |

## Next action

Push `work/v1-coverage-reconciliation` to `gitlab-dqix` only (never to the
release branch) and let Master merge. Agent 3 should pick up the
partial-family exporter fixes listed above; map and font no longer have
`not_run` rows.

## Blockers

- None for this branch; all real-ROM proof rows verified or have named refusals.
