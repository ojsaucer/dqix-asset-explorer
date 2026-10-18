# Test-harness process runner. Keep the actual Process started by .NET so exit
# codes remain available, and drain both streams concurrently without runspaces.
. "$PSScriptRoot\DqixFileSafety.ps1"
function Invoke-DqixValidationProcess([string]$Arguments, [string]$LogPath, [int]$TimeoutMilliseconds = 7200000) {
    if ($TimeoutMilliseconds -lt 1) { throw 'A positive process timeout is required.' }
    $LogPath = Get-DqixLocalPath $LogPath
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    $start.Arguments = $Arguments
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $stdout=$null;$stderr=$null;$outTask=$null;$errTask=$null;$started=$false
    $clock=[Diagnostics.Stopwatch]::StartNew()
    try {
        $stdout=[IO.FileStream]::new($LogPath+'.stdout',[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read,4096,[IO.FileOptions]::Asynchronous)
        $stderr=[IO.FileStream]::new($LogPath+'.stderr',[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read,4096,[IO.FileOptions]::Asynchronous)
        $started=$process.Start()
        if (!$started) { throw 'Could not start validation child.' }
        $outTask=$process.StandardOutput.BaseStream.CopyToAsync($stdout)
        $errTask=$process.StandardError.BaseStream.CopyToAsync($stderr)
        if (!$process.WaitForExit($TimeoutMilliseconds)) {
            $process.Kill();$process.WaitForExit()
            throw "Validation child timed out; see $LogPath.*"
        }
        [void]$outTask.GetAwaiter().GetResult();[void]$errTask.GetAwaiter().GetResult()
        $stdout.Flush();$stderr.Flush()
        $exitCode=$process.ExitCode
        if ($null -eq $exitCode) { throw 'Validation child exit code is unavailable; the gate cannot pass.' }
        [pscustomobject]@{ExitCode=$exitCode;ProcessId=$process.Id;Milliseconds=$clock.Elapsed.TotalMilliseconds;LogPath=$LogPath}
    } finally {
        if ($started -and !$process.HasExited) { $process.Kill();$process.WaitForExit() }
        if ($outTask) { try {[void]$outTask.GetAwaiter().GetResult()} catch {} }
        if ($errTask) { try {[void]$errTask.GetAwaiter().GetResult()} catch {} }
        if ($stdout) {$stdout.Dispose()};if ($stderr) {$stderr.Dispose()};$process.Dispose()
    }
}
