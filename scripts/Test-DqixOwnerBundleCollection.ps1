<#
.SYNOPSIS
Runs the owner request's own collection block and feeds the result to the intake.
.DESCRIPTION
The request document tells the owner which directories to copy and which two
listing files to generate. If that block drifts away from what the intake accepts,
the owner discovers it after collecting gigabytes. This fixture closes that gap: it
extracts the PowerShell block from
docs/workbench/rom-gated-artifacts-request.md at run time, points it at a synthetic
prepared build, runs it verbatim, and then runs the documented intake command
against the bundle it produced.

It asserts the block exists and still names the required pieces, that it copies
the stage directories and not UNPACKED itself, that both listing files appear with
the columns the intake reads, that the manifest covers every bundled file, that the
documented intake command exits 0 with an accepted receipt, and that a second
collection run over the same paths is still accepted.

ROM-free: the "prepared build" is synthetic. Artifacts stay under
TEST_BUNDLE_COLLECTION\run-<guid>.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if (-not $TestRoot) { $TestRoot = Get-DqixTestRoot 'obc'; $ownTestRoot = $true }
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run-' + [Guid]::NewGuid().ToString('N'))
$build = Join-Path $run 'build\scope\b-synthetic'
$bundle = Join-Path $run 'bundle'
$receipt = Join-Path $run 'intake-receipt.json'
$checks = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition, [string]$detail) {
    if (-not $condition) { throw "FAIL: $name $(if ($detail) { '(' + $detail + ')' })" }
    $checks.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function Write-Utf8([string]$path, [string]$text) {
    $directory = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path))
    if ($directory -and -not (Test-Path -LiteralPath $directory)) { [IO.Directory]::CreateDirectory($directory) | Out-Null }
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}
try {
    # A synthetic prepared build with the layout the document describes.
    $romHash = ('CD' * 32)
    Write-Utf8 (Join-Path $build 'checkpoint\assets.csv') ("NamespaceId,AssetId,PixelHash,Path,Width,Height,OccurrenceCount`r`nns,asset:one,deadbeef,..\textures\one.png,2,3,1`r`n")
    Write-Utf8 (Join-Path $build 'checkpoint\occurrences.csv') ("AssetId,Path,CanonicalPath,Source,OriginalId`r`nasset:one,..\textures\one.png,..\textures\one.png,alias,alias-1`r`n")
    Write-Utf8 (Join-Path $build 'checkpoint\candidates.csv') ("AssetId,Path`r`nasset:one,..\textures\one.png`r`n")
    Write-Utf8 (Join-Path $build 'checkpoint\review.csv') ("AssetId,Status`r`nasset:one,accepted`r`n")
    Write-Utf8 (Join-Path $build 'checkpoint\summary.json') ('{"RomSHA256":"' + $romHash + '","CanonicalAssets":1,"Occurrences":1}')
    Write-Utf8 (Join-Path $build 'checkpoint\viewer-checkpoint.json') ('{"RomSHA256":"' + $romHash + '","CanonicalAssets":1,"Occurrences":1}')
    Write-Utf8 (Join-Path $build 'TEXTURE_EXPORT\files.csv') ("Path,Bytes,SHA256`r`ntextures/one.png,15,$romHash`r`n")
    Write-Utf8 (Join-Path $build 'TEXTURE_EXPORT\summary.json') ('{"Files":1}')
    Write-Utf8 (Join-Path $build 'TEXTURE_LIBRARY\textures\one.png') 'synthetic-bytes'
    Write-Utf8 (Join-Path $build 'TEXTURE_METADATA\extra.json') ('{"Note":"stage present"}')
    Write-Utf8 (Join-Path $build 'UNPACKED\a.bin') 'unpacked-a'
    Write-Utf8 (Join-Path $build 'UNPACKED\sub\b.bin') 'unpacked-b'
    # The collection block, taken from the document itself so drift is measured.
    $documentPath = Join-Path $PSScriptRoot '..\docs\workbench\rom-gated-artifacts-request.md'
    Assert 'the owner request exists' (Test-Path -LiteralPath $documentPath -PathType Leaf)
    $document = Get-Content -LiteralPath $documentPath -Raw
    $blocks = [regex]::Matches($document, '(?s)```powershell\r?\n(.*?)```')
    $collection = $null
    foreach ($block in $blocks) {
        $text = $block.Groups[1].Value
        if ($text -match 'bundle-manifest\.csv' -and $text -match 'UNPACKED-listing\.csv') { $collection = $text; break }
    }
    Assert 'the document still contains the collection block' ($null -ne $collection)
    foreach ($piece in @('checkpoint', 'TEXTURE_LIBRARY', 'TEXTURE_EXPORT', 'UNPACKED-listing.csv', 'bundle-manifest.csv', 'Get-FileHash')) {
        Assert "the collection block still names $piece" ($collection -match [regex]::Escape($piece))
    }
    # Point the block at the synthetic build. Only the two path assignments are
    # rewritten; everything else runs as the document writes it.
    $code = [regex]::Replace($collection, '(?m)^\$build\s*=.*$', { param($m) '$build = ' + "'" + $build + "'" })
    $code = [regex]::Replace($code, '(?m)^\$bundle\s*=.*$', { param($m) '$bundle = ' + "'" + $bundle + "'" })
    Assert 'the block was pointed at the synthetic build' ($code -match [regex]::Escape($build) -and $code -match [regex]::Escape($bundle))
    Invoke-Expression $code
    Assert 'the block produced the bundle root' (Test-Path -LiteralPath $bundle -PathType Container)
    foreach ($directory in @('checkpoint', 'TEXTURE_EXPORT', 'TEXTURE_LIBRARY', 'TEXTURE_METADATA')) {
        Assert "the block copied $directory" (Test-Path -LiteralPath (Join-Path $bundle $directory) -PathType Container)
    }
    Assert 'the block does not copy the extracted tree itself' (-not (Test-Path -LiteralPath (Join-Path $bundle 'UNPACKED')))
    $listingPath = Join-Path $bundle 'UNPACKED-listing.csv'
    Assert 'the block writes the UNPACKED listing' (Test-Path -LiteralPath $listingPath -PathType Leaf)
    $listing = @(Import-Csv -LiteralPath $listingPath)
    Assert 'the listing covers every extracted file' ($listing.Count -eq 2)
    Assert 'the listing carries length and SHA256' ($listing[0].PSObject.Properties['Length'] -and $listing[0].PSObject.Properties['SHA256'] -and ([string]$listing[0].SHA256) -match '^[A-Fa-f0-9]{64}$')
    $manifestPath = Join-Path $bundle 'bundle-manifest.csv'
    Assert 'the block writes the bundle manifest' (Test-Path -LiteralPath $manifestPath -PathType Leaf)
    $manifest = @(Import-Csv -LiteralPath $manifestPath)
    $onDisk = @(Get-ChildItem -LiteralPath $bundle -Recurse -File | Where-Object Name -ne 'bundle-manifest.csv')
    Assert 'the manifest covers every bundled file' ($manifest.Count -eq $onDisk.Count) ('manifest=' + $manifest.Count + ' disk=' + $onDisk.Count)
    Assert 'the manifest does not list itself' (@($manifest | Where-Object { [IO.Path]::GetFileName([string]$_.FullName) -eq 'bundle-manifest.csv' }).Count -eq 0)
    Assert 'the manifest carries the columns the intake reads' ($manifest[0].PSObject.Properties['FullName'] -and $manifest[0].PSObject.Properties['Length'] -and $manifest[0].PSObject.Properties['SHA256'])
    # The documented intake command, run as the owner would run it.
    $intakePath = Join-Path $PSScriptRoot 'Test-DqixOwnerBundle.ps1'
    $intakeOutput = & powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $intakePath -BundlePath $bundle -ReceiptPath $receipt 2>&1
    $intakeExit = $LASTEXITCODE
    Write-Utf8 (Join-Path $run 'intake.log') ((@($intakeOutput) | ForEach-Object { [string]$_ }) -join "`n")
    Assert 'the documented intake command exits 0 on the collected bundle' ($intakeExit -eq 0) $((@($intakeOutput) -join ' ') -replace '\s+', ' ').Trim()
    Assert 'the intake wrote its receipt' (Test-Path -LiteralPath $receipt -PathType Leaf)
    $accepted = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
    Assert 'the receipt accepts the bundle' ($accepted.Accepted -and $accepted.Verified -eq $accepted.Files -and [long]$accepted.Bytes -gt 0)
    Assert 'the receipt records the ROM identity the build carried' ($accepted.RomSHA256 -ceq $romHash)
    # Collecting twice over the same paths must stay acceptable.
    Invoke-Expression $code
    $secondOutput = & powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $intakePath -BundlePath $bundle -ReceiptPath $receipt 2>&1
    $secondExit = $LASTEXITCODE
    Write-Utf8 (Join-Path $run 'intake-second.log') ((@($secondOutput) | ForEach-Object { [string]$_ }) -join "`n")
    Assert 'a second collection run is still accepted' ($secondExit -eq 0) $((@($secondOutput) -join ' ') -replace '\s+', ' ').Trim()
    $secondReceipt = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
    Assert 'the second acceptance reports the same counts' ($secondReceipt.Files -eq $accepted.Files -and $secondReceipt.Verified -eq $accepted.Files -and $secondReceipt.RomSHA256 -ceq $romHash) ('first=' + $accepted.Files + '/' + $accepted.Verified + ' second=' + $secondReceipt.Files + '/' + $secondReceipt.Verified)
    Write-Host ('{0} bundle collection assertions passed; document block ran verbatim. Artifacts: {1}' -f $checks.Count, $run)
} finally {
    if ($ownTestRoot) { Clear-DqixTestRun -Path $TestRoot -Quiet }
    if (Test-Path -LiteralPath $run) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $run) { Write-Warning ('Fixture directory left behind: ' + $run) }
    }
}
