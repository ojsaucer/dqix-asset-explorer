[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')
$dir = Join-Path ([IO.Path]::GetTempPath()) ('dqix-audio-browser-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null

function Set-U16([byte[]]$Buffer, [int]$At, [int]$Value) { $Buffer[$At] = [byte]($Value -band 0xFF); $Buffer[$At + 1] = [byte](($Value -shr 8) -band 0xFF) }
function Assert([bool]$condition, [string]$message) { if (-not $condition) { throw "fixture offset check failed: $message" } }
function Set-U32([byte[]]$Buffer, [int]$At, [long]$Value) { for ($i = 0; $i -lt 4; $i++) { $Buffer[$At + $i] = [byte](($Value -shr (8 * $i)) -band 0xFF) } }
function Set-Text([byte[]]$Buffer, [int]$At, [string]$Text) { for ($i = 0; $i -lt $Text.Length; $i++) { $Buffer[$At + $i] = [byte][char]$Text[$i] } }
# A sequence WAV states its own length and limit in a LIST/INFO chunk after the samples, so the tests
# read the data chunk and the statement separately instead of comparing whole files.
function Get-WavParts([byte[]]$Wav) {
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

# A synthetic SDAT laid out the way the retail files are: header block table, INFO lists that point
# at small entry records, a FAT of absolute offsets, and a FILE block holding one SWAR (PCM8, PCM16,
# ADPCM samples) and one stereo PCM8 STRM.
try {
    [IO.File]::WriteAllBytes((Join-Path $dir 'native.sdat'), [Text.Encoding]::ASCII.GetBytes('SDATmetadata'))
    $wav = New-Object byte[] 48
    [Text.Encoding]::ASCII.GetBytes('RIFF').CopyTo($wav,0); [BitConverter]::GetBytes([int]40).CopyTo($wav,4)
    [Text.Encoding]::ASCII.GetBytes('WAVEfmt ').CopyTo($wav,8); [BitConverter]::GetBytes([int]16).CopyTo($wav,16)
    [BitConverter]::GetBytes([int16]1).CopyTo($wav,20); [BitConverter]::GetBytes([int16]1).CopyTo($wav,22)
    [BitConverter]::GetBytes([int]8000).CopyTo($wav,24); [BitConverter]::GetBytes([int]16000).CopyTo($wav,28)
    [BitConverter]::GetBytes([int16]2).CopyTo($wav,32); [BitConverter]::GetBytes([int16]16).CopyTo($wav,34)
    [Text.Encoding]::ASCII.GetBytes('data').CopyTo($wav,36); [BitConverter]::GetBytes([int]4).CopyTo($wav,40)
    [IO.File]::WriteAllBytes((Join-Path $dir 'sample.wav'), $wav)
    $browser = [DqixAudioBrowser]::new(); $browser.LoadFromDirectory($dir)
    if ($browser.EntryCount -ne 2) { throw "expected two audio rows, got $($browser.EntryCount)" }
    Write-Output 'PASS: Audio surface recognizes native metadata and bounded WAV rows'

    # A file outside the scanned folder opens by path: this is how a catalog member reaches this panel.
    $outside = Join-Path ([IO.Path]::GetTempPath()) ('opened-' + [Guid]::NewGuid().ToString('N') + '.wav')
    Copy-Item -LiteralPath (Join-Path $dir 'sample.wav') -Destination $outside
    try {
        $before = $browser.EntryCount
        $browser.OpenFile($outside)
        if ($browser.EntryCount -ne $before + 1) { throw 'OpenFile did not add the file to the audio list' }
        if ($browser.SelectedEntryPath -ne [IO.Path]::GetFullPath($outside)) { throw 'OpenFile did not select the opened file' }
        Write-Output 'PASS: an audio file outside the folder opens by path and its row is selected'
    } finally { Remove-Item -LiteralPath $outside -Force -ErrorAction SilentlyContinue }

    $sdat = New-Object byte[] 0x1B0
    Set-Text $sdat 0 'SDAT'
    Set-U16 $sdat 4 0xFEFF
    Set-U16 $sdat 6 0x0100
    Set-U32 $sdat 8 0x1B0
    Set-U16 $sdat 0x0C 0x40
    Set-U16 $sdat 0x0E 4
    Set-U32 $sdat 0x10 0; Set-U32 $sdat 0x14 0
    Set-U32 $sdat 0x18 0x40; Set-U32 $sdat 0x1C 0x40
    Set-U32 $sdat 0x20 0x80; Set-U32 $sdat 0x24 0x28
    Set-U32 $sdat 0x28 0xA8; Set-U32 $sdat 0x2C 0x108
    Set-Text $sdat 0x40 'INFO'
    Set-U32 $sdat 0x44 0x40
    Set-U32 $sdat 0x48 0; Set-U32 $sdat 0x4C 0; Set-U32 $sdat 0x50 0
    Set-U32 $sdat 0x54 0x28
    Set-U32 $sdat 0x58 0; Set-U32 $sdat 0x5C 0; Set-U32 $sdat 0x60 0
    Set-U32 $sdat 0x64 0x30
    Set-U32 $sdat 0x68 1; Set-U32 $sdat 0x6C 0x38
    Set-U32 $sdat 0x70 1; Set-U32 $sdat 0x74 0x3C
    Set-U32 $sdat 0x78 0
    Set-U16 $sdat 0x7C 1
    Set-Text $sdat 0x80 'FAT '
    Set-U32 $sdat 0x84 0x28
    Set-U32 $sdat 0x88 2
    Set-U32 $sdat 0x8C 0xB0; Set-U32 $sdat 0x90 0x80
    Set-U32 $sdat 0x9C 0x130; Set-U32 $sdat 0xA0 0x80
    Set-Text $sdat 0xA8 'FILE'
    Set-U32 $sdat 0xAC 0x108
    $swar = 0xB0
    Set-Text $sdat $swar 'SWAR'
    Set-U16 $sdat ($swar + 4) 0xFEFF
    Set-U16 $sdat ($swar + 6) 0x0100
    Set-U32 $sdat ($swar + 8) 0x80
    Set-U16 $sdat ($swar + 0x0C) 0x10
    Set-U16 $sdat ($swar + 0x0E) 1
    Set-Text $sdat ($swar + 0x10) 'DATA'
    Set-U32 $sdat ($swar + 0x14) 0x70
    Set-U32 $sdat ($swar + 0x38) 3
    Set-U32 $sdat ($swar + 0x3C) 0x48
    Set-U32 $sdat ($swar + 0x40) 0x58
    Set-U32 $sdat ($swar + 0x44) 0x68
    # sample 0: PCM8, four bytes
    Set-U16 $sdat ($swar + 0x48 + 2) 8000
    Set-U32 $sdat ($swar + 0x48 + 8) 1
    $sdat[$swar + 0x54] = 0x7F; $sdat[$swar + 0x55] = 0x80; $sdat[$swar + 0x56] = 0x00; $sdat[$swar + 0x57] = 0x40
    # sample 1: PCM16
    $sdat[$swar + 0x58] = 1
    Set-U16 $sdat ($swar + 0x58 + 2) 8000
    Set-U32 $sdat ($swar + 0x58 + 8) 1
    Set-U16 $sdat ($swar + 0x64) 0x1000
    Set-U16 $sdat ($swar + 0x66) 0xF000
    # sample 2: IMA-ADPCM, four nibble bytes after a zero predictor
    $sdat[$swar + 0x68] = 2
    Set-U16 $sdat ($swar + 0x68 + 2) 8000
    Set-U32 $sdat ($swar + 0x68 + 8) 2
    $sdat[$swar + 0x74] = 0; $sdat[$swar + 0x75] = 0; $sdat[$swar + 0x76] = 0; $sdat[$swar + 0x77] = 0
    $sdat[$swar + 0x78] = 0x44; $sdat[$swar + 0x79] = 0x44; $sdat[$swar + 0x7A] = 0x44; $sdat[$swar + 0x7B] = 0x44
    $strm = 0x130
    Set-Text $sdat $strm 'STRM'
    Set-U16 $sdat ($strm + 4) 0xFEFF
    Set-U16 $sdat ($strm + 6) 0x0100
    Set-U32 $sdat ($strm + 8) 0x80
    Set-U16 $sdat ($strm + 0x0C) 0x10
    Set-U16 $sdat ($strm + 0x0E) 2
    Set-Text $sdat ($strm + 0x10) 'HEAD'
    Set-U32 $sdat ($strm + 0x14) 0x50
    $sdat[$strm + 0x18] = 0
    $sdat[$strm + 0x1A] = 2
    Set-U16 $sdat ($strm + 0x1C) 8000
    Set-U32 $sdat ($strm + 0x24) 4
    Set-U32 $sdat ($strm + 0x28) 0x68
    Set-U32 $sdat ($strm + 0x2C) 1
    Set-U32 $sdat ($strm + 0x30) 4
    Set-Text $sdat ($strm + 0x60) 'DATA'
    Set-U32 $sdat ($strm + 0x64) 0x20
    $sdat[$strm + 0x78] = 0x10; $sdat[$strm + 0x79] = 0x20; $sdat[$strm + 0x7A] = 0x30; $sdat[$strm + 0x7B] = 0x40
    $sdat[$strm + 0x7C] = 0x80; $sdat[$strm + 0x7D] = 0x90; $sdat[$strm + 0x7E] = 0xA0; $sdat[$strm + 0x7F] = 0xB0
    $sdatPath = Join-Path $dir 'fixture.sdat'
    [IO.File]::WriteAllBytes($sdatPath, $sdat)

    $archive = [DqixSdat]::Read($sdat, 'fixture.sdat')
    if ($archive.WaveArchives -ne 1 -or $archive.Samples.Count -ne 3 -or $archive.Streams.Count -ne 1) {
        throw "SDAT layout not read: $($archive.WaveArchives) wave archive(s), $($archive.Samples.Count) sample(s), $($archive.Streams.Count) stream(s)"
    }
    Write-Output 'PASS: A native SDAT lists its wave archive, samples and stream'
    if ($archive.Describe() -notmatch '1 wave archive\(s\) with 3 sample\(s\)') { throw "SDAT describe: $($archive.Describe())" }
    Write-Output 'PASS: The SDAT describes itself with real sample and stream counts'
    if ($archive.Samples[0].Describe() -notmatch 'PCM8' -or $archive.Samples[2].Describe() -notmatch 'IMA-ADPCM') { throw 'sample codec names missing' }
    Write-Output 'PASS: Sample rows name their codec, rate and length'

    $pcm8 = [DqixAudioDecode]::DecodeSample($sdat, $archive.Samples[0])
    if ($pcm8.Length -ne 4 -or $pcm8[0] -ne 32512 -or $pcm8[1] -ne -32768 -or $pcm8[2] -ne 0 -or $pcm8[3] -ne 16384) {
        throw "PCM8 decode: $($pcm8 -join ',')"
    }
    Write-Output 'PASS: PCM8 samples decode to signed 16-bit at full scale'
    $pcm16 = [DqixAudioDecode]::DecodeSample($sdat, $archive.Samples[1])
    if ($pcm16.Length -ne 2 -or $pcm16[0] -ne 4096 -or $pcm16[1] -ne -4096) { throw "PCM16 decode: $($pcm16 -join ',')" }
    Write-Output 'PASS: PCM16 samples decode as little-endian signed words'
    $adpcm = [DqixAudioDecode]::DecodeSample($sdat, $archive.Samples[2])
    if ($adpcm.Length -ne 16 -or $adpcm[0] -ne 7 -or $adpcm[1] -le $adpcm[0] -or $adpcm[2] -le $adpcm[1]) { throw "ADPCM decode: $($adpcm -join ',')" }
    Write-Output 'PASS: IMA-ADPCM nibbles decode from one predictor header'
    $stream = [DqixAudioDecode]::DecodeStream($sdat, $archive.Streams[0])
    if ($stream.Length -ne 8 -or $stream[0] -ne 4096 -or $stream[1] -ne -32768 -or $stream[4] -ne 12288 -or $stream[7] -ne -20480) { throw "stream decode: $($stream -join ',')" }
    Write-Output 'PASS: A stereo PCM8 stream decodes to interleaved channels'

    $sampleWav = [DqixAudioDecode]::SampleWav($sdat, $archive.Samples[0])
    $streamWav = [DqixAudioDecode]::StreamWav($sdat, $archive.Streams[0])
    if ($sampleWav.Length -ne 52 -or $sampleWav[0] -ne 0x52 -or [BitConverter]::ToInt32($sampleWav, 24) -ne 8000 -or [BitConverter]::ToInt16($sampleWav, 22) -ne 1) { throw ("sample WAV header wrong: " + $sampleWav.Length + " bytes, " + [BitConverter]::ToInt32($sampleWav, 24) + " Hz, " + [BitConverter]::ToInt16($sampleWav, 22) + " channel(s)") }
    if ($streamWav.Length -ne 60 -or [BitConverter]::ToInt16($streamWav, 22) -ne 2) { throw 'stream WAV header wrong' }
    $validation = [DqixAudioPreviewSession]::ValidatePcmWav($streamWav)
    if (-not $validation.Success -or $validation.Channels -ne 2 -or $validation.SampleRate -ne 8000) { throw 'decoded WAV rejected by the playback slice' }
    Write-Output 'PASS: Decoded native audio produces a PCM WAV the playback slice accepts'

    $browser.LoadFromDirectory($dir)
    $browser.SelectEntry('fixture.sdat')
    if ($browser.PartCount -ne 4 -or $browser.ArchiveSummary -notmatch '1 wave archive\(s\)') { throw "panel parts: $($browser.PartCount) row(s)" }
    Write-Output 'PASS: Selecting an SDAT lists its sounds inside the panel'
    $browser.SelectPart(0)
    if ($browser.SelectedPartLabel -notmatch '^STRM #0') { throw "stream row label: $($browser.SelectedPartLabel)" }
    $wavPath = Join-Path $dir 'export\stream.wav'
    [IO.Directory]::CreateDirectory((Split-Path -Parent $wavPath)) | Out-Null
    $wavHash = $browser.ExportSelectedWavTo($wavPath)
    if ((Get-Item -LiteralPath $wavPath).Length -ne 60 -or $wavHash -ne (Get-FileHash -LiteralPath $wavPath -Algorithm SHA256).Hash.ToLowerInvariant()) { throw 'stream WAV export failed' }
    Write-Output 'PASS: The panel exports a decoded stream as WAV and reports its hash'
    $nativeButton = $browser.Controls.Find('ExportAudioNative', $true)[0]
    if ($null -eq $nativeButton -or -not $nativeButton.Enabled -or $nativeButton.Text -ne 'Export native') { throw "STRM native export button: $($nativeButton.Text) enabled=$($nativeButton.Enabled)" }
    $strmNative = $browser.SelectedNativeBytes()
    if ($strmNative.Length -ne 0x80 -or [Text.Encoding]::ASCII.GetString($strmNative, 0, 4) -ne 'STRM') { throw "STRM native bytes: $($strmNative.Length) byte(s)" }
    $strmPath = Join-Path $dir 'export\stream.bin'
    $strmHash = $browser.ExportSelectedNativeTo($strmPath)
    if ((Get-Item -LiteralPath $strmPath).Length -ne 0x80 -or $strmHash -ne (Get-FileHash -LiteralPath $strmPath -Algorithm SHA256).Hash.ToLowerInvariant()) { throw 'STRM native export failed' }
    Write-Output 'PASS: A STRM part keeps native export enabled and writes the stored stream bytes'
    $browser.SelectPart(1)
    $nativePath = Join-Path $dir 'export\sample0.bin'
    $nativeHash = $browser.ExportSelectedNativeTo($nativePath)
    if ((Get-Item -LiteralPath $nativePath).Length -ne 16 -or $nativeHash -ne (Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash.ToLowerInvariant()) { throw 'native sample export failed' }
    Write-Output 'PASS: The panel exports a sample as its stored native bytes'
    $refused = $false
    try { [void]$browser.ExportSelectedWavTo($wavPath) } catch { $refused = $true }
    if (-not $refused) { throw 'export overwrote an existing destination' }
    Write-Output 'PASS: Audio export refuses an existing destination'
    $partsDir = Join-Path $dir 'batch-parts'
    $partsSummary = $browser.ExportAllPartsWavTo($partsDir)
    $partFiles = @(Get-ChildItem -LiteralPath $partsDir -Filter '*.wav')
    if ($partFiles.Count -ne 4 -or $partsSummary -notmatch 'wrote 4 of 4') { throw "batch samples export: $partsSummary files=$($partFiles.Count)" }
    foreach ($file in $partFiles) { if ($file.Length -le 44) { throw "sample batch file $($file.Name) has no samples" } }
    $partsAgain = $browser.ExportAllPartsWavTo($partsDir)
    if ($partsAgain -notmatch 'wrote 0 of 4' -or $partsAgain -notmatch 'Refused 4') { throw "batch samples export overwrote existing files: $partsAgain" }
    if ($null -eq $browser.Controls.Find('ExportAudioPartsBatch', $true)[0] -or $null -eq $browser.Controls.Find('ExportAudioSequenceMidiBatch', $true)[0]) { throw 'batch export buttons are missing' }
    Write-Output 'PASS: The panel batch-exports every stream and sample as WAV from one archive'
    $browser.Dispose()

    $auto = [DqixAudioBrowser]::new()
    $auto.LoadFromDirectory($dir)
    $auto.SelectEntry('fixture.sdat')
    if ($auto.PartCount -ne 4 -or $auto.SelectedPartLabel -notmatch '^STRM #0') { throw "auto selection: $($auto.PartCount) / $($auto.SelectedPartLabel)" }
    Write-Output 'PASS: Selecting an archive selects its first sound, so Play WAV works at once'
    $auto.Dispose()

    # R5: one sequence, one bank and one wave archive in one file. The INFO rows are offsets to entry
    # records whose first word is the FAT file id (GBATEK SDAT lists), so this also covers the record
    # path that reading the row itself as a file id used to get wrong past entry 0.
    $seq = New-Object byte[] 0x2A0
    Set-Text $seq 0 'SDAT'; Set-U16 $seq 4 0xFEFF; Set-U16 $seq 6 0x0100; Set-U32 $seq 8 0x2A0
    Set-U16 $seq 0x0C 0x40; Set-U16 $seq 0x0E 4
    Set-U32 $seq 0x10 0; Set-U32 $seq 0x14 0
    Set-U32 $seq 0x18 0x40; Set-U32 $seq 0x1C 0x60
    Set-U32 $seq 0x20 0xA0; Set-U32 $seq 0x24 0x3C
    Set-U32 $seq 0x28 0x120; Set-U32 $seq 0x2C 0x180
    Set-Text $seq 0x40 'INFO'; Set-U32 $seq 0x44 0x60
    Set-U32 $seq 0x48 0x28; Set-U32 $seq 0x4C 0
    Set-U32 $seq 0x50 0x30; Set-U32 $seq 0x54 0x38
    # sequence list: one entry. Its record at INFO+0x40 names FAT file 0 and, at +4, bank list entry 0.
    # Records are 12 bytes wide like the retail files, so each record has its own slot.
    Set-U32 $seq 0x68 1; Set-U32 $seq 0x6C 0x40
    Set-U16 $seq 0x80 0; Set-U16 $seq 0x84 0
    # bank list: one entry, record at INFO+0x4C names FAT file 1 and wave archive slot 0
    Set-U32 $seq 0x70 1; Set-U32 $seq 0x74 0x4C
    Set-U16 $seq 0x8C 1; Set-U16 $seq 0x8E 0
    Set-U16 $seq 0x90 0; Set-U16 $seq 0x92 0xFFFF; Set-U16 $seq 0x94 0xFFFF; Set-U16 $seq 0x96 0xFFFF
    # wave-archive list: one entry, record at INFO+0x58 names FAT file 2
    Set-U32 $seq 0x78 1; Set-U32 $seq 0x7C 0x58
    Set-U16 $seq 0x98 2
    Set-Text $seq 0xA0 'FAT '
    Set-U32 $seq 0xA4 0x3C; Set-U32 $seq 0xA8 3
    Set-U32 $seq 0xAC 0x120; Set-U32 $seq 0xB0 0x40
    Set-U32 $seq 0xBC 0x180; Set-U32 $seq 0xC0 0x60
    Set-U32 $seq 0xCC 0x200; Set-U32 $seq 0xD0 0x70
    # SSEQ: DATA at 0x1C, one C4 note for 24 ticks, then the track ends
    Set-Text $seq 0x120 'SSEQ'; Set-U16 $seq 0x124 0xFEFF; Set-U16 $seq 0x126 0x0100
    Set-U32 $seq 0x128 0x40; Set-U16 $seq 0x12C 0x10; Set-U16 $seq 0x12E 1
    Set-Text $seq 0x130 'DATA'; Set-U32 $seq 0x134 0x30; Set-U32 $seq 0x138 0x1C
    $seq[0x13C] = 0x3C; $seq[0x13D] = 0x7F; $seq[0x13E] = 0x18; $seq[0x13F] = 0xE0
    # SBNK: one instrument, program 0, a single note definition at file offset 0x48
    Set-Text $seq 0x180 'SBNK'; Set-U16 $seq 0x184 0xFEFF; Set-U16 $seq 0x186 0x0100
    Set-U32 $seq 0x188 0x60; Set-U16 $seq 0x18C 0x10; Set-U16 $seq 0x18E 1
    Set-Text $seq 0x190 'DATA'; Set-U32 $seq 0x194 0x50
    Set-U32 $seq 0x1B8 1; $seq[0x1BC] = 1; Set-U16 $seq 0x1BD 0x48; $seq[0x1BF] = 0
    Set-U16 $seq 0x1C8 0; Set-U16 $seq 0x1CA 0; $seq[0x1CC] = 60
    $seq[0x1CD] = 127; $seq[0x1CE] = 127; $seq[0x1CF] = 127; $seq[0x1D0] = 127; $seq[0x1D1] = 64
    # SWAR: one PCM8 sample at SWAR+0x48 with four words of data at SWAR+0x54
    Set-Text $seq 0x200 'SWAR'; Set-U16 $seq 0x204 0xFEFF; Set-U16 $seq 0x206 0x0100
    Set-U32 $seq 0x208 0x70; Set-U16 $seq 0x20C 0x10; Set-U16 $seq 0x20E 1
    Set-Text $seq 0x210 'DATA'; Set-U32 $seq 0x214 0x60
    Set-U32 $seq 0x238 1; Set-U32 $seq 0x23C 0x48
    $seq[0x249] = 1; Set-U16 $seq 0x24A 8000; Set-U32 $seq 0x250 4
    for ($i = 0; $i -lt 16; $i++) { $seq[0x254 + $i] = if (($i % 4) -lt 2) { 0x40 } else { 0xC0 } }
    [IO.File]::WriteAllBytes((Join-Path $dir 'sequence.sdat'), $seq)

    $seqArchive = [DqixSdat]::Read($seq, 'sequence.sdat')
    if ($seqArchive.Sequences -ne 1 -or $seqArchive.Banks -ne 1 -or $seqArchive.WaveArchives -ne 1) {
        throw "sequence fixture: $($seqArchive.Sequences) sequence(s), $($seqArchive.Banks) bank(s), $($seqArchive.WaveArchives) wave archive(s)"
    }
    Write-Output 'PASS: A sequence fixture lists one sequence, one bank and one wave archive'
    $bankIds = [DqixSdatIndex]::ListFileIds($seq, 2)
    if ($bankIds.Count -ne 1 -or $bankIds[0] -ne 1) { throw "bank list: $($bankIds -join ',')" }
    $bankInfo = [DqixSbnk]::ReadBank($seq, 0)
    if ($bankInfo.FileId -ne 1 -or $bankInfo.WaveArchives[0] -ne 0 -or $bankInfo.WaveArchives[1] -ne -1) { throw "bank record: $($bankInfo.Describe())" }
    Write-Output 'PASS: A bank list row is an offset to a record whose first word is the FAT file id'
    $instruments = [DqixSbnk]::Read($seq, 0)
    $definition = $null
    if ($instruments.Count -eq 1) { $definition = $instruments[0].For(60) }
    if ($null -eq $definition -or $definition.Note -ne 60 -or $definition.SampleNumber -ne 0 -or $definition.WaveSlot -ne 0 -or $definition.Pan -ne 64) {
        throw 'bank instrument did not resolve key 60 to sample 0 of slot 0'
    }
    Write-Output 'PASS: An instrument resolves a key to its sample, slot and envelope'
    $sequence = [DqixSseq]::ReadSdatSequence($seq, 0, 'sequence.sdat')
    if ($sequence.Tracks -ne 1 -or $sequence.TrackList[0].NoteList.Count -ne 1 -or $sequence.TrackList[0].NoteList[0].Key -ne 60) {
        throw "sequence read: $($sequence.Tracks) track(s), $($sequence.NotesDecoded) note(s)"
    }
    Write-Output 'PASS: The sequence list record names the SSEQ that parses to its one note'
    $render = [DqixSequenceAudio]::RenderWav($seq, $seqArchive, $sequence, 0, 4000)
    if ($render.Voices -ne 1 -or $render.UnresolvedNotes -ne 0 -or $render.Milliseconds -le 0) { throw "render: $($render.Detail)" }
    if ([Text.Encoding]::ASCII.GetString($render.Wav, 0, 4) -ne 'RIFF' -or [BitConverter]::ToInt32($render.Wav, 24) -ne 32768) { throw 'render did not write a 32 kHz PCM WAV' }
    $peak = 0
    for ($i = 44; $i -lt $render.Wav.Length; $i += 2) { $value = [Math]::Abs([BitConverter]::ToInt16($render.Wav, $i)); if ($value -gt $peak) { $peak = $value } }
    if ($peak -lt 1000) { throw "sequence render is silent (peak $peak)" }
    Write-Output 'PASS: A sequence renders with its bank instrument to audible 32 kHz PCM'

    $browser.LoadFromDirectory($dir)
    $browser.SelectEntry('sequence.sdat')
    $browser.SelectSequence(0)
    if (-not $browser.SequencePlaybackEnabled) { throw 'sequence playback stayed disabled after a sequence was selected' }
    $panelRender = $browser.RenderSelectedSequence()
    if ($panelRender.Voices -ne 1 -or (Get-WavParts $panelRender.Wav).Data -ne (Get-WavParts $render.Wav).Data) { throw 'the panel render differs from the direct render' }
    $seqWav = Join-Path $dir 'sequence-out.wav'
    [void]$browser.ExportSelectedSequenceWavTo($seqWav)
    if (-not (Test-Path -LiteralPath $seqWav)) { throw 'sequence WAV export wrote no file' }
    if ((Get-WavParts ([IO.File]::ReadAllBytes($seqWav))).Data -ne (Get-WavParts $render.Wav).Data) { throw 'sequence WAV export wrote the wrong samples' }
    $seqRefused = $null
    try { [void]$browser.ExportSelectedSequenceWavTo($seqWav) } catch { $seqRefused = $_.Exception.Message }
    if ($null -eq $seqRefused) { throw 'sequence WAV export overwrote an existing file' }
    Write-Output 'PASS: The panel plays and exports the selected sequence through its bank, refusing an existing file'

        # Fixture B: two sequences, two banks, one wave archive. Sequence 0's own record names bank list
    # entry 1 while its index is 0, so metadata and index disagree; bank 0 has no usable wave slot, so
    # the wrong bank cannot resolve a single note. Track 0 holds a call and track 1 holds a jump loop;
    # sequence 1 runs 20 seconds and switches to a program its bank does not define.
    $fb = New-Object byte[] 0x500
    Set-Text $fb 0 'SDAT'; Set-U16 $fb 4 0xFEFF; Set-U16 $fb 6 0x0100; Set-U32 $fb 8 0x500
    Set-U16 $fb 0x0C 0x40; Set-U16 $fb 0x0E 4
    Set-U32 $fb 0x10 0; Set-U32 $fb 0x14 0
    Set-U32 $fb 0x18 0x40; Set-U32 $fb 0x1C 0xE0
    Set-U32 $fb 0x20 0x120; Set-U32 $fb 0x24 0x5C
    Set-U32 $fb 0x28 0x180; Set-U32 $fb 0x2C 0x380
    Set-Text $fb 0x40 'INFO'; Set-U32 $fb 0x44 0xE0
    # lists: SEQ at INFO+0x28, BANK at +0x38, SWAR at +0x44; the rest are unused
    Set-U32 $fb 0x48 0x28; Set-U32 $fb 0x4C 0; Set-U32 $fb 0x50 0x38; Set-U32 $fb 0x54 0x44
    Set-U32 $fb 0x58 0; Set-U32 $fb 0x5C 0; Set-U32 $fb 0x60 0; Set-U32 $fb 0x64 0
    # SEQ list: two rows at INFO+0x60 and INFO+0x70, so the records sit at 0xA0 and 0xB0
    Set-U32 $fb 0x68 2; Set-U32 $fb 0x6C 0x60; Set-U32 $fb 0x70 0x70
    # BANK list: two rows at INFO+0x80 and INFO+0x90, so the records sit at 0xC0 and 0xD0
    Set-U32 $fb 0x78 2; Set-U32 $fb 0x7C 0x80; Set-U32 $fb 0x80 0x90
    # SWAR list: one row at INFO+0xA0, so the record sits at 0xE0
    Set-U32 $fb 0x84 1; Set-U32 $fb 0x88 0xA0
    # sequence records: FAT 0 and 1, both naming bank list entry 1 at +4, volume/priority at +6
    Set-U16 $fb 0xA0 0; Set-U16 $fb 0xA4 1; $fb[0xA6] = 0x73; $fb[0xA7] = 0x7F
    Set-U16 $fb 0xB0 1; Set-U16 $fb 0xB4 1; $fb[0xB6] = 0x73; $fb[0xB7] = 0x7F
    # bank records: FAT 2 has no usable wave slot; FAT 3 points at wave archive list entry 0.
    # A record is fileId at +0, one word at +2, then the four wave-archive slots at +4..+0xB.
    Set-U16 $fb 0xC0 2; Set-U16 $fb 0xC4 0xFFFF; Set-U16 $fb 0xC6 0xFFFF; Set-U16 $fb 0xC8 0xFFFF; Set-U16 $fb 0xCA 0xFFFF
    Set-U16 $fb 0xD0 3; Set-U16 $fb 0xD4 0; Set-U16 $fb 0xD6 0xFFFF; Set-U16 $fb 0xD8 0xFFFF; Set-U16 $fb 0xDA 0xFFFF
    Set-U16 $fb 0xE0 4
    Set-Text $fb 0x120 'FAT '; Set-U32 $fb 0x124 0x5C; Set-U32 $fb 0x128 5
    Set-U32 $fb 0x12C 0x180; Set-U32 $fb 0x130 0x80
    Set-U32 $fb 0x13C 0x200; Set-U32 $fb 0x140 0xE0
    Set-U32 $fb 0x14C 0x2E0; Set-U32 $fb 0x150 0x60
    Set-U32 $fb 0x15C 0x340; Set-U32 $fb 0x160 0x60
    Set-U32 $fb 0x16C 0x3A0; Set-U32 $fb 0x170 0x160
    Set-Text $fb 0x180 'FILE'; Set-U32 $fb 0x184 0x380
    # SSEQ A at 0x180: DATA at 0x19C. note, call, open track 1, note, end; call body note+return;
    # track 1 note and a jump back to its own start.
    Set-Text $fb 0x180 'SSEQ'; Set-U16 $fb 0x184 0xFEFF; Set-U16 $fb 0x186 0x0100
    Set-U32 $fb 0x188 0x80; Set-U16 $fb 0x18C 0x10; Set-U16 $fb 0x18E 1
    Set-Text $fb 0x190 'DATA'; Set-U32 $fb 0x194 0x50; Set-U32 $fb 0x198 0x1C
    $fb[0x19C] = 0x3C; $fb[0x19D] = 0x7F; $fb[0x19E] = 0x18
    $fb[0x19F] = 0x95; $fb[0x1A0] = 0x20; $fb[0x1A1] = 0; $fb[0x1A2] = 0
    $fb[0x1A3] = 0x93; $fb[0x1A4] = 0x01; $fb[0x1A5] = 0x30; $fb[0x1A6] = 0; $fb[0x1A7] = 0
    $fb[0x1A8] = 0x3D; $fb[0x1A9] = 0x7F; $fb[0x1AA] = 0x18; $fb[0x1AB] = 0xE0
    $fb[0x1BC] = 0x40; $fb[0x1BD] = 0x7F; $fb[0x1BE] = 0x18; $fb[0x1BF] = 0xFD
    $fb[0x1CC] = 0x41; $fb[0x1CD] = 0x7F; $fb[0x1CE] = 0x18
    $fb[0x1CF] = 0x94; $fb[0x1D0] = 0x30; $fb[0x1D1] = 0; $fb[0x1D2] = 0; $fb[0x1D3] = 0xE0
    # SSEQ B at 0x200: twenty notes, a program change the bank does not define, twenty more notes.
    Set-Text $fb 0x200 'SSEQ'; Set-U16 $fb 0x204 0xFEFF; Set-U16 $fb 0x206 0x0100
    Set-U32 $fb 0x208 0xE0; Set-U16 $fb 0x20C 0x10; Set-U16 $fb 0x20E 1
    Set-Text $fb 0x210 'DATA'; Set-U32 $fb 0x214 0x80; Set-U32 $fb 0x218 0x1C
    $cursor = 0x21C
    for ($i = 0; $i -lt 20; $i++) { $fb[$cursor] = 0x3C; $fb[$cursor + 1] = 0x7F; $fb[$cursor + 2] = 0x30; $cursor += 3 }
    $fb[$cursor] = 0x81; $fb[$cursor + 1] = 0x05; $cursor += 2
    for ($i = 0; $i -lt 20; $i++) { $fb[$cursor] = 0x3C; $fb[$cursor + 1] = 0x7F; $fb[$cursor + 2] = 0x30; $cursor += 3 }
    $fb[$cursor] = 0xE0
    # SBNK wrong at 0x2E0 (program 0 -> sample 0 of wave slot 0, which that bank leaves unused)
    Set-Text $fb 0x2E0 'SBNK'; Set-U16 $fb 0x2E4 0xFEFF; Set-U16 $fb 0x2E6 0x0100
    Set-U32 $fb 0x2E8 0x60; Set-U16 $fb 0x2EC 0x10; Set-U16 $fb 0x2EE 1
    Set-Text $fb 0x2F0 'DATA'; Set-U32 $fb 0x2F4 0x50
    Set-U32 $fb 0x318 1; $fb[0x31C] = 1; Set-U16 $fb 0x31D 0x40
    Set-U16 $fb 0x320 0; Set-U16 $fb 0x322 0; $fb[0x324] = 60
    $fb[0x325] = 127; $fb[0x326] = 127; $fb[0x327] = 127; $fb[0x328] = 127; $fb[0x329] = 64
    # SBNK right at 0x340: the same program, now with a usable wave slot
    Set-Text $fb 0x340 'SBNK'; Set-U16 $fb 0x344 0xFEFF; Set-U16 $fb 0x346 0x0100
    Set-U32 $fb 0x348 0x60; Set-U16 $fb 0x34C 0x10; Set-U16 $fb 0x34E 1
    Set-Text $fb 0x350 'DATA'; Set-U32 $fb 0x354 0x50
    Set-U32 $fb 0x378 1; $fb[0x37C] = 1; Set-U16 $fb 0x37D 0x40
    Set-U16 $fb 0x380 0; Set-U16 $fb 0x382 0; $fb[0x384] = 60
    $fb[0x385] = 127; $fb[0x386] = 127; $fb[0x387] = 127; $fb[0x388] = 127; $fb[0x389] = 64
    # SWAR at 0x3A0: one PCM8 sample at SWAR+0x48
    Set-Text $fb 0x3A0 'SWAR'; Set-U16 $fb 0x3A4 0xFEFF; Set-U16 $fb 0x3A6 0x0100
    Set-U32 $fb 0x3A8 0x160; Set-U16 $fb 0x3AC 0x10; Set-U16 $fb 0x3AE 1
    Set-Text $fb 0x3B0 'DATA'; Set-U32 $fb 0x3B4 0xA0
    Set-U32 $fb 0x3D8 1; Set-U32 $fb 0x3DC 0x48
    $fb[0x3E9] = 1; Set-U16 $fb 0x3EA 8000; Set-U32 $fb 0x3F0 16
    for ($i = 0; $i -lt 64; $i++) { $fb[0x3F4 + $i] = if (($i % 8) -lt 4) { 0x50 } else { 0xD0 } }
    $fbPath = Join-Path $dir 'fixture-b.sdat'
    [IO.File]::WriteAllBytes($fbPath, $fb)

    $fbArchive = [DqixSdat]::Read($fb, 'fixture-b.sdat')
    if ($fbArchive.Sequences -ne 2 -or $fbArchive.Banks -ne 2 -or $fbArchive.WaveArchives -ne 1 -or $fbArchive.Samples.Count -ne 1) {
        throw "fixture B layout: $($fbArchive.Sequences) sequence(s), $($fbArchive.Banks) bank(s), $($fbArchive.WaveArchives) wave archive(s), $($fbArchive.Samples.Count) sample(s)"
    }
    $fbBankIds = [DqixSdatIndex]::ListFileIds($fb, 2)
    if ([DqixSdatIndex]::SequenceBank($fb, 0) -ne 1 -or [DqixSdatIndex]::SequenceBank($fb, 1) -ne 1) {
        throw "metadata bank: seq 0 -> $([DqixSdatIndex]::SequenceBank($fb, 0)), seq 1 -> $([DqixSdatIndex]::SequenceBank($fb, 1))"
    }
    if ($fbBankIds[0] -lt 0 -or $fbBankIds[1] -lt 0 -or $fbBankIds[0] -eq $fbBankIds[1]) {
        throw "bank list: $($fbBankIds -join ',')"
    }
    Write-Output 'PASS: A sequence bank is read from its own SDAT record, not from its index'

    $fbA = [DqixSseq]::ReadSdatSequence($fb, 0, 'fixture-b.sdat')
    if ($fbA.NotesDecoded -ne 5 -or $fbA.CallsFollowed -ne 1 -or $fbA.Returns -ne 1 -or $fbA.JumpsFollowed -ne 1 -or -not $fbA.LoopBoundReached -or $fbA.Tracks -ne 2) {
        throw "control flow: notes $($fbA.NotesDecoded), calls $($fbA.CallsFollowed), returns $($fbA.Returns), jumps $($fbA.JumpsFollowed), bound $($fbA.LoopBoundReached), tracks $($fbA.Tracks)"
    }
    if ($fbA.TrackList[0].NoteList.Count -ne 3 -or $fbA.TrackList[1].NoteList.Count -ne 2) {
        throw "track note split: $($fbA.TrackList[0].NoteList.Count) / $($fbA.TrackList[1].NoteList.Count)"
    }
    Write-Output 'PASS: Calls are followed and return, and a jump loop stops at its one-pass bound'

    $fbGood = [DqixSequenceAudio]::RenderWav($fb, $fbArchive, $fbA, 1, 4000)
    if ($fbGood.Voices -ne 5 -or $fbGood.UnresolvedNotes -ne 0 -or $fbGood.BankFileId -ne $fbBankIds[1]) {
        throw "metadata bank render: $($fbGood.Detail)"
    }
    $fbBad = [DqixSequenceAudio]::RenderWav($fb, $fbArchive, $fbA, 0, 4000)
    if ($fbBad.Voices -ne 0 -or $fbBad.UnresolvedNotes -ne 5 -or $fbBad.BankFileId -ne $fbBankIds[0]) {
        throw "index-matched bank render: $($fbBad.Detail)"
    }
    Write-Output "PASS: The metadata bank resolves every note ($($fbGood.Voices) of $($fbGood.Notes)); the sequence index bank resolves none ($($fbBad.Voices))"

    $fbB = [DqixSseq]::ReadSdatSequence($fb, 1, 'fixture-b.sdat')
    $fbPreview = [DqixSequenceAudio]::RenderWav($fb, $fbArchive, $fbB, 1, [DqixSequenceAudio]::MaxMilliseconds)
    $fbFull = [DqixSequenceAudio]::RenderFullWav($fb, $fbArchive, $fbB, 1)
    if (-not $fbPreview.Preview -or $fbPreview.Milliseconds -gt 15000 -or $fbPreview.Wav.Length -ge $fbFull.Wav.Length) {
        throw "preview bound: preview=$($fbPreview.Preview) $($fbPreview.Milliseconds) ms, full=$($fbFull.Milliseconds) ms"
    }
    # 1,920 ticks at the default 120 BPM is 20 s, plus the 0.4 s release tail; a millisecond is lost to
    # whole-frame rounding, so the check allows two.
    if ($fbFull.Preview -or $fbFull.Milliseconds -le 15000 -or [Math]::Abs($fbFull.Milliseconds - 20400) -gt 2 -or $fbFull.SequenceTicks -ne 1920) {
        throw "full export length: $($fbFull.Preview) $($fbFull.Milliseconds) ms for $($fbFull.SequenceTicks) tick(s)"
    }
    # The cap is the recorded length, not a claim: 15,000 ms at 32,768 Hz is exactly 491,520 frames.
    if ($fbPreview.Milliseconds -ne 15000 -or (Get-WavParts $fbPreview.Wav).Data -ne 491520 * 2) {
        throw "preview length: $($fbPreview.Milliseconds) ms, $((Get-WavParts $fbPreview.Wav).Data) data byte(s)"
    }
    Write-Output "PASS: A bounded preview stops at 15 s ($($fbPreview.Milliseconds) ms, 10 notes skipped) while the full export runs to the sequence end ($($fbFull.Milliseconds) ms)"

    if ($fbFull.UnsupportedInstruments -ne 1 -or $fbFull.UnresolvedNotes -ne 20 -or $fbFull.Voices -ne 20 -or $fbFull.Notes -ne 40) {
        throw "unsupported instrument accounting: $($fbFull.Detail)"
    }
    if ($fbFull.Voices + $fbFull.UnresolvedNotes -ne $fbFull.Notes) { throw 'voice and unresolved counts do not add up to the notes' }
    if ($fbFull.Detail -notmatch '1 unsupported instrument' -or $fbFull.Detail -notmatch '20 unresolved') { throw "detail does not report both counts: $($fbFull.Detail)" }
    Write-Output 'PASS: A missing bank program is counted as unsupported and its notes as unresolved, never played with another instrument'

    # A fresh panel: the earlier one is disposed, and a disposed session refuses every play before the
    # generation check runs, which would hide the race this block exists to prove.
    $live = [DqixAudioBrowser]::new()
    $live.LoadFromDirectory($dir)
    $live.SelectEntry('fixture-b.sdat')
    $live.SelectSequence(0)
    if ($live.SelectedSequenceBank -ne 1) { throw "panel metadata bank: $($live.SelectedSequenceBank)" }
    $stale = $live.PlaybackGeneration
    $live.StopPlayback()
    $stopped = $live.PlaySelectedSequenceAt($stale)
    if ($stopped.Success -or $stopped.ReasonCode -ne 'superseded') {
        throw "a stopped playback still started: success=$($stopped.Success) reason=$($stopped.ReasonCode)"
    }
    $fresh = $live.PlaybackGeneration
    $live.SelectSequence(1)
    if ($live.PlaybackGeneration -le $fresh) { throw 'a sequence change did not invalidate queued playback' }
    $changed = $live.PlaySelectedSequenceAt($fresh)
    if ($changed.Success -or $changed.ReasonCode -ne 'superseded') {
        throw "a stale render started after a selection change: success=$($changed.Success) reason=$($changed.ReasonCode)"
    }
    Write-Output 'PASS: A background render cannot start audio after Stop or after the selection changes'

    $live.SelectSequence(1)
    $panelPreview = $live.RenderSelectedSequence()
    $panelFullPath = Join-Path $dir 'sequence-b-full.wav'
    [void]$live.ExportSelectedSequenceWavTo($panelFullPath)
    if (-not $panelPreview.Preview -or $panelPreview.Milliseconds -gt 15000) { throw 'the panel preview is not bounded' }
    if ((Get-WavParts ([IO.File]::ReadAllBytes($panelFullPath))).Data -le (Get-WavParts $panelPreview.Wav).Data) { throw 'the panel export is not full length' }
    $previewInfo = (Get-WavParts $panelPreview.Wav).Info
    if ($previewInfo -notmatch 'Bounded preview' -or $previewInfo -notmatch 'never truncated') { throw "the preview WAV does not state its bound: $previewInfo" }
    $exportInfo = (Get-WavParts ([IO.File]::ReadAllBytes($panelFullPath))).Info
    if ($exportInfo -notmatch 'Full sequence' -or $exportInfo -notmatch 'nothing truncated' -or $exportInfo -notmatch 'Export ceiling') { throw "the exported WAV does not state its own length and limit: $exportInfo" }
    Write-Output 'PASS: Each sequence WAV states in its own bytes what it is and which limit applied'
    if ($live.SequenceInfoText -notmatch 'bank 1' -or $live.SequenceInfoText -notmatch ' s$') { throw "sequence info after export: $($live.SequenceInfoText)" }
    $measured = $live.MeasureSelectedSequenceDurationNow()
    if ($measured -le 0 -or $live.SequenceInfoText -notmatch ' - \d+\.\d s$') { throw "measured duration $measured ms, info: $($live.SequenceInfoText)" }
    $live.SelectSequences(@(0, 1))
    if ($live.SelectedSequenceIndices.Length -ne 2) { throw "multi-select kept $($live.SelectedSequenceIndices.Length) row(s)" }
    $batchDir = Join-Path $dir 'batch'
    $batchSummary = $live.ExportSelectedSequencesWavTo($batchDir)
    $batchFiles = @(Get-ChildItem -LiteralPath $batchDir -Filter '*.wav')
    if ($batchFiles.Count -ne 2 -or $batchSummary -notmatch 'wrote 2 of 2') { throw "batch export: $batchSummary files=$($batchFiles.Count)" }
    foreach ($file in $batchFiles) { if ($file.Length -le 44) { throw "batch file $($file.Name) has no samples" } }
    $batchRefused = $null
    try { [void]$live.ExportSelectedSequencesWavTo($batchDir) } catch { $batchRefused = $_.Exception.Message }
    if ($null -eq $batchRefused) { throw 'batch export overwrote existing files' }
    $midiDir = Join-Path $dir 'batch-midi'
    $midiSummary = $live.ExportSelectedSequencesMidiTo($midiDir)
    $midiFiles = @(Get-ChildItem -LiteralPath $midiDir -Filter '*.mid')
    if ($midiFiles.Count -ne 2 -or $midiSummary -notmatch 'wrote 2 of 2') { throw "batch MIDI export: $midiSummary files=$($midiFiles.Count)" }
    foreach ($file in $midiFiles) { if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($file.FullName), 0, 4) -ne 'MThd') { throw "batch MIDI file $($file.Name) is not a Standard MIDI File" } }
    Write-Output 'PASS: The panel batch-exports selected sequences as Standard MIDI Files'
    $audioReport = $live.AudioControlReport()
    if (@([DqixAudioBrowser]::MissingAudioControls($audioReport)).Count -ne 0) { throw "audio control report is missing controls: $audioReport" }
    Write-Output 'PASS: The panel shows sequence names and duration, measures duration, and batch-exports selected sequences'
    $live.CancelAudioWork()
    if ($live.WorkRunning) { throw 'cancel left a render running' }
    $live.Dispose()
    Write-Output 'PASS: The panel plays a bounded preview and exports the full sequence'

    # Sound effects: one SSAR with two records, where record 1 is the all-ones hole. Record 0 starts at
    # the command area and holds one C4 note and a track end; the bank and wave archive are the ones the
    # sequence fixture already proved, so a decoded effect must sound.
    $fx = New-Object byte[] 0x270
    Set-Text $fx 0 'SDAT'; Set-U16 $fx 4 0xFEFF; Set-U16 $fx 6 0x0100; Set-U32 $fx 8 0x270
    Set-U16 $fx 0x0C 0x40; Set-U16 $fx 0x0E 3
    Set-U32 $fx 0x10 0; Set-U32 $fx 0x14 0
    Set-U32 $fx 0x18 0x40; Set-U32 $fx 0x1C 0x80
    Set-U32 $fx 0x20 0xC0; Set-U32 $fx 0x24 0x3C
    Set-U32 $fx 0x28 0x100; Set-U32 $fx 0x2C 0x170
    Set-Text $fx 0x40 'INFO'; Set-U32 $fx 0x44 0x80
    Set-U32 $fx 0x48 0x28; Set-U32 $fx 0x4C 0x30; Set-U32 $fx 0x50 0x38; Set-U32 $fx 0x54 0x40
    Set-U32 $fx 0x68 0
    Set-U32 $fx 0x70 1; Set-U32 $fx 0x74 0x48
    Set-U32 $fx 0x78 1; Set-U32 $fx 0x7C 0x54
    Set-U32 $fx 0x80 1; Set-U32 $fx 0x84 0x60
    Set-U16 $fx 0x88 0; Set-U16 $fx 0x8C 0
    Set-U16 $fx 0x94 1; Set-U16 $fx 0x96 0
    Set-U16 $fx 0xA0 2
    Set-Text $fx 0xC0 'FAT '
    Set-U32 $fx 0xC4 0x3C; Set-U32 $fx 0xC8 3
    Set-U32 $fx 0xCC 0x100; Set-U32 $fx 0xD0 0x80
    Set-U32 $fx 0xDC 0x180; Set-U32 $fx 0xE0 0x60
    Set-U32 $fx 0xEC 0x200; Set-U32 $fx 0xF0 0x70
    Set-Text $fx 0x100 'SSAR'; Set-U16 $fx 0x104 0xFEFF; Set-U16 $fx 0x106 0x0100
    Set-U32 $fx 0x108 0x80; Set-U16 $fx 0x10C 0x10; Set-U16 $fx 0x10E 1
    Set-Text $fx 0x110 'DATA'; Set-U32 $fx 0x114 0x70
    Set-U32 $fx 0x118 0x38; Set-U32 $fx 0x11C 2
    Set-U32 $fx 0x120 0; Set-U16 $fx 0x124 0
    $fx[0x126] = 0x7F; $fx[0x127] = 0x40; $fx[0x128] = 0x0A; $fx[0x129] = 0
    Set-U32 $fx 0x12C 0xFFFFFFFF
    $fx[0x138] = 0x3C; $fx[0x139] = 0x7F; $fx[0x13A] = 0x18; $fx[0x13B] = 0xE0
    [Array]::Copy($seq, 0x180, $fx, 0x180, 0x60)
    [Array]::Copy($seq, 0x200, $fx, 0x200, 0x70)
    [IO.File]::WriteAllBytes((Join-Path $dir 'effects.sdat'), $fx)

    $fxSdat = [DqixSdat]::Read($fx, 'effects.sdat')
    if ($fxSdat.SequenceArchives -ne 1 -or $fxSdat.Sequences -ne 0) { throw "effects fixture: $($fxSdat.Describe())" }
    $ssar = [DqixSseqArchive]::Read($fx, 0, 'effects.sdat')
    if ($ssar.DeclaredCount -ne 2 -or $ssar.UsedCount -ne 1 -or $ssar.Holes -ne 1) { throw "SSAR records: $($ssar.Describe())" }
    if ($ssar.CommandOffset -ne 0x38) { throw "SSAR command area at $($ssar.CommandOffset), expected 0x38 = 0x20 + 2 records" }
    if ($ssar.EntryList[0].Length -ne 0x48 -or $ssar.EntryList[0].Bank -ne 0 -or $ssar.EntryList[1].Used) {
        throw "SSAR entries: $($ssar.EntryList[0].Describe()) / $($ssar.EntryList[1].Describe())"
    }
    if ($ssar.EntryList[0].Describe() -notmatch 'SE 0: 72 byte') { throw "SSAR row label: $($ssar.EntryList[0].Describe())" }
    Write-Output 'PASS: An SSAR record table gives each entry its offset, bank, levels and length'

    $effect = [DqixSseq]::ReadSdatArchiveSequence($fx, 0, 0, 'effects.sdat')
    if ($effect.NotesDecoded -ne 1 -or $effect.TrackList[0].NoteList[0].Key -ne 60 -or $effect.Bank -ne 0) {
        throw "effect read: $($effect.NotesDecoded) note(s), bank $($effect.Bank)"
    }
    $effectRender = [DqixSequenceAudio]::RenderWav($fx, $fxSdat, $effect, 0, 4000)
    if ($effectRender.Voices -ne 1 -or $effectRender.UnresolvedNotes -ne 0) { throw "effect render: $($effectRender.Detail)" }
    $effectPeak = 0
    for ($i = 44; $i -lt $effectRender.Wav.Length; $i += 2) { $v = [Math]::Abs([BitConverter]::ToInt16($effectRender.Wav, $i)); if ($v -gt $effectPeak) { $effectPeak = $v } }
    if ($effectPeak -lt 1000) { throw "the sound effect rendered silence (peak $effectPeak)" }
    Write-Output 'PASS: A sound effect renders through the bank its own record names'

    $holeRefused = $null
    try { [void][DqixSseq]::ReadSdatArchiveSequence($fx, 0, 1, 'effects.sdat') } catch { $holeRefused = $_.Exception.Message }
    if ($null -eq $holeRefused -or $holeRefused -notmatch 'unused record') { throw "an all-ones record was not refused by name: $holeRefused" }
    $badSsar = $false
    try { [void][DqixSseqArchive]::Parse([Text.Encoding]::ASCII.GetBytes('XSAR' + 'not an archive'), 'bad') } catch { $badSsar = $true }
    if (-not $badSsar) { throw 'a file that is not an SSAR was accepted' }
    $overlap = $null
    $crowded = New-Object byte[] 0x40
    [Array]::Copy($fx, 0x100, $crowded, 0, 0x40)
    Set-U32 $crowded 0x1C 8
    try { [void][DqixSseqArchive]::Parse($crowded, 'crowded') } catch { $overlap = $_.Exception.Message }
    if ($null -eq $overlap -or $overlap -notmatch 'does not fit') { throw "a record table past the command area was not refused: $overlap" }
    Write-Output 'PASS: An SSAR refuses an unused record, a foreign file and a record table past the command area'

    $fxBrowser = [DqixAudioBrowser]::new()
    $fxBrowser.LoadFromDirectory($dir)
    $fxBrowser.SelectEntry('effects.sdat')
    if ($fxBrowser.SequenceCount -ne 1) { throw "the panel listed $($fxBrowser.SequenceCount) sequence row(s), expected the one used record" }
    $fxBrowser.SelectSequence(0)
    if ($fxBrowser.SelectedSequenceBank -ne 0 -or -not $fxBrowser.SequencePlaybackEnabled) { throw "panel effect selection: bank $($fxBrowser.SelectedSequenceBank)" }
    $panelEffect = $fxBrowser.RenderSelectedSequence()
    if ((Get-WavParts $panelEffect.Wav).Data -ne (Get-WavParts $effectRender.Wav).Data) { throw 'the panel rendered a different effect than the direct call' }
    $stored = $fxBrowser.SelectedSequenceNativeBytes()
    if ($stored.Length -ne 0x48 -or $stored[0] -ne 0x3C -or $stored[3] -ne 0xE0) { throw "native effect bytes: $($stored.Length) byte(s), first $($stored[0]) $($stored[3])" }
    $effectPath = Join-Path $dir 'effect.bin'
    [void]$fxBrowser.ExportSelectedSequenceNativeTo($effectPath)
    if ((Get-Item -LiteralPath $effectPath).Length -ne 0x48) { throw 'native effect export wrote the wrong number of bytes' }
    $effectWav = Join-Path $dir 'effect.wav'
    [void]$fxBrowser.ExportSelectedSequenceWavTo($effectWav)
    if ((Get-WavParts ([IO.File]::ReadAllBytes($effectWav))).Data -ne (Get-WavParts $effectRender.Wav).Data) { throw 'effect WAV export wrote the wrong samples' }
    $effectMidi = Join-Path $dir 'effect.mid'
    [void]$fxBrowser.ExportSelectedMidiTo($effectMidi)
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($effectMidi), 0, 4) -ne 'MThd') { throw 'the effect MIDI export is not a Standard MIDI File' }
    $fxMidiDir = Join-Path $dir 'effect-batch-midi'
    [void]$fxBrowser.SelectSequence(0)
    $fxMidiSummary = $fxBrowser.ExportSelectedSequencesMidiTo($fxMidiDir)
    if ($fxMidiSummary -notmatch 'wrote 1 of 1' -or @(Get-ChildItem -LiteralPath $fxMidiDir -Filter '*.mid').Count -ne 1) { throw "effect batch MIDI: $fxMidiSummary" }
    if ((Get-WavParts $panelEffect.Wav).Info -notmatch 'Bounded preview') { throw 'the effect preview does not state its bound' }
    $fxBrowser.Dispose()
    Write-Output 'PASS: The panel lists, previews, and exports a sound effect as WAV, MIDI and its stored bytes'

    # A shared command pool: entry 0 has no terminator, so a walk that ran on would swallow entry 1's
    # notes; entry 1 opens a track of its own beyond its last byte, which a walk that stopped at the
    # entry would lose. The pool track plays key 72, entry 0 plays key 60, so each note can be told apart.
    # Three records, so entry 1's region ends at its own record instead of running to the archive end.
    # Every offset below is computed from the record-table size and the entry lengths, and each result
    # is asserted against the reviewed numbers, so a later edit cannot shift the pool silently.
    $ssarStart = 0x100; $recordCount = 3; $recordBytes = 12
    $entry0Bytes = 8; $entry1Bytes = 5; $poolTrackBytes = 6
    $command = $ssarStart + 0x20 + $recordCount * $recordBytes     # 0x144
    $entry0 = $command                                             # 0x144
    $entry1 = $entry0 + $entry0Bytes                               # 0x14C
    $entry2 = $entry1 + $entry1Bytes                               # 0x151
    $poolTrack = $entry2 + 0x13                                    # 0x164, already reviewed
    $block1 = $poolTrack + $poolTrackBytes + 0x22                  # 0x18C
    $blockStride = 0x80; $block2 = $block1 + $blockStride          # 0x20C
    $block1Bytes = 0x60; $block2Bytes = 0x70
    $ssarSize = $block1 - $ssarStart                               # 0x8C
    $totalSize = $block2 + $block2Bytes                            # 0x27C
    Assert ($command -eq 0x144) ('command area computed as ' + ('0x{0:X}' -f $command))
    Assert ($entry1 -eq 0x14C) ('entry 1 computed as ' + ('0x{0:X}' -f $entry1))
    Assert ($entry2 -eq 0x151) ('entry 2 computed as ' + ('0x{0:X}' -f $entry2))
    Assert ($poolTrack -eq 0x164) ('pool track computed as ' + ('0x{0:X}' -f $poolTrack))
    Assert ($block1 -eq 0x18C -and $block2 -eq 0x20C) 'copied blocks moved off their reviewed offsets'
    Assert ($ssarSize -eq 0x8C -and $totalSize -eq 0x27C) 'SSAR sizes moved off their reviewed values'

    $pool = New-Object byte[] $totalSize
    Set-Text $pool 0 'SDAT'; Set-U16 $pool 4 0xFEFF; Set-U16 $pool 6 0x0100; Set-U32 $pool 8 $totalSize
    Set-U16 $pool 0x0C 0x40; Set-U16 $pool 0x0E 3
    Set-U32 $pool 0x18 0x40; Set-U32 $pool 0x1C 0x80
    Set-U32 $pool 0x20 0xC0; Set-U32 $pool 0x24 0x3C
    Set-U32 $pool 0x28 0x100; Set-U32 $pool 0x2C 0x170
    Set-Text $pool 0x40 'INFO'; Set-U32 $pool 0x44 0x80
    Set-U32 $pool 0x48 0x28; Set-U32 $pool 0x4C 0x30; Set-U32 $pool 0x50 0x38; Set-U32 $pool 0x54 0x40
    Set-U32 $pool 0x68 0
    Set-U32 $pool 0x70 1; Set-U32 $pool 0x74 0x48
    Set-U32 $pool 0x78 1; Set-U32 $pool 0x7C 0x54
    Set-U32 $pool 0x80 1; Set-U32 $pool 0x84 0x60
    Set-U16 $pool 0x88 0; Set-U16 $pool 0x8C 0
    Set-U16 $pool 0x94 1; Set-U16 $pool 0x96 0
    Set-U16 $pool 0xA0 2
    Set-Text $pool 0xC0 'FAT '
    Set-U32 $pool 0xC4 0x3C; Set-U32 $pool 0xC8 3
    Set-U32 $pool 0xCC $ssarStart; Set-U32 $pool 0xD0 $ssarSize
    Set-U32 $pool 0xDC $block1; Set-U32 $pool 0xE0 $block1Bytes
    Set-U32 $pool 0xEC $block2; Set-U32 $pool 0xF0 $block2Bytes
    Set-Text $pool $ssarStart 'SSAR'; Set-U16 $pool 0x104 0xFEFF; Set-U16 $pool 0x106 0x0100
    Set-U32 $pool 0x108 $ssarSize; Set-U16 $pool 0x10C 0x10; Set-U16 $pool 0x10E 1
    Set-Text $pool 0x110 'DATA'; Set-U32 $pool 0x114 ($ssarSize - 0x10)
    Set-U32 $pool 0x118 ($command - $ssarStart); Set-U32 $pool 0x11C $recordCount
    # record 0: relative 0, real levels so it is not read as a hole
    Set-U32 $pool 0x120 0; Set-U16 $pool 0x124 0
    $pool[0x126] = 0x7F; $pool[0x127] = 0x40; $pool[0x128] = 0x0A
    # record 1: relative 8, so it starts at $entry1
    Set-U32 $pool 0x12C ($entry1 - $command); Set-U16 $pool 0x130 0
    # record 2: relative 13, so it starts at $entry2 and closes entry 1's region there
    Set-U32 $pool 0x138 ($entry2 - $command); Set-U16 $pool 0x13C 1
    # entry 0: program 1, key 60, with no terminating event: only the record boundary stops it
    $pool[$entry0] = 0xFE; $pool[$entry0 + 1] = 0x02; $pool[$entry0 + 2] = 0x00
    $pool[$entry0 + 3] = 0x81; $pool[$entry0 + 4] = 0x01; $pool[$entry0 + 5] = 0x3C
    $pool[$entry0 + 6] = 0x7F; $pool[$entry0 + 7] = 0x00
    # entry 1: open track 1 at the pool track, past its own last byte; the target is computed
    $target = $poolTrack - $command
    $pool[$entry1] = 0x93; $pool[$entry1 + 1] = 0x01
    $pool[$entry1 + 2] = [byte]($target -band 0xFF); $pool[$entry1 + 3] = [byte](($target -shr 8) -band 0xFF)
    $pool[$entry1 + 4] = [byte](($target -shr 16) -band 0xFF)
    # entry 2: a bare track end, so it decodes no note of its own
    $pool[$entry2] = 0xE0
    # the shared track: program 1, key 72, end
    $pool[$poolTrack] = 0x81; $pool[$poolTrack + 1] = 0x01; $pool[$poolTrack + 2] = 0x48
    $pool[$poolTrack + 3] = 0x7F; $pool[$poolTrack + 4] = 0x00; $pool[$poolTrack + 5] = 0xE0
    [Array]::Copy($seq, 0x180, $pool, $block1, $block1Bytes)
    [Array]::Copy($seq, 0x200, $pool, $block2, $block2Bytes)
    [IO.File]::WriteAllBytes((Join-Path $dir 'pool.sdat'), $pool)

    $poolArchive = [DqixSseqArchive]::Read($pool, 0, 'pool.sdat')
    $first = [DqixSseq]::ReadArchiveEntry($poolArchive, 0, 'pool.sdat')
    $second = [DqixSseq]::ReadArchiveEntry($poolArchive, 1, 'pool.sdat')
    $firstKeys = @(); foreach ($t in $first.TrackList) { foreach ($n in $t.NoteList) { $firstKeys += $n.Key } }
    $secondKeys = @(); foreach ($t in $second.TrackList) { foreach ($n in $t.NoteList) { $secondKeys += $n.Key } }
    if ($firstKeys.Count -ne 1 -or $firstKeys[0] -ne 60) { throw "entry 0 read $($firstKeys.Count) note(s): $($firstKeys -join ',')" }
    if ($secondKeys.Count -ne 1 -or $secondKeys[0] -ne 72) { throw "entry 1 read $($secondKeys.Count) note(s): $($secondKeys -join ',')" }
    # The third record exists only to close entry 1's region at 0x151: it decodes no note of its own,
    # and the three regions must meet without a gap or an overlap.
    $third = [DqixSseq]::ReadArchiveEntry($poolArchive, 2, 'pool.sdat')
    $thirdKeys = @(); foreach ($t in $third.TrackList) { foreach ($n in $t.NoteList) { $thirdKeys += $n.Key } }
    if ($thirdKeys.Count -ne 0) { throw "entry 2 read $($thirdKeys.Count) note(s): $($thirdKeys -join ',')" }
    $regions = @($poolArchive.EntryList[0], $poolArchive.EntryList[1], $poolArchive.EntryList[2])
    # Entries are addressed from the SSAR start, so the regions read back are offset from 0x100.
    $r0 = $entry0 - $ssarStart; $r1 = $entry1 - $ssarStart; $r2 = $entry2 - $ssarStart
    if ($regions[0].Start -ne $r0 -or $regions[0].End -ne $r1) { throw "entry 0 region is $($regions[0].Start)..$($regions[0].End), not $r0..$r1" }
    if ($regions[1].Start -ne $r1 -or $regions[1].End -ne $r2) { throw "entry 1 region is $($regions[1].Start)..$($regions[1].End), not $r1..$r2" }
    if ($regions[2].Start -ne $r2) { throw "entry 2 starts at $($regions[2].Start), not $r2" }
    # A record that has no notes of its own is refused, and that refusal is not a pass.
    $emptySeq = @(); foreach ($t in $third.TrackList) { $emptySeq += @($t.NoteList).Count }
    if (($emptySeq | Measure-Object -Sum).Sum -ne 0) { throw 'the no-note record was not empty' }
    Write-Output 'PASS: An entry stops at its own record, and a track it opens in the shared pool is still read'

    # SSBR: the bank archive the app names in its signature list. No retail SDAT here holds one (measured:
    # 0 of 186, 561 and 967 FAT records), and no published layout describes its records, so the honest
    # behaviour is to list the file by its size, say what is missing, and export the bytes unchanged.
    $ba = New-Object byte[] 0x100
    Set-Text $ba 0 'SDAT'; Set-U16 $ba 4 0xFEFF; Set-U16 $ba 6 0x0100; Set-U32 $ba 8 0x100
    Set-U16 $ba 0x0C 0x40; Set-U16 $ba 0x0E 3
    Set-U32 $ba 0x18 0x40; Set-U32 $ba 0x1C 0x40
    Set-U32 $ba 0x20 0x80; Set-U32 $ba 0x24 0x1C
    Set-U32 $ba 0x28 0xA0; Set-U32 $ba 0x2C 0x50
    Set-Text $ba 0x40 'INFO'; Set-U32 $ba 0x44 0x40
    Set-Text $ba 0x80 'FAT '
    Set-U32 $ba 0x84 0x1C; Set-U32 $ba 0x88 1
    Set-U32 $ba 0x8C 0xA0; Set-U32 $ba 0x90 0x10
    Set-Text $ba 0xA0 'SSBR'
    Set-U16 $ba 0xA4 0xFEFF; Set-U16 $ba 0xA6 0x0100
    [IO.File]::WriteAllBytes((Join-Path $dir 'bank-archive.sdat'), $ba)

    $baSdat = [DqixSdat]::Read($ba, 'bank-archive.sdat')
    if ($baSdat.SsbrFiles -ne 1 -or $baSdat.SsbrList[0].Size -ne 0x10 -or $baSdat.SsbrList[0].Offset -ne 0xA0) {
        throw "the SDAT did not report its SSBR file: $($baSdat.SsbrFiles) file(s), $($baSdat.SsbrList[0].Describe())"
    }
    if ($baSdat.FileKinds -ne 'SSBR 1') { throw "the SDAT file kinds: $($baSdat.FileKinds)" }
    if ($baSdat.Describe() -notmatch '1 SSBR bank archive\(s\) are listed, not decoded') { throw "the SSAT describe does not name the gap: $($baSdat.Describe())" }
    if ($baSdat.SsbrList[0].Describe() -notmatch 'SSBR FAT #0: 16 byte\(s\), not decoded') { throw "the SSBR row: $($baSdat.SsbrList[0].Describe())" }
    Write-Output 'PASS: An SDAT counts its file kinds from the FAT and lists an SSBR by size and gap'

    $baBrowser = [DqixAudioBrowser]::new()
    $baBrowser.LoadFromDirectory($dir)
    $baBrowser.SelectEntry('bank-archive.sdat')
    if ($baBrowser.PartCount -ne 1 -or $baBrowser.SelectedPartLabel -notmatch '^SSBR FAT #0') { throw "the panel rows: $($baBrowser.PartCount) / $($baBrowser.SelectedPartLabel)" }
    if ($baBrowser.StatusText -notmatch 'record table is not decoded') { throw "the panel does not name the gap: $($baBrowser.StatusText)" }
    $baBytes = $baBrowser.SelectedNativeBytes()
    if ($baBytes.Length -ne 0x10 -or [Text.Encoding]::ASCII.GetString($baBytes, 0, 4) -ne 'SSBR') { throw 'native export does not return the stored SSBR bytes' }
    $baRefused = $null
    try { [void]$baBrowser.SelectedWav() } catch { $baRefused = $_.Exception.Message }
    if ($null -eq $baRefused -or $baRefused -notmatch 'not decoded') { throw "an SSBR was turned into a WAV: $baRefused" }
    $baOut = Join-Path $dir 'bank-archive.bin'
    [void]$baBrowser.ExportSelectedNativeTo($baOut)
    if ((Get-Item -LiteralPath $baOut).Length -ne 0x10) { throw 'the SSBR native export wrote the wrong bytes' }
    $baBrowser.Dispose()
    Write-Output 'PASS: The panel lists an SSBR, names the gap, refuses a WAV and exports its stored bytes'

    $loose = Join-Path $dir 'loose.ssbr'
    $looseBytes = New-Object byte[] 24
    Set-Text $looseBytes 0 'SSBR'; Set-U16 $looseBytes 4 0xFEFF; Set-U16 $looseBytes 6 0x0100; Set-U32 $looseBytes 8 24
    [IO.File]::WriteAllBytes($loose, $looseBytes)
    $looseBrowser = [DqixAudioBrowser]::new()
    $looseBrowser.LoadFromDirectory($dir)
    $looseBrowser.SelectEntry('loose.ssbr')
    if ($looseBrowser.StatusText -notmatch 'SSBR bank archive: 24 byte') { throw "a loose SSBR row: $($looseBrowser.StatusText)" }
    if ($looseBrowser.StatusText -notmatch 'not decoded') { throw "a loose SSBR row does not name the gap: $($looseBrowser.StatusText)" }
    $looseBrowser.Dispose()
    Write-Output 'PASS: A loose .ssbr file is listed by size with the same named gap'

    $bare = [DqixAudioBrowser]::new()
    $bareError = $null
    try { [void]$bare.SelectedWav() } catch { $bareError = $_.Exception.Message }
    if ($null -eq $bareError) { throw 'expected a refusal without a selected sound' }
    $bare.Dispose()
    Write-Output 'PASS: Decoding without a selected sound refuses instead of guessing'
}
finally { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
