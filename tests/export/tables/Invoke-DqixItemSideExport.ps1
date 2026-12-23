# Read-only typed export for itemplace2 and itemdrop2. It compiles the frozen GPC member decoder,
# the item-name id column reader and the exporter, then runs it. It writes only to -Out; the ROM is
# opened read-only.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-itemside')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $root 'tests\readers\refused\DqixRefusedFamilies.cs'),
    (Join-Path $root 'tests\readers\refused\DqixItemIds.cs'),
    (Join-Path $PSScriptRoot 'DqixItemSideExport.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixItemSideExport]::Main(@($RomPath, $Census, $Out))
exit $code
