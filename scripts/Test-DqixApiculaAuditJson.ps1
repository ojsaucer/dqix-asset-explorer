[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Path)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$fullPath = (Resolve-Path -LiteralPath $Path).Path
$audit = Get-Content -LiteralPath $fullPath -Raw -Encoding UTF8 | ConvertFrom-Json
$correction = $audit.textureExportFollowup.areaGroupedParityCorrection
if ($correction.contextCount -ne 20) { throw 'Area correction context count is not 20.' }
if (@($correction.perArea).Count -ne 18) { throw 'Area correction does not contain 18 classified rows.' }
$missingTotal = 0
foreach ($area in @($correction.perArea)) { $missingTotal += [int]$area.missingPngs }
if ($missingTotal -ne [int]$correction.missingFromNative) { throw 'Per-area missing PNG counts do not sum to the aggregate.' }
if ($correction.speedComparisonValid) { throw 'Discarded area timing is incorrectly marked comparable.' }
Write-Output "Valid audit JSON: areas=$(@($correction.perArea).Count), missingPngs=$missingTotal, speedComparisonValid=$($correction.speedComparisonValid)"
