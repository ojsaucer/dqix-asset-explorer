# Preparation Pipeline and Cache Audit — 2026-12-18

## Scope and method

This audit is read-only for product code. It changes no preparation code and builds no executable. It does not touch `v0.8`.

- Canonical base: `gitlab-dqix/release/v1.0-integration` at `2fda87e3fd6de895650cb346d5c6b6cee5cf3426`.
- Audit branch: `work/agent1-prep-cache-audit`.
- Prepared workspace evidence, read only: `C:/Users/johnn/Desktop/dqix modding/DQIX_DATA/a5bbe96f69256d97`.
- Evidence: source inspection, a read-only PowerShell identity calculation, and the existing receipts, pointer and identity records in the prepared workspace.
- No ROM preparation, clean-room run, release build or `-Force` run was started.

The audit covers both preparation implementations because they currently disagree:

1. The PowerShell pipeline: `Prepare-DqixWorkspace.ps1` calls `Invoke-DqixRomPreparation.ps1`, which uses the registry in `DqixPreparationStages.ps1`.
2. The C# desktop pipeline: `Program.cs -Prepare` calls `PrepareService.Run`, which uses `StageTable.All()` and `PreparationIdentityCalculator.Compute`.
3. `DqixPreparationCache.cs` and `DqixPreparationCache.ps1`: a standalone receipt model. It is not used by either production pipeline.

## Executive summary: top rebuild triggers

These are the changes that currently cause a database rebuild, in impact order.

1. **The PowerShell build folder is named from the union of every stage dependency.**
   `Invoke-DqixRomPreparation.ps1:33` sets `$build = 'b-' + $fingerprint.Substring(0,12)`. `$fingerprint` is `DataFingerprint`, computed from the union of all stage dependencies at `DqixPreparationStages.ps1:291`. Any change to any stage dependency therefore creates a new build folder. All old stage outputs are stranded. Cross-build donor reuse is the only recovery path.
   `-Force` makes this worse: it adds a random suffix at `Invoke-DqixRomPreparation.ps1:34`, so even an unchanged identity creates a new build folder.

2. **The path-leak guard blocks reuse of the expensive stages.**
   `Test-StageReusePathLeak` at `Invoke-DqixRomPreparation.ps1:85-94` rejects a donor stage when any text output contains the donor build's absolute path. Several expensive stages write absolute workspace paths:
   - `textures`: `TextureStage.cs:77-78` and `TextureStage.cs:351-371` write absolute `InputRoot` and `OutputRoot` in `summary.json`.
   - `2d`: `TwoDStage.cs:66`, `TwoDStage.cs:221` and `TwoDStage.cs:688-774` write absolute `OutputDirectory` in `summary.json`; the manifest paths are also absolute.
   - `candidates`: `CandidateStage.cs:505-510` writes absolute `ImagePath`; `CandidateStage.cs:710` writes it to `candidates.csv`.
   - `context`: `ContextStage.cs:167` and `ContextStage.cs:286-316` write absolute `SourceImagesDirectory`; candidate rows keep absolute paths.
   - `checkpoint`: `CheckpointStage.cs:161-162` writes absolute `ManifestDirectory` and `DataWorkspace`.
   - `metadata` and `library` preserve candidate path columns, so they can also carry absolute paths.
   The prepared workspace proves this. `b-50987fd22d0f` and `b-50987fd22d0f-35e64eab` have the same data fingerprint and the same stage keys, yet `b-50987fd22d0f-35e64eab` re-executed `textures` (714.3 s) and `2d` (325.5 s). It reused only `extraction`, `fonts`, `symbols` and `maps`, whose outputs do not contain the donor build path.

3. **The current source identity differs from the prepared workspace on every stage key.**
   The prepared pointer records data fingerprint `50987fd22d0f35d57ecb870f88c964267fcd3dc1a30d1517e42f5e30644a9abf` and build `b-50987fd22d0f-35e64eab` with 11 stages. The current PowerShell identity is data fingerprint `5b35456f0d5fa75e9919a4a43e34703b1bee6eab7fc034c13ce403c608f92be1` and build `b-5b35456f0d5f` with 13 stages. All 13 current stage keys differ from the 11 prepared keys. The next PowerShell run therefore executes every stage and cannot reuse any donor from the prepared workspace. This is the immediate rebuild trigger today.

4. **A stage-key change inside an existing build is a hard error that requires `-Force`.**
   `Stage` at `Invoke-DqixRomPreparation.ps1:205` throws when a receipt in the active build has a different stage key. The message tells the user to use `-Force`. `-Force` creates a new build folder at `Invoke-DqixRomPreparation.ps1:34`, and the path-leak guard then blocks reuse of the expensive stages. Adding `recovery` to the metadata upstream list at `DqixPreparationStages.ps1:136-141` changes the `metadata`, `library` and `checkpoint` keys. If the data fingerprint does not change, this path is hit.

5. **C# stage bodies are too broad.**
   `StageTable.cs:37` declares `PrepareService.cs` as the body of `extraction`. `PrepareService.cs` is the generic runner, not the extraction body. Any change to the runner invalidates `extraction` and every downstream stage. `StageTable.cs:39-44` declares `ResourceStages.cs` as the body of both `fonts` and `symbols`, so a change to one resource stage invalidates both. `StageManifest.cs:116-132` includes all bodies in the shipped manifest. The C# build folder is ROM-only (`PreparationIdentity.cs:204-206`), so C# redoes affected stages in place, but these broad bodies still amplify the work.

6. **PowerShell hashes every release file and rehashes all of them at the end.**
   `Get-DqixPreparationHashes` at `DqixPreparationStages.ps1:217-222` hashes every file in `dqix-release-files.json` plus the pinned tool, including viewer, research, launcher and documentation files. `Invoke-DqixRomPreparation.ps1:387-388` calls `Get-DqixPreparationIdentity -Fresh`, which hashes all of them again. `ApplicationFingerprint` at `DqixPreparationStages.ps1:292-298` also includes every release file, not only application-only files. This is a cost on every run, not a regeneration trigger, because the application fingerprint is recorded and not compared.

7. **The two pipelines disagree on stages, keys and build folders.**
   PowerShell has 13 stages: it includes `recovery` and `inventory`. C# has 12 stages: it has no `recovery` and includes `inventory`. PowerShell declares `inventory` in the registry at `DqixPreparationStages.ps1:154-160` but never calls `Stage 'inventory'` in `Invoke-DqixRomPreparation.ps1:261-363`. C# runs `inventory` at `PrepareService.cs:323-338` and requires every stage to finish at `PrepareService.cs:395-400`. C# metadata has no `recovery` upstream at `StageTable.cs:56`, and `MetadataStage.cs` does not read `TEXTURE_WRAPPED`; PowerShell metadata does read `TEXTURE_WRAPPED/resources.csv` at `Invoke-DqixRomPreparation.ps1:351`. Switching entry points or upgrading a shipped manifest therefore causes rebuilds or failures.

## Identity model

### PowerShell

- Data fingerprint: `SHA256("dqix-data-fingerprint-2\n" + ROM SHA256 + "\n" + sorted union of all stage dependency lines)`. See `DqixPreparationStages.ps1:284-291`.
- Build folder: `b-` plus the first 12 hex characters of the data fingerprint. See `Invoke-DqixRomPreparation.ps1:33`. `-Force` appends a random 8-hex suffix at line 34.
- Stage key: `SHA256("dqix-stage-key-1\n" + stage + "\n" + ROM SHA256 + "\n" + sorted stage dependency lines + "\n" + sorted upstream stage keys)`. See `DqixPreparationStages.ps1:299-324`.
- Application fingerprint: `SHA256(sorted release-allowlisted files + legacy application names + tool)`. See `DqixPreparationStages.ps1:292-298`. It is recorded in receipts and the pointer, but it is not compared for reuse.
- Stage receipt: `stage-<name>.json` records `StageKey`, `UpstreamKeys`, `Dependencies`, `Fingerprint`, `ApplicationFingerprint`, `Mode`, `ReusedFrom`, timings and every output file with SHA256. See `Invoke-DqixRomPreparation.ps1:180-195`.
- Same-build reuse: if the receipt exists, `Stage` verifies every listed output file and returns. A different stage key in the same build is a hard error. See `Invoke-DqixRomPreparation.ps1:201-210`.
- Cross-build reuse: `Find-StageDonor` scans other `b-*` folders in the same ROM scope for a receipt with the same stage, ROM, directory and stage key. See `Invoke-DqixRomPreparation.ps1:60-84`. After copying, it verifies every file and runs the path-leak guard. See `Invoke-DqixRomPreparation.ps1:213-227`.

### C#

- Data fingerprint: same prefix and formula as PowerShell, over stage `Files`, stage `Bodies` and legacy names. See `PreparationIdentity.cs:128-180`.
- Build folder: `b-` plus `SHA256("dqix-build-1\n" + ROM SHA256)` first 12 hex characters. See `PreparationIdentity.cs:204-206`. It does not depend on stage code or data fingerprint.
- Stage key: same formula as PowerShell, but the dependency list includes the C# stage body files. See `PreparationIdentity.cs:193` and `PreparationIdentity.cs:325-364`.
- Application fingerprint: all allowlisted files plus legacy names plus tool. See `PreparationIdentity.cs:182-191`. It is recorded, not used for reuse.
- Stage receipt: `StageReceipt` records `PreparationVersion`, `Fingerprint`, `ApplicationFingerprint`, `StageKey`, `UpstreamKeys`, `Dependencies` and output files. See `StageReceipt.cs:168-203`. `PreparationVersion` is recorded at `StageReceipt.cs:173` but is not compared for reuse.
- Same-build reuse: `PrepareService.RunStage` checks the stage key and verifies every output file. A changed key redoes the stage in the same build folder. See `PrepareService.cs:224-254`.
- Cross-build reuse: none. `PrepareService` does not scan donor builds.

### Standalone `DqixPreparationCache`

`DqixPreparationCache.cs` is a separate receipt model. It is not called by `Invoke-DqixRomPreparation.ps1` or `PrepareService.cs`. `DqixPreparationCache.ps1` only loads the type and exposes `New-DqixPreparationCache` and `Test-DqixPreparationReceipt` (`DqixPreparationCache.ps1:5-25`). The only callers are synthetic tests and the workbench integration test.

Its key includes `Stage`, `SourceHash`, `Context`, `DependencyVersion` and `ToolVersion` (`DqixPreparationCache.cs:69-80`). However:

- `IsValidReceipt` does not accept or compare a current `Context` (`DqixPreparationCache.cs:56-67`). It recomputes the key from the receipt's own fields, so a changed context is not detected.
- `IsCorrupt` only checks that the file exists, is non-empty and is readable; it computes a hash but compares it with nothing (`DqixPreparationCache.cs:82-98`).
- `ReadReceipt` only checks for the substrings `"Stage"` and `"CacheKey"` before parsing (`DqixPreparationCache.cs:137-151`).
- `SimpleJson` omits `CreatedAt` (`DqixPreparationCache.cs:153-165`), and `ParseReceipt` uses a small quoted-field extractor (`DqixPreparationCache.cs:167-193`).
- `IsValidReceipt` does not verify `ResultHash`; `VerifyOutput` is a separate method (`DqixPreparationCache.cs:210-227`).

## Stage dependency map

The stage key formula is the same in both pipelines: ROM SHA256, the stage's declared dependency hashes, and the upstream stage keys. A stage key changes when the ROM changes, when any declared dependency changes, or when any upstream stage key changes. In PowerShell, legacy PowerShell scripts are recorded with the fixed value `legacy-script-not-shipped` and are never hashed (`DqixPreparationStages.ps1:26-54`, `DqixPreparationStages.ps1:276-278`). In C#, stage body files are hashed and included in the stage key (`PreparationIdentity.cs:128-164`).

### PowerShell stages

| Stage | Output directory | Upstream | Declared dependencies | Actual inputs, outputs and notes |
|---|---|---|---|---|
| `extraction` | `UNPACKED` | none | `DqixRomImport.cs`; legacy `DqixPreparationStages.ps1`, `Extract-DqixRom.ps1` | Input: ROM. Output: 7,521 files. Key changes with ROM or `DqixRomImport.cs`. Legacy script edits do not change the key. |
| `fonts` | `FONT_MASK_LIBRARY` | `extraction` | `DqixFontMaskExtractor.cs`, `DqixFonts.cs`; legacy `DqixPreparationStages.ps1`, `Export-DqixFontMasks.ps1`, `DqixFileSafety.ps1`, `Initialize-DqixSymbolsHelpers.ps1` | Input: `UNPACKED`. Output: 540 files. |
| `symbols` | `SYMBOL_LIBRARY_ROM` | `extraction` | `DqixRomSymbolExtractor.cs`, `DqixSymbols.cs`, `DqixGraphics.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixNarc.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs`, `DqixArchiveExtraction.cs`; legacy `DqixPreparationStages.ps1`, `Export-DqixRomSymbols.ps1`, `Initialize-DqixSymbolsHelpers.ps1` | Input: `UNPACKED`. Output: 120 files. |
| `textures` | `TEXTURE_EXPORT` | `extraction` | `DqixRomImport.cs`, `DqixArchiveExtraction.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixNarc.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs`; legacy `DqixPreparationStages.ps1`, `Export-DqixTextures.ps1`, `Verify-DqixDependencies.ps1`, `Extract-DqixRom.ps1` | Input: `UNPACKED/data`. Output: 77,036 files. `summary.json` contains absolute `InputRoot` and `OutputRoot`. |
| `2d` | `TEXTURE_2D` | `textures` | `DqixGraphics.cs`; legacy `DqixPreparationStages.ps1`, `Export-Dqix2D.ps1` | Input: `TEXTURE_EXPORT/files.csv`. Output: 13,337 files. `summary.json` contains absolute `OutputDirectory`; manifest paths are absolute. |
| `maps` | `TEXTURE_MAPS` | `2d` | No declared files; legacy `DqixPreparationStages.ps1`, `Export-DqixMapSources.ps1`, `DqixWorkspace.ps1`, `DqixFileSafety.ps1` | Input: `TEXTURE_2D/files.csv`. Output: 2 files. Uses `DqixPreparationFiles` and `DqixObg` (`DqixGraphics.cs`) but declares neither. `summary.json` uses relative/root labels, not absolute paths. |
| `recovery` | `TEXTURE_WRAPPED` | `extraction` (declared) | `DqixAssetContainers.cs`, `DqixGraphics.cs`, `DqixNarc.cs`; no legacy source | Actual input: `TEXTURE_EXPORT/files.csv` at `Invoke-DqixRomPreparation.ps1:315-320`. It therefore depends on `textures`, but `textures` is not in its upstream list (`DqixPreparationStages.ps1:120-124`). Output: `resources.csv`, `review.csv`, `summary.json`, decoded files. `resources.csv` records absolute `Decoded` and `Path` values. A `textures` change does not change the `recovery` key. |
| `candidates` | `TEXTURE_CANDIDATES` | `2d` | `DqixGraphics.cs`, `DqixTextureEvidence.cs`, `dqix-sprite-layout-evidence.json`; legacy `DqixPreparationStages.ps1`, `Get-DqixTextureCandidates.ps1`, `DqixGraphicsAdmission.ps1` | Inputs: `TEXTURE_2D`, `TEXTURE_EXPORT/files.csv`, optional `TEXTURE_EFFECTS/files.csv`, and the pinned `apicula.exe` (`CandidateNitro.cs:299-304`). The tool is not a declared dependency. Output: 23,467 files. `candidates.csv` contains absolute `ImagePath` and `SourcePath`. |
| `context` | `TEXTURE_CONTEXT` | `candidates` | `dqix-context-rules.json`, `dqix-language-evidence.json`; legacy `DqixPreparationStages.ps1`, `Set-DqixCandidateContext.ps1` | Inputs: `TEXTURE_CANDIDATES/candidates.csv`, `review.csv`, `TEXTURE_2D/files.csv`. Uses `CandidateStage.ReadCsv` and `DqixPreparationFiles` but declares neither. Output: 3 files. `summary.json` contains absolute `SourceImagesDirectory`; candidate rows keep absolute paths. |
| `metadata` | `TEXTURE_METADATA` | `textures`, `2d`, `context`, `recovery` | `DqixAssetContainers.cs`, `DqixGraphics.cs`, `DqixTextureEvidence.cs`, `DqixRawMaterialContext.cs`, `dqix-asset-links.json`; legacy `DqixPreparationStages.ps1`, `Add-DqixReplacementMetadata.ps1`, `Add-DqixVerifiedRawMetadata.ps1` | Inputs: `TEXTURE_CONTEXT/candidates.csv`, `review.csv`, `TEXTURE_EXPORT/files.csv`, `TEXTURE_2D/files.csv`, optional `TEXTURE_EFFECTS/files.csv`, and `TEXTURE_WRAPPED/resources.csv` (`Invoke-DqixRomPreparation.ps1:351`). Uses `DqixPreparationFiles`, `LibraryStage`, `CandidateStage` and `DqixObg` but declares only some of them. Output: 3 files. `summary.json` has no absolute path; candidate rows keep absolute paths. |
| `library` | `TEXTURE_LIBRARY` | `metadata`, `maps` | `DqixTextureCatalog.cs`, `dqix-language-evidence.json`, `dqix-sprite-layout-evidence.json`; legacy `DqixPreparationStages.ps1`, `Build-DqixTextureLibrary.ps1`, `DqixCatalogIntegrity.ps1`, `DqixGraphicsAdmission.ps1` | Inputs: `TEXTURE_METADATA/candidates.csv`, `review.csv`, `TEXTURE_MAPS/obg-sources.csv`. Uses `CandidateStage.ReadCsv` and `DqixPreparationFiles` but declares neither. Output: 32,132 files. `summary.json` has no absolute path; candidate-derived path columns can still be absolute. |
| `checkpoint` | `checkpoint` | `library`, `fonts`, `symbols` | `DqixGraphics.cs`, `DqixTextureCatalog.cs`, `DqixPreparationFiles.cs`; legacy `DqixPreparationStages.ps1`, `New-DqixRomCheckpoint.ps1`, `DqixCatalogIntegrity.ps1`, `DqixFileSafety.ps1`, `DqixResourcePackages.ps1` | Inputs: `TEXTURE_LIBRARY` manifests, `FONT_MASK_LIBRARY`, `SYMBOL_LIBRARY_ROM`, resource packages. Uses `CandidateStage.ReadCsv` but does not declare `CandidateStage.cs`. Output: 1 file. `viewer-checkpoint.json` contains absolute `ManifestDirectory` and `DataWorkspace`. |
| `inventory` | `UNIVERSAL_INVENTORY` | `extraction` | `DqixUniversalInventory.cs`, `DqixCensusRules.cs`, `DqixRomImport.cs`, `DqixLzDecompressor.cs`, `DqixNarc.cs`, `DqixGpcVerifier.cs`, `DqixGraphics.cs`, `DqixAssetContainers.cs`, `DqixGp2Extractor.cs`; no legacy source | Inputs: ROM and `UNPACKED`. Output: `universal-inventory.json` and `universal-inventory-summary.json` (`InventoryStage.cs:29-53`). The PowerShell registry declares this stage at `DqixPreparationStages.ps1:154-160`, but `Invoke-DqixRomPreparation.ps1` never calls `Stage 'inventory'`. `Assert-DqixBuildStageFolders` skips a missing folder at `DqixWorkspace.ps1:30`, so a PowerShell build can activate without this stage. |

### C# stages

| Stage | Output directory | Upstream | Declared files and bodies | Actual inputs, outputs and notes |
|---|---|---|---|---|
| `extraction` | `UNPACKED` | none | `DqixRomImport.cs`; body `PrepareService.cs` | Input: ROM. Output: 7,521 files. `PrepareService.cs` is the runner, so any runner change invalidates this stage and all downstream stages. |
| `fonts` | `FONT_MASK_LIBRARY` | `extraction` | `DqixFontMaskExtractor.cs`, `DqixFonts.cs`; body `ResourceStages.cs` | Input: `UNPACKED`. Output: 540 files. `ResourceStages.cs` is shared with `symbols`. |
| `symbols` | `SYMBOL_LIBRARY_ROM` | `extraction` | `DqixRomSymbolExtractor.cs`, `DqixSymbols.cs`, `DqixGraphics.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixNarc.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs`, `DqixArchiveExtraction.cs`; body `ResourceStages.cs` | Input: `UNPACKED`. Output: 120 files. |
| `textures` | `TEXTURE_EXPORT` | `extraction` | `DqixRomImport.cs`, `DqixArchiveExtraction.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixNarc.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs`; body `TextureStage.cs` | Input: `UNPACKED/data`. Output: 77,036 files. `summary.json` contains absolute `InputRoot` and `OutputRoot`. |
| `2d` | `TEXTURE_2D` | `textures` | `DqixGraphics.cs`; body `TwoDStage.cs` | Input: `TEXTURE_EXPORT/files.csv`. Output: 13,337 files. `summary.json` contains absolute `OutputDirectory`. |
| `maps` | `TEXTURE_MAPS` | `2d` | No declared files; body `MapStage.cs` (`StageTable.cs:50`, `StageTable.cs:99-102`) | Input: `TEXTURE_2D/files.csv`. Output: 2 files. Uses `DqixPreparationFiles` and `DqixObg` (`MapStage.cs:65-67`, `MapStage.cs:110-128`) but declares neither. |
| `candidates` | `TEXTURE_CANDIDATES` | `2d` | `DqixGraphics.cs`, `DqixTextureEvidence.cs`, `dqix-sprite-layout-evidence.json`; bodies `CandidateStage.cs`, `CandidateNitro.cs` | Inputs: `TEXTURE_2D`, `TEXTURE_EXPORT/files.csv`, optional `TEXTURE_EFFECTS/files.csv`, and `apicula.exe` (`CandidateNitro.cs:299-304`). The tool is not declared. Output: 23,467 files. `candidates.csv` contains absolute `ImagePath`. |
| `context` | `TEXTURE_CONTEXT` | `candidates` | `dqix-context-rules.json`, `dqix-language-evidence.json`; body `ContextStage.cs` | Inputs: `TEXTURE_CANDIDATES/candidates.csv`, `review.csv`, `TEXTURE_2D/files.csv`. Uses `CandidateStage.ReadCsv` and `DqixPreparationFiles` (`ContextStage.cs:61-62`, `ContextStage.cs:113`, `ContextStage.cs:127`) but declares neither. Output: 3 files. `summary.json` contains absolute `SourceImagesDirectory`. |
| `metadata` | `TEXTURE_METADATA` | `textures`, `2d`, `context` | `DqixAssetContainers.cs`, `DqixGraphics.cs`, `DqixTextureEvidence.cs`, `DqixRawMaterialContext.cs`, `dqix-asset-links.json`; body `MetadataStage.cs` | Inputs: `TEXTURE_CONTEXT/candidates.csv`, `review.csv`, `TEXTURE_EXPORT/files.csv`, `TEXTURE_2D/files.csv`, optional `TEXTURE_EFFECTS/files.csv` (`MetadataStage.cs:53-76`, `MetadataStage.cs:430-449`). It does not read `TEXTURE_WRAPPED`. Uses `DqixPreparationFiles`, `LibraryStage`, `CandidateStage` and `DqixObg` but declares only some of them. Output: 3 files. |
| `library` | `TEXTURE_LIBRARY` | `metadata`, `maps` | `DqixTextureCatalog.cs`, `dqix-language-evidence.json`, `dqix-sprite-layout-evidence.json`; bodies `LibraryStage.cs`, `LibraryText.cs` | Inputs: `TEXTURE_METADATA/candidates.csv`, `review.csv`, `TEXTURE_MAPS/obg-sources.csv`. Uses `CandidateStage.ReadCsv` and `DqixPreparationFiles` (`LibraryStage.cs:77-98`) but declares neither. Output: 32,132 files. |
| `checkpoint` | `checkpoint` | `library`, `fonts`, `symbols` | `DqixGraphics.cs`, `DqixTextureCatalog.cs`, `DqixPreparationFiles.cs`; body `CheckpointStage.cs` | Inputs: `TEXTURE_LIBRARY` manifests, `FONT_MASK_LIBRARY`, `SYMBOL_LIBRARY_ROM`, resource packages. Uses `CandidateStage.ReadCsv` (`CheckpointStage.cs:201-202`, `CheckpointStage.cs:320`) but does not declare `CandidateStage.cs`. Output: 1 file. `viewer-checkpoint.json` contains absolute `ManifestDirectory` and `DataWorkspace`. |
| `inventory` | `UNIVERSAL_INVENTORY` | `extraction` | `DqixUniversalInventory.cs`, `DqixCensusRules.cs`, `DqixRomImport.cs`, `DqixLzDecompressor.cs`, `DqixNarc.cs`, `DqixGpcVerifier.cs`, `DqixGraphics.cs`, `DqixAssetContainers.cs`, `DqixGp2Extractor.cs`; body `InventoryStage.cs` | Inputs: ROM and `UNPACKED`. Output: `universal-inventory.json` and `universal-inventory-summary.json`. C# runs this stage at `PrepareService.cs:323-338` and requires it at `PrepareService.cs:395-400`. |

### Pipeline divergences

| Area | PowerShell | C# |
|---|---|---|
| Stage count | 13 stages: includes `recovery` and `inventory` | 12 stages: no `recovery`, includes `inventory` |
| `recovery` | Runs at `Invoke-DqixRomPreparation.ps1:272-348`; metadata upstream includes it at `DqixPreparationStages.ps1:136-141` | No stage in `StageTable.cs:37-66`; metadata upstream has no `recovery` at `StageTable.cs:56`; `MetadataStage.cs` does not read `TEXTURE_WRAPPED` |
| `inventory` | Declared in registry at `DqixPreparationStages.ps1:154-160`; no `Stage 'inventory'` call in `Invoke-DqixRomPreparation.ps1:261-363`; missing folder is skipped at `DqixWorkspace.ps1:30` | Implemented at `StageTable.cs:64-66`; runs at `PrepareService.cs:323-338`; required by `AllStagesDone` at `PrepareService.cs:395-400` |
| Build folder | `b-` + first 12 hex of data fingerprint (`Invoke-DqixRomPreparation.ps1:33`) | `b-` + `SHA256("dqix-build-1\n" + ROM)` first 12 hex (`PreparationIdentity.cs:204-206`) |
| Stage key inputs | Declared files plus legacy fixed-value script names; no C# body files | Declared files plus C# body files plus legacy fixed-value names |
| Cross-build reuse | Donor reuse by stage key, then path-leak guard (`Invoke-DqixRomPreparation.ps1:60-94`, `Invoke-DqixRomPreparation.ps1:213-227`) | None; same-build reuse only (`PrepareService.cs:224-254`) |
| Shipped manifest | Not used by PowerShell | `PreparationIdentity.Compute` falls back to `StageManifest.Load` when `dqix-release-files.json` is absent (`PreparationIdentity.cs:64-67`); `FromShippedManifest` requires every stage in `StageTable` (`PreparationIdentity.cs:236-260`). An old manifest without `inventory` fails. |
| Application fingerprint | All release files plus legacy application names plus tool (`DqixPreparationStages.ps1:292-298`) | All allowlisted files plus legacy names plus tool (`PreparationIdentity.cs:182-191`); shipped manifest uses only `DQIXAssetExplorer.dll`/`.exe` (`StageManifest.cs:103-109`) |

## Cache invalidation audit

### What invalidates a PowerShell stage

A PowerShell stage key changes when any of these changes:

- The ROM SHA256.
- The SHA256 of any file in the stage's `Files` list in `DqixPreparationStages.ps1:78-162`.
- The key of any upstream stage in the stage's `Upstream` list.
- The registry structure itself (for example, adding a dependency or an upstream stage).

A PowerShell stage key does **not** change when:

- A legacy PowerShell stage script changes. Those names are recorded with `legacy-script-not-shipped` at `DqixPreparationStages.ps1:26-54` and `DqixPreparationStages.ps1:276-278`. This includes `DqixPreparationStages.ps1`, `Invoke-DqixRomPreparation.ps1`, and the stage scripts such as `Export-DqixTextures.ps1`.
- `Invoke-DqixRomPreparation.ps1` changes. It is listed as an application legacy source at `DqixPreparationStages.ps1:48`, not as a stage dependency. The comment at `DqixPreparationStages.ps1:18-21` says the invocation is declared in the registry, but the invocation bodies are in `Invoke-DqixRomPreparation.ps1:261-363` and are not hashed.
- The pinned `apicula.exe` changes. The tool hash is in `$Hashes` and in `ApplicationFingerprint`, but it is not in any stage's `Files` list (`DqixPreparationStages.ps1:217-222`, `DqixPreparationStages.ps1:267-280`). `candidates` therefore does not invalidate when the tool changes.
- An application-only file changes. Application-only files are excluded from `$dataFiles` and from stage dependencies (`DqixPreparationStages.ps1:166-190`, `DqixPreparationStages.ps1:258-263`).

### What invalidates a C# stage

A C# stage key changes when any of these changes:

- The ROM SHA256.
- The SHA256 of any declared file or stage body in `StageTable.cs:37-66`.
- The key of any upstream stage.
- The stage table structure.

C# stage keys include the body files, so a change to `TextureStage.cs` moves `textures` and its downstream stages, and nothing upstream. See `PreparationIdentity.cs:128-164` and `PreparationIdentity.cs:325-364`.

C# stage keys do **not** include the pinned `apicula.exe` for `candidates`, and they do not include undeclared helpers used by a stage. For example, `maps` declares no files (`StageTable.cs:50`), `context` declares only its two JSON files (`StageTable.cs:54-55`), and `metadata` declares only its helper list (`StageTable.cs:56-58`). Changes to `DqixPreparationFiles.cs`, `CandidateStage.cs`, `LibraryStage.cs` or `DqixObg` can therefore leave a stage key unchanged while changing the stage output.

### Application version, GUI, viewer and decoder dependencies

- **Application version.** C# records `PreparationVersion` in each receipt (`StageReceipt.cs:173`), but reuse compares only the stage key and output hashes (`PrepareService.cs:224-254`). PowerShell records `ApplicationFingerprint` in each receipt (`Invoke-DqixRomPreparation.ps1:188`), but reuse does not compare it. An application version change alone does not invalidate a stage. It changes the recorded application fingerprint, not the data fingerprint or stage key.
- **GUI and viewer source files.** `Get-DqixPreparationApplicationFiles` at `DqixPreparationStages.ps1:166-190` and `ApplicationFiles.cs:8-...` classify viewer, research, launcher, documentation and preview files as application-only. Changes to `DqixTextureViewer.cs`, `DqixModelResources.cs`, `DqixModelGeometry.cs`, `DqixSpritePreview.cs`, `DqixResearchWindow.cs`, `Open-DqixTextureViewer.cmd` and similar files do not change the data fingerprint or any stage key. They do change `ApplicationFingerprint` and are still hashed by `Get-DqixPreparationHashes` on every run.
- **Decoder implementations.** Decoder helpers are stage dependencies, not application-only. `DqixGraphics.cs` is declared by `symbols`, `2d`, `candidates`, `metadata`, `checkpoint` and `inventory`; a change moves all of those stages and their downstream stages. `DqixTextureEvidence.cs` is declared by `candidates` and `metadata`. `DqixAssetContainers.cs`, `DqixNarc.cs`, `DqixGpcVerifier.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs` and `DqixArchiveExtraction.cs` are shared by several stages. `DqixPreparationFiles.cs` is declared only by `checkpoint`, although `maps`, `context`, `metadata` and `library` also use it. `DqixObg` is in `DqixGraphics.cs`; `maps` uses it without declaring `DqixGraphics.cs`.
- **Configuration files.** Stage configuration files are declared dependencies: `dqix-sprite-layout-evidence.json` for `candidates` and `library`; `dqix-context-rules.json` and `dqix-language-evidence.json` for `context`; `dqix-language-evidence.json` also for `library`; `dqix-asset-links.json` for `metadata`. `dqix-release-files.json` is application-only (`DqixPreparationStages.ps1:169`; `ApplicationFiles.cs:14`), but it defines the release allowlist and is hashed by `Get-DqixPreparationHashes`. `dqix-portable.json` is read by `DqixWorkspace.ps1:47-53` to choose the portable data root; it is not in the release allowlist and does not affect stage keys. `dqix-file-owners.json` is not in the release allowlist and is not hashed. `dqix-runtime-resource-evidence.json`, `dqix-decomp-leads.json` and `dqix-monster-naming-pilot-sources.json` are application-only.

### Command-line arguments

PowerShell:

- `Invoke-DqixRomPreparation.ps1:2-9`: `-RomPath` selects the ROM; `-Workspace` selects the data root; `-Force` adds a random build suffix (`:34`); `-Plan` prints the structural plan and writes nothing (`:129-148`); `-ProgressState` is UI progress state; `-CancellationToken` cancels the run.
- `Prepare-DqixWorkspace.ps1:10-16`: `-RomPath`, `-Workspace`, `-Force`, `-NoGui`, `-Plan`. `-NoGui` and `-Plan` call `Invoke-DqixRomPreparation.ps1` directly (`:24-27`).
- `DqixWorkspace.ps1:41-72`: workspace selection uses `-Workspace`, then `DQIX_WORKSPACE`, then `DQIX_VIEWER_WORKSPACE`, then `DQIX_DATA` beside the code, then the user-local data root. A different workspace changes all absolute paths and can require repair.

C#:

- `Program.cs:960-965`: `-WritePreparationManifest <folder>` writes the shipped manifest and exits.
- `Program.cs:1007-1018`: `-Prepare <rom>` or `-Prepare -RomPath <rom>` starts preparation.
- `Program.cs:1070-1071` and `Program.cs:3652-3660`: `-Identity` prints the identity and stage keys.
- `Program.cs:3645-3650`: `-SourceRoot` selects the source tree; without it, `SourceRoot` uses `AppDomain.CurrentDomain.BaseDirectory`. Running the same build from a different folder can therefore compute a different identity.
- `Program.cs:3763-3773`: `Prepare` calls `PrepareService.Run`.
- `Program.cs:3804-3814`: `-CancelPreparationAfter` cancels a test run after a number of seconds.
- `-Stage` and the stage-specific switches (`-Stage2d`, `-StageMaps`, `-StageCandidates`, `-StageCheckpoint`, `-StageLibrary`, `-StageMetadata`) run one stage through `PrepareService.RunSingleStage` (`Program.cs:2828`, `Program.cs:3953-4133`). They do not change the stage key, but they can leave a build incomplete if not all stages are run.

### Absolute workspace paths

Absolute paths appear in these outputs and records:

- `TEXTURE_EXPORT/summary.json`: `InputRoot`, `OutputRoot` (`TextureStage.cs:77-78`, `TextureStage.cs:351-371`).
- `TEXTURE_2D/summary.json`: `OutputDirectory` (`TwoDStage.cs:66`, `TwoDStage.cs:221`, `TwoDStage.cs:688-774`); manifest paths are absolute.
- `TEXTURE_CANDIDATES/candidates.csv`: `ImagePath` (`CandidateStage.cs:505-510`, `CandidateStage.cs:710`); `SourcePath` comes from the 2D manifest.
- `TEXTURE_CONTEXT/summary.json`: `SourceImagesDirectory` (`ContextStage.cs:167`, `ContextStage.cs:286-316`); candidate rows keep absolute paths.
- `TEXTURE_WRAPPED/resources.csv`: `Decoded` and `Path` (`Invoke-DqixRomPreparation.ps1:294-300`, `Invoke-DqixRomPreparation.ps1:339-341`).
- `checkpoint/viewer-checkpoint.json`: `ManifestDirectory`, `DataWorkspace` (`CheckpointStage.cs:161-162`).
- `prepared-workspace.json` schema 1: absolute `DataWorkspace` and `Checkpoint` (`Invoke-DqixRomPreparation.ps1:392-394`; `DqixWorkspace.ps1:209-228`).

The path-leak guard at `Invoke-DqixRomPreparation.ps1:85-94` rejects donor reuse when any of these text files contains the donor build path. `DqixWorkspace.ps1:137-153` rejects a checkpoint whose absolute `DataWorkspace` or `ManifestDirectory` does not match the current data root. `DqixWorkspace.ps1:191-228` requires a schema 1 pointer's absolute paths to stay inside the ROM scope. Moving a workspace therefore requires `Repair-DqixPreparedWorkspace.ps1` before preparation or startup.

## Unnecessarily broad fingerprints

1. **PowerShell build name uses the union data fingerprint.** `DqixPreparationStages.ps1:284-291` hashes the union of every stage dependency, and `Invoke-DqixRomPreparation.ps1:33` uses its first 12 hex characters as the build folder. A change to one stage dependency creates a new build folder and strands every other stage. C# already avoids this by naming the build folder from the ROM only (`PreparationIdentity.cs:204-206`).
2. **PowerShell hashes all release files.** `Get-DqixPreparationHashes` at `DqixPreparationStages.ps1:217-222` hashes every file in `dqix-release-files.json` plus the tool. `Invoke-DqixRomPreparation.ps1:387-388` repeats the full hash at the end with `-Fresh`. Only stage dependencies and the tool need hashing for identity.
3. **Application fingerprints include stage files.** PowerShell `ApplicationFingerprint` (`DqixPreparationStages.ps1:292-298`) and C# `ApplicationFingerprint` (`PreparationIdentity.cs:182-191`) include every release-allowlisted file, not only application-only files. They are recorded, not compared, so they do not cause rebuilds, but they are broader than their name and inconsistent with `StageManifest.ApplicationSHA256`, which hashes only `DQIXAssetExplorer.dll` and `.exe` (`StageManifest.cs:103-109`).
4. **C# `PrepareService.cs` is an extraction body.** `StageTable.cs:37` makes the generic runner part of the `extraction` key. Any runner change invalidates `extraction` and all downstream stages.
5. **C# `ResourceStages.cs` is shared by `fonts` and `symbols`.** `StageTable.cs:39-44` makes a change to either resource stage invalidate both.
6. **C# `ImplementationSHA256` is computed but not used.** `StageManifest.cs:132` computes it, but `StageKeyBuilder` uses the file list and hashes (`PreparationIdentity.cs:325-364`). It adds manifest data without affecting reuse.
7. **PowerShell legacy fixed values are too broad in the other direction.** All PowerShell stage scripts and `Invoke-DqixRomPreparation.ps1` are recorded with one fixed value (`DqixPreparationStages.ps1:26-54`), so changes to the actual PowerShell stage code do not invalidate any stage. This is a cache-correctness gap, not an unnecessary rebuild.

## Recommended corrections, prioritized by impact

These recommendations preserve the existing receipt verification, full output hashing, path containment and activation checks. Do not remove the path-leak guard until the path-bearing outputs are relative or safely rewritten.

### P0: stop the rebuild loop and fix cache correctness

1. **Make the PowerShell build folder stable per ROM.**
   Use the C# `BuildFor(romSha256)` rule, or another ROM-only name, for the PowerShell build folder. Keep per-stage receipts and redo only stages whose keys changed in the same folder. Stop using `-Force` with a random suffix for normal key changes. Keep `-Force` only as an explicit fresh-build escape hatch.
   Impact: a change to one stage no longer strands every other stage. This is the largest single reduction in rebuild work.

2. **Remove absolute workspace paths from stage outputs, or rewrite them safely on reuse.**
   Write relative paths in `TEXTURE_EXPORT/summary.json`, `TEXTURE_2D/summary.json` and manifests, `TEXTURE_CANDIDATES/candidates.csv`, `TEXTURE_CONTEXT/summary.json`, `TEXTURE_WRAPPED/resources.csv` and `checkpoint/viewer-checkpoint.json`. If a consumer needs absolute paths, resolve them from the active data root at read time. Keep the path-leak guard as a safety check.
   Impact: donor reuse can work for `textures`, `2d`, `candidates`, `context`, `metadata`, `library` and `checkpoint`. In the completed build, those stages took about 3,432 s of the 3,517 s total; `textures` and `2d` alone took about 1,040 s.

3. **Unify the PowerShell and C# stage tables.**
   Add `recovery` to C# or remove it from PowerShell. Add the missing `Stage 'inventory'` call to PowerShell. Align the metadata upstream list and make C# metadata read `TEXTURE_WRAPPED/resources.csv` if model rows depend on it. Make `Assert-DqixBuildStageFolders` require every registry stage, not only folders that already exist (`DqixWorkspace.ps1:30`). Update `StageManifest` and shipped manifests for the unified stage list.
   Impact: switching between the PowerShell and C# entry points no longer rebuilds or produces incomplete builds. A PowerShell build can no longer activate without `inventory`.

4. **Correct the dependency declarations.**
   - Add `textures` to the `recovery` upstream list (`DqixPreparationStages.ps1:120-124`), because `recovery` reads `TEXTURE_EXPORT/files.csv` (`Invoke-DqixRomPreparation.ps1:315-320`).
   - Add the pinned `apicula.exe` to the `candidates` stage dependencies in both pipelines, because `CandidateNitro.cs:299-304` invokes it.
   - Declare the helpers that stages actually use: `DqixPreparationFiles.cs` for `maps`, `context`, `metadata`, `library` and `checkpoint`; `CandidateStage.cs` for `context`, `metadata`, `library` and `checkpoint`; `LibraryStage.cs` for `metadata`; `DqixGraphics.cs` for `maps` (for `DqixObg`).
   - Remove `PrepareService.cs` from the `extraction` body list. Give `extraction` its own body or no body if the runner is generic. Split `ResourceStages.cs` so `fonts` and `symbols` have separate bodies.
   - Include the PowerShell stage scripts and invocation code in stage keys, or replace the fixed legacy value with real hashes for scripts that still run. Do not leave a stage script unhashed while `Invoke-DqixRomPreparation.ps1` still calls it.
   Impact: changes invalidate the stages that actually depend on them, and stale outputs are not reused.

5. **Fix or retire `DqixPreparationCache`.**
   If it remains, add a current-context argument to `IsValidReceipt`, compare it with `receipt.Context`, verify `ResultHash`, use a real JSON parser, and make `IsCorrupt` compare a stored hash. If it is not used by production, mark it as a test-only model and remove it from cache claims.
   Impact: the standalone cache model becomes reliable if it is used later.

### P1: reduce cost and prevent regressions

6. **Narrow hashing.**
   Hash only stage dependencies and the tool for the identity. Do not hash application-only files in `Get-DqixPreparationHashes`. Remove the final full rehash or restrict it to stage dependencies. Make `ApplicationFingerprint` contain only application-only files, and align `StageManifest.ApplicationSHA256` with the source-tree application fingerprint. Use or remove `ImplementationSHA256`.
   Impact: faster preparation startup and a smaller, clearer fingerprint.

7. **Share the cache between PowerShell and C#.**
   Use one build-folder rule and one stage table. Add donor reuse to C# or route both entry points through one preparation service. This prevents a rebuild when the user switches from `Prepare-DqixWorkspace.ps1` to `DQIXAssetExplorer.exe -Prepare`.
   Impact: one prepared build serves both entry points.

8. **Add ROM-free regression tests.**
   Cover: a GUI-only change does not change the data fingerprint or stage keys; a stage dependency change moves only that stage and its downstream stages; a path-bearing stage can be reused after the path fix; `recovery` invalidates when `textures` changes; `inventory` is required by both pipelines; PowerShell and C# compute the same stage keys for the same stage table; a shipped manifest without `inventory` is refused; an `apicula.exe` change invalidates `candidates`; `DqixPreparationCache` rejects a changed context.
   Impact: the cache rules stay correct as stages change.

### P2: documentation and cleanup

9. **Update `docs/workbench/preparation-cache.md`.**
   Its stage table has 11 stages and does not list `recovery` or `inventory`. It says `DqixPreparationStages.ps1` is a shared dependency that changes stage keys, but the file is recorded with the fixed legacy value. It also does not describe the C# pipeline divergence. Update it after the code corrections.

10. **Remove stale comments.**
    `DqixPreparationStages.ps1:18-21` says the invocation is declared in the registry and that a change to how a stage is produced always changes its key. The actual invocation bodies are in `Invoke-DqixRomPreparation.ps1:261-363` and are not hashed. Correct the comment or the hashing.

## Evidence and measurements

### Prepared workspace builds

All values are from the read-only receipts in `C:/Users/johnn/Desktop/dqix modding/DQIX_DATA/a5bbe96f69256d97`.

| Build | State | Data fingerprint | Application fingerprint | Receipts | Notes |
|---|---|---|---|---|---|
| `b-50987fd22d0f` | incomplete | `50987fd22d0f...` | `e1a226331a63...` | 6 executed | `textures` 682.6 s, `2d` 325.5 s, `extraction` 43.1 s, `fonts` 19.5 s, `symbols` 9.5 s, `maps` 13.1 s; about 1,093 s total |
| `b-50987fd22d0f-a3d20279` | incomplete | `50987fd22d0f...` | `e1a226331a63...` | 3 reused | Reused `extraction` (74.4 s), `fonts` (4.6 s), `symbols` (1.1 s) from `b-50987fd22d0f`; about 80 s total |
| `b-50987fd22d0f-35e64eab` | complete | `50987fd22d0f...` | `e1a226331a63...` | 11 | Reused `extraction` (79.1 s), `fonts` (4.5 s), `symbols` (1.0 s) from `b-50987fd22d0f-a3d20279`, and `maps` (0.1 s) from `b-50987fd22d0f`; executed `textures` 714.3 s, `2d` 325.5 s, `candidates` 747.1 s, `context` 223.8 s, `metadata` 411.8 s, `library` 574.9 s, `checkpoint` 434.8 s; about 3,517 s total |
| `b-c513522773b6` | incomplete | `c513522773b6...` | `88880b469f53...` | 6 executed | Different data and application fingerprints; `textures` 423.5 s, `2d` 71.8 s, `extraction` 32.1 s, `fonts` 13.2 s, `symbols` 5.5 s, `maps` 1.9 s; about 548 s total |

The key comparison is `b-50987fd22d0f` and `b-50987fd22d0f-35e64eab`. They have the same data fingerprint and the same stage keys. The newer build still executed `textures` and `2d` instead of reusing them. The path-leak guard explains why: their outputs contain the donor build's absolute path.

### Current PowerShell identity versus prepared identity

The current PowerShell identity was computed read-only with `Get-DqixPreparationIdentity` on the canonical source tree and the prepared ROM SHA256.

| Field | Prepared workspace | Current source tree |
|---|---|---|
| Data fingerprint | `50987fd22d0f35d57ecb870f88c964267fcd3dc1a30d1517e42f5e30644a9abf` | `5b35456f0d5fa75e9919a4a43e34703b1bee6eab7fc034c13ce403c608f92be1` |
| Application fingerprint | `e1a226331a6314b4068d7709880d026494971a17d4e6c27640a87b7a789571f3` | `3612e1d90c1b2efb8fbf04d27454a0b39cbee93b4af8500c3b2c5f6cb5fc2957` |
| Build folder | `b-50987fd22d0f-35e64eab` | `b-5b35456f0d5f` |
| Stages | 11 | 13 |

All current stage keys differ from the prepared keys:

| Stage | Prepared key prefix | Current key prefix |
|---|---|---|
| `extraction` | `10d610199650` | `602e5fcd0f76` |
| `fonts` | `6a7843416c5d` | `ecdb65734fa4` |
| `symbols` | `cbfd45ab2715` | `28cfc17f23eb` |
| `textures` | `ce1687e3157e` | `be9acd54a3a2` |
| `2d` | `57dc92a35c3c` | `11876cda7edf` |
| `maps` | `efc841968e40` | `61d581bfa075` |
| `recovery` | not present | `3918cbffc96a` |
| `candidates` | `8df08d9ef44f` | `305ec0204046` |
| `context` | `bd5f90856bba` | `c8bfb4f050eb` |
| `metadata` | `42161503e038` | `7dca07166fda` |
| `library` | `4248cca4ef01` | `c478389b0414` |
| `checkpoint` | `0060502ed051` | `8807c37f6041` |
| `inventory` | not present | `0dceb32045d4` |

The next PowerShell run therefore creates `b-5b35456f0d5f` and executes all 13 stages. No donor in the prepared workspace has a matching stage key.

## Defects found

1. PowerShell build folder is derived from the union data fingerprint, so any stage dependency change creates a new build folder (`Invoke-DqixRomPreparation.ps1:33`, `DqixPreparationStages.ps1:291`).
2. `-Force` adds a random suffix and creates a new build folder even when the identity is unchanged (`Invoke-DqixRomPreparation.ps1:34`).
3. The path-leak guard rejects donor reuse for stages whose outputs contain absolute workspace paths (`Invoke-DqixRomPreparation.ps1:85-94`; `TextureStage.cs:351-371`; `TwoDStage.cs:688-774`; `CandidateStage.cs:505-510`; `ContextStage.cs:286-316`; `CheckpointStage.cs:161-162`).
4. A stage-key change inside an existing build is a hard error that requires `-Force` (`Invoke-DqixRomPreparation.ps1:205`).
5. PowerShell declares `inventory` but never runs it (`DqixPreparationStages.ps1:154-160`; `Invoke-DqixRomPreparation.ps1:261-363`), and activation skips a missing stage folder (`DqixWorkspace.ps1:30`).
6. C# has no `recovery` stage (`StageTable.cs:37-66`), and C# metadata does not read `TEXTURE_WRAPPED` (`MetadataStage.cs:53-76`, `MetadataStage.cs:430-449`), while PowerShell metadata does (`Invoke-DqixRomPreparation.ps1:351`).
7. PowerShell and C# use different build-folder rules, stage tables and stage-key inputs, so they cannot reuse each other's builds (`Invoke-DqixRomPreparation.ps1:33`; `PreparationIdentity.cs:204-206`; `StageTable.cs:37-66`; `DqixPreparationStages.ps1:78-162`).
8. `recovery` reads `TEXTURE_EXPORT/files.csv` but declares only `extraction` as upstream (`Invoke-DqixRomPreparation.ps1:315-320`; `DqixPreparationStages.ps1:120-124`).
9. `candidates` invokes `apicula.exe` but does not declare the tool in its stage dependencies (`CandidateNitro.cs:299-304`; `DqixPreparationStages.ps1:125-130`; `StageTable.cs:51-53`).
10. Several stages use helpers they do not declare: `maps` uses `DqixPreparationFiles` and `DqixObg` (`MapStage.cs:65-67`, `MapStage.cs:110-128`; `StageTable.cs:50`); `context` uses `CandidateStage.ReadCsv` and `DqixPreparationFiles` (`ContextStage.cs:61-62`, `ContextStage.cs:113`, `ContextStage.cs:127`; `StageTable.cs:54-55`); `metadata` uses `LibraryStage`, `CandidateStage`, `DqixPreparationFiles` and `DqixObg` (`MetadataStage.cs:54-76`, `MetadataStage.cs:95`, `MetadataStage.cs:201-202`; `StageTable.cs:56-58`); `library` uses `CandidateStage.ReadCsv` and `DqixPreparationFiles` (`LibraryStage.cs:77-98`; `StageTable.cs:59-61`); `checkpoint` uses `CandidateStage.ReadCsv` (`CheckpointStage.cs:201-202`, `CheckpointStage.cs:320`; `StageTable.cs:62-63`).
11. C# `PrepareService.cs` is declared as the `extraction` body (`StageTable.cs:37`), and `ResourceStages.cs` is shared by `fonts` and `symbols` (`StageTable.cs:39-44`).
12. PowerShell stage scripts and `Invoke-DqixRomPreparation.ps1` are recorded with a fixed legacy value and are not hashed (`DqixPreparationStages.ps1:26-54`, `DqixPreparationStages.ps1:276-278`), so changes to the actual PowerShell stage code do not invalidate any stage.
13. `DqixPreparationCache.IsValidReceipt` does not compare the current context (`DqixPreparationCache.cs:56-67`), `IsCorrupt` does not compare a hash (`DqixPreparationCache.cs:82-98`), and `ReadReceipt` uses substring checks and a small parser (`DqixPreparationCache.cs:137-193`).
14. `StageManifest.ApplicationSHA256` hashes only `DQIXAssetExplorer.dll` and `.exe` (`StageManifest.cs:103-109`), while the source-tree application fingerprint hashes every release file (`PreparationIdentity.cs:182-191`; `DqixPreparationStages.ps1:292-298`). `ImplementationSHA256` is computed but not used (`StageManifest.cs:132`; `PreparationIdentity.cs:325-364`).
15. `Get-DqixPreparationHashes` hashes every release file plus the tool (`DqixPreparationStages.ps1:217-222`), and the final `-Fresh` check hashes all of them again (`Invoke-DqixRomPreparation.ps1:387-388`).
16. Absolute paths in outputs and the schema 1 pointer make relocation require repair (`DqixWorkspace.ps1:137-153`, `DqixWorkspace.ps1:191-228`; `CheckpointStage.cs:161-162`; `Invoke-DqixRomPreparation.ps1:392-394`).
17. `docs/workbench/preparation-cache.md` is stale: its stage table has 11 stages, omits `recovery` and `inventory`, and says `DqixPreparationStages.ps1` changes stage keys even though it is recorded with the fixed legacy value.

## Integration notes

- This document is the only product-tree change in this audit. No preparation code, tests, manifests or prepared workspace files were changed.
- The audit branch is based on `gitlab-dqix/release/v1.0-integration` at `2fda87e3fd6de895650cb346d5c6b6cee5cf3426`.
- The prepared workspace was read only. No build folder was created, deleted or modified.
- The next implementation piece should start with P0 items 1 to 4. They give the largest reduction in rebuild time and remove the current PowerShell/C# divergence. Keep the existing full-file verification, receipt checks, path containment and activation checks.
