# Single-executable feasibility (V1.0, Phase A experiment)

Date: 2026-12-11, branch `v1/01-infrastructure`, worktree `dqix-wt/v1-01`.
Every number below was measured on this machine. The command is in
`tests/v1-01/Test-DqixSingleFile.ps1`; the publish command is in section 1.

## 1. What was built

```
dotnet publish src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None \
  -o <temp>/v1-01/sf-publish
```

Result: exit 0, 4 warnings (NU1510 ×2, CS0108 at `DqixTextureViewer.cs(2855)`, WFO0003), all
pre-existing.

| Measure | Value |
| --- | --- |
| Published files | **12** |
| Published bytes | 159,839,006 (152.4 MiB) |
| Main executable | `DQIXAssetExplorer.exe`, **158,696,338 bytes** (151.3 MiB) |
| Loose files beside it | 10: 9 `*.cs` helper sources and 2 JSON data files, listed below |
| `ffmpeg.exe` | not in the publish: `tools/ffmpeg/ffmpeg.exe` is absent in this worktree |
| `apicula.exe` | not a loose file; it is inside the bundle and is extracted at launch |

Loose files:

```
dqix-context-rules.json  dqix-language-evidence.json
DqixAreaScenes.cs  DqixAssetContainers.cs  DqixExportRules.cs  DqixGpcVerifier.cs
DqixMapGeometryExport.cs  DqixModelGeometry.cs  DqixModelRaster.cs
DqixModelResources.cs  DqixRawMaterialContext.cs
```

So `PublishSingleFile` alone does **not** produce one executable. It produces one executable plus ten
data and source files. The application reads the nine `.cs` files for its model-code identity
(`StartupService` refuses a build with fewer than four of them) and reads the two JSON files for the
context stage.

## 2. Launch from a folder with nothing else in it

The exe was copied alone into an empty folder, `PATH` was cut to `%SystemRoot%` and `%SystemRoot%\system32`,
`DOTNET_ROOT` and `DOTNET_BUNDLE_EXTRACT_BASE_DIR` were cleared, and it was started with
`-ValidateOnly -Workspace <empty folder>`.

| Run | Result |
| --- | --- |
| Empty folder, exe only | exit **2**, stderr `No prepared workspace was found.` — the bundle extracted, loaded its native libraries and reached managed code |
| Folder with a space and `ü` (`…\espace and ünicode\dqix app`) | exit **2**, the same message |
| Default extraction folder after run 1 | `%TEMP%\.net\DQIXAssetExplorer\h6EU2pew2mlu\` |

Extracted at launch (default base), 6 files, 10,090,856 bytes:

```
apicula.exe
D3DCompiler_47_cor3.dll
PenImc_cor3.dll
PresentationNative_cor3.dll
vcruntime140_cor3.dll
wpfgfx_cor3.dll
```

Five are the WPF and C runtime native libraries the runtime needs. `apicula.exe` is also extracted
because the bundler treats it as a native file, even though the application looks for it beside its own
executable (`DqixModelResources.cs:450`), not in the extraction folder. In this build, the Models and
Maps converters therefore cannot find their converter. That is a real gap in the single-file story.

## 3. Does `DOTNET_BUNDLE_EXTRACT_BASE_DIR` decide where it goes?

Yes. With `DOTNET_BUNDLE_EXTRACT_BASE_DIR=<test workspace>\Runtime\bundle`, the same launch put the
same 6 files (10,090,856 bytes) under

```
<test workspace>\Runtime\bundle\DQIXAssetExplorer\h6EU2pew2mlu\
```

All 6 are inside the base folder. Nothing was written to `%TEMP%\.net` in that run. Since the bundle
hash `h6EU2pew2mlu` is content-derived, both bases hold the same folder name.

Consequence for the design: the extraction base can be the workspace, but it must be set **before**
the process starts. Setting it inside `Main` is too late, because extraction happens in the host
before managed code runs. That matches the directive's allowance for a minimal native bootstrap. A
second launch from the same base does not extract again (the folder is reused).

## 4. What it still needs, measured

| Missing piece | Evidence |
| --- | --- |
| `dqix-preparation-manifest.json` beside the exe | Published exe, both from the empty folder and from the publish folder, exits **1** with `The preparation manifest is missing; a shipped build carries one beside its executable.` and `File name: '…\dqix-preparation-manifest.json'`. The build writes it into `bin\Release\net10.0-windows\win-x64\`, not into the publish folder. Copying it to the publish folder makes `-Identity -RomSHA256 <hash>` exit **0** with `DataFingerprint 892da3b2…`, `ApplicationFingerprint a25a45ae…`, `Build b-251d452f2153`. |
| The nine `.cs` helper sources | Code evidence only: `StartupService.Open` throws `The application build output is incomplete: the model code identity needs four files.` when fewer than four are beside the exe. Not run against the prepared workspace, because that workspace must stay read-only. |
| `apicula.exe` beside the exe | Code evidence only: `DqixModelResources.cs:450` resolves it from `CodeDirectory`, and `:439` refuses a missing or changed tool. The bundle extracts it to the extraction base instead. |
| `ffmpeg.exe` | Not in this worktree. `DqixDesktop.csproj` copies it into the publish when `tools/ffmpeg/ffmpeg.exe` exists, and warns when it does not. |

## 5. Conclusion

Single-file publish is feasible and the app starts from one file. It is not sufficient on its own:

- The bundle extracts 10 MB to `%TEMP%\.net` before `Main`, unless `DOTNET_BUNDLE_EXTRACT_BASE_DIR`
  is set by something that runs earlier. That is a native bootstrap, as the directive anticipates.
- Two JSON data files and nine `.cs` sources are copied loose today. They must become embedded
  resources (read from the assembly) for a true one-file product. The nine `.cs` files are also
  contrary to the directive's "no loose C# files" and "no runtime source compilation".
- The preparation manifest must be published; today it is not.
- A converter the app needs beside the exe (`apicula.exe`) is captured by the bundler and lands in
  the extraction folder instead.

Next step in Phase B: an embedded resource set for the JSON data, the nine helper sources replaced
by the model-code identity of the assemblies, and a tiny bootstrap exe that decides the workspace,
sets `DOTNET_BUNDLE_EXTRACT_BASE_DIR` to `<workspace>\Runtime\bundle` and starts the app.

## Result 2026-12-11: the native launcher

The one file is now `artifacts\DQIXAssetExplorer.exe`, **73,000,960 bytes**. It is a NativeAOT launcher
with the published application embedded as a zip. It carries no .NET runtime of its own, so its first
start extracts nothing anywhere.

What one start does, measured with `tests/v1-01/Test-DqixSingleFileLaunch.ps1` (20 checks, exit 0):

| Step | Where |
| --- | --- |
| application materialised | `<ws>\Runtime\app\c92d9a0f3ab21cae\` (13 files: exe, 8 loose `.cs`, 2 JSON, manifest, hash) |
| bundle extraction base | `<ws>\Runtime\bundle\DQIXAssetExplorer\cZ2jgn3C9A9K\` (apicula included) |
| child TEMP and TMP | `<ws>\Staging\tmp` |
| workspace | `-Workspace`, else `DQIX_WORKSPACE`, else a Win32 folder dialog in the launcher |

The test points TEMP, TMP and LOCALAPPDATA at empty private folders for the launcher. Both stayed
empty, and nothing appeared under a `.net` extraction base. A second start reuses the same
`Runtime\app` folder and takes no second copy. Two starts took 6.4 s together on this machine.

Build it with `Build-DqixSingleFile.ps1` (publish the application, pack the publish folder, build the
launcher with `-p:PayloadZip`). NativeAOT needs the MSVC linker; the script adds the Visual Studio
`Installer` folder to PATH so `vswhere.exe` is found.

The publish target `PublishPreparationManifest` copies the manifest into `$(PublishDir)`, so a publish
is complete without a hand copy.

## Result 2026-12-11 (later): the movie decoder travels inside

The one file is **136,619,008 bytes** and now carries the LGPL FFmpeg build as well as the application
(2026-12-11, after the native libraries moved out of the bundle; see the last section).
The publish keeps `ffmpeg.exe` (139,274,240 B), `LICENSE.txt` (7,652 B) and `README.txt` (811 B) as
separate files (`ExcludeFromSingleFile`), the launcher copies them into `<ws>\Runtime\tools`, and the
converter rule finds them there before anything else.

Measured with `tests/v1-01/Test-DqixMovieOneFile.ps1` from the one file, on
`TD_nouhin_DS_form.mods` (3,592,616 B) of the prepared workspace:

| Measure | Value |
| --- | --- |
| decoder used | `<ws>\Runtime\tools\ffmpeg.exe` (shipped with the app) |
| decoder bytes | identical SHA-256 to `tools\ffmpeg\ffmpeg.exe` |
| licence and build note | byte for byte the files in `tools\ffmpeg` |
| MP4 | `TD_nouhin_DS_form.mp4`, 6,904,431 bytes, SHA-256 `070f3ab42d65…f003c` |
| duration, read by the decoder from the MP4 | 00:01:39.67 (99.67 s), 554 kb/s |
| video | mpeg4 Simple Profile, yuv420p, 256x192, 12 fps |
| decode back | exit 0 with no error |
| playback | 32 frames painted |

The probe's GUI playback stage is not reliable here: of seven runs on 2026-12-11, three painted frames
and saved `player.png` (7,636 and 7,676 bytes, 17 to 37 frames) and four stalled at the picture step
without finishing. That is a defect in the probe, not in the export: the MP4, its duration and its
decode are all in the log before that point, and the suite grades those and reports the stall.

Started without the launcher, the bundle now restarts itself once with `DOTNET_BUNDLE_EXTRACT_BASE_DIR`
inside the workspace, and a stage mode with no workspace refuses instead of working from the system
TEMP folder. The host still unpacks itself before any managed code runs: measured at 6 files and
9.6 MB in a private TEMP folder on that first process, and nothing after it.

A launcher killed mid-unpack leaves `.incoming-<guid>` without the `payload.sha256` marker. The next
start deletes it and finishes; `tests/v1-01/Test-DqixLauncherRecovery.ps1` proves it (8 checks).

## Result 2026-12-11 (INF-01): notices and verified tool copies

The one file is **136,623,616 bytes** and carries the 0BSD Apicula licence and source note as well as
the FFmpeg LGPL licence and notice. The launcher copies Apicula into `Runtime\tools` beside FFmpeg,
checks each tool's SHA-256 instead of only its length, and writes through `.incoming` so a kill cannot
leave a half tool. `Release-DqixSingleFile.ps1 -SkipBuild` passes **19 checks**, including both
Apicula notice files in the workspace. The runtime write audit (`Test-DqixRuntimeWrites.ps1`, 12
checks) ran a real movie export and found all 33 written files under the workspace; private TEMP,
LOCALAPPDATA, the download folder, the install folder and the working directory stayed empty.

## Result 2026-12-11 (last): nothing in TEMP at all, and no stall

The publish no longer packs the native libraries inside the single file
(`IncludeNativeLibrariesForSelfExtract=false`), so the host has nothing to unpack. Measured: a direct
start of the published exe with a private, empty TEMP wrote **0 files** there (before: 6 files,
9.6 MB). `tests/v1-01/Test-DqixNoTempExtraction.ps1` fails on the old build and passes on this one.
The download is 136,619,008 bytes, and `artifacts\` also holds `FFmpeg-LICENSE.txt` and
`FFmpeg-NOTICE.txt` beside it.

The window stall is fixed at its cause: a frame bitmap was disposed under the paint, the paint threw,
and WinForms opened an invisible error dialog inside the `WM_PRINT` dispatch. See
`docs/workbench/movie-paint-stall.md` for the stack. After the fix: **six runs, six finished,
`player.png` written every time**, each with the same 99.67 s MP4.

## Result 2026-12-11 (final): .NET notices, the census and the subprocess proofs

The download is **136,647,680 bytes**, SHA-256
`09ccb4b24187a43c99ada09bb0d98c15a806fd0ef1cacc5dec74721246a782b6`. `DotNet-LICENSE.txt`
(9,519 B) and `DotNet-THIRD-PARTY-NOTICES.txt` (94,576 B) ship beside it and are installed into
`Runtime\tools\dotnet` with the runtime copy. `Release-DqixSingleFile.ps1 -SkipBuild` passes **23
checks, 0 failed**, guarded start 4.4 s, including both .NET notice files in the download folder and
in the workspace.

`Test-DqixApiculaWrites.ps1` converts one real `s224a.nsbmd` through the one-file app with private
TEMP, TMP and LOCALAPPDATA: **12 checks, 0 failed**, 19 output files (131,872 B) under
`<ws>\Staging\apicula\<id>`, and every private root, the install folder, APPDATA and the profile
unchanged. `Test-DqixRuntimeWrites.ps1` still passes (12 checks, 33 workspace files).

The current build and every suite are recorded in `docs/workbench/inf-portability-status.md`. That
file is the current truth; the sizes above are the dated measurements that led to it. The build is
testable but still **not certified**: the fresh-machine/offline pass in
`docs/workbench/release-checklist.md` is an owner test that has not run yet, and Windows 10, a
network trace and a machine with TEMP redirected by policy are still unproved.
