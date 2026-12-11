# Full archive census through the same reader the package panel uses. Every file under the prepared
# UNPACKED tree whose bytes name a container, plus a `.dat` with the PAC record shape, is read once.
# A refusal is a failure: the reader must read or name why, not skip. Real tree, no writes.
param(
    [string]$Unpacked = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'),
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'),
    [int]$MinimumContainers = 5000
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $App)) { throw "Build the application first: $App" }
if (-not (Test-Path $Unpacked)) { throw "The prepared workspace is missing: $Unpacked" }

$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('census-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $run | Out-Null
$log = Join-Path $run 'census.txt'
& $Dotnet $App -ArchiveCensus $Unpacked > $log 2>&1
$code = $LASTEXITCODE
$text = Get-Content -LiteralPath $log -Raw
Write-Host $text
Write-Host ("census exit " + $code + "; log " + $log)

$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $Detail" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Number([string]$Name) {
    $m = [regex]::Match($text, [regex]::Escape($Name) + ': (\d+)')
    if (-not $m.Success) { return -1 }
    return [int]$m.Groups[1].Value
}
$containers = Number 'containers read'
$members = Number 'members'
$named = Number 'named'
$decoded = Number 'decoded'
$animations = Number 'animation members'
$nonAscii = Number 'non-ASCII member names'
$refused = Number 'refused'
Assert 'the census exits 0' ($code -eq 0) ("exit " + $code)
Assert 'at least the minimum container count was read' ($containers -ge $MinimumContainers) ($containers.ToString())
Assert 'every read container has members' ($members -gt 0) ($members.ToString())
Assert 'every member has a stored name' ($named -eq $members) ($named.ToString() + ' of ' + $members.ToString())
Assert 'compressed members were decoded' ($decoded -gt 0) ($decoded.ToString())
Assert 'animation members were reached' ($animations -gt 0) ($animations.ToString())
Assert 'non-ASCII PAC/NARC names were decoded' ($nonAscii -gt 0) ($nonAscii.ToString())
Assert 'no container was refused' ($refused -eq 0) ($refused.ToString())
Assert 'PAC, NARC and GPC2 are all present' (($text -match 'kind PAC: \d+') -and ($text -match 'kind NARC: \d+') -and ($text -match 'kind GPC2: \d+')) 'a kind is missing'

Write-Host ''
Write-Host ("PASS: {0} archive census checks. Evidence: {1}" -f $script:checks, $run)
exit 0
