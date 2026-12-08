<#
.SYNOPSIS
Reconciles the build's map-source inventory against the artifacts it came from.
.DESCRIPTION
P2-07 starts from what the build already produced rather than from a ROM: the
preparation pipeline writes TEXTURE_MAPS\obg-sources.csv from TEXTURE_2D\files.csv
and records in TEXTURE_MAPS\summary.json how many sources it wrote and the SHA256
of the inventory it read. This suite checks that those three artifacts still agree
and reports what the map set contains.

Checked as invariants, each a refusal when it fails:

  * summary Kind and Sources count against the OBG rows actually present;
  * summary InventorySHA256 against the shipped TEXTURE_2D\files.csv - if the map
    pass read different bytes than the bundle carries, nothing downstream holds;
  * every OBG source's SourceSHA256 against the texture pass's recorded hash for
    the same file;
  * each OBG row's recorded byte count against the UNPACKED listing length.

Reported as numbers: the OBG count, how many distinct map keys they cover, counts
per key prefix, and which map keys have a model row beside them - a map with no
model is listed, not dropped. Area keys are read from the file name (the letters
before the digits, then the digits), which is a label derived from the name and is
reported as such; the build's g<group>r<key> scene folders need the ROM-derived
area scene analysis and are not claimed here.

Without -BundlePath it runs the same code on synthetic bundles (gated). With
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
function Get-Sha256Hex([string]$path) { return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
# Map key: the letters before the digits name the resource family, the digits name
# the map. Both are read from the file name; nothing is inferred beyond that.
function Get-MapKey([string]$leaf) {
    $stem = [IO.Path]::GetFileNameWithoutExtension($leaf)
    $match = [regex]::Match($stem, '^([A-Za-z]+)(\d+)$')
    if (-not $match.Success) { return [pscustomobject]@{ Family = '(unlabelled)'; Key = $stem; Complete = $false } }
    return [pscustomobject]@{ Family = $match.Groups[1].Value.ToLowerInvariant(); Key = $stem; Complete = $true }
}
function Invoke-AreaInventory([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $sources = @(Read-Rows (Join-Path $bundle 'TEXTURE_MAPS\obg-sources.csv') @('Source', 'SourcePath', 'SourceSHA256', 'OriginalId', 'Name', 'Width', 'Height', 'TileCount') 'TEXTURE_MAPS/obg-sources.csv')
    $summaryPath = Join-Path $bundle 'TEXTURE_MAPS\summary.json'
    if (-not (Test-Path -LiteralPath $summaryPath -PathType Leaf)) { throw "TEXTURE_MAPS/summary.json is missing: $summaryPath" }
    $summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
    $inventoryPath = Join-Path $bundle 'TEXTURE_2D\files.csv'
    $inventory = @(Read-Rows $inventoryPath @('Id', 'Path', 'Signature', 'Bytes', 'SHA256', 'Status', 'CanonicalId', 'Detail') 'TEXTURE_2D/files.csv')
    $listing = @(Read-Rows (Join-Path $bundle 'UNPACKED-listing.csv') @('FullName', 'Length', 'SHA256') 'UNPACKED-listing.csv')
    $declaredCountMismatch = New-Object 'System.Collections.Generic.List[string]'
    $kindMismatch = New-Object 'System.Collections.Generic.List[string]'
    if (-not $summary.PSObject.Properties['Sources']) { $declaredCountMismatch.Add('summary.json declares no Sources count') | Out-Null }
    elseif ([int]$summary.Sources -ne $sources.Count) { $declaredCountMismatch.Add(('summary declares {0}, rows present {1}' -f $summary.Sources, $sources.Count)) | Out-Null }
    if ($summary.PSObject.Properties['Kind'] -and [string]$summary.Kind -cne 'dqix-public-map-sources') { $kindMismatch.Add([string]$summary.Kind) | Out-Null }
    $inventoryHashMismatch = New-Object 'System.Collections.Generic.List[string]'
    if ($summary.PSObject.Properties['InventorySHA256']) {
        $actual = Get-Sha256Hex $inventoryPath
        if ($actual.ToUpperInvariant() -cne ([string]$summary.InventorySHA256).ToUpperInvariant()) {
            $inventoryHashMismatch.Add(('summary {0}, shipped {1}' -f $summary.InventorySHA256, $actual)) | Out-Null
        }
    }
    $inventoryByLeaf = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $inventory) {
        $leaf = [IO.Path]::GetFileName([string]$row.Path)
        if (-not $inventoryByLeaf.ContainsKey($leaf)) { $inventoryByLeaf[$leaf] = $row }
    }
    $listingByLeaf = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $listing) {
        $leaf = [IO.Path]::GetFileName([string]$entry.FullName)
        if (-not $listingByLeaf.ContainsKey($leaf)) { $listingByLeaf[$leaf] = $entry }
    }
    $sourceHashMismatch = New-Object 'System.Collections.Generic.List[string]'
    $unrecordedSource = New-Object 'System.Collections.Generic.List[string]'
    $lengthMismatch = New-Object 'System.Collections.Generic.List[string]'
    $families = [ordered]@{}
    $keys = New-Object 'System.Collections.Generic.List[string]'
    $keySeen = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $sources) {
        # Name is the file name without its extension, so the extension has to
        # come from the source path to match the texture pass's rows.
        $leaf = [IO.Path]::GetFileName([string]$row.Source)
        if (-not $leaf) { $leaf = [IO.Path]::GetFileName([string]$row.SourcePath) }
        if (-not $leaf) { $leaf = [string]$row.Name }
        $mapKey = Get-MapKey $leaf
        if (-not $families.Contains($mapKey.Family)) { $families[$mapKey.Family] = 0 }
        $families[$mapKey.Family] = $families[$mapKey.Family] + 1
        if (-not $keySeen.ContainsKey($mapKey.Key)) { $keySeen[$mapKey.Key] = $true; $keys.Add($mapKey.Key) | Out-Null }
        $record = $null
        if ($inventoryByLeaf.ContainsKey($leaf)) { $record = $inventoryByLeaf[$leaf] }
        if ($null -eq $record) { $unrecordedSource.Add($leaf) | Out-Null }
        else {
            if (([string]$record.SHA256).ToUpperInvariant() -cne ([string]$row.SourceSHA256).ToUpperInvariant()) {
                $sourceHashMismatch.Add(('{0}: map inventory {1}, texture pass {2}' -f $leaf, $row.SourceSHA256, $record.SHA256)) | Out-Null
            }
            if ($listingByLeaf.ContainsKey($leaf)) {
                $declared = $listingByLeaf[$leaf]
                if ([long]$declared.Length -ne [long]$record.Bytes) {
                    $lengthMismatch.Add(('{0}: listing {1}, record {2}' -f $leaf, $declared.Length, $record.Bytes)) | Out-Null
                }
            }
        }
    }
    $modelKeys = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $inventory) {
        if ([string]$row.Signature -cne 'BMD0') { continue }
        $modelKeys[(Get-MapKey ([IO.Path]::GetFileName([string]$row.Path))).Key] = $true
    }
    $withoutModel = New-Object 'System.Collections.Generic.List[string]'
    foreach ($key in $keys) { if (-not $modelKeys.ContainsKey($key)) { $withoutModel.Add($key) | Out-Null } }
    $consistent = ($declaredCountMismatch.Count -eq 0 -and $kindMismatch.Count -eq 0 -and $inventoryHashMismatch.Count -eq 0 -and
        $sourceHashMismatch.Count -eq 0 -and $unrecordedSource.Count -eq 0 -and $lengthMismatch.Count -eq 0)
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        Sources = $sources.Count
        SummarySources = $(if ($summary.PSObject.Properties['Sources']) { [int]$summary.Sources } else { -1 })
        DeclaredCountMismatch = $declaredCountMismatch
        KindMismatch = $kindMismatch
        InventoryHashMismatch = $inventoryHashMismatch
        SourceHashMismatch = $sourceHashMismatch
        UnrecordedSource = $unrecordedSource
        LengthMismatch = $lengthMismatch
        Families = $families
        MapKeys = $keys
        KeysWithoutModel = $withoutModel
        Consistent = $consistent
    }
}
function Format-AreaInventory($result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Map sources: {0} (summary declares {1}); map keys: {2}; keys without a model: {3}' -f $result.Sources, $result.SummarySources, $result.MapKeys.Count, $result.KeysWithoutModel.Count))
    foreach ($family in $result.Families.Keys) { $lines.Add(('  family {0}: {1} sources' -f $family, $result.Families[$family])) }
    foreach ($key in $result.KeysWithoutModel) { $lines.Add('  key-without-model: ' + $key) }
    foreach ($entry in $result.DeclaredCountMismatch) { $lines.Add('  declared-count-mismatch: ' + $entry) }
    foreach ($entry in $result.KindMismatch) { $lines.Add('  wrong-summary-kind: ' + $entry) }
    foreach ($entry in $result.InventoryHashMismatch) { $lines.Add('  inventory-hash-mismatch: ' + $entry) }
    foreach ($entry in $result.SourceHashMismatch) { $lines.Add('  source-hash-mismatch: ' + $entry) }
    foreach ($entry in $result.UnrecordedSource) { $lines.Add('  unrecorded-source: ' + $entry) }
    foreach ($entry in $result.LengthMismatch) { $lines.Add('  length-mismatch: ' + $entry) }
    return $lines
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-areas-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-AreaInventory ([IO.Path]::GetFullPath($BundlePath))
        foreach ($line in (Format-AreaInventory $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Area inventory refused: ' + $result.DeclaredCountMismatch.Count + ' count mismatches, ' + $result.InventoryHashMismatch.Count + ' inventory hashes, ' + $result.SourceHashMismatch.Count + ' source hashes, ' + $result.UnrecordedSource.Count + ' unrecorded sources, ' + $result.LengthMismatch.Count + ' length mismatches.') }
        Assert 'the real bundle area inventory is consistent' $result.Consistent
        Assert 'the summary count equals the rows present' ($result.SummarySources -eq $result.Sources)
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-area-resource-inventory'; Bundle = $result.Bundle
                Sources = $result.Sources; SummarySources = $result.SummarySources
                MapKeys = $result.MapKeys.Count; KeysWithoutModel = $result.KeysWithoutModel.Count
                Families = $result.Families
                DeclaredCountMismatch = $result.DeclaredCountMismatch.Count; KindMismatch = $result.KindMismatch.Count
                InventoryHashMismatch = $result.InventoryHashMismatch.Count; SourceHashMismatch = $result.SourceHashMismatch.Count
                UnrecordedSource = $result.UnrecordedSource.Count; LengthMismatch = $result.LengthMismatch.Count
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 4)
        }
        Write-Host ('{0} area inventory assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    function New-AreaCase([string]$name) {
        $root = Join-Path $workRoot $name
        foreach ($directory in @('TEXTURE_MAPS', 'TEXTURE_2D')) { [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null }
        return $root
    }
    function Get-CaseInventory([object[]]$rows) { return (($rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n") }
    $inventoryRows = @(
        [pscustomobject]@{ Id = 'a000001'; Parent = ''; Source = 'bg\m0001.obg'; Path = 'bg\m0001.obg'; Signature = 'OBG '; Bytes = 100; SHA256 = ('A' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = '' },
        [pscustomobject]@{ Id = 'a000002'; Parent = ''; Source = 'bg\m0002.obg'; Path = 'bg\m0002.obg'; Signature = 'OBG '; Bytes = 120; SHA256 = ('B' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = '' },
        [pscustomobject]@{ Id = 'a000003'; Parent = ''; Source = 'bg\m0001.nsbmd'; Path = 'bg\m0001.nsbmd'; Signature = 'BMD0'; Bytes = 90; SHA256 = ('C' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = '' }
    )
    $sourceRows = @(
        [pscustomobject]@{ Source = 'bg\m0001.obg'; SourcePath = 'TEXTURE_2D\bg\m0001.obg'; SourceSHA256 = ('a' * 64); OriginalId = 'texture:a000001'; Name = 'm0001'; Width = 256; Height = 256; TileCount = 1024 },
        [pscustomobject]@{ Source = 'bg\m0002.obg'; SourcePath = 'TEXTURE_2D\bg\m0002.obg'; SourceSHA256 = ('b' * 64); OriginalId = 'texture:a000002'; Name = 'm0002'; Width = 256; Height = 256; TileCount = 1200 }
    )
    $listingRows = @(
        [pscustomobject]@{ FullName = 'bg\m0001.obg'; Length = 100; SHA256 = ('A' * 64) },
        [pscustomobject]@{ FullName = 'bg\m0002.obg'; Length = 120; SHA256 = ('B' * 64) },
        [pscustomobject]@{ FullName = 'bg\m0001.nsbmd'; Length = 90; SHA256 = ('C' * 64) }
    )
    function New-Bundle([string]$name, [object[]]$sources, [object[]]$inventory, [object[]]$listing, [string]$kind, [int]$declaredSources, [string]$inventoryHash) {
        $root = New-AreaCase $name
        Write-Utf8 (Join-Path $root 'TEXTURE_2D\files.csv') (Get-CaseInventory $inventory)
        if ($inventoryHash -eq '') { $inventoryHash = Get-Sha256Hex (Join-Path $root 'TEXTURE_2D\files.csv') }
        Write-Utf8 (Join-Path $root 'TEXTURE_MAPS\obg-sources.csv') (Get-CaseInventory $sources)
        Write-Utf8 (Join-Path $root 'TEXTURE_MAPS\summary.json') ('{"SchemaVersion":1,"Kind":"' + $kind + '","Sources":' + $declaredSources + ',"InventorySHA256":"' + $inventoryHash + '"}')
        Write-Utf8 (Join-Path $root 'UNPACKED-listing.csv') (Get-CaseInventory $listing)
        return $root
    }
    $good = New-Bundle 'good' $sourceRows $inventoryRows $listingRows 'dqix-public-map-sources' 2 ''
    $measured = Invoke-AreaInventory $good
    Assert 'a consistent bundle reconciles' $measured.Consistent
    Assert 'the summary count and the rows agree' ($measured.SummarySources -eq 2 -and $measured.Sources -eq 2)
    Assert 'map keys are read from the file name' ($measured.MapKeys.Count -eq 2 -and $measured.MapKeys[0] -ceq 'm0001')
    Assert 'one family is reported for these names' ($measured.Families.Count -eq 1 -and $measured.Families['m'] -eq 2)
    Assert 'a key with a model beside it is not listed as missing one' ($measured.KeysWithoutModel.Count -eq 1 -and $measured.KeysWithoutModel[0] -ceq 'm0002')
    $lines = @(Format-AreaInventory $measured)
    Assert 'the report prints sources against the declared count' (@($lines | Where-Object { $_ -match 'Map sources: 2 \(summary declares 2\)' }).Count -eq 1)
    Assert 'the report names the key without a model' (@($lines | Where-Object { $_ -match 'key-without-model: m0002' }).Count -eq 1)
    Assert 'the report prints the family count' (@($lines | Where-Object { $_ -match 'family m: 2 sources' }).Count -eq 1)
    $countCase = New-Bundle 'count' $sourceRows $inventoryRows $listingRows 'dqix-public-map-sources' 3 ''
    $countResult = Invoke-AreaInventory $countCase
    Assert 'a summary count that disagrees with the rows is refused' (-not $countResult.Consistent -and $countResult.DeclaredCountMismatch.Count -eq 1)
    Assert 'the count refusal prints both numbers' (@(Format-AreaInventory $countResult | Where-Object { $_ -match 'summary declares 3, rows present 2' }).Count -eq 1)
    $kindCase = New-Bundle 'kind' $sourceRows $inventoryRows $listingRows 'dqix-public-texture-sources' 2 ''
    $kindResult = Invoke-AreaInventory $kindCase
    Assert 'a summary of the wrong kind is refused' (-not $kindResult.Consistent -and $kindResult.KindMismatch.Count -eq 1)
    $hashCase = New-Bundle 'inventory-hash' $sourceRows $inventoryRows $listingRows 'dqix-public-map-sources' 2 ('D' * 64)
    $hashResult = Invoke-AreaInventory $hashCase
    Assert 'an inventory the map pass did not read is refused' (-not $hashResult.Consistent -and $hashResult.InventoryHashMismatch.Count -eq 1)
    $sourceHashRows = @(
        [pscustomobject]@{ Source = 'bg\m0001.obg'; SourcePath = 'TEXTURE_2D\bg\m0001.obg'; SourceSHA256 = ('E' * 64); OriginalId = 'texture:a000001'; Name = 'm0001'; Width = 256; Height = 256; TileCount = 1024 },
        $sourceRows[1]
    )
    $sourceHashCase = New-Bundle 'source-hash' $sourceHashRows $inventoryRows $listingRows 'dqix-public-map-sources' 2 ''
    $sourceHashResult = Invoke-AreaInventory $sourceHashCase
    Assert 'a source whose hash differs from the texture pass is refused' (-not $sourceHashResult.Consistent -and $sourceHashResult.SourceHashMismatch.Count -eq 1)
    $missingRowRows = @($sourceRows[0], [pscustomobject]@{ Source = 'bg\gone.obg'; SourcePath = 'TEXTURE_2D\bg\gone.obg'; SourceSHA256 = ('F' * 64); OriginalId = 'texture:a999999'; Name = 'gone'; Width = 256; Height = 256; TileCount = 4 })
    $missingRowCase = New-Bundle 'unrecorded' $missingRowRows $inventoryRows $listingRows 'dqix-public-map-sources' 2 ''
    $missingRowResult = Invoke-AreaInventory $missingRowCase
    Assert 'a source the texture pass never recorded is refused' (-not $missingRowResult.Consistent -and $missingRowResult.UnrecordedSource.Count -eq 1 -and $missingRowResult.UnrecordedSource[0] -ceq 'gone.obg')
    $lengthListing = @(
        [pscustomobject]@{ FullName = 'bg\m0001.obg'; Length = 101; SHA256 = ('A' * 64) },
        $listingRows[1],
        $listingRows[2]
    )
    $lengthCase = New-Bundle 'length' $sourceRows $inventoryRows $lengthListing 'dqix-public-map-sources' 2 ''
    $lengthResult = Invoke-AreaInventory $lengthCase
    Assert 'a declared length that disagrees with the record is refused' (-not $lengthResult.Consistent -and $lengthResult.LengthMismatch.Count -eq 1)
    Assert 'the length refusal prints both numbers' (@(Format-AreaInventory $lengthResult | Where-Object { $_ -match 'listing 101, record 100' }).Count -eq 1)
    $noSummary = New-Bundle 'no-summary' $sourceRows $inventoryRows $listingRows 'dqix-public-map-sources' 2 ''
    Remove-Item -LiteralPath (Join-Path $noSummary 'TEXTURE_MAPS\summary.json') -Force
    $threw = $false
    try { Invoke-AreaInventory $noSummary | Out-Null } catch { $threw = $true }
    Assert 'a bundle without the map summary is refused' $threw
    $twice = Invoke-AreaInventory $good
    Assert 'reconciling the same bundle twice gives the same counts' ($twice.Sources -eq $measured.Sources -and $twice.KeysWithoutModel.Count -eq $measured.KeysWithoutModel.Count)
    Write-Host ('{0} area inventory assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
