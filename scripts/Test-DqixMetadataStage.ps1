<#
.SYNOPSIS
Compares the ported C# metadata stage with the script's TEXTURE_METADATA, then walks the stage paths.
.DESCRIPTION
Real-checkpoint suite. It needs the desktop build and a prepared build under DQIX_DATA whose
TEXTURE_METADATA was written by Add-DqixReplacementMetadata.ps1 (with TEXTURE_CONTEXT, TEXTURE_EXPORT
and TEXTURE_2D beside it). It runs the compiled stage body into a fresh folder and compares all three
files with the script's, byte for byte. It then builds a small synthetic prepared build and checks the
four stage paths: first run executes, second run reuses the verified record, a tampered record redoes
the stage, and a broken input fails with the previous output intact and no temporary folder left. Two
refusals the script really has are also required: an output folder that is not fresh, and a missing
candidate manifest.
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
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_METADATA\summary.json') -File -ErrorAction SilentlyContinue |
    Where-Object {
        $metadata = $_.Directory.FullName
        $build = $_.Directory.Parent.FullName
        (Test-Path -LiteralPath (Join-Path $build 'TEXTURE_CONTEXT\candidates.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $build 'TEXTURE_CONTEXT\review.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $build 'TEXTURE_EXPORT\files.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $build 'TEXTURE_2D\files.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $metadata 'candidates.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $metadata 'review.csv') -PathType Leaf)
    } | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: the C# metadata stage needs the desktop build and a prepared build with a script metadata folder.'
    return
}
$build = $preparedBuilds[0].Directory.Parent.FullName
$metadata = $preparedBuilds[0].Directory.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-metadata-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
function Tree([string]$Folder) {
    $map = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Folder -File -Recurse) {
        $map[$file.FullName.Substring($Folder.Length)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    return $map
}
try {
    # Parity: the same inputs, a fresh output folder, every file compared.
    $parityOutput = Join-Path $root 'parity'
    & $dotnetHost $appDll '-StageMetadata' $build '-Out' $parityOutput | Out-Null
    Assert 'the C# metadata stage exits cleanly' ($LASTEXITCODE -eq 0)
    $left = Tree $parityOutput
    $right = Tree $metadata
    Assert 'C# writes the same three files as the script' ($left.Count -eq 3 -and $right.Count -eq 3)
    $different = @($left.Keys | Where-Object { -not $right.ContainsKey($_) -or $right[$_] -ne $left[$_] })
    if ($different.Count -gt 0) { Write-Host (("Differing files ({0}): {1}" -f $different.Count, (($different | Select-Object -First 8) -join ', '))) }
    Assert 'every file C# writes equals the script byte for byte' ($different.Count -eq 0)
    $ported = Get-Content -LiteralPath (Join-Path $parityOutput 'summary.json') -Raw | ConvertFrom-Json
    $scripted = Get-Content -LiteralPath (Join-Path $metadata 'summary.json') -Raw | ConvertFrom-Json
    Assert 'the ported summary reports the same mapping totals' ($ported.CandidateOccurrences -eq $scripted.CandidateOccurrences -and
        $ported.MappedReadOnly -eq $scripted.MappedReadOnly -and $ported.MappingBlocked -eq $scripted.MappingBlocked -and
        $ported.Complete -eq $false -and $ported.EncodingVerified -eq $false)
    Assert 'the ported candidates keep the six appended columns' ((Get-Content -LiteralPath (Join-Path $parityOutput 'candidates.csv') -TotalCount 1) -match
        '"StableSourceKey","SourceRelativePath","SourceSHA256","ArchiveChain","ReplacementMetadata","ReplacementReadiness"')

    # Synthetic prepared build: two candidates whose kind cannot be mapped, so both take the blocker path.
    $stageBuild = Join-Path $root 'build'
    $context = Join-Path $stageBuild 'TEXTURE_CONTEXT'
    foreach ($folder in @($context, (Join-Path $stageBuild 'TEXTURE_EXPORT'), (Join-Path $stageBuild 'TEXTURE_2D'))) {
        [void][IO.Directory]::CreateDirectory($folder)
    }
    $sources = @()
    foreach ($name in @('one', 'two')) {
        $path = Join-Path $stageBuild ('native-' + $name + '.bin')
        [IO.File]::WriteAllText($path, ('fixture-' + $name))
        $sources += $path
    }
    $rows = @(
        [pscustomobject]@{ ImagePath = $sources[0]; Source = 'fixture-one'; SourcePath = $sources[0]; SourceTexture = 'one'; Palette = 'embedded';
            Evidence = 'synthetic fixture'; Kind = 'fixture-part'; Category = 'UI'; Language = 'English'; OriginalId = 'fixture:1' },
        [pscustomobject]@{ ImagePath = $sources[1]; Source = 'fixture-two'; SourcePath = $sources[1]; SourceTexture = 'two'; Palette = 'embedded';
            Evidence = 'synthetic fixture'; Kind = 'fixture-part'; Category = 'UI'; Language = 'Neutral'; OriginalId = 'fixture:2' })
    $candidatePath = Join-Path $context 'candidates.csv'
    $rows | Export-Csv -LiteralPath $candidatePath -NoTypeInformation -Encoding UTF8
    [IO.File]::WriteAllText((Join-Path $context 'review.csv'),
        '"Source","SourcePath","OriginalId","Reason"' + "`r`n" + '"fixture-one","x","fixture:1","synthetic collector review"' + "`r`n",
        [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path (Join-Path $stageBuild 'TEXTURE_EXPORT') 'files.csv'),
        '"Id","Parent","Source","Path","Signature","Extension","Bytes","SHA256","Status"' + "`r`n", [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path (Join-Path $stageBuild 'TEXTURE_2D') 'files.csv'),
        '"Id","OriginalId","Parent","Source","Path","Status"' + "`r`n", [Text.UTF8Encoding]::new($false))
    # The source root is this repository: it holds the application manifest the identity is built from.
    $stageArgs = @('-StageMetadata', $stageBuild, '-SourceRoot', $PSScriptRoot, '-RomSHA256', ('a' * 64))
    $out = Join-Path $stageBuild 'TEXTURE_METADATA'
    $receiptPath = Join-Path $stageBuild 'stage-metadata.json'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the first stage run executes' ($LASTEXITCODE -eq 0)
    Assert 'the first run writes the metadata folder and its record' ((Test-Path -LiteralPath (Join-Path $out 'candidates.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $out 'review.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $out 'summary.json') -PathType Leaf) -and (Test-Path -LiteralPath $receiptPath -PathType Leaf))
    $first = Get-Content -LiteralPath (Join-Path $out 'summary.json') -Raw | ConvertFrom-Json
    $firstRows = @(Import-Csv -LiteralPath (Join-Path $out 'candidates.csv'))
    Assert 'both unprovable mappings are recorded as blocked' ($first.CandidateOccurrences -eq 2 -and $first.MappedReadOnly -eq 0 -and
        $first.MappingBlocked -eq 2 -and @($firstRows | Where-Object ReplacementReadiness -eq 'MappingBlocked').Count -eq 2)
    Assert 'each blocked mapping carries a stable identity and a reason' (@($firstRows | Where-Object {
            $_.StableSourceKey -match '^[0-9a-f]{64}$' -and $_.SourceSHA256 -match '^[0-9a-f]{64}$' -and
            $_.ReplacementMetadata -match 'Unsupported native image kind'
        }).Count -eq 2)
    $firstReview = @(Import-Csv -LiteralPath (Join-Path $out 'review.csv'))
    Assert 'the blocked rows join the collector review' ($firstReview.Count -eq 3 -and
        @($firstReview | Where-Object Reason -like 'Replacement mapping blocked: *').Count -eq 2)
    $firstHash = (Get-FileHash -LiteralPath (Join-Path $out 'candidates.csv') -Algorithm SHA256).Hash
    $second = & $dotnetHost $appDll @stageArgs
    Assert 'the second stage run reuses the verified record' ($LASTEXITCODE -eq 0 -and (@($second) -join "`n") -match 'STAGEMETADATA verified' -and
        ((Get-FileHash -LiteralPath (Join-Path $out 'candidates.csv') -Algorithm SHA256).Hash -eq $firstHash))
    Add-Content -LiteralPath (Join-Path $out 'candidates.csv') -Value 'tampered'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'a tampered record redoes the stage' ($LASTEXITCODE -eq 0 -and (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    Assert 'the redone stage restores the recorded output' ((Get-FileHash -LiteralPath (Join-Path $out 'candidates.csv') -Algorithm SHA256).Hash -eq $firstHash)

    # A broken input: the metadata folder must stay as it was and no temporary folder may remain.
    Add-Content -LiteralPath (Join-Path $out 'summary.json') -Value 'tampered'
    $before = Tree $out
    $twoDPath = Join-Path (Join-Path $stageBuild 'TEXTURE_2D') 'files.csv'
    $twoDBytes = [IO.File]::ReadAllBytes($twoDPath)
    Remove-Item -LiteralPath $twoDPath -Force
    $ErrorActionPreference = 'Continue'
    $failure = & $dotnetHost $appDll @stageArgs *>&1
    $brokenExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a missing inventory manifest fails the stage' ($brokenExit -ne 0)
    Assert 'the failure names the missing inventory manifest' (((@($failure) -join "`n")) -match 'TEXTURE_2D\\files\.csv')
    $after = Tree $out
    $same = ($before.Count -eq $after.Count)
    foreach ($key in $before.Keys) { if (-not $after.ContainsKey($key) -or $after[$key] -ne $before[$key]) { $same = $false } }
    Assert 'a failed run leaves the previous output untouched' $same
    Assert 'a failed run leaves no temporary folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.metadata.staging-*').Count -eq 0)
    [IO.File]::WriteAllBytes($twoDPath, $twoDBytes)

    # An output folder that already exists is refused, as the script refuses it.
    $ErrorActionPreference = 'Continue'
    $stale = & $dotnetHost $appDll '-StageMetadata' $stageBuild '-Out' $out *>&1
    $staleExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'an output folder that already exists fails the stage' ($staleExit -ne 0)
    Assert 'the failure names the fresh-folder rule' (((@($stale) -join "`n")) -match 'Choose a fresh metadata directory')

    # A missing candidate manifest is refused before any output is written.
    Remove-Item -LiteralPath $candidatePath -Force
    $ErrorActionPreference = 'Continue'
    $missing = & $dotnetHost $appDll '-StageMetadata' $stageBuild '-Out' (Join-Path $root 'missing') *>&1
    $missingExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a missing candidate manifest fails the stage' ($missingExit -ne 0)
    Assert 'the failure names the candidate manifest' (((@($missing) -join "`n")) -match 'Metadata candidate manifest missing')

    Write-Host ("Metadata parity passed: {0} assertions, {1} rows, {2} mapped, {3} blocked, {4} files compared." -f
        $script:checks, $ported.CandidateOccurrences, $ported.MappedReadOnly, $ported.MappingBlocked, $left.Count)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
