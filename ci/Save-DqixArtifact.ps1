<# .SYNOPSIS
Keeps a copy of the published exe outside the runner's build folder, and proves the copy.

.DESCRIPTION
The one-file exe is about 300 MB and this link cannot upload it to GitLab. It would also not
survive long in the runner's folder: the runner reuses one folder per project and the next job
cleans it. This script copies dist\DQIXAssetExplorer.exe to a folder outside that tree, named
after the commit in the receipt, and checks the copy against the receipt that the package stage
wrote. A mismatch stops the job and leaves the copy in place for inspection.

.PARAMETER RepoRoot
The tree that holds dist. Defaults to the parent of this script's folder.

.PARAMETER ArtifactsDirectory
Where the copy goes. Defaults to C:\ci\artifacts, which no job cleanup touches.

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Save-DqixArtifact.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$ArtifactsDirectory = 'C:\ci\artifacts'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path

function Fail([string]$Text) { throw ('SAVE ARTIFACT FAILED: ' + $Text) }

try {
    $dist = Join-Path $RepoRoot 'dist'
    $receiptPath = Join-Path $dist 'artifact.json'
    if (!(Test-Path -LiteralPath $receiptPath)) { Fail ('no receipt at ' + $receiptPath + '; the package stage did not finish.') }
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    $source = [string]$receipt.Path
    if (!(Test-Path -LiteralPath $source)) { $source = Join-Path $dist 'DQIXAssetExplorer.exe' }
    if (!(Test-Path -LiteralPath $source)) { Fail ('the receipt names ' + $receipt.Path + ', which is not there, and no copy sits beside the receipt.') }
    $sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sourceHash -ne [string]$receipt.Sha256) { Fail ('the exe is ' + $sourceHash + ', the receipt says ' + $receipt.Sha256 + '. Nothing was copied.') }
    $short = ([string]$receipt.Commit).Substring(0, 12)
    if (!(Test-Path -LiteralPath $ArtifactsDirectory)) { New-Item -ItemType Directory -Path $ArtifactsDirectory -Force | Out-Null }
    $target = Join-Path $ArtifactsDirectory ('DQIXAssetExplorer-' + $short + '.exe')
    Copy-Item -LiteralPath $source -Destination $target -Force
    $copy = Get-Item -LiteralPath $target
    $copyHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($copy.Length -ne [int64]$receipt.Bytes) { Fail ('the copy is ' + $copy.Length + ' bytes, the receipt says ' + $receipt.Bytes + '.') }
    if ($copyHash -ne [string]$receipt.Sha256) { Fail ('the copy is ' + $copyHash + ', the receipt says ' + $receipt.Sha256 + '.') }
    Write-Host ('SAVED ' + $target)
    Write-Host ('   bytes   ' + $copy.Length)
    Write-Host ('   sha256  ' + $copyHash)
    Write-Host ('   commit  ' + $receipt.Commit)
    Write-Host 'SAVE ARTIFACT: PASS'
    exit 0
} catch {
    Write-Host 'SAVE ARTIFACT: FAIL'
    Write-Host $_.Exception.Message
    exit 1
}
