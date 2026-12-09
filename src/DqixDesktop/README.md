# DqixDesktop: the ported application

This is phase 1 of the C# migration. The 66 helper sources that `CompileAll2.ps1` compiles are
copied here, unchanged except for the two PowerShell-only dependencies. The files at the repo root
are untouched, so the script launcher still works exactly as before.

Two support types replace two .NET Framework and PowerShell types:

- `DqixRow.cs` replaces `System.Management.Automation.PSObject`. A row is a named value bag with the
  same member names (`Add`, `Has`, `Value`, `Get`, `Names`, `Copy`).
- `DqixJsonSerializer.cs` replaces `System.Web.Script.Serialization.JavaScriptSerializer` with
  `System.Text.Json`. Public fields are included and `DateTime` still travels as `/Date(<ms>)/`.

`Program.cs` is the new entry point. It resolves the data root, finds a prepared checkpoint, verifies
the catalog inputs by hash, loads the catalog with `DqixViewerStartup.Load`, then runs the existing
window. It takes `-Workspace`, `-CheckpointPath` and `-ValidateOnly`.

## Build

```powershell
cd src\DqixDesktop
dotnet build -c Release -p:TargetFramework=net5.0-windows
```

The project declares `net10.0-windows`. The switch is needed only on a machine whose SDK is older
than 10; nothing in the code needs .NET 10. Last run on this machine: **0 errors, 0 warnings**.

## What works, measured

- `DQIXAssetExplorer.exe -ValidateOnly -Workspace <empty folder>`: prints that no prepared workspace
  exists and that preparation is not part of this build yet. Writes nothing.
- `DQIXAssetExplorer.exe -ValidateOnly` with an invalid checkpoint: prints that the checkpoint does
  not name a readable manifest directory.

## What is not built yet

- Loading a real prepared workspace through the window (needs a 20–40 minute preparation).
- Preparation, the workspace resolver, the stage cache and the export dialogs in C#. See
  `docs/workbench/csharp-migration-plan.md`, phases 2 to 5.
