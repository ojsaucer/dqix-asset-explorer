# Synthetic checks for the movie preview state: pause freezes the frame and position, resume
# continues the next frame, seek while paused stays paused on the target frame's slot, fractional
# seek snaps to the frame that covers the requested time, and a seek to the end ends cleanly.
# No ROM, prepared workspace, real movie or real FFmpeg is used; a stub decoder writes raw frames.
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-state-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixMoviePlayer' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (!$Value) { throw ('FAIL: ' + $Name) }
}
function Put-U32([byte[]]$Bytes, [int]$At, [long]$Value) {
    $Bytes[$At] = $Value -band 0xFF; $Bytes[$At + 1] = ($Value -shr 8) -band 0xFF
    $Bytes[$At + 2] = ($Value -shr 16) -band 0xFF; $Bytes[$At + 3] = ($Value -shr 24) -band 0xFF
}
function Wait-Frames([DqixMoviePlayer]$Player, [int]$Count, [double]$Seconds) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($Player.FramesShown -lt $Count -and $sw.Elapsed.TotalSeconds -lt $Seconds) { Start-Sleep -Milliseconds 2 }
    return ($Player.FramesShown -ge $Count)
}
function Wait-Ended([DqixMoviePlayer]$Player, [double]$Seconds) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($Player.Playing -and $sw.Elapsed.TotalSeconds -lt $Seconds) { Start-Sleep -Milliseconds 10 }
    return (-not $Player.Playing)
}

$fixture = Join-Path $run 'fixture'
[void][IO.Directory]::CreateDirectory($fixture)
$stub = Join-Path $fixture 'stub-ffmpeg.exe'
$movie = Join-Path $fixture 'state.mods'
$oldFfmpeg = $env:DQIX_FFMPEG
$oldFrames = $env:STUB_FRAMES
$player = $null
$endPlayer = $null
try {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class MovieStateStubFfmpeg
{
    public static int Main(string[] args)
    {
        if (Array.IndexOf(args, "-version") >= 0) { Console.WriteLine("ffmpeg version stub"); return 0; }
        if (Array.IndexOf(args, "-decoders") >= 0) { Console.WriteLine(" V....D mobiclip  MobiClip video"); return 0; }
        if (Array.IndexOf(args, "-formats") >= 0) { Console.WriteLine(" DE mods  MobiClip video"); return 0; }
        int frames = int.Parse(Environment.GetEnvironmentVariable("STUB_FRAMES") ?? "2");
        int frameBytes = 256 * 192 * 3 / 2;
        byte[] frame = new byte[frameBytes];
        Stream output = Console.OpenStandardOutput();
        for (int i = 0; i < frames; i++)
        {
            for (int y = 0; y < 256 * 192; y++) frame[y] = (byte)((i * 7 + y) & 0xFF);
            for (int c = 256 * 192; c < frameBytes; c++) frame[c] = 128;
            output.Write(frame, 0, frameBytes);
            output.Flush();
        }
        return 0;
    }
}
'@ -OutputAssembly $stub -OutputType ConsoleApplication
    # Synthetic MODS N3 container: 30 frames at 12 fps, 256x192, one-byte payloads.
    $frameCount = 30
    $keyOffset = 0x34 + $frameCount * 5
    $mods = New-Object byte[] ($keyOffset + 8)
    [Text.Encoding]::ASCII.GetBytes('MODS').CopyTo($mods, 0)
    $mods[4] = [byte][char]'N'; $mods[5] = [byte][char]'3'
    $mods[0x06] = 1
    Put-U32 $mods 0x08 $frameCount; Put-U32 $mods 0x0C 256; Put-U32 $mods 0x10 192
    Put-U32 $mods 0x14 (12 * 16777216); Put-U32 $mods 0x20 1; Put-U32 $mods 0x24 0
    Put-U32 $mods 0x28 $keyOffset; Put-U32 $mods 0x2C 1
    $mods[0x30] = [byte][char]'H'; $mods[0x31] = [byte][char]'E'
    $at = 0x34
    for ($i = 0; $i -lt $frameCount; $i++) {
        [BitConverter]::GetBytes([int](1 -shl 14)).CopyTo($mods, $at)
        $mods[$at + 4] = [byte]($i + 1)
        $at += 5
    }
    Put-U32 $mods $keyOffset 0; Put-U32 $mods ($keyOffset + 4) 0x34
    [IO.File]::WriteAllBytes($movie, $mods)
    $parsed = [DqixModsMovie]::Read($mods, $movie)
    Assert 'Synthetic MODS declares 30 frames at 12 fps' ($parsed.FrameCount -eq 30 -and [Math]::Abs($parsed.Fps - 12.0) -lt 0.001 -and $parsed.Width -eq 256 -and $parsed.Height -eq 192)

    $env:DQIX_FFMPEG = $stub
    $env:STUB_FRAMES = '30'
    [DqixMovieTools]::Forget()
    [DqixMovieTools]::UseWorkspace($fixture)
    $player = New-Object DqixMoviePlayer
    $msg = $player.Play($movie)
    Assert 'Stub playback starts at the movie rate' ($msg -match 'state\.mods' -and [Math]::Abs($player.Rate - 12.0) -lt 0.001 -and $player.TotalFrames -eq 30 -and [Math]::Abs($player.DurationSeconds - 2.5) -lt 0.001)
    Assert 'Playback reaches the first frames' (Wait-Frames $player 2 4)
    $player.Pause()
    $pausedFrames = $player.FramesShown; $pausedPosition = $player.PositionSeconds
    Start-Sleep -Milliseconds 450
    Assert 'Pause freezes frame count, position and frame' ($player.Paused -and $player.FramesShown -eq $pausedFrames -and [Math]::Abs($player.PositionSeconds - $pausedPosition) -lt 0.0000001 -and $player.CurrentFrame -ne $null -and $player.StatusText -match 'Movie paused at')
    $firstAfterPause = $player.FramesShown
    $player.Resume()
    $resumed = Wait-Frames $player ($firstAfterPause + 1) 2
    Assert 'Resume presents the very next frame without skipping' ($resumed -and -not $player.Paused -and $player.FramesShown -eq ($firstAfterPause + 1) -and [Math]::Abs($player.PositionSeconds - ($player.FramesShown / 12.0)) -lt 0.000001)
    $player.Pause()
    Start-Sleep -Milliseconds 100
    $beforeSeek = $player.FramesShown
    $seekMessage = $player.Seek(0.5)
    Assert 'Seek while paused stays paused and starts a new frame run' ($player.Paused -and $player.Playing -and $seekMessage -match 'Movie paused at 0\.5')
    Assert 'Seek while paused shows its first frame' (Wait-Frames $player 1 3)
    Assert 'Seek while paused snaps to the covering frame slot and shows only one frame' ($player.FramesShown -eq 1 -and [Math]::Abs($player.PositionSeconds - (7.0 / 12.0)) -lt 0.000001)
    Start-Sleep -Milliseconds 350
    Assert 'Seek while paused never advances to a second frame while paused' ($player.Paused -and $player.Playing -and $player.FramesShown -eq 1 -and [Math]::Abs($player.PositionSeconds - (7.0 / 12.0)) -lt 0.000001)
    $player.Resume()
    Assert 'Resuming after a paused seek continues on the next frame slot' ((Wait-Frames $player 2 2) -and [Math]::Abs($player.PositionSeconds - (8.0 / 12.0)) -lt 0.000001)
    $player.Stop()

    # A seek to the duration shows the last frame and ends cleanly; it does not error with no frames.
    $env:STUB_FRAMES = '1'
    $endPlayer = New-Object DqixMoviePlayer
    $null = $endPlayer.Play($movie)
    Assert 'One-frame stub playback ends cleanly' ((Wait-Ended $endPlayer 4) -and $endPlayer.FramesShown -eq 1 -and $endPlayer.StatusText -match 'End of movie after 1 frame')
    $null = $endPlayer.Seek($endPlayer.DurationSeconds)
    Assert 'Seek to the duration ends cleanly without an FFmpeg error' ((Wait-Ended $endPlayer 4) -and $endPlayer.FramesShown -eq 1 -and [Math]::Abs($endPlayer.PositionSeconds - 2.5) -lt 0.000001 -and $endPlayer.StatusText -match 'End of movie after 1 frame' -and $endPlayer.StatusText -notmatch 'FFmpeg wrote no frames')
    $endPlayer.Stop()

    Write-Output ('PASS: ' + $checks.Count + ' movie player state checks passed, 0 failed.')
    exit 0
}
finally {
    if ($player -ne $null) { try { $player.Stop() } catch { }; try { $player.Dispose() } catch { } }
    if ($endPlayer -ne $null) { try { $endPlayer.Stop() } catch { }; try { $endPlayer.Dispose() } catch { } }
    $env:DQIX_FFMPEG = $oldFfmpeg
    $env:STUB_FRAMES = $oldFrames
    try { [DqixMovieTools]::Forget() } catch { }
    if (Test-Path -LiteralPath $run) { try { Remove-Item -LiteralPath $run -Recurse -Force } catch { } }
}
