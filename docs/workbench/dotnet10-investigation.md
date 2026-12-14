# .NET 10 compatibility investigation (2026-12-09)

Bounded question: does the C# source in `src/DqixDesktop` compile and run on .NET 10 LTS, and does it
produce the same output as the current build? This branch answers that question and stops. Nothing is
migrated; the PowerShell application and the portable bundle are untouched.

## Environment

| Item | State on this machine |
| --- | --- |
| Installed SDK | only `5.0.301` in `C:\Program Files\dotnet\sdk`, so `net10.0-windows` could not be built |
| Installed runtimes | 10.0.11 is present for `Microsoft.NETCore.App` and `Microsoft.WindowsDesktop.App` |
| SDK used here | 10.0.405, installed user-local into `%LOCALAPPDATA%\dotnet10` with `dotnet-install.ps1 -Channel 10.0 -NoPath` (no administrator, no PATH change, removable) |

The project declares `net10.0-windows` already; on the SDK 5 machine it is built with
`-p:TargetFramework=net5.0-windows` as a stand-in.

## Compile

```
%LOCALAPPDATA%\dotnet10\dotnet.exe build -c Release -p:TargetFramework=net10.0-windows
```

**Fails**: 35 errors, all `WFO1000` from the .NET 10 WinForms analyzer, for example
`DqixTextureViewer.cs(1766,17): error WFO1000: Property 'SuppressErrorDialogs' does not configure the
code serialization for its property content`. Two warnings: `NU1510` (the
`System.Text.Encoding.CodePages` package is now automatic and the reference can go) and `WFO0003`
(high-DPI settings belong in `ApplicationHighDpiMode`, not `app.manifest`).

```
%LOCALAPPDATA%\dotnet10\dotnet.exe build -c Release -p:TargetFramework=net10.0-windows -p:NoWarn=WFO1000
```

**Succeeds**: 0 errors, 2 warnings (`NU1510`, `WFO0003`), `DQIXAssetExplorer.dll` written to
`bin\Release\net10.0-windows\`. No C# language or API error surfaced; the only stopping issue is the
WinForms designer-serialization analyzer, which .NET 10 raises at error severity for these 35
properties.

## Run and compare

Prepared build `DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab`, ROM SHA
`a5bbe96f69256d97…75599b32`. Both binaries were built from the same source and given the same command:

```
DQIXAssetExplorer.exe -Identity -SourceRoot <repo> -RomSHA256 <sha> -DumpLines <dir>\lines
```

| Reading | net5.0-windows build (SDK 5.0.301) | net10.0-windows build (SDK 10.0.405) |
| --- | --- | --- |
| Exit code | 0 | 0 |
| `DataFingerprint` | `c513522773b6e82b28f32528fc77ec24effc4702d356461375aadaf679d3c2a8` | same |
| `ApplicationFingerprint` | `fa216d07550cdc47d39138d2c1c9377951de8347e124f75360c3cf68694e5ec5` | same |
| `Build` | `b-c513522773b6` | same |
| Stage keys | extraction `a47a4c56…`, fonts `a7afe36c…`, symbols `ea558b93…`, textures `f244f87c…`, 2d `124ec007…` | same |
| `-DumpLines` files | written | byte identical (`lines-data.txt`, `lines-app.txt`) |
| stdout | full text | identical except the two dump paths it prints |

## What this does and does not show

- Shown: the source compiles for .NET 10 once `WFO1000` is suppressed, and the identity path produces
  byte-identical output on the .NET 10 runtime, including the NLS sort order and the stage keys.
- Not shown: a full `-Prepare` run, `-SelfCheck`, the GUI, or publishing. Those were out of the
  bounded scope and were not run on this branch.
- Migration work implied, not done: give the 35 designer properties a
  `[DesignerSerializationVisibility]` attribute (or an explicit analyzer policy), drop the
  `System.Text.Encoding.CodePages` reference, move the high-DPI settings out of `app.manifest`, and
  rerun the full preparation parity on the .NET 10 target before any switch.
