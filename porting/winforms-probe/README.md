# .NET Windows Forms compatibility probe

What this proves: whether the existing viewer and decoder sources compile as ordinary C# files in a
normal project, with no `Add-Type` and no PowerShell. Nothing here is edited for the probe; the
projects include `..\..\*.cs` as they are.

Two projects:

- `DqixTextureViewer.csproj` — `net10.0-windows`, `UseWindowsForms`, all 81 `.cs` files.
- `DqixAppProbe.csproj` — same, but the application helper set only (no `Test-*.cs`,
  `DqixTextureGapAnalysis.cs` or `DqixCoverage.cs`), with `UseWPF` and a `System.Management`
  reference, so the errors that remain are real porting blockers.

## Result on this machine (2026-12-09)

| Build | Result |
| --- | --- |
| `DqixTextureViewer.csproj`, `net10.0-windows` | fails: `NETSDK1045`, no .NET 10 SDK installed |
| `DqixTextureViewer.csproj`, `-p:TargetFramework=net5.0-windows` | fails: 342 error lines over 81 files |
| `DqixAppProbe.csproj`, `-p:TargetFramework=net5.0-windows` | fails: 154 error lines over 22 files |

The 154 errors are all in three API families: `PSObject` (82), `System.Web.Script.Serialization`
(62) and `System.Management` (10). Details and per-file counts are in
`docs/workbench/csharp-migration-plan.md`.

Installed SDK: 5.0.301. Runtimes: 3.1 and 5.0. No .NET 8, 9 or 10. The `net5.0-windows` build is a
stand-in for `net10.0-windows`: it uses the same normal compilation and reference-assembly model.

## Rerun

```powershell
cd porting\winforms-probe
dotnet build DqixTextureViewer.csproj -c Release
dotnet build DqixAppProbe.csproj -c Release -p:TargetFramework=net5.0-windows > probe-app.log 2>&1
py -3 summarize.py probe-app.log
py -3 blockers.py probe-app.log
```

`bin/` and `obj/` stay out of version control.
