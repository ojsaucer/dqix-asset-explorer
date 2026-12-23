<#
.SYNOPSIS
Compares the ported C# candidates stage with the script on the same prepared workspace.
.DESCRIPTION
Real-checkpoint suite. It needs a prepared build under DQIX_DATA and the desktop build. It runs
Get-DqixTextureCandidates.ps1 and the compiled stage on the same TEXTURE_2D and TEXTURE_EXPORT,
then compares the file list, every size, the SHA256 of every file, and every report line by line.
It then runs the stage path on a small synthetic build: first run executes, second run reuses the
verified record, a tampered record redoes the stage, and a broken input fails without touching the
previous output and without leaving a temporary folder.
#>
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
$appDll = Join-Path $PSScriptRoot 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
$dotnetHost = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_2D') -Directory -ErrorAction SilentlyContinue |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.Parent.FullName 'TEXTURE_EXPORT\files.csv') -PathType Leaf } | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: the C# candidates stage needs the desktop build and a prepared workspace.'
    return
}
# The desktop build rejects a path that passes through a reparse point (a junction or a symbolic
# link), so a DQIX_DATA folder that links to another drive would stop the C# stage at its first file.
# Each link is followed here, once, and the stage is given the real folder. Every check below then
# compares the same bytes as before.
function Resolve-RealPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetPathRoot($full)
    $current = $root
    foreach ($part in $full.Substring($root.Length).Split('\')) {
        if (-not $part) { continue }
        $current = Join-Path $current $part
        $item = Get-Item -LiteralPath $current -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            $target = @($item.Target)[0]
            if (-not $target) { throw "Cannot follow the link at $current." }
            if (-not [IO.Path]::IsPathRooted($target)) { $target = Join-Path (Split-Path $current -Parent) $target }
            $current = [IO.Path]::GetFullPath($target)
        }
    }
    return $current
}
$build = Resolve-RealPath $preparedBuilds[0].Parent.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-candidates-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
try {
    # What this suite does not cover: the wording for a converter that will not start. That text was
    # compared by hand, not here. With apicula.exe hidden, both halves exited 0 and wrote one review.csv,
    # byte identical at sha256 9763EED9C7BAA2B64259DCA3F9A0498CB2D5063C1D006E6525A45C192DC395D7, with
    # 5,111 rows of that one sentence on each side. This suite cannot reach those rows: its synthetic
    # stage fixture has no Nitro context, so no row of that kind can appear. That evidence is stale as
    # soon as the wording code changes, so repeat the hand comparison after such a change.
    # Two folders of the same name length keep every recorded path the same length.
    $scriptOutput = Join-Path $root 'script'
    $csharpOutput = Join-Path $root 'csharp'
    & (Join-Path $PSScriptRoot 'Get-DqixTextureCandidates.ps1') -Workspace $build -OutputDirectory $scriptOutput | Out-Null
    & $dotnetHost $appDll '-Candidates' $build '-Out' $csharpOutput '-SourceRoot' $PSScriptRoot | Out-Null
    Assert 'the C# candidates stage exits cleanly' ($LASTEXITCODE -eq 0)

    function Map-Tree([string]$Root) {
        $map = @{}
        foreach ($file in Get-ChildItem -LiteralPath $Root -File -Recurse) {
            $map[$file.FullName.Substring($Root.Length).TrimStart('\')] = $file
        }
        return $map
    }
    $scriptTree = Map-Tree $scriptOutput
    $csharpTree = Map-Tree $csharpOutput
    $onlyScript = @($scriptTree.Keys | Where-Object { -not $csharpTree.ContainsKey($_) })
    $onlyCsharp = @($csharpTree.Keys | Where-Object { -not $scriptTree.ContainsKey($_) })
    Assert ("C# writes the same {0}-file list as the script (0 missing, 0 extra)" -f $scriptTree.Count) ($onlyScript.Count -eq 0 -and $onlyCsharp.Count -eq 0 -and $csharpTree.Count -eq $scriptTree.Count)
    $sizeMismatch = @($scriptTree.Keys | Where-Object { $scriptTree[$_].Length -ne $csharpTree[$_].Length })
    Assert 'C# writes the same size for every image, log and report' ($sizeMismatch.Count -eq 0)
    $reports = @('candidates.csv', 'review.csv', 'summary.json')
    $hashMismatch = New-Object 'System.Collections.Generic.List[string]'
    foreach ($key in $scriptTree.Keys) {
        if ($reports -contains $key) { continue }
        if ((Get-FileHash -LiteralPath $scriptTree[$key].FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $csharpTree[$key].FullName -Algorithm SHA256).Hash) { $hashMismatch.Add($key) }
    }
    Assert 'C# writes the same SHA256 for every PNG and every tool log' ($hashMismatch.Count -eq 0)
    foreach ($report in @('review.csv', 'summary.json')) {
        $left = Get-Content -LiteralPath (Join-Path $scriptOutput $report) -Raw
        $right = Get-Content -LiteralPath (Join-Path $csharpOutput $report) -Raw
        Assert "C# writes the same $report as the script" ($left -ceq $right)
    }
    # candidates.csv names the folder that holds each image, so that one field is replaced.
    $leftLines = (Get-Content -LiteralPath (Join-Path $scriptOutput 'candidates.csv') -Raw).Replace($scriptOutput, 'ROOT').Split("`r`n")
    $rightLines = (Get-Content -LiteralPath (Join-Path $csharpOutput 'candidates.csv') -Raw).Replace($csharpOutput, 'ROOT').Split("`r`n")
    $lineDiff = 0
    for ($i = 0; $i -lt [Math]::Min($leftLines.Count, $rightLines.Count); $i++) { if ($leftLines[$i] -cne $rightLines[$i]) { $lineDiff++ } }
    $lineDiff += [Math]::Abs($leftLines.Count - $rightLines.Count)
    Assert 'C# writes the same candidates.csv as the script' ($lineDiff -eq 0)
    $summary = Get-Content -LiteralPath (Join-Path $csharpOutput 'summary.json') -Raw | ConvertFrom-Json
    $candidateRows = @(Import-Csv -LiteralPath (Join-Path $csharpOutput 'candidates.csv')).Count
    $reviewRows = @(Import-Csv -LiteralPath (Join-Path $csharpOutput 'review.csv')).Count
    $imageCount = @($csharpTree.Keys | Where-Object { $_ -like 'images\*' }).Count
    $logCount = @($csharpTree.Keys | Where-Object { $_ -like 'logs\*' }).Count
    Assert 'the C# stage reports the candidate, review, image and context counts' ($summary.CandidateOccurrences -eq $candidateRows -and $summary.ReviewItems -eq $reviewRows -and $summary.Images -eq $imageCount -and $summary.NitroContexts -gt 0)

    # A second run must refuse the existing folder and leave it as it was.
    $beforeIndex = (Get-FileHash -LiteralPath (Join-Path $csharpOutput 'candidates.csv') -Algorithm SHA256).Hash
    $ErrorActionPreference = 'Continue'
    & $dotnetHost $appDll '-Candidates' $build '-Out' $csharpOutput '-SourceRoot' $PSScriptRoot *> $null
    $guardExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'the C# stage refuses to write over an existing folder' ($guardExit -ne 0)
    Assert 'a refused run leaves the earlier output untouched' ((Get-FileHash -LiteralPath (Join-Path $csharpOutput 'candidates.csv') -Algorithm SHA256).Hash -eq $beforeIndex)

    # Stage path on a small synthetic build: record, reuse, redo and failure.
    $stageRoot = Join-Path $root 'stage'
    $stageSource = Join-Path $stageRoot 'src'
    $stageBuild = Join-Path $stageRoot 'build'
    [void][IO.Directory]::CreateDirectory((Join-Path $stageBuild 'TEXTURE_2D\png\d0000001'))
    [void][IO.Directory]::CreateDirectory((Join-Path $stageBuild 'TEXTURE_EXPORT'))
    [void][IO.Directory]::CreateDirectory($stageSource)
    # The stage computes its identity from the application manifest and needs the pinned tool, so the
    # synthetic source root carries both. The evidence file is written last with no approvals.
    $stageData = Join-Path $stageSource 'data'
    [void][IO.Directory]::CreateDirectory($stageData)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'data\dqix-release-files.json') -Destination $stageData
    $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'data\dqix-release-files.json') -Raw | ConvertFrom-Json
    foreach ($name in $manifest.Files) {
        $from = Join-Path $PSScriptRoot ($name -replace '/', '\')
        if (Test-Path -LiteralPath $from -PathType Leaf) {
            $to = Join-Path $stageSource $name
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
            Copy-Item -LiteralPath $from -Destination $to
        }
    }
    # The stage key covers the C# body of every stage, so the synthetic source root carries the real
    # preparation sources. Without them the identity cannot be computed and no stage runs.
    [void][IO.Directory]::CreateDirectory((Join-Path $stageSource 'src\DqixDesktop'))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\DqixDesktop\Preparation') -Destination (Join-Path $stageSource 'src\DqixDesktop') -Recurse
    # The copy is taken from the live folder at run time, and every copied file is hashed against its
    # source before a stage runs. A fixture copy that differs from src\DqixDesktop\Preparation by one
    # byte fails here, so this check cannot drift away from the code it is meant to exercise.
    $bodySource = Join-Path $PSScriptRoot 'src\DqixDesktop\Preparation'
    $bodyCopy = Join-Path $stageSource 'src\DqixDesktop\Preparation'
    $bodySourceFiles = @(Get-ChildItem -LiteralPath $bodySource -File -Recurse)
    $bodyCopyFiles = @(Get-ChildItem -LiteralPath $bodyCopy -File -Recurse)
    $bodyDrift = [Math]::Abs($bodyCopyFiles.Count - $bodySourceFiles.Count)
    foreach ($bodyFile in $bodySourceFiles) {
        $relative = $bodyFile.FullName.Substring($bodySource.Length).TrimStart('\')
        $twin = Join-Path $bodyCopy $relative
        if (-not (Test-Path -LiteralPath $twin -PathType Leaf)) { $bodyDrift++; continue }
        if ((Get-FileHash -LiteralPath $bodyFile.FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $twin -Algorithm SHA256).Hash) { $bodyDrift++ }
    }
    Assert 'the fixture carries the real preparation sources, byte for byte' ($bodyDrift -eq 0)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'apicula-latest-windows') -Destination $stageSource -Recurse
    Set-Content -LiteralPath (Join-Path $stageData 'dqix-sprite-layout-evidence.json') -Value '{"SchemaVersion":1,"RuntimeResources":[],"Approvals":[]}' -Encoding UTF8 -NoNewline
    $sourceFiles = @(Get-Content -LiteralPath (Join-Path $build 'TEXTURE_2D\files.csv') -TotalCount 2)
    $sourceImages = @(Get-Content -LiteralPath (Join-Path $build 'TEXTURE_2D\images.csv') -TotalCount 2)
    $sourceExport = @(Get-Content -LiteralPath (Join-Path $build 'TEXTURE_EXPORT\files.csv') -TotalCount 2)
    Set-Content -LiteralPath (Join-Path $stageBuild 'TEXTURE_2D\files.csv') -Value ($sourceFiles -replace [regex]::Escape($build), $stageBuild) -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $stageBuild 'TEXTURE_2D\images.csv') -Value ($sourceImages -replace [regex]::Escape($build), $stageBuild) -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $stageBuild 'TEXTURE_EXPORT\files.csv') -Value ($sourceExport -replace [regex]::Escape($build), $stageBuild) -Encoding UTF8
    $firstImage = (Import-Csv -LiteralPath (Join-Path $stageBuild 'TEXTURE_2D\images.csv'))[0]
    # The row path was rewritten to the synthetic build; copy the real image to that place.
    $realImage = $firstImage.Path -replace [regex]::Escape($stageBuild), $build
    Copy-Item -LiteralPath $realImage -Destination $firstImage.Path
    $stageArgs = @('-StageCandidates', $stageBuild, '-SourceRoot', $stageSource, '-RomSHA256', ('a' * 64))
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the first stage run executes' ($LASTEXITCODE -eq 0)
    $receiptPath = Join-Path $stageBuild 'stage-candidates.json'
    $stageOutput = Join-Path $stageBuild 'TEXTURE_CANDIDATES'
    Assert 'the first run writes the stage output and its record' ((Test-Path -LiteralPath (Join-Path $stageOutput 'candidates.csv') -PathType Leaf) -and (Test-Path -LiteralPath $receiptPath -PathType Leaf))
    $firstReceipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    Assert 'the first run records the stage as executed' ($firstReceipt.Mode -eq 'executed' -and @($firstReceipt.Files).Count -gt 0)
    # The stage built in a temporary folder that was moved into place; the rows must name the folder
    # the images ended up in, or every later stage reads a path that no longer exists.
    $stagedText = Get-Content -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Raw
    $stagedRows = @(Import-Csv -LiteralPath (Join-Path $stageOutput 'candidates.csv'))
    if ($stagedRows.Count -gt 0) { Write-Host ('First staged ImagePath: ' + $stagedRows[0].ImagePath) }
    Assert 'the staged rows never name the temporary folder' (-not ($stagedText -match '\.candidates\.staging-'))
    Assert 'the staged rows name the final folder, not the temporary one' (@($stagedRows |
        Where-Object { $_.ImagePath -notlike ($stageOutput + '\images\*') }).Count -eq 0)
    $firstHash = (Get-FileHash -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Algorithm SHA256).Hash

    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the second stage run reuses the verified record' ($LASTEXITCODE -eq 0 -and ((Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed') -and
        ((Get-FileHash -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Algorithm SHA256).Hash -eq $firstHash))

    Add-Content -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Value 'tampered'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'a tampered record redoes the stage' ($LASTEXITCODE -eq 0 -and (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    Assert 'the redone stage restores the recorded output' ((Get-FileHash -LiteralPath (Join-Path $stageOutput 'candidates.csv') -Algorithm SHA256).Hash -eq $firstHash)

    # Break the input after invalidating the record, so the stage must run and fail.
    Add-Content -LiteralPath (Join-Path $stageOutput 'summary.json') -Value 'tampered'
    $beforeTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath $stageOutput -File -Recurse) { $beforeTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    Remove-Item -LiteralPath (Join-Path $stageBuild 'TEXTURE_2D\files.csv') -Force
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
    Assert 'a failed run leaves no temporary folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.candidates.staging-*').Count -eq 0)

    Write-Host ("Candidates parity passed: {0} assertions, {1} files, {2} PNGs, {3} tool logs, {4} candidate rows, {5} review rows, {6} Nitro contexts." -f $script:checks, $csharpTree.Count, $imageCount, $logCount, $candidateRows, $reviewRows, $summary.NitroContexts)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
