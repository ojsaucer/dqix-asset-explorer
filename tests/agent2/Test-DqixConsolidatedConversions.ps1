<#
.SYNOPSIS
Synthetic gate test for the consolidated texture-member conversion service.
.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA with no ROM. Builds a tiny synthetic NDS ROM and
inventory under %TEMP% and exercises the real All Files page single and batch converted
export paths plus the viewer read path. Covers BNCL/NCLR palette.json + palette.png,
NCGR OBJ cells (one-each, R1 exact-stem loose, R2 unique structural match), BNCG/BNSC,
LZ10 BCFG, preserved refusals, provenance (source hash, converter, commit, output path),
and independent parsing of the written palette JSON and PNG swatch against source bytes.
Also guards that duplicate conversion implementations are not reintroduced.
#>
[CmdletBinding()]
param(
    [string]$Root,
    [string]$TestRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$Root) { $Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-a2-consolidated-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('Dqix.Working.AllFilesPage' -as [type])) {
    if ([String]::IsNullOrWhiteSpace($env:DQIX_COMPILE_CACHE)) { $env:DQIX_COMPILE_CACHE = Join-Path ([IO.Path]::GetTempPath()) 'dqix-agent2-consolidate-compile-cache' }
    . (Join-Path $Root 'scripts/CompileAll2.ps1')
}
if ($null -eq ('Dqix.Working.AllFilesPage' -as [type])) { throw 'The All Files page types did not compile.' }
if ($null -eq ('Dqix.Agent2.Test.DqixIndependentReaders' -as [type])) {
    Add-Type -Path (Join-Path $Root 'tests/agent2/DqixIndependentReaders.cs')
}
. (Join-Path $Root 'tests/agent2/DqixConsolidatedFixtures.ps1')
. (Join-Path $Root 'tests/agent2/DqixIndependentFileReaders.ps1')

$script:checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name (artifacts: $run)" }
    $script:checks++
}
function Sha-Bytes([byte[]]$bytes) { return Get-IndependentFileSha256 $bytes }
function Save-Bytes([string]$name, [byte[]]$bytes) {
    $path = Join-Path $run $name
    $dir = Split-Path -Parent $path
    if (-not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllBytes($path, $bytes)
    return $path
}

# Synthetic members. Folder names make one All Files sibling group per fixture set, like real PACs.
$palBncl = New-Palette 256
$palSparse = New-NclrPcmp @(2, 5) 3
$palSeq = New-Nclr 2 3
$tile = New-Bncg 2 2 1 $true
$tilePal = New-Palette 16
$screen = New-Screen 2 1 @(1, 0)
$screenTile = New-Bncg 2 2 1 $true
$ambScreen = New-Screen 2 1 @(1, 0)
$ambTileA = New-Bncg 2 2 1 $true
$ambTileB = New-Bncg 2 2 1 $true
$ambPal = New-Palette 32
$objNcgr = New-NcgrTiles 1 1 1 3 0x10 1
$objNclr = New-Nclr 1 3
$objNcer = New-Ncer 0 0 0 0
$looseNcgr = New-NcgrTiles 1 1 1 3 0x10 2
$looseNclr = New-Nclr 1 3
$looseNcer = New-Ncer 0 0 0 0
$otherNcgr = New-NcgrTiles 1 1 1 3 0x10 3
$otherNclr = New-Nclr 1 3
$r2NcgrA = New-NcgrTiles 1 1 1 3 0x10 4
$r2NcgrB = New-NcgrTiles 2 2 1 3 0x10 5
$r2NclrQ1 = New-NclrPcmp @(0) 3
$r2NclrQ2 = New-NclrPcmp @(1) 3
$r2NcerP1 = New-Ncer 0 0 0 0
$r2NcerP2 = New-Ncer 0 1 0 1
$bcfg = New-Bcfg
$bcfgLz = New-Lz10Literals $bcfg
$bankTile = New-Bncg 2 2 1 $true
$bankPal = New-Palette 32
$nopalTile = New-Bncg 2 2 1 $true

$rootNames = @(
    'pal.bncl', 'pal_sparse.nclr', 'pal_seq.nclr',
    'tile.bncg', 'tile.bncl',
    'screen.bnsc', 'screen.bncg', 'screen.bncl',
    'amb.bnsc', 'amb_a.bncg', 'amb_b.bncg', 'amb.bncl',
    'obj.ncgr', 'obj.nclr', 'obj.ncer',
    'loose.ncgr', 'loose.nclr', 'loose.ncer', 'other.ncgr', 'other.nclr',
    'r2_a.ncgr', 'r2_b.ncgr', 'r2_q1.nclr', 'r2_q2.nclr', 'r2_p1.ncer', 'r2_p2.ncer',
    'demo.bcfg', 'demo_lz.bcfg',
    'bank.bncg', 'bank.bncl',
    'nopal.bncg'
)
$rootDatas = @(
    $palBncl, $palSparse, $palSeq,
    $tile, $tilePal,
    $screen, $screenTile, $tilePal,
    $ambScreen, $ambTileA, $ambTileB, $ambPal,
    $objNcgr, $objNclr, $objNcer,
    $looseNcgr, $looseNclr, $looseNcer, $otherNcgr, $otherNclr,
    $r2NcgrA, $r2NcgrB, $r2NclrQ1, $r2NclrQ2, $r2NcerP1, $r2NcerP2,
    $bcfg, $bcfgLz,
    $bankTile, $bankPal,
    $nopalTile
)
$rootPaths = @(
    'palettes/pal.bncl', 'palettes/pal_sparse.nclr', 'palettes/pal_seq.nclr',
    'tiles/tile.bncg', 'tiles/tile.bncl',
    'screen/screen.bnsc', 'screen/screen.bncg', 'screen/screen.bncl',
    'amb/amb.bnsc', 'amb/amb_a.bncg', 'amb/amb_b.bncg', 'amb/amb.bncl',
    'obj/obj.ncgr', 'obj/obj.nclr', 'obj/obj.ncer',
    'loose/loose.ncgr', 'loose/loose.nclr', 'loose/loose.ncer', 'loose/other.ncgr', 'loose/other.nclr',
    'r2/r2_a.ncgr', 'r2/r2_b.ncgr', 'r2/r2_q1.nclr', 'r2/r2_q2.nclr', 'r2/r2_p1.ncer', 'r2/r2_p2.ncer',
    'bcfg/demo.bcfg', 'bcfg/demo_lz.bcfg',
    'bank/bank.bncg', 'bank/bank.bncl',
    'nopal/nopal.bncg'
)

# Synthetic NDS ROM with a flat FAT plus a dummy subdirectory (same layout the existing tests use).
$childData = [Text.Encoding]::ASCII.GetBytes('CHILD')
$rootSub = New-List
foreach ($n in $rootNames) { $nb = [Text.Encoding]::ASCII.GetBytes($n); $rootSub.Add([byte]$nb.Length); Add-Bytes $rootSub $nb }
$rootSub.Add([byte]0x83); Add-Ascii $rootSub 'sub'; Add-U16 $rootSub 0xF001; $rootSub.Add([byte]0)
$childSub = New-List
$xb = [Text.Encoding]::ASCII.GetBytes('x.bin'); $childSub.Add([byte]$xb.Length); Add-Bytes $childSub $xb; $childSub.Add([byte]0)
$fnt = New-List
Add-U32 $fnt 16; Add-U16 $fnt 0; Add-U16 $fnt 2
Add-U32 $fnt (16 + $rootSub.Count); Add-U16 $fnt 8; Add-U16 $fnt 0
Add-Bytes $fnt $rootSub.ToArray(); Add-Bytes $fnt $childSub.ToArray()
$fntBytes = [byte[]]$fnt.ToArray()
$fileData = @()
foreach ($d in $rootDatas) { $fileData += ,([byte[]]$d) }
$fileData += ,([byte[]]$childData)
$arm9 = New-Object byte[] 0x40; $arm7 = New-Object byte[] 0x40
for ($i = 0; $i -lt 0x40; $i++) { $arm9[$i] = [byte](0xA0 + ($i % 16)); $arm7[$i] = [byte](0x50 + ($i % 16)) }
$y9 = New-Object byte[] 32; [Array]::Copy([BitConverter]::GetBytes([int]9), 0, $y9, 24, 4)
$fntOff = 0x2A0
$fatOff = Align4 ($fntOff + $fntBytes.Length)
$dataStart = Align4 ($fatOff + 8 * $fileData.Length)
$cursor = $dataStart
$fatEntries = New-List
$starts = New-Object int[] $fileData.Length
for ($i = 0; $i -lt $fileData.Length; $i++) {
    $d = [byte[]]$fileData[$i]
    $starts[$i] = $cursor
    Add-U32 $fatEntries $cursor
    $cursor += $d.Length
    Add-U32 $fatEntries $cursor
}
$fatBytes = [byte[]]$fatEntries.ToArray()
$rom = New-Object byte[] $cursor
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('DQIXTEST'), 0, $rom, 0, 8)
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $rom, 12, 4)
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $rom, 16, 2)
function Set-RomU32([byte[]]$b, [int]$off, [long]$v) { [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4) }
Set-RomU32 $rom 0x20 0x200; Set-RomU32 $rom 0x2C $arm9.Length
Set-RomU32 $rom 0x30 0x240; Set-RomU32 $rom 0x3C $arm7.Length
Set-RomU32 $rom 0x40 $fntOff; Set-RomU32 $rom 0x44 $fntBytes.Length
Set-RomU32 $rom 0x48 $fatOff; Set-RomU32 $rom 0x4C $fatBytes.Length
Set-RomU32 $rom 0x50 0x280; Set-RomU32 $rom 0x54 $y9.Length
Set-RomU32 $rom 0x68 0
[Array]::Copy($arm9, 0, $rom, 0x200, $arm9.Length)
[Array]::Copy($arm7, 0, $rom, 0x240, $arm7.Length)
[Array]::Copy($y9, 0, $rom, 0x280, $y9.Length)
[Array]::Copy($fntBytes, 0, $rom, $fntOff, $fntBytes.Length)
[Array]::Copy($fatBytes, 0, $rom, $fatOff, $fatBytes.Length)
for ($i = 0; $i -lt $fileData.Length; $i++) { $d = [byte[]]$fileData[$i]; [Array]::Copy($d, 0, $rom, $starts[$i], $d.Length) }
$romPath = Save-Bytes 'rom\synthetic.nds' $rom
$romSha = Sha-Bytes $rom
$workspace = Join-Path $run 'workspace'
[void][IO.Directory]::CreateDirectory($workspace)

function New-Entries([int]$wrongShaIndex, [string]$wrongSha) {
    $entries = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt $rootNames.Length; $i++) {
        $name = $rootNames[$i]
        $ext = [IO.Path]::GetExtension($name).TrimStart('.').ToUpperInvariant()
        $fmt = if ($ext -eq 'BNCG' -or $ext -eq 'BNCL' -or $ext -eq 'BNSC' -or $ext -eq 'NCGR' -or $ext -eq 'NCLR' -or $ext -eq 'BCFG') { $ext } else { 'unknown' }
        $memberSha = Sha-Bytes $rootDatas[$i]
        if ($i -eq $wrongShaIndex) { $memberSha = $wrongSha }
        $entries.Add([ordered]@{
            OriginalFilename = $name; ResourceId = ('fat:' + $i); SourceContainer = 'ROM'; OriginalPath = $rootPaths[$i]
            Offset = $starts[$i]; CompressedSize = $rootDatas[$i].Length; DecompressedSize = $rootDatas[$i].Length
            DetectedFormat = $fmt; DetectionConfidence = 'verified'; ResourceCategory = 'texture-member'
            ParentResourceId = ''; ChildCount = 0; ExtractionAvailability = 'on-demand'; ParsingStatus = 'parsed'
            IdentificationStatus = 'identified'; WorkspacePath = ''; Size = $rootDatas[$i].Length
            SHA256 = $memberSha; Signature = ''; ParseMessage = ''; DuplicateOf = ''; Depth = 0; Layer = 'rom'; Note = ''
        })
    }
    return ,$entries
}

function Save-Inventory([string]$Path, $Entries) {
    $inventory = [ordered]@{ SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; RomSHA256 = $romSha; Entries = $Entries }
    [IO.File]::WriteAllText($Path, ($inventory | ConvertTo-Json -Depth 8), (New-Object Text.UTF8Encoding($false)))
}
$invDir = Join-Path $workspace 'UNIVERSAL_INVENTORY'
[void][IO.Directory]::CreateDirectory($invDir)
$invPath = Join-Path $invDir 'universal-inventory.json'
Save-Inventory $invPath (New-Entries -1 '')

function New-Page([string]$InventoryPath) {
    $pageForm = New-Object Windows.Forms.Form
    $pageForm.Name = 'ConsolidatedConversionsTestForm'; $pageForm.ShowInTaskbar = $false
    $pageForm.StartPosition = 'Manual'; $pageForm.Location = New-Object Drawing.Point(-20000, -20000)
    $pageForm.Size = New-Object Drawing.Size(1360, 900)
    $page = [Dqix.Working.AllFilesPage]::new()
    $pageForm.Controls.Add($page)
    [void]$pageForm.Handle; [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()
    $page.SetWorkspace($workspace)
    $page.SetInventoryPath($InventoryPath)
    $page.SetRomPath($romPath)
    if (-not $page.LoadInventory($InventoryPath)) { throw ('FAIL: synthetic inventory did not load: ' + $page.StatusText) }
    return @{ Form = $pageForm; Page = $page }
}

function Row-At($Page, [int]$Index) {
    $row = $Page.Inventory.Find('fat:' + $Index)
    if ($null -eq $row) { throw "FAIL: inventory row fat:$Index was not found." }
    return $row
}

function Sort-Names([string[]]$Names) {
    $copy = [string[]]$Names.Clone()
    [Array]::Sort($copy, [StringComparer]::OrdinalIgnoreCase)
    return ,$copy
}

function Get-ProvenanceFailures([string]$Folder, $Result, [string]$SourceSha, [string]$Converter, [string[]]$ExpectedFiles) {
    $fails = [Collections.Generic.List[string]]::new()
    $provPath = Join-Path $Folder 'provenance.json'
    if (-not (Test-Path -LiteralPath $provPath -PathType Leaf)) { $fails.Add('provenance.json is missing'); return $fails.ToArray() }
    try { $p = [IO.File]::ReadAllText($provPath) | ConvertFrom-Json }
    catch { $fails.Add('provenance.json is not valid JSON: ' + $_.Exception.Message); return $fails.ToArray() }
    if ([string]$p.Kind -ne 'dqix-converted-export') { $fails.Add('Kind is not dqix-converted-export') }
    if ([string]$p.ResourceId -ne [string]$Result.ResourceId) { $fails.Add('ResourceId differs from the result') }
    if ([string]$p.Converter -ne $Converter -or [string]$p.Converter -ne [string]$Result.Converter) { $fails.Add('Converter differs from ' + $Converter) }
    if ([string]$p.SourceSHA256 -ne $SourceSha -or [string]$p.SourceSHA256 -ne [string]$Result.SourceSHA256) { $fails.Add('SourceSHA256 differs from the source bytes hash') }
    if ([string]::IsNullOrWhiteSpace([string]$p.Commit)) { $fails.Add('Commit is empty') }
    $outPath = $Folder.Replace('\', '/')
    if ([string]$p.OutputPath -ne $outPath) { $fails.Add('OutputPath is ' + [string]$p.OutputPath + ', expected ' + $outPath) }
    $proofFiles = @($p.Files)
    $expected = Sort-Names $ExpectedFiles
    if ($proofFiles.Count -ne $expected.Length) { $fails.Add('Files count ' + $proofFiles.Count + ' differs from ' + $expected.Length) }
    $resultFiles = @($Result.Files)
    if ($resultFiles.Count -ne $expected.Length) { $fails.Add('Result.Files count differs') }
    for ($i = 0; $i -lt [Math]::Min($proofFiles.Count, $expected.Length); $i++) {
        $f = $proofFiles[$i]
        $rel = [string]$f.Name
        if ($rel -ne $expected[$i]) { $fails.Add('Files[' + $i + '].Name is ' + $rel + ', expected ' + $expected[$i]); continue }
        if ($i -lt $resultFiles.Count -and [string]$resultFiles[$i] -ne $rel) { $fails.Add('Result.Files[' + $i + '] differs from provenance') }
        $full = Join-Path $Folder $rel
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { $fails.Add($rel + ' is missing on disk'); continue }
        $bytes = [IO.File]::ReadAllBytes($full)
        if ([long]$f.Bytes -ne $bytes.Length) { $fails.Add($rel + ' Bytes differs from disk') }
        if ([string]$f.SHA256 -ne (Sha-Bytes $bytes)) { $fails.Add($rel + ' SHA256 differs from disk') }
        if ([string]$f.Path -ne ($outPath + '/' + $rel)) { $fails.Add($rel + ' Path is not OutputPath + relative name') }
    }
    $disk = [Collections.Generic.List[string]]::new()
    foreach ($item in (Get-ChildItem -LiteralPath $Folder -Recurse -File -Force)) {
        $full = [IO.Path]::GetFullPath($item.FullName)
        $prefix = ([IO.Path]::GetFullPath($Folder)).TrimEnd('\') + '\'
        if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { $fails.Add('file escapes folder'); continue }
        $disk.Add($full.Substring($prefix.Length).Replace('\', '/'))
    }
    $diskSorted = Sort-Names $disk.ToArray()
    $allExpected = Sort-Names ([string[]]($expected + @('provenance.json')))
    if ($diskSorted.Length -ne $allExpected.Length) { $fails.Add('Folder holds ' + $diskSorted.Length + ' file(s), expected ' + $allExpected.Length) }
    else { for ($i = 0; $i -lt $diskSorted.Length; $i++) { if ($diskSorted[$i] -ne $allExpected[$i]) { $fails.Add('Unexpected file ' + $diskSorted[$i]); break } } }
    return $fails.ToArray()
}

function Assert-Provenance([string]$Label, [string]$Folder, $Result, [string]$SourceSha, [string]$Converter, [string[]]$ExpectedFiles) {
    $fails = @(Get-ProvenanceFailures $Folder $Result $SourceSha $Converter $ExpectedFiles)
    if ($fails.Count -gt 0) { throw ('FAIL: provenance ' + $Label + ': ' + ($fails -join '; ') + ' (artifacts: ' + $run + ')') }
    $script:checks += 2
}

function Assert-PaletteReaders([string]$Label, [string]$Folder, [byte[]]$SourceBytes, [string]$SourceName, [string]$SourceSha, [string]$ExpectedFormat) {
    $src = [Dqix.Agent2.Test.DqixIndependentReaders]::ReadPaletteSource($SourceBytes)
    Assert ($Label + ' independent source format is ' + $ExpectedFormat) ($src.Format -eq $ExpectedFormat)
    $jsonFails = @(Test-IndependentPaletteJson (Join-Path $Folder 'palette.json') $src $SourceName $SourceSha $ExpectedFormat)
    if ($jsonFails.Count -gt 0) { throw ('FAIL: palette.json ' + $Label + ': ' + ($jsonFails -join '; ') + ' (artifacts: ' + $run + ')') }
    $script:checks += 2
    $swatch = Test-IndependentPaletteSwatch (Join-Path $Folder 'palette.png') $SourceBytes
    if (-not $swatch.Ok) { throw ('FAIL: palette.png ' + $Label + ': ' + $swatch.Message + ' (artifacts: ' + $run + ')') }
    Assert ($Label + ' swatch covers every pixel independently') ($swatch.Width -gt 0 -and $swatch.Height -gt 0 -and $swatch.PixelsCompared -eq ($swatch.Width * $swatch.Height))
    return $src
}

function Assert-NoPartialFolders([string]$Parent) {
    $left = @(Get-ChildItem -LiteralPath $Parent -Recurse -Force -Directory -Filter '*.dqix-partial-*' -ErrorAction SilentlyContinue)
    Assert ('no partial folders remain under ' + $Parent) ($left.Count -eq 0)
}

$main = New-Page $invPath
$page = $main.Page
try {
    # 1. Palette rows through All Files single export and viewer read.
    $palChecks = @(
        @{ Index = 0; Name = 'pal.bncl'; Format = 'BNCL'; Source = 'palettes/pal.bncl'; Width = 256; Height = 256; Colors = 256 },
        @{ Index = 1; Name = 'pal_sparse.nclr'; Format = 'NCLR'; Source = 'palettes/pal_sparse.nclr'; Width = 256; Height = 32; Colors = 32 },
        @{ Index = 2; Name = 'pal_seq.nclr'; Format = 'NCLR'; Source = 'palettes/pal_seq.nclr'; Width = 256; Height = 32; Colors = 32 }
    )
    foreach ($c in $palChecks) {
        $row = Row-At $page $c.Index
        $bytes = [byte[]]$rootDatas[$c.Index]
        $sha = Sha-Bytes $bytes
        Assert ('single palette row ' + $c.Name + ' keeps the inventory SHA') ($row.SHA256 -eq $sha)
        $dest = Join-Path $run ('single\palette-' + $c.Index)
        $res = $page.ExportConverted($row, $dest)
        Assert ('palette single export passes for ' + $c.Name + ': ' + $res.Status + ' ' + $res.Message) ($res.Status -eq 'pass' -and $res.Converter -eq 'palette-swatch' -and $res.OutputKind -eq 'json+png' -and $res.Format -eq $c.Format -and $res.SourceSHA256 -eq $sha)
        Assert-Provenance $c.Name $dest $res $sha 'palette-swatch' @('palette.json', 'palette.png')
        $src = Assert-PaletteReaders $c.Name $dest $bytes $c.Source $sha $c.Format
        Assert ('palette source colors for ' + $c.Name) ($src.Colors.Length -eq $c.Colors)
        if ($c.Index -eq 1) {
            Assert 'sparse NCLR keeps PCMP bank IDs 2 and 5 in stored order' ($src.HasPcmp -and $src.BankIds.Length -eq 2 -and $src.BankIds[0] -eq 2 -and $src.BankIds[1] -eq 5)
        }
        if ($c.Index -eq 2) {
            Assert 'sequential NCLR keeps bank IDs 0 and 1' (-not $src.HasPcmp -and $src.BankIds.Length -eq 2 -and $src.BankIds[0] -eq 0 -and $src.BankIds[1] -eq 1)
        }
        $pngInfo = Get-IndependentPng (Join-Path $dest 'palette.png')
        Assert ('palette.png dimensions for ' + $c.Name) ($pngInfo.Width -eq $c.Width -and $pngInfo.Height -eq $c.Height)
        $pv = $page.ReadTextureMember($row)
        try {
            Assert ('viewer palette preview for ' + $c.Name) ($pv.Ok -and $pv.Layout -eq 'palette-swatch' -and $pv.Kind -eq $c.Format -and $pv.Width -eq $c.Width -and $pv.Height -eq $c.Height -and $pv.SourceSHA256 -eq $sha -and $pv.PaletteColors -eq $c.Colors)
        } finally { $pv.Dispose() }
        $viewerPng = Join-Path $run ('viewer\palette-' + $c.Index + '.png')
        [void]$page.ExportTexturePng($row, $viewerPng)
        Assert ('viewer palette PNG bytes match the converted palette.png for ' + $c.Name) ((Sha-Bytes ([IO.File]::ReadAllBytes($viewerPng))) -eq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $dest 'palette.png')))))
        $viewCheck = Test-IndependentPaletteSwatch $viewerPng $bytes
        Assert ('viewer palette PNG passes the independent swatch reader for ' + $c.Name) ($viewCheck.Ok -and $viewCheck.PixelsCompared -eq ($c.Width * $c.Height))
    }

    # 2. BNCG and BNSC screen conversions through viewers and All Files.
    $tileRow = Row-At $page 3
    $tileBytes = [byte[]]$rootDatas[3]
    $tileDest = Join-Path $run 'single\tile'
    $tileRes = $page.ExportConverted($tileRow, $tileDest)
    Assert ('BNCG tile export passes: ' + $tileRes.Message) ($tileRes.Status -eq 'pass' -and $tileRes.Converter -eq 'bncg-tile' -and $tileRes.OutputKind -eq 'png')
    Assert-Provenance 'tile' $tileDest $tileRes (Sha-Bytes $tileBytes) 'bncg-tile' @('tiles.png')
    $tilePv = $page.ReadTextureMember($tileRow)
    try { Assert 'viewer BNCG preview uses the shared tile-sheet layout' ($tilePv.Ok -and $tilePv.Layout -eq 'tile-sheet' -and $tilePv.Width -eq 16 -and $tilePv.Height -eq 8) }
    finally { $tilePv.Dispose() }
    $tileViewerPng = Join-Path $run 'viewer\tile.png'
    [void]$page.ExportTexturePng($tileRow, $tileViewerPng)
    Assert 'viewer BNCG PNG bytes match the converted tiles.png' ((Sha-Bytes ([IO.File]::ReadAllBytes($tileViewerPng))) -eq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $tileDest 'tiles.png')))))
    Assert 'BNCG tiles.png decodes through the independent PNG reader' ((Get-IndependentPng (Join-Path $tileDest 'tiles.png')).Width -eq 16)

    $screenRow = Row-At $page 5
    $screenBytes = [byte[]]$rootDatas[5]
    $screenDest = Join-Path $run 'single\screen'
    $screenRes = $page.ExportConverted($screenRow, $screenDest)
    Assert ('BNSC screen export passes: ' + $screenRes.Message) ($screenRes.Status -eq 'pass' -and $screenRes.Converter -eq 'bnsc-screen' -and $screenRes.OutputKind -eq 'png')
    Assert-Provenance 'screen' $screenDest $screenRes (Sha-Bytes $screenBytes) 'bnsc-screen' @('screen.png')
    $screenPv = $page.ReadTextureMember($screenRow)
    try { Assert 'viewer BNSC preview uses the shared screen layout' ($screenPv.Ok -and $screenPv.Layout -eq 'screen' -and $screenPv.Width -eq 16 -and $screenPv.Height -eq 8) }
    finally { $screenPv.Dispose() }
    $screenViewerPng = Join-Path $run 'viewer\screen.png'
    [void]$page.ExportTexturePng($screenRow, $screenViewerPng)
    Assert 'viewer BNSC PNG bytes match the converted screen.png' ((Sha-Bytes ([IO.File]::ReadAllBytes($screenViewerPng))) -eq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $screenDest 'screen.png')))))

    # 3. NCGR OBJ cells: one-each container, R1 loose exact-stem, R2 structural matching.
    $ncgrCases = @(
        @{ Index = 12; Name = 'obj.ncgr'; Source = 'obj/obj.ncgr'; Pairing = 'objset=unique-in-container'; Width = 8; Height = 8 },
        @{ Index = 15; Name = 'loose.ncgr'; Source = 'loose/loose.ncgr'; Pairing = 'objset=loose-exact-stem'; Width = 8; Height = 8 },
        @{ Index = 20; Name = 'r2_a.ncgr'; Source = 'r2/r2_a.ncgr'; Pairing = 'objset=structural-unique-match'; Width = 8; Height = 8 },
        @{ Index = 21; Name = 'r2_b.ncgr'; Source = 'r2/r2_b.ncgr'; Pairing = 'objset=structural-unique-match'; Width = 16; Height = 8 }
    )
    foreach ($c in $ncgrCases) {
        $row = Row-At $page $c.Index
        $bytes = [byte[]]$rootDatas[$c.Index]
        $sha = Sha-Bytes $bytes
        $dest = Join-Path $run ('single\ncgr-' + $c.Name)
        $res = $page.ExportConverted($row, $dest)
        Assert ('NCGR cells export passes for ' + $c.Name + ': ' + $res.Message) ($res.Status -eq 'pass' -and $res.Converter -eq 'ncgr-cells' -and $res.SourceSHA256 -eq $sha)
        Assert-Provenance $c.Name $dest $res $sha 'ncgr-cells' @('cell-000.png')
        $cellInfo = Get-IndependentPng (Join-Path $dest 'cell-000.png')
        Assert ('NCGR cell PNG for ' + $c.Name + ' has the expected object size') ($cellInfo.Width -eq $c.Width -and $cellInfo.Height -eq $c.Height)
        $pv = $page.ReadTextureMember($row)
        try {
            Assert ('viewer NCGR preview for ' + $c.Name + ' reports ' + $c.Pairing) ($pv.Ok -and $pv.Layout -eq 'obj-cells' -and $pv.Pairing.StartsWith($c.Pairing) -and $pv.Pairing -match 'cells=NCER-OAM' -and $pv.Pairing -match 'banks=NCER-object' -and $pv.Bank -eq 'per-cell-from-ncer' -and $pv.Width -eq $c.Width -and $pv.Height -eq $c.Height -and $pv.SourceSHA256 -eq $sha)
        } finally { $pv.Dispose() }
        $viewerPng = Join-Path $run ('viewer\ncgr-' + $c.Name + '.png')
        [void]$page.ExportTexturePng($row, $viewerPng)
        Assert ('viewer NCGR PNG pixels match the converted cell-000.png for ' + $c.Name) ((Sha-Bytes ([IO.File]::ReadAllBytes($viewerPng))) -eq (Sha-Bytes ([IO.File]::ReadAllBytes((Join-Path $dest 'cell-000.png')))))
    }

    # 4. BCFG raw and LZ10: shared LZ10-aware reader feeds viewer preview, clip list and converted export.
    $bcfgRow = Row-At $page 26
    $bcfgBytes = [byte[]]$rootDatas[26]
    $bcfgDest = Join-Path $run 'single\bcfg'
    $bcfgRes = $page.ExportConverted($bcfgRow, $bcfgDest)
    Assert ('raw BCFG converted export passes: ' + $bcfgRes.Message) ($bcfgRes.Status -eq 'pass' -and $bcfgRes.Converter -eq 'bcfg-clips')
    Assert-Provenance 'bcfg' $bcfgDest $bcfgRes (Sha-Bytes $bcfgBytes) 'bcfg-clips' @('bcfg.csv', 'bcfg.json')
    $bcfgLzRow = Row-At $page 27
    $bcfgLzBytes = [byte[]]$rootDatas[27]
    $bcfgLzSha = Sha-Bytes $bcfgLzBytes
    $bcfgLzDest = Join-Path $run 'single\bcfg-lz'
    $bcfgLzRes = $page.ExportConverted($bcfgLzRow, $bcfgLzDest)
    Assert ('LZ10 BCFG converted export passes: ' + $bcfgLzRes.Message) ($bcfgLzRes.Status -eq 'pass' -and $bcfgLzRes.Converter -eq 'bcfg-clips' -and $bcfgLzRes.SourceSHA256 -eq $bcfgLzSha)
    Assert-Provenance 'bcfg-lz' $bcfgLzDest $bcfgLzRes $bcfgLzSha 'bcfg-clips' @('bcfg.csv', 'bcfg.json')
    Assert 'LZ10 BCFG exported CSV names both clips' (([IO.File]::ReadAllText((Join-Path $bcfgLzDest 'bcfg.csv'))) -match 'idle' -and ([IO.File]::ReadAllText((Join-Path $bcfgLzDest 'bcfg.csv'))) -match 'walk')
    Assert 'LZ10 BCFG exported JSON names both clips' (([IO.File]::ReadAllText((Join-Path $bcfgLzDest 'bcfg.json'))) -match '"idle"' -and ([IO.File]::ReadAllText((Join-Path $bcfgLzDest 'bcfg.json'))) -match '"walk"')
    $rawPreview = [DqixBcfgPreview]::Read($bcfgLzBytes, 'demo_lz.bcfg')
    Assert 'raw BCFG reader alone refuses the LZ10 bytes (shared decoder adds the LZ10 layer)' ($rawPreview.Status -eq 'refused')
    $decodedFlag = $false
    $sharedBcfg = [DqixCovGapExports]::ReadBcfgDecoded($bcfgLzBytes, 'demo_lz.bcfg', [ref]$decodedFlag)
    Assert 'shared decoded BCFG reader returns both clips from LZ10 bytes' ($decodedFlag -and $sharedBcfg.Status -eq 'ok' -and $sharedBcfg.ClipCount -eq 2)
    $bcfgLzPv = $page.ReadTextureMember($bcfgLzRow)
    try { Assert 'viewer LZ10 BCFG preview uses the shared decoded reader' ($bcfgLzPv.Ok -and $bcfgLzPv.Layout -eq 'bcfg-table' -and $bcfgLzPv.TileCount -eq 2 -and $bcfgLzPv.SourceSHA256 -eq $bcfgLzSha) }
    finally { $bcfgLzPv.Dispose() }
    $bcfgViewerPng = Join-Path $run 'viewer\bcfg-lz.png'
    [void]$page.ExportTexturePng($bcfgLzRow, $bcfgViewerPng)
    $bcfgPngInfo = Get-IndependentPng $bcfgViewerPng
    Assert 'viewer LZ10 BCFG table PNG decodes independently at 960x540' ($bcfgPngInfo.Width -eq 960 -and $bcfgPngInfo.Height -eq 540)
    $clipsCsv = Join-Path $run 'viewer\bcfg-lz-clips.csv'
    [void]$page.ExportTextureClips($bcfgLzRow, $clipsCsv)
    Assert 'All Files clip-list export reads LZ10 BCFG through the shared reader' (([IO.File]::ReadAllText($clipsCsv)) -match 'idle' -and ([IO.File]::ReadAllText($clipsCsv)) -match 'walk')

    # 5. Preserved refusals: ambiguous tile-index fit, ambiguous palette bank, missing palette pairing.
    $ambScreenRow = Row-At $page 8
    $ambDest = Join-Path $run 'refused\amb-screen'
    $ambRes = $page.ExportConverted($ambScreenRow, $ambDest)
    Assert ('ambiguous BNSC tile-index fit stays refused: ' + $ambRes.Message) ($ambRes.Status -eq 'refused' -and $ambRes.Message -match 'Tile-index fit is ambiguous' -and $ambRes.Message -match 'amb_a\.bncg' -and $ambRes.Message -match 'amb_b\.bncg')
    Assert 'ambiguous BNSC refusal leaves no destination files' (-not (Test-Path -LiteralPath $ambDest))
    $ambPv = $page.ReadTextureMember($ambScreenRow)
    try { Assert 'viewer refuses the ambiguous BNSC with the same reason' (-not $ambPv.Ok -and $ambPv.Reason -match 'Tile-index fit is ambiguous' -and $ambPv.Reason -match 'amb_a\.bncg') }
    finally { $ambPv.Dispose() }
    $ambViewerPng = Join-Path $run 'refused\amb-screen.png'
    $ambThrow = ''
    try { [void]$page.ExportTexturePng($ambScreenRow, $ambViewerPng) } catch { $ambThrow = $_.Exception.Message }
    Assert 'All Files viewer PNG export refuses the ambiguous BNSC and writes nothing' ($ambThrow -match 'Tile-index fit is ambiguous' -and -not (Test-Path -LiteralPath $ambViewerPng))

    $bankRow = Row-At $page 28
    $bankDest = Join-Path $run 'refused\bank'
    $bankRes = $page.ExportConverted($bankRow, $bankDest)
    Assert ('ambiguous palette bank stays refused: ' + $bankRes.Message) ($bankRes.Status -eq 'refused' -and $bankRes.Message -match 'Ambiguous palette bank binding' -and $bankRes.Message -match 'bank\.bncl' -and $bankRes.Message -match '2 banks')
    Assert 'ambiguous palette bank refusal leaves no destination files' (-not (Test-Path -LiteralPath $bankDest))
    $bankPv = $page.ReadTextureMember($bankRow)
    try { Assert 'viewer refuses the ambiguous palette bank with the same reason' (-not $bankPv.Ok -and $bankPv.Reason -match 'Ambiguous palette bank binding' -and $bankPv.Reason -match 'bank\.bncl') }
    finally { $bankPv.Dispose() }

    $nopalRow = Row-At $page 30
    $nopalDest = Join-Path $run 'refused\nopal'
    $nopalRes = $page.ExportConverted($nopalRow, $nopalDest)
    Assert ('missing BNCL palette pairing stays refused: ' + $nopalRes.Message) ($nopalRes.Status -eq 'refused' -and $nopalRes.Message -match 'Missing or ambiguous BNCL palette pairing' -and $nopalRes.Message -match 'Candidates')
    Assert 'missing palette pairing refusal leaves no destination files' (-not (Test-Path -LiteralPath $nopalDest))
    $nopalPv = $page.ReadTextureMember($nopalRow)
    try { Assert 'viewer refuses the missing palette pairing with the same reason' (-not $nopalPv.Ok -and $nopalPv.Reason -match 'Missing or ambiguous BNCL palette pairing') }
    finally { $nopalPv.Dispose() }

    # 6. Batch export uses the same conversions and provenance.
    $batchIndexes = @(0, 1, 2, 12, 15, 20, 21, 26, 27, 8, 28, 30)
    $batchRows = @()
    foreach ($i in $batchIndexes) { $batchRows += (Row-At $page $i) }
    $batchDest = Join-Path $run 'batch\out'
    $batch = $page.ExportConvertedBatch($batchRows, $batchDest)
    Assert ('batch processes all rows: ' + $batch.Summary) ($batch.Total -eq 12 -and $batch.Written -eq 9 -and $batch.Refused -eq 3 -and $batch.Failed -eq 0 -and -not $batch.Cancelled -and $batch.Failures.Count -eq 3)
    Assert 'batch manifest path is written' ($batch.ManifestPath.Length -gt 0 -and (Test-Path -LiteralPath $batch.ManifestPath -PathType Leaf))
    $manifestText = [IO.File]::ReadAllText($batch.ManifestPath)
    Assert 'batch manifest header reports 12 total, 9 written, 3 refused' ($manifestText -match 'Kind=dqix-converted-export-batch' -and $manifestText -match 'Status=complete' -and $manifestText -match 'Total=12' -and $manifestText -match 'Written=9' -and $manifestText -match 'Refused=3')
    $manifestLines = @($manifestText -split "`r?`n" | Where-Object { $_ -match '^(PASS|REFUSED)\t' })
    Assert 'batch manifest has one line per row' ($manifestLines.Count -eq 12 -and @($manifestLines | Where-Object { $_ -match '^PASS\t' }).Count -eq 9 -and @($manifestLines | Where-Object { $_ -match '^REFUSED\t' }).Count -eq 3)
    $batchByIndex = @{}
    for ($k = 0; $k -lt $batchIndexes.Length; $k++) { $batchByIndex[$batchIndexes[$k]] = $batch.Rows[$k] }
    foreach ($i in $batchIndexes) {
        $rr = $batchByIndex[$i]
        $expectedStatus = if ($i -eq 8 -or $i -eq 28 -or $i -eq 30) { 'refused' } else { 'pass' }
        Assert ('batch row fat:' + $i + ' status is ' + $expectedStatus + ': ' + $rr.Message) ($rr.Status -eq $expectedStatus)
        if ($expectedStatus -eq 'pass') {
            Assert ('batch row fat:' + $i + ' wrote its folder') ($rr.Folder.StartsWith($batchDest + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $rr.Folder -PathType Container))
            $sourceBytes = [byte[]]$rootDatas[$i]
            if ($i -le 2) { $expectedConverter = 'palette-swatch'; $expectedFiles = @('palette.json', 'palette.png') }
            elseif ($i -eq 12 -or $i -eq 15 -or $i -eq 20 -or $i -eq 21) { $expectedConverter = 'ncgr-cells'; $expectedFiles = @('cell-000.png') }
            else { $expectedConverter = 'bcfg-clips'; $expectedFiles = @('bcfg.csv', 'bcfg.json') }
            Assert ('batch row fat:' + $i + ' uses converter ' + $expectedConverter) ($rr.Converter -eq $expectedConverter -and $rr.OutputKind.Length -gt 0)
            Assert-Provenance ('batch fat:' + $i) $rr.Folder $rr (Sha-Bytes $sourceBytes) $expectedConverter $expectedFiles
            if ($i -le 2) {
                $fmt = if ($i -eq 0) { 'BNCL' } else { 'NCLR' }
                [void](Assert-PaletteReaders ('batch fat:' + $i) $rr.Folder $sourceBytes ([string]$rootPaths[$i]) (Sha-Bytes $sourceBytes) $fmt)
            }
        }
        else {
            Assert ('batch refused row fat:' + $i + ' has no output folder') (-not (Test-Path -LiteralPath $rr.Folder))
        }
    }
    Assert 'batch manifest marks refused rows with their reasons' ($manifestText -match 'REFUSED\tfat:8\t.*Tile-index fit is ambiguous' -and $manifestText -match 'REFUSED\tfat:28\t.*Ambiguous palette bank binding' -and $manifestText -match 'REFUSED\tfat:30\t.*Missing or ambiguous BNCL palette pairing')

    # 7. Source hash verification: wrong recorded member digest refuses single and batch.
    $badInvPath = Join-Path $run 'workspace\UNIVERSAL_INVENTORY\wrong-sha-inventory.json'
    Save-Inventory $badInvPath (New-Entries 0 $romSha)
    $bad = New-Page $badInvPath
    try {
        $badRow = Row-At $bad.Page 0
        Assert 'wrong-hash inventory row carries the wrong recorded digest' ($badRow.SHA256 -ne (Sha-Bytes ([byte[]]$rootDatas[0])))
        $badDest = Join-Path $run 'refused\palette-wrong-sha'
        $badRes = $bad.Page.ExportConverted($badRow, $badDest)
        Assert ('wrong source SHA refuses the single palette export: ' + $badRes.Message) ($badRes.Status -eq 'refused' -and $badRes.Message -match 'SHA-256 hash mismatch' -and $badRes.Message -match 'fat:0' -and $badRes.SourceSHA256 -eq (Sha-Bytes ([byte[]]$rootDatas[0])))
        Assert 'wrong source SHA single refusal leaves no destination files' (-not (Test-Path -LiteralPath $badDest))
        $badBatchDest = Join-Path $run 'refused\palette-wrong-sha-batch'
        $badBatch = $bad.Page.ExportConvertedBatch(@($badRow), $badBatchDest)
        Assert ('wrong source SHA refuses the batch row: ' + $badBatch.Summary) ($badBatch.Total -eq 1 -and $badBatch.Written -eq 0 -and $badBatch.Refused -eq 1 -and $badBatch.Failed -eq 0)
        Assert 'wrong source SHA batch refusal leaves no converted folder' (-not (Test-Path -LiteralPath (Join-Path $badBatchDest 'palettes\pal.bncl.converted')))
        Assert-NoPartialFolders $run
    } finally { $bad.Page.Dispose(); $bad.Form.Dispose() }
}
finally { $page.Dispose(); $main.Form.Dispose() }

# 8. Consolidation guards: one conversion service, no duplicate matchers in viewer/probe.
$gameplay = [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\Data\DqixGameplayData.cs'))
foreach ($forbidden in @('ChoosePair(', 'CountPerfectMatchings(', 'NcerNcgrEdge(', 'NcerNclrEdge(', 'ResolveNcgrSiblings(', 'ReadTileSheet(', 'static DqixTextureMemberPreview ReadScreen(')) {
    Assert ('DqixGameplayData.cs no longer defines ' + $forbidden) (-not $gameplay.Contains($forbidden))
}
foreach ($required in @('DqixCovGapExports.TryBuildTile(', 'DqixCovGapExports.TryBuildScreen(', 'DqixCovGapExports.TryConvertPalette(', 'DqixCovGapExports.TryBuildNcgrCells(', 'DqixCovGapExports.ReadBcfgDecoded(')) {
    Assert ('DqixTextureMember delegates to ' + $required) ($gameplay.Contains($required))
}
$probe = [IO.File]::ReadAllText((Join-Path $Root 'tests\coverage\DqixPreviewCompletionProbe.cs'))
foreach ($forbidden in @('CountPerfectMatchings', 'NcerNcgrEdge', 'NcerNclrEdge', 'ResolveNcgrSiblings', 'NcgrCandidate', 'NclrCandidate', 'NcerCandidate')) {
    Assert ('coverage preview probe no longer duplicates ' + $forbidden) (-not $probe.Contains($forbidden))
}
Assert 'coverage preview probe calls DqixTextureMember.Read' ($probe.Contains('DqixTextureMember.Read('))
$routeSource = [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\Export\DqixCovGapExports.cs'))
Assert 'the shared palette-swatch route is defined once' (([regex]::Matches($routeSource, 'route\.Converter = "palette-swatch"')).Count -eq 1)
Assert 'the shared palette converter entry point is defined once' (([regex]::Matches($routeSource, 'public static PaletteResult ExportPalette\(')).Count -eq 1)
$allFiles = [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\Shell\AllFilesPage.cs'))
Assert 'All Files clip-list export uses the shared LZ10-aware BCFG reader' ($allFiles.Contains('DqixCovGapExports.ReadBcfgDecoded('))
$docPath = Join-Path $Root 'docs\workbench\agent2-consolidated-converted-export-2026-12-28.md'
Assert 'consolidated conversion report documents the palette format' ((Test-Path -LiteralPath $docPath -PathType Leaf) -and ([IO.File]::ReadAllText($docPath)) -match 'palette\.json' -and ([IO.File]::ReadAllText($docPath)) -match 'dqix-palette')

Write-Host ("PASS: {0} consolidated conversion assertions. Artifacts: {1}" -f $script:checks, $run)
exit 0
