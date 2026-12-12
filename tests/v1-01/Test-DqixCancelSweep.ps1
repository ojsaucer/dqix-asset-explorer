# INF cancel sweep. Each long operation starts, is asked to stop, and the probe prints the measured
# time from the request to the operation's own stop, with the data files it left. A cancelled run
# must stop within 250 ms and leave no data file. Operations with no cancel token are named as GAPs,
# so a missing stop is a reported defect, not a silent pass.
#
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixCancelSweep.ps1
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658',
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'),
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'),
    [string]$ModelArchive = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\chara_sub\s224a.chr',
    [string]$Movie = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\movie\TD_nouhin_DS_form.mods',
    [string]$RomPath = 'C:\Users\johnn\Desktop\dqix modding\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $App)) { throw "Build the application first: $App" }
if (-not (Test-Path $Workspace)) { throw "The prepared workspace is missing: $Workspace" }
if (-not (Test-Path $ModelArchive)) { throw "The model archive is missing: $ModelArchive" }
if (-not (Test-Path $Movie)) { throw "The movie is missing: $Movie" }

$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('sweep-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
$cwd = Join-Path $run 'cwd'
foreach ($folder in @($run, $privateTemp, $privateLocal, $cwd)) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }

$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $Detail" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Tree([string]$Root) {
    $map = @{}
    if (-not (Test-Path $Root)) { return $map }
    foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -File -Force -ErrorAction SilentlyContinue) {
        $map[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash + ':' + $file.Length
    }
    return $map
}
function Q([string]$Value) { return '"' + $Value + '"' }
function Run([string[]]$Arguments, [string]$Log) {
    $err = $Log + '.err.txt'
    $process = Start-Process -FilePath $Dotnet -ArgumentList $Arguments -WorkingDirectory $cwd `
        -Wait -PassThru -NoNewWindow -RedirectStandardOutput $Log -RedirectStandardError $err
    $text = (Get-Content -LiteralPath $Log -Raw -ErrorAction SilentlyContinue) + (Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue)
    return @{ Code = $process.ExitCode; Text = $text }
}

# A real model and a real DAE: the extractor and the in-process DAE reader both get a turn.
$model = Join-Path $run 's224a.nsbmd'
$extracted = Run @((Q $App), '-ArchiveMember', (Q $ModelArchive), '-Index', '1', '-Out', (Q $model), '-Workspace', (Q $Workspace)) (Join-Path $run 'extract.txt')
Assert 'the model member is extracted' ($extracted.Code -eq 0 -and (Test-Path $model)) ("exit " + $extracted.Code + ": " + $extracted.Text)
$converted = Run @((Q $App), '-ApiculaProbe', (Q $model), '-Workspace', (Q $Workspace)) (Join-Path $run 'apicula.txt')
$dae = @(Get-ChildItem (Join-Path $Workspace 'Staging\apicula') -Recurse -Filter *.dae -File -ErrorAction SilentlyContinue) | Select-Object -First 1
if ($dae -ne $null) {
    $daePath = Join-Path $run 'model.dae'
    Copy-Item -LiteralPath $dae.FullName -Destination $daePath
    Assert 'a DAE was produced for the model decode' (Test-Path $daePath) 'no copy'
} else {
    $daePath = ''
    Write-Host 'NOTE: no DAE was produced, so the model decode is a reported gap'
}

$rom = $RomPath
if (-not (Test-Path $rom)) { $rom = ''; Write-Host 'NOTE: no ROM, so preparation is a reported skip' }

$arguments = @((Q $App), '-CancelSweep', '-Workspace', (Q $Workspace), '-CancelAfter', '400', '-Model', (Q $model), '-Movie', (Q $Movie))
if ($daePath) { $arguments += @('-Dae', (Q $daePath)) }
if ($rom) { $arguments += @('-RomPath', (Q $rom)) }

$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
try { $sweep = Run $arguments (Join-Path $run 'sweep.txt') }
finally { $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal }
Write-Host $sweep.Text
Assert 'the cancel sweep exits 0' ($sweep.Code -eq 0) ("exit " + $sweep.Code + ": " + $sweep.Text)

$results = @{}
foreach ($match in [regex]::Matches($sweep.Text, '(?m)^RESULT\|([^|]+)\|ack=(-?[0-9]+)\|state=([^|]+)\|before=([0-9]+)\|after=([0-9]+)\|left=([0-9]+)\|total=(-?[0-9]+)')) {
    $results[$match.Groups[1].Value] = @{
        Ack = [int]$match.Groups[2].Value
        State = $match.Groups[3].Value
        Before = [int]$match.Groups[4].Value
        After = [int]$match.Groups[5].Value
        Left = [int]$match.Groups[6].Value
        Total = [int]$match.Groups[7].Value
    }
}
$required = @('catalog', 'preparation', 'extraction', 'model-decode', 'video', 'texture-export', 'gameplay-export', 'texture-decode', 'thumbnail')
foreach ($name in $required) {
    Assert ("the sweep reports " + $name) ($results.ContainsKey($name)) (($results.Keys | Sort-Object) -join ',')
}
$cancelled = @($results.Keys | Where-Object { $results[$_].State -eq 'cancelled' })
Write-Host ('cancelled operations (' + $cancelled.Count + '): ' + ($cancelled -join ', '))
Assert 'at least six operations were cancelled while they ran' ($cancelled.Count -ge 6) ($cancelled -join ',')
foreach ($name in $results.Keys) {
    $result = $results[$name]
    Assert ("the " + $name + " operation did not hang or fail") ($result.State -ne 'hung' -and $result.State -notlike 'failed*') ($result.State)
    if ($result.State -eq 'cancelled') {
        Assert ("the " + $name + " stopped within 250 ms of the request") ($result.Ack -ge 0 -and $result.Ack -le 250) ($result.Ack.ToString() + ' ms')
        Assert ("the " + $name + " started with no data file") ($result.Before -eq 0) ($result.Before.ToString() + ' file(s) before')
        Assert ("the " + $name + " left no data file") ($result.Left -eq 0 -and $result.After -eq 0) ($result.After.ToString() + ' file(s) after')
    } else {
        Write-Host ('NOTE: ' + $name + ' completed before the cancel in ' + $result.Total + ' ms')
    }
}
$gaps = @([regex]::Matches($sweep.Text, '(?m)^GAP\|([^|]+)\|') | ForEach-Object { $_.Groups[1].Value })
Write-Host ('reported gaps: ' + ($gaps -join ', '))
$known = @('audio-render', 'gltf-export', 'map-export', 'font-export', 'package-export', 'model-decode')
$unknown = @($gaps | Where-Object { $known -notcontains $_ })
Assert 'every gap has a known cause' ($unknown.Count -eq 0) ($unknown -join ',')

$rootMatch = [regex]::Match($sweep.Text, '(?m)^root: (.+)$')
if ($rootMatch.Success) {
    $root = $rootMatch.Groups[1].Value.Trim()
    Assert 'the sweep root is under the workspace' ($root.StartsWith($Workspace, [StringComparison]::OrdinalIgnoreCase)) $root
}
Assert 'the private TEMP folder stayed empty' ((Tree $privateTemp).Count -eq 0) 'files in TEMP'
Assert 'the private LOCALAPPDATA folder stayed empty' ((Tree $privateLocal).Count -eq 0) 'files in LOCALAPPDATA'
Assert 'the current directory stayed empty' ((Tree $cwd).Count -eq 0) ((Tree $cwd).Keys -join ',')

Write-Host ''
Write-Host ("PASS: {0} cancel sweep checks. Evidence: {1}" -f $script:checks, $run)
exit 0
