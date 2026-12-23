[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
$repo = Split-Path -Parent $PSScriptRoot
$previousLocation = Get-Location
Set-Location $repo
Add-Type -AssemblyName System.Drawing
if (-not ('DqixGraphics' -as [type])) {
    Add-Type -Path @(
        (Join-Path $repo 'src\DqixDesktop\Preparation\DqixPreparationCache.cs'),
        (Join-Path $repo 'src\DqixDesktop\Preparation\PreparationPaths.cs'),
        (Join-Path $repo 'src\DqixDesktop\Preparation\StageResources.cs'),
        (Join-Path $repo 'src\DqixDesktop\Preparation\TwoDStage.cs'),
        (Join-Path $repo 'src\DqixDesktop\Graphics\DqixGraphics.cs'),
        (Join-Path $repo 'src\DqixDesktop\Containers\DqixNarc.cs')
    ) -ReferencedAssemblies System.Drawing -ErrorAction Stop
}
$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
}
function W16([byte[]]$bytes, [int]$offset, [int]$value) {
    $bytes[$offset] = $value -band 255; $bytes[$offset + 1] = ($value -shr 8) -band 255
}
function W32([byte[]]$bytes, [int]$offset, [long]$value) {
    for ($i = 0; $i -lt 4; $i++) { $bytes[$offset + $i] = ($value -shr ($i * 8)) -band 255 }
}
function Magic([byte[]]$bytes, [string]$name) {
    [Text.Encoding]::ASCII.GetBytes($name).CopyTo($bytes, 0)
}
function Make-Sprite([int]$count = 1, [byte]$seed = 0x21) {
    $bytes = New-Object byte[] (4 + $count * 48 + 4 + 6)
    W16 $bytes 0 $count; W16 $bytes 2 3
    for ($f = 0; $f -lt $count; $f++) {
        $o = 4 + $f * 48
        W16 $bytes $o 8; W16 $bytes ($o + 2) 8; W16 $bytes ($o + 4) 1
        $bytes[$o + 16] = $seed
        $bytes[$o + 17] = 0xf0
    }
    $o = 4 + $count * 48
    W32 $bytes $o 3
    W16 $bytes ($o + 4) 0x7fff
    W16 $bytes ($o + 6) 0x801f
    W16 $bytes ($o + 8) 0x03e0
    return ,$bytes
}
function Make-Tiles([int]$bits = 4) {
    $bytes = New-Object byte[] (16 + $bits * 8)
    Magic $bytes 'CHAR'; W16 $bytes 4 1; W16 $bytes 6 1; W16 $bytes 8 1
    W16 $bytes 10 $(if ($bits -eq 4) { 0x7c00 } else { 0x7c01 })
    W32 $bytes 12 ($bits * 8)
    if ($bits -eq 4) { $bytes[16] = 0x21; $bytes[47] = 0x30 }
    else { $bytes[16] = 1; $bytes[17] = 2; $bytes[79] = 3 }
    return ,$bytes
}
function Make-Palette {
    $bytes = New-Object byte[] 524
    Magic $bytes 'PALT'; W32 $bytes 8 512
    W16 $bytes 12 0x7fff
    W16 $bytes 14 0x001f; W16 $bytes 16 0x03e0; W16 $bytes 18 0x7c00
    W16 $bytes 44 0x7fff; W16 $bytes 46 0x7c00
    return ,$bytes
}
function Make-Screen([int]$entry = 0) {
    $bytes = New-Object byte[] 18
    Magic $bytes 'SCRN'; W16 $bytes 4 1; W16 $bytes 6 1; W32 $bytes 12 2; W16 $bytes 16 $entry
    return ,$bytes
}
function Make-Pac([string]$name, [byte[]]$data) {
    $step = (80 + $data.Length + 15) -band -16
    $bytes = New-Object byte[] ($step + 80)
    [Text.Encoding]::ASCII.GetBytes($name).CopyTo($bytes, 0)
    W32 $bytes 64 80; W32 $bytes 68 $data.Length; W32 $bytes 72 $step
    $data.CopyTo($bytes, 80)
    return ,$bytes
}
function Write-Build([string]$Root, [object[]]$Rows, [hashtable]$Files) {
    [void][IO.Directory]::CreateDirectory((Join-Path $Root 'TEXTURE_EXPORT'))
    foreach ($name in $Files.Keys) {
        $path = Join-Path $Root $name
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::WriteAllBytes($path, [byte[]]$Files[$name])
    }
    $manifest = Join-Path $Root 'TEXTURE_EXPORT\files.csv'
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('"Path","Source","Id","Status","Signature"')
    foreach ($row in $Rows) {
        $values = @($row.Path, $row.Source, $row.Id, $row.Status, $row.Signature) | ForEach-Object { '"' + ([string]$_).Replace('"', '""') + '"' }
        $lines.Add(($values -join ','))
    }
    [IO.File]::WriteAllText($manifest, (($lines.ToArray() -join "`r`n") + "`r`n"), (New-Object Text.UTF8Encoding($true)))
}
function Run-Stage([string]$Root, [string]$RomLabel = '') {
    $out = Join-Path $Root 'TEXTURE_2D'
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
    $log = New-Object 'System.Collections.Generic.List[string]'
    $logger = [Action[string]]{ param($message) $log.Add($message) }
    $summary = [Dqix.Preparation.TwoDStage]::RunManifest((Join-Path $Root 'TEXTURE_EXPORT\files.csv'), $out, $out, 16, 512, $logger, [Threading.CancellationToken]::None)
    $line = @($log | Where-Object { $_ -like '2d resource store:*' } | Select-Object -Last 1)
    $processed = -1; $reused = -1
    if ($line.Count -eq 1 -and $line[0] -match '2d resource store: (\d+) processed, (\d+) reused') {
        $processed = [int]$Matches[1]; $reused = [int]$Matches[2]
    }
    return [pscustomobject]@{ Summary = $summary; Log = @($log); Processed = $processed; Reused = $reused; Out = $out }
}
function Tree([string]$Folder, [string]$Root) {
    $map = @{}
    if (-not (Test-Path -LiteralPath $Folder)) { return $map }
    foreach ($file in Get-ChildItem -LiteralPath $Folder -File -Recurse) {
        $rel = $file.FullName.Substring($Folder.Length).TrimStart('\')
        $ext = $file.Extension.ToLowerInvariant()
        if ($ext -in @('.csv', '.json', '.txt')) {
            $text = [IO.File]::ReadAllText($file.FullName)
            $norm = $Root.Replace('\', '/')
            $text = $text.Replace($Root, 'ROOT').Replace($Root.ToLowerInvariant(), 'ROOT').Replace($Root.ToUpperInvariant(), 'ROOT')
            $normPattern = $norm.Replace('/', '\')
            $text = $text.Replace($normPattern, 'ROOT')
            $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '')
        }
        else {
            $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
        $map[$rel] = $hash
    }
    return $map
}
function Same-Tree($Left, $Right) {
    if ($Left.Count -ne $Right.Count) { return $false }
    foreach ($key in $Left.Keys) {
        if (-not $Right.ContainsKey($key) -or $Left[$key] -ne $Right[$key]) { return $false }
    }
    return $true
}

$run = Join-Path $env:TEMP ('dqix-wiring-2d-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try {
    $baseFiles = @{
        'UNPACKED\data\dirA\sprite.spr' = (Make-Sprite 1 0x21)
        'UNPACKED\data\dirB\art.tiles' = (Make-Tiles 4)
        'UNPACKED\data\dirB\art.pal' = (Make-Palette)
        'UNPACKED\data\dirB\art.scr' = (Make-Screen 0)
    }
    $baseRows = @(
        [pscustomobject]@{ Path = 'UNPACKED\data\dirA\sprite.spr'; Source = 'dirA\sprite.spr'; Id = 'a1'; Status = 'unresolved'; Signature = '' },
        [pscustomobject]@{ Path = 'UNPACKED\data\dirB\art.tiles'; Source = 'dirB\art.tiles'; Id = 'a2'; Status = 'unresolved'; Signature = '' },
        [pscustomobject]@{ Path = 'UNPACKED\data\dirB\art.pal'; Source = 'dirB\art.pal'; Id = 'a3'; Status = 'unresolved'; Signature = '' },
        [pscustomobject]@{ Path = 'UNPACKED\data\dirB\art.scr'; Source = 'dirB\art.scr'; Id = 'a4'; Status = 'unresolved'; Signature = '' }
    )
    $buildA = Join-Path $run 'buildA'
    Write-Build $buildA $baseRows $baseFiles

    # 1. Fresh run: store absent -> every resource processed as today.
    $r1 = Run-Stage $buildA
    Assert ($r1.Processed -ge 2 -and $r1.Reused -eq 0) "Fresh run did not process all resources: $($r1.Processed)/$($r1.Reused)"
    Assert ($r1.Summary.PngCount -gt 0 -and $r1.Summary.Failed -eq 0) "Fresh run output counts differ: PNG=$($r1.Summary.PngCount) failed=$($r1.Summary.Failed)"
    $tree1 = Tree $r1.Out $buildA
    Assert ($tree1.ContainsKey('files.csv') -and $tree1.ContainsKey('images.csv') -and $tree1.ContainsKey('summary.json')) 'Fresh run did not write all reports.'
    Assert ($r1.Summary.TileSheets -ge 1 -and $r1.Summary.ScreenLayers -eq 1 -and $r1.Summary.StaticFrames -eq 1) 'Fresh run did not render sprite, tile and screen layers.'

    # 2. No change: zero resources processed, tree byte-identical.
    $r2 = Run-Stage $buildA
    Assert ($r2.Processed -eq 0 -and $r2.Reused -ge 2) "No-change run processed resources: $($r2.Processed)/$($r2.Reused)"
    $tree2 = Tree $r2.Out $buildA
    Assert (Same-Tree $tree1 $tree2) 'No-change run changed the stage output tree.'

    # 3. One resource changed: only its group is processed, output equals a clean full rebuild.
    $changedFiles = @{}
    foreach ($key in $baseFiles.Keys) { $changedFiles[$key] = $baseFiles[$key] }
    $changedFiles['UNPACKED\data\dirA\sprite.spr'] = (Make-Sprite 1 0x12)
    Write-Build $buildA $baseRows $changedFiles
    $r3 = Run-Stage $buildA
    Assert ($r3.Processed -eq 1 -and $r3.Reused -eq 1) "One-group change processed wrong resources: $($r3.Processed)/$($r3.Reused)"
    $tree3 = Tree $r3.Out $buildA
    $cleanB = Join-Path $run 'cleanB'
    Write-Build $cleanB $baseRows $changedFiles
    $cleanRunB = Run-Stage $cleanB
    $treeCleanB = Tree $cleanRunB.Out $cleanB
    Assert (Same-Tree $tree3 $treeCleanB) 'Incremental output after one change differs from a clean full rebuild.'

    # 4. New row added in a new directory: only the new group is processed.
    $newFiles = @{}
    foreach ($key in $changedFiles.Keys) { $newFiles[$key] = $changedFiles[$key] }
    $newFiles['UNPACKED\data\dirC\new.spr'] = (Make-Sprite 1 0x33)
    $newRows = @($baseRows) + @([pscustomobject]@{ Path = 'UNPACKED\data\dirC\new.spr'; Source = 'dirC\new.spr'; Id = 'a5'; Status = 'unresolved'; Signature = '' })
    Write-Build $buildA $newRows $newFiles
    $r4 = Run-Stage $buildA
    Assert ($r4.Processed -eq 1 -and $r4.Reused -eq 2) "New directory processed wrong resources: $($r4.Processed)/$($r4.Reused)"
    $tree4 = Tree $r4.Out $buildA
    $cleanC = Join-Path $run 'cleanC'
    Write-Build $cleanC $newRows $newFiles
    $cleanRunC = Run-Stage $cleanC
    Assert (Same-Tree $tree4 (Tree $cleanRunC.Out $cleanC)) 'Incremental output after a new row differs from a clean full rebuild.'

    # 4b. Resource dependency: a palette change reprocesses only its directory group.
    $depFiles = @{}
    foreach ($key in $newFiles.Keys) { $depFiles[$key] = $newFiles[$key] }
    $depPalette = [byte[]]([byte[]]$depFiles['UNPACKED\data\dirB\art.pal']).Clone()
    W16 $depPalette 14 0x7fe0
    $depFiles['UNPACKED\data\dirB\art.pal'] = $depPalette
    Write-Build $buildA $newRows $depFiles
    $r4b = Run-Stage $buildA
    Assert ($r4b.Processed -eq 1 -and $r4b.Reused -eq 2) "Dependency change processed wrong resources: $($r4b.Processed)/$($r4b.Reused)"
    $tree4b = Tree $r4b.Out $buildA
    Assert (-not (Same-Tree $tree4 $tree4b)) 'Palette change did not change the dependent group output.'
    $cleanD = Join-Path $run 'cleanD'
    Write-Build $cleanD $newRows $depFiles
    $cleanRunD = Run-Stage $cleanD
    Assert (Same-Tree $tree4b (Tree $cleanRunD.Out $cleanD)) 'Dependency-change incremental output differs from a clean full rebuild.'

    # 5. Viewer/GUI-only hash change: zero resources processed.
    $viewerChanged = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    $viewerChanged['DqixTextureViewer.cs'] = ('d' * 64)
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes($viewerChanged, $repo)
    try { $r5 = Run-Stage $buildA } finally { [Dqix.Preparation.DqixStageResourceSession]::ClearDependencyHashes() }
    Assert ($r5.Processed -eq 0 -and $r5.Reused -eq 3) "Viewer-only change processed resources: $($r5.Processed)/$($r5.Reused)"
    Assert (Same-Tree $tree4b (Tree $r5.Out $buildA)) 'Viewer-only change changed the stage output.'

    # 6. Decoder version change: every resource processed, output unchanged, manifest version replaced.
    $manifestPath = Join-Path $buildA '.prepared-resources\2d\resource-manifest.json'
    $beforeDecode = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $beforeVersions = @($beforeDecode.Records | ForEach-Object { $_.DecoderVersion } | Sort-Object -Unique)
    $decoderChanged = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    $decoderChanged['DqixGraphics.cs'] = ('f' * 64)
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes($decoderChanged, $repo)
    try { $r6 = Run-Stage $buildA } finally { [Dqix.Preparation.DqixStageResourceSession]::ClearDependencyHashes() }
    Assert ($r6.Processed -eq 3 -and $r6.Reused -eq 0) "Decoder change processed wrong resources: $($r6.Processed)/$($r6.Reused)"
    Assert (Same-Tree $tree4b (Tree $r6.Out $buildA)) 'Decoder change changed the stage output.'
    $afterDecode = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $afterVersions = @($afterDecode.Records | ForEach-Object { $_.DecoderVersion } | Sort-Object -Unique)
    Assert ($beforeVersions.Count -eq 1 -and $afterVersions.Count -eq 1 -and $afterVersions[0] -cne $beforeVersions[0]) 'Decoder change did not replace every cached decoder version.'

    # 7. Processor version change: every resource processed.
    $processorChanged = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    $processorChanged['src/DqixDesktop/Preparation/TwoDStage.cs'] = ('e' * 64)
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes($processorChanged, $repo)
    try { $r7 = Run-Stage $buildA } finally { [Dqix.Preparation.DqixStageResourceSession]::ClearDependencyHashes() }
    Assert ($r7.Processed -eq 3 -and $r7.Reused -eq 0) "Processor change processed wrong resources: $($r7.Processed)/$($r7.Reused)"

    # 8. Damaged store manifest: full rebuild fallback, output identical.
    $storeRoot = Join-Path $buildA '.prepared-resources\2d'
    [IO.File]::WriteAllText((Join-Path $storeRoot 'resource-manifest.json'), '{bad manifest', (New-Object Text.UTF8Encoding($false)))
    $r8 = Run-Stage $buildA
    Assert ($r8.Processed -eq 3 -and $r8.Reused -eq 0) "Damaged store did not fall back to processing every resource: $($r8.Processed)/$($r8.Reused)"
    Assert (Same-Tree $tree4b (Tree $r8.Out $buildA)) 'Damaged-store fallback changed the stage output.'
    Assert (Test-Path -LiteralPath (Join-Path $storeRoot 'resource-manifest.json') -PathType Leaf) 'Damaged-store run did not repair the manifest.'

    # 9. 2d output paths are deterministic: no random staging folder name and no absolute
    # workspace path, including for PAC members that are processed in a temporary folder.
    $pacFiles = @{
        'UNPACKED\data\dirP\bundle.pac' = (Make-Pac 'inner.spr' (Make-Sprite 1 0x44))
        'UNPACKED\data\dirQ\sprite.spr' = (Make-Sprite 1 0x55)
    }
    $pacRows = @(
        [pscustomobject]@{ Path = 'UNPACKED\data\dirP\bundle.pac'; Source = 'dirP\bundle.pac'; Id = 'p1'; Status = 'unresolved'; Signature = '' },
        [pscustomobject]@{ Path = 'UNPACKED\data\dirQ\sprite.spr'; Source = 'dirQ\sprite.spr'; Id = 'p2'; Status = 'unresolved'; Signature = '' }
    )
    $stagingBuild = Join-Path $run 'stage-build'
    Write-Build $stagingBuild $pacRows $pacFiles
    $stagingDir = Join-Path $stagingBuild '.2d.staging-deadbeefdeadbeefdeadbeefdeadbeef'
    $declaredDir = Join-Path $stagingBuild 'TEXTURE_2D'
    $stagingLog = New-Object 'System.Collections.Generic.List[string]'
    $stagingSummary = [Dqix.Preparation.TwoDStage]::RunManifest((Join-Path $stagingBuild 'TEXTURE_EXPORT\files.csv'), $stagingDir, $declaredDir,
        16, 512, [Action[string]]{ param($message) $stagingLog.Add($message) }, [Threading.CancellationToken]::None)
    Assert ($stagingSummary.PngCount -ge 2 -and $stagingSummary.Failed -eq 0) ("Staged PAC fixture produced wrong counts: PNG=$($stagingSummary.PngCount) failed=$($stagingSummary.Failed): " + (Get-Content -LiteralPath (Join-Path $stagingDir 'failed.csv') -Raw))
    $reportNames = @('files.csv', 'images.csv', 'failed.csv', 'unresolved.csv', 'summary.json')
    foreach ($name in $reportNames) {
        $path = Join-Path $stagingDir $name
        Assert (Test-Path -LiteralPath $path -PathType Leaf) "Staged run did not write $name."
        $text = [IO.File]::ReadAllText($path)
        Assert ($text.IndexOf('.2d.staging-', [StringComparison]::OrdinalIgnoreCase) -lt 0) "$name contains the random staging folder name."
        Assert ($text.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -lt 0) "$name contains the absolute workspace path."
    }
    $stagedFiles = @(Import-Csv -LiteralPath (Join-Path $stagingDir 'files.csv'))
    $pacChildren = @($stagedFiles | Where-Object { $_.Member -eq 'inner.spr' })
    Assert ($pacChildren.Count -ge 1 -and @($pacChildren | Where-Object { $_.Path -like 'TEXTURE_2D\pac\*' }).Count -eq $pacChildren.Count) 'PAC member rows do not name the final output folder.'
    $rootRow = @($stagedFiles | Where-Object { $_.OriginalId -eq 'p1' })[0]
    Assert ($rootRow.Group -ceq 'dir:unpacked\data\dirp') "Root row group is not workspace-relative: $($rootRow.Group)"
    $stagedSummary = Get-Content -LiteralPath (Join-Path $stagingDir 'summary.json') -Raw | ConvertFrom-Json
    Assert ($stagedSummary.OutputDirectory -ceq 'TEXTURE_2D') "Summary output directory is not workspace-relative: $($stagedSummary.OutputDirectory)"

    # 10. Two build folders at different paths give equal 2d reports for the same input.
    $portX = Join-Path $run 'port-x'
    $portY = Join-Path $run 'port-y'
    Write-Build $portX $pacRows $pacFiles
    Write-Build $portY $pacRows $pacFiles
    $runX = Run-Stage $portX
    $runY = Run-Stage $portY
    foreach ($name in $reportNames) {
        $hashX = (Get-FileHash -LiteralPath (Join-Path $runX.Out $name) -Algorithm SHA256).Hash
        $hashY = (Get-FileHash -LiteralPath (Join-Path $runY.Out $name) -Algorithm SHA256).Hash
        Assert ($hashX -eq $hashY) "2d $name differs between two build folders at different paths."
    }

    Write-Output "PASS: $checks 2d stage resource wiring checks."
}
finally {
    Set-Location $previousLocation
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
