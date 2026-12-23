# Named load metrics, from one run of the shipped binary.
# The probe prints "PERF|<name>|<ms>" and this script only copies what it printed, so no number here
# is invented. An item that needs a window is written as "not measured: needs window" in its own row.
# The script fails when any fixed name is missing from the probe output.
param(
    [string]$WorkspacePath = $env:DQIX_V1_WORKSPACE,
    [string]$Out,
    [string]$Model,
    [string]$Archive,
    [string]$Sound,
    [string]$Rom,
    [string]$Inventory,
    [string]$InventoryOut
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $WorkspacePath) { $WorkspacePath = (Join-Path $env:TEMP 'dqix-ws-nops2') }
$appExe = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe'
$appDll = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
$dotnetHost = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'

$names = @(
    'load.window_cold_start',
    'load.workspace_open',
    'load.catalog_build',
    'load.inventory_build',
    'load.inventory_load',
    'load.all_files_first_page',
    'load.all_files_page_change',
    'load.all_files_search',
    'load.all_files_filter',
    'load.all_files_selection',
    'load.all_files_open_in_viewer',
    'load.all_files_nested_navigation',
    'load.all_files_hex',
    'load.all_files_export_single',
    'load.all_files_export_batch',
    'load.all_files_hash_verify',
    'load.map_2d',
    'load.area_3d',
    'load.model',
    'load.movie',
    'load.audio',
    'load.archive_expand',
    'load.model_preview_first_frame',
    'load.texture_page',
    'load.export',
    'load.export_verify'
)

if (-not (Test-Path -LiteralPath $WorkspacePath -PathType Container)) { throw "The workspace is not there: $WorkspacePath" }
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf)) { throw "Build the desktop app first: $appDll is missing." }
if (-not $Out) { $Out = Join-Path $WorkspacePath ('Diagnostics\performance-' + (Get-Date -Format 'yyyy-MM-dd')) }
New-Item -ItemType Directory -Path $Out -Force | Out-Null
# A cold cache is emptied on purpose: it is this script's own folder inside the workspace, which the
# cache guard accepts because the workspace is the owner's folder. It is removed at the end.
$coldCache = Join-Path $WorkspacePath ('startup-cache-perf-' + (Get-Date -Format 'yyyyMMddHHmmss'))
# The folder is not created here: the app makes it with its own private permissions, and refuses a
# folder that already exists with inherited ones.
if (Test-Path -LiteralPath $coldCache) { Remove-Item -LiteralPath $coldCache -Recurse -Force }
$gltfOut = Join-Path $Out 'gltf'

$arguments = @('-PerformanceProbe', '-Workspace', $WorkspacePath, '-ColdCache', $coldCache, '-Out', $gltfOut)
if ($Model) { $arguments += @('-Model', $Model) }
if ($Archive) { $arguments += @('-Archive', $Archive) }
if ($Sound) { $arguments += @('-Sound', $Sound) }
if ($Rom) { $arguments += @('-Rom', $Rom) }
if ($Inventory) { $arguments += @('-Inventory', $Inventory) }
if ($InventoryOut) { $arguments += @('-InventoryOut', $InventoryOut) }

$log = Join-Path $Out 'probe.log'
$host_ = if (Test-Path -LiteralPath $appExe -PathType Leaf) { $appExe } else { $dotnetHost }
if ($host_ -eq $appExe) { & $appExe @arguments 2>&1 | Tee-Object -FilePath $log | Out-Null }
else { & $dotnetHost $appDll @arguments 2>&1 | Tee-Object -FilePath $log | Out-Null }
$exit = $LASTEXITCODE

$found = [ordered]@{}
foreach ($line in Get-Content -LiteralPath $log) {
    if ($line -match '^PERF\|(?<name>[^|]+)\|(?<value>.+)$') {
        $found[$Matches['name'].Trim()] = $Matches['value'].Trim()
    }
}

$missing = @($names | Where-Object { -not $found.Contains($_) })
if ($missing.Count -gt 0) {
    Write-Host ('FAIL: the probe printed no line for: ' + ($missing -join '; '))
    exit 1
}
if ($exit -ne 0) { Write-Host "FAIL: the probe exited $exit"; exit 1 }

$stageNames = @($found.Keys | Where-Object { $_ -like 'load.prep_stage.*' } | Sort-Object)
$allNames = @($names) + $stageNames
$stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
$csv = Join-Path $Out 'performance.csv'
$rows = foreach ($name in $allNames) {
    $value = $found[$name]
    $status = if ($value -match '^\d+$') { 'measured' } elseif ($value -like 'not measured*') { $value } else { 'unreadable' }
    [pscustomobject]@{ Measure = $name; Value = $value; Status = $status }
}
$rows | Export-Csv -LiteralPath $csv -NoTypeInformation -Encoding UTF8

$md = Join-Path $Out 'performance.md'
$table = @()
$table += "| Measure | Value | Status |"
$table += "|---|---:|---|"
foreach ($row in $rows) {
    $unit = if ($row.Value -match '^\d+$') { ' ms' } else { '' }
    $table += ('| ' + $row.Measure + ' | ' + $row.Value + $unit + ' | ' + $row.Status + ' |')
}
$text = @(
    '# Performance, named load metrics',
    '',
    ('Run: ' + $stamp),
    ('Workspace: ' + $WorkspacePath),
    ('Probe log: ' + $log),
    '',
    $table,
    '',
    'Every value above is copied from the probe output. A row that says "not measured: needs window" was not measured.'
)
[IO.File]::WriteAllLines($md, $text, (New-Object System.Text.UTF8Encoding($false)))

if (Test-Path -LiteralPath $coldCache) { Remove-Item -LiteralPath $coldCache -Recurse -Force }
$rows | Format-Table -AutoSize | Out-String | Write-Host
Write-Host ("PASS: {0} measures written to {1} and {2}. Probe exit {3}." -f $rows.Count, $csv, $md, $exit)
exit 0
