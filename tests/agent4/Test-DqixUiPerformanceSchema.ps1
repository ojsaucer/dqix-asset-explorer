# Focused check for the UI performance analytics schema and harness contract:
# the probe and runner exist, the schema document lists every required field and action,
# the runner takes the shared benchmark lock, and the J: baseline reports (when present)
# carry every schema field, only allowed actions and temperatures, matching CSV columns,
# and a slowestFive list that is sorted and holds five rows.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$checks = 0
function Assert([bool]$Ok, [string]$Name) {
    if (!$Ok) { throw ("FAIL: " + $Name) }
    $script:checks++
    Write-Host ("PASS: " + $Name)
}
$requiredFields = @('timestampUtc','runId','page','pageId','surface','fileType','fileExtension','action','elapsedMs','temperature','itemCount','appVersion','commit','outcome','detail','recordId')
$allowedActions = @('open','list','select','first frame','preview','export')
$allowedTemperatures = @('cold','warm')
$probePath = Join-Path $repoRoot 'tests\agent4\DqixUiPerfProbe\Program.cs'
$probeProject = Join-Path $repoRoot 'tests\agent4\DqixUiPerfProbe\DqixUiPerfProbe.csproj'
$runnerPath = Join-Path $repoRoot 'scripts\Measure-DqixUiPerformance.ps1'
$docPath = Join-Path $repoRoot 'docs\release\ui-performance-analytics-2026-12-30.md'
foreach ($path in @($probePath, $probeProject, $runnerPath, $docPath)) {
    Assert (Test-Path -LiteralPath $path -PathType Leaf) ("file exists: " + (Split-Path -Leaf $path))
}

$probe = [IO.File]::ReadAllText($probePath)
$runner = [IO.File]::ReadAllText($runnerPath)
$doc = [IO.File]::ReadAllText($docPath)
foreach ($field in $requiredFields) {
    Assert ($probe.Contains('["' + $field + '"]')) ("probe emits schema field: " + $field)
    Assert ($runner.Contains("'" + $field + "'")) ("runner validates schema field: " + $field)
    Assert ($doc.Contains('| `' + $field + '` |')) ("schema document lists field: " + $field)
}
foreach ($action in @('open','list','select','preview')) {
    Assert ($probe.Contains('"' + $action + '"')) ("probe measures action: " + $action)
}
foreach ($action in $allowedActions) {
    Assert ($runner.Contains("'" + $action + "'")) ("runner allows action: " + $action)
    Assert ($doc.Contains('`' + $action + '`')) ("schema document lists action: " + $action)
}
Assert ($probe.Contains('SkiaPlatform.Initialize')) 'probe initializes the Skia render interface without a window'
Assert ($probe -notmatch 'ShowDialog|new Window|StartWithClassicDesktopLifetime|MainWindow\(') 'probe never creates a window or desktop lifetime'
Assert ($runner -match "Enter-DqixExclusive -Name 'benchmark'" -and $runner -match 'Exit-DqixExclusive -Lease') 'runner takes and releases the shared benchmark lock'
Assert ($runner.Contains('ui-performance-$Label.json') -and $runner.Contains('ui-performance-$Label.csv')) 'runner writes one JSON and one CSV report'
Assert ($doc -match 'first frame' -and $doc -match 'MonsterWorkflowNativeHost\.cs' -and $doc -match 'MapSceneAvaloniaView\.cs' -and $doc -match 'UiPerformance\.cs') 'schema document names the missing window hook points'

$baselineJson = 'J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.json'
$baselineCsv = 'J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.csv'
if ((Test-Path -LiteralPath $baselineJson -PathType Leaf) -and (Test-Path -LiteralPath $baselineCsv -PathType Leaf)) {
    $report = Get-Content -LiteralPath $baselineJson -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ($report.schemaVersion -eq 1 -and [string]$report.kind -ceq 'dqix-ui-performance-report') 'baseline JSON header is schema 1 dqix-ui-performance-report'
    Assert ($null -ne $report.meta.appVersion -and $null -ne $report.meta.releaseCommit -and -not [string]::IsNullOrWhiteSpace([string]$report.meta.workspace)) 'baseline meta names app version, release commit and workspace'
    $rows = @($report.rows)
    Assert ($rows.Count -gt 0 -and [int]$report.meta.rowCount -eq $rows.Count) 'baseline rowCount matches the row array'
    $badField = $null; $badAction = $null; $badTemperature = $null; $badCommit = $null
    foreach ($row in $rows) {
        foreach ($field in $requiredFields) {
            if ($null -eq $row.PSObject.Properties[$field]) { $badField = $field; break }
        }
        if ($allowedActions -notcontains [string]$row.action) { $badAction = [string]$row.action }
        if ($allowedTemperatures -notcontains [string]$row.temperature) { $badTemperature = [string]$row.temperature }
        if ([string]$row.commit -ne [string]$report.meta.releaseCommit) { $badCommit = [string]$row.commit }
    }
    Assert ($null -eq $badField) ("every baseline row has all schema fields" + $(if ($badField) { ": missing " + $badField } else { "" }))
    Assert ($null -eq $badAction) ("every baseline row action is in the schema" + $(if ($badAction) { ": " + $badAction } else { "" }))
    Assert ($null -eq $badTemperature) ("every baseline row temperature is cold or warm" + $(if ($badTemperature) { ": " + $badTemperature } else { "" }))
    Assert ($null -eq $badCommit) ("every baseline row carries the release commit" + $(if ($badCommit) { ": " + $badCommit } else { "" }))
    $slowest = @($report.slowestFive)
    $sorted = $true
    for ($i = 1; $i -lt $slowest.Count; $i++) { if ([double]$slowest[$i].elapsedMs -gt [double]$slowest[$i-1].elapsedMs) { $sorted = $false } }
    Assert ($slowest.Count -eq 5 -and $sorted) 'slowestFive holds five rows in descending order'
    $csvLines = @(Get-Content -LiteralPath $baselineCsv -Encoding UTF8)
    $header = @($csvLines[0] -split ',' | ForEach-Object { $_.Trim('"') })
    Assert (($header -join '|') -ceq ($requiredFields -join '|')) 'CSV header matches the schema field order'
    Assert (($csvLines.Count - 1) -eq $rows.Count) 'CSV row count matches the JSON row count'
    $pages = @($rows | Where-Object { $_.surface -eq 'page' -and $_.action -eq 'list' -and $_.pageId -ne 'search' } | ForEach-Object { [string]$_.pageId } | Select-Object -Unique)
    Assert ($pages.Count -eq 18) 'baseline covers all 18 pages'
    $tabKinds = @($rows | Where-Object { $_.surface -eq 'tab' } | ForEach-Object { [string]$_.page } | Select-Object -Unique)
    Assert ($tabKinds.Count -eq 10) 'baseline covers all 10 tab kinds'
    Assert (@($rows | Where-Object { $_.pageId -eq 'search' }).Count -ge 2) 'baseline covers search cold and warm'
} else {
    Write-Host 'INFO: J: baseline reports are not present on this machine; schema checks only.'
}
Write-Output ("PASS: {0} UI performance schema checks." -f $checks)
