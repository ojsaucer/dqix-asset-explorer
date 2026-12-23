<#
.SYNOPSIS
Build a read-only source/ancestor coverage ledger, not a full-game completeness claim.
.DESCRIPTION
Reads every top-level files.csv inventory, the selected candidate CSV, and the
current library occurrences/review/assets manifests. Independently walks UNPACKED,
hashes bytes and inspects headers without trusting extensions or export statuses.
Outputs must be fresh and outside UNPACKED and the input library. Unknown formats,
opaque compression, missing sources, unresolved reviews and alias usages block
usage completeness. SourceExported means at least one occurrence with an existing
canonical asset, not that
every frame, palette, binding or archive alias has been exported.
No source files or existing manifests are modified; no extraction tools are run.
GPC2 metadata and members are independently decompressed with exact filename CRCs,
offsets, lengths and hashes. Packed GP1 is independently decoded to validated GPC1.
Unreferenced GPC2 payload bytes remain explicit usage blockers.
SourcePath ancestor references require independently indexed member chains and
separate file/leaf hashes. Different source-root spellings require the same
physical root file and matching independently decoded index chains.
RecoveryManifestPaths optionally imports resources.csv from wrapper recovery. Every
LZ10/NARC step, original inventory ID and decoded hash is independently verified.
Valid SPR structures take priority over compression. Overlapping SPR-like headers
are accepted as LZ10 only after strict decoding to a recognized resource; malformed
sprites and unexplained decoded payloads remain blockers.
Adjacent recovery review.csv rows remain blockers. Replacement metadata is
read-only: it does not authorize editing or imply ROM write-back support.
.EXAMPLE
.\Audit-DqixTextureCoverage.ps1 -LibraryDirectory .\TEXTURE_LIBRARY -OutputDirectory .\COVERAGE
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDirectory,
    [string]$LibraryDirectory,
    [string]$CandidatePath,
    [Alias('RecoveryManifestPath')][string[]]$RecoveryManifestPaths = @(),
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    # Cancels the audit between packs. A cancelled run leaves no summary, which is the proof it stopped.
    [int]$CancelAfterSeconds = 0
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$WorkspaceDirectory){$WorkspaceDirectory=(Split-Path -Parent $PSScriptRoot)}
if(!$LibraryDirectory){$LibraryDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY')}
if(!$CandidatePath){$CandidatePath=(Join-Path $PSScriptRoot 'TEXTURE_CONTEXT_FINAL\candidates.csv')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not ('DqixCoverage' -as [type])) {
    Add-Type -Path @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Analysis\DqixCoverage.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'))
}
$token = [Threading.CancellationToken]::None
if ($CancelAfterSeconds -gt 0) {
    $source = [Threading.CancellationTokenSource]::new()
    $source.CancelAfter([TimeSpan]::FromSeconds($CancelAfterSeconds))
    $token = $source.Token
}
# Every pack prints one line to the host. Write-Verbose hid the whole run unless the caller asked for it.
[DqixCoverage]::Run(
    [IO.Path]::GetFullPath($WorkspaceDirectory),
    [IO.Path]::GetFullPath($LibraryDirectory),
    [IO.Path]::GetFullPath($CandidatePath),
    [IO.Path]::GetFullPath($OutputDirectory),
    [Action[string]] { param($message) Write-Host $message },
    [string[]]@($RecoveryManifestPaths | ForEach-Object { [IO.Path]::GetFullPath($_) }),
    $token)
Get-Content -LiteralPath (Join-Path $OutputDirectory 'summary.json') -Raw
