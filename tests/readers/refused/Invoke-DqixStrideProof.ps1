# Read-only stride proof for actdt_a, actdt_b, mon_trv1 and mon_trv2. It compiles the frozen GPC
# member decoder and the proof, then runs it. Exit 0 means every member closed on its length.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-stride')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot 'DqixRefusedFamilies.cs'),
    (Join-Path $PSScriptRoot 'DqixStrideProof.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixStrideProof]::Main(@($RomPath, $Census, $Out))
exit $code
