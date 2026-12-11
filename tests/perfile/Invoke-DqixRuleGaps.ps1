# Read-only rule-gap measurement. It compiles the one tool and runs it on the ROM and the census CSV.
# Results go to -Out only; the ROM is opened read-only.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$Census,
    [string]$Out = (Join-Path $env:TEMP 'a03-rule-gaps')
)
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'DqixRuleGaps.cs'
Add-Type -Path $source -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$romPath = (Resolve-Path -LiteralPath $Rom).Path
$censusPath = (Resolve-Path -LiteralPath $Census).Path
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path
$code = [DqixRuleGaps]::Main(@($romPath, $censusPath, $outPath))
Write-Host ("exit " + $code)
exit $code
