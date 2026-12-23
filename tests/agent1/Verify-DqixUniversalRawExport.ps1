<#
.SYNOPSIS
Prove byte-identical raw export for every non-gap universal inventory occurrence on one real ROM.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. Compiles the All Files store, generic inspector route and
the verification helper from this tree, checks the canonical inventory hash and counts, then
exports every non-gap row (96,568 on the canonical inventory) through
DqixAllFilesStore.ExtractSingle - the same raw-export path as All Files single export and the
generic inspector - to a temporary staging folder outside the workspace. Each saved file is
re-read from disk, its length and fresh SHA-256 are compared with the inventory row, and the
file is removed after hashing. The manifest records every occurrence: occurrence ID, source
path, family, format, byte size, inventory SHA-256, exported file name/bytes/SHA-256, result
and failure reason. Nested package descendants and duplicate occurrences stay separate rows.

It also checks the 12 nested path-style container member exports ("G:/..." names), both empty
GPC2 packages (raw export, verifier acceptance and preserved named package refusal), generic
inspector hex reads, and that every inventory row has a visible All Files route outcome.
Writes only under the named output files and a temporary staging folder it removes afterwards.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Inventory,
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$OutManifest,
    [Parameter(Mandatory = $true)][string]$OutSummary,
    [Parameter(Mandatory = $true)][string]$OutFailures,
    [string]$OutFamilies = '',
    [int]$ExpectedInventoryRows = 104031,
    [int]$ExpectedNonGapRows = 96568,
    [int]$ExpectedPathStyleContainers = 12,
    [int]$ExpectedEmptyGpc2 = 2,
    [string]$ExpectedInventorySHA256 = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee',
    [string]$ExpectedRomSHA256 = 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Inventory = [IO.Path]::GetFullPath($Inventory)
$Rom = [IO.Path]::GetFullPath($Rom)
$Workspace = [IO.Path]::GetFullPath($Workspace)
$OutManifest = [IO.Path]::GetFullPath($OutManifest)
$OutSummary = [IO.Path]::GetFullPath($OutSummary)
$OutFailures = [IO.Path]::GetFullPath($OutFailures)
foreach ($required in @($Inventory, $Rom)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Not found: $required" }
}
if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if (-not ('Dqix.Working.AllFilesPage' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs', 'tests/agent1/DqixUniversalRawExportVerifier.cs')
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
}
if (-not ('Dqix.Working.DqixUniversalRawExportVerifier' -as [type])) {
    Add-Type -Path (Join-Path $repo 'tests/agent1/DqixUniversalRawExportVerifier.cs') -ReferencedAssemblies System.Drawing, System.Windows.Forms, System.Core, System.Web.Extensions
}

function Get-Sha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $hash = $sha.ComputeHash($stream) } finally { $stream.Dispose(); $sha.Dispose() }
    return [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()
}
function Count-Lines([string]$Path) {
    $count = 0
    foreach ($line in [IO.File]::ReadLines($Path)) { $count++ }
    return $count
}
function Csv-Cell($value) {
    $text = if ($null -eq $value) { '' } else { [string]$value }
    if ($text.IndexOfAny([char[]]@(',', '"', "`r", "`n")) -lt 0) { return $text }
    return '"' + ($text -replace '"', '""') + '"'
}

$started = Get-Date
$totalWatch = [Diagnostics.Stopwatch]::StartNew()
$inventorySha = Get-Sha256 $Inventory
$romSha = Get-Sha256 $Rom
if ($ExpectedInventorySHA256 -ne '' -and $inventorySha -ne $ExpectedInventorySHA256) {
    throw "Inventory SHA-256 $inventorySha differs from expected $ExpectedInventorySHA256."
}
if ($ExpectedRomSHA256 -ne '' -and $romSha -ne $ExpectedRomSHA256) {
    throw "ROM SHA-256 $romSha differs from expected $ExpectedRomSHA256."
}
$inventoryBytes = (Get-Item -LiteralPath $Inventory).Length
$romBytes = (Get-Item -LiteralPath $Rom).Length

$stage = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'dqix-raw-export-verify-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$loadWatch = [Diagnostics.Stopwatch]::StartNew()
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$loadWatch.Stop()
if ($inv.Entries.Count -ne $ExpectedInventoryRows) {
    throw "Inventory has $($inv.Entries.Count) rows; expected $ExpectedInventoryRows."
}
if ($inv.ById.Count -ne $ExpectedInventoryRows) {
    throw "Inventory index has $($inv.ById.Count) rows; expected $ExpectedInventoryRows."
}
$result = $null
try {
    $result = [Dqix.Working.DqixUniversalRawExportVerifier]::Run($inv, $Rom, $Workspace, $stage, $OutManifest, $OutFailures, $ExpectedNonGapRows)
}
finally {
    try { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } } catch { }
}
$totalWatch.Stop()

$manifestSha = Get-Sha256 $OutManifest
$failuresSha = Get-Sha256 $OutFailures
$manifestFileBytes = (Get-Item -LiteralPath $OutManifest).Length
$manifestLineCount = (Count-Lines $OutManifest) - 1
$failureLineCount = (Count-Lines $OutFailures) - 1
if ($OutFamilies -ne '') {
    $OutFamilies = [IO.Path]::GetFullPath($OutFamilies)
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('family,inventory_rows,gap_rows,manifest_rows,passed,failed,refused,bytes,inventory_bytes')
    foreach ($f in $result.Families) {
        $cells = @($f.Family, [string]$f.InventoryRows, [string]$f.GapRows, [string]$f.Rows,
            [string]$f.Passed, [string]$f.Failed, [string]$f.Refused, [string]$f.Bytes, [string]$f.InventoryBytes)
        $lines.Add((($cells | ForEach-Object { Csv-Cell $_ }) -join ','))
    }
    $dir = Split-Path -Parent $OutFamilies
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllLines($OutFamilies, $lines, (New-Object Text.UTF8Encoding($false)))
}
$familiesSha = if ($OutFamilies -ne '') { Get-Sha256 $OutFamilies } else { '' }

$checks = [ordered]@{}
$problems = New-Object 'System.Collections.Generic.List[string]'
function Require([string]$Name, [bool]$Condition, [string]$Detail = '') {
    $checks[$Name] = $Condition
    if (-not $Condition) { $problems.Add($Name + $(if ($Detail) { ': ' + $Detail } else { '' })) }
}
Require 'inventory_rows_canonical' ($result.InventoryRows -eq $ExpectedInventoryRows) "got $($result.InventoryRows)"
Require 'non_gap_denominator_canonical' ($result.NonGapRows -eq $ExpectedNonGapRows) "got $($result.NonGapRows)"
Require 'gap_rows_expected' ($result.GapRows -eq ($ExpectedInventoryRows - $ExpectedNonGapRows)) "got $($result.GapRows)"
Require 'all_non_gap_attempted' ($result.Attempted -eq $ExpectedNonGapRows) "got $($result.Attempted)"
Require 'no_skipped_items' ($result.Skipped -eq 0) "got $($result.Skipped)"
Require 'all_non_gap_passed' ($result.Passed -eq $ExpectedNonGapRows) "got $($result.Passed)"
Require 'zero_failed' ($result.Failed -eq 0) "got $($result.Failed)"
Require 'zero_refused' ($result.Refused -eq 0) "got $($result.Refused)"
Require 'manifest_rows_equal_non_gap' ($manifestLineCount -eq $ExpectedNonGapRows) "got $manifestLineCount"
Require 'manifest_rows_equal_results' ($manifestLineCount -eq ($result.Passed + $result.Failed + $result.Refused)) "got $manifestLineCount"
Require 'failure_rows_equal_failed_refused' ($failureLineCount -eq ($result.Failed + $result.Refused)) "got $failureLineCount"
Require 'nested_descendants_exported' ($result.NestedRows -gt 0 -and $result.NestedPassed -eq $result.NestedRows) "$($result.NestedPassed)/$($result.NestedRows)"
Require 'duplicate_occurrences_exported' ($result.DuplicateRows -gt 0 -and $result.DuplicatePassed -eq $result.DuplicateRows) "$($result.DuplicatePassed)/$($result.DuplicateRows)"
Require 'unknown_non_gap_exported' ($result.UnknownNonGapRows -gt 0 -and $result.UnknownNonGapPassed -eq $result.UnknownNonGapRows) "$($result.UnknownNonGapPassed)/$($result.UnknownNonGapRows)"
Require 'refused_non_gap_exported' ($result.RefusedNonGapRows -gt 0 -and $result.RefusedNonGapPassed -eq $result.RefusedNonGapRows) "$($result.RefusedNonGapPassed)/$($result.RefusedNonGapRows)"
Require 'wrapper_only_non_gap_exported' ($result.WrapperOnlyNonGapRows -gt 0 -and $result.WrapperOnlyNonGapPassed -eq $result.WrapperOnlyNonGapRows) "$($result.WrapperOnlyNonGapPassed)/$($result.WrapperOnlyNonGapRows)"
Require 'generic_inspector_extraction' ($result.GenericInspectorRows -gt 0 -and $result.GenericInspectorPassed -eq $result.GenericInspectorRows) "$($result.GenericInspectorPassed)/$($result.GenericInspectorRows)"
Require 'generic_inspector_hex' ($result.GenericInspectorHexFailed -eq 0 -and $result.GenericInspectorHexOk -eq $result.GenericInspectorRows) "$($result.GenericInspectorHexOk)/$($result.GenericInspectorRows)"
Require 'no_empty_route_outcomes' ($result.EmptyOutcomeRows -eq 0 -and $result.NonGapEmptyOutcomeRows -eq 0) "all=$($result.EmptyOutcomeRows) non_gap=$($result.NonGapEmptyOutcomeRows)"
Require 'path_style_containers_found' ($result.PathStyleContainerCount -eq $ExpectedPathStyleContainers) "got $($result.PathStyleContainerCount)"
Require 'path_style_containers_exported' ($result.PathStyleContainerPassed -eq $result.PathStyleContainerCount -and $result.PathStyleContainerCount -eq $ExpectedPathStyleContainers) "$($result.PathStyleContainerPassed)/$($result.PathStyleContainerCount)"
Require 'empty_gpc2_found' ($result.EmptyGpc2Count -eq $ExpectedEmptyGpc2) "got $($result.EmptyGpc2Count)"
Require 'empty_gpc2_raw_exported' ($result.EmptyGpc2RawPassed -eq $ExpectedEmptyGpc2) "got $($result.EmptyGpc2RawPassed)"
Require 'empty_gpc2_verifier_accepted' ($result.EmptyGpc2VerifierAccepted -eq $ExpectedEmptyGpc2) "got $($result.EmptyGpc2VerifierAccepted)"
Require 'empty_gpc2_package_named_refusal_kept' ($result.EmptyGpc2PackageRefused -eq $ExpectedEmptyGpc2) "got $($result.EmptyGpc2PackageRefused)"
Require 'bytes_exported_equal_inventory' ($result.TotalBytesExported -eq $result.TotalBytesReadBack -and $result.TotalBytesExported -gt 0) "exported=$($result.TotalBytesExported) read_back=$($result.TotalBytesReadBack)"

$familyList = @($result.Families | ForEach-Object {
    [ordered]@{
        Family = $_.Family; InventoryRows = $_.InventoryRows; GapRows = $_.GapRows; ManifestRows = $_.Rows
        Passed = $_.Passed; Failed = $_.Failed; Refused = $_.Refused
        Bytes = $_.Bytes; InventoryBytes = $_.InventoryBytes
    }
})
$pathExports = @($result.PathStyleExports | ForEach-Object {
    [ordered]@{ ResourceId = $_.ResourceId; MemberName = $_.MemberName; Result = $_.Result; Error = $_.Error }
})
$emptyChecks = @($result.EmptyGpc2Checks | ForEach-Object {
    [ordered]@{ ResourceId = $_.ResourceId; Result = $_.Result; Error = $_.Error }
})
$summary = [ordered]@{
    Tool = 'Verify-DqixUniversalRawExport.ps1'
    StartedUtc = $started.ToUniversalTime().ToString('o')
    FinishedUtc = (Get-Date).ToUniversalTime().ToString('o')
    Inventory = $Inventory
    InventoryBytes = $inventoryBytes
    InventorySHA256 = $inventorySha
    ExpectedInventorySHA256 = $ExpectedInventorySHA256
    InventoryLoadMs = $loadWatch.ElapsedMilliseconds
    Rom = $Rom
    RomBytes = $romBytes
    RomSHA256 = $romSha
    ExpectedRomSHA256 = $ExpectedRomSHA256
    Workspace = $Workspace
    ManifestPath = $OutManifest
    ManifestSHA256 = $manifestSha
    ManifestFileBytes = $manifestFileBytes
    ManifestRows = $manifestLineCount
    FailuresPath = $OutFailures
    FailuresSHA256 = $failuresSha
    FailureRows = $failureLineCount
    FamiliesPath = $OutFamilies
    FamiliesSHA256 = $familiesSha
    Staging = 'temporary folder outside the workspace; exported files were hashed from disk and removed after each check'
    Totals = [ordered]@{
        InventoryRows = $result.InventoryRows
        NonGapDenominator = $result.NonGapRows
        GapRows = $result.GapRows
        Attempted = $result.Attempted
        Passed = $result.Passed
        Failed = $result.Failed
        Refused = $result.Refused
        Skipped = $result.Skipped
        TotalBytesExported = $result.TotalBytesExported
        TotalBytesReadBack = $result.TotalBytesReadBack
        NonGapPassPercent = if ($result.NonGapRows -gt 0) { [Math]::Round(100.0 * $result.Passed / $result.NonGapRows, 4) } else { 0 }
    }
    Breakdowns = [ordered]@{
        NestedRows = $result.NestedRows
        NestedPassed = $result.NestedPassed
        DuplicateRows = $result.DuplicateRows
        DuplicatePassed = $result.DuplicatePassed
        UnknownNonGapRows = $result.UnknownNonGapRows
        UnknownNonGapPassed = $result.UnknownNonGapPassed
        RefusedNonGapRows = $result.RefusedNonGapRows
        RefusedNonGapPassed = $result.RefusedNonGapPassed
        WrapperOnlyNonGapRows = $result.WrapperOnlyNonGapRows
        WrapperOnlyNonGapPassed = $result.WrapperOnlyNonGapPassed
        GenericInspectorRows = $result.GenericInspectorRows
        GenericInspectorPassed = $result.GenericInspectorPassed
        GenericInspectorHexOk = $result.GenericInspectorHexOk
        GenericInspectorHexFailed = $result.GenericInspectorHexFailed
        SpecializedViewerRows = $result.SpecializedViewerRows
        NamedNoPanelRows = $result.NamedNoPanelRows
        NonGapNamedNoPanelRows = $result.NonGapNamedNoPanelRows
        EmptyRouteOutcomes = $result.EmptyOutcomeRows
        NonGapEmptyRouteOutcomes = $result.NonGapEmptyOutcomeRows
    }
    PathStyleContainers = [ordered]@{
        Count = $result.PathStyleContainerCount
        Passed = $result.PathStyleContainerPassed
        Rows = @($result.PathStyleContainers)
        Exports = $pathExports
    }
    EmptyGpc2 = [ordered]@{
        Count = $result.EmptyGpc2Count
        RawExported = $result.EmptyGpc2RawPassed
        VerifierAccepted = $result.EmptyGpc2VerifierAccepted
        PackageNamedRefusalKept = $result.EmptyGpc2PackageRefused
        Rows = @($result.EmptyGpc2Rows)
        Checks = $emptyChecks
    }
    Families = $familyList
    FirstFailures = @($result.FirstFailures)
    TimingMs = [ordered]@{
        InventoryHashAndLoad = $loadWatch.ElapsedMilliseconds
        RawExportSweep = $result.SweepMs
        PathStyleContainerCheck = $result.PathStyleCheckMs
        EmptyGpc2Check = $result.EmptyGpc2CheckMs
        Total = $totalWatch.ElapsedMilliseconds
    }
    Checks = $checks
    PassedAllChecks = ($problems.Count -eq 0)
    Problems = @($problems)
}
$json = $summary | ConvertTo-Json -Depth 8
$dir = Split-Path -Parent $OutSummary
if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
[IO.File]::WriteAllText($OutSummary, $json, (New-Object Text.UTF8Encoding($false)))
Write-Output $json
if ($problems.Count -gt 0) {
    throw ('Raw export verification failed: ' + ($problems -join '; '))
}
