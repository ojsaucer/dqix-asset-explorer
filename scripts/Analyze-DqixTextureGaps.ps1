<#
.SYNOPSIS
Enumerates byte-verified native targets without exporting or changing the cohort.
.DESCRIPTION
Only existing non-reparse workspace leaf paths matching coverage SHA256 are read.
Absent physical leaves use the bounded DqixCoverage verified-leaf API, preserving
root/member/leaf hashes and index proofs. Bytes are written only under new evidence.
Targets distinguish embedded texture entries, SPR parts and native tile sheets;
partial source exports are detected by source-specific replacement identities.
Wrapper-source occurrences are bound to decoded native targets through original
root/index proofs, checked DecodedRelativePath bytes and declared source hashes.
Identity mismatches remain explicit; corrected accounting is not image recovery.
Parsed Nitro targets retain exact 16-byte name slots and entry/block identities.
TextureNameBytes metadata is compared byte-for-byte; display strings never assign
palettes. InspectRawNitroNames optionally retries name-only rejections with bounded
raw-byte inspection; these targets remain evidence-needed, never image admission.
Evidence-needed palette/layout targets are not asserted to be missing PNGs.
CSV and JSON resources, targets, matches, families, errors and summary are written
to a fresh output directory. See summary.json for limitations and input hashes.
.EXAMPLE
.\Analyze-DqixTextureGaps.ps1 -OutputDirectory .\TEXTURE_LIBRARY_V2.work\gap-inventory-20261012
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDirectory,
    [string]$CoveragePath,
    [string]$ManifestDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [switch]$InspectRawNitroNames
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$WorkspaceDirectory){$WorkspaceDirectory=(Split-Path -Parent $PSScriptRoot)}
if(!$CoveragePath){$CoveragePath=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\coverage-audit\coverage.csv')}
if(!$ManifestDirectory){$ManifestDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\cohort\manifests')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not ('DqixTextureGapAnalysis' -as [type]) -and
    (@('DqixAssetContainers','DqixGraphics','DqixTextureEvidence','DqixCoverage','DqixGpcVerifier') |
        Where-Object { $_ -as [type] })) {
    $arguments = @('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',$PSCommandPath,
        '-WorkspaceDirectory',$WorkspaceDirectory,'-CoveragePath',$CoveragePath,
        '-ManifestDirectory',$ManifestDirectory,'-OutputDirectory',$OutputDirectory)
    if ($InspectRawNitroNames) { $arguments += '-InspectRawNitroNames' }
    & (Join-Path $PSHOME 'powershell.exe') @arguments
    if ($LASTEXITCODE -ne 0) { throw "Isolated gap inventory failed ($LASTEXITCODE)." }
    return
}
if (-not ('DqixTextureGapAnalysis' -as [type])) {
    Add-Type -Path @(
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixAssetContainers.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Analysis\DqixCoverage.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Analysis\DqixTextureGapAnalysis.cs')
    ) -ReferencedAssemblies @('System.Drawing','System.Core','System.Web.Extensions')
}
[DqixTextureGapAnalysis]::Run(
    [IO.Path]::GetFullPath($WorkspaceDirectory),
    [IO.Path]::GetFullPath($CoveragePath),
    [IO.Path]::GetFullPath($ManifestDirectory),
    [IO.Path]::GetFullPath($OutputDirectory), [bool]$InspectRawNitroNames)
Get-Content -LiteralPath (Join-Path $OutputDirectory 'summary.json') -Raw
