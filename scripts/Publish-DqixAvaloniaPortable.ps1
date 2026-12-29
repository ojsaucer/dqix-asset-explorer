param(
    [string]$OutputDirectory = 'C:\ci\artifacts',
    [string]$PreparedWorkspace
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$vswhereDirectory = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer'
if (Test-Path (Join-Path $vswhereDirectory 'vswhere.exe')) {
    $env:PATH = $vswhereDirectory + ';' + $env:PATH
}

$commit = (& git -C $repo rev-parse --short=8 HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or -not $commit) { throw 'Could not read the source commit.' }
$finalExe = Join-Path $OutputDirectory ("DQIXAssetExplorer-{0}.exe" -f $commit)
if (Test-Path -LiteralPath $finalExe) { throw "Output already exists; refusing to replace it: $finalExe" }
if (-not (Test-Path -LiteralPath $OutputDirectory)) {
    New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
}

$stageRoot = Join-Path $env:TEMP ("dqix-avalonia-publish-{0}" -f [guid]::NewGuid().ToString('N'))
$appStage = Join-Path $stageRoot 'app'
$launcherStage = Join-Path $stageRoot 'launcher'
$payload = Join-Path $stageRoot 'payload.zip'
New-Item -ItemType Directory -Path $stageRoot | Out-Null

Write-Host "Publishing Avalonia shell from $commit"
& $dotnet publish (Join-Path $repo 'src\DqixAvalonia\DqixAvalonia.csproj') -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -o $appStage
if ($LASTEXITCODE -ne 0) { throw "Avalonia publish failed with exit code $LASTEXITCODE" }

$appExe = Join-Path $appStage 'DQIXAssetExplorer.Avalonia.exe'
if (-not (Test-Path -LiteralPath $appExe)) { throw "Avalonia publish did not create $appExe" }
Move-Item -LiteralPath $appExe -Destination (Join-Path $appStage 'DQIXAssetExplorer.exe')
$apiculaDirectory = Join-Path $appStage 'apicula-latest-windows'
if (-not (Test-Path -LiteralPath $apiculaDirectory)) {
    New-Item -ItemType Directory -Path $apiculaDirectory | Out-Null
}
foreach ($name in @('apicula.exe', 'LICENSE.txt', 'SOURCE.txt')) {
    $source = Join-Path $repo (Join-Path 'apicula-latest-windows' $name)
    if (-not (Test-Path -LiteralPath $source)) { throw "Required apicula payload file is missing: $source" }
    Copy-Item -LiteralPath $source -Destination (Join-Path $apiculaDirectory $name)
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($appStage, $payload, [System.IO.Compression.CompressionLevel]::Fastest, $false)

Write-Host 'Publishing the self-contained launcher with embedded payload'
& $dotnet publish (Join-Path $repo 'src\DqixLauncher\DqixLauncher.csproj') -c Release -r win-x64 `
    --self-contained true -p:PayloadZip=$payload -p:DebugType=None -o $launcherStage
if ($LASTEXITCODE -ne 0) { throw "Launcher publish failed with exit code $LASTEXITCODE" }
$launcherExe = Join-Path $launcherStage 'DQIXAssetExplorer.exe'
if (-not (Test-Path -LiteralPath $launcherExe)) { throw "Launcher publish did not create $launcherExe" }
Copy-Item -LiteralPath $launcherExe -Destination $finalExe

$file = Get-Item -LiteralPath $finalExe
$sha = (Get-FileHash -LiteralPath $finalExe -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "Artifact: $($file.FullName)"
Write-Host "Bytes: $($file.Length)"
Write-Host "SHA-256: $sha"
Write-Host "Version: 0.8.0"
Write-Host "Apicula payload: embedded in launcher payload, extracted to workspace Runtime\tools\apicula-latest-windows\apicula.exe on first launch"
