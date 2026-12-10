<#
.SYNOPSIS
Dqix audio WAV playback test.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){ throw "FAIL: $Name" } }
$root=$PSScriptRoot
Add-Type -Path @((Join-Path $root 'DqixAudioInventory.cs'),(Join-Path $root 'DqixExportRules.cs')) -ReferencedAssemblies @('System.Core')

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
$pause=$s.Pause()
Assert 'pause unsupported' (!$pause.Success -and $pause.ReasonCode -eq 'pause-unsupported')
$s.Stop()
$s.Dispose()
Assert 'session disposed' $s.IsDisposed

Write-Host 'Dqix audio WAV playback test passed.'