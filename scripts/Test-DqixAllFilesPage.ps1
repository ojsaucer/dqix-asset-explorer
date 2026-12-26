<#
.SYNOPSIS
Headless universal All Files page test.
.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. With no arguments it builds a tiny synthetic NDS ROM
and prepared workspace in %TEMP%, runs the app's universal inventory producer into
<workspace>\UNIVERSAL_INVENTORY\universal-inventory.json, and verifies the page against it.
Pass -Inventory/-Workspace/-Rom (or set DQIX_UNIVERSAL_INVENTORY/DQIX_WORKSPACE/DQIX_ROM)
to run the same chain on real data. The test writes only under %TEMP% and never changes the
ROM or the prepared workspace.
#>
[CmdletBinding()]
param(
    [string]$Inventory = '',
    [string]$Workspace = '',
    [string]$Rom = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }

$explicitRom = $PSBoundParameters.ContainsKey('Rom')
$wantReal = -not [string]::IsNullOrWhiteSpace($Inventory) -or
    -not [string]::IsNullOrWhiteSpace($Workspace) -or $explicitRom -or
    -not [string]::IsNullOrWhiteSpace($env:DQIX_UNIVERSAL_INVENTORY) -or
    -not [string]::IsNullOrWhiteSpace($env:DQIX_WORKSPACE)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if (-not ('AllFilesTestHooks' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Threading;
public static class AllFilesTestHooks
{
    public static string BuiltFor = "";
    public static readonly Func<string, CancellationToken, Action<string>, string> Builder = BuildEmpty;
    public static string BuildEmpty(string workspace, CancellationToken token, Action<string> progress)
    {
        BuiltFor = workspace;
        string dir = Path.Combine(workspace, "UNIVERSAL_INVENTORY");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "universal-inventory.json"), "{\"SchemaVersion\":1,\"Kind\":\"dqix-universal-resource-inventory\",\"Entries\":[]}");
        if (progress != null) progress("test inventory written");
        return "executed";
    }
}
'@
}
if (-not ('Dqix.Working.AllFilesPage' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs', 'tests/host/DqixAllFilesLoadTestHooks.cs')
    . (Join-Path $PSScriptRoot 'CompileAll2.ps1')
}

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name" }
}
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $errorText = $null
    try { & $Action | Out-Null }
    catch {
        $errorText = $_.Exception.Message
        if ($_.Exception.InnerException) { $errorText = $errorText + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $errorText -and $errorText -match $Pattern)
    return $errorText
}
function Count-WorkspaceFiles([string]$Root) {
    return [IO.Directory]::GetFiles($Root, '*', [IO.SearchOption]::AllDirectories).Length
}
function Sha256-Bytes([byte[]]$Bytes) { return [DqixAllFiles]::Sha256($Bytes) }
function Sha256-File([string]$Path) { return [DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($Path)) }
function New-SmallInventory([string]$Path, [string]$Id, [string]$Name) {
    $json = '{"SchemaVersion":1,"Kind":"dqix-universal-resource-inventory","Entries":[{"OriginalFilename":"' + $Name + '","ResourceId":"' + $Id + '","SourceContainer":"ROM","OriginalPath":"' + $Name + '","DetectedFormat":"SPR","ExtractionAvailability":"workspace","IdentificationStatus":"known","ParsingStatus":"parsed","Size":1,"SHA256":"' + ('A' * 64) + '"}]}'
    [IO.File]::WriteAllText($Path, $json, (New-Object Text.UTF8Encoding($false)))
}

# ---- synthetic gate fixture ----
function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) {
    $l.Add([byte]($v -band 0xFF))
    $l.Add([byte](($v -shr 8) -band 0xFF))
}
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF))
    $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF))
    $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) { foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) } }
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Align4([int]$v) { return (($v + 3) -band -4) }
function Set-U32([byte[]]$b, [int]$off, [long]$v) {
    [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4)
}
function New-Bmd0 {
    $l = New-List
    Add-Ascii $l 'BMD0'
    $l.Add([byte]0xFF); $l.Add([byte]0xFE); $l.Add([byte]0x00); $l.Add([byte]0x01)
    Add-U32 $l 0x20
    Add-U16 $l 0x10
    Add-U16 $l 1
    Add-U32 $l 0x1C
    while ($l.Count -lt 0x20) { $l.Add([byte]0) }
    return ,([byte[]]$l.ToArray())
}
function New-Narc([string[]]$names, [object[]]$datas) {
    $count = $names.Length
    if ($datas.Length -ne $count) { throw 'NARC fixture name/data count differs.' }
    $payload = New-List
    $entries = New-List
    for ($i = 0; $i -lt $count; $i++) {
        $d = [byte[]]$datas[$i]
        $start = $payload.Count
        Add-Bytes $payload $d
        Add-U32 $entries $start
        Add-U32 $entries $payload.Count
    }
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'
    Add-U32 $btaf (12 + 8 * $count)
    Add-U16 $btaf $count
    Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()
    $namesTable = New-List
    foreach ($n in $names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $namesTable.Add([byte]$nb.Length)
        Add-Bytes $namesTable $nb
    }
    $namesTable.Add([byte]0)
    $btnfData = New-List
    Add-U32 $btnfData 8
    Add-U16 $btnfData 0
    Add-U16 $btnfData 1
    Add-Bytes $btnfData $namesTable.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'
    Add-U32 $btnf (8 + $btnfData.Count)
    Add-Bytes $btnf $btnfData.ToArray()
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'
    Add-U32 $gmif (8 + $payload.Count)
    Add-Bytes $gmif $payload.ToArray()
    $total = 16 + $btaf.Count + $btnf.Count + $gmif.Count
    $out = New-List
    Add-Ascii $out 'NARC'
    Add-U16 $out 0xFFFE
    Add-U16 $out 0x0100
    Add-U32 $out $total
    Add-U16 $out 0x10
    Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray()
    Add-Bytes $out $btnf.ToArray()
    Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}
function New-Lz10([byte[]]$payload) {
    $l = New-List
    $l.Add([byte]0x10)
    $n = $payload.Length
    $l.Add([byte]($n -band 0xFF))
    $l.Add([byte](($n -shr 8) -band 0xFF))
    $l.Add([byte](($n -shr 16) -band 0xFF))
    $pos = 0
    while ($pos -lt $n) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $n; $j++) { $l.Add($payload[$pos]); $pos++ }
    }
    return ,([byte[]]$l.ToArray())
}
function New-Gpc1([string]$name, [byte[]]$data) {
    $nb = [Text.Encoding]::ASCII.GetBytes($name)
    $names = New-List
    Add-Bytes $names $nb
    $names.Add([byte]0)
    $namesOffset = 32
    $dataOffset = Align4 ($namesOffset + $names.Count)
    if ((($dataOffset + $data.Length) % 4) -ne 0) { throw 'GPC fixture data must end on a 4-byte boundary.' }
    $l = New-List
    Add-Ascii $l 'GPC1'
    Add-U16 $l 1
    Add-U16 $l 5
    Add-U16 $l ($namesOffset / 4)
    Add-U16 $l ($dataOffset / 4)
    Add-U16 $l 0
    Add-U16 $l 0
    Add-U32 $l ($data.Length / 4)
    Add-U32 $l ([DqixGpcVerifier]::NameCRC([byte[]]$nb))
    Add-U32 $l 0
    Add-U32 $l $data.Length
    Add-Bytes $l $names.ToArray()
    while ($l.Count -lt $dataOffset) { $l.Add([byte]0) }
    Add-Bytes $l $data
    return ,([byte[]]$l.ToArray())
}

function New-Pac([string]$name, [byte[]]$data) {
    $step = Align4 (80 + $data.Length)
    $b = New-Object byte[] ($step + 80)
    $nb = [Text.Encoding]::ASCII.GetBytes($name)
    [Array]::Copy($nb, 0, $b, 0, $nb.Length)
    [Array]::Copy([BitConverter]::GetBytes([int]80), 0, $b, 64, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]$data.Length), 0, $b, 68, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]$step), 0, $b, 72, 4)
    [Array]::Copy($data, 0, $b, 80, $data.Length)
    return ,$b
}
function New-CountOffset([object[]]$datas) {
    $count = $datas.Length
    $header = 4 + 4 * $count
    $offsets = New-Object int[] $count
    $cursor = $header
    for ($i = 0; $i -lt $count; $i++) { $offsets[$i] = $cursor; $cursor += ([byte[]]$datas[$i]).Length }
    $l = New-List
    Add-U32 $l $count
    foreach ($off in $offsets) { Add-U32 $l $off }
    foreach ($d in $datas) { Add-Bytes $l ([byte[]]$d) }
    return ,([byte[]]$l.ToArray())
}

function New-SyntheticFixture([string]$Root) {
    $bmd0 = New-Bmd0
    $plain = [byte[]]@(0xDE, 0xAD, 0xBE, 0xEF)
    $deepBytes = [byte[]]@(0x01, 0x02, 0x03, 0x04)
    $deepNarc = New-Narc -names @('deep.bin') -datas @(,$deepBytes)
    $countOffset = New-CountOffset -datas @($bmd0, [byte[]]@(0x55, 0x66, 0x77, 0x88))
    $innerNarc = New-Narc -names @('model.nsbmd', 'plain.bin', 'nested.narc', 'countoffset.pac') -datas @($bmd0, $plain, $deepNarc, $countOffset)
    # A packed GPC1 (4-byte prefix + GPC1) keeps the prefixed container path covered.
    $gpc1 = New-Gpc1 -name 'm.bin' -data ([byte[]]@(0x41, 0x42, 0x43, 0x44))
    $prefix = [int]($gpc1.Length -shl 3)
    $packedGp1 = New-Object byte[] (4 + $gpc1.Length)
    [Array]::Copy([BitConverter]::GetBytes($prefix), 0, $packedGp1, 0, 4)
    [Array]::Copy($gpc1, 0, $packedGp1, 4, $gpc1.Length)
    $badNarcList = New-List
    Add-Ascii $badNarcList 'NARC'
    for ($i = 0; $i -lt 12; $i++) { $badNarcList.Add([byte]0) }
    $badNarc = [byte[]]$badNarcList.ToArray()
    $pac = New-Pac -name 'b.bin' -data $bmd0
    $wrapBats = New-Lz10 -payload $plain
    $wrapCol2 = New-Lz10 -payload ([byte[]]@(1, 2, 3, 4, 5, 6, 7, 8))
    $flat = New-Bmd0
    $childData = [Text.Encoding]::ASCII.GetBytes('CHILD')
    $overlayData = [Text.Encoding]::ASCII.GetBytes('OVERLAY!')

    $rootNames = @('inner.narc', 'dup.narc', 'packed.gp1', 'bad.narc', 'demo.pac', 'wrap.bats', 'collided.col2', 'flat.nsbmd')
    $rootSub = New-List
    foreach ($n in $rootNames) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $rootSub.Add([byte]$nb.Length)
        Add-Bytes $rootSub $nb
    }
    $rootSub.Add([byte]0x83)
    Add-Ascii $rootSub 'sub'
    Add-U16 $rootSub 0xF001
    $rootSub.Add([byte]0)
    $childSub = New-List
    $xb = [Text.Encoding]::ASCII.GetBytes('x.bin')
    $childSub.Add([byte]$xb.Length)
    Add-Bytes $childSub $xb
    $childSub.Add([byte]0)
    $fnt = New-List
    Add-U32 $fnt 16
    Add-U16 $fnt 0
    Add-U16 $fnt 2
    Add-U32 $fnt (16 + $rootSub.Count)
    Add-U16 $fnt 8
    Add-U16 $fnt 0
    Add-Bytes $fnt $rootSub.ToArray()
    Add-Bytes $fnt $childSub.ToArray()
    $fntBytes = [byte[]]$fnt.ToArray()

    $fileData = @($innerNarc, $innerNarc, [byte[]]$packedGp1, $badNarc, $pac, $wrapBats, $wrapCol2, $flat, $childData, $overlayData)
    $arm9 = New-Object byte[] 0x40
    $arm7 = New-Object byte[] 0x40
    for ($i = 0; $i -lt 0x40; $i++) { $arm9[$i] = [byte](0xA0 + ($i % 16)); $arm7[$i] = [byte](0x50 + ($i % 16)) }
    $y9 = New-Object byte[] 32
    [Array]::Copy([BitConverter]::GetBytes([int]0), 0, $y9, 0, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]9), 0, $y9, 24, 4)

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
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('DQIXINVTEST'), 0, $rom, 0, 11)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $rom, 12, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $rom, 16, 2)
    Set-U32 $rom 0x20 0x200; Set-U32 $rom 0x2C $arm9.Length
    Set-U32 $rom 0x30 0x240; Set-U32 $rom 0x3C $arm7.Length
    Set-U32 $rom 0x40 $fntOff; Set-U32 $rom 0x44 $fntBytes.Length
    Set-U32 $rom 0x48 $fatOff; Set-U32 $rom 0x4C $fatBytes.Length
    Set-U32 $rom 0x50 0x280; Set-U32 $rom 0x54 $y9.Length
    Set-U32 $rom 0x58 0; Set-U32 $rom 0x5C 0
    Set-U32 $rom 0x68 0
    [Array]::Copy($arm9, 0, $rom, 0x200, $arm9.Length)
    [Array]::Copy($arm7, 0, $rom, 0x240, $arm7.Length)
    [Array]::Copy($y9, 0, $rom, 0x280, $y9.Length)
    [Array]::Copy($fntBytes, 0, $rom, $fntOff, $fntBytes.Length)
    [Array]::Copy($fatBytes, 0, $rom, $fatOff, $fatBytes.Length)
    for ($i = 0; $i -lt $fileData.Length; $i++) {
        $d = [byte[]]$fileData[$i]
        [Array]::Copy($d, 0, $rom, $starts[$i], $d.Length)
    }
    # The ROM sits in its own folder so the temporary exports beside it are legal destinations and
    # the ROM folder and its parent stay read-only, as the product rule requires.
    $romDir = Join-Path $Root 'rom'
    [void][IO.Directory]::CreateDirectory($romDir)
    $romPath = Join-Path $romDir 'fixture.nds'
    [IO.File]::WriteAllBytes($romPath, $rom)

    $ws = Join-Path $Root 'workspace'
    $unpacked = Join-Path $ws 'UNPACKED'
    New-Item -ItemType Directory -Path $unpacked -Force | Out-Null
    function Write-Ws([string]$rel, [byte[]]$bytes) {
        $p = Join-Path $unpacked ($rel.Replace('/', '\'))
        $dir = Split-Path -Parent $p
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        [IO.File]::WriteAllBytes($p, $bytes)
    }
    Write-Ws 'data/inner.narc' $innerNarc
    $dupMismatch = [byte[]]$innerNarc.Clone()
    $dupMismatch[0] = [byte]0
    Write-Ws 'data/dup.narc' $dupMismatch
    Write-Ws 'data/packed.gp1' ([byte[]]$packedGp1)
    Write-Ws 'data/bad.narc' $badNarc
    Write-Ws 'data/demo.pac' $pac
    Write-Ws 'data/wrap.bats' $wrapBats
    Write-Ws 'data/collided.col2' $wrapCol2
    Write-Ws 'data/sub/x.bin' $childData
    Write-Ws 'overlay/overlay_0000.bin' $overlayData
    $header = New-Object byte[] 512
    [Array]::Copy($rom, 0, $header, 0, 512)
    Write-Ws 'header.bin' $header
    Write-Ws 'arm9.bin' $arm9
    Write-Ws 'arm7.bin' $arm7
    Write-Ws 'y9.bin' $y9
    Write-Ws 'y7.bin' (New-Object byte[] 0)
    Write-Ws 'data/extra.txt' ([Text.Encoding]::ASCII.GetBytes('extra'))

    $invDir = Join-Path $ws 'UNIVERSAL_INVENTORY'
    $invPath = [DqixUniversalInventory]::Run($romPath, $ws, $invDir)
    return [pscustomobject]@{ RomPath = $romPath; WorkspacePath = $ws; InventoryPath = $invPath }
}

# ---- independent inventory scan ----
function Read-InventoryExpectations([string]$Path) {
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $stats = @{
        Total = 0; Unknown = 0; Refused = 0; WrapperOnly = 0
        CategoryModel = 0; FormatNARC = 0; ExtensionNsbmd = 0; ContainerROM = 0
        StatusUnknown = 0; ExtractionWorkspace = 0; SearchNsbmd = 0; ModelNsbmd = 0
        CountOffsetContainers = 0; CountOffsetChildren = 0
    }
    $memberSeen = $false
    $samples = @{
        KnownId = ''; KnownSha = ''; KnownSize = 0; KnownFilename = ''
        UnknownId = ''; UnknownSha = ''; UnknownSize = 0; UnknownFilename = ''; UnknownParent = ''
        WrapperId = ''; WrapperFormat = ''; WrapperFilename = ''
        RefusedId = ''; RefusedMessage = ''; RefusedFilename = ''
        NestedId = ''; NestedParentId = ''; NestedFilename = ''; NestedChildCount = 0
        MemberId = ''; MemberSha = ''; MemberSize = 0; MemberFilename = ''; MemberDepth = 0
        GapId = ''; GapOffset = 0; GapSize = 0
        FlatId = ''; FlatSha = ''; FlatSize = 0; FlatFormat = ''; FlatFilename = ''
        NestedMemberId = ''; NestedMemberSha = ''; NestedMemberSize = 0; NestedMemberFormat = ''; NestedMemberFilename = ''
        ContainerId = ''; ContainerSha = ''; ContainerSize = 0; ContainerFormat = ''; ContainerFilename = ''; ContainerChildren = 0
        CountOffsetId = ''; CountOffsetChildren = 0
        BatchA = ''; BatchB = ''; BatchC = ''
    }
    $reader = New-Object IO.StreamReader($Path, [Text.Encoding]::UTF8)
    try {
        while (($line = $reader.ReadLine()) -ne $null) {
            $trim = $line.Trim()
            if (-not $trim.StartsWith('{"OriginalFilename"')) { continue }
            if ($trim.EndsWith(',')) { $trim = $trim.Substring(0, $trim.Length - 1) }
            $row = $serializer.DeserializeObject($trim)
            if ($null -eq $row) { continue }
            $stats.Total++
            $id = [string]$row['ResourceId']
            $filename = [string]$row['OriginalFilename']
            $originalPath = [string]$row['OriginalPath']
            $sourceContainer = [string]$row['SourceContainer']
            $category = [string]$row['ResourceCategory']
            $format = [string]$row['DetectedFormat']
            $confidence = [string]$row['DetectionConfidence']
            $parsing = [string]$row['ParsingStatus']
            $identification = [string]$row['IdentificationStatus']
            $extraction = [string]$row['ExtractionAvailability']
            $sha = [string]$row['SHA256']
            $size = [long]$row['Size']
            $childCount = [int]$row['ChildCount']
            $parentId = [string]$row['ParentResourceId']
            $depth = [int]$row['Depth']
            $layer = [string]$row['Layer']
            $extension = ''
            if (-not [string]::IsNullOrEmpty($filename)) {
                try { $extension = [IO.Path]::GetExtension($filename).ToLowerInvariant() } catch { $extension = '' }
            }
            $isUnknown = $identification.Equals('unknown', [StringComparison]::OrdinalIgnoreCase)
            $isRefused = $parsing.Equals('refused', [StringComparison]::OrdinalIgnoreCase)
            $isWrapper = $confidence.Equals('wrapper-only', [StringComparison]::OrdinalIgnoreCase)
            if ($isUnknown) { $stats.Unknown++ }
            if ($isRefused) { $stats.Refused++ }
            if ($isWrapper) { $stats.WrapperOnly++ }
            if ($category.Equals('model', [StringComparison]::OrdinalIgnoreCase)) { $stats.CategoryModel++ }
            if ($format.Equals('NARC', [StringComparison]::OrdinalIgnoreCase)) { $stats.FormatNARC++ }
            if ($extension -eq '.nsbmd') { $stats.ExtensionNsbmd++ }
            if ($sourceContainer.Equals('ROM', [StringComparison]::OrdinalIgnoreCase)) { $stats.ContainerROM++ }
            if ($identification.Equals('unknown', [StringComparison]::OrdinalIgnoreCase)) { $stats.StatusUnknown++ }
            if ($extraction.Equals('workspace', [StringComparison]::OrdinalIgnoreCase)) { $stats.ExtractionWorkspace++ }
            $searchHit = $originalPath.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $sourceContainer.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $filename.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0
            if ($searchHit) { $stats.SearchNsbmd++ }
            if ($category.Equals('model', [StringComparison]::OrdinalIgnoreCase) -and $extension -eq '.nsbmd') { $stats.ModelNsbmd++ }
            if ($format.Equals('CountOffset', [StringComparison]::OrdinalIgnoreCase) -and $childCount -gt 0) {
                $stats.CountOffsetContainers++
                $stats.CountOffsetChildren += $childCount
            }
            if ($id -eq 'fat:0') {
                $samples.KnownId = $id; $samples.KnownSha = $sha; $samples.KnownSize = $size; $samples.KnownFilename = $filename
            }
            if ($samples.FlatId -eq '' -and $layer -eq 'rom' -and $childCount -eq 0 -and
                ($format -eq 'SPR' -or $format -eq 'BMD0')) {
                $samples.FlatId = $id; $samples.FlatSha = $sha; $samples.FlatSize = $size
                $samples.FlatFormat = $format; $samples.FlatFilename = $filename
            }
            if ($samples.NestedMemberId -eq '' -and $depth -ge 2 -and $parentId -ne '' -and
                $format -eq 'BMD0' -and $size -gt 0) {
                $samples.NestedMemberId = $id; $samples.NestedMemberSha = $sha; $samples.NestedMemberSize = $size
                $samples.NestedMemberFormat = $format; $samples.NestedMemberFilename = $filename
            }
            if ($samples.ContainerId -eq '' -and $layer -eq 'rom' -and $childCount -gt 0 -and
                ($format -eq 'GPC2' -or $format -eq 'NARC' -or $format -eq 'CountOffset')) {
                $samples.ContainerId = $id; $samples.ContainerSha = $sha; $samples.ContainerSize = $size
                $samples.ContainerFormat = $format; $samples.ContainerFilename = $filename; $samples.ContainerChildren = $childCount
            }
            if ($samples.CountOffsetId -eq '' -and $format -eq 'CountOffset' -and $childCount -gt 0) {
                $samples.CountOffsetId = $id; $samples.CountOffsetChildren = $childCount
            }
            if ($samples.UnknownId -eq '' -and $isUnknown) {
                $samples.UnknownId = $id; $samples.UnknownSha = $sha; $samples.UnknownSize = $size
                $samples.UnknownFilename = $filename; $samples.UnknownParent = $parentId
            }
            if ($samples.WrapperId -eq '' -and $isWrapper) {
                $samples.WrapperId = $id; $samples.WrapperFormat = $format; $samples.WrapperFilename = $filename
            }
            if ($samples.RefusedId -eq '' -and $isRefused) {
                $samples.RefusedId = $id; $samples.RefusedMessage = [string]$row['ParseMessage']; $samples.RefusedFilename = $filename
            }
            if ($samples.NestedId -eq '' -and $childCount -gt 0 -and $parentId -ne '') {
                $samples.NestedId = $id; $samples.NestedParentId = $parentId; $samples.NestedFilename = $filename
                $samples.NestedChildCount = $childCount
            }
            if ($id -eq 'fat:6458!0!0') {
                $memberSeen = $true
                $samples.MemberId = $id; $samples.MemberSha = $sha; $samples.MemberSize = $size
                $samples.MemberFilename = $filename; $samples.MemberDepth = $depth
            }
            if (-not $memberSeen -and $samples.MemberId -eq '' -and $depth -ge 2 -and $size -gt 0 -and $size -le 4096) {
                $samples.MemberId = $id; $samples.MemberSha = $sha; $samples.MemberSize = $size
                $samples.MemberFilename = $filename; $samples.MemberDepth = $depth
            }
            if ($samples.GapId -eq '' -and $id.StartsWith('gap:') -and $size -gt 16) {
                $samples.GapId = $id; $samples.GapOffset = [long]$row['Offset']; $samples.GapSize = $size
            }
            if ($extraction.Equals('workspace', [StringComparison]::OrdinalIgnoreCase) -and $size -gt 0 -and [string]$row['WorkspacePath'] -ne '') {
                if ($samples.BatchA -eq '') { $samples.BatchA = $id }
                elseif ($samples.BatchB -eq '') { $samples.BatchB = $id }
                elseif ($samples.BatchC -eq '') { $samples.BatchC = $id }
            }
        }
    } finally { $reader.Close() }
    return @{ Stats = $stats; Samples = $samples }
}

# ---- disk-read decode helpers used by the verify step ----
function Decode-Bmd0([byte[]]$Bytes) {
    if ($Bytes.Length -lt 0x20) { throw 'BMD0 is shorter than its 32-byte header.' }
    $magic = [Text.Encoding]::ASCII.GetString($Bytes, 0, 4)
    if ($magic -ne 'BMD0') { throw "Not a BMD0 file: magic '$magic'." }
    $order = [BitConverter]::ToUInt16($Bytes, 4)
    if ($order -ne 0xFEFF) { throw "Unexpected BMD0 byte order mark: 0x$($order.ToString('X4'))." }
    $declared = [BitConverter]::ToUInt32($Bytes, 8)
    if ($declared -ne $Bytes.Length) { throw "BMD0 declared size $declared differs from saved length $($Bytes.Length)." }
    $headerSize = [BitConverter]::ToUInt16($Bytes, 12)
    $sections = [BitConverter]::ToUInt16($Bytes, 14)
    if ($headerSize -lt 0x10 -or $sections -lt 1 -or $sections -gt 8) { throw 'BMD0 header size or section count is invalid.' }
    if (0x10 + 4 * $sections -gt $Bytes.Length) { throw 'BMD0 section table runs past the saved file.' }
    $offsets = @()
    for ($i = 0; $i -lt $sections; $i++) {
        $off = [BitConverter]::ToUInt32($Bytes, 0x10 + 4 * $i)
        if ($off -ge $Bytes.Length) { throw "BMD0 section $i starts outside the saved file." }
        $offsets += $off
    }
    return [pscustomobject]@{ Magic = $magic; ByteOrder = $order; Size = $declared; HeaderSize = $headerSize; Sections = $sections; SectionOffset0 = $offsets[0] }
}

function Decode-FlatSaved([Dqix.Working.DqixInventoryRow]$Row, [byte[]]$Bytes) {
    if ($Row.DetectedFormat -eq 'SPR') {
        $sprite = [DqixGraphics]::ReadSprite($Bytes)
        return "SPR frames=$($sprite.Frames.Count) palette=$($sprite.Palette.Length) version=$($sprite.Version)"
    }
    if ($Row.DetectedFormat -eq 'BMD0') {
        $bmd = Decode-Bmd0 $Bytes
        return "BMD0 sections=$($bmd.Sections) size=$($bmd.Size) headerSize=$($bmd.HeaderSize)"
    }
    throw "Flat sample has no decode rule for format $($Row.DetectedFormat)."
}

function Decode-NestedSaved([Dqix.Working.DqixInventoryRow]$Row, [byte[]]$Bytes) {
    if ($Row.DetectedFormat -ne 'BMD0') { throw "Nested sample is not BMD0: $($Row.DetectedFormat)." }
    $bmd = Decode-Bmd0 $Bytes
    return "BMD0 sections=$($bmd.Sections) size=$($bmd.Size) headerSize=$($bmd.HeaderSize)"
}

function Decode-ContainerSaved([Dqix.Working.DqixInventoryRow]$Row, [byte[]]$Bytes, [Dqix.Working.DqixUniversalInventory]$Loaded) {
    $format = [string]$Row.DetectedFormat
    if ($format -eq 'NARC') {
        $narc = [NarcReader]::Read($Bytes)
        if ($narc.Error) { throw "Saved NARC decode error: $($narc.Error)" }
        if ($narc.Members.Count -ne $Row.ChildCount) { throw "Saved NARC member count $($narc.Members.Count) differs from inventory ChildCount $($Row.ChildCount)." }
        $first = $Loaded.Find($Row.ResourceId + '!0')
        if ($null -eq $first) { throw "Missing first child row for $($Row.ResourceId)." }
        $firstHash = Sha256-Bytes ([byte[]]$narc.Members[0].Data)
        if ($firstHash -ine $first.SHA256) { throw 'Saved NARC first member hash differs from the inventory.' }
        return "NARC members=$($narc.Members.Count) firstSha=$firstHash"
    }
    if ($format -eq 'GPC2' -or $format -eq 'GPC1') {
        $archive = [DqixGpcVerifier]::Read($Bytes)
        if ($archive.Members.Count -ne $Row.ChildCount) { throw "Saved GPC member count $($archive.Members.Count) differs from inventory ChildCount $($Row.ChildCount)." }
        $first = $Loaded.Find($Row.ResourceId + '!0')
        if ($null -eq $first) { throw "Missing first child row for $($Row.ResourceId)." }
        $firstHash = Sha256-Bytes ([byte[]]$archive.Members[0].Data)
        if ($firstHash -ine $first.SHA256) { throw 'Saved GPC first member hash differs from the inventory.' }
        return "$format members=$($archive.Members.Count) firstSha=$firstHash"
    }
    if ($format -eq 'CountOffset') {
        if ($Bytes.Length -lt 8) { throw 'Saved count+offset container is shorter than 8 bytes.' }
        $count = [BitConverter]::ToUInt32($Bytes, 0)
        if ($count -lt 1 -or $count -gt 1000000) { throw "Saved count+offset count $count is invalid." }
        $header = [long]4 + (4 * [long]$count)
        if ($header -gt $Bytes.Length) { throw 'Saved count+offset header runs past the file.' }
        if ($count -ne $Row.ChildCount) { throw "Saved count+offset count $count differs from inventory ChildCount $($Row.ChildCount)." }
        $previous = [long]$header
        $starts = @()
        for ($i = 0; $i -lt $count; $i++) {
            $off = [BitConverter]::ToUInt32($Bytes, 4 + 4 * $i)
            if ($off -lt $header -or $off -gt $Bytes.Length -or $off -lt $previous) { throw "Saved count+offset entry $i has an invalid range." }
            $starts += $off
            $previous = $off
        }
        for ($i = 0; $i -lt $count; $i++) {
            $child = $Loaded.Find($Row.ResourceId + '!' + $i)
            if ($null -eq $child) { throw "Missing child row $($Row.ResourceId)!$i." }
            $start = [int]$starts[$i]
            $end = if ($i + 1 -lt $count) { [int]$starts[$i + 1] } else { $Bytes.Length }
            if ($child.Offset -ne [long]$start -and $child.Offset -ne -1) { throw "Child $($child.ResourceId) offset $($child.Offset) differs from decoded start $start." }
            $length = $end - $start
            if ($length -ne $child.Size) { throw "Child $($child.ResourceId) size $($child.Size) differs from decoded length $length." }
            $slice = New-Object byte[] $length
            [Array]::Copy($Bytes, $start, $slice, 0, $length)
            if ((Sha256-Bytes $slice) -ine $child.SHA256) { throw "Child $($child.ResourceId) hash differs from the saved container bytes." }
        }
        return "CountOffset members=$count offsets=$($starts[0])..$($Bytes.Length)"
    }
    throw "Container sample has no decode rule for format $format."
}

# ---- fixture or real inputs ----
$runRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-all-files-page-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($runRoot)
$form = $null
$page = $null
$loadMilliseconds = 0
$pageCount = 0
$pageSize = 0
$watch = [Diagnostics.Stopwatch]::StartNew()
$synthetic = -not $wantReal
$explicitInventory = $false
try {
    if ($synthetic) {
        $fixture = New-SyntheticFixture $runRoot
        $Rom = $fixture.RomPath
        $Workspace = $fixture.WorkspacePath
        $Inventory = $fixture.InventoryPath
    } else {
        if ([string]::IsNullOrWhiteSpace($Inventory)) { $Inventory = [string]$env:DQIX_UNIVERSAL_INVENTORY }
        if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace = [string]$env:DQIX_WORKSPACE }
        if ([string]::IsNullOrWhiteSpace($Rom)) {
            $Rom = [string]$env:DQIX_ROM
            if ([string]::IsNullOrWhiteSpace($Rom)) { $Rom = [string]$env:DQIX_ROM_PATH }
        }
        if (-not [string]::IsNullOrWhiteSpace($Inventory)) {
            if (-not (Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Universal inventory JSON not found: $Inventory" }
            $Inventory = (Resolve-Path -LiteralPath $Inventory).Path
            $explicitInventory = $true
        }
        if (-not [string]::IsNullOrWhiteSpace($Workspace)) {
            if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Prepared workspace not found: $Workspace" }
            $Workspace = (Resolve-Path -LiteralPath $Workspace).Path
        }
        if ([string]::IsNullOrWhiteSpace($Workspace) -and $explicitInventory) {
            $parent = Split-Path -Parent $Inventory
            if ([IO.Path]::GetFileName($parent) -ieq 'UNIVERSAL_INVENTORY') { $Workspace = Split-Path -Parent $parent }
        }
        if ([string]::IsNullOrWhiteSpace($Workspace)) { throw 'Real-data mode needs -Workspace or DQIX_WORKSPACE.' }
        if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Prepared workspace not found: $Workspace" }
        $Workspace = (Resolve-Path -LiteralPath $Workspace).Path
        if (-not $explicitInventory) {
            $Inventory = Join-Path $Workspace 'UNIVERSAL_INVENTORY\universal-inventory.json'
        }
        if (-not (Test-Path -LiteralPath $Inventory -PathType Leaf)) {
            throw "Universal inventory JSON not found in the workspace: $Inventory. Run preparation to generate UNIVERSAL_INVENTORY."
        }
        $Inventory = (Resolve-Path -LiteralPath $Inventory).Path
        if ([string]::IsNullOrWhiteSpace($Rom) -or -not (Test-Path -LiteralPath $Rom -PathType Leaf)) {
            throw "Real-data mode needs -Rom or DQIX_ROM: $Rom"
        }
        $Rom = (Resolve-Path -LiteralPath $Rom).Path
    }

    $expected = Read-InventoryExpectations $Inventory
    $stats = $expected.Stats
    $samples = $expected.Samples
    Write-Host (("Mode: {0}; inventory {1}; workspace {2}; ROM {3}" ) -f ($(if ($synthetic) { 'synthetic gate fixture' } else { 'real data' })), $Inventory, $Workspace, $Rom)
    Write-Host ("Inventory scanned independently: {0} entries, unknown {1}, wrapper-only {2}, refused {3}, CountOffset containers {4} with {5} children." -f $stats.Total, $stats.Unknown, $stats.WrapperOnly, $stats.Refused, $stats.CountOffsetContainers, $stats.CountOffsetChildren)
    Assert 'The inventory has rows' ($stats.Total -gt 0)
    Assert 'The inventory exposes count+offset container rows' ($stats.CountOffsetContainers -ge 1 -and $stats.CountOffsetChildren -ge 1)
    Assert 'A flat SPR/BMD0 row is present' ($samples.FlatId -ne '')
    Assert 'A nested BMD0 member row is present' ($samples.NestedMemberId -ne '')
    Assert 'A decodable container row is present' ($samples.ContainerId -ne '' -and $samples.ContainerChildren -gt 0)
    Assert 'A count+offset container row is present' ($samples.CountOffsetId -ne '' -and $samples.CountOffsetChildren -gt 0)

    $form = New-Object Windows.Forms.Form
    $form.Name = 'AllFilesPageHeadlessHost'
    $form.ShowInTaskbar = $false
    $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form.Location = New-Object Drawing.Point(-20000, -20000)
    $form.Size = New-Object Drawing.Size(1360, 900)
    $page = [Dqix.Working.AllFilesPage]::new()
    $form.Controls.Add($page)
    [void]$form.Handle
    [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()

    # Controls and layout conventions.
    Assert 'The page is a UserControl with Dock = Fill' ($page -is [Windows.Forms.UserControl] -and $page.Dock -eq [Windows.Forms.DockStyle]::Fill)
    Assert 'The page has its expected name' ($page.Name -eq 'AllFilesPage')
    $report = $page.ControlReport()
    $missing = @([Dqix.Working.AllFilesPage]::MissingControls($report))
    Assert 'ControlReport lists every required control' ($missing.Count -eq 0 -and ([Dqix.Working.AllFilesPage]::RequiredControls.Count -ge 25))
    Assert 'The sort control is present and defaults to inventory order' ($page.ControlReport().Contains('AllFilesSortOrder') -and ([Dqix.Working.AllFilesPage]::RequiredControls -contains 'AllFilesSortOrder') -and $page.SortValue -eq 'Inventory order')
    $requiredActual = @('AllFilesPage', 'AllFilesSearch', 'AllFilesList', 'AllFilesDetails', 'AllFileOffset', 'AllFileLength',
        'ShowByteRange', 'AllFileHex', 'AllFilesBreadcrumbs', 'AllFilesSplit', 'AllFilesStatus', 'OpenInViewer', 'ExtractSelectedFiles')
    foreach ($name in $requiredActual) {
        Assert "Control '$name' exists in the live page tree" (@($form.Controls.Find($name, $true)).Count -ge 1)
    }

    # Laziness, workspace-derived inventory path, and loading.
    Assert 'Constructing the page does not load the inventory' (-not $page.IsLoaded -and $null -eq $page.Inventory -and $page.TotalCount -eq 0)
    Assert 'The lazy placeholder status is shown before load' ($page.StatusText -match 'open this tab')
    $page.SetWorkspace($Workspace)
    if ($explicitInventory) { $page.SetInventoryPath($Inventory) }
    $expectedDefault = Join-Path $Workspace 'UNIVERSAL_INVENTORY\universal-inventory.json'
    if (-not $explicitInventory) {
        Assert 'The default inventory path is inside the workspace UNIVERSAL_INVENTORY folder' ($page.InventoryPath -ieq $expectedDefault)
        Assert 'The default inventory path is not in the user temp folder' (-not $page.InventoryPath.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase) -or $Workspace.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase))
    }
    $page.SetRomPath($Rom)
    Assert 'The page exposes the ROM path it was given' ($page.RomPath -eq $Rom)
    # WAC-07 regression: setting the ROM path registers the ROM folder and every folder above it
    # as read-only destinations, without any command-line ROM argument.
    $romFolderGuard = $null
    try { [DqixExportRules]::RequireNewFolder((Split-Path -Parent $Rom)) | Out-Null } catch { $romFolderGuard = $_.Exception.Message }
    Assert 'The ROM folder is refused as an export destination (WAC-07)' ($null -ne $romFolderGuard -and $romFolderGuard -match 'protected location')
    $romParentStray = Join-Path (Split-Path -Parent (Split-Path -Parent $Rom)) 'stray.spr'
    $romParentGuard = $null
    try { [DqixExportRules]::RequireNewFile($romParentStray, 'resource export file name') | Out-Null } catch { $romParentGuard = $_.Exception.Message }
    Assert 'A parent folder of the ROM folder is refused as an export destination (WAC-07)' ($null -ne $romParentGuard -and $romParentGuard -match 'read-only')
    Assert 'The refused ROM parent export wrote no file (WAC-07)' (-not (Test-Path -LiteralPath $romParentStray))
    $besideDir = Join-Path $runRoot 'beside-rom'
    [void][IO.Directory]::CreateDirectory($besideDir)
    $allowedBeside = [DqixExportRules]::RequireNewFile((Join-Path $besideDir 'beside-rom.bin'), 'resource export file name')
    Assert 'A sibling folder under the same parent stays an allowed export destination (WAC-07)' ($allowedBeside -eq (Join-Path $besideDir 'beside-rom.bin'))
    Assert 'Setting inputs does not load the inventory' (-not $page.IsLoaded)
    $loadWatch = [Diagnostics.Stopwatch]::StartNew()
    $page.EnsureLoaded()
    while (-not $page.IsLoaded -and $loadWatch.ElapsedMilliseconds -lt 180000) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 20
        if (-not $page.IsLoading -and $loadWatch.ElapsedMilliseconds -gt 1000 -and -not $page.IsLoaded) { break }
    }
    if (-not $page.IsLoaded) { Write-Host ("Load diagnostic: IsLoading={0} IsHandleCreated={1} Status={2}" -f $page.IsLoading, $page.IsHandleCreated, $page.StatusText) }
    Assert 'EnsureLoaded loads the inventory on a worker and applies it on the UI thread' ($page.IsLoaded -and $page.Inventory -ne $null)
    Assert 'TotalCount matches the JSON entry count' ($page.TotalCount -eq $stats.Total)
    Assert 'UnknownCount matches the JSON count' ($page.UnknownCount -eq $stats.Unknown)
    Assert 'RefusedCount matches the JSON count' ($page.RefusedCount -eq $stats.Refused)
    Assert 'WrapperOnlyCount matches the JSON count' ($page.WrapperOnlyCount -eq $stats.WrapperOnly)
    Assert 'VisibleCount starts at every entry' ($page.VisibleCount -eq $stats.Total)

    # Paging: one page of live rows only.
    Assert 'PageSize is 500' ($page.PageSizeValue -eq 500)
    $firstPageCount = [Math]::Min(500, $stats.Total)
    Assert 'The list holds one page of rows, not every entry' (@($page.CurrentPageRows()).Count -eq $firstPageCount)
    Assert 'PageCount matches the JSON count' ($page.PageCount -eq [int][Math]::Ceiling($stats.Total / 500.0))
    Assert 'Page label names the first page range' ($page.PageLabel -eq (('1-' + $firstPageCount + ' of ' + $stats.Total)))
    if ($stats.Total -gt 500) {
        $page.GoToPage(1)
        $pageTwoRows = @($page.CurrentPageRows())
        Assert 'Page 2 shows the next 500 rows' ($pageTwoRows.Count -eq 500 -and $pageTwoRows[0].ResourceId -eq $page.Inventory.Entries[500].ResourceId)
        $page.GoToPage($page.PageCount - 1)
        $lastPageCount = $stats.Total - (($page.PageCount - 1) * 500)
        Assert 'Last page holds only the remaining rows' (@($page.CurrentPageRows()).Count -eq $lastPageCount)
    }
    $page.GoToPage(0)

    # Details pane: every contract field for the known row.
    $known = $page.Inventory.Find($samples.KnownId)
    Assert 'Known fixture fat:0 exists in the loaded page' ($known -ne $null -and $known.ResourceId -eq 'fat:0' -and $known.SHA256 -eq $samples.KnownSha)
    Assert 'SelectRowById selects the known row' ($page.SelectRowById('fat:0') -and $page.CurrentRow.ResourceId -eq 'fat:0')
    # WAC-07 regression: a real extraction into the ROM folder is refused and writes nothing.
    $romDir = Split-Path -Parent $Rom
    $strayInRom = Join-Path $romDir ('stray-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.spr')
    $romExtraction = $page.ExtractSingle($known, $romDir)
    Assert ("Extraction into the ROM folder is refused with a read-only message (WAC-07): " + $romExtraction.Summary) ($romExtraction.Written -eq 0 -and @($romExtraction.Failures).Count -eq 1 -and [string]$romExtraction.Failures[0] -match 'read-only')
    Assert 'The refused extraction into the ROM folder wrote no file (WAC-07)' (@(Get-ChildItem -LiteralPath $romDir -Force).Count -eq 1 -and -not (Test-Path -LiteralPath $strayInRom))
    $parentExtraction = $page.ExtractSingle($known, (Split-Path -Parent $romDir))
    Assert 'Extraction into a parent folder of the ROM folder is refused (WAC-07)' ($parentExtraction.Written -eq 0 -and @($parentExtraction.Failures).Count -eq 1 -and [string]$parentExtraction.Failures[0] -match 'read-only')
    $fieldNames = @('OriginalFilename', 'ResourceId', 'SourceContainer', 'OriginalPath', 'Offset', 'CompressedSize', 'DecompressedSize',
        'DetectedFormat', 'DetectionConfidence', 'ResourceCategory', 'ParentResourceId', 'ChildCount', 'ExtractionAvailability',
        'ParsingStatus', 'IdentificationStatus', 'WorkspacePath', 'Size', 'SHA256', 'Signature', 'ParseMessage', 'DuplicateOf',
        'Depth', 'Layer', 'Note')
    $details = $page.DetailsText
    $missingFields = @($fieldNames | Where-Object { $details.IndexOf($_ + ': ', [StringComparison]::Ordinal) -lt 0 })
    Assert 'The details pane shows all 24 contract fields' ($missingFields.Count -eq 0)
    Assert 'The details pane carries the JSON SHA-256 and path' ($details.Contains($samples.KnownSha) -and $details.Contains($known.OriginalPath))

    # Independent JSON validation: wrong kind, missing schema and duplicate ids are refused.
    $badKind = Join-Path $runRoot 'bad-kind.json'
    [IO.File]::WriteAllText($badKind, '{"SchemaVersion":1,"Kind":"wrong","Entries":[]}')
    Refused 'Loader refuses a wrong Kind' { [Dqix.Working.DqixUniversalInventoryJson]::Load($badKind) } 'not a universal resource inventory'
    $badSchema = Join-Path $runRoot 'bad-schema.json'
    [IO.File]::WriteAllText($badSchema, '{"Kind":"dqix-universal-resource-inventory","Entries":[]}')
    Refused 'Loader refuses a missing SchemaVersion' { [Dqix.Working.DqixUniversalInventoryJson]::Load($badSchema) } 'lacks SchemaVersion'
    $badDup = Join-Path $runRoot 'bad-dup.json'
    [IO.File]::WriteAllText($badDup, '{"SchemaVersion":1,"Kind":"dqix-universal-resource-inventory","Entries":[{"ResourceId":"fat:0"},{"ResourceId":"fat:0"}]}')
    Refused 'Loader refuses a duplicate ResourceId' { [Dqix.Working.DqixUniversalInventoryJson]::Load($badDup) } 'duplicate ResourceId'

    # Missing inventory: message names workspace and expected file, startup check, build offer.
    $missingWorkspace = Join-Path $runRoot 'no-such-workspace'
    $missingPage = [Dqix.Working.AllFilesPage]::new()
    try {
        $missingPage.SetWorkspace($missingWorkspace)
        $missingPage.CheckInventoryAtStartup()
        $missingExpected = Join-Path $missingWorkspace 'UNIVERSAL_INVENTORY\universal-inventory.json'
        Assert 'Startup check reports the missing inventory before the page loads' (-not $missingPage.IsLoaded -and $missingPage.StatusText -match 'All Files unavailable: universal inventory JSON not found at ')
        Assert 'Missing inventory status names the workspace and the exact expected file' ($missingPage.StatusText.Contains('Workspace used: ' + $missingWorkspace) -and $missingPage.StatusText.Contains($missingExpected) -and -not $missingPage.BuildInventoryVisible)
        $missingPage.SetRomPath($Rom)
        $missingPage.CheckInventoryAtStartup()
        Assert 'Missing inventory with a ROM and no builder keeps the message and hides the offer' ($missingPage.StatusText.Contains($missingWorkspace) -and $missingPage.StatusText.Contains($missingExpected) -and -not $missingPage.BuildInventoryVisible)
    } finally { $missingPage.Dispose() }
    $validStartupPage = [Dqix.Working.AllFilesPage]::new()
    try {
        $validStartupPage.SetWorkspace($Workspace)
        $validStartupPage.SetRomPath($Rom)
        $validStartupPage.CheckInventoryAtStartup()
        Assert 'Valid workspace keeps the lazy placeholder at startup check' ($validStartupPage.StatusText -match 'open this tab' -and -not $validStartupPage.IsLoaded -and -not $validStartupPage.BuildInventoryVisible)
    } finally { $validStartupPage.Dispose() }
    $offerForm = New-Object Windows.Forms.Form
    $offerForm.ShowInTaskbar = $false
    $offerForm.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $offerForm.Location = New-Object Drawing.Point(-20000, -20000)
    $offerForm.Size = New-Object Drawing.Size(1360, 900)
    $offerPage = [Dqix.Working.AllFilesPage]::new()
    $offerForm.Controls.Add($offerPage)
    $offerWorkspace = Join-Path $runRoot 'offer-workspace'
    [void][IO.Directory]::CreateDirectory($offerWorkspace)
    try {
        [void]$offerForm.Handle
        [void]$offerPage.Handle
        [Windows.Forms.Application]::DoEvents()
        $offerPage.InventoryBuilder = [AllFilesTestHooks]::Builder
        $offerPage.SetWorkspace($offerWorkspace)
        $offerPage.SetRomPath($Rom)
        $offerPage.CheckInventoryAtStartup()
        Assert 'Missing inventory with a ROM in the session offers Build inventory' ($offerPage.BuildInventoryVisible -and $offerPage.StatusText -match 'Build inventory' -and $offerPage.StatusText.Contains('Workspace used: ' + $offerWorkspace) -and $offerPage.StatusText.Contains((Join-Path $offerWorkspace 'UNIVERSAL_INVENTORY\universal-inventory.json')))
        Assert 'StartBuildInventory starts the builder on a worker' ($offerPage.StartBuildInventory())
        $offerWatch = [Diagnostics.Stopwatch]::StartNew()
        while ((-not $offerPage.IsLoaded -or $offerPage.IsBuildingInventory) -and $offerWatch.ElapsedMilliseconds -lt 30000) {
            [Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 20
        }
        [Windows.Forms.Application]::DoEvents()
        Assert 'Built inventory loads after the builder finishes' ($offerPage.IsLoaded -and $offerPage.Inventory -ne $null -and [AllFilesTestHooks]::BuiltFor -eq $offerWorkspace)
        Assert 'Build offer hides after the inventory loads' (-not $offerPage.BuildInventoryVisible)
        Assert 'Built inventory page carries the zero-row status' ($offerPage.StatusText -match 'loaded 0 entries from universal-inventory.json')
    } finally {
        if ($offerPage -ne $null) { try { $offerPage.Dispose() } catch { } }
        if ($offerForm -ne $null) { try { $offerForm.Dispose() } catch { } }
    }

    # Shared read path: session validation and contract error surfacing on visible rows.
    $flat = $page.Inventory.Find($samples.FlatId)
    Assert 'Flat sample row exists in the loaded page' ($flat -ne $null -and $flat.Layer -eq 'rom' -and $flat.ChildCount -eq 0)
    $nestedMember = $page.Inventory.Find($samples.NestedMemberId)
    Assert 'Nested sample row exists in the loaded page' ($nestedMember -ne $null -and $nestedMember.Depth -ge 2 -and $nestedMember.DetectedFormat -eq 'BMD0')
    $container = $page.Inventory.Find($samples.ContainerId)
    Assert 'Container sample row exists in the loaded page' ($container -ne $null -and $container.ChildCount -eq $samples.ContainerChildren)
    $countOffset = $page.Inventory.Find($samples.CountOffsetId)
    Assert 'CountOffset sample row exists in the loaded page' ($countOffset -ne $null -and $countOffset.DetectedFormat -eq 'CountOffset' -and $countOffset.ChildCount -eq $samples.CountOffsetChildren)

    [void]$page.RevealRow($flat.ResourceId)
    $flatOffset = 0
    $flatLength = [Math]::Min(64, [int]$flat.Size)
    $page.ShowBytes($flat, $flatOffset, $flatLength)
    $expectedHex = [DqixResourceAccess]::ReadHexRange($Rom, $flat.ResourceId, $flatOffset, $flatLength)
    Assert 'Flat hex equals the shared read path at the requested offset' ($page.HexText -ceq $expectedHex -and $page.HexText.StartsWith('00000000  '))
    $expectedFlatLabel = 'Bytes 0x{0:X8}-0x{1:X8} ({2} bytes) of 0x{3:X8}' -f $flatOffset, ($flatOffset + $flatLength - 1), $flatLength, $flat.Size
    Assert 'Flat hex label names the offset and byte count' ($page.HexLabelText -eq $expectedFlatLabel)
    Assert 'Flat row carries all 24 metadata fields in details' (@($fieldNames | Where-Object { $page.DetailsText.IndexOf($_ + ': ', [StringComparison]::Ordinal) -lt 0 }).Count -eq 0 -and $page.DetailsText.Contains($flat.SHA256) -and $page.DetailsText.Contains($flat.OriginalPath))

    $page.ShowBytes($flat, -1, 4)
    Assert 'Negative offset surfaces the contract error on the visible row' ($page.HexText -match 'Hex unavailable: Offset must not be negative' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)
    $page.ShowBytes($flat, $flat.Size + 1, 4)
    Assert 'Past-end offset surfaces the contract error on the visible row' ($page.HexText -match 'Hex unavailable: Offset is past the end of the resource' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)
    $page.ShowBytes($flat, 0, 1048577)
    Assert 'Over-cap read surfaces the contract error on the visible row' ($page.HexText -match 'Hex unavailable: Range read exceeds the per-call cap of 1048576 bytes' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)
    $badRow = [Dqix.Working.DqixInventoryRow]::new()
    $badRow.ResourceId = 'bogus'
    $page.ShowBytes($badRow, 0, 4)
    Assert 'Unknown ResourceId surfaces the contract error without hiding the current row' ($page.HexText -match 'Hex unavailable: Invalid resource id: bogus' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)
    $badSizeRow = [Dqix.Working.DqixInventoryRow]::new()
    $badSizeRow.ResourceId = $flat.ResourceId
    $badSizeRow.Size = $flat.Size + 1
    $page.ShowBytes($badSizeRow, 0, 4)
    Assert 'Size mismatch surfaces the validation error without hiding the row' ($page.HexText -match 'Hex unavailable: Resource size .* differs from the inventory Size' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)

    # Nested member hex: resource-relative offset against the shared read path.
    [void]$page.RevealRow($nestedMember.ResourceId)
    $memberOffset = [Math]::Min(16, [int]$nestedMember.Size - 1)
    $memberLength = [Math]::Min(32, [int]($nestedMember.Size - $memberOffset))
    $page.ShowBytes($nestedMember, $memberOffset, $memberLength)
    $memberPrefix = '{0:X8}  ' -f $memberOffset
    Assert 'Nested member hex equals the shared read path at the resource-relative offset' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $nestedMember.ResourceId, $memberOffset, $memberLength) -and $page.HexText.StartsWith($memberPrefix))
    Assert 'Nested member details carry the JSON SHA-256 and parent id' ($page.DetailsText.Contains($nestedMember.SHA256) -and $page.DetailsText.Contains($nestedMember.ParentResourceId))

    # Container hex: resource-relative offset against the shared read path.
    [void]$page.RevealRow($container.ResourceId)
    $containerOffset = 0
    $containerLength = [Math]::Min(64, [int]$container.Size)
    $page.ShowBytes($container, $containerOffset, $containerLength)
    Assert 'Container hex equals the shared read path at the requested offset' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $container.ResourceId, $containerOffset, $containerLength))
    Assert 'Container details carry its format and child count' ($page.DetailsText.Contains($container.DetectedFormat) -and $page.DetailsText.Contains('ChildCount: ' + $container.ChildCount))

    # Count+offset rows are listed as real inventory rows with generated fallback names.
    [void]$page.RevealRow($countOffset.ResourceId)
    $offsetChildren = @($page.Inventory.Entries | Where-Object { $_.ParentResourceId -eq $countOffset.ResourceId })
    Assert 'Count+offset container has exactly ChildCount child rows in the inventory' ($offsetChildren.Count -eq $countOffset.ChildCount)
    Assert 'Count+offset child ids follow the parent!index form without invented ids' (@($offsetChildren | Where-Object { $_.ResourceId -notmatch ('^' + [regex]::Escape($countOffset.ResourceId) + '!\d+$') }).Count -eq 0)
    Assert 'Count+offset unnamed members use the producer NNNN.bin fallback' ($offsetChildren[0].OriginalFilename -match '^\d{4}\.bin$')
    $page.ShowBytes($countOffset, 0, [Math]::Min(32, [int]$countOffset.Size))
    Assert 'Count+offset container hex equals the shared read path' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $countOffset.ResourceId, 0, [Math]::Min(32, [int]$countOffset.Size)))

    # Gap row hex compared with the ROM bytes through the shared read path.
    if ($samples.GapId -ne '') {
        $gap = $page.Inventory.Find($samples.GapId)
        Assert 'The gap row exists' ($gap -ne $null -and $gap.Offset -eq $samples.GapOffset)
        $gapOffset = [Math]::Min(128, [int]($gap.Size - 1))
        $gapLength = [Math]::Min(32, [int]($gap.Size - $gapOffset))
        [void]$page.RevealRow($gap.ResourceId)
        $page.ShowBytes($gap, $gapOffset, $gapLength)
        Assert 'Gap hex equals the shared read path at the resource-relative offset' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $gap.ResourceId, $gapOffset, $gapLength))
    }

    # Unknown, wrapper-only and refused rows stay visible and clearly marked.
    $page.SetUnknownsOnly($true)
    Assert 'Unknowns-only filter count matches the JSON' ($page.VisibleCount -eq $stats.Unknown)
    if ($stats.Unknown -gt 0) {
        $unknownPage = @($page.CurrentPageRows())
        Assert 'Unknown rows fill the first filtered page' ($unknownPage.Count -eq [Math]::Min(500, $stats.Unknown) -and $unknownPage[0].IsUnknown)
        Assert 'Unknown rows carry a clear [UNKNOWN] marker' ($unknownPage[0].ToString().Contains('[UNKNOWN]'))
        Assert 'RevealRow selects an unknown row' ($page.RevealRow($samples.UnknownId) -and $page.CurrentRow.ResourceId -eq $samples.UnknownId)
        Assert 'Unknown details show the [UNKNOWN] marker and status' ($page.DetailsText.Contains('[UNKNOWN]') -and $page.DetailsText.Contains('IdentificationStatus: unknown'))
    }
    if ($samples.WrapperId -ne '') {
        [void]$page.RevealRow($samples.WrapperId)
        Assert 'Wrapper-only row is marked in details' ($page.DetailsText.Contains('[WRAPPER-ONLY]') -and $page.DetailsText.Contains('DetectionConfidence: wrapper-only') -and $page.DetailsText.Contains('WRAPPER-ONLY:'))
    }
    if ($samples.RefusedId -ne '') {
        [void]$page.RevealRow($samples.RefusedId)
        Assert 'Refused row is marked in details with its parse message' ($page.DetailsText.Contains('[REFUSED]') -and $page.DetailsText.Contains('ParsingStatus: refused') -and $page.DetailsText.Contains('REFUSED: ' + $samples.RefusedMessage))
        Assert 'Refused row appears in the list without vanishing' ($page.CurrentRow.IsRefused -and $page.CurrentRow.ToString().Contains('[REFUSED]'))
    }

    # Search and filters against independent JSON counts.
    $page.ShowAllEntries()
    $page.ResetFilters()
    Assert 'Clearing filters restores every entry' ($page.VisibleCount -eq $stats.Total)
    $page.SearchText = 'nsbmd'
    Assert 'Search nsbmd count matches the JSON' ($page.VisibleCount -eq $stats.SearchNsbmd)
    $page.SearchText = 'NSBMD'
    Assert 'Search is case-insensitive' ($page.VisibleCount -eq $stats.SearchNsbmd)
    $page.SearchText = ''
    Assert 'Clearing search restores every entry' ($page.VisibleCount -eq $stats.Total)

    $page.SetCategory('model')
    Assert 'Category filter model count matches the JSON' ($page.VisibleCount -eq $stats.CategoryModel -and $page.CategoryFilterValue -eq 'model')
    $page.ResetFilters()
    $page.SetFormat('NARC')
    Assert 'Detected format filter NARC count matches the JSON' ($page.VisibleCount -eq $stats.FormatNARC -and $page.FormatFilterValue -ieq 'NARC')
    $page.ResetFilters()
    $page.SetFormat('CountOffset')
    Assert 'Detected format filter CountOffset count matches the JSON' ($page.VisibleCount -eq $stats.CountOffsetContainers -and $page.FormatFilterValue -ieq 'CountOffset')
    $page.ResetFilters()
    $page.SetExtension('.nsbmd')
    Assert 'Extension filter .nsbmd count matches the JSON' ($page.VisibleCount -eq $stats.ExtensionNsbmd -and $page.ExtensionFilterValue -ieq '.nsbmd')
    $page.ResetFilters()
    $page.SetContainer('ROM')
    Assert 'Source container filter ROM count matches the JSON' ($page.VisibleCount -eq $stats.ContainerROM -and $page.ContainerFilterValue -ieq 'ROM')
    $page.ResetFilters()
    $page.SetStatus('unknown')
    Assert 'Identification status filter unknown count matches the JSON' ($page.VisibleCount -eq $stats.StatusUnknown -and $page.StatusFilterValue -ieq 'unknown')
    $page.ResetFilters()
    $page.SetExtraction('workspace')
    Assert 'Extraction availability filter workspace count matches the JSON' ($page.VisibleCount -eq $stats.ExtractionWorkspace -and $page.ExtractionFilterValue -ieq 'workspace')
    $page.ResetFilters()
    $page.SetUnknownsOnly($true)
    Assert 'Unknowns-only checkbox count matches the JSON' ($page.VisibleCount -eq $stats.Unknown)
    $page.ResetFilters()
    $page.SetCategory('model')
    $page.SetExtension('.nsbmd')
    Assert 'Combined category and extension filter count matches the JSON' ($page.VisibleCount -eq $stats.ModelNsbmd)
    $page.ResetFilters()

    # Sorting: default inventory order plus name, path and size orders.
    $page.SetSort('Name A-Z')
    Assert 'Name sort keeps every entry visible and reports its order' ($page.VisibleCount -eq $stats.Total -and $page.SortValue -eq 'Name A-Z')
    $nameRows = @($page.CurrentPageRows())
    $nameOrdered = $true
    for ($i = 0; $i + 1 -lt $nameRows.Count; $i++) {
        if ([StringComparer]::OrdinalIgnoreCase.Compare([string]$nameRows[$i].OriginalFilename, [string]$nameRows[$i + 1].OriginalFilename) -gt 0) { $nameOrdered = $false; break }
    }
    Assert 'Name A-Z sort orders the visible page by filename' $nameOrdered
    $page.SetCategory('model')
    $modelRows = @($page.CurrentPageRows())
    $filteredOrdered = $true
    foreach ($r in $modelRows) { if ($r.ResourceCategory -ine 'model') { $filteredOrdered = $false } }
    for ($i = 0; $i + 1 -lt $modelRows.Count; $i++) {
        if ([StringComparer]::OrdinalIgnoreCase.Compare([string]$modelRows[$i].OriginalFilename, [string]$modelRows[$i + 1].OriginalFilename) -gt 0) { $filteredOrdered = $false; break }
    }
    Assert 'Sorting applies to filtered rows without losing the filter' ($page.VisibleCount -eq $stats.CategoryModel -and $filteredOrdered)
    $page.ResetFilters()
    Assert 'Reset filters keeps the chosen sort order' ($page.SortValue -eq 'Name A-Z' -and $page.VisibleCount -eq $stats.Total)
    $page.SetSort('Path A-Z')
    $pathRows = @($page.CurrentPageRows())
    $pathOrdered = $true
    for ($i = 0; $i + 1 -lt $pathRows.Count; $i++) {
        if ([StringComparer]::OrdinalIgnoreCase.Compare([string]$pathRows[$i].OriginalPath, [string]$pathRows[$i + 1].OriginalPath) -gt 0) { $pathOrdered = $false; break }
    }
    Assert 'Path A-Z sort orders the visible page by original path' ($pathOrdered -and $page.SortValue -eq 'Path A-Z')
    $page.SetSort('Size large to small')
    $bigRows = @($page.CurrentPageRows())
    $bigOrdered = $true
    for ($i = 0; $i + 1 -lt $bigRows.Count; $i++) { if ($bigRows[$i].Size -lt $bigRows[$i + 1].Size) { $bigOrdered = $false; break } }
    Assert 'Size large to small sort orders the visible page' ($bigOrdered -and $page.SortValue -eq 'Size large to small')
    $page.SetSort('Size small to large')
    $smallRows = @($page.CurrentPageRows())
    $smallOrdered = $true
    for ($i = 0; $i + 1 -lt $smallRows.Count; $i++) { if ($smallRows[$i].Size -gt $smallRows[$i + 1].Size) { $smallOrdered = $false; break } }
    Assert 'Size small to large sort orders the visible page' ($smallOrdered -and $page.SortValue -eq 'Size small to large')
    $page.SetSort('Inventory order')
    Assert 'Inventory order restores the original entry order' ($page.SortValue -eq 'Inventory order' -and @($page.CurrentPageRows())[0].ResourceId -eq $page.Inventory.Entries[0].ResourceId)


    # Parent/child tree and nested breadcrumbs.
    if ($samples.NestedId -ne '') {
        $nested = $page.Inventory.Find($samples.NestedId)
        Assert 'The nested container sample exists' ($nested -ne $null -and $nested.ParentResourceId -eq $samples.NestedParentId)
        $parent = $page.Inventory.Find($nested.ParentResourceId)
        Assert 'The nested container parent exists' ($parent -ne $null -and $parent.ChildCount -gt 0 -and $parent.ResourceId -eq $samples.NestedParentId)
        Assert 'DrillInto opens the parent container' ($page.DrillInto($parent) -and $page.Scope.ResourceId -eq $parent.ResourceId)
        Assert 'Parent children count equals ChildCount' ($page.VisibleCount -eq $parent.ChildCount -and @($page.CurrentPageRows()).Count -eq [Math]::Min(500, $parent.ChildCount))
        Assert 'Breadcrumb names the parent container' ($page.BreadcrumbText.Contains($parent.OriginalFilename) -and $page.BreadcrumbText.Contains($parent.ResourceId))
        Assert 'DrillInto opens the nested container' ($page.DrillInto($nested) -and $page.Scope.ResourceId -eq $nested.ResourceId)
        Assert 'Nested children count equals ChildCount' ($page.VisibleCount -eq $nested.ChildCount)
        Assert 'Nested breadcrumb includes all ancestors and the current node' ($page.BreadcrumbText.StartsWith('All entries > ') -and $page.BreadcrumbText.Contains($parent.OriginalFilename) -and $page.BreadcrumbText.Contains($nested.OriginalFilename) -and $page.BreadcrumbText.Contains($nested.ResourceId))
        $nestedChildren = @($page.CurrentPageRows())
        Assert 'Rows under the nested scope have that parent id' (@($nestedChildren | Where-Object { $_.ParentResourceId -ne $nested.ResourceId }).Count -eq 0)
        $page.ShowAllEntries()
        Assert 'ShowAllEntries clears scope and restores every entry' ($page.Scope -eq $null -and $page.VisibleCount -eq $stats.Total -and $page.BreadcrumbText -eq 'All entries')
    }

    # Count+offset container drill-down.
    Assert 'DrillInto opens the count+offset container' ($page.DrillInto($countOffset) -and $page.Scope.ResourceId -eq $countOffset.ResourceId)
    Assert 'Count+offset container children are all visible' ($page.VisibleCount -eq $countOffset.ChildCount)
    $page.ShowAllEntries()

    # Export chain and disk-read + decode verification for flat, nested and container rows.
    $workspaceCountBefore = Count-WorkspaceFiles $Workspace
    $chainScript = @(
        @{ Name = 'flat'; Row = $flat; Decoder = ${function:Decode-FlatSaved} },
        @{ Name = 'nested'; Row = $nestedMember; Decoder = ${function:Decode-NestedSaved} },
        @{ Name = 'container'; Row = $container; Decoder = ${function:Decode-ContainerSaved} }
    )
    foreach ($item in $chainScript) {
        $row = $item.Row
        $name = $item.Name
        [void]$page.RevealRow($row.ResourceId)
        Assert "$name chain: RevealRow selects the row" ($page.CurrentRow.ResourceId -eq $row.ResourceId)
        $page.ResetFilters()
        $page.SearchText = $row.OriginalFilename
        Assert "$name chain: search finds the row by filename" ($page.VisibleCount -ge 1 -and $page.SelectRowById($row.ResourceId) -and $page.CurrentRow.ResourceId -eq $row.ResourceId)
        $page.ResetFilters()
        $page.SetFormat($row.DetectedFormat)
        Assert "$name chain: format filter keeps the row visible" ($page.VisibleCount -ge 1 -and $page.SelectRowById($row.ResourceId) -and $page.CurrentRow.ResourceId -eq $row.ResourceId)
        Assert "$name chain: metadata still shows all 24 fields" (@($fieldNames | Where-Object { $page.DetailsText.IndexOf($_ + ': ', [StringComparison]::Ordinal) -lt 0 }).Count -eq 0 -and $page.DetailsText.Contains($row.SHA256) -and $page.DetailsText.Contains($row.ResourceId))
        $page.ResetFilters()

        $exportDir = Join-Path $runRoot ('export-' + $name)
        $single = $page.ExtractSingle($row, $exportDir)
        $savedPath = Join-Path $exportDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($row))
        Assert "$name chain: single export writes one file without failure" ($single.Written -eq 1 -and @($single.Failures).Count -eq 0 -and (Test-Path -LiteralPath $savedPath -PathType Leaf))
        Assert "$name chain: manifest names the resource" (@($single.Manifest).Count -eq 1 -and ([string]$single.Manifest[0]).Contains($row.ResourceId))
        $savedBytes = [IO.File]::ReadAllBytes($savedPath)
        $savedHash = Sha256-Bytes $savedBytes
        $extractCheckDir = Join-Path $runRoot ('extract-check-' + $name)
        [void][IO.Directory]::CreateDirectory($extractCheckDir)
        Assert "$name chain: saved file read back from disk matches inventory size and SHA-256" ($savedBytes.Length -eq $row.Size -and $savedHash -ieq $row.SHA256 -and $savedHash -ieq [DqixResourceAccess]::Extract($Rom, $row.ResourceId, (Join-Path $extractCheckDir 'raw.bin'), $Workspace))
        if ($name -eq 'container') { $decoded = & $item.Decoder $row $savedBytes $page.Inventory }
        else { $decoded = & $item.Decoder $row $savedBytes }
        Assert "$name chain: saved file decodes from disk ($decoded)" ($decoded.Length -gt 0)
        Write-Host ("EVIDENCE {0}: id={1} path={2} size={3} sha256={4} decode={5}" -f $name, $row.ResourceId, $row.OriginalPath, $row.Size, $savedHash, $decoded)
    }

    # Export refusals and batch behavior.
    $singleDir = Join-Path $runRoot 'single-refusals'
    $singleOk = $page.ExtractSingle($flat, $singleDir)
    $singleFile = Join-Path $singleDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($flat))
    Assert 'Single extraction writes the known flat file' ($singleOk.Written -eq 1 -and (Test-Path -LiteralPath $singleFile -PathType Leaf))
    $overwrite = $page.ExtractSingle($flat, $singleDir)
    Assert 'Single extraction refuses to overwrite an existing file' ($overwrite.Written -eq 0 -and @($overwrite.Failures).Count -eq 1 -and [string]$overwrite.Failures[0] -match 'already holds|already exists')
    Assert 'The refused overwrite left the existing file unchanged' ((Sha256-File $singleFile) -ieq $flat.SHA256)
    $inside = $page.ExtractSingle($flat, $Workspace)
    Assert 'Single extraction refuses a destination inside the prepared workspace with the contract wording' ($inside.Written -eq 0 -and @($inside.Failures).Count -eq 1 -and [string]$inside.Failures[0] -match 'inside a protected location')
    Assert 'Workspace file count is unchanged after refusals' ((Count-WorkspaceFiles $Workspace) -eq $workspaceCountBefore)

    if ($samples.UnknownId -ne '') {
        $unknownRow = $page.Inventory.Find($samples.UnknownId)
        $unknownDir = Join-Path $runRoot 'unknown'
        $unknownResult = $page.ExtractSingle($unknownRow, $unknownDir)
        $unknownFile = Join-Path $unknownDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($unknownRow))
        Assert 'Unknown row raw extraction still works' ($unknownResult.Written -eq 1 -and @($unknownResult.Failures).Count -eq 0 -and (Test-Path -LiteralPath $unknownFile -PathType Leaf))
        Assert 'Unknown row extracted bytes hash equals the inventory SHA' ((Sha256-File $unknownFile) -ieq $samples.UnknownSha)
    }

    $batchRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    foreach ($batchId in @($samples.BatchA, $samples.BatchB, $samples.BatchC)) {
        if ($batchId -ne '') { $batchRows.Add($page.Inventory.Find($batchId)) }
    }
    Assert 'The batch fixture has at least 3 workspace rows' ($batchRows.Count -eq 3)
    if ($batchRows.Count -eq 3) {
        $batchDir = Join-Path $runRoot 'batch'
        $batch = $page.ExtractBatch($batchRows, $batchDir)
        Assert 'Batch extraction writes all 3 files' ($batch.Written -eq 3 -and @($batch.Failures).Count -eq 0)
        $batchManifest = Join-Path $batchDir 'extraction-manifest.txt'
        Assert 'Batch writes a manifest with one row per file' ((Test-Path -LiteralPath $batchManifest -PathType Leaf) -and (@([IO.File]::ReadAllLines($batchManifest))).Count -eq 3)
        $batchOk = $true
        foreach ($row in $batchRows) {
            $target = Join-Path $batchDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($row))
            if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { $batchOk = $false; break }
            if (-not ((Sha256-File $target) -ieq $row.SHA256)) { $batchOk = $false; break }
        }
        Assert 'Every batch file exists under its safe relative path with exact bytes' $batchOk
        Assert 'Batch manifest names every resource' ($batchOk -and ([IO.File]::ReadAllText($batchManifest)).Contains($batchRows[0].ResourceId) -and ([IO.File]::ReadAllText($batchManifest)).Contains($batchRows[2].ResourceId))

        $partialDir = Join-Path $runRoot 'batch-partial'
        $firstTarget = Join-Path $partialDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($batchRows[0]))
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $firstTarget))
        [IO.File]::WriteAllBytes($firstTarget, [byte[]]@(0xAA, 0xBB, 0xCC))
        $partial = $page.ExtractBatch($batchRows, $partialDir)
        Assert 'Batch reports a pre-existing file as a failure and writes the others' ($partial.Written -eq 2 -and @($partial.Failures).Count -eq 1 -and [string]$partial.Failures[0] -match 'already exists' -and [string]$partial.Failures[0].Contains($batchRows[0].ResourceId))
        Assert 'Batch failure did not overwrite the existing file' ([IO.File]::ReadAllBytes($firstTarget).Length -eq 3 -and [IO.File]::ReadAllBytes($firstTarget)[0] -eq 0xAA)
        $partialManifest = Join-Path $partialDir 'extraction-manifest.txt'
        Assert 'Batch partial manifest records only the 2 written files' ((Test-Path -LiteralPath $partialManifest -PathType Leaf) -and (@([IO.File]::ReadAllLines($partialManifest))).Count -eq 2)
        $limitDir = Join-Path $runRoot 'batch-limit'
        $limited = $page.ExtractBatch($batchRows, $limitDir, 2)
        Assert 'Batch over its limit reports a failure' ($limited.Written -eq 0 -and @($limited.Failures).Count -ge 1 -and [string]$limited.Failures[0] -match 'exceeds the limit')

        # Worker-thread batch extraction: progress bar, Cancel button, same counts, files and manifest.
        $asyncDir = Join-Path $runRoot 'batch-async'
        Assert 'StartExtractBatch starts the worker batch' ($page.StartExtractBatch($batchRows, $asyncDir))
        $asyncWatch = [Diagnostics.Stopwatch]::StartNew()
        while ($page.IsExtracting -and $asyncWatch.ElapsedMilliseconds -lt 30000) {
            [Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 10
        }
        [Windows.Forms.Application]::DoEvents()
        $async = $page.LastExtraction
        Assert 'Async batch finishes with the same written count and no failures' (-not $page.IsExtracting -and $async -ne $null -and $async.Written -eq 3 -and @($async.Failures).Count -eq 0 -and $async.Total -eq 3 -and -not $async.Cancelled)
        Assert 'Async batch hides the progress bar and Cancel button after completion' (-not $page.ExtractProgressVisible -and -not $page.CancelExtractVisible -and $page.ExtractProgressMaximum -eq 3 -and $page.ExtractProgressValue -eq 3)
        Assert 'Async batch status carries the same written count' ($page.StatusText -match 'Extraction: wrote 3 file')
        $asyncOk = $true
        foreach ($row in $batchRows) {
            $target = Join-Path $asyncDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($row))
            if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { $asyncOk = $false; break }
            if (-not ((Sha256-File $target) -ieq $row.SHA256)) { $asyncOk = $false; break }
        }
        Assert 'Async batch writes the same files under the same relative paths with exact bytes' $asyncOk
        $asyncManifest = Join-Path $asyncDir 'extraction-manifest.txt'
        Assert 'Async batch writes the same 3-row manifest' ((Test-Path -LiteralPath $asyncManifest -PathType Leaf) -and (@([IO.File]::ReadAllLines($asyncManifest))).Count -eq 3 -and ([IO.File]::ReadAllText($asyncManifest)).Contains($batchRows[0].ResourceId))
        $page.CancelExtractBatch()
        Assert 'Cancel without a running batch is a no-op' (-not $page.IsExtracting)
        $cancelDir = Join-Path $runRoot 'batch-cancel'
        $cancelSource = New-Object Threading.CancellationTokenSource
        $cancelProgress = [Action[int,int]]{
            param([int]$Done, [int]$Total)
            if ($Done -ge 1) { $cancelSource.Cancel() }
        }
        $cancelSession = [DqixResourceAccess]::Open($Rom)
        try {
            $cancelled = [Dqix.Working.DqixAllFilesStore]::ExtractBatch($cancelSession, $batchRows, $Workspace, $cancelDir, 500, $cancelSource.Token, $cancelProgress)
        } finally { $cancelSession.Dispose(); $cancelSource.Dispose() }
        Assert 'Cancelled batch stops after the current row, marks Cancelled and keeps completed files' ($cancelled.Cancelled -and $cancelled.Written -eq 1 -and @($cancelled.Failures).Count -eq 0 -and $cancelled.Total -eq 3 -and $cancelled.Summary -match 'cancelled after 1 of 3')
        $cancelTarget = Join-Path $cancelDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($batchRows[0]))
        Assert 'Cancelled batch keeps the first file and its one-row manifest' ((Test-Path -LiteralPath $cancelTarget -PathType Leaf) -and ((Sha256-File $cancelTarget) -ieq $batchRows[0].SHA256) -and (Test-Path -LiteralPath (Join-Path $cancelDir 'extraction-manifest.txt') -PathType Leaf) -and (@([IO.File]::ReadAllLines((Join-Path $cancelDir 'extraction-manifest.txt'))).Count -eq 1))
    }
    Assert 'Workspace file count is unchanged after all extractions' ((Count-WorkspaceFiles $Workspace) -eq $workspaceCountBefore)

    # WAC-08 regression: at 100%, 125% and 150% font scaling and at both the default and the
    # minimum window size, filter labels, the hex toolbar, the bound note and the bottom status
    # line must all stay inside their panels and be fully readable.
    $layoutBaseFont = $page.Font
    try {
        foreach ($scale in @(1.0, 1.25, 1.5)) {
            $page.Font = [Drawing.Font]::new($layoutBaseFont.FontFamily, [single]($layoutBaseFont.Size * $scale), $layoutBaseFont.Style)
            [Windows.Forms.Application]::DoEvents()
            foreach ($windowSize in @([Drawing.Size]::new(1360, 900), [Drawing.Size]::new(980, 650))) {
                $form.Size = $windowSize
                [Windows.Forms.Application]::DoEvents()
                $tag = ("{0}% {1}x{2}" -f [int]($scale * 100), $windowSize.Width, $windowSize.Height)
                $tools = $page.Controls.Find('AllFilesTools', $true)[0]
                $hexTools = $page.Controls.Find('AllFilesHexTools', $true)[0]
                $hexNote = $page.Controls.Find('AllFilesHexNote', $true)[0]
                $statusLabel = $page.Controls.Find('AllFilesStatus', $true)[0]
                $toolsRight = 0; $toolsBottom = 0
                foreach ($control in $tools.Controls) { $toolsRight = [Math]::Max($toolsRight, $control.Right); $toolsBottom = [Math]::Max($toolsBottom, $control.Bottom) }
                Assert ("$tag every filter control fits inside the filter rows") ($toolsRight -le $tools.ClientSize.Width + 1 -and $toolsBottom -le $tools.Height + 1)
                foreach ($name in @('AllFilesCategoryFilter', 'AllFilesFormatFilter', 'AllFilesExtensionFilter', 'AllFilesContainerFilter', 'AllFilesStatusFilter', 'AllFilesExtractionFilter')) {
                    $combo = $page.Controls.Find($name, $true)[0]
                    $label = [string]$combo.SelectedItem
                    $measured = [Windows.Forms.TextRenderer]::MeasureText($label, $combo.Font, [Drawing.Size]::new(0, 0), ([Windows.Forms.TextFormatFlags]::NoPadding -bor [Windows.Forms.TextFormatFlags]::SingleLine -bor [Windows.Forms.TextFormatFlags]::NoPrefix)).Width
                    Assert ("$tag filter '$label' is not clipped") ($combo.Width -ge ($measured + [Windows.Forms.SystemInformation]::VerticalScrollBarWidth) -and $combo.Right -le $tools.ClientSize.Width + 1)
                }
                $hexRight = 0; $hexBottom = 0
                foreach ($control in $hexTools.Controls) { $hexRight = [Math]::Max($hexRight, $control.Right); $hexBottom = [Math]::Max($hexBottom, $control.Bottom) }
                $hexPreferred = $hexTools.GetPreferredSize([Drawing.Size]::new($hexTools.Width, 0)).Height
                Assert ("$tag hex toolbar wraps inside its panel") ($hexTools.Height -ge $hexPreferred - 1 -and $hexRight -le $hexTools.ClientSize.Width + 1 -and $hexBottom -le $hexTools.ClientSize.Height + 1)
                Assert ("$tag bound note is not clipped") ($hexNote.PreferredHeight -le $hexNote.Height + 1 -and $hexNote.Right -le $hexNote.Parent.ClientSize.Width + 1 -and $hexNote.Bottom -le $hexNote.Parent.ClientSize.Height + 1)
                # QA Q4-2H-02: the navigation row wraps instead of putting a scrollbar over the sort and
                # page controls, and the details and hex panes keep readable minimum heights.
                $navBar = $page.Controls.Find('AllFilesNavBar', $true)[0]
                $navRight = 0; $navBottom = 0
                foreach ($control in $navBar.Controls) {
                    # The three extraction-only buttons keep stale bounds while hidden; only the shown controls count.
                    if ($control.Name -eq 'AllFilesBuildInventory' -or $control.Name -eq 'AllFilesExtractProgress' -or $control.Name -eq 'AllFilesCancelExtract' -or $control.Name -eq 'AllFilesLoadProgress' -or $control.Name -eq 'AllFilesCancelLoad') { continue }
                    $navRight = [Math]::Max($navRight, $control.Right); $navBottom = [Math]::Max($navBottom, $control.Bottom)
                }
                $navOk = ($navBar.WrapContents -and -not $navBar.AutoScroll -and -not $navBar.HorizontalScroll.Visible -and $navBar.Height -ge $navBar.Font.Height -and $navRight -le $navBar.ClientSize.Width + 1 -and $navBottom -le $navBar.Height + 1)
                if (-not $navOk) { Write-Host ("  nav {0}: wrap={1} autoscroll={2} hscroll={3} height={4} right={5} bottom={6} client={7}" -f $tag,$navBar.WrapContents,$navBar.AutoScroll,$navBar.HorizontalScroll.Visible,$navBar.Height,$navRight,$navBottom,$navBar.ClientSize) }
                Assert ("$tag navigation row wraps inside its panel without a scrollbar over the sort and page controls") $navOk
                $sortCombo = $page.Controls.Find('AllFilesSortOrder', $true)[0]
                $splitPanel = $page.Controls.Find('AllFilesSplit', $true)[0]
                if (-not ($sortCombo.Width -gt 0 -and $sortCombo.Bottom -le $navBar.Height + 1 -and $navBar.Height -gt 0 -and $navBar.Bottom -le $splitPanel.Top + 1)) { Write-Host ("  sort row {0}: sort={1}x{2} bottom={3} navH={4} navBottom={5} splitTop={6}" -f $tag,$sortCombo.Width,$sortCombo.Height,$sortCombo.Bottom,$navBar.Height,$navBar.Bottom,$splitPanel.Top) }
                Assert ("$tag Sort and page controls sit fully inside the window above the list") ($sortCombo.Width -gt 0 -and $sortCombo.Bottom -le $navBar.Height + 1 -and $navBar.Height -gt 0 -and $navBar.Bottom -le $splitPanel.Top + 1)
                $rightHost = $page.Controls.Find('AllFilesRightHost', $true)[0]
                $rightPanel = $page.Controls.Find('AllFilesRight', $true)[0]
                $detailsBox = $page.Controls.Find('AllFilesDetails', $true)[0]
                $hexBox = $page.Controls.Find('AllFileHex', $true)[0]
                $detailsMin = [Math]::Max(54, $detailsBox.Font.Height * 3 + 8)
                $hexMin = [Math]::Max(54, $hexBox.Font.Height * 3 + 8)
                Assert ("$tag details pane keeps a readable minimum height") ($detailsBox.Height -ge $detailsMin -and $detailsBox.Width -ge 80 -and $detailsBox.Bottom -le $rightPanel.Height + 1)
                Assert ("$tag hex box keeps a readable minimum height") ($hexBox.Height -ge $hexMin -and $hexBox.Width -ge 80 -and $hexBox.Bottom -le $rightPanel.Height + 1)
                $rightNeedsScroll = $rightPanel.Height -gt $rightHost.ClientSize.Height
                Assert ("$tag right pane scrolls instead of squashing the details and hex boxes") ($rightHost.AutoScroll -and $rightPanel.Height -ge ($detailsMin + $hexMin) -and (-not $rightNeedsScroll -or ($rightHost.AutoScrollMinSize.Height -ge $rightPanel.Height -and $rightHost.VerticalScroll.Visible)))
                $statusRequired = [Windows.Forms.TextRenderer]::MeasureText($statusLabel.Text, $statusLabel.Font, [Drawing.Size]::new([Math]::Max(80, $statusLabel.ClientSize.Width - 4), 0), ([Windows.Forms.TextFormatFlags]::WordBreak -bor [Windows.Forms.TextFormatFlags]::NoPrefix)).Height
                Assert ("$tag bottom status line is not clipped") ($statusLabel.Height -ge $statusRequired -and $statusLabel.Height -ge $statusLabel.Font.Height -and $statusLabel.Bottom -le $page.ClientSize.Height + 1)
            }
        }
    } finally {
        $page.Font = $layoutBaseFont
        $form.Size = [Drawing.Size]::new(1360, 900)
        [Windows.Forms.Application]::DoEvents()
    }

    # Route classifier: every inventory kind gets a viewer or a short no-viewer reason.
    $routeCases = @(
        @{ Category='model'; Format='BMD0'; File='x.nsbmd'; Viewer='Models' },
        @{ Category='animation'; Format='BCA0'; File='x.nsbca'; Viewer='Animations' },
        @{ Category='audio'; Format='SDAT'; File='x.sdat'; Viewer='Audio' },
        @{ Category='text'; Format='DQIX-text-table'; File='x.bin'; Viewer='Text' },
        @{ Category='minimap'; Format='OBG'; File='x.obg'; Viewer='Maps' },
        @{ Category='map'; Format='BMBL'; File='x.bmbl'; Viewer='Maps' },
        @{ Category='collision'; Format='COL2'; File='x.col2'; Viewer='Maps' },
        @{ Category='sprite'; Format='SPR'; File='x.spr'; Viewer='Sprites' },
        @{ Category='texture'; Format='BTX0'; File='x.nsbtx'; Viewer='Textures' },
        @{ Category='texture-member'; Format='BNCG'; File='x.bncg'; Viewer='Textures' },
        @{ Category='cell'; Format='RECN'; File='x.NCER'; Viewer='Cell' },
        @{ Category='cell-animation'; Format='RNAN'; File='x.NANR'; Viewer='Cell' },
        @{ Category='font'; Format='MES'; File='font12eventN.mes'; Viewer='Fonts' },
        @{ Category='script'; Format='BMDJ'; File='x.bmdj'; Viewer='Scripts' },
        @{ Category='script'; Format='BMMP'; File='x.bmmp'; Viewer='Scripts' },
        @{ Category='script'; Format='BMED'; File='x.bmed'; Viewer='Scripts' },
        @{ Category='script'; Format='BPOS'; File='x.bpos'; Viewer='Scripts' },
        @{ Category='script'; Format='DAT'; File='p_500.dat'; Viewer='Script DAT' },
        @{ Category='data-table'; Format='NAT'; File='x.nat'; Viewer='Data tables' },
        @{ Category='effect-table'; Format='BEFF'; File='x.beff'; Viewer='Effect tables' },
        @{ Category='sound-defines'; Format='#def'; File='bgm.sadl'; Viewer='Sound defines' },
        @{ Category='sound-defines'; Format='SADL'; File='sound_data.sadl'; Viewer='Sound defines' },
        @{ Category='screen-layer'; Format='LI5'; File='lay_iie.lia'; Viewer='Screen layers' },
        @{ Category='unknown'; Format='unknown'; File='mapname.bin'; Path='data/data/bin/mapname.bin'; Ident='unknown'; Parse='not-attempted'; Viewer='Loose BIN' },
        @{ Category='unknown'; Format='unknown'; File='mons_dmy.bin'; Path='data/data/prm/mons_dmy.bin'; Ident='unknown'; Parse='not-attempted'; Viewer='Loose BIN' },
        @{ Category='unknown'; Format='unknown'; File='shipMPos.bin'; Path='data/data/pack_lv5/minimap.gp2!shipMPos.bin'; Ident='unknown'; Parse='not-attempted'; Viewer='Loose BIN' },
        @{ Category='event-script'; Format='SB2'; File='x.stb'; Viewer='Event scripts' },
        @{ Category='battle-action'; Format='BACT'; File='x.bact'; Viewer='Battle actions' },
        @{ Category='movie'; Format='MODS'; File='x.mods'; Viewer='Movies' },
        @{ Category='package'; Format='GPC2'; File='x.gp2'; Viewer='Packages' },
        @{ Category='package'; Format='GPC1'; File='x.gpc'; Viewer='Packages' },
        @{ Category='package'; Format='NARC'; File='x.chr'; Viewer='Packages' },
        @{ Category='package'; Format='NARC'; File='inner.chr'; Path='data/data/pack_lv5/enemy.gp2!b019a_f.mon!b019a_f.cchr'; Viewer='Packages' },
        @{ Category='package'; Format='PAC'; File='x.pac'; Viewer='Packages' },
        @{ Category='package'; Format='PAC'; File='comb_it.pac'; Path='data/data/ani/comb.gp2!comb_it.pac'; Viewer='Packages' },
        @{ Category='package'; Format='CountOffset'; File='tdata_fr.pac'; Path='data/data/tmap/tdata.gp2!tdata_fr.pac'; Viewer='Packages' }
    )
    foreach ($case in $routeCases) {
        $routeRow = [Dqix.Working.DqixInventoryRow]::new()
        $routeRow.ResourceCategory = $case.Category; $routeRow.DetectedFormat = $case.Format; $routeRow.OriginalFilename = $case.File
        if ($case.ContainsKey('Path')) { $routeRow.OriginalPath = $case.Path }
        $routeRow.IdentificationStatus = if ($case.ContainsKey('Ident')) { $case.Ident } else { 'identified' }
        $routeRow.ParsingStatus = if ($case.ContainsKey('Parse')) { $case.Parse } else { 'parsed' }
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($routeRow)
        Assert ("Route " + $case.Category + "/" + $case.Format + " -> " + $case.Viewer) ($route.HasViewer -and $route.Viewer -eq $case.Viewer)
    }
    $realAnimationRow = [Dqix.Working.DqixInventoryRow]::new()
    $realAnimationRow.ResourceId = 'fat:1475!34!1'
    $realAnimationRow.OriginalFilename = 'eb0000.nsbca'
    $realAnimationRow.OriginalPath = 'data/data/bin/btarc.nsarc!eb0000.chr!eb0000.nsbca'
    $realAnimationRow.ResourceCategory = 'animation'
    $realAnimationRow.DetectedFormat = 'BCA0'
    $realAnimationRow.SHA256 = 'eda23be4cb740fcc3b3cde0a4b8362ec6954ab7a520b537fc89302e8ea8ffdb0'
    $realAnimationRow.IdentificationStatus = 'identified'
    $realAnimationRow.ParsingStatus = 'validated'
    $realAnimationRoute = [Dqix.Working.DqixAllFilesRoute]::Route($realAnimationRow)
    Assert 'Real row fat:1475!34!1 (eb0000.nsbca) routes to Animations, not Models' ($realAnimationRoute.HasViewer -and $realAnimationRoute.Viewer -eq 'Animations' -and $realAnimationRoute.Viewer -ne 'Models')
    Assert 'Real animation route has no converter error' ($realAnimationRoute.Reason -notmatch 'Converter produced no output directory')
    foreach ($case in @(
        @{ Category='texture-member'; Format='BNCG'; File='bg_bt.bncg'; Path='data/data/ani/bg_btl3.pac!bg_bt.bncg'; Viewer='Textures' },
        @{ Category='cell'; Format='RECN'; File='x.NCER'; Path='data/data/ani/some.pac!x.NCER'; Viewer='Cell' },
        @{ Category='battle-action'; Format='BACT'; File='sp009.bact'; Path='data/data/bin/battleaction.dat!sp009.bact'; Viewer='Battle actions' },
        @{ Category='model'; Format='BMD0'; File='x.nsbmd'; Path='data/data/event_lv5/some.pac!x.nsbmd'; Viewer='Models' },
        @{ Category='animation'; Format='BCA0'; File='x.nsbca'; Path='data/data/event_lv5/some.pac!x.nsbca'; Viewer='Animations' },
        @{ Category='sprite'; Format='SPR'; File='x.spr'; Path='data/data/ani/some.pac!x.spr'; Viewer='Sprites' }
    )) {
        $memberRow = [Dqix.Working.DqixInventoryRow]::new()
        $memberRow.ResourceCategory = $case.Category; $memberRow.DetectedFormat = $case.Format; $memberRow.OriginalFilename = $case.File; $memberRow.OriginalPath = $case.Path
        $memberRow.IdentificationStatus = 'identified'; $memberRow.ParsingStatus = 'parsed'
        $memberRoute = [Dqix.Working.DqixAllFilesRoute]::Route($memberRow)
        Assert ("Nested PAC member " + $case.Category + "/" + $case.Format + " -> " + $case.Viewer) ($memberRoute.HasViewer -and $memberRoute.Viewer -eq $case.Viewer -and $memberRoute.Viewer -ne 'Packages')
    }
    foreach ($case in @(
        @{ Category='package'; Format='GPC2'; File='inner.gp2'; Path='data/data/ani/outer.gp2!inner.gp2' },
        @{ Category='unreferenced'; Format='unknown'; File='gap.bin' }
    )) {
        $routeRow = [Dqix.Working.DqixInventoryRow]::new()
        $routeRow.ResourceCategory = $case.Category; $routeRow.DetectedFormat = $case.Format; $routeRow.OriginalFilename = $case.File
        if ($case.ContainsKey('Path')) { $routeRow.OriginalPath = $case.Path }
        $routeRow.IdentificationStatus = 'identified'; $routeRow.ParsingStatus = 'parsed'
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($routeRow)
        Assert ("No panel for " + $case.Category + "/" + $case.Format + " keeps a named no-panel reason") (-not $route.HasViewer -and -not $route.IsGenericInspector -and $route.Reason.Length -gt 0)
    }
    foreach ($case in @(
        @{ Category='unknown'; Format='unknown'; File='ev01350_en.bin'; Path='data/data/event/ev01350.gp2!ev01350_en.bin' },
        @{ Category='unknown'; Format='unknown'; File='mapname.bin'; Path='data/data/event/ev01350.gp2!mapname.bin' },
        @{ Category='unknown'; Format='unknown'; File='mapname.bin.svn-base'; Path='data/data/bin/mapname.bin.svn-base' }
    )) {
        $routeRow = [Dqix.Working.DqixInventoryRow]::new()
        $routeRow.ResourceCategory = $case.Category; $routeRow.DetectedFormat = $case.Format; $routeRow.OriginalFilename = $case.File
        if ($case.ContainsKey('Path')) { $routeRow.OriginalPath = $case.Path }
        $routeRow.IdentificationStatus = 'identified'; $routeRow.ParsingStatus = 'parsed'
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($routeRow)
        Assert ("Generic inspector fallback for " + $case.File + " with a named reason") ($route.HasViewer -and $route.Viewer -ceq 'Generic inspector' -and $route.IsGenericInspector -and $route.Reason.Length -gt 0)
    }
    $unknownRouteRow = [Dqix.Working.DqixInventoryRow]::new()
    $unknownRouteRow.ResourceCategory = 'unknown'; $unknownRouteRow.DetectedFormat = 'unknown'; $unknownRouteRow.OriginalFilename = 'x.bin'
    $unknownRoute = [Dqix.Working.DqixAllFilesRoute]::Route($unknownRouteRow)
    Assert 'Unknown non-gap route opens Generic inspector with a named reason' ($unknownRoute.HasViewer -and $unknownRoute.Viewer -ceq 'Generic inspector' -and $unknownRoute.IsGenericInspector -and $unknownRoute.Reason -match 'Unknown entry')
    $gapRouteUnknownRow = [Dqix.Working.DqixInventoryRow]::new()
    $gapRouteUnknownRow.ResourceCategory = 'unknown'; $gapRouteUnknownRow.Layer = 'gap'; $gapRouteUnknownRow.DetectedFormat = 'unknown'; $gapRouteUnknownRow.OriginalFilename = 'gap.bin'
    $gapRouteUnknown = [Dqix.Working.DqixAllFilesRoute]::Route($gapRouteUnknownRow)
    Assert 'Unreferenced gap rows keep the named no-panel reason instead of Generic inspector' (-not $gapRouteUnknown.HasViewer -and -not $gapRouteUnknown.IsGenericInspector -and $gapRouteUnknown.Reason -match 'Unknown entry')
    $refusedRouteRow = [Dqix.Working.DqixInventoryRow]::new()
    $refusedRouteRow.ResourceCategory = 'model'; $refusedRouteRow.DetectedFormat = 'BMD0'; $refusedRouteRow.OriginalFilename = 'x.nsbmd'
    $refusedRouteRow.IdentificationStatus = 'identified'; $refusedRouteRow.ParsingStatus = 'refused'; $refusedRouteRow.ParseMessage = 'bad header'
    $refusedRoute = [Dqix.Working.DqixAllFilesRoute]::Route($refusedRouteRow)
    Assert 'Refused route has no viewer and a short reason' (-not $refusedRoute.HasViewer -and $refusedRoute.Reason -match 'Refused entry')
    $categoryFontRow = [Dqix.Working.DqixInventoryRow]::new()
    $categoryFontRow.ResourceCategory = 'font'; $categoryFontRow.DetectedFormat = 'MES'; $categoryFontRow.OriginalFilename = 'f12H06Q.mes'
    $categoryFontRow.IdentificationStatus = 'identified'; $categoryFontRow.ParsingStatus = 'parsed'
    $categoryFont = [Dqix.Working.DqixAllFilesRoute]::Route($categoryFontRow)
    Assert 'Category font wins over a name without the word font and routes to Fonts' ($categoryFont.HasViewer -and $categoryFont.Viewer -eq 'Fonts')
    $categoryTextRow = [Dqix.Working.DqixInventoryRow]::new()
    $categoryTextRow.ResourceCategory = 'text'; $categoryTextRow.DetectedFormat = 'DQIX-text-table'; $categoryTextRow.OriginalFilename = 'f12H06Q.mes'
    $categoryTextRow.IdentificationStatus = 'identified'; $categoryTextRow.ParsingStatus = 'parsed'
    $categoryText = [Dqix.Working.DqixAllFilesRoute]::Route($categoryTextRow)
    Assert 'Category text keeps a .mes table in Text' ($categoryText.HasViewer -and $categoryText.Viewer -eq 'Text')
    Assert 'DqixFamilyMap names a font .mes as font' ([DqixResourceCatalog]::FamilyOf('data/data/pack/font.gp2!font12eventN.mes') -eq 'font')
    Assert 'DqixFamilyMap keeps a non-font .mes as text' ([DqixResourceCatalog]::FamilyOf('data/data/pack/font.gp2!f12H06Q.mes') -eq 'text')
    foreach ($refusedScript in @(@{Format='BMMP';File='D09M06.bmmp'}, @{Format='BMED';File='D04M02E1.bmed'})) {
        $refusedScriptRow = [Dqix.Working.DqixInventoryRow]::new()
        $refusedScriptRow.ResourceCategory = 'script'; $refusedScriptRow.DetectedFormat = $refusedScript.Format; $refusedScriptRow.OriginalFilename = $refusedScript.File
        $refusedScriptRow.IdentificationStatus = 'probable'; $refusedScriptRow.ParsingStatus = 'refused'; $refusedScriptRow.ParseMessage = 'refused: type byte is not LZ10.'
        $refusedScriptRoute = [Dqix.Working.DqixAllFilesRoute]::Route($refusedScriptRow)
        Assert ("Inventory-refused " + $refusedScript.Format + " still routes to Scripts") ($refusedScriptRoute.HasViewer -and $refusedScriptRoute.Viewer -eq 'Scripts')
    }
    $batsRouteRow = [Dqix.Working.DqixInventoryRow]::new()
    $batsRouteRow.ResourceCategory = 'unknown'; $batsRouteRow.DetectedFormat = 'LZ10'; $batsRouteRow.OriginalFilename = 'B00M0000.bats'
    $batsRouteRow.IdentificationStatus = 'unknown'; $batsRouteRow.ParsingStatus = 'validated'
    $batsRoute = [Dqix.Working.DqixAllFilesRoute]::Route($batsRouteRow)
    Assert 'Unknown .bats rows route to Scripts' ($batsRoute.HasViewer -and $batsRoute.Viewer -eq 'Scripts')
    foreach ($fontBankCase in @(
        @{ File='fi_s7.bin'; Bank='s7' }, @{ File='fd_s7.bin'; Bank='s7' },
        @{ File='fi_me.bin'; Bank='me' }, @{ File='fd_me.bin'; Bank='me' }
    )) {
        $fontBankRow = [Dqix.Working.DqixInventoryRow]::new()
        $fontBankRow.ResourceCategory = 'unknown'; $fontBankRow.DetectedFormat = 'unknown'; $fontBankRow.OriginalFilename = $fontBankCase.File
        $fontBankRow.OriginalPath = 'data/data/pack_lv5/' + $fontBankCase.File
        $fontBankRow.IdentificationStatus = 'unknown'; $fontBankRow.ParsingStatus = 'not-attempted'
        $fontBankRoute = [Dqix.Working.DqixAllFilesRoute]::Route($fontBankRow)
        Assert ("Prepared font bank " + $fontBankCase.File + " routes to Game fonts bank " + $fontBankCase.Bank) ($fontBankRoute.HasViewer -and $fontBankRoute.Viewer -eq 'Game fonts' -and [Dqix.Working.DqixAllFilesRoute]::GameFontBank($fontBankRow) -eq $fontBankCase.Bank)
    }
    $fontBankOutside = [Dqix.Working.DqixInventoryRow]::new()
    $fontBankOutside.ResourceCategory = 'unknown'; $fontBankOutside.DetectedFormat = 'unknown'; $fontBankOutside.OriginalFilename = 'fi_s7.bin'
    $fontBankOutside.OriginalPath = 'data/data/other/fi_s7.bin'
    $fontBankOutside.IdentificationStatus = 'unknown'; $fontBankOutside.ParsingStatus = 'not-attempted'
    $fontBankOutsideRoute = [Dqix.Working.DqixAllFilesRoute]::Route($fontBankOutside)
    Assert 'Same font bank leaf outside pack_lv5 opens Generic inspector with the named Unknown entry reason' ($fontBankOutsideRoute.HasViewer -and $fontBankOutsideRoute.Viewer -ceq 'Generic inspector' -and $fontBankOutsideRoute.Reason -match 'Unknown entry')
    foreach ($noViewerName in @('x.bin', 'x.spr.svn-base', 'rom.bin', 'F01flditem.bin.svn-base')) {
        $noViewerRow = [Dqix.Working.DqixInventoryRow]::new()
        $noViewerRow.ResourceCategory = 'unknown'; $noViewerRow.DetectedFormat = 'unknown'; $noViewerRow.OriginalFilename = $noViewerName
        $noViewerRow.IdentificationStatus = 'unknown'; $noViewerRow.ParsingStatus = 'not-attempted'
        $noViewerRoute = [Dqix.Working.DqixAllFilesRoute]::Route($noViewerRow)
        Assert ("Unknown non-gap " + $noViewerName + " opens Generic inspector with the Unknown entry reason") ($noViewerRoute.HasViewer -and $noViewerRoute.Viewer -ceq 'Generic inspector' -and $noViewerRoute.IsGenericInspector -and $noViewerRoute.Reason -match 'Unknown entry')
    }
    $tdataSectionRow = [Dqix.Working.DqixInventoryRow]::new()
    $tdataSectionRow.ResourceCategory = 'unknown'; $tdataSectionRow.DetectedFormat = 'unknown'; $tdataSectionRow.OriginalFilename = '0000.bin'
    $tdataSectionRow.OriginalPath = 'data/data/tmap/tdata.gp2!tdata_fr.pac!0000.bin'
    $tdataSectionRow.IdentificationStatus = 'unknown'; $tdataSectionRow.ParsingStatus = 'not-attempted'
    $tdataSectionRoute = [Dqix.Working.DqixAllFilesRoute]::Route($tdataSectionRow)
    Assert 'Tdata CountOffset .bin section row opens Generic inspector with the named tdata reason, not Unknown entry' ($tdataSectionRoute.HasViewer -and $tdataSectionRoute.Viewer -ceq 'Generic inspector' -and $tdataSectionRoute.IsGenericInspector -and $tdataSectionRoute.Reason -match 'tdata' -and $tdataSectionRoute.Reason -match 'CountOffset' -and $tdataSectionRoute.Reason -notmatch 'Unknown entry')
    $datRouteRow = [Dqix.Working.DqixInventoryRow]::new()
    $datRouteRow.ResourceCategory = 'script'; $datRouteRow.DetectedFormat = 'DAT'; $datRouteRow.OriginalFilename = 'p_500.dat'
    $datRouteRow.IdentificationStatus = 'probable'; $datRouteRow.ParsingStatus = 'parsed'
    $datRoute = [Dqix.Working.DqixAllFilesRoute]::Route($datRouteRow)
    Assert 'Script DAT rows route to Script DAT' ($datRoute.HasViewer -and $datRoute.Viewer -eq 'Script DAT')
    $refusedDatRow = [Dqix.Working.DqixInventoryRow]::new()
    $refusedDatRow.ResourceCategory = 'script'; $refusedDatRow.DetectedFormat = 'DAT'; $refusedDatRow.OriginalFilename = 'p_500.dat'
    $refusedDatRow.IdentificationStatus = 'probable'; $refusedDatRow.ParsingStatus = 'refused'; $refusedDatRow.ParseMessage = 'refused: type byte is not LZ10.'
    $refusedDatRoute = [Dqix.Working.DqixAllFilesRoute]::Route($refusedDatRow)
    Assert 'Refused p_50x.dat rows route to Script DAT before the generic refused-row check' ($refusedDatRoute.HasViewer -and $refusedDatRoute.Viewer -eq 'Script DAT')
    $refusedScreenRow = [Dqix.Working.DqixInventoryRow]::new()
    $refusedScreenRow.ResourceCategory = 'screen-layer'; $refusedScreenRow.DetectedFormat = 'LI5'; $refusedScreenRow.OriginalFilename = 'lay_iie.lia'
    $refusedScreenRow.IdentificationStatus = 'identified'; $refusedScreenRow.ParsingStatus = 'refused'; $refusedScreenRow.ParseMessage = 'refused: old probe'
    $refusedScreenRoute = [Dqix.Working.DqixAllFilesRoute]::Route($refusedScreenRow)
    Assert 'Refused screen-layer rows route to Screen layers before the generic refused-row check' ($refusedScreenRoute.HasViewer -and $refusedScreenRoute.Viewer -eq 'Screen layers')
    $refusedSoundRow = [Dqix.Working.DqixInventoryRow]::new()
    $refusedSoundRow.ResourceCategory = 'sound-defines'; $refusedSoundRow.DetectedFormat = 'SADL'; $refusedSoundRow.OriginalFilename = 'sound_data.sadl'
    $refusedSoundRow.IdentificationStatus = 'identified'; $refusedSoundRow.ParsingStatus = 'refused'; $refusedSoundRow.ParseMessage = 'refused: no #def header.'
    $refusedSoundRoute = [Dqix.Working.DqixAllFilesRoute]::Route($refusedSoundRow)
    Assert 'Refused sound-defines rows route to Sound defines so the panel shows the exact refusal' ($refusedSoundRoute.HasViewer -and $refusedSoundRoute.Viewer -eq 'Sound defines')
    foreach ($minimapCase in @(
        @{ Format='MBK'; File='C01M0000.MBK' }, @{ Format='MBK'; File='C01M0001.MBK' }, @{ Format='MAP'; File='C01M0000.MAP' }
    )) {
        $minimapRow = [Dqix.Working.DqixInventoryRow]::new()
        $minimapRow.ResourceCategory = 'minimap-manifest'; $minimapRow.DetectedFormat = $minimapCase.Format; $minimapRow.OriginalFilename = $minimapCase.File
        $minimapRow.OriginalPath = 'data/data/pack_lv5/minimap.gp2!' + $minimapCase.File
        $minimapRow.IdentificationStatus = 'identified'; $minimapRow.ParsingStatus = 'not-attempted'
        $minimapRoute = [Dqix.Working.DqixAllFilesRoute]::Route($minimapRow)
        Assert ("Minimap-manifest " + $minimapCase.Format + " row opens Generic inspector with the named reason") ($minimapRoute.HasViewer -and $minimapRoute.Viewer -ceq 'Generic inspector' -and $minimapRoute.IsGenericInspector -and $minimapRoute.Reason -ceq 'No viewer for minimap-manifest entries yet.')
    }
    $claimedPaths = @('data/data/bin/mapname.bin', 'data/data/prm/mons_dmy.bin', 'data/data/pack_lv5/minimap.gp2!shipMPos.bin')
    $claimedOk = $true
    foreach ($claimedPath in $claimedPaths) { if (-not [DqixLooseBinPreview]::Claimed($claimedPath)) { $claimedOk = $false } }
    Assert 'DqixLooseBinPreview.Claimed is true for the three proved paths only' ($claimedOk -and -not [DqixLooseBinPreview]::Claimed('data/data/event/ev01350.gp2!ev01350_en.bin') -and -not [DqixLooseBinPreview]::Claimed('data/data/event/ev01350.gp2!mapname.bin') -and -not [DqixLooseBinPreview]::Claimed('data/data/bin/mapname.bin.svn-base'))
    $placeholderRouteRow = [Dqix.Working.DqixInventoryRow]::new()
    $placeholderRouteRow.ResourceCategory = 'unknown'; $placeholderRouteRow.DetectedFormat = 'unknown'; $placeholderRouteRow.OriginalFilename = 'ev01350_en.bin'
    $placeholderRouteRow.OriginalPath = 'data/data/event/ev01350.gp2!ev01350_en.bin'
    $placeholderRouteRow.IdentificationStatus = 'unknown'; $placeholderRouteRow.ParsingStatus = 'not-attempted'
    $placeholderRoute = [Dqix.Working.DqixAllFilesRoute]::Route($placeholderRouteRow)
    Assert 'Event-localization placeholder .bin rows open Generic inspector, not Loose BIN' ($placeholderRoute.HasViewer -and $placeholderRoute.Viewer -ceq 'Generic inspector' -and $placeholderRoute.IsGenericInspector -and $placeholderRoute.Reason -match 'Unknown entry' -and $placeholderRoute.Viewer -ne 'Loose BIN')
    foreach ($genericGroupCase in @(
        @{ Category='code'; Format='ARM9'; File='arm9.bin'; Reason='No viewer for code entries yet.' },
        @{ Category='rom-region'; Format='header'; File='header.bin'; Reason='No viewer for rom-region entries yet.' }
    )) {
        $genericGroupRow = [Dqix.Working.DqixInventoryRow]::new()
        $genericGroupRow.ResourceCategory = $genericGroupCase.Category; $genericGroupRow.DetectedFormat = $genericGroupCase.Format; $genericGroupRow.OriginalFilename = $genericGroupCase.File
        $genericGroupRow.IdentificationStatus = 'identified'; $genericGroupRow.ParsingStatus = 'not-attempted'
        $genericGroupRoute = [Dqix.Working.DqixAllFilesRoute]::Route($genericGroupRow)
        Assert ("Group " + $genericGroupCase.Category + " rows open Generic inspector with the named reason") ($genericGroupRoute.HasViewer -and $genericGroupRoute.Viewer -ceq 'Generic inspector' -and $genericGroupRoute.IsGenericInspector -and $genericGroupRoute.Reason -ceq $genericGroupCase.Reason)
    }

    # SYNTHETIC-PROOF: coverage audit route check. Calls the real compiled DqixAllFilesRoute for
    # every family/format row in the coverage matrix and every family the inventory rules can emit.
    # It proves routing only: a viewer panel target for the route or an explicit named no-panel
    # reason. It does not open a viewer or prove that any viewer loads or previews an asset.
    $coverageMatrixPath = Join-Path $PSScriptRoot '..\docs\workbench\viewer-coverage-matrix-2026-12-16.csv'
    Assert 'Coverage audit matrix exists' (Test-Path -LiteralPath $coverageMatrixPath -PathType Leaf)
    $coverageRows = @(Import-Csv -LiteralPath $coverageMatrixPath)
    Assert 'Coverage audit matrix has family/format rows' ($coverageRows.Count -gt 0)
    $inventoryFamilies = New-Object 'System.Collections.Generic.SortedSet[string]' ([StringComparer]::Ordinal)
    foreach ($proof in [DqixCensusRules]::Proofs()) { [void]$inventoryFamilies.Add([string]$proof.Family) }
    $inventorySource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\DqixDesktop\Data\DqixUniversalInventory.cs'))
    foreach ($match in [regex]::Matches($inventorySource, 'ResourceCategory\s*=\s*"([^"]+)"')) {
        [void]$inventoryFamilies.Add($match.Groups[1].Value)
    }
    foreach ($match in [regex]::Matches($inventorySource, 'AddRegion\([^;\r\n]*\);')) {
        $quoted = [regex]::Matches($match.Value, '"([^"]*)"')
        if ($quoted.Count -ge 4) { [void]$inventoryFamilies.Add($quoted[3].Groups[1].Value) }
    }
    Assert 'Inventory family list derives from real inventory rules' ($inventoryFamilies.Count -ge 20)
    $matrixFamilies = @($coverageRows | ForEach-Object { ([string]$_.family).Trim().ToLowerInvariant() } | Sort-Object -Unique)
    $matrixFamilySet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($family in $matrixFamilies) { [void]$matrixFamilySet.Add($family) }
    $unknownMatrixFamilies = @($matrixFamilies | Where-Object { -not $inventoryFamilies.Contains($_) })
    Assert 'Coverage audit families are all in the inventory family list' ($unknownMatrixFamilies.Count -eq 0)
    function Get-CoverageRouteFilename([string]$Format) {
        switch ($Format.ToUpperInvariant()) {
            'GPC2' { return 'synthetic.gp2' }
            'GPC1' { return 'synthetic.gpc' }
            'MES' { return 'synthetic.mes' }
            'SPR' { return 'synthetic.spr' }
            'OBG' { return 'synthetic.obg' }
            'BMD0' { return 'synthetic.nsbmd' }
            default {
                $safe = ($Format -replace '[^A-Za-z0-9]', '')
                if ([string]::IsNullOrEmpty($safe)) { $safe = 'bin' }
                return 'synthetic.' + $safe.ToLowerInvariant()
            }
        }
    }
    function New-CoverageRouteRow([string]$Family, [string]$Format) {
        $row = [Dqix.Working.DqixInventoryRow]::new()
        $row.ResourceCategory = $Family
        $row.DetectedFormat = $Format
        $row.OriginalFilename = Get-CoverageRouteFilename $Format
        $row.IdentificationStatus = 'identified'
        $row.ParsingStatus = 'parsed'
        return $row
    }
    # Routing wave 2026-12-17 promotes these matrix no-viewer rows to hosted panels. The matrix
    # evidence file is refreshed at merge; pin the exact new route tag so a stale matrix row
    # cannot hide a missing route.
    $promotedRoutes = @{
        'data-table/NAT' = 'Data tables'
        'effect-table/BEFF' = 'Effect tables'
        'screen-layer/LI5' = 'Screen layers'
        'sound-defines/#def' = 'Sound defines'
        'sound-defines/SADL' = 'Sound defines'
        'script/DAT' = 'Script DAT'
    }
    function Test-CoverageRoute([string]$Family, [string]$Format, [string]$ViewerHost, [string]$Status) {
        $row = New-CoverageRouteRow $Family $Format
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($null -eq $route) { return [pscustomobject]@{ Ok = $false; Viewer = ''; Reason = 'null route'; Route = $null } }
        $promotedKey = $Family + '/' + $Format
        if ($promotedRoutes.ContainsKey($promotedKey)) {
            $wanted = [string]$promotedRoutes[$promotedKey]
            $ok = $route.HasViewer -and $route.Viewer -ceq $wanted
            return [pscustomobject]@{ Ok = $ok; Viewer = $route.Viewer; Reason = $route.Reason; Route = $route }
        }
        if ($route.HasViewer -and $route.IsGenericInspector) {
            $ok = $route.Reason.Length -gt 0 -and $route.Viewer -ceq 'Generic inspector'
            return [pscustomobject]@{ Ok = $ok; Viewer = $route.Viewer; Reason = $route.Reason; Route = $route }
        }
        if ($route.HasViewer) {
            $targetMatchesHost = [string]::IsNullOrWhiteSpace($ViewerHost) -or
                ($ViewerHost -match ('(?i)' + [regex]::Escape($route.Viewer))) -or
                ($route.Viewer -eq 'Models' -and $ViewerHost -match '(?i)Animations tab')
            $ok = $route.Viewer.Length -gt 0 -and $targetMatchesHost -and $Status -ne 'no-viewer'
            return [pscustomobject]@{ Ok = $ok; Viewer = $route.Viewer; Reason = $route.Reason; Route = $route }
        }
        $reason = [string]$route.Reason
        $familyWords = $Family -replace '-', ' '
        $formatWords = ($Format -replace '[^A-Za-z0-9]', ' ').Trim()
        $namesFamily = ($reason -match ('(?i)' + [regex]::Escape($Family))) -or
            ($reason -match ('(?i)' + [regex]::Escape($familyWords))) -or
            ($reason -match '(?i)Unknown entry') -or ($reason -match '(?i)data table') -or
            (-not [string]::IsNullOrEmpty($formatWords) -and $reason -match ('(?i)' + [regex]::Escape($formatWords)))
        $fallback = $reason -match ('(?i)^No viewer for .+ \(' + [regex]::Escape($Family) + '\) yet\.$')
        $ok = (-not [string]::IsNullOrWhiteSpace($reason)) -and $namesFamily -and (-not $fallback)
        return [pscustomobject]@{ Ok = $ok; Viewer = ''; Reason = $reason; Route = $route }
    }
    foreach ($coverageRow in $coverageRows) {
        $family = ([string]$coverageRow.family).Trim().ToLowerInvariant()
        $format = ([string]$coverageRow.format).Trim()
        $viewerHost = [string]$coverageRow.viewer_host
        $status = ([string]$coverageRow.status).Trim().ToLowerInvariant()
        $result = Test-CoverageRoute $family $format $viewerHost $status
        $detail = if ($result.Viewer) { 'viewer ' + $result.Viewer } else { 'reason ' + $result.Reason }
        Assert ("SYNTHETIC-PROOF route coverage: $family/$format has a real viewer target or named no-panel reason ($detail; routing only, not viewer loading)") $result.Ok
    }
    foreach ($family in $inventoryFamilies) {
        # A neutral format proves the category branch itself exists; a family that lost its
        # category route cannot hide behind a format fallback.
        $result = Test-CoverageRoute $family 'ZZZZ' '' 'partial'
        $detail = if ($result.Viewer) { 'viewer ' + $result.Viewer } else { 'reason ' + $result.Reason }
        Assert ("SYNTHETIC-PROOF inventory family category route: $family/ZZZZ has a real viewer target or named no-panel reason ($detail; routing only, not viewer loading)") $result.Ok
    }
    $unlisted = Test-CoverageRoute 'unlisted-family' 'ZZZZ' '' 'no-viewer'
    Assert 'SYNTHETIC-PROOF a new unlisted family fails closed instead of silently passing the route check' (-not $unlisted.Ok)
    Write-Host ("SYNTHETIC-PROOF: viewer coverage routing checked {0} matrix rows across {1} families and {2} inventory families through DqixAllFilesRoute; proves routing only, not viewer loading." -f $coverageRows.Count, $matrixFamilies.Count, $inventoryFamilies.Count)
    # ---- synthetic MES, static cell, collision selection and refreshed census proofs ----
    function New-NitroHeader([string]$Magic, [int]$FileSize, [int]$BlockCount) {
        $l = New-List
        Add-Ascii $l $Magic
        $l.Add([byte]0xFF); $l.Add([byte]0xFE); $l.Add([byte]0x00); $l.Add([byte]0x01)
        Add-U32 $l $FileSize
        Add-U16 $l 16
        Add-U16 $l $BlockCount
        return ,([byte[]]$l.ToArray())
    }
    function New-MesFixture([int]$Width, [int]$Height, [int]$Cell, [byte[]]$Keys, [object[]]$Records, [int]$PadBytes) {
        $l = New-List
        $recordBytes = [int][Math]::Ceiling(($Width * $Height) / 8.0)
        Add-U16 $l $recordBytes
        $l.Add([byte]$Width); $l.Add([byte]$Height); $l.Add([byte]$Cell); $l.Add([byte]0)
        $count = [int]($Keys.Length / 2)
        Add-U16 $l $count
        Add-U32 $l 16
        Add-U32 $l (16 + $Keys.Length)
        Add-Bytes $l $Keys
        foreach ($rec in $Records) { Add-Bytes $l ([byte[]]$rec) }
        for ($i = 0; $i -lt $PadBytes; $i++) { $l.Add([byte]0) }
        return ,([byte[]]$l.ToArray())
    }
    function New-Col2Fixture {
        $l = New-List
        Add-U32 $l 3; Add-U32 $l 0
        Add-U16 $l 0; Add-U16 $l 0; Add-U16 $l 0
        Add-U16 $l 100; Add-U16 $l 100; Add-U16 $l 100
        Add-U32 $l 1; Add-U16 $l 32; Add-U16 $l 0
        Add-U32 $l 1; Add-U32 $l 1
        Add-U32 $l 60; Add-U32 $l 88; Add-U32 $l 92; Add-U32 $l 94
        Add-U32 $l 0; Add-U32 $l 96
        # One triangle: (0,0,0), (100,0,0), (0,100,0), normal (0,0,4096).
        foreach ($v in @(0,0,0, 100,0,0, 0,100,0, 0,0,4096)) { Add-U16 $l $v }
        $l.Add([byte]0x10); $l.Add([byte]0x32); $l.Add([byte]0x54); $l.Add([byte]0x00)
        $l.Add([byte]1); $l.Add([byte]0); $l.Add([byte]0); $l.Add([byte]0)
        Add-U16 $l 0
        Add-U16 $l 0
        return ,([byte[]]$l.ToArray())
    }
    function New-NcerFixture {
        $cebk = New-List
        Add-U16 $cebk 1; Add-U16 $cebk 0; Add-U32 $cebk 24; Add-U32 $cebk 0
        Add-U32 $cebk 0; Add-U32 $cebk 0; Add-U32 $cebk 0
        Add-U16 $cebk 1; $cebk.Add([byte]0); $cebk.Add([byte]0); Add-U32 $cebk 0
        Add-U16 $cebk 0; Add-U16 $cebk 0; Add-U16 $cebk 0
        $blocks = New-List
        Add-Ascii $blocks 'KBEC'; Add-U32 $blocks (8 + $cebk.Count); Add-Bytes $blocks $cebk.ToArray()
        Add-Ascii $blocks 'LBAL'; Add-U32 $blocks 12; Add-U32 $blocks 0
        Add-Ascii $blocks 'TXEU'; Add-U32 $blocks 12; Add-U32 $blocks 0
        $all = New-List
        Add-Bytes $all (New-NitroHeader 'RECN' (16 + $blocks.Count) 3)
        Add-Bytes $all $blocks.ToArray()
        return ,([byte[]]$all.ToArray())
    }
    function New-NcgrFixture {
        $rahc = New-List
        Add-U16 $rahc 1; Add-U16 $rahc 1
        Add-U32 $rahc 3; Add-U32 $rahc 0x10; Add-U32 $rahc 0
        Add-U32 $rahc 32; Add-U32 $rahc 24
        $pixels = New-Object 'byte[]' 32
        $pixels[0] = 1
        Add-Bytes $rahc $pixels
        $blocks = New-List
        Add-Ascii $blocks 'RAHC'; Add-U32 $blocks (8 + $rahc.Count); Add-Bytes $blocks $rahc.ToArray()
        $all = New-List
        Add-Bytes $all (New-NitroHeader 'RGCN' (16 + $blocks.Count) 1)
        Add-Bytes $all $blocks.ToArray()
        return ,([byte[]]$all.ToArray())
    }
    function New-NclrFixture {
        $ttlp = New-List
        Add-U32 $ttlp 3; Add-U32 $ttlp 0; Add-U32 $ttlp 32; Add-U32 $ttlp 16
        Add-U16 $ttlp 0; Add-U16 $ttlp 0x001F
        for ($i = 2; $i -lt 16; $i++) { Add-U16 $ttlp 0 }
        $blocks = New-List
        Add-Ascii $blocks 'TTLP'; Add-U32 $blocks (8 + $ttlp.Count); Add-Bytes $blocks $ttlp.ToArray()
        $all = New-List
        Add-Bytes $all (New-NitroHeader 'RLCN' (16 + $blocks.Count) 1)
        Add-Bytes $all $blocks.ToArray()
        return ,([byte[]]$all.ToArray())
    }

    $rec0 = New-Object 'byte[]' 8
    $rec0[0] = 0x01
    $rec1 = New-Object 'byte[]' 8
    $rec1[0] = 0x80
    $mesKeys = [byte[]]@(0x81, 0x40, 0xCD, 0x97)
    $mesBytes = New-MesFixture 8 8 8 $mesKeys @($rec0, $rec1) 0
    $mesFont = [DqixMesFont]::Parse($mesBytes, 'synthetic.mes')
    Assert 'Synthetic MES header parses as 8x8 two-glyph table' ($mesFont.Width -eq 8 -and $mesFont.Height -eq 8 -and $mesFont.RecordBytes -eq 8 -and $mesFont.GlyphCount -eq 2 -and $mesFont.KeyOffset -eq 16 -and $mesFont.GlyphOffset -eq 20)
    Assert 'MES keeps raw keys and marks the strict-Shift-JIS failure raw-only' ($mesFont.Glyphs[0].RawKeyHex -eq '8140' -and $mesFont.Glyphs[0].KeyDecoded -and $mesFont.Glyphs[1].RawKeyHex -eq 'CD97' -and -not $mesFont.Glyphs[1].KeyDecoded -and $mesFont.UndecodableKeyCount -eq 1 -and $mesFont.DecodedKeyCount -eq 1)
    Assert 'MES reads LSB-first occupancy bits from stored glyph bytes' ($mesFont.Glyphs[0].Pixels[0] -and -not $mesFont.Glyphs[0].Pixels[7] -and $mesFont.Glyphs[0].SetPixelCount -eq 1 -and -not $mesFont.Glyphs[1].Pixels[0] -and $mesFont.Glyphs[1].Pixels[7] -and $mesFont.Glyphs[1].SetPixelCount -eq 1)
    $mesMetrics = $mesFont.MetricsText()
    Assert 'MES metrics name real fixed-cell sizes and raw-only keys, not game colors' ($mesMetrics -match 'MES 8x8 fixed cell' -and $mesMetrics -match '1 key\(s\) are raw-only hex' -and $mesMetrics -match 'Each glyph carries a 1-bit occupancy mask fixed at 8x8' -and $mesMetrics -match 'occupancy masks only' -and $mesMetrics -match 'NOT game colors')
    $mesBrowser = [DqixFontBrowser]::new($runRoot, $null)
    try {
        $mesOpen = $mesBrowser.OpenMes($mesBytes, 'synthetic.mes')
        Assert 'MES panel opens even when the sealed mask package is unavailable' (-not $mesBrowser.FontsAvailable -and $mesOpen.Length -gt 0)
        Assert 'MES panel shows stored metrics and a real glyph occupancy preview' ($mesBrowser.MesLoaded -and $mesBrowser.MesDisplay -eq 'synthetic.mes' -and $mesBrowser.MesMetricText -match '2 glyph\(s\)' -and $mesBrowser.MesGlyphCount -eq 2 -and $mesBrowser.MesSelectedGlyphIndex -eq 0 -and $mesBrowser.MesPreviewReady -and $null -ne $mesBrowser.MesCanvas.Image -and $mesBrowser.MesCanvas.Image.Width -eq 8 -and $mesBrowser.MesCanvas.Image.Height -eq 8)
        $mesBrowser.SelectMesGlyph(1)
        Assert 'MES glyph selection updates the preview and names the raw key' ($mesBrowser.MesSelectedGlyphIndex -eq 1 -and $mesBrowser.MesStatusText -match 'Glyph 1: key CD97' -and $mesBrowser.MesStatusText -match 'not strict Shift-JIS' -and $mesBrowser.MesStatusText -match 'Occupancy mask only')
        $emptyList = New-List
        Add-U16 $emptyList 18
        $emptyList.Add([byte]12); $emptyList.Add([byte]12); $emptyList.Add([byte]12); $emptyList.Add([byte]0)
        Add-U16 $emptyList 0; Add-U32 $emptyList 16; Add-U32 $emptyList 16
        for ($i = 0; $i -lt 20; $i++) { $emptyList.Add([byte]0) }
        $emptyBytes = [byte[]]$emptyList.ToArray()
        $emptyFont = [DqixMesFont]::Parse($emptyBytes, 'empty.mes')
        $emptyOpen = $mesBrowser.OpenMes($emptyBytes, 'empty.mes')
        Assert 'Zero-count MES stores no glyph masks and says so' ($emptyFont.GlyphCount -eq 0 -and $emptyFont.MetricsText() -match 'No glyph keys or glyph masks are stored in this file; no mask is claimed' -and $emptyOpen -match '0 glyph\(s\)' -and $mesBrowser.MesGlyphCount -eq 0 -and $mesBrowser.MesPreviewReady -and $null -eq $mesBrowser.MesCanvas.Image)
    } finally { $mesBrowser.Dispose() }
    $badRecordMes = [byte[]]$mesBytes.Clone()
    $badRecordMes[0] = 9
    $mesRefused = Refused 'MES refuses a record size that does not match the cell dimensions' { [DqixMesFont]::Parse($badRecordMes, 'bad.mes') } 'record size'
    $paddedMes = New-MesFixture 8 8 8 $mesKeys @($rec0, $rec1) 4
    $badPadMes = [byte[]]$paddedMes.Clone()
    $badPadMes[$badPadMes.Length - 1] = 1
    $padRefused = Refused 'MES refuses nonzero trailing padding' { [DqixMesFont]::Parse($badPadMes, 'bad-pad.mes') } 'trailing byte'
    $cutMes = New-Object 'byte[]' 18
    [Array]::Copy($mesBytes, 0, $cutMes, 0, 18)
    $cutRefused = Refused 'MES refuses a truncated file' { [DqixMesFont]::Parse($cutMes, 'cut.mes') } 'MES refused'

    $cellView = [DqixNitroCellView]::new()
    $cellBank = [DqixNitroResource]::Read((New-NcerFixture), 'synthetic.NCER')
    $cellTiles = [DqixGraphics]::ReadNcgr((New-NcgrFixture))
    $cellPalette = [DqixGraphics]::ReadNclr((New-NclrFixture))
    $cellView.Bind($cellBank, $cellTiles, $cellPalette)
    $cellShown = $cellView.ShowCell(0)
    $cellPicture = [DqixNitroCellView].GetField('picture', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($cellView)
    Assert 'Static cell path draws cell 0 without a NANR sequence and claims no timing' ($cellShown -and $cellView.IsStaticCell -and $cellView.CellIndex -eq 0 -and $cellView.Status -match 'Static cell 0 \(no NANR sequence in this package\)' -and $cellView.Status -match '8x8 pixel\(s\)' -and $cellView.Status -match 'No frame timing is claimed' -and $null -ne $cellPicture -and $cellPicture.Width -eq 8 -and $cellPicture.Height -eq 8 -and $cellPicture.GetPixel(0, 0).A -gt 0)
    $cellOutOfRange = $cellView.ShowCell(1)
    Assert 'Static cell path refuses a cell index outside the bank' (-not $cellOutOfRange -and $cellView.Failed -and $cellView.Status -match 'outside the 1 cell')

    $mapDir = Join-Path $runRoot 'maps'
    [void][IO.Directory]::CreateDirectory($mapDir)
    [IO.File]::WriteAllBytes((Join-Path $mapDir 'C01.amdj'), [byte[]]@(0))
    $mapOptions = [DqixModelOptions]::new()
    $mapOptions.Workspace = $runRoot
    $mapView = [DqixMapViewPanel]::new($mapOptions, $mapDir)
    $col2Bytes = New-Col2Fixture
    $collisionSelected = $mapView.SelectCollisionMember('C01', 'C01A0000.col2', $col2Bytes, 'synthetic!C01A0000.col2')
    Assert 'Maps 3D panel selects the exact .col2 row and parses it' ($collisionSelected -and $mapView.SelectedCollisionArea -eq 'C01' -and $mapView.SelectedCollisionMember -eq 'C01A0000.col2' -and $mapView.SelectedCollisionSource -eq 'synthetic!C01A0000.col2' -and $mapView.SelectedCollision -ne $null -and $mapView.SelectedCollision.TriangleCount -eq 1 -and $mapView.CollisionLayerVisible -and $mapView.StatusLine -match 'C01A0000\.col2' -and $mapView.StatusLine -match 'Exact \.col2 row selected in the 3D collision layer')
    $collisionImage = $mapView.SnapshotCollisionImage()
    Assert 'Collision selection renders a wireframe snapshot headlessly' ($null -ne $collisionImage -and $collisionImage.Width -ge 320 -and $collisionImage.Height -ge 240)
    if ($collisionImage -ne $null) { $collisionImage.Dispose() }
    $unknownCollision = $mapView.SelectCollisionMember('ZZZ', 'x.col2', $col2Bytes, 'synthetic')
    Assert 'Collision selection refuses an unknown area' (-not $unknownCollision)
    $mapView.ClearCollisionSelection()
    Assert 'Clearing collision selection removes the collision wireframe' ($mapView.SelectedCollision -eq $null -and -not $mapView.CollisionLayerVisible -and $null -eq $mapView.SnapshotCollisionImage())
    $mapView.Dispose()

    $proofMap = @{}
    foreach ($proof in [DqixCensusRules]::Proofs()) { $proofMap[$proof.Family] = $proof }
    $ledger = [DqixCapabilityLedger]::CreateDefault()
    $proofMismatch = @()
    foreach ($entry in $ledger.All()) {
        $p = $proofMap[$entry.Family]
        if ($p -eq $null -or $p.FilesProved -ne $entry.FilesProved -or $p.PreviewProved -ne $entry.PreviewProved -or $p.ExportProved -ne $entry.ExportProved) { $proofMismatch += $entry.Family }
    }
    Assert 'Every census proof count mirrors the capability ledger' ($proofMismatch.Count -eq 0)
    Assert 'Refreshed stale census counts match the audit evidence' ($proofMap['sprite'].FilesProved -eq 1526 -and $proofMap['sprite'].PreviewProved -eq 1441 -and $proofMap['texture'].FilesProved -eq 2226 -and $proofMap['model'].FilesProved -eq 13108 -and $proofMap['animation'].PreviewProved -eq 4822 -and $proofMap['text'].FilesProved -eq 23214 -and $proofMap['cell'].PreviewProved -eq 3 -and $proofMap['cell-animation'].ExportProved -eq 3 -and $proofMap['minimap'].PreviewProved -eq 268 -and $proofMap['collision'].PreviewProved -eq 1)

    # Open dispatch: page calls the shell handler; no handler gives the explicit no-panel message.
    $script:openedResourceId = ''
    $handler = [Func[Dqix.Working.DqixInventoryRow, string]]{
        param($row)
        $script:openedResourceId = $row.ResourceId
        return 'Models: page-test-dispatch'
    }
    $page.OpenHandler = $handler
    [void]$page.SelectRowById($flat.ResourceId)
    $openMessage = $page.OpenSelected()
    Assert 'OpenSelected calls the shell OpenHandler for a known row' ($script:openedResourceId -eq $flat.ResourceId -and $openMessage -eq 'Models: page-test-dispatch' -and $page.LastOpenMessage -eq 'Models: page-test-dispatch')
    $listControl = $page.Controls.Find('AllFilesList', $true)[0]
    [void]$page.SelectRowById($flat.ResourceId)
    $enterArgs = [Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)
    $onKeyDown = $listControl.GetType().GetMethod('OnKeyDown', [Reflection.BindingFlags]'Instance,NonPublic')
    $onKeyDown.Invoke($listControl, @($enterArgs))
    Assert 'Enter in the All Files list opens the selected row' ($script:openedResourceId -eq $flat.ResourceId -and $enterArgs.Handled -and $page.LastOpenMessage -eq 'Models: page-test-dispatch')
    $listControl.ClearSelected()
    $listControl.SelectedIndex = 0
    $listControl.SetSelected(1, $true)
    $multiSelected = @($page.SelectedRows())
    Assert 'Multi-selection keeps every selected row' ($multiSelected.Count -eq 2 -and $multiSelected[0].ResourceId -eq @($page.CurrentPageRows())[0].ResourceId -and $multiSelected[1].ResourceId -eq @($page.CurrentPageRows())[1].ResourceId)
    $listControl.ClearSelected()

    $stageDir = Join-Path $runRoot 'stage'
    $staged = $page.MaterializeRow($flat, $stageDir)
    Assert 'MaterializeRow writes the exact row bytes outside the workspace' ((Test-Path -LiteralPath $staged -PathType Leaf) -and ((Sha256-File $staged) -ieq $flat.SHA256) -and $staged.StartsWith($runRoot, [StringComparison]::OrdinalIgnoreCase))
    $page.OpenHandler = $null
    if ($samples.GapId -ne '') {
        $gapPanelRow = $page.Inventory.Find($samples.GapId)
        [void]$page.RevealRow($samples.GapId)
        $noPanel = $page.OpenRow($gapPanelRow)
        Assert 'No OpenHandler gives an explicit no-panel message for gap rows and details still work' ($noPanel -match 'No panel for this format yet' -and $page.LastOpenMessage -eq $noPanel -and $page.DetailsText.Contains('Open panel: ' + $noPanel) -and $page.CurrentRow.ResourceId -eq $samples.GapId)
    }
    if ($samples.UnknownId -ne '') {
        $unknownRow = $page.Inventory.Find($samples.UnknownId)
        [void]$page.RevealRow($samples.UnknownId)
        $genericNoHandler = $page.OpenRow($unknownRow)
        Assert 'No OpenHandler reports the Generic inspector route for a non-gap fallback row' ($genericNoHandler -match '^Generic inspector:' -and $page.LastOpenMessage -eq $genericNoHandler -and $page.DetailsText.Contains('Open panel: ' + $genericNoHandler))
        $inspector = [Dqix.Working.DqixGenericInspectorPanel]::new()
        try {
            $panelReason = [Dqix.Working.DqixAllFilesRoute]::UnknownEntryGenericReason
            $panelShown = $inspector.ShowRow($unknownRow, $Rom, $Workspace, $panelReason)
            $expectedHex = [DqixResourceAccess]::ReadHexRange($Rom, $unknownRow.ResourceId, 0, [Dqix.Working.DqixGenericInspectorPanel]::DefaultHexBytes)
            Assert 'Generic inspector panel shows row metadata, named reason and status' ($inspector.CurrentRow.ResourceId -eq $unknownRow.ResourceId -and $inspector.MetadataText.Contains('ResourceId: ' + $unknownRow.ResourceId) -and $inspector.MetadataText.Contains('SHA256: ' + $unknownRow.SHA256) -and $inspector.MetadataText.Contains('Named reason: ' + $panelReason) -and $panelShown -match '^Generic inspector:')
            Assert 'Generic inspector panel hex equals the shared read path with the 256-byte default' ($inspector.HexText -ceq $expectedHex -and ($inspector.HexLabelText -match 'Bytes 0x00000000' -or $inspector.HexLabelText -match ': empty') -and [Dqix.Working.DqixGenericInspectorPanel]::MaxHexBytes -eq [DqixResourceAccess]::MaxRangeBytes)
            $inspector.ShowBytes(0, [Dqix.Working.DqixGenericInspectorPanel]::MaxHexBytes + 1)
            Assert 'Generic inspector panel refuses a range above the 1 MiB cap' ($inspector.HexText -match '^Hex unavailable:' -and $inspector.HexText -match 'cap' -and $inspector.HexLabelText -eq 'No bytes read')
            $panelDir = Join-Path $runRoot 'generic-panel'
            $panelExtraction = $inspector.ExtractTo($panelDir)
            $panelFile = Join-Path $panelDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($unknownRow))
            Assert 'Generic inspector panel extracts raw original bytes hash-identical to the inventory' ($panelExtraction.Written -eq 1 -and @($panelExtraction.Failures).Count -eq 0 -and $null -ne $inspector.LastExtraction -and $inspector.LastExtraction.Written -eq 1 -and (Test-Path -LiteralPath $panelFile -PathType Leaf) -and (Sha256-File $panelFile) -ieq $unknownRow.SHA256)
        } finally { $inspector.Dispose() }
    }
    # Export order regression: selected rows and the exported output follow the current filtered, sorted view.
    $page.ResetFilters()
    $page.SetExtraction('workspace')
    $page.SetSort('Name A-Z')
    $orderRows = @($page.CurrentPageRows())
    Assert 'Export-order fixture has at least 3 visible workspace rows' ($orderRows.Count -ge 3)
    $orderList = $page.Controls.Find('AllFilesList', $true)[0]
    $orderList.ClearSelected()
    for ($i = $orderList.Items.Count - 1; $i -ge 0; $i--) { $orderList.SetSelected($i, $true) }
    $orderedSelection = @($page.SelectedRows())
    $viewOrderMatches = ($orderedSelection.Count -eq $orderRows.Count)
    if ($viewOrderMatches) { for ($i = 0; $i -lt $orderRows.Count; $i++) { if ($orderedSelection[$i].ResourceId -ne $orderRows[$i].ResourceId) { $viewOrderMatches = $false; break } } }
    Assert 'SelectedRows follows the filtered and sorted view, not click order' $viewOrderMatches
    $orderDir = Join-Path $runRoot 'export-order'
    $orderExport = $page.ExtractSelected($orderDir)
    Assert 'Export selected writes every visible selected row with no failures' ($orderExport.Written -eq $orderRows.Count -and @($orderExport.Failures).Count -eq 0)
    $orderManifest = @([IO.File]::ReadAllLines((Join-Path $orderDir 'extraction-manifest.txt')))
    $manifestOrderMatches = ($orderManifest.Count -eq $orderRows.Count)
    if ($manifestOrderMatches) { for ($i = 0; $i -lt $orderRows.Count; $i++) { if ($orderManifest[$i].IndexOf($orderRows[$i].ResourceId, [StringComparison]::Ordinal) -lt 0) { $manifestOrderMatches = $false; break } } }
    Assert 'Exported file manifest order matches the visible sort and filter order' $manifestOrderMatches
    $orderFilesOk = $true
    foreach ($row in $orderRows) {
        $target = Join-Path $orderDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($row))
        if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { $orderFilesOk = $false; break }
        if (-not ((Sha256-File $target) -ieq $row.SHA256)) { $orderFilesOk = $false; break }
    }
    Assert 'Exported folder holds each filtered row under its relative path with exact bytes' $orderFilesOk
    $orderList.ClearSelected()
    $page.ResetFilters()
    $page.SetSort('Inventory order')

    # Load progress, cancellation and stale-result guard regression.
    $slowForm = New-Object Windows.Forms.Form
    $slowForm.ShowInTaskbar = $false
    $slowForm.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $slowForm.Location = New-Object Drawing.Point(-20000, -20000)
    $slowForm.Size = New-Object Drawing.Size(1360, 900)
    $slowPage = [Dqix.Working.AllFilesPage]::new()
    $slowForm.Controls.Add($slowPage)
    [void]$slowForm.Handle
    [void]$slowPage.Handle
    [Windows.Forms.Application]::DoEvents()
    try {
        $slowPage.SetWorkspace($Workspace)
        $slowPage.SetInventoryPath($Inventory)
        $slowPage.SetRomPath($Rom)
        $slowPage.InventoryLoader = [AllFilesLoadTestHooks]::Loader
        [AllFilesLoadTestHooks]::Reset()
        Assert 'Load progress and Cancel controls are reported by the page contract' ($slowPage.ControlReport().Contains('AllFilesLoadProgress') -and $slowPage.ControlReport().Contains('AllFilesCancelLoad') -and ([Dqix.Working.AllFilesPage]::RequiredControls -contains 'AllFilesLoadProgress') -and ([Dqix.Working.AllFilesPage]::RequiredControls -contains 'AllFilesCancelLoad'))
        [AllFilesLoadTestHooks]::Slow = $true
        $slowPage.EnsureLoaded()
        $startWatch = [Diagnostics.Stopwatch]::StartNew()
        while (-not [AllFilesLoadTestHooks]::Started.Wait(0) -and $startWatch.ElapsedMilliseconds -lt 10000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        Assert 'Slow load starts on a worker and marks itself loading' ([AllFilesLoadTestHooks]::Started.Wait(0) -and $slowPage.IsLoading)
        [Windows.Forms.Application]::DoEvents()
        Assert 'Slow load shows the progress bar and Cancel button' ($slowPage.LoadProgressVisible -and $slowPage.CancelLoadVisible)
        $progressWatch = [Diagnostics.Stopwatch]::StartNew()
        while ($slowPage.StatusText.IndexOf('10 entries read', [StringComparison]::Ordinal) -lt 0 -and $progressWatch.ElapsedMilliseconds -lt 3000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        Assert 'Slow load reports entry progress in the status line' ($slowPage.StatusText -match '10 entries read')
        $slowPage.CancelLoad()
        Assert 'Cancel load says it is cancelling and disables the button' ($slowPage.StatusText -match 'cancelling the inventory load' -and -not (($slowPage.Controls.Find('AllFilesCancelLoad', $true))[0].Enabled))
        $cancelWatch = [Diagnostics.Stopwatch]::StartNew()
        while ($slowPage.IsLoading -and $cancelWatch.ElapsedMilliseconds -lt 10000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        Assert 'Cancel stops the load and clears its progress controls' (-not $slowPage.IsLoading -and -not $slowPage.IsLoaded -and -not $slowPage.LoadProgressVisible -and -not $slowPage.CancelLoadVisible)
        Assert 'Cancelled load says the page is ready to load again' ($slowPage.StatusText -match 'cancelled' -and $slowPage.StatusText -match 'ready to load again')
        [AllFilesLoadTestHooks]::Slow = $false
        $slowPage.EnsureLoaded()
        $reloadWatch = [Diagnostics.Stopwatch]::StartNew()
        while (-not $slowPage.IsLoaded -and $reloadWatch.ElapsedMilliseconds -lt 15000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        Assert 'Page reloads normally after a cancelled load' ($slowPage.IsLoaded -and $slowPage.TotalCount -eq $stats.Total -and -not $slowPage.LoadProgressVisible)

        $staleWs = Join-Path $runRoot 'stale-workspace'
        [void][IO.Directory]::CreateDirectory($staleWs)
        $invA = Join-Path $runRoot 'stale-a.json'
        $invB = Join-Path $runRoot 'stale-b.json'
        New-SmallInventory $invA 'probe:a' 'a.spr'
        New-SmallInventory $invB 'probe:b' 'b.spr'
        [AllFilesLoadTestHooks]::Reset()
        [AllFilesLoadTestHooks]::Slow = $true
        $slowPage.SetWorkspace($staleWs)
        $slowPage.SetInventoryPath($invA)
        $slowPage.EnsureLoaded()
        $staleWatch = [Diagnostics.Stopwatch]::StartNew()
        while (-not [AllFilesLoadTestHooks]::Started.Wait(0) -and $staleWatch.ElapsedMilliseconds -lt 10000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        Assert 'Stale-load fixture starts a slow first load' ([AllFilesLoadTestHooks]::Started.Wait(0) -and $slowPage.IsLoading)
        [AllFilesLoadTestHooks]::Slow = $false
        $slowPage.SetInventoryPath($invB)
        $slowPage.EnsureLoaded()
        $newerWatch = [Diagnostics.Stopwatch]::StartNew()
        while (-not $slowPage.IsLoaded -and $newerWatch.ElapsedMilliseconds -lt 10000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        Assert 'Newer load result is applied while the older load is still running' ($slowPage.IsLoaded -and $slowPage.TotalCount -eq 1 -and @($slowPage.CurrentPageRows())[0].ResourceId -eq 'probe:b')
        $beforeStatus = $slowPage.StatusText
        [AllFilesLoadTestHooks]::Gate.Set()
        $finishWatch = [Diagnostics.Stopwatch]::StartNew()
        while ($finishWatch.ElapsedMilliseconds -lt 400) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
        Assert 'Older load completion never replaces the newer result' ($slowPage.IsLoaded -and $slowPage.TotalCount -eq 1 -and @($slowPage.CurrentPageRows())[0].ResourceId -eq 'probe:b' -and $slowPage.StatusText -eq $beforeStatus)
        Assert 'Stale completion leaves the newer load controls hidden' (-not $slowPage.LoadProgressVisible -and -not $slowPage.CancelLoadVisible)

        $script:progressReported = 0
        $progressCallback = [Action[int]]{ param([int]$n) $script:progressReported = $n }
        $loadedDirect = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory, [Threading.CancellationToken]::None, $progressCallback)
        Assert 'Inventory loader reports progress with the final entry count' ($loadedDirect.Entries.Count -eq $stats.Total -and $script:progressReported -eq $stats.Total)
        $preCancelled = New-Object Threading.CancellationTokenSource
        $preCancelled.Cancel()
        $cancelThrown = $false
        try { [void][Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory, $preCancelled.Token, $null) } catch [OperationCanceledException] { $cancelThrown = $true } catch { if ($_.Exception.InnerException -is [OperationCanceledException]) { $cancelThrown = $true } }
        $preCancelled.Dispose()
        Assert 'Inventory loader stops on a cancelled token' $cancelThrown
    } finally {
        [AllFilesLoadTestHooks]::Reset()
        if ($slowPage -ne $null) { try { $slowPage.Dispose() } catch { } }
        if ($slowForm -ne $null) { try { $slowForm.Dispose() } catch { } }
    }

    $loadMilliseconds = $page.LoadMilliseconds
    $pageCount = $page.PageCount
    $pageSize = $page.PageSizeValue
} finally {
    if ($page -ne $null) { try { $page.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    try { if (Test-Path -LiteralPath $runRoot) { Remove-Item -LiteralPath $runRoot -Recurse -Force } } catch { }
}
# Production export dispatch: one route classifier for single and batch converted exports.
$dispatchRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-converted-dispatch-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($dispatchRoot)
$routeCases = @(
    @{ Family='text'; Format='DQIX-text-table'; File='x.dat'; Path='data/data/text/x.dat'; Converter='text-table' },
    @{ Family='text'; Format='NAT'; File='x.nat'; Path='data/data/text/x.nat'; Converter='nat-string' },
    @{ Family='text'; Format='MES'; File='x.mes'; Path='data/data/text/x.mes'; Converter='mes-sheet' },
    @{ Family='animation'; Format='BTA0'; File='x.nsbta'; Path='map/x.nsbta'; Converter='animation-clip' },
    @{ Family='texture-member'; Format='BCFG'; File='x.bcfg'; Path='pkg.gp2!x.bcfg'; Converter='bcfg-clips' },
    @{ Family='texture-member'; Format='BNSC'; File='x.bnsc'; Path='pkg.gp2!x.bnsc'; Converter='bnsc-screen' },
    @{ Family='texture-member'; Format='BNCG'; File='x.bncg'; Path='pkg.gp2!x.bncg'; Converter='bncg-tile' },
    @{ Family='texture-member'; Format='NCGR'; File='x.ncgr'; Path='pkg.gp2!x.ncgr'; Converter='ncgr-cells' },
    @{ Family='screen-layer'; Format='LI5'; File='lay.lia'; Path='data/lay.lia'; Converter='screen-layer' },
    @{ Family='code'; Format='overlay'; File='overlay_0000.bin'; Path='overlay/overlay_0000.bin'; Converter='code-array' },
    @{ Family='rom-region'; Format='banner'; File='banner'; Path='region/banner'; Converter='nds-banner' },
    @{ Family='unknown'; Format='unknown'; File='0004.bin'; Path='data/data/tmap/tdata.gp2!tdata_de.pac!0004.bin'; Converter='tdata-section' }
)
foreach ($routeCase in $routeCases) {
    $resolved = [DqixCovGapExports]::ResolveExportRoute($routeCase.Family, $routeCase.Format, $routeCase.File, $routeCase.Path)
    Assert ("Converted route " + $routeCase.Family + " " + $routeCase.Format + " resolves to " + $routeCase.Converter) ($resolved.Supported -and $resolved.Converter -eq $routeCase.Converter -and $resolved.OutputKind.Length -gt 0)
}
$tdataRefused = [DqixCovGapExports]::ResolveExportRoute('unknown', 'unknown', '0014.bin', 'data/data/tmap/tdata.gp2!tdata_de.pac!0014.bin')
Assert 'Unproved tdata section 14 is refused by the converted route with a reason' (-not $tdataRefused.Supported -and $tdataRefused.Reason -match 'no proved record layout')
$minimapRefused = [DqixCovGapExports]::ResolveExportRoute('minimap-manifest', 'MBK', 'C01M0000.MBK', 'minimap.gp2!C01M0000.MBK')
Assert 'Minimap manifest has no converted route (raw export stays available)' (-not $minimapRefused.Supported -and $minimapRefused.Reason -match 'No confirmed converted export route')
$codeBytes = [byte[]](1..20)
$codeFolder = Join-Path $dispatchRoot 'code-out'
$codeResult = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'overlay/overlay_0000.bin', 'code', 'overlay', 'overlay_0000.bin', $codeBytes, $null, $codeFolder, [Threading.CancellationToken]::None)
Assert 'Converted single export writes the converter file and provenance' ($codeResult.Status -eq 'pass' -and (Test-Path -LiteralPath (Join-Path $codeFolder 'member.c') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $codeFolder 'provenance.json') -PathType Leaf) -and (Get-Content -LiteralPath (Join-Path $codeFolder 'provenance.json') -Raw) -match 'overlay/overlay_0000.bin')
Assert 'Converted single export leaves no partial folder behind' (@(Get-ChildItem -LiteralPath $codeFolder -Force | Where-Object { $_.Name -like '.dqix-partial-*' }).Count -eq 0)
$nonEmptyResult = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'overlay/overlay_0000.bin', 'code', 'overlay', 'overlay_0000.bin', $codeBytes, $null, $codeFolder, [Threading.CancellationToken]::None)
Assert 'Converted single export refuses an existing non-empty destination' ($nonEmptyResult.Status -eq 'refused' -and $nonEmptyResult.Message -match 'already holds')
$protectedBase = Join-Path $dispatchRoot 'protected-base'
[void][IO.Directory]::CreateDirectory($protectedBase)
[DqixExportRules]::ProtectFolder($protectedBase)
$protectedFolder = Join-Path $protectedBase 'converted-protected-out'
$protectedResult = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'overlay/overlay_0000.bin', 'code', 'overlay', 'overlay_0000.bin', $codeBytes, $null, $protectedFolder, [Threading.CancellationToken]::None)
Assert 'Converted single export refuses a protected workspace destination' ($protectedResult.Status -eq 'refused' -and $protectedResult.Message -match 'protected location' -and -not (Test-Path -LiteralPath $protectedFolder))
$cancelledSource = New-Object Threading.CancellationTokenSource
$cancelledSource.Cancel()
$cancelledFolder = Join-Path $dispatchRoot 'cancel-out'
$cancelledResult = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'overlay/overlay_0000.bin', 'code', 'overlay', 'overlay_0000.bin', $codeBytes, $null, $cancelledFolder, $cancelledSource.Token)
$cancelledSource.Dispose()
Assert 'Converted export cancel leaves no folder or partial file' ($cancelledResult.Status -eq 'cancelled' -and -not (Test-Path -LiteralPath $cancelledFolder))
$refusedFolder = Join-Path $dispatchRoot 'refused-out'
$refusedRowResult = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'x.mbk', 'minimap-manifest', 'MBK', 'x.mbk', $codeBytes, $null, $refusedFolder, [Threading.CancellationToken]::None)
Assert 'Unsupported converted route writes nothing and explains why' ($refusedRowResult.Status -eq 'refused' -and $refusedRowResult.Message.Length -gt 0 -and -not (Test-Path -LiteralPath $refusedFolder))
$capabilityPage = [Dqix.Working.AllFilesPage]::new()
try {
    $capableCodeRow = [Dqix.Working.DqixInventoryRow]::new(); $capableCodeRow.ResourceCategory = 'code'; $capableCodeRow.DetectedFormat = 'overlay'; $capableCodeRow.OriginalFilename = 'overlay_0000.bin'; $capableCodeRow.OriginalPath = 'overlay/overlay_0000.bin'
    $incapableRow = [Dqix.Working.DqixInventoryRow]::new(); $incapableRow.ResourceCategory = 'minimap-manifest'; $incapableRow.DetectedFormat = 'MBK'; $incapableRow.OriginalFilename = 'C01M0000.MBK'; $incapableRow.OriginalPath = 'minimap.gp2!C01M0000.MBK'
    Assert 'All Files capability matches the reachable converted route' ($capabilityPage.CanExportConverted($capableCodeRow) -and -not $capabilityPage.CanExportConverted($incapableRow) -and $capabilityPage.ConvertedExportRoute($capableCodeRow).Converter -eq 'code-array')
} finally { $capabilityPage.Dispose() }
try { if (Test-Path -LiteralPath $dispatchRoot) { Remove-Item -LiteralPath $dispatchRoot -Recurse -Force } } catch { }

Write-Host ("PASS: {0} checks. Mode: {1}." -f $checks.Count, $(if ($synthetic) { 'synthetic gate fixture' } else { 'real data' }))
Write-Host ("Counts: total={0} unknown={1} wrapper-only={2} refused={3}; category(model)={4} format(NARC)={5} ext(.nsbmd)={6} container(ROM)={7} status(unknown)={8} extraction(workspace)={9} search(nsbmd)={10} combined(model+.nsbmd)={11}; CountOffset containers={12} children={13}." -f $stats.Total, $stats.Unknown, $stats.WrapperOnly, $stats.Refused, $stats.CategoryModel, $stats.FormatNARC, $stats.ExtensionNsbmd, $stats.ContainerROM, $stats.StatusUnknown, $stats.ExtractionWorkspace, $stats.SearchNsbmd, $stats.ModelNsbmd, $stats.CountOffsetContainers, $stats.CountOffsetChildren)
Write-Host ("Measurements: load={0}ms pageCount={1} pageRows={2} totalElapsed={3}ms." -f $loadMilliseconds, $pageCount, $pageSize, $watch.ElapsedMilliseconds)
