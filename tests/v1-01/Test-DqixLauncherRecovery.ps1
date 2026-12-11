# A launcher killed in the middle of unpacking must not leave a half application. The next start
# sweeps the .incoming folder and finishes the job.
param(
    [string]$Launcher = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\DQIXAssetExplorer.exe')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
if (-not (Test-Path $Launcher)) { Write-Host ('no launcher: ' + $Launcher); exit 1 }

$run = Join-Path $env:TEMP ('v1-01\recover-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$one = Join-Path $run 'download'
$ws = Join-Path $run 'ws'
$privateTemp = Join-Path $run 'systmp'
New-Item -ItemType Directory -Force -Path $one, $ws, $privateTemp | Out-Null
$exe = Join-Path $one 'DQIXAssetExplorer.exe'
Copy-Item $Launcher $exe
$apps = Join-Path $ws 'Runtime\app'

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) } else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

$oldTemp = $env:TEMP; $oldTmp = $env:TMP
$env:TEMP = $privateTemp; $env:TMP = $privateTemp
try {
    # Kill the first start while it is unpacking.
    $first = Start-Process $exe -ArgumentList @('-ConverterProbe', '-Workspace', $ws) -PassThru -NoNewWindow
    $deadline = (Get-Date).AddSeconds(60)
    $partial = $null
    while ((Get-Date) -lt $deadline) {
        if (Test-Path $apps) { $partial = @(Get-ChildItem $apps -Directory -Filter '.incoming-*' -ErrorAction SilentlyContinue) | Select-Object -First 1 }
        if ($partial) { break }
        Start-Sleep -Milliseconds 100
    }
    if ($partial) { Stop-Process -Id $first.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 1
    Check 'the kill left an .incoming folder' ($null -ne $partial) 'the unpack finished before the kill'
    # The exe can be inside a half folder; the hash file is what marks a finished unpack, and it is
    # written only after every entry is out, just before the folder moves into place.
    Check 'the half application is marked unfinished' (-not ($partial -and (Test-Path (Join-Path $partial.FullName 'payload.sha256')))) 'a finished marker exists in the half folder'
    Check 'the kill left no complete application folder' ((@(Get-ChildItem $apps -Directory | Where-Object { $_.Name -notlike '.*' })).Count -eq 0) 'a complete folder is there'

    # The next start sweeps the half folder and finishes.
    $out = Join-Path $run 'out.txt'; $err = Join-Path $run 'err.txt'
    $second = Start-Process $exe -ArgumentList @('-ConverterProbe', '-Workspace', $ws) -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out -RedirectStandardError $err
    $text = (Get-Content -Raw $out -ErrorAction SilentlyContinue) + (Get-Content -Raw $err -ErrorAction SilentlyContinue)
    Check 'the second start exits 0' ($second.ExitCode -eq 0) ('exit ' + $second.ExitCode + ': ' + $text)
    Check 'the half folder is gone' ((@(Get-ChildItem $apps -Directory -Filter '.incoming-*' -ErrorAction SilentlyContinue)).Count -eq 0) 'still there'
    $complete = @(Get-ChildItem $apps -Directory | Where-Object { $_.Name -notlike '.*' })
    Check 'the application is materialised once' ($complete.Count -eq 1) ($complete.Count.ToString() + ' folder(s)')
    Check 'the application is complete' ($complete.Count -eq 1 -and (Test-Path (Join-Path $complete[0].FullName 'payload.sha256'))) 'no hash file'
    Check 'the download folder still holds one file' ((Get-ChildItem $one -File).Count -eq 1) 'more files'
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp
}

Write-Host ("checks " + $checks + " failed " + $failed)
if ($failed -ne 0) { exit 1 }
exit 0
