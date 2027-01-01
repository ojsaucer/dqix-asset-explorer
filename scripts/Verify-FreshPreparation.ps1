<#
.SYNOPSIS
Runs a complete fresh ROM preparation under the shared lock and reports its final receipts.
.DESCRIPTION
The workspace must be absent or empty. This script always uses Prepare-DqixWorkspace.ps1,
which acquires the shared rom-prep lock; it has no lock-bypass switch. A held gate lock
causes the preparation wrapper to refuse, and the caller can rerun this script afterward.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RomPath,
    [Parameter(Mandatory=$true)][string]$Workspace
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$rom = [IO.Path]::GetFullPath($RomPath)
$workspaceRoot = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $rom -PathType Leaf)) { throw "ROM file is missing: $rom" }
if (Test-Path -LiteralPath $workspaceRoot) {
    if (!(Test-Path -LiteralPath $workspaceRoot -PathType Container)) { throw 'Fresh workspace path exists and is not a directory.' }
    if (@(Get-ChildItem -LiteralPath $workspaceRoot -Force).Count -ne 0) {
        throw "Fresh workspace must be empty; refusing to reuse or delete files in $workspaceRoot"
    }
}

# Deliberately do not expose or pass SkipExclusiveLock. The wrapper owns lock acquisition.
& "$PSScriptRoot\Prepare-DqixWorkspace.ps1" -RomPath $rom -Workspace $workspaceRoot -Force -NoGui

. "$PSScriptRoot\DqixWorkspace.ps1"
if (!('DqixRomImport' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixRomImport.cs')
}
$identity = [DqixRomImport]::Read($rom)
if (!$identity.Supported) { throw "ROM is not supported: $($identity.Reason)" }
$scope = [DqixRomImport]::ResolveWorkspace($identity, $workspaceRoot)
$prepared = Read-DqixPreparedWorkspace $scope $identity.SHA256
if ($null -eq $prepared) { throw "Preparation returned without a prepared-workspace pointer: $scope" }

$checkpoint = Get-DqixLocalPath $prepared.Checkpoint
$checkpointHash = (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash.ToLowerInvariant()
if ($checkpointHash -ine $prepared.CheckpointSHA256) { throw 'Final checkpoint hash does not match prepared-workspace.json.' }
$buildDirectory = Split-Path -Parent (Split-Path -Parent $checkpoint)
$receiptPath = Join-Path $buildDirectory 'stage-checkpoint.json'
if (!(Test-Path -LiteralPath $receiptPath -PathType Leaf)) { throw "Final checkpoint stage receipt is missing: $receiptPath" }
$receipt = Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
$checkpointEntry = @($receipt.Files | Where-Object { $_.Path -match '(?i)(?:^|[\\/])checkpoint[\\/]viewer-checkpoint\.json$' })
if ($checkpointEntry.Count -ne 1 -or $checkpointEntry[0].SHA256 -ine $checkpointHash) {
    throw 'Final checkpoint stage receipt does not bind exactly one matching checkpoint file.'
}
$receiptHash = (Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash.ToLowerInvariant()
$stageReceipts = @(Get-ChildItem -LiteralPath $buildDirectory -File -Filter 'stage-*.json' |
    ForEach-Object { $_.BaseName.Substring('stage-'.Length) } | Sort-Object)
if ($stageReceipts.Count -eq 0) { throw 'No completed stage receipts were found beside the final checkpoint.' }

Write-Output ("FINAL_CHECKPOINT_SHA256=" + $checkpointHash)
Write-Output ("CHECKPOINT_STAGE_RECEIPT_SHA256=" + $receiptHash)
Write-Output ("CHECKPOINT_PATH=" + $checkpoint)
Write-Output ("STAGES=" + ($stageReceipts -join ','))
