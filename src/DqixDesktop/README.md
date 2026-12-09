# DqixDesktop: the ported application

Phase 1 and phase 2 of the C# migration. The 66 helper sources that `CompileAll2.ps1` compiles are
copied here, unchanged except for the two PowerShell-only dependencies. The files at the repo root
are untouched, so the script launcher still works exactly as before.

Two support types replace two .NET Framework and PowerShell types:

- `DqixRow.cs` replaces `System.Management.Automation.PSObject`.
- `DqixJsonSerializer.cs` replaces `System.Web.Script.Serialization.JavaScriptSerializer` with
  `System.Text.Json`. Public fields are included, `DateTime` still travels as `/Date(<ms>)/`, and
  `RecursionLimit` still refuses deep payloads.

`Workspace/` holds the startup path that used to be PowerShell: workspace resolution, checkpoint
discovery, hash-bound catalog load, the model options and the headless section check.

## Build

```powershell
cd src\DqixDesktop
dotnet build -c Release -p:TargetFramework=net5.0-windows
```

The project declares `net10.0-windows`. The switch is needed only on a machine whose SDK is older
than 10; nothing in the code needs .NET 10. Last run: **0 errors, 0 warnings**.

## Publish, self-contained

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:TargetFramework=net5.0-windows -o out\selfcontained
```

Last run: exit 0, 141,854,549 bytes (135.3 MiB) in 280 files. The published exe runs with no
installed .NET runtime.

## Options

`-Workspace`, `-CheckpointPath`, `-CacheDirectory`, `-RomPath` (only used by the data-root guard),
`-ValidateOnly` (load, construct the window, exit) and `-SelfCheck` (load, construct the window,
open every section, print PASS or FAIL per section, exit).

## Measured on the prepared workspace `DQIX_DATA\a5bbe96f69256d97`

```
-ValidateOnly   startup ok (Ready); 268 resolved rows; cache state warm
-SelfCheck      PASS for Textures, Sprites, Maps, Models, Fonts, Symbols, Audio,
                Player Preview, All Files, Text; "all sections opened"
no switch       message loop ran for 20 s, then the process was stopped (screen not viewed)
```

## What is not built yet

Preparation with progress inside the app, plus the workspace and cache dialogs. See
`docs/workbench/csharp-migration-plan.md`, phases 3 to 5.
