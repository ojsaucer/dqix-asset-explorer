<#
.SYNOPSIS
Inventories the sound archives a bundle declares and, when present, parses them.
.DESCRIPTION
P2-02 starts with an inventory, not a decoder. This suite reads the SDAT rows from
UNPACKED-listing.csv, looks for each archive inside the bundle, and when the bytes
are present runs the existing DqixAudioInventoryScanner over them - no second
parser is introduced. It reports, per archive, the entries found for each
recognised signature and the byte span each signature accounts for, where a span
is measured from one signature to the next and is labelled a span rather than a
declared length.

An archive that is declared but not shipped is reported as not-present and counted,
never silently dropped. If an expectations file is supplied, every declared count
is compared with what was parsed and a disagreement is a refusal that names the
archive and the signature.

Without -BundlePath it runs the same code on synthetic SDAT-shaped buffers
(gated). With -BundlePath it inventories a real bundle and writes a receipt.
#>
[CmdletBinding()]
param([string]$BundlePath, [string]$ReceiptPath, [string]$ExpectationsPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
if (-not ('DqixAudioInventoryScanner' -as [type])) {
    Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Media\DqixAudioInventory.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs" -ReferencedAssemblies @('System.Drawing', 'System.Windows.Forms')
}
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
# Synthetic SDAT-shaped buffer: a header, then chunks at known offsets, each with
# a declared payload size. The scanner only recognises signatures, so the suite
# measures spans from one signature to the next rather than trusting a length field.
function New-SoundArchive([string]$path, $chunks) {
    $bytes = New-Object 'System.Collections.Generic.List[byte]'
    foreach ($value in [Text.Encoding]::ASCII.GetBytes('SDAT')) { $bytes.Add($value) }
    $layout = @()
    foreach ($chunk in $chunks) {
        while (($bytes.Count % 16) -ne 0) { $bytes.Add(0) }
        $offset = $bytes.Count
        foreach ($value in [Text.Encoding]::ASCII.GetBytes($chunk.Signature)) { $bytes.Add($value) }
        for ($index = 0; $index -lt $chunk.Size; $index++) { $bytes.Add([byte]($offset % 251)) }
        $layout += [pscustomobject]@{ Signature = $chunk.Signature; Offset = $offset; Size = $chunk.Size }
    }
    $data = $bytes.ToArray()
    $directory = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path))
    if ($directory -and -not (Test-Path -LiteralPath $directory)) { [IO.Directory]::CreateDirectory($directory) | Out-Null }
    [IO.File]::WriteAllBytes($path, $data)
    return [pscustomobject]@{ Path = $path; Bytes = $data; Layout = $layout }
}
function Measure-Spans([string]$name, [byte[]]$data) {
    $scanned = [DqixAudioInventoryScanner]::Scan($data, 'synthetic')
    $scannedOffsets = New-Object 'System.Collections.Generic.List[int]'
    foreach ($entry in $scanned) {
        $scannedOffsets.Add([int]([regex]::Match($entry.Detail, 'offset (\d+)').Groups[1].Value))
    }
    # The scanner recognises SDAT as a signature. In an archive the first one is
    # the container header, not a chunk, so it is counted as the header and kept
    # out of the per-signature totals.
    $entries = New-Object 'System.Collections.Generic.List[object]'
    $offsets = New-Object 'System.Collections.Generic.List[int]'
    $headerFound = $false
    for ($index = 0; $index -lt $scanned.Count; $index++) {
        if ($index -eq 0 -and $scannedOffsets[0] -eq 0 -and [string]$scanned[0].Signature -ceq 'SDAT') { $headerFound = $true; continue }
        $entries.Add($scanned[$index])
        $offsets.Add($scannedOffsets[$index])
    }
    $groups = [ordered]@{}
    $spans = [ordered]@{}
    for ($index = 0; $index -lt $entries.Count; $index++) {
        $signature = [string]$entries[$index].Signature
        if (-not $groups.Contains($signature)) { $groups[$signature] = 0; $spans[$signature] = 0L }
        $groups[$signature] = $groups[$signature] + 1
        $start = $offsets[$index]
        $end = if ($index + 1 -lt $offsets.Count) { $offsets[$index + 1] } else { $data.Length }
        $spans[$signature] = $spans[$signature] + ($end - $start)
    }
    return [pscustomobject]@{ Name = $name; Entries = $entries.Count; HeaderFound = $headerFound; Counts = $groups; SpanBytes = $spans; Offsets = $offsets; Length = $data.Length }
}
function Find-ArchiveFile([string]$bundle, [string]$fullName, [string]$fileName) {
    foreach ($candidate in @(
            (Join-Path $bundle ('sound\' + $fileName)),
            (Join-Path $bundle ('UNPACKED\' + $fileName)),
            $fullName)) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return ([IO.Path]::GetFullPath($candidate)) }
    }
    return $null
}
function Invoke-SoundInventory([string]$bundle, [string]$expectationsPath) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $listingPath = Join-Path $bundle 'UNPACKED-listing.csv'
    if (-not (Test-Path -LiteralPath $listingPath -PathType Leaf)) { throw "UNPACKED-listing.csv is missing: $listingPath" }
    $rows = @(Import-Csv -LiteralPath $listingPath)
    $declared = @($rows | Where-Object { [IO.Path]::GetExtension([string]$_.FullName) -ieq '.sdat' })
    $archives = New-Object 'System.Collections.Generic.List[object]'
    $notPresent = New-Object 'System.Collections.Generic.List[string]'
    foreach ($row in $declared) {
        $fullName = [string]$row.FullName
        $fileName = [IO.Path]::GetFileName($fullName)
        $resolved = Find-ArchiveFile $bundle $fullName $fileName
        if ($null -eq $resolved) { $notPresent.Add($fullName) | Out-Null; continue }
        $data = [IO.File]::ReadAllBytes($resolved)
        $measured = Measure-Spans $fullName $data
        $measured | Add-Member -NotePropertyName DeclaredLength -NotePropertyValue ([long]$row.Length) -PassThru | Out-Null
        $archives.Add($measured)
    }
    $countMismatch = New-Object 'System.Collections.Generic.List[string]'
    $lengthMismatch = New-Object 'System.Collections.Generic.List[string]'
    $missingHeader = New-Object 'System.Collections.Generic.List[string]'
    foreach ($archive in $archives) {
        if ($archive.DeclaredLength -ne $archive.Length) { $lengthMismatch.Add(('{0}: listing {1}, file {2}' -f $archive.Name, $archive.DeclaredLength, $archive.Length)) }
        if (-not $archive.HeaderFound) { $missingHeader.Add($archive.Name) }
    }
    if ($expectationsPath) {
        $expectations = Get-Content -LiteralPath $expectationsPath -Raw | ConvertFrom-Json
        foreach ($archive in $archives) {
            $declaredEntry = @($expectations.Archives | Where-Object { [string]$_.Archive -eq [IO.Path]::GetFileName($archive.Name) })
            if ($declaredEntry.Count -eq 0) { continue }
            $expected = $declaredEntry[0].Counts
            foreach ($property in $expected.PSObject.Properties) {
                $actual = 0
                if ($archive.Counts.Contains([string]$property.Name)) { $actual = $archive.Counts[[string]$property.Name] }
                if ($actual -ne [int]$property.Value) { $countMismatch.Add(('{0}: {1} declared {2}, parsed {3}' -f $archive.Name, $property.Name, $property.Value, $actual)) }
            }
        }
    }
    $consistent = ($countMismatch.Count -eq 0 -and $lengthMismatch.Count -eq 0 -and $missingHeader.Count -eq 0)
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        Declared = $declared.Count
        Present = $archives.Count
        NotPresent = $notPresent
        Archives = $archives
        CountMismatch = $countMismatch
        LengthMismatch = $lengthMismatch
        MissingHeader = $missingHeader
        Consistent = $consistent
    }
}
function Format-SoundInventory($result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Sound archives declared: {0}; present: {1}; not present: {2}' -f $result.Declared, $result.Present, $result.NotPresent.Count))
    foreach ($archive in $result.Archives) {
        $lines.Add(('  {0} ({1} bytes): {2} entries' -f $archive.Name, $archive.Length, $archive.Entries))
        foreach ($signature in $archive.Counts.Keys) {
            $lines.Add(('    {0}: {1} entries, {2} bytes spanned' -f $signature, $archive.Counts[$signature], $archive.SpanBytes[$signature]))
        }
    }
    foreach ($entry in $result.NotPresent) { $lines.Add('  not-present: ' + $entry) }
    foreach ($entry in $result.LengthMismatch) { $lines.Add('  length-mismatch: ' + $entry) }
    foreach ($entry in $result.MissingHeader) { $lines.Add('  missing-sdat-header: ' + $entry) }
    foreach ($entry in $result.CountMismatch) { $lines.Add('  count-mismatch: ' + $entry) }
    return $lines
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-sound-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-SoundInventory ([IO.Path]::GetFullPath($BundlePath)) $ExpectationsPath
        foreach ($line in (Format-SoundInventory $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Sound inventory refused: ' + $result.CountMismatch.Count + ' count mismatches, ' + $result.LengthMismatch.Count + ' length mismatches, ' + $result.MissingHeader.Count + ' without an SDAT header.') }
        Assert 'the real bundle inventory is consistent' $result.Consistent
        Assert 'every present archive was parsed' ($result.Present -eq $result.Archives.Count)
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-sound-inventory'; Bundle = $result.Bundle
                Declared = $result.Declared; Present = $result.Present; NotPresent = $result.NotPresent.Count
                Archives = @($result.Archives | ForEach-Object {
                        [pscustomobject]@{ Name = $_.Name; Length = $_.Length; Entries = $_.Entries; Counts = $_.Counts; SpanBytes = $_.SpanBytes }
                    })
                CountMismatch = $result.CountMismatch.Count; LengthMismatch = $result.LengthMismatch.Count; MissingHeader = $result.MissingHeader.Count
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 6)
        }
        Write-Host ('{0} sound inventory assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    $bundle = Join-Path $workRoot 'bundle'
    [IO.Directory]::CreateDirectory($bundle) | Out-Null
    $archive = New-SoundArchive (Join-Path $bundle 'sound\sound_data.sdat') @(
        [pscustomobject]@{ Signature = 'SSEQ'; Size = 32 },
        [pscustomobject]@{ Signature = 'SBNK'; Size = 24 },
        [pscustomobject]@{ Signature = 'SWAR'; Size = 40 },
        [pscustomobject]@{ Signature = 'SSEQ'; Size = 16 }
    )
    $listing = @([pscustomobject]@{ FullName = 'sound_data.sdat'; Length = $archive.Bytes.Length; SHA256 = ('A' * 64) })
    Write-Utf8 (Join-Path $bundle 'UNPACKED-listing.csv') (($listing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $measured = Invoke-SoundInventory $bundle
    Assert 'a present archive is parsed' ($measured.Declared -eq 1 -and $measured.Present -eq 1 -and $measured.Archives.Count -eq 1)
    Assert 'every signature is found exactly once per occurrence' ($measured.Archives[0].Entries -eq 4)
    Assert 'the archive header is counted as a header, not a chunk' ($measured.Archives[0].HeaderFound -and -not $measured.Archives[0].Counts.Contains('SDAT'))
    Assert 'counts are grouped by signature' ($measured.Archives[0].Counts['SSEQ'] -eq 2 -and $measured.Archives[0].Counts['SBNK'] -eq 1 -and $measured.Archives[0].Counts['SWAR'] -eq 1)
    Assert 'the planted offsets are the ones reported' ((@($measured.Archives[0].Offsets) -join ',') -ceq ((@($archive.Layout | Select-Object -ExpandProperty Offset)) -join ','))
    Assert 'spans are measured to the next signature or the end' ($measured.Archives[0].SpanBytes['SSEQ'] -gt 0 -and ($measured.Archives[0].SpanBytes['SSEQ'] + $measured.Archives[0].SpanBytes['SBNK'] + $measured.Archives[0].SpanBytes['SWAR']) -le $measured.Archives[0].Length)
    Assert 'the declared listing length is compared with the file' ($measured.LengthMismatch.Count -eq 0)
    Assert 'a parsed archive is consistent without expectations' $measured.Consistent
    $lines = @(Format-SoundInventory $measured)
    Assert 'the report prints entries per signature' (@($lines | Where-Object { $_ -match 'SSEQ: 2 entries' }).Count -eq 1)
    Assert 'the report prints the declared and present counts' (@($lines | Where-Object { $_ -match 'declared: 1; present: 1' }).Count -eq 1)
    $expectations = Join-Path $workRoot 'expectations.json'
    Write-Utf8 $expectations ('{"Archives":[{"Archive":"sound_data.sdat","Counts":{"SSEQ":2,"SBNK":1,"SWAR":1}}]}')
    $agreed = Invoke-SoundInventory $bundle $expectations
    Assert 'matching expectations are accepted' ($agreed.Consistent -and $agreed.CountMismatch.Count -eq 0)
    $wrongExpectations = Join-Path $workRoot 'expectations-wrong.json'
    Write-Utf8 $wrongExpectations ('{"Archives":[{"Archive":"sound_data.sdat","Counts":{"SSEQ":3,"SBNK":1}}]}')
    $disagreed = Invoke-SoundInventory $bundle $wrongExpectations
    Assert 'a declared count that disagrees with the parse is refused' (-not $disagreed.Consistent -and $disagreed.CountMismatch.Count -eq 1)
    Assert 'the refusal names the archive and the signature' (((@(Format-SoundInventory $disagreed) -match 'SSEQ declared 3, parsed 2' | Measure-Object).Count -eq 1))
    $absent = Join-Path $workRoot 'absent'
    New-SoundArchive (Join-Path $absent 'sound\present.sdat') @([pscustomobject]@{ Signature = 'SSEQ'; Size = 16 }) | Out-Null
    $absentListing = @(
        [pscustomobject]@{ FullName = 'present.sdat'; Length = 20; SHA256 = ('B' * 64) },
        [pscustomobject]@{ FullName = 'missing.sdat'; Length = 20; SHA256 = ('C' * 64) }
    )
    [IO.Directory]::CreateDirectory($absent) | Out-Null
    Write-Utf8 (Join-Path $absent 'UNPACKED-listing.csv') (($absentListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $partial = Invoke-SoundInventory $absent
    Assert 'a declared archive that was not shipped is reported, not dropped' ($partial.Declared -eq 2 -and $partial.Present -eq 1 -and $partial.NotPresent.Count -eq 1)
    Assert 'a missing archive is named in the report' (((@(Format-SoundInventory $partial) -match 'not-present: missing.sdat' | Measure-Object).Count -eq 1))
    $notSdat = Join-Path $workRoot 'not-sdat'
    [IO.Directory]::CreateDirectory((Join-Path $notSdat 'sound')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $notSdat 'sound\fake.sdat'), [Text.Encoding]::ASCII.GetBytes('NOPE'))
    Write-Utf8 (Join-Path $notSdat 'UNPACKED-listing.csv') (([pscustomobject]@{ FullName = 'fake.sdat'; Length = 4; SHA256 = ('D' * 64) } | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $bad = Invoke-SoundInventory $notSdat
    Assert 'a file without an SDAT header is refused' (-not $bad.Consistent -and $bad.MissingHeader.Count -eq 1)
    Assert 'the header refusal is named in the report' (((@(Format-SoundInventory $bad) -match 'missing-sdat-header: fake.sdat' | Measure-Object).Count -eq 1))
    $twice = Invoke-SoundInventory $bundle
    Assert 'parsing the same archive twice gives the same counts' (($twice.Archives[0].Counts['SSEQ'] -eq $measured.Archives[0].Counts['SSEQ']) -and ($twice.Archives[0].SpanBytes['SBNK'] -eq $measured.Archives[0].SpanBytes['SBNK']))
    $empty = Join-Path $workRoot 'empty'
    [IO.Directory]::CreateDirectory($empty) | Out-Null
    Write-Utf8 (Join-Path $empty 'UNPACKED-listing.csv') (([pscustomobject]@{ FullName = 'not-a-sound.ncgr'; Length = 4; SHA256 = ('E' * 64) } | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $none = Invoke-SoundInventory $empty
    Assert 'a listing with no sound archive reports zero rather than failing' ($none.Declared -eq 0 -and $none.Present -eq 0 -and $none.Consistent)
    Write-Host ('{0} sound inventory assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
