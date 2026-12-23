# Read-only probe for refused families that live as one loose file in the ROM. It compiles the
# product LZ10 decompressor and the probe, then runs it. Writes only to -Out.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-loose'),
    [string[]]$Family = @('actname', 'itembtlprm', 'mon_moddata', 'mons_info2', 'verinfo', 'expadj', 'tv')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $PSScriptRoot 'DqixLooseFamilyProbe.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$call = @($RomPath, $Census, $Out) + $Family
$code = [DqixLooseFamilyProbe]::Main($call)
exit $code
