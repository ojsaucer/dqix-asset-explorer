# V1.0 task 01 proof: a junction, symbolic link or redirected parent folder is refused, and a stage
# never writes outside its build.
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
function Stage([string]$Build) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $dotnet
    $start.Arguments = '"' + $app + '" -Stage 2d -Build "' + $Build + '" -SourceRoot "' + $source + '" -RomSHA256 ' + ('a' * 64)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    if (-not $process.Start()) { throw 'the stage process did not start' }
    $outTask = $process.StandardOutput.ReadToEndAsync()
    $errTask = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(180000)) { $process.Kill(); throw ('the stage process hung on ' + $Build) }
    [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($outTask, $errTask), 10000)
    return [pscustomobject]@{ Exit = $process.ExitCode; Text = ($outTask.Result + "`n" + $errTask.Result) }
}

$root = Join-Path $env:TEMP ('v1-01\jn-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($root)
$real = Join-Path $root 'real-build'
$export = Join-Path $real 'TEXTURE_EXPORT'
[void][IO.Directory]::CreateDirectory($export)
$rows = @(Import-Csv -LiteralPath (Join-Path $prepared 'TEXTURE_EXPORT\files.csv') |
    Where-Object { $_.Extension -in @('.spr', '.bncg', '.bncl', '.bnsc', '.nsbmd', '.nsbtx', '.nsbtp') -and $_.Path -and
        (Test-Path -LiteralPath $_.Path -PathType Leaf) } | Select-Object -First 60)
foreach ($row in $rows) {
    $destination = Join-Path $real $row.Path.Substring($prepared.Length).TrimStart('\')
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
    Copy-Item -LiteralPath $row.Path -Destination $destination
    $row.Path = $destination
}
$rows | Export-Csv -LiteralPath (Join-Path $export 'files.csv') -NoTypeInformation -Encoding UTF8

Write-Host '--- step 1: a build reached through a junction is refused before anything is written'
$link = Join-Path $root 'build-link'
$null = New-Item -ItemType Junction -Path $link -Target $real
$result = Stage $link
Write-Host ((($result.Text -split "`n") | Select-Object -First 2) -join "`n")
Assert 'a junctioned build path is refused' ($result.Exit -ne 0)
Assert 'the refusal names the reparse point' ($result.Text -match 'Reparse-point path rejected')
Assert 'the refused run wrote no journal' (-not (Test-Path -LiteralPath (Join-Path $real 'preparation-transaction.json')))
Assert 'the refusal prints one line and no stack trace' ($result.Text -notmatch '(?m)^\s+at Dqix\.')
Assert 'the refused run wrote no stage output' (-not (Test-Path -LiteralPath (Join-Path $real 'TEXTURE_2D')))

Write-Host '--- step 2: a redirected parent folder is refused too'
$outer = Join-Path $root 'outer'
$inner = Join-Path $outer 'inner'
[void][IO.Directory]::CreateDirectory($inner)
$parentLink = Join-Path $root 'parent-link'
$null = New-Item -ItemType Junction -Path $parentLink -Target $outer
$result = Stage (Join-Path $parentLink 'inner')
Write-Host ((($result.Text -split "`n") | Select-Object -First 2) -join "`n")
Assert 'a build under a redirected parent folder is refused' ($result.Exit -ne 0)
Assert 'the parent refusal names the reparse point' ($result.Text -match 'Reparse-point path rejected')
Assert 'nothing was written below the redirected parent' (@(Get-ChildItem -LiteralPath $inner -File -Recurse).Count -eq 0)

Write-Host '--- step 3: a junction where a stage output belongs is refused, and the target is untouched'
$outside = Join-Path $root 'outside'
[void][IO.Directory]::CreateDirectory($outside)
[IO.File]::WriteAllText((Join-Path $outside 'marker.txt'), 'this file must survive')
$targetLink = Join-Path $real 'TEXTURE_2D'
$null = New-Item -ItemType Junction -Path $targetLink -Target $outside
$result = Stage $real
Write-Host ((($result.Text -split "`n") | Select-Object -First 2) -join "`n")
Assert 'a junctioned stage output is refused' ($result.Exit -ne 0)
Assert 'the refusal names the reparse point at the stage output' ($result.Text -match 'Reparse-point path rejected')
Assert 'the folder the link pointed at was not written' (@(Get-ChildItem -LiteralPath $outside -File -Recurse).Count -eq 1)
Assert 'the file beside the link survived byte for byte' ((Get-Content -LiteralPath (Join-Path $outside 'marker.txt') -Raw) -eq 'this file must survive')
Assert 'no journal was left by the refused run' (-not (Test-Path -LiteralPath (Join-Path $real 'preparation-transaction.json')))
Assert 'the stage-output refusal prints one line and no stack trace' ($result.Text -notmatch '(?m)^\s+at Dqix\.')
[IO.Directory]::Delete($targetLink)

Write-Host '--- step 4: the same build with a real folder is prepared normally'
$result = Stage $real
Assert 'a normal build prepares' ($result.Exit -eq 0)
Assert 'the stage output is a real folder' ((Test-Path -LiteralPath (Join-Path $real 'TEXTURE_2D\files.csv') -PathType Leaf))
Assert 'the output is not a reparse point' (((Get-Item -LiteralPath (Join-Path $real 'TEXTURE_2D')).Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0)
Assert 'the outside folder is still untouched' ((Get-Content -LiteralPath (Join-Path $outside 'marker.txt') -Raw) -eq 'this file must survive')

Write-Host "PASS: $($script:checks) path-guard checks. Evidence: $root"
