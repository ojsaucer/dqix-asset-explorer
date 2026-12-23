# Package common-format export (Agent 2)

Date: 2026-12-23. Branch: `work/q2g-package-export`. Base: release branch head
`41b60bd405eb` (texture-member export `5327226` and sound export `41b60bd` merged).

## 1. First measure: package families in the ledger

Source: canonical ledger `docs/workbench/coverage-ledger.csv` (104,031 rows) joined to the
pinned canonical inventory
`C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
SHA-256 `8710C8D0EE172043070D80C004B3B2E258585BB5D1572E9B41C48A00B1A360EE`.
Package ledger rows: **8,193** (all non-gap, all 8,193 preview rows include 8,189 preview yes
and 4 preview no). The 4 preview-no rows are the 2 prefixed-GPC1 rows
(`fat:3239`, `fat:3240`; preview manifest reason `Expected a GPC1/GPC2 container.`) and the
2 empty GPC2 rows (`fat:6638`, `fat:7487`; reason
`A package with no members is not a package.`).

| Family (ledger format) | Layer | Rows | Members (inventory children) | Member count per row | Member formats and names |
| --- | --- | ---: | ---: | --- | --- |
| NARC | rom | 4,129 | 24,559 | 1..268 | NARC with BTAF/BTNF name table; named members: BMD0 models 6,249, BCA0 animation 5,646, BCFG 2,638, BMA0 2,106, BTA0 1,565, COL2 collision 1,178, DQIX text tables 1,115, BMDJ 755, BTX0 737, BMBL 667, BTP0 570, LZ10 members 504, BACT 314, unknown 265, BEFF 98, SPR 81, nested NARC 40, DAT 13, BMED 12, BPOS 5, SB2 1. Extensions include `.nsbmd`, `.nsbca`, `.bcfg`, `.nsbma`, `.nsbta`, `.col2`, `.bmdj`, `.nsbtx`, `.dat`, `.bmbl`, `.nsbtp`, `.bats`, `.bin`, `.bact`, `.svn-base`, `.beff`, `.spr`, `.chr`, `.bmed`, `.cmed`, `.bpos`, `.stb`. |
| NARC | member | 1,920 | 8,670 | 1..17 | Nested NARCs inside NARC/GPC2 members (depth 1 and 2). Named members: BCA0 4,804, BCFG 1,105, nested NARC 925, BMD0 651, BACT 615, BMA0 210, text tables 151, BTA0 117, BNSC 30, LI5 20, BNCG 15, BNCL 15, BEFF 8, BTP0 4. Extensions include `.nsbca`, `.bcfg`, `.nsbmd`, `.bact`, `.cchr`, `.cmot`, `.nsbma`, `.bin`, `.nsbta`, `.bnsc`, `.lia`, `.bncg`, `.bncl`, `.chr`, `.beff`, `.nsbtp`. 913 of these rows are stored as LZ10-wrapped NARC streams (measured in `containers-evidence-2026-12-17.md`); 12 carry full Windows build-path member names (`G:/XENLON/...`). |
| GPC2 | rom | 1,671 | 53,639 | 0..1,385 | Level-5 GPC2 package with compressed metadata tables, CRC-ordered member table and CP932 names; member data is decoded by the existing `DqixGpcVerifier` methods 0-4 or stored when the header flag marks it uncompressed. Member formats: DQIX text tables 47,329 (`.bin`), BMD0 1,913 (`.nsbmd`), nested NARC 951, BTX0 758 (`.nsbtx`), SB2 689 (`.stb`), NAT 583 (`.nat`), nested PAC 340, BMMP 283 (`.bmmp`), OBG 268 (`.obg`), unknown 251, NCGR 85, SPR 78, BCFG 28, BCA0 27, MES 25 (`.mes`), LI5 10, BNCL 6, BNCG 6, CountOffset 5, MBK 2, BNSC 1, MAP 1. Two rows have 0 members (`fat:6638`, `fat:7487`; 28-byte GPC2 headers). |
| PAC | rom | 126 | 622 | 2..53 | Level-5 named PAC records (80-byte header, CP932 name, padded payload). Members: BNSC 149, BNCG 96, BNCL 83, BACT 81, SPR 67, NCGR 31, NCLR 31, RECN 30, RNAN 21, BMD0 9, BCA0 7, BCFG 7, BMA0 6, BTA0 3, BEFF 1. Extensions include `.bnsc`, `.bncg`, `.bncl`, `.bact`, `.spr`, `.ncgr`, `.nclr`, `.ncer`, `.nanr`, `.nsbmd`, `.nsbca`, `.bcfg`, `.nsbma`, `.nsbta`, `.beff`. Six member names contain fullwidth CP932 characters. |
| PAC | member | 340 | 1,465 | 3..18 | Nested PAC members inside GPC2 packages. Members: BNSC 510, BNCG 290, BNCL 265, NCGR 105, NCLR 105, RECN 105, RNAN 85 (extensions `.bnsc`, `.bncg`, `.bncl`, `.ncgr`, `.nclr`, `.ncer`, `.nanr`). |
| CountOffset | member | 5 | 85 | 17 each | The five `tdata_*.pac` members of `tdata.gp2`; `u32` count = 17 and ascending `u32` offsets, unnamed members `0000.bin`..`0016.bin` (mixed treasure-map table sections, `unknown` in the inventory). |
| GPC1 | rom | 2 | 4 | 2 each | The two `.gp1` rows `ev99_liner.gp1`, `ev99_ship.gp1`; stored with a 4-byte LZ10 prefix in front of a GPC1 stream; member names `.chr` and each member is a nested NARC. |
| **Total** | | **8,193** | **89,044** | | |

Additional facts measured for the same rows:

- Package rows by layer: top-level ROM rows 5,928 (NARC 4,129 + GPC2 1,671 + PAC 126 + GPC1 2);
  nested member rows 2,265 (NARC 1,920 + PAC 340 + CountOffset 5).
- Duplicate occurrences: 573 package rows have `duplicate_of` non-empty (GPC2 509, NARC member 54,
  NARC rom 7, PAC member 3). Every occurrence is a ledger row and needs its own result.
- Total package source bytes in the inventory: 207,163,024 (NARC rom 88,494,728; NARC member
  32,583,999; GPC2 76,174,388; PAC rom 2,265,328; PAC member 7,600,192; CountOffset 37,030;
  GPC1 7,359).
- All 8,193 rows are `ParsingStatus=parsed`, `DetectionConfidence=confirmed` in the inventory.
  The real container probe recorded 8,191 rows open in the GUI/reader path and 2 valid empty
  GPC2 headers; 89,044 member occurrences match inventory child counts, sizes and hashes after
  the LZ10 member/wrapper accounting (`containers-evidence-2026-12-17.md`).

## 2. Converted format choice

| Family | Converted format | Why this is the honest format for the data |
| --- | --- | --- |
| NARC (rom and member) | ZIP archive of decoded member files plus `manifest.json` | NARC members are a heterogeneous mix of models, animations, textures, scripts, text tables and nested packages. Converting each member to its own editor format belongs to those member families. A stored ZIP is the standard container that Windows Explorer and 7-Zip open directly, keeps each member's bytes and names, and `manifest.json` records the source identity, member list and per-member hashes. Raw copy of the NARC stays in `raw_export`. |
| PAC (rom and member) | ZIP archive of member files plus `manifest.json` | Same reason: PAC members are animations, sprites, textures and battle actions with their own family formats and names. A ZIP with `manifest.json` opens in Explorer/7-Zip and preserves the named members; raw copy stays separate. |
| GPC2 | ZIP archive of decoded member files plus `manifest.json` | GPC2 stores members compressed (proprietary methods 0-4, decoded by the existing verified `DqixGpcVerifier`) or uncompressed. No popular archive editor can read GPC2 directly; after decoding with the existing reader, a standard ZIP of the native member bytes plus `manifest.json` opens in Explorer/7-Zip. The two zero-member headers have no member files to package and are recorded as named refusals with exact ROM evidence (offset, header bytes, format id GPC2). |
| GPC1 | ZIP archive of decoded member files plus `manifest.json` | Same as GPC2; the two prefixed-GPC1 rows decode through the existing reader and their two NARC member files are written into a ZIP with `manifest.json`. |
| CountOffset | ZIP archive of member files plus `manifest.json` | The 17 unnamed `.bin` member slices are written as `0000.bin`..`0016.bin` with a manifest; the existingsection readers are owned by other families. A ZIP opens in Explorer/7-Zip and preserves all sections; raw copy stays separate. |

Refusal rule: a package row with no member files to package (the 2 valid empty GPC2 rows) is
refused by name with the exact ROM evidence: inventory offset, stored header bytes and format
id `GPC2`. No compressed or encrypted member family was found that the existing readers cannot
decode; the real proof records wrapper and compression evidence per family. No guessed decoder
or member conversion is used.


## Completed

- Branch `work/q2g-package-export`, based on release branch head `41b60bd405eb`.
- Implemented `DqixPackageZip` (with `DqixPackageZipSource` and `DqixPackageZipResult`)
  in `src/DqixDesktop/Containers/DqixGpcVerifier.cs`. It writes a stored ZIP
  (compression method 0, UTF-8 entry names flag `0x0800`) of the decoded member files plus
  `manifest.json` for NARC, PAC, GPC2, GPC1, prefixed-GPC1 and CountOffset package rows.
  GPC2 methods 0-4 and LZ10 members use the existing verified readers; stored members are
  kept as stored. Entry names are made safe (`SafeStem`) and duplicate member names get a
  numeric suffix while the manifest keeps the original name. Raw package copy and raw
  member exports are unchanged.
- Zero-member GPC2 rows refuse by name with exact evidence: format id, inventory offset and
  16 header bytes. `DqixPackage.SourceHeaderHex` and `DqixContainerView.SourceHeaderHex` expose
  the header bytes to the UI and proof.
- Wired converted package export into the three member views without touching the model viewer,
  map binding rules or thumbnail path:
  - Package panel (`DqixTextureViewer.cs`): `ExportZipTo`, `LastZipResult`, `ExportPackageZip`
    button; falls back to `ReadAndWrite` for a selected-but-invalid or empty package; raw
    `ExportSelectedMemberTo` and package copy stay unchanged.
  - All Files page (`Shell/AllFilesPage.cs`): `ExportPackageZip` button, per-row
    `ExportPackageZip(row,path)`, `IsPackageRow`, `ReadPackageBytes`.
  - Archive member browser (`Shell/DqixAllFilesBrowser.cs`): `ExportArchiveZip` button and
    `ExportSelectedArchiveZip`.
- Added `scripts/Test-DqixPackageExport.ps1` (361 assertions) and registered it in
  `scripts/Test-DqixPublicReadiness.ps1` and `tests/registry.json`.
- Added real-ROM proof script `tests/coverage/Invoke-DqixPackageCommonFormatProof.ps1` and its
  manifest `docs/workbench/export-package-common-format-manifest-2026-12-23.tsv`.
- Updated `tests/coverage/Measure-DqixConvertedExport.ps1`, `ci/Build-DqixCoverageLedger.ps1`,
  `tests/coverage/Verify-DqixConvertedExportDefinition.ps1` and
  `tests/coverage/Verify-DqixCoverageLedger.ps1` for package ZIPS and named refusals.
- Updated ledger, summary JSON/Markdown and measurement CSV/Markdown for package rows only.
  Updated `docs/workbench/manifests/README.md` and the reviewed `DqixTextureViewer.cs` hash in
  `tests/workbench/helper-port-drift.json`.

## Verified

- Real-ROM package proof on the pinned inventory SHA-256
  `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, pinned ROM SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` and accepted workspace
  `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`:
  - Ledger package rows: **8,193**.
  - Proof rows: **8,191 pass, 2 refused, 0 failed** (elapsed 659,697 ms).
  - Every pass ZIP reopened with `System.IO.Compression.ZipFile` (8,191 pass): manifest schema,
    source identity, entry names, member byte count and member SHA-256 all checked, and every
    pass row has `zip_reader=pass`, `sevenzip_test=pass` and `child_hashes=pass`.
  - Every pass ZIP tested with `7z.exe t`: **8,191 pass**.
  - Inventory child checks: **8,191 pass** covering **89,044 members** (323,128,746 member bytes;
    365,097,941 ZIP bytes). LZ10-wrapped members: 913 package rows; plain stored rows: 7,278;
    every child size, SHA-256 and stored slice was checked, including LZ10 stored-slice hashes
    and decoded member hashes.
- Named refusals (exact ROM evidence):
  - `fat:6638` `data/data/scenario/D06G0.gp2`, format id `GPC2`, inventory offset `171801600`,
    header bytes `47 50 43 32 00 00 05 00 06 00 07 00 00 00 00 00`, reason
    `GPC2 package has 0 members and no member files to package`.
  - `fat:7487` `data/data/scenario/X04P0.gp2`, format id `GPC2`, inventory offset `198087680`,
    header bytes `47 50 43 32 00 00 05 00 06 00 07 00 00 00 00 00`, same named reason.
- Existing exports rerun after the change, no regression:
  - Texture-member real-ROM probe: 5,609 rows, 4,820 pass, 789 named refusals, 0 export failures,
    1,288 PNG files (including 120 sampled BCFG table PNGs) and 3,652 BCFG clip-list CSV files.
  - Sound common-format proof: PASS, BEFF 107 files (CSV/JSON/raw), SADL 3 pass / 1 refused,
    MIDI 1,965 files (1,964 sequences plus browser anchor), WAV 2,104 files, 4 raw anchors;
    independent Python verifier `ok=True`, `errors=0`.
- Checks run from the worktree root:
  - `Test-DqixPackageExport.ps1`: PASS (361 assertions).
  - `Test-DqixResourceAccess.ps1`: PASS (127 checks) after moving the container ZIP code to the
    `DqixPackageZip` partial in `DqixTextureViewer.cs` so `DqixGpcVerifier.cs` stays standalone.
  - `Test-DqixGp2Extractor.ps1`: PASS (5 assertions). Package proof subset after that move: 15 rows,
    13 pass, 2 refused, 0 failed.
  - `Test-DqixTextureMemberExport.ps1`: PASS (91 assertions).
  - `Test-DqixHelperDrift.ps1`: PASS (65 checks).
  - `Verify-DqixConvertedExportDefinition.ps1`: PASS (120,625 checks; package yes=8,191).
  - `Verify-DqixCoverageLedger.ps1`: PASS (elapsed 62,671 ms).
  - Release build (`%LOCALAPPDATA%\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj
    -c Release -r win-x64 --nologo`): exit 0, 0 errors, 13 warnings (pre-existing).
  - Full gate (`Test-DqixPublicReadiness.ps1`): **PASS**, exit 0, 147 suites (135 ran/passed,
    12 skipped, 0 failed, 14 skip reports), 272,444 ms total; see the per-suite record at the end
    of this doc.

## Remaining

- The two zero-member GPC2 rows stay refused with exact evidence; they have no member files to
  package.
- Other families keep their recorded counts; `map` and `font` remain `not_run` per row and the
  unrelated family gaps remain outside this package piece.
- The 12 readiness suites that log skipped (14 skip reports: `Test-DqixPreviewBackground.ps1`,
  `Test-DqixSymbolNativeAudit.ps1`, `Test-DqixOptionalFonts.ps1`, `Test-DqixFontSealedExport.ps1`,
  `Test-DqixMapGeometryContract.ps1`, `Test-DqixGpcVerifier.ps1`, `Test-DqixObg.ps1`,
  `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`,
  `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1`,
  `Test-DqixTextureEvidence.ps1`) depend on real prepared assets or the real ROM outside the
  ROM-free gate. A skip is not a pass.
- No exe build was made. UI controls were exercised headlessly; the package ZIP button and
  dialogs were not visually inspected in an interactive window.

## Measurements

| Package family (layer) | Rows | ZIP pass | Refused | Notes |
| --- | ---: | ---: | ---: | --- |
| NARC (rom) | 4,129 | 4,129 | 0 | Stored ZIP plus manifest; raw copy separate |
| NARC (member) | 1,920 | 1,920 | 0 | Includes nested and LZ10-wrapped NARCs |
| GPC2 (rom) | 1,671 | 1,669 | 2 | Zero-member rows `fat:6638`, `fat:7487` refused |
| PAC (rom) | 126 | 126 | 0 | Stored ZIP plus manifest |
| PAC (member) | 340 | 340 | 0 | GPC2 nested PACs |
| CountOffset (member) | 5 | 5 | 0 | `0000.bin`..`0016.bin` plus manifest |
| GPC1 (rom) | 2 | 2 | 0 | Prefixed GPC1 rows |
| **Total** | **8,193** | **8,191** | **2** | **89,044 member files** |

Ledger `converted_export_common_format` totals after this piece: yes **83,534**, no **12,342**,
not_run **692**, not_applicable **7,463**, sum **104,031** (up from yes 75,343 / no 20,533;
other families unchanged). Package: yes 8,191, no 2, not_run 0, not_applicable 0;
`PreviewPassingWithoutConvertedExport=0`.

## Defects

- Found and fixed during real-ROM proof (verification script defects, not export defects):
  - Inventory `??` placeholders in non-ASCII child names (for example `ms04_??anatos.bcfg`) were
    allowed with a wildcard match when checking member names against `System.IO.Compression` output.
  - Inventory direct children of NARCs record stored compressed size/SHA-256 for LZ10-wrapped
    members (for example BMBL/BMDJ/BTX0/NARC children with `LZ10 wrapper` or decoded NARC size);
    the proof now verifies both the stored raw slice and the decoded member hash and decoded size.
  - Fixed `Verify-DqixCoverageLedger.ps1` static call syntax to `[Array]::IndexOf`.
- No open export defect found: final proof has 0 failed rows, all 8,191 ZIPs pass independent
  readers, and texture/sound reruns show 0 regressions. The two refusals are named limitations.

## Integration

- New suite `scripts/Test-DqixPackageExport.ps1` is registered in the readiness gate (147 suites)
  and `tests/registry.json`.
- `tests/workbench/helper-port-drift.json` records the reviewed `DqixTextureViewer.cs` hash.
- Existing raw export paths and the model viewer, map binding rules and thumbnail path are
  untouched. Package rows only changed in the coverage ledger, summary and measurement files.
- Branch `work/q2g-package-export` is based on release branch head `41b60bd405eb`.

## Next action

- Master reviews and merges `work/q2g-package-export`. The accepted package evidence is the manifest
  `docs/workbench/export-package-common-format-manifest-2026-12-23.tsv` and proof script
  `tests/coverage/Invoke-DqixPackageCommonFormatProof.ps1`.

## Blockers

- None for the package common-format export gap. The two zero-member GPC2 rows and the skipped
  readiness suites noted under Remaining are the only limits.

### Full gate per-suite record

| # | Suite | Status | Exit | Skip reports |
| ---: | --- | --- | ---: | ---: |
| 1 | Test-DqixKeyboardEditing.ps1 | passed | 0 | 0 |
| 2 | Test-DqixResearchGuidance.ps1 | passed | 0 | 0 |
| 3 | Test-DqixPreparationCleanup.ps1 | passed | 0 | 0 |
| 4 | Test-DqixRomCheckpoint.ps1 | passed | 0 | 0 |
| 5 | Test-DqixSymbols.ps1 | passed | 0 | 0 |
| 6 | Test-DqixExportThroughput.ps1 | passed | 0 | 0 |
| 7 | Test-DqixBundleReadiness.ps1 | passed | 0 | 0 |
| 8 | Test-DqixViewerCheckpoint.ps1 | passed | 0 | 0 |
| 9 | Test-DqixNavigationDpi.ps1 | passed | 0 | 0 |
| 10 | Test-DqixAllFilesBrowser.ps1 | passed | 0 | 0 |
| 11 | Test-DqixModelViewportResize.ps1 | passed | 0 | 0 |
| 12 | Test-DqixMapAreaAutoSelect.ps1 | passed | 0 | 0 |
| 13 | Test-DqixModelAutoLoad.ps1 | passed | 0 | 0 |
| 14 | Test-DqixReleaseSafety.ps1 | passed | 0 | 0 |
| 15 | Test-DqixEndToEndWorkflow.ps1 | passed | 0 | 0 |
| 16 | Test-DqixModelThumbnails.ps1 | passed | 0 | 0 |
| 17 | Test-DqixPreviewBackground.ps1 | skipped | 0 | 1 |
| 18 | Test-DqixViewerResearchSelection.ps1 | passed | 0 | 0 |
| 19 | Test-DqixTextureLibrary.ps1 | passed | 0 | 0 |
| 20 | Test-DqixPackagedStartup.ps1 | passed | 0 | 0 |
| 21 | Test-DqixTextureMemberExport.ps1 | passed | 0 | 0 |
| 22 | Test-DqixAllFilesPage.ps1 | passed | 0 | 0 |
| 23 | Test-DqixDurableJson.ps1 | passed | 0 | 0 |
| 24 | Test-DqixSecondPersonReviewPacket.ps1 | passed | 0 | 0 |
| 25 | Test-DqixResourceAccess.ps1 | passed | 0 | 0 |
| 26 | Test-DqixProjectReconnect.ps1 | passed | 0 | 0 |
| 27 | Test-DqixFontMasks.ps1 | passed | 0 | 0 |
| 28 | Test-DqixDarkMode.ps1 | passed | 0 | 0 |
| 29 | Test-DqixRomSymbols.ps1 | passed | 0 | 0 |
| 30 | Test-DqixSchemaMigration.ps1 | passed | 0 | 0 |
| 31 | Test-DqixSymbolNativeAudit.ps1 | skipped | 0 | 1 |
| 32 | Test-DqixExternalDriveSimulation.ps1 | passed | 0 | 0 |
| 33 | Test-DqixLockConcurrency.ps1 | passed | 0 | 0 |
| 34 | Test-DqixExportDestination.ps1 | passed | 0 | 0 |
| 35 | Test-DqixOptionalFonts.ps1 | skipped | 0 | 1 |
| 36 | Test-DqixSpriteIdentity.ps1 | passed | 0 | 0 |
| 37 | Test-DqixViewerShellBinding.ps1 | passed | 0 | 0 |
| 38 | Test-DqixModelValidation.ps1 | passed | 0 | 0 |
| 39 | Test-DqixExternalPathBundle.ps1 | passed | 0 | 0 |
| 40 | Test-DqixTextureGapAnalysis.ps1 | passed | 0 | 0 |
| 41 | Test-DqixResearchReviewCorrections.ps1 | passed | 0 | 0 |
| 42 | Test-DqixHelperDrift.ps1 | passed | 0 | 0 |
| 43 | Test-DqixGameplayData.ps1 | passed | 0 | 0 |
| 44 | Test-DqixFontSealedExport.ps1 | skipped | 0 | 1 |
| 45 | Test-DqixSdatSampleDecode.ps1 | passed | 0 | 0 |
| 46 | Test-DqixSseqRender.ps1 | passed | 0 | 0 |
| 47 | Test-DqixMapGeometryContract.ps1 | skipped | 0 | 2 |
| 48 | Test-DqixNsbcaClipExport.ps1 | passed | 0 | 0 |
| 49 | Test-DqixPackageMemberExtract.ps1 | passed | 0 | 0 |
| 50 | Test-DqixPackageExport.ps1 | passed | 0 | 0 |
| 51 | Test-DqixWorkers.ps1 | passed | 0 | 0 |
| 52 | Test-DqixGltfExternalTexture.ps1 | passed | 0 | 0 |
| 53 | Test-DqixLzDecompressor.ps1 | passed | 0 | 0 |
| 54 | Test-DqixManagedImport.ps1 | passed | 0 | 0 |
| 55 | Test-DqixPreparationContracts.ps1 | passed | 0 | 0 |
| 56 | Test-DqixReproducibility.ps1 | passed | 0 | 0 |
| 57 | Test-DqixPreparationIncremental.ps1 | passed | 0 | 0 |
| 58 | Test-DqixResourceIncremental.ps1 | passed | 0 | 0 |
| 59 | Test-DqixStageWiringLibrary.ps1 | passed | 0 | 0 |
| 60 | Test-DqixStageWiringTextures.ps1 | passed | 0 | 0 |
| 61 | Test-DqixStageWiringTwoD.ps1 | passed | 0 | 0 |
| 62 | Test-DqixStageWiringCandidates.ps1 | passed | 0 | 0 |
| 63 | Test-DqixPreparationRecovery.ps1 | passed | 0 | 0 |
| 64 | Test-DqixGp2Extractor.ps1 | passed | 0 | 0 |
| 65 | Test-DqixGpcVerifier.ps1 | skipped | 0 | 1 |
| 66 | Test-DqixAudioBrowser.ps1 | passed | 0 | 0 |
| 67 | Test-DqixAudioWavPlayback.ps1 | passed | 0 | 0 |
| 68 | Test-DqixCoverageBaseline.ps1 | passed | 0 | 0 |
| 69 | Test-DqixAssetCoverageContracts.ps1 | passed | 0 | 0 |
| 70 | Test-DqixBrowserShellModel.ps1 | passed | 0 | 0 |
| 71 | Test-DqixPlayerAnimationSampler.ps1 | passed | 0 | 0 |
| 72 | Test-DqixAssetCapabilityAdapter.ps1 | passed | 0 | 0 |
| 73 | Test-DqixAssetCapabilityShellBinding.ps1 | passed | 0 | 0 |
| 74 | Test-DqixAssetCoverageMatrix.ps1 | passed | 0 | 0 |
| 75 | Test-DqixGraphicsAdmission.ps1 | passed | 0 | 0 |
| 76 | Test-DqixAssetCoverageSchemas.ps1 | passed | 0 | 0 |
| 77 | Test-DqixCandidateContext.ps1 | passed | 0 | 0 |
| 78 | Test-DqixCandidatePerformanceContract.ps1 | passed | 0 | 0 |
| 79 | Test-DqixDecompReference.ps1 | passed | 0 | 0 |
| 80 | Test-DqixDecompUpstreamFormats.ps1 | passed | 0 | 0 |
| 81 | Test-DqixDependenciesDefaults.ps1 | passed | 0 | 0 |
| 82 | Test-DqixDiagnostics.ps1 | passed | 0 | 0 |
| 83 | Test-DqixEquipmentInventoryJson.ps1 | passed | 0 | 0 |
| 84 | Test-DqixEquipmentInventoryModel.ps1 | passed | 0 | 0 |
| 85 | Test-DqixExplicitMeshProvider.ps1 | passed | 0 | 0 |
| 86 | Test-DqixLanguageEvidence.ps1 | passed | 0 | 0 |
| 87 | Test-DqixLibraryPipeline.ps1 | passed | 0 | 0 |
| 88 | Test-DqixMonsterAnimationSweep.ps1 | passed | 0 | 0 |
| 89 | Test-DqixMonsterNamingPilot.ps1 | passed | 0 | 0 |
| 90 | Test-DqixMonsterRelationshipProvider.ps1 | passed | 0 | 0 |
| 91 | Test-DqixObg.ps1 | skipped | 0 | 1 |
| 92 | Test-DqixOverlayEvidence.ps1 | skipped | 0 | 1 |
| 93 | Test-DqixPlayerAnimationCapture.ps1 | passed | 0 | 0 |
| 94 | Test-DqixPlayerCompatibilityReport.ps1 | passed | 0 | 0 |
| 95 | Test-DqixPlayerModelContextResolver.ps1 | passed | 0 | 0 |
| 96 | Test-DqixPlayerPreviewComposition.ps1 | passed | 0 | 0 |
| 97 | Test-DqixPlayerPreviewIntegratedContract.ps1 | passed | 0 | 0 |
| 98 | Test-DqixPlayerPreviewRealSample.ps1 | skipped | 0 | 1 |
| 99 | Test-DqixPlayerPreviewRenderAdapter.ps1 | passed | 0 | 0 |
| 100 | Test-DqixPlayerPreviewRenderService.ps1 | passed | 0 | 0 |
| 101 | Test-DqixPlayerPreviewSamplesWorkspace.ps1 | passed | 0 | 0 |
| 102 | Test-DqixPlayerPreviewSession.ps1 | passed | 0 | 0 |
| 103 | Test-DqixPlayerPreviewUiContract.ps1 | passed | 0 | 0 |
| 104 | Test-DqixPlayerPreviewWorkspaceInventory.ps1 | skipped | 0 | 1 |
| 105 | Test-DqixPreparationCache.ps1 | passed | 0 | 0 |
| 106 | Test-DqixRelocationSimulation.ps1 | passed | 0 | 0 |
| 107 | Test-DqixRepairRestorePathLength.ps1 | passed | 0 | 0 |
| 108 | Test-DqixResearchStore.ps1 | passed | 0 | 0 |
| 109 | Test-DqixResearchWindow.ps1 | passed | 0 | 0 |
| 110 | Test-DqixResearchWorkflow.ps1 | passed | 0 | 0 |
| 111 | Test-DqixSkeletonAttachmentPromotion.ps1 | passed | 0 | 0 |
| 112 | Test-DqixRawNitroNames.ps1 | passed | 0 | 0 |
| 113 | Test-DqixTextureCoverage.ps1 | skipped | 0 | 2 |
| 114 | Test-DqixTextureEvidence.ps1 | skipped | 0 | 1 |
| 115 | Test-DqixTransactionPathBudget.ps1 | passed | 0 | 0 |
| 116 | Test-DqixVerifiedLeaf.ps1 | passed | 0 | 0 |
| 117 | Test-DqixWorkbenchIntegration.ps1 | passed | 0 | 0 |
| 118 | Test-DqixNarc.ps1 | passed | 0 | 0 |
| 119 | Test-DqixTextureExportIdentity.ps1 | passed | 0 | 0 |
| 120 | Test-DqixOwnerBundle.ps1 | passed | 0 | 0 |
| 121 | Test-DqixOwnerBundleCollection.ps1 | passed | 0 | 0 |
| 122 | Test-DqixRomInventoryReconciliation.ps1 | passed | 0 | 0 |
| 123 | Test-DqixArchiveMemberReconciliation.ps1 | passed | 0 | 0 |
| 124 | Test-DqixSoundInventoryEvidence.ps1 | passed | 0 | 0 |
| 125 | Test-DqixModelInventoryEvidence.ps1 | passed | 0 | 0 |
| 126 | Test-DqixAreaResourceInventory.ps1 | passed | 0 | 0 |
| 127 | Test-DqixGraphicsFidelityInventory.ps1 | passed | 0 | 0 |
| 128 | Test-DqixExtensionBreakdown.ps1 | passed | 0 | 0 |
| 129 | Test-DqixUnknownQueue.ps1 | passed | 0 | 0 |
| 130 | Test-DqixValidationProcess.ps1 | passed | 0 | 0 |
| 131 | Test-DqixFileOwnership.ps1 | passed | 0 | 0 |
| 132 | Test-DqixBuildIdentity.ps1 | passed | 0 | 0 |
| 133 | Test-DqixRowOwnership.ps1 | passed | 0 | 0 |
| 134 | Test-DqixPreviewExportGuards.ps1 | passed | 0 | 0 |
| 135 | Test-DqixPreviewExport.ps1 | passed | 0 | 0 |
| 136 | Test-DqixAnimatedExport.ps1 | passed | 0 | 0 |
| 137 | Test-DqixViewerStartup.ps1 | passed | 0 | 0 |
| 138 | Test-DqixProtectedInputs.ps1 | passed | 0 | 0 |
| 139 | Test-DqixPreviewTiming.ps1 | passed | 0 | 0 |
| 140 | Test-DqixModelGeometryPreview.ps1 | passed | 0 | 0 |
| 141 | Test-DqixValidationSnapshot.ps1 | passed | 0 | 0 |
| 142 | Test-DqixTextureRoundTrip.ps1 | passed | 0 | 0 |
| 143 | Test-DqixAreaScenes.ps1 | passed | 0 | 0 |
| 144 | Test-DqixResourcePackages.ps1 | passed | 0 | 0 |
| 145 | Test-DqixUniversalInventory.ps1 | passed | 0 | 0 |
| 146 | tests/audio/Test-DqixSoundEffectAudit.ps1 | passed | 0 | 0 |
| 147 | Test-DqixTestRegistry.ps1 | passed | 0 | 0 |

- Suites recorded: **147** (expected 147); passed/ran: **135**, skipped: **12**, other: **0**.
- Skipped suites (not passes): `Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`, `Test-DqixOptionalFonts.ps1`, `Test-DqixFontSealedExport.ps1`, `Test-DqixMapGeometryContract.ps1`, `Test-DqixGpcVerifier.ps1`, `Test-DqixObg.ps1`, `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`.
- Passing suites with skip reports: none.
- Failed/crashed/timeout suites: none.
- Gate log header/exit: GATE-START|JAY|2026-12-23T12:17:18.5241156-07:00|147 | GATE-BUILD|start|sdk=10.0.405|dotnet=C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe | GATE-BUILD|done|net10.0-windows|ms=8298 | GATE-BUILD|done|win-x64|ms=4173 | GATE-BUILD|file|src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll|sha256=e9367eae5b41|bytes=6913024 | GATE-BUILD|file|src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe|sha256=d69604fa4919|bytes=162816 | GATE-BUILD|file|src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll|sha256=f8348e190591|bytes=6912000 | GATE-BUILD|file|src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.exe|sha256=d69604fa4919|bytes=162816 | PASS: all 147 ROM-free readiness suites completed with 14 skip report(s); 12 suite(s) logged skipped. A skipped suite is not a pass. Local-ROM clean-room validation remains a separate mandatory binary release gate. | GATE-END|2026-12-23T12:21:50.8779230-07:00|272444|JAY

