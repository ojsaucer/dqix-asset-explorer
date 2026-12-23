<#
.SYNOPSIS
Reconciles each container's extracted members against the pass's own record.
.DESCRIPTION
P1-02 asks whether every member of every recognised container is accounted for.
This suite answers it from TEXTURE_EXPORT/files.csv and the extracted tree the
pass wrote, using the fields the pass already records: Parent (which container a
row came from), Status (archive-extracted, duplicate-archive, unresolved, ...)
and CanonicalId (which extracted container a duplicate points at).

Reported for a bundle:

  * per extracted container, the recorded member rows against the files actually
    present under assets\<id>\files and assets\<id>\export;
  * duplicates: every duplicate-archive row must point at an extracted container
    with the same SHA256, and that canonical must not itself be a duplicate, so
    the chain is never deeper than one hop;
  * members whose Parent names no known container;
  * unresolved and failed rows, counted and listed with the pass's own reason.

Without -BundlePath it runs the same code on synthetic containers (gated). With
-BundlePath it reconciles a real bundle, refuses on any inconsistency and writes a
receipt; that use is real-checkpoint.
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
function Invoke-MemberReconciliation([string]$bundle) {
    if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { throw "Bundle directory does not exist: $bundle" }
    $filesPath = Join-Path $bundle 'TEXTURE_EXPORT\files.csv'
    if (-not (Test-Path -LiteralPath $filesPath -PathType Leaf)) { throw "TEXTURE_EXPORT/files.csv is missing: $filesPath" }
    $rows = @(Import-Csv -LiteralPath $filesPath)
    if ($rows.Count -gt 0) {
        foreach ($column in @('Id', 'Parent', 'Path', 'Bytes', 'SHA256', 'Status', 'CanonicalId', 'Detail')) {
            if (-not $rows[0].PSObject.Properties[$column]) { throw "files.csv is missing the $column column." }
        }
    }
    $byId = New-Object 'System.Collections.Hashtable' ([StringComparer]::Ordinal)
    foreach ($row in $rows) { $byId[[string]$row.Id] = $row }
    $extracted = @($rows | Where-Object { [string]$_.Status -eq 'archive-extracted' })
    $duplicates = @($rows | Where-Object { [string]$_.Status -eq 'duplicate-archive' })
    $unresolved = @($rows | Where-Object { [string]$_.Status -in @('unresolved', 'failed') })
    $memberRows = New-Object 'System.Collections.Hashtable' ([StringComparer]::Ordinal)
    $orphanMembers = New-Object 'System.Collections.Generic.List[string]'
    foreach ($row in $rows) {
        $parent = [string]$row.Parent
        if ($parent.Length -eq 0) { continue }
        if (-not $byId.ContainsKey($parent)) { $orphanMembers.Add([string]$row.Id) | Out-Null; continue }
        if (-not $memberRows.ContainsKey($parent)) { $memberRows[$parent] = New-Object 'System.Collections.Generic.List[string]' }
        $memberRows[$parent].Add([string]$row.Id)
    }
    $memberCountMismatch = New-Object 'System.Collections.Generic.List[string]'
    $memberTotal = 0
    $diskTotal = 0
    foreach ($container in $extracted) {
        $id = [string]$container.Id
        $recorded = 0
        if ($memberRows.ContainsKey($id)) { $recorded = $memberRows[$id].Count }
        $memberTotal += $recorded
        $onDisk = 0
        foreach ($name in @('files', 'export')) {
            $directory = Join-Path $bundle ("TEXTURE_EXPORT\assets\$id\$name")
            if (Test-Path -LiteralPath $directory -PathType Container) {
                $onDisk += @(Get-ChildItem -LiteralPath $directory -Recurse -File).Count
            }
        }
        $diskTotal += $onDisk
        if ($recorded -ne $onDisk) { $memberCountMismatch.Add(('{0}: recorded {1}, on disk {2}' -f $id, $recorded, $onDisk)) }
    }
    $danglingCanonical = New-Object 'System.Collections.Generic.List[string]'
    $canonicalNotExtracted = New-Object 'System.Collections.Generic.List[string]'
    $canonicalHashMismatch = New-Object 'System.Collections.Generic.List[string]'
    $canonicalIsDuplicate = New-Object 'System.Collections.Generic.List[string]'
    foreach ($row in $duplicates) {
        $canonical = [string]$row.CanonicalId
        if ($canonical.Length -eq 0 -or -not $byId.ContainsKey($canonical)) { $danglingCanonical.Add([string]$row.Id); continue }
        $target = $byId[$canonical]
        if ([string]$target.Status -eq 'duplicate-archive') { $canonicalIsDuplicate.Add([string]$row.Id); continue }
        if ([string]$target.Status -ne 'archive-extracted') { $canonicalNotExtracted.Add([string]$row.Id); continue }
        if (([string]$target.SHA256).ToUpperInvariant() -cne ([string]$row.SHA256).ToUpperInvariant()) { $canonicalHashMismatch.Add([string]$row.Id); continue }
    }
    $reasons = [ordered]@{}
    foreach ($row in $unresolved) {
        $reason = [string]$row.Detail
        if ($reason.Length -eq 0) { $reason = '(no detail)' }
        if ($reasons.Contains($reason)) { $reasons[$reason] = $reasons[$reason] + 1 } else { $reasons[$reason] = 1 }
    }
    $consistent = ($memberCountMismatch.Count -eq 0 -and $danglingCanonical.Count -eq 0 -and $canonicalNotExtracted.Count -eq 0 -and
        $canonicalHashMismatch.Count -eq 0 -and $canonicalIsDuplicate.Count -eq 0 -and $orphanMembers.Count -eq 0)
    return [pscustomobject]@{
        Bundle = [IO.Path]::GetFullPath($bundle)
        Rows = $rows.Count
        Containers = $extracted.Count
        Duplicates = $duplicates.Count
        Unresolved = $unresolved.Count
        UnresolvedReasons = $reasons
        MemberRows = $memberTotal
        MemberFilesOnDisk = $diskTotal
        OrphanMembers = $orphanMembers
        MemberCountMismatch = $memberCountMismatch
        DanglingCanonical = $danglingCanonical
        CanonicalNotExtracted = $canonicalNotExtracted
        CanonicalHashMismatch = $canonicalHashMismatch
        CanonicalIsDuplicate = $canonicalIsDuplicate
        Consistent = $consistent
    }
}
function Format-MemberReconciliation($result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add(('Rows: {0}; containers extracted: {1}; duplicates: {2}; unresolved: {3}' -f $result.Rows, $result.Containers, $result.Duplicates, $result.Unresolved))
    $lines.Add(('Members: {0} recorded, {1} on disk' -f $result.MemberRows, $result.MemberFilesOnDisk))
    $lines.Add(('Member count mismatches: {0}; orphan members: {1}' -f $result.MemberCountMismatch.Count, $result.OrphanMembers.Count))
    $lines.Add(('Duplicate chain: dangling {0}, not extracted {1}, hash mismatch {2}, canonical is a duplicate {3}' -f $result.DanglingCanonical.Count, $result.CanonicalNotExtracted.Count, $result.CanonicalHashMismatch.Count, $result.CanonicalIsDuplicate.Count))
    foreach ($reason in $result.UnresolvedReasons.Keys) { $lines.Add(('  unresolved ({0}): {1}' -f $result.UnresolvedReasons[$reason], $reason)) }
    foreach ($entry in $result.MemberCountMismatch) { $lines.Add('  member-count-mismatch: ' + $entry) }
    foreach ($entry in $result.OrphanMembers) { $lines.Add('  orphan-member: ' + $entry) }
    foreach ($entry in $result.DanglingCanonical) { $lines.Add('  dangling-canonical: ' + $entry) }
    foreach ($entry in $result.CanonicalIsDuplicate) { $lines.Add('  canonical-is-duplicate: ' + $entry) }
    foreach ($entry in $result.CanonicalHashMismatch) { $lines.Add('  canonical-hash-mismatch: ' + $entry) }
    foreach ($entry in $result.CanonicalNotExtracted) { $lines.Add('  canonical-not-extracted: ' + $entry) }
    return $lines
}
function Add-Row([System.Collections.Generic.List[object]]$target, [string]$id, [string]$parent, [string]$path, [string]$status, [string]$hash, [string]$canonical, [string]$detail) {
    $length = 0
    if (Test-Path -LiteralPath $path -PathType Leaf) { $length = (Get-Item -LiteralPath $path).Length }
    $target.Add([pscustomobject]@{
        Id = $id; Parent = $parent; Source = $path; Path = $path; Signature = 'NARC'; Extension = '.bin'
        Bytes = $length; SHA256 = $hash; Status = $status; CanonicalId = $canonical; Detail = $detail
    })
}
function New-ContainerFixture([string]$root, [int]$variant) {
    $assets = Join-Path $root 'TEXTURE_EXPORT\assets'
    $memberFiles = 2
    if ($variant -eq 1) { $memberFiles = 3 }
    for ($index = 1; $index -le $memberFiles; $index++) { Write-Utf8 (Join-Path $assets ("a000001\files\m{0}.bin" -f $index)) ("member-$index") }
    $rows = New-Object 'System.Collections.Generic.List[object]'
    Add-Row $rows 'a000001' '' (Join-Path $root 'UNPACKED\c1.narc') 'archive-extracted' ('A' * 64) '' ''
    Add-Row $rows 'a000002' '' (Join-Path $root 'UNPACKED\c2.narc') 'duplicate-archive' ('A' * 64) 'a000001' ''
    $recorded = 2
    for ($index = 1; $index -le $recorded; $index++) {
        $path = Join-Path $assets ("a000001\files\m{0}.bin" -f $index)
        Add-Row $rows ('a0001' + ("{0:d2}" -f $index)) 'a000001' $path 'nitro-input' ('B' * 64) '' ''
    }
    if ($variant -eq 2) { $rows[1].CanonicalId = 'a999999' }
    if ($variant -eq 3) {
        # a000003 is a legitimate duplicate of a000001, but a000002 points at it
        # instead of at the extracted container: one hop too many.
        Add-Row $rows 'a000003' '' (Join-Path $root 'UNPACKED\c3.narc') 'duplicate-archive' ('A' * 64) 'a000001' ''
        $rows[1].CanonicalId = 'a000003'
    }
    if ($variant -eq 4) { Add-Row $rows 'a000004' 'a999998' (Join-Path $assets 'a000001\files\m1.bin') 'nitro-input' ('B' * 64) '' '' }
    if ($variant -eq 5) { $rows[1].SHA256 = ('C' * 64) }
    Add-Row $rows 'a000005' '' (Join-Path $root 'UNPACKED\d.narc') 'unresolved' '' '' 'unsupported container signature'
    Add-Row $rows 'a000006' '' (Join-Path $root 'UNPACKED\e.narc') 'unresolved' '' '' 'unsupported container signature'
    Add-Row $rows 'a000007' '' (Join-Path $root 'UNPACKED\f.bin') 'failed' '' '' 'decoder error'
    Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\files.csv') (($rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    return $root
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-members-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $result = Invoke-MemberReconciliation ([IO.Path]::GetFullPath($BundlePath))
        foreach ($line in (Format-MemberReconciliation $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Archive member reconciliation refused: ' + $result.MemberCountMismatch.Count + ' count mismatches, ' + $result.OrphanMembers.Count + ' orphans, ' + ($result.DanglingCanonical.Count + $result.CanonicalNotExtracted.Count + $result.CanonicalHashMismatch.Count + $result.CanonicalIsDuplicate.Count) + ' duplicate-chain problems.') }
        Assert 'the real bundle reconciles' $result.Consistent
        Assert 'recorded members equal members on disk' ($result.MemberRows -eq $result.MemberFilesOnDisk)
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-archive-member-reconciliation'; Bundle = $result.Bundle
                Rows = $result.Rows; Containers = $result.Containers; Duplicates = $result.Duplicates
                Unresolved = $result.Unresolved; UnresolvedReasons = $result.UnresolvedReasons
                MemberRows = $result.MemberRows; MemberFilesOnDisk = $result.MemberFilesOnDisk
                MemberCountMismatch = $result.MemberCountMismatch.Count; OrphanMembers = $result.OrphanMembers.Count
                DanglingCanonical = $result.DanglingCanonical.Count; CanonicalIsDuplicate = $result.CanonicalIsDuplicate.Count
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 4)
        }
        Write-Host ('{0} member reconciliation assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    $good = Invoke-MemberReconciliation (New-ContainerFixture (Join-Path $workRoot 'good') 0)
    Assert 'a consistent fixture reconciles' $good.Consistent
    Assert 'containers and duplicates are counted' ($good.Containers -eq 1 -and $good.Duplicates -eq 1)
    Assert 'recorded members equal members on disk' ($good.MemberRows -eq 2 -and $good.MemberFilesOnDisk -eq 2)
    Assert 'unresolved rows are counted with their reasons' ($good.Unresolved -eq 3 -and $good.UnresolvedReasons['unsupported container signature'] -eq 2 -and $good.UnresolvedReasons['decoder error'] -eq 1)
    Assert 'the report prints members recorded against on disk' (@(Format-MemberReconciliation $good) -match 'Members: 2 recorded, 2 on disk' | Measure-Object).Count -eq 1
    Assert 'the report prints each unresolved reason' (@(Format-MemberReconciliation $good) -match 'unresolved \(2\): unsupported container signature' | Measure-Object).Count -eq 1
    $countCase = Invoke-MemberReconciliation (New-ContainerFixture (Join-Path $workRoot 'count') 1)
    Assert 'a member on disk with no recorded row is refused' (-not $countCase.Consistent -and $countCase.MemberCountMismatch.Count -eq 1 -and $countCase.MemberFilesOnDisk -eq 3)
    $danglingCase = Invoke-MemberReconciliation (New-ContainerFixture (Join-Path $workRoot 'dangling') 2)
    Assert 'a duplicate pointing at no known row is refused' (-not $danglingCase.Consistent -and $danglingCase.DanglingCanonical.Count -eq 1)
    $chainCase = Invoke-MemberReconciliation (New-ContainerFixture (Join-Path $workRoot 'chain') 3)
    Assert 'a duplicate pointing at another duplicate is refused' (-not $chainCase.Consistent -and $chainCase.CanonicalIsDuplicate.Count -eq 1)
    $orphanCase = Invoke-MemberReconciliation (New-ContainerFixture (Join-Path $workRoot 'orphan') 4)
    Assert 'a member naming an unknown parent is refused' (-not $orphanCase.Consistent -and $orphanCase.OrphanMembers.Count -eq 1)
    $hashCase = Invoke-MemberReconciliation (New-ContainerFixture (Join-Path $workRoot 'hash') 5)
    Assert 'a duplicate whose hash differs from its canonical is refused' (-not $hashCase.Consistent -and $hashCase.CanonicalHashMismatch.Count -eq 1)
    $missing = Join-Path $workRoot 'missing'
    New-ContainerFixture $missing 0 | Out-Null
    Remove-Item -LiteralPath (Join-Path $missing 'TEXTURE_EXPORT\files.csv') -Force
    $threw = $false
    try { Invoke-MemberReconciliation $missing | Out-Null } catch { $threw = $true }
    Assert 'a bundle without files.csv is refused' $threw
    Write-Host ('{0} member reconciliation assertions passed; synthetic fixtures under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
