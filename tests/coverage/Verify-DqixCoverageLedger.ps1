<# .SYNOPSIS
Verifies the DQIX per-resource coverage ledger and its machine-generated summary.

.DESCRIPTION
Recomputes every count, percentage, unique-content-hash count, duplicate count,
route count and family count from the ledger CSV, and compares the result with
the committed summary JSON. It also enforces the 2026-12-17 baseline minimums, so
a known working capability cannot silently shrink.

Use -BaselineSummaryPath and/or -BaselineLedgerPath to compare a newly generated
ledger/summary pair against the committed baseline:
  * every capability yes count (all rows and non-gap rows) must not decrease;
  * every row that had a capability yes in the baseline ledger must still exist
    with that capability yes in the new ledger.

Use -CheckSourceFiles to also verify the SHA-256 of every source file listed in
summary.Sources (needs the acceptance evidence root; off by default so the check
works in a clean CI checkout).

This script does not change any file. Exit code 0 means PASS; any failure throws
and exits non-zero.
#>
[CmdletBinding()]
param(
    [string]$LedgerPath = '',
    [string]$SummaryPath = '',
    [string]$RepoRoot = '',
    [string]$BaselineSummaryPath = '',
    [string]$BaselineLedgerPath = '',
    [switch]$CheckSourceFiles
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger-2026-12-17.csv' }
if ([string]::IsNullOrWhiteSpace($SummaryPath)) { $SummaryPath = Join-Path $Workbench 'coverage-ledger-summary-2026-12-17.json' }

$ExpectedRows = 104031
$ExpectedNonGap = 96568
$ExpectedGap = 7463
$ExpectedUniqueAll = 55471
$ExpectedUniqueNonGap = 55295
$ExpectedDuplicateRows = 48560
$ExpectedDuplicateGroups = 7499
$ExpectedDuplicateGroupOccurrences = 56059
$ExpectedRouteViewerAll = 95922
$ExpectedRouteGenericAll = 646
$ExpectedRouteNoPanelAll = 7463
$ExpectedRouteViewerNonGap = 95922
$ExpectedRouteGenericNonGap = 646
$ExpectedRouteNoPanelNonGap = 0
$ExpectedRouteTargets = 22

$CapNames = @(
    'inventory_accounted',
    'source_bytes_resolved',
    'source_hash_verified',
    'route_assigned',
    'viewer_opens',
    'metadata_inspection',
    'hex_inspection',
    'raw_export_succeeds',
    'raw_export_hash_match',
    'specialized_preview_succeeds',
    'converted_export_succeeds',
    'named_refusal_present',
    'gui_verification_status'
)
$CapStatusValues = @('yes', 'no', 'not_measured', 'not_applicable', 'not_verified')
$CapStatusIndex = @{ 'yes' = 0; 'no' = 1; 'not_measured' = 2; 'not_applicable' = 3; 'not_verified' = 4 }

# Baseline 2026-12-17 minimum yes counts. A new ledger may add evidence (counts go up)
# but must not lose evidence for an already-proven occurrence.
$BaselineMinYesAll = @{
    inventory_accounted = 104031
    source_bytes_resolved = 104031
    source_hash_verified = 7582
    route_assigned = 104031
    viewer_opens = 13
    metadata_inspection = 13
    hex_inspection = 11
    raw_export_succeeds = 101
    raw_export_hash_match = 101
    specialized_preview_succeeds = 3431
    converted_export_succeeds = 31624
    named_refusal_present = 8527
    gui_verification_status = 0
}
$BaselineMinYesNonGap = @{
    inventory_accounted = 96568
    source_bytes_resolved = 96568
    source_hash_verified = 7581
    route_assigned = 96568
    viewer_opens = 13
    metadata_inspection = 12
    hex_inspection = 10
    raw_export_succeeds = 100
    raw_export_hash_match = 100
    specialized_preview_succeeds = 3431
    converted_export_succeeds = 31624
    named_refusal_present = 1064
    gui_verification_status = 0
}

$HeaderExpected = @(
    'schema_version','resource_id','content_sha256','original_path','family','format','layer','size_bytes',
    'non_gap','duplicate_occurrence','duplicate_of','extraction_availability',
    'inventory_accounted','source_bytes_resolved','source_hash_verified','route_assigned','route_outcome','route_target',
    'viewer_opens','metadata_inspection','hex_inspection','raw_export_succeeds','raw_export_hash_match',
    'specialized_preview_succeeds','converted_export_succeeds','named_refusal_present','named_refusal_reason',
    'gui_verification_status','evidence_refs'
)

function Fail([string]$Text) { throw ('COVERAGE VERIFY FAILED: ' + $Text) }
function Pct([double]$Part, [double]$Whole) {
    if ($Whole -le 0) { return 0.0 }
    return [Math]::Round(100.0 * $Part / $Whole, 6)
}
function Get-Sha256([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Fail ('source file is missing: ' + $Path) }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Get-Field($Fields, [int]$Index) {
    if ($Index -lt 0 -or $Index -ge $Fields.Length) { Fail ('ledger row has too few fields') }
    return [string]$Fields[$Index]
}

Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -AssemblyName System.Web.Extensions

if (!(Test-Path -LiteralPath $LedgerPath -PathType Leaf)) { Fail ('ledger file is missing: ' + $LedgerPath) }
if (!(Test-Path -LiteralPath $SummaryPath -PathType Leaf)) { Fail ('summary file is missing: ' + $SummaryPath) }

$summary = Get-Content -LiteralPath $SummaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ([int]$summary.SchemaVersion -ne 1 -or [string]$summary.Kind -ne 'dqix-resource-coverage-summary') { Fail 'summary schema or kind is not the expected coverage summary' }
if ([string]::IsNullOrWhiteSpace([string]$summary.BaselineDate)) { Fail 'summary BaselineDate is empty' }

$ledgerItem = Get-Item -LiteralPath $LedgerPath
$ledgerHash = Get-Sha256 $LedgerPath
if ([int64]$summary.Ledger.Bytes -ne [int64]$ledgerItem.Length) { Fail ('summary.Ledger.Bytes=' + $summary.Ledger.Bytes + ' does not equal actual ' + $ledgerItem.Length) }
if ([string]$summary.Ledger.SHA256 -ne $ledgerHash) { Fail 'summary.Ledger.SHA256 does not equal the ledger file SHA-256' }
if ([int]$summary.Ledger.RowCount -ne $ExpectedRows) { Fail 'summary.Ledger.RowCount is not 104,031' }
if ([int]$summary.Ledger.NonGapRowCount -ne $ExpectedNonGap) { Fail 'summary.Ledger.NonGapRowCount is not 96,568' }
if ([string]$summary.Ledger.Generator -ne 'ci/Build-DqixCoverageLedger.ps1') { Fail 'summary.Ledger.Generator is not ci/Build-DqixCoverageLedger.ps1' }

if ([int]$summary.Inventory.RowCount -ne $ExpectedRows -or [int]$summary.Inventory.FamilyCount -ne 27 -or [int]$summary.Inventory.NonGapDenominator -ne $ExpectedNonGap) {
    Fail 'summary.Inventory counts do not match the canonical inventory'
}
if ([string]$summary.Inventory.SHA256 -ne '7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802') { Fail 'summary.Inventory.SHA256 is not the canonical pin' }
if ([int]$summary.Denominators.AllOccurrences -ne $ExpectedRows -or [int]$summary.Denominators.NonGapOccurrences -ne $ExpectedNonGap -or [int]$summary.Denominators.GapOccurrences -ne $ExpectedGap -or [int]$summary.Denominators.UniqueContentHashesAll -ne $ExpectedUniqueAll -or [int]$summary.Denominators.UniqueContentHashesNonGap -ne $ExpectedUniqueNonGap) {
    Fail 'summary.Denominators does not match the canonical denominators'
}
if ([int]$summary.DuplicateAccounting.OccurrencesTotal -ne $ExpectedRows -or [int]$summary.DuplicateAccounting.DuplicateOccurrences -ne $ExpectedDuplicateRows -or [int]$summary.DuplicateAccounting.DuplicateGroups -ne $ExpectedDuplicateGroups -or [int]$summary.DuplicateAccounting.OccurrencesInDuplicateGroups -ne $ExpectedDuplicateGroupOccurrences) {
    Fail 'summary.DuplicateAccounting does not match the canonical duplicate counts'
}
if ([int]$summary.RouteAccounting.SpecializedViewerAllRows -ne $ExpectedRouteViewerAll -or [int]$summary.RouteAccounting.GenericInspectorAllRows -ne $ExpectedRouteGenericAll -or [int]$summary.RouteAccounting.NamedNoPanelAllRows -ne $ExpectedRouteNoPanelAll -or [int]$summary.RouteAccounting.SpecializedViewerNonGapRows -ne $ExpectedRouteViewerNonGap -or [int]$summary.RouteAccounting.GenericInspectorNonGapRows -ne $ExpectedRouteGenericNonGap -or [int]$summary.RouteAccounting.NamedNoPanelNonGapRows -ne $ExpectedRouteNoPanelNonGap) {
    Fail 'summary.RouteAccounting does not match the canonical route counts'
}
if ([int]$summary.RouteAccounting.ViewerTargetsAllRows -ne ($ExpectedRouteViewerAll + $ExpectedRouteGenericAll) -or [int]$summary.RouteAccounting.ViewerTargetsNonGapRows -ne ($ExpectedRouteViewerNonGap + $ExpectedRouteGenericNonGap) -or [int]$summary.RouteAccounting.DistinctSpecializedViewerTargets -ne 21 -or [int]$summary.RouteAccounting.DistinctGenericInspectorTargets -ne 1 -or [int]$summary.RouteAccounting.DistinctDestinationTargets -ne $ExpectedRouteTargets) {
    Fail 'summary.RouteAccounting target counts do not match 21 specialized + 1 Generic inspector = 22'
}
if ([int]$summary.Capabilities.Count -ne 13) { Fail 'summary.Capabilities does not have 13 entries' }
$capMap = @{}
foreach ($c in $summary.Capabilities) { $capMap[[string]$c.Name] = $c }
foreach ($name in $CapNames) {
    if (!$capMap.ContainsKey($name)) { Fail ('summary.Capabilities is missing ' + $name) }
}

# ------------------------------------------------------------ ledger scan

$capCountAll = New-Object 'int[]' (13 * 5)
$capCountNg = New-Object 'int[]' (13 * 5)
$capUniqueAll = New-Object 'object[]' 13
$capUniqueNg = New-Object 'object[]' 13
for ($i = 0; $i -lt 13; $i++) {
    $capUniqueAll[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
    $capUniqueNg[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
}
$ids = New-Object 'System.Collections.Generic.HashSet[string]'
$allHashes = New-Object 'System.Collections.Generic.HashSet[string]'
$nonGapHashes = New-Object 'System.Collections.Generic.HashSet[string]'
$dupOfSet = New-Object 'System.Collections.Generic.HashSet[string]'

$famData = @{}
$rows = 0
$nonGapRows = 0
$duplicateRows = 0
$routeViewerAll = 0; $routeGenericAll = 0; $routeNoPanelAll = 0
$routeViewerNonGap = 0; $routeGenericNonGap = 0; $routeNoPanelNonGap = 0
$routeTargets = New-Object 'System.Collections.Generic.HashSet[string]'

$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
try {
    $parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
    $parser.SetDelimiters(',')
    $parser.HasFieldsEnclosedInQuotes = $true
    $parser.TrimWhiteSpace = $false
    if ($parser.EndOfData) { Fail 'ledger is empty' }
    $header = $parser.ReadFields()
    if ($header.Count -ne $HeaderExpected.Count) { Fail ('ledger header has ' + $header.Count + ' columns, expected ' + $HeaderExpected.Count) }
    $col = @{}
    for ($i = 0; $i -lt $header.Count; $i++) {
        if ($header[$i] -ne $HeaderExpected[$i]) { Fail ('ledger header column ' + $i + ' is ' + $header[$i] + ', expected ' + $HeaderExpected[$i]) }
        $col[$header[$i]] = $i
    }
    $iSchema = $col['schema_version']; $iRid = $col['resource_id']; $iSha = $col['content_sha256']
    $iPath = $col['original_path']; $iFam = $col['family']; $iNonGap = $col['non_gap']
    $iDup = $col['duplicate_occurrence']; $iDupOf = $col['duplicate_of']
    $iRouteOut = $col['route_outcome']; $iRouteTarget = $col['route_target']
    $iRouteAssigned = $col['route_assigned']
    $capCols = New-Object 'int[]' 13
    for ($ci = 0; $ci -lt 13; $ci++) { $capCols[$ci] = $col[$CapNames[$ci]] }
    $iRefusal = $col['named_refusal_present']; $iReason = $col['named_refusal_reason']
    $iGui = $col['gui_verification_status']; $iRefs = $col['evidence_refs']

    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        if ($f.Length -ne $HeaderExpected.Count) { Fail ('ledger row ' + ($rows + 1) + ' has ' + $f.Length + ' fields, expected ' + $HeaderExpected.Count) }
        $rows++
        if ($f[$iSchema] -ne '1') { Fail ('ledger row ' + $rows + ' has schema_version ' + $f[$iSchema]) }
        $rid = $f[$iRid]
        if ([string]::IsNullOrWhiteSpace($rid)) { Fail ('ledger row ' + $rows + ' has an empty resource_id') }
        if (!$ids.Add($rid)) { Fail ('ledger has duplicate resource_id ' + $rid) }
        $sha = $f[$iSha]
        if ($sha.Length -ne 64 -or $sha -notmatch '^[0-9a-f]{64}$') { Fail ('ledger row ' + $rid + ' has an invalid content_sha256') }
        if ([string]::IsNullOrWhiteSpace($f[$iPath])) { Fail ('ledger row ' + $rid + ' has an empty original_path') }
        $fam = $f[$iFam]
        $nonGap = $f[$iNonGap]
        if ($nonGap -ne '0' -and $nonGap -ne '1') { Fail ('ledger row ' + $rid + ' has non_gap=' + $nonGap) }
        $isNonGap = ($nonGap -eq '1')
        if (($fam -eq 'unreferenced') -and $isNonGap) { Fail ('ledger row ' + $rid + ' is unreferenced but non_gap=1') }
        if (($fam -ne 'unreferenced') -and !$isNonGap) { Fail ('ledger row ' + $rid + ' is non-gap family ' + $fam + ' but non_gap=0') }
        if ($isNonGap) { $nonGapRows++ }

        $dup = $f[$iDup]
        $dupOf = $f[$iDupOf]
        if ($dup -ne '0' -and $dup -ne '1') { Fail ('ledger row ' + $rid + ' has duplicate_occurrence=' + $dup) }
        if (($dup -eq '1') -ne ($dupOf.Length -gt 0)) { Fail ('ledger row ' + $rid + ' duplicate_occurrence does not agree with duplicate_of') }
        if ($dup -eq '1') { $duplicateRows++; [void]$dupOfSet.Add($dupOf) }

        if (!$famData.ContainsKey($fam)) {
            $famData[$fam] = @{
                rows = 0; ng = 0
                hashes = New-Object 'System.Collections.Generic.HashSet[string]'
                ngHashes = New-Object 'System.Collections.Generic.HashSet[string]'
                viewer = 0; generic = 0; noPanel = 0
                capsAll = New-Object 'int[]' 65
                capsNg = New-Object 'int[]' 65
            }
        }
        $fd = $famData[$fam]
        $fd.rows = [int]$fd.rows + 1
        [void]$fd.hashes.Add($sha)
        if ($isNonGap) { $fd.ng = [int]$fd.ng + 1; [void]$fd.ngHashes.Add($sha) }

        $routeOutcome = $f[$iRouteOut]
        if ($routeOutcome -ne 'viewer' -and $routeOutcome -ne 'generic-inspector' -and $routeOutcome -ne 'no-panel') { Fail ('ledger row ' + $rid + ' has route_outcome=' + $routeOutcome) }
        if ([string]::IsNullOrWhiteSpace($f[$iRouteTarget])) { Fail ('ledger row ' + $rid + ' has an empty route_target') }
        if ($routeOutcome -eq 'viewer') {
            $routeViewerAll++; $fd.viewer = [int]$fd.viewer + 1
            if ($isNonGap) { $routeViewerNonGap++ }
            [void]$routeTargets.Add($f[$iRouteTarget])
        } elseif ($routeOutcome -eq 'generic-inspector') {
            if ($f[$iRouteTarget] -ne 'Generic inspector') { Fail ('ledger row ' + $rid + ' generic-inspector route_target is not Generic inspector') }
            $routeGenericAll++; $fd.generic = [int]$fd.generic + 1
            if ($isNonGap) { $routeGenericNonGap++ }
            [void]$routeTargets.Add($f[$iRouteTarget])
        } else {
            $routeNoPanelAll++; $fd.noPanel = [int]$fd.noPanel + 1
            if ($isNonGap) { $routeNoPanelNonGap++ }
        }
        if ($f[$iRouteAssigned] -ne 'yes') { Fail ('ledger row ' + $rid + ' route_assigned is not yes') }

        [void]$allHashes.Add($sha)
        if ($isNonGap) { [void]$nonGapHashes.Add($sha) }

        if ($f[$iRefusal] -eq 'yes') {
            if ([string]::IsNullOrWhiteSpace($f[$iReason])) { Fail ('ledger row ' + $rid + ' named_refusal_present=yes but reason is empty') }
        } elseif ($f[$iRefusal] -eq 'not_applicable') {
            if ($f[$iReason].Length -gt 0) { Fail ('ledger row ' + $rid + ' named_refusal_present=not_applicable but reason is not empty') }
        } else { Fail ('ledger row ' + $rid + ' has an invalid named_refusal_present value') }
        if ($f[$iGui] -ne 'not_verified') { Fail ('ledger row ' + $rid + ' gui_verification_status is not not_verified') }
        if ([string]::IsNullOrWhiteSpace($f[$iRefs])) { Fail ('ledger row ' + $rid + ' has empty evidence_refs') }

        for ($ci = 0; $ci -lt 13; $ci++) {
            $v = $f[$capCols[$ci]]
            if (!$CapStatusIndex.ContainsKey($v)) { Fail ('ledger row ' + $rid + ' column ' + $CapNames[$ci] + ' has invalid status ' + $v) }
            $si = $CapStatusIndex[$v]
            $idx = $ci * 5 + $si
            $capCountAll[$idx] = $capCountAll[$idx] + 1
            $fd.capsAll[$idx] = $fd.capsAll[$idx] + 1
            if ($isNonGap) {
                $capCountNg[$idx] = $capCountNg[$idx] + 1
                $fd.capsNg[$idx] = $fd.capsNg[$idx] + 1
            }
            if ($v -eq 'yes') {
                [void]$capUniqueAll[$ci].Add($sha)
                if ($isNonGap) { [void]$capUniqueNg[$ci].Add($sha) }
            }
        }
    }
} finally {
    $parser.Close()
}

if ($rows -ne $ExpectedRows) { Fail ('ledger has ' + $rows + ' rows, expected ' + $ExpectedRows) }
if ($nonGapRows -ne $ExpectedNonGap) { Fail ('ledger has ' + $nonGapRows + ' non-gap rows, expected ' + $ExpectedNonGap) }
if ($allHashes.Count -ne $ExpectedUniqueAll) { Fail ('ledger has ' + $allHashes.Count + ' unique hashes, expected ' + $ExpectedUniqueAll) }
if ($nonGapHashes.Count -ne $ExpectedUniqueNonGap) { Fail ('ledger has ' + $nonGapHashes.Count + ' non-gap unique hashes, expected ' + $ExpectedUniqueNonGap) }
if ($duplicateRows -ne $ExpectedDuplicateRows) { Fail ('ledger has ' + $duplicateRows + ' duplicate rows, expected ' + $ExpectedDuplicateRows) }
if ($dupOfSet.Count -ne $ExpectedDuplicateGroups) { Fail ('ledger has ' + $dupOfSet.Count + ' distinct duplicate_of values, expected ' + $ExpectedDuplicateGroups) }
foreach ($d in $dupOfSet) { if (!$ids.Contains($d)) { Fail ('duplicate_of target is not a ledger resource_id: ' + $d) } }
if (($duplicateRows + $dupOfSet.Count) -ne $ExpectedDuplicateGroupOccurrences) { Fail 'duplicate group occurrences do not equal duplicate rows plus groups' }
if ($routeViewerAll -ne $ExpectedRouteViewerAll -or $routeGenericAll -ne $ExpectedRouteGenericAll -or $routeNoPanelAll -ne $ExpectedRouteNoPanelAll) { Fail ('route all-row totals specialized/generic/no-panel ' + $routeViewerAll + '/' + $routeGenericAll + '/' + $routeNoPanelAll + ' do not match expected totals') }
if ($routeViewerNonGap -ne $ExpectedRouteViewerNonGap -or $routeGenericNonGap -ne $ExpectedRouteGenericNonGap -or $routeNoPanelNonGap -ne $ExpectedRouteNoPanelNonGap) { Fail ('route non-gap totals specialized/generic/no-panel ' + $routeViewerNonGap + '/' + $routeGenericNonGap + '/' + $routeNoPanelNonGap + ' do not match expected totals') }
if ($routeTargets.Count -ne $ExpectedRouteTargets) { Fail ('ledger has ' + $routeTargets.Count + ' distinct destination targets, expected ' + $ExpectedRouteTargets) }
if ($famData.Count -ne 27) { Fail ('ledger has ' + $famData.Count + ' families, expected 27') }

# ------------------------------------------------------------ compare capabilities to summary

for ($ci = 0; $ci -lt 13; $ci++) {
    $name = $CapNames[$ci]
    $c = $capMap[$name]
    for ($si = 0; $si -lt 5; $si++) {
        $status = $CapStatusValues[$si]
        $expectedAll = [int]$capCountAll[$ci * 5 + $si]
        $expectedNg = [int]$capCountNg[$ci * 5 + $si]
        if ([int]$c.CountsAllRows.$status -ne $expectedAll) { Fail ('capability ' + $name + ' all-row count for ' + $status + ' is ' + $c.CountsAllRows.$status + ', ledger says ' + $expectedAll) }
        if ([int]$c.CountsNonGapRows.$status -ne $expectedNg) { Fail ('capability ' + $name + ' non-gap count for ' + $status + ' is ' + $c.CountsNonGapRows.$status + ', ledger says ' + $expectedNg) }
    }
    $yesAll = [int]$capCountAll[$ci * 5 + 0]
    $yesNg = [int]$capCountNg[$ci * 5 + 0]
    if ([int]$c.YesAllRows -ne $yesAll) { Fail ('capability ' + $name + ' YesAllRows does not match the ledger') }
    if ([int]$c.YesNonGapRows -ne $yesNg) { Fail ('capability ' + $name + ' YesNonGapRows does not match the ledger') }
    if ([double]$c.PercentYesOfAllRows -ne (Pct $yesAll $ExpectedRows)) { Fail ('capability ' + $name + ' PercentYesOfAllRows is not reproducible') }
    if ([double]$c.PercentYesOfNonGapRows -ne (Pct $yesNg $ExpectedNonGap)) { Fail ('capability ' + $name + ' PercentYesOfNonGapRows is not reproducible') }
    if ([int]$c.UniqueContentHashesWithYesAll -ne $capUniqueAll[$ci].Count) { Fail ('capability ' + $name + ' unique yes hash count (all) does not match the ledger') }
    if ([int]$c.UniqueContentHashesWithYesNonGap -ne $capUniqueNg[$ci].Count) { Fail ('capability ' + $name + ' unique yes hash count (non-gap) does not match the ledger') }
    if ([double]$c.PercentUniqueContentHashesWithYesAll -ne (Pct $capUniqueAll[$ci].Count $ExpectedUniqueAll)) { Fail ('capability ' + $name + ' unique-hash percentage (all) is not reproducible') }
    if ([double]$c.PercentUniqueContentHashesWithYesNonGap -ne (Pct $capUniqueNg[$ci].Count $ExpectedUniqueNonGap)) { Fail ('capability ' + $name + ' unique-hash percentage (non-gap) is not reproducible') }
    if ([int]$c.Denominators.OccurrencesAll -ne $ExpectedRows -or [int]$c.Denominators.OccurrencesNonGap -ne $ExpectedNonGap -or [int]$c.Denominators.UniqueContentHashesAll -ne $ExpectedUniqueAll -or [int]$c.Denominators.UniqueContentHashesNonGap -ne $ExpectedUniqueNonGap) {
        Fail ('capability ' + $name + ' denominators are not canonical')
    }
    if ($yesAll -lt [int]$BaselineMinYesAll[$name]) { Fail ('REGRESSION: capability ' + $name + ' yes rows (all) fell from baseline minimum ' + $BaselineMinYesAll[$name] + ' to ' + $yesAll) }
    if ($yesNg -lt [int]$BaselineMinYesNonGap[$name]) { Fail ('REGRESSION: capability ' + $name + ' yes non-gap rows fell from baseline minimum ' + $BaselineMinYesNonGap[$name] + ' to ' + $yesNg) }
}
$gui = $capMap['gui_verification_status']
if ([int]$gui.YesAllRows -ne 0 -or [int]$gui.YesNonGapRows -ne 0) { Fail 'GUI verification must stay separate from automated evidence: gui_verification_status has yes rows' }
if ([int]$gui.CountsNonGapRows.not_verified -ne $ExpectedNonGap) { Fail 'gui_verification_status is not not_verified for every non-gap row' }

# ------------------------------------------------------------ compare family summary to ledger

if ([int]$summary.FamilySummary.Count -ne 27) { Fail 'summary.FamilySummary does not have 27 families' }
$famSeen = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($fs in $summary.FamilySummary) {
    $fam = [string]$fs.Family
    if (!$famData.ContainsKey($fam)) { Fail ('summary family is not in the ledger: ' + $fam) }
    if (!$famSeen.Add($fam)) { Fail ('summary has duplicate family: ' + $fam) }
    $fd = $famData[$fam]
    if ([int]$fs.Rows -ne [int]$fd.rows) { Fail ('family ' + $fam + ' Rows does not match the ledger') }
    if ([int]$fs.NonGapRows -ne [int]$fd.ng) { Fail ('family ' + $fam + ' NonGapRows does not match the ledger') }
    if ([int]$fs.UniqueContentHashes -ne $fd.hashes.Count) { Fail ('family ' + $fam + ' UniqueContentHashes does not match the ledger') }
    if ([int]$fs.UniqueContentHashesNonGap -ne $fd.ngHashes.Count) { Fail ('family ' + $fam + ' UniqueContentHashesNonGap does not match the ledger') }
    if ([int]$fs.DuplicateOccurrences -ne ([int]$fd.rows - $fd.hashes.Count)) { Fail ('family ' + $fam + ' DuplicateOccurrences does not match the ledger') }
    if ([int]$fs.RouteViewerRows -ne [int]$fd.viewer -or [int]$fs.RouteGenericInspectorRows -ne [int]$fd.generic -or [int]$fs.RouteNoPanelRows -ne [int]$fd.noPanel) { Fail ('family ' + $fam + ' route counts do not match the ledger') }
    for ($ci = 0; $ci -lt 13; $ci++) {
        $name = $CapNames[$ci]
        if ([int]$fs.YesAllRows.$name -ne [int]$fd.capsAll[$ci * 5 + 0]) { Fail ('family ' + $fam + ' YesAllRows.' + $name + ' does not match the ledger') }
        if ([int]$fs.YesNonGapRows.$name -ne [int]$fd.capsNg[$ci * 5 + 0]) { Fail ('family ' + $fam + ' YesNonGapRows.' + $name + ' does not match the ledger') }
        if ([int]$fs.NoNonGapRows.$name -ne [int]$fd.capsNg[$ci * 5 + 1]) { Fail ('family ' + $fam + ' NoNonGapRows.' + $name + ' does not match the ledger') }
        if ([int]$fs.NotMeasuredNonGapRows.$name -ne [int]$fd.capsNg[$ci * 5 + 2]) { Fail ('family ' + $fam + ' NotMeasuredNonGapRows.' + $name + ' does not match the ledger') }
    }
}
if ($famSeen.Count -ne $famData.Count) { Fail 'summary.FamilySummary does not list every ledger family' }

# ------------------------------------------------------------ summary sections and optional source hashes

if ([int]$summary.Sources.Count -lt 1) { Fail 'summary.Sources is empty' }
foreach ($src in $summary.Sources) {
    if ([string]::IsNullOrWhiteSpace([string]$src.Path) -or ([string]$src.SHA256).Length -ne 64) { Fail 'summary.Sources has an entry without Path or SHA256' }
    if ($CheckSourceFiles) {
        $p = [string]$src.Path
        if (![IO.Path]::IsPathRooted($p)) { $p = Join-Path $RepoRoot $p.Replace('/', '\') }
        if (!(Test-Path -LiteralPath $p -PathType Leaf)) { Fail ('source file is missing: ' + $p) }
        $actual = Get-Sha256 $p
        if ($actual -ne [string]$src.SHA256) { Fail ('source SHA-256 changed for ' + [string]$src.Path) }
    }
}
if (@($summary.MissingEvidence).Count -lt 1) { Fail 'summary.MissingEvidence is empty' }
if (@($summary.PerformanceMeasurements.Measures).Count -lt 1) { Fail 'summary.PerformanceMeasurements.Measures is empty' }
if ([string]::IsNullOrWhiteSpace([string]$summary.ManualVsAutomated.AutomatedEvidence) -or [string]::IsNullOrWhiteSpace([string]$summary.ManualVsAutomated.ManualEvidence) -or [string]::IsNullOrWhiteSpace([string]$summary.ManualVsAutomated.Rule)) {
    Fail 'summary.ManualVsAutomated must keep automated and manual evidence separate'
}
if (@($summary.HandoffRequired.Agent1).Count -lt 1 -or @($summary.HandoffRequired.Agent2).Count -lt 1 -or @($summary.HandoffRequired.Both).Count -lt 1) {
    Fail 'summary.HandoffRequired must list Agent 1, Agent 2 and shared requirements'
}

# ------------------------------------------------------------ optional regression comparison

if (![string]::IsNullOrWhiteSpace($BaselineSummaryPath)) {
    if (!(Test-Path -LiteralPath $BaselineSummaryPath -PathType Leaf)) { Fail ('baseline summary is missing: ' + $BaselineSummaryPath) }
    $baseSummary = Get-Content -LiteralPath $BaselineSummaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]$baseSummary.Kind -ne 'dqix-resource-coverage-summary') { Fail 'baseline summary kind is not dqix-resource-coverage-summary' }
    $baseCaps = @{}
    foreach ($bc in $baseSummary.Capabilities) { $baseCaps[[string]$bc.Name] = $bc }
    foreach ($name in $CapNames) {
        if (!$baseCaps.ContainsKey($name)) { Fail ('baseline summary is missing capability ' + $name) }
        $cur = $capMap[$name]
        $base = $baseCaps[$name]
        if ([int]$cur.YesAllRows -lt [int]$base.YesAllRows) { Fail ('REGRESSION vs baseline summary: ' + $name + ' all-row yes fell from ' + $base.YesAllRows + ' to ' + $cur.YesAllRows) }
        if ([int]$cur.YesNonGapRows -lt [int]$base.YesNonGapRows) { Fail ('REGRESSION vs baseline summary: ' + $name + ' non-gap yes fell from ' + $base.YesNonGapRows + ' to ' + $cur.YesNonGapRows) }
        if ([int]$cur.UniqueContentHashesWithYesAll -lt [int]$base.UniqueContentHashesWithYesAll) { Fail ('REGRESSION vs baseline summary: ' + $name + ' unique-hash yes (all) fell') }
        if ([int]$cur.UniqueContentHashesWithYesNonGap -lt [int]$base.UniqueContentHashesWithYesNonGap) { Fail ('REGRESSION vs baseline summary: ' + $name + ' unique-hash yes (non-gap) fell') }
    }
    if ([int]$summary.DuplicateAccounting.DuplicateOccurrences -ne [int]$baseSummary.DuplicateAccounting.DuplicateOccurrences) { Fail 'REGRESSION vs baseline summary: duplicate occurrence accounting changed' }
    if ([int]$summary.RouteAccounting.ViewerTargetsNonGapRows -lt [int]$baseSummary.RouteAccounting.ViewerTargetsNonGapRows) { Fail 'REGRESSION vs baseline summary: viewer route count fell' }
}

if (![string]::IsNullOrWhiteSpace($BaselineLedgerPath)) {
    if (!(Test-Path -LiteralPath $BaselineLedgerPath -PathType Leaf)) { Fail ('baseline ledger is missing: ' + $BaselineLedgerPath) }
    $baseRows = @{}   # resource_id -> string of 13 statuses joined by |
    $bp = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($BaselineLedgerPath)
    try {
        $bp.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
        $bp.SetDelimiters(',')
        $bp.HasFieldsEnclosedInQuotes = $true
        $bp.TrimWhiteSpace = $false
        $bh = $bp.ReadFields()
        if ($null -eq $bh -or $bh.Count -ne $HeaderExpected.Count) { Fail 'baseline ledger header is not the expected 29-column header' }
        $bCol = @{}
        for ($i = 0; $i -lt $bh.Count; $i++) { $bCol[$bh[$i]] = $i }
        $bRid = $bCol['resource_id']
        $bCapCols = New-Object 'int[]' 13
        for ($ci = 0; $ci -lt 13; $ci++) { $bCapCols[$ci] = $bCol[$CapNames[$ci]] }
        $bRowsSeen = 0
        while (!$bp.EndOfData) {
            $bf = $bp.ReadFields()
            if ($null -eq $bf) { continue }
            if ($bf.Length -ne $HeaderExpected.Count) { Fail 'baseline ledger row has a wrong field count' }
            $bRowsSeen++
            $vals = New-Object 'string[]' 13
            for ($ci = 0; $ci -lt 13; $ci++) { $vals[$ci] = $bf[$bCapCols[$ci]] }
            $baseRows[$bf[$bRid]] = ($vals -join '|')
        }
        if ($bRowsSeen -ne $ExpectedRows) { Fail ('baseline ledger has ' + $bRowsSeen + ' rows, expected ' + $ExpectedRows) }
    } finally { $bp.Close() }

    # Re-scan the current ledger for the row-level regression comparison.
    $curParser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
    $regressions = New-Object System.Collections.Generic.List[string]
    $checkedYes = 0
    try {
        $curParser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
        $curParser.SetDelimiters(',')
        $curParser.HasFieldsEnclosedInQuotes = $true
        $curParser.TrimWhiteSpace = $false
        [void]$curParser.ReadFields()
        while (!$curParser.EndOfData) {
            $cf = $curParser.ReadFields()
            if ($null -eq $cf) { continue }
            $rid = $cf[$iRid]
            if (!$baseRows.ContainsKey($rid)) { continue }
            $baseStatuses = $baseRows[$rid].Split('|')
            $hasBaselineYes = $false
            for ($ci = 0; $ci -lt 13; $ci++) { if ($baseStatuses[$ci] -eq 'yes') { $hasBaselineYes = $true; break } }
            if (!$hasBaselineYes) { continue }
            $checkedYes++
            for ($ci = 0; $ci -lt 13; $ci++) {
                if ($baseStatuses[$ci] -eq 'yes' -and $cf[$capCols[$ci]] -ne 'yes') {
                    $regressions.Add($rid + ':' + $CapNames[$ci] + ' ' + $baseStatuses[$ci] + '->' + $cf[$capCols[$ci]])
                    if ($regressions.Count -ge 10) { break }
                }
            }
            if ($regressions.Count -ge 10) { break }
        }
    } finally { $curParser.Close() }
    if ($checkedYes -ne $baseRows.Count) {
        # Some baseline rows had no yes; verify every baseline row with a yes still exists.
        $missing = 0
        foreach ($k in $baseRows.Keys) {
            if ($baseRows[$k].Contains('yes') -and !$ids.Contains($k)) { $missing++; if ($missing -le 3) { $regressions.Add('missing baseline row ' + $k) } }
        }
        if ($missing -gt 0) { Fail ('REGRESSION vs baseline ledger: ' + $missing + ' baseline yes rows are missing from the new ledger') }
    }
    if ($regressions.Count -gt 0) { Fail ('REGRESSION vs baseline ledger: ' + ($regressions -join '; ')) }
}

Write-Host ('PASS coverage ledger rows=' + $rows + ' non_gap=' + $nonGapRows + ' unique_hashes=' + $allHashes.Count + ' unique_non_gap=' + $nonGapHashes.Count + ' bytes=' + $ledgerItem.Length + ' sha256=' + $ledgerHash)
Write-Host ('PASS capabilities=13 families=' + $famData.Count + ' viewer_routes=' + $routeViewerAll + ' generic_inspector=' + $routeGenericAll + ' no_panel=' + $routeNoPanelAll + ' targets=' + $routeTargets.Count + ' duplicate_rows=' + $duplicateRows + ' duplicate_groups=' + $dupOfSet.Count)
Write-Host 'PASS Verify-DqixCoverageLedger summary matches ledger; baseline minimums enforced'
