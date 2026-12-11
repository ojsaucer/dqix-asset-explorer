# Read-only proof that every census occurrence has bytes, identity, length, SHA-256, ancestry and a
# refusal cause. It compiles one file and writes only to -Out. The ROM is read in place.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$Census,
    [string]$Out = (Join-Path $env:TEMP 'a03-export-proof')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixCensusExportProof.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixCensusExportProof]::Main(@((Resolve-Path $Rom).Path, (Resolve-Path $Census).Path, $Out))
exit $code
