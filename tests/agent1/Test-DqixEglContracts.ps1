[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet)) { throw 'Pinned .NET 10 SDK was not found at the repository path.' }
& $dotnet run --project (Join-Path $PSScriptRoot 'egl-contracts\EglContracts.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw "EGL contract test exited $LASTEXITCODE." }
