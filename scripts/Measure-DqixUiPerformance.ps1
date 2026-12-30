# Measures how long the Avalonia shell takes to open and browse every page and tab.
#
# Runs the headless UI performance probe (tests\agent4\DqixUiPerfProbe), which drives the real
# MainWindowViewModel and PreparedWorkspaceCatalogService that DQIXAssetExplorer.Avalonia uses,
# with no window. It takes the shared benchmark lock, writes one JSON report and one CSV report
# to the output folder (use J:), and prints the slowest rows.
#
# Event schema: docs\release\ui-performance-analytics-2026-12-30.md
# The probe covers open, list, select, tab open and preview. It cannot cover first frame
# (model/map viewport), export, or realized-row thumbnail paint without a window; the report
# lists those missing hook points in the schema document.
[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$OutputDirectory = 'J:\dqix-agent4-ui-performance-2026-12-30',
    [string]$Label = 'baseline',
    [string]$ReleaseCommit = '754ec933891503c7f1b7c1beb8301561b3429df5',
    [string]$ProbeProject = '',
    [switch]$NoBuild,
    [switch]$SkipLock
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
if ([string]::IsNullOrWhiteSpace($ProbeProject)) {
    $ProbeProject = Join-Path $repo 'tests\agent4\DqixUiPerfProbe\DqixUiPerfProbe.csproj'
}
$dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Prepared workspace not found: $Workspace" }
if (-not (Test-Path -LiteralPath $ProbeProject -PathType Leaf)) { throw "Probe project not found: $ProbeProject" }

[void][IO.Directory]::CreateDirectory($OutputDirectory)
$probeDll = Join-Path $repo 'tests\agent4\DqixUiPerfProbe\bin\Release\net10.0-windows\DqixUiPerfProbe.dll'
$rawPath = Join-Path $OutputDirectory ("ui-performance-$Label.rows.json")
$jsonPath = Join-Path $OutputDirectory ("ui-performance-$Label.json")
$csvPath = Join-Path $OutputDirectory ("ui-performance-$Label.csv")
$diagPath = Join-Path $OutputDirectory ("ui-performance-$Label.diag.json")
$prefsPath = Join-Path $OutputDirectory ("ui-performance-$Label.prefs.json")
$buildLog = Join-Path $OutputDirectory ("ui-performance-$Label.build.log")
foreach ($stale in @($rawPath, $jsonPath, $csvPath, $diagPath, $prefsPath)) {
    if (Test-Path -LiteralPath $stale -PathType Leaf) { Remove-Item -LiteralPath $stale -Force }
}

$lease = $null
. (Join-Path $repo 'ci\Invoke-DqixExclusive.ps1')
$wall = [Diagnostics.Stopwatch]::StartNew()
try {
    if (-not $SkipLock) {
        $lease = Enter-DqixExclusive -Name 'benchmark' -Operation 'DQIX UI performance baseline' -Owner 'agent4' -TimeoutSeconds 900
    }
    if (-not $NoBuild) {
        & $dotnet build $ProbeProject -c Release -nologo -v minimal *> $buildLog
        if ($LASTEXITCODE -ne 0) { throw "Probe build failed with exit $LASTEXITCODE; see $buildLog" }
    }
    if (-not (Test-Path -LiteralPath $probeDll -PathType Leaf)) { throw "Probe was not built: $probeDll" }

    $harnessCommit = ''
    try { $harnessCommit = (& git -C $repo rev-parse HEAD 2>$null).Trim() } catch { $harnessCommit = 'unknown' }
    $runId = ('{0}-{1}' -f (Get-Date -Format 'yyyyMMddTHHmmssZ'), $Label)
    $probeLog = Join-Path $OutputDirectory ("ui-performance-$Label.probe.log")
    $probeArgs = @($probeDll, '--workspace', $Workspace, '--out-rows', $rawPath, '--prefs', $prefsPath, '--diag', $diagPath, '--run-id', $runId, '--commit', $ReleaseCommit)
    $probeOut = @(& $dotnet @probeArgs 2>&1 | ForEach-Object { [string]$_ })
    $probeExit = $LASTEXITCODE
    $probeOut | Set-Content -LiteralPath $probeLog -Encoding UTF8
    if ($probeExit -ne 0) { throw "Probe failed with exit ${probeExit}; see $probeLog" }
    if (-not (Test-Path -LiteralPath $rawPath -PathType Leaf)) { throw "Probe wrote no rows file: $rawPath" }
} finally {
    if ($null -ne $lease) { try { Exit-DqixExclusive -Lease $lease } catch { } }
    $wall.Stop()
}

$raw = Get-Content -LiteralPath $rawPath -Raw -Encoding UTF8 | ConvertFrom-Json
$rows = @($raw.rows)
$requiredFields = @('timestampUtc','runId','page','pageId','surface','fileType','fileExtension','action','elapsedMs','temperature','itemCount','appVersion','commit','outcome','detail','recordId')
$allowedActions = @('open','list','select','first frame','preview','export')
if ($rows.Count -eq 0) { throw 'Probe returned no rows.' }
foreach ($row in $rows) {
    foreach ($field in $requiredFields) {
        if ($null -eq $row.PSObject.Properties[$field]) { throw "Row is missing schema field: $field" }
    }
    if ($allowedActions -notcontains [string]$row.action) { throw "Row action is outside the schema: $($row.action)" }
    if (@('cold','warm') -notcontains [string]$row.temperature) { throw "Row temperature is not cold or warm: $($row.temperature)" }
}

$appVersion = [string]$raw.appVersion
$slowest = @($rows | Sort-Object { [double]$_.elapsedMs } -Descending | Select-Object -First 5 | ForEach-Object {
    [ordered]@{
        page = [string]$_.page; pageId = [string]$_.pageId; surface = [string]$_.surface
        fileType = [string]$_.fileType; fileExtension = $_.fileExtension; action = [string]$_.action
        temperature = [string]$_.temperature; elapsedMs = [double]$_.elapsedMs
        itemCount = [int]$_.itemCount; outcome = [string]$_.outcome; detail = [string]$_.detail
    }
})
$summary = [ordered]@{}
foreach ($group in @($rows | Group-Object { [string]$_.action + '|' + [string]$_.temperature } | Sort-Object Name)) {
    $values = @($group.Group | ForEach-Object { [double]$_.elapsedMs })
    $sorted = @($values | Sort-Object)
    $summary[$group.Name] = [ordered]@{
        count = $values.Count
        minMs = [double]$sorted[0]
        medianMs = [double]$sorted[[int][Math]::Floor($sorted.Count / 2)]
        maxMs = [double]$sorted[$sorted.Count - 1]
        sumMs = [double](($values | Measure-Object -Sum).Sum)
    }
}
$report = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-ui-performance-report'
    generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
    runId = [string]$raw.runId
    meta = [ordered]@{
        app = 'DQIXAssetExplorer.Avalonia'
        appVersion = $appVersion
        releaseCommit = $ReleaseCommit
        harnessCommit = $harnessCommit
        workspace = $Workspace
        machine = $env:COMPUTERNAME
        measurement = 'headless view model probe; no window; real MainWindowViewModel and PreparedWorkspaceCatalogService'
        probe = 'tests/agent4/DqixUiPerfProbe'
        probeVersion = '1'
        probeWallMs = [double]$raw.probeWallMs
        harnessWallMs = [Math]::Round($wall.Elapsed.TotalMilliseconds, 3)
        rowCount = $rows.Count
        coldDefinition = 'first action for that page or item in this process'
        warmDefinition = 'second action for that page or item in the same process, app caches warm'
        notCovered = @('first frame (model viewport)', 'first frame (map viewport)', 'export', 'thumbnail paint of realized rows')
    }
    summary = $summary
    slowestFive = $slowest
    rows = $rows
}
$json = $report | ConvertTo-Json -Depth 10
[IO.File]::WriteAllText($jsonPath, $json, (New-Object Text.UTF8Encoding($false)))

$columns = $requiredFields
$csvRows = $rows | Select-Object $columns
$csvRows | Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding UTF8

Write-Output ("UI-PERF-REPORT|rows=" + $rows.Count + "|json=" + $jsonPath + "|csv=" + $csvPath)
Write-Output ("UI-PERF-META|appVersion=" + $appVersion + "|releaseCommit=" + $ReleaseCommit + "|harnessCommit=" + $harnessCommit + "|wallMs=" + [Math]::Round($wall.Elapsed.TotalMilliseconds, 1))
Write-Output 'UI-PERF-SLOWEST-FIVE|'
foreach ($item in $slowest) {
    Write-Output ("  {0} ms | {1} | {2} | {3} | {4} | {5} | items={6}" -f $item.elapsedMs, $item.temperature, $item.page, $item.surface, $item.fileType, $item.action, $item.itemCount)
}
