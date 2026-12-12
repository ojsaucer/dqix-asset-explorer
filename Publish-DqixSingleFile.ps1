# One command for the single-file artifact. The normal build stays as it is; only this publishes.
# Output: src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish\DQIXAssetExplorer.exe
param(
    [string]$Output = (Join-Path $PSScriptRoot 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish')
)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$project = Join-Path $PSScriptRoot 'src\DqixDesktop\DqixDesktop.csproj'
& $dotnet publish $project -c Release -r win-x64 --self-contained true `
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
