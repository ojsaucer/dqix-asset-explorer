# Texture-member common-format export (Agent 2)

Date: 2026-12-23. Branch: `work/q2f-texture-member-export`. Version text: 0.8.0. No exe build.
Base: release branch head `4ae5bb454ebc`.

## Completed

- Added texture-member pairing, preview and common-format export in
  `src/DqixDesktop/Data/DqixGameplayData.cs`:
  - Existing readers and renderers only: `DqixGraphics.ReadTiles`, `ReadNcgr`, `ReadScreen`,
    `ReadPalette`, `ReadNclr`, `ResolveTileBanks`, `RenderTiles`, `Color555`, and the existing
    `DqixBcfgPreview` parser. No new decoder was written.
  - Pairing follows the existing `DqixTextureMember` exact-basename rule, else unique-in-group in
    the same container. Missing or ambiguous palettes/tilesets refuse with the candidate list.
  - Image tile sheets render at native dimensions. Linear, VRAM-transfer and display-dimension
    NCGR inputs refuse; bit-depth mismatches and incomplete banks refuse.
  - Multi-bank BNCG palettes use only an unambiguous sibling BNSC screen whose own tileset and
    palette pairing binds the target and palette. Without that evidence the member refuses.
  - BNCL and NCLR palette members render a direct color swatch from the member colors.
  - PNG export writes the exact preview bitmap, reloads it, and compares its 32bpp ARGB pixel
    hash with `DqixTextureExport.NativeRgbaHash` before reporting success.
  - BCFG exposes the existing partial clip list as CSV, JSON and TXT (header words and clip names,
    with the undecoded timing/looping/opcode limitation recorded) plus a PNG of the existing table
    preview. BCFG is not counted as PNG-only converted export; its qualifying format is text.
- Added per-row export in all three member views while keeping raw export unchanged beside it:
  - All Files page (`src/DqixDesktop/Shell/AllFilesPage.cs`): `ExportTextureMemberPng` and
    `ExportTextureMemberClips` controls, `ReadTextureMember`, `ExportTexturePng`,
    `ExportTextureClips`. Existing `ExtractSelectedFiles` is untouched.
  - Package member panel (`src/DqixDesktop/DqixTextureViewer.cs`, `DqixPackagePanel`):
    `ExportPackageMemberPng` button, `ReadTextureMember`, `ReadSelectedTextureMember`,
    `ExportMemberPng`, `ExportSelectedMemberPng`, `ExportSelectedMemberPngTo`, plus texture-member
    and BCFG member routing in the viewer and `TextureMemberPanel` in `EnsureReportPanels`.
    Existing `ExportSelectedMemberTo` raw export is untouched.
  - Archive member view (`src/DqixDesktop/Shell/DqixAllFilesBrowser.cs`):
    `ExportArchiveMemberPng` button and `ExportSelectedArchiveMemberPng`. Existing
    `ExportSelectedArchiveMember` raw export is untouched.
- Added `DqixTextureMember.SafeStem` so export dialog defaults replace characters Windows rejects
  (found on real member `ms04_??anatos.bcfg` from the inventory).
- Added `scripts/Test-DqixTextureMemberExport.ps1` (91 assertions) and registered it in the
  readiness gate and `tests/registry.json`.
- Updated `tests/workbench/helper-port-drift.json` for the reviewed `DqixTextureViewer.cs` change.

## Verified

- Real-ROM probe (`q2f-probe.ps1`, real inventory SHA-256
  `8710C8D0EE172043070D80C004B3B2E258585BB5D1572E9B41C48A00B1A360EE`, real ROM SHA-256
  `A5BBE96F69256D973C145D92E69BB8813B6F07EDF28ABFD9D69B9C2C75599B32`):
  - Ledger texture-member rows: **5,609**.
  - Rows with a verified common-format export after this piece: **4,820** (85.9%).
  - Refused rows with named reasons: **789** (no guessing).
  - Export failures: **0** after the `SafeStem` fix; before the fix one BCFG row failed with
    `Illegal characters in path` and was fixed and re-run.
  - PNG exports: **1,288 files** (all 1,168 passing image members; 120 sampled BCFG table PNGs).
    Every PNG was reopened and compared pixel-for-pixel with its preview by `ExportPng`.
  - BCFG clip-list CSV exports: **3,652 files**, one for every passing BCFG row; file creation and
    SHA-256 hash were checked. Synthetic tests cover JSON and TXT too.
  - Broad real example rows:
    - `fat:41!2 bg_bt.bnsc` 256x192, exact-basename tileset/palette, per-entry banks -> PNG.
    - `fat:41!1 bg_bt.bncl` 256x256 palette swatch -> PNG.
    - `fat:58!3 eq_re0.bnsc` 224x72, unique-in-group pairing -> PNG.
    - `fat:1475!34!0 eb0000.bcfg` -> CSV clip list + table PNG.
    - `fat:42!0!7 cm_eyecol_npc_pltt.bncl` -> PNG.
  - Refusal classes:
    - NCGR 224: `NCGR has no explicit native tile dimensions; no guessed grid is allowed.`
    - BCFG 126: `BCFG header clip count is outside the supported 1..256 range (unsupported BCFG
      script layout variant).`
    - BNSC 291: missing or ambiguous tileset pairing with candidate lists.
    - BNCG 148: 93 ambiguous palette-bank bindings (including 11 screen-evidence cases refused for
      unreferenced nontransparent tiles) and 55 missing/ambiguous palette pairings.
- Tests run from the worktree root:
  - `Test-DqixTextureMemberExport.ps1`: PASS (91 assertions).
  - `Test-DqixAllFilesPage.ps1`: PASS (360 checks, synthetic).
  - `Test-DqixAllFilesBrowser.ps1`: PASS (213 assertions).
  - `Test-DqixPackageMemberExtract.ps1`: PASS (15 checks).
  - `Test-DqixTextureExportIdentity.ps1`: PASS (32 assertions).
  - `Test-DqixGameplayData.ps1`: PASS (45 checks).
  - `Test-DqixHelperDrift.ps1`: PASS (65 checks).
  - `Test-DqixTestRegistry.ps1`: PASS (3,202 checks; 281 scripts, 14 drivers, 146 gate suites).
  - Full gate `Test-DqixPublicReadiness.ps1`: **PASS**, exit 0, all 146 ROM-free readiness suites
    completed in 388,338 ms; 140 suites ran/passed (6 with skip reports), 6 suites logged skipped,
    0 failed, 14 skip reports from 12 suites. Skipped suites: `Test-DqixPreviewBackground.ps1`,
    `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`,
    `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1`,
    `Test-DqixTextureEvidence.ps1`. Passing suites that logged skip reports:
    `Test-DqixSymbolNativeAudit.ps1`, `Test-DqixOptionalFonts.ps1`,
    `Test-DqixFontSealedExport.ps1`, `Test-DqixMapGeometryContract.ps1`,
    `Test-DqixGpcVerifier.ps1`, `Test-DqixObg.ps1`.
  - UI appearance was not visually inspected; controls were exercised headlessly. No exe build
    or interactive click-through was done.

## Measurements

| Format | Rows | Pass and exported | Refused | Common-format evidence |
| --- | ---: | ---: | ---: | --- |
| BCFG | 3,778 | 3,652 | 126 | 3,652 CSV clip lists; 120 also PNG table previews |
| BNCG | 408 | 260 | 148 | 260 PNG |
| BNCL | 370 | 370 | 0 | 370 PNG palette swatches |
| BNSC | 690 | 399 | 291 | 399 PNG |
| NCGR | 224 | 0 | 224 | 0 (named refusal) |
| NCLR | 139 | 139 | 0 | 139 PNG palette swatches |
| **Total** | **5,609** | **4,820** | **789** | 1,288 PNG files + 3,652 BCFG CSV files |

Ledger baseline before this piece: `texture-member` 5,609 rows, 0 common-format exports. After this
piece the app has per-row common-format export for 4,820 rows and a named refusal for 789 rows; the
remaining ledger column update belongs to Agent 3's measurement files, which were not edited.

## Defects

- Found and fixed during real-ROM verification: a BCFG member stem from the inventory,
  `ms04_??anatos.bcfg`, contained `?` and produced `Illegal characters in path` when used as the
  export dialog default filename. `DqixTextureMember.SafeStem` now sanitises dialog stems; the
  repeated real-ROM probe recorded 0 export failures.
- No open defect in this piece. The 126 BCFG unsupported header variants and the palette/tileset
  refusals are named limitations, not unrecorded failures.

## Integration

- New suite `scripts/Test-DqixTextureMemberExport.ps1` is in the full readiness gate and the test
  registry.
- `tests/workbench/helper-port-drift.json` now records the reviewed `DqixTextureViewer.cs` hash.
- Existing raw export paths are unchanged; no model, map, sound or sequence files and no Agent 3
  ledger/measurement files were touched.
- Branch `work/q2f-texture-member-export` is based on release branch head `4ae5bb454ebc`.

## Next action

- Master merges `work/q2f-texture-member-export`; Agent 3 can update the texture-member ledger
  column from this evidence (4,820 common-format rows; 789 named refusals) on the merged branch.
- An optional follow-up is to render table PNGs for all 3,652 BCFG rows instead of the 120-row
  sample; the common-format count is already carried by the 3,652 CSV clip lists.

## Blockers

- None for the export gap closed here. The 789 refused rows need new decoder or binding evidence;
  no guessed palette or dimension is used. The 6 skipped readiness suites and the passing suites
  with skip reports depend on real prepared assets or the real ROM outside the ROM-free gate.

### Full gate per-suite record

| # | Suite | Status |
| ---: | --- | --- |
| 1 | Test-DqixKeyboardEditing.ps1 | passed |
| 2 | Test-DqixResearchGuidance.ps1 | passed |
| 3 | Test-DqixPreparationCleanup.ps1 | passed |
| 4 | Test-DqixRomCheckpoint.ps1 | passed |
| 5 | Test-DqixSymbols.ps1 | passed |
| 6 | Test-DqixExportThroughput.ps1 | passed |
| 7 | Test-DqixBundleReadiness.ps1 | passed |
| 8 | Test-DqixViewerCheckpoint.ps1 | passed |
| 9 | Test-DqixNavigationDpi.ps1 | passed |
| 10 | Test-DqixAllFilesBrowser.ps1 | passed |
| 11 | Test-DqixModelViewportResize.ps1 | passed |
| 12 | Test-DqixMapAreaAutoSelect.ps1 | passed |
| 13 | Test-DqixModelAutoLoad.ps1 | passed |
| 14 | Test-DqixReleaseSafety.ps1 | passed |
| 15 | Test-DqixEndToEndWorkflow.ps1 | passed |
| 16 | Test-DqixModelThumbnails.ps1 | passed |
| 17 | Test-DqixPreviewBackground.ps1 | skipped |
| 18 | Test-DqixViewerResearchSelection.ps1 | passed |
| 19 | Test-DqixTextureLibrary.ps1 | passed |
| 20 | Test-DqixPackagedStartup.ps1 | passed |
| 21 | Test-DqixTextureMemberExport.ps1 | passed |
| 22 | Test-DqixAllFilesPage.ps1 | passed |
| 23 | Test-DqixDurableJson.ps1 | passed |
| 24 | Test-DqixSecondPersonReviewPacket.ps1 | passed |
| 25 | Test-DqixResourceAccess.ps1 | passed |
| 26 | Test-DqixProjectReconnect.ps1 | passed |
| 27 | Test-DqixFontMasks.ps1 | passed |
| 28 | Test-DqixDarkMode.ps1 | passed |
| 29 | Test-DqixRomSymbols.ps1 | passed |
| 30 | Test-DqixSchemaMigration.ps1 | passed |
| 31 | Test-DqixSymbolNativeAudit.ps1 | passed (skip report logged) |
| 32 | Test-DqixExternalDriveSimulation.ps1 | passed |
| 33 | Test-DqixLockConcurrency.ps1 | passed |
| 34 | Test-DqixExportDestination.ps1 | passed |
| 35 | Test-DqixOptionalFonts.ps1 | passed (skip report logged) |
| 36 | Test-DqixSpriteIdentity.ps1 | passed |
| 37 | Test-DqixViewerShellBinding.ps1 | passed |
| 38 | Test-DqixModelValidation.ps1 | passed |
| 39 | Test-DqixExternalPathBundle.ps1 | passed |
| 40 | Test-DqixTextureGapAnalysis.ps1 | passed |
| 41 | Test-DqixResearchReviewCorrections.ps1 | passed |
| 42 | Test-DqixHelperDrift.ps1 | passed |
| 43 | Test-DqixGameplayData.ps1 | passed |
| 44 | Test-DqixFontSealedExport.ps1 | passed (skip report logged) |
| 45 | Test-DqixSdatSampleDecode.ps1 | passed |
| 46 | Test-DqixSseqRender.ps1 | passed |
| 47 | Test-DqixMapGeometryContract.ps1 | passed (skip report logged) |
| 48 | Test-DqixNsbcaClipExport.ps1 | passed |
| 49 | Test-DqixPackageMemberExtract.ps1 | passed |
| 50 | Test-DqixWorkers.ps1 | passed |
| 51 | Test-DqixGltfExternalTexture.ps1 | passed |
| 52 | Test-DqixLzDecompressor.ps1 | passed |
| 53 | Test-DqixManagedImport.ps1 | passed |
| 54 | Test-DqixPreparationContracts.ps1 | passed |
| 55 | Test-DqixReproducibility.ps1 | passed |
| 56 | Test-DqixPreparationIncremental.ps1 | passed |
| 57 | Test-DqixResourceIncremental.ps1 | passed |
| 58 | Test-DqixStageWiringLibrary.ps1 | passed |
| 59 | Test-DqixStageWiringTextures.ps1 | passed |
| 60 | Test-DqixStageWiringTwoD.ps1 | passed |
| 61 | Test-DqixStageWiringCandidates.ps1 | passed |
| 62 | Test-DqixPreparationRecovery.ps1 | passed |
| 63 | Test-DqixGp2Extractor.ps1 | passed |
| 64 | Test-DqixGpcVerifier.ps1 | passed (skip report logged) |
| 65 | Test-DqixAudioBrowser.ps1 | passed |
| 66 | Test-DqixAudioWavPlayback.ps1 | passed |
| 67 | Test-DqixCoverageBaseline.ps1 | passed |
| 68 | Test-DqixAssetCoverageContracts.ps1 | passed |
| 69 | Test-DqixBrowserShellModel.ps1 | passed |
| 70 | Test-DqixPlayerAnimationSampler.ps1 | passed |
| 71 | Test-DqixAssetCapabilityAdapter.ps1 | passed |
| 72 | Test-DqixAssetCapabilityShellBinding.ps1 | passed |
| 73 | Test-DqixAssetCoverageMatrix.ps1 | passed |
| 74 | Test-DqixGraphicsAdmission.ps1 | passed |
| 75 | Test-DqixAssetCoverageSchemas.ps1 | passed |
| 76 | Test-DqixCandidateContext.ps1 | passed |
| 77 | Test-DqixCandidatePerformanceContract.ps1 | passed |
| 78 | Test-DqixDecompReference.ps1 | passed |
| 79 | Test-DqixDecompUpstreamFormats.ps1 | passed |
| 80 | Test-DqixDependenciesDefaults.ps1 | passed |
| 81 | Test-DqixDiagnostics.ps1 | passed |
| 82 | Test-DqixEquipmentInventoryJson.ps1 | passed |
| 83 | Test-DqixEquipmentInventoryModel.ps1 | passed |
| 84 | Test-DqixExplicitMeshProvider.ps1 | passed |
| 85 | Test-DqixLanguageEvidence.ps1 | passed |
| 86 | Test-DqixLibraryPipeline.ps1 | passed |
| 87 | Test-DqixMonsterAnimationSweep.ps1 | passed |
| 88 | Test-DqixMonsterNamingPilot.ps1 | passed |
| 89 | Test-DqixMonsterRelationshipProvider.ps1 | passed |
| 90 | Test-DqixObg.ps1 | passed (skip report logged) |
| 91 | Test-DqixOverlayEvidence.ps1 | skipped |
| 92 | Test-DqixPlayerAnimationCapture.ps1 | passed |
| 93 | Test-DqixPlayerCompatibilityReport.ps1 | passed |
| 94 | Test-DqixPlayerModelContextResolver.ps1 | passed |
| 95 | Test-DqixPlayerPreviewComposition.ps1 | passed |
| 96 | Test-DqixPlayerPreviewIntegratedContract.ps1 | passed |
| 97 | Test-DqixPlayerPreviewRealSample.ps1 | skipped |
| 98 | Test-DqixPlayerPreviewRenderAdapter.ps1 | passed |
| 99 | Test-DqixPlayerPreviewRenderService.ps1 | passed |
| 100 | Test-DqixPlayerPreviewSamplesWorkspace.ps1 | passed |
| 101 | Test-DqixPlayerPreviewSession.ps1 | passed |
| 102 | Test-DqixPlayerPreviewUiContract.ps1 | passed |
| 103 | Test-DqixPlayerPreviewWorkspaceInventory.ps1 | skipped |
| 104 | Test-DqixPreparationCache.ps1 | passed |
| 105 | Test-DqixRelocationSimulation.ps1 | passed |
| 106 | Test-DqixRepairRestorePathLength.ps1 | passed |
| 107 | Test-DqixResearchStore.ps1 | passed |
| 108 | Test-DqixResearchWindow.ps1 | passed |
| 109 | Test-DqixResearchWorkflow.ps1 | passed |
| 110 | Test-DqixSkeletonAttachmentPromotion.ps1 | passed |
| 111 | Test-DqixRawNitroNames.ps1 | passed |
| 112 | Test-DqixTextureCoverage.ps1 | skipped |
| 113 | Test-DqixTextureEvidence.ps1 | skipped |
| 114 | Test-DqixTransactionPathBudget.ps1 | passed |
| 115 | Test-DqixVerifiedLeaf.ps1 | passed |
| 116 | Test-DqixWorkbenchIntegration.ps1 | passed |
| 117 | Test-DqixNarc.ps1 | passed |
| 118 | Test-DqixTextureExportIdentity.ps1 | passed |
| 119 | Test-DqixOwnerBundle.ps1 | passed |
| 120 | Test-DqixOwnerBundleCollection.ps1 | passed |
| 121 | Test-DqixRomInventoryReconciliation.ps1 | passed |
| 122 | Test-DqixArchiveMemberReconciliation.ps1 | passed |
| 123 | Test-DqixSoundInventoryEvidence.ps1 | passed |
| 124 | Test-DqixModelInventoryEvidence.ps1 | passed |
| 125 | Test-DqixAreaResourceInventory.ps1 | passed |
| 126 | Test-DqixGraphicsFidelityInventory.ps1 | passed |
| 127 | Test-DqixExtensionBreakdown.ps1 | passed |
| 128 | Test-DqixUnknownQueue.ps1 | passed |
| 129 | Test-DqixValidationProcess.ps1 | passed |
| 130 | Test-DqixFileOwnership.ps1 | passed |
| 131 | Test-DqixBuildIdentity.ps1 | passed |
| 132 | Test-DqixRowOwnership.ps1 | passed |
| 133 | Test-DqixPreviewExportGuards.ps1 | passed |
| 134 | Test-DqixPreviewExport.ps1 | passed |
| 135 | Test-DqixAnimatedExport.ps1 | passed |
| 136 | Test-DqixViewerStartup.ps1 | passed |
| 137 | Test-DqixProtectedInputs.ps1 | passed |
| 138 | Test-DqixPreviewTiming.ps1 | passed |
| 139 | Test-DqixModelGeometryPreview.ps1 | passed |
| 140 | Test-DqixValidationSnapshot.ps1 | passed |
| 141 | Test-DqixTextureRoundTrip.ps1 | passed |
| 142 | Test-DqixAreaScenes.ps1 | passed |
| 143 | Test-DqixResourcePackages.ps1 | passed |
| 144 | Test-DqixUniversalInventory.ps1 | passed |
| 145 | tests/audio/Test-DqixSoundEffectAudit.ps1 | passed |
| 146 | Test-DqixTestRegistry.ps1 | passed |
