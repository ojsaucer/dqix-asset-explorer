# A single file started without the launcher must put its own extraction base inside the workspace.
#
# The test runs the published one file directly with TEMP pointed at an empty private folder. Before
# the restart rule, the host extracted into that private folder and the workspace stayed empty. After
# it, the workspace Runtime\bundle holds the extraction and nothing lands in the private TEMP.
param(
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'artifacts\stage\DQIXAssetExplorer.exe')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
if (-not (Test-Path $App)) { Write-Host ('no single file application: ' + $App); exit 1 }

$run = Join-Path $env:TEMP ('v1-01\extract-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$ws = Join-Path $run 'ws'
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
New-Item -ItemType Directory -Force -Path $ws, $privateTemp, $privateLocal | Out-Null

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) } else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

# The launcher is not used. TEMP, TMP and LOCALAPPDATA are empty and private, so anything the host or
# the application writes there is attributable.
$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $null
$env:DQIX_BOOTSTRAPPED = $null
$env:DQIX_WORKSPACE = $null
$outFile = Join-Path $run 'out.txt'; $errFile = Join-Path $run 'err.txt'
try {
    $process = Start-Process $App -ArgumentList @('-ConverterProbe', '-Workspace', $ws) -Wait -PassThru -NoNewWindow `
        -RedirectStandardOutput $outFile -RedirectStandardError $errFile
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal
}
$out = (Get-Content -Raw $outFile -ErrorAction SilentlyContinue) + (Get-Content -Raw $errFile -ErrorAction SilentlyContinue)

Check 'the direct start finishes' ($process.ExitCode -eq 0) ("exit " + $process.ExitCode + ": " + $out)
$bundle = Join-Path $ws 'Runtime\bundle'
Check 'the extraction base is inside the workspace' (Test-Path $bundle) 'no Runtime\bundle'
# The native libraries ship beside the exe, so a correct build extracts nothing at all; the base is
# made ready for the next start and stays empty.
$files = @(Get-ChildItem $bundle -Recurse -File -ErrorAction SilentlyContinue)
Check 'the base is made ready and stays empty' ($files.Count -eq 0) ($files.Count.ToString() + ' file(s) under the base')
Check 'the probe reports the workspace base' ($out -match ('extraction base: ' + [regex]::Escape($bundle))) ($out -join ' ')
Check 'the probe still finds the converter' ($out -match 'converter: .+apicula\.exe') $out
# The native libraries ship beside the exe, so the host unpacks nothing anywhere. The base is still
# set for the start, and the work runs from it.
$tempTop = @(Get-ChildItem $privateTemp -ErrorAction SilentlyContinue)
Check 'the host extracted nothing into TEMP' ($tempTop.Count -eq 0) (($tempTop | ForEach-Object { $_.Name }) -join ',')
$tempFiles = @(Get-ChildItem $privateTemp -Recurse -File -ErrorAction SilentlyContinue)
Write-Host ('parent host extraction: ' + $tempFiles.Count + ' files, ' + [Math]::Round((($tempFiles | Measure-Object Length -Sum).Sum / 1MB), 1) + ' MB, before any of our code ran')
Check 'the work ran from the workspace, not that folder' ($out -match ('extraction base: ' + [regex]::Escape($bundle))) $out
Check 'the private local application data folder stayed empty' ((@(Get-ChildItem $privateLocal -Recurse -File -ErrorAction SilentlyContinue)).Count -eq 0) 'files there'

# A single file with no workspace cannot redirect its next start, so a headless mode refuses.
$bare = Join-Path $run 'bare'
New-Item -ItemType Directory -Force -Path $bare | Out-Null
$bareOut = Join-Path $run 'bare.txt'
$bareOut2 = Join-Path $run 'bare2.txt'
$env:TEMP = $bare; $env:TMP = $bare
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $null
try {
    $refused = Start-Process $App -ArgumentList @('-ConverterProbe') -Wait -PassThru -NoNewWindow -RedirectStandardError $bareOut -RedirectStandardOutput $bareOut2
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp
}
$text = (Get-Content -Raw $bareOut -ErrorAction SilentlyContinue) + (Get-Content -Raw $bareOut2 -ErrorAction SilentlyContinue)
Check 'a headless mode without a workspace is refused' ($refused.ExitCode -eq 1) ('exit ' + $refused.ExitCode)
Check 'the refusal names the launcher and the variable' ($text -match 'launcher' -and $text -match 'DOTNET_BUNDLE_EXTRACT_BASE_DIR') $text

Write-Host ("checks " + $checks + " failed " + $failed)
foreach ($path in @($outFile, $errFile)) { if (Test-Path $path) { Remove-Item $path -Force } }
if ($failed -ne 0) { exit 1 }
exit 0
