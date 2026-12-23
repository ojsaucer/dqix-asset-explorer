# Read-only probe. Compiles the frozen refused-family reader and the probe, then prints the measured
# facts for the families named on the command line. Writes only to -Out.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-probe'),
    [string[]]$Family = @('actdt_a', 'actdt_b', 'mon_trv1', 'mon_trv2')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot '..\..\..\src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $PSScriptRoot '..\..\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $PSScriptRoot 'DqixRefusedFamilies.cs'),
    (Join-Path $PSScriptRoot 'DqixRefusedProbe.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$call = @($RomPath, $Census, $Out) + $Family
$code = [DqixRefusedProbe]::Main($call)
exit $code
