# Independent Agent 4 review check for the NAT data-table reader and panel.
# Read-only: reads the accepted workspace and the canonical universal inventory.
# Writes only a temporary PNG under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-nat-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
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
$sha = [Security.Cryptography.SHA256]::Create()
$stream = [IO.File]::OpenRead($Inventory)
try {
    $inventoryHash = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant()
} finally {
    $stream.Dispose()
    $sha.Dispose()
}
Assert 'canonical inventory SHA-256 matches the audit document' ($inventoryHash -eq $expectedInventorySha)

$rows = New-Object 'System.Collections.Generic.List[object]'
foreach ($line in [IO.File]::ReadLines($Inventory)) {
    if ($line.IndexOf('"ResourceCategory":"data-table"') -lt 0) { continue }
    $clean = $line.Trim()
    if ($clean.EndsWith(',')) { $clean = $clean.Substring(0, $clean.Length - 1) }
    $rows.Add(($clean | ConvertFrom-Json))
}
Assert 'inventory lists 303 data-table rows' ($rows.Count -eq 303)

$views = @{}
function Get-RowBytes([object]$Row) {
    $container = [string]$Row.SourceContainer
    $original = [string]$Row.OriginalPath
    $filename = [string]$Row.OriginalFilename
    if ($container -eq 'ROM') {
        $path = Join-Path $unpacked ($original.Replace('/', '\'))
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Prepared file is missing: $path" }
        return ,([IO.File]::ReadAllBytes($path))
    }
    $archivePath = Join-Path $unpacked ($container.Replace('/', '\'))
    if (!(Test-Path -LiteralPath $archivePath -PathType Leaf)) { throw "Prepared container is missing: $archivePath" }
    if (!$views.ContainsKey($archivePath)) {
        $archiveBytes = [IO.File]::ReadAllBytes($archivePath)
        $views[$archivePath] = [DqixArchiveView]::Read($archiveBytes, $archivePath)
    }
    $view = $views[$archivePath]
    $member = $null
    foreach ($candidate in $view.MemberList) {
        if ([string]::Equals([string]$candidate.Name, $filename, [StringComparison]::OrdinalIgnoreCase)) {
            $member = $candidate
            break
        }
    }
    if ($null -eq $member) { throw "Member is missing: $archivePath!$filename" }
    return ,$member.Data
}
function Get-ArchivePath([object]$Row) {
    $container = [string]$Row.SourceContainer
    if ($container -eq 'ROM') { return (Join-Path $unpacked ([string]$Row.OriginalPath).Replace('/', '\')) }
    return (Join-Path $unpacked $container.Replace('/', '\'))
}
function Get-PanelControl([object]$Panel, [string]$Name) {
    foreach ($control in $Panel.Controls) {
        if ([string]$control.Name -eq $Name) { return $control }
    }
    return $null
}
function Get-U16([byte[]]$B, [int]$At) {
    return ([int]$B[$At] -bor ([int]$B[$At + 1] -shl 8))
}
function Get-U32([byte[]]$B, [int]$At) {
    return ([uint32]$B[$At] -bor ([uint32]$B[$At + 1] -shl 8) -bor ([uint32]$B[$At + 2] -shl 16) -bor ([uint32]$B[$At + 3] -shl 24))
}
function Get-SBits([byte[]]$B, [int]$At, [int]$BitOffset, [int]$Width) {
    $v = 0
    for ($bit = 0; $bit -lt $Width; $bit++) {
        $p = $At + (($BitOffset + $bit) -shr 3)
        $v = $v -bor (([int](($B[$p] -shr (($BitOffset + $bit) -band 7)) -band 1)) -shl $bit)
    }
    if (($v -band (1 -shl ($Width - 1))) -ne 0) { return $v - (1 -shl $Width) }
    return $v
}
function Get-NulText([byte[]]$B, [int]$At) {
    $end = $At
    while ($end -lt $B.Length -and $B[$end] -ne 0) { $end++ }
    if ($end -ge $B.Length) { return $null }
    return [Text.Encoding]::UTF8.GetString($B, $At, $end - $At)
}
function Set-U16([byte[]]$B, [int]$At, [int]$V) {
    $B[$At] = [byte]($V -band 0xFF)
    $B[$At + 1] = [byte](($V -shr 8) -band 0xFF)
}
function Set-U32([byte[]]$B, [int]$At, [uint32]$V) {
    $B[$At] = [byte]($V -band 0xFF)
    $B[$At + 1] = [byte](($V -shr 8) -band 0xFF)
    $B[$At + 2] = [byte](($V -shr 16) -band 0xFF)
    $B[$At + 3] = [byte](($V -shr 24) -band 0xFF)
}
function Set-SBits([byte[]]$B, [int]$At, [int]$BitOffset, [int]$Width, [int]$Value) {
    for ($bit = 0; $bit -lt $Width; $bit++) {
        if ((($Value -shr $bit) -band 1) -ne 0) {
            $p = $At + (($BitOffset + $bit) -shr 3)
            $B[$p] = [byte]($B[$p] -bor (1 -shl (($BitOffset + $bit) -band 7)))
        }
    }
}
$script:failures = New-Object 'System.Collections.Generic.List[string]'
function Check([string]$Name, [bool]$Value) {
    if ($Value) { $script:passed++ } else { $script:failures.Add($Name); Write-Host ("FAIL: " + $Name) }
}

if ($null -eq ('DqixNatPreview' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
if ($null -eq ('DqixNatPreview' -as [type]) -or $null -eq ('DqixNatPreviewPanel' -as [type])) {
    throw 'DqixNatPreview and DqixNatPreviewPanel are not compiled from the reviewed tree.'
}

$parsed = 0
$refused = 0
$previewRows = 0
$crashes = 0
$emptyReasons = 0
$hashMismatches = 0
$sizeMismatches = 0
$rowWidthBad = 0
$recordCountBad = 0
$groups = @{}
$refusalGroups = @{}
$samples = @{}
$refusalSamples = @{}

$stringBank = @('ttlname0', 'ttlname1', 'actmsg', 'actexp', 'itm_mob', 'article', 'strbtl', 'qtutomsg', 'res', 'item_fn_div')
$equipment = @('itemdt_w', 'itemdt_s', 'itemdt_b', 'itemdt_u', 'itemdt_h', 'itemdt_a', 'itemdt_l', 'itemdt_d')
$stride = @('actdt_a', 'actdt_b', 'mon_trv1', 'mon_trv2', 'skl_art', 'strstd', 'tv', 'expadj', 'actdamage_a', 'actdamage_b', 'actname', 'itembtlprm', 'mon_moddata')
$side = @('itemplace2', 'itemdrop2')

function Add-Bucket([hashtable]$Table, [string]$Key, [int]$RowCount) {
    if (!$Table.ContainsKey($Key)) { $Table[$Key] = @{ Files = 0; Rows = 0 } }
    $Table[$Key].Files++
    $Table[$Key].Rows += $RowCount
}

foreach ($row in $rows) {
    $filename = [string]$row.OriginalFilename
    $expectedHash = ([string]$row.SHA256).ToLowerInvariant()
    $bytes = Get-RowBytes $row
    $actualHash = Get-Sha256Bytes $bytes
    if ($bytes.Length -ne [int]$row.Size) { $sizeMismatches++ }
    if ($expectedHash -and ($actualHash -ne $expectedHash)) { $hashMismatches++ }
    try {
        $p = [DqixNatPreview]::Read($bytes, $filename)
    } catch {
        $crashes++
        Write-Host "Unexpected reader exception for ${filename}: $($_.Exception.Message)"
        continue
    }
    if ($p.Status -eq 'ok') {
        $parsed++
        $previewRows += $p.Rows.Count
        if ($p.SourceSHA256 -ne $actualHash) { $hashMismatches++ }
        if ($p.Rows.Count -ne $p.Records) { $recordCountBad++ }
        if ($p.Columns.Count -eq 0) { $rowWidthBad++ }
        foreach ($dataRow in $p.Rows) {
            if ($dataRow.Length -ne $p.Columns.Count) { $rowWidthBad++; break }
        }
        $group = ''
        $family = [string]$p.Family
        if ($family -eq 'bstr') { $group = 'bstr' }
        elseif ($stringBank -contains $family) { $group = 'string-bank' }
        elseif ($family -eq 'itemexpl') { $group = 'itemexpl' }
        elseif ($family -eq 'itemname') { $group = 'itemname' }
        elseif ($equipment -contains $family) { $group = 'equipment' }
        elseif ($family -eq 'itemdt_t') { $group = 'itemdt-tools' }
        elseif ($family -eq 'mon_data') { $group = 'mon-data' }
        elseif ($family -eq 'mon_list') { $group = 'mon-list' }
        elseif ($family -eq 'mon_btldata') { $group = 'mon-btldata' }
        elseif ($stride -contains $family) { $group = 'stride' }
        elseif ($family -eq 'item_tmn') { $group = 'item-tmn' }
        elseif ($side -contains $family) { $group = 'item-side' }
        else { $group = 'UNEXPECTED:' + $family }
        Add-Bucket $groups $group $p.Rows.Count
        if (!$samples.ContainsKey($group)) { $samples[$group] = @{ Row = $row; Preview = $p; Hash = $actualHash } }
    } else {
        $refused++
        if ([string]::IsNullOrEmpty([string]$p.Reason)) { $emptyReasons++ }
        if ($p.Rows.Count -ne 0 -or $p.Columns.Count -ne 0) { $rowWidthBad++ }
        $refusalKey = ''
        if ($filename -match '^itemdt_(en|fr|de|it|es)\.nat$') {
            $refusalKey = 'itemdt-combined'
            if ($p.Reason -notmatch 'combined itemdt layout not proved') { $emptyReasons++ }
        } elseif ($filename -eq 'itemdt_b_es.nat') {
            $refusalKey = 'itemdt-b-es'
            if ($p.Reason -notmatch 'holds 180 names for 183 entries') { $emptyReasons++ }
        } elseif ($filename -eq 'itemdt_def.nat') {
            $refusalKey = 'itemdt-def'
            if ($p.Reason -notmatch 'itemdt_def layout raw') { $emptyReasons++ }
        } elseif ($filename -match '^enchab_(en|fr|de|it|es)\.nat$') {
            $refusalKey = 'enchab'
            if ($p.Reason -notmatch 'head count/text-size split does not apply') { $emptyReasons++ }
        } elseif ($filename -eq 'mons_info2.nat') {
            $refusalKey = 'mons-info2'
            if ($p.Reason -notmatch 'text starts 32,301') { $emptyReasons++ }
        } elseif ($filename -eq 'verinfo.nat') {
            $refusalKey = 'verinfo'
            if ($p.Reason -notmatch 'count 27/text size 0') { $emptyReasons++ }
        } else {
            $refusalKey = 'UNEXPECTED:' + $filename
        }
        Add-Bucket $refusalGroups $refusalKey 0
        if (!$refusalSamples.ContainsKey($refusalKey)) { $refusalSamples[$refusalKey] = @{ Row = $row; Preview = $p; Hash = $actualHash } }
    }
}

Assert 'no reader exceptions over all 303 rows' ($crashes -eq 0)
Assert 'every decoded row matches the inventory size' ($sizeMismatches -eq 0)
Assert 'every decoded row matches the inventory SHA-256 and preview source hash' ($hashMismatches -eq 0)
Assert 'every parsed preview has consistent columns and rows' ($rowWidthBad -eq 0)
Assert 'every parsed preview row count equals its record count' ($recordCountBad -eq 0)
Assert '289 parsed NAT rows' ($parsed -eq 289)
Assert '14 named NAT refusals' ($refused -eq 14)
Assert '55,817 parsed preview rows' ($previewRows -eq 55817)
Assert 'no empty refusal reason or wrong named refusal' ($emptyReasons -eq 0)

$expectedGroups = @{
    'bstr' = @(125, 125)
    'string-bank' = @(42, 10560)
    'itemexpl' = @(10, 11780)
    'itemname' = @(5, 5890)
    'equipment' = @(39, 4537)
    'itemdt-tools' = @(5, 1170)
    'mon-data' = @(5, 2190)
    'mon-list' = @(5, 1725)
    'mon-btldata' = @(1, 438)
    'stride' = @(37, 12002)
    'item-tmn' = @(5, 350)
    'item-side' = @(10, 5050)
}
foreach ($key in $expectedGroups.Keys) {
    $want = $expectedGroups[$key]
    Assert ("parsed group $key files = " + $want[0]) ($groups.ContainsKey($key) -and $groups[$key].Files -eq $want[0])
    Assert ("parsed group $key rows = " + $want[1]) ($groups.ContainsKey($key) -and $groups[$key].Rows -eq $want[1])
}
Assert 'no unexpected parsed group' ($groups.Count -eq $expectedGroups.Count)

$expectedRefusals = @{
    'itemdt-combined' = 5
    'itemdt-b-es' = 1
    'itemdt-def' = 1
    'enchab' = 5
    'mons-info2' = 1
    'verinfo' = 1
}
foreach ($key in $expectedRefusals.Keys) {
    Assert ("refusal group $key = " + $expectedRefusals[$key]) ($refusalGroups.ContainsKey($key) -and $refusalGroups[$key].Files -eq $expectedRefusals[$key])
}
Assert 'no unexpected refusal group' ($refusalGroups.Count -eq $expectedRefusals.Count)

$panelOpens = 0
$exports = 0
foreach ($key in $expectedGroups.Keys) {
    Assert ("real sample exists for $key") ($samples.ContainsKey($key))
    $sample = $samples[$key]
    $row = $sample.Row
    $panel = New-Object DqixNatPreviewPanel
    try {
        $shown = $panel.ShowMember((Get-ArchivePath $row), [string]$row.OriginalFilename)
        $expectedRows = [Math]::Min([int][DqixNatPreviewPanel]::MaxRows, [int]$sample.Preview.Rows.Count)
        Assert ("panel parsed sample $key") ($shown.Status -eq 'ok' -and $panel.RowCount -eq $expectedRows)
        Assert ("panel source hash matches $key") ($shown.SourceSHA256 -eq $sample.Hash)
        $report = $panel.ControlReport()
        Assert ("panel controls complete for $key") ([DqixNatPreviewPanel]::MissingControls($report).Count -eq 0)
        $grid = Get-PanelControl $panel 'NatPreviewGrid'
        $summary = Get-PanelControl $panel 'NatPreviewSummary'
        $status = Get-PanelControl $panel 'NatPreviewStatus'
        Assert ("panel grid has columns for $key") ($null -ne $grid -and $grid.Columns.Count -eq $shown.Columns.Count)
        Assert ("panel labels show parsed state for $key") ($null -ne $summary -and $summary.Text -match 'NAT' -and $null -ne $status -and $status.Text -match '^Parsed ')
        Assert ("panel describe text is non-empty for $key") (![string]::IsNullOrEmpty($shown.Describe()))
        $panelOpens++
        if ($key -eq 'bstr' -and $exports -eq 0) {
            $result = $panel.ExportDisplayed($run, [string[]]@(), 640, 360)
            Assert 'real panel export writes a PNG' ((Test-Path -LiteralPath $result.PngPath) -and (![string]::IsNullOrEmpty([string]$result.PngSHA256)))
            $exports++
        }
    } finally { $panel.Dispose() }
}
foreach ($key in $expectedRefusals.Keys) {
    Assert ("real refusal sample exists for $key") ($refusalSamples.ContainsKey($key))
    $sample = $refusalSamples[$key]
    $row = $sample.Row
    $panel = New-Object DqixNatPreviewPanel
    try {
        $shown = $panel.ShowMember((Get-ArchivePath $row), [string]$row.OriginalFilename)
        Assert ("panel refused sample $key") ($shown.Status -eq 'refused' -and $panel.RowCount -eq 0 -and ![string]::IsNullOrEmpty([string]$shown.Reason))
        $summary = Get-PanelControl $panel 'NatPreviewSummary'
        $status = Get-PanelControl $panel 'NatPreviewStatus'
        Assert ("panel labels show refused state for $key") ($null -ne $summary -and $null -ne $status -and $status.Text -match '^Refused ')
        Assert ("panel controls complete for refusal $key") ([DqixNatPreviewPanel]::MissingControls($panel.ControlReport()).Count -eq 0)
        $panelOpens++
    } finally { $panel.Dispose() }
}
Assert 'panel opened all 18 real format samples' ($panelOpens -eq 18)
Assert 'one real PNG export succeeded' ($exports -eq 1)

# Independent raw-layout checks for the corrections claimed in 0f43e87.
$combinedReason = [string]$refusalSamples['itemdt-combined'].Preview.Reason
Check 'combined itemdt refusal names DQIX-3DS 0x20 vs Dragon-Quest-IX-Modern 0x0C disagreement' ($combinedReason -match 'DQIX-3DS' -and $combinedReason -match '0x20' -and $combinedReason -match 'Dragon-Quest-IX-Modern' -and $combinedReason -match '0x0C' -and $combinedReason -match 'disagree')

$sbFiles = 0; $sbRows = 0; $sbBad = 0
foreach ($row in $rows) {
    $filename = [string]$row.OriginalFilename
    if ($filename -match '^(.*)_[a-z]{2}\.nat$') { $fam = $Matches[1] } else { $fam = $filename -replace '\.nat$', '' }
    if ($stringBank -notcontains $fam) { continue }
    $bytes = Get-RowBytes $row
    $head = Get-U32 $bytes 0
    $count = [int]($head -band 0xFFF)
    $stringBytes = [int](($head -shr 12) -band 0x7FFFF)
    $textBase = 4 + 8 * $count
    $sbFiles++
    if ($count -lt 1 -or $textBase + $stringBytes -ne $bytes.Length) { $sbBad++; continue }
    $p = [DqixNatPreview]::Read($bytes, $filename)
    if ($p.Status -ne 'ok' -or $p.Rows.Count -ne $count -or $p.Records -ne $count -or $p.Columns.Count -ne 4) { $sbBad++; continue }
    for ($j = 0; $j -lt $count; $j++) {
        $at = 4 + 8 * $j
        $entryId = Get-U16 $bytes $at
        if ($entryId -ge 32768) { $entryId -= 65536 }
        $off = Get-U32 $bytes ($at + 4)
        $text = Get-NulText $bytes ($textBase + [int]$off)
        $pr = $p.Rows[$j]
        if ($null -eq $text -or $pr.Length -ne 4 -or $pr[0] -ne [string]$j -or $pr[1] -ne [string]$entryId -or $pr[2] -ne [string]$off -or $pr[3] -cne $text) { $sbBad++; break }
        $sbRows++
    }
}
Check 'string-bank generic NAT closure and every row including restored first record (42 files, 10,560 rows)' ($sbFiles -eq 42 -and $sbRows -eq 10560 -and $sbBad -eq 0)

$explFiles = 0; $explRows = 0; $explBad = 0
foreach ($row in $rows) {
    $filename = [string]$row.OriginalFilename
    if ($filename -notmatch '^itemexpl_[a-z]{2}\.nat$') { continue }
    $bytes = Get-RowBytes $row
    $head = Get-U32 $bytes 0
    $count = [int]($head -band 0xFFF)
    $stringBytes = [int](($head -shr 12) -band 0x7FFFF)
    $textBase = 4 + 8 * $count
    $explFiles++
    if ($count -lt 1 -or $textBase + $stringBytes -ne $bytes.Length) { $explBad++; continue }
    $p = [DqixNatPreview]::Read($bytes, $filename)
    if ($p.Status -ne 'ok' -or $p.Rows.Count -ne $count -or $p.Columns.Count -ne 4) { $explBad++; continue }
    for ($j = 0; $j -lt $count; $j++) {
        $at = 4 + 8 * $j
        $id = Get-U32 $bytes $at
        $off = Get-U32 $bytes ($at + 4)
        $text = Get-NulText $bytes ($textBase + [int]$off)
        $pr = $p.Rows[$j]
        if ($null -eq $text -or $pr[1] -ne [string]$id -or $pr[2] -ne [string]$off -or $pr[3] -cne $text) { $explBad++; break }
        $explRows++
    }
}
Check 'itemexpl string-size closure and every raw row (10 files, 11,780 rows)' ($explFiles -eq 10 -and $explRows -eq 11780 -and $explBad -eq 0)

$equipFamilies = @('itemdt_w', 'itemdt_s', 'itemdt_b', 'itemdt_u', 'itemdt_h', 'itemdt_a', 'itemdt_l', 'itemdt_d')
$equipFiles = 0; $equipRows = 0; $equipBad = 0; $equipMend10Bad = 0; $equipLayoutBad = 0; $equipMendExample = ''
foreach ($row in $rows) {
    $filename = [string]$row.OriginalFilename
    if ($filename -match '^(itemdt_[a-z])_[a-z]{2}\.nat$') { $fam = $Matches[1] } else { $fam = '' }
    if ($equipFamilies -notcontains $fam -or $filename -eq 'itemdt_b_es.nat') { continue }
    $bytes = Get-RowBytes $row
    $n = [int]((Get-U32 $bytes 0) -band 0xFFFF)
    $namesLength = [int](Get-U32 $bytes 8)
    $namesAt = 64L * $n + 100
    $statsBase = 16 + 32 * $n
    $statsEnd = $statsBase + 32 * $n
    $p = [DqixNatPreview]::Read($bytes, $filename)
    $equipFiles++
    if ($p.Status -ne 'ok' -or $p.Rows.Count -ne $n -or $n -le 0 -or $namesAt + $namesLength -ne $bytes.Length -or $statsEnd -gt $namesAt -or $statsEnd -gt $bytes.Length -or $p.Columns.Count -ne 21) { $equipLayoutBad++; continue }
    $baseRow = 0xFFF
    for ($i = 0; $i -lt $n; $i++) {
        $raw = [int](((Get-U32 $bytes (16 + 32 * $i + 8)) -shr 12) -band 0xFFF)
        if ($raw -lt $baseRow) { $baseRow = $raw }
    }
    for ($i = 0; $i -lt $n; $i++) {
        $rec = 16 + 32 * $i
        $itemId = Get-U16 $bytes ($rec + 0x14)
        $rawRow = [int](((Get-U32 $bytes ($rec + 8)) -shr 12) -band 0xFFF)
        $rowIndex = $rawRow - $baseRow
        $st = $statsBase + 32 * $rowIndex
        if ($rowIndex -lt 0 -or $st + 32 -gt $statsEnd) { $equipLayoutBad++; continue }
        $expected = @(
            [string]$i, [string]$itemId, [string]$rowIndex,
            [string](Get-SBits $bytes $st 32 10), [string](Get-SBits $bytes $st 42 10), [string](Get-SBits $bytes $st 64 10),
            [string](Get-SBits $bytes $st 96 10), [string](Get-SBits $bytes $st 106 10), [string](Get-SBits $bytes $st 116 12),
            [string](Get-SBits $bytes $st 128 10), [string](Get-SBits $bytes $st 138 10), [string](Get-SBits $bytes $st 148 10),
            [string](Get-U16 $bytes $st)
        )
        $pr = $p.Rows[$i]
        $rowBad = $false
        for ($c = 0; $c -lt $expected.Count; $c++) {
            if ($pr[$c] -ne $expected[$c]) { $rowBad = $true }
        }
        if ($pr[9] -ne $expected[9]) {
            $equipMend10Bad++
            if ($equipMendExample -eq '') { $equipMendExample = $filename + ' entry ' + $i + ' item ' + $itemId + ': reader=' + $pr[9] + ' reference10=' + $expected[9] }
        }
        if ($rowBad) { $equipBad++ }
        $equipRows++
    }
}
Check 'equipment raw reference layout: records at 0x10, stats at 0x10+32N, all 4,537 rows decode from raw bytes' ($equipFiles -eq 39 -and $equipRows -eq 4537 -and $equipLayoutBad -eq 0 -and $equipBad -eq 0 -and $equipMend10Bad -eq 0)

# Synthetic equipment record: mending is bits 128..137 (10 bits), maxHp is bits 138..147.
# Reference mapmarks.c WID has 10 bits at offset 128; a 12-bit mending read overlaps maxHp bits 138..139.
$eqSyn = New-Object byte[] 170
Set-U32 $eqSyn 0 1
Set-U32 $eqSyn 8 6
Set-U16 $eqSyn (16 + 0x14) 12170
Set-U32 $eqSyn (16 + 8) (5 -shl 12)
$synStats = 16 + 32
Set-U16 $eqSyn $synStats 1
Set-SBits $eqSyn $synStats 32 10 7
Set-SBits $eqSyn $synStats 42 10 3
Set-SBits $eqSyn $synStats 64 10 5
Set-SBits $eqSyn $synStats 128 10 11
Set-SBits $eqSyn $synStats 138 10 3
$synNames = [Text.Encoding]::ASCII.GetBytes("alpha`0")
[Array]::Copy($synNames, 0, $eqSyn, 164, $synNames.Length)
$eqSynP = [DqixNatPreview]::Read($eqSyn, 'itemdt_h_en.nat')
$synMend = 'refused'
$synMaxHp = 'refused'
if ($eqSynP.Status -eq 'ok' -and $eqSynP.Rows.Count -eq 1) { $synMend = [string]$eqSynP.Rows[0][9]; $synMaxHp = [string]$eqSynP.Rows[0][10] }
Check ("synthetic equipment mending is 10-bit at 128 (expected 11, maxHp 3; actual mending=" + $synMend + ", maxHp=" + $synMaxHp + ")") ($eqSynP.Status -eq 'ok' -and $eqSynP.Rows.Count -eq 1 -and $eqSynP.Rows[0][9] -eq '11' -and $eqSynP.Rows[0][10] -eq '3')

$mbFiles = 0; $mbRows = 0; $mbBad = 0; $mbIdBad = 0; $mbResBad = 0; $mbBit15 = 0; $mbHead = 0
foreach ($row in $rows) {
    if ([string]$row.OriginalFilename -ne 'mon_btldata.nat') { continue }
    $bytes = Get-RowBytes $row
    $mbHead = Get-U32 $bytes 0
    $count = [int]($mbHead -band 0xFFF)
    $p = [DqixNatPreview]::Read($bytes, 'mon_btldata.nat')
    $mbFiles++
    if ($p.Status -ne 'ok' -or $p.Rows.Count -ne $count -or $p.Columns.Count -ne 14) { $mbBad++; continue }
    for ($i = 0; $i -lt $count; $i++) {
        $at = 4 + 132 * $i
        $raw = Get-U16 $bytes $at
        if (($raw -band 0x8000) -ne 0) { $mbBit15++ }
        $num = $raw -band 0xFFF
        $resParts = @()
        for ($r = 0; $r -lt 22; $r++) { $resParts += [string]$bytes[$at + 0x6C + $r] }
        $res = $resParts -join ' '
        $pr = $p.Rows[$i]
        if ($pr[1] -ne [string]$num) { $mbIdBad++ }
        if ($pr[13] -ne $res) { $mbResBad++ }
        $mbRows++
    }
    if ($p.Note -notmatch ('bit 15 is set on ' + $mbBit15 + ' of ' + $count + ' rows') -or $p.Note -notmatch '22 raw values at \+108') { $mbBad++ }
}
Check 'mon_btldata real rows: count low 12, id bits 0-11, 22 resistance bytes, 388 bit15 rows (1 file, 438 rows)' ($mbFiles -eq 1 -and $mbHead -eq 438 -and $mbRows -eq 438 -and $mbBad -eq 0 -and $mbIdBad -eq 0 -and $mbResBad -eq 0 -and $mbBit15 -eq 388)

$mbSyn = New-Object byte[] (4 + 132)
Set-U32 $mbSyn 0 0x1001
Set-U16 $mbSyn 4 7
for ($r = 0; $r -lt 22; $r++) { $mbSyn[4 + 0x6C + $r] = [byte](100 + $r) }
$mbSynP = [DqixNatPreview]::Read($mbSyn, 'mon_btldata.nat')
$synMbStatus = $mbSynP.Status
if ($mbSynP.Status -eq 'refused') { $synMbStatus += ': ' + $mbSynP.Reason }
Check ("synthetic mon_btldata count low 12 ignores control bits 12..31 (control 0x1001, expected 1 row; actual " + $synMbStatus + ")") ($mbSynP.Status -eq 'ok' -and $mbSynP.Rows.Count -eq 1 -and $mbSynP.Rows[0][1] -eq '7')

$toolFiles = 0; $toolRows = 0; $toolBad = 0
foreach ($row in $rows) {
    $filename = [string]$row.OriginalFilename
    if ($filename -notmatch '^itemdt_t_[a-z]{2}\.nat$') { continue }
    $bytes = Get-RowBytes $row
    $head = Get-U32 $bytes 0
    $count = [int]($head -band 0xFFFF)
    $namesLength = [int](Get-U32 $bytes 8)
    $namesAt = 32L * $count + 100
    $p = [DqixNatPreview]::Read($bytes, $filename)
    $toolFiles++
    if ($p.Status -ne 'ok' -or $p.Rows.Count -ne $count -or $count -le 0 -or $namesAt + $namesLength -ne $bytes.Length -or $p.Columns.Count -ne 12) { $toolBad++; continue }
    for ($i = 0; $i -lt $count; $i++) {
        $itemId = Get-U16 $bytes (32 + 32 * $i + 4)
        if ($p.Rows[$i][1] -ne [string]$itemId) { $toolBad++; break }
        $toolRows++
    }
}
Check 'itemdt_t tools low-16 count and raw item records (5 files, 1,170 rows)' ($toolFiles -eq 5 -and $toolRows -eq 1170 -and $toolBad -eq 0)

if ($script:failures.Count -gt 0) {
    Write-Host ("Independent NAT real-data review FAILED: " + $script:passed + " checks passed, " + $script:failures.Count + " failed; rows=303 parsed=289 refused=14 previewRows=55817 panelOpens=" + $panelOpens + " PNG=${exports}")
    throw ("Independent NAT review failed: " + ($script:failures -join ' | '))
}
Write-Host ("Independent NAT real-data review passed: " + $script:passed + " checks; rows=303 parsed=289 refused=14 previewRows=55817 panelOpens=" + $panelOpens + " PNG=${exports}")
exit 0
