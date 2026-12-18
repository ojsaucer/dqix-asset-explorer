# V1.0 task 01 proof: an interrupted preparation stage keeps the last valid workspace and the
# next run recovers it. Real runs only: a real kill of the stage process, then a real retry.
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
function Tree([string]$Folder) {
    $map = @{}
    if (-not (Test-Path -LiteralPath $Folder)) { return $map }
    foreach ($file in Get-ChildItem -LiteralPath $Folder -File -Recurse) {
        $map[$file.FullName.Substring($Folder.Length)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    return $map
}
function SameTree($Left, $Right) {
    if ($Left.Count -ne $Right.Count) { return $false }
    foreach ($key in $Left.Keys) { if (-not $Right.ContainsKey($key) -or $Right[$key] -ne $Left[$key]) { return $false } }
    return $true
}

$root = Join-Path $env:TEMP ('v1-01\tx-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($root)
$build = Join-Path $root 'build'
$export = Join-Path $build 'TEXTURE_EXPORT'
[void][IO.Directory]::CreateDirectory($export)
$rows = @(Import-Csv -LiteralPath (Join-Path $prepared 'TEXTURE_EXPORT\files.csv') |
    Where-Object { $_.Extension -in @('.spr', '.bncg', '.bncl', '.bnsc', '.nsbmd', '.nsbtx', '.nsbtp') -and $_.Path -and
        (Test-Path -LiteralPath $_.Path -PathType Leaf) } | Select-Object -First 120)
if ($rows.Count -lt 40) { throw "Only $($rows.Count) copyable 2D rows." }
foreach ($row in $rows) {
    $destination = Join-Path $build $row.Path.Substring($prepared.Length).TrimStart('\')
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
    Copy-Item -LiteralPath $row.Path -Destination $destination
    $row.Path = $destination
}
$rows | Export-Csv -LiteralPath (Join-Path $export 'files.csv') -NoTypeInformation -Encoding UTF8

$rom = 'a' * 64
$stageArgs = @('-Stage', '2d', '-Build', $build, '-SourceRoot', $source, '-RomSHA256', $rom)
$out = Join-Path $build 'TEXTURE_2D'
$receipt = Join-Path $build 'stage-2d.json'
$journal = Join-Path $build 'preparation-transaction.json'
$marker = Join-Path $build '.2d.partial'

Write-Host '--- step 1: the stage runs once and records itself'
& $dotnet $app @stageArgs | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'the first stage run failed' }
Assert 'the first run writes the stage output' (Test-Path -LiteralPath (Join-Path $out 'files.csv') -PathType Leaf)
Assert 'the first run writes the stage record' (Test-Path -LiteralPath $receipt -PathType Leaf)
Assert 'the first run leaves no journal' (-not (Test-Path -LiteralPath $journal))
$clean = Tree $out
Assert 'the output tree is not empty' ($clean.Count -gt 0)

Write-Host '--- step 2: make the record disagree, so the next run must redo the stage'
Add-Content -LiteralPath (Join-Path $out 'files.csv') -Value 'tampered'
$before = Tree $out
$receiptBefore = (Get-FileHash -LiteralPath $receipt -Algorithm SHA256).Hash

Write-Host '--- step 3: kill the stage process after it has written into its temporary folder'
$stdout = Join-Path $root 'killed.log'
$stderr = Join-Path $root 'killed.err'
$quoted = @('"' + $app + '"', '-Stage', '2d', '-Build', ('"' + $build + '"'), '-SourceRoot', ('"' + $source + '"'), '-RomSHA256', $rom)
$process = Start-Process -FilePath $dotnet -ArgumentList $quoted -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr
$staging = @()
for ($attempt = 0; $attempt -lt 900; $attempt++) {
    $staging = @(Get-ChildItem -LiteralPath $build -Directory -Filter '.2d.staging-*' -ErrorAction SilentlyContinue)
    if ($staging.Count -ge 1 -and @(Get-ChildItem -LiteralPath $staging[0].FullName -File -Recurse -ErrorAction SilentlyContinue).Count -ge 3) { break }
    if ($process.HasExited) { break }
    Start-Sleep -Milliseconds 100
}
$wrote = ($staging.Count -ge 1 -and @(Get-ChildItem -LiteralPath $staging[0].FullName -File -Recurse -ErrorAction SilentlyContinue).Count -ge 3)
if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force; $process.WaitForExit() }
Assert 'the stage had written files into its temporary folder before the kill' $wrote
Assert 'a killed run leaves the previous output byte for byte' (SameTree $before (Tree $out))
Assert 'a killed run leaves the stage record unchanged' ((Get-FileHash -LiteralPath $receipt -Algorithm SHA256).Hash -eq $receiptBefore)
Assert 'a killed run leaves a journal naming the stage' (Test-Path -LiteralPath $journal -PathType Leaf)
Assert 'the journal names stage 2d' ((Get-Content -LiteralPath $journal -Raw | ConvertFrom-Json).Stage -eq '2d')
Assert 'a killed run is marked as unfinished' (Test-Path -LiteralPath $marker -PathType Leaf)

Write-Host '--- step 4: the next run recovers the interrupted attempt, then redoes the stage'
$recovered = & $dotnet $app @stageArgs 2>&1
$exit = $LASTEXITCODE
$text = ($recovered -join "`n")
Write-Host $text
if ($exit -ne 0) { throw "the recovery run failed with exit $exit" }
Assert 'the retry reports the recovery it made' ($text -match 'Recovered the interrupted 2d attempt:')
$after = Tree $out
if (-not (SameTree $clean $after)) {
    foreach ($key in $clean.Keys) { if (-not $after.ContainsKey($key)) { Write-Host ("missing after retry: " + $key) } elseif ($after[$key] -ne $clean[$key]) { Write-Host ("differs after retry: " + $key) } }
    foreach ($key in $after.Keys) { if (-not $clean.ContainsKey($key)) { Write-Host ("extra after retry: " + $key) } }
}
Assert 'the retry restores the recorded output' (SameTree $clean $after)
Assert 'the retry records the stage as executed' ((Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json).Mode -eq 'executed')
Assert 'the recovery leaves no journal' (-not (Test-Path -LiteralPath $journal))
Assert 'the recovery leaves no partial marker' (-not (Test-Path -LiteralPath $marker))
Assert 'the recovery leaves no staging folder' (@(Get-ChildItem -LiteralPath $build -Directory -Filter '.2d.staging-*').Count -eq 0)
$records = @(Get-ChildItem -LiteralPath $build -File -Filter 'recovery-*.json')
Assert 'the recovery writes its own record' ($records.Count -ge 1)
$record = Get-Content -LiteralPath $records[0].FullName -Raw | ConvertFrom-Json
Write-Host ("recovery record: action=" + $record.Action + " stage=" + $record.Stage)
Assert 'the recovery record names what it did' ($record.Action -in @('kept-committed', 'kept-previous-in-place', 'restored-previous', 'dropped-unfinished'))
Assert 'the retry leaves no transaction folder behind' (@(Get-ChildItem -LiteralPath $build -Directory -Filter '.2d.*').Count -eq 0)

Write-Host '--- step 5: the run is repeatable'
$repeat = & $dotnet $app @stageArgs 2>&1
$repeatExit = $LASTEXITCODE
$repeatText = ($repeat -join "`n")
Assert 'a further run verifies the stage instead of redoing it' ($repeatExit -eq 0 -and $repeatText -match 'Reused completed stage: 2d')
$beforeRepeat = Tree $out
$receiptAfterRecovery = (Get-FileHash -LiteralPath $receipt -Algorithm SHA256).Hash
$recoveryRecords = @(Get-ChildItem -LiteralPath $build -File -Filter 'recovery-*.json').Count
& $dotnet $app @stageArgs | Out-Null
Assert 'a second repeat stays a reuse' ($LASTEXITCODE -eq 0)
Assert 'a repeat leaves the output byte for byte' (SameTree $beforeRepeat (Tree $out))
Assert 'a repeat leaves the stage record unchanged' ((Get-FileHash -LiteralPath $receipt -Algorithm SHA256).Hash -eq $receiptAfterRecovery)
Assert 'a repeat writes no new recovery record' (@(Get-ChildItem -LiteralPath $build -File -Filter 'recovery-*.json').Count -eq $recoveryRecords)

Write-Host "PASS: $($script:checks) transaction checks. Evidence: $root"
