# Independent Agent 4 review check for the SADL sound-defines reader and panel.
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
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-sounddefines-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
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
function Get-Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-PanelControl([object]$Panel, [string]$Name) {
    foreach ($control in $Panel.Controls) {
        if ([string]$control.Name -eq $Name) { return $control }
    }
    return $null
}

Assert 'canonical inventory SHA-256 matches the audit document' ((Get-Sha256File $Inventory) -eq $expectedInventorySha)

$rows = New-Object 'System.Collections.Generic.List[object]'
foreach ($line in [IO.File]::ReadLines($Inventory)) {
    if ($line.IndexOf('"ResourceCategory":"sound-defines"') -lt 0) { continue }
    $clean = $line.Trim()
    if ($clean.EndsWith(',')) { $clean = $clean.Substring(0, $clean.Length - 1) }
    $rows.Add(($clean | ConvertFrom-Json))
}
Assert 'inventory lists 4 sound-defines rows' ($rows.Count -eq 4)
$expectedFiles = @('bgm.sadl', 'se_btl.sadl', 'se_norm.sadl', 'sound_data.sadl')
foreach ($name in $expectedFiles) {
    Assert ("inventory lists $name") (@($rows | Where-Object { [string]$_.OriginalFilename -ceq $name }).Count -eq 1)
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if ($null -eq ('DqixSoundDefinesPreview' -as [type]) -or $null -eq ('DqixSoundDefinesPreviewPanel' -as [type])) {
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
}
if ($null -eq ('DqixSoundDefinesPreview' -as [type]) -or $null -eq ('DqixSoundDefinesPreviewPanel' -as [type])) {
    throw 'DqixSoundDefinesPreview and DqixSoundDefinesPreviewPanel are not compiled from the reviewed tree.'
}

$expected = @{
    'bgm.sadl' = @{ Size = 5755; Rows = 258; Unique = 258; DupNames = 0; DupRows = 0; Min = 0; Max = 156 }
    'se_btl.sadl' = @{ Size = 63853; Rows = 2534; Unique = 2435; DupNames = 9; DupRows = 99; Min = 0; Max = 935 }
    'se_norm.sadl' = @{ Size = 45658; Rows = 1665; Unique = 1665; DupNames = 0; DupRows = 0; Min = 0; Max = 461 }
}
$previews = @{}
$bytesByFile = @{}
$hashesByFile = @{}
$pathsByFile = @{}
$totalRows = 0; $totalUnique = 0; $parsedFiles = 0; $refusedFiles = 0
$sourceHashesBefore = @{}

foreach ($row in $rows) {
    $filename = [string]$row.OriginalFilename
    Assert ("$filename comes from the ROM container") ([string]$row.SourceContainer -eq 'ROM')
    $path = Join-Path $unpacked ([string]$row.OriginalPath).Replace('/', '\')
    Assert ("$filename accepted workspace file exists") (Test-Path -LiteralPath $path -PathType Leaf)
    $bytes = [IO.File]::ReadAllBytes($path)
    $hash = Get-Sha256Bytes $bytes
    $pathsByFile[$filename] = $path
    $bytesByFile[$filename] = $bytes
    $hashesByFile[$filename] = $hash
    $sourceHashesBefore[$path] = Get-Sha256File $path
    Assert ("$filename matches inventory size") ($bytes.Length -eq [int]$row.Size)
    Assert ("$filename matches inventory SHA-256") ($hash -eq ([string]$row.SHA256).ToLowerInvariant())

    $p = [DqixSoundDefinesPreview]::Read($bytes, $filename)
    $previews[$filename] = $p

    if ($filename -eq 'sound_data.sadl') {
        $refusedFiles++
        Assert 'sound_data.sadl raw size is 245 bytes' ($bytes.Length -eq 245)
        $rawText = [Text.Encoding]::UTF8.GetString($bytes)
        Assert 'sound_data.sadl starts with #pragma once' ($rawText.StartsWith("#pragma once", [StringComparison]::Ordinal))
        Assert 'sound_data.sadl contains #include lines' ($rawText -match '(?m)^#include[ \t]')
        Assert 'sound_data.sadl has no #define line' ($rawText -notmatch '(?m)^#define')
        Assert 'sound_data.sadl is refused' ($p.Status -eq 'refused' -and $p.Rows.Count -eq 0 -and $p.Records -eq 0 -and $p.Columns.Count -eq 0)
        Assert 'sound_data.sadl refusal reason is exact' ($p.Reason -ceq 'refused: no #def header.')
        Assert 'sound_data.sadl keeps source hash and size' ($p.SourceSHA256 -eq $hash -and $p.StoredLength -eq 245 -and $p.DecodedLength -eq 245 -and $p.Family -eq 'sound-defines')
        Assert 'sound_data.sadl describe keeps the exact refusal' ($p.Describe() -match 'refused: no #def header\.')
        continue
    }

    $parsedFiles++
    $want = $expected[$filename]
    Assert ("$filename raw size") ($bytes.Length -eq $want.Size)
    Assert ("$filename parsed status is ok") ($p.Status -eq 'ok' -and $p.Reason -eq '' -and $p.Family -eq 'sound-defines')
    Assert ("$filename keeps source hash and lengths") ($p.SourceSHA256 -eq $hash -and $p.StoredLength -eq $bytes.Length -and $p.DecodedLength -eq $bytes.Length)
    Assert ("$filename has the five expected columns") (($p.Columns -join ',') -ceq 'line,name,value,duplicate,occurrences' -and $p.ColumnWidths.Count -eq 5)

    # Independent raw parse of the #define text.
    $rawText = [Text.Encoding]::UTF8.GetString($bytes)
    $crlfCount = [regex]::Matches($rawText, "`r`n").Count
    Assert ("$filename uses CRLF on every line") ($crlfCount -eq $want.Rows)
    $lines = $rawText.Replace("`r`n", "`n").Replace("`r", "`n").Split("`n")
    Assert ("$filename first raw line is a #define") ($lines[0].StartsWith('#define ', [StringComparison]::Ordinal))
    $rawRows = New-Object 'System.Collections.Generic.List[object]'
    $skipped = 0
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $s = $lines[$i].Trim()
        if ($s.Length -eq 0 -or $s.StartsWith('//', [StringComparison]::Ordinal)) { continue }
        if ($s.StartsWith('#define', [StringComparison]::Ordinal) -and ($s.Length -eq 7 -or [char]::IsWhiteSpace($s[7]))) {
            $rest = $s.Substring(7).TrimStart()
            $ws = 0
            while ($ws -lt $rest.Length -and -not [char]::IsWhiteSpace($rest[$ws])) { $ws++ }
            if ($ws -le 0 -or $ws -ge $rest.Length) { throw "FAIL: raw $filename line $($i + 1) has no value" }
            $name = $rest.Substring(0, $ws)
            $value = $rest.Substring($ws).Trim()
            $comment = $value.IndexOf('//', [StringComparison]::Ordinal)
            if ($comment -ge 0) { $value = $value.Substring(0, $comment).TrimEnd() }
            if ($value.Length -eq 0) { throw "FAIL: raw $filename line $($i + 1) has an empty value" }
            $rawRows.Add([pscustomobject]@{ Line = $i + 1; Name = $name; Value = $value })
        } elseif ($s.StartsWith('#', [StringComparison]::Ordinal)) {
            $skipped++
        } else {
            throw "FAIL: raw $filename line $($i + 1) is not a directive"
        }
    }
    $counts = New-Object 'System.Collections.Generic.Dictionary[string,int]'
    foreach ($r in $rawRows) {
        if ($counts.ContainsKey($r.Name)) { $counts[$r.Name] = $counts[$r.Name] + 1 } else { $counts[$r.Name] = 1 }
    }
    $dupNames = 0
    foreach ($pair in $counts.GetEnumerator()) { if ($pair.Value -gt 1) { $dupNames++ } }
    $dupRows = $rawRows.Count - $counts.Count
    Assert ("$filename raw row count is " + $want.Rows) ($rawRows.Count -eq $want.Rows -and $skipped -eq 0)
    Assert ("$filename raw unique names is " + $want.Unique) ($counts.Count -eq $want.Unique)
    Assert ("$filename raw duplicate names/rows are " + $want.DupNames + '/' + $want.DupRows) ($dupNames -eq $want.DupNames -and $dupRows -eq $want.DupRows)
    Assert ("$filename preview counts match raw") ($p.Rows.Count -eq $rawRows.Count -and $p.Records -eq $p.Rows.Count -and $p.UniqueNames -eq $counts.Count -and $p.DuplicateNames -eq $dupNames -and $p.DuplicateRows -eq $dupRows -and $p.SkippedLines -eq $skipped)

    $vals = New-Object 'System.Collections.Generic.List[int]'
    $firstValue = New-Object 'System.Collections.Generic.Dictionary[string,string]'
    $differingDupValues = 0
    foreach ($r in $rawRows) {
        if ($r.Value -notmatch '^\d+$') { throw "FAIL: raw $filename line $($r.Line) value is not numeric" }
        $vals.Add([int]$r.Value)
        if ($firstValue.ContainsKey($r.Name)) {
            if ($firstValue[$r.Name] -cne $r.Value) { $differingDupValues++ }
        } else {
            $firstValue[$r.Name] = $r.Value
        }
    }
    $minValue = ($vals | Measure-Object -Minimum).Minimum
    $maxValue = ($vals | Measure-Object -Maximum).Maximum
    Assert ("$filename raw values are in " + $want.Min + '..' + $want.Max) ($minValue -eq $want.Min -and $maxValue -eq $want.Max)
    Assert ("$filename repeated names keep one value") ($differingDupValues -eq 0)
    $rowBad = 0
    for ($j = 0; $j -lt $rawRows.Count; $j++) {
        $er = $rawRows[$j]
        $pr = $p.Rows[$j]
        $occ = $counts[$er.Name]
        $dupText = if ($occ -gt 1) { 'yes' } else { 'no' }
        if ($pr.Length -ne 5 -or $pr[0] -ne [string]$er.Line -or $pr[1] -cne $er.Name -or $pr[2] -cne $er.Value -or $pr[3] -cne $dupText -or $pr[4] -ne [string]$occ) { $rowBad++ }
    }
    Assert ("$filename every one of " + $rawRows.Count + " rows matches the raw text") ($rowBad -eq 0)
    if ($filename -eq 'se_btl.sadl') {
        $tabDirectives = @($lines | Where-Object { $_.StartsWith("#define`t", [StringComparison]::Ordinal) }).Count
        Assert 'se_btl.sadl has some #define<tab> lines' ($tabDirectives -gt 0)
    }
    Assert ("$filename describe reports rows and unique names") ($p.Describe() -match ([string]$rawRows.Count + ' row') -and $p.Describe() -match ([string]$counts.Count + ' unique'))
    $totalRows += $p.Rows.Count
    $totalUnique += $p.UniqueNames
}

Assert '3 sound-defines files parsed' ($parsedFiles -eq 3)
Assert '1 sound-defines file refused' ($refusedFiles -eq 1)
Assert '4,457 preview rows in total' ($totalRows -eq 4457)
Assert '4,358 unique names in total' ($totalUnique -eq 4358)

# Real headless panel checks on all four files, plus one bitmap render and PNG export.
$panel = New-Object DqixSoundDefinesPreviewPanel
$report = $panel.ControlReport()
Assert 'panel control report has all required controls' ([DqixSoundDefinesPreviewPanel]::MissingControls($report).Count -eq 0 -and $report -match 'SoundDefinesPreviewGrid' -and $report -match 'SoundDefinesPreviewSummary' -and $report -match 'SoundDefinesPreviewStatus')
$panelOpens = 0; $exports = 0
foreach ($filename in @('bgm.sadl', 'se_btl.sadl', 'se_norm.sadl')) {
    $shown = $panel.ShowMember($pathsByFile[$filename], $filename)
    $wantRows = [Math]::Min([int][DqixSoundDefinesPreviewPanel]::MaxRows, [int]$previews[$filename].Rows.Count)
    Assert ("panel opens $filename with all rows") ($shown.Status -eq 'ok' -and $panel.RowCount -eq $wantRows -and $shown.SourceSHA256 -eq $hashesByFile[$filename] -and $panel.LastPreview.Status -eq 'ok')
    $grid = Get-PanelControl $panel 'SoundDefinesPreviewGrid'
    $summary = Get-PanelControl $panel 'SoundDefinesPreviewSummary'
    $status = Get-PanelControl $panel 'SoundDefinesPreviewStatus'
    Assert ("panel grid and labels match $filename") ($null -ne $grid -and $grid.Columns.Count -eq 5 -and $grid.Items.Count -eq $wantRows -and $null -ne $summary -and $summary.Text -match 'SADL sound defines' -and $null -ne $status -and $status.Text.StartsWith('Parsed ' + $filename + ':', [StringComparison]::Ordinal))
    $panelOpens++
    if ($filename -eq 'bgm.sadl') {
        $bmp = $shown.RenderTableBitmap(960, 540, 20000)
        Assert 'real bgm.sadl renders a 960x540 bitmap' ($null -ne $bmp -and $bmp.Width -eq 960 -and $bmp.Height -eq 540)
        $bmp.Dispose()
        $export = $panel.ExportDisplayed($run, [string[]]@(), 960, 540)
        $pngFull = [IO.Path]::GetFullPath([string]$export.PngPath)
        Assert 'real panel export writes a PNG under TestRoot' ((Test-Path -LiteralPath $pngFull -PathType Leaf) -and $pngFull.StartsWith($run, [StringComparison]::OrdinalIgnoreCase) -and $export.PngSHA256.Length -eq 64)
        Assert 'real panel export PNG SHA-256 matches result' ((Get-Sha256File $pngFull) -eq ([string]$export.PngSHA256).ToLowerInvariant() -and (Get-Item -LiteralPath $pngFull).Length -gt 1000)
        $exports++
    }
}
$refusedShown = $panel.ShowMember($pathsByFile['sound_data.sadl'], 'sound_data.sadl')
Assert 'panel refuses sound_data.sadl with exact reason' ($refusedShown.Status -eq 'refused' -and $refusedShown.Reason -ceq 'refused: no #def header.' -and $panel.RowCount -eq 0 -and $panel.LastPreview.Rows.Count -eq 0)
$summary = Get-PanelControl $panel 'SoundDefinesPreviewSummary'
$status = Get-PanelControl $panel 'SoundDefinesPreviewStatus'
Assert 'panel status shows the sound_data refusal' ($null -ne $summary -and $summary.Text -match 'refused: no #def header\.' -and $null -ne $status -and $status.Text -ceq 'Refused sound_data.sadl: refused: no #def header.')
$panelOpens++
$missing = $panel.ShowMember((Join-Path $run 'missing.sadl'), 'missing.sadl')
Assert 'panel names a missing SADL archive' ($missing.Status -eq 'refused' -and $missing.Reason -match 'archive is missing')
$direct = $panel.ShowSoundDefines($bytesByFile['bgm.sadl'], 'bgm.sadl')
Assert 'panel direct ShowSoundDefines opens bgm.sadl' ($direct.Status -eq 'ok' -and $panel.RowCount -eq 258)
$panelOpens++
$panel.Dispose()
foreach ($path in $sourceHashesBefore.Keys) {
    Assert ("source file unchanged: " + [IO.Path]::GetFileName($path)) ((Get-Sha256File $path) -eq $sourceHashesBefore[$path])
}

Write-Host ("Independent sound-defines review passed: " + $script:passed + " checks; rows=4; parsed=3; refused=1; previewRows=" + $totalRows + "; uniqueNames=" + $totalUnique + "; duplicateNames=9; duplicateRows=99; panelOpens=" + $panelOpens + "; exports=" + $exports)
exit 0
