# Avalonia.Headless test project

`DqixAvaloniaHeadless.csproj` drives the real `DqixAvalonia` interface through
`Avalonia.Headless` with Skia rendering. It generates the deterministic synthetic
workspace with `tests/synthetic-workspace/New-DqixSyntheticWorkspace.ps1` inside the
test process (through the PowerShell SDK package), so no ROM, prepared real
workspace, display, or external `pwsh` is needed. The generated workspace is written
to a temporary folder and removed at the end.

The project asserts rendered frames and visible interface state for:

- startup with the verified prebuilt semantic index and no prepared tables;
- the Monsters page, including every monster's displayed combat statistics;
- the Equipment and Items pages, including rendered icon links;
- the missing-resource monster (`Missing`) and unsupported-resource monster
  (`Unsupported`) without a crash;
- a texture preview's rendered pixels and reported dimensions;
- clean close with no visible window, preview host, timer, or pending thumbnail
  worker.

Every assertion prints one `PASS` or `FAIL` line. A summary prints the assertion
count per coverage area and the total, so Windows and Linux runs compare directly.

## Windows

From the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\agent1\Test-DqixAvaloniaHeadless.ps1
```

Or with plain `dotnet` (use the pinned .NET 10 SDK on `PATH` or replace `dotnet`
with `%LOCALAPPDATA%\dotnet10\dotnet.exe`):

```powershell
dotnet run -c Release --project tests\agent1\avalonia-headless\DqixAvaloniaHeadless.csproj
```

## Linux

From the repository root, with the software EGL path:

```bash
LIBGL_ALWAYS_SOFTWARE=1 EGL_PLATFORM=surfaceless dotnet run -c Release --project tests/agent1/avalonia-headless/DqixAvaloniaHeadless.csproj
```

The Linux headless platform renders through Skia; the software EGL variables are
set as required by the cloud Linux runner environment.

## Assertion counts

The run prints one line per assertion, the count for each coverage area, and the
total. The Windows proof run passed with 94 assertions:

| Area | Assertions |
| --- | ---: |
| `startup` | 9 |
| `monsters` | 51 |
| `equipment` | 8 |
| `items` | 8 |
| `missingResource` | 4 |
| `unsupportedResource` | 4 |
| `texturePreview` | 5 |
| `cleanClose` | 5 |
| **Total** | **94** |

## Verification status

- Windows: verified locally on 2027-01-02 with the wrapper and plain `dotnet run`; all 94 assertions passed.
- Linux: not executed by Agent 1. The command above is ready for the cloud Linux runner; the expected summary is the same `TOTAL_ASSERTIONS|94` and `RESULT|PASS`.
