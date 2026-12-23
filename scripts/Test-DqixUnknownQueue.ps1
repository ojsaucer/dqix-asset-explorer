<#
.SYNOPSIS
Joins the unresolved reasons and the extension table into one ordered queue.
.DESCRIPTION
P2-09 is the queue of what the build could not classify, and it is built from two
inputs that measure different things: the archive-member reconciliation's
unresolved rows, counted by the pass's own reason and carrying no byte figure, and
the extension breakdown, which measures files and bytes but says nothing about
classification.

The join therefore never invents a number. An unresolved-reason entry carries its
count and records that its bytes are unmeasured; an extension entry carries its
files and bytes and is ordered by them. Entries with measured bytes sort first,
largest first; unmeasured entries follow, ordered by key, so the queue cannot be
read as if every row were ranked on the same scale.

Refusals, each an invariant:

  * a receipt of the wrong kind or schema, because a queue built from a different
    artifact is not this queue;
  * an incoming queue entry whose kind and key appear in neither input;
  * a key present twice, which would double-count work;
  * counts that do not add up to the totals each input declared.

Without parameters it runs on synthetic receipts (gated). With -BreakdownPath and
-MemberReceiptPath it builds the queue from real receipts and writes it; -QueuePath
validates an existing queue against the same inputs.
#>
[CmdletBinding()]
param([string]$BreakdownPath, [string]$MemberReceiptPath, [string]$QueuePath, [string]$ReceiptPath)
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
function Read-Receipt([string]$path, [string]$expectedKind, [string]$label) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$label is missing: $path" }
    $receipt = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    $kind = ''
    if ($receipt.PSObject.Properties['Kind']) { $kind = [string]$receipt.Kind }
    if ($kind -cne $expectedKind) { throw "$label is a '$kind' receipt, expected '$expectedKind'." }
    if (-not $receipt.PSObject.Properties['SchemaVersion'] -or [int]$receipt.SchemaVersion -ne 1) { throw "$label is not schema version 1." }
    return $receipt
}
# The queue is a join, so each entry records which input measured it and whether
# that input measured bytes at all. -1 means unmeasured, never zero.
function New-UnknownQueue($breakdown, $members) {
    $entries = New-Object 'System.Collections.Generic.List[object]'
    foreach ($row in @($breakdown.Table)) {
        $entries.Add([pscustomobject]@{
            Kind = 'extension'; Key = [string]$row.Extension; Count = [int]$row.Files; Bytes = [long]$row.Bytes
            Source = 'extension-breakdown'; BytesMeasured = $true
        }) | Out-Null
    }
    foreach ($property in $members.UnresolvedReasons.PSObject.Properties) {
        $entries.Add([pscustomobject]@{
            Kind = 'unresolved-reason'; Key = [string]$property.Name; Count = [int]$property.Value; Bytes = [long]-1
            Source = 'archive-member-reconciliation'; BytesMeasured = $false
        }) | Out-Null
    }
    $measured = @($entries | Where-Object { $_.BytesMeasured } | Sort-Object -Property @{ Expression = 'Bytes'; Descending = $true }, @{ Expression = 'Key'; Descending = $false })
    $unmeasured = @($entries | Where-Object { -not $_.BytesMeasured } | Sort-Object -Property Key)
    return @($measured + $unmeasured)
}
function Test-UnknownQueue($queue, $breakdown, $members) {
    $known = New-Object 'System.Collections.Hashtable' ([StringComparer]::Ordinal)
    foreach ($entry in (New-UnknownQueue $breakdown $members)) { $known[[string]$entry.Kind + '|' + [string]$entry.Key] = $entry }
    $foreign = New-Object 'System.Collections.Generic.List[string]'
    $duplicated = New-Object 'System.Collections.Generic.List[string]'
    $seen = New-Object 'System.Collections.Hashtable' ([StringComparer]::Ordinal)
    $extensionCount = 0
    $reasonCount = 0
    foreach ($entry in @($queue)) {
        $key = [string]$entry.Kind + '|' + [string]$entry.Key
        if (-not $known.ContainsKey($key)) { $foreign.Add($key) | Out-Null }
        if ($seen.ContainsKey($key)) { $duplicated.Add($key) | Out-Null } else { $seen[$key] = $true }
        if ([string]$entry.Kind -ceq 'extension') { $extensionCount += [int]$entry.Count }
        if ([string]$entry.Kind -ceq 'unresolved-reason') { $reasonCount += [int]$entry.Count }
    }
    $countMismatch = New-Object 'System.Collections.Generic.List[string]'
    if ($extensionCount -ne [int]$breakdown.Files) { $countMismatch.Add(('extensions total {0} files, the breakdown declares {1}' -f $extensionCount, $breakdown.Files)) | Out-Null }
    if ($reasonCount -ne [int]$members.Unresolved) { $countMismatch.Add(('reasons total {0} rows, the member receipt declares {1}' -f $reasonCount, $members.Unresolved)) | Out-Null }
    return [pscustomobject]@{
        Entries = @($queue).Count
        Foreign = $foreign
        Duplicated = $duplicated
        CountMismatch = $countMismatch
        Consistent = ($foreign.Count -eq 0 -and $duplicated.Count -eq 0 -and $countMismatch.Count -eq 0)
    }
}
function Format-UnknownQueue($queue, $result) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $measured = @($queue | Where-Object { $_.BytesMeasured })
    $unmeasured = @($queue | Where-Object { -not $_.BytesMeasured })
    $lines.Add(('Queue entries: {0} (measured bytes: {1}, unmeasured: {2})' -f @($queue).Count, $measured.Count, $unmeasured.Count))
    foreach ($entry in $measured) { $lines.Add(('  {0} {1}: {2} files, {3} bytes' -f $entry.Kind, $entry.Key, $entry.Count, $entry.Bytes)) }
    foreach ($entry in $unmeasured) { $lines.Add(('  {0} {1}: {2} rows, bytes unmeasured' -f $entry.Kind, $entry.Key, $entry.Count)) }
    if ($null -ne $result) {
        foreach ($entry in $result.Foreign) { $lines.Add('  foreign-entry: ' + $entry) }
        foreach ($entry in $result.Duplicated) { $lines.Add('  double-counted-entry: ' + $entry) }
        foreach ($entry in $result.CountMismatch) { $lines.Add('  count-mismatch: ' + $entry) }
    }
    return $lines
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-queue-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BreakdownPath -or $MemberReceiptPath) {
        if (-not $BreakdownPath -or -not $MemberReceiptPath) { throw 'Both -BreakdownPath and -MemberReceiptPath are required to build a queue.' }
        $breakdown = Read-Receipt $BreakdownPath 'dqix-extension-breakdown' 'breakdown receipt'
        $members = Read-Receipt $MemberReceiptPath 'dqix-archive-member-reconciliation' 'member receipt'
        $queue = @(New-UnknownQueue $breakdown $members)
        $result = Test-UnknownQueue $queue $breakdown $members
        foreach ($line in (Format-UnknownQueue $queue $result)) { Write-Host $line }
        if (-not $result.Consistent) { throw ('Unknown queue refused: ' + $result.Foreign.Count + ' foreign entries, ' + $result.Duplicated.Count + ' double-counted, ' + $result.CountMismatch.Count + ' count mismatches.') }
        if ($QueuePath) {
            $incoming = @((Get-Content -LiteralPath $QueuePath -Raw | ConvertFrom-Json).Entries)
            $incomingResult = Test-UnknownQueue $incoming $breakdown $members
            foreach ($line in (Format-UnknownQueue $incoming $incomingResult)) { Write-Host ('  existing: ' + $line) }
            if (-not $incomingResult.Consistent) { throw ('An existing queue was refused: ' + $incomingResult.Foreign.Count + ' foreign entries, ' + $incomingResult.Duplicated.Count + ' double-counted, ' + $incomingResult.CountMismatch.Count + ' count mismatches.') }
            Assert 'the existing queue matches these inputs' $incomingResult.Consistent
        }
        Assert 'the queue adds up to its inputs' $result.Consistent
        if ($ReceiptPath) {
            $receipt = [pscustomobject]@{
                SchemaVersion = 1; Kind = 'dqix-unknown-queue'
                Breakdown = [IO.Path]::GetFullPath($BreakdownPath); MemberReceipt = [IO.Path]::GetFullPath($MemberReceiptPath)
                Entries = @($queue | ForEach-Object { [pscustomobject]@{ Kind = $_.Kind; Key = $_.Key; Count = $_.Count; Bytes = $_.Bytes; Source = $_.Source; BytesMeasured = $_.BytesMeasured } })
                Measured = @($queue | Where-Object { $_.BytesMeasured }).Count
                Unmeasured = @($queue | Where-Object { -not $_.BytesMeasured }).Count
            }
            Write-Utf8 $ReceiptPath ($receipt | ConvertTo-Json -Depth 6)
        }
        Write-Host ('{0} unknown queue assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    $breakdownValue = [pscustomobject]@{
        SchemaVersion = 1; Kind = 'dqix-extension-breakdown'; Files = 5; Bytes = 1000
        Table = @(
            [pscustomobject]@{ Extension = '.obg'; Files = 2; Bytes = 700; Inspected = 2; LargestName = 'bg\m0001.obg'; LargestBytes = 400 },
            [pscustomobject]@{ Extension = '.sdat'; Files = 1; Bytes = 200; Inspected = 0; LargestName = 'sound\s.sdat'; LargestBytes = 200 },
            [pscustomobject]@{ Extension = '(none)'; Files = 2; Bytes = 100; Inspected = 1; LargestName = 'README'; LargestBytes = 60 }
        )
    }
    $membersValue = [pscustomobject]@{
        SchemaVersion = 1; Kind = 'dqix-archive-member-reconciliation'; Rows = 9; Containers = 1; Duplicates = 1
        Unresolved = 3; UnresolvedReasons = [pscustomobject]@{ 'unsupported container signature' = 2; 'decoder error' = 1 }
        MemberRows = 2; MemberFilesOnDisk = 2; MemberCountMismatch = 0; OrphanMembers = 0
    }
    $queue = @(New-UnknownQueue $breakdownValue $membersValue)
    $result = Test-UnknownQueue $queue $breakdownValue $membersValue
    Assert 'the join produces one entry per extension and per reason' ($queue.Count -eq 5)
    Assert 'the queue adds up to its inputs' $result.Consistent
    Assert 'measured entries sort by bytes, largest first' ($queue[0].Key -ceq '.obg' -and $queue[1].Key -ceq '.sdat' -and $queue[2].Key -ceq '(none)')
    Assert 'unmeasured entries come after measured ones' ($queue[3].Kind -ceq 'unresolved-reason' -and -not $queue[3].BytesMeasured)
    Assert 'unmeasured entries are ordered by key' ($queue[3].Key -ceq 'decoder error' -and $queue[4].Key -ceq 'unsupported container signature')
    Assert 'an unmeasured entry records its bytes as unmeasured, not zero' ($queue[3].Bytes -eq -1)
    Assert 'an unresolved count is carried, not re-derived' ($queue[4].Count -eq 2)
    Assert 'a reason entry names its source' ($queue[3].Source -ceq 'archive-member-reconciliation')
    $lines = @(Format-UnknownQueue $queue $result)
    Assert 'the report prints the entry count split by measurement' (@($lines | Where-Object { $_ -match 'Queue entries: 5 \(measured bytes: 3, unmeasured: 2\)' }).Count -eq 1)
    Assert 'the report prints a measured entry with files and bytes' (@($lines | Where-Object { $_ -match 'extension \.obg: 2 files, 700 bytes' }).Count -eq 1)
    Assert 'the report says bytes are unmeasured rather than printing a figure' (@($lines | Where-Object { $_ -match 'unresolved-reason decoder error: 1 rows, bytes unmeasured' }).Count -eq 1)
    $again = @(New-UnknownQueue $breakdownValue $membersValue)
    Assert 'building the queue twice gives the same order' ((($again | ForEach-Object { $_.Kind + $_.Key }) -join '|') -ceq (($queue | ForEach-Object { $_.Kind + $_.Key }) -join '|'))
    $union = @($queue + @($queue | Select-Object -First 1))
    $unionResult = Test-UnknownQueue $union $breakdownValue $membersValue
    Assert 'a union with a repeated entry is refused as double counting' (-not $unionResult.Consistent -and $unionResult.Duplicated.Count -eq 1)
    Assert 'the double-count refusal names the entry' (@(Format-UnknownQueue $union $unionResult | Where-Object { $_ -match 'double-counted-entry: extension\|\.obg' }).Count -eq 1)
    $foreign = @($queue) + [pscustomobject]@{ Kind = 'extension'; Key = '.xyz'; Count = 1; Bytes = 5; Source = 'extension-breakdown'; BytesMeasured = $true }
    $foreignResult = Test-UnknownQueue $foreign $breakdownValue $membersValue
    Assert 'an entry neither input reported is refused' (-not $foreignResult.Consistent -and $foreignResult.Foreign.Count -eq 1)
    Assert 'the foreign refusal names the entry' (@(Format-UnknownQueue $foreign $foreignResult | Where-Object { $_ -match 'foreign-entry: extension\|\.xyz' }).Count -eq 1)
    $dropped = @($queue | Select-Object -First 4)
    $droppedResult = Test-UnknownQueue $dropped $breakdownValue $membersValue
    Assert 'a queue that drops an entry is refused on its totals' (-not $droppedResult.Consistent -and $droppedResult.CountMismatch.Count -eq 1)
    # Dropping the last entry removes the reason counted twice, so the reasons
    # total one row against the declared three.
    Assert 'the total refusal prints both numbers' (@(Format-UnknownQueue $dropped $droppedResult | Where-Object { $_ -match 'reasons total 1 rows, the member receipt declares 3' }).Count -eq 1)
    $wrongKind = [pscustomobject]@{ SchemaVersion = 1; Kind = 'dqix-something-else'; Files = 1; Table = @() }
    $breakdownPath = Join-Path $workRoot 'breakdown.json'
    $memberPath = Join-Path $workRoot 'members.json'
    Write-Utf8 $breakdownPath ($wrongKind | ConvertTo-Json -Depth 4)
    Write-Utf8 $memberPath ($membersValue | ConvertTo-Json -Depth 4)
    $threw = $false
    try { Read-Receipt $breakdownPath 'dqix-extension-breakdown' 'breakdown receipt' | Out-Null } catch { $threw = $true }
    Assert 'a receipt of the wrong kind is refused' $threw
    Write-Utf8 $breakdownPath ($breakdownValue | ConvertTo-Json -Depth 4)
    $loadedBreakdown = Read-Receipt $breakdownPath 'dqix-extension-breakdown' 'breakdown receipt'
    $loadedMembers = Read-Receipt $memberPath 'dqix-archive-member-reconciliation' 'member receipt'
    $roundTrip = @(New-UnknownQueue $loadedBreakdown $loadedMembers)
    Assert 'a queue built from receipts on disk matches one built from memory' ($roundTrip.Count -eq $queue.Count -and $roundTrip[0].Key -ceq $queue[0].Key -and $roundTrip[4].Key -ceq $queue[4].Key)
    Write-Host ('{0} unknown queue assertions passed; synthetic receipts under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not ($BreakdownPath -or $MemberReceiptPath) -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
