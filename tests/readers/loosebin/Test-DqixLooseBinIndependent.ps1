# Independent Agent 4 review check for the loose unresolved BIN wave.
# Read-only over the accepted workspace, canonical inventory, run3 inventory and reviewed tree.
# Checks the 253-row census, raw decodes for the 3 proved layouts, all 250 event-localization
# placeholder refusals, Claimed gating, panel controls and PNG export. Writes only under -TestRoot.
# Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$Run3Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-universal\inventory-run3\universal-inventory.json'),
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-loosebin-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
if (!(Test-Path -LiteralPath $Run3Inventory -PathType Leaf)) { throw "Run3 inventory not found: $Run3Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
$docPath = Join-Path $Root 'docs\workbench\loose-bin-2026-12-17.md'
if (!(Test-Path -LiteralPath $docPath -PathType Leaf)) { throw "Loose BIN doc not found under Root: $docPath" }
$expectedInventorySha = '7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802'

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Get-U16([byte[]]$B, [int]$At) { return ([int]$B[$At] -bor ([int]$B[$At + 1] -shl 8)) }
function Get-S16([byte[]]$B, [int]$At) { $v = Get-U16 $B $At; if ($v -ge 32768) { return $v - 65536 }; return $v }
function Get-U32([byte[]]$B, [int]$At) { return ([uint32]$B[$At] -bor ([uint32]$B[$At + 1] -shl 8) -bor ([uint32]$B[$At + 2] -shl 16) -bor ([uint32]$B[$At + 3] -shl 24)) }
function Hex-Offset([int]$V) { return '0x' + $V.ToString('X4', [Globalization.CultureInfo]::InvariantCulture) }
function Hex-Head([byte[]]$B, [int]$N) {
    $n = [Math]::Min($N, $B.Length)
    return ([BitConverter]::ToString($B, 0, $n)).Replace('-', ' ')
}
function IntStr([int]$V) { return $V.ToString([Globalization.CultureInfo]::InvariantCulture) }
function U32Str([uint32]$V) { return $V.ToString([Globalization.CultureInfo]::InvariantCulture) }
function Is-BinRow($Row) {
    $p = [string]$Row.OriginalPath
    $f = [string]$Row.OriginalFilename
    return ($p.EndsWith('.bin', [StringComparison]::OrdinalIgnoreCase) -or $f.EndsWith('.bin', [StringComparison]::OrdinalIgnoreCase))
}
function Get-PanelControl($Parent, [string]$Name) {
    foreach ($c in $Parent.Controls) {
        if ([string]$c.Name -eq $Name) { return $c }
        $found = Get-PanelControl $c $Name
        if ($null -ne $found) { return $found }
    }
    return $null
}

Assert 'canonical inventory SHA-256 matches the acceptance hash' ((Get-Sha256File $Inventory) -eq $expectedInventorySha)
Assert 'loose BIN doc exists and names the Wave 6 record' ([IO.File]::ReadAllText($docPath).Contains('# Loose unresolved `.bin` rows') -and [IO.File]::ReadAllText($docPath).Contains('Agent 2, Wave 6'))

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('DqixLooseBinPreview' -as [type]) -or $null -eq ('DqixLooseBinPreviewPanel' -as [type]) -or
    $null -eq ('DqixArchiveView' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or
    $null -eq ('Dqix.Working.DqixUniversalInventoryJson' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    Push-Location $Root
    try { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    finally { Pop-Location }
}
if ($null -eq ('DqixLooseBinPreview' -as [type]) -or $null -eq ('DqixLooseBinPreviewPanel' -as [type]) -or
    $null -eq ('DqixArchiveView' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or
    $null -eq ('Dqix.Working.DqixUniversalInventoryJson' -as [type])) {
    throw 'The reviewed loose BIN, archive, route and inventory types did not compile from the checked tree.'
}

# ---- Census: 257 run3 unknown .bin minus 4 Agent 1 font banks = 253; canonical 342 minus 85 tdata. ----
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$run3 = [Dqix.Working.DqixUniversalInventoryJson]::Load($Run3Inventory)
Assert 'canonical and run3 inventories load with their expected entry counts' ($inv.Entries.Count -eq 104031 -and $run3.Entries.Count -eq 103946 -and $inv.Kind -eq 'dqix-universal-resource-inventory' -and $run3.Kind -eq 'dqix-universal-resource-inventory')

$canonicalBins = New-Object 'System.Collections.Generic.List[object]'
$run3Bins = New-Object 'System.Collections.Generic.List[object]'
foreach ($r in $inv.Entries) { if ([string]$r.ResourceCategory -ieq 'unknown' -and (Is-BinRow $r)) { $canonicalBins.Add($r) } }
foreach ($r in $run3.Entries) { if ([string]$r.ResourceCategory -ieq 'unknown' -and (Is-BinRow $r)) { $run3Bins.Add($r) } }
Assert 'canonical inventory has 342 unknown .bin rows' ($canonicalBins.Count -eq 342)
Assert 'run3 inventory has 257 unknown .bin rows' ($run3Bins.Count -eq 257)

$canonicalSet = @{}
foreach ($r in $canonicalBins) { $canonicalSet[[string]$r.OriginalPath] = $r }
$run3Set = @{}
foreach ($r in $run3Bins) { $run3Set[[string]$r.OriginalPath] = $r }
$onlyCanonical = @($canonicalSet.Keys | Where-Object { -not $run3Set.ContainsKey($_) })
$onlyRun3 = @($run3Set.Keys | Where-Object { -not $canonicalSet.ContainsKey($_) })
$onlyCanonicalTdata = @($onlyCanonical | Where-Object { $_ -match '^data/data/tmap/tdata\.gp2!tdata_(de|en|es|fr|it)\.pac!\d{4}\.bin$' })
Assert 'canonical has only 85 extra unknown .bin rows, all tdata CountOffset descendants' ($onlyCanonical.Count -eq 85 -and $onlyCanonicalTdata.Count -eq 85 -and $onlyRun3.Count -eq 0)

$fontSizes = @{
    'data/data/pack_lv5/fd_me.bin' = 2416; 'data/data/pack_lv5/fd_s7.bin' = 1984;
    'data/data/pack_lv5/fi_me.bin' = 3473; 'data/data/pack_lv5/fi_s7.bin' = 3128
}
$fontFound = 0
foreach ($path in $fontSizes.Keys) {
    if ($run3Set.ContainsKey($path) -and [int]$run3Set[$path].Size -eq $fontSizes[$path]) { $fontFound++ }
}
Assert 'run3 has the 4 Agent 1 font banks with their recorded sizes' ($fontFound -eq 4)
$run3InScope = @($run3Bins | Where-Object { -not $fontSizes.ContainsKey([string]$_.OriginalPath) })
Assert 'run3 257 minus 4 font banks gives 253 in-scope rows' ($run3InScope.Count -eq 253)

$layoutSizes = @{
    'data/data/bin/mapname.bin' = @{ Size = 8771; Sha = '9d15e0df53039a1dbfe1e622b6501857c107521b9743a4bfccce850a214bffd1' };
    'data/data/prm/mons_dmy.bin' = @{ Size = 1316; Sha = 'd6d8e8ac9f3775ca0953b31924baec72ef89be446433ae2785b4ea4716587ec9' };
    'data/data/pack_lv5/minimap.gp2!shipMPos.bin' = @{ Size = 1430; Sha = '0c128039019a9dc418513fd5f62d7b7a83687fa1b661998cbdc884cc98c2f4a4' }
}
$placeholderSha = 'a02c7a228ec02a8b994a3d4d34df006dfa47f8f70c8c496f1ed833030d7d2966'
$placeholderBytes = [byte[]]@(0,0,0,0,0x10,0,0,0,0,0,0,0,0,0,0,0)
$layoutRows = @{}
$placeholderRows = New-Object 'System.Collections.Generic.List[object]'
$inScopeBad = 0
foreach ($r in $run3InScope) {
    $p = [string]$r.OriginalPath
    if ($layoutSizes.ContainsKey($p)) {
        $layoutRows[$p] = $r
        if ([int]$r.Size -ne $layoutSizes[$p].Size -or ([string]$r.SHA256).ToLowerInvariant() -ne $layoutSizes[$p].Sha) { $inScopeBad++ }
    } elseif (([string]$r.SHA256).ToLowerInvariant() -eq $placeholderSha -and [int]$r.Size -eq 16) {
        $placeholderRows.Add($r)
    } else { $inScopeBad++ }
}
Assert '253 in-scope rows are exactly 3 proved layouts plus 250 identical 16-byte placeholders' ($layoutRows.Count -eq 3 -and $placeholderRows.Count -eq 250 -and $inScopeBad -eq 0)
$pkgMembers = @{}
foreach ($r in $placeholderRows) {
    $p = [string]$r.OriginalPath
    $cut = $p.LastIndexOf('!')
    $pkg = $p.Substring(0, $cut)
    if (-not $pkgMembers.ContainsKey($pkg)) { $pkgMembers[$pkg] = New-Object 'System.Collections.Generic.List[object]' }
    $pkgMembers[$pkg].Add($r)
}
$pkgDirs = @{}
foreach ($pkg in $pkgMembers.Keys) {
    $dir = $pkg.Substring(0, $pkg.LastIndexOf('/'))
    $pkgDirs[$dir] = 1 + [int]$pkgDirs[$dir]
}
Assert '250 placeholders sit in 50 packages: event 33, evspt_lv5 16, event_lv5 1, five bins each' ($pkgMembers.Count -eq 50 -and [int]$pkgDirs['data/data/event'] -eq 33 -and [int]$pkgDirs['data/data/evspt_lv5'] -eq 16 -and [int]$pkgDirs['data/data/event_lv5'] -eq 1 -and @($pkgMembers.Values | Where-Object { $_.Count -ne 5 }).Count -eq 0)
$packageMembersTotal = 0; $looseMembersTotal = 0
foreach ($r in $run3InScope) { if (([string]$r.OriginalPath).Contains('!')) { $packageMembersTotal++ } else { $looseMembersTotal++ } }
Assert '253 rows are 251 package members and 2 loose ROM files' ($packageMembersTotal -eq 251 -and $looseMembersTotal -eq 2)

# ---- Claimed gating over every unknown .bin row, and no viewer claim for placeholders. ----
$claimedTrue = @()
$claimedFalseRows = 0
$unclaimedLooseRoute = 0
foreach ($r in $canonicalBins) {
    $path = [string]$r.OriginalPath
    $claimed = [DqixLooseBinPreview]::Claimed($path)
    if ($claimed) { $claimedTrue += $path } else { $claimedFalseRows++ }
    $route = [Dqix.Working.DqixAllFilesRoute]::Route($r)
    if (-not $claimed -and $route.HasViewer -and $route.Viewer -eq 'Loose BIN') { $unclaimedLooseRoute++ }
}
$claimedSorted = @($claimedTrue | Sort-Object) -join ','
Assert 'Claimed is true only for the 3 proved census paths' (@($claimedTrue).Count -eq 3 -and $claimedSorted -eq 'data/data/bin/mapname.bin,data/data/pack_lv5/minimap.gp2!shipMPos.bin,data/data/prm/mons_dmy.bin')
Assert 'Claimed is false for the other 339 unknown .bin rows, including fonts, tdata and placeholders' ($claimedFalseRows -eq 339 -and -not [DqixLooseBinPreview]::Claimed('data/data/event/ev01350.gp2!ev01350_en.bin') -and -not [DqixLooseBinPreview]::Claimed('data/data/pack_lv5/fi_s7.bin') -and -not [DqixLooseBinPreview]::Claimed('data/data/tmap/tdata.gp2!tdata_fr.pac!0000.bin'))
Assert 'no unclaimed unresolved .bin row routes to Loose BIN' ($unclaimedLooseRoute -eq 0)

# ---- Real raw bytes and proven layouts. ----
$mapPath = Join-Path $unpacked 'data\data\bin\mapname.bin'
$monsPath = Join-Path $unpacked 'data\data\prm\mons_dmy.bin'
$monBtlPath = Join-Path $unpacked 'data\data\prm\mon_btldata.nat'
$minimapPath = Join-Path $unpacked 'data\data\pack_lv5\minimap.gp2'
foreach ($path in @($mapPath, $monsPath, $monBtlPath, $minimapPath)) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Real input missing: $path" }
}
[byte[]]$mapBytes = [IO.File]::ReadAllBytes($mapPath)
[byte[]]$monsBytes = [IO.File]::ReadAllBytes($monsPath)
[byte[]]$monBtlBytes = [IO.File]::ReadAllBytes($monBtlPath)
$mapSha = Get-Sha256Bytes $mapBytes
$monsSha = Get-Sha256Bytes $monsBytes
Assert 'mapname.bin real size, SHA-256 and head match the doc' ($mapBytes.Length -eq 8771 -and $mapSha -eq $layoutSizes['data/data/bin/mapname.bin'].Sha -and (Hex-Head $mapBytes 16) -eq '01 00 08 00 0E 00 83 66 83 6F 83 62 83 4F 83 74')
Assert 'mons_dmy.bin real size, SHA-256 and head match the doc' ($monsBytes.Length -eq 1316 -and $monsSha -eq $layoutSizes['data/data/prm/mons_dmy.bin'].Sha -and (Hex-Head $monsBytes 16) -eq 'B6 01 01 00 02 00 03 00 04 00 05 00 06 00 07 00')

$mmBytes = [IO.File]::ReadAllBytes($minimapPath)
$mmView = [DqixArchiveView]::Read($mmBytes, 'data/data/pack_lv5/minimap.gp2')
Assert 'minimap.gp2 is GPC2 with 568 members and the recorded extension breakdown' ($mmView.Kind -eq 'GPC2' -and $mmView.MemberList.Count -eq 568)
$mmExt = @{}
foreach ($m in $mmView.MemberList) {
    $ext = [IO.Path]::GetExtension([string]$m.Name).ToLowerInvariant()
    $mmExt[$ext] = 1 + [int]$mmExt[$ext]
}
Assert 'minimap.gp2 has 283 bmmp, 268 obg, 6 bncl, 6 bncg, 2 mbk, 1 bnsc, 1 map, 1 bin' ([int]$mmExt['.bmmp'] -eq 283 -and [int]$mmExt['.obg'] -eq 268 -and [int]$mmExt['.bncl'] -eq 6 -and [int]$mmExt['.bncg'] -eq 6 -and [int]$mmExt['.mbk'] -eq 2 -and [int]$mmExt['.bnsc'] -eq 1 -and [int]$mmExt['.map'] -eq 1 -and [int]$mmExt['.bin'] -eq 1)
$shipMember = $null
foreach ($m in $mmView.MemberList) { if ([string]$m.Name -ieq 'shipMPos.bin') { $shipMember = $m; break } }
Assert 'shipMPos.bin member resolves from minimap.gp2' ($null -ne $shipMember)
[byte[]]$shipBytes = [byte[]]$shipMember.Data
$shipSha = Get-Sha256Bytes $shipBytes
Assert 'shipMPos.bin real size, SHA-256 and head match the doc' ($shipBytes.Length -eq 1430 -and $shipSha -eq $layoutSizes['data/data/pack_lv5/minimap.gp2!shipMPos.bin'].Sha -and (Hex-Head $shipBytes 4) -eq 'CC 00 22 4E')

# Indepedent mapname parser and row comparison.
$sjis = [Text.Encoding]::GetEncoding(932)
$mapExpected = New-Object 'System.Collections.Generic.List[object]'
$at = 0; $idx = 0; $minText = 99999; $maxText = 0; $minW0 = 99999; $maxW0 = -1
$word2Bad = 0; $sjisBad = 0; $mapNul = 0
$uniqueW0 = @{}
while ($at -lt $mapBytes.Length) {
    if ($at + 6 -gt $mapBytes.Length) { throw "FAIL: raw mapname header runs past the member at $at" }
    $w0 = Get-U16 $mapBytes $at; $w2 = Get-U16 $mapBytes ($at + 2); $len = Get-U16 $mapBytes ($at + 4)
    if ($w2 -ne 8 -or $len -le 0 -or ($at + 6 + $len) -gt $mapBytes.Length) { throw "FAIL: raw mapname record $idx does not close (at=$at w2=$w2 len=$len)" }
    if ($len -lt $minText) { $minText = $len }
    if ($len -gt $maxText) { $maxText = $len }
    if ($w0 -lt $minW0) { $minW0 = $w0 }
    if ($w0 -gt $maxW0) { $maxW0 = $w0 }
    $uniqueW0[$w0] = 1
    [byte[]]$slice = New-Object byte[] $len
    [Array]::Copy($mapBytes, $at + 6, $slice, 0, $len)
    for ($k = 0; $k -lt $len; $k++) { if ($slice[$k] -eq 0) { $mapNul++ } }
    $text = $sjis.GetString($slice)
    $back = $sjis.GetBytes($text)
    if ($back.Length -ne $len) { $sjisBad++ } else { for ($k = 0; $k -lt $len; $k++) { if ($back[$k] -ne $slice[$k]) { $sjisBad++; break } } }
    $mapExpected.Add([string[]]@((IntStr $idx), (Hex-Offset $at), (IntStr $w0), (IntStr $w2), (IntStr $len), $text))
    $at += 6 + $len
    $idx++
}
Assert 'raw mapname closes at 8,771 bytes with 463 records, 461 unique word_0 in 1..20207 and text length 2..33' ($at -eq 8771 -and $idx -eq 463 -and $uniqueW0.Count -eq 461 -and $minW0 -eq 1 -and $maxW0 -eq 20207 -and $minText -eq 2 -and $maxText -eq 33 -and $word2Bad -eq 0 -and $sjisBad -eq 0 -and $mapNul -eq 0)
$rec0Codes = ([int[]][char[]]$mapExpected[0][5]) -join ','
Assert 'raw mapname record 0 is word_0=1 and text has the seven expected Shift-JIS codepoints' ($mapExpected[0][2] -eq '1' -and $rec0Codes -eq '12487,12496,12483,12464,12501,12525,12450')

$pMap = [DqixLooseBinPreview]::Read($mapBytes, 'data/data/bin/mapname.bin')
Assert 'mapname preview parses 463 records with six raw columns and exact provenance' ($pMap.Status -eq 'ok' -and $pMap.Family -eq 'loose-bin' -and $pMap.Kind -eq 'mapname.bin' -and $pMap.Records -eq 463 -and $pMap.Rows.Count -eq 463 -and $pMap.StoredLength -eq 8771 -and $pMap.DecodedLength -eq 8771 -and $pMap.SourceSHA256 -eq $mapSha -and (($pMap.Columns -join ',') -ceq 'record_index,offset,word_0,word_2,byte_length,text') -and $pMap.ColumnWidths.Count -eq 6 -and @($pMap.ColumnWidths | Where-Object { $_ -le 0 }).Count -eq 0)
$mapCellBad = 0; $mapCells = 0
for ($r = 0; $r -lt $mapExpected.Count; $r++) {
    for ($c = 0; $c -lt 6; $c++) { $mapCells++; if ($pMap.Rows[$r][$c] -cne $mapExpected[$r][$c]) { $mapCellBad++ } }
}
Assert 'all 463 x 6 mapname preview cells match the independent raw decode' ($mapCells -eq 2778 -and $mapCellBad -eq 0)
Assert 'mapname layout, note and describe record ROM proof and limits' ($pMap.Layout -match 'repeated u16 word_0' -and $pMap.Note -match 'ROM-proved' -and $pMap.Note -match '463 records' -and $pMap.Note -match 'strict Shift-JIS' -and $pMap.Note -match 'not proved' -and $pMap.Note -match 'DQ9Recompiled' -and $pMap.Note -match 'dqix-enhanced' -and $pMap.Note -match 'does not match' -and $pMap.Describe() -match 'Loose BIN mapname\.bin: 463 record\(s\)')

# Independent mons_dmy parser, mon_btldata cross-check and row comparison.
$monsCount = Get-U16 $monsBytes 0
$monsExpected = New-Object 'System.Collections.Generic.List[object]'
$b2Min = 999; $b2Max = -1; $b2ModBad = 0; $btlMatches = 0
$btlCount = Get-U32 $monBtlBytes 0
Assert 'mon_btldata.nat has count 438 and closes at 57,820 bytes' (($btlCount -band 0xFFF) -eq 438 -and $monBtlBytes.Length -eq 4 + 132 * 438 -and $monsCount -eq 438 -and $monsBytes.Length -eq 2 + 3 * 438)
for ($i = 0; $i -lt $monsCount; $i++) {
    $num = Get-U16 $monsBytes (2 + 2 * $i)
    $value = [int]$monsBytes[2 + 2 * $monsCount + $i]
    if ($value -lt $b2Min) { $b2Min = $value }
    if ($value -gt $b2Max) { $b2Max = $value }
    if (($value % 4) -ne 0) { $b2ModBad++ }
    $btlNum = (Get-U16 $monBtlBytes (4 + 132 * $i)) -band 0xFFF
    if ($btlNum -eq $num) { $btlMatches++ }
    $monsExpected.Add([string[]]@((IntStr $i), (Hex-Offset (2 + 2 * $i)), (IntStr $num), (IntStr $value)))
}
Assert 'mons_dmy raw count 438: 438 u16 values match mon_btldata low 12 bits and u8 values are 8..40 multiples of 4' ($b2Min -eq 8 -and $b2Max -eq 40 -and $b2ModBad -eq 0 -and $btlMatches -eq 438)
$pMons = [DqixLooseBinPreview]::Read($monsBytes, 'data/data/prm/mons_dmy.bin')
Assert 'mons_dmy preview parses 438 paired rows with four raw columns and exact provenance' ($pMons.Status -eq 'ok' -and $pMons.Kind -eq 'mons_dmy.bin' -and $pMons.Records -eq 438 -and $pMons.Rows.Count -eq 438 -and $pMons.StoredLength -eq 1316 -and $pMons.SourceSHA256 -eq $monsSha -and (($pMons.Columns -join ',') -ceq 'record_index,number_offset,monster_number,byte_value') -and $pMons.ColumnWidths.Count -eq 4 -and @($pMons.ColumnWidths | Where-Object { $_ -le 0 }).Count -eq 0)
$monsCellBad = 0; $monsCells = 0
for ($r = 0; $r -lt $monsExpected.Count; $r++) {
    for ($c = 0; $c -lt 4; $c++) { $monsCells++; if ($pMons.Rows[$r][$c] -cne $monsExpected[$r][$c]) { $monsCellBad++ } }
}
Assert 'all 438 x 4 mons_dmy preview cells match the independent raw decode' ($monsCells -eq 1752 -and $monsCellBad -eq 0)
Assert 'mons_dmy layout, note and describe record 438 and mon_btldata evidence' ($pMons.Layout -match 'u16 count, then count x u16 monster_number, then count x u8 byte_value' -and $pMons.Note -match 'ROM-proved' -and $pMons.Note -match '438' -and $pMons.Note -match 'mon_btldata\.nat' -and $pMons.Note -match 'meaning is not proved' -and $pMons.Describe() -match 'Loose BIN mons_dmy\.bin: 438 record\(s\)')

# Independent shipMPos parser and row comparison.
$shipCount = Get-U16 $shipBytes 0
$shipExpected = New-Object 'System.Collections.Generic.List[object]'
$sW0 = @{}; $sb2Min = 999; $sb2Max = -1; $ss3Min = 99999; $ss3Max = -99999; $ss5Min = 99999; $ss5Max = -99999
Assert 'shipMPos raw count 204 closes at 1,430 bytes' ($shipCount -eq 204 -and $shipBytes.Length -eq 2 + 7 * 204)
for ($i = 0; $i -lt $shipCount; $i++) {
    $at = 2 + 7 * $i
    $w0 = Get-U16 $shipBytes $at; $v2 = [int]$shipBytes[$at + 2]
    $s3 = Get-S16 $shipBytes ($at + 3); $s5 = Get-S16 $shipBytes ($at + 5)
    $sW0[$w0] = 1
    if ($v2 -lt $sb2Min) { $sb2Min = $v2 }; if ($v2 -gt $sb2Max) { $sb2Max = $v2 }
    if ($s3 -lt $ss3Min) { $ss3Min = $s3 }; if ($s3 -gt $ss3Max) { $ss3Max = $s3 }
    if ($s5 -lt $ss5Min) { $ss5Min = $s5 }; if ($s5 -gt $ss5Max) { $ss5Max = $s5 }
    $shipExpected.Add([string[]]@((IntStr $i), (Hex-Offset $at), (IntStr $w0), (IntStr $v2), (IntStr $s3), (IntStr $s5)))
}
$sW0Keys = @($sW0.Keys | Sort-Object)
Assert 'shipMPos raw covers 30 word_0 values 0x4E22..0x4E5F, byte 0..17, s16 -142..162 and -109..90' ($sW0.Count -eq 30 -and $sW0Keys[0] -eq 0x4E22 -and $sW0Keys[-1] -eq 0x4E5F -and $sb2Min -eq 0 -and $sb2Max -eq 17 -and $ss3Min -eq -142 -and $ss3Max -eq 162 -and $ss5Min -eq -109 -and $ss5Max -eq 90)
$pShip = [DqixLooseBinPreview]::Read($shipBytes, 'data/data/pack_lv5/minimap.gp2!shipMPos.bin')
Assert 'shipMPos preview parses 204 records with six raw columns and exact provenance' ($pShip.Status -eq 'ok' -and $pShip.Kind -eq 'shipMPos.bin' -and $pShip.Records -eq 204 -and $pShip.Rows.Count -eq 204 -and $pShip.StoredLength -eq 1430 -and $pShip.SourceSHA256 -eq $shipSha -and (($pShip.Columns -join ',') -ceq 'record_index,offset,word_0,byte_2,s16_3,s16_5') -and $pShip.ColumnWidths.Count -eq 6 -and @($pShip.ColumnWidths | Where-Object { $_ -le 0 }).Count -eq 0)
$shipCellBad = 0; $shipCells = 0
for ($r = 0; $r -lt $shipExpected.Count; $r++) {
    for ($c = 0; $c -lt 6; $c++) { $shipCells++; if ($pShip.Rows[$r][$c] -cne $shipExpected[$r][$c]) { $shipCellBad++ } }
}
Assert 'all 204 x 6 shipMPos preview cells match the independent raw decode' ($shipCells -eq 1224 -and $shipCellBad -eq 0)
Assert 'shipMPos layout, note and describe record bounds and no reference' ($pShip.Layout -match 'u16 count, then count x 7-byte records' -and $pShip.Note -match 'ROM-proved' -and $pShip.Note -match '204' -and $pShip.Note -match '30 values' -and $pShip.Note -match '0x4E22\.\.0x4E5F' -and $pShip.Note -match '568 members' -and $pShip.Note -match 'meanings are not proved' -and $pShip.Note -match 'No reference covers shipMPos\.bin' -and $pShip.Describe() -match 'Loose BIN shipMPos\.bin: 204 record\(s\)')

# ---- All 250 event-localization placeholders: package shape, refusal, no viewer claim. ----
$pkgShapeBad = 0; $phBytesBad = 0; $phRefuseBad = 0; $phRouteViewer = 0; $phChecked = 0
$phPackagesChecked = 0
foreach ($pkg in $pkgMembers.Keys) {
    $pkgFile = Join-Path $unpacked ($pkg -replace '/', '\')
    if (!(Test-Path -LiteralPath $pkgFile -PathType Leaf)) { throw "Placeholder package missing: $pkgFile" }
    $pkgView = [DqixArchiveView]::Read([IO.File]::ReadAllBytes($pkgFile), $pkg)
    $membersByName = @{}
    foreach ($m in $pkgView.MemberList) { $membersByName[[string]$m.Name] = $m }
    $stem = [IO.Path]::GetFileNameWithoutExtension($pkg)
    $stbName = $stem + '.stb'
    $stbMach = $null
    if ($membersByName.ContainsKey($stbName)) { $stbMach = $membersByName[$stbName] }
    $stbOk = $null -ne $stbMach -and ([byte[]]$stbMach.Data).Length -ge 4 -and [Text.Encoding]::ASCII.GetString([byte[]]$stbMach.Data, 0, 4) -ceq "SB2`0"
    if ($pkgView.Kind -ne 'GPC2' -or $pkgView.MemberList.Count -ne 6 -or -not $stbOk -or $pkgMembers[$pkg].Count -ne 5) { $pkgShapeBad++ } else { $phPackagesChecked++ }
    foreach ($r in $pkgMembers[$pkg]) {
        $path = [string]$r.OriginalPath
        $leaf = $path.Substring($path.LastIndexOf('!') + 1)
        if (-not $membersByName.ContainsKey($leaf)) { $phBytesBad++; continue }
        [byte[]]$data = [byte[]]$membersByName[$leaf].Data
        $same = $data.Length -eq 16 -and (Get-Sha256Bytes $data) -eq $placeholderSha -and (Get-Sha256Bytes $data) -eq ([string]$r.SHA256).ToLowerInvariant() -and [int]$r.Size -eq 16
        for ($k = 0; $k -lt 16 -and $same; $k++) { if ($data[$k] -ne $placeholderBytes[$k]) { $same = $false } }
        if (-not $same) { $phBytesBad++ }
        $pr = [DqixLooseBinPreview]::Read($data, $path)
        $reasonOk = $pr.Reason -eq ('refused: ' + $leaf + ' is a 16-byte event-localization placeholder (00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00; u32 values 0, 16, 0, 0) in all 250 census occurrences; no count, terminator, or reference layout is proved; not rendered.')
        if ($pr.Status -ne 'refused' -or $pr.Kind -ne '' -or $pr.Rows.Count -ne 0 -or $pr.Columns.Count -ne 0 -or $pr.ColumnWidths.Count -ne 0 -or $pr.Records -ne 0 -or $pr.SourceSHA256 -ne $placeholderSha -or -not $reasonOk -or [DqixLooseBinPreview]::Claimed($path)) { $phRefuseBad++ }
        $phChecked++
        if (([Dqix.Working.DqixAllFilesRoute]::Route($r)).HasViewer) { $phRouteViewer++ }
    }
}
Assert 'all 50 placeholder packages are GPC2 with exactly six members: five .bin placeholders and one SB2 .stb sibling' ($pkgShapeBad -eq 0 -and $phPackagesChecked -eq 50)
Assert 'all 250 placeholders have identical 16-byte content and exact inventory SHA-256' ($phChecked -eq 250 -and $phBytesBad -eq 0)
Assert 'all 250 placeholders are named-refused with zero rows/columns, Claimed false, and no viewer route' ($phRefuseBad -eq 0 -and $phRouteViewer -eq 0)

# ---- Panel controls, real panels, refusal clearing and PNG export. ----
$panel = New-Object DqixLooseBinPreviewPanel
Assert 'RequiredControls lists the panel controls' (([DqixLooseBinPreviewPanel]::RequiredControls -join ',') -ceq 'LooseBinPreviewGrid,LooseBinPreviewSummary,LooseBinPreviewStatus,LooseBinExportCsv,LooseBinExportJson')
$grid = Get-PanelControl $panel 'LooseBinPreviewGrid'
$summaryControl = Get-PanelControl $panel 'LooseBinPreviewSummary'
$statusControl = Get-PanelControl $panel 'LooseBinPreviewStatus'
$report = $panel.ControlReport()
Assert 'panel has grid, summary and status controls and a complete ControlReport' ($null -ne $grid -and $null -ne $summaryControl -and $null -ne $statusControl -and $report -match 'LooseBinPreviewGrid' -and $report -match 'LooseBinPreviewSummary' -and $report -match 'LooseBinPreviewStatus' -and $report -match 'DqixLooseBinPreview\.Read' -and $report -match 'DqixLooseBinPreviewPanel\.ExportDisplayed' -and [DqixLooseBinPreviewPanel]::MissingControls($report).Count -eq 0)
Assert 'MissingControls lists all three controls for an empty report' ([DqixLooseBinPreviewPanel]::MissingControls('').Count -eq 3)

$shownMap = $panel.ShowMember($mapPath, 'mapname.bin')
Assert 'real panel shows mapname.bin with 463 rows and six grid columns' ($shownMap.Status -eq 'ok' -and $panel.RowCount -eq 463 -and $grid.Columns.Count -eq 6 -and $grid.Items[0].SubItems[5].Text.Length -gt 0)
$shownMons = $panel.ShowMember($monsPath, 'mons_dmy.bin')
Assert 'real panel shows mons_dmy.bin with 438 rows and four grid columns' ($shownMons.Status -eq 'ok' -and $panel.RowCount -eq 438 -and $grid.Columns.Count -eq 4)
$shownShip = $panel.ShowMember($minimapPath, 'shipMPos.bin')
Assert 'real panel shows minimap.gp2!shipMPos.bin with 204 rows and six grid columns' ($shownShip.Status -eq 'ok' -and $panel.RowCount -eq 204 -and $grid.Columns.Count -eq 6)
$shownShipPath = $panel.ShowMember($minimapPath, 'minimap.gp2!shipMPos.bin')
Assert 'real panel accepts the minimap.gp2!shipMPos.bin member path form' ($shownShipPath.Status -eq 'ok' -and $panel.RowCount -eq 204)

$firstPkg = @($pkgMembers.Keys | Sort-Object)[0]
$firstPkgFile = Join-Path $unpacked ($firstPkg -replace '/', '\')
$firstPhRow = $pkgMembers[$firstPkg][0]
$firstPhPath = [string]$firstPhRow.OriginalPath
$firstPhLeaf = $firstPhPath.Substring($firstPhPath.LastIndexOf('!') + 1)
$shownRef = $panel.ShowMember($firstPkgFile, $firstPhLeaf)
Assert 'real panel refuses a placeholder member and clears prior rows and columns' ($shownRef.Status -eq 'refused' -and $panel.RowCount -eq 0 -and $grid.Columns.Count -eq 0 -and $shownRef.Rows.Count -eq 0 -and $shownRef.Columns.Count -eq 0 -and $shownRef.Reason -match 'event-localization placeholder' -and ([string]$statusControl.Text).StartsWith('Refused '))
$refBmp = $shownRef.RenderTableBitmap(640, 360, 100)
Assert 'refused placeholder renders a refusal bitmap only' ($null -ne $refBmp -and $refBmp.Width -eq 640 -and $refBmp.Height -eq 360)
$refBmp.Dispose()

$shownMap = $panel.ShowMember($mapPath, 'mapname.bin')
$okBmp = $shownMap.RenderTableBitmap(960, 540, 20000)
Assert 'mapname preview renders a 960x540 bitmap' ($null -ne $okBmp -and $okBmp.Width -eq 960 -and $okBmp.Height -eq 540)
$okBmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 960, 540)
$pngPath = [string]$export.PngPath
[byte[]]$pngHead = [IO.File]::ReadAllBytes($pngPath)
Assert 'panel ExportDisplayed writes a PNG under the test root with matching SHA-256' ((Test-Path -LiteralPath $pngPath -PathType Leaf) -and $pngPath.StartsWith($run, [StringComparison]::OrdinalIgnoreCase) -and $pngHead.Length -gt 1000 -and $pngHead[0] -eq 0x89 -and $pngHead[1] -eq 0x50 -and $pngHead[2] -eq 0x4E -and $pngHead[3] -eq 0x47 -and [string]$export.PngSHA256 -eq (Get-Sha256File $pngPath))

# ---- Doc claims present in the reviewed doc. ----
$docFlat = ([IO.File]::ReadAllText($docPath) -replace '\s+', ' ')
Assert 'doc states the 257-4=253 census, 85 tdata rows, 3 layouts and 250 placeholders' ($docFlat.Contains('**257** `ResourceCategory=unknown`, `.bin` rows') -and $docFlat.Contains('**342** unknown `.bin` rows') -and $docFlat.Contains('difference is **85** rows') -and $docFlat.Contains('**In scope: 253 rows = 251 package members + 2 loose ROM files.**') -and $docFlat.Contains('250 identical 16-byte event-localization placeholder') -and $docFlat.Contains('3 rows with proved bounded layouts'))
Assert 'doc records all six actual pinned reference commits' ($docFlat.Contains('a106274e8358f70e2f37ddad5edafc97205ac1cf') -and $docFlat.Contains('b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7') -and $docFlat.Contains('d2198899ca8f5469e8d72eabc90b93c63cb3de6d') -and $docFlat.Contains('51dc7350d74e75c1ff252ae351fd226a90908842') -and $docFlat.Contains('052943b8ee519cea23e8d48d0baac214b489c8f3') -and $docFlat.Contains('49060dd7f1f44797264d44a157acfa60bfc13ab4'))
Assert 'doc gives the Loose BIN handoff gated by Claimed(path) and no routing changes' ($docFlat.Contains('Loose BIN') -and $docFlat.Contains('DqixLooseBinPreview.Claimed(row.OriginalPath)') -and $docFlat.Contains('No routing or Agent 1 file was changed.'))
Assert 'doc records 48 synthetic checks' ($docFlat.Contains('**48 checks passed**'))

Write-Host ("Loose BIN independent checks passed: " + $script:passed)
Write-Host ("Census: canonical unknown .bin=342 (85 tdata extra); run3 unknown .bin=257 minus 4 fonts = 253 in scope; 250 placeholders in 50 packages; 3 layouts with 1,105 rows")
Write-Host ("Rows compared: mapname 463x6, mons_dmy 438x4, shipMPos 204x6; PNG=" + [string]$export.PngSHA256)
exit 0
