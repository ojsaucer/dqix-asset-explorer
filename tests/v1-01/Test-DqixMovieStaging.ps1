param(
    [string]$MoviePath = $env:DQIX_V1_MOVIE
)
# Proves the MP4 part file lives in the workspace Staging folder and is cleaned on success, on
# cancel and after a crash.
#
# FFmpeg is replaced by a stub executable that writes the file it is given, because this machine has
# no FFmpeg copy and the point of the test is the staging rule, not the video encoder. The stub keeps
# the real argument shape: the last argument is the output path.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
. .\scripts\CompileAll2.ps1 | Out-Null

$run = Join-Path $env:TEMP 'v1-01\movie-staging'
if (Test-Path $run) { Remove-Item -Recurse -Force $run }
New-Item -ItemType Directory -Force -Path $run | Out-Null
$ws = Join-Path $run 'ws'
New-Item -ItemType Directory -Force -Path $ws | Out-Null
$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) }
    else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

$stub = Join-Path $run 'stub-ffmpeg.exe'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Threading;
public static class StubFfmpeg
{
    public static int Main(string[] args)
    {
        // The application probes for the two capabilities a .mods movie needs before it exports.
        // This stub never encodes; it answers the probe so the staging rule is what the test measures.
        if (Array.IndexOf(args, "-version") >= 0) { Console.WriteLine("ffmpeg version stub"); return 0; }
        if (Array.IndexOf(args, "-decoders") >= 0) { Console.WriteLine(" V....D mobiclip  MobiClip video"); return 0; }
        if (Array.IndexOf(args, "-formats") >= 0) { Console.WriteLine(" DE mods  MobiClip video"); return 0; }
        string path = args[args.Length - 1];
        // Write first, then wait: a killed encoder leaves a part file, which is the crash case.
        File.WriteAllBytes(path, new byte[2048]);
        int sleep = int.Parse(Environment.GetEnvironmentVariable("STUB_SLEEP") ?? "0");
        if (sleep > 0) Thread.Sleep(sleep);
        return int.Parse(Environment.GetEnvironmentVariable("STUB_EXIT") ?? "0");
    }
}
'@ -OutputAssembly $stub -OutputType ConsoleApplication
$env:DQIX_FFMPEG = $stub
[DqixMovieTools]::Forget()
[DqixMovieTools]::UseWorkspace($ws)

$movie = Join-Path $run 'movie.mods'
if (-not $MoviePath) {
    $found = @(Get-ChildItem -Path (Join-Path $env:TEMP 'v1-acceptance\ws-clean') -Filter 'TD_nouhin_DS_form.mods' -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($found.Count -eq 0) { Write-Host 'no prepared workspace has the test movie; pass -Movie'; exit 1 }
    $MoviePath = $found[0].FullName
}
Copy-Item $MoviePath $movie
$movies = Join-Path $ws 'Staging\movies'
function Staged {
    if (-not (Test-Path $movies)) { return 0 }
    return @(Get-ChildItem $movies -Recurse -File).Count
}

# 1. Success: the destination appears, the staged folder does not.
$ok = Join-Path $run 'ok.mp4'
$env:STUB_SLEEP = '0'; $env:STUB_EXIT = '0'
$message = [DqixMovieTools]::ExportMp4($movie, $ok)
Check 'success writes the destination' (Test-Path $ok) 'no file'
Check 'success reports the export' ($message -like 'Exported ok.mp4*') $message
Check 'success leaves no staged file' ((Staged) -eq 0) ((Staged).ToString() + ' file(s) left')

# 2. Cancel: the destination must not appear, and the staged folder must go.
$cancelled = Join-Path $run 'cancelled.mp4'
$env:STUB_SLEEP = '20000'
$token = New-Object System.Threading.CancellationTokenSource
# CancelAfter keeps the timer inside .NET; a PowerShell callback on a .NET thread is not supported.
$token.CancelAfter(900)
$kind = 'no exception'
try { [DqixMovieTools]::ExportMp4($movie, $cancelled, $token.Token) | Out-Null }
catch {
    $inner = $_.Exception
    while ($inner.InnerException -ne $null) { $inner = $inner.InnerException }
    $kind = $inner.GetType().Name
}
Check 'cancel stops the export' ($kind -eq 'OperationCanceledException') $kind
Check 'cancel leaves no destination' (-not (Test-Path $cancelled)) 'destination exists'
Check 'cancel leaves no staged file' ((Staged) -eq 0) ((Staged).ToString() + ' file(s) left')

# 3. FFmpeg failure: same rule as a cancel.
$failedExport = Join-Path $run 'failed.mp4'
$env:STUB_SLEEP = '0'; $env:STUB_EXIT = '3'
$kind = 'no exception'
try { [DqixMovieTools]::ExportMp4($movie, $failedExport) | Out-Null }
catch {
    $inner = $_.Exception
    while ($inner.InnerException -ne $null) { $inner = $inner.InnerException }
    $kind = $inner.GetType().Name
}
Check 'a refused export is reported' ($kind -eq 'InvalidDataException') $kind
Check 'a refused export leaves no destination' (-not (Test-Path $failedExport)) 'destination exists'
Check 'a refused export leaves no staged file' ((Staged) -eq 0) ((Staged).ToString() + ' file(s) left')

# 4. Crash: a real export process is killed in the middle, then the application starts and sweeps.
$env:STUB_SLEEP = '60000'; $env:STUB_EXIT = '0'
$crashed = Join-Path $run 'crashed.mp4'
$script = Join-Path $run 'crash.ps1'
@"
`$ErrorActionPreference = 'Stop'
Set-Location '$root'
. .\scripts\CompileAll2.ps1 | Out-Null
[Environment]::SetEnvironmentVariable('DQIX_FFMPEG', '$stub')
[Environment]::SetEnvironmentVariable('STUB_SLEEP', '60000')
[DqixMovieTools]::UseWorkspace('$ws')
[DqixMovieTools]::ExportMp4('$movie', '$crashed')
"@ | Set-Content -Encoding ASCII $script
$child = Start-Process powershell.exe -ArgumentList @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', $script) -PassThru -WindowStyle Hidden
$deadline = (Get-Date).AddSeconds(180)
while ((Get-Date) -lt $deadline -and -not (Get-ChildItem (Join-Path $ws 'Staging\movies') -Recurse -File -ErrorAction SilentlyContinue)) { Start-Sleep -Milliseconds 250 }
$staged = Staged
# Kill as soon as the part file is there: the encoder is still waiting, so this is a real crash.
Stop-Process -Id $child.Id -Force -ErrorAction SilentlyContinue
Get-Process -Name 'stub-ffmpeg' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 1
Check 'the crash left a staged part file' ($staged -ge 1) 'nothing was staged before the kill'
Check 'the crash left no destination' (-not (Test-Path $crashed)) 'destination exists'

$exe = Join-Path $root 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe'
if (Test-Path $exe) {
    & $exe -ConverterProbe -Workspace $ws | Out-Null
    Check 'the next launch sweeps the crashed export' ((Staged) -eq 0) ((Staged).ToString() + ' file(s) left')
} else {
    Check 'the next launch sweeps the crashed export' $false 'no built application to start'
}

# 5. No workspace means no place for a part file, and that is said plainly.
[DqixMovieTools]::UseWorkspace($null)
$kind = 'no exception'
try { [DqixMovieTools]::ExportMp4($movie, (Join-Path $run 'nowhere.mp4')) | Out-Null }
catch {
    $inner = $_.Exception
    while ($inner.InnerException -ne $null) { $inner = $inner.InnerException }
    $kind = $inner.GetType().Name + ': ' + $inner.Message
}
Check 'an export without a workspace is refused' ($kind -like 'InvalidOperationException: No workspace*') $kind

Write-Host ("checks " + $checks + " failed " + $failed)
if ($failed -ne 0) { exit 1 }
exit 0
