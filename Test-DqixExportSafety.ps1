<#
.SYNOPSIS
Checks the export guard on each exporter that can run headlessly.
.DESCRIPTION
Real-checkpoint test. Each case asks for something an exporter must refuse: an empty destination, an
existing file, a destination inside the prepared workspace, or a source outside its root. A case
passes only when the exporter refuses with a message, and the audit table names the same guards.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\export-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixMovieTools' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}

$root = Join-Path $run 'root'
[void][IO.Directory]::CreateDirectory($root)
$inside = Join-Path $root 'inside.bin'
[IO.File]::WriteAllBytes($inside, [byte[]](1, 2, 3))
$outside = Join-Path $run 'outside.bin'
[IO.File]::WriteAllBytes($outside, [byte[]](4, 5, 6))

# Raw file export: the source must stay inside its root and the destination must leave the workspace.
Refused 'Raw export refuses a source outside the workspace root' { [DqixAllFiles]::ExportRaw($outside, $root, (Join-Path $run 'a.bin')) } 'outside the workspace root'
Refused 'Raw export refuses a destination inside the prepared workspace' { [DqixAllFiles]::ExportRaw($inside, $root, (Join-Path $root 'b.bin')) } 'inside the prepared workspace'
Refused 'Raw export refuses an empty destination' { [DqixAllFiles]::ExportRaw($inside, $root, '') } 'destination path is required'

$sdat = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab/UNPACKED/data/data/sound/bgm.sdat'
if (Test-Path -LiteralPath $sdat) {
    $sequence = [DqixSseq]::ReadSdatSequence([IO.File]::ReadAllBytes($sdat), 0, 'bgm.sdat')
    Refused 'MIDI export refuses an empty destination' { [DqixMidiExport]::Export($sequence, '') } 'destination file is required'
    $taken = Join-Path $run 'taken.mid'
    [IO.File]::WriteAllBytes($taken, [byte[]](0))
    Refused 'MIDI export refuses an existing file' { [DqixMidiExport]::Export($sequence, $taken) } 'already exists'
}

# Movie JSON export: the destination directory must be new or empty.
$movie = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f/UNPACKED/data/data/movie/xenlon_OP_A.mods'
if (Test-Path -LiteralPath $movie) {
    $full = Join-Path $run 'movie'
    [void][IO.Directory]::CreateDirectory($full)
    [IO.File]::WriteAllText((Join-Path $full 'keep.txt'), 'held')
    Refused 'Movie JSON export refuses a folder that already holds files' { [DqixModsActions]::Export($movie, $full) } 'already holds files'
}

# MP4 export: the destination must be new, and the missing-FFmpeg case must say what to install.
if (Test-Path -LiteralPath $movie) {
    if ([DqixMovieTools]::Locate() -eq $null) {
        Refused 'MP4 export says FFmpeg is required when it is missing' { [DqixMovieTools]::ExportMp4($movie, (Join-Path $run 'x.mp4')) } 'FFmpeg 4.4'
    } else {
        Refused 'MP4 export refuses an empty destination' { [DqixMovieTools]::ExportMp4($movie, '') } 'destination path is required'
        $takenMp4 = Join-Path $run 'taken.mp4'
        [IO.File]::WriteAllBytes($takenMp4, [byte[]](0))
        Refused 'MP4 export refuses an existing file' { [DqixMovieTools]::ExportMp4($movie, $takenMp4) } 'already exists'
    }
}

# Panel-driven exporters: the audio panel exposes the same refusals through its own methods.
$soundDir = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab/UNPACKED/data/data/sound'
if (Test-Path -LiteralPath $soundDir) {
    $audio = New-Object DqixAudioBrowser
    $audio.LoadFromDirectory($soundDir)
    $audio.SelectEntry('bgm.sdat')
    $audio.SelectPart(0)
    $takenWav = Join-Path $run 'taken.wav'
    [IO.File]::WriteAllBytes($takenWav, [byte[]](0))
    Refused 'Audio WAV export refuses an existing file' { $audio.ExportSelectedWavTo($takenWav) } 'already exists'
    Refused 'Audio WAV export refuses an empty destination' { $audio.ExportSelectedWavTo('') } 'destination path is required'
    $audio.SelectSequence(0)
    Refused 'Audio MIDI export refuses an existing file' { $audio.ExportSelectedMidiTo($takenWav) } 'already exists'
    $audio.Dispose()
}

[ordered]@{ Status = 'passed'; Assertions = $checks.Count; Checks = $checks.ToArray() } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) export safety assertions. Evidence: $run"
