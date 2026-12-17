# Independent Agent 4 review check for the NAT data-table reader and panel.
# Read-only: reads the accepted workspace and the canonical universal inventory.
# Writes only a temporary PNG under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$Inventory = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json',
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

if ($null -eq ('DqixNatPreview' -as [type])) { . (Join-Path $Root 'CompileAll2.ps1') }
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
Assert '55,775 parsed preview rows' ($previewRows -eq 55775)
Assert 'no empty refusal reason or wrong named refusal' ($emptyReasons -eq 0)

$expectedGroups = @{
    'bstr' = @(125, 125)
    'string-bank' = @(42, 10518)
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

Write-Host ("Independent NAT real-data review passed: " + $script:passed + " checks; rows=303 parsed=289 refused=14 previewRows=55775 panelOpens=" + $panelOpens + " PNG=${exports}")
exit 0
