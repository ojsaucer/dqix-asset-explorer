# V1.0 task 01 proof: two preparations on one build cannot corrupt it. Two real processes, one lock.
param(
    [string]$App = $env:DQIX_V1_APP,
    [string]$SourceRoot = $env:DQIX_V1_SOURCE,
    [string]$PreparedBuild = $env:DQIX_PREPARED_BUILD
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $App) { $App = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll' }
if (-not $SourceRoot) { $SourceRoot = $repo }
if (-not $PreparedBuild) {
    $roots = @()
    if ($env:DQIX_WORKSPACE) { $roots += $env:DQIX_WORKSPACE }
    $roots += (Join-Path $repo 'DQIX_DATA')
    foreach ($root in $roots) {
        if (-not (Test-Path -LiteralPath $root -PathType Container)) { continue }
        foreach ($scope in @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue)) {
            foreach ($build in @(Get-ChildItem -LiteralPath $scope.FullName -Directory -ErrorAction SilentlyContinue)) {
                if (Test-Path -LiteralPath (Join-Path $build.FullName 'TEXTURE_EXPORT\files.csv') -PathType Leaf) { $PreparedBuild = $build.FullName; break }
            }
            if ($PreparedBuild) { break }
        }
        if ($PreparedBuild) { break }
    }
}
if (-not (Test-Path -LiteralPath $App -PathType Leaf)) { throw "The application is not built: $App. Build it, or set DQIX_V1_APP." }
if (-not (Test-Path -LiteralPath $SourceRoot -PathType Container)) { throw "The source root is missing: $SourceRoot. Set DQIX_V1_SOURCE." }
if (-not $PreparedBuild -or -not (Test-Path -LiteralPath (Join-Path $PreparedBuild 'TEXTURE_EXPORT\files.csv') -PathType Leaf)) {
    throw "A prepared build with TEXTURE_EXPORT\files.csv is required. Set DQIX_PREPARED_BUILD to one."
}
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET } elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' } else { 'dotnet' }
$app = $App
$source = $SourceRoot
$prepared = $PreparedBuild
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}

$root = Join-Path $env:TEMP ('v1-01\lk-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($root)
$build = Join-Path $root 'build'
$export = Join-Path $build 'TEXTURE_EXPORT'
[void][IO.Directory]::CreateDirectory($export)
$rows = @(Import-Csv -LiteralPath (Join-Path $prepared 'TEXTURE_EXPORT\files.csv') |
    Where-Object { $_.Extension -in @('.spr', '.bncg', '.bncl', '.bnsc', '.nsbmd', '.nsbtx', '.nsbtp') -and $_.Path -and
        (Test-Path -LiteralPath $_.Path -PathType Leaf) } | Select-Object -First 400)
if ($rows.Count -lt 100) { throw "Only $($rows.Count) copyable 2D rows." }
foreach ($row in $rows) {
    $destination = Join-Path $build $row.Path.Substring($prepared.Length).TrimStart('\')
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
    Copy-Item -LiteralPath $row.Path -Destination $destination
    $row.Path = $destination
}
$rows | Export-Csv -LiteralPath (Join-Path $export 'files.csv') -NoTypeInformation -Encoding UTF8

$rom = 'a' * 64
function StartStage {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $dotnet
    $start.Arguments = '"' + $app + '" -Stage 2d -Build "' + $build + '" -SourceRoot "' + $source + '" -RomSHA256 ' + $rom
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    if (-not $process.Start()) { throw 'the stage process did not start' }
    return $process
}

Write-Host '--- step 1: two preparations start on the same build'
$first = StartStage
Start-Sleep -Milliseconds 150
$second = StartStage
$firstOut = $first.StandardOutput.ReadToEndAsync()
$firstErr = $first.StandardError.ReadToEndAsync()
$secondOut = $second.StandardOutput.ReadToEndAsync()
$secondErr = $second.StandardError.ReadToEndAsync()
if (-not $first.WaitForExit(300000)) { $first.Kill() ; throw 'the first preparation did not finish' }
if (-not $second.WaitForExit(300000)) { $second.Kill(); throw 'the second preparation did not finish' }
[void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($firstOut, $firstErr, $secondOut, $secondErr), 10000)
$firstText = $firstOut.Result + "`n" + $firstErr.Result
$secondText = $secondOut.Result + "`n" + $secondErr.Result
Write-Host ("first exit " + $first.ExitCode + "; second exit " + $second.ExitCode)
$codes = @($first.ExitCode, $second.ExitCode)
Assert 'exactly one preparation runs to the end' (@($codes | Where-Object { $_ -eq 0 }).Count -eq 1)
$loserText = if ($first.ExitCode -ne 0) { $firstText } else { $secondText }
Write-Host ('loser said: ' + $loserText)
Assert 'the other is refused by name, not left to write' ($loserText -match 'Another preparation is using this build')

Write-Host '--- step 2: the build is intact and its record matches'
$out = Join-Path $build 'TEXTURE_2D'
$receipt = Join-Path $build 'stage-2d.json'
Assert 'the stage output is there' (Test-Path -LiteralPath (Join-Path $out 'files.csv') -PathType Leaf)
Assert 'the stage record is there' (Test-Path -LiteralPath $receipt -PathType Leaf)
Assert 'no journal is left' (-not (Test-Path -LiteralPath (Join-Path $build 'preparation-transaction.json')))
Assert 'no staging folder is left' (@(Get-ChildItem -LiteralPath $build -Directory -Filter '.2d.staging-*').Count -eq 0)
Assert 'the recorded paths name this build, not a temporary folder' ((Get-Content -LiteralPath (Join-Path $out 'images.csv') -Raw) -notmatch '2d\.staging')

Write-Host '--- step 3: the winner verified the stage on a later run'
$later = & $dotnet $app '-Stage' '2d' '-Build' $build '-SourceRoot' $source '-RomSHA256' $rom 2>&1
Assert 'a later run exits cleanly' ($LASTEXITCODE -eq 0)
Assert 'a later run verifies the stage instead of redoing it' ((($later -join "`n")) -match 'Reused completed stage: 2d')

Write-Host "PASS: $($script:checks) lock checks. Evidence: $root"
