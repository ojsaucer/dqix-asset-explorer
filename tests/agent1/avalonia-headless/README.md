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

From the repository root on branch `work/agent1-avalonia-headless-2027-01-02` at
head `ddb37e32` (full commit `ddb37e325b707f8393ae3b3263b81ec44537d5fe`), run
this exact command:

```bash
dotnet restore -p:EnableWindowsTargeting=true tests/agent1/avalonia-headless/DqixAvaloniaHeadless.csproj && LIBGL_ALWAYS_SOFTWARE=1 EGL_PLATFORM=surfaceless dotnet run --no-restore -c Release --project tests/agent1/avalonia-headless/DqixAvaloniaHeadless.csproj
```

It needs no `DISPLAY` and no ROM; the headless platform renders through Skia and
writes the synthetic workspace to a temporary folder. The restore needs the
`EnableWindowsTargeting` flag because the referenced projects also target Windows.

Expected summary on success, with 94 assertions in total:

```text
ASSERTIONS|startup|9
ASSERTIONS|monsters|51
ASSERTIONS|equipment|8
ASSERTIONS|items|8
ASSERTIONS|missingResource|4
ASSERTIONS|unsupportedResource|4
ASSERTIONS|texturePreview|5
ASSERTIONS|cleanClose|5
TOTAL_ASSERTIONS|94
RESULT|PASS
```

The cloud Linux proof at head `ddb37e32` printed those lines and `RESULT|PASS`,
with a rendered startup frame at `nonBackground=0.08` and texture preview pixels
matching the source colours at `100.0%`.

## Assertion counts

The run prints one line per assertion, the count for each coverage area, and the
total. The generator script remains the single source of truth, and the same 94
assertions apply on both Windows and Linux. Both proof runs passed with:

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

## Portability note

The `Set-ExecutionPolicy -Scope Process` policy bypass is Windows-only. Keep it
guarded by the platform check in `Program.cs`. On Linux that cmdlet throws
`PlatformNotSupportedException` before the generator script is dot-sourced, even
though the script itself is portable. Do not remove the guard.

## Verification status

- Windows: verified locally on 2027-01-02 with the wrapper and plain `dotnet run`; all 94 assertions passed.
- Linux: verified on the cloud box at head `ddb37e32` (full commit `ddb37e325b707f8393ae3b3263b81ec44537d5fe`) with no `DISPLAY` and no ROM; all 94 assertions passed with `RESULT|PASS`.
