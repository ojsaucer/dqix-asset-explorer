# Diagnosis helper, not a gate suite: runs the movie probe from the one file until the window stalls,
# then records the managed stack of every thread of the application process and a full dump.
param(
    [string]$Launcher = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\DQIXAssetExplorer.exe'),
    [int]$Attempts = 10
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$stackTool = Join-Path $env:USERPROFILE '.dotnet\tools\dotnet-stack.exe'
$dumpTool = Join-Path $env:USERPROFILE '.dotnet\tools\dotnet-dump.exe'
$movie = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\movie\TD_nouhin_DS_form.mods'
$run = Join-Path $env:TEMP 'v1-01\stall'
if (-not (Test-Path (Join-Path $run 'download\DQIXAssetExplorer.exe'))) {
    New-Item -ItemType Directory -Force -Path (Join-Path $run 'download'), (Join-Path $run 'ws') | Out-Null
    Copy-Item $Launcher (Join-Path $run 'download\DQIXAssetExplorer.exe')
}
$exe = Join-Path $run 'download\DQIXAssetExplorer.exe'
$ws = Join-Path $run 'ws'

for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
    $out = Join-Path $run ('out' + $attempt)
    $log = Join-Path $run ('probe' + $attempt + '.txt')
    $err = Join-Path $run ('probe' + $attempt + '.err')
    $process = Start-Process $exe -ArgumentList @('-MovieProbe', $movie, '-Out', $out, '-Workspace', $ws) -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $err
    $app = $null
    $started = Get-Date
    $sawFrames = $false
    $lastText = ''
    $lastChange = Get-Date
    $stalled = $false
    while (((Get-Date) - $started).TotalSeconds -lt 40) {
        Start-Sleep -Milliseconds 300
        if (-not $app) {
            $candidate = Get-CimInstance Win32_Process -Filter "Name='DQIXAssetExplorer.exe'" -ErrorAction SilentlyContinue |
                Where-Object { $_.ExecutablePath -like '*\Runtime\app\*' -and $_.CommandLine -like '*-MovieProbe*' } | Select-Object -First 1
            if ($candidate) { $app = $candidate }
        }
        $text = ''
        if (Test-Path $log) { $text = Get-Content -Raw $log -ErrorAction SilentlyContinue }
        if ($text -match 'frames shown:') { $sawFrames = $true }
        if ($text -ne $lastText) { $lastText = $text; $lastChange = Get-Date }
        if ($sawFrames -and $text -notmatch 'status:' -and ((Get-Date) - $lastChange).TotalSeconds -gt 8) { $stalled = $true; break }
        if ($text -match 'status:') { break }
        if ($process.HasExited) { break }
    }
    $pidText = if ($app) { $app.ProcessId } else { 'not found' }
    Write-Host ("attempt " + $attempt + ": frames=" + $sawFrames + " stalled=" + $stalled + " app pid=" + $pidText)
    if ($stalled -and $pidText -ne 'not found') {
        & $stackTool report -p $pidText > (Join-Path $run 'stack.txt') 2>&1
        Write-Host ("stack written: " + (Join-Path $run 'stack.txt'))
        & $dumpTool collect -p $pidText --type Full -o (Join-Path $run 'stall.dmp') 2>&1 | Select-Object -Last 2
        Write-Host 'stall reproduced and recorded'
        Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        exit 0
    }
    Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 1
}
Write-Host 'no stall in the attempts allowed'
exit 1
