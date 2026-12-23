<# .SYNOPSIS
Real-ROM proof run for the sound common-format exports (BEFF CSV/JSON/raw, SADL CSV/JSON/raw,
SSEQ MIDI, and sample/stream WAV), with independent Python readers.

.DESCRIPTION
Reads the prepared build under -Workspace (UNPACKED/data/data/...), exports a broad set from each
sound family into a temporary audit folder, and checks every output with third-party or standard
readers outside the app:
  - BEFF effect tables: every ledger effect-table row exported through DqixBeffPreviewPanel as CSV,
    JSON and raw bytes; Python's csv and json readers check header, typed columns and row values,
    and raw SHA-256 equals the ledger source hash.
  - Sound defines: every ledger sound-defines row through DqixSoundDefinesPreviewPanel; the three
    #def files export CSV/JSON/raw and are checked; sound_data.sadl stays an exact refusal and its
    raw bytes are exported.
  - MIDI: every used sequence in bgm.sdat, se_btl.sdat and se_norm.sdat exported through
    DqixMidiExport, plus the browser-row Export MIDI path for bgm Sequence 1. Python mido opens
    every file and checks type 1, track count, note-on count, tempo count and control event count.
  - WAV: every decoded stream and sample in the three SDATs exported through the audio panel's
    Export WAV path. Python wave checks PCM 16-bit, channels, rate, frame count and duration.
  - Raw: first stream where present and first sample per SDAT exported with Export native and SHA-256 checked.

Writes a per-row manifest (-ManifestPath) and an audio proof summary (-AudioProofPath). Needs
Windows PowerShell -STA, Python 3 (py -3) and the mido package (pass -MidoPath if installed in a
folder other than %TEMP%\mido_pkg). No ROM-derived output is written into the repository except
the metadata manifests.
#>
[CmdletBinding()]
param(
    [string]$Workspace = 'C:/Users/johnn/Desktop/dqix modding/DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab',
    [string]$LedgerPath = '',
    [string]$ManifestPath = '',
    [string]$AudioProofPath = '',
    [string]$AuditDir = '',
    [string]$MidoPath = (Join-Path $env:TEMP 'mido_pkg')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $RepoRoot 'docs\workbench\coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $RepoRoot 'docs\workbench\export-sound-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($AudioProofPath)) { $AudioProofPath = Join-Path $RepoRoot 'docs\workbench\export-sound-common-format-audio-proof-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($AuditDir)) { $AuditDir = Join-Path $env:TEMP ('dqix-sound-common-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$unpacked = Join-Path $Workspace 'UNPACKED'
$soundDir = Join-Path $unpacked 'data\data\sound'
if (!(Test-Path -LiteralPath (Join-Path $soundDir 'bgm.sdat') -PathType Leaf)) { throw "Prepared ROM not found under $unpacked" }
if (!(Test-Path -LiteralPath $LedgerPath -PathType Leaf)) { throw "Ledger not found: $LedgerPath" }
$verifier = Join-Path $PSScriptRoot 'Verify-DqixSoundCommonFormatOutputs.py'
if (!(Test-Path -LiteralPath $verifier -PathType Leaf)) { throw "Independent verifier not found: $verifier" }
if ($null -eq ('DqixMidiExport' -as [type])) { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') }

$audit = [IO.Path]::GetFullPath($AuditDir)
if (Test-Path -LiteralPath $audit) { Remove-Item -LiteralPath $audit -Recurse -Force }
$beffDir = Join-Path $audit 'beff'; $sadlDir = Join-Path $audit 'sadl'; $midiDir = Join-Path $audit 'midi'; $wavDir = Join-Path $audit 'wav'
foreach ($dir in @($audit, $beffDir, $sadlDir, $midiDir, $wavDir)) { [void][IO.Directory]::CreateDirectory($dir) }

function Get-Sha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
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

# Read only the ledger rows of the families this proof covers.
$beffLedger = New-Object 'System.Collections.Generic.List[object]'
$sadlLedger = New-Object 'System.Collections.Generic.List[object]'
Add-Type -AssemblyName Microsoft.VisualBasic
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Length; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        $fam = $f[$ci['family']]
        if ($fam -ne 'effect-table' -and $fam -ne 'sound-defines') { continue }
        $item = [pscustomobject]@{
            ResourceId = $f[$ci['resource_id']]; Family = $fam; OriginalPath = $f[$ci['original_path']]
            ContentSha256 = $f[$ci['content_sha256']].ToLowerInvariant(); SizeBytes = [int64]$f[$ci['size_bytes']]
        }
        if ($fam -eq 'effect-table') { $beffLedger.Add($item) } else { $sadlLedger.Add($item) }
    }
} finally { $parser.Close() }
Write-Host ("ledger rows: effect-table={0} sound-defines={1}" -f $beffLedger.Count, $sadlLedger.Count)
if ($beffLedger.Count -ne 107) { throw ("expected 107 effect-table ledger rows, got " + $beffLedger.Count) }
if ($sadlLedger.Count -ne 4) { throw ("expected 4 sound-defines ledger rows, got " + $sadlLedger.Count) }

$plan = [ordered]@{
    beff = New-Object 'System.Collections.Generic.List[object]'
    sadl = New-Object 'System.Collections.Generic.List[object]'
    midi = New-Object 'System.Collections.Generic.List[object]'
    wav = New-Object 'System.Collections.Generic.List[object]'
    raw_anchors = New-Object 'System.Collections.Generic.List[object]'
}
$manifestRows = New-Object 'System.Collections.Generic.List[object]'

# ---------------------------------------------------------------- BEFF effect tables
$beffPanel = New-Object DqixBeffPreviewPanel
$beffOrder = New-Object 'System.Collections.Generic.List[object]'
$beffNumber = 0
foreach ($row in $beffLedger) {
    $beffNumber++
    $id = 'beff-{0:D3}' -f $beffNumber
    $path = [string]$row.OriginalPath
    $bang = $path.IndexOf('!')
    if ($bang -lt 0) { throw "effect-table path has no archive member separator: $path" }
    $archiveRel = $path.Substring(0, $bang)
    $member = $path.Substring($bang + 1)
    $archivePath = Join-Path $unpacked ($archiveRel.Replace('/', '\'))
    $preview = $beffPanel.ShowMember($archivePath, $member)
    if ($preview.Status -ne 'ok') { throw ("BEFF preview refused for " + $path + ": " + $preview.Reason) }
    if ($preview.SourceSHA256.ToLowerInvariant() -ne $row.ContentSha256) { throw ("BEFF source hash differs from ledger for " + $path) }
    $csv = Join-Path $beffDir ($id + '.csv'); $json = Join-Path $beffDir ($id + '.json'); $raw = Join-Path $beffDir ($id + '.beff')
    [void]$beffPanel.ExportCsvTo($csv); [void]$beffPanel.ExportJsonTo($json); [void]$beffPanel.ExportRawTo($raw)
    $entry = [ordered]@{
        id = $id; original_path = $path; variant = $preview.Variant; rows = $preview.Rows.Count
        source_sha256 = $preview.SourceSHA256.ToLowerInvariant(); source_bytes = $preview.StoredLength
        csv = $csv; json = $json; raw = $raw
    }
    $plan.beff.Add($entry)
    $beffOrder.Add([pscustomobject]@{ Id = $id; Row = $row; Variant = $preview.Variant; Rows = $preview.Rows.Count })
}
$beffPanel.Dispose()
Write-Host ("BEFF exported: {0} files (CSV/JSON/raw each)" -f $beffOrder.Count)

# ---------------------------------------------------------------- Sound defines
$sadlPanel = New-Object DqixSoundDefinesPreviewPanel
$sadlNumber = 0
foreach ($row in $sadlLedger) {
    $sadlNumber++
    $id = 'sadl-{0:D2}' -f $sadlNumber
    $path = [string]$row.OriginalPath
    $loosePath = Join-Path $unpacked ($path.Replace('/', '\'))
    $preview = $sadlPanel.ShowMember($loosePath, [IO.Path]::GetFileName($loosePath))
    $raw = Join-Path $sadlDir ($id + '.sadl')
    if ($preview.Status -eq 'ok') {
        if ($preview.SourceSHA256.ToLowerInvariant() -ne $row.ContentSha256) { throw ("SADL source hash differs from ledger for " + $path) }
        $csv = Join-Path $sadlDir ($id + '.csv'); $json = Join-Path $sadlDir ($id + '.json')
        [void]$sadlPanel.ExportCsvTo($csv); [void]$sadlPanel.ExportJsonTo($json); [void]$sadlPanel.ExportRawTo($raw)
        $entry = [ordered]@{
            id = $id; original_path = $path; status = 'pass'; variant = '#def'; rows = $preview.Rows.Count
            reason = ''; source_sha256 = $preview.SourceSHA256.ToLowerInvariant(); source_bytes = $preview.StoredLength
            csv = $csv; json = $json; raw = $raw
        }
        Write-Host ("SADL pass: {0} rows={1}" -f $path, $preview.Rows.Count)
    } else {
        # The refused file keeps a raw export beside the refused converted export.
        [void]$sadlPanel.ExportRawTo($raw)
        $entry = [ordered]@{
            id = $id; original_path = $path; status = 'refused'; variant = 'SADL'; rows = 0
            reason = $preview.Reason; source_sha256 = $row.ContentSha256; source_bytes = $row.SizeBytes
            csv = (Join-Path $sadlDir ($id + '.csv')); json = (Join-Path $sadlDir ($id + '.json')); raw = $raw
        }
        Write-Host ("SADL refused: {0} reason={1}" -f $path, $preview.Reason)
    }
    $plan.sadl.Add($entry)
}
$sadlPanel.Dispose()

# ---------------------------------------------------------------- MIDI: all used sequences
$midiTotals = [ordered]@{}
$midiFilesTotal = 0
$anchorEntry = $null
foreach ($sdatName in @('bgm.sdat', 'se_btl.sdat', 'se_norm.sdat')) {
    $sdatPath = Join-Path $soundDir $sdatName
    $bytes = [IO.File]::ReadAllBytes($sdatPath)
    $archive = [DqixSdat]::Read($bytes, $sdatName)
    $stem = [IO.Path]::GetFileNameWithoutExtension($sdatName)
    $stat = [ordered]@{ files = 0; bytes = [int64]0; notes = 0; tracks = 0; tempos = 0; controls = 0; controlMessages = 0; unmapped = 0 }
    $seqIds = [DqixSdatIndex]::ListFileIds($bytes, 0)
    for ($i = 0; $i -lt $seqIds.Length; $i++) {
        if ($seqIds[$i] -lt 0) { continue }
        $seq = [DqixSseq]::ReadSdatSequence($bytes, $i, $sdatName)
        $dest = Join-Path $midiDir ($stem + '-seq-' + $i + '.mid')
        $result = [DqixMidiExport]::Export($seq, $dest)
        $id = $stem + '-seq-' + $i
        $plan.midi.Add([ordered]@{
            id = $id; path = $dest; tracks = $result.Tracks; notes = $result.Notes; tempos = $result.TempoEvents
            controls = $result.ControlEvents; unmapped = $result.UnmappedControlEvents; control_messages = $result.ControlMessages; bytes = $result.Bytes
        })
        $stat.files++; $stat.bytes += $result.Bytes; $stat.notes += $result.Notes; $stat.tracks += $result.Tracks
        $stat.tempos += $result.TempoEvents; $stat.controls += $result.ControlEvents
        $stat.controlMessages += $result.ControlMessages; $stat.unmapped += $result.UnmappedControlEvents
        if ($sdatName -eq 'bgm.sdat' -and $i -eq 1) {
            $anchorEntry = [pscustomobject]@{ Id = $id; Path = $dest; Tracks = $result.Tracks; Notes = $result.Notes; Tempos = $result.TempoEvents; Controls = $result.ControlEvents; Unmapped = $result.UnmappedControlEvents; ControlMessages = $result.ControlMessages; Bytes = $result.Bytes; Sha256 = (Get-FileSha256 $dest) }
        }
    }
    $archiveIndexes = [DqixSdatIndex]::ListFileIds($bytes, 1)
    for ($ai = 0; $ai -lt $archiveIndexes.Length; $ai++) {
        if ($archiveIndexes[$ai] -lt 0) { continue }
        $effects = [DqixSseqArchive]::Read($bytes, $ai, $sdatName)
        foreach ($record in $effects.EntryList) {
            if (!$record.Used) { continue }
            $seq = [DqixSseq]::ReadArchiveEntry($effects, $record.Index, $sdatName)
            $dest = Join-Path $midiDir ($stem + '-se-' + $ai + '-' + $record.Index + '.mid')
            $result = [DqixMidiExport]::Export($seq, $dest)
            $id = $stem + '-se-' + $ai + '-' + $record.Index
            $plan.midi.Add([ordered]@{
                id = $id; path = $dest; tracks = $result.Tracks; notes = $result.Notes; tempos = $result.TempoEvents
                controls = $result.ControlEvents; unmapped = $result.UnmappedControlEvents; control_messages = $result.ControlMessages; bytes = $result.Bytes
            })
            $stat.files++; $stat.bytes += $result.Bytes; $stat.notes += $result.Notes; $stat.tracks += $result.Tracks
            $stat.tempos += $result.TempoEvents; $stat.controls += $result.ControlEvents
            $stat.controlMessages += $result.ControlMessages; $stat.unmapped += $result.UnmappedControlEvents
        }
    }
    $midiTotals[$sdatName] = $stat
    $midiFilesTotal += $stat.files
    Write-Host ("MIDI {0}: {1} file(s), {2} note(s), {3} mapped control event(s), {4} unmapped" -f $sdatName, $stat.files, $stat.notes, $stat.controls, $stat.unmapped)
}
if ($anchorEntry -eq $null) { throw 'bgm.sdat sequence 1 was not exported; cannot check the browser-row MIDI anchor.' }

# Browser row path: select bgm.sdat in the audio panel and export Sequence 1 with Export MIDI.
$browser = [DqixAudioBrowser]::new()
try {
    $browser.LoadFromDirectory($soundDir)
    $browser.SelectEntry('bgm.sdat')
    $browser.SelectSequence(1)
    $uiMidi = Join-Path $midiDir 'ui-anchor.mid'
    [void]$browser.ExportSelectedMidiTo($uiMidi)
    $plan.midi.Add([ordered]@{
        id = 'ui-anchor'; path = $uiMidi; compare_path = $anchorEntry.Path
        tracks = $anchorEntry.Tracks; notes = $anchorEntry.Notes; tempos = $anchorEntry.Tempos
        controls = $anchorEntry.Controls; unmapped = $anchorEntry.Unmapped; control_messages = $anchorEntry.ControlMessages; bytes = $anchorEntry.Bytes
    })
    Write-Host ("MIDI browser anchor: {0} track(s), {1} note(s)" -f $anchorEntry.Tracks, $anchorEntry.Notes)

    # ------------------------------------------------------------ WAV: every decoded stream and sample
    $wavTotals = [ordered]@{}
    $rawAnchors = New-Object 'System.Collections.Generic.List[object]'
    $rawBytesTotal = 0
    foreach ($sdatName in @('bgm.sdat', 'se_btl.sdat', 'se_norm.sdat')) {
        $sdatPath = Join-Path $soundDir $sdatName
        $bytes = [IO.File]::ReadAllBytes($sdatPath)
        $archive = [DqixSdat]::Read($bytes, $sdatName)
        $stem = [IO.Path]::GetFileNameWithoutExtension($sdatName)
        $browser.SelectEntry($sdatName)
        $expectedParts = $archive.Streams.Count + $archive.Samples.Count + $archive.SsbrList.Count
        if ($browser.PartCount -ne $expectedParts) { throw ("part count mismatch for " + $sdatName + ": panel " + $browser.PartCount + ', direct ' + $expectedParts) }
        $wavStat = [ordered]@{ files = 0; bytes = [int64]0; frames = [int64]0; durationMs = 0.0; rates = @(); streams = 0; samples = 0 }
        $rates = New-Object 'System.Collections.Generic.HashSet[int]'
        for ($i = 0; $i -lt $archive.Streams.Count; $i++) {
            $stream = $archive.Streams[$i]
            $browser.SelectPart($i)
            $dest = Join-Path $wavDir ($stem + '-strm-' + $stream.Index + '.wav')
            [void]$browser.ExportSelectedWavTo($dest)
            $frames = $stream.NumSamples
            if ($frames -le 0) { $pcm = [DqixAudioDecode]::DecodeStream($bytes, $stream); $frames = [int]($pcm.Length / [Math]::Max(1, $stream.Channels)) }
            $id = $stem + '-strm-' + $stream.Index
            $plan.wav.Add([ordered]@{ id = $id; path = $dest; channels = $stream.Channels; rate = $stream.Rate; frames = $frames })
            $wavStat.files++; $wavStat.bytes += (Get-Item -LiteralPath $dest).Length; $wavStat.frames += $frames
            $wavStat.durationMs += ($frames * 1000.0 / $stream.Rate); [void]$rates.Add($stream.Rate); $wavStat.streams++
            if ($i -eq 0) {
                $browser.SelectPart($i)
                $native = $browser.SelectedNativeBytes()
                $rawDest = Join-Path $wavDir ($stem + '-strm-' + $stream.Index + '.strm')
                [void]$browser.ExportSelectedNativeTo($rawDest)
                $expectedSha = Get-Sha256 $native
                $plan.raw_anchors.Add([ordered]@{ id = $id; path = $rawDest; expected_sha256 = $expectedSha; bytes = $native.Length })
                $rawAnchors.Add([pscustomobject]@{ Name = $stem + ' first stream'; Bytes = $native.Length }); $rawBytesTotal += $native.Length
            }
        }
        for ($j = 0; $j -lt $archive.Samples.Count; $j++) {
            $sample = $archive.Samples[$j]
            $partIndex = $archive.Streams.Count + $j
            $browser.SelectPart($partIndex)
            $dest = Join-Path $wavDir ($stem + '-war' + $sample.WaveArchive + '-sample-' + $sample.Index + '.wav')
            [void]$browser.ExportSelectedWavTo($dest)
            $stored = if ($sample.StoredBytes -gt 0) { $sample.StoredBytes } else { $sample.ByteLength }
            $frames = if ($sample.Codec -eq 0) { $stored } elseif ($sample.Codec -eq 1) { [int][Math]::Floor($stored / 2) } elseif ($sample.Codec -eq 2) { [Math]::Max(0, $stored - 4) * 2 } else { throw ("sample codec " + $sample.Codec + " is not decoded") }
            $id = $stem + '-war' + $sample.WaveArchive + '-sample-' + $sample.Index
            $plan.wav.Add([ordered]@{ id = $id; path = $dest; channels = 1; rate = $sample.Rate; frames = $frames })
            $wavStat.files++; $wavStat.bytes += (Get-Item -LiteralPath $dest).Length; $wavStat.frames += $frames
            $wavStat.durationMs += ($frames * 1000.0 / $sample.Rate); [void]$rates.Add($sample.Rate); $wavStat.samples++
            if ($j -eq 0) {
                $browser.SelectPart($partIndex)
                $native = $browser.SelectedNativeBytes()
                $rawDest = Join-Path $wavDir ($stem + '-war' + $sample.WaveArchive + '-sample-' + $sample.Index + '.swav')
                [void]$browser.ExportSelectedNativeTo($rawDest)
                $expectedSha = Get-Sha256 $native
                $plan.raw_anchors.Add([ordered]@{ id = $id; path = $rawDest; expected_sha256 = $expectedSha; bytes = $native.Length })
                $rawAnchors.Add([pscustomobject]@{ Name = $stem + ' first sample'; Bytes = $native.Length }); $rawBytesTotal += $native.Length
            }
        }
        $wavStat.rates = @($rates | Sort-Object)
        $wavTotals[$sdatName] = $wavStat
        Write-Host ("WAV {0}: {1} file(s), {2} stream(s), {3} sample(s), {4} frame(s)" -f $sdatName, $wavStat.files, $wavStat.streams, $wavStat.samples, $wavStat.frames)
    }
} finally { $browser.Dispose() }

# ---------------------------------------------------------------- independent verification
$planPath = Join-Path $audit 'plan.json'
$resultPath = Join-Path $audit 'result.json'
[IO.File]::WriteAllText($planPath, ($plan | ConvertTo-Json -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
$pyArgs = @('-3', $verifier, '--plan', $planPath, '--result', $resultPath)
if (![string]::IsNullOrWhiteSpace($MidoPath) -and (Test-Path -LiteralPath $MidoPath -PathType Container)) { $pyArgs += @('--mido-dir', $MidoPath) }
& py @pyArgs
$pyCode = $LASTEXITCODE
if ($pyCode -ne 0) {
    $detail = if (Test-Path -LiteralPath $resultPath) { [IO.File]::ReadAllText($resultPath) } else { 'no result file' }
    throw ("independent verifier failed (exit " + $pyCode + "): " + $detail)
}
$verified = [IO.File]::ReadAllText($resultPath) | ConvertFrom-Json
if (-not $verified.ok) { throw 'independent verifier reported failures' }

# ---------------------------------------------------------------- per-row manifest (BEFF + SADL)
$manifestHeader = @('family','original_path','status','rows','variant','content_sha256','raw_bytes','raw_sha256','csv_bytes','csv_sha256','json_bytes','json_sha256','verifier','note')
$rowsOut = New-Object 'System.Collections.Generic.List[string[]]'
foreach ($item in $beffOrder) {
    $r = $verified.beff.files.PSObject.Properties[$item.Id].Value
    $entry = $plan.beff | Where-Object { $_.id -eq $item.Id } | Select-Object -First 1
    $rowsOut.Add([string[]]@('effect-table', $item.Row.OriginalPath, 'pass', [string]$item.Rows, $item.Variant, $item.Row.ContentSha256,
        [string]$r.raw_bytes, $r.raw_sha256, [string]$r.csv_bytes, $r.csv_sha256, [string]$r.json_bytes, $r.json_sha256,
        'python csv+json + raw SHA-256', ('BEFF ' + $item.Variant + '; typed CSV/JSON rows match the decoded table; raw matches stored bytes')))
}
foreach ($entry in $plan.sadl) {
    $r = $verified.sadl.files.PSObject.Properties[$entry.id].Value
    if ($entry.status -eq 'pass') {
        $rowsOut.Add([string[]]@('sound-defines', $entry.original_path, 'pass', [string]$entry.rows, '#def', $entry.source_sha256,
            [string]$r.raw_bytes, $r.raw_sha256, [string]$r.csv_bytes, $r.csv_sha256, [string]$r.json_bytes, $r.json_sha256,
            'python csv+json + raw SHA-256', 'SADL #define rows; typed CSV/JSON match the decoded table; raw matches stored bytes'))
    } else {
        $rowsOut.Add([string[]]@('sound-defines', $entry.original_path, 'refused', '0', 'SADL', $entry.source_sha256,
            [string]$r.raw_bytes, $r.raw_sha256, '', '', '', '',
            'refused (no CSV/JSON written); raw SHA-256 checked', $entry.reason))
    }
}
Write-Tsv $ManifestPath $manifestHeader $rowsOut

# ---------------------------------------------------------------- audio proof summary
$audioHeader = @('family','source','status','files','bytes','notes','tracks','tempos','control_messages','unmapped_controls','frames','duration_ms','verifier','note')
$audioRows = New-Object 'System.Collections.Generic.List[string[]]'
$midoVersion = [string]$verified.mido_version
foreach ($sdatName in @('bgm.sdat', 'se_btl.sdat', 'se_norm.sdat')) {
    $st = $midiTotals[$sdatName]
    if ($st.files -gt 0) {
        $audioRows.Add([string[]]@('audio-midi', $sdatName, 'pass', [string]$st.files, [string]$st.bytes, [string]$st.notes, [string]$st.tracks,
            [string]$st.tempos, [string]$st.controlMessages, [string]$st.unmapped, '', '', ('python mido ' + $midoVersion),
            'all used SSEQ sequences exported as SMF type 1 at 96 ticks/quarter; mido read every file and matched track, note, tempo and control counts'))
    }
}
$uiResult = $verified.midi.files.PSObject.Properties['ui-anchor'].Value
$audioRows.Add([string[]]@('audio-midi', 'bgm.sdat!Sequence 1 (browser row Export MIDI)', 'pass', '1', [string]$anchorEntry.Bytes, [string]$anchorEntry.Notes, [string]$anchorEntry.Tracks,
    [string]$anchorEntry.Tempos, [string]$anchorEntry.ControlMessages, [string]$anchorEntry.Unmapped, '', '', ('python mido ' + $midoVersion + ' + SHA-256 equals direct export'),
    'browser-row Export MIDI path; bytes equal the direct DqixMidiExport file; anchor opens in mido with the right track and note counts'))
foreach ($sdatName in @('bgm.sdat', 'se_btl.sdat', 'se_norm.sdat')) {
    $st = $wavTotals[$sdatName]
    $audioRows.Add([string[]]@('audio-wav', $sdatName, 'pass', [string]$st.files, [string]$st.bytes, '', '', '', '', '', [string]$st.frames,
        ([Math]::Round($st.durationMs, 2)).ToString([Globalization.CultureInfo]::InvariantCulture), 'python wave',
        ('PCM 16-bit; channels, rate, frames and duration checked for every exported stream and sample; rates ' + (($st.rates | ForEach-Object { [string]$_ }) -join ','))))
}
$audioRows.Add([string[]]@('audio-raw', 'bgm.sdat,se_btl.sdat,se_norm.sdat (first stream where present and first sample each)', 'pass', [string]$plan.raw_anchors.Count,
    [string]$rawBytesTotal, '', '', '', '', '', '', '', 'SHA-256 vs selected stored bytes',
    'Export native anchors beside WAV exports: stored bytes unchanged'))
Write-Tsv $AudioProofPath $audioHeader $audioRows

Write-Host ("PASS: sound common-format proof: BEFF {0} file(s), SADL {1} pass / {2} refused, MIDI {3} file(s), WAV {4} file(s), raw anchors {5}" -f `
    $verified.beff.checked, $verified.sadl.passed, $verified.sadl.refused, $verified.midi.checked, $verified.wav.checked, $verified.raw_anchors.checked)
Write-Host ("Manifest: " + $ManifestPath)
Write-Host ("Audio proof: " + $AudioProofPath)
Write-Host ("Audit folder: " + $audit)
