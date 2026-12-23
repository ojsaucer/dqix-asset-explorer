<#
.SYNOPSIS
Builds one self-contained release folder under dist.
.DESCRIPTION
Publishes the desktop app for win-x64 with its own .NET runtime, copies every file the application
manifest names plus the pinned apicula tool, and writes a short README with the exact commands.
The folder runs with no .NET install, no PowerShell and no repo. The folder name carries a version
stamp so a build is reproducible and never overwrites an older one.
.EXAMPLE
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-DqixBundle.ps1
#>
param(
    [string]$OutputRoot,
    [string]$Version,
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $OutputRoot) { $OutputRoot = Join-Path $PSScriptRoot 'dist' }
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet -PathType Leaf)) { $dotnet = 'dotnet' }
if (-not $Version) { $Version = Get-Date -Format 'yyyy-MM-dd' }
$sha = ''
try { $sha = (& git -C (Split-Path -Parent $PSScriptRoot) rev-parse --short HEAD 2>$null) } catch { }
if ($sha) { $sha = $sha.Trim() }
$name = 'DQIXAssetExplorer-' + $Version + $(if ($sha) { '-' + $sha } else { '' })
$folder = Join-Path $OutputRoot $name
if (Test-Path -LiteralPath $folder) { throw "Release folder already exists: $folder" }

& $dotnet publish (Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixDesktop.csproj') -c $Configuration -r win-x64 --self-contained true -o $folder
if ($LASTEXITCODE -ne 0) { throw 'The publish step failed.' }

# Everything the application manifest names, so the identity check finds its own files beside
# the exe. Missing entries fail the build instead of producing a bundle that cannot prepare.
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\data\dqix-release-files.json') -Raw | ConvertFrom-Json
[void][IO.Directory]::CreateDirectory((Join-Path $folder 'data')); Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\data\dqix-release-files.json') -Destination (Join-Path $folder 'data\dqix-release-files.json') -Force
$missing = @()
foreach ($entry in $manifest.Files) {
    $from = Join-Path (Split-Path -Parent $PSScriptRoot) $entry
    if (-not (Test-Path -LiteralPath $from -PathType Leaf)) { $missing += $entry; continue }
    $to = Join-Path $folder $entry
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    Copy-Item -LiteralPath $from -Destination $to -Force
}
if ($missing.Count -gt 0) { throw ('Manifest files are missing: ' + ($missing -join ', ')) }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\apicula-latest-windows') -Destination $folder -Recurse -Force

$readme = @(
    'DQIX Asset Explorer - self-contained release',
    ('Version: ' + $name),
    '',
    'This folder carries its own .NET runtime. It needs no install, no PowerShell and no source tree.',
    'Keep every file in this folder together: the app reads its manifest and the apicula tool beside the exe.',
    '',
    '1. Prepare a workspace from your own ROM (about 30 minutes, writes a new hash-scoped folder):',
    '',
    '   DQIXAssetExplorer.exe -Prepare "D:\Games\your-rom.nds" -Workspace "D:\DQIX_DATA"',
    '',
    '   The workspace folder must be empty or new. The ROM is only read.',
    '',
    '2. Check the window against a prepared workspace (about two minutes, no ROM needed on later runs):',
    '',
    '   DQIXAssetExplorer.exe -SelfTest -Workspace "D:\DQIX_DATA"',
    '',
    '   This writes SELFTEST.txt beside the exe and five pictures in selftest-pictures.',
    '',
    '3. Open the viewer:',
    '',
    '   DQIXAssetExplorer.exe -Workspace "D:\DQIX_DATA"',
    '',
    'Note: this build prepares every stage, including metadata, so the library and checkpoint stages',
    'can run here. The viewer opens the workspace when preparation reports Complete: True.',
    'A workspace prepared by the scripts opens as normal.',
    '',
    'Exit codes: 0 = pass, 1 = a panel or stage failed, 2 = no prepared workspace was found.'
)
Set-Content -LiteralPath (Join-Path $folder 'README.txt') -Value $readme -Encoding UTF8

$files = @(Get-ChildItem -LiteralPath $folder -File -Recurse)
$bytes = ($files | Measure-Object -Property Length -Sum).Sum
Write-Host ('Release folder: ' + $folder)
Write-Host ('Files: ' + $files.Count + ', size: ' + [math]::Round($bytes / 1MB, 1) + ' MB')
Write-Host ('Exe: ' + (Join-Path $folder 'DQIXAssetExplorer.exe'))
