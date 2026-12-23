# Builds the one file a user downloads: the native launcher with the published application inside.
#
#   1. publish the application as one self-contained file, with its loose .cs files and its manifests
#   2. pack that publish folder into payload.zip
#   3. build the native launcher with payload.zip embedded
#
# The result is artifacts\DQIXAssetExplorer.exe, and nothing else is needed to run it.
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'artifacts'),
    [switch]$SkipApp
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
# NativeAOT finds the MSVC linker through vswhere; the Installer folder is not always on PATH.
$vswhere = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer'
if (Test-Path (Join-Path $vswhere 'vswhere.exe')) { $env:PATH = $vswhere + ';' + $env:PATH }

$stage = Join-Path $OutDir 'stage'
$zip = Join-Path $OutDir 'payload.zip'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if (-not $SkipApp) {
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
    Write-Host 'publish application'
    # The native libraries stay beside the exe instead of being packed inside it, so the host never
    # unpacks anything into the system TEMP folder. The payload is a folder either way, and the one
    # file carries that folder as a zip.
    & $dotnet publish (Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixDesktop.csproj') -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=None -o $stage
    if ($LASTEXITCODE -ne 0) { throw "application publish failed: $LASTEXITCODE" }
}
$app = Join-Path $stage 'DQIXAssetExplorer.exe'
if (-not (Test-Path $app)) { throw "no application exe in $stage" }
$manifest = Join-Path $stage 'dqix-preparation-manifest.json'
if (-not (Test-Path $manifest)) {
    $built = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\dqix-preparation-manifest.json'
    if (-not (Test-Path $built)) { throw 'the preparation manifest is missing; build the application first' }
    Copy-Item $built $manifest
}
Write-Host ("stage: " + (Get-ChildItem $stage -File | Measure-Object).Count + " files, " + ((Get-ChildItem $stage -File | Measure-Object Length -Sum).Sum) + " bytes")

if (Test-Path $zip) { Remove-Item -Force $zip }
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Fastest, $false)
Write-Host ("payload.zip: " + (Get-Item $zip).Length + " bytes")

Write-Host 'publish launcher'
$launcherOut = Join-Path $OutDir 'launcher'
& $dotnet publish (Join-Path $PSScriptRoot '..\src\DqixLauncher\DqixLauncher.csproj') -c Release -r win-x64 -o $launcherOut -p:PayloadZip=$zip
if ($LASTEXITCODE -ne 0) { throw "launcher publish failed: $LASTEXITCODE" }

$one = Join-Path $launcherOut 'DQIXAssetExplorer.exe'
if (-not (Test-Path $one)) { throw "no launcher exe in $launcherOut" }
Copy-Item $one (Join-Path $OutDir 'DQIXAssetExplorer.exe') -Force
# The LGPL notice ships beside the download, where a user can find it without opening the package.
Copy-Item (Join-Path $PSScriptRoot '..\tools\ffmpeg\LICENSE.txt') (Join-Path $OutDir 'FFmpeg-LICENSE.txt') -Force
Copy-Item (Join-Path $PSScriptRoot '..\tools\ffmpeg\README.txt') (Join-Path $OutDir 'FFmpeg-NOTICE.txt') -Force
# Apicula is 0BSD. Its licence and source note ship beside the download and are installed
# into the workspace tools folder with the converter.
Copy-Item (Join-Path $PSScriptRoot '..\apicula-latest-windows\LICENSE.txt') (Join-Path $OutDir 'Apicula-LICENSE.txt') -Force
Copy-Item (Join-Path $PSScriptRoot '..\apicula-latest-windows\SOURCE.txt') (Join-Path $OutDir 'Apicula-SOURCE.txt') -Force
# The embedded .NET runtime's licence and third-party notices.
Copy-Item (Join-Path $PSScriptRoot '..\tools\dotnet\LICENSE.txt') (Join-Path $OutDir 'DotNet-LICENSE.txt') -Force
Copy-Item (Join-Path $PSScriptRoot '..\tools\dotnet\ThirdPartyNotices.txt') (Join-Path $OutDir 'DotNet-THIRD-PARTY-NOTICES.txt') -Force
Write-Host ("one file: " + (Join-Path $OutDir 'DQIXAssetExplorer.exe') + " (" + (Get-Item (Join-Path $OutDir 'DQIXAssetExplorer.exe')).Length + " bytes)")
Write-Host ("notices: " + (Join-Path $OutDir 'FFmpeg-LICENSE.txt') + ", " + (Join-Path $OutDir 'FFmpeg-NOTICE.txt') + ", " + (Join-Path $OutDir 'Apicula-LICENSE.txt') + ", " + (Join-Path $OutDir 'Apicula-SOURCE.txt') + ", " + (Join-Path $OutDir 'DotNet-LICENSE.txt') + ", " + (Join-Path $OutDir 'DotNet-THIRD-PARTY-NOTICES.txt'))
