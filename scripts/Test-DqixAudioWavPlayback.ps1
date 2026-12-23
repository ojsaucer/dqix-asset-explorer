<#
.SYNOPSIS
Dqix audio WAV playback test: the WAV validator and one playback rule for every source.
.DESCRIPTION
Rom-free. Checks the PCM WAV validator (valid, empty, corrupt, unsupported signature and format) and the
session contract: pause and resume are refused by name when there is nothing to pause, a disposed
session refuses everything, and a selection change stops the preview. It then plays the three PCM
shapes the product produces - a decoded sample (mono), a decoded stream (stereo) and a rendered
sequence (annotated) - and requires play, pause, resume and stop to behave the same way for all three.
Playback needs a Windows waveform-audio device; on a machine without one the parity block prints a
named SKIP instead of pretending it ran, and the rest of the suite still asserts.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){ throw "FAIL: $Name" } }
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $root 'src\DqixDesktop\Media\DqixAudioInventory.cs'),(Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs')) -ReferencedAssemblies @('System.Core')

$wav=New-Object byte[] 48
[Text.Encoding]::ASCII.GetBytes('RIFF').CopyTo($wav,0)
[BitConverter]::GetBytes([int]40).CopyTo($wav,4)
[Text.Encoding]::ASCII.GetBytes('WAVEfmt ').CopyTo($wav,8)
[BitConverter]::GetBytes([int]16).CopyTo($wav,16)
[BitConverter]::GetBytes([int16]1).CopyTo($wav,20)
[BitConverter]::GetBytes([int16]1).CopyTo($wav,22)
[BitConverter]::GetBytes([int]8000).CopyTo($wav,24)
[BitConverter]::GetBytes([int]8000).CopyTo($wav,28)
[BitConverter]::GetBytes([int16]1).CopyTo($wav,32)
[BitConverter]::GetBytes([int16]8).CopyTo($wav,34)
[Text.Encoding]::ASCII.GetBytes('data').CopyTo($wav,36)
[BitConverter]::GetBytes([int]4).CopyTo($wav,40)
$r=[DqixAudioPreviewSession]::ValidatePcmWav($wav)
Assert 'valid WAV accepted' $r.Success
Assert 'valid WAV metadata' ($r.SampleRate -eq 8000 -and $r.Channels -eq 1)
$info=[DqixAudioPreviewSession]::ReadWavInfo($wav)
Assert 'one walk of the WAV names the data that will be played' ($null -ne $info -and $info.DataOffset -eq 44 -and $info.DataLength -eq 4 -and $info.Bits -eq 8)

$empty=[byte[]]@()
$re=[DqixAudioPreviewSession]::ValidatePcmWav($empty)
Assert 'empty rejected' (!$re.Success -and $re.ReasonCode -eq 'missing-input')

$corrupt=[Text.Encoding]::ASCII.GetBytes('RIFFxxxxWAVE')
$rc=[DqixAudioPreviewSession]::ValidatePcmWav($corrupt)
Assert 'corrupt rejected' (!$rc.Success -and $rc.ReasonCode -eq 'corrupt-input')

$unsig=New-Object byte[] 44
$ru=[DqixAudioPreviewSession]::ValidatePcmWav($unsig)
Assert 'unsupported signature rejected' (!$ru.Success -and $ru.ReasonCode -eq 'unsupported-signature')

$wav2=[byte[]]$wav.Clone()
[BitConverter]::GetBytes([int16]3).CopyTo($wav2,20)
$rf=[DqixAudioPreviewSession]::ValidatePcmWav($wav2)
Assert 'unsupported format rejected' (!$rf.Success -and $rf.ReasonCode -eq 'unsupported-format')

$s=[DqixAudioPreviewSession]::new()
$idle=$s.State
Assert 'a fresh session is idle' ($idle -eq 'idle' -and -not $s.IsPlaying -and -not $s.IsPaused)
$nothing=$s.Pause()
Assert 'pause with nothing playing is refused by name' (!$nothing.Success -and $nothing.ReasonCode -eq 'not-playing')
$notPaused=$s.Resume()
Assert 'resume with nothing paused is refused by name' (!$notPaused.Success -and $notPaused.ReasonCode -eq 'not-paused')
$s.Stop()
$s.Dispose()
Assert 'session disposed' $s.IsDisposed
$afterDispose=$s.Pause()
Assert 'a disposed session refuses pause by name' (!$afterDispose.Success -and $afterDispose.ReasonCode -eq 'disposed')

# The three PCM shapes the product hands to the session: a decoded sample, a decoded stereo stream and
# a rendered sequence (which carries its own statement in a LIST/INFO chunk).
function New-Tone([int]$ms, [int]$channels) {
    $frames=[int]($ms*32768/1000)
    $samples=[int16[]]::new($frames*$channels)
    for($i=0;$i -lt $frames;$i++){ $value=[int16]([Math]::Sin($i/20.0)*8000); for($c=0;$c -lt $channels;$c++){ $samples[$i*$channels+$c]=$value } }
    return ,$samples
}
$sampleWav=[DqixAudioDecode]::ToWav((New-Tone 300 1),1,32768)
$streamWav=[DqixAudioDecode]::ToWav((New-Tone 300 2),2,32768)
$sequenceWav=[DqixAudioDecode]::ToWavWithInfo((New-Tone 300 1),1,32768,@('Bounded preview: parity fixture. An export is never truncated.'))
Assert 'the three fixtures are PCM WAVs the session accepts' (([DqixAudioPreviewSession]::ValidatePcmWav($sampleWav)).Success -and ([DqixAudioPreviewSession]::ValidatePcmWav($streamWav)).Success -and ([DqixAudioPreviewSession]::ValidatePcmWav($sequenceWav)).Success)
Assert 'the annotated WAV keeps its data chunk first' (([DqixAudioPreviewSession]::ReadWavInfo($sequenceWav)).DataOffset -eq 44)

$device=$true
foreach ($shape in @($sampleWav,$streamWav,$sequenceWav)) {
    $session=[DqixAudioPreviewSession]::new()
    $played=$session.PlayWav($shape)
    if (!$played.Success -and $played.ReasonCode -eq 'no-audio-device') { $device=$false; $session.Dispose(); break }
    Assert ("play starts ({0})" -f $played.Detail) ($played.Success)
    Assert 'state is playing after play' ($session.State -eq 'playing' -and $session.IsPlaying -and -not $session.IsPaused)
    $paused=$session.Pause()
    Assert 'pause succeeds while playing' ($paused.Success)
    Assert 'state is paused after pause' ($session.State -eq 'paused' -and $session.IsPaused -and -not $session.IsPlaying)
    $position=$session.PositionMs
    Assert 'paused playback keeps a position inside the buffer' ($position -ge 0 -and $position -le 320)
    $resumed=$session.Resume()
    Assert 'resume succeeds while paused' ($resumed.Success)
    Assert 'state is playing after resume' ($session.State -eq 'playing' -and -not $session.IsPaused)
    $again=$session.Resume()
    Assert 'resume on a playing preview is refused by name' (!$again.Success -and $again.ReasonCode -eq 'not-paused')
    $session.Invalidate()
    Assert 'a selection change stops the preview at once' (-not $session.IsPlaying -and $session.State -eq 'idle')
    $session.Stop()
    Assert 'stop returns the session to idle' ($session.State -eq 'idle' -and -not $session.IsPlaying)
    $session.Dispose()
}

if ($device) { Write-Output 'PASS: play, pause, resume and stop behave the same for a decoded sample, a decoded stream and a rendered sequence.' }
else { Write-Output 'SKIP: no waveform-audio device is available on this machine, so the play/pause/resume/stop parity block did not run. The WAV validation, the session contract and the state names were still checked.' }
Write-Output 'Dqix audio WAV playback test passed.'
