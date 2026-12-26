<# .SYNOPSIS
Probe-independent audit and verifier for the 415 refused texture-member rows.

.DESCRIPTION
Reads the scoped completion manifest and a prepared DQIX workspace copy, resolves the real
bytes for every refused texture-member row, and independently parses NCGR/NCLR/NCER and
BNCG/BNCL/BNSC data. It applies only rules that hold on the reference evidence and the real
files:
  R1: loose NCGR rows resolve same-directory exact-stem NCER/NCLR companions, then use the
      existing strict one-each and full-tile-coverage checks.
  R2: multi-set containers (cell_cm_<lang>.pac) use unique structural perfect matching between
      NCER, NCGR and NCLR by full tile coverage and palette-bank slots.
Every converted row is rendered by an independent rasterizer and compared pixel-for-pixel with
the production DqixNitroCellRaster.Compose output (second source). Rows that stay refused are
grouped with a named cause. The mode-2 addressing defect is measured against production Compose.
No ROM bytes or PNG assets are committed; only hashes and row facts are written to -EvidenceOutPath.

Agent 1 owns this file. It does not edit Agent 2/Agent 3 files.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [Parameter(Mandatory = $true)][string]$WorkspacePath,
    [string]$ScopedManifestPath = '',
    [string]$EvidenceOutPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
if ([string]::IsNullOrWhiteSpace($ScopedManifestPath)) { $ScopedManifestPath = Join-Path $RepoRoot 'docs\workbench\manifests\preview-completion-scoped-2026-12-26.csv' }
$WorkspacePath = (Resolve-Path -LiteralPath $WorkspacePath).Path
if (!(Test-Path -LiteralPath $ScopedManifestPath -PathType Leaf)) { throw ('Scoped manifest is missing: ' + $ScopedManifestPath) }

Add-Type -AssemblyName System.Drawing
$auditPath = Join-Path $PSScriptRoot 'DqixTextureMemberPairingAudit.cs'
$production = @(
    (Join-Path $RepoRoot 'src\DqixDesktop\Graphics\DqixGraphics.cs'),
    (Join-Path $RepoRoot 'src\DqixDesktop\Graphics\DqixNitroCell.cs'),
    (Join-Path $RepoRoot 'src\DqixDesktop\Containers\DqixNarc.cs'),
    $auditPath
)
Add-Type -Path $production -ReferencedAssemblies System.Drawing

try {
    $result = [DqixTextureMemberAudit]::Run($RepoRoot, $WorkspacePath, $ScopedManifestPath, $EvidenceOutPath)
} catch {
    Write-Output ('FAIL: ' + $_.Exception.Message)
    if ($_.Exception.InnerException) { Write-Output ('INNER: ' + $_.Exception.InnerException.Message) }
    exit 1
}
if (-not $result.Ok) {
    Write-Output $result.Summary
    exit 1
}
if (-not [string]::IsNullOrWhiteSpace($EvidenceOutPath)) {
    $dir = Split-Path -Parent $EvidenceOutPath
    if (![string]::IsNullOrWhiteSpace($dir) -and !(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
    $json = $result.Evidence | ConvertTo-Json -Depth 15
    [IO.File]::WriteAllText($EvidenceOutPath, $json + [Environment]::NewLine, (New-Object System.Text.UTF8Encoding($false)))
    Write-Output ('EVIDENCE_WRITTEN ' + $EvidenceOutPath)
}
Write-Output $result.Summary
exit 0
