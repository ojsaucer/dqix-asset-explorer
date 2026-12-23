# Read-only proof of the GPC2 method that iteminfo_en.gp2 uses. It compiles the product decoder
# (DqixGpcVerifier and the export rules it calls) and the proof, then runs it. The ROM is opened
# read-only.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-gpc3')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $PSScriptRoot 'DqixGpcMethod3.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixGpcMethod3]::Main(@($RomPath, $Census, $Out))
exit $code
