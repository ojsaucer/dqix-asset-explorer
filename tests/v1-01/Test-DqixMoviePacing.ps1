[CmdletBinding()]
param(
    [string]$Build = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f')
)
# Proves the movie player paces frames by the rate on each catalog row, not by a fixed global rate
# and not at the decoder's free-run speed.
#
# On 8d4dd75 the reader presented every frame the decoder pipe supplied: a 15 fps movie of 285
# frames (19.0 s) reached frame 285 in about 2 s, and all six rates came out at decoder speed. The
# checks below read the pacing value for each of the six rows and then sample the reader's frame
# count over real clock seconds using a stub decoder that emits raw yuv420p frames as fast as it
# can. The player must still deliver only about 12 or 15 frames per second, read from the movie's
# own header, and the old build fails both the property check and the sample.
#
# No window is shown. A prepared build is needed for the six catalog rows and their movie files,
# so the suite is real-checkpoint and not in the ROM-free gate. No ROM is read and the accepted
# workspace is never written.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$DqixCompileExtras = @('src\DqixDesktop\Shell\MovieListing.cs')
. .\scripts\CompileAll2.ps1 | Out-Null

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) }
    else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

if (-not (Test-Path -LiteralPath $Build)) {
    Write-Host ("NOT RUN: the accepted clean reference build is not on this machine: " + $Build)
    Write-Host 'Pass -Build <prepared build folder> to run these checks.'
    exit 2
}

$expected = [ordered]@{
    'a006407' = 12.0
    'a006408' = 15.0
    'a006409' = 15.0
    'a006410' = 12.0
    'a006411' = 12.0
    'a006412' = 12.0
}

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-pacing-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$stub = Join-Path $fixture 'stub-ffmpeg.exe'
$oldFfmpeg = $env:DQIX_FFMPEG
$oldFrames = $env:STUB_FRAMES
try {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class PaceStubFfmpeg
{
    public static int Main(string[] args)
    {
        if (Array.IndexOf(args, "-version") >= 0) { Console.WriteLine("ffmpeg version stub"); return 0; }
        if (Array.IndexOf(args, "-decoders") >= 0) { Console.WriteLine(" V....D mobiclip  MobiClip video"); return 0; }
        if (Array.IndexOf(args, "-formats") >= 0) { Console.WriteLine(" DE mods  MobiClip video"); return 0; }
        int frames = int.Parse(Environment.GetEnvironmentVariable("STUB_FRAMES") ?? "2");
        int frameBytes = 256 * 192 * 3 / 2;
        byte[] frame = new byte[frameBytes];
        for (int i = 0; i < frameBytes; i++) frame[i] = 128;
        Stream output = Console.OpenStandardOutput();
        for (int i = 0; i < frames; i++) { output.Write(frame, 0, frameBytes); output.Flush(); }
        return 0;
    }
}
'@ -OutputAssembly $stub -OutputType ConsoleApplication
    $env:DQIX_FFMPEG = $stub
    $env:STUB_FRAMES = '2'
    [DqixMovieTools]::Forget()
    [DqixMovieTools]::UseWorkspace($fixture)

    $token = [Threading.CancellationToken]::None
    $listing = [Dqix.Working.MovieListing]::Read($Build, 2000, $token)
    Check 'the catalog listing has the six movies' ($listing.Movies.Count -eq 6) ("count " + $listing.Movies.Count)

    # One pacing value from each row: the rate read from the movie header drives the player's
    # frame delay (1000 / rate ms). A fixed global rate would give one value for both 12 and 15 fps.
    $delays = @{}
    foreach ($movie in $listing.Movies) {
        $id = $movie.Id
        $wantRate = $expected[$id]
        $wantDelay = 1000.0 / $wantRate
        $player = New-Object DqixMoviePlayer
        try {
            $null = $player.Play($movie.Path)
            $rate = $player.Rate
            $delay = $player.FrameDelayMilliseconds
            $ok = ($null -ne $delay) -and [math]::Abs([double]$rate - $wantRate) -le 0.001 -and [math]::Abs([double]$delay - $wantDelay) -le 0.001
            Check ("the pacing value read from row " + $id + " is " + $wantDelay.ToString('0.###') + " ms at " + $wantRate.ToString('0.###') + " fps") $ok ("rate=" + $rate + " delay=" + $delay)
            if ($null -ne $delay) { $delays[$id] = [double]$delay }
        }
        finally { try { $player.Stop() } catch { }; try { $player.Dispose() } catch { } }
    }
    Check 'the 12 fps and 15 fps rows do not share one global pacing value' ($delays.ContainsKey('a006407') -and $delays.ContainsKey('a006408') -and [math]::Abs($delays['a006407'] - $delays['a006408']) -gt 10.0) (($delays.Keys | Sort-Object | ForEach-Object { $_ + '=' + $delays[$_] }) -join ' ')

    # Real clock seconds with a decoder that emits all its frames at once: the reader must still
    # release only about the movie's own rate per second. Two rows cover both rates (12 and 15).
    foreach ($id in @('a006407', 'a006408')) {
        $movie = @($listing.Movies | Where-Object { $_.Id -eq $id })[0]
        $wantRate = $expected[$id]
        $env:STUB_FRAMES = '100'
        $player = New-Object DqixMoviePlayer
        try {
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $null = $player.Play($movie.Path)
            while ($player.FramesShown -eq 0 -and $sw.Elapsed.TotalSeconds -lt 5) { Start-Sleep -Milliseconds 5 }
            $t0 = $sw.Elapsed.TotalSeconds
            while ($sw.Elapsed.TotalSeconds -lt ($t0 + 1.0)) { Start-Sleep -Milliseconds 5 }
            $atOne = $player.FramesShown
            while ($sw.Elapsed.TotalSeconds -lt ($t0 + 2.0)) { Start-Sleep -Milliseconds 5 }
            $atTwo = $player.FramesShown
            $firstSecond = $atOne - 1
            $secondSecond = $atTwo - $atOne
            $ok = [math]::Abs($firstSecond - $wantRate) -le 2 -and [math]::Abs($secondSecond - $wantRate) -le 2
            Check ("row " + $id + " plays at about " + $wantRate.ToString('0.###') + " frames per second from a fast decoder") $ok ("frames at 1s=" + $atOne + " at 2s=" + $atTwo + " (expected about " + $wantRate + "/s)")
        }
        finally { try { $player.Stop() } catch { }; try { $player.Dispose() } catch { } }
    }

    $source = [IO.File]::ReadAllText((Join-Path $root 'src\DqixDesktop\Media\DqixMovieTools.cs'))
    Check 'the player computes the frame slot from the movie rate, not a fixed interval' ($source.Contains('FrameDelayFor') -and $source.Contains('(double)System.Diagnostics.Stopwatch.Frequency / fps')) 'DqixMovieTools.cs does not pace by fps'
    Check 'the repaint timer is rounded up so it never fires faster than the frame rate' ($source.Contains('(int)Math.Ceiling(FrameDelayFor(fps))')) 'timer interval is not rounded up from the frame delay'
}
finally {
    $env:DQIX_FFMPEG = $oldFfmpeg
    $env:STUB_FRAMES = $oldFrames
    [DqixMovieTools]::Forget()
    Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ("Result: " + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + " - " + $checks + " check(s), " + $failed + " failed")
exit $(if ($failed -eq 0) { 0 } else { 1 })
