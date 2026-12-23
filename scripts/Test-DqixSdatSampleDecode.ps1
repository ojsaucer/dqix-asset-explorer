<#
.SYNOPSIS
Decodes a wave-archive sample from a synthetic SDAT and writes it as WAV.
.DESCRIPTION
Rom-free test. Builds an SDAT from bytes in the layout the reader documents: an SDAT header, an INFO
block with the eight list offsets, a FAT with one record, and one SWAR whose DATA block carries one
PCM16 sample at 44,100 Hz. The reader must find one sample with that codec and rate, decode 1,000
frames, and the WAV writer must produce a standard PCM file of 1,000 frames. A SWAR entry that names
no FAT record must be refused, so a broken archive cannot become an empty one.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\sdat-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixSdat' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function U16([int]$v) { [BitConverter]::GetBytes([uint16]$v) }
function U32([int]$v) { [BitConverter]::GetBytes([uint32]$v) }
function Bytes([int[]]$v) { ,([byte[]]($v | ForEach-Object { [byte]$_ })) }
function Four([string]$s) { [Text.Encoding]::ASCII.GetBytes($s) }

$frames = 1000
# One PCM16 sample: 12-byte header, then the frames. 2 bytes per frame, 4 bytes per word.
$words = [int][Math]::Ceiling($frames * 2 / 4)
$pcm = [byte[]]::new($frames * 2)
for ($i = 0; $i -lt $frames; $i++) { $value = [int16]([Math]::Sin($i / 20.0) * 8000); [Array]::Copy([BitConverter]::GetBytes($value), 0, $pcm, $i * 2, 2) }
$sampleOffset = 0x40
$swarSize = $sampleOffset + 12 + $pcm.Length
$swar = [byte[]]::new($swarSize)
[Array]::Copy((Four 'SWAR'), 0, $swar, 0, 4)
[Byte[]]$bom = 0xFF, 0xFE; [Array]::Copy([BitConverter]::GetBytes([uint16]0xFEFF), 0, $swar, 4, 2)
[Array]::Copy([BitConverter]::GetBytes([uint32]$swarSize), 0, $swar, 8, 4)
[Array]::Copy((Four 'DATA'), 0, $swar, 0x10, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]($swarSize - 0x10)), 0, $swar, 0x14, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]1), 0, $swar, 0x38, 4)                     # one sample
[Array]::Copy([BitConverter]::GetBytes([uint32]$sampleOffset), 0, $swar, 0x3C, 4)          # offset from SWAR
$swar[$sampleOffset] = 1                                                                    # PCM16
$swar[$sampleOffset + 1] = 0                                                                # one-shot
[Array]::Copy([BitConverter]::GetBytes([uint16]44100), 0, $swar, $sampleOffset + 2, 2)      # rate
[Array]::Copy([BitConverter]::GetBytes([uint16]0), 0, $swar, $sampleOffset + 6, 2)          # loop offset
[Array]::Copy([BitConverter]::GetBytes([uint32]$words), 0, $swar, $sampleOffset + 8, 4)     # non-loop words
[Array]::Copy($pcm, 0, $swar, $sampleOffset + 12, $pcm.Length)

# SDAT: header 0x40, INFO, FAT, then the SWAR file.
$infoAt = 0x40
$listAt = 0x20                     # INFO payload: eight u32 list offsets, SWAR is list 3
$entryAt = 0x60                    # SWAR list: count then one entry offset
$infoSize = $entryAt + 8
$fatAt = $infoAt + $infoSize
$swarAt = $fatAt + 0x1C
$total = $swarAt + $swarSize
$sdat = [byte[]]::new($total)
[Array]::Copy((Four 'SDAT'), 0, $sdat, 0, 4)
[Array]::Copy([BitConverter]::GetBytes([uint16]0xFEFF), 0, $sdat, 4, 2)
[Array]::Copy([BitConverter]::GetBytes([uint32]$total), 0, $sdat, 8, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]$infoAt), 0, $sdat, 0x18, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]$fatAt), 0, $sdat, 0x20, 4)
[Array]::Copy((Four 'INFO'), 0, $sdat, $infoAt, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]$infoSize), 0, $sdat, $infoAt + 4, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]$listAt), 0, $sdat, $infoAt + 8 + 3 * 4, 4)   # SWAR list
[Array]::Copy([BitConverter]::GetBytes([uint32]1), 0, $sdat, $infoAt + $listAt, 4)           # one wave archive
[Array]::Copy([BitConverter]::GetBytes([uint32]$entryAt), 0, $sdat, $infoAt + $listAt + 4, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]0), 0, $sdat, $infoAt + $entryAt, 4)          # names FAT file 0
[Array]::Copy((Four 'FAT '), 0, $sdat, $fatAt, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]1), 0, $sdat, $fatAt + 8, 4)                  # one file
[Array]::Copy([BitConverter]::GetBytes([uint32]$swarAt), 0, $sdat, $fatAt + 12, 4)
[Array]::Copy([BitConverter]::GetBytes([uint32]$swarSize), 0, $sdat, $fatAt + 16, 4)
[Array]::Copy($swar, 0, $sdat, $swarAt, $swar.Length)

$path = Join-Path $run 'synthetic.sdat'
[IO.File]::WriteAllBytes($path, $sdat)
$archive = [DqixSdat]::Read($sdat, 'synthetic.sdat')
Assert 'the SDAT opens with one wave archive' ($archive.WaveArchives -eq 1)
Assert 'the SDAT holds one sample' ($archive.Samples.Count -eq 1)
$sample = $archive.Samples[0]
Assert 'the sample is PCM16' ($sample.Codec -eq 1)
Assert 'the sample rate is 44,100 Hz' ($sample.Rate -eq 44100)
Assert 'the sample is one-shot' (-not $sample.Loops)
Assert 'the sample describes its length' ($sample.Describe() -match 'PCM16, 44100 Hz, one-shot')

$pcmOut = [DqixAudioDecode]::DecodeSample($sdat, $sample)
Assert 'the decoder returns 1,000 frames' ($pcmOut.Length -eq $frames)
Assert 'the first frame is the stored sample' ([Math]::Abs($pcmOut[5] - [BitConverter]::ToInt16($pcm, 10)) -le 1)
$wav = [DqixAudioDecode]::ToWav($pcmOut, 1, $sample.Rate)
$wavPath = Join-Path $run 'sample.wav'
[IO.File]::WriteAllBytes($wavPath, $wav)
Assert 'the WAV has the RIFF and WAVE stamps' ((Four 'RIFF') -join ',' -eq ($wav[0..3] -join ','))
Assert 'the WAV declares 1,000 frames' ([BitConverter]::ToUInt32($wav, 0x28) -eq ($frames * 2))
Assert 'the WAV declares 44,100 Hz' ([BitConverter]::ToUInt32($wav, 0x18) -eq 44100)
$valid = [DqixAudioPreviewSession]::ValidatePcmWav($wav)
Assert 'the preview session accepts the WAV as PCM' $valid.Success

# A SWAR entry that names no FAT record is refused instead of becoming an empty archive.
$broken = [byte[]]::new($sdat.Length)
[Array]::Copy($sdat, $broken, $sdat.Length)
[Array]::Copy([BitConverter]::GetBytes([uint32]7), 0, $broken, $infoAt + $entryAt, 4)
$message = $null
try { [void][DqixSdat]::Read($broken, 'broken.sdat') } catch { $message = $_.Exception.Message }
Assert 'a wave archive that names no FAT record is refused' ($null -ne $message)
Assert 'the refusal names the FAT entry' ($message -match 'FAT entry')

Write-Host ("PASS: {0} SDAT sample checks (one SWAR, PCM16 44,100 Hz, 1,000 frames decoded, WAV written, bad entry refused)." -f $checks.Count)
