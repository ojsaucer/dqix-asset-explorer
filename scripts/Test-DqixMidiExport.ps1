<#
.SYNOPSIS
Writes a MIDI file from a real SSEQ and parses it back independently.
.DESCRIPTION
Real-checkpoint test. Reads the first used bgm.sdat sequence from the prepared workspace, writes the MIDI file,
then walks the bytes itself: header, every chunk length, every delta, every event and the
end-of-track meta, and asserts the counts the reader produced. It does not trust the writer's own
numbers. Lengths and shifts use multiplication, because PowerShell gives -shl the same precedence
as + and would fold a shifted value into the next byte.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\midi-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
# The proof fixture is the prepared build's own bgm.sdat; the asserted counts only match this file.
$prepared = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab/UNPACKED/data/data/sound/bgm.sdat'
$sdat = @()
if (Test-Path -LiteralPath $prepared) { $sdat = @(Get-Item -LiteralPath $prepared) }
if ($sdat.Count -eq 0) { $sdat = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'DQIX_DATA') -Recurse -Filter 'bgm.sdat' -ErrorAction SilentlyContinue | Select-Object -First 1) }
if ($sdat.Count -eq 0) { throw "Missing real checkpoint fixture: a bgm.sdat under $PSScriptRoot\DQIX_DATA." }
if ($null -eq ('DqixMidiExport' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function U32([byte[]]$b, [int]$at) { [long]$b[$at] * 16777216L + [long]$b[$at + 1] * 65536L + [long]$b[$at + 2] * 256L + [long]$b[$at + 3] }

$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$sdatBytes = [IO.File]::ReadAllBytes($sdat[0].FullName)
$sequenceIds = [DqixSdatIndex]::ListFileIds($sdatBytes, 0)
$sequenceIndex = -1
for ($i = 0; $i -lt $sequenceIds.Length; $i++) { if ($sequenceIds[$i] -ge 0) { $sequenceIndex = $i; break } }
Assert 'The first used sequence row is row 1, naming FAT file 0' ($sequenceIndex -eq 1 -and $sequenceIds[1] -eq 0)
$sequence = [DqixSseq]::ReadSdatSequence($sdatBytes, $sequenceIndex, 'bgm.sdat')
$result = [DqixMidiExport]::Export($sequence, (Join-Path $run 'bgm0.mid'))
$bytes = [IO.File]::ReadAllBytes($result.Path)
$source = $sequence.TempoList | ForEach-Object { [int]$_.Tick } | Sort-Object

Assert 'The file starts with an MThd header' ([Text.Encoding]::ASCII.GetString($bytes, 0, 4) -eq 'MThd')
$format = [int]$bytes[8] * 256 + $bytes[9]
$tracks = [int]$bytes[10] * 256 + $bytes[11]
$division = [int]$bytes[12] * 256 + $bytes[13]
Assert 'The header declares format 1 and division 96' ($format -eq 1 -and $division -eq 96)
Assert 'The header declares 17 tracks' ($tracks -eq 17)
# Re-measured 2026-12-23: the file is 95,104 bytes and 136,294 ticks (the tick-walk fix gives
# a 68,147-tick sequence; two MIDI ticks per SSEQ tick), with 8,809 note-ons, 56 tempos and
# 5,417 mapped control events (5,189 CC, 228 pitch bends) from the 5,515 classic control opcodes.
Assert 'The file is 95,104 bytes' ($bytes.Length -eq 95104)

$at = 14; $chunks = 0; $notes = 0; $tempos = 0; $lastTick = 0; $badStatus = 0
$controls = 0; $bends = 0; $sysex = 0
$tempoTicks = [Collections.Generic.List[int]]::new()
$badList = [Collections.Generic.List[string]]::new()
# 0xFF masks to 0xF0, which is the system/meta status family. 0xB0/0xE0 are the control and
# pitch-bend events from the reference converter mapping.
$allowed = @(0x80, 0x90, 0xB0, 0xC0, 0xE0, 0xF0)
while ($at + 8 -le $bytes.Length) {
    $id = [Text.Encoding]::ASCII.GetString($bytes, $at, 4)
    Assert "Chunk $chunks is an MTrk chunk" ($id -eq 'MTrk')
    $length = U32 $bytes ($at + 4)
    Assert "Chunk $chunks stays inside the file" ($at + 8 + $length -le $bytes.Length)
    if ($chunks -eq 0) { Assert 'The conductor chunk is 433 bytes for 56 tempo events at their own ticks' ($length -eq 433) }
    $end = $at + 8 + $length
    Assert "Chunk $chunks ends with an end-of-track meta" ($bytes[$end - 3] -eq 0xFF -and $bytes[$end - 2] -eq 0x2F -and $bytes[$end - 1] -eq 0x00)
    $p = $at + 8
    $tick = 0L
    while ($p -lt $end - 4) {
        $delta = 0
        do { $delta = $delta * 128 + ($bytes[$p] -band 0x7F); $p++ } while (($bytes[$p - 1] -band 0x80) -ne 0)
        Assert "Delta on chunk $chunks is non-negative" ($delta -ge 0)
        $tick += $delta
        Assert "Chunk $chunks has a whole event inside its body" ($p -lt $end - 4)
        $status = $bytes[$p]
        if ($allowed -notcontains ($status -band 0xF0)) { $badStatus++; $badList.Add(("{0:x2}@{1}" -f $status, $p)) }
        if ($status -eq 0xFF) {
            $type = $bytes[$p + 1]; $p += 2
            $meta = 0
            do { $meta = $meta * 128 + ($bytes[$p] -band 0x7F); $p++ } while (($bytes[$p - 1] -band 0x80) -ne 0)
            $p += $meta
            if ($type -eq 0x51) { $tempos++; if ($chunks -eq 0) { $tempoTicks.Add([int]$tick) } }
            continue
        }
        $kind = $status -band 0xF0
        if ($kind -eq 0xF0) {
            $p++
            $length = 0
            do { $length = $length * 128 + ($bytes[$p] -band 0x7F); $p++ } while (($bytes[$p - 1] -band 0x80) -ne 0)
            $p += $length
            $sysex++
            continue
        }
        if ($kind -eq 0xC0 -or $kind -eq 0xD0) { $p += 2; continue }
        if ($kind -eq 0xB0) { $controls++; $p += 3; continue }
        if ($kind -eq 0xE0) { $bends++; $p += 3; continue }
        if ($kind -eq 0x90) { $notes++ }
        $p += 3
    }
    Assert "Every event of chunk $chunks ends inside the chunk" ($p -eq $end - 4)
    $chunks++
    if ($tick -gt $lastTick) { $lastTick = $tick }
    $at = $end
}

Assert 'There are 17 chunks' ($chunks -eq 17)
Assert 'The file holds 8,809 note-on events, as the reader counted' ($notes -eq 8809)
Assert 'The file holds 56 tempo events, as the reader counted' ($tempos -eq 56)
Assert 'The conductor holds all 56 tempo events' ($tempoTicks.Count -eq 56)
Assert 'The file holds all 5,189 CC control events from the reference mapping' ($controls -eq 5189)
Assert 'The file holds all 228 pitch bends from the reference mapping' ($bends -eq 228)
Assert 'No master-volume SysEx appears in this sequence' ($sysex -eq 0)
Assert 'The writer mapped 5,417 source control events and counted 98 unmapped' ($result.ControlEvents -eq 5417 -and $result.UnmappedControlEvents -eq 98)
Assert 'Tempo ticks in the file are non-decreasing' ((@($tempoTicks) -join ',') -eq ((@($tempoTicks) | Sort-Object) -join ','))
Assert 'Tempo ticks match the reader''s ticks, scaled by two' ((@($tempoTicks | ForEach-Object { $_ / 2 }) -join ',') -eq ((@($source) -join ',')))
Assert 'The first tempo sits at tick 0' ($tempoTicks[0] -eq 0)
Assert ('No status byte outside the set the writer emits [' + ($badList -join ',') + ']') ($badStatus -eq 0)
Assert 'The last event tick is 136,198 (the writer reports the 136,294-tick track end)' ($lastTick -eq 136198 -and $result.RightTicks -eq 136294 -and $lastTick -le $result.RightTicks)

[ordered]@{
    Status = 'passed'; Assertions = $checks.Count; File = $result.Path; Bytes = $bytes.Length
    Format = $format; Tracks = $tracks; Chunks = $chunks; NoteOn = $notes; TempoEvents = $tempos
    ConductorBytes = 433; LastTick = $lastTick; Summary = $result.Summary; Checks = $checks.ToArray()
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) MIDI export assertions. Evidence: $run"
