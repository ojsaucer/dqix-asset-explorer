<#
.SYNOPSIS
Proves that a stage that dies mid-write leaves the previous workspace exactly as it was.
.DESCRIPTION
Real-checkpoint suite. It builds a small synthetic prepared build from the export manifest of a real
prepared build, runs the 2d stage once to make its output, and records that output's tree. It then
tampers the output so the next run must redo the stage, and interrupts the redo twice: once with a
cancellation that fires while the stage is writing, and once by killing the stage process after its
temporary folder already holds files. After each interruption the previous output must be identical
byte for byte, and no staging folder or partial marker may remain after the exception is handled. The
retry must then succeed and restore the recorded output with no leftovers.
#>
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
$appDll = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
$dotnetHost = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_EXPORT\files.csv') -File -ErrorAction SilentlyContinue |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.Directory.Parent.FullName 'TEXTURE_2D\summary.json') -PathType Leaf } |
    Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: the stage transaction suite needs the desktop build and a prepared build with a 2D export.'
    return
}
$sourceBuild = $preparedBuilds[0].Directory.Parent.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-transaction-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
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
try {
    # Synthetic prepared build: 120 export rows whose input files are copied beside the manifest.
    $stageBuild = Join-Path $root 'build'
    $exportDirectory = Join-Path $stageBuild 'TEXTURE_EXPORT'
    [void][IO.Directory]::CreateDirectory($exportDirectory)
    $rows = @(Import-Csv -LiteralPath (Join-Path $sourceBuild 'TEXTURE_EXPORT\files.csv') |
        Where-Object { $_.Extension -in @('.spr', '.bncg', '.bncl', '.bnsc', '.nsbmd', '.nsbtx', '.nsbtp') -and
            $_.Path -and (Test-Path -LiteralPath $_.Path -PathType Leaf) } |
        Select-Object -First 120)
    if ($rows.Count -lt 40) { Write-Host ('SKIP: the prepared build has only ' + $rows.Count + ' copyable 2D rows.'); return }
    foreach ($row in $rows) {
        $relative = $row.Path.Substring($sourceBuild.Length).TrimStart('\')
        $destination = Join-Path $stageBuild $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
        Copy-Item -LiteralPath $row.Path -Destination $destination
        $row.Path = $destination
    }
    $rows | Export-Csv -LiteralPath (Join-Path $exportDirectory 'files.csv') -NoTypeInformation -Encoding UTF8

    $stageArgs = @('-Stage', '2d', '-Build', $stageBuild, '-SourceRoot', $PSScriptRoot, '-RomSHA256', ('a' * 64))
    $out = Join-Path $stageBuild 'TEXTURE_2D'
    $receiptPath = Join-Path $stageBuild 'stage-2d.json'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    & $dotnetHost $appDll @stageArgs | Out-Null
    $clock.Stop()
    $duration = [int]$clock.ElapsedMilliseconds
    Assert 'the first stage run executes' ($LASTEXITCODE -eq 0)
    Assert 'the first run writes the stage output and its record' ((Test-Path -LiteralPath (Join-Path $out 'files.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath $receiptPath -PathType Leaf))
    $clean = Tree $out
    Assert 'the first run writes a non-empty output tree' ($clean.Count -gt 0)

    # Make the recorded output disagree with its record, so the next run must redo the stage.
    Add-Content -LiteralPath (Join-Path $out 'files.csv') -Value 'tampered'
    $before = Tree $out
    $receiptBefore = (Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash

    # Interruption 1: the stage is cancelled as soon as it has written its first output file.
    $ErrorActionPreference = 'Continue'
    $cancelled = & $dotnetHost $appDll @stageArgs '-CancelWhenStaging' *>&1
    $cancelExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Write-Host ("Diagnostic: first run {0} ms, cancelled run exit {1}" -f $duration, $cancelExit)
    if ($cancelExit -eq 0) { Write-Host ((@($cancelled) | Select-Object -Last 6) -join "`n") }
    Assert 'a cancelled stage run fails' ($cancelExit -ne 0)
    Assert 'the cancelled run reports the stop' (((@($cancelled) -join "`n")) -match 'Stage cancelled: 2d')
    Assert 'a cancelled run leaves the previous output byte for byte' (SameTree $before (Tree $out))
    Assert 'a cancelled run leaves no staging folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.2d.staging-*').Count -eq 0)
    Assert 'a cancelled run leaves no partial marker' (-not (Test-Path -LiteralPath (Join-Path $stageBuild '.2d.partial')))
    Assert 'a cancelled run leaves the stage record unchanged' ((Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash -eq $receiptBefore)

    # Interruption 2: a real kill, once the temporary folder already holds written files.
    $stdout = Join-Path $root 'killed.log'
    $stderr = Join-Path $root 'killed.err'
    # Paths hold spaces, so every path argument is quoted; Start-Process joins the list as it is.
    $quotedArgs = @('"' + $appDll + '"', '-Stage', '2d', '-Build', ('"' + $stageBuild + '"'),
        '-SourceRoot', ('"' + $PSScriptRoot + '"'), '-RomSHA256', ('a' * 64))
    $process = Start-Process -FilePath $dotnetHost -ArgumentList $quotedArgs -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $staging = $null
    for ($attempt = 0; $attempt -lt 600; $attempt++) {
        $staging = @(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.2d.staging-*' | Select-Object -First 1)
        if ($staging.Count -eq 1 -and @(Get-ChildItem -LiteralPath $staging[0].FullName -File -Recurse -ErrorAction SilentlyContinue).Count -ge 3) { break }
        if ($process.HasExited) { break }
        Start-Sleep -Milliseconds 100
    }
    $wroteBeforeKill = ($staging.Count -eq 1 -and @(Get-ChildItem -LiteralPath $staging[0].FullName -File -Recurse -ErrorAction SilentlyContinue).Count -ge 3)
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force; $process.WaitForExit() }
    if (-not $wroteBeforeKill) {
        Write-Host ('Diagnostic: child exited=' + $process.HasExited + ' code=' + $(if ($process.HasExited) { $process.ExitCode } else { 'running' }))
        Write-Host ((Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue | Select-Object -Last 5) -join "`n")
        Write-Host ((Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue | Select-Object -Last 5) -join "`n")
    }
    Assert 'the killed stage had already written files into its temporary folder' $wroteBeforeKill
    Assert 'a killed run leaves the previous output byte for byte' (SameTree $before (Tree $out))
    Assert 'a killed run leaves the stage record unchanged' ((Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash -eq $receiptBefore)
    Assert 'a killed run is marked as unfinished' (Test-Path -LiteralPath (Join-Path $stageBuild '.2d.partial') -PathType Leaf)

    # A retry must clean the interrupted attempt and succeed.
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the retry after an interruption succeeds' ($LASTEXITCODE -eq 0)
    Assert 'the retry records the stage as executed' ((Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    Assert 'the retry restores the recorded output' (SameTree $clean $clean -and (SameTree $clean (Tree $out)))
    Assert 'the retry leaves no staging or stale folder behind' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.2d.*').Count -eq 0)
    Assert 'the retry removes the partial marker' (-not (Test-Path -LiteralPath (Join-Path $stageBuild '.2d.partial')))

    Write-Host ("Stage transaction passed: {0} assertions, {1} inputs, first stage run {2} ms." -f
        $script:checks, $rows.Count, $duration)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
