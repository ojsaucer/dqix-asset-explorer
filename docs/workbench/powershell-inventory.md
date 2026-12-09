# PowerShell inventory

What is measured here: 304 `*.ps1` files at the repo root, 1 `*.cmd`, 1 `*.vbs`, and 81 `*.cs`
files. 190 of the scripts are `Test-Dqix*.ps1` suites; 114 are everything else. The test registry
(`tests/registry.json`) lists the same 190 suites.

Each row answers six questions: what the script does, whether an end user needs it, which `.cs`
files it compiles with `Add-Type`, which external tools it looks up, what it writes, and what has to
exist in C# before the script can retire.

## 1. Startup

The chain today is `Open-DqixTextureViewer.cmd` → `Open-DqixTextureViewer.vbs` →
`powershell.exe -STA -File Start-DqixTextureViewer.ps1`.

| Script | What it does | User? | `.cs` compiled | External tools | Writes | Needed in C# |
| --- | --- | --- | --- | --- | --- | --- |
| `Open-DqixTextureViewer.cmd` | 3 lines: runs the `.vbs` with `wscript.exe` so no console box stays open | yes | none | `wscript.exe` | nothing | a windowed `.exe` replaces this file |
| `Open-DqixTextureViewer.vbs` | Hidden launcher; starts PowerShell with `-STA`, passes `-FailureSummaryPath` in `%TEMP%`, shows a message box only when the managed error form did not appear, deletes the temp summary | yes | none | `powershell.exe`, `%TEMP%` | temp summary file and a `.shown` handshake, then deletes them | single-file entry point, error dialog, no handshake files |
| `Start-DqixTextureViewer.ps1` (330 lines) | `param` block with `-ValidateOnly`, `-Workspace`, `-RomPath`; resolves the workspace, finds the checkpoint, starts `Prepare-DqixWorkspace.ps1` in a child PowerShell when there is none, compiles the helper set in a background runspace, builds `DqixTextureViewer`, then runs the WinForms message loop; `trap` writes a diagnostic and shows the error form | yes (the whole application) | the full application set through `Initialize-DqixViewerStartup.ps1`; inline `Add-Type -Namespace DqixViewerShell` for one `user32.dll` `ShowWindow` P/Invoke | `powershell.exe` (`$PSHOME`), `user32.dll`; env `DQIX_WORKSPACE`, `DQIX_VIEWER_WORKSPACE` | `<data root>\diagnostics\viewer-<pid>-<guid>.jsonl`, `<cache>\startup-<pid>.json`; starts preparation, which writes the data workspace | `Program.Main` with `[STAThread]`, workspace resolve, checkpoint discovery, preparation runner, progress shell, error dialog. **There is no `Main` and no `Application.Run` anywhere in the 81 `.cs` files** — the window is started from PowerShell, so the entry point must be written, not ported |
| `Initialize-DqixViewerStartup.ps1` | Reads and hashes the checkpoint, pins SHA-256 of ~64 helper `.cs` files and policies, `Add-Type`s them, verifies the resource packages (539 font masks, 53 symbol entries) and sprite approvals, loads the catalog with `DqixViewerStartup::Load`, returns library, map rows and saved selections | yes (called by startup) | the whole application set, listed inline | none | startup cache under `-CacheDirectory`; sets `VIEWER_USER_DATA\model-cache` | `StartupService` with a helper-set manifest, package verification and catalog load; the manifest becomes the build output, not a hash list |
| `Open-DqixResearchWindow.ps1` | Separate metadata research window (no ROM needed) | yes, secondary | `DqixDurableJson`, `DqixPortableProject`, `DqixResearchStore`, `DqixResearchWorkflow`, `DqixResearchSession`, `DqixBrowserShellModel`, `DqixBrowserAdapter`, `DqixAssetCapability`, `DqixAssetCapabilityAdapter`, `DqixCitationCheck`, `DqixResearchPanel`, `DqixResearchWindow` | none | research store files under the data root; reads `data\reference-index\reference-index.json` | second form plus a menu command in the main window |
| `Open-DqixSourceRepair.ps1` | Repair and reconnect dialog; plans first, writes only after a confirmation | yes, on the startup path | none directly (dot-sources `DqixWorkspace`, `Repair-DqixPreparedWorkspace`, `DqixPortableProject`) | WinForms dialogs | on apply only: pointer rewrite and relocation inside the ROM scope | repair plan, apply service, confirm dialog |
| `Initialize-DqixSymbolsHelpers.ps1` | Compiles a near-duplicate symbol helper list behind a global fingerprint guard in a throwaway compiler directory | development | ~60 files in its own inline list | none | `SYMBOL_BUILD_WORK\compiler-<guid>`, removed afterwards | nothing; a normal assembly reference deletes it |

## 2. ROM preparation

Since phase 3 steps 1 to 3, the stage table, the identity (fingerprints, stage keys, build name), the
stage receipts, the ROM scope and the `extraction`, `fonts`, `symbols` and `textures` stages run in C# in
`src\DqixDesktop\Preparation\`. The script remains the canonical definition until the last stage moves,
and every value was checked equal; the resource packages, `files.csv`, `unresolved.csv` and the
extracted archive tree are byte-identical to the script's.

| Script | What it does | User? | `.cs` compiled | External tools | Writes | Needed in C# |
| --- | --- | --- | --- | --- | --- | --- |
| `Prepare-DqixWorkspace.ps1` (52 lines) | Resolves and asserts the workspace, then runs the pipeline behind a small progress window with a Cancel button | yes | loads `System.Windows.Forms` only | none | nothing itself; the pipeline writes the build folder | progress window, cancel token, worker, resolve call |
| `Invoke-DqixRomPreparation.ps1` (308 lines) | The stage loop: ROM import, stage order, donor reuse, receipts, activation | yes, indirect | `DqixRomImport.cs` | none | build directory, copied stage output, `stage-*.json` | **partly C#**: `Preparation\PrepareService.cs` runs the loop, the receipts, `INCOMPLETE.txt` and records ten stages as script-only; donor reuse, resume and activation are still script-only |
| `Extract-DqixRom.ps1` (30 lines) | Extracts the ROM into a hash-scoped workspace with `DqixRomImport` | yes, indirect | `DqixRomImport.cs` | none | `UNPACKED` and friends | **done in C#**: `PrepareService` calls `DqixRomImport.ExtractRom` and writes the extraction receipt; the script stays as the reference |
| `DqixPreparationStages.ps1` (267 lines) | Cache identity: stage table, declared dependencies, application-only list, SHA-256 and canonical hashing, stage key | development (drives the product path) | none | reads `dqix-release-files.json` | nothing (returns objects) | **done in C#**: `Preparation\StageTable.cs` and `Preparation\PreparationIdentity.cs`; all 11 stage keys and both fingerprints are byte-equal. The script stays canonical until the last stage moves |
| `DqixPreparationCache.ps1` | Thin wrapper that loads `DqixPreparationCache.cs` once and exposes constructors | development | `DqixPreparationCache.cs` | none | cache root | nothing; the type is already C# |
| `DqixResourcePackages.ps1` | Binds the font and symbol packages to a ROM scope from the checkpoint, never from a directory scan | yes, indirect | none | none | nothing (returns binding) | package binding service |
| `DqixCatalogIntegrity.ps1` | Validates `assets.csv`/`occurrences.csv`, canonical paths, pixel hashes and source hashes | yes, indirect | none | none | nothing | catalog validator |
| `DqixGraphicsAdmission.ps1` | Reads sprite-layout evidence and admission rules | yes, indirect | none | none | nothing | admission rule reader |
| `Set-DqixCandidateContext.ps1` (160 lines) | Refines source-context labels into a separate manifest directory | development | none | none | new manifest directory | none for V1 |
| `Build-DqixTextureLibrary.ps1` (445 lines) | Builds the pixel-deduplicated texture library from approved candidates (the `library` stage) | yes, indirect | `DqixTextureCatalog.cs` | none | library directory, catalog, `seal.json` | library builder |
| `Export-DqixTextures.ps1` | Walks the unpacked ROM, extracts NARC/GPC1/GPC2, decompresses packed GP1 and LZ model files, writes `files.csv`, `unresolved.csv`, `summary.json` | yes, indirect | `DqixArchiveExtraction.cs`, `DqixLzDecompressor.cs`, `DqixGpcVerifier.cs`, `DqixGp2Extractor.cs` | none in the preparation stage (Apicula only when conversions are on) | `TEXTURE_EXPORT` tree, 77k report rows, 7k logs | **done in C#**: `Preparation\TextureStage.cs`; reports and extracted files are byte-identical. The Apicula conversion (`conversions.csv`, PNGs) stays script-only |
| `Export-DqixFontMasks.ps1` (85 lines) | Builds `FONT_MASK_LIBRARY` (537 PNG masks, 127 spacing rows, manifest, seal) | yes, indirect | none | none | package directory | **done in C#**: `Preparation\ResourceStages.cs` with `DqixFontMaskExtractor`; the package is byte-identical, and every mask is read back before the receipt is written |
| `Export-DqixRomSymbols.ps1` (15 lines) | One call to `DqixRomSymbolExtractor.Build` through the symbols initializer | development | `DqixRomSymbolExtractor.cs` via `Initialize-DqixSymbolsHelpers.ps1` | none | symbol package in the workspace | **done in C#**: `Preparation\ResourceStages.cs` with `DqixRomSymbolExtractor`; the package is byte-identical, so `DqixPackageJson` now writes package JSON the way `JavaScriptSerializer` did |
| `New-DqixRomCheckpoint.ps1` (138 lines) | Validates prepared manifests and writes `viewer-checkpoint.json` (the `checkpoint` stage) | yes, indirect | none | none | `viewer-checkpoint.json` | checkpoint writer |
| `Repair-DqixPreparedWorkspace.ps1` (1252 lines) | Plans or applies pointer and checkpoint relocation; keeps backups; refuses changed hashes | yes, maintenance | none | none | backups, rewritten checkpoint fields, `prepared-workspace.json` | repair service (large; keep the script as fallback at first) |
| `DqixPortableProject.ps1` (159 lines) | Loads the project-storage helpers and refuses stale versions | yes, indirect | `DqixDurableJson.cs`, `DqixPortableProject.cs` | none | nothing | nothing; the types are already C# |
| `DqixFileSafety.ps1` | Local-path canonicalisation and containment helpers | yes, indirect | `DqixPreparationFiles.cs` | none | nothing | static path guard |
| `DqixDiagnostics.ps1` | Redacts paths and writes one `diagnostic-<guid>.json` per failure | yes, indirect | none | none | `<root>\diagnostics\diagnostic-<guid>.json` | diagnostics writer with the same redaction |

## 3. Validation

| Script | What it does | User? | `.cs` compiled | External tools | Writes | Needed in C# |
| --- | --- | --- | --- | --- | --- | --- |
| `Test-DqixPublicReadiness.ps1` | The ROM-free gate: 118 suites, one child `powershell.exe -STA` each, stdin closed, per-suite timeout (default 20 min, 1–240 allowed), stops at the first non-zero exit, prints `PASS: all N ROM-free readiness suites.` | development | none | `powershell.exe` | nothing | test runner over a suite list kept as data |
| `Test-DqixCleanRoom.ps1` | Full gate: fresh bundle, fresh preparation, checkpoint receipt, package check, `-ValidateOnly` probe from the bundle, private-output rejection | development, needs a ROM | none | apicula through the preparation | `%LOCALAPPDATA%\DqixViewerValidation\dc-<id>\{app,data,preparation.log,launcher.log}` | preparation runner, receipt reader, bundle probe |
| `Test-DqixTestRegistry.ps1` | Checks `tests/registry.json` against the tree and the gate list (8 classifications, 16 areas, gate needs PASS evidence, mandatory-`$RomPath` rule, gate/registry one-to-one) | development | none | none | nothing | schema validator plus a real suite list instead of a regex over the gate source |
| `Verify-DqixDependencies.ps1` | Runtime file closure in `dqix-release-files.json`: names, presence, licences, apicula contract (`0BSD`, pinned SHA-256) | development | none | looks for `apicula-latest-windows\apicula.exe` | nothing | manifest reader, path-safety and hash checks |
| `Verify-DqixStaticBindingPilot.ps1` | Replays a static material-binding pilot and writes audit JSON | development | `DqixTextureEvidence.cs` | none | fresh output directory | research tool, optional |
| `Audit-DqixRetainedGeometry.ps1` | Queues every retained unsupported model and groups the mechanisms | development | reads `DqixModelGeometry.cs` and `DqixViewerStartup.cs` **as text**, slices a method range out and calls `Add-Type -TypeDefinition` | none | fresh output directory | the source-text surgery must become a call to the real type |
| `Audit-DqixTextureCoverage.ps1` | Read-only coverage ledger over `UNPACKED` | development | `DqixCoverage.cs`, `DqixGpcVerifier.cs` | none | fresh output directory | body is already `DqixCoverage.Run` |
| `Audit-DqixSymbolNativeBindings.ps1` | Read-only ROM replay of symbol palette chains | development | `DqixRomSymbolExtractor.cs`, `DqixSymbolNativeAudit.cs` through the symbols initializer | none | fresh output root | `DqixSymbolNativeAudit.Audit` |
| `SymbolBattleSubsetValidation.ps1` | Dot-sourced function library that proves eight battle cells against native bytes | development | inherits the symbols set plus `SymbolPaletteProof.cs`, `BattleSubsetPixels.cs` | none | nothing | belongs in the viewer's battle-UI code |
| `Initialize-DqixValidationSnapshot.ps1` | Reads a hash-pinned snapshot manifest with size, count and reparse limits | development | none | none | nothing | snapshot reader |
| `Validate-DqixPlayerConvertedModels.ps1` | Parses converted `.dae` files and writes a row per model | development | `DqixViewerStartup.cs`, `DqixModelGeometry.cs` with WPF assemblies | none | one JSON file | needs WPF references at build time, which `Add-Type` supplies today |

## 4. Workspace management

| Script | What it does | User? | `.cs` compiled | External tools | Writes | Needed in C# |
| --- | --- | --- | --- | --- | --- | --- |
| `DqixWorkspace.ps1` (245 lines) | Path authority: `Get-DqixUserDataRoot` (`%LOCALAPPDATA%\DQIXAssetExplorer`, temp fallback), `Resolve-DqixWorkspace` (`-Workspace`, `DQIX_WORKSPACE`, `DQIX_VIEWER_WORKSPACE`, prepared `DQIX_DATA`, portable marker, else user-local), `Assert-DqixPreparationWorkspace`, `Get-DqixRomScope`, safe-relative-path checks, `Read-DqixPreparedWorkspace`, `Find-DqixCheckpoint`, pending-repair guards | yes, every entry point dot-sources it | `DqixPreparationFiles.cs` through `DqixFileSafety.ps1` | env `LOCALAPPDATA`, `TEMP`, `DQIX_WORKSPACE`, `DQIX_VIEWER_WORKSPACE`; reads `dqix-portable.json`, `dqix-release-files.json` | nothing (resolving creates nothing) | workspace resolver, ROM scope, pointer model, path guards |
| `Clear-DqixPreparationBuilds.ps1` | Lists prepared builds; removes exactly one only with `-EnableCleanup -Build -ConfirmBuild`; refuses the active build, reparse points and ambiguous names | yes, maintenance | none | none | deletes one `b-<12 hex>` directory on request | cleanup command with the same refusals |
| `DqixPortableProject.ps1` | See section 2 | yes | as above | none | nothing | as above |
| `Open-DqixSourceRepair.ps1` | See section 1 | yes | none | none | on apply only | as above |

## 5. Cache

| Script | What it does | User? | `.cs` compiled | Writes | Needed in C# |
| --- | --- | --- | --- | --- | --- |
| `DqixPreparationStages.ps1` | Stage keys, dependency hashes, application-only list; the build folder name is the union of the declared hashes | development, drives the product path | none | nothing | stage registry type |
| `DqixPreparationCache.ps1` | Loads `DqixPreparationCache.cs` | development | `DqixPreparationCache.cs` | cache root | nothing |
| `Initialize-DqixSymbolsHelpers.ps1`, `Initialize-DqixViewerStartup.ps1` | Keep their own fingerprint caches of helper hashes | development / startup | as above | compiler temp dir, startup cache | the assembly version replaces both |

## 6. Export

| Script | What it does | User? | `.cs` compiled | External tools | Writes | Needed in C# |
| --- | --- | --- | --- | --- | --- | --- |
| `Export-Dqix2D.ps1` (357 lines) | Batch export of SPR, CHAR/PALT/SCRN, NCGR/NCLR/NSCR from a manifest or directory | development / batch | `DqixGraphics.cs` only | none | new directory, PNGs, manifests, logs | batch exporter |
| `Export-DqixTextures.ps1` (540 lines) | Extracts archives and exports Nitro textures with provenance manifests and logs | development / batch | `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixGp2Extractor.cs`, `DqixArchiveExtraction.cs`, `DqixLzDecompressor.cs` | `apicula.exe` | new output directory, assets, textures, logs | archive-to-texture pipeline |
| `Export-KnownCompressed.ps1` (145 lines) | Time-limited resumable batches with per-group checkpoints | development | none at runtime | `apicula.exe` | batch folders, checkpoint JSON | batch runner with resume state |
| `Export-DqixTextureSelection.ps1` (44 lines) | Copies selected unique textures as byte-exact PNGs | development | `DqixTextureCatalog.cs`, `DqixTextureExport.cs` | none | new child directory, manifests | selection exporter |
| `Export-DqixMapSources.ps1` (109 lines) | Source-level map index (268 rows, hash-bound) | development | none | none | index JSON | map-source index |
| `Export-DqixFontMasks.ps1` | See section 2 | yes, indirect | none | none | package directory | font-mask packager |
| `Export-DqixGeometryValidationInputs.ps1` | Joins recovery, transition, cohort and census CSVs | development | none | none | output directory | retire with the geometry line |
| `Export-DqixRomSymbols.ps1` | See section 2 | development | as above | none | symbol package | one call |

The GUI has its own export path: `DqixPreviewExport`, `DqixTextureExport` and `DqixAnimatedExport`
are already C# and are called by the form, not by these scripts.

## 7. Development-only test harness

190 `Test-Dqix*.ps1` suites. They are the gate and the regression record, not application logic.
Compile strategy, measured:

- 74 suites: `Add-Type -Path` with a hand-written `.cs` list (5–6 files each). This is the
  drift-prone set: a new application helper breaks every suite that does not list it.
- 20 suites: dot-source `CompileAll2.ps1` and pass `$DqixCompileExtras`. Self-maintaining.
- 15 suites: a local `$helpers` list that grows one `+=` at a time.
- 93 suites: no compilation at all (JSON, manifests, path rules, fixtures).

Most-compiled helpers: `DqixGraphics.cs` 29, `DqixGpcVerifier.cs` 29, `DqixModelGeometry.cs` 27,
`DqixViewerStartup.cs` 23, `DqixPreviewExport.cs` 23, `DqixModelRaster.cs` 23, `DqixGp2Extractor.cs`
23, `DqixAssetContainers.cs` 23, `DqixAnimatedExport.cs` 23, `DqixTextureEvidence.cs` 22,
`DqixModelResources.cs` 22, `DqixTextureCatalog.cs` 21.

External tools in the suites: FFmpeg in 2 (`Test-DqixMobiclipHeader.ps1` and the WAV playback path),
apicula in 5 (through `DqixModelResources.ConverterSHA256`), none for apicore, ndstool or 7z.

Suites that need input the gate cannot supply: `-RomPath` 5, `viewer-checkpoint.json` 24,
`DQIX_DATA` 14, `-Workspace` 11. The registry classifies 132 as `rom-free`, 45 `real-checkpoint`,
7 `dependency-blocked`, 3 `unverified`, 2 `fresh-rom`, 1 `retired`.

Families: Player 15, Texture 8, Model 8, Symbol 6, Research 6, Monster 6, Viewer 4, Preparation 4,
Rom 3, Release 3, Package 3, Export 3, Sprite 2, Map 2, Font 2, Audio 2, and 110 single-name suites
(2D, AllFilesBrowser, AreaScenes, AssetCoverage*, BundleReadiness, Diagnostics, EndToEndWorkflow,
GameFont, GltfExport, KeyboardEditing, LanguageEvidence, LauncherTimingProbe, MidiExport,
MobiclipHeader, Navigation, Obg*, PreviewExport*, ProtectedInputs, Relocation*, Sseq, TextMenuOrder,
ValidationProcess, Workbench*, WorkspaceRelocation, ZoneObjectResources, and so on).

## 8. Development-only research and evidence collectors

About 45 scripts, none on the shipped path:

- Evidence producers: `Get-DqixTextureCandidates.ps1` (606), `Get-DqixAreaModelManifest.ps1` (261),
  `Get-DqixMonsterModelEvidence.ps1` (236), `Get-DqixRuntimeResourceEvidence.ps1` (135),
  `Get-DqixSpriteLayoutEvidence.ps1` (103), `Get-DqixObgCandidates.ps1` (73),
  `Get-DqixMonsterNamingPilot.ps1` (78), `Get-DqixContext*Evidence20261012.ps1` (three dated files).
- Package builders: `Build-DqixSymbolCandidates.ps1` (333), `Build-DqixSymbolCandidateBanks.ps1`
  (496), `Build-DqixSymbolDiagnostics.ps1` (103), `Build-DqixSymbolLibrary.ps1` (86),
  `Build-DqixContextRefinement20261012.ps1` (223).
- Cohort and review tooling: `Merge-DqixPrivateCohort.ps1` (224), `New-DqixReviewedAdmissionCohort.ps1`
  (172), `New-DqixPrivateGallery.ps1` (146), `New-DqixReleaseReviewPacket.ps1` (105),
  `New-DqixSecondPersonReviewPacket.ps1` (238), `New-DqixViewerCheckpoint.ps1` (229),
  `New-DqixAdditiveCheckpoint.ps1` (65), `New-DqixObgCohort.ps1` (113).
- Measurement and snapshots: `Measure-DqixCandidatePerformance.ps1` (869),
  `Invoke-DqixMonsterAnimationSweep.ps1` (423), `Invoke-DqixModelValidation.ps1` (258),
  `Invoke-DqixLibraryPipeline.ps1` (198), `Snapshot-DqixCoverageBaseline.ps1` (81),
  `New-DqixValidationSnapshot.ps1` (115).
- Wave-2/3 storage wrappers that exist only to load a `.cs` type once: `DqixResearchStore.ps1`,
  `DqixResearchWorkflow.ps1`, `DqixBrowserShellModel.ps1`, `DqixMonsterRelationshipProvider.ps1`,
  `DqixPortableProject.ps1`, `DqixPreparationCache.ps1`.

## 9. What blocks a C# port

Measured on the branch `csharp-migration` (see `docs/workbench/csharp-migration-plan.md`):

- No entry point exists in C#. `Start-DqixTextureViewer.ps1` owns the message loop.
- The application set uses three things that are not in .NET 10: `PSObject` in 5 files,
  `System.Web.Script.Serialization` in 18 files, and `System.Management` in 5 files.
- Every script that compiles helpers carries its own file list; 74 test suites still do.
- The launcher supplies WPF assemblies (`WindowsBase`, `PresentationCore`,
  `WindowsFormsIntegration`) that a project must reference explicitly.
