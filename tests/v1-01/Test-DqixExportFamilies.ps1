# Per-family export guard: every family enters its export through the same destination rule. A
# junction in the destination path is refused before the family reads or writes anything, and a
# normal new folder is accepted. One real family export runs to show the accepted path writes.
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658',
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'),
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'),
    [string]$ModelArchive = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\effect\ev999990400.chr',
    [int]$ModelIndex = 3
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $App)) { throw "Build the application first: $App" }
if (-not (Test-Path $Workspace)) { throw "The prepared workspace is missing: $Workspace" }

$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('fam-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $run | Out-Null
$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $Detail" }
    $script:checks++
    Write-Host "PASS: $Name"
}
# Start-Process takes one argument string, so a path with a space must carry its own quotes or the
# host splits it and dotnet looks for a program named after the first fragment.
function Q([string]$value) { if ($value -match '\s') { return '"' + $value + '"' } return $value }
function RunFamily([string]$Family, [string]$Out) {
    $log = Join-Path $run ($Family + '.txt')
    $err = Join-Path $run ($Family + '.err.txt')
    $arguments = @((Q $App), '-FamilyProbe', $Family, '-Out', (Q $Out), '-Workspace', (Q $Workspace), '-Limit', '1')
    if ($Family -eq 'model') { $arguments += @('-Input', (Q $model)) }
    $process = Start-Process -FilePath $Dotnet -ArgumentList $arguments `
        -Wait -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $err
    $text = (Get-Content -LiteralPath $log -Raw -ErrorAction SilentlyContinue) + (Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue)
    return @{ Code = $process.ExitCode; Text = $text }
}

# One model member, so the glTF path runs on a real rigged file.
if (-not (Test-Path $ModelArchive)) { throw "The model archive is missing: $ModelArchive" }
$model = Join-Path $run 's224a.nsbmd'
if ($ModelArchive -like '*.nsbmd') {
    # A known model can be named directly; the archive route is proved when a .chr is supplied.
    Copy-Item -LiteralPath $ModelArchive -Destination $model
    $script:checks++
    Write-Host 'PASS: the model member is extracted'
} else {
    $extractOut = Join-Path $run 'extract.txt'; $extractErr = Join-Path $run 'extract-err.txt'
    $extracted = Start-Process -FilePath $Dotnet -ArgumentList @((Q $App), '-ArchiveMember', (Q $ModelArchive), '-Index', $ModelIndex, '-Out', (Q $model)) `
        -Wait -PassThru -NoNewWindow -RedirectStandardOutput $extractOut -RedirectStandardError $extractErr
    Assert 'the model member is extracted' ($extracted.ExitCode -eq 0 -and (Test-Path $model)) ((Get-Content $extractOut, $extractErr -Raw -ErrorAction SilentlyContinue) -join ' ')
}

$families = @('package', 'animation', 'map', 'model', 'movie', 'audio', 'font')
foreach ($family in $families) {
    $target = Join-Path $run ('target-' + $family)
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    $link = Join-Path $run ('link-' + $family)
    $made = $true
    try { New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop | Out-Null } catch { $made = $false }
    Assert ("a junction can be made for " + $family) $made
    $result = RunFamily $family (Join-Path $link 'export')
    Assert ("the " + $family + " export refuses a junction") ($result.Code -ne 0 -and $result.Text -match 'reparse point') ("exit " + $result.Code + ": " + $result.Text)
    Assert ("the " + $family + " junction target stays empty") ((Get-ChildItem $target -Recurse -File -ErrorAction SilentlyContinue).Count -eq 0) 'a file appeared'
    [IO.Directory]::Delete($link)
}

# One accepted export through a normal new folder under the workspace Exports.
$ok = Join-Path $Workspace 'Exports\family-package-proof'
if (Test-Path -LiteralPath $ok) { [IO.Directory]::Delete($ok, $true) }
$accepted = RunFamily 'package' $ok
Assert 'a normal new folder is accepted' ($accepted.Code -eq 0) ("exit " + $accepted.Code + ": " + $accepted.Text)
Assert 'the accepted export wrote a file' ((Get-ChildItem $ok -File -ErrorAction SilentlyContinue).Count -gt 0) 'no file'
[IO.Directory]::Delete($ok, $true)

$modelOk = Join-Path $Workspace 'Exports\family-model-proof'
if (Test-Path -LiteralPath $modelOk) { [IO.Directory]::Delete($modelOk, $true) }
$modelAccepted = RunFamily 'model' $modelOk
Assert 'a normal new folder is accepted for the model' ($modelAccepted.Code -eq 0 -and (Test-Path (Join-Path $modelOk 's224a.gltf'))) ("exit " + $modelAccepted.Code + ": " + $modelAccepted.Text)
[IO.Directory]::Delete($modelOk, $true)

Write-Host ''
Write-Host ("PASS: {0} family export checks. Evidence: {1}" -f $script:checks, $run)
exit 0
