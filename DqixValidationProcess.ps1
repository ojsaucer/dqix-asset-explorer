# Test-harness process runner. Keep the actual Process started by .NET so exit
# codes remain available, and drain both streams concurrently without runspaces.
. "$PSScriptRoot\DqixFileSafety.ps1"
function Invoke-DqixValidationProcess([string]$Arguments, [string]$LogPath, [int]$TimeoutMilliseconds = 7200000) {
    if ($TimeoutMilliseconds -lt 1) { throw 'A positive process timeout is required.' }
    $LogPath = Get-DqixLocalPath $LogPath
    # Use cmd.exe with file redirection so descendant processes cannot keep the
    # parent's redirected pipes open and deadlock WaitForExit.
    $stdoutPath = $LogPath + '.stdout'
    $stderrPath = $LogPath + '.stderr'
    foreach ($p in @($stdoutPath, $stderrPath)) { if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force } }
    $cmdArgs = '/c powershell.exe ' + $Arguments + ' > "' + $stdoutPath + '" 2> "' + $stderrPath + '"'
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = 'cmd.exe'
    $start.Arguments = $cmdArgs
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $started=$false
    try {
        $started=$process.Start()
        if (!$started) { throw 'Could not start validation child.' }
        if (!$process.WaitForExit($TimeoutMilliseconds)) {
            try { & taskkill /PID $process.Id /T /F 2>$null | Out-Null } catch {}
            try { if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() } } catch {}
            throw "Validation child timed out; see $LogPath.*"
        }
        $exitCode=$process.ExitCode
        if ($null -eq $exitCode) { throw 'Validation child exit code is unavailable; the gate cannot pass.' }
        [pscustomobject]@{ExitCode=$exitCode;ProcessId=$process.Id;Milliseconds=$clock.Elapsed.TotalMilliseconds;LogPath=$LogPath}
    } finally {
        if ($started -and !$process.HasExited) { try { & taskkill /PID $process.Id /T /F 2>$null | Out-Null } catch {}; try { if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() } } catch {} }
        $process.Dispose()
    }
}
