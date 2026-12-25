<# .SYNOPSIS
Real-ROM proof run for every not_applicable row in the coverage ledger.

.DESCRIPTION
Covers all 7,728 ledger rows whose converted_export_common_format is not_applicable:
  7,463 unreferenced ROM gap rows (7,461 erased-0xFF alignment padding, 1 erased-0xFF ROM tail,
  1 DSi extended-header metadata slot) and 265 unknown rows under Subversion .svn metadata paths.
Every gap row is checked against the pinned real ROM bytes and SHA-256. Every .svn row is
materialized from the real archive with DqixAllFilesStore, hashed against the inventory/ledger,
and checked against its Subversion administrative layout and byte signature. Writes one proof
TSV row per not_applicable row and a summary TSV. No ROM-derived asset is written to the repo.

Needs Windows PowerShell -STA (for the compiled DqixAllFilesStore helper) and the pinned ROM,
workspace and inventory. Exit code 0 means every row passed its structural proof.
#>
[CmdletBinding()]
param(
    [string]$Inventory = 'C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json',
    [string]$Workspace = 'C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f',
    [string]$Rom = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$LedgerPath = '',
    [string]$ProofPath = '',
    [string]$SummaryPath = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ProofPath)) { $ProofPath = Join-Path $Workbench 'non-applicable-proof-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($SummaryPath)) { $SummaryPath = Join-Path $Workbench 'non-applicable-proof-2026-12-25-summary.tsv' }
foreach ($path in @($Inventory, $Rom, $LedgerPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace is missing: ' + $Workspace) }
if ($null -eq ('DqixAllFilesStore' -as [type]) -or $null -eq ('DqixResourceAccess' -as [type])) {
    Push-Location $RepoRoot
    try { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}
Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -AssemblyName System.Security

function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Clean([object]$Value) {
    if ($null -eq $Value) { return '' }
    return ([string]$Value).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ').Trim()
}
function Write-Tsv([string]$Path, [string[]]$Header, [System.Collections.Generic.List[string[]]]$Rows) {
    $text = New-Object System.Text.StringBuilder
    [void]$text.AppendLine(($Header -join "`t"))
    foreach ($row in $Rows) {
        $cells = New-Object string[] $Header.Count
        for ($i = 0; $i -lt $Header.Count; $i++) { $cells[$i] = if ($i -lt $row.Length) { Clean $row[$i] } else { '' } }
        [void]$text.AppendLine(($cells -join "`t"))
    }
    [IO.File]::WriteAllText($Path, $text.ToString(), (New-Object System.Text.UTF8Encoding($false)))
}
function Header-Hex([byte[]]$Bytes) {
    if ($null -eq $Bytes -or $Bytes.Length -eq 0) { return '(empty)' }
    $count = [Math]::Min(32, $Bytes.Length)
    $parts = New-Object string[] $count
    for ($i = 0; $i -lt $count; $i++) { $parts[$i] = $Bytes[$i].ToString('X2') }
    return ($parts -join ' ')
}
function Read-RomRange([IO.FileStream]$Stream, [int64]$Offset, [int]$Length) {
    if ($Offset -lt 0 -or $Length -lt 0 -or ($Offset + $Length) -gt $Stream.Length) { throw ('ROM range is outside the file: offset=' + $Offset + ' length=' + $Length) }
    $buffer = New-Object byte[] $Length
    [void]$Stream.Seek($Offset, [IO.SeekOrigin]::Begin)
    $read = 0
    while ($read -lt $Length) {
        $got = $Stream.Read($buffer, $read, $Length - $read)
        if ($got -le 0) { throw ('short ROM read at ' + $Offset + ': ' + $read + '/' + $Length) }
        $read += $got
    }
    return ,$buffer
}

$NaPaddingReason = 'erased-0xFF inter-file alignment padding to 512-byte file boundary'
$NaTailReason = 'erased-0xFF ROM tail'
$NaDsiReason = 'DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset'
$NaSvnReason = 'Subversion administrative metadata path (.svn) inside an archive container; version-control working copy with .svn-base payload, not a game resource'

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$byId = @{}
foreach ($entry in $inv.Entries) { $byId[[string]$entry.ResourceId] = $entry }
$ledgerRows = New-Object 'System.Collections.Generic.List[object]'
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Length; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        if ($f[$ci['converted_export_common_format']] -ne 'not_applicable') { continue }
        $ledgerRows.Add([pscustomobject]@{
            ResourceId = $f[$ci['resource_id']]
            ContentSha256 = $f[$ci['content_sha256']].ToLowerInvariant()
            OriginalPath = $f[$ci['original_path']]
            Family = $f[$ci['family']]
            Format = $f[$ci['format']]
            SizeBytes = [int64]$f[$ci['size_bytes']]
            NonGap = [string]$f[$ci['non_gap']]
            NaReason = [string]$f[$ci['not_applicable_reason']]
        })
    }
} finally { $parser.Close() }
$ledgerRows = @($ledgerRows | Sort-Object OriginalPath)
Write-Host ('not-applicable proof: ledger rows=' + $ledgerRows.Count + ' rom=' + (Get-Item -LiteralPath $Rom).Length + ' bytes')

$gapRows = @($ledgerRows | Where-Object { $_.Family -eq 'unreferenced' })
$svnRows = @($ledgerRows | Where-Object { $_.Family -ne 'unreferenced' })
if ($gapRows.Count -ne 7463) { throw ('expected 7,463 unreferenced gap not_applicable rows, got ' + $gapRows.Count) }
if ($svnRows.Count -ne 265) { throw ('expected 265 .svn not_applicable rows, got ' + $svnRows.Count) }
if (@($svnRows | Where-Object { $_.OriginalPath -notmatch '\.svn(/|$)' }).Count -ne 0) { throw 'a non-gap not_applicable row is not under a .svn path' }

$proofRows = New-Object 'System.Collections.Generic.List[string[]]'
$countPadding = 0; $countTail = 0; $countDsi = 0; $countFormat = 0; $countEntries = 0; $countWcprops = 0; $countPropBase = 0; $countTextBase = 0
$romStream = [IO.File]::OpenRead($Rom)
try {
    foreach ($row in $gapRows) {
        $entry = $byId[$row.ResourceId]
        if ($null -eq $entry) { throw ('inventory entry missing for ' + $row.ResourceId) }
        if ([string]$entry.SHA256 -ne $row.ContentSha256) { throw ('inventory/ledger SHA mismatch for ' + $row.ResourceId) }
        $m = [regex]::Match($row.OriginalPath, '^unreferenced/0x([0-9A-F]{8})\.\.0x([0-9A-F]{8})$')
        if (!$m.Success) { throw ('unexpected gap path ' + $row.OriginalPath) }
        $start = [Convert]::ToInt64($m.Groups[1].Value, 16)
        $end = [Convert]::ToInt64($m.Groups[2].Value, 16)
        $size = [int]($end - $start)
        if ($size -ne $row.SizeBytes -or $size -le 0) { throw ('gap size mismatch for ' + $row.ResourceId) }
        $bytes = Read-RomRange $romStream $start $size
        if ($bytes.Length -ne $size) { throw ('ROM read length mismatch for ' + $row.ResourceId) }
        $sha = Get-BytesSha256 $bytes
        if ($sha -ne $row.ContentSha256) { throw ('ROM bytes SHA mismatch for ' + $row.ResourceId + ': ' + $sha + ' vs ' + $row.ContentSha256) }
        $rule = ''; $check = ''; $reason = ''
        if ($row.ResourceId -eq 'gap:0x00000200' -and $start -eq 0x200 -and $end -eq 0x4000 -and $size -eq 15872) {
            $rule = 'dsi-extended-header'; $reason = $NaDsiReason
            $allFF = $true
            foreach ($b in $bytes) { if ($b -ne 0xFF) { $allFF = $false; break } }
            if ($allFF) { throw 'DSi extended-header slice is all 0xFF' }
            if ($row.NaReason -ne $NaDsiReason) { throw 'ledger DSi reason is wrong: [' + $row.NaReason + ']' }
            $check = 'ROM bytes SHA matches inventory; fixed DSi extended-header slot 0x200..0x4000 (15872 bytes), not all 0xFF; non-game platform metadata; header=' + (Header-Hex $bytes)
            $countDsi++
        } elseif ($row.ResourceId -eq 'gap:0x0F5F7C3C' -and $start -eq 0x0F5F7C3C -and $end -eq 0x10000000) {
            $rule = 'erased-rom-tail'; $reason = $NaTailReason
            foreach ($b in $bytes) { if ($b -ne 0xFF) { throw ('ROM tail row has a non-0xFF byte at offset ' + $start) } }
            if ($row.NaReason -ne $NaTailReason) { throw 'ledger ROM tail reason is wrong: [' + $row.NaReason + ']' }
            $check = 'all ' + $size + ' ROM bytes are 0xFF; end equals 0x10000000 ROM size; SHA matches inventory'
            $countTail++
        } else {
            $rule = 'erased-ff-alignment-padding'; $reason = $NaPaddingReason
            if ($size -lt 4 -or $size -gt 508 -or ($end % 512) -ne 0) { throw ('gap padding geometry is not proven for ' + $row.ResourceId) }
            foreach ($b in $bytes) { if ($b -ne 0xFF) { throw ('gap padding row has a non-0xFF byte: ' + $row.ResourceId) } }
            if ($row.NaReason -ne $NaPaddingReason) { throw ('ledger padding reason is wrong for ' + $row.ResourceId) }
            $check = 'all ' + $size + ' ROM bytes are 0xFF; size 4..508; range ends on a 512-byte file boundary (' + $end + '); SHA matches inventory'
            $countPadding++
        }
        $proofRows.Add([string[]]@($row.ResourceId, $row.OriginalPath, $row.Family, $row.Format, $rule, 'offset=0x' + $start.ToString('X8') + ' size=' + $size,
            $row.ContentSha256, 'yes', $check, $reason, 'ROM ' + $Rom))
    }
} finally { $romStream.Dispose() }

$session = [DqixResourceAccess]::Open($Rom)
$stage = Join-Path $env:TEMP ('dqix-nonapplicable-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($stage)
try {
    foreach ($row in $svnRows) {
        $entry = $byId[$row.ResourceId]
        if ($null -eq $entry) { throw ('inventory entry missing for ' + $row.ResourceId) }
        if ([string]$entry.SHA256 -ne $row.ContentSha256) { throw ('inventory/ledger SHA mismatch for ' + $row.ResourceId) }
        $staged = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $entry, $Workspace, $stage)
        try { $bytes = [IO.File]::ReadAllBytes($staged) } finally { try { Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue } catch { } }
        if ($bytes.Length -ne $row.SizeBytes) { throw ('materialized size mismatch for ' + $row.ResourceId) }
        $sha = Get-BytesSha256 $bytes
        if ($sha -ne $row.ContentSha256) { throw ('materialized SHA mismatch for ' + $row.ResourceId) }
        $path = $row.OriginalPath.Replace('\', '/')
        $dm = [regex]::Match($path, '\.svn/(.+)$')
        if (!$dm.Success) { throw ('not a .svn path: ' + $path) }
        $tail = $dm.Groups[1].Value
        $parts = @($tail.Split('/') | Where-Object { $_.Length -gt 0 })
        $kind = $parts[0]
        $rule = ''; $reason = ''; $check = ''
        if ($kind -eq 'format' -and $parts.Count -eq 1) {
            $text = [Text.Encoding]::ASCII.GetString($bytes)
            if ($bytes.Length -lt 2 -or $bytes.Length -gt 4 -or $text -notmatch '^[0-9]+\n$') { throw ('format file is not a Subversion format number: ' + $row.ResourceId + ' text=[' + $text + ']') }
            $rule = 'svn-format'; $reason = $NaSvnReason; $countFormat++
            $check = 'path uses .svn/format; ASCII version line ' + ([Convert]::ToInt32($text.Trim())) + ' followed by LF; SHA matches inventory'
        } elseif ($kind -eq 'entries' -and $parts.Count -eq 1) {
            $text = [Text.Encoding]::ASCII.GetString($bytes)
            if ($text -notmatch '^[0-9]+\n' -or $text.IndexOf("`n" + "dir" + "`n") -lt 0 -or $text.IndexOf('svn:') -lt 0) { throw ('entries file is not a Subversion entries file: ' + $row.ResourceId) }
            if ($bytes -contains 0) { throw ('entries file contains NUL bytes: ' + $row.ResourceId) }
            $rule = 'svn-entries'; $reason = $NaSvnReason; $countEntries++
            $check = 'path uses .svn/entries; ASCII Subversion entries text starts with format number, has dir/file records and svn: metadata/URL; SHA matches inventory; header=' + (Header-Hex $bytes)
        } elseif ($kind -eq 'all-wcprops' -and $parts.Count -eq 1) {
            $text = [Text.Encoding]::ASCII.GetString($bytes)
            if (!$text.StartsWith("K 25`nsvn:wc:ra_dav:version-url`n", [StringComparison]::Ordinal) -or $text.IndexOf('END') -lt 0) { throw ('all-wcprops is not Subversion property text: ' + $row.ResourceId) }
            $rule = 'svn-all-wcprops'; $reason = $NaSvnReason; $countWcprops++
            $check = 'path uses .svn/all-wcprops; ASCII Subversion property hash text with svn:wc:ra_dav:version-url and END; SHA matches inventory; header=' + (Header-Hex $bytes)
        } elseif ($kind -eq 'prop-base' -and $parts.Count -eq 2 -and $parts[1].EndsWith('.svn-base', [StringComparison]::Ordinal)) {
            $text = [Text.Encoding]::ASCII.GetString($bytes)
            if ($text -ne "K 13`nsvn:mime-type`nV 24`napplication/octet-stream`nEND`n") { throw ('prop-base is not a Subversion property file: ' + $row.ResourceId + ' text=[' + $text + ']') }
            $rule = 'svn-prop-base'; $reason = $NaSvnReason; $countPropBase++
            $check = 'path uses .svn/prop-base/*.svn-base; exact Subversion property hash text (svn:mime-type=application/octet-stream); SHA matches inventory; header=' + (Header-Hex $bytes)
        } elseif ($kind -eq 'text-base' -and $parts.Count -eq 2 -and $parts[1].EndsWith('.svn-base', [StringComparison]::Ordinal)) {
            $rule = 'svn-text-base'; $reason = $NaSvnReason; $countTextBase++
            $check = 'path uses .svn/text-base/*.svn-base; Subversion working-copy base copy outside the game asset namespace; SHA matches inventory; ' + $bytes.Length + ' bytes; header=' + (Header-Hex $bytes)
        } else {
            throw ('unexpected .svn layout for ' + $row.ResourceId + ': ' + $path)
        }
        if ($row.NaReason -ne $NaSvnReason) { throw ('ledger .svn reason is wrong for ' + $row.ResourceId + ': [' + $row.NaReason + ']') }
        $proofRows.Add([string[]]@($row.ResourceId, $row.OriginalPath, $row.Family, $row.Format, $rule, 'container member materialized; size=' + $bytes.Length,
            $row.ContentSha256, 'yes', $check, $reason, 'ROM ' + $Rom + ' + workspace ' + $Workspace))
    }
} finally { $session.Dispose(); Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }

$proofHeader = @('resource_id','original_path','family','format','rule','location','size_bytes','sha256','sha256_match','structural_check','not_applicable_reason','source')
Write-Tsv $ProofPath $proofHeader $proofRows

$summaryRows = New-Object 'System.Collections.Generic.List[string[]]'
$summaryRows.Add([string[]]@('dsi-extended-header', [string]$countDsi, $NaDsiReason))
$summaryRows.Add([string[]]@('erased-rom-tail', [string]$countTail, $NaTailReason))
$summaryRows.Add([string[]]@('erased-ff-alignment-padding', [string]$countPadding, $NaPaddingReason))
$summaryRows.Add([string[]]@('svn-format', [string]$countFormat, $NaSvnReason))
$summaryRows.Add([string[]]@('svn-entries', [string]$countEntries, $NaSvnReason))
$summaryRows.Add([string[]]@('svn-all-wcprops', [string]$countWcprops, $NaSvnReason))
$summaryRows.Add([string[]]@('svn-prop-base', [string]$countPropBase, $NaSvnReason))
$summaryRows.Add([string[]]@('svn-text-base', [string]$countTextBase, $NaSvnReason))
Write-Tsv $SummaryPath @('rule','rows','not_applicable_reason') $summaryRows

if (($countDsi + $countTail + $countPadding + $countFormat + $countEntries + $countWcprops + $countPropBase + $countTextBase) -ne 7728) { throw 'summary count does not equal 7,728' }
if ($countDsi -ne 1 -or $countTail -ne 1 -or $countPadding -ne 7461 -or ($countFormat + $countEntries + $countWcprops + $countPropBase + $countTextBase) -ne 265) { throw 'rule counts do not match 1/1/7461 + 265' }
Write-Host ('PASS not-applicable proof rows=7728 gap=' + ($countPadding + $countTail + $countDsi) + ' svn=' + ($countFormat + $countEntries + $countWcprops + $countPropBase + $countTextBase) + ' proof=' + $ProofPath)
