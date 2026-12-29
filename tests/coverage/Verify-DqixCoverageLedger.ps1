<# .SYNOPSIS
Verifies the canonical DQIX per-occurrence coverage ledger, summary JSON and Markdown summary.

.DESCRIPTION
Recomputes every count, percentage, unique-content-hash count, duplicate count,
classification count, route count and family count from the 104,031-row ledger
CSV, and compares the result with the committed summary JSON and Markdown
summary. It also enforces the baseline minimums, so a known working capability
cannot silently shrink.

The check is ROM-free and needs only the repository files. It is the
reproducible coverage report step in CI: pass -ReportDirectory to write the
CI artifact directory with the CSV, JSON, Markdown summary, timings CSV and a
verification JSON recomputed from the ledger.

Use -BaselineSummaryPath and/or -BaselineLedgerPath to compare a newly generated
ledger/summary pair against a saved schema-2 baseline:
  * every capability yes count (all rows and non-gap rows) must not decrease,
    except failure (a recorded unresolved-operation reason, not a capability);
  * every row that had a capability yes in the baseline ledger must still exist
    with that capability yes in the new ledger;
  * failure resolutions (failure yes -> no) are tracked by resource ID and allowed;
    new failures (failure no -> yes) are flagged separately as NEW REGRESSION.
Every unresolved operation (raw, preview or converted export refused, or a failed
hash check) must carry a failure_reason.

Use -CheckSourceFiles to also verify the SHA-256 of every source file listed in
summary.Sources (needs the acceptance evidence root; off by default so the check
works in a clean CI checkout).

This script does not change any ledger or summary file. Exit code 0 means PASS;
any failure throws and exits non-zero.
#>
[CmdletBinding()]
param(
    [string]$LedgerPath = '',
    [string]$SummaryPath = '',
    [string]$MarkdownPath = '',
    [string]$RepoRoot = '',
    [string]$BaselineSummaryPath = '',
    [string]$BaselineLedgerPath = '',
    [string]$ReportDirectory = '',
    [switch]$CheckSourceFiles
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'ci\Invoke-DqixExclusive.ps1')
$coverageLock = Enter-DqixExclusive -Name 'coverage' -Operation 'coverage ledger verification'
try {
$script:StartedAt = Get-Date

if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($SummaryPath)) { $SummaryPath = Join-Path $Workbench 'coverage-ledger-summary.json' }
if ([string]::IsNullOrWhiteSpace($MarkdownPath)) { $MarkdownPath = Join-Path $Workbench 'coverage-ledger-summary.md' }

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
$ExpectedIdentified = 34650
$ExpectedProbable = 60807
$ExpectedUnknownNonGap = 1111
$ExpectedGapClassification = 7463
$ExpectedNaPadding = 7461
$ExpectedNaTail = 1
$ExpectedNaDsi = 1
$ExpectedNaSvn = 265
$NaReasonPadding = 'erased-0xFF inter-file alignment padding to 512-byte file boundary'
$NaReasonTail = 'erased-0xFF ROM tail'
$NaReasonDsi = 'DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset'
$NaReasonSvn = 'Subversion administrative metadata path (.svn) inside an archive container; version-control working copy with .svn-base payload, not a game resource'

$CapNames = @(
    'discovery',
    'source_bytes_resolved',
    'classification',
    'routing',
    'metadata',
    'hex_inspection',
    'raw_export',
    'raw_export_hash_match',
    'hash_verification',
    'preview',
    'preview_family_run',
    'converted_export',
    'gui_verification',
    'failure'
)
$CapCount = $CapNames.Count
$CapStatusValues = @('yes', 'no', 'not_measured', 'not_applicable', 'not_verified')
$CapStatusIndex = @{ 'yes' = 0; 'no' = 1; 'not_measured' = 2; 'not_applicable' = 3; 'not_verified' = 4 }

# Preview proof types are separate extra columns; they never widen the preview pass count.
$ProofNames = @('reader_evidence','visible_geometry','material_binding','animation_playback','gui_opening')
$ProofColumns = @('proof_reader_evidence','proof_visible_geometry','proof_material_binding','proof_animation_playback','proof_gui_opening')
$ProofStatusValues = @('yes','partial','no','not_measured','not_verified','not_applicable')
$ProofStatusIndex = @{ 'yes' = 0; 'partial' = 1; 'no' = 2; 'not_measured' = 3; 'not_verified' = 4; 'not_applicable' = 5 }
$ProofAllowed = @{
    'reader_evidence' = @('yes','partial','no','not_measured','not_applicable')
    'visible_geometry' = @('yes','no','not_measured','not_applicable')
    'material_binding' = @('no','not_verified','not_applicable')
    'animation_playback' = @('no','not_verified','not_applicable')
    'gui_opening' = @('not_verified','not_applicable')
}

# Baseline minimum yes counts (schema 2, 2026-12-18). A new ledger may add evidence
# (counts go up) but must not lose evidence for an already-proven occurrence.
$BaselineMinYesAll = @{
    discovery = 104031
    source_bytes_resolved = 104031
    classification = 95457
    routing = 104031
    metadata = 13
    hex_inspection = 11
    raw_export = 96571
    raw_export_hash_match = 96571
    hash_verification = 96571
    # 94,687 -> 94,684 (2026-12-26 scoped policy) -> 94,690 (full probe refuses
    # 7 blank PNG renders and measures 13 texture-member conversions).
    # Measured from the rebuilt ledger: preview=yes 94,690 all rows.
    preview = 94690
    preview_family_run = 3428
    converted_export = 83579
    gui_verification = 0
}
$BaselineMinYesNonGap = @{
    discovery = 96568
    source_bytes_resolved = 96568
    classification = 95457
    routing = 96568
    metadata = 12
    hex_inspection = 10
    raw_export = 96568
    raw_export_hash_match = 96568
    hash_verification = 96568
    # 94,687 -> 94,684 (scope none) -> 94,690 (full probe: -7 blank PNG, +13 texture-member).
    # Measured from the rebuilt ledger: preview=yes 94,690 non-gap rows.
    preview = 94690
    preview_family_run = 3428
    converted_export = 83579
    gui_verification = 0
}

. (Join-Path $RepoRoot 'ci/DqixCoverageClassification.ps1')
$HeaderExpected = @(
    'schema_version','resource_id','content_sha256','original_path','family','format','layer','size_bytes',
    'non_gap','duplicate_occurrence','duplicate_of','extraction_availability',
    'discovery','source_bytes_resolved','classification','classification_status',
    'routing','route_outcome','route_target',
    'metadata','hex_inspection',
    'raw_export','raw_export_hash_match','hash_verification',
    'preview','preview_family_run','converted_export','converted_export_common_format',
    'gui_verification',
    'failure','failure_reason','evidence_refs','not_applicable_reason',
    'proof_reader_evidence','proof_visible_geometry','proof_material_binding','proof_animation_playback','proof_gui_opening',
    'preview_state','pixel_state','preview_unit','preview_unit_id',
    'geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification'
)

$HeaderExpected += $DqixClassificationColumns

function Fail([string]$Text) { throw ('COVERAGE VERIFY FAILED: ' + $Text) }
function Pct([double]$Part, [double]$Whole) {
    if ($Whole -le 0) { return 0.0 }
    return [Math]::Round(100.0 * $Part / $Whole, 6)
}
function Get-Sha256([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Fail ('source file is missing: ' + $Path) }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Assert-Close([double]$Actual, [double]$Expected, [string]$What) {
    if ([Math]::Abs($Actual - $Expected) -gt 0.000001) { Fail ($What + ' is ' + $Actual + ', expected ' + $Expected) }
}
function Assert-CapabilityCounts($Cap, [int]$Index, [string]$Prefix) {
    for ($code = 0; $code -lt 5; $code++) {
        $name = $script:CapStatusValues[$code]
        $all = [int]$Cap.CountsAllRows.$name
        $ng = [int]$Cap.CountsNonGapRows.$name
        if ($all -ne [int]$script:capCountAll[$Index * 5 + $code]) { Fail ($Prefix + $Cap.Name + ' all-row ' + $name + ' count ' + $all + ' does not match recomputed ' + $script:capCountAll[$Index * 5 + $code]) }
        if ($ng -ne [int]$script:capCountNg[$Index * 5 + $code]) { Fail ($Prefix + $Cap.Name + ' non-gap ' + $name + ' count ' + $ng + ' does not match recomputed ' + $script:capCountNg[$Index * 5 + $code]) }
    }
    if ([int]$Cap.YesAllRows -ne [int]$script:capCountAll[$Index * 5]) { Fail ($Prefix + $Cap.Name + ' YesAllRows does not match ledger') }
    if ([int]$Cap.YesNonGapRows -ne [int]$script:capCountNg[$Index * 5]) { Fail ($Prefix + $Cap.Name + ' YesNonGapRows does not match ledger') }
    if ([int]$Cap.NoAllRows -ne [int]$script:capCountAll[$Index * 5 + 1]) { Fail ($Prefix + $Cap.Name + ' NoAllRows does not match ledger') }
    if ([int]$Cap.NoNonGapRows -ne [int]$script:capCountNg[$Index * 5 + 1]) { Fail ($Prefix + $Cap.Name + ' NoNonGapRows does not match ledger') }
    if ([int]$Cap.NotMeasuredAllRows -ne [int]$script:capCountAll[$Index * 5 + 2]) { Fail ($Prefix + $Cap.Name + ' NotMeasuredAllRows does not match ledger') }
    if ([int]$Cap.NotMeasuredNonGapRows -ne [int]$script:capCountNg[$Index * 5 + 2]) { Fail ($Prefix + $Cap.Name + ' NotMeasuredNonGapRows does not match ledger') }
    if ([int]$Cap.NotApplicableAllRows -ne [int]$script:capCountAll[$Index * 5 + 3]) { Fail ($Prefix + $Cap.Name + ' NotApplicableAllRows does not match ledger') }
    if ([int]$Cap.NotApplicableNonGapRows -ne [int]$script:capCountNg[$Index * 5 + 3]) { Fail ($Prefix + $Cap.Name + ' NotApplicableNonGapRows does not match ledger') }
    if ([int]$Cap.NotVerifiedAllRows -ne [int]$script:capCountAll[$Index * 5 + 4]) { Fail ($Prefix + $Cap.Name + ' NotVerifiedAllRows does not match ledger') }
    if ([int]$Cap.NotVerifiedNonGapRows -ne [int]$script:capCountNg[$Index * 5 + 4]) { Fail ($Prefix + $Cap.Name + ' NotVerifiedNonGapRows does not match ledger') }
    Assert-Close ([double]$Cap.PercentYesOfAllRows) (Pct ([int]$script:capCountAll[$Index * 5]) $ExpectedRows) ($Prefix + $Cap.Name + ' PercentYesOfAllRows')
    Assert-Close ([double]$Cap.PercentYesOfNonGapRows) (Pct ([int]$script:capCountNg[$Index * 5]) $ExpectedNonGap) ($Prefix + $Cap.Name + ' PercentYesOfNonGapRows')
    if ([int]$Cap.UniqueContentHashesWithYesAll -ne [int]$script:capUniqueAll[$Index].Count) { Fail ($Prefix + $Cap.Name + ' UniqueContentHashesWithYesAll does not match ledger') }
    if ([int]$Cap.UniqueContentHashesWithYesNonGap -ne [int]$script:capUniqueNg[$Index].Count) { Fail ($Prefix + $Cap.Name + ' UniqueContentHashesWithYesNonGap does not match ledger') }
    Assert-Close ([double]$Cap.PercentUniqueContentHashesWithYesAll) (Pct ([int]$script:capUniqueAll[$Index].Count) $ExpectedUniqueAll) ($Prefix + $Cap.Name + ' PercentUniqueContentHashesWithYesAll')
    Assert-Close ([double]$Cap.PercentUniqueContentHashesWithYesNonGap) (Pct ([int]$script:capUniqueNg[$Index].Count) $ExpectedUniqueNonGap) ($Prefix + $Cap.Name + ' PercentUniqueContentHashesWithYesNonGap')
}

Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -AssemblyName System.Web.Extensions

if (!(Test-Path -LiteralPath $LedgerPath -PathType Leaf)) { Fail ('ledger file is missing: ' + $LedgerPath) }
if (!(Test-Path -LiteralPath $SummaryPath -PathType Leaf)) { Fail ('summary file is missing: ' + $SummaryPath) }
if (!(Test-Path -LiteralPath $MarkdownPath -PathType Leaf)) { Fail ('Markdown summary is missing: ' + $MarkdownPath) }

$summary = Get-Content -LiteralPath $SummaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ([int]$summary.SchemaVersion -ne 3 -or [string]$summary.Kind -ne 'dqix-resource-coverage-summary') { Fail 'summary schema or kind is not the expected schema-3 coverage summary' }
if ([string]::IsNullOrWhiteSpace([string]$summary.BaselineDate)) { Fail 'summary BaselineDate is empty' }
if ([string]$summary.Denominators.Note -notmatch '104,031 is inventory accounting, not fully supported assets') { Fail 'summary Denominators.Note must state that 104,031 is not fully supported assets' }

$ledgerItem = Get-Item -LiteralPath $LedgerPath
$ledgerHash = Get-Sha256 $LedgerPath
if ([int64]$summary.Ledger.Bytes -ne [int64]$ledgerItem.Length) { Fail ('summary.Ledger.Bytes=' + $summary.Ledger.Bytes + ' does not equal actual ' + $ledgerItem.Length) }
if ([string]$summary.Ledger.SHA256 -ne $ledgerHash) { Fail 'summary.Ledger.SHA256 does not equal the ledger file SHA-256' }
if ([int]$summary.Ledger.RowCount -ne $ExpectedRows) { Fail 'summary.Ledger.RowCount is not 104,031' }
if ([int]$summary.Ledger.NonGapRowCount -ne $ExpectedNonGap) { Fail 'summary.Ledger.NonGapRowCount is not 96,568' }
if ([int]$summary.Ledger.SchemaVersion -ne 3) { Fail 'summary.Ledger.SchemaVersion is not 3' }
if ([string]$summary.Ledger.Generator -ne 'ci/Build-DqixCoverageLedger.ps1') { Fail 'summary.Ledger.Generator is not ci/Build-DqixCoverageLedger.ps1' }

$mdHash = Get-Sha256 $MarkdownPath
if ([string]$summary.SummaryMarkdown.SHA256 -ne $mdHash) { Fail 'summary.SummaryMarkdown.SHA256 does not equal the Markdown file SHA-256' }
if ([int64]$summary.SummaryMarkdown.Bytes -ne (Get-Item -LiteralPath $MarkdownPath).Length) { Fail 'summary.SummaryMarkdown.Bytes does not equal the Markdown file length' }
if ([string]$summary.SummaryMarkdown.Generator -ne 'ci/Build-DqixCoverageLedger.ps1') { Fail 'summary.SummaryMarkdown.Generator is not ci/Build-DqixCoverageLedger.ps1' }

if ([int]$summary.Inventory.RowCount -ne $ExpectedRows -or [int]$summary.Inventory.FamilyCount -ne 27 -or [int]$summary.Inventory.NonGapDenominator -ne $ExpectedNonGap) {
    Fail 'summary.Inventory counts do not match the canonical inventory'
}
if ([string]$summary.Inventory.SHA256 -ne '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee') { Fail 'summary.Inventory.SHA256 is not the canonical pin' }
if ([int]$summary.Inventory.SummaryDeclaredIdentifiedEntries -ne $ExpectedIdentified -or [int]$summary.Inventory.SummaryDeclaredProbableEntries -ne $ExpectedProbable) { Fail 'summary.Inventory identification counts do not match the canonical inventory' }
if ([int]$summary.Denominators.AllOccurrences -ne $ExpectedRows -or [int]$summary.Denominators.NonGapOccurrences -ne $ExpectedNonGap -or [int]$summary.Denominators.GapOccurrences -ne $ExpectedGap -or [int]$summary.Denominators.UniqueContentHashesAll -ne $ExpectedUniqueAll -or [int]$summary.Denominators.UniqueContentHashesNonGap -ne $ExpectedUniqueNonGap) {
    Fail 'summary.Denominators does not match the canonical denominators'
}
if ([int]$summary.DuplicateAccounting.OccurrencesTotal -ne $ExpectedRows -or [int]$summary.DuplicateAccounting.DuplicateOccurrences -ne $ExpectedDuplicateRows -or [int]$summary.DuplicateAccounting.DuplicateGroups -ne $ExpectedDuplicateGroups -or [int]$summary.DuplicateAccounting.OccurrencesInDuplicateGroups -ne $ExpectedDuplicateGroupOccurrences) {
    Fail 'summary.DuplicateAccounting does not match the canonical duplicate counts'
}
if ([int]$summary.ClassificationAccounting.Identified -ne $ExpectedIdentified -or [int]$summary.ClassificationAccounting.Probable -ne $ExpectedProbable -or [int]$summary.ClassificationAccounting.UnknownNonGap -ne $ExpectedUnknownNonGap -or [int]$summary.ClassificationAccounting.Gap -ne $ExpectedGapClassification -or [int]$summary.ClassificationAccounting.Total -ne $ExpectedRows) {
    Fail 'summary.ClassificationAccounting does not match the canonical counts'
}
if ($null -eq $summary.NotApplicableReasonAccounting) { Fail 'summary is missing NotApplicableReasonAccounting' }
$nra = $summary.NotApplicableReasonAccounting
if ([string]$nra.Column -ne 'not_applicable_reason' -or [int]$nra.RowCount -ne ($ExpectedGap + $ExpectedNaSvn) -or [int]$nra.AlignmentPaddingRows -ne $ExpectedNaPadding -or [int]$nra.RomTailRows -ne $ExpectedNaTail -or [int]$nra.DsiExtendedHeaderRows -ne $ExpectedNaDsi -or [int]$nra.SvnMetadataRows -ne $ExpectedNaSvn) {
    Fail 'summary.NotApplicableReasonAccounting counts do not match the ledger'
}
if ([string]$nra.AlignmentPaddingReason -ne $NaReasonPadding -or [string]$nra.RomTailReason -ne $NaReasonTail -or [string]$nra.DsiExtendedHeaderReason -ne $NaReasonDsi -or [string]$nra.SvnMetadataReason -ne $NaReasonSvn) {
    Fail 'summary.NotApplicableReasonAccounting reason text does not match the ledger values'
}
$mdCheck = Get-Content -LiteralPath $MarkdownPath -Raw -Encoding UTF8
foreach ($needle in @('not_applicable_reason', $NaReasonPadding, $NaReasonTail, $NaReasonDsi, $NaReasonSvn)) {
    if (!$mdCheck.Contains($needle)) { Fail ('Markdown summary is missing the not-applicable reason text: ' + $needle) }
}
foreach ($needle in @('Texture-member converted-export reconciliation (texture members only, 2026-12-28)', 'This reconciliation covers texture members only', '5,205 / 404', '4,683 / 926', '4,820 / 789', '104,031 inventory occurrences', '96,568 historical non-gap occurrences', '96,318 applicable assets', '250 placeholders not applicable', '7,463 ranges out of applicable counts')) {
    if (!$mdCheck.Contains($needle)) { Fail ('Markdown summary is missing the texture-member reconciliation text: ' + $needle) }
}
if ([int]$summary.RouteAccounting.SpecializedViewerAllRows -ne $ExpectedRouteViewerAll -or [int]$summary.RouteAccounting.GenericInspectorAllRows -ne $ExpectedRouteGenericAll -or [int]$summary.RouteAccounting.NamedNoPanelAllRows -ne $ExpectedRouteNoPanelAll -or [int]$summary.RouteAccounting.SpecializedViewerNonGapRows -ne $ExpectedRouteViewerNonGap -or [int]$summary.RouteAccounting.GenericInspectorNonGapRows -ne $ExpectedRouteGenericNonGap -or [int]$summary.RouteAccounting.NamedNoPanelNonGapRows -ne $ExpectedRouteNoPanelNonGap) {
    Fail 'summary.RouteAccounting does not match the canonical route counts'
}
if ([int]$summary.RouteAccounting.ViewerTargetsAllRows -ne ($ExpectedRouteViewerAll + $ExpectedRouteGenericAll) -or [int]$summary.RouteAccounting.ViewerTargetsNonGapRows -ne ($ExpectedRouteViewerNonGap + $ExpectedRouteGenericNonGap) -or [int]$summary.RouteAccounting.DistinctSpecializedViewerTargets -ne 21 -or [int]$summary.RouteAccounting.DistinctGenericInspectorTargets -ne 1 -or [int]$summary.RouteAccounting.DistinctDestinationTargets -ne $ExpectedRouteTargets) {
    Fail 'summary.RouteAccounting target counts do not match 21 specialized + 1 Generic inspector = 22'
}
if ([int]$summary.Capabilities.Count -ne $CapCount) { Fail ('summary.Capabilities does not have ' + $CapCount + ' entries') }
$capMap = @{}
foreach ($c in $summary.Capabilities) {
    if ([string]::IsNullOrWhiteSpace([string]$c.Definition) -or [string]::IsNullOrWhiteSpace([string]$c.MeasuredRule)) { Fail ('summary capability ' + $c.Name + ' lacks a definition or measured rule') }
    if ([int]$c.PercentDenominatorAllRows -ne $ExpectedRows -or [int]$c.PercentDenominatorNonGapRows -ne $ExpectedNonGap) { Fail ('summary capability ' + $c.Name + ' does not name the canonical denominators') }
    $capMap[[string]$c.Name] = $c
}
foreach ($name in $CapNames) {
    if (!$capMap.ContainsKey($name)) { Fail ('summary.Capabilities is missing ' + $name) }
}

# ------------------------------------------------------------ ledger scan

$capCountAll = New-Object 'int[]' ($CapCount * 5)
$capCountNg = New-Object 'int[]' ($CapCount * 5)
$capUniqueAll = New-Object 'object[]' $CapCount
$capUniqueNg = New-Object 'object[]' $CapCount
for ($i = 0; $i -lt $CapCount; $i++) {
    $capUniqueAll[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
    $capUniqueNg[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
}
$ids = New-Object 'System.Collections.Generic.HashSet[string]'
$allHashes = New-Object 'System.Collections.Generic.HashSet[string]'
$nonGapHashes = New-Object 'System.Collections.Generic.HashSet[string]'
$dupOfSet = New-Object 'System.Collections.Generic.HashSet[string]'
$famData = @{}
$rows = 0
$bcfgNameTables = 0
$scopedBcfgNameTables = 0
# Only the immutable pre-correction snapshot can carry the old geometry classification.
$legacyBcfg = $ledgerHash -eq 'c86a7e421fdaafb6e43103884bc053dcf99943ba9b4278f6de8fc148617eb288'
$nonGapRows = 0
$failureYesRows = 0
$unresolvedOperationRows = 0
$resolvedFailureIds = New-Object 'System.Collections.Generic.List[string]'
$newFailureIds = New-Object 'System.Collections.Generic.List[string]'
$duplicateRows = 0
$routeViewerAll = 0; $routeGenericAll = 0; $routeNoPanelAll = 0
$routeViewerNonGap = 0; $routeGenericNonGap = 0; $routeNoPanelNonGap = 0
$routeTargets = New-Object 'System.Collections.Generic.HashSet[string]'
$classIdentified = 0; $classProbable = 0; $classUnknown = 0; $classGap = 0
$countNaPadding = 0; $countNaTail = 0; $countNaDsi = 0; $countNaSvn = 0
$proofCountAll = New-Object 'int[]' 30
$proofCountNg = New-Object 'int[]' 30
$commonCounts = @{ yes = 0; no = 0; not_run = 0; not_applicable = 0 }
$commonNonGap = @{ yes = 0; no = 0; not_run = 0; not_applicable = 0 }
$commonPackageRows = 0; $commonPackagePreviewYes = 0; $commonPackageYes = 0; $commonPackageNo = 0
$packageProof = @{}
$texLedgerRows = @{}
$packageProofPath = Join-Path $Workbench 'export-package-common-format-manifest-2026-12-23.tsv'
if (!(Test-Path -LiteralPath $packageProofPath -PathType Leaf)) { Fail 'package common-format proof manifest is missing' }
$proofLines = [IO.File]::ReadAllLines($packageProofPath, [Text.Encoding]::UTF8)
if ($proofLines.Length -lt 2) { Fail 'package common-format proof manifest is empty' }
$proofHeader = $proofLines[0].TrimStart([char]0xFEFF).Split("`t")
$pIdAt = [Array]::IndexOf($proofHeader, 'resource_id'); $pStatusAt = [Array]::IndexOf($proofHeader, 'status')
$pReaderAt = [Array]::IndexOf($proofHeader, 'zip_reader'); $pSevenAt = [Array]::IndexOf($proofHeader, 'sevenzip_test'); $pChildAt = [Array]::IndexOf($proofHeader, 'child_hashes'); $pZipAt = [Array]::IndexOf($proofHeader, 'zip_sha256'); $pReasonAt = [Array]::IndexOf($proofHeader, 'reason')
if ($pIdAt -lt 0 -or $pStatusAt -lt 0 -or $pReaderAt -lt 0 -or $pSevenAt -lt 0 -or $pChildAt -lt 0 -or $pZipAt -lt 0 -or $pReasonAt -lt 0) { Fail 'package common-format proof manifest lacks required columns' }
for ($pi = 1; $pi -lt $proofLines.Length; $pi++) {
    if ([string]::IsNullOrWhiteSpace($proofLines[$pi])) { continue }
    $pc = $proofLines[$pi].Split("`t")
    $prid = if ($pIdAt -lt $pc.Length) { $pc[$pIdAt].Trim() } else { '' }
    $pst = if ($pStatusAt -lt $pc.Length) { $pc[$pStatusAt].Trim().ToLowerInvariant() } else { '' }
    if ($prid.Length -eq 0) { Fail ('package proof row ' + $pi + ' has an empty resource_id') }
    if ($packageProof.ContainsKey($prid)) { Fail ('package proof has duplicate resource_id ' + $prid) }
    if ($pst -eq 'pass') {
        $pzip = if ($pZipAt -lt $pc.Length) { $pc[$pZipAt].Trim().ToLowerInvariant() } else { '' }
        if ($pzip -notmatch '^[0-9a-f]{64}$') { Fail ('package proof pass row ' + $prid + ' has an invalid zip_sha256') }
        if ($pc[$pReaderAt].Trim() -ne 'pass' -or $pc[$pSevenAt].Trim() -ne 'pass' -or $pc[$pChildAt].Trim() -ne 'pass') { Fail ('package proof pass row ' + $prid + ' lacks independent verification checks') }
    } elseif ($pst -eq 'refused') {
        $preason = if ($pReasonAt -lt $pc.Length) { $pc[$pReasonAt] } else { '' }
        if ([string]::IsNullOrWhiteSpace($preason)) { Fail ('package proof refused row ' + $prid + ' has no named reason') }
    } else { Fail ('package proof row ' + $prid + ' has unknown status ' + $pst) }
    $packageProof[$prid] = @{ Status = $pst; ZipReader = $pc[$pReaderAt].Trim(); SevenZip = $pc[$pSevenAt].Trim(); ChildHashes = $pc[$pChildAt].Trim() }
}

$PreviewStateNames = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial','blank_png','empty_geometry','refused_named','not_measured','gap_not_applicable')
$PreviewRenderStates = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial')
$PixelStateNames = @('rendered','blank_transparent','blank_flat_colour','not_png','not_recorded','not_applicable')
$Section8Names = @('geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification')
$Section8Values = @('yes','no','not_run','not_verified','not_applicable')
$Section8Index = @{ 'yes' = 0; 'no' = 1; 'not_run' = 2; 'not_verified' = 3; 'not_applicable' = 4 }
$previewStateCountAll = @{}
$previewStateCountNg = @{}
foreach ($psn in $PreviewStateNames) { $previewStateCountAll[$psn] = 0; $previewStateCountNg[$psn] = 0 }
$section8CountAll = New-Object 'int[]' 30
$section8CountNg = New-Object 'int[]' 30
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
    $iPath = $col['original_path']; $iFam = $col['family']; $iNonGap = $col['non_gap']; $iSize = $col['size_bytes']
    $iNaReason = $col['not_applicable_reason']
    $iDup = $col['duplicate_occurrence']; $iDupOf = $col['duplicate_of']
    $iRouteOut = $col['route_outcome']; $iRouteTarget = $col['route_target']
    $iDiscovery = $col['discovery']; $iSourceBytes = $col['source_bytes_resolved']
    $iClass = $col['classification']; $iClassStatus = $col['classification_status']
    $iRouting = $col['routing']; $iRaw = $col['raw_export']; $iRawHash = $col['raw_export_hash_match']
    $iHash = $col['hash_verification']; $iPreview = $col['preview']; $iPreviewFamily = $col['preview_family_run']
    $iConverted = $col['converted_export']; $iCommon = $col['converted_export_common_format']; $iGui = $col['gui_verification']
    $iFailure = $col['failure']; $iReason = $col['failure_reason']; $iRefs = $col['evidence_refs']
    $capCols = New-Object 'int[]' $CapCount
    for ($ci = 0; $ci -lt $CapCount; $ci++) { $capCols[$ci] = $col[$CapNames[$ci]] }
    $iProof = New-Object 'int[]' $ProofNames.Count
    for ($pi = 0; $pi -lt $ProofNames.Count; $pi++) { $iProof[$pi] = $col[$ProofColumns[$pi]] }
    $iPreviewState = $col['preview_state']; $iPixelState = $col['pixel_state']
    $iPreviewUnit = $col['preview_unit']; $iPreviewUnitId = $col['preview_unit_id']
    $iSection8 = New-Object 'int[]' $Section8Names.Count
    for ($si8 = 0; $si8 -lt $Section8Names.Count; $si8++) { $iSection8[$si8] = $col[$Section8Names[$si8]] }

    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        if ($f.Length -ne $HeaderExpected.Count) { Fail ('ledger row ' + ($rows + 1) + ' has ' + $f.Length + ' fields, expected ' + $HeaderExpected.Count) }
        $rows++
        if ($f[$iSchema] -ne '3') { Fail ('ledger row ' + $rows + ' has schema_version ' + $f[$iSchema]) }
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

        $dup = $f[$iDup]; $dupOf = $f[$iDupOf]
        if ($dup -ne '0' -and $dup -ne '1') { Fail ('ledger row ' + $rid + ' has duplicate_occurrence=' + $dup) }
        if (($dup -eq '1') -ne ($dupOf.Length -gt 0)) { Fail ('ledger row ' + $rid + ' duplicate_occurrence does not agree with duplicate_of') }
        if ($dup -eq '1') { $duplicateRows++; [void]$dupOfSet.Add($dupOf) }

        $naReason = $f[$iNaReason]
        if (!$isNonGap) {
            $rowSize = [int64]$f[$iSize]
            $naPath = $f[$iPath]
            if ($rid -eq 'gap:0x00000200') {
                if ($naReason -ne $NaReasonDsi -or $naPath -ne 'unreferenced/0x00000200..0x00004000' -or $rowSize -ne 15872) { Fail ('ledger gap row ' + $rid + ' is not the proven DSi extended-header row (reason=[' + $naReason + '] path=' + $naPath + ' size=' + $rowSize + ')') }
                $countNaDsi++
            } elseif ($rid -eq 'gap:0x0F5F7C3C') {
                if ($naReason -ne $NaReasonTail -or $naPath -ne 'unreferenced/0x0F5F7C3C..0x10000000' -or $rowSize -ne 10519492) { Fail ('ledger gap row ' + $rid + ' is not the proven ROM tail row (reason=[' + $naReason + '] path=' + $naPath + ' size=' + $rowSize + ')') }
                $countNaTail++
            } else {
                $gm = [regex]::Match($naPath, '^unreferenced/0x([0-9A-F]{8})\.\.0x([0-9A-F]{8})$')
                if (!$gm.Success) { Fail ('ledger gap row ' + $rid + ' has an unexpected original_path ' + $naPath) }
                $gStart = [Convert]::ToInt64($gm.Groups[1].Value, 16)
                $gEnd = [Convert]::ToInt64($gm.Groups[2].Value, 16)
                if ($naReason -ne $NaReasonPadding -or $gEnd - $gStart -ne $rowSize -or ($gEnd % 512) -ne 0 -or $rowSize -lt 4 -or $rowSize -gt 508) { Fail ('ledger gap row ' + $rid + ' is not proven erased-0xFF alignment padding (reason=[' + $naReason + '] path=' + $naPath + ' size=' + $rowSize + ')') }
                $countNaPadding++
            }
        } elseif ($naReason.Length -ne 0) {
            $naPath = $f[$iPath].Replace('\', '/')
            if ($naReason -eq $NaReasonSvn -and $fam -eq 'unknown' -and $naPath -match '\.svn(/|$)') { $countNaSvn++ }
            else { Fail ('ledger non-gap row ' + $rid + ' has a non-empty not_applicable_reason') }
        }
        if ($f[$iDiscovery] -ne 'yes') { Fail ('ledger row ' + $rid + ' discovery is not yes') }
        if ($f[$iSourceBytes] -ne 'yes' -and $f[$iSourceBytes] -ne 'no') { Fail ('ledger row ' + $rid + ' source_bytes_resolved is invalid') }
        $classVal = $f[$iClass]; $classStatus = $f[$iClassStatus]
        if (!$isNonGap) {
            if ($classStatus -ne 'gap' -or $classVal -ne 'not_applicable') { Fail ('ledger gap row ' + $rid + ' classification/status is not not_applicable/gap') }
            $classGap++
        } else {
            if ($classStatus -eq 'identified') { if ($classVal -ne 'yes') { Fail ('ledger row ' + $rid + ' identified classification is not yes') }; $classIdentified++ }
            elseif ($classStatus -eq 'probable') { if ($classVal -ne 'yes') { Fail ('ledger row ' + $rid + ' probable classification is not yes') }; $classProbable++ }
            elseif ($classStatus -eq 'unknown') { if ($classVal -ne 'no') { Fail ('ledger row ' + $rid + ' unknown classification is not no') }; $classUnknown++ }
            else { Fail ('ledger row ' + $rid + ' has invalid classification_status ' + $classStatus) }
        }
        if ($f[$iRouting] -ne 'yes') { Fail ('ledger row ' + $rid + ' routing is not yes') }

        $rawVal = $f[$iRaw]; $rawHashVal = $f[$iRawHash]; $hashVal = $f[$iHash]
        if ($rawVal -ne 'yes' -and $rawVal -ne 'no' -and $rawVal -ne 'not_measured') { Fail ('ledger row ' + $rid + ' raw_export has invalid status ' + $rawVal) }
        if ($rawHashVal -ne 'yes' -and $rawHashVal -ne 'no' -and $rawHashVal -ne 'not_measured') { Fail ('ledger row ' + $rid + ' raw_export_hash_match has invalid status ' + $rawHashVal) }
        if ($rawVal -eq 'yes' -and $rawHashVal -ne 'yes') { Fail ('ledger row ' + $rid + ' raw_export=yes but raw_export_hash_match is not yes') }
        if ($rawVal -eq 'no' -and $rawHashVal -ne 'no') { Fail ('ledger row ' + $rid + ' raw_export=no but raw_export_hash_match is not no') }
        if ($rawVal -eq 'not_measured' -and $rawHashVal -ne 'not_measured') { Fail ('ledger row ' + $rid + ' raw_export=not_measured but raw_export_hash_match is not not_measured') }
        if ($rawHashVal -eq 'yes' -and $hashVal -ne 'yes') { Fail ('ledger row ' + $rid + ' raw_export_hash_match=yes but hash_verification is not yes') }
        if ($hashVal -ne 'yes' -and $hashVal -ne 'no' -and $hashVal -ne 'not_measured') { Fail ('ledger row ' + $rid + ' hash_verification has invalid status ' + $hashVal) }
        $previewVal = $f[$iPreview]; $previewFamilyVal = $f[$iPreviewFamily]; $convVal = $f[$iConverted]
        foreach ($pair in @(@('preview', $previewVal), @('preview_family_run', $previewFamilyVal), @('converted_export', $convVal))) {
            if ($pair[1] -ne 'yes' -and $pair[1] -ne 'no' -and $pair[1] -ne 'not_measured') { Fail ('ledger row ' + $rid + ' ' + $pair[0] + ' has invalid status ' + $pair[1]) }
        }
        $commonVal = $f[$iCommon]
        if ($commonVal -ne 'yes' -and $commonVal -ne 'no' -and $commonVal -ne 'not_run' -and $commonVal -ne 'not_applicable') { Fail ('ledger row ' + $rid + ' converted_export_common_format has invalid status ' + $commonVal) }
        $commonCounts[$commonVal] = [int]$commonCounts[$commonVal] + 1
        if ($isNonGap) { $commonNonGap[$commonVal] = [int]$commonNonGap[$commonVal] + 1 }
        if ($fam -eq 'unreferenced' -and $commonVal -ne 'not_applicable') { Fail ('ledger gap row ' + $rid + ' converted_export_common_format is not not_applicable') }
        if (($fam -eq 'map' -or $fam -eq 'font') -and $commonVal -eq 'not_run') { Fail ('ledger row ' + $rid + ' ' + $fam + ' converted_export_common_format is still not_run') }
        if (($fam -eq 'map' -or $fam -eq 'font') -and $commonVal -ne 'yes' -and $commonVal -ne 'no') { Fail ('ledger row ' + $rid + ' ' + $fam + ' converted_export_common_format is not yes/no') }
        if ($fam -eq 'package') {
            $commonPackageRows++
            if ($previewVal -eq 'yes') { $commonPackagePreviewYes++ }
            if (!$packageProof.ContainsKey($rid)) { Fail ('ledger row ' + $rid + ' package row has no package common-format proof row') }
            if ($commonVal -eq 'yes') {
                $commonPackageYes++
                $proof = $packageProof[$rid]
                if ($proof.Status -ne 'pass' -or $proof.ZipReader -ne 'pass' -or $proof.SevenZip -ne 'pass' -or $proof.ChildHashes -ne 'pass') { Fail ('ledger row ' + $rid + ' package converted_export_common_format=yes but its proof row is not pass') }
            } elseif ($commonVal -eq 'no') {
                $commonPackageNo++
                if ($packageProof[$rid].Status -ne 'refused') { Fail ('ledger row ' + $rid + ' package converted_export_common_format=no but its proof row is not refused') }
            }
        }
        $guiVal = $f[$iGui]
        if ($guiVal -ne 'yes' -and $guiVal -ne 'no' -and $guiVal -ne 'not_verified') { Fail ('ledger row ' + $rid + ' gui_verification has invalid status ' + $guiVal) }
        $failureVal = $f[$iFailure]; $failureReason = $f[$iReason]
        if ($failureVal -eq 'yes') {
            $failureYesRows++
            if ([string]::IsNullOrWhiteSpace($failureReason)) { Fail ('ledger row ' + $rid + ' failure=yes but failure_reason is empty') }
        } elseif ($failureVal -eq 'not_applicable') {
            if ($failureReason.Length -gt 0) { Fail ('ledger row ' + $rid + ' failure=not_applicable but failure_reason is not empty') }
        } else { Fail ('ledger row ' + $rid + ' has invalid failure status ' + $failureVal) }
        for ($pi = 0; $pi -lt $ProofNames.Count; $pi++) {
            $pn = $ProofNames[$pi]
            $proofVal = $f[$iProof[$pi]]
            if ($ProofAllowed[$pn] -notcontains $proofVal) { Fail ('ledger row ' + $rid + ' proof_' + $pn + ' has invalid status ' + $proofVal) }
            if ($previewVal -eq 'no' -and ($proofVal -eq 'yes' -or $proofVal -eq 'partial')) { Fail ('ledger row ' + $rid + ' preview=no but proof_' + $pn + ' is ' + $proofVal) }
            if (!$isNonGap -and $proofVal -ne 'not_applicable') { Fail ('ledger row ' + $rid + ' is a gap row but proof_' + $pn + ' is ' + $proofVal) }
            $pidx = $pi * 6 + $ProofStatusIndex[$proofVal]
            $proofCountAll[$pidx] = $proofCountAll[$pidx] + 1
            if ($isNonGap) { $proofCountNg[$pidx] = $proofCountNg[$pidx] + 1 }
        }
        $psVal = $f[$iPreviewState]; $pxVal = $f[$iPixelState]; $puVal = $f[$iPreviewUnit]; $puidVal = $f[$iPreviewUnitId]
        if ($PreviewStateNames -notcontains $psVal) { Fail ('ledger row ' + $rid + ' preview_state has invalid status ' + $psVal) }
        if ($PixelStateNames -notcontains $pxVal) { Fail ('ledger row ' + $rid + ' pixel_state has invalid status ' + $pxVal) }
        if ($puVal -ne 'occurrence' -and $puVal -ne 'assembled_area') { Fail ('ledger row ' + $rid + ' preview_unit has invalid value ' + $puVal) }
        if ([string]::IsNullOrWhiteSpace($puidVal)) { Fail ('ledger row ' + $rid + ' has an empty preview_unit_id') }
        if (!$isNonGap) {
            if ($psVal -ne 'gap_not_applicable' -or $pxVal -ne 'not_applicable') { Fail ('ledger gap row ' + $rid + ' preview_state/pixel_state is not gap_not_applicable/not_applicable') }
        } else {
            if ($previewVal -eq 'yes' -and $PreviewRenderStates -notcontains $psVal) { Fail ('ledger row ' + $rid + ' preview=yes but preview_state=' + $psVal + ' is not a render') }
            if (($psVal -eq 'blank_png' -or $psVal -eq 'empty_geometry' -or $psVal -eq 'refused_named') -and $previewVal -eq 'yes') { Fail ('ledger row ' + $rid + ' preview=yes but preview_state=' + $psVal + ' never counts as a render') }
            if (($pxVal -eq 'blank_transparent' -or $pxVal -eq 'blank_flat_colour') -and $previewVal -eq 'yes') { Fail ('ledger row ' + $rid + ' preview=yes but pixel_state=' + $pxVal + ' is blank') }
        }
        $previewStateCountAll[$psVal] = [int]$previewStateCountAll[$psVal] + 1
        if ($isNonGap) { $previewStateCountNg[$psVal] = [int]$previewStateCountNg[$psVal] + 1 }
        $proofGeoVal = $f[$iProof[1]]; $proofMatVal = $f[$iProof[2]]
        if ($f[$col['format']] -eq 'BCFG' -and $previewVal -eq 'yes' -and $psVal -eq 'reader_partial') {
            $bcfgNameTables++
            if ($f[$iRefs] -match '(^|;)preview-agent2-scoped(;|$)') { $scopedBcfgNameTables++ }
            if ($f[$iProof[0]] -ne 'partial' -or (!$legacyBcfg -and $proofGeoVal -ne 'no')) {
                Fail ('BCFG name table ' + $rid + ' requires partial reader evidence and no visible geometry')
            }
        }
        $expectedSection8 = @()
        if (!$isNonGap) { $expectedSection8 = @('not_applicable','not_applicable','not_applicable','not_applicable','not_applicable','not_applicable') }
        else {
            $expGeometry = if ($proofGeoVal -eq 'yes') { 'yes' } else { 'not_run' }
            $expTextured = if ($proofMatVal -eq 'yes' -and $pxVal -eq 'rendered' -and $psVal -eq 'rendered_textured') { 'yes' } elseif ($proofMatVal -eq 'no') { 'no' } else { 'not_verified' }
            $expIndependent = if ($hashVal -eq 'yes' -and $rawVal -eq 'yes' -and $rawHashVal -eq 'yes') { 'yes' } elseif ($hashVal -eq 'no') { 'no' } else { 'not_run' }
            $expectedSection8 = @($expGeometry, $expTextured, 'not_run', 'not_run', 'not_run', $expIndependent)
        }
        for ($si8 = 0; $si8 -lt $Section8Names.Count; $si8++) {
            $sv8 = $f[$iSection8[$si8]]
            if ($Section8Values -notcontains $sv8) { Fail ('ledger row ' + $rid + ' ' + $Section8Names[$si8] + ' has invalid status ' + $sv8) }
            if ($sv8 -ne $expectedSection8[$si8]) { Fail ('ledger row ' + $rid + ' ' + $Section8Names[$si8] + ' is ' + $sv8 + ', expected ' + $expectedSection8[$si8]) }
            $sidx8 = $si8 * 5 + $Section8Index[$sv8]
            $section8CountAll[$sidx8] = $section8CountAll[$sidx8] + 1
            if ($isNonGap) { $section8CountNg[$sidx8] = $section8CountNg[$sidx8] + 1 }
        }
        # A failure is a recorded reason, not a capability to preserve. Every unresolved operation
        # (raw, preview or converted export refused, or a failed hash check) must carry its reason.
        $unresolvedOperation = ($rawVal -eq 'no' -or $previewVal -eq 'no' -or $convVal -eq 'no' -or $rawHashVal -eq 'no' -or $hashVal -eq 'no')
        if ($unresolvedOperation) {
            $unresolvedOperationRows++
            if ($failureVal -ne 'yes' -or [string]::IsNullOrWhiteSpace($failureReason)) {
                Fail ('ledger row ' + $rid + ' has an unresolved operation with no recorded failure reason')
            }
        }
        if ([string]::IsNullOrWhiteSpace($f[$iRefs])) { Fail ('ledger row ' + $rid + ' has empty evidence_refs') }

        if (!$famData.ContainsKey($fam)) {
            $famData[$fam] = @{
                rows = 0; ng = 0
                hashes = New-Object 'System.Collections.Generic.HashSet[string]'
                ngHashes = New-Object 'System.Collections.Generic.HashSet[string]'
                viewer = 0; generic = 0; noPanel = 0
                capsAll = New-Object 'int[]' ($CapCount * 5)
                capsNg = New-Object 'int[]' ($CapCount * 5)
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

        [void]$allHashes.Add($sha)
        if ($isNonGap) { [void]$nonGapHashes.Add($sha) }
        if ($fam -eq 'texture-member') {
            $texLedgerRows[$rid] = @{ Common = $f[$iCommon]; Sha = $sha; Reason = $f[$iReason]; Failure = $f[$iFailure]; Preview = $f[$iPreview] }
        }

        for ($ci = 0; $ci -lt $CapCount; $ci++) {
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
if ($routeTargets.Count -ne $ExpectedRouteTargets) { Fail ('route destination target count ' + $routeTargets.Count + ' does not match 22') }
if ($classIdentified -ne $ExpectedIdentified -or $classProbable -ne $ExpectedProbable -or $classUnknown -ne $ExpectedUnknownNonGap -or $classGap -ne $ExpectedGapClassification) { Fail ('classification counts ' + $classIdentified + '/' + $classProbable + '/' + $classUnknown + '/' + $classGap + ' do not match expected') }
if ($countNaPadding -ne $ExpectedNaPadding -or $countNaTail -ne $ExpectedNaTail -or $countNaDsi -ne $ExpectedNaDsi -or $countNaSvn -ne $ExpectedNaSvn) { Fail ('not-applicable reasons padding/tail/dsi/svn ' + $countNaPadding + '/' + $countNaTail + '/' + $countNaDsi + '/' + $countNaSvn + ' do not match 7,461/1/1/265') }

# ------------------------------------------------------------ summary capability check

for ($ci = 0; $ci -lt $CapCount; $ci++) {
    $name = $CapNames[$ci]
    $cap = $capMap[$name]
    if ($null -eq $cap) { Fail ('summary.Capabilities is missing ' + $name) }
    Assert-CapabilityCounts $cap $ci ''
    # failure is a recorded unresolved-operation reason, not a capability. A resolution lowers its
    # yes count and must pass; missing reasons and new regressions are checked per resource ID.
    if ($name -ne 'failure') {
        if ([int]$cap.YesAllRows -lt [int]$BaselineMinYesAll[$name]) { Fail ('BASELINE REGRESSION: ' + $name + ' all-row yes ' + $cap.YesAllRows + ' is below baseline minimum ' + $BaselineMinYesAll[$name]) }
        if ([int]$cap.YesNonGapRows -lt [int]$BaselineMinYesNonGap[$name]) { Fail ('BASELINE REGRESSION: ' + $name + ' non-gap yes ' + $cap.YesNonGapRows + ' is below baseline minimum ' + $BaselineMinYesNonGap[$name]) }
    }
}

# ------------------------------------------------------------ proof type check

$coverage = Read-DqixCoverageClassification $LedgerPath (Get-DqixPlaceholderEvidence $RepoRoot)
if (($coverage | ConvertTo-Json -Depth 16 -Compress) -cne ($summary.CoverageClassification | ConvertTo-Json -Depth 16 -Compress)) {
    Fail 'summary classification differs from the classified ledger'
}
if ($coverage.Identity.alignment_padding -ne 7461 -or $coverage.Identity.erased_rom_tail -ne 1 -or
    $coverage.Identity.extended_header_metadata -ne 1 -or $coverage.Identity.empty_placeholder -ne 250 -or
    $coverage.TextureMembers.rows -ne 5609 -or $coverage.TextureMembers.preview_refused -ne 409 -or
    $coverage.TextureMembers.common_export_refused -ne 404 -or $coverage.TextureMembers.export_refused_preview_pass -ne 2 -or
    $coverage.TextureMembers.revoked_blank -ne 7) { Fail 'coverage classification differs from the accepted proof pack' }
if ($coverage.ApplicableConvertedExport.yes -ne 93970 -or $coverage.ApplicableConvertedExport.no -ne 2348 -or $coverage.ApplicableConvertedExport.not_run -ne 0 -or $coverage.ApplicableConvertedExport.not_applicable -ne 7713) {
    Fail ('applicable converted export counts ' + $coverage.ApplicableConvertedExport.yes + '/' + $coverage.ApplicableConvertedExport.no + '/' + $coverage.ApplicableConvertedExport.not_run + '/' + $coverage.ApplicableConvertedExport.not_applicable + ' do not match 93970/2348/0/7713')
}
if (($coverage.InventoryRows - $coverage.ApplicableConvertedExport.not_applicable) -ne 96318) { Fail ('applicable converted export denominator ' + ($coverage.InventoryRows - $coverage.ApplicableConvertedExport.not_applicable) + ' is not 96,318') }

if ($null -eq $summary.ProofTypes) { Fail 'summary is missing ProofTypes' }
$pt = $summary.ProofTypes
if ($legacyBcfg) {
    Write-Warning 'Snapshot 1c29512 includes 126 BCFG name tables in visible geometry. Corrected total: 26916.'
} elseif ($pt.BcfgNameTables -ne $bcfgNameTables -or $pt.PartialScopeBcfgNameTables -ne $scopedBcfgNameTables) {
    Fail 'summary BCFG name-table totals differ from the ledger'
}
if (@($pt.Columns).Count -ne $ProofColumns.Count) { Fail 'summary ProofTypes.Columns does not list 5 proof columns' }
for ($pi = 0; $pi -lt $ProofColumns.Count; $pi++) {
    if ([string]@($pt.Columns)[$pi] -ne $ProofColumns[$pi]) { Fail ('summary ProofTypes.Columns entry ' + $pi + ' is not ' + $ProofColumns[$pi]) }
}
for ($pi = 0; $pi -lt $ProofNames.Count; $pi++) {
    $pn = $ProofNames[$pi]
    $allProp = $pt.CountsAllRows.PSObject.Properties[$pn]
    $ngProp = $pt.CountsNonGapRows.PSObject.Properties[$pn]
    if ($null -eq $allProp -or $null -eq $ngProp) { Fail ('summary ProofTypes is missing counts for ' + $pn) }
    for ($si = 0; $si -lt 6; $si++) {
        $sv = $ProofStatusValues[$si]
        $aProp = $allProp.Value.PSObject.Properties[$sv]
        $nProp = $ngProp.Value.PSObject.Properties[$sv]
        if ($null -eq $aProp -or $null -eq $nProp) { Fail ('summary ProofTypes ' + $pn + ' is missing status ' + $sv) }
        $expAll = [int]$proofCountAll[$pi * 6 + $si]
        $expNg = [int]$proofCountNg[$pi * 6 + $si]
        if ([int]$aProp.Value -ne $expAll) { Fail ('summary ProofTypes all-row ' + $pn + ' ' + $sv + ' count ' + $aProp.Value + ' does not match recomputed ' + $expAll) }
        if ([int]$nProp.Value -ne $expNg) { Fail ('summary ProofTypes non-gap ' + $pn + ' ' + $sv + ' count ' + $nProp.Value + ' does not match recomputed ' + $expNg) }
    }
}
$ppcProp = $pt.PSObject.Properties['PreviewPassCounts']
if ($null -eq $ppcProp) { Fail 'summary ProofTypes is missing PreviewPassCounts' }
$prevCap = $capMap['preview']
if ([int]$ppcProp.Value.CurrentYesAllRows -ne [int]$prevCap.YesAllRows) { Fail 'summary ProofTypes.PreviewPassCounts.CurrentYesAllRows does not match the preview capability yes count' }
if ([int]$ppcProp.Value.CurrentYesNonGapRows -ne [int]$prevCap.YesNonGapRows) { Fail 'summary ProofTypes.PreviewPassCounts.CurrentYesNonGapRows does not match the preview capability non-gap yes count' }

# ------------------------------------------------------------ section 8 preview-state and capability check

if ($null -eq $summary.CapabilityDefinitions) { Fail 'summary is missing CapabilityDefinitions' }
$cd = $summary.CapabilityDefinitions
if ([string]$cd.Document -ne 'docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md') { Fail 'summary CapabilityDefinitions.Document is not the definitions document' }
$expectedNewColumns = @('preview_state','pixel_state','preview_unit','preview_unit_id','geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification')
if (@($cd.Columns).Count -ne $expectedNewColumns.Count) { Fail 'summary CapabilityDefinitions.Columns does not list 10 new columns' }
for ($ci8 = 0; $ci8 -lt $expectedNewColumns.Count; $ci8++) {
    if ([string]@($cd.Columns)[$ci8] -ne $expectedNewColumns[$ci8]) { Fail ('summary CapabilityDefinitions.Columns entry ' + $ci8 + ' is not ' + $expectedNewColumns[$ci8]) }
}
if (@($cd.PreviewState.RenderStates).Count -ne 5 -or @($cd.PreviewState.NonRenderStates).Count -ne 2) { Fail 'summary CapabilityDefinitions.PreviewState state sets do not match' }
foreach ($psn in $PreviewStateNames) {
    $paProp = $cd.PreviewState.CountsAllRows.PSObject.Properties[$psn]
    $pnProp = $cd.PreviewState.CountsNonGapRows.PSObject.Properties[$psn]
    if ($null -eq $paProp -or $null -eq $pnProp) { Fail ('summary CapabilityDefinitions.PreviewState is missing ' + $psn) }
    if ([int]$paProp.Value -ne [int]$previewStateCountAll[$psn]) { Fail ('summary preview_state all-row ' + $psn + ' count does not match recomputed ledger') }
    if ([int]$pnProp.Value -ne [int]$previewStateCountNg[$psn]) { Fail ('summary preview_state non-gap ' + $psn + ' count does not match recomputed ledger') }
}
if (@($cd.Capabilities).Count -ne $Section8Names.Count) { Fail 'summary CapabilityDefinitions.Capabilities does not list 6 capabilities' }
for ($si8 = 0; $si8 -lt $Section8Names.Count; $si8++) {
    $c8 = @($cd.Capabilities)[$si8]
    if ([string]$c8.Name -ne $Section8Names[$si8]) { Fail ('summary CapabilityDefinitions.Capabilities entry ' + $si8 + ' is not ' + $Section8Names[$si8]) }
    foreach ($sv8 in $Section8Values) {
        $a8 = $c8.CountsAllRows.PSObject.Properties[$sv8]
        $n8 = $c8.CountsNonGapRows.PSObject.Properties[$sv8]
        if ($null -eq $a8 -or $null -eq $n8) { Fail ('summary section8 capability ' + $Section8Names[$si8] + ' is missing ' + $sv8) }
        $expA8 = [int]$section8CountAll[$si8 * 5 + $Section8Index[$sv8]]
        $expN8 = [int]$section8CountNg[$si8 * 5 + $Section8Index[$sv8]]
        if ([int]$a8.Value -ne $expA8) { Fail ('summary section8 all-row ' + $Section8Names[$si8] + ' ' + $sv8 + ' count does not match recomputed ledger') }
        if ([int]$n8.Value -ne $expN8) { Fail ('summary section8 non-gap ' + $Section8Names[$si8] + ' ' + $sv8 + ' count does not match recomputed ledger') }
    }
    if ([int]$c8.YesAllRows -ne [int]$section8CountAll[$si8 * 5]) { Fail ('summary section8 ' + $Section8Names[$si8] + ' YesAllRows does not match ledger') }
    if ([int]$c8.YesNonGapRows -ne [int]$section8CountNg[$si8 * 5]) { Fail ('summary section8 ' + $Section8Names[$si8] + ' YesNonGapRows does not match ledger') }
}

# ------------------------------------------------------------ converted export common-format check

if ($null -eq $summary.ConvertedExportCommonFormat) { Fail 'summary is missing ConvertedExportCommonFormat' }
$cf = $summary.ConvertedExportCommonFormat
if ([string]$cf.Column -ne 'converted_export_common_format') { Fail 'summary ConvertedExportCommonFormat.Column is not converted_export_common_format' }
foreach ($v in @('yes','no','not_run','not_applicable')) {
    if ([int]$cf.CountsAllRows.$v -ne [int]$commonCounts[$v]) { Fail ('summary ConvertedExportCommonFormat all-row ' + $v + ' count ' + $cf.CountsAllRows.$v + ' does not match recomputed ' + $commonCounts[$v]) }
    if ([int]$cf.CountsNonGapRows.$v -ne [int]$commonNonGap[$v]) { Fail ('summary ConvertedExportCommonFormat non-gap ' + $v + ' count ' + $cf.CountsNonGapRows.$v + ' does not match recomputed ' + $commonNonGap[$v]) }
}
if ([int]$commonCounts['yes'] -ne 93970 -or [int]$commonCounts['no'] -ne 2598 -or [int]$commonCounts['not_run'] -ne 0 -or [int]$commonCounts['not_applicable'] -ne 7463) {
    Fail ('ledger converted_export_common_format all-row counts ' + $commonCounts['yes'] + '/' + $commonCounts['no'] + '/' + $commonCounts['not_run'] + '/' + $commonCounts['not_applicable'] + ' do not match 93970/2598/0/7463')
}
if ($packageProof.Count -ne $commonPackageRows) { Fail ('package proof rows ' + $packageProof.Count + ' do not match ledger package rows ' + $commonPackageRows) }
if ($commonPackageYes -ne 8191 -or $commonPackageNo -ne 2) { Fail ('ledger package converted export yes/no ' + $commonPackageYes + '/' + $commonPackageNo + ', expected 8191/2') }
if ([int]$cf.Package.Rows -ne $commonPackageRows) { Fail 'summary ConvertedExportCommonFormat.Package.Rows does not match ledger' }
if ([int]$cf.Package.PreviewYes -ne $commonPackagePreviewYes) { Fail 'summary ConvertedExportCommonFormat.Package.PreviewYes does not match ledger' }
if ([int]$cf.Package.ConvertedExportYes -ne $commonPackageYes) { Fail 'summary ConvertedExportCommonFormat.Package.ConvertedExportYes does not match ledger' }
if ([int]$cf.Package.PreviewPassingWithoutConvertedExport -ne 0) { Fail 'summary ConvertedExportCommonFormat.Package.PreviewPassingWithoutConvertedExport is not 0' }

# ------------------------------------------------------------ texture-member converted-export reconciliation (2026-12-28)

$trProp = $cf.PSObject.Properties['TextureMemberReconciliation']
if ($null -eq $trProp) { Fail 'summary ConvertedExportCommonFormat is missing TextureMemberReconciliation' }
$tr = $trProp.Value
if ([string]$tr.Scope -notmatch 'texture-member only') { Fail 'texture-member reconciliation does not state texture-member-only scope' }
if ([string]$tr.FreshManifest -ne 'docs/workbench/export-texture-member-converted-export-manifest-2026-12-28.tsv' -or [string]$tr.CommonFormatManifest -ne 'docs/workbench/export-texture-member-common-format-manifest-2026-12-28.tsv' -or [string]$tr.PreviousManifest -ne 'docs/workbench/export-texture-member-converted-export-manifest-2026-12-27.tsv' -or [string]$tr.OldManifest -ne 'docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv') { Fail 'texture-member reconciliation manifest paths are not canonical' }
if ([int]$tr.Rows -ne 5609 -or [int]$tr.FreshConverted -ne 5205 -or [int]$tr.FreshRefused -ne 404 -or [int]$tr.PreviousConverted -ne 4683 -or [int]$tr.PreviousRefused -ne 926 -or [int]$tr.PreviousRefusedNowConverted -ne 522 -or [int]$tr.PreviousPassNowRefused -ne 0 -or [int]$tr.PreviousRefusedStillRefused -ne 404 -or [int]$tr.PreviousPassStillConverted -ne 4683 -or [int]$tr.OldConverted -ne 4820 -or [int]$tr.OldRefused -ne 789 -or [int]$tr.OldRefusedNowConverted -ne 387 -or [int]$tr.OldPassNowRefused -ne 2 -or [int]$tr.OldRefusedStillRefused -ne 402 -or [int]$tr.OldPassStillConverted -ne 4818) { Fail 'texture-member reconciliation summary counts do not match the fresh audit' }
if ([int]$tr.CommonFormat.Rows -ne 5609 -or [int]$tr.CommonFormat.Converted -ne 5205 -or [int]$tr.CommonFormat.Refused -ne 404 -or [int]$tr.CommonFormat.PngPass -ne 1427 -or [int]$tr.CommonFormat.CsvPass -ne 3778 -or [int]$tr.CommonFormat.CsvPngPass -ne 0 -or [bool]$tr.CommonFormat.MatchesConvertedManifest -ne $true) { Fail 'texture-member common-format reconciliation summary counts do not match 5609/5205/404/1427 png/3778 csv/0 csv+png' }
if (@($tr.FreshRefusals).Count -ne 8 -or [int]@($tr.FreshRefusals)[0].Rows -ne 81 -or [int]@($tr.FreshRefusals)[1].Rows -ne 146 -or [int]@($tr.FreshRefusals)[2].Rows -ne 52 -or [int]@($tr.FreshRefusals)[3].Rows -ne 15 -or [int]@($tr.FreshRefusals)[4].Rows -ne 86 -or [int]@($tr.FreshRefusals)[5].Rows -ne 14 -or [int]@($tr.FreshRefusals)[6].Rows -ne 10 -or [int]@($tr.FreshRefusals)[7].Rows -ne 0) { Fail 'texture-member fresh refusal summary causes do not match 81/146/52/15/86/14/10/0' }
if (@($tr.EmptyCauses).Count -ne 1 -or ([string]@($tr.EmptyCauses)[0]).IndexOf('no confirmed converted export route', [StringComparison]::Ordinal) -lt 0 -or @($tr.NewCauses).Count -ne 0) { Fail 'texture-member empty/new cause summary does not match no confirmed converted export route empty / no new causes' }
if (@($tr.PreviousGroups).Count -ne 8 -or [int]@($tr.PreviousGroups)[0].PreviousRows -ne 81 -or [int]@($tr.PreviousGroups)[1].PreviousRows -ne 146 -or [int]@($tr.PreviousGroups)[2].PreviousRows -ne 52 -or [int]@($tr.PreviousGroups)[3].PreviousRows -ne 15 -or [int]@($tr.PreviousGroups)[4].PreviousRows -ne 99 -or [int]@($tr.PreviousGroups)[4].FreshConverted -ne 13 -or [int]@($tr.PreviousGroups)[5].PreviousRows -ne 14 -or [int]@($tr.PreviousGroups)[6].PreviousRows -ne 10 -or [int]@($tr.PreviousGroups)[7].PreviousRows -ne 509 -or [int]@($tr.PreviousGroups)[7].FreshConverted -ne 509) { Fail 'texture-member 2026-12-27 group reconciliation summary does not match the audit' }
if ([string]$tr.WhyDifferent -notmatch '5,205 / 404' -or [string]$tr.WhyDifferent -notmatch '4,683 / 926' -or [string]$tr.WhyDifferent -notmatch '4,820 / 789') { Fail 'texture-member reconciliation WhyDifferent does not name the 5,205/404, 4,683/926 and 4,820/789 totals' }
if ([int]$tr.Denominators.Inventory -ne 104031 -or [int]$tr.Denominators.HistoricalNonGap -ne 96568 -or [int]$tr.Denominators.ApplicableAssets -ne 96318 -or [int]$tr.Denominators.PlaceholdersNotApplicable -ne 250 -or [int]$tr.Denominators.RangesOutOfApplicable -ne 7463 -or [int]$tr.Denominators.TextureOccurrenceDenominator -ne 5609) { Fail 'texture-member reconciliation denominators differ from the documented denominators' }
$tmFamProp = $cf.Families.PSObject.Properties['texture-member']
if ($null -eq $tmFamProp) { Fail 'summary ConvertedExportCommonFormat families are missing texture-member' }
$tmFam = $tmFamProp.Value
if ([int]$tmFam.Rows -ne 5609 -or [int]$tmFam.Yes -ne 5205 -or [int]$tmFam.No -ne 404 -or [int]$tmFam.NotRun -ne 0 -or [int]$tmFam.NotApplicable -ne 0 -or [int]$tmFam.PreviewYes -ne 5200) { Fail 'summary ConvertedExportCommonFormat family texture-member does not match 5609 rows / 5205 yes / 404 no / 5200 preview yes' }
$texManifestPath = Join-Path $Workbench 'export-texture-member-converted-export-manifest-2026-12-28.tsv'
if (!(Test-Path -LiteralPath $texManifestPath -PathType Leaf)) { Fail 'texture-member converted-export manifest is missing' }
$texHeader = @([IO.File]::ReadAllLines($texManifestPath, [Text.Encoding]::UTF8)[0].TrimStart([char]0xFEFF).Split("`t"))
$texExpectedHeader = @('resource_id','family','original_path','format','name','status','converter','refusal_group','reason','old_status','old_refusal_group','content_sha256')
if (($texHeader -join ',') -cne ($texExpectedHeader -join ',')) { Fail 'texture-member converted-export manifest header does not match the expected 12 columns' }
$texRows = @(Import-Csv -LiteralPath $texManifestPath -Delimiter "`t")
if ($texRows.Count -ne 5609) { Fail ('texture-member converted-export manifest rows ' + $texRows.Count + ', expected 5609') }
$texPrevRows = @(Import-Csv -LiteralPath (Join-Path $Workbench 'export-texture-member-converted-export-manifest-2026-12-27.tsv') -Delimiter "`t")
$texPrevMap = @{}; $texPrevPass = 0; $texPrevRefused = 0
foreach ($pr in $texPrevRows) { $pst = [string]$pr.status; $pgrp = [string]$pr.refusal_group; if ($pst -eq 'pass') { $texPrevPass++ } elseif ($pst -eq 'refused') { $texPrevRefused++ }; $texPrevMap[[string]$pr.resource_id] = @{ Status = $pst; Group = $pgrp } }
if ($texPrevRows.Count -ne 5609 -or $texPrevPass -ne 4683 -or $texPrevRefused -ne 926) { Fail ('texture-member 2026-12-27 history manifest rows/pass/refused ' + $texPrevRows.Count + '/' + $texPrevPass + '/' + $texPrevRefused + ', expected 5609/4683/926') }
$texOldRows = @(Import-Csv -LiteralPath (Join-Path $Workbench 'export-texture-member-common-format-manifest-2026-12-23.tsv') -Delimiter "`t")
$texOldMap = @{}; $texOldPass = 0; $texOldRefused = 0
foreach ($orr in $texOldRows) { $ost2 = [string]$orr.status; $ogrp2 = [string]$orr.refusal_group; if ($ost2 -eq 'pass') { $texOldPass++ } elseif ($ost2 -eq 'refused') { $texOldRefused++ }; $texOldMap[[string]$orr.resource_id] = @{ Status = $ost2; Group = $ogrp2 } }
if ($texOldRows.Count -ne 5609 -or $texOldPass -ne 4820 -or $texOldRefused -ne 789) { Fail ('texture-member 2026-12-23 history manifest rows/pass/refused ' + $texOldRows.Count + '/' + $texOldPass + '/' + $texOldRefused + ', expected 5609/4820/789') }
$tmPass = 0; $tmRefused = 0; $tmSeen = @{}
$tmGroups = @{}; $tmFmtPass = @{}; $tmFmtRefused = @{}; $tmConverters = @{}
$tmPrevGroupPass = @{}; $tmPrevGroupRefused = @{}; $tmPrevPassRefusedFmt = @{}
$tmPrevPassPass = 0; $tmPrevPassRefused = 0; $tmPrevRefPass = 0; $tmPrevRefRefused = 0; $tmPrevGroupChanged = 0
$tmBaseGroupPass = @{}; $tmBaseGroupRefused = @{}; $tmBasePassRefusedFmt = @{}
$tmBasePassPass = 0; $tmBasePassRefused = 0; $tmBaseRefPass = 0; $tmBaseRefRefused = 0
foreach ($r in $texRows) {
    $rid = [string]$r.resource_id
    if ([string]::IsNullOrWhiteSpace($rid) -or $tmSeen.ContainsKey($rid)) { Fail ('texture-member converted-export manifest has an empty or duplicate resource_id: ' + $rid) }
    $tmSeen[$rid] = $true
    if (!$texLedgerRows.ContainsKey($rid)) { Fail ('texture-member converted-export manifest row is not a texture-member ledger row: ' + $rid) }
    $lr = $texLedgerRows[$rid]
    if ([string]$r.family -ne 'texture-member') { Fail ('texture-member converted-export manifest family is not texture-member: ' + $rid) }
    $fmt = [string]$r.format; $st = [string]$r.status; $conv = [string]$r.converter; $grp = [string]$r.refusal_group; $rsn = [string]$r.reason
    $ost = [string]$r.old_status; $og = [string]$r.old_refusal_group; $csha = [string]$r.content_sha256
    if (@('BCFG','BNCG','BNSC','NCGR','BNCL','NCLR') -notcontains $fmt) { Fail ('texture-member converted-export manifest has an unknown format for ' + $rid) }
    if ($st -eq 'pass') {
        if (@('bcfg-clips','bncg-tile','bnsc-screen','ncgr-cells','palette-swatch') -notcontains $conv) { Fail ('texture-member pass has unknown converter for ' + $rid) }
        if (!$tmConverters.ContainsKey($conv)) { $tmConverters[$conv] = 0 }
        $tmConverters[$conv] = [int]$tmConverters[$conv] + 1
        if ($grp.Length -ne 0 -or $rsn.Length -ne 0) { Fail ('texture-member pass has a refusal group or reason: ' + $rid) }
        if ($csha -notmatch '^[0-9a-f]{64}$' -or $csha -cne [string]$lr.Sha) { Fail ('texture-member pass content_sha256 does not equal the ledger content_sha256: ' + $rid) }
        if ([string]$lr.Common -ne 'yes') { Fail ('texture-member pass row is not converted_export_common_format=yes in the ledger: ' + $rid) }
        $tmPass++
        if (!$tmFmtPass.ContainsKey($fmt)) { $tmFmtPass[$fmt] = 0 }
        $tmFmtPass[$fmt] = [int]$tmFmtPass[$fmt] + 1
    } elseif ($st -eq 'refused') {
        if ($rsn.Length -eq 0) { Fail ('texture-member refusal has no reason: ' + $rid) }
        if ($csha.Length -ne 0) { Fail ('texture-member refusal has a content_sha256: ' + $rid) }
        $okG = $false
        if ($fmt -eq 'BNCG' -and ($grp -eq 'ambiguous palette bank binding' -or $grp -eq 'missing or ambiguous BNCL palette pairing') -and $conv -eq 'bncg-tile') { $okG = $true }
        if ($fmt -eq 'BNSC' -and ($grp -eq 'missing or ambiguous BNCL palette pairing' -or $grp -eq 'ambiguous tile-index fit' -or $grp -eq 'no fitting sibling BNCG tileset') -and $conv -eq 'bnsc-screen') { $okG = $true }
        if ($fmt -eq 'NCGR' -and ($grp -eq 'OBJ sprite pairing ambiguous or unproved' -or $grp -eq 'unsupported affine object' -or $grp -eq 'incomplete NCGR tile coverage') -and $conv -eq 'ncgr-cells') { $okG = $true }
        if (($fmt -eq 'BNCL' -or $fmt -eq 'NCLR') -and $grp -eq 'no confirmed converted export route' -and $conv.Length -eq 0) { $okG = $true }
        if (!$okG) { Fail ('texture-member refusal format/converter/group does not match the fresh cause table: ' + $rid) }
        if ([string]$lr.Common -ne 'no') { Fail ('texture-member refused row is not converted_export_common_format=no in the ledger: ' + $rid) }
        if ([string]$lr.Failure -ne 'yes' -or ([string]$lr.Reason).IndexOf($rsn, [StringComparison]::Ordinal) -lt 0) { Fail ('texture-member refused row failure_reason does not contain the manifest cause: ' + $rid) }
        $tmRefused++
        if (!$tmGroups.ContainsKey($grp)) { $tmGroups[$grp] = 0 }
        $tmGroups[$grp] = [int]$tmGroups[$grp] + 1
        if (!$tmFmtRefused.ContainsKey($fmt)) { $tmFmtRefused[$fmt] = 0 }
        $tmFmtRefused[$fmt] = [int]$tmFmtRefused[$fmt] + 1
    } else { Fail ('texture-member converted-export manifest has an unknown status for ' + $rid) }
    if (!$texPrevMap.ContainsKey($rid)) { Fail ('texture-member converted-export manifest row is missing from the 2026-12-27 manifest: ' + $rid) }
    if ([string]$texPrevMap[$rid].Status -ne $ost -or [string]$texPrevMap[$rid].Group -ne $og) { Fail ('texture-member converted-export manifest old_status/old_refusal_group does not match the 2026-12-27 manifest for ' + $rid) }
    if ($ost -eq 'pass') {
        if ($og.Length -ne 0) { Fail ('texture-member old pass row has an old_refusal_group: ' + $rid) }
        if ($st -eq 'pass') { $tmPrevPassPass++ } else {
            $tmPrevPassRefused++
            if (!$tmPrevPassRefusedFmt.ContainsKey($fmt)) { $tmPrevPassRefusedFmt[$fmt] = 0 }
            $tmPrevPassRefusedFmt[$fmt] = [int]$tmPrevPassRefusedFmt[$fmt] + 1
        }
    } elseif ($ost -eq 'refused') {
        if (@('ambiguous palette bank binding','missing or ambiguous BNCL palette pairing','ambiguous tile-index fit','no fitting sibling BNCG tileset','OBJ sprite pairing ambiguous or unproved','unsupported affine object','incomplete NCGR tile coverage','no confirmed converted export route') -notcontains $og) { Fail ('texture-member old refusal row has an unknown old_refusal_group: ' + $rid) }
        if ($st -eq 'pass') {
            $tmPrevRefPass++
            if (!$tmPrevGroupPass.ContainsKey($og)) { $tmPrevGroupPass[$og] = 0 }
            $tmPrevGroupPass[$og] = [int]$tmPrevGroupPass[$og] + 1
        } else {
            $tmPrevRefRefused++
            if (!$tmPrevGroupRefused.ContainsKey($og)) { $tmPrevGroupRefused[$og] = 0 }
            $tmPrevGroupRefused[$og] = [int]$tmPrevGroupRefused[$og] + 1
            if ($og -ne $grp) { $tmPrevGroupChanged++ }
        }
    } else { Fail ('texture-member converted-export manifest has an unknown old_status for ' + $rid) }
    if (!$texOldMap.ContainsKey($rid)) { Fail ('texture-member converted-export manifest row is missing from the 2026-12-23 manifest: ' + $rid) }
    $baseSt = [string]$texOldMap[$rid].Status; $baseGrp = [string]$texOldMap[$rid].Group
    if ($baseSt -eq 'pass') {
        if ($st -eq 'pass') { $tmBasePassPass++ } else {
            $tmBasePassRefused++
            if (!$tmBasePassRefusedFmt.ContainsKey($fmt)) { $tmBasePassRefusedFmt[$fmt] = 0 }
            $tmBasePassRefusedFmt[$fmt] = [int]$tmBasePassRefusedFmt[$fmt] + 1
        }
    } else {
        if ($st -eq 'pass') {
            $tmBaseRefPass++
            if (!$tmBaseGroupPass.ContainsKey($baseGrp)) { $tmBaseGroupPass[$baseGrp] = 0 }
            $tmBaseGroupPass[$baseGrp] = [int]$tmBaseGroupPass[$baseGrp] + 1
        } else {
            $tmBaseRefRefused++
            if (!$tmBaseGroupRefused.ContainsKey($baseGrp)) { $tmBaseGroupRefused[$baseGrp] = 0 }
            $tmBaseGroupRefused[$baseGrp] = [int]$tmBaseGroupRefused[$baseGrp] + 1
        }
    }
}
if ($tmSeen.Count -ne 5609 -or $texLedgerRows.Count -ne 5609) { Fail ('texture-member manifest/ledger occurrence counts ' + $tmSeen.Count + '/' + $texLedgerRows.Count + ' do not equal 5609') }
if ($tmPass -ne 5205 -or $tmRefused -ne 404) { Fail ('texture-member manifest pass/refused ' + $tmPass + '/' + $tmRefused + ' does not match 5205/404') }
if ([int]$tmGroups['ambiguous palette bank binding'] -ne 81 -or [int]$tmGroups['missing or ambiguous BNCL palette pairing'] -ne 146 -or
    [int]$tmGroups['ambiguous tile-index fit'] -ne 52 -or [int]$tmGroups['no fitting sibling BNCG tileset'] -ne 15 -or
    [int]$tmGroups['OBJ sprite pairing ambiguous or unproved'] -ne 86 -or [int]$tmGroups['unsupported affine object'] -ne 14 -or
    [int]$tmGroups['incomplete NCGR tile coverage'] -ne 10 -or ($tmGroups.ContainsKey('no confirmed converted export route') -and [int]$tmGroups['no confirmed converted export route'] -ne 0) -or
    $tmGroups.Count -ne 7) {
    Fail 'texture-member fresh refusal cause counts do not match 81/146/52/15/86/14/10/0'
}
if ([int]$tmFmtPass['BCFG'] -ne 3778 -or [int]$tmFmtRefused['BCFG'] -ne 0 -or
    [int]$tmFmtPass['BNCG'] -ne 272 -or [int]$tmFmtRefused['BNCG'] -ne 136 -or
    [int]$tmFmtPass['BNSC'] -ne 532 -or [int]$tmFmtRefused['BNSC'] -ne 158 -or
    [int]$tmFmtPass['NCGR'] -ne 114 -or [int]$tmFmtRefused['NCGR'] -ne 110 -or
    [int]$tmFmtPass['BNCL'] -ne 370 -or ($tmFmtRefused.ContainsKey('BNCL') -and [int]$tmFmtRefused['BNCL'] -ne 0) -or
    [int]$tmFmtPass['NCLR'] -ne 139 -or ($tmFmtRefused.ContainsKey('NCLR') -and [int]$tmFmtRefused['NCLR'] -ne 0)) {
    Fail 'texture-member manifest format counts do not match the validated fresh audit'
}
if ([int]$tmConverters['bcfg-clips'] -ne 3778 -or [int]$tmConverters['bnsc-screen'] -ne 532 -or [int]$tmConverters['bncg-tile'] -ne 272 -or [int]$tmConverters['ncgr-cells'] -ne 114 -or [int]$tmConverters['palette-swatch'] -ne 509 -or $tmConverters.Count -ne 5) { Fail 'texture-member pass converters do not match bcfg-clips 3778 / bnsc-screen 532 / bncg-tile 272 / ncgr-cells 114 / palette-swatch 509' }
if ($tmPrevPassPass -ne 4683 -or $tmPrevPassRefused -ne 0 -or $tmPrevRefPass -ne 522 -or $tmPrevRefRefused -ne 404) { Fail ('texture-member 2026-12-27 transitions do not match 4683/0/522/404: ' + $tmPrevPassPass + '/' + $tmPrevPassRefused + '/' + $tmPrevRefPass + '/' + $tmPrevRefRefused) }
if ($tmPrevGroupChanged -ne 0) { Fail ('texture-member refused rows changed refusal cause from 2026-12-27: ' + $tmPrevGroupChanged) }
if ([int]$tmPrevGroupPass['no confirmed converted export route'] -ne 509 -or [int]$tmPrevGroupPass['OBJ sprite pairing ambiguous or unproved'] -ne 13 -or $tmPrevGroupPass.Count -ne 2) { Fail 'texture-member 2026-12-27 refused rows now converted do not match no confirmed converted export route 509 / OBJ sprite pairing ambiguous or unproved 13' }
if ([int]$tmPrevGroupRefused['ambiguous palette bank binding'] -ne 81 -or [int]$tmPrevGroupRefused['missing or ambiguous BNCL palette pairing'] -ne 146 -or [int]$tmPrevGroupRefused['ambiguous tile-index fit'] -ne 52 -or [int]$tmPrevGroupRefused['no fitting sibling BNCG tileset'] -ne 15 -or [int]$tmPrevGroupRefused['OBJ sprite pairing ambiguous or unproved'] -ne 86 -or [int]$tmPrevGroupRefused['unsupported affine object'] -ne 14 -or [int]$tmPrevGroupRefused['incomplete NCGR tile coverage'] -ne 10 -or ($tmPrevGroupRefused.ContainsKey('no confirmed converted export route') -and [int]$tmPrevGroupRefused['no confirmed converted export route'] -ne 0) -or $tmPrevGroupRefused.Count -ne 7) { Fail 'texture-member 2026-12-27 refused rows still refused do not match 81/146/52/15/86/14/10' }
if ($tmBasePassPass -ne 4818 -or $tmBasePassRefused -ne 2 -or $tmBaseRefPass -ne 387 -or $tmBaseRefRefused -ne 402) { Fail ('texture-member 2026-12-23 transitions do not match 4818/2/387/402: ' + $tmBasePassPass + '/' + $tmBasePassRefused + '/' + $tmBaseRefPass + '/' + $tmBaseRefRefused) }
if ([int]$tmBasePassRefusedFmt['BNSC'] -ne 2 -or $tmBasePassRefusedFmt.Count -ne 1) { Fail 'texture-member 2026-12-23 passes now refused do not match BNSC 2' }
if ([int]$tmBaseGroupPass['BCFG header variants'] -ne 126 -or [int]$tmBaseGroupPass['BNCG palette'] -ne 12 -or [int]$tmBaseGroupPass['BNSC pairing'] -ne 135 -or [int]$tmBaseGroupPass['NCGR no grid'] -ne 114 -or $tmBaseGroupPass.Count -ne 4 -or
    [int]$tmBaseGroupRefused['BNCG palette'] -ne 136 -or [int]$tmBaseGroupRefused['BNSC pairing'] -ne 156 -or [int]$tmBaseGroupRefused['NCGR no grid'] -ne 110 -or $tmBaseGroupRefused.Count -ne 3) { Fail 'texture-member 2026-12-23 refusal group transitions do not match BCFG 126/0, BNCG palette 12/136, BNSC pairing 135/156, NCGR no grid 114/110' }
$texCommonPath = Join-Path $Workbench 'export-texture-member-common-format-manifest-2026-12-28.tsv'
if (!(Test-Path -LiteralPath $texCommonPath -PathType Leaf)) { Fail 'texture-member 2026-12-28 common-format manifest is missing' }
$texCommonHeader = @([IO.File]::ReadAllLines($texCommonPath, [Text.Encoding]::UTF8)[0].TrimStart([char]0xFEFF).Split("`t"))
$texCommonExpectedHeader = @('resource_id','family','original_path','format','name','status','export_kind','refusal_group','reason')
if (($texCommonHeader -join ',') -cne ($texCommonExpectedHeader -join ',')) { Fail 'texture-member 2026-12-28 common-format manifest header does not match the expected 9 columns' }
$texCommonRows = @(Import-Csv -LiteralPath $texCommonPath -Delimiter "`t")
if ($texCommonRows.Count -ne 5609) { Fail ('texture-member common-format manifest rows ' + $texCommonRows.Count + ', expected 5609') }
$tmCommonSeen = @{}; $tmCommonPass = 0; $tmCommonRefused = 0; $tmCommonKinds = @{}; $tmCommonGroups = @{}
$texConvById = @{}
foreach ($tcr in $texRows) { $texConvById[[string]$tcr.resource_id] = $tcr }
foreach ($cr in $texCommonRows) {
    $crid = [string]$cr.resource_id; $cst = [string]$cr.status; $ckind = [string]$cr.export_kind; $cgrp = [string]$cr.refusal_group; $crsn = [string]$cr.reason
    if ([string]::IsNullOrWhiteSpace($crid) -or $tmCommonSeen.ContainsKey($crid)) { Fail ('texture-member common-format manifest has an empty or duplicate resource_id: ' + $crid) }
    $tmCommonSeen[$crid] = $true
    if (!$texConvById.ContainsKey($crid)) { Fail ('texture-member common-format manifest row is missing from the converted manifest: ' + $crid) }
    $cv = $texConvById[$crid]
    if ($cst -ne [string]$cv.status) { Fail ('texture-member common-format manifest status disagrees with the converted manifest for ' + $crid) }
    if ([string]$cr.family -ne 'texture-member' -or [string]$cr.original_path -ne [string]$cv.original_path -or [string]$cr.format -ne [string]$cv.format) { Fail ('texture-member common-format manifest identity disagrees with the converted manifest for ' + $crid) }
    if ($cst -eq 'pass') {
        if ($ckind -ne 'csv' -and $ckind -ne 'png') { Fail ('texture-member common-format manifest pass has an unknown export_kind for ' + $crid) }
        if ($cgrp.Length -ne 0 -or $crsn.Length -ne 0) { Fail ('texture-member common-format manifest pass has a refusal group or reason for ' + $crid) }
        if (!$tmCommonKinds.ContainsKey($ckind)) { $tmCommonKinds[$ckind] = 0 }
        $tmCommonKinds[$ckind] = [int]$tmCommonKinds[$ckind] + 1
        $tmCommonPass++
    } elseif ($cst -eq 'refused') {
        if ($ckind.Length -ne 0) { Fail ('texture-member common-format manifest refusal has an export_kind for ' + $crid) }
        if ($cgrp -ne [string]$cv.refusal_group -or $crsn -ne [string]$cv.reason) { Fail ('texture-member common-format manifest refusal cause disagrees with the converted manifest for ' + $crid) }
        if (!$tmCommonGroups.ContainsKey($cgrp)) { $tmCommonGroups[$cgrp] = 0 }
        $tmCommonGroups[$cgrp] = [int]$tmCommonGroups[$cgrp] + 1
        $tmCommonRefused++
    } else { Fail ('texture-member common-format manifest has an unknown status for ' + $crid) }
}
if ($tmCommonSeen.Count -ne 5609 -or $tmCommonPass -ne 5205 -or $tmCommonRefused -ne 404) { Fail ('texture-member common-format manifest rows/pass/refused ' + $tmCommonSeen.Count + '/' + $tmCommonPass + '/' + $tmCommonRefused + ', expected 5609/5205/404') }
if ([int]$tmCommonKinds['csv'] -ne 3778 -or [int]$tmCommonKinds['png'] -ne 1427 -or $tmCommonKinds.Count -ne 2) { Fail 'texture-member common-format manifest export kinds do not match csv 3778 / png 1427' }
if ([int]$tmCommonGroups['ambiguous palette bank binding'] -ne 81 -or [int]$tmCommonGroups['missing or ambiguous BNCL palette pairing'] -ne 146 -or [int]$tmCommonGroups['ambiguous tile-index fit'] -ne 52 -or [int]$tmCommonGroups['no fitting sibling BNCG tileset'] -ne 15 -or [int]$tmCommonGroups['OBJ sprite pairing ambiguous or unproved'] -ne 86 -or [int]$tmCommonGroups['unsupported affine object'] -ne 14 -or [int]$tmCommonGroups['incomplete NCGR tile coverage'] -ne 10 -or $tmCommonGroups.Count -ne 7) { Fail 'texture-member common-format manifest refusal causes do not match 81/146/52/15/86/14/10' }

# ------------------------------------------------------------ family summary check

if (@($summary.FamilySummary).Count -ne 27) { Fail 'summary.FamilySummary does not have 27 families' }
foreach ($fs in $summary.FamilySummary) {
    $fam = [string]$fs.Family
    if (!$famData.ContainsKey($fam)) { Fail ('summary.FamilySummary family is not in the ledger: ' + $fam) }
    $fd = $famData[$fam]
    if ([int]$fs.Rows -ne [int]$fd.rows) { Fail ('family ' + $fam + ' rows do not match ledger') }
    if ([int]$fs.NonGapRows -ne [int]$fd.ng) { Fail ('family ' + $fam + ' non-gap rows do not match ledger') }
    if ([int]$fs.UniqueContentHashes -ne $fd.hashes.Count) { Fail ('family ' + $fam + ' unique hashes do not match ledger') }
    if ([int]$fs.UniqueContentHashesNonGap -ne $fd.ngHashes.Count) { Fail ('family ' + $fam + ' non-gap unique hashes do not match ledger') }
    if ([int]$fs.RouteViewerRows -ne [int]$fd.viewer -or [int]$fs.RouteGenericInspectorRows -ne [int]$fd.generic -or [int]$fs.RouteNoPanelRows -ne [int]$fd.noPanel) { Fail ('family ' + $fam + ' route counts do not match ledger') }
    for ($ci = 0; $ci -lt $CapCount; $ci++) {
        $cap = $CapNames[$ci]
        if ([int]$fs.YesAllRows.$cap -ne [int]$fd.capsAll[$ci * 5 + 0]) { Fail ('family ' + $fam + ' ' + $cap + ' all yes does not match ledger') }
        if ([int]$fs.YesNonGapRows.$cap -ne [int]$fd.capsNg[$ci * 5 + 0]) { Fail ('family ' + $fam + ' ' + $cap + ' non-gap yes does not match ledger') }
        if ([int]$fs.NoNonGapRows.$cap -ne [int]$fd.capsNg[$ci * 5 + 1]) { Fail ('family ' + $fam + ' ' + $cap + ' non-gap no does not match ledger') }
        if ([int]$fs.NotMeasuredNonGapRows.$cap -ne [int]$fd.capsNg[$ci * 5 + 2]) { Fail ('family ' + $fam + ' ' + $cap + ' non-gap not_measured does not match ledger') }
    }
}

# ------------------------------------------------------------ manifest, timing and source checks

if ([string]$summary.ExpectedManifests.Agent1RawExport.ExpectedPath -ne 'docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv') { Fail 'summary.ExpectedManifests.Agent1RawExport path is not the canonical Agent 1 path' }
if ([string]$summary.ExpectedManifests.Agent1RawExport.Status -ne 'loaded') { Fail 'summary.ExpectedManifests.Agent1RawExport status is not loaded' }
if ([string]$summary.ExpectedManifests.Agent1RawExport.LoadedPath -ne 'docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv') { Fail 'summary.ExpectedManifests.Agent1RawExport loaded path is not the canonical Agent 1 path' }
if ([string]$summary.ExpectedManifests.Agent2Preview.ExpectedPath -ne 'docs/workbench/manifests/agent2-preview-manifest.csv') { Fail 'summary.ExpectedManifests.Agent2Preview path is not canonical' }
if ([string]$summary.ExpectedManifests.Agent2Preview.Status -ne 'loaded') { Fail 'summary.ExpectedManifests.Agent2Preview status is not loaded' }
if ([string]$summary.ExpectedManifests.Agent2Preview.LoadedPath -ne 'docs/workbench/manifests/agent2-preview-manifest.csv') { Fail 'summary.ExpectedManifests.Agent2Preview loaded path is not canonical' }
if ([string]$summary.ExpectedManifests.Agent2PreviewCompletion.ExpectedPath -ne 'docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv') { Fail 'summary.ExpectedManifests.Agent2PreviewCompletion path is not canonical' }
if ([string]$summary.ExpectedManifests.Agent2PreviewCompletion.Status -ne 'loaded') { Fail 'summary.ExpectedManifests.Agent2PreviewCompletion status is not loaded' }
if ([string]$summary.ExpectedManifests.Agent2PreviewCompletion.LoadedPath -ne 'docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv') { Fail 'summary.ExpectedManifests.Agent2PreviewCompletion loaded path is not canonical' }
if ([string]$summary.ExpectedManifests.Agent2ConvertedExport.ExpectedPath -ne 'docs/workbench/manifests/agent2-converted-export-manifest.csv') { Fail 'summary.ExpectedManifests.Agent2ConvertedExport path is not canonical' }
if ([string]$summary.ExpectedManifests.Agent2ConvertedExport.Status -ne 'loaded') { Fail 'summary.ExpectedManifests.Agent2ConvertedExport status is not loaded' }
if ([string]$summary.ExpectedManifests.Agent2ConvertedExport.LoadedPath -ne 'docs/workbench/manifests/agent2-converted-export-manifest.csv') { Fail 'summary.ExpectedManifests.Agent2ConvertedExport loaded path is not canonical' }
foreach ($m in @($summary.ExpectedManifests.Agent1RawExport, $summary.ExpectedManifests.Agent2Preview, $summary.ExpectedManifests.Agent2PreviewCompletion, $summary.ExpectedManifests.Agent2ConvertedExport)) {
    if ([string]$m.Status -ne 'loaded') { Fail ('expected manifest status is not loaded: ' + $m.Status) }
    if (@($m.RequiredColumns).Count -lt 3) { Fail 'expected manifest has too few required columns listed' }
}
if ($null -eq $summary.ExternalAggregateEvidence.Agent1RawAudit -or [int]$summary.ExternalAggregateEvidence.Agent1RawAudit.TotalRows -ne $ExpectedRows -or [int]$summary.ExternalAggregateEvidence.Agent1RawAudit.ReadFailures -ne 0) {
    Fail 'ExternalAggregateEvidence.Agent1RawAudit does not record the 104,031-row read aggregate with 0 failures'
}
if ([bool]$summary.ExternalAggregateEvidence.Agent1RawAudit.AppliedPerRow) { Fail 'Agent 1 family aggregate must not be applied per row' }
if (@($summary.MissingEvidence).Count -lt 1) { Fail 'summary.MissingEvidence is empty' }
if (@($summary.PerformanceMeasurements.Measures).Count -lt 10) { Fail 'summary.PerformanceMeasurements.Measures has too few named timing rows' }
$timingMetrics = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in $summary.PerformanceMeasurements.Measures) {
    $metric = [string]$m.Metric
    if ($metric -notmatch '^load\.') { Fail ('timing metric name does not start with load.: ' + $metric) }
    [void]$timingMetrics.Add($metric)
    if ([string]$m.Status -eq 'measured' -and $null -eq $m.ValueMs) { Fail ('measured timing has no ValueMs: ' + $metric) }
    if ([string]::IsNullOrWhiteSpace([string]$m.MeasuredAt) -or [string]::IsNullOrWhiteSpace([string]$m.Source)) { Fail ('timing row lacks MeasuredAt or Source: ' + $metric) }
}
foreach ($requiredMetric in @('load.prep_rom', 'load.prep_stage.extraction', 'load.prep_stage.inventory', 'load.workspace_open', 'load.window_cold_start')) {
    if (!$timingMetrics.Contains($requiredMetric)) { Fail ('timing metrics missing required name ' + $requiredMetric) }
}
$hasStartup = $false
foreach ($tm in $timingMetrics) { if ($tm.StartsWith('load.startup.')) { $hasStartup = $true; break } }
if (!$hasStartup) { Fail 'timing metrics have no load.startup.* name' }
$sourcesHaveTimings = $false
if ([string]::IsNullOrWhiteSpace([string]$summary.PerformanceMeasurements.CanonicalTimingsPath)) { Fail 'summary.PerformanceMeasurements.CanonicalTimingsPath is empty' }
if ([string]::IsNullOrWhiteSpace([string]$summary.ManualVsAutomated.AutomatedEvidence) -or [string]::IsNullOrWhiteSpace([string]$summary.ManualVsAutomated.ManualEvidence) -or [string]::IsNullOrWhiteSpace([string]$summary.ManualVsAutomated.Rule)) {
    Fail 'summary.ManualVsAutomated must keep automated and manual evidence separate'
}
if (@($summary.HandoffRequired.Agent1).Count -lt 1 -or @($summary.HandoffRequired.Agent2).Count -lt 1 -or @($summary.HandoffRequired.Both).Count -lt 1) {
    Fail 'summary.HandoffRequired must list Agent 1, Agent 2 and shared requirements'
}
if ($null -eq $summary.HistoricalComparison.PreviousReport -or [int]$summary.HistoricalComparison.PreviousReport.SchemaVersion -ne 1) { Fail 'summary.HistoricalComparison.PreviousReport is missing' }
if (@($summary.HistoricalComparison.ChangesInThisReport).Count -lt 1) { Fail 'summary.HistoricalComparison.ChangesInThisReport is empty' }
if (@($summary.Sources).Count -lt 10) { Fail 'summary.Sources has too few entries' }
$sourcePaths = New-Object 'System.Collections.Generic.HashSet[string]'
$sourceHashes = @{}
$sourceRoles = @{}
foreach ($src in $summary.Sources) {
    if ([string]::IsNullOrWhiteSpace([string]$src.Path) -or ([string]$src.SHA256).Length -ne 64) { Fail 'summary.Sources has an entry without Path or SHA256' }
    [void]$sourcePaths.Add([string]$src.Path)
    $sourceHashes[[string]$src.Path] = [string]$src.SHA256
    $sourceRoles[[string]$src.Path] = [string]$src.Role
    if ([string]$src.Role -eq 'timing-measurements') { $sourcesHaveTimings = $true }
    if ($CheckSourceFiles) {
        $p = [string]$src.Path
        if (![IO.Path]::IsPathRooted($p)) { $p = Join-Path $RepoRoot $p.Replace('/', '\') }
        if (!(Test-Path -LiteralPath $p -PathType Leaf)) { Fail ('source file is missing: ' + $p) }
        $actual = Get-Sha256 $p
        if ($actual -ne [string]$src.SHA256) { Fail ('source SHA-256 changed for ' + [string]$src.Path) }
    }
}
if (!$sourcesHaveTimings) { Fail 'summary.Sources has no timing-measurements record' }
$expectedAgent2SourceHashes = [ordered]@{
    'docs/workbench/manifests/agent2-preview-manifest.csv' = '194daa23357e2f47d4c9da446ee10f4d352d229e18667fd657d05f99c80451f6'
    'docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv' = 'cfda9430ab39ca9398398f8cc3dca6513c7c2414109bf1adb53d9b4c196e08ea'
    'docs/workbench/manifests/preview-completion-scoped-2026-12-26.csv' = 'cfda9430ab39ca9398398f8cc3dca6513c7c2414109bf1adb53d9b4c196e08ea'
    'docs/workbench/manifests/agent2-converted-export-manifest.csv' = 'f36fd1152f29209cff4e4646397ae3be6d0234475639d1eccdc70ae1dabafafd'
}
foreach ($sp in $expectedAgent2SourceHashes.Keys) {
    if (!$sourcePaths.Contains($sp)) { Fail ('summary.Sources is missing the Agent 2 manifest ' + $sp) }
    if ([string]$sourceHashes[$sp] -ne [string]$expectedAgent2SourceHashes[$sp]) { Fail ('summary.Sources SHA-256 for ' + $sp + ' does not equal the canonical Agent 2 manifest hash') }
}
$expectedTextureSourceHashes = [ordered]@{
    'docs/workbench/export-texture-member-converted-export-manifest-2026-12-28.tsv' = '5c996c744e84fd1a36982df8049d4444d6d92c55a1d7131b2a7183ac17bc5344'
    'docs/workbench/export-texture-member-common-format-manifest-2026-12-28.tsv' = '5f578c134a59b61236fa962bcbca5c701b5a37ffeeec63166c147248bdee5936'
    'docs/workbench/export-texture-member-converted-export-manifest-2026-12-27.tsv' = '2a601a01c4e4c549ba7631f153002455dddb2e6f7135e0d79e35a25b7e3635ba'
    'docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv' = '8fd1eb2f5221236db32d276941cd32f78516543bd425bd410b0d39876ef91af3'
}
foreach ($sp in $expectedTextureSourceHashes.Keys) {
    if (!$sourcePaths.Contains($sp)) { Fail ('summary.Sources is missing the texture-member manifest ' + $sp) }
    if ([string]$sourceHashes[$sp] -ne [string]$expectedTextureSourceHashes[$sp]) { Fail ('summary.Sources SHA-256 for ' + $sp + ' does not equal the canonical texture-member manifest hash') }
}
if ([string]$sourceRoles['docs/workbench/export-texture-member-converted-export-manifest-2026-12-28.tsv'] -ne 'converted-export-per-row') { Fail 'active texture-member manifest source role is not converted-export-per-row' }
if ([string]$sourceRoles['docs/workbench/export-texture-member-common-format-manifest-2026-12-28.tsv'] -ne 'converted-export-per-row-common-format') { Fail 'texture-member 2026-12-28 common-format manifest source role is not converted-export-per-row-common-format' }
if ([string]$sourceRoles['docs/workbench/export-texture-member-converted-export-manifest-2026-12-27.tsv'] -ne 'converted-export-per-row-history' -or [string]$sourceRoles['docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv'] -ne 'converted-export-per-row-history') { Fail 'historical texture-member manifest source role is not converted-export-per-row-history' }

# ------------------------------------------------------------ optional regression comparison

if (![string]::IsNullOrWhiteSpace($BaselineSummaryPath)) {
    if (!(Test-Path -LiteralPath $BaselineSummaryPath -PathType Leaf)) { Fail ('baseline summary is missing: ' + $BaselineSummaryPath) }
    $baseSummary = Get-Content -LiteralPath $BaselineSummaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]$baseSummary.Kind -ne 'dqix-resource-coverage-summary' -or [int]$baseSummary.SchemaVersion -notin @(2,3)) { Fail 'baseline summary kind/schema is not a schema-2 dqix-resource-coverage-summary' }
    $baseCaps = @{}
    foreach ($bc in $baseSummary.Capabilities) { $baseCaps[[string]$bc.Name] = $bc }
    foreach ($name in $CapNames) {
        if (!$baseCaps.ContainsKey($name)) { Fail ('baseline summary is missing capability ' + $name) }
        if ($name -eq 'failure') { continue }
        $cur = $capMap[$name]
        $base = $baseCaps[$name]
        if ([int]$cur.YesAllRows -lt [int]$base.YesAllRows) { Fail ('REGRESSION vs baseline summary: ' + $name + ' all-row yes fell from ' + $base.YesAllRows + ' to ' + $cur.YesAllRows) }
        if ([int]$cur.YesNonGapRows -lt [int]$base.YesNonGapRows) { Fail ('REGRESSION vs baseline summary: ' + $name + ' non-gap yes fell from ' + $base.YesNonGapRows + ' to ' + $cur.YesNonGapRows) }
        if ([int]$cur.UniqueContentHashesWithYesAll -lt [int]$base.UniqueContentHashesWithYesAll) { Fail ('REGRESSION vs baseline summary: ' + $name + ' unique-hash yes (all) fell') }
        if ([int]$cur.UniqueContentHashesWithYesNonGap -lt [int]$base.UniqueContentHashesWithYesNonGap) { Fail ('REGRESSION vs baseline summary: ' + $name + ' unique-hash yes (non-gap) fell') }
    }
    if ([int]$summary.DuplicateAccounting.DuplicateOccurrences -ne [int]$baseSummary.DuplicateAccounting.DuplicateOccurrences) { Fail 'REGRESSION vs baseline summary: duplicate occurrence accounting changed' }
}
if (![string]::IsNullOrWhiteSpace($BaselineLedgerPath)) {
    if (!(Test-Path -LiteralPath $BaselineLedgerPath -PathType Leaf)) { Fail ('baseline ledger is missing: ' + $BaselineLedgerPath) }
    $baseCols = @{}
    $baseParser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($BaselineLedgerPath)
    $baseRows = 0
    try {
        $baseParser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
        $baseParser.SetDelimiters(',')
        $baseParser.HasFieldsEnclosedInQuotes = $true
        $baseParser.TrimWhiteSpace = $false
        $baseHeader = $baseParser.ReadFields()
        if ($baseHeader.Count -notin @(48,$HeaderExpected.Count)) { Fail 'baseline ledger header does not match schema-2 header' }
        for ($i = 0; $i -lt $baseHeader.Count; $i++) { if ($baseHeader[$i] -ne $HeaderExpected[$i]) { Fail 'baseline ledger header differs from schema-2 header' }; $baseCols[$baseHeader[$i]] = $i }
        $baseCapCols = New-Object 'int[]' $CapCount
        for ($ci = 0; $ci -lt $CapCount; $ci++) { $baseCapCols[$ci] = $baseCols[$CapNames[$ci]] }
        $baseIdx = @{}
        $baseFailure = @{}
        while (!$baseParser.EndOfData) {
            $f = $baseParser.ReadFields()
            if ($null -eq $f) { continue }
            $rid = $f[$baseCols['resource_id']]
            $set = @{}
            for ($ci = 0; $ci -lt $CapCount; $ci++) { if ($f[$baseCapCols[$ci]] -eq 'yes') { $set[$ci] = $true } }
            $baseIdx[$rid] = $set
            $baseFailure[$rid] = ($f[$baseCols['failure']] -eq 'yes')
            $baseRows++
        }
    } finally { $baseParser.Close() }
    if ($baseRows -ne $ExpectedRows) { Fail 'baseline ledger row count is not 104,031' }
    $currentRows = 0
    $curParser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
    try {
        $curParser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
        $curParser.SetDelimiters(',')
        $curParser.HasFieldsEnclosedInQuotes = $true
        $curParser.TrimWhiteSpace = $false
        $curHeader = $curParser.ReadFields()
        $curCols = @{}
        for ($i = 0; $i -lt $curHeader.Count; $i++) { $curCols[$curHeader[$i]] = $i }
        $curCapCols = New-Object 'int[]' $CapCount
        for ($ci = 0; $ci -lt $CapCount; $ci++) { $curCapCols[$ci] = $curCols[$CapNames[$ci]] }
        while (!$curParser.EndOfData) {
            $f = $curParser.ReadFields()
            if ($null -eq $f) { continue }
            $rid = $f[$curCols['resource_id']]
            if ($baseIdx.ContainsKey($rid)) {
                $set = $baseIdx[$rid]
                foreach ($ci in $set.Keys) {
                    if ($CapNames[$ci] -eq 'failure') { continue }
                    if ($f[$curCapCols[$ci]] -ne 'yes') { Fail ('REGRESSION vs baseline ledger: ' + $rid + ' lost capability ' + $CapNames[$ci]) }
                }
                $currentFailure = ($f[$curCols['failure']] -eq 'yes')
                if ($baseFailure[$rid] -and !$currentFailure) { $resolvedFailureIds.Add($rid) }
                elseif (!$baseFailure[$rid] -and $currentFailure) { $newFailureIds.Add($rid) }
            }
            $currentRows++
        }
    } finally { $curParser.Close() }
    if ($currentRows -ne $ExpectedRows) { Fail 'current ledger row count is not 104,031' }
    foreach ($rid in $baseIdx.Keys) { if (!$ids.Contains($rid)) { Fail ('REGRESSION vs baseline ledger: row is missing from the current ledger: ' + $rid) } }
    Write-Host ('Failure accounting vs baseline ledger resolved=' + $resolvedFailureIds.Count + ' new=' + $newFailureIds.Count)
    if ($newFailureIds.Count -gt 0) {
        $newFailureIds.Sort([StringComparer]::Ordinal)
        Fail ('NEW REGRESSION vs baseline ledger: ' + $newFailureIds.Count + ' row(s) gained a failure, first=' + [String]::Join(',', $newFailureIds.GetRange(0, [Math]::Min(5, $newFailureIds.Count)).ToArray()))
    }
    Write-Host ('PASS failure resolutions vs baseline ledger resolved=' + $resolvedFailureIds.Count + ' new=0')
}

# ------------------------------------------------------------ CI report artifacts

if (![string]::IsNullOrWhiteSpace($ReportDirectory)) {
    $reportDir = $ReportDirectory
    if (![IO.Path]::IsPathRooted($reportDir)) { $reportDir = Join-Path $RepoRoot $reportDir }
    if (!(Test-Path -LiteralPath $reportDir)) { [void][IO.Directory]::CreateDirectory($reportDir) }
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    Copy-Item -LiteralPath $LedgerPath -Destination (Join-Path $reportDir 'coverage-ledger.csv') -Force
    Copy-Item -LiteralPath $SummaryPath -Destination (Join-Path $reportDir 'coverage-ledger-summary.json') -Force
    Copy-Item -LiteralPath $MarkdownPath -Destination (Join-Path $reportDir 'coverage-ledger-summary.md') -Force
    $timingsSrc = Join-Path $Workbench 'coverage-timings.csv'
    if (Test-Path -LiteralPath $timingsSrc -PathType Leaf) { Copy-Item -LiteralPath $timingsSrc -Destination (Join-Path $reportDir 'coverage-timings.csv') -Force }
    $recomputed = New-Object System.Collections.ArrayList
    for ($ci = 0; $ci -lt $CapCount; $ci++) {
        $name = $CapNames[$ci]
        [void]$recomputed.Add([ordered]@{
            Name = $name
            YesAllRows = [int]$capCountAll[$ci * 5 + 0]
            YesNonGapRows = [int]$capCountNg[$ci * 5 + 0]
            NoAllRows = [int]$capCountAll[$ci * 5 + 1]
            NoNonGapRows = [int]$capCountNg[$ci * 5 + 1]
            NotMeasuredAllRows = [int]$capCountAll[$ci * 5 + 2]
            NotMeasuredNonGapRows = [int]$capCountNg[$ci * 5 + 2]
            NotApplicableAllRows = [int]$capCountAll[$ci * 5 + 3]
            NotApplicableNonGapRows = [int]$capCountNg[$ci * 5 + 3]
            NotVerifiedAllRows = [int]$capCountAll[$ci * 5 + 4]
            NotVerifiedNonGapRows = [int]$capCountNg[$ci * 5 + 4]
            UniqueContentHashesWithYesAll = [int]$capUniqueAll[$ci].Count
            UniqueContentHashesWithYesNonGap = [int]$capUniqueNg[$ci].Count
            PercentYesOfAllRows = Pct ([int]$capCountAll[$ci * 5 + 0]) $ExpectedRows
            PercentYesOfNonGapRows = Pct ([int]$capCountNg[$ci * 5 + 0]) $ExpectedNonGap
            PercentUniqueContentHashesWithYesNonGap = Pct ([int]$capUniqueNg[$ci].Count) $ExpectedUniqueNonGap
            Denominators = @{ OccurrencesAll = $ExpectedRows; OccurrencesNonGap = $ExpectedNonGap; UniqueContentHashesAll = $ExpectedUniqueAll; UniqueContentHashesNonGap = $ExpectedUniqueNonGap }
        })
    }
    $verifyObject = [ordered]@{
        SchemaVersion = 3
        Kind = 'dqix-resource-coverage-ci-verification'
        Result = 'pass'
        LedgerSHA256 = $ledgerHash
        LedgerRowCount = $rows
        LedgerNonGapRowCount = $nonGapRows
        SummarySHA256 = Get-Sha256 $SummaryPath
        MarkdownSHA256 = $mdHash
        Denominators = [ordered]@{ AllOccurrences = $ExpectedRows; NonGapOccurrences = $ExpectedNonGap; GapOccurrences = $ExpectedGap; UniqueContentHashesAll = $ExpectedUniqueAll; UniqueContentHashesNonGap = $ExpectedUniqueNonGap }
        FailureAccounting = [ordered]@{ UnresolvedOperationRows = $unresolvedOperationRows; FailureRows = $failureYesRows; ResolvedResourceIds = @($resolvedFailureIds.ToArray()); NewRegressionResourceIds = @($newFailureIds.ToArray()) }
        Classification = [ordered]@{ Identified = $classIdentified; Probable = $classProbable; UnknownNonGap = $classUnknown; Gap = $classGap }
        Route = [ordered]@{ SpecializedViewerAll = $routeViewerAll; GenericInspectorAll = $routeGenericAll; NamedNoPanelAll = $routeNoPanelAll; SpecializedViewerNonGap = $routeViewerNonGap; GenericInspectorNonGap = $routeGenericNonGap; NamedNoPanelNonGap = $routeNoPanelNonGap }
        Capabilities = @($recomputed.ToArray())
    }
    [IO.File]::WriteAllText((Join-Path $reportDir 'coverage-ci-verification.json'), (($verifyObject | ConvertTo-Json -Depth 10) + "`r`n"), $utf8)
    Write-Host ('PASS CI coverage report written to ' + $reportDir)
}

$elapsed = [int64]((Get-Date) - $script:StartedAt).TotalMilliseconds
Write-Host ('PASS coverage ledger verified rows=' + $rows + ' non_gap=' + $nonGapRows + ' ledger_sha256=' + $ledgerHash + ' markdown_sha256=' + $mdHash)
Write-Host ('PASS not-applicable reasons padding=' + $countNaPadding + ' tail=' + $countNaTail + ' dsi=' + $countNaDsi + ' svn=' + $countNaSvn + ' non_gap_empty_except_svn=yes')
Write-Host ('PASS duplicate accounting occurrences=' + $rows + ' unique_hashes=' + $allHashes.Count + ' duplicate_occurrences=' + $duplicateRows + ' duplicate_groups=' + $dupOfSet.Count)
Write-Host ('PASS classification identified=' + $classIdentified + ' probable=' + $classProbable + ' unknown_nongap=' + $classUnknown + ' gap=' + $classGap)
foreach ($ci in 0..($CapCount - 1)) {
    $cap = $capMap[$CapNames[$ci]]
    Write-Host ('CAP ' + $CapNames[$ci] + ' yes_nongap=' + $cap.YesNonGapRows + ' / ' + $ExpectedNonGap + ' = ' + $cap.PercentYesOfNonGapRows + '% (all rows ' + $cap.YesAllRows + ' / ' + $ExpectedRows + ' = ' + $cap.PercentYesOfAllRows + '%)')
}
$proofParts = New-Object 'System.Collections.Generic.List[string]'
for ($pi = 0; $pi -lt $ProofNames.Count; $pi++) {
    $parts = @()
    for ($si = 0; $si -lt 6; $si++) { if ([int]$proofCountAll[$pi * 6 + $si] -gt 0) { $parts += ($ProofStatusValues[$si] + '=' + $proofCountAll[$pi * 6 + $si]) } }
    [void]$proofParts.Add('proof_' + $ProofNames[$pi] + '[' + ($parts -join ',') + ']')
}
Write-Host ('PASS proof types ' + ($proofParts -join ' '))
Write-Host ('PASS coverage ledger verify elapsed_ms=' + $elapsed)

} finally {
    Exit-DqixExclusive -Lease $coverageLock
}
