# Read-only. Compiles the verified per-file container reader and the shape census, then runs it.
# It writes only to -Out. It never writes to the ROM or a prepared workspace.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-script')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'tests\perfile\DqixPerFilePass.cs'),
    (Join-Path $PSScriptRoot 'DqixScriptShapes.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixScriptShapes]::Main(@($RomPath, $Census, $Out))
exit $code
