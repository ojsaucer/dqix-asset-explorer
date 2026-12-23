# One command for the single-file artifact. The normal build stays as it is; only this publishes.
# Output: src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish\DQIXAssetExplorer.exe
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish')
)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$project = Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixDesktop.csproj'
# A published file cites the commit it was built from, so the tree must be that commit and nothing else.
$dirty = @(& git -C (Split-Path -Parent $PSScriptRoot) status --porcelain --untracked-files=no)
if ($LASTEXITCODE -ne 0) { throw 'git status failed; cannot name the commit of this build.' }
if ($dirty.Count -gt 0) { throw ('The tree holds ' + $dirty.Count + ' uncommitted change(s); commit them so the exe can name a head. Nothing was published.') }
$commit = (& git -C (Split-Path -Parent $PSScriptRoot) rev-parse --short=12 HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or !$commit) { throw 'git rev-parse failed; cannot name the commit of this build.' }
Write-Host ("source commit {0}" -f $commit)
# A published file carries its preparation manifest inside itself, and the bundler reads resources at
# compile time. The manifest is written after a compile, so a normal build runs first and its manifest is
# then embedded by the publish below. Without it the exe would carry no stage keys and would refuse to
# prepare a workspace, so a missing one stops the publish here.
$binOut = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\win-x64'
& $dotnet build $project -c Release -r win-x64 -p:SourceCommit=$commit
if ($LASTEXITCODE -ne 0) { throw "build failed with exit $LASTEXITCODE; nothing was published." }
$manifest = Join-Path $binOut 'dqix-preparation-manifest.json'
if (-not (Test-Path -LiteralPath $manifest)) { throw ('the build wrote no preparation manifest at ' + $manifest + '; nothing was published.') }
Write-Host ("preparation manifest {0} ({1} bytes)" -f $manifest, (Get-Item -LiteralPath $manifest).Length)
& $dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:DqixPreparationManifest=$manifest `
    -p:SourceCommit=$commit `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=false `
    -p:DebugType=none `
    -p:SatelliteResourceLanguages=en `
    -o $Output
if ($LASTEXITCODE -ne 0) { throw "publish failed with exit $LASTEXITCODE" }
$exe = Join-Path $Output 'DQIXAssetExplorer.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "no DQIXAssetExplorer.exe in $Output" }
$item = Get-Item -LiteralPath $exe
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$others = @(Get-ChildItem -LiteralPath $Output -File | Where-Object { $_.Name -ne 'DQIXAssetExplorer.exe' } | Select-Object -ExpandProperty Name)
Write-Host ("artifact {0}" -f $exe)
Write-Host ("bytes {0}" -f $item.Length)
Write-Host ("sha256 {0}" -f $hash)
Write-Host ("other files in publish folder: {0}" -f ($(if ($others.Count -eq 0) { 'none' } else { $others -join ', ' })))
$reported = (& $exe -Version 2>&1) -join ' | '
Write-Host ("version report: {0}" -f $reported)
