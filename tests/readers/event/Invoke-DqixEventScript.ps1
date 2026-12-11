# Read-only run of the SB2 (.stb) reader over the event-script family of the census.
# The ROM and the census are read; only -Out is written.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-event')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixEventScript.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$json = [DqixEventScript]::Run((Resolve-Path $Rom).Path, (Resolve-Path $Census).Path, $Out)
$s = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
Write-Host ("files " + $s.Files + " parsed " + $s.Parsed + " refused " + $s.Refused + " provider failures " + $s.ProviderFailures)
Write-Host ("instructions " + $s.Instructions + " strings " + $s.Strings + " refs " + $s.StringRefs + " null " + $s.NullRefs + " unresolved " + $s.UnresolvedRefs)
$s.Reasons.PSObject.Properties | ForEach-Object { Write-Host ("  reason[" + $_.Name + "] " + $_.Value) }
Write-Host ("summary: " + $json)
