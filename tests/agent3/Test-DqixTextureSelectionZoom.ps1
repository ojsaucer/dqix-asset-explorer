[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $PSScriptRoot 'DqixTextureInspectorSelectionZoom\DqixTextureInspectorSelectionZoom.csproj'
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
    elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
    elseif (Test-Path -LiteralPath 'J:\dotnet-sdk-10\dotnet.exe') { 'J:\dotnet-sdk-10\dotnet.exe' }
    else { 'dotnet' }
$env:DOTNET_CLI_HOME = 'J:\.dotnet-home-texture-tests'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$log = Join-Path $repo 'texture-selection-zoom-test.log'
$oldErrorActionPreference = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $outputLines = & $dotnet run --configuration Release --project $project 2>&1
    $exitCode = $LASTEXITCODE
} finally { $ErrorActionPreference = $oldErrorActionPreference }
$output = ($outputLines | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
[IO.File]::WriteAllText($log, $output, [Text.UTF8Encoding]::new($false))
if ($exitCode -ne 0) { Write-Output $output; throw "Texture selection zoom regression failed with exit code $exitCode." }
if ($output -notmatch 'TEXTURE_SELECTION_ZOOM\|PASS\|A->300%->B\|zoom=300%') { Get-Content -LiteralPath $log; throw 'Texture selection zoom pass marker was not emitted.' }
Write-Output 'PASS: selecting texture B preserves the live 300% inspector zoom after selecting A.'
