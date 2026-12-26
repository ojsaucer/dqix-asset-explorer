# Reproducible performance measurements for the directive section 15 list, on one packaged exe.
#
# Runs only the modes that already exist in the app (-Version, -StartupProbe, -PerformanceProbe,
# -WorkerProbe, -CancelProbe) and copies what they print into performance-list.md and
# performance-list.csv. No number here is invented: a metric the probe did not print is written as
# "not measured".
#
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent2/Measure-DqixPerformanceList.ps1 `
#     -Exe <path to DQIXAssetExplorer.exe> -Workspace <prepared workspace root> -Out <empty folder> `
#     [-Inventory <universal-inventory.json>] [-Rom <dqix.nds>]
#
# The exe is run with -Workspace; the single-file build extracts itself under <workspace>\Runtime\bundle,
# so the first run is cold for the bundle and later runs are warm. Nothing in the workspace is deleted.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Inventory,
    [string]$Rom,
    [int]$TimeoutSeconds = 280
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Exe = [IO.Path]::GetFullPath($Exe)
$Workspace = [IO.Path]::GetFullPath($Workspace)
$Out = [IO.Path]::GetFullPath($Out)
if (!(Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "No executable at $Exe" }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "No workspace at $Workspace" }
if (!(Test-Path -LiteralPath $Out)) { [void][IO.Directory]::CreateDirectory($Out) }
$raw = Join-Path $Out 'raw'
if (!(Test-Path -LiteralPath $raw)) { [void][IO.Directory]::CreateDirectory($raw) }

function Quote([string]$Value) { return '"' + $Value.Replace('"', '\"') + '"' }

# One probe run. Returns wall ms, exit code and the peak working set seen in the app's process tree.
# The single-file exe restarts itself for a -Workspace run, so the tree is found by process name and
# start time after the launch, not by the started pid alone.
function Invoke-Probe([string]$Name, [string[]]$Arguments) {
    $argLine = ($Arguments | ForEach-Object { if ($_ -match '\s') { Quote $_ } else { $_ } }) -join ' '
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.Arguments = $argLine
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $launch = Get-Date
    $proc = [System.Diagnostics.Process]::Start($info)
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $peak = 0L
    while (-not $proc.HasExited -and $watch.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        # A packaged run may rename its process, so match the name prefix and the launch time.
        $candidates = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like 'DQIXAssetExplorer*' })
        foreach ($candidate in $candidates) {
            try {
                if ($candidate.StartTime -ge $launch.AddSeconds(-2) -and $candidate.WorkingSet64 -gt $peak) { $peak = $candidate.WorkingSet64 }
            } catch { }
        }
        Start-Sleep -Milliseconds 150
    }
    $finished = $proc.HasExited
    if (-not $finished) { try { $proc.Kill() } catch { }; $proc.WaitForExit(5000) | Out-Null }
    $watch.Stop()
    $text = $outTask.Result
    $errText = $errTask.Result
    $log = Join-Path $raw ($Name + '.log')
    [IO.File]::WriteAllText($log, ($text + $(if ($errText.Trim().Length -gt 0) { "`r`n--- STDERR ---`r`n" + $errText } else { '' })), (New-Object Text.UTF8Encoding($false)))
    return [pscustomobject]@{
        Name = $Name; WallMs = [Math]::Round($watch.Elapsed.TotalMilliseconds); Finished = $finished
        Exit = $(if ($finished) { $proc.ExitCode } else { 'timeout' }); PeakWorkingSetMb = [Math]::Round($peak / 1MB, 1)
        Text = $text; Log = $log; Arguments = $argLine
    }
}

$runs = [Collections.Generic.List[object]]::new()
$runs.Add((Invoke-Probe 'version-warm-1' @('-Version')))
$runs.Add((Invoke-Probe 'version-warm-2' @('-Version')))
$runs.Add((Invoke-Probe 'startup-probe' @('-Workspace', $Workspace, '-StartupProbe')))
$coldCache = Join-Path $Workspace ('startup-cache-perf-' + (Get-Date -Format 'yyyyMMddHHmmss'))
$perfArgs = @('-Workspace', $Workspace, '-PerformanceProbe', '-ColdCache', $coldCache, '-Out', (Join-Path $Out 'gltf'))
if ($Inventory) { $perfArgs += @('-Inventory', $Inventory) }
if ($Rom) { $perfArgs += @('-Rom', $Rom) }
$runs.Add((Invoke-Probe 'performance-probe' ([string[]]$perfArgs)))
if (Test-Path -LiteralPath $coldCache) { try { Remove-Item -LiteralPath $coldCache -Recurse -Force } catch { } }
$runs.Add((Invoke-Probe 'worker-probe' @('-Workspace', $Workspace, '-WorkerProbe', '-Screenshots', (Join-Path $Out 'worker'))))
$runs.Add((Invoke-Probe 'cancel-probe' @('-Workspace', $Workspace, '-CancelProbe', '-Screenshots', (Join-Path $Out 'cancel'))))

$perf = [ordered]@{}
$points = [ordered]@{}
$trace = [Collections.Generic.List[object]]::new()
foreach ($run in $runs) {
    foreach ($line in ($run.Text -split "`r?`n")) {
        if ($line -match '^PERF\|(?<name>[^|]+)\|(?<value>.+)$') {
            # A later probe prints "not measured" for a metric an earlier probe measured; keep the number.
            $metricName = $Matches['name'].Trim(); $metricValue = $Matches['value'].Trim()
            if (!$perf.Contains($metricName) -or ($perf[$metricName] -notmatch '^-?\d+$' -and $metricValue -match '^-?\d+$')) { $perf[$metricName] = $metricValue }
        }
        elseif ($line -match '^POINT\|(?<name>[^|]+)\|(?<value>.*)$') { $points[$Matches['name'].Trim()] = $Matches['value'].Trim() }
        elseif ($line -match '^TRACE\|(?<phase>[^|]+)\|(?<kind>[^|]+)\|(?<ms>[^|]+)\|') { $trace.Add([pscustomobject]@{ Phase = $Matches['phase']; Kind = $Matches['kind']; Ms = [double]$Matches['ms'] }) }
    }
}

$rows = [Collections.Generic.List[object]]::new()
function Get-CancelValue([string]$Prefix) {
    $text = @($runs | Where-Object { $_.Name -eq 'cancel-probe' })[0].Text
    foreach ($line in ($text -split "`r?`n")) {
        if ($line -match ('^' + [regex]::Escape($Prefix) + '.*?stopped (?<ms>\d+) ms')) { return $Matches['ms'] + ' ms' }
    }
    return 'not measured'
}
function Add-Row([string]$Item, [string]$Metric, [string]$Value, [string]$Target, [string]$Source) {
    $rows.Add([pscustomobject]@{ Item = $Item; Metric = $Metric; Value = $Value; Target = $Target; Source = $Source })
}
function Perf([string]$Name) { if ($perf.Contains($Name)) { return [string]$perf[$Name] } else { return 'not measured (not printed)' } }
function Point([string]$Name) { if ($points.Contains($Name)) { return [string]$points[$Name] } else { return 'not measured (not printed)' } }
$startup = @($runs | Where-Object { $_.Name -eq 'startup-probe' })[0]
$perfRun = @($runs | Where-Object { $_.Name -eq 'performance-probe' })[0]

Add-Row 'cold startup' 'first launch, fresh bundle extraction' 'run with DOTNET_BUNDLE_EXTRACT_BASE_DIR on an empty folder; see the baseline doc' 'under 10 s (warm target)' '-StartupProbe with a fresh extraction base'
Add-Row 'warm startup' 'load.window_cold_start (process start to window ready)' (Perf 'load.window_cold_start') 'under 10 s' '-StartupProbe'
Add-Row 'warm startup' 'external wall time of the -StartupProbe run' ([string]$startup.WallMs + ' ms') 'under 10 s' 'process timer'
Add-Row 'workspace loading' 'load.workspace_open' (Perf 'load.workspace_open') 'no separate target' '-PerformanceProbe'
Add-Row 'first viewer opening' 'load.startup.viewer_construct + attach_maps + attach_packages + window_create + window_paint' ((Perf 'load.startup.viewer_construct') + ' / ' + (Perf 'load.startup.attach_maps') + ' / ' + (Perf 'load.startup.attach_packages') + ' / ' + (Perf 'load.startup.window_create') + ' / ' + (Perf 'load.startup.window_paint') + ' ms') 'no separate target' '-StartupProbe'
Add-Row 'inventory loading' 'load.inventory_load' (Perf 'load.inventory_load') 'under 3 s' '-PerformanceProbe'
Add-Row 'inventory loading' 'load.all_files_first_page' (Perf 'load.all_files_first_page') 'under 3 s (with load)' '-PerformanceProbe'
Add-Row 'pagination' 'load.all_files_page_change' (Perf 'load.all_files_page_change') 'under 500 ms' '-PerformanceProbe'
Add-Row 'search latency' 'load.all_files_search' (Perf 'load.all_files_search') 'under 500 ms' '-PerformanceProbe'
Add-Row 'filter latency' 'load.all_files_filter' (Perf 'load.all_files_filter') 'under 500 ms' '-PerformanceProbe'
Add-Row 'sorting latency' 'no probe metric in this exe' 'not measured' 'under 500 ms' '-'
Add-Row 'thumbnail generation' 'no probe metric in this exe' 'not measured' 'no separate target' '-'
Add-Row 'model loading' 'load.model' (Perf 'load.model') 'no separate target' '-PerformanceProbe'
Add-Row 'model loading' 'load.model_preview_first_frame' (Perf 'load.model_preview_first_frame') 'under 5 s (initial preview)' '-PerformanceProbe'
Add-Row 'map loading' 'load.map_2d / load.area_3d' ((Perf 'load.map_2d') + ' / ' + (Perf 'load.area_3d') + ' ms') 'under 5 s (gameplay/map)' '-PerformanceProbe'
Add-Row 'player preview initialization' 'no probe metric in this exe' 'not measured' 'under 5 s' '-'
Add-Row 'animation switching' 'no probe metric in this exe' 'not measured' 'under 500 ms' '-'
Add-Row 'individual exports' 'load.all_files_export_single / load.export' ((Perf 'load.all_files_export_single') + ' / ' + (Perf 'load.export') + ' ms') 'no separate target' '-PerformanceProbe'
Add-Row 'batch exports' 'load.all_files_export_batch (100 files)' (Perf 'load.all_files_export_batch') 'no separate target' '-PerformanceProbe'
Add-Row 'memory usage' 'all_files_browse_working_set_mb / all_files_export_peak_working_set_mb' ((Point 'all_files_browse_working_set_mb') + ' / ' + (Point 'all_files_export_peak_working_set_mb') + ' MB') 'no separate target' '-PerformanceProbe POINT'
Add-Row 'memory usage' 'peak working set seen in the app process tree' ([string]$perfRun.PeakWorkingSetMb + ' MB') 'no separate target' 'process sampler'
Add-Row 'cancellation latency' 'catalog cancel stop time' (Get-CancelValue 'catalog:') 'no separate target' '-CancelProbe'
Add-Row 'cancellation latency' 'gameplay load cancel stop time' (Get-CancelValue 'gameplay load:') 'no separate target' '-CancelProbe'
Add-Row 'application closing' 'no probe metric in this exe' 'not measured' 'under 2 s' '-'

$md = [Collections.Generic.List[string]]::new()
$md.Add('# Performance list, directive section 15')
$md.Add('')
$md.Add('Exe: `' + $Exe + '`')
$md.Add('Workspace: `' + $Workspace + '`')
$md.Add('')
$md.Add('| Item | Metric | Value | Target | Source |')
$md.Add('| --- | --- | --- | --- | --- |')
foreach ($row in $rows) { $md.Add('| ' + $row.Item + ' | ' + $row.Metric + ' | ' + $row.Value + ' | ' + $row.Target + ' | ' + $row.Source + ' |') }
$md.Add('')
$md.Add('## Probe runs')
$md.Add('')
$md.Add('| Run | Exit | Wall ms | Peak working set MB |')
$md.Add('| --- | ---: | ---: | ---: |')
foreach ($run in $runs) { $md.Add('| ' + $run.Name + ' | ' + $run.Exit + ' | ' + $run.WallMs + ' | ' + $run.PeakWorkingSetMb + ' |') }
$md.Add('')
if ($trace.Count -gt 0) {
    $md.Add('## Startup trace (top 20 phases, ms)')
    $md.Add('')
    $md.Add('| Phase | Kind | ms |')
    $md.Add('| --- | --- | ---: |')
    foreach ($sample in @($trace | Sort-Object -Property Ms -Descending | Select-Object -First 20)) {
        $md.Add('| ' + $sample.Phase + ' | ' + $sample.Kind + ' | ' + [Math]::Round($sample.Ms, 1) + ' |')
    }
    $md.Add('')
}
[IO.File]::WriteAllLines((Join-Path $Out 'performance-list.md'), $md, (New-Object Text.UTF8Encoding($false)))
$csv = @('Item,Metric,Value,Target,Source') + @($rows | ForEach-Object { (($_.Item, $_.Metric, $_.Value, $_.Target, $_.Source | ForEach-Object { '"' + ([string]$_).Replace('"', '""') + '"' }) -join ',') })
[IO.File]::WriteAllLines((Join-Path $Out 'performance-list.csv'), $csv, (New-Object Text.UTF8Encoding($false)))

Write-Output ('Wrote ' + (Join-Path $Out 'performance-list.md'))
$failed = @($runs | Where-Object { $_.Exit -ne 0 }).Count
if ($failed -gt 0) { Write-Output ('Runs with non-zero exit: ' + $failed); exit 1 }
exit 0
