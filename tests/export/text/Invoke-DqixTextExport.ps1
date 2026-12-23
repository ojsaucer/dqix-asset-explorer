# Read-only text export. It compiles the verified per-file container reader, the two proved text
# framings, the frozen GPC member decoder (for itemexpl, item_tmn and the item-name id column) and
# the exporter, then runs it. It writes only to -Out; the ROM is opened read-only.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-textexport')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'tests\perfile\DqixPerFilePass.cs'),
    (Join-Path $root 'tests\readers\datatables\DqixDataTables.cs'),
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $root 'tests\readers\refused\DqixRefusedFamilies.cs'),
    (Join-Path $root 'tests\readers\refused\DqixItemIds.cs'),
    (Join-Path $PSScriptRoot 'DqixTextExport.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixTextExport]::Main(@($RomPath, $Census, $Out))
exit $code
