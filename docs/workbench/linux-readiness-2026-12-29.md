# Linux readiness audit — 2026-12-29

Scope: `release/v1.0-integration` at `ba18be7` (1,783 tracked files) and `work/agent3-avalonia-ui-2026-12-29` at `4754f51` (1,787 tracked files) for the new Avalonia shell and its publish script. A3 is based on `b244752`; A3-only findings are labelled "A3 branch". Agent 4 changes in this turn are documentation only.

No Linux or macOS build, launch, render, export or gate was run. Facts below are from source inspection of `git archive` snapshots. Scratch snapshots and full grep hits: `J:/dqix-agent4-linux-2026-12-29` (`release/`, `a3/`; full 470-line environment-reference list in `env-refs.txt`).

## 0. Short answer

- The Windows app does not build, launch, render or export on Linux or macOS unchanged. It targets `net10.0-windows`, uses WinForms, WPF and `System.Drawing`, P/Invokes Windows DLLs, and ships Windows tools and a Windows launcher.
- No Linux or macOS runner exists: GitLab uses `windows` runner tags and `powershell.exe`; GitHub Actions uses `windows-latest`. `ci/build-linux-portable.sh` is an unexecuted, unreferenced Windows cross-build script and stops at the preparation-manifest step.
- The GPU path in the code uses **OpenGL through WGL and `opengl32.dll`**, not a Direct3D API. No `D3DImage`, `Direct3D`, `D3D11`, `D3D9` or `dxgi` call exists in release or A3 source. WPF itself is Windows-only and uses Direct3D for composition on Windows; there is no explicit Direct3D interop in this code.
- No Windows Registry read was found. `Registry` in `scripts/DqixPreparationStages.ps1` is an in-memory metadata map, not the Windows Registry.
- `src/DqixRendering` is the one product library that is platform-neutral by source and target (`net10.0`). It was not built on Linux; that needs a test.

## 1. Build and CI dependencies

| Scope | Dependency with file and line | What breaks on Linux/macOS | Smallest change |
| --- | --- | --- | --- |
| Build / app | `src/DqixDesktop/DqixDesktop.csproj:14-17` (`OutputType WinExe`, `TargetFramework net10.0-windows`, `UseWindowsForms`, `UseWPF`), `:31` `app.manifest` | build, launch, render, export | Add a separate cross-platform `net10.0` app project and keep this Windows project for the WinForms shell. |
| Build / manifest | `src/DqixDesktop/DqixDesktop.csproj:189-192` runs `$(TargetPath)` after build; `ci/build-linux-portable.sh:76-79` stops when the manifest is absent | build, publish | Generate `dqix-preparation-manifest.json` with a cross-platform generator instead of running the built app. |
| Build / tools | `src/DqixDesktop/DqixDesktop.csproj:80,85-89,170-179` requires `apicula-latest-windows/apicula.exe` and `tools/ffmpeg/ffmpeg.exe` | build, decode, render, export (preparation and converters) | Ship per-OS converter and FFmpeg binaries and resolve their OS-specific names at runtime. |
| Build / publish scripts | `scripts/Build-DqixSingleFile.ps1:15,18,31,39,51`; `scripts/Publish-DqixSingleFile.ps1:2,4,7,21-22,27`; `scripts/Build-DqixRelease.ps1:39,51`; `scripts/Build-DqixBundle.ps1:20,30`; `scripts/Release-DqixSingleFile.ps1:72-100`; `ci/Run-DqixPipeline.ps1:324` | build, package, verify | Take RID/OS as a parameter, call `dotnet` from `PATH`, and use platform launchers and paths. |
| Build / helper compile | `scripts/CompileAll2.ps1:132`; `scripts/DqixHostCompile.ps1:45-48`; `scripts/Initialize-DqixSymbolsHelpers.ps1:139-142`; `scripts/Initialize-DqixValidationSnapshot.ps1:63-66`; `scripts/Initialize-DqixViewerStartup.ps1:68-73`; `scripts/Invoke-DqixMonsterAnimationSweep.ps1:210-211`; `scripts/Audit-DqixRetainedGeometry.ps1:29` | build, gate only | Compile the shared C# helpers as a normal `net10.0` project and load that assembly from PowerShell 7 on every OS. |
| Build / toolchain | `ci/Get-DqixToolchain.ps1:48,62,75-87`; `.github/workflows/release.yml:48-80,132`; `ci/build-linux-portable.sh:12-16,48-57` | build, package | Fetch an OS-specific FFmpeg archive and use a portable tool cache path instead of `C:\ci\toolcache`. |
| CI / runners | `.gitlab-ci.yml:96-101,110,128,142-143,171,213,262-266,311` (`tags: windows`, all jobs call `powershell.exe`); `.github/workflows/test.yml:9,13-14`; `.github/workflows/release.yml:28,45,86,90,96,156` | gate only, build, package | Add Linux and macOS runners with `pwsh` jobs and split the platform-specific jobs. |
| CI / Linux record | `ci/build-linux-portable.sh:2-6,67,70,78-79,84-95`; `.gitlab-ci.yml:290-292` says the optional job was dropped and no job calls it | build, publish (not a Linux app build) | Make a real Linux build and publish job for a Linux target, or label this script as a Windows cross-build proof only. |
| Build / launcher | `src/DqixLauncher/DqixLauncher.csproj:3-4,10,12` (`WinExe`, `PublishAot`, `RuntimeIdentifier win-x64`) | build, launch | Add per-RID launchers or one cross-platform launcher and publish for each RID. |
| A3 branch / Avalonia | `src/DqixAvalonia/DqixAvalonia.csproj:3-4,10,13,20` (`net10.0-windows`, Windows manifest and icon, `ProjectReference` to `DqixDesktop.csproj`) | build, launch | Retarget the Avalonia project to `net10.0` and reference a cross-platform core project, not the Windows desktop project. |
| A3 branch / publish | `scripts/Publish-DqixAvaloniaPortable.ps1:2,8,10,30,35,37,41,51,54,64` (`C:\ci\artifacts`, `C:\Program Files (x86)`, `win-x64`, `.exe`, `apicula-latest-windows`) | build, package | Parameterize output, RID, binary names and converter path per OS. |

## 2. Runtime app dependencies

### 2.1 UI frameworks and imaging

| Scope | Dependency with file and line | What breaks on Linux/macOS | Smallest change |
| --- | --- | --- | --- |
| App | WinForms in 30 C# files (Appendix A1), including `src/DqixDesktop/Program.cs:10`, `DqixTextureViewer.cs:16`, `DqixModelResources.cs:8397`, `Data/DqixGameplayData.cs:30`, `Models/DqixModelPreview.cs:28`; `DqixDesktop.csproj:16` | build, launch, render, export | Move UI to Avalonia; keep WinForms only in the Windows shell. |
| App | WPF and `System.Windows.Media.Media3D` in 15 C# files (Appendix A3), including `Models/DqixModelPreview.cs:26-38,819,3731-3755,4288-4330`; `DqixDesktop.csproj:17` | build, launch, decode, render (model, map and player code use WPF types) | Replace model math `Point3D`/`Vector3D`/`Matrix3D` with `System.Numerics` or local structs; move UI controls to Avalonia. |
| App | `System.Drawing` (GDI+) in 58 C# files (Appendix A2), including `DqixModelResources.cs:5`, `DqixTextureCatalog.cs:4`, `DqixTextureExport.cs:6`, `Graphics/DqixFonts.cs:3`, `Export/DqixAnimatedExport.cs:5`, `Models/DqixModelPreview.cs:7` | build, render, export (bitmaps, fonts, thumbnails, PNG/JPEG/AVI frames) | Replace GDI+ drawing with SkiaSharp (already in A3) or the pure `PngWriter` where only PNG output is needed. |
| Build scripts and app scripts | WinForms/WPF/GDI+ assemblies loaded by 88 `.ps1` files (147 lines): `scripts/Prepare-DqixWorkspace.ps1:28`; `scripts/Start-DqixTextureViewer.ps1:61,63,143,163,200-201,213,306`; `scripts/Open-DqixResearchWindow.ps1:19-20,26`; `scripts/Open-DqixSourceRepair.ps1:395-396,538,545`; `scripts/Measure-DqixPlayback.ps1:26-27,58-59,241`; `scripts/Measure-DqixRenderingBaseline.ps1:41-47,240` | launch, decode/render (app script path), gate only | Start the native app once from a POSIX shell or Avalonia; move test hosts to cross-platform headless tests. |
| A3 branch | `src/DqixAvalonia/Views/ModelBrowserNativeHost.cs:23,32,52,67-75` uses `System.Windows.Forms`, `System.Drawing` and `user32.dll`; created at `src/DqixAvalonia/Views/MainWindow.axaml.cs:291` | launch, render, model browser | Offer a native WinForms host only on Windows and use an Avalonia model browser on Linux/macOS. |

### 2.2 Win32 and P/Invoke in the app

Release P/Invoke counts: `user32.dll` 86 references, `opengl32.dll` 27, `kernel32.dll` 21, `winmm.dll` 12, `uxtheme.dll` 2, `shell32.dll` 2, `gdi32.dll` 2, `ole32.dll` 1, `dwmapi.dll` 1.

| Scope | Dependency with file and line | What breaks on Linux/macOS | Smallest change |
| --- | --- | --- | --- |
| App | `src/DqixDesktop/Core/DqixDurableJson.cs:18-19,51-52` calls `kernel32.dll!GetLongPathName`; also Windows-only path checks at `:27-45` | decode/export (workspace and durable JSON path canonicalization) | Use `Path.GetFullPath` and a platform canonical-path helper; keep Windows device-name checks under an OS guard. |
| App | `src/DqixDesktop/Preparation/AtomicFile.cs:85-92,97` calls `kernel32.dll` `CreateFileW`, `GetFinalPathNameByHandleW`, `CloseHandle` | decode, export (atomic file identity) | Use managed handles plus `/proc/self/fd` on Linux and `fcntl`/`realpath` on macOS, or normalized path comparison. |
| App | `src/DqixDesktop/Media/DqixAudioInventory.cs:412-421` calls `winmm.dll` `waveOutOpen` and related playback calls | audio playback (play, pause, volume) | Add a cross-platform audio output backend; keep decoding independent of winmm. |
| App | `src/DqixDesktop/Media/DqixMovieTools.cs:224-231,233-262` calls `kernel32.dll` job-object calls; `Own` catches errors at `:256-262` | export, playback (child process cleanup; current fallback path needs a test) | Replace the job object with POSIX process-group termination and test movie export/playback on Linux. |
| App | `src/DqixDesktop/Models/DqixModelPreview.cs:925-969` calls `user32.dll!EnumDisplaySettings`, `winmm.dll!timeBeginPeriod/timeEndPeriod`, and `kernel32.dll` waitable-timer calls | render, playback | Use `Stopwatch`/`PeriodicTimer` and a configured refresh rate; call these Win32 functions only on Windows. |
| App | `src/DqixDesktop/DqixTextureViewer.cs:5917-5918,6531-6532` calls `user32.dll` `SetWindowPos` and `SendMessage` in self-test/probe paths | gate only, self-test | Guard probe paths by OS and use managed layout/input APIs where possible. |
| App | `src/DqixDesktop/Shell/DqixThemedSplit.cs:14-15` calls `user32.dll!IsWindowVisible` | launch, render | Use the control/Avalonia visibility property. |
| App | `src/DqixDesktop/Shell/DqixWindowTheme.cs:19-28` calls `dwmapi.dll` and `uxtheme.dll` for dark title bars | launch, render (window theme) | Guard with `OperatingSystem.IsWindows()` and use Avalonia theme resources on Linux/macOS. |
| App | `src/DqixLauncher/Program.cs:33-113` calls `kernel32.dll`, `shell32.dll`, `ole32.dll` and `user32.dll` for console attach, folder picker, message box and a Win32 window loop | build, launch | Replace the launcher window loop and shell dialogs with a cross-platform launcher or console. |
| App / A3 branch | A3 `src/DqixLauncher/Program.cs:21,25-28,33-113` also embeds Windows payload names (`ffmpeg.exe`, `apicula-latest-windows\\apicula.exe`) and the same Win32 calls; it starts `DQIXAssetExplorer.Avalonia.exe` | build, launch | Use per-OS payload layout and a cross-platform process launch path. |
| App scripts | `scripts/Start-DqixTextureViewer.ps1:63,213`; `scripts/Open-DqixSourceRepair.ps1:538`; `scripts/Measure-DqixPlayback.ps1:58-59` call `user32.dll!ShowWindow` / `SetWindowPos` | launch, gate only measurement | Remove the Win32 window calls from the launch scripts or use portable window APIs. |
| App / GPU | `src/DqixRendering.OpenGL/WglContext.cs:39-51,56-96` calls `user32.dll`, `kernel32.dll`, `gdi32.dll` and `opengl32.dll` to create a hidden `STATIC` window and WGL context | render (GPU path) | Implement `IGlContext` with EGL or GLX on Linux and CGL/NSOpenGL or EGL on macOS; the comment at `:1-6` names EGL as an unexecuted design only. |
| App / GPU | `src/DqixRendering.OpenGL/Gl.cs:15-107` declares 27 `opengl32.dll` entry points | render (GPU path) | Load the platform OpenGL library (`libGL`, `libEGL`, or the macOS OpenGL framework) through one loader and entry-point table. |

### 2.3 GPU path and Direct3D

| Scope | Dependency with file and line | What breaks on Linux/macOS | Smallest change |
| --- | --- | --- | --- |
| App / GPU | `DqixDesktop.csproj:146-153` compiles the OpenGL/WGL sources into the app; `Models/DqixModelPreview.cs:3946-3999` selects OpenGL only through `RenderBackendSelector`; `:7264-7335` creates `DqixGpuViewport` and `new OpenGLRenderBackend()`; `src/DqixRendering.OpenGL/OpenGLRenderBackend.cs:298-310` uses `WglContext`; `tools/DqixRenderBench/Program.cs:18,69-104` uses the same backend | render (GPU only; software fallback is the default) | Add EGL/NSOpenGL context implementation under `IGlContext`, select it by OS, and add a Linux/macOS GPU test. |
| App / UI composition | `Models/DqixModelPreview.cs:26-38,819,3731-3755` uses WPF `Grid`, `Image`, `WriteableBitmap`, `SolidColorBrush`, `Color`; `DqixDesktop.csproj:17` enables WPF | build, launch, render | Move the preview surface to Avalonia/Skia or a cross-platform bitmap surface; no code path uses `D3DImage` or Direct3D interop directly. Direct3D is only implicit in WPF compositing on Windows, so it is not a portable dependency and needs a test after replacement. |

### 2.4 Paths, tool names, environment and registry

| Scope | Dependency with file and line | What breaks on Linux/macOS | Smallest change |
| --- | --- | --- | --- |
| App | Windows tool names and path fragments: `Workspace/RuntimeLayout.cs:25-32` (`apicula-latest-windows`, `apicula.exe`, `ffmpeg.exe`); `DqixModelResources.cs:666`; `Maps/DqixAreaScenes.cs:1103-1108`; `Media/DqixMovieTools.cs:51-53,132,150-158,178,324`; `Preparation/CandidateNitro.cs:342`; `Workspace/StartupService.cs:293`; `Player/DqixPlayerStage0Panel.cs:414-415,588`; `DqixLauncher/Program.cs:25-28` | decode, render, export (preparation and converters) | Resolve per-OS converter and FFmpeg executable names with `Path.Combine`; do not hardcode backslash paths or `apicula-latest-windows`. |
| App | `Program.cs:188-192` uses `LOCALAPPDATA` for startup diagnostics; `DqixTextureViewer.cs:1806-1808,6121` uses `SpecialFolder.MyDocuments`, `DesktopDirectory` and `LocalApplicationData`; `scripts/DqixWorkspace.ps1:1,11-12,45` uses `$env:LOCALAPPDATA` and a backslash dot-source path | launch, export picker, diagnostics; exact Linux/macOS folder results need a test | Use `Environment.GetFolderPath(LocalApplicationData)` and POSIX path joins; verify folder values on Linux and macOS. |
| Build / gate scripts | Windows environment vars appear in 297 `.ps1` files (470 lines); key examples: `scripts/Test-DqixPublicReadiness.ps1:464-466`; `scripts/Build-DqixSingleFile.ps1:15,18`; `scripts/Publish-DqixSingleFile.ps1:7`; `scripts/Build-DqixBundle.ps1:20`; `scripts/Build-DqixRelease.ps1:39`; `ci/Run-DqixPipeline.ps1:37,148`; `ci/Show-RunnerFacts.ps1:37`; `ci/Invoke-DqixGateJob.ps1:23` | build, gate only, package | Add one path helper that uses `XDG_DATA_HOME`/`HOME`, `TMPDIR` and `DOTNET_ROOT`, and replace `$env:LOCALAPPDATA`/`dotnet10\dotnet.exe` uses. |
| Build / CI | Hardcoded drive paths: `ci/Get-DqixToolchain.ps1:62,87` (`C:\ci\toolcache`); `ci/Run-DqixPipeline.ps1:22,37`; `ci/Save-DqixArtifact.ps1:15,23`; `ci/Send-DqixChunkedProbe.ps1:31,44`; `ci/Send-DqixPublishProbe.ps1:20,30`; `scripts/Build-DqixSingleFile.ps1:18`; A3 `scripts/Publish-DqixAvaloniaPortable.ps1:2,10` | build, package, gate only | Make these directories parameters or environment variables with OS defaults. |
| Tests | `tests/coverage/Invoke-DqixCovGapsProof.ps1:17-19`; `Invoke-DqixDataTableCommonFormatProof.ps1:18`; `Invoke-DqixDataTableDispatchProof.ps1:13-15`; `Invoke-DqixNonApplicableProof.ps1:18-20`; `Invoke-DqixPreviewCompletionProof.ps1:17-19`; `Invoke-DqixRemainingFamiliesProof.ps1:21-23`; `Invoke-DqixSoundCommonFormatProof.ps1:29` default to `C:/Users/johnn/...` | gate only, coverage proof only | Remove user-specific defaults and require paths from parameters or environment. |
| None found | Windows Registry: no `Microsoft.Win32.Registry`, `RegistryKey`, `OpenSubKey`, `HKLM:` or `HKCU:` read in release or A3 source. `scripts/DqixPreparationStages.ps1:82,194,283,379` is an in-memory metadata map; `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1:145-146` uses `Microsoft.Win32.SafeHandles` only. | none | No change; keep the negative check when adding platform code. |

## 3. Test and gate dependencies

| Scope | Dependency with file and line | What breaks on Linux/macOS | Smallest change |
| --- | --- | --- | --- |
| Gate runner | `scripts/Test-DqixPublicReadiness.ps1:2,232,238,464-466,489-493` uses `$env:COMPUTERNAME`, `taskkill.exe`, LocalApplicationData temp, `-STA`, and `$PSHOME\powershell.exe`; `ci/Invoke-DqixGateJob.ps1:23-25` and `ci/Run-DqixPipeline.ps1:456,462,594-598` hardcode `%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe`; `.gitlab-ci.yml:202-213` and `.github/workflows/test.yml:9-14` run it on Windows | gate only | Port the gate runner to `pwsh` with portable temp/kill helpers and split Windows-only suites onto a Windows job. |
| Gate suites | `scripts/Test-DqixPublicReadiness.ps1` lists 156 suites. 51 load WinForms, WPF or GDI+ (28 of those load WinForms/WPF); 4 use P/Invoke; 34 use Windows environment variables; 18 spawn `powershell.exe` (Appendix B). | gate only | Give each suite an OS tag; run headless cross-platform suites on Linux/macOS and keep window/DPI probes on Windows until ported. |
| Tests / UI probes | `Test-DqixModelThumbnails.ps1:17-18`; `Test-DqixModelViewportResize.ps1:44-45,90`; `scripts/Test-DqixModelAutoLoad.ps1:12`; `scripts/Test-DqixModelViewerControls.ps1:19,728`; `scripts/Test-DqixLauncherTimingProbe.ps1:33-37`; `scripts/Test-DqixPortableStartup.ps1:21-22`; `scripts/Test-DqixTextureViewer.ps1:240-247`; `scripts/Test-DqixWorkers.ps1:149-150`; `tests/qa/Probe-DqixWindow.ps1:109-110,239`; `tests/qa/Probe-DqixWindowHandle.ps1:16-18`; `tests/qa/Run-DqixFreshUser.ps1:79-90` | gate only, manual QA | Replace Win32 window scraping with cross-platform UI automation/headless view tests, or mark these suites Windows-only. |
| Tests / coverage | `tests/coverage/*.ps1` defaults listed above; `tests/ui/DqixViewerFixProbe.cs:4,9` uses `System.Drawing` and WinForms | gate only, probe | Remove user-specific paths and rewrite the viewer probe on Avalonia/Skia or mark it Windows-only. |
| A3 branch / UI proof | `tests/qa/Invoke-DqixAvaloniaShellUiProof.ps1:8-29` loads `UIAutomationClient`, `UIAutomationTypes`, `System.Drawing` and P/Invokes `user32.dll`/`kernel32.dll`; `docs/workbench/avalonia-shell-2026-12-29.md:11-12` records Windows-only build and launch and skipped Linux build/run | gate only, UI proof | Add Avalonia headless UI tests and run platform-specific window proofs per OS. |

## 4. A3 Avalonia branch: Linux/macOS blockers

The A3 branch adds Avalonia 11.3.24 and SkiaSharp packages, but as committed it is still a Windows project. Findings are included in the tables above; this list keeps the A3-specific set together.

- `src/DqixAvalonia/DqixAvalonia.csproj:4,10,13,20`: `net10.0-windows`, Windows `app.manifest`, Windows `.ico`, and a project reference to `DqixDesktop.csproj`. Effect: build and launch fail on Linux/macOS. Change: `net10.0` plus a cross-platform core project.
- `src/DqixAvalonia/Views/ModelBrowserNativeHost.cs:23,52,67-75` and `MainWindow.axaml.cs:291`: WinForms host plus `user32.dll` `SetParent`/`SetWindowPos`, and `PlatformHandle(..., "HWND")`. Effect: launch and render fail on Linux/macOS. Change: Windows-only host plus Avalonia fallback.
- `scripts/Publish-DqixAvaloniaPortable.ps1:2,8,10,30,35,37,41,51,54,64`: Windows paths, `win-x64`, `.exe` and `apicula-latest-windows`. Effect: build/package only on Windows. Change: per-OS publish parameters.
- `src/DqixLauncher/Program.cs` on A3: `:21,25-28` hardcode `DQIXAssetExplorer.Avalonia.exe`, `ffmpeg.exe` and `apicula-latest-windows\\apicula.exe`; `:33-113` use Win32 P/Invokes. Effect: build/launch fail on Linux/macOS. Change: cross-platform launcher.
- `src/DqixAvalonia/Services/PreferencesService.cs:25-26` and `WorkspaceDiscovery.cs:18,86`: use `LocalApplicationData` and `DQIX_WORKSPACE`. Effect: likely portable but needs a test. Test: build and run on Linux and macOS, open a prepared workspace, restart, and check preferences path.
- `tests/qa/Invoke-DqixAvaloniaShellUiProof.ps1:8-29`: Windows UI Automation and Win32. Effect: UI proof cannot run on Linux/macOS. Change: headless Avalonia tests.
- A3 `docs/workbench/avalonia-shell-2026-12-29.md:11-12`: only Windows build and 11 launch runs were executed; Linux build/run was skipped.

## 5. Parts that already run on Linux unchanged

| Part | Evidence | Status |
| --- | --- | --- |
| `src/DqixRendering` library (`RenderContract.cs`, `RenderSceneBinary.cs`, `PngWriter.cs`) | `src/DqixRendering/DqixRendering.csproj:3,13-15` targets `net10.0`; `RenderContract.cs:3-4` states no Windows/WinForms/WPF/System.Drawing/OpenGL dependency; `PngWriter.cs:2` states no System.Drawing or native image library is needed; grep found no Windows API/P/Invoke use in `src/DqixRendering` | Source-compatible with Linux/macOS; **needs a test**: run `dotnet build src/DqixRendering/DqixRendering.csproj -c Release` and the rendering contract tests on Linux and macOS. |
| Authored data and docs | `data/**/*.json` and Markdown docs are plain files; no code execution | Platform-neutral files; no runtime claim. |
| `ci/build-linux-portable.sh` | Bash script for a Linux host, but `:2-6,67,78-79,84-95` only cross-builds a `win-x64` Windows exe and fails at the manifest step; `.gitlab-ci.yml:290-292` says no pipeline job calls it | Not a working Linux product build; do not count it as a Linux deliverable. |

Everything else — the WinForms desktop app, the Windows launcher, the WGL OpenGL backend, RenderBench, the A3 Avalonia shell as committed, and the 156-suite gate — does not build or run on Linux/macOS unchanged. Each needs the changes above and a test on Linux and macOS.

Notes on non-dependencies: `System.Windows.Input.ICommand` in A3 `Models/RelayCommand.cs:1` and `ViewModels/MainWindowViewModel.cs:4` is a cross-platform interface, not WPF; `G:/XENLON/...` strings are archive member names, not host drive paths.

## Needs a test

- Linux/macOS build and launch of the desktop app after retargeting UI/imaging and replacing WPF types.
- Linux/macOS build and launch of the A3 Avalonia shell after removing the `DqixDesktop` project reference and WinForms native host.
- Linux/macOS software rendering and export with SkiaSharp/cross-platform bitmaps; exact pixel parity is not established from the source diff.
- Linux/macOS GPU rendering after adding an EGL/NSOpenGL `IGlContext`; current WGL path cannot run there.
- Linux/macOS movie child-process cleanup without Windows job objects (`DqixMovieTools.cs:233-262` catches errors; the fallback behavior is unclear from the diff). Test: run movie export/playback and kill the parent, then check for orphaned child processes.
- Linux/macOS folder resolution for `MyDocuments`, `DesktopDirectory`, `LocalApplicationData` and `$env:LOCALAPPDATA` fallbacks in `Program.cs`, `DqixTextureViewer.cs`, `DqixWorkspace.ps1`, and A3 `PreferencesService.cs`/`WorkspaceDiscovery.cs`.
- Running the gate on `pwsh` on Linux/macOS after replacing `powershell.exe`, `taskkill.exe`, WinForms test hosts and Windows path helpers.

## Appendix A — C# files with Windows-only frameworks

First matching line in each file in the release snapshot.

### A1. WinForms (30 files)

- `src/DqixDesktop/DqixModelResources.cs:8397`
- `src/DqixDesktop/DqixTextureViewer.cs:16`
- `src/DqixDesktop/Program.cs:10`
- `src/DqixDesktop/Data/DqixGameplayData.cs:30`
- `src/DqixDesktop/Graphics/DqixFonts.cs:10`
- `src/DqixDesktop/Graphics/DqixNitroCellView.cs:5`
- `src/DqixDesktop/Maps/DqixAreaScenes.cs:13`
- `src/DqixDesktop/Maps/DqixCollisionView.cs:5`
- `src/DqixDesktop/Media/DqixAudioBrowser.cs:7`
- `src/DqixDesktop/Media/DqixMovieTools.cs:10`
- `src/DqixDesktop/Models/DqixModelPreview.cs:28`
- `src/DqixDesktop/Player/DqixPlayerPreviewBrowser.cs:4`
- `src/DqixDesktop/Player/DqixPlayerStage0Panel.cs:11`
- `src/DqixDesktop/Preparation/RomPicker.cs:7`
- `src/DqixDesktop/Research/DqixResearchPanel.cs:6`
- `src/DqixDesktop/Research/DqixResearchWindow.cs:2`
- `src/DqixDesktop/Shell/AllFilesPage.cs:11`
- `src/DqixDesktop/Shell/AnimationsPage.cs:11`
- `src/DqixDesktop/Shell/DqixAllFilesBrowser.cs:9`
- `src/DqixDesktop/Shell/DqixEquipmentItemPage.cs:14`
- `src/DqixDesktop/Shell/DqixMenuTheme.cs:3`
- `src/DqixDesktop/Shell/DqixMonsterPage.cs:10`
- `src/DqixDesktop/Shell/DqixThemedSplit.cs:3`
- `src/DqixDesktop/Shell/DqixThemedTabs.cs:3`
- `src/DqixDesktop/Shell/DqixWindowTheme.cs:3`
- `src/DqixDesktop/Shell/MoviesPage.cs:8`
- `src/DqixDesktop/Symbols/DqixSymbols.cs:8`
- `src/DqixDesktop/Workspace/SectionCheck.cs:3`
- `src/DqixDesktop/Workspace/SourceRepairDialog.cs:4`
- `tests/ui/DqixViewerFixProbe.cs:9`

### A2. System.Drawing (GDI+) (58 files)

- `src/DqixDesktop/DqixModelResources.cs:5`
- `src/DqixDesktop/DqixTextureCatalog.cs:4`
- `src/DqixDesktop/DqixTextureExport.cs:6`
- `src/DqixDesktop/DqixTextureViewer.cs:4`
- `src/DqixDesktop/Program.cs:3`
- `src/DqixDesktop/Analysis/DqixContactSheet.cs:3`
- `src/DqixDesktop/Analysis/DqixTextureRoundTrip.cs:3`
- `src/DqixDesktop/Data/DqixGameplayData.cs:1364`
- `src/DqixDesktop/Export/DqixAnimatedExport.cs:5`
- `src/DqixDesktop/Export/DqixCovGapExports.cs:3`
- `src/DqixDesktop/Export/DqixPreviewExport.cs:5`
- `src/DqixDesktop/Graphics/DqixFontMaskExtractor.cs:3`
- `src/DqixDesktop/Graphics/DqixFonts.cs:3`
- `src/DqixDesktop/Graphics/DqixGraphics.cs:4`
- `src/DqixDesktop/Graphics/DqixNitroCell.cs:3`
- `src/DqixDesktop/Graphics/DqixNitroCellView.cs:2`
- `src/DqixDesktop/Graphics/DqixPaletteContexts.cs:3`
- `src/DqixDesktop/Graphics/DqixSpritePreview.cs:3`
- `src/DqixDesktop/Graphics/DqixTextureEvidence.cs:5`
- `src/DqixDesktop/Maps/DqixAreaScenes.cs:3`
- `src/DqixDesktop/Maps/DqixCollisionView.cs:3`
- `src/DqixDesktop/Media/DqixAudioBrowser.cs:3`
- `src/DqixDesktop/Media/DqixMovieTools.cs:4`
- `src/DqixDesktop/Models/DqixModelPreview.cs:7`
- `src/DqixDesktop/Models/DqixModelRaster.cs:3`
- `src/DqixDesktop/Models/DqixThumbnailCache.cs:3`
- `src/DqixDesktop/Models/DqixThumbnailGenerator.cs:4`
- `src/DqixDesktop/Models/DqixThumbnailMasterStore.cs:4`
- `src/DqixDesktop/Models/DqixThumbnailScheduler.cs:4`
- `src/DqixDesktop/Player/DqixPlayerAnimationSampler.cs:3`
- `src/DqixDesktop/Player/DqixPlayerPreviewBrowser.cs:2`
- `src/DqixDesktop/Player/DqixPlayerPreviewMeshProvider.cs:3`
- `src/DqixDesktop/Player/DqixPlayerPreviewRenderAdapter.cs:3`
- `src/DqixDesktop/Player/DqixPlayerStage0Panel.cs:4`
- `src/DqixDesktop/Preparation/CandidateNitro.cs:4`
- `src/DqixDesktop/Preparation/CandidateStage.cs:3`
- `src/DqixDesktop/Preparation/FontsStage.cs:3`
- `src/DqixDesktop/Preparation/MetadataStage.cs:5`
- `src/DqixDesktop/Preparation/RomPicker.cs:2`
- `src/DqixDesktop/Preparation/TwoDStage.cs:3`
- `src/DqixDesktop/Research/DqixResearchPanel.cs:3`
- `src/DqixDesktop/Shell/AllFilesPage.cs:3`
- `src/DqixDesktop/Shell/AnimationsPage.cs:3`
- `src/DqixDesktop/Shell/DqixAllFilesBrowser.cs:4`
- `src/DqixDesktop/Shell/DqixBrowserAdapter.cs:4`
- `src/DqixDesktop/Shell/DqixEquipmentItemPage.cs:8`
- `src/DqixDesktop/Shell/DqixMenuTheme.cs:2`
- `src/DqixDesktop/Shell/DqixMonsterPage.cs:6`
- `src/DqixDesktop/Shell/DqixThemedSplit.cs:2`
- `src/DqixDesktop/Shell/DqixThemedTabs.cs:2`
- `src/DqixDesktop/Shell/MoviesPage.cs:3`
- `src/DqixDesktop/Symbols/DqixRomSymbolExtractor.cs:3`
- `src/DqixDesktop/Symbols/DqixSymbols.cs:3`
- `src/DqixDesktop/Workspace/SourceRepairDialog.cs:2`
- `tests/agent1/DqixTextureMemberPairingAudit.cs:9`
- `tests/agent2/DqixAgent2CoverageProbe.cs:330`
- `tests/coverage/DqixPreviewCompletionProbe.cs:10`
- `tests/ui/DqixViewerFixProbe.cs:4`

### A3. WPF / Media3D (15 files)

- `src/DqixDesktop/DqixModelResources.cs:13`
- `src/DqixDesktop/Maps/DqixAreaScenes.cs:11`
- `src/DqixDesktop/Maps/DqixMapGeometryExport.cs:8`
- `src/DqixDesktop/Models/DqixModelGeometry.cs:10`
- `src/DqixDesktop/Models/DqixModelPreview.cs:26`
- `src/DqixDesktop/Models/DqixModelRaster.cs:10`
- `src/DqixDesktop/Models/DqixThumbnailGenerator.cs:12`
- `src/DqixDesktop/Player/DqixPlayerPreviewRenderAdapter.cs:7`
- `src/DqixDesktop/Player/DqixPlayerStage0.cs:8`
- `src/DqixDesktop/Player/DqixPlayerStage0Panel.cs:12`
- `src/DqixDesktop/Player/DqixPlayerStage1.cs:8`
- `src/DqixDesktop/Tests/Test-DqixMonsterSweepChecks.cs:7`
- `src/DqixDesktop/Tests/Test-DqixQuadEvidence.cs:7`
- `tests/coverage/DqixPreviewCompletionProbe.cs:117`
- `tools/DqixRenderBench/adapter/DqixRenderSceneAdapter.cs:22`


## Appendix B — gate suites with direct Windows markers

`scripts/Test-DqixPublicReadiness.ps1` lists 156 suites. Marker counts below overlap.

### WinForms/WPF/GDI+ (51)

`scripts/Test-DqixAllFilesPage.ps1`, `scripts/Test-DqixAnimatedExport.ps1`, `scripts/Test-DqixAssetCapabilityShellBinding.ps1`, `scripts/Test-DqixDarkMode.ps1`, `scripts/Test-DqixExplicitMeshProvider.ps1`, `scripts/Test-DqixExportMenu.ps1`, `scripts/Test-DqixExportThroughput.ps1`, `scripts/Test-DqixFontSealedExport.ps1`, `scripts/Test-DqixGameplayData.ps1`, `scripts/Test-DqixGraphicsAdmission.ps1`, `scripts/Test-DqixKeyboardEditing.ps1`, `scripts/Test-DqixMapAreaAutoSelect.ps1`, `scripts/Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1`, `Test-DqixModelViewportResize.ps1`, `scripts/Test-DqixMonsterAnimationSweep.ps1`, `scripts/Test-DqixMonsterSemanticViews.ps1`, `scripts/Test-DqixNavigationDpi.ps1`, `scripts/Test-DqixObg.ps1`, `scripts/Test-DqixOptionalFonts.ps1`, `scripts/Test-DqixPackageExport.ps1`, `scripts/Test-DqixPlayerAnimationSampler.ps1`, `scripts/Test-DqixPlayerPreviewIntegratedContract.ps1`, `scripts/Test-DqixPlayerPreviewRealSample.ps1`, `scripts/Test-DqixPlayerPreviewRenderAdapter.ps1`, `scripts/Test-DqixPlayerPreviewRenderService.ps1`, `scripts/Test-DqixPlayerPreviewUiContract.ps1`, `scripts/Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `scripts/Test-DqixPlayerStage0Assembly.ps1`, `scripts/Test-DqixPreviewExport.ps1`, `scripts/Test-DqixRawNitroNames.ps1`, `scripts/Test-DqixResourceAccess.ps1`, `scripts/Test-DqixRomCheckpoint.ps1`, `scripts/Test-DqixSoundInventoryEvidence.ps1`, `scripts/Test-DqixSpriteIdentity.ps1`, `scripts/Test-DqixStageWiringCandidates.ps1`, `scripts/Test-DqixStageWiringLibrary.ps1`, `scripts/Test-DqixStageWiringTextures.ps1`, `scripts/Test-DqixStageWiringTwoD.ps1`, `scripts/Test-DqixTextureEvidence.ps1`, `scripts/Test-DqixTextureExportIdentity.ps1`, `scripts/Test-DqixTextureGapAnalysis.ps1`, `scripts/Test-DqixTextureLibrary.ps1`, `scripts/Test-DqixTextureMemberExport.ps1`, `scripts/Test-DqixTextureRoundTrip.ps1`, `scripts/Test-DqixUniversalInventory.ps1`, `scripts/Test-DqixValidationSnapshot.ps1`, `scripts/Test-DqixViewerCheckpoint.ps1`, `scripts/Test-DqixWorkers.ps1`, `tests/agent2/Test-DqixConsolidatedConversions.ps1`, `tests/agent3/Test-DqixThumbnailScheduler.ps1`

### P/Invoke (4)

`scripts/Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1`, `Test-DqixModelViewportResize.ps1`, `scripts/Test-DqixWorkers.ps1`

### Windows environment paths (34)

`scripts/Test-DqixCandidatePerformanceContract.ps1`, `scripts/Test-DqixDurableJson.ps1`, `scripts/Test-DqixEndToEndWorkflow.ps1`, `scripts/Test-DqixFontMasks.ps1`, `scripts/Test-DqixFontSealedExport.ps1`, `scripts/Test-DqixGameplayData.ps1`, `scripts/Test-DqixKeyboardEditing.ps1`, `scripts/Test-DqixLockConcurrency.ps1`, `scripts/Test-DqixMapGeometryContract.ps1`, `Test-DqixModelViewportResize.ps1`, `scripts/Test-DqixMonsterNamingPilot.ps1`, `scripts/Test-DqixNavigationDpi.ps1`, `scripts/Test-DqixNsbcaClipExport.ps1`, `scripts/Test-DqixOptionalFonts.ps1`, `scripts/Test-DqixPackageMemberExtract.ps1`, `scripts/Test-DqixPreparationRecovery.ps1`, `scripts/Test-DqixProjectReconnect.ps1`, `scripts/Test-DqixRepairRestorePathLength.ps1`, `scripts/Test-DqixResearchGuidance.ps1`, `scripts/Test-DqixResearchReviewCorrections.ps1`, `scripts/Test-DqixResearchStore.ps1`, `scripts/Test-DqixResearchWindow.ps1`, `scripts/Test-DqixResourcePackages.ps1`, `scripts/Test-DqixRomSymbols.ps1`, `scripts/Test-DqixSchemaMigration.ps1`, `scripts/Test-DqixSdatSampleDecode.ps1`, `scripts/Test-DqixSecondPersonReviewPacket.ps1`, `scripts/Test-DqixSseqRender.ps1`, `scripts/Test-DqixSymbolNativeAudit.ps1`, `scripts/Test-DqixTestOutputHygiene.ps1`, `scripts/Test-DqixTransactionPathBudget.ps1`, `scripts/Test-DqixViewerResearchSelection.ps1`, `scripts/Test-DqixViewerShellBinding.ps1`, `scripts/Test-DqixWorkers.ps1`

### spawn powershell.exe (18)

`scripts/Test-DqixDependenciesDefaults.ps1`, `scripts/Test-DqixDurableJson.ps1`, `scripts/Test-DqixExportDestination.ps1`, `scripts/Test-DqixExportMenu.ps1`, `scripts/Test-DqixHelperDrift.ps1`, `scripts/Test-DqixLockConcurrency.ps1`, `scripts/Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1`, `Test-DqixModelViewportResize.ps1`, `scripts/Test-DqixOwnerBundleCollection.ps1`, `scripts/Test-DqixPreparationCleanup.ps1`, `scripts/Test-DqixSymbolNativeAudit.ps1`, `scripts/Test-DqixTestOutputHygiene.ps1`, `scripts/Test-DqixTextureGapAnalysis.ps1`, `scripts/Test-DqixTextureRoundTrip.ps1`, `scripts/Test-DqixVerifiedLeaf.ps1`, `scripts/Test-DqixViewerStartup.ps1`, `tests/agent3/Test-DqixThumbnailScheduler.ps1`

