# INF-02 runtime write audit. The one-file download runs a real movie export (so the FFmpeg child
# runs too) with private, empty TEMP and LOCALAPPDATA. Watchers and before/after snapshots cover the
# download folder, the install folder, the current directory, the private folders, the roaming
# profile and the user profile. Every path the run creates is printed.
#
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixRuntimeWrites.ps1
param(
    [string]$Launcher = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\DQIXAssetExplorer.exe'),
    [string]$Movie = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\movie\TD_nouhin_DS_form.mods'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not (Test-Path $Launcher)) { throw "No one-file launcher: $Launcher" }
if (-not (Test-Path $Movie)) { throw "No movie for the export: $Movie" }

$run = Join-Path $env:TEMP ('v1-01\writes-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$download = Join-Path $run 'download'
$ws = Join-Path $run 'workspace'
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
$cwd = Join-Path $run 'cwd'
$install = Split-Path -Parent (Resolve-Path $Launcher)
foreach ($folder in @($download, $ws, $privateTemp, $privateLocal, $cwd)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
$exe = Join-Path $download 'DQIXAssetExplorer.exe'
Copy-Item $Launcher $exe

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

$watched = @($download, $privateTemp, $privateLocal, $install)
$events = New-Object System.Collections.Generic.List[string]
$watchers = @()
foreach ($root in $watched) {
    $w = New-Object System.IO.FileSystemWatcher $root
    $w.IncludeSubdirectories = $true
    $w.InternalBufferSize = 65536
    $w.NotifyFilter = [System.IO.NotifyFilters]::FileName -bor [System.IO.NotifyFilters]::DirectoryName -bor [System.IO.NotifyFilters]::LastWrite
    $w.EnableRaisingEvents = $true
    $handler = { param($sender, $e) $events.Add($e.FullPath) }
    $w.add_Created($handler); $w.add_Changed($handler); $w.add_Renamed($handler)
    $watchers += $w
}

$installBefore = Tree $install
$cwdBefore = Tree $cwd
$appDataBefore = @(Get-ChildItem $env:APPDATA -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileBefore = @(Get-ChildItem $env:USERPROFILE -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$tempBefore = Tree $privateTemp
$localBefore = Tree $privateLocal

$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
Remove-Item Env:\DOTNET_BUNDLE_EXTRACT_BASE_DIR -ErrorAction SilentlyContinue
Remove-Item Env:\DQIX_BOOTSTRAPPED -ErrorAction SilentlyContinue
$out = Join-Path $ws 'Exports\movie'
$log = Join-Path $run 'probe.txt'; $err = Join-Path $run 'probe-err.txt'
try {
    $process = Start-Process $exe -ArgumentList @('-MovieProbe', $Movie, '-Out', $out, '-Workspace', $ws) `
        -WorkingDirectory $cwd -Wait -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $err
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal
}
Start-Sleep -Milliseconds 750
foreach ($w in $watchers) { $w.EnableRaisingEvents = $false; $w.Dispose() }
$text = (Get-Content -Raw $log -ErrorAction SilentlyContinue) + (Get-Content -Raw $err -ErrorAction SilentlyContinue)

Assert 'the launcher runs the movie export' ($process.ExitCode -eq 0) ("exit " + $process.ExitCode + ": " + $text)
$mp4 = @(Get-ChildItem (Join-Path $ws 'Exports\movie') -Filter *.mp4 -File -ErrorAction SilentlyContinue)
Assert 'the export wrote its MP4 inside the workspace' ($mp4.Count -eq 1) ($out)
Assert 'the download folder still holds one file' ((@(Get-ChildItem $download -File -Force)).Count -eq 1) ((Get-ChildItem $download -Force | ForEach-Object { $_.Name }) -join ',')
Assert 'the private TEMP folder stayed empty' ((Tree $privateTemp).Count -eq 0) (($events | Where-Object { $_.StartsWith($privateTemp) }) -join ',')
Assert 'the private LOCALAPPDATA folder stayed empty' ((Tree $privateLocal).Count -eq 0) (($events | Where-Object { $_.StartsWith($privateLocal) }) -join ',')
$installAfter = Tree $install
$installChanged = @($installAfter.Keys | Where-Object { -not $installBefore.ContainsKey($_) -or $installAfter[$_] -ne $installBefore[$_] })
Assert 'no new file appeared in the install folder' ($installChanged.Count -eq 0) ($installChanged -join ',')
Assert 'the current directory stayed empty' ((Tree $cwd).Count -eq 0) ((Tree $cwd).Keys -join ',')
$appDataAfter = @(Get-ChildItem $env:APPDATA -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileAfter = @(Get-ChildItem $env:USERPROFILE -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
Assert 'no new folder appeared in APPDATA' ((@($appDataAfter | Where-Object { $appDataBefore -notcontains $_ })).Count -eq 0) (($appDataAfter | Where-Object { $appDataBefore -notcontains $_ }) -join ',')
Assert 'no new folder appeared in the user profile' ((@($profileAfter | Where-Object { $profileBefore -notcontains $_ })).Count -eq 0) (($profileAfter | Where-Object { $profileBefore -notcontains $_ }) -join ',')
Assert 'the tools were materialised in the workspace' ((Test-Path (Join-Path $ws 'Runtime\tools\ffmpeg.exe')) -and (Test-Path (Join-Path $ws 'Runtime\tools\apicula-latest-windows\apicula.exe'))) 'tools missing'
Assert 'the staging folder holds no file after the export' ((Tree (Join-Path $ws 'Staging')).Count -eq 0) 'staging not empty'

# Every observed path and every new file in the watched roots must sit under the workspace.
$outside = New-Object System.Collections.Generic.List[string]
foreach ($path in $events) {
    if ($path.StartsWith($ws, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($path.StartsWith($download, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($path.StartsWith($privateTemp, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($path.StartsWith($privateLocal, [StringComparison]::OrdinalIgnoreCase)) { continue }
    $outside.Add($path)
}
foreach ($root in $watched) {
    foreach ($file in (Tree $root).Keys) {
        if ($file.StartsWith($ws, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($file.StartsWith($download, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($file.StartsWith($privateTemp, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($file.StartsWith($privateLocal, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($installBefore.ContainsKey($file)) { continue }
        $outside.Add($file)
    }
}
$distinct = @($outside | Sort-Object -Unique)
Assert 'every managed write is under the workspace' ($distinct.Count -eq 0) ($distinct -join ',')
$written = @(Get-ChildItem -LiteralPath $ws -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName.Substring($ws.Length + 1) } | Sort-Object)
Write-Host ('workspace files written (' + $written.Count + '):')
foreach ($path in $written) { Write-Host ('  ' + $path) }
Write-Host ('watcher events: ' + $events.Count + '; paths outside the workspace: ' + $distinct.Count)
Write-Host ''
Write-Host ("PASS: {0} runtime write checks. Evidence: {1}" -f $script:checks, $run)
exit 0
