param(
    [string]$OutputDirectory = 'C:\ci\artifacts',
    [string]$PreparedWorkspace
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$expectedApiculaSha256 = 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8'
$expectedFfmpegSha256 = '6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d'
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

# Fail before creating a stage or launcher when an ignored/offline payload input is absent or wrong.
$apiculaExe = Join-Path $repo 'apicula-latest-windows\apicula.exe'
$ffmpegExe = Join-Path $repo 'tools\ffmpeg\ffmpeg.exe'
foreach ($required in @($apiculaExe, $ffmpegExe, (Join-Path $repo 'apicula-latest-windows\LICENSE.txt'), (Join-Path $repo 'apicula-latest-windows\SOURCE.txt'), (Join-Path $repo 'tools\ffmpeg\LICENSE.txt'), (Join-Path $repo 'tools\ffmpeg\README.txt'))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required portable payload input is missing: $required. No executable was written." }
}
$apiculaHash = (Get-FileHash -LiteralPath $apiculaExe -Algorithm SHA256).Hash.ToLowerInvariant()
if ($apiculaHash -ne $expectedApiculaSha256) { throw "Apicula SHA-256 mismatch: expected $expectedApiculaSha256, found $apiculaHash. No executable was written." }
$ffmpegHash = (Get-FileHash -LiteralPath $ffmpegExe -Algorithm SHA256).Hash.ToLowerInvariant()
if ($ffmpegHash -ne $expectedFfmpegSha256) { throw "FFmpeg SHA-256 mismatch: expected $expectedFfmpegSha256, found $ffmpegHash. No executable was written." }

if (-not (Test-Path -LiteralPath $OutputDirectory)) {
    New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
}

$stageRoot = Join-Path $OutputDirectory (".dqix-avalonia-publish-{0}" -f [guid]::NewGuid().ToString('N'))
$appStage = Join-Path $stageRoot 'app'
$launcherStage = Join-Path $stageRoot 'launcher'
$payload = Join-Path $stageRoot 'payload.zip'
New-Item -ItemType Directory -Path $stageRoot | Out-Null

Write-Host "Publishing Avalonia shell from $commit"
# The Desktop project writes the stage manifest after its build. Generate it before publishing the
# Avalonia host, then pass it into the referenced project so it is embedded in the app assembly.
$desktopProject = Join-Path $repo 'src\DqixDesktop\DqixDesktop.csproj'
& $dotnet build $desktopProject -c Release -r win-x64 -p:SourceCommit=$commit
if ($LASTEXITCODE -ne 0) { throw "Desktop manifest build failed with exit code $LASTEXITCODE; no executable was written." }
$preparationManifest = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\dqix-preparation-manifest.json'
if (-not (Test-Path -LiteralPath $preparationManifest -PathType Leaf)) {
    throw "Desktop build did not create the required preparation manifest at $preparationManifest; no executable was written."
}

& $dotnet publish (Join-Path $repo 'src\DqixAvalonia\DqixAvalonia.csproj') -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:SourceCommit=$commit -p:DqixPreparationManifest=$preparationManifest `
    -p:DebugType=None -o $appStage
if ($LASTEXITCODE -ne 0) { throw "Avalonia publish failed with exit code $LASTEXITCODE" }

$appExe = Join-Path $appStage 'DQIXAssetExplorer.Avalonia.exe'
if (-not (Test-Path -LiteralPath $appExe)) { throw "Avalonia publish did not create $appExe" }
$appExeLength = (Get-Item -LiteralPath $appExe).Length
if ($appExeLength -le 0) { throw "Avalonia publish created an empty app host at $appExe" }
$stagedManifest = Join-Path $appStage 'dqix-preparation-manifest.json'
Copy-Item -LiteralPath $preparationManifest -Destination $stagedManifest
$sourceManifestHash = (Get-FileHash -LiteralPath $preparationManifest -Algorithm SHA256).Hash.ToLowerInvariant()
$stagedManifestHash = (Get-FileHash -LiteralPath $stagedManifest -Algorithm SHA256).Hash.ToLowerInvariant()
if ($stagedManifestHash -ne $sourceManifestHash) { throw "Staged preparation manifest hash mismatch: expected $sourceManifestHash, found $stagedManifestHash. No executable was written." }
Write-Host "Preparation manifest: $stagedManifest ($((Get-Item -LiteralPath $stagedManifest).Length) bytes, SHA-256 $stagedManifestHash)"
$apiculaDirectory = Join-Path $appStage 'apicula-latest-windows'
if (-not (Test-Path -LiteralPath $apiculaDirectory)) {
    New-Item -ItemType Directory -Path $apiculaDirectory | Out-Null
}
foreach ($name in @('apicula.exe', 'LICENSE.txt', 'SOURCE.txt')) {
    $source = Join-Path $repo (Join-Path 'apicula-latest-windows' $name)
    if (-not (Test-Path -LiteralPath $source)) { throw "Required apicula payload file is missing: $source" }
    Copy-Item -LiteralPath $source -Destination (Join-Path $apiculaDirectory $name)
}
$stagedApiculaHash = (Get-FileHash -LiteralPath (Join-Path $apiculaDirectory 'apicula.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
if ($stagedApiculaHash -ne $expectedApiculaSha256) { throw "Staged apicula SHA-256 mismatch: $stagedApiculaHash. No executable was written." }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($appStage, $payload, [System.IO.Compression.CompressionLevel]::Fastest, $false)

Write-Host 'Publishing the self-contained launcher with embedded payload'
& $dotnet publish (Join-Path $repo 'src\DqixLauncher\DqixLauncher.csproj') -c Release -r win-x64 `
    --self-contained true -p:PayloadZip=$payload -p:DebugType=None -o $launcherStage
if ($LASTEXITCODE -ne 0) { throw "Launcher publish failed with exit code $LASTEXITCODE" }
$launcherExe = Join-Path $launcherStage 'DQIXAssetExplorer.exe'
if (-not (Test-Path -LiteralPath $launcherExe)) { throw "Launcher publish did not create $launcherExe" }

# Inspect the actual PE's embedded ZIP before the final output name exists. This check verifies the
# launcher's app name, pinned apicula payload, and the exact pinned FFmpeg bytes inside the app host.
try {
    & (Join-Path $repo 'tests\agent2\Test-DqixPortablePayload.ps1') -LauncherExe $launcherExe -EvidenceRoot (Join-Path $stageRoot 'payload-check')
}
catch {
    $fullOutput = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $fullStage = [IO.Path]::GetFullPath($stageRoot)
    if ($fullStage.StartsWith($fullOutput, [StringComparison]::OrdinalIgnoreCase) -and [IO.Directory]::Exists($fullStage)) {
        [IO.Directory]::Delete($fullStage, $true)
    }
    throw ("Portable payload validation failed. No final executable was written. " + $_.Exception.Message)
}

# A crash while copying must leave only a uniquely named incoming file, never the final download name.
$incomingExe = $finalExe + '.incoming-' + [guid]::NewGuid().ToString('N')
Copy-Item -LiteralPath $launcherExe -Destination $incomingExe
$stagedLauncherSha = (Get-FileHash -LiteralPath $launcherExe -Algorithm SHA256).Hash.ToLowerInvariant()
$incomingLauncherSha = (Get-FileHash -LiteralPath $incomingExe -Algorithm SHA256).Hash.ToLowerInvariant()
if ($incomingLauncherSha -ne $stagedLauncherSha) {
    throw "The staged launcher copy SHA-256 changed ($stagedLauncherSha -> $incomingLauncherSha). No final executable was written."
}
[IO.File]::Move($incomingExe, $finalExe)

$file = Get-Item -LiteralPath $finalExe
$sha = (Get-FileHash -LiteralPath $finalExe -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "Artifact: $($file.FullName)"
Write-Host "Bytes: $($file.Length)"
Write-Host "SHA-256: $sha"
Write-Host "Version: 0.8.0"
Write-Host "Apicula payload SHA-256: $apiculaHash"
Write-Host "FFmpeg resource SHA-256: $ffmpegHash"
Write-Host 'Payload validation: passed before the final executable was written'
