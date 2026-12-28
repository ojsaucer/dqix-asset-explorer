<#
.SYNOPSIS
Real-ROM verifier for the consolidated texture-member conversion service.
.DESCRIPTION
Exports texture-member rows through the real All Files page single-row converted export
path into a temporary folder, then checks every written provenance file, every PNG through
the independent PNG reader, and every palette.json / palette.png against the source member
bytes through the independent palette readers (Agent 2 suite). Refused rows must leave no
output. Optionally compares against an older texture-member conversion manifest.
Run with Windows PowerShell 5.1 -STA:
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent2/Verify-DqixConsolidatedConversions.ps1 -RomPath <nds> -InventoryPath <json> -ManifestPath <tsv>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$InventoryPath,
    [string]$ManifestPath = '',
    [ValidateSet('all', 'palettes', 'ncgr')][string]$Only = 'all',
    [int]$Limit = 0,
    [string]$WorkRoot = '',
    [string]$SummaryOutPath = '',
    [switch]$KeepOutputs,
    [switch]$SkipExpectation
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this verifier with Windows PowerShell -STA.' }
$Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Root = (Resolve-Path -LiteralPath $Root).Path
$RomPath = (Resolve-Path -LiteralPath $RomPath).Path
$InventoryPath = (Resolve-Path -LiteralPath $InventoryPath).Path
if (!$WorkRoot) { $WorkRoot = Join-Path $env:TEMP ('dqix-a2-real-verify-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$WorkRoot = [IO.Path]::GetFullPath($WorkRoot)
[void][IO.Directory]::CreateDirectory($WorkRoot)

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
. (Join-Path $Root 'tests/agent2/DqixIndependentFileReaders.ps1')

$failures = [Collections.Generic.List[string]]::new()
function Add-Failure([string]$Message) {
    $failures.Add($Message)
    if ($failures.Count -le 25) { Write-Host ('FAIL: ' + $Message) }
}
function Sha-Bytes([byte[]]$Bytes) { return Get-IndependentFileSha256 $Bytes }

function Read-MemberBytes($Session, $Row) {
    $size = [int]$Session.Size($Row.ResourceId)
    if ($size -le 0) { return ,(New-Object byte[] 0) }
    $buffer = New-Object 'System.Collections.Generic.List[byte]' ($size)
    $offset = 0
    while ($offset -lt $size) {
        $wanted = [int][Math]::Min([long][DqixResourceAccess]::MaxRangeBytes, [long]($size - $offset))
        $chunk = $Session.ReadRange($Row.ResourceId, [long]$offset, $wanted)
        if ($chunk.Length -eq 0) { throw ('ReadRange returned 0 bytes at ' + $offset + ' for ' + $Row.ResourceId) }
        $buffer.AddRange([byte[]]$chunk)
        $offset += $chunk.Length
    }
    if ($buffer.Count -ne $size) { throw ('Read ' + $buffer.Count + ' of ' + $size + ' bytes for ' + $Row.ResourceId) }
    return ,([byte[]]$buffer.ToArray())
}

function Classify-Refusal([string]$Message) {
    $m = if ($null -eq $Message) { '' } else { $Message }
    if ($m -match 'No confirmed converted export route') { return 'no confirmed converted export route' }
    if ($m -match 'Ambiguous palette bank binding') { return 'ambiguous palette bank binding' }
    if ($m -match 'Missing or ambiguous (BNCL )?palette pairing') { return 'missing or ambiguous BNCL palette pairing' }
    if ($m -match 'Tile-index fit is ambiguous') { return 'ambiguous tile-index fit' }
    if ($m -match 'No sibling BNCG tile count covers every SCRN tile index') { return 'no fitting sibling BNCG tileset' }
    if ($m -match 'OBJ sprite pairing') { return 'OBJ sprite pairing ambiguous or unproved' }
    if ($m -match 'unsupported affine') { return 'unsupported affine object' }
    if ($m -match 'NCER cells reference') { return 'incomplete NCGR tile coverage' }
    return 'other: ' + $m
}

function Sort-Names([string[]]$Names) {
    $copy = [string[]]$Names.Clone()
    [Array]::Sort($copy, [StringComparer]::OrdinalIgnoreCase)
    return ,$copy
}

# Verifies provenance.json, result fields, and the exact folder contents. Every PNG listed in
# provenance is decoded with the independent PNG reader. Returns the provenance object or $null.
function Check-PassRow($Row, $Result, [string]$Folder, [string]$SourceSha, [byte[]]$SourceBytes, [string]$Label) {
    $provPath = Join-Path $Folder 'provenance.json'
    if (-not (Test-Path -LiteralPath $provPath -PathType Leaf)) { Add-Failure ($Label + ': provenance.json is missing'); return $null }
    try { $p = [IO.File]::ReadAllText($provPath) | ConvertFrom-Json }
    catch { Add-Failure ($Label + ': provenance.json is invalid JSON: ' + $_.Exception.Message); return $null }
    if ([string]$p.Kind -ne 'dqix-converted-export') { Add-Failure ($Label + ': provenance Kind is not dqix-converted-export') }
    if ([string]$p.ResourceId -ne [string]$Row.ResourceId) { Add-Failure ($Label + ': provenance ResourceId differs') }
    if ([string]$p.OriginalPath -ne [string]$Row.OriginalPath) { Add-Failure ($Label + ': provenance OriginalPath differs') }
    if ([string]$p.Converter -ne [string]$Result.Converter -or [string]$p.Converter.Length -eq 0) { Add-Failure ($Label + ': provenance Converter differs from result') }
    if ([string]$p.OutputKind -ne [string]$Result.OutputKind) { Add-Failure ($Label + ': provenance OutputKind differs from result') }
    if ([string]$p.SourceSHA256 -ne $SourceSha -or [string]$p.SourceSHA256 -ne [string]$Result.SourceSHA256 -or [string]$p.SourceSHA256 -ne [string]$Row.SHA256) { Add-Failure ($Label + ': provenance SourceSHA256 differs from member SHA') }
    if ([string]::IsNullOrWhiteSpace([string]$p.Commit)) { Add-Failure ($Label + ': provenance Commit is empty') }
    $outPath = $Folder.Replace('\', '/')
    if ([string]$p.OutputPath -ne $outPath) { Add-Failure ($Label + ': provenance OutputPath differs from folder') }
    $proofFiles = @($p.Files)
    $resultFiles = @($Result.Files)
    if ($proofFiles.Count -ne $resultFiles.Length -or $proofFiles.Count -eq 0) { Add-Failure ($Label + ': Files count differs between result and provenance') }
    $names = [Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $proofFiles.Count; $i++) {
        $f = $proofFiles[$i]
        $rel = [string]$f.Name
        $names.Add($rel)
        if ($i -lt $resultFiles.Length -and [string]$resultFiles[$i] -ne $rel) { Add-Failure ($Label + ': result Files[' + $i + '] differs from provenance') }
        $full = Join-Path $Folder $rel
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { Add-Failure ($Label + ': ' + $rel + ' is missing on disk'); continue }
        $bytes = [IO.File]::ReadAllBytes($full)
        if ([long]$f.Bytes -ne $bytes.Length) { Add-Failure ($Label + ': ' + $rel + ' byte count differs from disk') }
        if ([string]$f.SHA256 -ne (Sha-Bytes $bytes)) { Add-Failure ($Label + ': ' + $rel + ' SHA256 differs from disk') }
        if ([string]$f.Path -ne ($outPath + '/' + $rel)) { Add-Failure ($Label + ': ' + $rel + ' Path is not OutputPath plus name') }
        if ($rel.EndsWith('.png', [StringComparison]::OrdinalIgnoreCase)) {
            try { [void][Dqix.Agent2.Test.DqixIndependentReaders]::ReadPng($bytes) }
            catch { Add-Failure ($Label + ': ' + $rel + ' failed the independent PNG reader: ' + $_.Exception.Message) }
        }
    }
    $disk = [Collections.Generic.List[string]]::new()
    $prefix = ([IO.Path]::GetFullPath($Folder)).TrimEnd('\') + '\'
    foreach ($item in (Get-ChildItem -LiteralPath $Folder -Recurse -File -Force)) {
        $full = [IO.Path]::GetFullPath($item.FullName)
        if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { Add-Failure ($Label + ': a file escapes the output folder'); continue }
        $disk.Add($full.Substring($prefix.Length).Replace('\', '/'))
    }
    $diskSorted = Sort-Names $disk.ToArray()
    $allExpected = Sort-Names ([string[]]($names.ToArray() + @('provenance.json')))
    if ($diskSorted.Length -ne $allExpected.Length) { Add-Failure ($Label + ': folder holds ' + $diskSorted.Length + ' file(s), expected ' + $allExpected.Length) }
    else { for ($i = 0; $i -lt $diskSorted.Length; $i++) { if ($diskSorted[$i] -ne $allExpected[$i]) { Add-Failure ($Label + ': unexpected file ' + $diskSorted[$i]); break } } }
    return $p
}

# Loads the optional older texture-member manifest TSV.
$oldByRid = @{}
if (![String]::IsNullOrWhiteSpace($ManifestPath)) {
    if (-not (Test-Path -LiteralPath $ManifestPath -PathType Leaf)) { throw ('Manifest not found: ' + $ManifestPath) }
    $lines = [IO.File]::ReadAllLines($ManifestPath, [Text.Encoding]::UTF8)
    if ($lines.Length -lt 2) { throw ('Manifest is empty: ' + $ManifestPath) }
    $header = $lines[0].TrimStart([char]0xFEFF) -split "`t"
    $col = @{}
    for ($c = 0; $c -lt $header.Length; $c++) { $col[$header[$c]] = $c }
    foreach ($needed in @('resource_id', 'format', 'status', 'refusal_group', 'reason', 'converter')) {
        if (-not $col.ContainsKey($needed)) { throw ('Manifest header is missing column ' + $needed) }
    }
    for ($n = 1; $n -lt $lines.Length; $n++) {
        if ([String]::IsNullOrWhiteSpace($lines[$n])) { continue }
        $parts = $lines[$n] -split "`t"
        if ($parts.Length -lt $header.Length) { throw ('Manifest line ' + ($n + 1) + ' has ' + $parts.Length + ' fields, expected ' + $header.Length) }
        $rid = $parts[$col['resource_id']]
        $oldByRid[$rid] = [pscustomobject]@{
            ResourceId = $rid
            Format = $parts[$col['format']]
            Status = $parts[$col['status']]
            RefusalGroup = $parts[$col['refusal_group']]
            Reason = $parts[$col['reason']]
            Converter = $parts[$col['converter']]
        }
    }
}

$page = [Dqix.Working.AllFilesPage]::new()
$session = $null
try {
    $page.SetInventoryPath($InventoryPath)
    if (-not $page.LoadInventory($InventoryPath)) { throw ('All Files page could not load the inventory: ' + $page.StatusText) }
    $page.SetRomPath($RomPath)
    $session = [DqixResourceAccess]::Open($RomPath)
    $allRows = @($page.Inventory.Entries | Where-Object { $_.ResourceCategory -eq 'texture-member' })
    $rows = [Collections.Generic.List[object]]::new()
    foreach ($row in $allRows) {
        $fmt = ([string]$row.DetectedFormat).ToUpperInvariant()
        if ($Only -eq 'palettes' -and $fmt -ne 'BNCL' -and $fmt -ne 'NCLR') { continue }
        if ($Only -eq 'ncgr' -and $fmt -ne 'NCGR') { continue }
        $rows.Add($row)
    }
    if ($Limit -gt 0 -and $rows.Count -gt $Limit) { $rows = $rows.GetRange(0, $Limit) }
    Write-Host ('Verify rows: ' + $rows.Count + ' (inventory texture-member total ' + $allRows.Count + ', filter ' + $Only + ', ROM ' + [IO.Path]::GetFileName($RomPath) + ')')

    $rowsRoot = Join-Path $WorkRoot 'rows'
    [void][IO.Directory]::CreateDirectory($rowsRoot)
    $pass = 0; $refused = 0
    $byFormatPass = @{}; $byFormatRefused = @{}
    $converterCounts = @{}
    $refusalGroups = @{}
    $oldStillRefusedGroups = @{}
    $newlyPassed = [Collections.Generic.List[string]]::new()
    $newlyPassedGroups = @{}
    $newlyRefused = [Collections.Generic.List[string]]::new()
    $oldGroupChanged = [Collections.Generic.List[string]]::new()
    $paletteStats = [ordered]@{ Pass = 0; BNCL = 0; NCLR = 0; Pcmp = 0; JsonOk = 0; SwatchOk = 0; Pixels = 0 }
    $ncgrStats = [ordered]@{ Pass = 0; CellFiles = 0; NewPass = 0 }
    $namedExamples = [ordered]@{ BNCL = [Collections.Generic.List[string]]::new(); NCLR = [Collections.Generic.List[string]]::new(); NCGR = [Collections.Generic.List[string]]::new(); Refused = [Collections.Generic.List[string]]::new() }
    $pngFilesDecoded = 0

    for ($index = 0; $index -lt $rows.Count; $index++) {
        $row = $rows[$index]
        $fmt = ([string]$row.DetectedFormat).ToUpperInvariant()
        $rid = [string]$row.ResourceId
        $label = $rid + ' ' + [string]$row.OriginalFilename
        $safe = ($rid -replace '[^A-Za-z0-9_.-]', '_')
        $dest = Join-Path $rowsRoot ('r' + $index.ToString('D4') + '-' + $safe)
        $sourceBytes = $null
        $sourceSha = ''
        try {
            $sourceBytes = Read-MemberBytes $session $row
            $sourceSha = Sha-Bytes $sourceBytes
        } catch { Add-Failure ($label + ': source read failed: ' + $_.Exception.Message) }
        if ($null -ne $sourceBytes) {
            if ($row.Size -gt 0 -and $sourceBytes.Length -ne [int]$row.Size) { Add-Failure ($label + ': source length ' + $sourceBytes.Length + ' differs from inventory Size ' + $row.Size) }
            if ($sourceSha -ne ([string]$row.SHA256)) { Add-Failure ($label + ': source SHA-256 differs from inventory SHA-256') }
        }
        $result = $page.ExportConverted($row, $dest)
        if ($result.Status -eq 'pass') {
            $pass++
            if (-not $byFormatPass.ContainsKey($fmt)) { $byFormatPass[$fmt] = 0 }
            $byFormatPass[$fmt]++
            $conv = [string]$result.Converter
            if (-not $converterCounts.ContainsKey($conv)) { $converterCounts[$conv] = 0 }
            $converterCounts[$conv]++
            if ([string]$result.SourceSHA256 -ne $sourceSha) { Add-Failure ($label + ': result SourceSHA256 differs from source bytes') }
            $proof = Check-PassRow $row $result $dest $sourceSha $sourceBytes $label
            if ($null -ne $proof) {
                foreach ($f in @($proof.Files)) { if (([string]$f.Name).EndsWith('.png', [StringComparison]::OrdinalIgnoreCase)) { $pngFilesDecoded++ } }
            }
            if ($fmt -eq 'BNCL' -or $fmt -eq 'NCLR') {
                $paletteStats.Pass++
                if ($fmt -eq 'BNCL') { $paletteStats.BNCL++ } else { $paletteStats.NCLR++ }
                try {
                    $src = [Dqix.Agent2.Test.DqixIndependentReaders]::ReadPaletteSource($sourceBytes)
                    if ($src.Format -ne $fmt) { Add-Failure ($label + ': independent palette format is ' + $src.Format + ', expected ' + $fmt) }
                    if ($src.HasPcmp) { $paletteStats.Pcmp++ }
                    $jsonFails = @(Test-IndependentPaletteJson (Join-Path $dest 'palette.json') $src ([string]$row.OriginalPath) $sourceSha $fmt)
                    if ($jsonFails.Count -gt 0) { Add-Failure ($label + ': palette.json independent check: ' + ($jsonFails -join '; ')) }
                    else { $paletteStats.JsonOk++ }
                    $swatch = Test-IndependentPaletteSwatch (Join-Path $dest 'palette.png') $sourceBytes
                    if (-not $swatch.Ok) { Add-Failure ($label + ': palette.png independent check: ' + $swatch.Message) }
                    else { $paletteStats.SwatchOk++; $paletteStats.Pixels += $swatch.PixelsCompared }
                }
                catch { Add-Failure ($label + ': independent palette reader threw: ' + $_.Exception.Message) }
                if ($namedExamples[$fmt].Count -lt 5) { $namedExamples[$fmt].Add($label) }
            }
            elseif ($fmt -eq 'NCGR') {
                $ncgrStats.Pass++
                $cells = @(@($result.Files) | Where-Object { ([string]$_).EndsWith('.png', [StringComparison]::OrdinalIgnoreCase) })
                $ncgrStats.CellFiles += $cells.Count
                if ($cells.Count -eq 0) { Add-Failure ($label + ': NCGR pass wrote no cell PNG') }
                $old = if ($oldByRid.ContainsKey($rid)) { $oldByRid[$rid] } else { $null }
                if ($null -ne $old -and $old.Status -eq 'refused') {
                    $ncgrStats.NewPass++
                    $namedExamples.NCGR.Add($label + ' [' + $cells.Count + ' cell(s)]')
                }
            }
        }
        else {
            $refused++
            if (-not $byFormatRefused.ContainsKey($fmt)) { $byFormatRefused[$fmt] = 0 }
            $byFormatRefused[$fmt]++
            if ($result.Status -ne 'refused') { Add-Failure ($label + ': unexpected status ' + $result.Status) }
            if (Test-Path -LiteralPath $dest) { Add-Failure ($label + ': refused row left destination files at ' + $dest) }
            $group = Classify-Refusal ([string]$result.Message)
            if (-not $refusalGroups.ContainsKey($group)) { $refusalGroups[$group] = 0 }
            $refusalGroups[$group]++
            if ($namedExamples.Refused.Count -lt 8) { $namedExamples.Refused.Add($label + ' [' + $group + ']') }
        }
        $old = if ($oldByRid.ContainsKey($rid)) { $oldByRid[$rid] } else { $null }
        if ($null -ne $old) {
            if ($old.Status -eq 'refused' -and $result.Status -eq 'pass') {
                $newlyPassed.Add($rid + ' ' + $fmt)
                $key = $old.RefusalGroup
                if (-not $newlyPassedGroups.ContainsKey($key)) { $newlyPassedGroups[$key] = 0 }
                $newlyPassedGroups[$key]++
                if ($newlyPassed.Count -le 25) { Write-Host ('NEW PASS: ' + $label + ' (' + $old.RefusalGroup + ' -> pass)') }
            }
            elseif ($old.Status -eq 'pass' -and $result.Status -eq 'refused') {
                $newlyRefused.Add($rid + ' ' + $fmt + ' ' + [string]$result.Message)
                Add-Failure ($label + ': regression, old pass is now refused: ' + [string]$result.Message)
            }
            elseif ($old.Status -eq 'refused' -and $result.Status -eq 'refused') {
                $newGroup = Classify-Refusal ([string]$result.Message)
                if (-not $oldStillRefusedGroups.ContainsKey($old.RefusalGroup)) { $oldStillRefusedGroups[$old.RefusalGroup] = 0 }
                $oldStillRefusedGroups[$old.RefusalGroup]++
                if ($newGroup -ne $old.RefusalGroup) { $oldGroupChanged.Add($label + ': ' + $old.RefusalGroup + ' -> ' + $newGroup) }
            }
        }
        if (($index + 1) % 500 -eq 0) { Write-Host ('  processed ' + ($index + 1) + '/' + $rows.Count + ' pass=' + $pass + ' refused=' + $refused + ' failures=' + $failures.Count) }
    }

    $partial = ($Only -ne 'all') -or ($Limit -gt 0)
    if (-not $partial -and $rows.Count -eq $allRows.Count) {
        if (-not $SkipExpectation) {
            if ($pass -ne 5205) { Add-Failure ('full pass count is ' + $pass + ', expected 5205') }
            if ($refused -ne 404) { Add-Failure ('full refused count is ' + $refused + ', expected 404') }
            if ($newlyPassed.Count -ne 522) { Add-Failure ('newly passed row count is ' + $newlyPassed.Count + ', expected 522') }
            $expectedGroups = @{ 'missing or ambiguous BNCL palette pairing' = 146; 'ambiguous palette bank binding' = 81; 'ambiguous tile-index fit' = 52; 'no fitting sibling BNCG tileset' = 15; 'OBJ sprite pairing ambiguous or unproved' = 86; 'unsupported affine object' = 14; 'incomplete NCGR tile coverage' = 10 }
            foreach ($key in $expectedGroups.Keys) {
                $got = if ($refusalGroups.ContainsKey($key)) { $refusalGroups[$key] } else { 0 }
                if ($got -ne $expectedGroups[$key]) { Add-Failure ('refusal group "' + $key + '" count is ' + $got + ', expected ' + $expectedGroups[$key]) }
            }
            if ($refusalGroups.ContainsKey('no confirmed converted export route') -and $refusalGroups['no confirmed converted export route'] -ne 0) { Add-Failure ('no confirmed converted export route rows remain') }
            $otherKeys = @($refusalGroups.Keys | Where-Object { -not $expectedGroups.ContainsKey($_) -and $_ -ne 'no confirmed converted export route' })
            foreach ($key in $otherKeys) { Add-Failure ('unexpected refusal group "' + $key + '" with ' + $refusalGroups[$key] + ' row(s)') }
        }
        if ($pngFilesDecoded -lt 900) { Add-Failure ('only ' + $pngFilesDecoded + ' PNG output files were decoded') }
    }
    $partialFolders = @(Get-ChildItem -LiteralPath $rowsRoot -Recurse -Force -Directory -Filter '*.dqix-partial-*' -ErrorAction SilentlyContinue)
    if ($partialFolders.Count -gt 0) { Add-Failure ('partial folders remain: ' + $partialFolders.Count) }

    $summary = [ordered]@{
        RomPath = $RomPath
        InventoryPath = $InventoryPath
        ManifestPath = $ManifestPath
        Filter = $Only
        Limit = $Limit
        RowsProcessed = $rows.Count
        Pass = $pass
        Refused = $refused
        PassByFormat = $byFormatPass
        RefusedByFormat = $byFormatRefused
        Converters = $converterCounts
        RefusalGroups = $refusalGroups
        Palette = $paletteStats
        Ncgr = $ncgrStats
        PngOutputFilesDecoded = $pngFilesDecoded
        NewlyPassedCount = $newlyPassed.Count
        NewlyPassedByOldGroup = $newlyPassedGroups
        NewlyRefusedCount = $newlyRefused.Count
        StillRefusedByOldGroup = $oldStillRefusedGroups
        OldGroupChanged = $oldGroupChanged.ToArray()
        NamedExamples = [ordered]@{
            BNCL = $namedExamples.BNCL.ToArray()
            NCLR = $namedExamples.NCLR.ToArray()
            NCGR = $namedExamples.NCGR.ToArray()
            Refused = $namedExamples.Refused.ToArray()
        }
        FailureCount = $failures.Count
        Failures = $failures.ToArray()
        RowsFolder = if ($KeepOutputs) { $rowsRoot } else { '' }
    }
    if (![String]::IsNullOrWhiteSpace($SummaryOutPath)) {
        $summaryDir = Split-Path -Parent $SummaryOutPath
        if ($summaryDir -and -not (Test-Path -LiteralPath $summaryDir)) { [void][IO.Directory]::CreateDirectory($summaryDir) }
        [IO.File]::WriteAllText($SummaryOutPath, ($summary | ConvertTo-Json -Depth 8), (New-Object Text.UTF8Encoding($false)))
    }
    Write-Host ''
    Write-Host ('SUMMARY pass=' + $pass + ' refused=' + $refused + ' newlyPassed=' + $newlyPassed.Count + ' failures=' + $failures.Count + ' pngDecoded=' + $pngFilesDecoded)
    Write-Host ('  pass by format: ' + (($byFormatPass.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join ' '))
    Write-Host ('  refused by format: ' + (($byFormatRefused.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join ' '))
    Write-Host ('  refusal groups: ' + (($refusalGroups.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join '; '))
    Write-Host ('  converters: ' + (($converterCounts.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join ' '))
    Write-Host ('  palette: pass=' + $paletteStats.Pass + ' BNCL=' + $paletteStats.BNCL + ' NCLR=' + $paletteStats.NCLR + ' pcmp=' + $paletteStats.Pcmp + ' jsonOk=' + $paletteStats.JsonOk + ' swatchOk=' + $paletteStats.SwatchOk + ' pixels=' + $paletteStats.Pixels)
    Write-Host ('  ncgr: pass=' + $ncgrStats.Pass + ' cellFiles=' + $ncgrStats.CellFiles + ' newPass=' + $ncgrStats.NewPass)
    Write-Host ('  newly passed: ' + (($newlyPassedGroups.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join '; '))
    Write-Host ('  still refused by old group: ' + (($oldStillRefusedGroups.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join '; '))
    if ($failures.Count -gt 0) {
        Write-Host ('FAILED with ' + $failures.Count + ' failure(s).')
        exit 2
    }
    Write-Host 'PASS: consolidated conversions verified through independent readers.'
    exit 0
}
finally {
    if ($null -ne $session) { try { $session.Dispose() } catch { } }
    try { $page.Dispose() } catch { }
    if (-not $KeepOutputs) {
        try { if (Test-Path -LiteralPath $WorkRoot) { Remove-Item -LiteralPath $WorkRoot -Recurse -Force } } catch { }
    }
}
