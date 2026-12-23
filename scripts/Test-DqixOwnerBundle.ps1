<#
.SYNOPSIS
Acceptance check for an owner bundle: hashes first, structure second.
.DESCRIPTION
Verifies the collected bundle before any ROM-gated work touches it:

  * bundle-manifest.csv lists every file with its length and SHA256, and every
    listed file exists with exactly those bytes;
  * the required stage directories exist (checkpoint, TEXTURE_EXPORT,
    TEXTURE_LIBRARY), and the optional ones are reported rather than demanded;
  * the checkpoint holds its required files and its CSV headers carry the
    identity columns the toolchain resolves assets through;
  * the ROM SHA256 is well formed and the checkpoint receipt, the summary and the
    bundle agree on it - a bundle whose ROM identity disagrees with itself is
    refused instead of being used.

Without -BundlePath the suite checks this same code on synthetic bundles under a
temporary directory: a good bundle passes and each corrupted one is refused for
its own named reason. That mode is ROM-free and gated; -BundlePath is the
owner-facing use and needs a real bundle.

Numbers are printed and written to a receipt; the assertions are about refusals.
#>
[CmdletBinding()]
param([string]$BundlePath, [string]$ReceiptPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$requiredDirectories = @('checkpoint', 'TEXTURE_EXPORT', 'TEXTURE_LIBRARY')
$optionalDirectories = @('TEXTURE_METADATA', 'TEXTURE_2D', 'TEXTURE_MAPS', 'TEXTURE_CANDIDATES',
    'TEXTURE_CONTEXT', 'FONT_MASK_LIBRARY', 'SYMBOL_LIBRARY_ROM')
$requiredCheckpointFiles = @('assets.csv', 'occurrences.csv', 'candidates.csv', 'review.csv', 'summary.json')
$requiredAssetColumns = @('AssetId', 'Path')
$requiredOccurrenceColumns = @('AssetId', 'Path')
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
function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant() }
function Get-Relative([string]$root, [string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    $base = [IO.Path]::GetFullPath($root).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    return $full.Substring($base.Length).TrimStart([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
}
function Read-CsvHeader([string]$path) {
    # ReadAllLines, not ReadLines: a lazy enumerable keeps the file handle open
    # and a later delete of the bundle fails with a sharing violation.
    $lines = [IO.File]::ReadAllLines($path)
    if ($lines.Count -eq 0) { throw "Empty CSV: $path" }
    return @($lines[0].Split(',') | ForEach-Object { $_.Trim().Trim('"') })
}
function Test-BundleManifest([string]$bundle) {
    $manifestPath = Join-Path $bundle 'bundle-manifest.csv'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'bundle-manifest.csv is missing from the bundle root.' }
    $rows = @(Import-Csv -LiteralPath $manifestPath)
    if ($rows.Count -eq 0) { throw 'bundle-manifest.csv lists no files.' }
    foreach ($column in @('FullName', 'Length', 'SHA256')) {
        if (-not $rows[0].PSObject.Properties[$column]) { throw "bundle-manifest.csv is missing the $column column." }
    }
    $missing = New-Object 'System.Collections.Generic.List[string]'
    $wrongLength = New-Object 'System.Collections.Generic.List[string]'
    $wrongHash = New-Object 'System.Collections.Generic.List[string]'
    $selfReferential = 0
    $verified = 0
    $bytes = 0L
    foreach ($row in $rows) {
        $relative = [string]$row.FullName
        if ([IO.Path]::IsPathRooted($relative)) { $relative = Get-Relative $bundle $relative }
        # A manifest cannot vouch for its own bytes, and a collection pass that
        # enumerated while writing lists itself. Such a row is counted, not trusted.
        if ($relative -eq 'bundle-manifest.csv') { $selfReferential++; continue }
        $target = Join-Path $bundle $relative
        if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { $missing.Add($relative); continue }
        $length = (Get-Item -LiteralPath $target).Length
        if ([string]$row.Length -ne '' -and [long]$row.Length -ne $length) { $wrongLength.Add($relative); continue }
        if ((Get-Sha256 $target) -ne ([string]$row.SHA256).Trim().ToUpperInvariant()) { $wrongHash.Add($relative); continue }
        $verified++
        $bytes += $length
    }
    return [pscustomobject]@{ Rows = $rows.Count; SelfReferential = $selfReferential; Verified = $verified; Bytes = $bytes; Missing = $missing; WrongLength = $wrongLength; WrongHash = $wrongHash; Path = $manifestPath }
}
function Test-BundleStructure([string]$bundle) {
    $missingDirectories = @($requiredDirectories | Where-Object { -not (Test-Path -LiteralPath (Join-Path $bundle $_) -PathType Container) })
    $presentOptional = @($optionalDirectories | Where-Object { Test-Path -LiteralPath (Join-Path $bundle $_) -PathType Container })
    $checkpoint = Join-Path $bundle 'checkpoint'
    $missingFiles = @($requiredCheckpointFiles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $checkpoint $_) -PathType Leaf) })
    $assetHeader = @()
    $occurrenceHeader = @()
    if (-not ($missingFiles -contains 'assets.csv')) { $assetHeader = Read-CsvHeader (Join-Path $checkpoint 'assets.csv') }
    if (-not ($missingFiles -contains 'occurrences.csv')) { $occurrenceHeader = Read-CsvHeader (Join-Path $checkpoint 'occurrences.csv') }
    $missingAssetColumns = @($requiredAssetColumns | Where-Object { $assetHeader -notcontains $_ })
    $missingOccurrenceColumns = @($requiredOccurrenceColumns | Where-Object { $occurrenceHeader -notcontains $_ })
    return [pscustomobject]@{
        MissingDirectories = $missingDirectories; PresentOptional = $presentOptional
        MissingCheckpointFiles = $missingFiles
        MissingAssetColumns = $missingAssetColumns; MissingOccurrenceColumns = $missingOccurrenceColumns
        AssetHeader = $assetHeader; OccurrenceHeader = $occurrenceHeader
    }
}
function Test-RomIdentity([string]$bundle) {
    $summaryPath = Join-Path $bundle 'checkpoint\summary.json'
    $receiptPath = Join-Path $bundle 'checkpoint\viewer-checkpoint.json'
    $summaryHash = $null
    if (Test-Path -LiteralPath $summaryPath -PathType Leaf) {
        $summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
        foreach ($name in @('RomSHA256', 'RomSha256', 'SHA256', 'RomHash')) {
            if ($summary.PSObject.Properties[$name]) { $summaryHash = [string]$summary.$name; break }
        }
    }
    $receiptHash = $null
    $receiptAssets = $null
    $receiptOccurrences = $null
    if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
        $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
        if ($receipt.PSObject.Properties['RomSHA256']) { $receiptHash = [string]$receipt.RomSHA256 }
        if ($receipt.PSObject.Properties['CanonicalAssets']) { $receiptAssets = [int]$receipt.CanonicalAssets }
        if ($receipt.PSObject.Properties['Occurrences']) { $receiptOccurrences = [int]$receipt.Occurrences }
    }
    $wellFormed = $true
    foreach ($value in @($summaryHash, $receiptHash)) {
        if ($null -ne $value -and $value -notmatch '^[a-fA-F0-9]{64}$') { $wellFormed = $false }
    }
    $agree = $true
    if ($null -ne $summaryHash -and $null -ne $receiptHash) {
        $agree = $summaryHash.ToLowerInvariant() -eq $receiptHash.ToLowerInvariant()
    }
    return [pscustomobject]@{ SummaryHash = $summaryHash; ReceiptHash = $receiptHash; WellFormed = $wellFormed; Agree = $agree; Assets = $receiptAssets; Occurrences = $receiptOccurrences }
}
function Test-Bundle([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $manifest = Test-BundleManifest $bundle
    $structure = Test-BundleStructure $bundle
    $rom = Test-RomIdentity $bundle
    $refusals = New-Object 'System.Collections.Generic.List[string]'
    if ($manifest.Missing.Count -gt 0) { $refusals.Add('missing files: ' + ($manifest.Missing -join ', ')) }
    if ($manifest.WrongLength.Count -gt 0) { $refusals.Add('wrong length: ' + ($manifest.WrongLength -join ', ')) }
    if ($manifest.WrongHash.Count -gt 0) { $refusals.Add('wrong hash: ' + ($manifest.WrongHash -join ', ')) }
    if ($structure.MissingDirectories.Count -gt 0) { $refusals.Add('missing directories: ' + ($structure.MissingDirectories -join ', ')) }
    if ($structure.MissingCheckpointFiles.Count -gt 0) { $refusals.Add('missing checkpoint files: ' + ($structure.MissingCheckpointFiles -join ', ')) }
    if ($structure.MissingAssetColumns.Count -gt 0) { $refusals.Add('assets.csv lacks: ' + ($structure.MissingAssetColumns -join ', ')) }
    if ($structure.MissingOccurrenceColumns.Count -gt 0) { $refusals.Add('occurrences.csv lacks: ' + ($structure.MissingOccurrenceColumns -join ', ')) }
    if (-not $rom.WellFormed) { $refusals.Add('ROM SHA256 is not 64 hex digits') }
    if (-not $rom.Agree) { $refusals.Add('ROM SHA256 disagrees between summary.json and viewer-checkpoint.json') }
    return [pscustomobject]@{ Manifest = $manifest; Structure = $structure; Rom = $rom; Refusals = $refusals; Accepted = ($refusals.Count -eq 0) }
}
# The accepting path, used by -BundlePath and by the synthetic fixtures, so the
# owner-facing branch is covered by the same assertions as the refusals.
function Invoke-AcceptedBundle([string]$bundle, [string]$receiptPath) {
    $result = Test-Bundle $bundle
    Write-Host ('Bundle: {0} files listed, {1} verified, {2:N1} MB.' -f $result.Manifest.Rows, $result.Manifest.Verified, ($result.Manifest.Bytes / 1MB))
    Write-Host ('ROM SHA256: summary={0} receipt={1} agree={2}' -f $result.Rom.SummaryHash, $result.Rom.ReceiptHash, $result.Rom.Agree)
    if ($result.Refusals.Count -gt 0) { throw ('Bundle refused: ' + ($result.Refusals -join '; ')) }
    Assert 'the bundle is accepted' $result.Accepted
    Assert 'every manifest row verified' (($result.Manifest.Verified + $result.Manifest.SelfReferential) -eq $result.Manifest.Rows)
    if ($receiptPath) {
        $receipt = [pscustomobject]@{
            SchemaVersion = 1; Kind = 'dqix-owner-bundle-intake'; Bundle = [IO.Path]::GetFullPath($bundle)
            Files = $result.Manifest.Rows; Verified = $result.Manifest.Verified; Bytes = $result.Manifest.Bytes
            RomSHA256 = $result.Rom.ReceiptHash; OptionalDirectories = ($result.Structure.PresentOptional -join ','); Accepted = $true
        }
        Write-Utf8 $receiptPath ($receipt | ConvertTo-Json -Depth 4)
    }
    return $result
}
function New-SyntheticBundle([string]$root) {
    $romHash = ('AB' * 32)
    Write-Utf8 (Join-Path $root 'checkpoint\assets.csv') ("NamespaceId,AssetId,PixelHash,Path,Width,Height,OccurrenceCount`r`nns,asset:one,deadbeef,..\textures\one.png,2,3,1`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\occurrences.csv') ("AssetId,Path,CanonicalPath,Source,OriginalId`r`nasset:one,..\textures\one.png,..\textures\one.png,alias,alias-1`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\candidates.csv') ("AssetId,Path`r`nasset:one,..\textures\one.png`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\review.csv') ("AssetId,Status`r`nasset:one,accepted`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\summary.json') ('{"RomSHA256":"' + $romHash + '","CanonicalAssets":1,"Occurrences":1}')
    Write-Utf8 (Join-Path $root 'checkpoint\viewer-checkpoint.json') ('{"RomSHA256":"' + $romHash + '","CanonicalAssets":1,"Occurrences":1}')
    Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\files.csv') ("Path,Bytes,SHA256`r`ntextures/one.png,12,$romHash`r`n")
    Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\summary.json') ('{"Files":1}')
    Write-Utf8 (Join-Path $root 'TEXTURE_LIBRARY\textures\one.png') 'synthetic-bytes'
    $rows = foreach ($file in @(Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object Name -ne 'bundle-manifest.csv')) {
        [pscustomobject]@{ FullName = (Get-Relative $root $file.FullName); Length = $file.Length; SHA256 = (Get-Sha256 $file.FullName) }
    }
    $csv = @('"FullName","Length","SHA256"') + @($rows | ForEach-Object { '"' + $_.FullName + '","' + $_.Length + '","' + $_.SHA256 + '"' })
    Write-Utf8 (Join-Path $root 'bundle-manifest.csv') (($csv -join "`r`n") + "`r`n")
    return $root
}
function Copy-Bundle([string]$source, [string]$destination) {
    if (Test-Path -LiteralPath $destination) { Remove-Item -LiteralPath $destination -Recurse -Force }
    Copy-Item -LiteralPath $source -Destination $destination -Recurse -Force
    return $destination
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-bundle-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $null = Invoke-AcceptedBundle ([IO.Path]::GetFullPath($BundlePath)) $ReceiptPath
        Write-Host ('{0} bundle acceptance assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    $good = New-SyntheticBundle (Join-Path $workRoot 'good')
    $accepted = Test-Bundle $good
    Assert 'a well-formed bundle is accepted' ($accepted.Accepted -and $accepted.Refusals.Count -eq 0)
    Assert 'every manifest row is verified' ($accepted.Manifest.Verified -eq $accepted.Manifest.Rows -and $accepted.Manifest.Rows -ge 8)
    Assert 'a manifest that does not list itself is the normal case' ($accepted.Manifest.SelfReferential -eq 0)
    # A collection pass that enumerated while writing lists the manifest itself;
    # that row cannot be verified, so it is counted rather than trusted.
    $selfListed = Copy-Bundle $good (Join-Path $workRoot 'self-listed')
    $selfRows = @(Import-Csv -LiteralPath (Join-Path $selfListed 'bundle-manifest.csv'))
    $selfRows += [pscustomobject]@{ FullName = 'bundle-manifest.csv'; Length = (Get-Item -LiteralPath (Join-Path $selfListed 'bundle-manifest.csv')).Length; SHA256 = ('0' * 64) }
    $selfRows | Export-Csv -LiteralPath (Join-Path $selfListed 'bundle-manifest.csv') -NoTypeInformation -Encoding UTF8
    $selfResult = Test-Bundle $selfListed
    Assert 'a self-listed manifest row is counted, not trusted' ($selfResult.Accepted -and $selfResult.Manifest.SelfReferential -eq 1)
    Assert 'the verified byte count is measured' ($accepted.Manifest.Bytes -gt 0)
    Assert 'the ROM identity is read from both files' ($accepted.Rom.SummaryHash -and $accepted.Rom.ReceiptHash -and $accepted.Rom.Agree)
    Assert 'optional directories are reported, not demanded' ($accepted.Structure.MissingDirectories.Count -eq 0 -and $accepted.Structure.PresentOptional.Count -eq 0)
    # The accepting branch, end to end, on the same fixture the refusals use.
    $acceptReceipt = Join-Path $workRoot 'receipts\accepted.json'
    $acceptedRun = Invoke-AcceptedBundle $good $acceptReceipt
    Assert 'the accepting path reports the same counts as the check' ($acceptedRun.Manifest.Rows -eq $accepted.Manifest.Rows -and $acceptedRun.Manifest.Verified -eq $accepted.Manifest.Rows)
    Assert 'the accepting path writes its receipt' (Test-Path -LiteralPath $acceptReceipt -PathType Leaf)
    $parsedReceipt = Get-Content -LiteralPath $acceptReceipt -Raw | ConvertFrom-Json
    Assert 'the receipt records counts, bytes and ROM identity' ($parsedReceipt.Files -eq $accepted.Manifest.Rows -and $parsedReceipt.Verified -eq $accepted.Manifest.Rows -and [long]$parsedReceipt.Bytes -eq $accepted.Manifest.Bytes -and $parsedReceipt.RomSHA256 -ceq $accepted.Rom.ReceiptHash -and $parsedReceipt.Accepted)
    Assert 'the receipt names the bundle it accepted' ($parsedReceipt.Bundle -ceq [IO.Path]::GetFullPath($good))
    $firstReceiptText = [IO.File]::ReadAllText($acceptReceipt)
    $null = Invoke-AcceptedBundle $good $acceptReceipt
    Assert 'a second acceptance of the same bundle is idempotent' ($firstReceiptText -ceq [IO.File]::ReadAllText($acceptReceipt))
    $tampered = Copy-Bundle $good (Join-Path $workRoot 'tampered')
    # Same length, different bytes: the refusal must come from the hash, not the size.
    [IO.File]::WriteAllText((Join-Path $tampered 'TEXTURE_LIBRARY\textures\one.png'), 'synthetic-bytez')
    $tamperedResult = Test-Bundle $tampered
    Assert 'a changed file is refused by hash' (-not $tamperedResult.Accepted -and ($tamperedResult.Refusals -join ' ') -match 'wrong hash')
    $shortened = Copy-Bundle $good (Join-Path $workRoot 'shortened')
    $lengthPath = Join-Path $shortened 'TEXTURE_LIBRARY\textures\one.png'
    [IO.File]::WriteAllBytes($lengthPath, [byte[]]@(1, 2, 3))
    $lengthRows = @(Import-Csv -LiteralPath (Join-Path $shortened 'bundle-manifest.csv'))
    $lengthRows | Export-Csv -LiteralPath (Join-Path $shortened 'bundle-manifest.csv') -NoTypeInformation -Encoding UTF8
    $lengthResult = Test-Bundle $shortened
    Assert 'a truncated file is refused by length or hash' (-not $lengthResult.Accepted -and (($lengthResult.Refusals -join ' ') -match 'wrong length|wrong hash'))
    $refusedReceipt = Join-Path $workRoot 'receipts\refused.json'
    $refusedThrew = $false
    try { $null = Invoke-AcceptedBundle $tampered $refusedReceipt } catch { $refusedThrew = $true }
    Assert 'a refused bundle writes no receipt' ($refusedThrew -and -not (Test-Path -LiteralPath $refusedReceipt))
    $removed = Copy-Bundle $good (Join-Path $workRoot 'removed')
    Remove-Item -LiteralPath (Join-Path $removed 'TEXTURE_EXPORT\summary.json') -Force
    $removedResult = Test-Bundle $removed
    Assert 'a missing file is refused' (-not $removedResult.Accepted -and ($removedResult.Refusals -join ' ') -match 'missing files')
    $noDirectory = Copy-Bundle $good (Join-Path $workRoot 'no-stage')
    Remove-Item -LiteralPath (Join-Path $noDirectory 'TEXTURE_LIBRARY') -Recurse -Force
    $noDirectoryResult = Test-Bundle $noDirectory
    Assert 'a missing stage directory is refused' (-not $noDirectoryResult.Accepted -and ($noDirectoryResult.Refusals -join ' ') -match 'missing directories: TEXTURE_LIBRARY')
    $noCheckpointFile = Copy-Bundle $good (Join-Path $workRoot 'no-file')
    Remove-Item -LiteralPath (Join-Path $noCheckpointFile 'checkpoint\review.csv') -Force
    $noFileResult = Test-Bundle $noCheckpointFile
    Assert 'a missing checkpoint file is refused' (-not $noFileResult.Accepted -and ($noFileResult.Refusals -join ' ') -match 'missing checkpoint files: review.csv')
    $badHeader = Copy-Bundle $good (Join-Path $workRoot 'bad-header')
    Write-Utf8 (Join-Path $badHeader 'checkpoint\assets.csv') ("AssetId,Name`r`nasset:one,one`r`n")
    [IO.File]::WriteAllBytes((Join-Path $badHeader 'checkpoint\assets.csv'), [IO.File]::ReadAllBytes((Join-Path $badHeader 'checkpoint\assets.csv')))
    $rehash = @(Import-Csv -LiteralPath (Join-Path $badHeader 'bundle-manifest.csv') | ForEach-Object {
        if ($_.FullName -eq 'checkpoint\assets.csv') { [pscustomobject]@{ FullName = $_.FullName; Length = (Get-Item -LiteralPath (Join-Path $badHeader $_.FullName)).Length; SHA256 = (Get-Sha256 (Join-Path $badHeader $_.FullName)) } }
        else { $_ }
    })
    $rehash | Export-Csv -LiteralPath (Join-Path $badHeader 'bundle-manifest.csv') -NoTypeInformation -Encoding UTF8
    $badHeaderResult = Test-Bundle $badHeader
    Assert 'a checkpoint without the identity column is refused' (-not $badHeaderResult.Accepted -and ($badHeaderResult.Refusals -join ' ') -match 'assets.csv lacks: Path')
    $extra = Copy-Bundle $good (Join-Path $workRoot 'rom-mismatch')
    Write-Utf8 (Join-Path $extra 'checkpoint\summary.json') ('{"RomSHA256":"' + ('CD' * 32) + '","CanonicalAssets":1}')
    $mismatchResult = Test-Bundle $extra
    Assert 'a bundle whose ROM identity disagrees with itself is refused' (-not $mismatchResult.Accepted -and ($mismatchResult.Refusals -join ' ') -match 'disagrees')
    $malformed = Copy-Bundle $good (Join-Path $workRoot 'rom-malformed')
    Write-Utf8 (Join-Path $malformed 'checkpoint\summary.json') ('{"RomSHA256":"not-a-hash","CanonicalAssets":1}')
    Write-Utf8 (Join-Path $malformed 'checkpoint\viewer-checkpoint.json') ('{"RomSHA256":"not-a-hash","CanonicalAssets":1}')
    $malformedResult = Test-Bundle $malformed
    Assert 'a malformed ROM identity is refused' (-not $malformedResult.Accepted -and ($malformedResult.Refusals -join ' ') -match 'not 64 hex')
    $refusedResults = @($tamperedResult, $removedResult, $noDirectoryResult, $noFileResult, $badHeaderResult, $mismatchResult, $malformedResult)
    Assert 'every corrupted bundle produced a result' (@($refusedResults | Where-Object { $null -eq $_ }).Count -eq 0)
    $silent = @($refusedResults | Where-Object { $null -ne $_ -and @($_.Refusals).Count -eq 0 })
    Assert 'every refusal names its own cause' ($silent.Count -eq 0)
    Write-Host ('{0} bundle intake assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Temporary fixtures left behind: ' + $workRoot) }
    }
}
