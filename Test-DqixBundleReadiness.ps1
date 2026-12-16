<#
.SYNOPSIS
Runs every bundle-facing check in the unlock map's order and stops at the first
refusal.
.DESCRIPTION
The owner hands over one bundle path; this is the one command that answers. It runs
the intake and then the reconciliation steps in the order docs/workbench/
bundle-unlock-map.md gives them, each in this process (the gate runs this suite in
a fresh -STA process), and stops at the first step that refuses. The refusal names
the step, prints that step's own reason lines, and exits non-zero - so a failure is
one clear verdict rather than eight runs to correlate.

The two steps that write receipts (archive-member reconciliation and the extension
breakdown) do so into a receipt directory, and the unknown queue is fed from those
files rather than from memory, which is the same order the owner will run them in.

Without -BundlePath it runs on a synthetic bundle (gated): one fixture accepted by
all nine steps, one that must refuse at the inventory step, and one that does not
exist at all, so the stopping behaviour and the reporting are measured rather than
asserted from inspection. With -BundlePath it runs the real sequence.
#>
[CmdletBinding()]
param([string]$BundlePath, [string]$ReceiptDirectory)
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
function Get-Sha256Hex([string]$path) { return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function Get-RelativePath([string]$root, [string]$path) {
    return $path.Substring($root.TrimEnd('\').Length + 1)
}
# The steps, in the unlock map's order. Each entry is the script that decides the
# question; the runner adds the bundle path and any receipt paths.
function Get-ReadinessSteps([string]$receipts) {
    return @(
        [pscustomobject]@{ Name = 'Test-DqixOwnerBundle.ps1'; Question = 'the bundle is intact and self-consistent'; Bundle = $true; Extra = @() },
        [pscustomobject]@{ Name = 'Test-DqixRomInventoryReconciliation.ps1'; Question = 'every extracted file is accounted for'; Bundle = $true; Extra = @() },
        [pscustomobject]@{ Name = 'Test-DqixArchiveMemberReconciliation.ps1'; Question = 'every container member is accounted for'; Bundle = $true; Extra = @('-ReceiptPath', (Join-Path $receipts 'members.json')) },
        [pscustomobject]@{ Name = 'Test-DqixSoundInventoryEvidence.ps1'; Question = 'the sound archives are inventoried'; Bundle = $true; Extra = @() },
        [pscustomobject]@{ Name = 'Test-DqixModelInventoryEvidence.ps1'; Question = 'the model and texture set is inventoried'; Bundle = $true; Extra = @() },
        [pscustomobject]@{ Name = 'Test-DqixAreaResourceInventory.ps1'; Question = 'the map inventory matches its inputs'; Bundle = $true; Extra = @() },
        [pscustomobject]@{ Name = 'Test-DqixGraphicsFidelityInventory.ps1'; Question = 'the identity rows match the library and the pass'; Bundle = $true; Extra = @() },
        [pscustomobject]@{ Name = 'Test-DqixExtensionBreakdown.ps1'; Question = 'the extension breakdown reconciles'; Bundle = $true; Extra = @('-ReceiptPath', (Join-Path $receipts 'breakdown.json')) },
        # The queue is a join of receipts, so it takes files rather than a bundle.
        [pscustomobject]@{ Name = 'Test-DqixUnknownQueue.ps1'; Question = 'the unknown queue joins its receipts'; Bundle = $false; Extra = @('-BreakdownPath', (Join-Path $receipts 'breakdown.json'), '-MemberReceiptPath', (Join-Path $receipts 'members.json'), '-ReceiptPath', (Join-Path $receipts 'queue.json')) }
    )
}
function Invoke-Readiness([string]$bundle, [string]$receipts) {
    $steps = Get-ReadinessSteps $receipts
    if (-not (Test-Path -LiteralPath $receipts)) { [IO.Directory]::CreateDirectory($receipts) | Out-Null }
    $results = New-Object 'System.Collections.Generic.List[object]'
    $refusal = $null
    for ($index = 0; $index -lt $steps.Count; $index++) {
        $step = $steps[$index]
        $script = Join-Path $PSScriptRoot $step.Name
        $label = '[{0}/{1}] {2}' -f ($index + 1), $steps.Count, $step.Question
        $clock = Get-Date
        $parameters = @{}
        if ($step.Bundle) { $parameters['BundlePath'] = $bundle }
        $extra = @($step.Extra)
        for ($extraIndex = 0; $extraIndex -lt $extra.Count; $extraIndex += 2) {
            if ($extra[$extraIndex] -notmatch '^-([A-Za-z0-9_]+)$' -or ($extraIndex + 1) -ge $extra.Count) {
                throw "Invalid readiness step arguments for $($step.Name)."
            }
            $parameters[$Matches[1]] = [string]$extra[$extraIndex + 1]
        }
        # Run the step in this process. The step scripts throw on refusal and return
        # on success; capture all streams so their Write-Host output stays out of the
        # suite output, as it did when each step was a child process.
        $code = 0
        try {
            $output = & $script @parameters *>&1 | Out-String
        } catch {
            $code = 1
            $output = $_.Exception.Message
            if (-not $output) { $output = ($_ | Out-String) }
        }
        $seconds = [math]::Round(((Get-Date) - $clock).TotalSeconds, 1)
        $results.Add([pscustomobject]@{ Step = $index + 1; Name = $step.Name; Question = $step.Question; ExitCode = $code; Seconds = $seconds; Output = $output }) | Out-Null
        if ($code -ne 0) {
            $refusal = [pscustomobject]@{ Step = $index + 1; Name = $step.Name; Question = $step.Question; Output = $output; Seconds = $seconds }
            break
        }
        Write-Host ('{0} passed in {1}s' -f $label, $seconds)
    }
    return [pscustomobject]@{ Bundle = $bundle; Receipts = $receipts; Steps = $steps.Count; Results = $results; Refusal = $refusal; Complete = ($null -eq $refusal) }
}
function Format-Readiness($run) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    if ($run.Complete) {
        $lines.Add(('VERDICT: bundle ready - {0}/{1} steps passed. Receipts: {2}' -f $run.Results.Count, $run.Steps, $run.Receipts))
        return $lines
    }
    $lines.Add(('VERDICT: bundle refused at step {0} of {1} ({2}).' -f $run.Refusal.Step, $run.Steps, $run.Refusal.Name))
    $lines.Add(('  question: {0}' -f $run.Refusal.Question))
    $reason = @($run.Refusal.Output -split "`r?`n" | Where-Object { $_ -match 'FAIL:|refused|missing|is not|does not exist' } | Select-Object -Last 3)
    foreach ($line in $reason) { $lines.Add('  reason: ' + $line.Trim()) }
    $lines.Add(('  steps passed before it: {0}' -f ($run.Refusal.Step - 1)))
    $lines.Add(('  receipts written so far: {0}' -f $run.Receipts))
    return $lines
}
function Write-ReadinessReceipt($run) {
    $receipt = [pscustomobject]@{
        SchemaVersion = 1; Kind = 'dqix-bundle-readiness'; Bundle = $run.Bundle; Receipts = $run.Receipts
        Steps = $run.Steps; Passed = $run.Results.Count; Complete = $run.Complete
        Results = @($run.Results | ForEach-Object { [pscustomobject]@{ Step = $_.Step; Name = $_.Name; ExitCode = $_.ExitCode; Seconds = $_.Seconds } })
        RefusedStep = $(if ($run.Complete) { 0 } else { $run.Refusal.Step })
    }
    $path = Join-Path $run.Receipts 'readiness.json'
    Write-Utf8 $path ($receipt | ConvertTo-Json -Depth 4)
    return $path
}
# One synthetic bundle served by all nine steps: three root files the pass
# inspected, a map source derived from them, one canonical image, and the manifest
# the intake verifies. Lengths and hashes are the only thing the steps compare, so
# the bytes here are placeholders, which is the point of a synthetic bundle.
function New-BundleFixture([string]$root) {
    $romHash = ('AB' * 32)
    $rows = @(
        [pscustomobject]@{ Leaf = 'm0001.obg'; Signature = 'OBG '; Bytes = 100; Hash = ('A' * 64) },
        [pscustomobject]@{ Leaf = 'm0001.nsbmd'; Signature = 'BMD0'; Bytes = 90; Hash = ('B' * 64) },
        [pscustomobject]@{ Leaf = 'm0001.nsbtx'; Signature = 'BTX0'; Bytes = 48; Hash = ('C' * 64) }
    )
    $listing = New-Object 'System.Collections.Generic.List[object]'
    $passRows = New-Object 'System.Collections.Generic.List[object]'
    $index = 0
    foreach ($row in $rows) {
        $relative = 'bg\' + $row.Leaf
        # The listing the collection pass writes carries the absolute paths
        # Get-ChildItem produced; the reconciliation resolves them as they are.
        $listing.Add([pscustomobject]@{ FullName = (Join-Path $root ('UNPACKED\' + $relative)); Length = $row.Bytes; SHA256 = $row.Hash }) | Out-Null
        $index++
        $passRows.Add([pscustomobject]@{
            Id = ('a00000{0}' -f $index); Parent = ''; Source = $relative; Path = ('UNPACKED\' + $relative); Signature = $row.Signature
            Extension = [IO.Path]::GetExtension($row.Leaf); Bytes = $row.Bytes; SHA256 = $row.Hash; Status = 'nitro-input'; CanonicalId = ''; Detail = ''
        }) | Out-Null
    }
    # Piping enumerates a generic List and passes a scalar through once, so the
    # same line serves both; @() around a List throws on 5.1 and .ToArray() fails
    # when the value is a single object.
    Write-Utf8 (Join-Path $root 'UNPACKED-listing.csv') (($listing | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\files.csv') (($passRows | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $root 'TEXTURE_EXPORT\summary.json') ('{"InspectedFiles":' + $rows.Count + ',"RootFiles":' + $rows.Count + ',"PNGs":0,"Complete":false}')
    $inventory = @(
        [pscustomobject]@{ Id = 'a000001'; Parent = ''; Source = 'bg\m0001.obg'; Path = 'UNPACKED\bg\m0001.obg'; Signature = 'OBG '; Bytes = 100; SHA256 = ('A' * 64); Status = 'nitro-input'; CanonicalId = ''; Detail = '' }
    )
    Write-Utf8 (Join-Path $root 'TEXTURE_2D\files.csv') (($inventory | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    Write-Utf8 (Join-Path $root 'TEXTURE_MAPS\obg-sources.csv') (([pscustomobject]@{
                Source = 'bg\m0001.obg'; SourcePath = 'TEXTURE_2D\bg\m0001.obg'; SourceSHA256 = ('a' * 64); OriginalId = 'texture:a000001'
                Name = 'm0001'; Width = 256; Height = 256; TileCount = 1024
            } | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    $inventoryHash = Get-Sha256Hex (Join-Path $root 'TEXTURE_2D\files.csv')
    Write-Utf8 (Join-Path $root 'TEXTURE_MAPS\summary.json') ('{"SchemaVersion":1,"Kind":"dqix-public-map-sources","Sources":1,"InventorySHA256":"' + $inventoryHash + '"}')
    Write-Utf8 (Join-Path $root 'checkpoint\assets.csv') ("NamespaceId,AssetId,PixelHash,Path,Width,Height,OccurrenceCount,ImagePath,Palette`r`nns,asset:one,deadbeef,..\textures\one.png,2,3,1,..\textures\one.png,game`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\occurrences.csv') ("NamespaceId,AssetId,Path,CanonicalPath,Source,SourcePath,SourceSHA256,OriginalId`r`nns,asset:one,..\textures\one.png,..\textures\one.png,bg\m0001.obg,bg\m0001.obg," + ('A' * 64) + ",alias-1`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\candidates.csv') ("AssetId,Path`r`nasset:one,..\textures\one.png`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\review.csv') ("AssetId,Status`r`nasset:one,accepted`r`n")
    Write-Utf8 (Join-Path $root 'checkpoint\summary.json') ('{"RomSHA256":"' + $romHash + '","SchemaVersion":2,"CanonicalAssets":1,"Occurrences":1}')
    Write-Utf8 (Join-Path $root 'checkpoint\viewer-checkpoint.json') ('{"RomSHA256":"' + $romHash + '","CanonicalAssets":1,"Occurrences":1}')
    Write-Utf8 (Join-Path $root 'TEXTURE_LIBRARY\textures\one.png') 'synthetic-bytes'
    $manifest = @(Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object Name -ne 'bundle-manifest.csv' | ForEach-Object {
            [pscustomobject]@{ FullName = (Get-RelativePath $root $_.FullName); Length = $_.Length; SHA256 = (Get-Sha256Hex $_.FullName) }
        })
    Write-Utf8 (Join-Path $root 'bundle-manifest.csv') ((@($manifest) | ConvertTo-Csv -NoTypeInformation) -join "`r`n")
    return $root
}
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-readiness-' + [Guid]::NewGuid().ToString('N'))
try {
    if ($BundlePath) {
        $receipts = $ReceiptDirectory
        if (-not $receipts) { $receipts = Join-Path $workRoot 'receipts' }
        $run = Invoke-Readiness ([IO.Path]::GetFullPath($BundlePath)) $receipts
        foreach ($line in (Format-Readiness $run)) { Write-Host $line }
        $receiptPath = Write-ReadinessReceipt $run
        Write-Host ('Readiness receipt: ' + $receiptPath)
        if (-not $run.Complete) { exit 1 }
        Assert 'the real bundle passed every step' $run.Complete
        Assert 'every step ran' ($run.Results.Count -eq $run.Steps)
        Write-Host ('{0} readiness assertions passed.' -f $checks.Count)
        return
    }
    [IO.Directory]::CreateDirectory($workRoot) | Out-Null
    $good = New-BundleFixture (Join-Path $workRoot 'good')
    $goodRun = Invoke-Readiness $good (Join-Path $workRoot 'receipts-good')
    $goodLines = @(Format-Readiness $goodRun)
    $goodDetail = ''
    if (-not $goodRun.Complete) {
        $reason = @($goodRun.Refusal.Output -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 3)
        $goodDetail = 'step ' + $goodRun.Refusal.Step + ' ' + $goodRun.Refusal.Name + ': ' + ($reason -join '')
    }
    Assert 'a bundle every step accepts passes all nine' ($goodRun.Complete -and $goodRun.Results.Count -eq 9) $goodDetail
    Assert 'every step exited zero' (@($goodRun.Results | Where-Object { $_.ExitCode -ne 0 }).Count -eq 0)
    Assert 'the passing verdict is printed once' (@($goodLines | Where-Object { $_ -match '^VERDICT: bundle ready - 9/9 steps passed' }).Count -eq 1)
    Assert 'the receipts are written where the verdict says' (Test-Path -LiteralPath (Join-Path $goodRun.Receipts 'members.json') -PathType Leaf)
    Assert 'the queue receipt is written from the step receipts' (Test-Path -LiteralPath (Join-Path $goodRun.Receipts 'queue.json') -PathType Leaf)
    $queueReceipt = Get-Content -LiteralPath (Join-Path $goodRun.Receipts 'queue.json') -Raw | ConvertFrom-Json
    Assert 'the queue receipt is the joined queue, not an empty stub' ($queueReceipt.Entries.Count -ge 1 -and $queueReceipt.Kind -ceq 'dqix-unknown-queue')
    $readinessPath = Write-ReadinessReceipt $goodRun
    $readiness = Get-Content -LiteralPath $readinessPath -Raw | ConvertFrom-Json
    Assert 'the readiness receipt records nine zero exits and no refusal' ($readiness.Complete -and $readiness.Passed -eq 9 -and [int]$readiness.RefusedStep -eq 0)
    $bad = New-BundleFixture (Join-Path $workRoot 'bad')
    $badListing = @(Import-Csv -LiteralPath (Join-Path $bad 'UNPACKED-listing.csv'))
    $badListing[0].Length = 101
    $badListing | Export-Csv -LiteralPath (Join-Path $bad 'UNPACKED-listing.csv') -NoTypeInformation -Encoding UTF8
    $badRows = @(Get-ChildItem -LiteralPath $bad -Recurse -File | Where-Object Name -ne 'bundle-manifest.csv' | ForEach-Object {
            [pscustomobject]@{ FullName = (Get-RelativePath $bad $_.FullName); Length = $_.Length; SHA256 = (Get-Sha256Hex $_.FullName) }
        })
    $badRows | Export-Csv -LiteralPath (Join-Path $bad 'bundle-manifest.csv') -NoTypeInformation -Encoding UTF8
    $badRun = Invoke-Readiness $bad (Join-Path $workRoot 'receipts-bad')
    $badLines = @(Format-Readiness $badRun)
    Assert 'a bundle with a disagreeing length refuses' (-not $badRun.Complete)
    Assert 'the refusal stops at the step that found it' ($badRun.Refusal.Step -eq 2 -and $badRun.Refusal.Name -ceq 'Test-DqixRomInventoryReconciliation.ps1')
    Assert 'no step after the refusal ran' ($badRun.Results.Count -eq 2)
    Assert 'the refusal verdict names the step and the count' (@($badLines | Where-Object { $_ -match '^VERDICT: bundle refused at step 2 of 9 \(Test-DqixRomInventoryReconciliation\.ps1\)' }).Count -eq 1)
    Assert 'the refusal prints the step question' (@($badLines | Where-Object { $_ -match 'question: every extracted file is accounted for' }).Count -eq 1)
    Assert 'the refusal prints the reason the step gave' (@($badLines | Where-Object { $_ -match 'reason: .*(FAIL|refused|mismatch)' }).Count -ge 1)
    Assert 'the refusal records how many steps passed' (@($badLines | Where-Object { $_ -match 'steps passed before it: 1' }).Count -eq 1)
    $missingRun = Invoke-Readiness (Join-Path $workRoot 'absent') (Join-Path $workRoot 'receipts-absent')
    $missingLines = @(Format-Readiness $missingRun)
    Assert 'a path that is not a bundle refuses at the first step' ($missingRun.Refusal.Step -eq 1 -and $missingRun.Refusal.Name -ceq 'Test-DqixOwnerBundle.ps1')
    Assert 'the first-step refusal explains itself' (@($missingLines | Where-Object { $_ -match 'reason: .*(missing|does not exist|refused)' }).Count -ge 1)
    $missingReceipt = Get-Content -LiteralPath (Write-ReadinessReceipt $missingRun) -Raw | ConvertFrom-Json
    Assert 'a refused run still records which step refused' ([int]$missingReceipt.RefusedStep -eq 1 -and -not $missingReceipt.Complete)
    Write-Host ('{0} readiness assertions passed; synthetic bundles under {1}.' -f $checks.Count, $workRoot)
} finally {
    if (-not $BundlePath -and (Test-Path -LiteralPath $workRoot)) {
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction Stop; break }
            catch { Start-Sleep -Milliseconds 250 }
        }
        if (Test-Path -LiteralPath $workRoot) { Write-Warning ('Fixture directory left behind: ' + $workRoot) }
    }
}
