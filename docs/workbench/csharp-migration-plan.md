# C# migration plan: a self-contained Windows application

Goal: one signed-style folder with `DQIX Asset Explorer.exe` in it. Double-click starts the app.
No PowerShell, no .NET SDK, no source compilation on the user's machine. A ROM goes in through the
file picker. The app prepares, caches and cleans its own data. Every asset family is reachable.

Today none of that is true. `Open-DqixTextureViewer.cmd` → `.vbs` → `powershell.exe` →
`Start-DqixTextureViewer.ps1` compiles 58 `.cs` files with `Add-Type` at every start and then owns
the message loop. The C# sources contain no `Main` and no `Application.Run`.

## 1. What the compatibility probe found

Branch `csharp-migration`, folder `porting/winforms-probe/`. Two probe projects include the real
sources unchanged and compile them as ordinary files.

### 1.1 The .NET 10 target cannot be tested on this machine

`DqixTextureViewer.csproj` targets `net10.0-windows` with `UseWindowsForms`. The build fails:

```
error NETSDK1045: The current .NET SDK does not support targeting .NET 10.0.
```

Installed SDK: 5.0.301 only (`dotnet --list-sdks`). Installed runtimes: 3.1, 5.0. There is no
.NET 10 SDK and no .NET 8/9 desktop targeting pack. So the honest statement is: the project file for
.NET 10 LTS exists and is committed, but it has not been built. The results below come from the same
project built with `-p:TargetFramework=net5.0-windows`, which is a valid stand-in because it uses
the same normal compiler and the same "reference assemblies" model that replaces `Add-Type`.

### 1.2 Every source file, compiled as normal references

`DqixTextureViewer.csproj` includes all 81 `.cs` files (product, plus `Test-Dqix*.cs` probe helpers,
plus `DqixTextureGapAnalysis.cs` and `DqixCoverage.cs`): **342 error lines**.

### 1.3 The application set only

`DqixAppProbe.csproj` includes the product sources, excludes `Test-*.cs`, `DqixTextureGapAnalysis.cs`
and `DqixCoverage.cs`, and sets `UseWPF` and a `System.Management` reference, which is what a normal
project would do: **154 error lines in 22 files**, and nothing else. With those two references,
every missing-reference error from 1.2 disappears. The remaining errors are three API families:

| Blocker | Errors | Files | Why it fails |
| --- | --- | --- | --- |
| `System.Management.Automation.PSObject` | 82 | 5 | PowerShell's own type. .NET 10 has no `PSObject`. The code receives script hashtables and reads them through `PSObject` wrappers |
| `System.Web.Script.Serialization` (`JavaScriptSerializer`, `ScriptIgnore`) | 62 | 18 | .NET Framework only; removed from .NET Core and later. `System.Text.Json` is the replacement |
| `System.Management` | 10 | 5 | No reference by default in a .NET project; needs the `System.Management` package. A reference fix, not a code fix |

Per file (error count, first error):

| File | Errors | First |
| --- | --- | --- |
| `DqixTextureViewer.cs` | 34 | line 10, CS0234 |
| `DqixTextureExport.cs` | 28 | line 8, CS0234 |
| `DqixTextureCatalog.cs` | 16 | line 10, CS0234 |
| `DqixViewerStartup.cs` | 12 | line 4, CS0234 |
| `DqixResearchStore.cs` | 12 | line 8, CS0234 |
| `DqixModelResources.cs` | 8 | line 9, CS0234 |
| `DqixSymbols.cs`, `DqixSavedSelections.cs`, `DqixMonsterNamingPilot.cs`, `DqixFonts.cs`, `DqixDecompReference.cs`, `DqixAssetLinks.cs` | 4 each | — |
| `DqixRomSymbolExtractor.cs`, `DqixResearchSession.cs`, `DqixResearchPanel.cs`, `DqixRawMaterialContext.cs`, `DqixFontMaskExtractor.cs`, `DqixExplicitMeshManifest.cs`, `DqixEquipmentInventoryJson.cs`, `DqixDurableJson.cs`, `DqixDiagnostics.cs`, `DqixCitationCheck.cs` | 2 each | — |

The 18 files that use `JavaScriptSerializer`: `DqixAssetLinks`, `DqixCitationCheck`, `DqixDurableJson`,
`DqixDiagnostics`, `DqixEquipmentInventoryJson`, `DqixExplicitMeshManifest`, `DqixFontMaskExtractor`,
`DqixDecompReference`, `DqixFonts`, `DqixMonsterNamingPilot`, `DqixModelResources`,
`DqixRawMaterialContext`, `DqixResearchSession`, `DqixResearchStore`, `DqixResearchPanel`,
`DqixRomSymbolExtractor`, `DqixSavedSelections`, `DqixSymbols`.

The 5 files that use `PSObject`: `DqixTextureViewer`, `DqixTextureExport`, `DqixTextureCatalog`,
`DqixViewerStartup`, `DqixModelResources`. The 5 that use `System.Management`: the same five.

`PSObject` is the important one. It is not a missing `using`. Those five files take PowerShell
hashtables and `PSCustomObject`s as arguments, because the script builds them. In C# the callers
become typed objects, so the `PSObject` members go away with the script that made them.

### 1.4 Other assumptions the probe exposed

- **No entry point.** `grep "Application.Run"` over all 81 `.cs` files finds nothing. The window is
  shown by `Start-DqixTextureViewer.ps1`. A `Program` class must be written.
- **Helper lists are not the source of truth.** `CompileAll2.ps1` lists 58 files. 74 test suites
  carry their own 5–6 file lists, 15 more carry growing `$helpers` lists, and `Initialize-*` scripts
  have their own copies plus pinned SHA-256 tables. Only 20 suites use the shared list. This is why a
  new helper keeps breaking suites: nothing compiles the set automatically.
- **Assembly set is wider than a default project.** `Add-Type` supplies `System.Windows.Forms`,
  `System.Drawing`, `System.Core`, `System.Web.Extensions`, `System.Runtime.Serialization`,
  `WindowsBase`, `PresentationCore`, `System.Xml`, `System.Xml.Linq`. `WindowsFormsIntegration`
  (`ElementHost` in `DqixModelPreview.cs`) and the WPF 3D types (`Matrix3D`, `Point3D`, `Viewport3D`)
  exist only because the scripts ask for them.
- **One script slices C# source as text.** `Audit-DqixRetainedGeometry.ps1` cuts a method range out of
  `DqixViewerStartup.cs` and compiles it with `Add-Type -TypeDefinition`. That cannot survive as-is.
- **`System.Web.Extensions`** is also what makes `JavaScriptSerializer` work today; it is a .NET
  Framework assembly, so the port has to move those 18 files to `System.Text.Json` with the same
  on-disk shape.

Probe commands (reproducible, no long run, no ROM):

```powershell
cd porting\winforms-probe
dotnet build DqixTextureViewer.csproj -c Release            # NETSDK1045 on SDK 5
dotnet build DqixAppProbe.csproj -c Release -p:TargetFramework=net5.0-windows
py -3 blockers.py probe-app.log
```

## 2. Solution layout

```
DQIXAssetExplorer.sln
src/
  Dqix.Core/                 net10.0            no UI: ROM import, archives, LZ, GPC, texture decode,
                                                 model parse/raster, audio, fonts, symbols, JSON,
                                                 preparation stages, cache, workspace, manifest
  Dqix.App/                  net10.0-windows    WinForms: Program, MainForm, every tab, previews
  Dqix.Cli/                  net10.0            optional console entry for the gate and for scripting
  Dqix.Tools.Migration/      net10.0            dev only: old-vs-new receipts during the switch
tools/
  Dqix.Cli/                  internal research commands that used to be Get-*/Build-* scripts
packaging/
  DQIXAssetExplorer.iss      Inno Setup: single folder, Start-menu shortcut, no admin
  apicula-latest-windows/    pinned apicula.exe (0BSD), copied by the installer only
tests/
  Dqix.Tests/                xUnit over Dqix.Core (replaces the 93 ROM-free PowerShell suites)
```

Targets: `net10.0` for the core and `net10.0-windows` for the UI. Windows Forms is supported on
.NET 10, so no WPF rewrite is needed; WPF stays only as a project reference for the 3D preview
control. `PublishSingleFile` is not required for V1; a self-contained folder is simpler and keeps
`apicula.exe` next to the app.

## 3. Entry point

```csharp
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();      // replaces the STS thread + DPI setup
        // 1. parse -RomPath, -Workspace, -ValidateOnly (keep the same switches for the gate)
        // 2. WorkspaceLocator.Resolve(...)          // same rules as Resolve-DqixWorkspace
        // 3. if no checkpoint: MainForm shows preparation, PrepareService runs it
        // 4. MainForm.ShowDialog(); return 0
    }
}
```

`-ValidateOnly` must behave as it does today, because the release check and the clean-room gate use
it: load the checkpoint, construct the window, do not show it, exit.

## 4. Migration order

Each phase must leave the app usable, and must not change what the existing PowerShell does.

1. **Project shell and entry point.** Add the `.sln` and projects, move all 58 product `.cs` files
   into `Dqix.Core`/`Dqix.App` (same file names, same code), write `Program.Main`, make the window
   open from the new `.exe`. Replace the 18 `JavaScriptSerializer` files with `System.Text.Json`
   behind an identical on-disk format, and replace `PSObject` with typed records. Add the
   `System.Management` package. This is the phase the probe shows is left.
2. **Workspace, cache and startup.** `DqixWorkspace.ps1` → `WorkspaceLocator`; checkpoint discovery
   and `prepared-workspace.json` reading move in. The startup cache stays a file under the data root,
   keyed by the assembly version rather than by `.cs` hashes, because there are no loose `.cs` files.
3. **ROM preparation.** `Invoke-DqixRomPreparation.ps1` + `DqixPreparationStages.ps1` → `PrepareService`
   with the same 12 stages, the same stage receipts (`stage-<name>.json`), the same `b-<hash>` folder
   names and the same donor reuse. A workspace prepared by V1.0 must open in the new app, and the
   reverse must also hold until the old path is removed.
4. **Export and validation inside the app.** Point the form's export buttons at `Dqix.Core` calls
   (already C#). Add a "Check installation" dialog that runs the bundle manifest and package checks
   that `Verify-DqixDependencies.ps1` does today.
5. **PowerShell as fallback.** `Start-DqixTextureViewer.ps1` stays in the folder, unshipped from the
   installer, for one release. The research scripts stay as developer tools. The gate becomes the
   xUnit project plus one PowerShell-free runner.

## 5. Where data lives on a clean Windows machine

| Purpose | Path |
| --- | --- |
| Program | `%LOCALAPPDATA%\Programs\DQIX Asset Explorer\` (no admin) |
| User data default | `%LOCALAPPDATA%\DQIXAssetExplorer\` (already what the launcher uses) |
| Prepared builds | `%LOCALAPPDATA%\DQIXAssetExplorer\<rom-sha-16>\b-<hash>\` |
| Extracted ROM | `...\b-<hash>\UNPACKED\` |
| Startup cache | `%LOCALAPPDATA%\DQIXAssetExplorer\startup-cache\` |
| Diagnostics | `%LOCALAPPDATA%\DQIXAssetExplorer\diagnostics\` |
| Ported/external workspace | any folder with `dqix-portable.json` (`app\` + `data\`) |
| Fallback when `%LOCALAPPDATA%` is unavailable | `%TEMP%\DQIXAssetExplorer\` |

Rules that must not change: resolve creates nothing; a prepared `DQIX_DATA` beside the app still
wins; a shipped bundle never gets a new file inside it; the ROM input must stay outside the data
root.

## 6. External tools

- **apicula**: pinned binary, `0BSD`, SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`,
  installed at `<app>\apicula-latest-windows\apicula.exe`. The new app checks `DqixModelResources.ConverterSHA256`
  before it uses it, offers "Open the folder" when it is missing, and never downloads anything.
- **FFmpeg 4.4 or newer**: not bundled. `DqixMovieTools.Locate()` already looks in `<app>\tools\ffmpeg`
  and then on `PATH`, and returns a sentence that names the version to install. The app shows that
  sentence in the movie panel instead of an exception.
- Both lookups keep working when the app is moved, because both are relative to the executable and
  then `PATH`.

## 7. What changes for Jay's acceptance criteria

| Criterion | How it is met | Status now |
| --- | --- | --- |
| Double-click launch | `DQIX Asset Explorer.exe`, one folder, Start-menu shortcut | not started; entry point phase first |
| No PowerShell, no SDK, no compilation | Sources compiled once at build time; `Add-Type` gone | probe shows 22 files need work first |
| ROM through the GUI | File picker → `PrepareService` with the existing progress window and Cancel | PowerShell only today |
| Manages preparation and cache itself | Same stage table, same receipts, same folder names, in C# | PowerShell only today |
| Every family exposed | Same tabs: Textures, Sprites, Maps, Models, Fonts, Symbols, Audio, Player Preview, All Files, Text, Packages, Game fonts | already true in the form |
| Clean Windows install | Self-contained .NET 10 desktop runtime inside the installer; no admin; no registry need | not started |
| Data-protection guarantees | Same path guards, same `%LOCALAPPDATA%` rule, same manifest checks, same refusal to write into the app folder | already true, must be re-tested after the port |

## 8. What is paused, and what remains

Paused by the owner on 2026-12-09, because the script-based check cycle is too long:

- Checklist step 8 of `packaging-plan-v1.md` (the real-ROM bundle check) is not closed. The gate is
  at 118/118 and the bundle is 124 staged files with a clean allowlist, but nobody has run a bundle
  through a full preparation and clicked it.
- `Test-DqixReleaseBundle.ps1` and `docs/workbench/v1-verification-steps.md` exist in the working
  tree and are not committed, because the suite never ran past its preparation step. It did pass the
  ROM header, the bundle manifest and the read-only bundle checks before the run was stopped.
- `docs/workbench/completion-status.md` still records R10 at 4 of 5, step 9 unrun.

Remaining before V1.0 can be called done, in order:

1. Commit the release-bundle suite after one full run on a machine that can spend 40 minutes.
2. Jay runs the manual screen checklist and records the bundle hash.
3. Phase 1 of this plan: install the .NET 10 SDK, add the solution, write `Program.Main`, and replace
   the three blocked API families. No further V1.0 packaging work is blocked by this.

## 9. Open decisions

1. .NET 10 SDK must be installed on the build machine. This machine has 5.0.301 only, so phase 1
   cannot be verified here until the SDK is installed.
2. `System.Text.Json` changes number and encoding details on paper only. The migration needs a
   byte-for-byte comparison of a few manifests before the old writers are removed.
3. `Audit-DqixRetainedGeometry.ps1` loses its source-slicing trick. Its work moves into
   `Dqix.Cli`, calling the real `DqixViewerStartup` type.
