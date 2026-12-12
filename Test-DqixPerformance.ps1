# The eight numbers this project measures, from one run of the shipped binary.
# The probe prints "PERF|<name>|<ms>" and this script only copies what it printed, so no number here
# is invented. An item that needs a window is written as "not measured: needs window" in its own row.
# The script fails when any of the eight names is missing from the probe output.
param(
    [string]$WorkspacePath = $env:DQIX_V1_WORKSPACE,
    [string]$Out,
    [string]$Model,
    [string]$Archive,
    [string]$Sound
)
$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
if (-not $WorkspacePath) { $WorkspacePath = 'C:\Users\johnn\Desktop\dqix-ws-nops2' }
$appExe = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe'
$appDll = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
$dotnetHost = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'

$names = @(
    'cold start to first window visible',
    'open the prepared workspace and reach the asset tree',
    'full catalog build on the retail ROM',
    'expand one archive to its members',
    'first frame of a model preview',
    'draw one texture page',
    'open the sound browser list',
    'export one model to glTF'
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

$stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
$csv = Join-Path $Out 'performance.csv'
$rows = foreach ($name in $names) {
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
    '# Performance, eight numbers',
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
Write-Host ("PASS: eight measures written to {0} and {1}. Probe exit {2}." -f $csv, $md, $exit)
exit 0
