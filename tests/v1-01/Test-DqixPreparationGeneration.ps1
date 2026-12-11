# The activation pointer is the whole-generation switch: it is written only for a build that has a
# checkpoint, and a failed attempt for another build leaves the previous pointer byte for byte.
# Two small mock builds prove the rule without a ROM. The stage-level crash, cancel and repair cases
# are in Test-DqixPreparationTransaction, Lock and Repair.
param(
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'),
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $App)) { throw "Build the application first: $App" }

$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('gen-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$scope = Join-Path $run 'scope'
$a = Join-Path $scope 'b-aaaaaaaaaaaa'
$b = Join-Path $scope 'b-bbbbbbbbbbbb'
New-Item -ItemType Directory -Force -Path (Join-Path $a 'checkpoint'), $b, (Join-Path $scope 'b-cccccccccccc\checkpoint') | Out-Null
Set-Content -LiteralPath (Join-Path $a 'checkpoint/viewer-checkpoint.json') -Value '{"SchemaVersion":1,"Status":"validated","Build":"A"}' -Encoding ASCII
$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $Detail" }
    $script:checks++
    Write-Host "PASS: $Name"
}

$out = & $Dotnet $App -ActivationProbe $scope -BuildA $a -BuildB $b 2>&1
$code = $LASTEXITCODE
Write-Host ($out -join "`n")
Assert 'the activation probe exits 0' ($code -eq 0) ("exit " + $code)
Assert 'the first build is activated' (($out -join "`n") -match 'pointer names A: True')
Assert 'a build without a checkpoint is refused' (($out -join "`n") -match 'failed activation: FileNotFoundException')
Assert 'the refused attempt leaves the pointer on A' (($out -join "`n") -match 'pointer still names A: True')
Assert 'the refused attempt leaves the pointer bytes unchanged' (($out -join "`n") -match 'pointer unchanged: True')
Assert 'the second build is activated after its checkpoint appears' (($out -join "`n") -match 'pointer names B: True')
Assert 'the first generation still exists' (($out -join "`n") -match 'A still exists: True')
$pointer = Join-Path $scope 'prepared-workspace.json'
Assert 'the pointer file is present' (Test-Path -LiteralPath $pointer)
$text = Get-Content -LiteralPath $pointer -Raw
Assert 'the final pointer names B' ($text -match 'b-bbbbbbbbbbbb')
Assert 'the final pointer does not replace A on disk' (Test-Path -LiteralPath (Join-Path $a 'checkpoint/viewer-checkpoint.json'))

Write-Host ''
Write-Host ("PASS: {0} generation activation checks. Evidence: {1}" -f $script:checks, $run)
exit 0
