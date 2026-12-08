<#
.SYNOPSIS
Builds the size-by-extension breakdown of the unpacked file set.
.DESCRIPTION
P2-08 needs to know which archives are worth opening before any format work
starts, so this suite turns UNPACKED-listing.csv into a breakdown: per extension,
how many files, how many bytes they account for, and the largest member. It then
reconciles that breakdown against the declared counts that exist in the bundle.

What is actually declared, and what is not, matters here. checkpoint/summary.json
declares asset and occurrence counts, which are identity counts of canonical
images and not file counts, so it is read for context and never compared with a
file total. The one declared file count in a bundle is
TEXTURE_EXPORT/summary.json's InspectedFiles, so that is what the breakdown's own
inspected total is checked against.

Refusals, each an invariant:

  * the per-extension inspected counts must sum to the declared InspectedFiles;
  * the bytes recorded for inspected members must equal the listing lengths of the
    same files, which is an aggregate identity, not a derived estimate;
  * a file recorded by the pass that the listing does not declare;
  * a listing with two entries of the same name, which makes per-name matching
    ambiguous and would silently pick one.

Reported as numbers: total files and bytes, the extension table ordered by bytes,
and the largest member per extension. The receipt carries the whole table so the
unknown-format queue has its starting order.

Without -BundlePath it runs on synthetic listings (gated); with -BundlePath it
breaks down a real bundle and writes that receipt.
#>
[CmdletBinding()]
param([string]$BundlePath, [string]$ReceiptPath, [int]$Top = 12)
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
function Get-Extension([string]$name) {
    $extension = [IO.Path]::GetExtension($name)
    if (-not $extension) { return '(none)' }
    return $extension.ToLowerInvariant()
}
function Invoke-ExtensionBreakdown([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $listing = @(Read-Rows (Join-Path $bundle 'UNPACKED-listing.csv') @('FullName', 'Length', 'SHA256') 'UNPACKED-listing.csv')
    $passRows = @(Read-Rows (Join-Path $bundle 'TEXTURE_EXPORT\files.csv') @('Id', 'Path', 'Signature', 'Bytes', 'SHA256') 'TEXTURE_EXPORT/files.csv')
    $passSummary = $null
    $passSummaryPath = Join-Path $bundle 'TEXTURE_EXPORT\summary.json'
    if (Test-Path -LiteralPath $passSummaryPath -PathType Leaf) { $passSummary = Get-Content -LiteralPath $passSummaryPath -Raw | ConvertFrom-Json }
    $checkpointSummary = $null
    $checkpointSummaryPath = Join-Path $bundle 'checkpoint\summary.json'
    if (Test-Path -LiteralPath $checkpointSummaryPath -PathType Leaf) { $checkpointSummary = Get-Content -LiteralPath $checkpointSummaryPath -Raw | ConvertFrom-Json }
    $duplicateNames = New-Object 'System.Collections.Generic.List[string]'
    $byLeaf = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    $table = [ordered]@{}
    $totalBytes = [long]0
    foreach ($entry in $listing) {
        $fullName = [string]$entry.FullName
        $leaf = [IO.Path]::GetFileName($fullName)
        if ($byLeaf.ContainsKey($leaf)) { $duplicateNames.Add($leaf) | Out-Null; continue }
        $byLeaf[$leaf] = $entry
        $extension = Get-Extension $leaf
        if (-not $table.Contains($extension)) {
            $table[$extension] = [pscustomobject]@{ Extension = $extension; Files = 0; Bytes = [long]0; LargestName = ''; LargestBytes = [long]0 }
        }
        $length = [long]$entry.Length
        $row = $table[$extension]
        $row.Files = $row.Files + 1
        $row.Bytes = $row.Bytes + $length
        if ($length -gt $row.LargestBytes -or $row.LargestName -eq '') {
            $row.LargestBytes = $length
            $row.LargestName = $fullName
        }
        $totalBytes = $totalBytes + $length
    }
    $unmatched = New-Object 'System.Collections.Generic.List[string]'
    $inspectedBytes = [long]0
    $listenedBytes = [long]0
    $inspectedByExtension = [ordered]@{}
    foreach ($row in $passRows) {
        $leaf = [IO.Path]::GetFileName([string]$row.Path)
        if (-not $byLeaf.ContainsKey($leaf)) { $unmatched.Add($leaf) | Out-Null; continue }
        $inspectedBytes = $inspectedBytes + [long]$row.Bytes
        $listenedBytes = $listenedBytes + [long]$byLeaf[$leaf].Length
        $extension = Get-Extension $leaf
        if (-not $inspectedByExtension.Contains($extension)) { $inspectedByExtension[$extension] = 0 }
        $inspectedByExtension[$extension] = $inspectedByExtension[$extension] + 1
    }
    foreach ($extension in $table.Keys) {
        $count = 0
        if ($inspectedByExtension.Contains($extension)) { $count = $inspectedByExtension[$extension] }
        $table[$extension] | Add-Member -NotePropertyName Inspected -NotePropertyValue $count -Force
    }
    $declaredCountMismatch = New-Object 'System.Collections.Generic.List[string]'
    if ($null -ne $passSummary -and $passSummary.PSObject.Properties['InspectedFiles']) {
        if ([int]$passSummary.InspectedFiles -ne $passRows.Count) {
            $declaredCountMismatch.Add(('InspectedFiles declares {0}, rows present {1}' -f $passSummary.InspectedFiles, $passRows.Count)) | Out-Null
        }
    }
    $bytesMismatch = New-Object 'System.Collections.Generic.List[string]'
    if ($inspectedBytes -ne $listenedBytes) {
        $bytesMismatch.Add(('inspected members record {0} bytes, the listing declares {1}' -f $inspectedBytes, $listenedBytes)) | Out-Null
    }
    $ordered = @($table.Values | Sort-Object -Property @{ Expression = 'Bytes'; Descending = $true }, @{ Expression = 'Extension'; Descending = $false })
    $consistent = ($declaredCountMismatch.Count -eq 0 -and $bytesMismatch.Count -eq 0 -and $unmatched.Count -eq 0 -and $duplicateNames.Count -eq 0)
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        Files = $listing.Count
        Bytes = $totalBytes
        Extensions = $ordered
        Inspected = $passRows.Count
        InspectedBytes = $inspectedBytes
        DeclaredInspected = $(if ($null -ne $passSummary -and $passSummary.PSObject.Properties['InspectedFiles']) { [int]$passSummary.InspectedFiles } else { -1 })
        CheckpointAssets = $(if ($null -ne $checkpointSummary -and $checkpointSummary.PSObject.Properties['CanonicalAssets']) { [int]$checkpointSummary.CanonicalAssets } else { -1 })
        DeclaredCountMismatch = $declaredCountMismatch
        BytesMismatch = $bytesMismatch
        Unmatched = $unmatched
        DuplicateNames = $duplicateNames
        Consistent = $consistent
    }
}
function Format-ExtensionBreakdown($result, [int]$top) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Files: {0}; bytes: {1}; extensions: {2}; inspected: {3} (declared {4})' -f $result.Files, $result.Bytes, $result.Extensions.Count, $result.Inspected, $result.DeclaredInspected))
    $index = 0
    foreach ($entry in $result.Extensions) {
        if ($top -gt 0 -and $index -ge $top) { break }
        $lines.Add(('  {0}: {1} files, {2} bytes, inspected {3}, largest {4} ({5} bytes)' -f $entry.Extension, $entry.Files, $entry.Bytes, $entry.Inspected, $entry.LargestName, $entry.LargestBytes))
        $index++
    }
    foreach ($entry in $result.DeclaredCountMismatch) { $lines.Add('  declared-count-mismatch: ' + $entry) }
    foreach ($entry in $result.BytesMismatch) { $lines.Add('  bytes-mismatch: ' + $entry) }
    foreach ($entry in $result.Unmatched) { $lines.Add('  unmatched-inspected-row: ' + $entry) }
    foreach ($entry in $result.DuplicateNames) { $lines.Add('  duplicate-listing-entry: ' + $entry) }
    return $lines
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-ext-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-ExtensionBreakdown ([IO.Path]::GetFullPath($BundlePath))
        foreach ($line in (Format-ExtensionBreakdown $result $Top)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Extension breakdown refused: ' + $result.DeclaredCountMismatch.Count + ' declared counts, ' + $result.BytesMismatch.Count + ' byte totals, ' + $result.Unmatched.Count + ' unmatched rows, ' + $result.DuplicateNames.Count + ' duplicate names.') }
        Assert 'the real bundle breakdown is consistent' $result.Consistent
        Assert 'the declared inspected count equals the rows the breakdown saw' ($result.DeclaredInspected -eq $result.Inspected)
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-extension-breakdown'; Bundle = $result.Bundle
                Files = $result.Files; Bytes = $result.Bytes; Extensions = $result.Extensions.Count
                Inspected = $result.Inspected; InspectedBytes = $result.InspectedBytes; DeclaredInspected = $result.DeclaredInspected
                CheckpointAssets = $result.CheckpointAssets
                DeclaredCountMismatch = $result.DeclaredCountMismatch.Count; BytesMismatch = $result.BytesMismatch.Count
                Unmatched = $result.Unmatched.Count; DuplicateNames = $result.DuplicateNames.Count
                Table = @($result.Extensions | ForEach-Object {
                        [pscustomobject]@{ Extension = $_.Extension; Files = $_.Files; Bytes = $_.Bytes; Inspected = $_.Inspected; LargestName = $_.LargestName; LargestBytes = $_.LargestBytes }
                    })
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 5)
        }
        Write-Host ('{0} extension breakdown assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    function New-ExtCase([string]$name) {
        $root = Join-Path $workRoot $name
        [IO.Directory]::CreateDirectory((Join-Path $root 'TEXTURE_EXPORT')) | Out-Null
        return $root
    }
    function Write-ExtCase([string]$root, [object[]]$listing, [object[]]$pass, $summary) {
        Write-Utf8 (Join-Path $root 'UNPACKED-listing.csv') ((@($listing) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
        Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\files.csv') ((@($pass) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
        if ($null -ne $summary) { Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\summary.json') ($summary | ConvertTo-Json -Depth 4) }
        return $root
    }
    $listingRows = @(
        [pscustomobject]@{ FullName = 'UNPACKED\a.ncgr'; Length = 300; SHA256 = ('A' * 64) },
        [pscustomobject]@{ FullName = 'UNPACKED\b.ncgr'; Length = 100; SHA256 = ('B' * 64) },
        [pscustomobject]@{ FullName = 'UNPACKED\c.sdat'; Length = 50; SHA256 = ('C' * 64) },
        [pscustomobject]@{ FullName = 'UNPACKED\README'; Length = 5; SHA256 = ('D' * 64) }
    )
    $passRows = @(
        [pscustomobject]@{ Id = 'a1'; Parent = ''; Path = 'UNPACKED\a.ncgr'; Signature = 'RGCN'; Bytes = 300; SHA256 = ('A' * 64) },
        [pscustomobject]@{ Id = 'a2'; Parent = ''; Path = 'UNPACKED\b.ncgr'; Signature = 'RGCN'; Bytes = 100; SHA256 = ('B' * 64) },
        [pscustomobject]@{ Id = 'a3'; Parent = ''; Path = 'UNPACKED\c.sdat'; Signature = 'SDAT'; Bytes = 50; SHA256 = ('C' * 64) }
    )
    $summary = [ordered]@{ InspectedFiles = 3; RootFiles = 4; PNGs = 0; Complete = $false }
    $good = Write-ExtCase (New-ExtCase 'good') $listingRows $passRows $summary
    $measured = Invoke-ExtensionBreakdown $good
    Assert 'a consistent listing breaks down' $measured.Consistent
    Assert 'files and bytes total correctly' ($measured.Files -eq 4 -and $measured.Bytes -eq 455)
    Assert 'extensions are counted' ($measured.Extensions.Count -eq 3)
    Assert 'the largest extension comes first' ($measured.Extensions[0].Extension -ceq '.ncgr' -and $measured.Extensions[0].Files -eq 2 -and $measured.Extensions[0].Bytes -eq 400)
    Assert 'the largest member of an extension is recorded' ($measured.Extensions[0].LargestName -ceq 'UNPACKED\a.ncgr' -and $measured.Extensions[0].LargestBytes -eq 300)
    Assert 'a file with no extension is grouped apart' (@($measured.Extensions | Where-Object { $_.Extension -ceq '(none)' }).Count -eq 1)
    Assert 'inspected counts per extension are recorded' ($measured.Extensions[0].Inspected -eq 2 -and $measured.Inspected -eq 3)
    Assert 'the declared inspected count is read' ($measured.DeclaredInspected -eq 3)
    $lines = @(Format-ExtensionBreakdown $measured 2)
    Assert 'the report prints the totals with the declared count' (@($lines | Where-Object { $_ -match 'Files: 4; bytes: 455; extensions: 3; inspected: 3 \(declared 3\)' }).Count -eq 1)
    Assert 'the top limit bounds the table printed' ($lines.Count -eq 3)
    Assert 'the report prints a row with count, bytes, inspected and largest' (@($lines | Where-Object { $_ -match '\.ncgr: 2 files, 400 bytes, inspected 2, largest UNPACKED\\a\.ncgr \(300 bytes\)' }).Count -eq 1)
    $wrongSummary = [ordered]@{ InspectedFiles = 4 }
    $countCase = Write-ExtCase (New-ExtCase 'declared') $listingRows $passRows $wrongSummary
    $countResult = Invoke-ExtensionBreakdown $countCase
    Assert 'a declared inspected count that disagrees is refused' (-not $countResult.Consistent -and $countResult.DeclaredCountMismatch.Count -eq 1)
    Assert 'the declared-count refusal prints both numbers' (@(Format-ExtensionBreakdown $countResult 0 | Where-Object { $_ -match 'InspectedFiles declares 4, rows present 3' }).Count -eq 1)
    $lyingPass = @(
        [pscustomobject]@{ Id = 'a1'; Parent = ''; Path = 'UNPACKED\a.ncgr'; Signature = 'RGCN'; Bytes = 301; SHA256 = ('A' * 64) },
        $passRows[1],
        $passRows[2]
    )
    $bytesCase = Write-ExtCase (New-ExtCase 'bytes') $listingRows $lyingPass $summary
    $bytesResult = Invoke-ExtensionBreakdown $bytesCase
    Assert 'recorded bytes that disagree with the listing are refused' (-not $bytesResult.Consistent -and $bytesResult.BytesMismatch.Count -eq 1)
    Assert 'the byte refusal prints both totals' (@(Format-ExtensionBreakdown $bytesResult 0 | Where-Object { $_ -match 'record 451 bytes, the listing declares 450' }).Count -eq 1)
    $dupListing = $listingRows + [pscustomobject]@{ FullName = 'UNPACKED\sub\a.ncgr'; Length = 10; SHA256 = ('E' * 64) }
    $dupCase = Write-ExtCase (New-ExtCase 'duplicate') $dupListing $passRows $summary
    $dupResult = Invoke-ExtensionBreakdown $dupCase
    Assert 'a listing with two entries of the same name is refused' (-not $dupResult.Consistent -and $dupResult.DuplicateNames.Count -eq 1 -and $dupResult.DuplicateNames[0] -ceq 'a.ncgr')
    $extraPass = $passRows + [pscustomobject]@{ Id = 'a4'; Parent = ''; Path = 'UNPACKED\ghost.ncgr'; Signature = 'RGCN'; Bytes = 7; SHA256 = ('F' * 64) }
    $extraCase = Write-ExtCase (New-ExtCase 'unmatched') $listingRows $extraPass ([ordered]@{ InspectedFiles = 4 })
    $extraResult = Invoke-ExtensionBreakdown $extraCase
    Assert 'an inspected file the listing never declares is refused' (-not $extraResult.Consistent -and $extraResult.Unmatched.Count -eq 1 -and $extraResult.Unmatched[0] -ceq 'ghost.ncgr')
    $noSummaryCase = Write-ExtCase (New-ExtCase 'no-summary') $listingRows $passRows $null
    $noSummaryResult = Invoke-ExtensionBreakdown $noSummaryCase
    Assert 'a bundle without the pass summary reports no declared count rather than failing' ($noSummaryResult.DeclaredInspected -eq -1 -and $noSummaryResult.Consistent)
    $checkpointCase = New-ExtCase 'checkpoint'
    [IO.Directory]::CreateDirectory((Join-Path $checkpointCase 'checkpoint')) | Out-Null
    Write-ExtCase $checkpointCase $listingRows $passRows $summary | Out-Null
    Write-Utf8 (Join-Path $checkpointCase 'checkpoint\summary.json') '{"SchemaVersion":2,"CanonicalAssets":12,"Occurrences":30}'
    $checkpointResult = Invoke-ExtensionBreakdown $checkpointCase
    Assert 'the checkpoint asset count is reported as context and never compared with files' ($checkpointResult.CheckpointAssets -eq 12 -and $checkpointResult.Files -eq 4 -and $checkpointResult.Consistent)
    $missing = Join-Path $workRoot 'missing'
    [IO.Directory]::CreateDirectory((Join-Path $missing 'TEXTURE_EXPORT')) | Out-Null
    Write-Utf8 (Join-Path $missing 'TEXTURE_EXPORT\files.csv') ((@($passRows[0]) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $threw = $false
    try { Invoke-ExtensionBreakdown $missing | Out-Null } catch { $threw = $true }
    Assert 'a bundle without the listing is refused' $threw
    $twice = Invoke-ExtensionBreakdown $good
    Assert 'breaking the same listing down twice gives the same totals' ($twice.Bytes -eq $measured.Bytes -and $twice.Extensions.Count -eq $measured.Extensions.Count)
    Write-Host ('{0} extension breakdown assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
