# Read-only LIA screen-layer validation. It compiles the per-file pass resolver with the screen-layer
# validator and checks every census 'screen-layer' occurrence. Nothing is written except -Out.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-screen')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'tests\perfile\DqixPerFilePass.cs'),
    (Join-Path $PSScriptRoot 'DqixScreenLayers.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$romPath = (Resolve-Path -LiteralPath $Rom).Path
$censusPath = (Resolve-Path -LiteralPath $Census).Path
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$result = [DqixScreenLayers]::Main(@($romPath, $censusPath, (Resolve-Path -LiteralPath $Out).Path))
if ($result -ne 0) { exit $result }
