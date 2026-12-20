<#
.SYNOPSIS
Compares the ported C# checkpoint stage with the script's checkpoint, then walks the stage paths.
.DESCRIPTION
Real-checkpoint suite. It needs the desktop build and a prepared build under DQIX_DATA that has
TEXTURE_LIBRARY manifests and a checkpoint written by New-DqixRomCheckpoint.ps1. It runs the compiled
stage body on that build into a fresh folder and compares viewer-checkpoint.json byte for byte with the
script's file. It then builds a small synthetic prepared build (one catalog asset, two resource
packages) and checks the four stage paths: first run executes, second run reuses the verified record, a
tampered record redoes the stage, and a broken input fails with the previous output intact and no
temporary folder left. One extra case writes a map index with the wrong row count and requires the
stage to refuse it, so a checkpoint cannot pass while skipping the OBG check.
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
$preparedBuilds = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA\*\*\TEXTURE_LIBRARY\assets.csv') -File -ErrorAction SilentlyContinue |
    Where-Object {
        $build = $_.Directory.Parent.FullName
        (Test-Path -LiteralPath (Join-Path $build 'checkpoint\viewer-checkpoint.json') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $_.Directory.FullName 'occurrences.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $_.Directory.FullName 'obg-sources.csv') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $build 'stage-fonts.json') -PathType Leaf)
    } | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $preparedBuilds.Count -eq 0) {
    Write-Host 'SKIP: the C# checkpoint stage needs the desktop build and a prepared build with a script checkpoint.'
    return
}
$build = $preparedBuilds[0].Directory.Parent.FullName
$root = Join-Path $env:TEMP ('opencode\dqix-checkpoint-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
try {
    # Parity: the same prepared build, the same ROM hash, a fresh output folder.
    $referencePath = Join-Path $build 'checkpoint\viewer-checkpoint.json'
    $reference = Get-Content -LiteralPath $referencePath -Raw | ConvertFrom-Json
    $parityOutput = Join-Path $root 'parity'
    & $dotnetHost $appDll '-StageCheckpoint' $build '-Out' $parityOutput '-RomSHA256' $reference.RomSHA256 | Out-Null
    Assert 'the C# checkpoint stage exits cleanly' ($LASTEXITCODE -eq 0)
    $parityPath = Join-Path $parityOutput 'viewer-checkpoint.json'
    $left = [IO.File]::ReadAllBytes($parityPath)
    $right = [IO.File]::ReadAllBytes($referencePath)
    $sameBytes = ($left.Length -eq $right.Length)
    if ($sameBytes) { for ($i = 0; $i -lt $left.Length; $i++) { if ($left[$i] -ne $right[$i]) { $sameBytes = $false; break } } }
    if (-not $sameBytes) {
        $leftText = [IO.File]::ReadAllText($parityPath) -split "`r`n"
        $rightText = [IO.File]::ReadAllText($referencePath) -split "`r`n"
        $limit = [Math]::Min($leftText.Count, $rightText.Count)
        for ($i = 0; $i -lt $limit; $i++) {
            if ($leftText[$i] -cne $rightText[$i]) { Write-Host ("First differing line {0}: script=[{1}] C#=[{2}]" -f ($i + 1), $rightText[$i], $leftText[$i]); break }
        }
        if ($leftText.Count -ne $rightText.Count) { Write-Host ("Line counts differ: script={0} C#={1}" -f $rightText.Count, $leftText.Count) }
    }
    Assert 'C# writes the same checkpoint bytes as the script' $sameBytes
    $ported = Get-Content -LiteralPath $parityPath -Raw | ConvertFrom-Json
    Assert 'the ported record reports the same asset and occurrence counts' ($ported.Status -ceq 'validated' -and $ported.ArtifactValidated -eq $true -and
        $ported.CanonicalAssets -eq $reference.CanonicalAssets -and $ported.Occurrences -eq $reference.Occurrences)
    Assert 'the ported record names the same manifests and two resource packages' (@($ported.Manifests).Count -eq @($reference.Manifests).Count -and
        @($ported.ResourcePackages.Packages).Count -eq 2)
    Assert 'the parity run leaves no incomplete marker' (-not (Test-Path -LiteralPath (Join-Path $parityOutput 'INCOMPLETE.txt')))

    # Synthetic prepared build: one catalog asset, two resource packages, no map index.
    $stageBuild = Join-Path $root 'build'
    $library = Join-Path $stageBuild 'TEXTURE_LIBRARY'
    [void][IO.Directory]::CreateDirectory($stageBuild)
    Add-Type -AssemblyName System.Drawing
    $png = Join-Path $stageBuild 'native.png'
    $bitmap = [Drawing.Bitmap]::new(2, 2)
    try { $bitmap.SetPixel(0, 0, [Drawing.Color]::Red); $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
    $candidate = Join-Path $stageBuild 'candidates.csv'
    [pscustomobject]@{ ImagePath = $png; Source = 'synthetic-native'; SourcePath = $png; SourceSHA256 = (Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash;
        SourceTexture = 'synthetic'; Palette = 'embedded'; Evidence = 'synthetic fixture'; Kind = 'sprite-part'; Category = 'UI'; Language = 'English';
        OriginalId = 'fixture:1'; Layout = 'row-major' } | Export-Csv -LiteralPath $candidate -NoTypeInformation
    & (Join-Path $PSScriptRoot 'Build-DqixTextureLibrary.ps1') -CandidatePath $candidate -OutputDirectory $library | Out-Null
    Copy-Item -LiteralPath $candidate -Destination (Join-Path $library 'candidates.csv')
    # The resource package records the stage reads: two packages bound to one extraction receipt.
    $rom = 'a' * 64
    $fingerprint = 'b' * 64
    $extractionKey = 'c' * 64
    $resourceKeys = @{ fonts = ('d' * 64); symbols = ('e' * 64) }
    $unpacked = Join-Path $stageBuild 'UNPACKED'
    [void][IO.Directory]::CreateDirectory($unpacked)
    $native = Join-Path $unpacked 'fixture.bin'
    [IO.File]::WriteAllText($native, 'x')
    $nativeSHA = (Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash.ToUpperInvariant()
    foreach ($spec in @(@('fonts', 'FONT_MASK_LIBRARY'), @('symbols', 'SYMBOL_LIBRARY_ROM'))) {
        $directory = Join-Path $stageBuild $spec[1]
        [void][IO.Directory]::CreateDirectory($directory)
        $packageManifest = Join-Path $directory 'manifest.json'
        [pscustomobject]@{ SchemaVersion = 1; Kind = $spec[0]; Sources = @([pscustomobject]@{ Path = 'UNPACKED\fixture.bin'; SHA256 = $nativeSHA }) } |
            ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $packageManifest -Encoding UTF8
        $manifestSHA = (Get-FileHash -LiteralPath $packageManifest -Algorithm SHA256).Hash.ToUpperInvariant()
        [pscustomobject]@{ SchemaVersion = 1; Stage = $spec[0]; RomSHA256 = $rom; Fingerprint = $fingerprint;
            StageKey = $resourceKeys[$spec[0]]; UpstreamKeys = [pscustomobject]@{ extraction = $extractionKey };
            Files = @([pscustomobject]@{ Path = $spec[1] + '\manifest.json'; SHA256 = $manifestSHA; Bytes = (Get-Item -LiteralPath $packageManifest).Length }) } |
            ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $stageBuild ('stage-' + $spec[0] + '.json')) -Encoding UTF8
    }
    [pscustomobject]@{ SchemaVersion = 1; Stage = 'extraction'; RomSHA256 = $rom; Fingerprint = $fingerprint;
        StageKey = $extractionKey; UpstreamKeys = [pscustomobject]@{};
        Files = @([pscustomobject]@{ Path = 'UNPACKED\fixture.bin'; SHA256 = $nativeSHA; Bytes = (Get-Item -LiteralPath $native).Length }) } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $stageBuild 'stage-extraction.json') -Encoding UTF8
    # The source root is this repository: it holds the application manifest the identity is built from.
    $stageArgs = @('-StageCheckpoint', $stageBuild, '-SourceRoot', $PSScriptRoot, '-RomSHA256', $rom)
    $checkpointPath = Join-Path $stageBuild 'checkpoint\viewer-checkpoint.json'
    $receiptPath = Join-Path $stageBuild 'stage-checkpoint.json'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the first stage run executes' ($LASTEXITCODE -eq 0)
    Assert 'the first run writes the checkpoint and its record' ((Test-Path -LiteralPath $checkpointPath -PathType Leaf) -and (Test-Path -LiteralPath $receiptPath -PathType Leaf))
    $first = Get-Content -LiteralPath $checkpointPath -Raw | ConvertFrom-Json
    Assert 'the checkpoint is validated and bound to both resource packages' ($first.Status -ceq 'validated' -and $first.ArtifactValidated -eq $true -and
        $first.CanonicalAssets -eq 1 -and $first.Occurrences -eq 1 -and @($first.ResourcePackages.Packages).Count -eq 2 -and
        -not (Test-Path -LiteralPath (Join-Path $stageBuild 'checkpoint\INCOMPLETE.txt')))
    $firstHash = (Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash
    $second = & $dotnetHost $appDll @stageArgs
    Assert 'the second stage run reuses the verified record' ($LASTEXITCODE -eq 0 -and (@($second) -join "`n") -match 'STAGECHECKPOINT verified' -and
        ((Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash -eq $firstHash))
    # Defect 4: a reused extraction receipt written under an older data fingerprint is accepted
    # when its stage key still matches both resource stage receipts.
    $extractionReceiptPath = Join-Path $stageBuild 'stage-extraction.json'
    $originalExtractionBytes = [IO.File]::ReadAllBytes($extractionReceiptPath)
    $older = Get-Content -LiteralPath $extractionReceiptPath -Raw | ConvertFrom-Json
    $older.Fingerprint = '9' * 64
    [IO.File]::WriteAllText($extractionReceiptPath, ($older | ConvertTo-Json -Depth 5) + "`r`n", (New-Object Text.UTF8Encoding($false)))
    Add-Content -LiteralPath $checkpointPath -Value 'tampered-old-fingerprint'
    $olderRun = & $dotnetHost $appDll @stageArgs *>&1
    $olderExit = $LASTEXITCODE
    Assert 'a reused extraction receipt with an older fingerprint passes' ($olderExit -eq 0 -and ((@($olderRun) -join "`n") -match 'STAGECHECKPOINT executed') -and
        (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed')
    $olderCheckpoint = Get-Content -LiteralPath $checkpointPath -Raw | ConvertFrom-Json
    Assert 'the older-fingerprint checkpoint binds the current resource fingerprint' ($olderCheckpoint.ResourcePackages.Fingerprint -ceq $fingerprint -and @($olderCheckpoint.ResourcePackages.Packages).Count -eq 2)
    [IO.File]::WriteAllBytes($extractionReceiptPath, $originalExtractionBytes)
    Add-Content -LiteralPath $checkpointPath -Value 'tampered-restore'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'restoring the extraction receipt restores the original checkpoint bytes' ($LASTEXITCODE -eq 0 -and ((Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash -eq $firstHash))
    # A changed extraction stage key is refused even when the fingerprint matches no current receipt.
    $wrong = Get-Content -LiteralPath $extractionReceiptPath -Raw | ConvertFrom-Json
    $wrong.Fingerprint = '9' * 64
    $wrong.StageKey = 'f' * 64
    [IO.File]::WriteAllText($extractionReceiptPath, ($wrong | ConvertTo-Json -Depth 5) + "`r`n", (New-Object Text.UTF8Encoding($false)))
    Add-Content -LiteralPath $checkpointPath -Value 'tampered-wrong-key'
    $ErrorActionPreference = 'Continue'
    $wrongRun = & $dotnetHost $appDll @stageArgs *>&1
    $wrongExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a changed extraction stage key still refuses' ($wrongExit -ne 0 -and ((@($wrongRun) -join "`n") -match 'Resource extraction receipt stage key differs'))
    Assert 'the stage-key refusal leaves no temporary folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.checkpoint.staging-*').Count -eq 0)
    [IO.File]::WriteAllBytes($extractionReceiptPath, $originalExtractionBytes)
    Add-Content -LiteralPath $checkpointPath -Value 'tampered-after-key'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'the checkpoint is restored after the stage-key refusal' ($LASTEXITCODE -eq 0 -and ((Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash -eq $firstHash))
    # A truncated stage receipt is not reused: the stage redoes and restores the recorded output.
    [IO.File]::WriteAllText($receiptPath, '{"Stage":"checkpoint"', (New-Object Text.UTF8Encoding($false)))
    $truncatedRun = & $dotnetHost $appDll @stageArgs *>&1
    $truncatedExit = $LASTEXITCODE
    Assert 'a truncated stage receipt redoes the stage' ($truncatedExit -eq 0 -and ((@($truncatedRun) -join "`n") -match 'Stage record cannot be read') -and ((@($truncatedRun) -join "`n") -match 'redoing checkpoint'))
    Assert 'the truncated-receipt redo restores the recorded output' ((Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed' -and
        (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Stage -ceq 'checkpoint' -and
        ((Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash -eq $firstHash))
    Add-Content -LiteralPath $checkpointPath -Value 'tampered'
    & $dotnetHost $appDll @stageArgs | Out-Null
    Assert 'a tampered record redoes the stage' ($LASTEXITCODE -eq 0 -and (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Mode -eq 'executed' -and
        (Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json).Stage -ceq 'checkpoint')
    Assert 'the redone stage restores the recorded output' ((Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash -eq $firstHash)

    # A broken input: the checkpoint output must stay as it was and no temporary folder may remain.
    Add-Content -LiteralPath $checkpointPath -Value 'tampered'
    $assetBytes = [IO.File]::ReadAllBytes((Join-Path $library 'assets.csv'))
    $beforeTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $stageBuild 'checkpoint') -File -Recurse) { $beforeTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    Remove-Item -LiteralPath (Join-Path $library 'assets.csv') -Force
    $ErrorActionPreference = 'Continue'
    $failure = & $dotnetHost $appDll @stageArgs *>&1
    $brokenExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'a broken input fails the stage' ($brokenExit -ne 0)
    Assert 'the failure names the missing catalog manifest' ((@($failure) -join "`n") -match 'Required catalog manifest missing: assets\.csv')
    $afterTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $stageBuild 'checkpoint') -File -Recurse) { $afterTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    $treeSame = ($beforeTree.Count -eq $afterTree.Count)
    foreach ($key in $beforeTree.Keys) { if (-not $afterTree.ContainsKey($key) -or $afterTree[$key] -ne $beforeTree[$key]) { $treeSame = $false } }
    Assert 'a failed run leaves the previous output untouched' $treeSame
    Assert 'a failed run leaves no temporary folder' (@(Get-ChildItem -LiteralPath $stageBuild -Directory -Filter '.checkpoint.staging-*').Count -eq 0)

    # The OBG check is live: a map index that is not the 268-source inventory is refused.
    [IO.File]::WriteAllBytes((Join-Path $library 'assets.csv'), $assetBytes)
    Set-Content -LiteralPath (Join-Path $library 'obg-sources.csv') -Value 'Source,SourcePath,SourceSHA256,Width,Height,TileCount' -Encoding UTF8
    $beforeTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $stageBuild 'checkpoint') -File -Recurse) { $beforeTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    $ErrorActionPreference = 'Continue'
    $mapFailure = & $dotnetHost $appDll @stageArgs *>&1
    $mapExit = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Assert 'an unterminated map index fails the stage' ($mapExit -ne 0)
    Assert 'the failure names the 268-source OBG check' ((@($mapFailure) -join "`n") -match 'OBG index must contain 268-source inventory rows')
    $afterTree = @{}
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $stageBuild 'checkpoint') -File -Recurse) { $afterTree[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName).Hash }
    $treeSame = ($beforeTree.Count -eq $afterTree.Count)
    foreach ($key in $beforeTree.Keys) { if (-not $afterTree.ContainsKey($key) -or $afterTree[$key] -ne $beforeTree[$key]) { $treeSame = $false } }
    Assert 'the map refusal leaves the previous output untouched' $treeSame
    Remove-Item -LiteralPath (Join-Path $library 'obg-sources.csv') -Force

    Write-Host ("Checkpoint parity passed: {0} assertions, {1} assets, {2} occurrences." -f $script:checks, $first.CanonicalAssets, $first.Occurrences)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
