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
$banks = $audit.namedTextureBankFollowup
if (@($banks.banks).Count -ne 5) { throw 'Named bank follow-up does not contain five banks.' }
if ([int]$banks.totals.apiculaPngs -ne 249 -or [int]$banks.totals.nativePngsWritten -ne 249) { throw 'Named bank PNG totals do not match the validated result.' }
if ([int]$banks.totals.pixelEqual -ne 249 -or [int]$banks.totals.pixelDifferent -ne 0) { throw 'Named bank pixel parity totals are not exact.' }
if (@($banks.fullPreparationStageTiming.stageMilliseconds.PSObject.Properties | Where-Object { $null -ne $_.Value }).Count -ne 0) { throw 'Unmeasured preparation stages must remain null.' }
Write-Output "Valid audit JSON: areas=$(@($correction.perArea).Count), missingPngs=$missingTotal, banks=$(@($banks.banks).Count), bankPixelsEqual=$($banks.totals.pixelEqual), speedComparisonValid=$($correction.speedComparisonValid)"
