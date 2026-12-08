<#
.SYNOPSIS
Reconciles the extracted file set against the texture pass's own record.
.DESCRIPTION
P1-01 asks whether every file the build extracted is accounted for. This suite
answers it from three artifacts a bundle already carries: UNPACKED-listing.csv
(what is on disk), TEXTURE_EXPORT/files.csv (what the pass inspected, with bytes
and SHA256) and checkpoint/summary.json (the pass's own counts).

For every inspected root file it reports one of: matched (present, same length and
hash), not-in-listing (inspected but absent from the listing), length-mismatch or
hash-mismatch. Listing entries the pass never inspected are reported separately as
not-inspected - that is a coverage number, not a corruption, and the two are never
mixed. Rows under the pass's own assets directory are members it extracted, not
root files, and are counted as members.

Without -BundlePath it runs the same code on synthetic bundles (gated). With
-BundlePath it reconciles a real bundle and writes a receipt; that use is
real-checkpoint and refuses on any mismatch.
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
function Require-File([string]$path, [string]$what) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$what is missing: $path" }
    return $path
}
function Read-Listing([string]$path) {
    $rows = @(Import-Csv -LiteralPath (Require-File $path 'UNPACKED-listing.csv'))
    if ($rows.Count -gt 0) {
        foreach ($column in @('FullName', 'Length', 'SHA256')) {
            if (-not $rows[0].PSObject.Properties[$column]) { throw "UNPACKED-listing.csv is missing the $column column." }
        }
    }
    $map = New-Object 'System.Collections.Hashtable' ([StringComparer]::OrdinalIgnoreCase)
    $root = $null
    foreach ($row in $rows) {
        $full = [IO.Path]::GetFullPath([string]$row.FullName)
        $map[$full] = [pscustomobject]@{ Length = [long]$row.Length; SHA256 = ([string]$row.SHA256).ToUpperInvariant() }
        $marker = $full.IndexOf('\UNPACKED\', [StringComparison]::OrdinalIgnoreCase)
        if ($marker -gt 0) {
            $candidate = $full.Substring(0, $marker + 9)
            if ($null -eq $root) { $root = $candidate }
        }
    }
    return [pscustomobject]@{ Rows = $rows; Map = $map; Root = $root }
}
function Invoke-Reconciliation([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $listing = Read-Listing (Join-Path $bundle 'UNPACKED-listing.csv')
    $filesPath = Require-File (Join-Path $bundle 'TEXTURE_EXPORT\files.csv') 'TEXTURE_EXPORT/files.csv'
    $files = @(Import-Csv -LiteralPath $filesPath)
    if ($files.Count -gt 0) {
        foreach ($column in @('Path', 'Bytes', 'SHA256')) {
            if (-not $files[0].PSObject.Properties[$column]) { throw "files.csv is missing the $column column." }
        }
    }
    $summary = Get-Content -LiteralPath (Require-File (Join-Path $bundle 'checkpoint\summary.json') 'checkpoint/summary.json') -Raw | ConvertFrom-Json
    $matched = 0
    $notInspected = New-Object 'System.Collections.Generic.List[string]'
    $notInListing = New-Object 'System.Collections.Generic.List[string]'
    $lengthMismatch = New-Object 'System.Collections.Generic.List[string]'
    $hashMismatch = New-Object 'System.Collections.Generic.List[string]'
    $members = 0
    $inspectedRoot = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $files) {
        $path = [string]$row.Path
        if ([IO.Path]::IsPathRooted($path)) { $full = [IO.Path]::GetFullPath($path) } else { $full = [IO.Path]::GetFullPath((Join-Path $bundle $path)) }
        if ($null -ne $listing.Root -and -not $full.StartsWith($listing.Root, [StringComparison]::OrdinalIgnoreCase)) { $members++; continue }
        [void]$inspectedRoot.Add($full)
        if (-not $listing.Map.ContainsKey($full)) { $notInListing.Add($full); continue }
        $entry = $listing.Map[$full]
        if ($entry.Length -ne [long]$row.Bytes) { $lengthMismatch.Add($full); continue }
        if ($entry.SHA256 -cne ([string]$row.SHA256).ToUpperInvariant()) { $hashMismatch.Add($full); continue }
        $matched++
    }
    foreach ($key in $listing.Map.Keys) {
        if (-not $inspectedRoot.Contains($key)) { $notInspected.Add([string]$key) }
    }
    $rootTotal = $listing.Map.Count
    $inspectedDeclared = $null
    if ($summary.PSObject.Properties['InspectedFiles']) { $inspectedDeclared = [int]$summary.InspectedFiles }
    $rootDeclared = $null
    if ($summary.PSObject.Properties['RootFiles']) { $rootDeclared = [int]$summary.RootFiles }
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        ListingRows = $listing.Rows.Count
        RootFiles = $rootTotal
        InspectedRows = $files.Count
        InspectedRoot = $inspectedRoot.Count
        Members = $members
        Matched = $matched
        NotInListing = $notInListing
        LengthMismatch = $lengthMismatch
        HashMismatch = $hashMismatch
        NotInspected = $notInspected
        InspectedDeclared = $inspectedDeclared
        RootDeclared = $rootDeclared
        Consistent = ($notInListing.Count -eq 0 -and $lengthMismatch.Count -eq 0 -and $hashMismatch.Count -eq 0)
    }
}
function Format-Reconciliation($result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Listing rows: {0} ({1} root files)' -f $result.ListingRows, $result.RootFiles))
    $lines.Add(('Inspected rows: {0} ({1} root, {2} extracted members)' -f $result.InspectedRows, $result.InspectedRoot, $result.Members))
    $lines.Add(('Matched: {0} of {1} root files' -f $result.Matched, $result.RootFiles))
    $lines.Add(('Not inspected by the pass: {0}' -f $result.NotInspected.Count))
    $lines.Add(('Inspected but not in the listing: {0}' -f $result.NotInListing.Count))
    $lines.Add(('Length mismatches: {0}; hash mismatches: {1}' -f $result.LengthMismatch.Count, $result.HashMismatch.Count))
    if ($null -ne $result.InspectedDeclared) { $lines.Add(('summary.json InspectedFiles: {0} (rows: {1})' -f $result.InspectedDeclared, $result.InspectedRows)) }
    if ($null -ne $result.RootDeclared) { $lines.Add(('summary.json RootFiles: {0} (root rows: {1})' -f $result.RootDeclared, $result.RootFiles)) }
    foreach ($path in $result.NotInListing) { $lines.Add('  not-in-listing: ' + $path) }
    foreach ($path in $result.LengthMismatch) { $lines.Add('  length-mismatch: ' + $path) }
    foreach ($path in $result.HashMismatch) { $lines.Add('  hash-mismatch: ' + $path) }
    return $lines
}
function New-Fixture([string]$root, [int]$variant) {
    $unpacked = Join-Path $root 'UNPACKED'
    $rows = @()
    foreach ($name in @('a.bin', 'b.bin', 'sub\c.bin')) {
        $path = Join-Path $unpacked $name
        $content = 'content-' + $name
        Write-Utf8 $path $content
        $rows += [pscustomobject]@{ FullName = $path; Length = (Get-Item -LiteralPath $path).Length; SHA256 = (Get-FileHash -LiteralPath $path).Hash }
    }
    Write-Utf8 (Join-Path $root 'UNPACKED-listing.csv') (($rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $files = @()
    foreach ($name in @('a.bin', 'b.bin')) {
        $path = Join-Path $unpacked $name
        $hash = (Get-FileHash -LiteralPath $path).Hash
        $length = (Get-Item -LiteralPath $path).Length
        if ($variant -eq 1 -and $name -eq 'a.bin') { $length = $length + 5 }
        if ($variant -eq 2 -and $name -eq 'b.bin') { $hash = ('0' * 64) }
        $files += [pscustomobject]@{ Id = 'a000001'; Parent = ''; Source = $path; Path = $path; Signature = 'TEST'; Extension = '.bin'; Bytes = $length; SHA256 = $hash; Status = 'nitro-input'; CanonicalId = ''; Detail = '' }
    }
    if ($variant -eq 3) {
        # Inspected on disk but absent from the listing: the pass saw a file the
        # listing does not account for.
        $extra = Join-Path $unpacked 'd.bin'
        Write-Utf8 $extra 'content-d.bin'
        $files += [pscustomobject]@{ Id = 'a000004'; Parent = ''; Source = $extra; Path = $extra; Signature = 'TEST'; Extension = '.bin'; Bytes = (Get-Item -LiteralPath $extra).Length; SHA256 = (Get-FileHash -LiteralPath $extra).Hash; Status = 'nitro-input'; CanonicalId = ''; Detail = '' }
    }
    $files += [pscustomobject]@{ Id = 'a000003'; Parent = 'a000001'; Source = (Join-Path $root 'TEXTURE_EXPORT\assets\a000001\export\member.bin'); Path = (Join-Path $root 'TEXTURE_EXPORT\assets\a000001\export\member.bin'); Signature = 'BTX0'; Extension = '.bin'; Bytes = 4; SHA256 = ('1' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = '' }
    Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\files.csv') (($files | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $inspected = $files.Count
    if ($variant -eq 3) { $inspected = $files.Count }
    $summary = [ordered]@{ InspectedFiles = $inspected; RootFiles = 2; PNGs = 0; Complete = $false }
    Write-Utf8 (Join-Path $root 'checkpoint\summary.json') ($summary | ConvertTo-Json)
    return $root
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-reconcile-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-Reconciliation ([IO.Path]::GetFullPath($BundlePath))
        foreach ($line in (Format-Reconciliation $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Inventory reconciliation refused: ' + $result.NotInListing.Count + ' not in listing, ' + $result.LengthMismatch.Count + ' length mismatches, ' + $result.HashMismatch.Count + ' hash mismatches.') }
        Assert 'the real bundle reconciles' $result.Consistent
        Assert 'every root file was matched' ($result.Matched -eq $result.RootFiles) $($result.Matched.ToString() + ' of ' + $result.RootFiles.ToString())
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-rom-inventory-reconciliation'; Bundle = $result.Bundle
                ListingRows = $result.ListingRows; RootFiles = $result.RootFiles; InspectedRows = $result.InspectedRows
                Matched = $result.Matched; NotInspected = $result.NotInspected.Count; Members = $result.Members
                NotInListing = $result.NotInListing.Count; LengthMismatch = $result.LengthMismatch.Count; HashMismatch = $result.HashMismatch.Count
                InspectedDeclared = $result.InspectedDeclared; RootDeclared = $result.RootDeclared
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 4)
        }
        Write-Host ('{0} reconciliation assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    $good = Invoke-Reconciliation (New-Fixture (Join-Path $workRoot 'good') 0)
    Assert 'a consistent fixture reconciles' $good.Consistent
    Assert 'both inspected root files match' ($good.Matched -eq 2 -and $good.RootFiles -eq 3 -and $good.InspectedRoot -eq 2)
    Assert 'the un-inspected root file is reported, not hidden' ($good.NotInspected.Count -eq 1 -and $good.NotInspected[0] -like '*c.bin')
    Assert 'extracted members are counted separately from root files' ($good.Members -eq 1 -and $good.InspectedRows -eq 3)
    Assert 'the declared inspected count is read' ($good.InspectedDeclared -eq 3)
    $lines = @(Format-Reconciliation $good)
    Assert 'the report prints matched out of total' (@($lines | Where-Object { $_ -match 'Matched: 2 of 3 root files' }).Count -eq 1)
    Assert 'the report prints the not-inspected count' (@($lines | Where-Object { $_ -match 'Not inspected by the pass: 1' }).Count -eq 1)
    $lengthCase = Invoke-Reconciliation (New-Fixture (Join-Path $workRoot 'length') 1)
    Assert 'a length difference is refused with its reason' (-not $lengthCase.Consistent -and $lengthCase.LengthMismatch.Count -eq 1 -and (@(Format-Reconciliation $lengthCase) -match 'length-mismatch' | Measure-Object).Count -gt 0)
    $hashCase = Invoke-Reconciliation (New-Fixture (Join-Path $workRoot 'hash') 2)
    Assert 'a hash difference is refused with its reason' (-not $hashCase.Consistent -and $hashCase.HashMismatch.Count -eq 1 -and (@(Format-Reconciliation $hashCase) -match 'hash-mismatch' | Measure-Object).Count -gt 0)
    $missingCase = Invoke-Reconciliation (New-Fixture (Join-Path $workRoot 'missing') 3)
    Assert 'an inspected file absent from the listing is refused' (-not $missingCase.Consistent -and $missingCase.NotInListing.Count -eq 1)
    Assert 'the absent file is named in the report' (@(Format-Reconciliation $missingCase) -match 'not-in-listing' | Measure-Object).Count -gt 0
    $noListing = Join-Path $workRoot 'no-listing'
    New-Fixture $noListing 0 | Out-Null
    Remove-Item -LiteralPath (Join-Path $noListing 'UNPACKED-listing.csv') -Force
    $threw = $false
    try { Invoke-Reconciliation $noListing | Out-Null } catch { $threw = $true }
    Assert 'a bundle without the listing is refused' $threw
    $noSummary = Join-Path $workRoot 'no-summary'
    New-Fixture $noSummary 0 | Out-Null
    Remove-Item -LiteralPath (Join-Path $noSummary 'checkpoint\summary.json') -Force
    $threw = $false
    try { Invoke-Reconciliation $noSummary | Out-Null } catch { $threw = $true }
    Assert 'a bundle without the checkpoint summary is refused' $threw
    Write-Host ('{0} inventory reconciliation assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
