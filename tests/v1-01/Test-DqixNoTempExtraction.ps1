# The shipped application must never unpack itself into the system TEMP folder, whether it is started
# by the launcher, by a person, or by a build. TEMP is pointed at an empty private folder, so a file
# that appears there is attributable.
param(
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\stage\DQIXAssetExplorer.exe')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
if (-not (Test-Path $App)) { Write-Host ('no published application: ' + $App); exit 1 }

$run = Join-Path $env:TEMP ('v1-01\notemp-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$ws = Join-Path $run 'ws'
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
New-Item -ItemType Directory -Force -Path $ws, $privateTemp, $privateLocal | Out-Null

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) } else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}
function RunDirect([string[]]$argv) {
    $out = Join-Path $run ('out-' + [Guid]::NewGuid().ToString('N') + '.txt')
    $err = Join-Path $run ('err-' + [Guid]::NewGuid().ToString('N') + '.txt')
    $process = Start-Process $App -ArgumentList $argv -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out -RedirectStandardError $err
    $text = (Get-Content -Raw $out -ErrorAction SilentlyContinue) + (Get-Content -Raw $err -ErrorAction SilentlyContinue)
    return @{ Code = $process.ExitCode; Text = $text }
}

$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
Remove-Item Env:\DOTNET_BUNDLE_EXTRACT_BASE_DIR -ErrorAction SilentlyContinue
Remove-Item Env:\DQIX_BOOTSTRAPPED -ErrorAction SilentlyContinue
try {
    $first = RunDirect @('-ConverterProbe', '-Workspace', $ws)
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal
}
Check 'the direct start runs' ($first.Code -eq 0) ('exit ' + $first.Code + ': ' + $first.Text)
$left = @(Get-ChildItem $privateTemp -Recurse -File -ErrorAction SilentlyContinue)
$top = @(Get-ChildItem $privateTemp -ErrorAction SilentlyContinue)
Check 'TEMP holds no host extraction' ($left.Count -eq 0) ($left.Count.ToString() + ' file(s) under ' + (($top | ForEach-Object { $_.Name }) -join ','))
Check 'the local application data folder stayed empty' ((@(Get-ChildItem $privateLocal -Recurse -File -ErrorAction SilentlyContinue)).Count -eq 0) 'files there'
$appFolder = @(Get-ChildItem (Join-Path $ws 'Runtime\app') -Directory -ErrorAction SilentlyContinue)
Write-Host ('workspace app folders: ' + $appFolder.Count + '; private TEMP entries: ' + $top.Count)

Write-Host ("checks " + $checks + " failed " + $failed)
if ($failed -ne 0) { exit 1 }
exit 0
