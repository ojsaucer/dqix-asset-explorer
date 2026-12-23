# Read-only framing proof for the refused data-table families. It compiles the product GPC decoder
# and LZ10 decompressor, the frozen GPC member reader and the proof, then runs it. Exit 0 means every
# member of every named family closed on its length.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-stride')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $PSScriptRoot 'DqixRefusedFamilies.cs'),
    (Join-Path $PSScriptRoot 'DqixStrideProof.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixStrideProof]::Main(@($RomPath, $Census, $Out))
exit $code
