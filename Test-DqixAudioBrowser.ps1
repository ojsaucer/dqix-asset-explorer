[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')
$dir = Join-Path ([IO.Path]::GetTempPath()) ('dqix-audio-browser-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null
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
    $browser.Dispose()
}
finally { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
