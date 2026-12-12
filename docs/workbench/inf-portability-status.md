# INF-01 to INF-05 status

Date: 2026-12-12, branch `v1/01-infrastructure`, worktree `dqix-wt/v1-01`.
Every number below was measured on this machine. The command that produced it is named.
`artifacts\` is gitignored; the release receipt is the durable record.

## INF-01 Single executable

Landed in `src/DqixLauncher/Program.cs`, `Build-DqixSingleFile.ps1`,
`Release-DqixSingleFile.ps1` and `src/DqixDesktop/DqixDesktop.csproj`.

- The download is **136,664,064 bytes** (`artifacts\DQIXAssetExplorer.exe`), SHA-256
  `e8ae11d00c32ad1ce67108526d7170e8587a3810185687ef51be9083fe4865d4` for the build of this date.
  It carries the published application, its runtime, Apicula and FFmpeg.
- The workspace is chosen before materialisation: `Main` calls `Workspace(args)`, then
  `Materialise(workspace)`; the payload goes to `<ws>\Runtime\app\<payload hash>` and the tools to
  `<ws>\Runtime\tools`.
- The tools are **verified**: `InstallTools` compares the SHA-256 of the source and the workspace copy
  and replaces only a different file. A copy is written to `.incoming` and moved, so a kill cannot
  leave a half tool at the name the converter rule reads.
- Third-party notices: `FFmpeg-LICENSE.txt`, `FFmpeg-NOTICE.txt` (LGPL), `Apicula-LICENSE.txt`
  (0BSD), `Apicula-SOURCE.txt` (source URL and shipping location), `DotNet-LICENSE.txt` (Microsoft
  .NET Library terms) and `DotNet-THIRD-PARTY-NOTICES.txt` are written beside the download. The tools'
  notices are installed into `Runtime\tools`; the .NET notices are installed into
  `Runtime\tools\dotnet`. Apicula has no source-availability condition; its source URL is still
  supplied. FFmpeg's notice names its source commit.
- `Release-DqixSingleFile.ps1`: exit 0, **23 checks, 0 failed**, guarded start 6.5 s. The guard
  checks the private TEMP and LOCALAPPDATA, the download folder, the workspace tools, APPDATA and the
  user profile.
- `tests\v1-01\Test-DqixSingleFileLaunch.ps1`: **22 checks, 0 failed**, 6.5 s. The first start
  materialises the application and the tools; the second start exits 0, keeps the same application
  folder and adds no second one.
- A second open of the retail prepared build through the one file cannot run on this machine: the
  launcher is denied the write to `Runtime\app\.incoming-<hash>` (the sandbox ACL grants read and
  execute only). This is a limit of this machine, not of the build. The owner's
  `docs\workbench\owner-fresh-machine-test.md` step 5 (second start) covers it. The launcher exits
  **1** and prints one `launcher: The application could not start: ...` line on this failure; the new
  check in `Test-DqixSingleFileLaunch.ps1` proves both. An earlier report of exit 0 was a shell
  measurement error, not a launcher defect.
- Not certified: no fresh-machine test, no Windows 10 test, no offline network trace, and the
  application still materialises nine loose `.cs` files **into the workspace** (the user supplies
  only the one exe). That is the existing model-code identity design, not a user-facing loose file.

## INF-02 Workspace confinement

- Static audit `tests\v1-01\Audit-DqixWrites.ps1`: **125 files**. Classes: 18 `beside-exe` (reads of
  the code directory, not writes), 1 `cache`, 17 `workspace`, 418 `caller-path` (the destination the
  user names), 0 `system-temp`, 0 `appdata`. The root six PowerShell-bound files are not scanned by
  this tool; the desktop copies of the same code are scanned.
- Runtime audit `tests\v1-01\Test-DqixRuntimeWrites.ps1`: **12 checks, 0 failed**. One-file start,
  real `.mods` export through FFmpeg, private empty TEMP/TMP/LOCALAPPDATA, empty working directory,
  install folder hash snapshot, APPDATA and profile snapshots.
- The run wrote **33 files, all under the workspace**: 28 under `Runtime\app\<hash>`, 3 under
  `Runtime\tools`, and 2 under `Exports\movie` (`TD_nouhin_DS_form.mp4`, `player.png`). The private
  TEMP, private LOCALAPPDATA, download folder, install folder and working directory stayed empty.
- A run that writes to the workspace `Roms` folder is refused: the one-file app exits **1** with
  `Export refused ... inside a protected location` and leaves no file. The same app accepts
  `Exports\movie`, which is the exception `ProtectExports` now registers (`AllowFolder`).
- Apicula subprocess `tests\v1-01\Test-DqixApiculaWrites.ps1`: **12 checks, 0 failed**. One real
  `s224a.nsbmd` from `s224a.chr` converted through the one-file app: **19 files, 131,872 bytes**, all
  under `<ws>\Staging\apicula\<id>`, including `s224a.dae`. Private TEMP, private LOCALAPPDATA, the
  current directory, the install folder, APPDATA and the profile were unchanged.
- The `FileSystemWatcher` recorded **0 events**; the before/after SHA-256 and path snapshots are the
  evidence. A watcher count of 0 is not a pass by itself.
- Not proved: the GUI export dialogs, and a machine where the user's TEMP is redirected by policy.
- Texture writers `tests\v1-01\Test-DqixTextureWrites.ps1`: **20 checks, 0 failed**. On the real
  `TEXTURE_LIBRARY` PNG `Characters\02_dec86fc556374544.png`, the app wrote a 160 px thumbnail, a
  derivative copy and a 64 px derivative thumbnail, and exported 5 assets. Every printed path was
  under the workspace, the derivative kept the source SHA-256, and the thumbnail was smaller. A
  junction inside `<ws>\Diagnostics` was refused before a byte was written and its target stayed
  empty. Private TEMP and LOCALAPPDATA, the current directory, the install folder, APPDATA and the
  profile were unchanged. `DqixTextureCatalog.Thumbnail` now calls `DqixExportRules.RequireLocal`, and
  `LibraryStage` and `TextureStage` guard their output roots the same way.
- Not proved: the texture selection export through the window's own button is the same
  `DqixTextureExport.Export` the probe calls, but the button itself was not clicked.

## INF-03 Transactional preparation

Existing, re-run on the retail prepared build:

| Suite | Checks | Result |
| --- | ---: | --- |
| `Test-DqixPreparationTransaction.ps1` | 20 | pass: kill after staging, recovery, receipt tamper, reuse |
| `Test-DqixPreparationLock.ps1` | 9 | pass: two processes, one lock |
| `Test-DqixPreparationRepair.ps1` | 25 | pass: moved build, junction refusal, repair |
| `Test-DqixPreparationGeneration.ps1` | 10 | pass: pointer A survives a refused activation of B; B activates only after its checkpoint appears; A is still on disk |

A failed stage restores the previous output in `PrepareService.RunStage`; the next run reads the
journal in `PreparationTransaction.Recover`. A build name is content-derived, so a changed input is
a new generation, and the activation pointer is written only after every stage succeeds.

The `INCOMPLETE.txt` marker is now deleted **after** activation returns true. A complete build with
no checkpoint is not activated and keeps its marker, so it cannot look finished while no pointer
names it. The generation test proves the pointer bytes stay on A when B has no checkpoint, and that
B becomes the pointer only after its checkpoint exists.

Cancellation through the app's token is now measured (see **Cancellation** below): a preparation
stopped 0 ms after the request and left no file. Not tested: interrupted dependency extraction, and a
full prepare that fails after some stages in the same build folder. The
per-stage transaction does not make a new generation for every attempt; a later failure in the same
build folder leaves that build marked incomplete even though another complete generation may exist.
The generation test covers the pointer rule, not that full prepare scenario.

Requested generation scenarios and the evidence that covers each:

| Scenario | Evidence |
| --- | --- |
| cancellation | `tests\v1-01\Test-DqixCancelSweep.ps1`: preparation stopped 0 ms after the request, 0 files left |
| forced termination | `Test-DqixPreparationTransaction.ps1`: kill after staging, recovery |
| failed stage replacement | `Test-DqixPreparationTransaction.ps1`: restore previous output |
| corrupted receipts | `Test-DqixPreparationTransaction.ps1`: receipt tamper is refused |
| interrupted extraction | **not tested** |
| concurrent preparation | `Test-DqixPreparationLock.ps1`: two processes, one lock |
| relocation | `Test-DqixPreparationRepair.ps1`: moved build, repair |
| failed activation | `Test-DqixPreparationGeneration.ps1`: B without a checkpoint is refused, pointer stays A |
| recovery | `Test-DqixPreparationTransaction.ps1` and `Test-DqixPreparationRepair.ps1` |

## INF-04 Archive compatibility

Landed in `src/DqixDesktop/DqixModelResources.cs` (`DqixArchiveView`) and proved by
`tests\v1-01\Test-DqixArchiveReaders.ps1`: **28 checks, 0 failed**; the full tree by
`tests\v1-01\Test-DqixArchiveCensus.ps1`: **9 checks, 0 failed**.

| Case | Evidence |
| --- | --- |
| PAC, 80-byte record, stored name | `bg_qm.pac`: 3 members, 3 named, `qtl_01.bncg` |
| PAC terminator and step | the same reader refuses data after the marker and a bad step |
| `.dat` that is a PAC | `battleaction.dat`: 53 members, `sp009.bact` |
| Count+offset variant | `tdata_fr.pac` from `tdata.gp2`: 17 entries |
| Prefixed GPC1 | `ev99_liner.gp1`: 2 members, each a NARC |
| Valid empty GPC2 | `D06G0.gp2`: 0 members, no refusal |
| Nested NARC | `btarc.nsarc` member `eb0420.chr` is a NARC with `eb0420.nsbtp` |
| NARC member names | `s224a.chr`: 4 members, 4 named |
| Shift-JIS PAC name | a synthetic PAC with a three-character Japanese name reads as one named member; the reader re-encodes the name and refuses a changed byte |
| No overwrite | a second member write to the same name is refused and the first hash is kept |

Full census, `-ArchiveCensus` over the prepared `UNPACKED` tree: **5,926 candidate containers**
read, **78,820 members**, **78,820 named**, **11,166 compressed members decoded**, **9,930
animation members**, **8 non-ASCII member names**, **0 refusals**. By kind: NARC 4,129, GPC2 1,671,
PAC 126. Every PAC terminator and step, every NARC block and every GPC2 member passed the reader's
checks; a refusal would have been printed with its path and cause. The tree has no file-level GPC1;
the prefixed GPC1 case is the reader test's `ev99_liner.gp1` (2 members, both NARC).

## INF-05 Export safety

- `DqixExportRules` now resolves every destination with a reparse-point walk (`Local`) before the
  protected-root check. A junction, symbolic link or mount point in any existing part is refused.
- `Test-DqixExportBasket.ps1`: **90 checks, 0 failed**, including a file and a basket through a
  junction, collision-safe commit, cancellation cleanup, manifest pins and recovery. Three checks
  prove that `<workspace>\Exports` is accepted while `<workspace>\Roms` and a `..` path back into it
  are refused.
- `ProtectExports` now registers `<workspace>\Exports` with `AllowFolder` before it protects the
  workspace, so the contract's export folder is usable and every other managed folder stays
  protected. The one-file app was run against `Roms`: exit 1, refusal, no file.
- Per-family matrix `tests\v1-01\Test-DqixExportFamilies.ps1`: **25 checks, 0 failed**. Package,
  animation, map, model/glTF, movie, audio and font each refused a junction destination and left its
  target empty; a normal new folder under `Exports` was accepted for the package and for the model,
  and both wrote files. The texture writer is covered separately by
  `tests\v1-01\Test-DqixTextureWrites.ps1` (junction refused, thumbnail and derivative inside the
  workspace). Runtime caches, indexes, settings and logs are covered by the static and runtime write
  audits.

## Cancellation

`-CancelSweep` and `tests\v1-01\Test-DqixCancelSweep.ps1`: **75 checks, 0 failed** on the last clean
run and on the loaded run (eight CPU loops). Each operation is asked to stop; the acknowledgement is the measured time from the request to
the operation's own stop.

| Operation | Acknowledgement (ms) | Files before | Files after |
| --- | ---: | ---: | ---: |
| catalog build | 46 to 549; **known limit** | 0 | 0 |
| preparation | 0 to 1 | 0 | 0 |
| extraction (Apicula child) | 81 to 162; 198 under load | 0 | 0 |
| video conversion (FFmpeg child) | 18 to 37 | 0 | 0 |
| texture export | 2 to 17 | 0 | 0 |
| gameplay export | 11 to 69 | 0 | 0 |
| audio WAV render | 194 | 0 | 0 |
| glTF export | 1 to 22 | 0 | 0 |
| font mask package | 9 to 27 | 0 | 0 |
| package member copy | 3 to 12 | 0 | 0 |
| map writer (CLI path) | 8 to 17 | 0 | 0 |
| model decode | completed in 119 to 158 | 0 | 0 |
| texture decode | completed in 33 to 67 | 0 | 0 |
| thumbnail | completed in 12 to 14 | 0 | 0 |

Every cancelled operation stopped within 250 ms and left no data file, except the catalog walk. The
probe prints the file count before the work and after it, so "no partial file" is a comparison of two
listings. The sweep removes its own staging and export folders.

The catalog walk is the one **known limit**. `Directory.EnumerateFiles` on Windows cannot be
interrupted inside one call, so the token is seen only when the call returns. The probe prints
`OVER|catalog|<ms>|above 250 ms` and a `WORST|<operation>|<ms>` line for every operation, so the value
is recorded, not hidden. The worst measured value on this machine is **684 ms**, in a run with eight
CPU load loops; clean runs measured 46 to 549 ms. A stop above 250 ms for any other operation fails
the test.

FFmpeg stop: the export no longer blocks in `ReadToEnd` and no longer waits for the child. It polls
`WaitForExit(25)`, kills FFmpeg on a stop and throws at once. A deliberate loaded run (eight CPU
loops) measured the video stop at **13 ms**; the previous 632 ms defect is gone.

The Apicula stop no longer waits for the child. It kills the converter, retries the delete of its
fresh output for at most 500 ms, and returns as soon as the files are gone. The loaded run measured
**198 ms**, below 250 ms. If the child cannot be killed at once, the operating system has not yet
released a file it holds; the bounded retry then returns with that file still on disk, and the
sweep would print a non-zero file count.

New tokens in this cycle: `DqixSequenceAudio.RenderFullWav(..., token)` checks each track and every
4096 samples; `DqixGltfExport.Export(..., token)` checks each shape and each animation and deletes a
fresh output folder; `DqixFontMaskExtractor.WritePackage(..., token)` checks each glyph and deletes
the package; `DqixAllFiles.CopyVerified(..., token)` checks each buffer and deletes the part file.
Each has one measured acknowledgement above and left 0 files.

Texture stop rule: **a stop leaves no asset files; the report stays**. A stopped selection export
deletes every other file and every empty folder, and keeps only `export-report.json` as the record.
The probe prints `NOTE|texture-export|a stop leaves no asset files; the report stays` and
`CHECK|texture-export|report-only`; the test requires both. The rule is implemented in
`DqixTextureExport.Export` with `DeleteEmptyFolders`.

The CLI map writer is now called from the sweep: `-MapId` runs `DqixMapGeometryExport.Export` with
the probe's token, and a stop deletes its fresh folder. It measured 8 to 17 ms and left 0 files. No
operation is printed as a gap.

## Gate

`Test-DqixPublicReadiness.ps1 -KeepGoing` ran all **129** suites: **116 passed, 13 failed**.
`DqixModelResources.cs` matches its compiled copy with **0 differing lines** (the 8 hunks were copied
from `src\DqixDesktop`; both use pre-declared locals because Windows PowerShell 5.1 compiles the
root copy with an older C# compiler). `DqixTextureExport.cs` keeps the stop cleanup in both copies.

`DqixTextureViewer.cs` is a **named divergence**, not a copy and not a waiver. Its reviewed record
now holds the **9** added lines, each with the commit that added it and a short reason
(`UpdateShellPanelControls` and `exportGltfMenuItem` from `7ced6b7`, `playerPreviewIndexLoaded` from
`d8dca20`, `cancelLoad` and `Loaded` from `6a108b6`, the symbol browser lines from `adff788`). The
suite passes only when every named line is present and the whole difference still hashes to
`691c5f97…`; it is **2029 lines in 88 hunks**, and the note keeps the earlier **2020 in 86**.

Four real failures were fixed and rerun green: `Test-DqixWorkers.ps1` (a finished export now has four
entries: three files and `basket.json`) and `Test-DqixViewerCheckpoint.ps1`, `Test-DqixRomCheckpoint.ps1`,
`Test-DqixTextureLibrary.ps1` (each compiled `DqixTextureCatalog.cs` without the
`DqixExportRules.cs` it now calls; every standalone catalog compile got the missing source).

Nine suites still fail in this worktree because their input is ROM-derived and absent here:
`Test-DqixFontSealedExport.ps1` and `Test-DqixPreviewBackground.ps1` (`FONT_MASK_LIBRARY`),
`Test-DqixGpcVerifier.ps1` (`UNPACKED\data\data\effect\ev99_liner.gp1`),
`Test-DqixOverlayEvidence.ps1` (`UNPACKED\y9.bin`), `Test-DqixTextureEvidence.ps1` (a sprite file),
`Test-DqixLanguageEvidence.ps1` (a CSV), `Test-DqixDarkMode.ps1` (Apicula beside the build),
`Test-DqixPlayerPreviewRealSample.ps1` (mesh manifest) and
`Test-DqixPlayerPreviewWorkspaceInventory.ps1` (`inventory-index.json`). They are not passes, and this
worktree did not verify them.

## Reproduce

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-DqixSingleFile.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Release-DqixSingleFile.ps1 -SkipBuild
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixRuntimeWrites.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixArchiveReaders.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixArchiveCensus.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixApiculaWrites.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixExportBasket.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixExportFamilies.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixTextureWrites.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixCancelSweep.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixPreparationGeneration.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixPreparationTransaction.ps1 -PreparedBuild <build>
```
