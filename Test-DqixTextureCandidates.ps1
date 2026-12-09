<#
.SYNOPSIS
Compares the ported C# candidates 2D slice with the script on the same prepared workspace.
.DESCRIPTION
Real-checkpoint suite. It needs a prepared build under DQIX_DATA and the desktop build. It runs
Export-DqixTextureCandidates.ps1 -TwoDimensionalOnly and the compiled 2D slice on the same
TEXTURE_2D, then compares the file list, every size, the SHA256 of every file, and both reports
line by line. Evidence printed: counts for files, images, candidate rows and review rows.
The Nitro half of the stage is a later slice and is not covered here.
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
    Write-Host 'SKIP: the C# candidates 2D slice needs the desktop build and a prepared workspace.'
    return
}
$build = $preparedBuilds[0].Parent.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-candidates-2d-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
try {
    # Two folders of the same name length keep every recorded path the same length.
    $scriptOutput = Join-Path $root 'script'
    $csharpOutput = Join-Path $root 'csharp'
    & (Join-Path $PSScriptRoot 'Get-DqixTextureCandidates.ps1') -Workspace $build -OutputDirectory $scriptOutput -TwoDimensionalOnly | Out-Null
    & $dotnetHost $appDll '-Candidates2d' $build '-Out' $csharpOutput '-SourceRoot' $PSScriptRoot | Out-Null
    Assert 'the C# candidates 2D slice exits cleanly' ($LASTEXITCODE -eq 0)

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
    Assert 'C# writes the same size for every image and report' ($sizeMismatch.Count -eq 0)
    $reports = @('candidates.csv', 'review.csv', 'summary.json')
    $hashMismatch = New-Object 'System.Collections.Generic.List[string]'
    foreach ($key in $scriptTree.Keys) {
        if ($reports -contains $key) { continue }
        if ((Get-FileHash -LiteralPath $scriptTree[$key].FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $csharpTree[$key].FullName -Algorithm SHA256).Hash) { $hashMismatch.Add($key) }
    }
    Assert 'C# writes the same SHA256 for every PNG' ($hashMismatch.Count -eq 0)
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
    Assert 'the C# slice reports the candidate, review and image counts' ($summary.CandidateOccurrences -eq $candidateRows -and $summary.ReviewItems -eq $reviewRows -and $summary.Images -eq $imageCount)

    # A second run must refuse the existing folder and leave it as it was.
    $beforeIndex = (Get-FileHash -LiteralPath (Join-Path $csharpOutput 'candidates.csv') -Algorithm SHA256).Hash
    $ErrorActionPreference = 'Continue'
    & $dotnetHost $appDll '-Candidates2d' $build '-Out' $csharpOutput '-SourceRoot' $PSScriptRoot *> $null
    $guardExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'the C# slice refuses to write over an existing folder' ($guardExit -ne 0)
    Assert 'a refused run leaves the earlier output untouched' ((Get-FileHash -LiteralPath (Join-Path $csharpOutput 'candidates.csv') -Algorithm SHA256).Hash -eq $beforeIndex)

    Write-Host ("Candidates 2D parity passed: {0} assertions, {1} files, {2} PNGs, {3} candidate rows, {4} review rows." -f $script:checks, $csharpTree.Count, $imageCount, $candidateRows, $reviewRows)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
