<# .SYNOPSIS
Focused checks for the manual accept stage: it must find the saved packaged exe and must
reject a missing, changed or wrong-commit file.

.DESCRIPTION
Uses a temporary git repository and a copy of the local Windows PowerShell executable as a
small stand-in for the 300 MB packaged exe. No product code is run or changed, and
C:\ci\artifacts is not touched; all saved copies live in a temporary folder.
#>
[CmdletBinding()]
param([string]$RepoRoot = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$pipeline = Join-Path $RepoRoot 'ci\Run-DqixPipeline.ps1'
if (!(Test-Path -LiteralPath $pipeline -PathType Leaf)) { throw ('missing pipeline script: ' + $pipeline) }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-accept-check-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tempRoot)
$checks = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw ('FAIL: ' + $Message) }
    $script:checks++
    Write-Host ('PASS: ' + $Message)
}
function Invoke-PipelineAccept([string[]]$ExtraArguments) {
    $arguments = @('-Stage', 'accept', '-RepoRoot', $fakeRepo, '-ArtifactsDirectory', $artifactsDir) + $ExtraArguments
    $out = & (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File $pipeline @arguments 2>&1
    $code = $LASTEXITCODE
    return [pscustomobject]@{ ExitCode = [int]$code; Text = (@($out) | Out-String) }
}
function Write-Receipt([string]$Commit, [string]$Path, [int64]$Bytes, [string]$Sha256, [string]$Version, [string]$ShaOverride = '') {
    $receipt = [ordered]@{
        SchemaVersion = 1
        Commit        = $Commit
        Path          = $Path
        Bytes         = $Bytes
        Sha256        = if ($ShaOverride) { $ShaOverride } else { $Sha256 }
        VersionReport = $Version
        DotnetSdk     = '10.0.405'
        BuiltAtUtc    = '2026-12-17T00:00:00Z'
    }
    [IO.File]::WriteAllText((Join-Path $fakeRepo 'dist\artifact.json'), ($receipt | ConvertTo-Json), [Text.Encoding]::ASCII)
}

try {
    $fakeRepo = Join-Path $tempRoot 'repo'
    $artifactsDir = Join-Path $tempRoot 'artifacts'
    [void][IO.Directory]::CreateDirectory($fakeRepo)
    [void][IO.Directory]::CreateDirectory((Join-Path $fakeRepo 'dist'))
    [IO.File]::WriteAllText((Join-Path $fakeRepo 'marker.txt'), 'accept check', [Text.UTF8Encoding]::new($false))
    & git -C $fakeRepo init -q
    & git -C $fakeRepo config user.email 'accept-check@example.invalid'
    & git -C $fakeRepo config user.name 'Accept Stage Check'
    & git -C $fakeRepo add -A
    & git -C $fakeRepo commit -qm 'fake accept repo'
    if ($LASTEXITCODE -ne 0) { throw 'fake repo commit failed' }
    $commit = (& git -C $fakeRepo rev-parse HEAD).Trim()
    $short = $commit.Substring(0, 12)

    $standInSource = Join-Path $PSHOME 'powershell.exe'
    $standIn = Join-Path $tempRoot 'standin.exe'
    Copy-Item -LiteralPath $standInSource -Destination $standIn
    $item = Get-Item -LiteralPath $standIn
    $standInHash = (Get-FileHash -LiteralPath $standIn -Algorithm SHA256).Hash.ToLowerInvariant()
    $standInVersion = $item.VersionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($standInVersion)) { throw 'stand-in exe has no ProductVersion' }
    $receiptPath = Join-Path $fakeRepo 'dist\DQIXAssetExplorer.exe'   # deliberately absent, like a CI checkout
    $saved = Join-Path $artifactsDir ('DQIXAssetExplorer-' + $short + '.exe')
    [void][IO.Directory]::CreateDirectory($artifactsDir)
    Copy-Item -LiteralPath $standIn -Destination $saved

    # 1. Manual gate still requires explicit confirmation.
    Write-Receipt $commit $receiptPath $item.Length $standInHash $standInVersion
    $r = Invoke-PipelineAccept @()
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'release acceptance is manual') 'accept without -ConfirmAcceptance fails'

    # 2. Saved packaged copy passes when size, SHA-256, ProductVersion and HEAD match the receipt.
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -eq 0 -and $r.Text -match ('accepted artifact ' + [regex]::Escape($saved))) 'saved exe matching the receipt is accepted'
    Assert ($r.Text -match 'sha256 matches the receipt' -and $r.Text -match 'size matches the receipt' -and $r.Text -match 'ProductVersion matches the receipt') 'accept reports size, sha256 and ProductVersion checks'

    # 3. A different file with the same size fails on SHA-256.
    $bytes = [IO.File]::ReadAllBytes($saved)
    $bytes[100] = [byte]($bytes[100] -bxor 0xFF)
    [IO.File]::WriteAllBytes($saved, $bytes)
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'sha256' -and $r.Text -match 'A different file is not accepted') 'changed saved exe fails the SHA-256 check'

    # 4. A wrong size fails before the hash check.
    Copy-Item -LiteralPath $standIn -Destination $saved
    [IO.File]::WriteAllBytes($saved, [byte[]]@(1, 2, 3))
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'bytes, the receipt says') 'wrong-size saved exe fails the size check'

    # 5. Missing saved copy and missing receipt path fails with the checked paths.
    Remove-Item -LiteralPath $saved -Force
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'no packaged exe found to accept' -and $r.Text -match 'Checked:') 'missing exe fails and names the checked paths'

    # 6. Receipt for another commit fails even when a file exists.
    Copy-Item -LiteralPath $standIn -Destination $saved
    Write-Receipt ('0' * 40) $receiptPath $item.Length $standInHash $standInVersion
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'does not belong to this pipeline commit') 'receipt for another commit fails'

    # 7. Receipt hash mismatch fails.
    Write-Receipt $commit $receiptPath $item.Length $standInHash $standInVersion ('0' * 64)
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'sha256' -and $r.Text -match 'A different file is not accepted') 'receipt hash mismatch fails'

    # 8. Receipt ProductVersion mismatch fails.
    Write-Receipt $commit $receiptPath $item.Length $standInHash '9.9.9.9'
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -ne 0 -and $r.Text -match 'ProductVersion') 'receipt ProductVersion mismatch fails'

    # 9. Local fallback: the receipt path beside the receipt is still accepted when the saved copy is absent.
    Remove-Item -LiteralPath $saved -Force
    Copy-Item -LiteralPath $standIn -Destination $receiptPath
    Write-Receipt $commit $receiptPath $item.Length $standInHash $standInVersion
    $r = Invoke-PipelineAccept @('-ConfirmAcceptance')
    Assert ($r.ExitCode -eq 0 -and $r.Text -match 'accepted artifact' -and $r.Text -match 'verifying') 'local receipt-path copy is accepted when the saved copy is absent'

    Write-Host ('PASS: ' + $checks + ' accept stage checks; temporary files removed')
} finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
}
