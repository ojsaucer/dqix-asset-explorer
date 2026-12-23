<#
.SYNOPSIS
Compares the ported C# context stage with the script on the same prepared build.
.DESCRIPTION
Real-checkpoint suite. It needs a prepared build under DQIX_DATA (with TEXTURE_CANDIDATES) and the
desktop build. It runs Set-DqixCandidateContext.ps1 and the compiled stage on the same candidate
manifest, then compares candidates.csv, review.csv and summary.json byte for byte. It then runs the
stage path on a small synthetic build: first run executes, second run reuses the verified record, a
tampered record redoes the stage, and a broken input fails without touching the previous output and
without leaving a temporary folder.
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
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_CANDIDATES') -Directory -ErrorAction SilentlyContinue |
    Where-Object { (Test-Path -LiteralPath (Join-Path $_.FullName 'candidates.csv') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $_.Parent.FullName 'TEXTURE_2D\files.csv') -PathType Leaf) } | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: the C# context stage needs the desktop build and a prepared build with candidate rows.'
    return
}
$build = $preparedBuilds[0].Parent.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-context-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
try {
    $scriptOutput = Join-Path $root 'script'
    $csharpOutput = Join-Path $root 'csharp'
    & (Join-Path $PSScriptRoot 'Set-DqixCandidateContext.ps1') -CandidateDirectory (Join-Path $build 'TEXTURE_CANDIDATES') -OutputDirectory $scriptOutput -Workspace $build | Out-Null
    & $dotnetHost $appDll '-Context' $build '-Out' $csharpOutput '-SourceRoot' $PSScriptRoot | Out-Null
    Assert 'the C# context stage exits cleanly' ($LASTEXITCODE -eq 0)
    foreach ($report in @('candidates.csv', 'review.csv', 'summary.json')) {
        $left = Join-Path $scriptOutput $report
        $right = Join-Path $csharpOutput $report
        Assert "C# writes the same $report as the script" ((Get-FileHash -LiteralPath $left -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $right -Algorithm SHA256).Hash)
    }
    $contextRows = @(Import-Csv -LiteralPath (Join-Path $csharpOutput 'candidates.csv'))
    $reviewRows = @(Import-Csv -LiteralPath (Join-Path $csharpOutput 'review.csv'))
    $summary = Get-Content -LiteralPath (Join-Path $csharpOutput 'summary.json') -Raw | ConvertFrom-Json
    Assert 'the C# stage reports the row, review and category counts' ($summary.CandidateOccurrences -eq $contextRows.Count -and $summary.ReviewItems -eq $reviewRows.Count -and @($summary.Categories).Count -gt 0)
    Assert 'every row carries a category confidence and a language note' (@($contextRows | Where-Object { -not $_.ClassificationConfidence -or -not $_.LanguageEvidence }).Count -eq 0)

    # Stage path on a small synthetic build: record, reuse, redo and failure.
    $stageRoot = Join-Path $root 'stage'
    $stageSource = Join-Path $stageRoot 'src'
    $stageBuild = Join-Path $stageRoot 'build'
    [void][IO.Directory]::CreateDirectory((Join-Path $stageBuild 'TEXTURE_2D'))
    [void][IO.Directory]::CreateDirectory((Join-Path $stageBuild 'TEXTURE_CANDIDATES'))
    [void][IO.Directory]::CreateDirectory($stageSource)
    # The stage computes its identity from the application manifest and needs the pinned tool.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\data\dqix-release-files.json') -Destination $stageSource
    $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\data\dqix-release-files.json') -Raw | ConvertFrom-Json
    foreach ($name in $manifest.Files) {
        $from = Join-Path (Split-Path -Parent $PSScriptRoot) $name
        if (Test-Path -LiteralPath $from -PathType Leaf) {
            $to = Join-Path $stageSource $name
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
            Copy-Item -LiteralPath $from -Destination $to
        }
    }
    foreach ($name in @('dqix-context-rules.json', 'dqix-language-evidence.json')) {
        [void][IO.Directory]::CreateDirectory((Join-Path $stageSource 'data'))
        Copy-Item -LiteralPath (Join-Path (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') $name) -Destination (Join-Path (Join-Path $stageSource 'data') $name) -Force
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\apicula-latest-windows') -Destination $stageSource -Recurse
    # One plain row keeps the stage away from the reviewed language evidence, so the four paths test
    # the stage rules and not the approval data.
    $candidateHeader = Get-Content -LiteralPath (Join-Path $build 'TEXTURE_CANDIDATES\candidates.csv') -TotalCount 1
    $candidateColumns = $candidateHeader.Trim('"') -split '","'
    $sourceFile = Join-Path $stageBuild 'test.bin'
    [IO.File]::WriteAllText($sourceFile, 'x')
    $values = foreach ($column in $candidateColumns) {
        switch ($column) {
            'Source' { 'data\bin\test.bin' }
            'SourcePath' { $sourceFile }
            'Category' { 'Unclassified' }
            'Language' { 'Neutral' }
            'Kind' { 'texture' }
            'ImagePath' { Join-Path $stageBuild 'test.png' }
            'OriginalId' { 'TEXTURE_CANDIDATES:test' }
            default { '' }
        }
    }
    $row = ($values | ForEach-Object { '"' + $_ + '"' }) -join ','
    Set-Content -LiteralPath (Join-Path $stageBuild 'TEXTURE_CANDIDATES\candidates.csv') -Value @($candidateHeader, $row) -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $stageBuild 'TEXTURE_CANDIDATES\review.csv') -Value (Get-Content -LiteralPath (Join-Path $build 'TEXTURE_CANDIDATES\review.csv') -TotalCount 1) -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $stageBuild 'TEXTURE_2D\files.csv') -Value (Get-Content -LiteralPath (Join-Path $build 'TEXTURE_2D\files.csv') -TotalCount 1) -Encoding UTF8
    $stageArgs = @('-Stage', 'context', '-Build', $stageBuild, '-SourceRoot', $stageSource, '-RomSHA256', ('a' * 64))
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the first stage run executes' ($LASTEXITCODE -eq 0)
    $receiptPath = Join-Path $stageBuild 'stage-context.json'
    $stageOutput = Join-Path $stageBuild 'TEXTURE_CONTEXT'
    Assert 'the first run writes the stage output and its record' ((Test-Path -LiteralPath (Join-Path $stageOutput 'candidates.csv') -PathType Leaf) -and (Test-Path -LiteralPath $receiptPath -PathType Leaf))
    Assert 'the first run records the stage as executed' ((Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    $firstHash = (Get-FileHash -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Algorithm SHA256).Hash
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the second stage run reuses the verified record' ($LASTEXITCODE -eq 0 -and (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed' -and
        ((Get-FileHash -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Algorithm SHA256).Hash -eq $firstHash))
    Add-Content -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Value 'tampered'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'a tampered record redoes the stage' ($LASTEXITCODE -eq 0 -and (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    Assert 'the redone stage restores the recorded output' ((Get-FileHash -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Algorithm SHA256).Hash -eq $firstHash)
    Add-Content -LiteralPath (Join-Path $stageOutput 'summary.json') -Value 'tampered'
    $beforeTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath $stageOutput -File -Recurse) { $beforeTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    Remove-Item -LiteralPath (Join-Path $stageBuild 'TEXTURE_CANDIDATES\candidates.csv') -Force
    $ErrorActionPreference = 'Continue'
    & $dotnetHost $appDll @stageArgs *> $null
    $brokenExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a broken input fails the stage' ($brokenExit -ne 0)
    $afterTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath $stageOutput -File -Recurse) { $afterTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    $treeSame = ($beforeTree.Count -eq $afterTree.Count)
    foreach ($key in $beforeTree.Keys) { if (-not $afterTree.ContainsKey($key) -or $afterTree[$key] -ne $beforeTree[$key]) { $treeSame = $false } }
    Assert 'a failed run leaves the previous output untouched' $treeSame
    Assert 'a failed run leaves no temporary folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.context.staging-*').Count -eq 0)

    Write-Host ("Context parity passed: {0} assertions, {1} rows, {2} review rows, {3} categories." -f $script:checks, $contextRows.Count, $reviewRows.Count, @($summary.Categories).Count)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
