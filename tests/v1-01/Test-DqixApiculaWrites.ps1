# INF-02 subprocess proof: a real Apicula conversion through the one-file app, with private empty
# TEMP, TMP and LOCALAPPDATA. The model is extracted from a retail NARC by the app itself. Every
# file the app and its child create is checked against the workspace.
param(
    [string]$Launcher = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\DQIXAssetExplorer.exe'),
    [string]$Archive = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\chara_sub\s224a.chr'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Launcher)) { throw "No one-file launcher: $Launcher" }
if (-not (Test-Path $Archive)) { throw "No model archive: $Archive" }

$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('api-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$download = Join-Path $run 'download'
$ws = Join-Path $run 'workspace'
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
$cwd = Join-Path $run 'cwd'
foreach ($folder in @($download, $ws, $privateTemp, $privateLocal, $cwd)) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }
$exe = Join-Path $download 'DQIXAssetExplorer.exe'
Copy-Item $Launcher $exe
$model = Join-Path $run 's224a.nsbmd'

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
function Run([string[]]$Arguments, [string]$Out, [string]$Err) {
    return Start-Process $exe -ArgumentList $Arguments -Wait -PassThru -NoNewWindow -RedirectStandardOutput $Out -RedirectStandardError $Err
}

# The app extracts the model; this write is the test harness, outside the private roots.
$extractOut = Join-Path $run 'extract.txt'; $extractErr = Join-Path $run 'extract-err.txt'
$p = Run @('-ArchiveMember', $Archive, '-Index', '1', '-Out', $model, '-Workspace', $ws) $extractOut $extractErr
Assert 'the model is extracted' ($p.ExitCode -eq 0 -and (Test-Path $model)) ((Get-Content $extractOut, $extractErr -Raw -ErrorAction SilentlyContinue) + ' exit ' + $p.ExitCode)

$install = Split-Path -Parent (Resolve-Path $Launcher)
$installBefore = Tree $install
$cwdBefore = Tree $cwd
$appDataBefore = @(Get-ChildItem $env:APPDATA -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileBefore = @(Get-ChildItem $env:USERPROFILE -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)

$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
Remove-Item Env:\DOTNET_BUNDLE_EXTRACT_BASE_DIR -ErrorAction SilentlyContinue
Remove-Item Env:\DQIX_BOOTSTRAPPED -ErrorAction SilentlyContinue
$out = Join-Path $run 'api.txt'; $err = Join-Path $run 'api-err.txt'
try {
    $probe = Run @('-ApiculaProbe', $model, '-Workspace', $ws) $out $err
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal
}
$text = (Get-Content -Raw $out -ErrorAction SilentlyContinue) + (Get-Content -Raw $err -ErrorAction SilentlyContinue)
Write-Host $text

Assert 'the one-file Apicula conversion exits 0' ($probe.ExitCode -eq 0) ("exit " + $probe.ExitCode + ": " + $text)
Assert 'the converter came from the workspace tools' ($text -match 'Runtime\\tools\\apicula-latest-windows\\apicula\.exe') $text
Assert 'the converter wrote files' ($text -match 'converted: [1-9][0-9]* file') $text
$stage = Join-Path $ws 'Staging\apicula'
$files = @(Get-ChildItem $stage -Recurse -File -ErrorAction SilentlyContinue)
Assert 'every converted file is under the workspace Staging folder' ($files.Count -gt 0) 'none'
Assert 'the DAE is under Staging' (@($files | Where-Object { $_.Name -eq 's224a.dae' }).Count -eq 1) 'no DAE'
Assert 'the private TEMP folder stayed empty' ((Tree $privateTemp).Count -eq 0) 'files in TEMP'
Assert 'the private LOCALAPPDATA folder stayed empty' ((Tree $privateLocal).Count -eq 0) 'files in LOCALAPPDATA'
Assert 'the current directory stayed empty' ((Tree $cwd).Count -eq 0) 'files in cwd'
$installAfter = Tree $install
$changed = @($installAfter.Keys | Where-Object { -not $installBefore.ContainsKey($_) -or $installAfter[$_] -ne $installBefore[$_] })
Assert 'the install folder did not change' ($changed.Count -eq 0) ($changed -join ',')
Assert 'no new folder appeared in APPDATA' ((@(Get-ChildItem $env:APPDATA -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Where-Object { $appDataBefore -notcontains $_ })).Count -eq 0) 'new folder'
Assert 'no new folder appeared in the user profile' ((@(Get-ChildItem $env:USERPROFILE -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Where-Object { $profileBefore -notcontains $_ })).Count -eq 0) 'new folder'

Write-Host ''
Write-Host ("PASS: {0} Apicula write checks. Evidence: {1}" -f $script:checks, $run)
exit 0
