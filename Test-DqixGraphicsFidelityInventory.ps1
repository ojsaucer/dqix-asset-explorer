<#
.SYNOPSIS
Reconciles the checkpoint's identity rows against the library and the pass.
.DESCRIPTION
P2-06 inherits P1-01's reconciliation, so this suite does not re-derive identity:
it takes the checkpoint's own rows as given and asks whether they, the library's
declared counts, and the texture pass's record still describe the same set.

Checked as invariants, each a refusal when it fails:

  * the declared CanonicalAssets and Occurrences counts against the rows present,
    and ExactDuplicatesMerged against occurrences minus canonical assets;
  * every occurrence's AssetId against the canonical assets - an occurrence of an
    asset that is not canonical is a broken identity, not a coverage gap;
  * each asset's recorded OccurrenceCount against the occurrences that name it;
  * every occurrence's source against the texture pass's files.csv, by file name,
    and by SHA256 where the row carries one.

Reported as numbers, not verdicts: canonical assets and occurrences, assets by the
signature the pass recorded for their source member (the source's signature, not
the asset's), the distinct Palette values with the count whose Palette is empty,
and the assets whose image path is empty. Those are evidence for the later
fidelity work; none of them refuses, because a missing palette or image is a
finding to report, not a contradiction in the data.

Without -BundlePath it runs the same code on synthetic checkpoints (gated). With
-BundlePath it reconciles a real bundle and writes a receipt.
#>
[CmdletBinding()]
param([string]$BundlePath, [string]$ReceiptPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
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
function Read-Rows([string]$path, [string[]]$required, [string]$label) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$label is missing: $path" }
    $rows = @(Import-Csv -LiteralPath $path)
    if ($rows.Count -gt 0) {
        foreach ($column in $required) {
            if (-not $rows[0].PSObject.Properties[$column]) { throw "$label is missing the $column column." }
        }
    }
    return $rows
}
function Get-Optional([object]$row, [string]$name) {
    if ($row.PSObject.Properties[$name]) { return [string]$row.$name }
    return ''
}
function Invoke-GraphicsInventory([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $assets = @(Read-Rows (Join-Path $bundle 'checkpoint\assets.csv') @('NamespaceId', 'AssetId', 'ImagePath', 'Palette') 'checkpoint/assets.csv')
    $occurrences = @(Read-Rows (Join-Path $bundle 'checkpoint\occurrences.csv') @('NamespaceId', 'AssetId', 'SourcePath', 'Source') 'checkpoint/occurrences.csv')
    $summaryPath = Join-Path $bundle 'checkpoint\summary.json'
    if (-not (Test-Path -LiteralPath $summaryPath -PathType Leaf)) { $summaryPath = Join-Path $bundle 'TEXTURE_LIBRARY\summary.json' }
    if (-not (Test-Path -LiteralPath $summaryPath -PathType Leaf)) { throw 'Neither checkpoint/summary.json nor TEXTURE_LIBRARY/summary.json is present.' }
    $summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
    $passRows = @(Read-Rows (Join-Path $bundle 'TEXTURE_EXPORT\files.csv') @('Id', 'Path', 'Signature', 'Bytes', 'SHA256') 'TEXTURE_EXPORT/files.csv')
    $passByLeaf = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $passRows) {
        $leaf = [IO.Path]::GetFileName([string]$row.Path)
        if (-not $passByLeaf.ContainsKey($leaf)) { $passByLeaf[$leaf] = $row }
    }
    $declaredCountMismatch = New-Object 'System.Collections.Generic.List[string]'
    if ($summary.PSObject.Properties['CanonicalAssets'] -and [int]$summary.CanonicalAssets -ne $assets.Count) {
        $declaredCountMismatch.Add(('CanonicalAssets declares {0}, rows present {1}' -f $summary.CanonicalAssets, $assets.Count)) | Out-Null
    }
    if ($summary.PSObject.Properties['Occurrences'] -and [int]$summary.Occurrences -ne $occurrences.Count) {
        $declaredCountMismatch.Add(('Occurrences declares {0}, rows present {1}' -f $summary.Occurrences, $occurrences.Count)) | Out-Null
    }
    if ($summary.PSObject.Properties['ExactDuplicatesMerged']) {
        $expectedMerged = $occurrences.Count - $assets.Count
        if ([int]$summary.ExactDuplicatesMerged -ne $expectedMerged) {
            $declaredCountMismatch.Add(('ExactDuplicatesMerged declares {0}, rows imply {1}' -f $summary.ExactDuplicatesMerged, $expectedMerged)) | Out-Null
        }
    }
    $assetsById = New-Object 'System.Collections.Hashtable' ([StringComparer]::Ordinal)
    foreach ($row in $assets) {
        $key = [string]$row.NamespaceId + ':' + [string]$row.AssetId
        if (-not $assetsById.ContainsKey($key)) { $assetsById[$key] = $row }
    }
    $occurrencesByAsset = New-Object 'System.Collections.Hashtable' ([StringComparer]::Ordinal)
    $danglingOccurrence = New-Object 'System.Collections.Generic.List[string]'
    $unrecordedOccurrence = New-Object 'System.Collections.Generic.List[string]'
    $sourceHashMismatch = New-Object 'System.Collections.Generic.List[string]'
    $signatures = [ordered]@{}
    foreach ($row in $occurrences) {
        $key = [string]$row.NamespaceId + ':' + [string]$row.AssetId
        if (-not $assetsById.ContainsKey($key)) { $danglingOccurrence.Add($key) | Out-Null; continue }
        if (-not $occurrencesByAsset.ContainsKey($key)) {
            $occurrencesByAsset[$key] = New-Object 'System.Collections.Generic.List[object]'
        }
        $occurrencesByAsset[$key].Add($row) | Out-Null
        $sourcePath = [string]$row.SourcePath
        if (-not $sourcePath) { $sourcePath = [string]$row.Source }
        $leaf = [IO.Path]::GetFileName($sourcePath)
        $passRow = $null
        if ($leaf -and $passByLeaf.ContainsKey($leaf)) { $passRow = $passByLeaf[$leaf] }
        if ($null -eq $passRow) { if ($leaf) { $unrecordedOccurrence.Add($leaf) | Out-Null }; continue }
        $recordedHash = Get-Optional $row 'SourceSHA256'
        if ($recordedHash -and ([string]$passRow.SHA256).ToUpperInvariant() -cne $recordedHash.ToUpperInvariant()) {
            $sourceHashMismatch.Add(('{0}: occurrence {1}, pass {2}' -f $leaf, $recordedHash, $passRow.SHA256)) | Out-Null
        }
        # Only the first occurrence of an asset supplies its source signature, so
        # the per-signature totals count canonical assets rather than occurrences.
        if ($occurrencesByAsset[$key].Count -ne 1) { continue }
        $signature = [string]$passRow.Signature
        if (-not $signature) { $signature = '(unknown)' }
        if (-not $signatures.Contains($signature)) { $signatures[$signature] = 0 }
        $signatures[$signature] = $signatures[$signature] + 1
    }
    $occurrenceCountMismatch = New-Object 'System.Collections.Generic.List[string]'
    $paletteValues = [ordered]@{}
    $paletteAbsent = New-Object 'System.Collections.Generic.List[string]'
    $imageAbsent = New-Object 'System.Collections.Generic.List[string]'
    $multiOccurrence = 0
    foreach ($row in $assets) {
        $key = [string]$row.NamespaceId + ':' + [string]$row.AssetId
        $actual = 0
        if ($occurrencesByAsset.ContainsKey($key)) { $actual = $occurrencesByAsset[$key].Count }
        if ($actual -gt 1) { $multiOccurrence++ }
        $recorded = Get-Optional $row 'OccurrenceCount'
        if ($recorded -and [int]$recorded -ne $actual) {
            $occurrenceCountMismatch.Add(('{0}: row {1}, occurrences {2}' -f $key, $recorded, $actual)) | Out-Null
        }
        $palette = [string]$row.Palette
        if (-not $palette) { $palette = '(empty)' }
        if (-not $paletteValues.Contains($palette)) { $paletteValues[$palette] = 0 }
        $paletteValues[$palette] = $paletteValues[$palette] + 1
        if ($palette -ceq '(empty)' -or $palette -ieq 'none') { $paletteAbsent.Add($key) | Out-Null }
        if (-not (Get-Optional $row 'ImagePath')) { $imageAbsent.Add($key) | Out-Null }
    }
    $consistent = ($declaredCountMismatch.Count -eq 0 -and $danglingOccurrence.Count -eq 0 -and $occurrenceCountMismatch.Count -eq 0 -and
        $unrecordedOccurrence.Count -eq 0 -and $sourceHashMismatch.Count -eq 0)
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        SummaryPath = $summaryPath
        Assets = $assets.Count
        Occurrences = $occurrences.Count
        MultiOccurrenceAssets = $multiOccurrence
        Signatures = $signatures
        PaletteValues = $paletteValues
        PaletteAbsent = $paletteAbsent
        ImageAbsent = $imageAbsent
        DeclaredCountMismatch = $declaredCountMismatch
        DanglingOccurrence = $danglingOccurrence
        OccurrenceCountMismatch = $occurrenceCountMismatch
        UnrecordedOccurrence = $unrecordedOccurrence
        SourceHashMismatch = $sourceHashMismatch
        Consistent = $consistent
    }
}
function Format-GraphicsInventory($result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Canonical assets: {0}; occurrences: {1}; assets with more than one occurrence: {2}' -f $result.Assets, $result.Occurrences, $result.MultiOccurrenceAssets))
    foreach ($signature in $result.Signatures.Keys) { $lines.Add(('  source signature {0}: {1} canonical assets' -f $signature, $result.Signatures[$signature])) }
    foreach ($palette in $result.PaletteValues.Keys) { $lines.Add(('  palette {0}: {1} assets' -f $palette, $result.PaletteValues[$palette])) }
    $lines.Add(('Assets with no palette: {0}; assets with no image path: {1}' -f $result.PaletteAbsent.Count, $result.ImageAbsent.Count))
    foreach ($entry in $result.DeclaredCountMismatch) { $lines.Add('  declared-count-mismatch: ' + $entry) }
    foreach ($entry in $result.DanglingOccurrence) { $lines.Add('  dangling-occurrence: ' + $entry) }
    foreach ($entry in $result.OccurrenceCountMismatch) { $lines.Add('  occurrence-count-mismatch: ' + $entry) }
    foreach ($entry in $result.UnrecordedOccurrence) { $lines.Add('  unrecorded-occurrence: ' + $entry) }
    foreach ($entry in $result.SourceHashMismatch) { $lines.Add('  source-hash-mismatch: ' + $entry) }
    return $lines
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-graphics-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-GraphicsInventory ([IO.Path]::GetFullPath($BundlePath))
        foreach ($line in (Format-GraphicsInventory $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Graphics inventory refused: ' + $result.DeclaredCountMismatch.Count + ' declared counts, ' + $result.DanglingOccurrence.Count + ' dangling occurrences, ' + $result.OccurrenceCountMismatch.Count + ' occurrence counts, ' + $result.UnrecordedOccurrence.Count + ' unrecorded occurrences, ' + $result.SourceHashMismatch.Count + ' source hashes.') }
        Assert 'the real bundle graphics inventory is consistent' $result.Consistent
        Assert 'every occurrence names a canonical asset' ($result.DanglingOccurrence.Count -eq 0)
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-graphics-inventory'; Bundle = $result.Bundle
                Assets = $result.Assets; Occurrences = $result.Occurrences
                MultiOccurrenceAssets = $result.MultiOccurrenceAssets
                Signatures = $result.Signatures; PaletteValues = $result.PaletteValues
                PaletteAbsent = $result.PaletteAbsent.Count; ImageAbsent = $result.ImageAbsent.Count
                DeclaredCountMismatch = $result.DeclaredCountMismatch.Count; DanglingOccurrence = $result.DanglingOccurrence.Count
                OccurrenceCountMismatch = $result.OccurrenceCountMismatch.Count; UnrecordedOccurrence = $result.UnrecordedOccurrence.Count
                SourceHashMismatch = $result.SourceHashMismatch.Count
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 5)
        }
        Write-Host ('{0} graphics inventory assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    function New-Case([string]$name) {
        $root = Join-Path $workRoot $name
        foreach ($directory in @('checkpoint', 'TEXTURE_EXPORT')) { [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null }
        return $root
    }
    function Write-Case([string]$root, [object[]]$assets, [object[]]$occurrences, [object[]]$pass, $summary) {
        Write-Utf8 (Join-Path $root 'checkpoint\assets.csv') ((@($assets) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
        Write-Utf8 (Join-Path $root 'checkpoint\occurrences.csv') ((@($occurrences) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
        Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\files.csv') ((@($pass) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
        Write-Utf8 (Join-Path $root 'checkpoint\summary.json') ($summary | ConvertTo-Json -Depth 4)
        return $root
    }
    $assetRows = @(
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; ImagePath = 'textures\a1.png'; Palette = 'game'; OccurrenceCount = 2 },
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a2'; ImagePath = 'textures\a2.png'; Palette = ''; OccurrenceCount = 1 }
    )
    $occurrenceRows = @(
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; SourcePath = 'bg\m0001.gpc'; Source = 'bg\m0001.gpc'; SourceSHA256 = ('A' * 64) },
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; SourcePath = 'bg\m0002.gpc'; Source = 'bg\m0002.gpc'; SourceSHA256 = ('A' * 64) },
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a2'; SourcePath = 'bg\m0003.gpc'; Source = 'bg\m0003.gpc'; SourceSHA256 = ('B' * 64) }
    )
    $passRowSet = @(
        [pscustomobject]@{ Id = 'a1'; Parent = ''; Path = 'bg\m0001.gpc'; Signature = 'GPC2'; Bytes = 10; SHA256 = ('A' * 64) },
        [pscustomobject]@{ Id = 'a2'; Parent = ''; Path = 'bg\m0002.gpc'; Signature = 'GPC2'; Bytes = 11; SHA256 = ('A' * 64) },
        [pscustomobject]@{ Id = 'a3'; Parent = ''; Path = 'bg\m0003.gpc'; Signature = 'GPC1'; Bytes = 12; SHA256 = ('B' * 64) }
    )
    $summaryValue = [ordered]@{ SchemaVersion = 2; CanonicalAssets = 2; Occurrences = 3; ExactDuplicatesMerged = 1 }
    $good = Write-Case (New-Case 'good') $assetRows $occurrenceRows $passRowSet $summaryValue
    $measured = Invoke-GraphicsInventory $good
    Assert 'a consistent checkpoint reconciles' $measured.Consistent
    Assert 'assets and occurrences are counted' ($measured.Assets -eq 2 -and $measured.Occurrences -eq 3)
    Assert 'declared counts that agree are accepted' ($measured.DeclaredCountMismatch.Count -eq 0)
    Assert 'an asset with two occurrences is counted once as multi-occurrence' ($measured.MultiOccurrenceAssets -eq 1)
    Assert 'assets are counted by their source signature' ($measured.Signatures['GPC2'] -eq 1 -and $measured.Signatures['GPC1'] -eq 1)
    Assert 'an empty palette is reported but not refused' ($measured.PaletteAbsent.Count -eq 1 -and $measured.PaletteAbsent[0] -ceq 'texture:a2' -and $measured.Consistent)
    Assert 'the palette values are reported as they appear' ($measured.PaletteValues['game'] -eq 1 -and $measured.PaletteValues['(empty)'] -eq 1)
    $lines = @(Format-GraphicsInventory $measured)
    Assert 'the report prints assets, occurrences and multi-occurrence count' (@($lines | Where-Object { $_ -match 'Canonical assets: 2; occurrences: 3; assets with more than one occurrence: 1' }).Count -eq 1)
    Assert 'the report prints the source signature split' (@($lines | Where-Object { $_ -match 'source signature GPC2: 1 canonical assets' }).Count -eq 1)
    Assert 'the report prints the palette values' (@($lines | Where-Object { $_ -match 'palette \(empty\): 1 assets' }).Count -eq 1)
    $countSummary = [ordered]@{ SchemaVersion = 2; CanonicalAssets = 3; Occurrences = 3; ExactDuplicatesMerged = 1 }
    $countCase = Write-Case (New-Case 'declared') $assetRows $occurrenceRows $passRowSet $countSummary
    $countResult = Invoke-GraphicsInventory $countCase
    Assert 'a declared asset count that disagrees with the rows is refused' (-not $countResult.Consistent -and $countResult.DeclaredCountMismatch.Count -eq 1)
    Assert 'the declared-count refusal prints both numbers' (@(Format-GraphicsInventory $countResult | Where-Object { $_ -match 'CanonicalAssets declares 3, rows present 2' }).Count -eq 1)
    $mergedSummary = [ordered]@{ SchemaVersion = 2; CanonicalAssets = 2; Occurrences = 3; ExactDuplicatesMerged = 2 }
    $mergedCase = Write-Case (New-Case 'merged') $assetRows $occurrenceRows $passRowSet $mergedSummary
    $mergedResult = Invoke-GraphicsInventory $mergedCase
    Assert 'a merged count that the rows contradict is refused' (-not $mergedResult.Consistent -and $mergedResult.DeclaredCountMismatch.Count -eq 1)
    Assert 'the merged refusal prints both numbers' (@(Format-GraphicsInventory $mergedResult | Where-Object { $_ -match 'ExactDuplicatesMerged declares 2, rows imply 1' }).Count -eq 1)
    $danglingRows = $occurrenceRows + [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'gone'; SourcePath = 'bg\m0003.gpc'; Source = 'bg\m0003.gpc'; SourceSHA256 = ('B' * 64) }
    $danglingSummary = [ordered]@{ SchemaVersion = 2; CanonicalAssets = 2; Occurrences = 4; ExactDuplicatesMerged = 2 }
    $danglingCase = Write-Case (New-Case 'dangling') $assetRows $danglingRows $passRowSet $danglingSummary
    $danglingResult = Invoke-GraphicsInventory $danglingCase
    Assert 'an occurrence of a non-canonical asset is refused' (-not $danglingResult.Consistent -and $danglingResult.DanglingOccurrence.Count -eq 1 -and $danglingResult.DanglingOccurrence[0] -ceq 'texture:gone')
    $countColumnRows = @(
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; ImagePath = 'textures\a1.png'; Palette = 'game'; OccurrenceCount = 1 },
        $assetRows[1]
    )
    $countColumnCase = Write-Case (New-Case 'occurrence-count') $countColumnRows $occurrenceRows $passRowSet $summaryValue
    $countColumnResult = Invoke-GraphicsInventory $countColumnCase
    Assert 'a recorded occurrence count that the rows contradict is refused' (-not $countColumnResult.Consistent -and $countColumnResult.OccurrenceCountMismatch.Count -eq 1)
    Assert 'the occurrence-count refusal prints both numbers' (@(Format-GraphicsInventory $countColumnResult | Where-Object { $_ -match 'row 1, occurrences 2' }).Count -eq 1)
    $hashRows = @(
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; SourcePath = 'bg\m0001.gpc'; Source = 'bg\m0001.gpc'; SourceSHA256 = ('C' * 64) },
        $occurrenceRows[1],
        $occurrenceRows[2]
    )
    $hashCase = Write-Case (New-Case 'hash') $assetRows $hashRows $passRowSet $summaryValue
    $hashResult = Invoke-GraphicsInventory $hashCase
    Assert 'an occurrence whose source hash differs from the pass is refused' (-not $hashResult.Consistent -and $hashResult.SourceHashMismatch.Count -eq 1)
    $missingRows = @(
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; SourcePath = 'bg\gone.gpc'; Source = 'bg\gone.gpc'; SourceSHA256 = ('D' * 64) },
        $occurrenceRows[1],
        $occurrenceRows[2]
    )
    $missingCase = Write-Case (New-Case 'unrecorded') $assetRows $missingRows $passRowSet $summaryValue
    $missingResult = Invoke-GraphicsInventory $missingCase
    Assert 'an occurrence the pass never recorded is refused' (-not $missingResult.Consistent -and $missingResult.UnrecordedOccurrence.Count -eq 1 -and $missingResult.UnrecordedOccurrence[0] -ceq 'gone.gpc')
    $noImageRows = @(
        [pscustomobject]@{ NamespaceId = 'texture'; AssetId = 'a1'; ImagePath = ''; Palette = 'game'; OccurrenceCount = 2 },
        $assetRows[1]
    )
    $noImageCase = Write-Case (New-Case 'no-image') $noImageRows $occurrenceRows $passRowSet $summaryValue
    $noImageResult = Invoke-GraphicsInventory $noImageCase
    Assert 'an asset with no image path is reported without refusing' ($noImageResult.ImageAbsent.Count -eq 1 -and $noImageResult.Consistent)
    Assert 'the report prints the no-image count' (@(Format-GraphicsInventory $noImageResult | Where-Object { $_ -match 'no image path: 1' }).Count -eq 1)
    $noSummary = Write-Case (New-Case 'no-summary') $assetRows $occurrenceRows $passRowSet $summaryValue
    Remove-Item -LiteralPath (Join-Path $noSummary 'checkpoint\summary.json') -Force
    $threw = $false
    try { Invoke-GraphicsInventory $noSummary | Out-Null } catch { $threw = $true }
    Assert 'a checkpoint without any summary is refused' $threw
    $twice = Invoke-GraphicsInventory $good
    Assert 'reconciling the same checkpoint twice gives the same counts' ($twice.Assets -eq $measured.Assets -and $twice.Occurrences -eq $measured.Occurrences -and $twice.PaletteAbsent.Count -eq $measured.PaletteAbsent.Count)
    Write-Host ('{0} graphics inventory assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
