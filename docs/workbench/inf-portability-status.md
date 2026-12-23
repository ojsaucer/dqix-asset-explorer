# INF-01 to INF-05 status

Date: 2026-12-11, branch `v1/01-infrastructure`, worktree `dqix-wt/v1-01`.
Every number below was measured on this machine. The command that produced it is named.
`artifacts\` is gitignored; the release receipt is the durable record.

## INF-01 Single executable

Landed in `src/DqixLauncher/Program.cs`, `Build-DqixSingleFile.ps1`,
`Release-DqixSingleFile.ps1` and `src/DqixDesktop/DqixDesktop.csproj`.

- The download is **136,647,680 bytes** (`artifacts\DQIXAssetExplorer.exe`), SHA-256
  `09ccb4b24187a43c99ada09bb0d98c15a806fd0ef1cacc5dec74721246a782b6` for the build of this date.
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
- `Release-DqixSingleFile.ps1 -SkipBuild`: exit 0, **23 checks, 0 failed**, guarded start 4.4 s.
  The guard checks the private TEMP and LOCALAPPDATA, the download folder, the workspace tools,
  APPDATA and the user profile.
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

Not tested: cancellation through the app's token (the tests kill the process), interrupted
dependency extraction, and a full prepare that fails after some stages in the same build folder. The
per-stage transaction does not make a new generation for every attempt; a later failure in the same
build folder leaves that build marked incomplete even though another complete generation may exist.
The generation test covers the pointer rule, not that full prepare scenario.

Requested generation scenarios and the evidence that covers each:

| Scenario | Evidence |
| --- | --- |
| cancellation | **not tested**: the tests kill the process, they do not cancel the token |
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
  and both wrote files. Texture is not in that matrix; its destination uses `RequireNewFile` but was
  not junction-tested. Runtime caches, indexes, settings and logs are covered by the static and
  runtime write audits, not by a per-writer junction test.

## Reproduce

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-DqixSingleFile.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Release-DqixSingleFile.ps1 -SkipBuild
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixRuntimeWrites.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixArchiveReaders.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixArchiveCensus.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixApiculaWrites.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixExportBasket.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixExportFamilies.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixPreparationGeneration.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixPreparationTransaction.ps1 -PreparedBuild <build>
```
