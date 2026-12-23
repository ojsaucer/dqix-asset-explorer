<#
.SYNOPSIS
Compares the ported C# library stage with the script's library, then walks the stage paths.
.DESCRIPTION
Real-checkpoint suite. It needs the desktop build and a prepared build under DQIX_DATA whose
TEXTURE_LIBRARY was written by Build-DqixTextureLibrary.ps1 (with TEXTURE_METADATA and TEXTURE_MAPS
beside it). It runs the compiled stage body into a fresh folder and compares every produced file with
the script's library, byte for byte. It then builds a small synthetic prepared build with two candidate
rows and checks the four stage paths: first run executes, second run reuses the verified record, a
tampered record redoes the stage, and a broken input fails with the previous output intact and no
temporary folder left. Two refusal cases the script really has are also required: a candidate manifest
without a required column, and a missing candidate manifest.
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
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_LIBRARY\summary.json') -File -ErrorAction SilentlyContinue |
    Where-Object {
        $library = $_.Directory.FullName
        $build = $_.Directory.Parent.FullName
        (Test-Path -LiteralPath (Join-Path $library 'gallery.html') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $library 'details\manifest.json') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $build 'TEXTURE_METADATA\candidates.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $build 'TEXTURE_MAPS\obg-sources.csv') -PathType Leaf)
    } | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: the C# library stage needs the desktop build and a prepared build with a script library.'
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
$build = Resolve-RealPath $preparedBuilds[0].Directory.Parent.FullName
$library = $preparedBuilds[0].Directory.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-library-' + [guid]::NewGuid().ToString('N'))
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
    & $dotnetHost $appDll '-StageLibrary' $build '-Out' $parityOutput | Out-Null
    Assert 'the C# library stage exits cleanly' ($LASTEXITCODE -eq 0)
    $left = Tree $parityOutput
    $right = Tree $library
    Assert 'C# writes the same file set as the script' ($left.Count -eq $right.Count)
    $different = @($left.Keys | Where-Object { -not $right.ContainsKey($_) -or $right[$_] -ne $left[$_] })
    if ($different.Count -gt 0) { Write-Host ("Differing files ({0}): {1}" -f $different.Count, (($different | Select-Object -First 8) -join ', ')) }
    Assert 'every file C# writes equals the script byte for byte' ($different.Count -eq 0)
    $ported = Get-Content -LiteralPath (Join-Path $parityOutput 'summary.json') -Raw | ConvertFrom-Json
    $scripted = Get-Content -LiteralPath (Join-Path $library 'summary.json') -Raw | ConvertFrom-Json
    Assert 'the ported summary reports the same assets and occurrences' ($ported.SchemaVersion -eq 2 -and
        $ported.CanonicalAssets -eq $scripted.CanonicalAssets -and $ported.Occurrences -eq $scripted.Occurrences -and
        $ported.ReviewRows -eq $scripted.ReviewRows -and $ported.CopyFailures -eq 0)
    Assert 'the ported library keeps its two manifest copies' ((Test-Path -LiteralPath (Join-Path $parityOutput 'candidates.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $parityOutput 'obg-sources.csv') -PathType Leaf))

    # Synthetic prepared build: two candidates, one category, one shared source.
    $stageBuild = Join-Path $root 'build'
    $metadata = Join-Path $stageBuild 'TEXTURE_METADATA'
    $maps = Join-Path $stageBuild 'TEXTURE_MAPS'
    [void][IO.Directory]::CreateDirectory($metadata)
    [void][IO.Directory]::CreateDirectory($maps)
    Add-Type -AssemblyName System.Drawing
    $images = @()
    foreach ($spec in @(@('a', [Drawing.Color]::Red), @('b', [Drawing.Color]::Blue))) {
        $png = Join-Path $metadata ('native-' + $spec[0] + '.png')
        $bitmap = [Drawing.Bitmap]::new(2, 2)
        try { $bitmap.SetPixel(0, 0, $spec[1]); $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
        $images += $png
    }
    $rows = @(
        [pscustomobject]@{ ImagePath = $images[0]; Source = 'synthetic-one'; SourcePath = $images[0]; SourceTexture = 'one'; Palette = 'embedded';
            Evidence = 'synthetic fixture'; Kind = 'sprite-part'; Category = 'UI'; Language = 'English'; OriginalId = 'fixture:1' },
        [pscustomobject]@{ ImagePath = $images[1]; Source = 'synthetic-two'; SourcePath = $images[1]; SourceTexture = 'two'; Palette = 'embedded';
            Evidence = 'synthetic fixture'; Kind = 'sprite-part'; Category = 'UI'; Language = 'Neutral'; OriginalId = 'fixture:2' })
    $candidatePath = Join-Path $metadata 'candidates.csv'
    $rows | Export-Csv -LiteralPath $candidatePath -NoTypeInformation -Encoding UTF8
    $columns = @('ImagePath', 'Source', 'SourcePath', 'SourceTexture', 'Palette', 'Evidence', 'Kind', 'Category', 'Language', 'OriginalId')
    [IO.File]::WriteAllText((Join-Path $metadata 'review.csv'), ('"' + ($columns -join '","') + '"' + "`r`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $maps 'obg-sources.csv'), '"Source","SourcePath"' + "`r`n", [Text.UTF8Encoding]::new($false))
    # The source root is this repository: it holds the application manifest the identity is built from.
    $stageArgs = @('-StageLibrary', $stageBuild, '-SourceRoot', $PSScriptRoot, '-RomSHA256', ('a' * 64))
    $out = Join-Path $stageBuild 'TEXTURE_LIBRARY'
    $receiptPath = Join-Path $stageBuild 'stage-library.json'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the first stage run executes' ($LASTEXITCODE -eq 0)
    Assert 'the first run writes the library and its record' ((Test-Path -LiteralPath (Join-Path $out 'gallery.html') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $out 'details\manifest.json') -PathType Leaf) -and (Test-Path -LiteralPath $receiptPath -PathType Leaf))
    $first = Get-Content -LiteralPath (Join-Path $out 'summary.json') -Raw | ConvertFrom-Json
    Assert 'the library holds both canonical assets and their copies' ($first.CanonicalAssets -eq 2 -and $first.Occurrences -eq 2 -and
        $first.VerifiedCopies -eq 2 -and @(Get-ChildItem -LiteralPath (Join-Path $out 'textures') -File -Recurse -Filter '*.png').Count -eq 2 -and
        @(Get-ChildItem -LiteralPath (Join-Path $out 'thumbnails') -File -Filter '*.png').Count -eq 2)
    $firstHash = (Get-FileHash -LiteralPath (Join-Path $out 'assets.csv') -Algorithm SHA256).Hash
    $second = & $dotnetHost $appDll @stageArgs
    Assert 'the second stage run reuses the verified record' ($LASTEXITCODE -eq 0 -and (@($second) -join "`n") -match 'STAGELIBRARY verified' -and
        ((Get-FileHash -LiteralPath (Join-Path $out 'assets.csv') -Algorithm SHA256).Hash -eq $firstHash))
    Add-Content -LiteralPath (Join-Path $out 'assets.csv') -Value 'tampered'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'a tampered record redoes the stage' ($LASTEXITCODE -eq 0 -and (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    Assert 'the redone stage restores the recorded output' ((Get-FileHash -LiteralPath (Join-Path $out 'assets.csv') -Algorithm SHA256).Hash -eq $firstHash)

    # A broken input: the checkpoint must stay as it was and no temporary folder may remain.
    Add-Content -LiteralPath (Join-Path $out 'summary.json') -Value 'tampered'
    $before = Tree $out
    $candidateBytes = [IO.File]::ReadAllBytes($candidatePath)
    $rows | Select-Object ImagePath, Source, SourcePath, SourceTexture, Palette, Evidence, Kind, Category, Language |
        Export-Csv -LiteralPath $candidatePath -NoTypeInformation -Encoding UTF8
    $ErrorActionPreference = 'Continue'
    $failure = & $dotnetHost $appDll @stageArgs *>&1
    $brokenExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a candidate manifest without a required column fails the stage' ($brokenExit -ne 0)
    Assert 'the failure names the missing column' ((@($failure) -join "`n") -match 'Candidate CSV missing column: OriginalId')
    $after = Tree $out
    $same = ($before.Count -eq $after.Count)
    foreach ($key in $before.Keys) { if (-not $after.ContainsKey($key) -or $after[$key] -ne $before[$key]) { $same = $false } }
    Assert 'a failed run leaves the previous output untouched' $same
    Assert 'a failed run leaves no temporary folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.library.staging-*').Count -eq 0)

    # A missing candidate manifest is refused before any output is written.
    [IO.File]::WriteAllBytes($candidatePath, $candidateBytes)
    Remove-Item -LiteralPath $candidatePath -Force
    $ErrorActionPreference = 'Continue'
    $missing = & $dotnetHost $appDll @stageArgs *>&1
    $missingExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a missing candidate manifest fails the stage' ($missingExit -ne 0)
    Assert 'the failure names the candidate manifest' ((@($missing) -join "`n") -match 'Library candidate manifest missing')

    Write-Host ("Library parity passed: {0} assertions, {1} assets, {2} occurrences, {3} files compared." -f $script:checks, $first.CanonicalAssets, $first.Occurrences, $left.Count)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
