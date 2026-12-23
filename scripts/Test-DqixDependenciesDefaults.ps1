<# ROM-free regression for dependency verification through powershell.exe -File. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$run = Join-Path $env:TEMP ('opencode\dependency-default-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks = 0
function Invoke-Probe([string]$Name, [string]$Extra, [bool]$ExpectedSuccess) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = 'powershell.exe'
    $info.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'Verify-DqixDependencies.ps1') + '" ' + $Extra
    $info.WorkingDirectory = $run
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $child = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $child.StandardOutput.ReadToEndAsync()
        $stderr = $child.StandardError.ReadToEndAsync()
        if (!$child.WaitForExit(60000)) {
            $child.Kill()
            $child.WaitForExit()
            throw "Dependency probe timed out: $Name"
        }
        $out = $stdout.Result
        $err = $stderr.Result
        [IO.File]::WriteAllText((Join-Path $run ($Name + '.stdout.log')), $out)
        [IO.File]::WriteAllText((Join-Path $run ($Name + '.stderr.log')), $err)
        if (($child.ExitCode -eq 0) -ne $ExpectedSuccess) { throw "Dependency probe failed: $Name; exit=$($child.ExitCode); $err" }
        if ($ExpectedSuccess -and $out -notmatch 'Verified \d+ required runtime files') { throw "Dependency probe had no verification result: $Name" }
        $script:checks++
        Write-Host "PASS: $Name"
    } finally { $child.Dispose() }
}
Invoke-Probe 'default-source-only-from-unrelated-cwd' '-SourceOnly' $true
Invoke-Probe 'explicit-source-only' ('-Workspace "' + $root + '" -SourceOnly') $true
Invoke-Probe 'explicit-missing-workspace-refused' ('-Workspace "' + (Join-Path $run 'missing') + '" -SourceOnly') $false
Write-Output "PASS: $checks dependency-default checks; evidence=$run"
