# INF-01 to INF-05 status

Date: 2026-12-11, branch `v1/01-infrastructure`, worktree `dqix-wt/v1-01`.
Every number below was measured on this machine. The command that produced it is named.
`artifacts\` is gitignored; the release receipt is the durable record.

## INF-01 Single executable

Landed in `src/DqixLauncher/Program.cs`, `Build-DqixSingleFile.ps1`,
`Release-DqixSingleFile.ps1` and `src/DqixDesktop/DqixDesktop.csproj`.

- The download is **136,623,616 bytes** (`artifacts\DQIXAssetExplorer.exe`), SHA-256
  `4045d3afd282d9548933c3383ca89bc56ede50546aa1c18bcc08f546f6141c10` for the build of this date.
  It carries the published application, its runtime, Apicula and FFmpeg.
- The workspace is chosen before materialisation: `Main` calls `Workspace(args)`, then
  `Materialise(workspace)`; the payload goes to `<ws>\Runtime\app\<payload hash>` and the tools to
  `<ws>\Runtime\tools`.
- The tools are **verified**: `InstallTools` compares the SHA-256 of the source and the workspace copy
  and replaces only a different file. A copy is written to `.incoming` and moved, so a kill cannot
  leave a half tool at the name the converter rule reads.
- Third-party notices: `FFmpeg-LICENSE.txt`, `FFmpeg-NOTICE.txt` (LGPL), `Apicula-LICENSE.txt`
  (0BSD) and `Apicula-SOURCE.txt` (source URL and shipping location) are written beside the download
  and installed into `Runtime\tools` with the tools. Apicula has no source-availability condition;
  its source URL is still supplied.
- `Release-DqixSingleFile.ps1 -SkipBuild`: exit 0, **19 checks, 0 failed**, guarded start 3.2 s.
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
- The `FileSystemWatcher` recorded **0 events**; the before/after SHA-256 and path snapshots are the
  evidence. A watcher count of 0 is not a pass by itself.
- Not proved: an Apicula model conversion (the movie export is the only subprocess exercised), the
  GUI export dialogs, and a machine where the user's TEMP is redirected by policy.

## INF-03 Transactional preparation

Existing, re-run on the retail prepared build:

| Suite | Checks | Result |
| --- | ---: | --- |
| `Test-DqixPreparationTransaction.ps1` | 20 | pass: kill after staging, recovery, receipt tamper, reuse |
| `Test-DqixPreparationLock.ps1` | 9 | pass: two processes, one lock |
| `Test-DqixPreparationRepair.ps1` | 25 | pass: moved build, junction refusal, repair |

A failed stage restores the previous output in `PrepareService.RunStage`; the next run reads the
journal in `PreparationTransaction.Recover`. A build name is content-derived, so a changed input is
a new generation, and the activation pointer is written only after every stage succeeds.

The `INCOMPLETE.txt` marker is now deleted **after** activation returns true. A complete build with
no checkpoint is not activated and keeps its marker, so it cannot look finished while no pointer
names it. This ordering change compiles and the existing transaction suite still passes; it has no
dedicated failed-activation test, so it is implemented, not verified.

Not tested: cancellation through the app's token (the tests kill the process), interrupted
dependency extraction, failed activation at the pointer, and a whole-generation test that opens the
old checkpoint after a later stage fails. These are gaps, not passes. The per-stage transaction does
not make a new generation for every attempt; a later failure in the same build folder leaves that
build marked incomplete even though another complete generation may exist.

## INF-04 Archive compatibility

Landed in `src/DqixDesktop/DqixModelResources.cs` (`DqixArchiveView`) and proved by
`tests\v1-01\Test-DqixArchiveReaders.ps1`: **28 checks, 0 failed**.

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

Not proved by this suite: a real file whose PAC name bytes are non-ASCII (the sampled files hold
ASCII names), the full 342-chain / 1,471-member / 478-animation corpus, and compressed animation
wrappers as a corpus. `DqixArchiveView` decodes LZ10 members and the existing animation reader
parses BCA0/BTA0/BTP0/BMA0, but no corpus count was run here.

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
- The basket is the shared contract for gameplay, package and animation exports. A per-exporter
  matrix (texture, model/gltf, map, audio, movie, font) is not complete: `DqixTextureExport` and
  `DqixModelResources` write one file through `RequireNewFile`, while some multi-file writers create
  their own destination. Those need the same junction test one by one.

## Reproduce

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-DqixSingleFile.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Release-DqixSingleFile.ps1 -SkipBuild
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixRuntimeWrites.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixArchiveReaders.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixExportBasket.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixPreparationTransaction.ps1 -PreparedBuild <build>
```
