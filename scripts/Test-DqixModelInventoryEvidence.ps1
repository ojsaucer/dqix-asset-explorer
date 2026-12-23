<#
.SYNOPSIS
Inventories the 3D model and texture set a bundle records, and checks it.
.DESCRIPTION
P2-05 starts from what the build already recorded: TEXTURE_EXPORT/files.csv rows
whose Signature is BMD0 (model) or BTX0 (texture), reconciled against the
UNPACKED listing that declares the file set. Nothing here parses a model; the
point is to state which models and textures exist, which container each sits in,
and whether each model has a texture beside it, so the later export work has a
denominator.

Reported per bundle:

  * model rows and texture rows, counted by signature;
  * pairing: a model is paired when a texture row lives in the same container
    directory, and unpaired models are listed by name;
  * declared length against the recorded byte count for each matched row;
  * signature rows the listing does not declare, and listing rows with a model
    or texture extension that the pass never recorded;
  * when the file itself is shipped, its magic is read after the existing
    DqixLzDecompressor has decoded an LZ10 file, and a magic that disagrees with
    the recorded signature is a refusal.

Without -BundlePath it runs the same code on synthetic bundles (gated). With
-BundlePath it inventories a real bundle and writes a receipt.
#>
[CmdletBinding()]
param([string]$BundlePath, [string]$ReceiptPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not ('DqixLzDecompressor' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs" }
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
# LZ10 with only literal blocks: header, then flag bytes each covering 8 literals.
# The size field is little-endian, as DqixLzDecompressor reads it.
function Compress-Literals([byte[]]$source) {
    $output = New-Object 'System.Collections.Generic.List[byte]'
    $output.Add(0x10)
    $output.Add([byte]($source.Length -band 0xFF))
    $output.Add([byte](($source.Length -shr 8) -band 0xFF))
    $output.Add([byte](($source.Length -shr 16) -band 0xFF))
    for ($index = 0; $index -lt $source.Length; $index += 8) {
        $output.Add(0)
        for ($inner = 0; $inner -lt 8 -and ($index + $inner) -lt $source.Length; $inner++) { $output.Add($source[$index + $inner]) }
    }
    return $output.ToArray()
}
function New-NitroFile([string]$path, [string]$magic, [int]$payloadBytes, [switch]$Compressed) {
    $bytes = New-Object 'System.Collections.Generic.List[byte]'
    foreach ($value in [Text.Encoding]::ASCII.GetBytes($magic)) { $bytes.Add($value) }
    for ($index = 0; $index -lt $payloadBytes; $index++) { $bytes.Add([byte]($index % 253)) }
    $data = $bytes.ToArray()
    if ($Compressed) { $data = Compress-Literals $data }
    $directory = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path))
    if ($directory -and -not (Test-Path -LiteralPath $directory)) { [IO.Directory]::CreateDirectory($directory) | Out-Null }
    [IO.File]::WriteAllBytes($path, $data)
    return $data
}
function Find-Shipped([string]$bundle, [string]$listingFullName, [string]$leaf) {
    foreach ($candidate in @(
            $listingFullName,
            (Join-Path $bundle ('UNPACKED\' + $listingFullName)),
            (Join-Path $bundle ('UNPACKED\' + $leaf)),
            (Join-Path $bundle ('models\' + $leaf)))) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return ([IO.Path]::GetFullPath($candidate)) }
    }
    return $null
}
function Invoke-ModelInventory([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $rowList = @(Read-Rows (Join-Path $bundle 'TEXTURE_EXPORT\files.csv') @('Id', 'Path', 'Signature', 'Bytes', 'SHA256', 'Status', 'CanonicalId', 'Detail') 'TEXTURE_EXPORT/files.csv')
    $listing = @(Read-Rows (Join-Path $bundle 'UNPACKED-listing.csv') @('FullName', 'Length', 'SHA256') 'UNPACKED-listing.csv')
    $declaredByLeaf = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    $declaredDuplicates = New-Object 'System.Collections.Generic.List[string]'
    foreach ($entry in $listing) {
        $leaf = [IO.Path]::GetFileName([string]$entry.FullName)
        if ($declaredByLeaf.ContainsKey($leaf)) { $declaredDuplicates.Add($leaf) | Out-Null; continue }
        $declaredByLeaf[$leaf] = $entry
    }
    $all = @($rowList | Where-Object { [string]$_.Signature -in @('BMD0', 'BTX0') })
    $models = @($all | Where-Object { [string]$_.Signature -ceq 'BMD0' })
    $textures = @($all | Where-Object { [string]$_.Signature -ceq 'BTX0' })
    $unlisted = New-Object 'System.Collections.Generic.List[string]'
    $lengthMismatch = New-Object 'System.Collections.Generic.List[string]'
    $magicMismatch = New-Object 'System.Collections.Generic.List[string]'
    $shippedVerified = 0
    $compressed = New-Object 'System.Collections.Generic.List[string]'
    $containers = [ordered]@{}
    foreach ($row in $all) {
        $leaf = [IO.Path]::GetFileName([string]$row.Path)
        if (-not $declaredByLeaf.ContainsKey($leaf)) { $unlisted.Add($leaf) | Out-Null; continue }
        $declared = $declaredByLeaf[$leaf]
        $fullName = [string]$declared.FullName
        $directory = [IO.Path]::GetDirectoryName($fullName)
        if (-not $containers.Contains($directory)) { $containers[$directory] = [pscustomobject]@{ Directory = $directory; Models = 0; Textures = 0 } }
        if ([string]$row.Signature -ceq 'BMD0') { $containers[$directory].Models = $containers[$directory].Models + 1 } else { $containers[$directory].Textures = $containers[$directory].Textures + 1 }
        if ([long]$declared.Length -ne [long]$row.Bytes) { $lengthMismatch.Add(('{0}: declared {1}, recorded {2}' -f $leaf, $declared.Length, $row.Bytes)) }
        $shipped = Find-Shipped $bundle $fullName $leaf
        if ($null -eq $shipped) { continue }
        $data = [IO.File]::ReadAllBytes($shipped)
        $magic = ''
        if ($data.Length -ge 4) {
            if ($data[0] -eq 0x10) {
                $compressed.Add($leaf) | Out-Null
                $decoded = [DqixLzDecompressor]::DecompressLz10($data)
                if ($decoded -and $decoded.Length -ge 4) { $magic = [Text.Encoding]::ASCII.GetString($decoded, 0, 4) }
            }
            else { $magic = [Text.Encoding]::ASCII.GetString($data, 0, 4) }
        }
        $shippedVerified++
        if ($magic -cne [string]$row.Signature) { $magicMismatch.Add(('{0}: recorded {1}, file {2}' -f $leaf, $row.Signature, $(if ($magic) { $magic } else { '(too short)' }))) }
    }
    $paired = 0
    $unpaired = New-Object 'System.Collections.Generic.List[string]'
    foreach ($entry in $containers.Values) {
        if ($entry.Models -eq 0) { continue }
        if ($entry.Textures -gt 0) { $paired += $entry.Models }
        else { for ($index = 0; $index -lt $entry.Models; $index++) { $unpaired.Add($entry.Directory) | Out-Null } }
    }
    $notRecorded = New-Object 'System.Collections.Generic.List[string]'
    $recordedLeaves = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $all) { $recordedLeaves[[IO.Path]::GetFileName([string]$row.Path)] = $true }
    foreach ($entry in $listing) {
        $extension = [IO.Path]::GetExtension([string]$entry.FullName).ToLowerInvariant()
        if ($extension -notin @('.nsbmd', '.bmd', '.nsbtx', '.btx')) { continue }
        $leaf = [IO.Path]::GetFileName([string]$entry.FullName)
        if (-not $recordedLeaves.ContainsKey($leaf)) { $notRecorded.Add($leaf) | Out-Null }
    }
    $consistent = ($lengthMismatch.Count -eq 0 -and $magicMismatch.Count -eq 0 -and $unlisted.Count -eq 0)
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        Records = $rowList.Count
        Models = $models.Count
        Textures = $textures.Count
        Containers = @($containers.Values)
        Paired = $paired
        Unpaired = $unpaired
        Unlisted = $unlisted
        LengthMismatch = $lengthMismatch
        MagicMismatch = $magicMismatch
        NotRecorded = $notRecorded
        ShippedVerified = $shippedVerified
        Compressed = $compressed
        DeclaredDuplicates = $declaredDuplicates
        Consistent = $consistent
    }
}
function Format-ModelInventory($result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Models: {0}; textures: {1}; containers: {2}; shipped and verified: {3}' -f $result.Models, $result.Textures, $result.Containers.Count, $result.ShippedVerified))
    $lines.Add(('Paired models: {0}; unpaired: {1}; compressed files decoded: {2}' -f $result.Paired, $result.Unpaired.Count, $result.Compressed.Count))
    foreach ($container in $result.Containers) { $lines.Add(('  {0}: {1} models, {2} textures' -f $container.Directory, $container.Models, $container.Textures)) }
    foreach ($entry in $result.Unpaired) { $lines.Add('  unpaired-model: ' + $entry) }
    foreach ($entry in $result.Unlisted) { $lines.Add('  unlisted-signature-row: ' + $entry) }
    foreach ($entry in $result.NotRecorded) { $lines.Add('  not-recorded: ' + $entry) }
    foreach ($entry in $result.LengthMismatch) { $lines.Add('  length-mismatch: ' + $entry) }
    foreach ($entry in $result.MagicMismatch) { $lines.Add('  magic-mismatch: ' + $entry) }
    foreach ($entry in $result.DeclaredDuplicates) { $lines.Add('  duplicate-listing-entry: ' + $entry) }
    return $lines
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-models-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-ModelInventory ([IO.Path]::GetFullPath($BundlePath))
        foreach ($line in (Format-ModelInventory $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Model inventory refused: ' + $result.LengthMismatch.Count + ' length mismatches, ' + $result.MagicMismatch.Count + ' magic mismatches, ' + $result.Unlisted.Count + ' signature rows the listing does not declare.') }
        Assert 'the real bundle model inventory is consistent' $result.Consistent
        Assert 'every model and texture row was declared by the listing' ($result.Unlisted.Count -eq 0)
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-model-inventory'; Bundle = $result.Bundle
                Records = $result.Records; Models = $result.Models; Textures = $result.Textures
                Containers = $result.Containers.Count; Paired = $result.Paired; Unpaired = $result.Unpaired.Count
                ShippedVerified = $result.ShippedVerified; Compressed = $result.Compressed.Count
                LengthMismatch = $result.LengthMismatch.Count; MagicMismatch = $result.MagicMismatch.Count
                NotRecorded = $result.NotRecorded.Count; Unlisted = $result.Unlisted.Count
                ContainerDetail = @($result.Containers)
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 5)
        }
        Write-Host ('{0} model inventory assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    function New-Case([string]$name) {
        $root = Join-Path $workRoot $name
        [IO.Directory]::CreateDirectory((Join-Path $root 'TEXTURE_EXPORT')) | Out-Null
        return $root
    }
    $rows = New-Object 'System.Collections.Generic.List[object]'
    $listing = New-Object 'System.Collections.Generic.List[object]'
    function Add-Pair($rowList, $listingList, [string]$id, [string]$fullName, [string]$signature, [long]$bytes) {
        $rowList.Add([pscustomobject]@{ Id = $id; Parent = 'a000001'; Source = $fullName; Path = $fullName; Bytes = $bytes; SHA256 = ('A' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = ''; Signature = $signature })
        $listingList.Add([pscustomobject]@{ FullName = $fullName; Length = $bytes; SHA256 = ('A' * 64) })
    }
    $good = New-Case 'good'
    Add-Pair $rows $listing 'a000101' 'map\m1\hero.nsbmd' 'BMD0' 64
    Add-Pair $rows $listing 'a000102' 'map\m1\hero.nsbtx' 'BTX0' 48
    Add-Pair $rows $listing 'a000103' 'map\m2\crate.nsbmd' 'BMD0' 64
    Write-Utf8 (Join-Path $good 'TEXTURE_EXPORT\files.csv') (($rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $good 'UNPACKED-listing.csv') (($listing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $measured = Invoke-ModelInventory $good
    Assert 'models and textures are counted by signature' ($measured.Models -eq 2 -and $measured.Textures -eq 1)
    Assert 'containers are grouped by directory' ($measured.Containers.Count -eq 2)
    Assert 'a model with a texture beside it is paired' ($measured.Paired -eq 1 -and $measured.Unpaired.Count -eq 1)
    Assert 'the unpaired model names its container' ($measured.Unpaired[0] -ceq 'map\m2')
    Assert 'a bundle with no shipped model bytes still reconciles' ($measured.Consistent -and $measured.ShippedVerified -eq 0)
    $lines = @(Format-ModelInventory $measured)
    Assert 'the report prints models against textures' (@($lines | Where-Object { $_ -match 'Models: 2; textures: 1' }).Count -eq 1)
    Assert 'the report names the unpaired container' ((@($lines | Where-Object { $_ -match 'unpaired-model: map\\m2' })).Count -eq 1)
    $shipped = New-Case 'shipped'
    [IO.Directory]::CreateDirectory((Join-Path $shipped 'UNPACKED\map\m1')) | Out-Null
    $modelBytes = New-NitroFile (Join-Path $shipped 'UNPACKED\map\m1\hero.nsbmd') 'BMD0' 60
    $textureBytes = New-NitroFile (Join-Path $shipped 'UNPACKED\map\m1\hero.nsbtx') 'BTX0' 44
    $shipRows = New-Object 'System.Collections.Generic.List[object]'
    $shipListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $shipRows $shipListing 'a000201' 'map\m1\hero.nsbmd' 'BMD0' $modelBytes.Length
    Add-Pair $shipRows $shipListing 'a000202' 'map\m1\hero.nsbtx' 'BTX0' $textureBytes.Length
    Write-Utf8 (Join-Path $shipped 'TEXTURE_EXPORT\files.csv') (($shipRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $shipped 'UNPACKED-listing.csv') (($shipListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $verified = Invoke-ModelInventory $shipped
    Assert 'shipped files are verified against their recorded signature' ($verified.ShippedVerified -eq 2 -and $verified.MagicMismatch.Count -eq 0 -and $verified.Consistent)
    $compressedCase = New-Case 'compressed'
    [IO.Directory]::CreateDirectory((Join-Path $compressedCase 'UNPACKED\map\m1')) | Out-Null
    $packed = New-NitroFile (Join-Path $compressedCase 'UNPACKED\map\m1\hero.nsbmd') 'BMD0' 60 -Compressed
    $compressedRows = New-Object 'System.Collections.Generic.List[object]'
    $compressedListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $compressedRows $compressedListing 'a000301' 'map\m1\hero.nsbmd' 'BMD0' $packed.Length
    Write-Utf8 (Join-Path $compressedCase 'TEXTURE_EXPORT\files.csv') (($compressedRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $compressedCase 'UNPACKED-listing.csv') (($compressedListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $decoded = Invoke-ModelInventory $compressedCase
    Assert 'an LZ10 file is decoded before its magic is read' ($decoded.Compressed.Count -eq 1 -and $decoded.Compressed[0] -ceq 'hero.nsbmd' -and $decoded.Consistent)
    $wrong = New-Case 'wrong-magic'
    [IO.Directory]::CreateDirectory((Join-Path $wrong 'UNPACKED\map\m1')) | Out-Null
    $mislabelled = New-NitroFile (Join-Path $wrong 'UNPACKED\map\m1\hero.nsbmd') 'BTX0' 60
    $wrongRows = New-Object 'System.Collections.Generic.List[object]'
    $wrongListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $wrongRows $wrongListing 'a000401' 'map\m1\hero.nsbmd' 'BMD0' $mislabelled.Length
    Write-Utf8 (Join-Path $wrong 'TEXTURE_EXPORT\files.csv') (($wrongRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $wrong 'UNPACKED-listing.csv') (($wrongListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $mismatched = Invoke-ModelInventory $wrong
    Assert 'a file whose magic differs from the record is refused' (-not $mismatched.Consistent -and $mismatched.MagicMismatch.Count -eq 1)
    Assert 'the magic refusal prints both signatures' ((@(Format-ModelInventory $mismatched | Where-Object { $_ -match 'recorded BMD0, file BTX0' })).Count -eq 1)
    $short = New-Case 'short'
    [IO.Directory]::CreateDirectory((Join-Path $short 'UNPACKED\map\m1')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $short 'UNPACKED\map\m1\hero.nsbmd'), [byte[]]@(0x42, 0x4D))
    $shortRows = New-Object 'System.Collections.Generic.List[object]'
    $shortListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $shortRows $shortListing 'a000501' 'map\m1\hero.nsbmd' 'BMD0' 2
    Write-Utf8 (Join-Path $short 'TEXTURE_EXPORT\files.csv') (($shortRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $short 'UNPACKED-listing.csv') (($shortListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $truncated = Invoke-ModelInventory $short
    Assert 'a file too short to carry a signature is refused' (-not $truncated.Consistent -and $truncated.MagicMismatch.Count -eq 1)
    $lengthCase = New-Case 'length'
    $lengthRows = New-Object 'System.Collections.Generic.List[object]'
    $lengthListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $lengthRows $lengthListing 'a000601' 'map\m1\hero.nsbmd' 'BMD0' 64
    $lengthListing[0].Length = 65
    Write-Utf8 (Join-Path $lengthCase 'TEXTURE_EXPORT\files.csv') (($lengthRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $lengthCase 'UNPACKED-listing.csv') (($lengthListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $declared = Invoke-ModelInventory $lengthCase
    Assert 'a declared length that disagrees with the record is refused' (-not $declared.Consistent -and $declared.LengthMismatch.Count -eq 1)
    Assert 'the length refusal prints both numbers' ((@(Format-ModelInventory $declared | Where-Object { $_ -match 'declared 65, recorded 64' })).Count -eq 1)
    $unlistedCase = New-Case 'unlisted'
    $unlistedRows = New-Object 'System.Collections.Generic.List[object]'
    $unlistedListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $unlistedRows $unlistedListing 'a000701' 'map\m1\hero.nsbmd' 'BMD0' 64
    $unlistedRows.Add([pscustomobject]@{ Id = 'a000702'; Parent = 'a000001'; Source = 'map\gone.nsbtx'; Path = 'map\gone.nsbtx'; Bytes = 48; SHA256 = ('B' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = ''; Signature = 'BTX0' })
    Write-Utf8 (Join-Path $unlistedCase 'TEXTURE_EXPORT\files.csv') (($unlistedRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $unlistedCase 'UNPACKED-listing.csv') (($unlistedListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $absent = Invoke-ModelInventory $unlistedCase
    Assert 'a signature row the listing never declares is refused' (-not $absent.Consistent -and $absent.Unlisted.Count -eq 1 -and $absent.Unlisted[0] -ceq 'gone.nsbtx')
    $coverageCase = New-Case 'coverage'
    $coverageRows = New-Object 'System.Collections.Generic.List[object]'
    $coverageListing = New-Object 'System.Collections.Generic.List[object]'
    Add-Pair $coverageRows $coverageListing 'a000801' 'map\m1\hero.nsbtx' 'BTX0' 48
    $coverageListing.Add([pscustomobject]@{ FullName = 'map\m1\hero.nsbmd'; Length = 64; SHA256 = ('C' * 64) })
    Write-Utf8 (Join-Path $coverageCase 'TEXTURE_EXPORT\files.csv') (($coverageRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $coverageCase 'UNPACKED-listing.csv') (($coverageListing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $unrecorded = Invoke-ModelInventory $coverageCase
    Assert 'a model the pass never recorded is reported as a coverage number' ($unrecorded.NotRecorded.Count -eq 1 -and $unrecorded.NotRecorded[0] -ceq 'hero.nsbmd' -and $unrecorded.Consistent)
    $missing = Join-Path $workRoot 'missing'
    [IO.Directory]::CreateDirectory((Join-Path $missing 'TEXTURE_EXPORT')) | Out-Null
    Write-Utf8 (Join-Path $missing 'TEXTURE_EXPORT\files.csv') ((@([pscustomobject]@{ Id = 'a000901'; Parent = ''; Source = ''; Path = ''; Signature = 'BMD0'; Bytes = 0; SHA256 = ''; Status = 'nitro-input'; CanonicalId = ''; Detail = '' }) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $threw = $false
    try { Invoke-ModelInventory $missing | Out-Null } catch { $threw = $true }
    Assert 'a bundle without the listing is refused' $threw
    Write-Host ('{0} model inventory assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
