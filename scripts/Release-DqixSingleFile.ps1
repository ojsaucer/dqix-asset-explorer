# One command for the release side: build the single file, write the FFmpeg licence and notice beside
# it, print the size and SHA-256 of the download, and fail if the download writes anything outside the
# workspace it was given.
#
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Release-DqixSingleFile.ps1
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Release-DqixSingleFile.ps1 -SkipBuild
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'artifacts'),
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) } else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}
function Line { param($text) Write-Host $text }

$download = Join-Path $OutDir 'DQIXAssetExplorer.exe'
$receipt = Join-Path $OutDir 'release.txt'
$licence = Join-Path $OutDir 'FFmpeg-LICENSE.txt'
$notice = Join-Path $OutDir 'FFmpeg-NOTICE.txt'
$apiculaLicence = Join-Path $OutDir 'Apicula-LICENSE.txt'
$apiculaSource = Join-Path $OutDir 'Apicula-SOURCE.txt'
$dotnetLicence = Join-Path $OutDir 'DotNet-LICENSE.txt'
$dotnetNotices = Join-Path $OutDir 'DotNet-THIRD-PARTY-NOTICES.txt'

# 1. The build.
if (-not $SkipBuild) {
    Line 'build the single file'
    & (Join-Path $PSScriptRoot 'Build-DqixSingleFile.ps1') -OutDir $OutDir
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL the build did not finish'; exit 1 }
}

# 2. The three files a release carries.
Check 'the download is there' (Test-Path $download) $download
Check 'the FFmpeg licence is beside it' (Test-Path $licence) $licence
Check 'the FFmpeg notice is beside it' (Test-Path $notice) $notice
Check 'the Apicula licence is beside it' (Test-Path $apiculaLicence) $apiculaLicence
Check 'the Apicula source note is beside it' (Test-Path $apiculaSource) $apiculaSource
Check 'the .NET licence is beside it' (Test-Path $dotnetLicence) $dotnetLicence
Check 'the .NET third-party notices are beside it' (Test-Path $dotnetNotices) $dotnetNotices
if ($failed -ne 0) { exit 1 }
$size = (Get-Item $download).Length
$hash = (Get-FileHash $download -Algorithm SHA256).Hash.ToLowerInvariant()
$licenceHash = (Get-FileHash $licence -Algorithm SHA256).Hash.ToLowerInvariant()
$noticeHash = (Get-FileHash $notice -Algorithm SHA256).Hash.ToLowerInvariant()
$apiculaLicenceHash = (Get-FileHash $apiculaLicence -Algorithm SHA256).Hash.ToLowerInvariant()
$apiculaSourceHash = (Get-FileHash $apiculaSource -Algorithm SHA256).Hash.ToLowerInvariant()
$dotnetLicenceHash = (Get-FileHash $dotnetLicence -Algorithm SHA256).Hash.ToLowerInvariant()
$dotnetNoticesHash = (Get-FileHash $dotnetNotices -Algorithm SHA256).Hash.ToLowerInvariant()
Line ''
Line ('download: ' + $download)
Line ('size:     ' + $size + ' bytes')
Line ('sha256:   ' + $hash)
Line ('licence:  ' + $licence + ' (' + (Get-Item $licence).Length + ' bytes, ' + $licenceHash + ')')
Line ('notice:   ' + $notice + ' (' + (Get-Item $notice).Length + ' bytes, ' + $noticeHash + ')')
Line ('apicula licence: ' + $apiculaLicence + ' (' + (Get-Item $apiculaLicence).Length + ' bytes, ' + $apiculaLicenceHash + ')')
Line ('apicula source:  ' + $apiculaSource + ' (' + (Get-Item $apiculaSource).Length + ' bytes, ' + $apiculaSourceHash + ')')
Line ('dotnet licence:  ' + $dotnetLicence + ' (' + (Get-Item $dotnetLicence).Length + ' bytes, ' + $dotnetLicenceHash + ')')
Line ('dotnet notices:  ' + $dotnetNotices + ' (' + (Get-Item $dotnetNotices).Length + ' bytes, ' + $dotnetNoticesHash + ')')
Line ''

# 3. The guard: one start in a clean folder with empty private TEMP and LOCALAPPDATA, then look at
#    everything that appeared anywhere.
$run = Join-Path $env:TEMP ('v1-01\release-guard-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$one = Join-Path $run 'download'
$ws = Join-Path $run 'ws'
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
New-Item -ItemType Directory -Force -Path $one, $ws, $privateTemp, $privateLocal | Out-Null
Copy-Item $download (Join-Path $one 'DQIXAssetExplorer.exe')

$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$appDataBefore = @(Get-ChildItem $env:APPDATA -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileBefore = @(Get-ChildItem $env:USERPROFILE -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
Remove-Item Env:\DOTNET_BUNDLE_EXTRACT_BASE_DIR -ErrorAction SilentlyContinue
Remove-Item Env:\DQIX_BOOTSTRAPPED -ErrorAction SilentlyContinue
$log = Join-Path $run 'probe.txt'; $err = Join-Path $run 'probe-err.txt'
try {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process (Join-Path $one 'DQIXAssetExplorer.exe') -ArgumentList @('-ConverterProbe', '-Workspace', $ws) `
        -Wait -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $err
    $watch.Stop()
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal
}
$text = (Get-Content -Raw $log -ErrorAction SilentlyContinue) + (Get-Content -Raw $err -ErrorAction SilentlyContinue)

Check 'the download starts and exits 0' ($process.ExitCode -eq 0) ('exit ' + $process.ExitCode + ': ' + $text)
Check 'it found its converter' ($text -match 'converter: .+apicula\.exe') $text
Check 'it found its movie decoder' ($text -match 'movie converter: .+ffmpeg\.exe') $text
Check 'the download folder still holds one file' ((@(Get-ChildItem $one -File)).Count -eq 1) 'more files beside the download'
Check 'nothing was written to the private TEMP folder' ((@(Get-ChildItem $privateTemp -Recurse -File -ErrorAction SilentlyContinue)).Count -eq 0) 'files in TEMP'
Check 'nothing was written to the private local application data folder' ((@(Get-ChildItem $privateLocal -Recurse -File -ErrorAction SilentlyContinue)).Count -eq 0) 'files in LOCALAPPDATA'
Check 'the application is inside the workspace' (Test-Path (Join-Path $ws 'Runtime\app')) 'no Runtime\app'
Check 'the movie decoder is in the workspace tools' (Test-Path (Join-Path $ws 'Runtime\tools\ffmpeg.exe')) 'no ffmpeg'
Check 'the licence travels with the decoder' (Test-Path (Join-Path $ws 'Runtime\tools\LICENSE.txt')) 'no licence'
Check 'the Apicula licence travels with the converter' (Test-Path (Join-Path $ws 'Runtime\tools\apicula-latest-windows\LICENSE.txt')) 'no Apicula licence'
Check 'the Apicula source note travels with the converter' (Test-Path (Join-Path $ws 'Runtime\tools\apicula-latest-windows\SOURCE.txt')) 'no Apicula source note'
Check 'the .NET licence travels with the app' (Test-Path (Join-Path $ws 'Runtime\tools\dotnet\LICENSE.txt')) 'no .NET licence'
Check 'the .NET third-party notices travel with the app' (Test-Path (Join-Path $ws 'Runtime\tools\dotnet\ThirdPartyNotices.txt')) 'no .NET notices'
$appDataAfter = @(Get-ChildItem $env:APPDATA -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileAfter = @(Get-ChildItem $env:USERPROFILE -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
Check 'nothing new in the roaming application data folder' (@($appDataAfter | Where-Object { $appDataBefore -notcontains $_ }).Count -eq 0) 'a new folder appeared'
$newProfile = @($profileAfter | Where-Object { $profileBefore -notcontains $_ })
Check 'nothing new in the user profile' ($newProfile.Count -eq 0) ($newProfile -join ',')

# Every file the run created must sit under the workspace. The run folder itself holds only the
# download, the probe logs, and the three private folders.
$outside = @()
foreach ($file in @(Get-ChildItem $run -Recurse -File -Force -ErrorAction SilentlyContinue)) {
    $path = $file.FullName
    if ($path.StartsWith($ws, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($path.StartsWith($one, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($path.StartsWith($privateTemp, [StringComparison]::OrdinalIgnoreCase)) { continue }
    if ($path.StartsWith($privateLocal, [StringComparison]::OrdinalIgnoreCase)) { continue }
    # This script's own two log files are the harness, not the download.
    if ($path -eq $log -or $path -eq $err) { continue }
    $outside += $path
}
Check 'the run wrote nothing outside its workspace' ($outside.Count -eq 0) ($outside -join ',')

Line ''
Line ('guard: ' + $run)
Line ('checks ' + $checks + ' failed ' + $failed + ', ' + [Math]::Round($watch.Elapsed.TotalSeconds, 1) + ' s for the guarded start')

# 4. The receipt. A release without one is a claim, so the numbers and the paths are written down
#    with the files they describe, and only after the guard has passed.
if ($failed -eq 0) {
    # Each line is one expression in parentheses: a bare comma inside @() would split the line.
    $lines = @(
        ('DQIX Asset Explorer release'),
        ('built:       ' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')),
        ('download:    DQIXAssetExplorer.exe'),
        ('size:        ' + $size + ' bytes'),
        ('sha256:      ' + $hash),
        ('licence:     FFmpeg-LICENSE.txt (' + (Get-Item $licence).Length + ' bytes, sha256 ' + $licenceHash + ')'),
        ('notice:      FFmpeg-NOTICE.txt (' + (Get-Item $notice).Length + ' bytes, sha256 ' + $noticeHash + ')'),
        ('apicula:     Apicula-LICENSE.txt (' + (Get-Item $apiculaLicence).Length + ' bytes, sha256 ' + $apiculaLicenceHash + ')'),
        ('apicula:     Apicula-SOURCE.txt (' + (Get-Item $apiculaSource).Length + ' bytes, sha256 ' + $apiculaSourceHash + ')'),
        ('dotnet:      DotNet-LICENSE.txt (' + (Get-Item $dotnetLicence).Length + ' bytes, sha256 ' + $dotnetLicenceHash + ')'),
        ('dotnet:      DotNet-THIRD-PARTY-NOTICES.txt (' + (Get-Item $dotnetNotices).Length + ' bytes, sha256 ' + $dotnetNoticesHash + ')'),
        ('guard run:   ' + $run),
        ('guard work:  ' + $ws),
        ('guard start: ' + $checks + ' checks, ' + $failed + ' failed, ' + [Math]::Round($watch.Elapsed.TotalSeconds, 1) + ' s'),
        ('command:     powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Release-DqixSingleFile.ps1')
    )
    Set-Content -Path $receipt -Value $lines -Encoding ASCII
    Line ('receipt: ' + $receipt)
}
if ($failed -ne 0) { exit 1 }
exit 0
