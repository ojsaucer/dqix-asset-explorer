[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
Add-Type -AssemblyName System.Drawing
$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
}

$run = Join-Path $env:TEMP ('dqix-stage-candidates-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try {
    # Test shims: Windows PowerShell has no System.Text.Json, and the stage only needs these
    # members outside the candidate logic under test.
    $shim = Join-Path $run 'CandidateStageShim.cs'
    @'
using System;
using System.Collections.Generic;
using System.IO;

namespace Dqix.Data
{
    public sealed class DqixJsonSerializer
    {
        public object DeserializeObject(string json)
        {
            return new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        }
    }
}

namespace Dqix.Working
{
    public static class DqixBundledSources
    {
        public static string ContractFile(string root, string name) { string moved = Path.Combine(root, "data", name); return File.Exists(moved) ? moved : Path.Combine(root, name); }
    }
    public static class DqixRuntimeLayout
    {
        public static string Workspace = null;
        public static string ApiculaSHA256 = "";
        public static string ConverterPath = null;
        public static string FindConverter(string a, string b) { return ConverterPath; }
    }
}
'@ | Set-Content -LiteralPath $shim -Encoding UTF8
    $sources = @(
        'DqixPreparationCache.cs',
        'src\DqixDesktop\Preparation\PreparationPaths.cs',
        'src\DqixDesktop\Preparation\StageResources.cs',
        'DqixGraphics.cs',
        'DqixNarc.cs',
        'DqixGpcVerifier.cs',
        'DqixLzDecompressor.cs',
        'DqixAssetContainers.cs',
        'DqixGp2Extractor.cs',
        'DqixExportRules.cs',
        'DqixTextureEvidence.cs',
        'DqixPreparationFiles.cs',
        'src\DqixDesktop\Preparation\CandidateStage.cs',
        'src\DqixDesktop\Preparation\CandidateNitro.cs',
        'src\DqixDesktop\Preparation\DqixNativeNitroPatternReader.cs'
    ) | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) }) }
    Add-Type -Path (@($shim) + $sources) -ReferencedAssemblies @('System.Drawing', 'System.Core', 'System.Web.Extensions') -ErrorAction Stop

    function W16([byte[]]$bytes, [int]$offset, [int]$value) {
        $bytes[$offset] = $value -band 255; $bytes[$offset + 1] = ($value -shr 8) -band 255
    }
    function W32([byte[]]$bytes, [int]$offset, [long]$value) {
        for ($i = 0; $i -lt 4; $i++) { $bytes[$offset + $i] = ($value -shr ($i * 8)) -band 255 }
    }
    function Magic([byte[]]$bytes, [string]$name) {
        [Text.Encoding]::ASCII.GetBytes($name).CopyTo($bytes, 0)
    }
    function Make-Sprite([int]$paletteColor = 0x801f) {
        $count = 1
        $bytes = New-Object byte[] (4 + $count * 48 + 4 + 6)
        W16 $bytes 0 $count; W16 $bytes 2 3
        for ($f = 0; $f -lt $count; $f++) {
            $o = 4 + $f * 48
            W16 $bytes $o 8; W16 $bytes ($o + 2) 8; W16 $bytes ($o + 4) 1
            $bytes[$o + 16] = 0x21
            $bytes[$o + 17] = 0xf0
        }
        $o = 4 + $count * 48
        W32 $bytes $o 3
        W16 $bytes ($o + 4) 0x7fff
        W16 $bytes ($o + 6) $paletteColor
        W16 $bytes ($o + 8) 0x03e0
        return ,$bytes
    }
    function Make-Tiles {
        $bytes = New-Object byte[] (16 + 4 * 8)
        Magic $bytes 'CHAR'; W16 $bytes 4 1; W16 $bytes 6 1; W16 $bytes 8 1
        W16 $bytes 10 0x7c00
        W32 $bytes 12 32
        $bytes[16] = 0x21; $bytes[47] = 0x30
        return ,$bytes
    }
    function Make-Palette([int]$accent = 0x001f) {
        $bytes = New-Object byte[] 524
        Magic $bytes 'PALT'; W32 $bytes 8 512
        W16 $bytes 12 0x7fff
        W16 $bytes 14 $accent; W16 $bytes 16 0x03e0; W16 $bytes 18 0x7c00
        W16 $bytes 44 0x7fff; W16 $bytes 46 0x7c00
        return ,$bytes
    }
    function Make-Screen {
        $bytes = New-Object byte[] 18
        Magic $bytes 'SCRN'; W16 $bytes 4 1; W16 $bytes 6 1; W32 $bytes 12 2; W16 $bytes 16 0
        return ,$bytes
    }
    function Csv-Line([string[]]$Fields) {
        return (($Fields | ForEach-Object { '"' + ($_ -replace '"', '""') + '"' }) -join ',') + "`r`n"
    }
    function Write-Text([string]$Path, [string]$Text) {
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path)) | Out-Null
        [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($true)))
    }
    # Minimal BTX0: one 8x8 format-7 (direct colour) texture named texa and one palette entry.
    function Make-Btx0 {
        $tex = New-Object byte[] 288
        Magic $tex 'TEX0'; W32 $tex 4 288
        W16 $tex 14 60; W32 $tex 20 144; W16 $tex 48 1; W32 $tex 52 104; W32 $tex 56 272
        $tex[60] = 0; $tex[61] = 1; W16 $tex 76 8
        W32 $tex 80 (7 -shl 26); W32 $tex 84 (8 -bor (8 -shl 11))
        [Text.Encoding]::ASCII.GetBytes('texa').CopyTo($tex, 88)
        $tex[104] = 0; $tex[105] = 1; W16 $tex 120 4; W16 $tex 124 0
        [Text.Encoding]::ASCII.GetBytes('pala').CopyTo($tex, 128)
        for ($i = 0; $i -lt 64; $i++) { W16 $tex (144 + $i * 2) 0xfc00 }
        W16 $tex 272 0x7fff; W16 $tex 274 0x001f
        $file = New-Object byte[] 308
        Magic $file 'BTX0'; W16 $file 4 0xfeff; W16 $file 6 0x0100; W32 $file 8 308; W16 $file 12 16; W16 $file 14 1
        W32 $file 16 20
        [Array]::Copy($tex, 0, $file, 20, 288)
        return ,$file
    }
    function New-NitroFixture([string]$Build) {
        [void][IO.Directory]::CreateDirectory((Join-Path $Build 'UNPACKED\data\data\ani'))
        [IO.File]::WriteAllBytes((Join-Path $Build 'UNPACKED\data\data\ani\model.nsbtx'), (Make-Btx0))
        $exportDir = Join-Path $Build 'TEXTURE_EXPORT'
        Write-Text (Join-Path $exportDir 'files.csv') ((Csv-Line @('Id','Parent','Source','Path','Signature','Extension','Bytes','SHA256','Status','CanonicalId','Detail')) +
            (Csv-Line @('n0000001','','data\ani\model.nsbtx','UNPACKED\data\data\ani\model.nsbtx','BTX0','.nsbtx','308','','exported','','')))
        $two = Join-Path $Build 'TEXTURE_2D'
        Write-Text (Join-Path $two 'files.csv') (Csv-Line @('Id','OriginalId','Parent','Source','Path','UpstreamStatus','Member','Group','Depth','Signature','Family','Kind','Status','Detail'))
        Write-Text (Join-Path $two 'images.csv') (Csv-Line @('Id','OriginalId','Source','InputPath','Path','Kind','Frame','PaletteBank','Width','Height','PaletteId','PaletteSource','TilesId','TilesSource','Pairing'))
    }
    function New-Fixture([string]$Build, [byte[]]$SpriteBytes, [bool]$WithSecondSprite, [byte[]]$SecondSpriteBytes) {
        $data = Join-Path $Build 'UNPACKED\data\data\ani'
        [void][IO.Directory]::CreateDirectory($data)
        [IO.File]::WriteAllBytes((Join-Path $data 'hero.spr'), $SpriteBytes)
        [IO.File]::WriteAllBytes((Join-Path $data 'sheet.bin'), (Make-Tiles))
        [IO.File]::WriteAllBytes((Join-Path $data 'pal.bin'), (Make-Palette))
        [IO.File]::WriteAllBytes((Join-Path $data 'map.bin'), (Make-Screen))
        if ($WithSecondSprite) { [IO.File]::WriteAllBytes((Join-Path $data 'new.spr'), $SecondSpriteBytes) }
        $bank = Join-Path $Build 'TEXTURE_2D\png\d0000002\tiles_bank_00.png'
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($bank))
        $bitmap = [Drawing.Bitmap]::new(2, 2)
        try { $bitmap.SetPixel(0, 0, [Drawing.Color]::Red); $bitmap.SetPixel(1, 0, [Drawing.Color]::Blue); $bitmap.Save($bank, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }

        $exportDir = Join-Path $Build 'TEXTURE_EXPORT'
        [void][IO.Directory]::CreateDirectory($exportDir)
        Write-Text (Join-Path $exportDir 'files.csv') (Csv-Line @('Id','Parent','Source','Path','Signature','Extension','Bytes','SHA256','Status','CanonicalId','Detail'))

        $fileColumns = @('Id','OriginalId','Parent','Source','Path','UpstreamStatus','Member','Group','Depth','Signature','Family','Kind','Status','Detail')
        $sb = New-Object Text.StringBuilder
        [void]$sb.Append((Csv-Line $fileColumns))
        [void]$sb.Append((Csv-Line @('d0000001','a000001','','data\ani\hero.spr','UNPACKED\data\data\ani\hero.spr','unresolved','hero.spr','dir:unpacked\data\data\ani','0','','DQIX','SPR','decoded','')))
        [void]$sb.Append((Csv-Line @('d0000002','a000002','','data\ani\sheet.bin','UNPACKED\data\data\ani\sheet.bin','unresolved','sheet.bin','dir:unpacked\data\data\ani','0','','DQIX','CHAR','decoded','')))
        [void]$sb.Append((Csv-Line @('d0000003','a000003','','data\ani\pal.bin','UNPACKED\data\data\ani\pal.bin','unresolved','pal.bin','dir:unpacked\data\data\ani','0','','DQIX','PALT','decoded','')))
        [void]$sb.Append((Csv-Line @('d0000004','a000004','','data\ani\map.bin','UNPACKED\data\data\ani\map.bin','unresolved','map.bin','dir:unpacked\data\data\ani','0','','DQIX','SCRN','decoded','')))
        if ($WithSecondSprite) { [void]$sb.Append((Csv-Line @('d0000005','a000005','','data\ani\new.spr','UNPACKED\data\data\ani\new.spr','unresolved','new.spr','dir:unpacked\data\data\ani','0','','DQIX','SPR','decoded',''))) }
        Write-Text (Join-Path $Build 'TEXTURE_2D\files.csv') $sb.ToString()

        $imageColumns = @('Id','OriginalId','Source','InputPath','Path','Kind','Frame','PaletteBank','Width','Height','PaletteId','PaletteSource','TilesId','TilesSource','Pairing')
        $ib = New-Object Text.StringBuilder
        [void]$ib.Append((Csv-Line $imageColumns))
        $spriteRows = @(,@('d0000001','a000001','data\ani\hero.spr','UNPACKED\data\data\ani\hero.spr','TEXTURE_2D\png\d0000001\frame_0000.png','sprite-frame','0','','8','8','','','','',''))
        if ($WithSecondSprite) { $spriteRows += ,@('d0000005','a000005','data\ani\new.spr','UNPACKED\data\data\ani\new.spr','TEXTURE_2D\png\d0000005\frame_0000.png','sprite-frame','0','','8','8','','','','','') }
        foreach ($row in $spriteRows) { [void]$ib.Append((Csv-Line $row)) }
        [void]$ib.Append((Csv-Line @('d0000002','a000002','data\ani\sheet.bin','UNPACKED\data\data\ani\sheet.bin','TEXTURE_2D\png\d0000002\tiles_bank_00.png','raw-tiles','','0','','','d0000003','','','','exact-basename')))
        [void]$ib.Append((Csv-Line @('d0000004','a000004','data\ani\map.bin','UNPACKED\data\data\ani\map.bin','','screen-layer','','','','','d0000003','','d0000002','','per-entry')))
        Write-Text (Join-Path $Build 'TEXTURE_2D\images.csv') $ib.ToString()
    }
    function Get-Tree([string]$Folder) {
        $map = @{}
        if (!(Test-Path -LiteralPath $Folder)) { return $map }
        foreach ($file in Get-ChildItem -LiteralPath $Folder -File -Recurse | Sort-Object FullName) {
            $map[$file.FullName.Substring($Folder.Length)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
        return $map
    }
    function Same-Tree($Left, $Right) {
        if ($Left.Count -ne $Right.Count) { return $false }
        foreach ($key in $Left.Keys) { if (!$Right.ContainsKey($key) -or $Right[$key] -ne $Left[$key]) { return $false } }
        return $true
    }
    function Invoke-Stage([string]$Build, [string]$SourceRoot, [string]$Output, $Logs) {
        $action = [Action[string]]{ param($m) $Logs.Add([string]$m) }
        return [Dqix.Preparation.CandidateStage]::RunFull($Build, $SourceRoot, $Output, $action, [Threading.CancellationToken]::None, $null)
    }
    function Store-Counts($Logs) {
        $line = @($Logs | Where-Object { $_ -like 'Candidates resource store:*' } | Select-Object -Last 1)
        if ($line.Count -eq 0) { return @(-1, -1) }
        if ($line[0] -match 'Candidates resource store: (\d+) processed, (\d+) reused') { return @([int]$Matches[1], [int]$Matches[2]) }
        return @(-1, -1)
    }

    $stageRoot = Join-Path $run 'stage-source'
    [void][IO.Directory]::CreateDirectory($stageRoot)
    [void][IO.Directory]::CreateDirectory((Join-Path $stageRoot 'data'))
    [IO.File]::WriteAllText((Join-Path $stageRoot 'data\dqix-sprite-layout-evidence.json'), '{"SchemaVersion":1,"RuntimeResources":[],"Approvals":[]}')

    # Dependency hashes for the candidates stage entry in dqix-preparation-stages.json.
    $declared = @(
        'DqixGraphics.cs', 'DqixTextureEvidence.cs', 'dqix-sprite-layout-evidence.json',
        'src/DqixDesktop/Preparation/CandidateStage.cs', 'src/DqixDesktop/Preparation/CandidateNitro.cs',
        'src/DqixDesktop/Preparation/DqixNativeNitroPatternReader.cs',
        'DqixPreparationStages.ps1', 'Get-DqixTextureCandidates.ps1', 'DqixGraphicsAdmission.ps1',
        'apicula-latest-windows/apicula.exe'
    )
    function Hashes([string]$Suffix = '', [string]$Changed = '') {
        $map = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
        foreach ($name in $declared) {
            $value = if ($name -ceq $Changed) { [Dqix.Preparation.DqixStageResourceSession]::CanonicalHash('changed:' + $Suffix + ':' + $name) }
                else { [Dqix.Preparation.DqixStageResourceSession]::CanonicalHash('base:' + $name) }
            $map[$name] = $value
        }
        return $map
    }

    $hero = Make-Sprite 0x801f
    $hero2 = Make-Sprite 0x03e0
    $build = Join-Path $run 'build'
    [void][IO.Directory]::CreateDirectory($build)
    New-Fixture $build $hero $false $null
    $output = Join-Path $build 'TEXTURE_CANDIDATES'

    # 1. Fresh full rebuild: every resource processed, output tree recorded.
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes), $PSScriptRoot)
    $logs = New-Object 'System.Collections.Generic.List[string]'
    $summary = Invoke-Stage $build $stageRoot $output $logs
    Assert ($summary.CandidateOccurrences -ge 2) 'Fresh candidate stage did not produce candidate rows.'
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 2 -and $counts[1] -eq 0) "Fresh run processed the wrong count: $($counts -join '/')"
    $cleanTree = Get-Tree $output
    Assert ($cleanTree.Count -ge 3) 'Fresh candidate output is empty.'

    # 2. No change: zero resources processed and byte-identical output.
    Remove-Item -LiteralPath $output -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    $summary = Invoke-Stage $build $stageRoot $output $logs
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 0 -and $counts[1] -eq 2) "No-change run processed resources: $($counts -join '/')"
    Assert (Same-Tree $cleanTree (Get-Tree $output)) 'No-change output differs from the clean full run.'

    # 3. One sprite source changes: only its resource is processed, output equals clean full rebuild.
    [IO.File]::WriteAllBytes((Join-Path $build 'UNPACKED\data\data\ani\hero.spr'), $hero2)
    Remove-Item -LiteralPath $output -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    $summary = Invoke-Stage $build $stageRoot $output $logs
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 1 -and $counts[1] -eq 1) "One-sprite change processed the wrong set: $($counts -join '/')"
    $incrementalTree = Get-Tree $output
    $cleanBuild = Join-Path $run 'clean-one'
    [void][IO.Directory]::CreateDirectory($cleanBuild)
    New-Fixture $cleanBuild $hero2 $false $null
    $cleanOut = Join-Path $cleanBuild 'TEXTURE_CANDIDATES'
    $cleanLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $cleanBuild $stageRoot $cleanOut $cleanLogs)
    Assert (Same-Tree $incrementalTree (Get-Tree $cleanOut)) 'One-change incremental output differs from a clean full rebuild.'

    # 4. New source row added: only the new unit is processed, output equals clean full rebuild.
    $buildNewIncremental = Join-Path $run 'build-new-inc'
    [void][IO.Directory]::CreateDirectory($buildNewIncremental)
    New-Fixture $buildNewIncremental $hero2 $false $null
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes), $PSScriptRoot)
    $firstLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot (Join-Path $buildNewIncremental 'TEXTURE_CANDIDATES') $firstLogs)
    # Add the new sprite and its rows, carrying the store forward.
    $newData = Join-Path $buildNewIncremental 'UNPACKED\data\data\ani'
    [IO.File]::WriteAllBytes((Join-Path $newData 'new.spr'), $hero)
    $filesPath = Join-Path $buildNewIncremental 'TEXTURE_2D\files.csv'
    $filesText = [IO.File]::ReadAllText($filesPath, [Text.Encoding]::UTF8)
    $filesLines = @($filesText -split "`r`n" | Where-Object { $_ -ne '' })
    $filesText = ($filesLines -join "`r`n") + "`r`n" + (Csv-Line @('d0000005','a000005','','data\ani\new.spr','UNPACKED\data\data\ani\new.spr','unresolved','new.spr','dir:unpacked\data\data\ani','0','','DQIX','SPR','decoded',''))
    Write-Text $filesPath $filesText
    $imagesPath = Join-Path $buildNewIncremental 'TEXTURE_2D\images.csv'
    $imagesText = [IO.File]::ReadAllText($imagesPath, [Text.Encoding]::UTF8)
    $imageLines = @($imagesText -split "`r`n" | Where-Object { $_ -ne '' })
    $imagesText = ($imageLines[0..1] -join "`r`n") + "`r`n" + (Csv-Line @('d0000005','a000005','data\ani\new.spr','UNPACKED\data\data\ani\new.spr','TEXTURE_2D\png\d0000005\frame_0000.png','sprite-frame','0','','8','8','','','','','')) + (($imageLines[2..($imageLines.Count - 1)] -join "`r`n") + "`r`n")
    Write-Text $imagesPath $imagesText
    $outNew = Join-Path $buildNewIncremental 'TEXTURE_CANDIDATES'
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 1 -and $counts[1] -eq 2) "New source processed the wrong set: $($counts -join '/')"
    $newClean = Join-Path $run 'clean-new'
    [void][IO.Directory]::CreateDirectory($newClean)
    New-Fixture $newClean $hero2 $true $hero
    $noneOutput = Join-Path $newClean 'TEXTURE_CANDIDATES'
    $cleanLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $newClean $stageRoot $noneOutput $cleanLogs)
    Assert (Same-Tree (Get-Tree $outNew) (Get-Tree $noneOutput)) 'New-source incremental output differs from a clean full rebuild.'

    # 5. GUI-only edit changes no version: zero resources processed.
    [IO.File]::WriteAllText((Join-Path $stageRoot 'DqixTextureViewer.cs'), '// viewer-only edit')
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 0 -and $counts[1] -eq 3) "GUI-only edit processed resources: $($counts -join '/')"

    # 5b. Resource dependency: palette change reprocesses the tile group only, sprites reused.
    [IO.File]::WriteAllBytes((Join-Path $buildNewIncremental 'UNPACKED\data\data\ani\pal.bin'), (Make-Palette 0x7fe0))
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 1 -and $counts[1] -eq 2) "Tile dependency change processed wrong set: $($counts -join '/')"
    $depTree = Get-Tree $outNew
    $depClean = Join-Path $run 'clean-dep'
    [void][IO.Directory]::CreateDirectory($depClean)
    New-Fixture $depClean $hero2 $true $hero
    [IO.File]::WriteAllBytes((Join-Path $depClean 'UNPACKED\data\data\ani\pal.bin'), (Make-Palette 0x7fe0))
    $depCleanOut = Join-Path $depClean 'TEXTURE_CANDIDATES'
    $depCleanLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $depClean $stageRoot $depCleanOut $depCleanLogs)
    Assert (Same-Tree $depTree (Get-Tree $depCleanOut)) 'Tile dependency incremental output differs from a clean full rebuild.'

    # 6. Decoder hash change processes every resource; processor body hash change too.
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes 'decoder' 'DqixTextureEvidence.cs'), $PSScriptRoot)
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 3 -and $counts[1] -eq 0) "Decoder change processed the wrong set: $($counts -join '/')"
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes 'processor' 'src/DqixDesktop/Preparation/CandidateStage.cs'), $PSScriptRoot)
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 3 -and $counts[1] -eq 0) "Processor change processed the wrong set: $($counts -join '/')"

    # 7. Damaged manifest falls back to a full rebuild that equals a clean full run.
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes), $PSScriptRoot)
    [IO.File]::WriteAllText((Join-Path $buildNewIncremental '.prepared-resources\candidates\resource-manifest.json'), '{damaged')
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 3 -and $counts[1] -eq 0) "Damaged manifest did not schedule every resource: $($counts -join '/')"
    Assert (Same-Tree (Get-Tree $outNew) (Get-Tree $noneOutput)) 'Damaged-manifest output differs from a clean full rebuild.'

    # 8. Nitro converter (apicula.exe) hash change moves the candidates decoder version. Nitro
    # contexts are not in the resource store; the 2D candidate resources are stage-wide and all
    # reprocess because the tool is declared in the candidates stage Tools.
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes 'apicula' 'apicula-latest-windows/apicula.exe'), $PSScriptRoot)
    Remove-Item -LiteralPath $outNew -Recurse -Force
    $logs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $buildNewIncremental $stageRoot $outNew $logs)
    $counts = Store-Counts $logs
    Assert ($counts[0] -eq 3 -and $counts[1] -eq 0) "Nitro converter change processed wrong set: $($counts -join '/')"
    Assert (Same-Tree (Get-Tree $outNew) $depTree) 'Nitro converter change altered the 2D stage output.'

    # 9. Resource content: the rendered tile option PNG is an input to the tile resource even when
    # the source tiles and palette bytes are unchanged. Changing it must not reuse a stale preview.
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes), $PSScriptRoot)
    $pngBuild = Join-Path $run 'png-content'
    [void][IO.Directory]::CreateDirectory($pngBuild)
    New-Fixture $pngBuild $hero $false $null
    $singlePalette = New-Object byte[] 44
    Magic $singlePalette 'PALT'; W32 $singlePalette 8 32
    W16 $singlePalette 12 0x7fff
    W16 $singlePalette 14 0x001f; W16 $singlePalette 16 0x03e0; W16 $singlePalette 18 0x7c00
    [IO.File]::WriteAllBytes((Join-Path $pngBuild 'UNPACKED\data\data\ani\pal.bin'), $singlePalette)
    $pngOut = Join-Path $pngBuild 'TEXTURE_CANDIDATES'
    $pngLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $pngBuild $stageRoot $pngOut $pngLogs)
    $pngCounts = Store-Counts $pngLogs
    Assert ($pngCounts[0] -eq 2 -and $pngCounts[1] -eq 0) "Single-bank tile fixture processed wrong count: $($pngCounts -join '/')"
    $bankPath = Join-Path $pngBuild 'TEXTURE_2D\png\d0000002\tiles_bank_00.png'
    $newBank = [Drawing.Bitmap]::new(2, 2)
    try {
        $newBank.SetPixel(0, 0, [Drawing.Color]::Yellow); $newBank.SetPixel(1, 0, [Drawing.Color]::Green)
        $newBank.SetPixel(0, 1, [Drawing.Color]::Green); $newBank.SetPixel(1, 1, [Drawing.Color]::Yellow)
        $newBank.Save($bankPath, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $newBank.Dispose() }
    Remove-Item -LiteralPath $pngOut -Recurse -Force
    $pngLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $pngBuild $stageRoot $pngOut $pngLogs)
    $pngCounts = Store-Counts $pngLogs
    Assert ($pngCounts[0] -eq 1 -and $pngCounts[1] -eq 1) "Rendered tile PNG change processed wrong count: $($pngCounts -join '/')"
    $pngTree = Get-Tree $pngOut
    $pngClean = Join-Path $run 'png-content-clean'
    [void][IO.Directory]::CreateDirectory($pngClean)
    New-Fixture $pngClean $hero $false $null
    [IO.File]::WriteAllBytes((Join-Path $pngClean 'UNPACKED\data\data\ani\pal.bin'), $singlePalette)
    $cleanBank = Join-Path $pngClean 'TEXTURE_2D\png\d0000002\tiles_bank_00.png'
    Copy-Item -LiteralPath $bankPath -Destination $cleanBank -Force
    $pngCleanOut = Join-Path $pngClean 'TEXTURE_CANDIDATES'
    $pngCleanLogs = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $pngClean $stageRoot $pngCleanOut $pngCleanLogs)
    Assert (Same-Tree $pngTree (Get-Tree $pngCleanOut)) 'Rendered tile PNG incremental output differs from a clean full rebuild.'


    # 10. Nitro output paths are workspace-relative: Bindings and review text name the file
    # inside the build, never the absolute build folder, so two build folders agree.
    $oldNativeFallback = $env:DQIX_CANDIDATE_APICULA_FALLBACK
    $env:DQIX_CANDIDATE_APICULA_FALLBACK = '1'
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((Hashes), $PSScriptRoot)
    $fakeExe = Join-Path $run 'fake-apicula.exe'
    $fakeSource = @'
using System;
using System.Threading;
public static class FakeApicula
{
    public static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("DQIX_FAKE_APICULA") == "hang") { Thread.Sleep(600000); return 0; }
        if (args.Length < 2) return 3;
        Console.WriteLine("Model z041:");
        Console.WriteLine("  Found In: " + args[1]);
        Console.WriteLine("    Material 0:");
        Console.WriteLine("      Texture: texa (format 7)");
        Console.WriteLine("Model z042:");
        Console.WriteLine("  Found In: " + args[1]);
        Console.WriteLine("    Material 0:");
        Console.WriteLine("      Texture: missingtex (format 7)");
        return 0;
    }
}
'@
    Add-Type -TypeDefinition $fakeSource -OutputAssembly $fakeExe -OutputType ConsoleApplication -ErrorAction Stop
    [Dqix.Working.DqixRuntimeLayout]::ConverterPath = $fakeExe
    [Dqix.Working.DqixRuntimeLayout]::ApiculaSHA256 = (Get-FileHash -LiteralPath $fakeExe -Algorithm SHA256).Hash
    $nitroA = Join-Path $run 'nitro-a'
    [void][IO.Directory]::CreateDirectory($nitroA)
    New-NitroFixture $nitroA
    $nitroOutA = Join-Path $nitroA 'TEXTURE_CANDIDATES'
    $nitroLogs = New-Object 'System.Collections.Generic.List[string]'
    $nitroSummary = Invoke-Stage $nitroA $stageRoot $nitroOutA $nitroLogs
    Assert ($nitroSummary.NitroContexts -eq 1 -and $nitroSummary.CandidateOccurrences -ge 1) ("Nitro fixture produced wrong counts: contexts=$($nitroSummary.NitroContexts) rows=$($nitroSummary.CandidateOccurrences): " + [IO.File]::ReadAllText((Join-Path $nitroOutA 'review.csv')))
    $bindingsText = [IO.File]::ReadAllText((Join-Path $nitroOutA 'candidates.csv'))
    Assert ($bindingsText -match 'UNPACKED\\data\\data\\ani\\model\.nsbtx #material:0') 'Nitro candidate Bindings are not the workspace-relative source path.'
    Assert ($bindingsText.IndexOf($nitroA, [StringComparison]::OrdinalIgnoreCase) -lt 0) 'Nitro candidate Bindings carry the absolute workspace path.'
    $reviewText = [IO.File]::ReadAllText((Join-Path $nitroOutA 'review.csv'))
    Assert ($reviewText -match "missingtex' in UNPACKED\\data\\data\\ani\\model\.nsbtx\.") 'Nitro review text is not the workspace-relative source path.'
    Assert ($reviewText.IndexOf($nitroA, [StringComparison]::OrdinalIgnoreCase) -lt 0) 'Nitro review text carries the absolute workspace path.'
    $nitroB = Join-Path $run 'nitro-b'
    [void][IO.Directory]::CreateDirectory($nitroB)
    New-NitroFixture $nitroB
    $nitroOutB = Join-Path $nitroB 'TEXTURE_CANDIDATES'
    $nitroLogsB = New-Object 'System.Collections.Generic.List[string]'
    [void](Invoke-Stage $nitroB $stageRoot $nitroOutB $nitroLogsB)
    Assert ((Get-FileHash -LiteralPath (Join-Path $nitroOutA 'candidates.csv') -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath (Join-Path $nitroOutB 'candidates.csv') -Algorithm SHA256).Hash) 'Two build folders under different paths give different candidate rows.'
    Assert ((Get-FileHash -LiteralPath (Join-Path $nitroOutA 'review.csv') -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath (Join-Path $nitroOutB 'review.csv') -Algorithm SHA256).Hash) 'Two build folders under different paths give different review rows.'
    # 11. A slow Nitro context must stop the stage with a clear error. It must not be recorded
    # as a normal review row while its candidates are silently left out.
    $nitroType = [Dqix.Preparation.CandidateStage].Assembly.GetType('Dqix.Preparation.CandidateNitro', $false)
    $timeoutField = if ($null -ne $nitroType) { $nitroType.GetField('InfoTimeoutSeconds', [Reflection.BindingFlags]'NonPublic,Static') } else { $null }
    $attemptsField = if ($null -ne $nitroType) { $nitroType.GetField('InfoAttempts', [Reflection.BindingFlags]'NonPublic,Static') } else { $null }
    if ($null -ne $timeoutField) { $timeoutField.SetValue($null, [int]1) }
    if ($null -ne $attemptsField) { $attemptsField.SetValue($null, [int]2) }
    $env:DQIX_FAKE_APICULA = 'hang'
    $hangBuild = Join-Path $run 'nitro-hang'
    $hangOut = Join-Path $hangBuild 'TEXTURE_CANDIDATES'
    $hangThrew = $false
    $hangMessage = ''
    try {
        [void][IO.Directory]::CreateDirectory($hangBuild)
        New-NitroFixture $hangBuild
        $hangLogs = New-Object 'System.Collections.Generic.List[string]'
        try { [void](Invoke-Stage $hangBuild $stageRoot $hangOut $hangLogs) }
        catch { $hangThrew = $true; $hangMessage = $_.Exception.ToString() }
    } finally {
        Remove-Item Env:DQIX_FAKE_APICULA -ErrorAction SilentlyContinue
        if ($null -eq $oldNativeFallback) { Remove-Item Env:DQIX_CANDIDATE_APICULA_FALLBACK -ErrorAction SilentlyContinue }
        else { $env:DQIX_CANDIDATE_APICULA_FALLBACK = $oldNativeFallback }
        if ($null -ne $timeoutField) { $timeoutField.SetValue($null, [int]180) }
        if ($null -ne $attemptsField) { $attemptsField.SetValue($null, [int]2) }
    }
    Assert $hangThrew 'A timed-out Nitro context was recorded in review rows and the stage continued with its candidates left out.'
    Assert ($hangMessage -match 'timed out' -and $hangMessage -match 'stopped') "The Nitro timeout error is not clear that the stage stopped: $hangMessage"
    Assert (-not (Test-Path -LiteralPath (Join-Path $hangOut 'candidates.csv'))) 'The stage wrote candidate rows after a Nitro timeout.'

    Write-Output "PASS: $checks stage wiring candidates checks."
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
