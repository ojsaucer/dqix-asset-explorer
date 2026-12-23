<#
.SYNOPSIS
Renders synthetic SSEQ sequences with a synthetic SBNK bank and checks the mix and its limits.
.DESCRIPTION
Rom-free test. Builds an SDAT from bytes in the layouts the readers document: an SDAT header, an INFO
block with the sequence, bank and wave-archive lists, a FAT, one SWAR with a PCM16 sample, one SBNK
with a single playable program, and two SSEQ sequences. The first sequence holds a tempo, an
instrument switch, notes, a call with its return, a jump into a loop body, a program change the bank
does not define, and a track end. The render must report the tracks, notes, voices, the one unresolved
note, the one unsupported program and the loop bound. The second sequence runs past the export
ceiling and must be refused with both lengths, because an export is never truncated; its preview is
bounded at 15 s and says so inside the WAV it writes.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\sseqrender-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixSequenceAudio' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Put([byte[]]$Target, [int]$At, [byte[]]$Bytes) { [Array]::Copy($Bytes, 0, $Target, $At, $Bytes.Length) }
function W16([byte[]]$Target, [int]$At, [int]$Value) { Put $Target $At ([BitConverter]::GetBytes([uint16]$Value)) }
function W32([byte[]]$Target, [int]$At, [int]$Value) { Put $Target $At ([BitConverter]::GetBytes([uint32]$Value)) }
function Four([string]$s) { [Text.Encoding]::ASCII.GetBytes($s) }

# --- one PCM16 sample for the wave archive -------------------------------------------------
$frames = 2000
$pcm = [byte[]]::new($frames * 2)
for ($i = 0; $i -lt $frames; $i++) { Put $pcm ($i * 2) ([BitConverter]::GetBytes([int16]([Math]::Sin($i / 12.0) * 9000))) }
$sampleOffset = 0x40
$swarSize = $sampleOffset + 12 + $pcm.Length
$swar = [byte[]]::new($swarSize)
Put $swar 0 (Four 'SWAR'); W16 $swar 4 0xFEFF; W32 $swar 8 $swarSize
Put $swar 0x10 (Four 'DATA'); W32 $swar 0x14 ($swarSize - 0x10)
W32 $swar 0x38 1; W32 $swar 0x3C $sampleOffset
$swar[$sampleOffset] = 1                                     # PCM16
$swar[$sampleOffset + 1] = 0                                 # one-shot
W16 $swar ($sampleOffset + 2) 44100
W32 $swar ($sampleOffset + 8) ([int][Math]::Ceiling($frames * 2 / 4))

# --- one SBNK bank: program 0 plays the sample, program 5 is undefined ----------------------
$tableAt = 0x3C
$noteAt = $tableAt + 32                                       # after the 8-program table
$bnkSize = $noteAt + 12
$bnk = [byte[]]::new($bnkSize)
Put $bnk 0 (Four 'SBNK'); W16 $bnk 4 0xFEFF; W32 $bnk 8 $bnkSize
Put $bnk 0x10 (Four 'DATA'); W32 $bnk 0x14 ($bnkSize - 0x10)
W32 $bnk 0x38 8                                               # eight program slots
$bnk[$tableAt] = 1; W16 $bnk ($tableAt + 1) $noteAt           # program 0: direct note record
W16 $bnk $noteAt 0; W16 $bnk ($noteAt + 2) 0                  # sample 0, wave slot 0
$bnk[$noteAt + 4] = 60; $bnk[$noteAt + 5] = 127; $bnk[$noteAt + 6] = 0
$bnk[$noteAt + 7] = 127; $bnk[$noteAt + 8] = 127; $bnk[$noteAt + 9] = 64

# --- sequence 0: tempo, instrument, notes, call/return, jump loop, missing program, end -----
$seq0 = [byte[]]::new(0x1C + 0x40)
Put $seq0 0 (Four 'SSEQ'); W16 $seq0 4 0xFEFF; W32 $seq0 8 $seq0.Length
Put $seq0 0x10 (Four 'DATA'); W32 $seq0 0x14 ($seq0.Length - 0x10); W32 $seq0 0x18 0x1C
$at = 0x1C
$seq0[$at++] = 0xE1; W16 $seq0 $at 150; $at += 2               # tempo 150
$seq0[$at++] = 0x81; $seq0[$at++] = 0x00                       # instrument program 0
$seq0[$at++] = 0x3C; $seq0[$at++] = 0x64; $seq0[$at++] = 0x30   # note 60
$seq0[$at++] = 0x95; $seq0[$at++] = 0x1E; $seq0[$at++] = 0x00; $seq0[$at++] = 0x00  # call +0x1E
$seq0[$at++] = 0x3D; $seq0[$at++] = 0x64; $seq0[$at++] = 0x30   # note 61 after the return
$seq0[$at++] = 0x94; $seq0[$at++] = 0x2A; $seq0[$at++] = 0x00; $seq0[$at++] = 0x00  # jump +0x2A
$seq0[$at++] = 0xE0                                             # end if the jump is stepped over
$seq0[0x1C + 0x1E] = 0x41; $seq0[0x1C + 0x1F] = 0x5A; $seq0[0x1C + 0x20] = 0x18      # call body: note 65
$seq0[0x1C + 0x21] = 0xFD                                                             # return
$seq0[0x1C + 0x2A] = 0x40; $seq0[0x1C + 0x2B] = 0x64; $seq0[0x1C + 0x2C] = 0x30      # loop body: note 64
$seq0[0x1C + 0x2D] = 0x81; $seq0[0x1C + 0x2E] = 0x05                                  # program 5: not in the bank
$seq0[0x1C + 0x2F] = 0x43; $seq0[0x1C + 0x30] = 0x64; $seq0[0x1C + 0x31] = 0x30      # note 67, unresolved
$seq0[0x1C + 0x32] = 0x94; $seq0[0x1C + 0x33] = 0x2A; $seq0[0x1C + 0x36] = 0x00      # jump back
$seq0[0x1C + 0x36] = 0xE0                                                             # end after one loop pass

# --- sequence 1: longer than the export ceiling, so the export must be refused ---------------
$seq1 = [byte[]]::new(0x1C + 0x1C)
Put $seq1 0 (Four 'SSEQ'); W16 $seq1 4 0xFEFF; W32 $seq1 8 $seq1.Length
Put $seq1 0x10 (Four 'DATA'); W32 $seq1 0x14 ($seq1.Length - 0x10); W32 $seq1 0x18 0x1C
$at = 0x1C
$seq1[$at++] = 0x81; $seq1[$at++] = 0x00
$seq1[$at++] = 0x80; $seq1[$at++] = 0x84; $seq1[$at++] = 0x80; $seq1[$at++] = 0x00   # long wait: 65,536 ticks as 7-bit groups
$seq1[$at++] = 0x3C; $seq1[$at++] = 0x64; $seq1[$at++] = 0x30
$seq1[$at++] = 0x80; $seq1[$at++] = 0x84; $seq1[$at++] = 0x80; $seq1[$at++] = 0x00   # long wait: 65,536 ticks as 7-bit groups
$seq1[$at++] = 0x3E; $seq1[$at++] = 0x64; $seq1[$at++] = 0x30
$seq1[$at++] = 0x80; $seq1[$at++] = 0x84; $seq1[$at++] = 0x80; $seq1[$at++] = 0x00   # long wait: 65,536 ticks as 7-bit groups
$seq1[$at++] = 0xE0

# --- SDAT: header, INFO with three lists, FAT with four files ------------------------------
$infoAt = 0x40
$seqList = 0x28; $seqEntry = 0x34                             # sequence list and its two 12-byte records
$seqEntry2 = 0x40
$bankList = 0x4C; $bankEntry = 0x54
$swarList = 0x60; $swarEntry = 0x68
$infoSize = 0x80
$fatAt = $infoAt + $infoSize
$fatSize = 12 + 4 * 16
$file0 = $fatAt + $fatSize
$file1 = $file0 + $seq0.Length
$file2 = $file1 + $seq1.Length
$file3 = $file2 + $bnk.Length
$total = $file3 + $swar.Length
$sdat = [byte[]]::new($total)
Put $sdat 0 (Four 'SDAT'); W16 $sdat 4 0xFEFF; W32 $sdat 8 $total
W32 $sdat 0x18 $infoAt; W32 $sdat 0x20 $fatAt
Put $sdat $infoAt (Four 'INFO'); W32 $sdat ($infoAt + 4) $infoSize
W32 $sdat ($infoAt + 8 + 0 * 4) $seqList
W32 $sdat ($infoAt + 8 + 2 * 4) $bankList
W32 $sdat ($infoAt + 8 + 3 * 4) $swarList
W32 $sdat ($infoAt + $seqList) 2                              # two sequences
W32 $sdat ($infoAt + $seqList + 4) $seqEntry
W32 $sdat ($infoAt + $seqList + 8) $seqEntry2
W16 $sdat ($infoAt + $seqEntry) 0                             # first sequence names FAT 0
W16 $sdat ($infoAt + $seqEntry + 4) 0                         # ... and its own bank slot
W16 $sdat ($infoAt + $seqEntry2) 1                            # second sequence names FAT 1
W16 $sdat ($infoAt + $seqEntry2 + 4) 0
W32 $sdat ($infoAt + $bankList) 1
W32 $sdat ($infoAt + $bankList + 4) $bankEntry
W16 $sdat ($infoAt + $bankEntry) 2                            # bank names FAT 2
W16 $sdat ($infoAt + $bankEntry + 4) 0                        # wave archive slot 0 -> SWAR list 0
W16 $sdat ($infoAt + $bankEntry + 6) 0xFFFF
W16 $sdat ($infoAt + $bankEntry + 8) 0xFFFF
W16 $sdat ($infoAt + $bankEntry + 10) 0xFFFF
W32 $sdat ($infoAt + $swarList) 1
W32 $sdat ($infoAt + $swarList + 4) $swarEntry
W32 $sdat ($infoAt + $swarEntry) 3                            # wave archive names FAT 3
Put $sdat $fatAt (Four 'FAT '); W32 $sdat ($fatAt + 8) 4
W32 $sdat ($fatAt + 12) $file0; W32 $sdat ($fatAt + 16) $seq0.Length
W32 $sdat ($fatAt + 28) $file1; W32 $sdat ($fatAt + 32) $seq1.Length
W32 $sdat ($fatAt + 44) $file2; W32 $sdat ($fatAt + 48) $bnk.Length
W32 $sdat ($fatAt + 60) $file3; W32 $sdat ($fatAt + 64) $swar.Length
Put $sdat $file0 $seq0; Put $sdat $file1 $seq1; Put $sdat $file2 $bnk; Put $sdat $file3 $swar
$path = Join-Path $run 'synthetic-sequence.sdat'
[IO.File]::WriteAllBytes($path, $sdat)

# --- the tables ---------------------------------------------------------------------------
$archive = [DqixSdat]::Read($sdat, 'synthetic-sequence.sdat')
Assert 'the SDAT declares two sequences' ($archive.Sequences -eq 2)
Assert 'the SDAT declares one bank' ($archive.Banks -eq 1)
Assert 'the SDAT declares one wave archive with one sample' ($archive.WaveArchives -eq 1 -and $archive.Samples.Count -eq 1)
$bank = [DqixSbnk]::ReadBank($sdat, 0)
Assert 'the bank names FAT file 2' ($bank.FileId -eq 2)
Assert 'the bank points at wave archive slot 0' ($bank.WaveArchives[0] -eq 0)
$report = [DqixSbnkReport]::new()
$instruments = [DqixSbnk]::Read($sdat, 0, $report)
Assert 'the bank holds one playable program' ($instruments.Count -eq 1 -and $instruments[0].Program -eq 0)
Assert 'program 0 resolves key 60 to the sample' ($null -ne $instruments[0].For(60) -and $instruments[0].For(60).SampleNumber -eq 0 -and $instruments[0].For(60).WaveSlot -eq 0)
Assert 'the bank holds no program 5' ($null -eq ($instruments | Where-Object { $_.Program -eq 5 }))

# --- sequence 0: events and control flow ---------------------------------------------------
$sequence = [DqixSseq]::ReadSdatSequence($sdat, 0, "synthetic-sequence.sdat")
Assert 'the sequence opens one track' ($sequence.Tracks -eq 1)
Assert 'the sequence decodes five notes' ($sequence.NotesDecoded -eq 5)
Assert 'the call is followed and returns' ($sequence.Calls -eq 1 -and $sequence.Returns -eq 1 -and $sequence.CallsFollowed -eq 1)
Assert "the jump loop is bounded after one pass" ($sequence.Jumps -eq 2 -and $sequence.JumpsFollowed -eq 1 -and $sequence.LoopBoundReached)
Assert 'the tempo event is read at its tick' ($sequence.Tempos.Count -eq 1 -and $sequence.Tempos[0] -eq 150 -and $sequence.TempoList[0].Tick -eq 0)
Assert 'both instrument switches are read' ($sequence.Instruments.Count -eq 2 -and $sequence.Instruments[0].Program -eq 0 -and $sequence.Instruments[1].Program -eq 5)
Assert 'the track ends at 216 ticks' ($sequence.TickRange -eq 216)
Assert 'no command was skipped' ($sequence.SkippedCommands -eq 0)

# --- sequence 0: the render ----------------------------------------------------------------
$render = [DqixSequenceAudio]::RenderFullWav($sdat, $archive, $sequence, 0)
Assert 'the export is not a preview' (-not $render.Preview)
Assert 'the render plays five notes' ($render.Notes -eq 5)
Assert 'the render mixes four voices' ($render.Voices -eq 4)
Assert 'the note after the undefined program is unresolved, not replaced' ($render.UnresolvedNotes -eq 1)
Assert 'the undefined program is counted as unsupported' ($render.UnsupportedInstruments -eq 1)
Assert 'the render reports the loop bound' ($render.LoopBounds -eq 1)
Assert 'the render keeps the sequence ticks' ($render.SequenceTicks -eq 216)
# tempo 150 means 8.333 ms per tick; 216 ticks plus the 400 ms tail is 2,200 ms.
Assert "the render length follows the tempo" ($render.Milliseconds -eq 2199)
$valid = [DqixAudioPreviewSession]::ValidatePcmWav($render.Wav)
Assert 'the render output is a valid PCM WAV' $valid.Success
Assert 'the render output has audio' ($render.Wav.Length -gt 4000)
$renderPath = Join-Path $run 'sequence-0.wav'
[IO.File]::WriteAllBytes($renderPath, $render.Wav)

# --- sequence 1: the export cap -----------------------------------------------------------
$long = [DqixSseq]::ReadSdatSequence($sdat, 1, 'synthetic-sequence.sdat')
Assert 'the long sequence decodes its two notes' ($long.NotesDecoded -eq 2)
Assert 'the long sequence runs past the 1,800,000 ms export ceiling at 120 BPM' (((($long.TickRange) * 60000.0 / (48.0 * 120.0)) + 400) -gt [DqixSequenceAudio]::MaxExportMilliseconds)
$refusal = $null
$refusedFile = Join-Path $run 'long-sequence.wav'
try { [void][DqixSequenceAudio]::RenderFullWav($sdat, $archive, $long, 0) }
catch { $refusal = $_.Exception.Message }
Assert 'a sequence past the ceiling is refused, not truncated' ($null -ne $refusal -and $refusal -match 'Export refused')
Assert 'the refusal names the ceiling and never shortens the file' ($refusal -match '1800000' -and $refusal -match 'never truncated' -and $refusal -match 'No file was written')
Assert 'the refused export wrote no file' (-not (Test-Path -LiteralPath $refusedFile))
$preview = [DqixSequenceAudio]::RenderWav($sdat, $archive, $long, 0, [DqixSequenceAudio]::MaxMilliseconds)
Assert 'the preview is marked as a preview' ($preview.Preview)
Assert 'the preview stops at its own 15,000 ms bound' ($preview.Milliseconds -eq 15000)
Assert 'the preview keeps the length the sequence really needs' ($preview.SequenceLengthMs -gt 1800000 -and $preview.SequenceLengthMs -gt $preview.Milliseconds)

# --- the export states its own length and limit inside the file --------------------------
function WavParts([byte[]]$Wav) {
    $at = 12; $data = -1; $info = ''
    while ($at + 8 -le $Wav.Length) {
        $id = [Text.Encoding]::ASCII.GetString($Wav, $at, 4)
        $size = [BitConverter]::ToInt32($Wav, $at + 4)
        if ($size -lt 0 -or $at + 8 + $size -gt $Wav.Length) { break }
        if ($id -eq 'data') { $data = $size }
        elseif ($id -eq 'LIST') { $info = [Text.Encoding]::ASCII.GetString($Wav, $at + 8, $size) }
        $at += 8 + $size + ($size -band 1)
    }
    return [pscustomobject]@{ Data = $data; Info = $info }
}
$fullParts = WavParts $render.Wav
Assert 'the export keeps its samples in one data chunk ahead of the statement' ($fullParts.Data -gt 0 -and $fullParts.Data -eq ($render.Wav.Length - 44 - 8 - $fullParts.Info.Length))
Assert 'the export states that it is complete and never truncated' ($fullParts.Info -match 'Full sequence' -and $fullParts.Info -match 'nothing truncated')
Assert 'the export states the ceiling it obeyed' ($fullParts.Info -match 'Export ceiling 1800000 ms')
Assert 'the export names the bank it rendered with' ($fullParts.Info -match 'Bank 0')
$previewParts = WavParts $preview.Wav
Assert 'the preview states that it is bounded and names the full length' ($previewParts.Info -match 'Bounded preview' -and $previewParts.Info -match 'never truncated')
Assert 'the preview data chunk is exactly its bound' ($previewParts.Data -eq (15000 * 32768 / 1000 * 2))

Write-Host ("PASS: {0} synthetic SSEQ render checks (tracks, notes, call/return, jump loop, tempo, instrument switch, unsupported program counted, preview and export caps)." -f $checks.Count)
