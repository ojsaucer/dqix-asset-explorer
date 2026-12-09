[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')
$dir = Join-Path ([IO.Path]::GetTempPath()) ('dqix-audio-browser-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null

function Set-U16([byte[]]$Buffer, [int]$At, [int]$Value) { $Buffer[$At] = [byte]($Value -band 0xFF); $Buffer[$At + 1] = [byte](($Value -shr 8) -band 0xFF) }
function Set-U32([byte[]]$Buffer, [int]$At, [long]$Value) { for ($i = 0; $i -lt 4; $i++) { $Buffer[$At + $i] = [byte](($Value -shr (8 * $i)) -band 0xFF) } }
function Set-Text([byte[]]$Buffer, [int]$At, [string]$Text) { for ($i = 0; $i -lt $Text.Length; $i++) { $Buffer[$At + $i] = [byte][char]$Text[$i] } }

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
    $browser.SelectPart(1)
    $nativePath = Join-Path $dir 'export\sample0.bin'
    $nativeHash = $browser.ExportSelectedNativeTo($nativePath)
    if ((Get-Item -LiteralPath $nativePath).Length -ne 16 -or $nativeHash -ne (Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash.ToLowerInvariant()) { throw 'native sample export failed' }
    Write-Output 'PASS: The panel exports a sample as its stored native bytes'
    $refused = $false
    try { [void]$browser.ExportSelectedWavTo($wavPath) } catch { $refused = $true }
    if (-not $refused) { throw 'export overwrote an existing destination' }
    Write-Output 'PASS: Audio export refuses an existing destination'
    $browser.Dispose()

    $auto = [DqixAudioBrowser]::new()
    $auto.LoadFromDirectory($dir)
    $auto.SelectEntry('fixture.sdat')
    if ($auto.PartCount -ne 4 -or $auto.SelectedPartLabel -notmatch '^STRM #0') { throw "auto selection: $($auto.PartCount) / $($auto.SelectedPartLabel)" }
    Write-Output 'PASS: Selecting an archive selects its first sound, so Play WAV works at once'
    $auto.Dispose()

    $bare = [DqixAudioBrowser]::new()
    $bareError = $null
    try { [void]$bare.SelectedWav() } catch { $bareError = $_.Exception.Message }
    if ($null -eq $bareError) { throw 'expected a refusal without a selected sound' }
    $bare.Dispose()
    Write-Output 'PASS: Decoding without a selected sound refuses instead of guessing'
}
finally { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
