[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$ComparisonJson)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$document = Get-Content -LiteralPath (Resolve-Path -LiteralPath $ComparisonJson).Path -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($bank in @($document.banks)) {
    Write-Output ("{0}: bankTextures={1}; Apicula={2}; native={3}; matched={4}; equal={5}; different={6}; missing={7}; extra={8}; default-disabled-native={9}" -f $bank.bank,$bank.texturesInBank,$bank.apiculaPngs,$bank.nativePngsWritten,$bank.matchedNames,$bank.pixelEqualCount,$bank.pixelDifferentCount,@($bank.missingNames).Count,@($bank.extraNames).Count,$bank.defaultDisabledOutputCount)
    foreach ($name in @($bank.unprovenNames)) { Write-Output ('  unproven: ' + [string]$name) }
}
