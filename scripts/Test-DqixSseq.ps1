<#
.SYNOPSIS
Reads a real SSEQ sequence out of the prepared bgm.sdat and asserts its numbers.
.DESCRIPTION
Real-checkpoint test: needs the prepared workspace's sound folder. Asserts the track count,
decoded commands, notes, tick range, first tempo, first instrument switch and the skip count of
the first used bgm.sdat sequence (row 0 is an unused list entry; row 1 names FAT file 0), and
checks that every note the reader produced is inside MIDI range. The reader follows calls and one
pass of every jump loop, so the notes asserted here include the sections held in calls.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\sseq-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }

$sdat = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'DQIX_DATA') -Recurse -Filter 'bgm.sdat' -ErrorAction SilentlyContinue | Select-Object -First 1)
if ($sdat.Count -eq 0) { throw "Missing real checkpoint fixture: a bgm.sdat under $PSScriptRoot\DQIX_DATA." }
if ($null -eq ('DqixSseq' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$sdatBytes = [IO.File]::ReadAllBytes($sdat[0].FullName)
$sequenceIds = [DqixSdatIndex]::ListFileIds($sdatBytes, 0)
$sequenceIndex = -1
for ($i = 0; $i -lt $sequenceIds.Length; $i++) { if ($sequenceIds[$i] -ge 0) { $sequenceIndex = $i; break } }
Assert 'The first used sequence row is row 1, naming FAT file 0' ($sequenceIndex -eq 1 -and $sequenceIds[1] -eq 0)
$sequence = [DqixSseq]::ReadSdatSequence($sdatBytes, $sequenceIndex, 'bgm.sdat')
$stopwatch.Stop()
# Re-measured 2026-12-09: the counts below grew from 25,834 commands, 7,993 notes and
# 80,689 ticks because the reader now follows the sequence's calls (102 calls, one loop
# pass) instead of stopping at the top-level track, and because it reports the first used
# row (row 1) rather than the unused row 0. The sequence itself did not change.
# Re-measured 2026-12-17: the tick range is 68,147, not the old 85,939 reading. The
# 2026-12-11 tick-walk fix (docs/specs/sseq-tick-walk.md) reads variable-length operands
# as 7-bit groups (GBATEK/ndspy); the old 8-bit shift inflated multi-byte waits and
# durations. Counts are unchanged. 68,147 ticks through this sequence's tempo map gives
# 1,075,484.6 ms; plus the 400 ms render tail that is 1,075,884.6 ms, matching the
# certified 2026-12-16 export record (1,075,884 of 1,075,885 ms); the old 85,939-tick
# reading gave the pre-fix 1,356,990 ms.

Assert 'The sequence opens sixteen tracks' ($sequence.Tracks -eq 16)
Assert 'The sequence decodes its commands' ($sequence.CommandsDecoded -eq 27526)
Assert 'The sequence decodes its notes, including the sections held in calls' ($sequence.NotesDecoded -eq 8809)
Assert 'All 102 calls are followed and return to their caller' ($sequence.Calls -eq 102 -and $sequence.CallsFollowed -eq 102 -and $sequence.Returns -eq 102)
Assert 'The tick range is the longest followed track walk' ($sequence.TickRange -eq 68147)
Assert 'The first tempo is 126 BPM' ($sequence.Tempos.Count -gt 1 -and $sequence.Tempos[0] -eq 126 -and $sequence.Tempos[1] -eq 139)
Assert 'The first instrument switch is program 1 on bank 0' ($sequence.Instruments.Count -eq 145 -and $sequence.Instruments[0].Program -eq 1 -and $sequence.Instruments[0].Bank -eq 0)
$first = $sequence.TrackList[0].NoteList[0]
Assert 'The first note has its key, velocity and duration' ($first.Key -eq 81 -and $first.Velocity -eq 114 -and $first.Duration -eq 5 -and $first.Tick -eq 0)
Assert 'Only one command is skipped, opcode 0x00' ($sequence.SkippedCommands -eq 1 -and $sequence.SkippedByOpcode.ContainsKey(0) -and $sequence.SkippedByOpcode[0] -eq 1)
$badKey = 0; $badVelocity = 0; $notes = 0
foreach ($track in $sequence.TrackList) {
    foreach ($note in $track.NoteList) {
        $notes++
        if ($note.Key -lt 0 -or $note.Key -gt 127) { $badKey++ }
        if ($note.Velocity -lt 0 -or $note.Velocity -gt 127) { $badVelocity++ }
    }
}
Assert 'Every note key and velocity is inside MIDI range' ($badKey -eq 0 -and $badVelocity -eq 0 -and $notes -eq 8809)
Assert 'The parse finishes in under two seconds' ($stopwatch.ElapsedMilliseconds -lt 2000)

[ordered]@{
    Status = 'passed'; Assertions = $checks.Count; Source = $sdat[0].FullName
    Tracks = $sequence.Tracks; Commands = $sequence.CommandsDecoded; Notes = $sequence.NotesDecoded
    Ticks = $sequence.TickRange; Skipped = $sequence.SkippedCommands; Milliseconds = $stopwatch.ElapsedMilliseconds
    Summary = $sequence.Describe(); Checks = $checks.ToArray()
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) SSEQ assertions. Evidence: $run"
