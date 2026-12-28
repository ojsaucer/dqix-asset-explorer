# Agent 2 consolidated converted export (2026-12-28)

Branch: `work/agent2-consolidated-converted-export-2026-12-28`, based on `release/v1.0-integration`
head `fdbfafdb90fe6ef6c1d4e3289e942dca6eb2cd01` (includes Agent 1 `1402e1f`).
Scope: connect the proven BNCL/NCLR palette conversion and the proven NCGR R1/R2 OBJ cell
conversions to All Files, consolidate texture-member conversion into one service, preserve
exact source hash verification and provenance, and test written files through independent
readers. The coverage ledger CSV, converted manifest and common-format manifest were not edited.

## 1. Converter inventory (entry points and duplicates found)

| Entry point | File | What it did before | After |
| --- | --- | --- | --- |
| Converted route resolver / single-row converter / batch converter | `src/DqixDesktop/Export/DqixCovGapExports.cs` (`ResolveExportRoute`, `RunRouteConverter`, `ExportConvertedRow`, `ExportConvertedBatch`) | Shared only by All Files single and batch export; BNCG, BNSC and NCGR builders plus palette converter were used indirectly by the viewer through `DqixTextureMember` | One conversion service: `TryBuildTile`, `TryBuildScreen`, `TryBuildNcgrCells`, `TryBuildNcgrTileSheet` (viewer-only preview fallback for explicit native dimensions), `TryConvertPalette`/`ExportPalette`, `SavePngVerified`/`WritePngVerified`, `ReadBcfgDecoded`, `ToolCommit`, and one `provenance.json` writer |
| Texture member viewer / package / archive viewer | `src/DqixDesktop/Data/DqixGameplayData.cs` (`DqixTextureMember`) | Duplicated pairing (`ChoosePair`, `BoundScreens`, `BoundScreensByFit`), tile/screen sheet reads, palette swatch render, NCER/NCGR/NCLR matching (`NcerCandidate`, `NcerNcgrEdge`, `CountPerfectMatchings`), and a raw-only BCFG read | Delegates to `DqixCovGapExports.TryBuildTile`, `TryBuildScreen`, `TryConvertPalette`, `TryBuildNcgrCells`, `TryBuildNcgrTileSheet`, `ReadBcfgDecoded`; `DqixTextureMember.ExportPng` uses the shared verified PNG writer. Old duplicate private methods were removed |
| BCFG viewer panel / preview | `src/DqixDesktop/Data/DqixGameplayData.cs` (`DqixBcfgPreview`, `DqixBcfgPreviewPanel`) | Panel and preview read stored BCFG only; LZ10 decoding existed only in the converted export path | `DqixBcfgPreviewPanel.ShowBytes`/`ShowMember` and `DqixBcfgPreview.ExportPng` use the shared `DqixCovGapExports.ReadBcfgDecoded` and verified PNG writer |
| All Files page | `src/DqixDesktop/Shell/AllFilesPage.cs` | Single/batch converted export used the shared route resolver; viewer PNG went through `DqixTextureMember`; clip-list export called the raw `DqixBcfgPreview.Read` | Viewer PNG/clip paths use the same shared readers; `ExportTextureClips` uses `DqixCovGapExports.ReadBcfgDecoded`; single and batch already call `ExportConvertedRow`; palette route added in the shared resolver so BNCL/NCLR rows now have a converted route |
| Coverage preview probe | `tests/coverage/DqixPreviewCompletionProbe.cs` | Carried its own copies of NCGR candidate/edge/perfect-matching helpers and palette/NCGR pairing | Duplicate NCGR matching removed; `TryTextureMember` calls `DqixTextureMember.Read`; loose same-directory sibling collection kept |
| Specialized palette reader | `src/DqixDesktop/Graphics/DqixGraphics.cs` (`ReadPalette`, `ReadNclr`) | Read BNCL PALT and NCLR TTLP/PMCP; not a converter | Reused by the shared palette converter; no second palette decoder was added |
| Palette inspection panel | `DqixTexturePaletteReader` | Read-only inspection of palette members | Left as read-only inspection; no conversion duplication |
| Legacy preparation-stage batch exporter | `scripts/Export-Dqix2D.ps1` | Standalone preparation script with its own `Choose-Pair` and `Save-Image` | Not on viewer, All Files or converted batch paths; left untouched (see Remaining) |

## 2. Palette resources and editable format

Query of the existing converted-export manifest TSV (5,609 texture-member rows) gave the 509
no-route rows: 370 BNCL and 139 NCLR. A read-only probe on all 509 stored members found:
BNCL 370 (all PALT 256-color palettes), NCLR 139 (all 4bpp; 120 with a PCMP bank table, 0
extended; 1 to 16 banks), and 0 hash/size failures.

Connected route in `DqixCovGapExports.ResolveExportRoute`:
`texture-member` / `fmt BNCL`, `NCLR` or extension `.bncl`, `.nclr` -> converter
`palette-swatch`, output kind `json+png`, files `palette.json` and `palette.png`.

### Chosen editable format: documented JSON `palette.json`

Why JSON instead of JASC-PAL `.pal`: `.pal` stores flat 8-bit RGB. The NDS source stores exact
15-bit rgb555 words, so expanding to 8-bit RGB and editing back loses the exact source words;
JASC-PAL also has no place for NCLR bit depth, bank size or sparse PCMP bank IDs (for example
the sparse bank tables in `fat:102!*!1 cm_cellobj_mainscr_pltt.NCLR`). The JSON file keeps the exact
15-bit word beside its expanded 8-bit channels, is self-describing, and can hold the explicit
NCLR bank table. Schema (fixed order, UTF-8 without BOM):

```json
{
  "Kind": "dqix-palette",
  "SchemaVersion": 1,
  "Format": "BNCL | NCLR",
  "Converter": "palette-swatch",
  "SourceName": "data/.../member.bncl",
  "SourceSHA256": "<sha256 of the stored member bytes>",
  "Encoding": "rgb555-le16",
  "Bits": 4,
  "BankSize": 16,
  "Banks": [ { "Bank": 2, "FirstColor": 0, "ColorCount": 16 } ],
  "ColorCount": 32,
  "Colors": [ { "Index": 0, "Rgb555": 12345, "R": 193, "G": 165, "B": 96 } ]
}
```

- `Colors` is in stored TTLP order; `Rgb555` is the exact little-endian 16-bit source word
  (bits 0-4 red, 5-9 green, 10-14 blue) and `R/G/B = (v5 << 3) | (v5 >> 2)`.
- NCLR adds `Bits`, `BankSize` (`1 << Bits`) and `Banks` in stored PCMP/TTLP order with
  `FirstColor` as the flat color index. BNCL has no bank table in PALT, so those keys are omitted.
- Visual representation `palette.png`: flat 16x16-pixel cells, 16 columns, dark background
  RGB(24,27,34), fully opaque; the layout matches the old preview swatch, so existing pixels
  and outputs stay stable. Every PNG is reloaded and pixel-hash checked before publication.

## 3. Provenance and hash verification

`provenance.json` keeps the existing fields and adds `Commit`, `OutputPath` and each file's
`Path`:

- `SourceSHA256` is always computed from the exact stored member bytes (never copied from the
  inventory digest); a row whose recorded `SHA256` differs is refused as a hash mismatch before
  any output is left.
- `Commit` comes from the assembly informational version after `+`, or `"source-tree"` when the
  in-process PowerShell compile host has no commit metadata.
- `OutputPath` is the full output folder with `/` separators; each `Files[]` entry has `Name`,
  `Path = OutputPath + "/" + Name`, `Bytes` and `SHA256`.
- Palette outputs: `palette.json` repeats `SourceName`/`SourceSHA256`; `palette.png` is listed in
  provenance with its own SHA-256.

## 4. NCGR R1/R2 conversion expansion

The shared `TryBuildNcgrCells` keeps the strict validation and adds the two proved companion
forms from Agent 1 inside the same service (viewer and converted export both use it):

1. Direct: one NCGR, one NCLR, one NCER in the pool (`objset=unique-in-container`).
2. R1: unique loose same-directory exact-stem NCLR and NCER (`objset=loose-exact-stem`):
   3 rows `fat:1404 obj_minimap.NCGR`, `fat:1447 tmap_field_obj.NCGR`,
   `fat:1452 tmap_ufix_obj.NCGR`.
3. R2: unique structural perfect matching over 2..6 NCGR/NCLR/NCER members using NCER tile
   coverage with the `1 << mode` stride and NCER-to-NCLR bank slots
   (`objset=structural-unique-match`): 10 rows `fat:102!0!0`, `!0!4`, `!1!0`, `!1!4`,
   `!2!0`, `!2!4`, `!3!0`, `!3!4`, `!4!0`, `!4!4`
   (`cm_cellobj_mainscr_chara.NCGR`, `cm_cellobj_subscr_chara_*.NCGR`).

Rows without a unique proof (multiple fitting pairs, 100% tile coverage missing, affine objects,
ambiguous bank) keep their refusal and reason. The shared preview now uses these strict rules;
the NCGR tile-sheet preview fallback remains viewer-only for explicit native dimensions and has
no converted route.

## 5. Real-ROM verification (independent readers)

Tool: `tests/agent2/Verify-DqixConsolidatedConversions.ps1` (driver, not a gate suite).
ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`
(SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`); inventory:
`C:/Users/johnn/Desktop/1TestBuild/a5bbe96f69256d97/b-251d452f2153/UNIVERSAL_INVENTORY/universal-inventory.json`.
Each texture-member row is exported through the real All Files page single-row converted export
path into a temporary folder. The verifier:
- reads the source member bytes back from the ROM and compares their SHA-256 with the inventory,
  result and provenance;
- checks provenance fields, folder contents, file bytes and file hashes for every passing row;
- decodes every written PNG through the independent PNG reader (`tests/agent2/DqixIndependentReaders.cs`);
- for every palette row, parses the source PALT/RLCN bytes and the written `palette.json` with
  independent readers, compares every color/bank field, then decodes `palette.png` and compares
  every pixel against the source-derived swatch;
- confirms refused rows leave no destination files.

Measured on 2026-12-28 (temporary output deleted after each run):

- Rows processed: 5,609. Pass: **5,205**. Refused: **404**. Failures: **0**.
- Pass by format: BCFG 3,778; BNSC 532; BNCG 272; NCGR 114; BNCL 370; NCLR 139.
- Refused by format: BNSC 158; BNCG 136; NCGR 110.
- Converters: `bcfg-clips` 3,778; `bnsc-screen` 532; `bncg-tile` 272; `ncgr-cells` 114;
  `palette-swatch` 509.
- Refusal groups: missing or ambiguous BNCL palette pairing 146; ambiguous palette bank binding
  81; ambiguous tile-index fit 52; no fitting sibling BNCG tileset 15; OBJ sprite pairing
  ambiguous or unproved 86; unsupported affine object 14; incomplete NCGR tile coverage 10;
  no converted route 0.
- Newly passing rows: 522 (509 no-route palette rows; 13 OBJ sprite pairing rows). Regressions
  (old pass now refused): 0. Refusal group changes among remaining refused rows: 0.
- Palette rows: 509 pass (BNCL 370, NCLR 139, 120 with PCMP bank tables); `palette.json`
  independent checks 509/509; `palette.png` independent swatch checks 509/509; 28,774,400 pixels
  compared against the source-derived swatch.
- NCGR: 114 pass, 2,017 cell PNGs, 13 newly passing rows (6-cell and 25-cell R2 sets, 44-cell
  `obj_minimap.NCGR`, 7-cell `tmap_field_obj.NCGR`, 2-cell `tmap_ufix_obj.NCGR`).
- PNG output files decoded by the independent PNG reader: 3,330 (509 palette + 2,017 NCGR cells
  + 272 BNCG + 532 BNSC). Every provenance file matched disk bytes and hashes.

Named newly converted examples:
- BNCL: `fat:41!1 bg_bt.bncl`, `fat:42!0!7 cm_eyecol_npc_pltt.bncl`,
  `fat:42!0!8 cm_eyecol_pltt.bncl`.
- NCLR: `fat:102!0!1 cm_cellobj_mainscr_pltt.NCLR`,
  `fat:102!0!5 cm_cellobj_subscr_pltt.NCLR`, `fat:102!1!1 cm_cellobj_mainscr_pltt.NCLR`.
- NCGR R2: `fat:102!0!0 cm_cellobj_mainscr_chara.NCGR` (6 cells),
  `fat:102!0!4 cm_cellobj_subscr_chara_fr.NCGR` (25 cells), and the other 8 language-set rows.
- NCGR R1: `fat:1404 obj_minimap.NCGR` (44 cells), `fat:1447 tmap_field_obj.NCGR` (7 cells),
  `fat:1452 tmap_ufix_obj.NCGR` (2 cells).

Named still-refused examples: `fat:41!0 bg_bt.bncg` (ambiguous palette bank binding),
`fat:42!0!0 cm_eyecol_chara.bncg` (missing or ambiguous BNCL palette pairing),
`fat:43!0!7 cm_face_woman_icon.bnsc` (ambiguous tile-index fit),
`fat:1395!0!1 obj_bt.NCGR` (incomplete NCGR tile coverage),
`fat:1406!1 obj_mm.NCGR` (unsupported affine object).

## 6. Expected counts for Agent 3 (ledger regeneration)

Do not edit the ledger CSV or manifests here. Expected regeneration changes from the
2026-12-27 texture-member converted-export baseline (4,683 pass / 926 refused):

| Metric | Old | Expected new | Delta |
| --- | --- | --- | --- |
| Converted pass | 4,683 | 5,205 | +522 |
| Converted refused | 926 | 404 | -522 |
| Pass by format | BCFG 3,778; BNSC 532; BNCG 272; NCGR 101; BNCL 0; NCLR 0 | BCFG 3,778; BNSC 532; BNCG 272; NCGR 114; BNCL 370; NCLR 139 | BNCL +370; NCLR +139; NCGR +13 |
| Refused by format | BNCL 370; NCLR 139; BNSC 158; BNCG 136; NCGR 123 | BNSC 158; BNCG 136; NCGR 110 | BNCL -370; NCLR -139; NCGR -13 |

New refusal groups (total 404):

- missing or ambiguous BNCL palette pairing: 146 (unchanged)
- ambiguous palette bank binding: 81 (unchanged)
- ambiguous tile-index fit: 52 (unchanged)
- no fitting sibling BNCG tileset: 15 (unchanged)
- OBJ sprite pairing ambiguous or unproved: 86 (was 99; -13 newly proved R1/R2)
- unsupported affine object: 14 (unchanged)
- incomplete NCGR tile coverage: 10 (unchanged)
- no confirmed converted export route: 0 (was 509; BNCL/NCLR route added)

Preview expectation after consolidation (derived from the shared code path; the full 5,609-row
preview probe was not rerun in this piece): viewers and converted export both use the strict
shared rules, so preview should align to 5,205 OK / 404 refused (the old preview had 5,200 OK /
409 refused because it used an exact-basename screen fallback for 2 BNSC rows and preview-only
NCGR cases). Agent 3 should regenerate the preview probe output from the shared code.

## 7. Tests and gate

- New synthetic gate suite: `tests/agent2/Test-DqixConsolidatedConversions.ps1` with fixture
  builders `tests/agent2/DqixConsolidatedFixtures.ps1`, independent readers
  `tests/agent2/DqixIndependentReaders.cs` and `tests/agent2/DqixIndependentFileReaders.ps1`.
  Registered in `tests/registry.json` (gate, rom-free, area export, evidence PASS 2026-12-28)
  and added to `scripts/Test-DqixPublicReadiness.ps1` (154 gate suites, 142 passed pin;
  `ci/Run-DqixPipeline.ps1` pins updated to 154 total / 142 passed / 12 skipped).
- Existing `scripts/Test-DqixTextureMemberExport.ps1` updated for strict fixture grouping (each
  synthetic folder is one pairing group, one-tile BNCG avoids an artificial tile-fit tie in the
  mixed package fixture) and for the shared missing-palette message wording; 91 assertions pass.
- Real verifier: `tests/agent2/Verify-DqixConsolidatedConversions.ps1` (not a Test-Dqix* gate
  suite; needs a ROM and inventory; temp output deleted unless `-KeepOutputs`).

Full gate run on 2026-12-28 with `Workers=4`, `DQIX_TEST_OUTPUT_ROOT=C:/Users/johnn/AppData/Local/Temp/dqix-a2-gate-20261228`
and `DQIX_COMPILE_CACHE=C:/Users/johnn/AppData/Local/Temp/dqix-a2-cache-consolidate` (the output root is outside
`%TEMP%\dqix-t`). Command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Test-DqixPublicReadiness.ps1 -Workers 4`.

- Result: `GATE-COUNTS|passed=142|skipped=12|failed=0|total=154|full=1|policy=PASS`; wall 285,409 ms; exit 0.
- `PASS: 142 passed, 12 skipped, 0 failed, of 154 ROM-free readiness suites; all skipped suites are on the explicit allowlist and a skipped suite is not a pass. Local-ROM clean-room validation remains a separate mandatory binary release gate.`
- New suite `tests/agent2/Test-DqixConsolidatedConversions.ps1`: ran in 6,895 ms, exit 0 (197 assertions).
- Failed suites: none. Not run: none.

### Passed suites (142)

`Test-DqixKeyboardEditing.ps1`, `Test-DqixResearchGuidance.ps1`, `Test-DqixPreparationCleanup.ps1`, `Test-DqixRomCheckpoint.ps1`, `Test-DqixSymbols.ps1`, `Test-DqixExportThroughput.ps1`, `Test-DqixBundleReadiness.ps1`, `Test-DqixViewerCheckpoint.ps1`, `Test-DqixNavigationDpi.ps1`, `Test-DqixAllFilesBrowser.ps1`, `Test-DqixModelViewportResize.ps1`, `Test-DqixMapAreaAutoSelect.ps1`, `Test-DqixModelAutoLoad.ps1`, `Test-DqixReleaseSafety.ps1`, `Test-DqixEndToEndWorkflow.ps1`, `Test-DqixModelThumbnails.ps1`, `Test-DqixViewerResearchSelection.ps1`, `Test-DqixTextureLibrary.ps1`, `Test-DqixPackagedStartup.ps1`, `Test-DqixTextureMemberExport.ps1`, `tests/agent2/Test-DqixConsolidatedConversions.ps1`, `Test-DqixAllFilesPage.ps1`, `Test-DqixDurableJson.ps1`, `Test-DqixSecondPersonReviewPacket.ps1`, `Test-DqixResourceAccess.ps1`, `Test-DqixProjectReconnect.ps1`, `Test-DqixFontMasks.ps1`, `Test-DqixDarkMode.ps1`, `Test-DqixExportMenu.ps1`, `Test-DqixRomSymbols.ps1`, `Test-DqixSchemaMigration.ps1`, `Test-DqixExternalDriveSimulation.ps1`, `Test-DqixLockConcurrency.ps1`, `Test-DqixExportDestination.ps1`, `Test-DqixSpriteIdentity.ps1`, `Test-DqixViewerShellBinding.ps1`, `Test-DqixModelValidation.ps1`, `Test-DqixExternalPathBundle.ps1`, `Test-DqixTextureGapAnalysis.ps1`, `Test-DqixResearchReviewCorrections.ps1`, `Test-DqixHelperDrift.ps1`, `Test-DqixGameplayData.ps1`, `Test-DqixMonsterSemanticViews.ps1`, `Test-DqixSemanticIndex.ps1`, `Test-DqixSdatSampleDecode.ps1`, `Test-DqixSseqRender.ps1`, `Test-DqixNsbcaClipExport.ps1`, `Test-DqixPackageMemberExtract.ps1`, `Test-DqixPackageExport.ps1`, `Test-DqixWorkers.ps1`, `Test-DqixGltfExternalTexture.ps1`, `Test-DqixLzDecompressor.ps1`, `Test-DqixManagedImport.ps1`, `Test-DqixPreparationContracts.ps1`, `Test-DqixReproducibility.ps1`, `Test-DqixPreparationIncremental.ps1`, `Test-DqixResourceIncremental.ps1`, `Test-DqixStageWiringLibrary.ps1`, `Test-DqixStageWiringTextures.ps1`, `Test-DqixStageWiringTwoD.ps1`, `Test-DqixStageWiringCandidates.ps1`, `Test-DqixPreparationRecovery.ps1`, `Test-DqixGp2Extractor.ps1`, `Test-DqixAudioBrowser.ps1`, `Test-DqixAudioWavPlayback.ps1`, `Test-DqixCoverageBaseline.ps1`, `Test-DqixAssetCoverageContracts.ps1`, `Test-DqixBrowserShellModel.ps1`, `Test-DqixPlayerAnimationSampler.ps1`, `Test-DqixAssetCapabilityAdapter.ps1`, `Test-DqixAssetCapabilityShellBinding.ps1`, `Test-DqixAssetCoverageMatrix.ps1`, `Test-DqixGraphicsAdmission.ps1`, `Test-DqixAssetCoverageSchemas.ps1`, `Test-DqixCandidateContext.ps1`, `Test-DqixCandidatePerformanceContract.ps1`, `Test-DqixDecompReference.ps1`, `Test-DqixDecompUpstreamFormats.ps1`, `Test-DqixDependenciesDefaults.ps1`, `Test-DqixDiagnostics.ps1`, `Test-DqixEquipmentInventoryJson.ps1`, `Test-DqixEquipmentInventoryModel.ps1`, `Test-DqixExplicitMeshProvider.ps1`, `Test-DqixLanguageEvidence.ps1`, `Test-DqixLibraryPipeline.ps1`, `Test-DqixMonsterAnimationSweep.ps1`, `Test-DqixMonsterNamingPilot.ps1`, `Test-DqixMonsterRelationshipProvider.ps1`, `Test-DqixPlayerAnimationCapture.ps1`, `Test-DqixPlayerCompatibilityReport.ps1`, `Test-DqixPlayerModelContextResolver.ps1`, `Test-DqixPlayerPreviewComposition.ps1`, `Test-DqixPlayerPreviewIntegratedContract.ps1`, `Test-DqixPlayerPreviewRenderAdapter.ps1`, `Test-DqixPlayerPreviewRenderService.ps1`, `Test-DqixPlayerPreviewSamplesWorkspace.ps1`, `Test-DqixPlayerPreviewSession.ps1`, `Test-DqixPlayerPreviewUiContract.ps1`, `Test-DqixPlayerStage0Assembly.ps1`, `Test-DqixPreparationCache.ps1`, `Test-DqixRelocationSimulation.ps1`, `Test-DqixRepairRestorePathLength.ps1`, `Test-DqixResearchStore.ps1`, `Test-DqixResearchWindow.ps1`, `Test-DqixResearchWorkflow.ps1`, `Test-DqixSkeletonAttachmentPromotion.ps1`, `Test-DqixRawNitroNames.ps1`, `Test-DqixTransactionPathBudget.ps1`, `Test-DqixVerifiedLeaf.ps1`, `Test-DqixWorkbenchIntegration.ps1`, `Test-DqixNarc.ps1`, `Test-DqixTextureExportIdentity.ps1`, `Test-DqixOwnerBundle.ps1`, `Test-DqixOwnerBundleCollection.ps1`, `Test-DqixRomInventoryReconciliation.ps1`, `Test-DqixArchiveMemberReconciliation.ps1`, `Test-DqixSoundInventoryEvidence.ps1`, `Test-DqixModelInventoryEvidence.ps1`, `Test-DqixAreaResourceInventory.ps1`, `Test-DqixGraphicsFidelityInventory.ps1`, `Test-DqixExtensionBreakdown.ps1`, `Test-DqixUnknownQueue.ps1`, `Test-DqixValidationProcess.ps1`, `Test-DqixFileOwnership.ps1`, `Test-DqixBuildIdentity.ps1`, `Test-DqixRowOwnership.ps1`, `Test-DqixPreviewExportGuards.ps1`, `Test-DqixPreviewExport.ps1`, `Test-DqixAnimatedExport.ps1`, `Test-DqixViewerStartup.ps1`, `Test-DqixProtectedInputs.ps1`, `Test-DqixPreviewTiming.ps1`, `Test-DqixModelGeometryPreview.ps1`, `Test-DqixValidationSnapshot.ps1`, `Test-DqixTextureRoundTrip.ps1`, `Test-DqixAreaScenes.ps1`, `Test-DqixResourcePackages.ps1`, `Test-DqixUniversalInventory.ps1`, `tests/audio/Test-DqixSoundEffectAudit.ps1`, `Test-DqixDataTableExport.ps1`, `Test-DqixTestOutputHygiene.ps1`, `Test-DqixTestRegistry.ps1`

### Skipped suites (12, all on the explicit allowlist; a skip is not a pass)

`Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`, `Test-DqixOptionalFonts.ps1`, `Test-DqixFontSealedExport.ps1`, `Test-DqixMapGeometryContract.ps1`, `Test-DqixGpcVerifier.ps1`, `Test-DqixObg.ps1`, `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`

Optional non-gate drivers run locally: `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1` 20/21
pass (Test-1.4 missed its manifest-failure timing once and passed alone; pre-existing
injector timing), `tests/agent2/Invoke-Agent2ReviewFixTests.ps1` refused at its first check
because no built `C:` application exists in this checkout (no exe was requested or built).

## 8. Behaviour notes and remaining items

- Viewers now use strict shared rules; the old exact-basename BNSC fallback and preview-only NCGR
  extras are intentionally gone so preview and converted export agree (5,205 / 404 expected).
- `scripts/Export-Dqix2D.ps1` remains a separate legacy preparation-stage script with its own
  pairing/PNG writer; it is not called by viewers, All Files or converted batch export. Follow-up:
  retire or redirect it to the shared service if the preparation stage still needs it.
- Existing suite `tests/agent4/Invoke-Agent4CiGateAudit.ps1` (manual CI audit, not in the gate)
  still carries the old 153/141 gate pins; it was not updated here.
