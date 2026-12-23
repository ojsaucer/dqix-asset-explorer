<#
.SYNOPSIS
Regenerate the All Files routing report from the current compiled sources over one universal inventory.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. Compiles the All Files route classifier from this tree and
passes every inventory row through DqixAllFilesRoute.Route. Writes a per-family/format CSV and
prints a JSON summary. It does not open a window, read ROM bytes or write to the inventory.

Every row has metadata, bounded hex and raw extraction in place. Non-gap rows without a specialized
viewer route to the Generic inspector target (HasViewer true, IsGenericInspector true) with a named
reason; unreferenced gap rows stay on named no-panel reasons. This probe reports viewer (specialized),
generic-inspector, no-panel and empty outcomes separately and lists every non-gap row outcome that
has neither a specialized viewer nor the generic inspector.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Inventory,
    [string]$OutCsv = '',
    [string]$OutSummary = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Inventory = [IO.Path]::GetFullPath($Inventory)
if (-not (Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if (-not ('Dqix.Working.AllFilesPage' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
}

function Get-Sha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $hash = $sha.ComputeHash($stream) } finally { $stream.Dispose(); $sha.Dispose() }
    return [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()
}

$inventoryHash = Get-Sha256 $Inventory
$watch = [Diagnostics.Stopwatch]::StartNew()
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$loadMs = $watch.ElapsedMilliseconds
$routeWatch = [Diagnostics.Stopwatch]::StartNew()

$groups = @{}
$viewerCounts = @{}
$genericReasonCounts = @{}
$reasonCounts = @{}
$nonGapReasonCounts = @{}
$familyTotals = @{}
$emptyOutcomes = 0
$nullRoutes = 0
$total = 0
$nonGapTotal = 0
$viewerTotal = 0
$genericTotal = 0
$noPanelTotal = 0
$nonGapViewer = 0
$nonGapGeneric = 0
$nonGapNoPanel = 0
$gapRows = 0

foreach ($row in $inv.Entries) {
    $total++
    $isGap = ($row.ResourceCategory -ieq 'unreferenced') -or ($row.Layer -ieq 'gap')
    if ($isGap) { $gapRows++ } else { $nonGapTotal++ }
    $family = if ([string]::IsNullOrEmpty($row.ResourceCategory)) { 'unknown' } else { $row.ResourceCategory.Trim().ToLowerInvariant() }
    $format = if ([string]::IsNullOrEmpty($row.DetectedFormat)) { 'unknown' } else { $row.DetectedFormat.Trim().ToUpperInvariant() }
    $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
    if ($null -eq $route) {
        $nullRoutes++
        $emptyOutcomes++
        continue
    }
    $hasViewer = $route.HasViewer
    $viewer = if ($null -eq $route.Viewer) { '' } else { $route.Viewer }
    $reason = if ($null -eq $route.Reason) { '' } else { $route.Reason }
    if ($hasViewer -and $viewer.Length -eq 0) { $emptyOutcomes++; continue }
    if (-not $hasViewer -and $reason.Length -eq 0) { $emptyOutcomes++; continue }
    $isGeneric = $hasViewer -and $route.IsGenericInspector
    if ($isGeneric -and $reason.Length -eq 0) { $emptyOutcomes++; continue }
    $outcome = if ($isGeneric) { 'generic-inspector' } elseif ($hasViewer) { 'viewer' } else { 'no-panel' }
    $reasonClass = ''
    if ($isGeneric) {
        $genericTotal++
        if (-not $isGap) { $nonGapGeneric++ }
        $reasonClass = $reason
        if (-not $genericReasonCounts.ContainsKey($reason)) { $genericReasonCounts[$reason] = 0 }
        $genericReasonCounts[$reason]++
    } elseif ($hasViewer) {
        $viewerTotal++
        if (-not $isGap) { $nonGapViewer++ }
        if (-not $viewerCounts.ContainsKey($viewer)) { $viewerCounts[$viewer] = 0 }
        $viewerCounts[$viewer]++
    } else {
        $noPanelTotal++
        if (-not $isGap) { $nonGapNoPanel++ }
        $reasonClass = if ($reason -match '^Refused entry') { 'Refused entry' } else { $reason }
        if (-not $reasonCounts.ContainsKey($reason)) { $reasonCounts[$reason] = 0 }
        $reasonCounts[$reason]++
        if (-not $isGap) {
            if (-not $nonGapReasonCounts.ContainsKey($reason)) { $nonGapReasonCounts[$reason] = 0 }
            $nonGapReasonCounts[$reason]++
        }
    }
    $familyKey = $family
    if (-not $familyTotals.ContainsKey($familyKey)) { $familyTotals[$familyKey] = 0 }
    $familyTotals[$familyKey]++
    $key = $family + '|' + $format + '|' + $outcome + '|' + $viewer + '|' + $reason
    if (-not $groups.ContainsKey($key)) {
        $groups[$key] = [pscustomobject]@{
            Family = $family; Format = $format; Outcome = $outcome; Viewer = $viewer; Reason = $reason
            ReasonClass = $reasonClass; Rows = 0; NonGapRows = 0; GapRows = 0
        }
    }
    $g = $groups[$key]
    $g.Rows++
    if ($isGap) { $g.GapRows++ } else { $g.NonGapRows++ }
}
$routeMs = $routeWatch.ElapsedMilliseconds

function Pct([double]$Part, [double]$Whole) {
    if ($Whole -le 0) { return 0.0 }
    return [Math]::Round(100.0 * $Part / $Whole, 2)
}

if ($OutCsv -ne '') {
    $OutCsv = [IO.Path]::GetFullPath($OutCsv)
    $dir = Split-Path -Parent $OutCsv
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('family,format,rows,outcome,viewer,viewer_or_reason,reason_class,percent_of_all_rows,percent_of_non_gap_rows')
    foreach ($g in ($groups.Values | Sort-Object Family, Format, Outcome, Viewer, Reason)) {
        $viewerOrReason = if ($g.Outcome -eq 'viewer') { $g.Viewer } else { $g.Reason }
        if ($null -eq $viewerOrReason) { $viewerOrReason = '' }
        $reasonClassText = if ($null -eq $g.ReasonClass) { '' } else { $g.ReasonClass }
        $safeReason = $viewerOrReason -replace '"', '""'
        $safeClass = $reasonClassText -replace '"', '""'
        $cells = @($g.Family, $g.Format, [string]$g.Rows, $g.Outcome, $g.Viewer,
            ('"' + $safeReason + '"'),
            ('"' + $safeClass + '"'),
            ([string](Pct $g.Rows $total)), ([string](Pct $g.NonGapRows $nonGapTotal)))
        $lines.Add(($cells -join ','))
    }
    [IO.File]::WriteAllLines($OutCsv, $lines, (New-Object Text.UTF8Encoding($false)))
}

$summary = [ordered]@{
    Tool = 'Measure-DqixUniversalRouting.ps1'
    Inventory = $Inventory
    InventorySHA256 = $inventoryHash
    InventoryBytes = (Get-Item -LiteralPath $Inventory).Length
    LoadMs = $loadMs
    RouteMs = $routeMs
    TotalRows = $total
    Families = $familyTotals.Count
    GapRows = $gapRows
    NonGapRows = $nonGapTotal
    ViewerRows = $viewerTotal
    ViewerPercentAll = Pct $viewerTotal $total
    ViewerPercentNonGap = Pct $nonGapViewer $nonGapTotal
    NonGapViewerRows = $nonGapViewer
    GenericInspectorRows = $genericTotal
    GenericInspectorPercentAll = Pct $genericTotal $total
    GenericInspectorPercentNonGap = Pct $nonGapGeneric $nonGapTotal
    NonGapGenericInspectorRows = $nonGapGeneric
    NoPanelRows = $noPanelTotal
    NoPanelPercentAll = Pct $noPanelTotal $total
    NoPanelPercentNonGap = Pct $nonGapNoPanel $nonGapTotal
    NonGapNoPanelRows = $nonGapNoPanel
    EmptyOutcomes = $emptyOutcomes
    NullRoutes = $nullRoutes
    ViewerTargets = $viewerCounts.Count
    DestinationTargets = $viewerCounts.Count + 1
    Viewers = ($viewerCounts.GetEnumerator() | Sort-Object Name | ForEach-Object { [ordered]@{ Viewer = $_.Key; Rows = $_.Value } })
    GenericInspectorTarget = [ordered]@{ Viewer = 'Generic inspector'; Rows = $genericTotal }
    GenericInspectorReasons = ($genericReasonCounts.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { [ordered]@{ Reason = $_.Key; Rows = $_.Value } })
    NoPanelReasons = ($reasonCounts.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { [ordered]@{ Reason = $_.Key; Rows = $_.Value } })
    NonGapNoPanelReasons = ($nonGapReasonCounts.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { [ordered]@{ Reason = $_.Key; Rows = $_.Value } })
    Groups = @($groups.Values | Sort-Object Family, Format, Outcome, Viewer, Reason | ForEach-Object {
        [ordered]@{ Family = $_.Family; Format = $_.Format; Rows = $_.Rows; NonGapRows = $_.NonGapRows; Outcome = $_.Outcome; Viewer = $_.Viewer; Reason = $_.Reason }
    })
}
$json = $summary | ConvertTo-Json -Depth 6
if ($OutSummary -ne '') {
    $OutSummary = [IO.Path]::GetFullPath($OutSummary)
    $dir = Split-Path -Parent $OutSummary
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllText($OutSummary, $json, (New-Object Text.UTF8Encoding($false)))
}
Write-Output $json
