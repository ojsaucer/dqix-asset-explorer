# Proves the one shipped file runs from a folder that holds nothing else, and that the launcher keeps
# the application's temporary work inside the workspace: nothing appears in the system TEMP folder or
# in the local application data folder.
param(
    [string]$Launcher = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\DQIXAssetExplorer.exe')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) } else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}
if (-not (Test-Path $Launcher)) { Write-Host ('no launcher: ' + $Launcher); exit 1 }

$run = Join-Path $env:TEMP 'v1-01\one-file'
if (Test-Path $run) { Remove-Item -Recurse -Force $run }
$one = Join-Path $run 'download'
$ws = Join-Path $run 'workspace'
New-Item -ItemType Directory -Force -Path $one, $ws | Out-Null
$exe = Join-Path $one 'DQIXAssetExplorer.exe'
Copy-Item $Launcher $exe
Check 'the download folder holds one file' ((Get-ChildItem $one -File).Count -eq 1) ((Get-ChildItem $one | ForEach-Object { $_.Name }) -join ',')

# The launcher and the application inherit these two folders, empty and private to this test, so
# anything either of them writes is attributable. The real folders are watched as well, but other
# programs share them, so what appears there is reported and not counted against the product.
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
New-Item -ItemType Directory -Force -Path $privateTemp, $privateLocal | Out-Null
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal

$temp = $privateTemp
$local = $privateLocal
$tempBefore = @(Get-ChildItem $temp -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$localBefore = @(Get-ChildItem $local -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$netBefore = @(if (Test-Path (Join-Path $temp '.net')) { Get-ChildItem (Join-Path $temp '.net') | ForEach-Object { $_.Name } } else { @() })

function RunLauncher([string[]]$argv) {
    $o = Join-Path $run ('out-' + [Guid]::NewGuid().ToString('N') + '.txt')
    $e = Join-Path $run ('err-' + [Guid]::NewGuid().ToString('N') + '.txt')
    $process = Start-Process $exe -ArgumentList $argv -Wait -PassThru -NoNewWindow -RedirectStandardOutput $o -RedirectStandardError $e
    $text = ''
    if (Test-Path $o) { $text += (Get-Content -Raw $o) }
    if (Test-Path $e) { $text += (Get-Content -Raw $e) }
    Remove-Item $o, $e -Force -ErrorAction SilentlyContinue
    return @{ Code = $process.ExitCode; Text = $text }
}

$watch = [Diagnostics.Stopwatch]::StartNew()
$r = RunLauncher @('-ConverterProbe', '-Workspace', $ws)
$out = $r.Text
$code = $r.Code
$watch.Stop()
Check 'the one file runs and exits 0' ($code -eq 0) ("exit " + $code + ": " + $out)
Check 'the probe prints the workspace' ($out -match [regex]::Escape($ws)) ($out -join ' ')
Check 'the probe prints a converter' (($out -join "`n") -match 'converter: .+apicula\.exe') ($out -join ' ')
Check 'the probe prints a staging folder in the workspace' (($out -join "`n") -match ('staging: ' + [regex]::Escape($ws))) ($out -join ' ')

$apps = Join-Path $ws 'Runtime\app'
$payload = @(Get-ChildItem $apps -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike '.*' })
Check 'the application was materialised under Runtime' ($payload.Count -eq 1) ('folders: ' + ($payload | ForEach-Object { $_.Name }) -join ',')
Check 'the application exe is there' ($payload.Count -eq 1 -and (Test-Path (Join-Path $payload[0].FullName 'DQIXAssetExplorer.exe'))) 'missing'
Check 'the loose source files travel with it' ($payload.Count -eq 1 -and (Test-Path (Join-Path $payload[0].FullName 'DqixModelResources.cs'))) 'missing'
Check 'the preparation manifest travels with it' ($payload.Count -eq 1 -and (Test-Path (Join-Path $payload[0].FullName 'dqix-preparation-manifest.json'))) 'missing'
Check 'the bundle extraction base is in the workspace' (Test-Path (Join-Path $ws 'Runtime\bundle')) 'missing'
# The native libraries ship beside the application, so a start extracts nothing at all; the base is
# made ready for the next start and stays empty.
$extracted = @(Get-ChildItem (Join-Path $ws 'Runtime\bundle') -Recurse -File -ErrorAction SilentlyContinue)
Check 'the bundle base is made ready and stays empty' ($extracted.Count -eq 0) ($extracted.Count.ToString() + ' file(s)')
$probe = ($out -join "`n")
$match = [regex]::Match($probe, 'converter: (.+apicula\.exe)')
Check 'the converter came from the workspace' ($match.Success -and $match.Groups[1].Value.StartsWith($ws, [StringComparison]::OrdinalIgnoreCase)) $match.Groups[1].Value
Check 'no Staging left behind' ((Get-ChildItem (Join-Path $ws 'Staging') -Recurse -File -ErrorAction SilentlyContinue).Count -eq 0) 'files left'

$tempAfter = @(Get-ChildItem $temp -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$localAfter = @(Get-ChildItem $local -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$newTemp = @($tempAfter | Where-Object { $tempBefore -notcontains $_ })
$newLocal = @($localAfter | Where-Object { $localBefore -notcontains $_ })
$netAfter = @(if (Test-Path (Join-Path $temp '.net')) { Get-ChildItem (Join-Path $temp '.net') | ForEach-Object { $_.Name } } else { @() })
$newNet = @($netAfter | Where-Object { $netBefore -notcontains $_ })
Check 'the private TEMP folder stayed empty' ($newTemp.Count -eq 0) ($newTemp -join ',')
Check 'nothing appeared under a .net extraction base' ($newNet.Count -eq 0) ($newNet -join ',')
Check 'the private local application data folder stayed empty' ($newLocal.Count -eq 0) ($newLocal -join ',')

# A second start reuses the materialised application and does not extract it again.
Check 'the application folder is named by its payload hash' ($payload.Count -eq 1 -and $payload[0].Name -match '^[0-9a-f]{16}$') ($payload | ForEach-Object { $_.Name })
$appExe = Join-Path $payload[0].FullName 'DQIXAssetExplorer.exe'
$stamp = (Get-Item $appExe).LastWriteTimeUtc
$again = RunLauncher @('-ConverterProbe', '-Workspace', $ws)
Check 'a second start exits 0' ($again.Code -eq 0) ($again.Text + ' exit ' + $again.Code)
Check 'a second start keeps the same application' ((Get-Item $appExe).LastWriteTimeUtc -eq $stamp) 'rewritten'
Check 'a second start adds no second application' ((@(Get-ChildItem $apps -Directory | Where-Object { $_.Name -notlike '.*' })).Count -eq 1) 'a second folder appeared'

# A workspace it cannot write must fail loudly: a non-zero exit and one clear reason. System32 is
# refused to an unelevated user on every supported Windows install.
$denied = Join-Path $env:SystemRoot ('System32\dqix-launch-denied-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$bad = RunLauncher @('-ConverterProbe', '-Workspace', $denied)
$launcherLines = @(($bad.Text -split "`r?`n") | Where-Object { $_ -match '^launcher:' -and $_.Trim().Length -gt 0 })
Check 'a workspace it cannot write exits non-zero' ($bad.Code -ne 0) ("exit " + $bad.Code + ": " + $bad.Text)
Check 'the failure prints one clear reason' ($launcherLines.Count -eq 1 -and $launcherLines[0] -match 'could not start' -and $launcherLines[0] -match 'denied') ($launcherLines -join ' | ')

Write-Host ("checks " + $checks + " failed " + $failed + " elapsed_ms " + $watch.ElapsedMilliseconds)
if ($failed -ne 0) { exit 1 }
exit 0
