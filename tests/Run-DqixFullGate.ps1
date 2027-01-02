<#
.SYNOPSIS
Runs the gate suites derived from tests/registry.json by ci/Get-DqixGateSuites.ps1, one child process per suite, and logs
each suite's real process exit code. Each child shares this console (-NoNewWindow), because a new
console window takes the activation that the focus tests need, and reads an empty standard input.

.DESCRIPTION
The desktop app is rebuilt before any suite runs, so a stale build can never decide a gate
result. The exit code is read as a number from the child process object. A code of 0 is a pass;
any other number is a failure. A suite that returns no numeric code at all is logged as
"no-code" and counted as a failure, so the summary cannot look clean when a suite did not
report. A suite whose output has any SKIP line is logged as a skip, even when other checks in
it passed; the PASS lines it did print stay in the log so the partial coverage is visible.

The last line of the log is:
  SLICE SUMMARY suites=<n> pass=<n> fail=<n> skip=<n> no-code=<n>

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\Run-DqixFullGate.ps1 -Log C:\path\gate.log
#>
[CmdletBinding()]
param(
    [string]$Log = (Join-Path $env:TEMP 'gate-full.log'),
    [string]$Root = '',
    [string]$OutputDir = '',
    [string[]]$Only = @(),
    [string[]]$Extra = @(),
    [double]$LockTimeoutSeconds = 0
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
if (-not $OutputDir) { $OutputDir = Join-Path $env:TEMP 'dqix-gate-output' }
$Only = @($Only -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Extra = @($Extra -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })

$gate = Join-Path $Root 'scripts\Test-DqixPublicReadiness.ps1'
if (-not (Test-Path -LiteralPath $gate -PathType Leaf)) { throw "Gate script not found: $gate" }
$helper = Join-Path $Root 'ci\Get-DqixGateSuites.ps1'
if (-not (Test-Path -LiteralPath $helper -PathType Leaf)) { throw "Gate suite helper not found: $helper" }
. $helper
. (Join-Path $Root 'ci\Invoke-DqixExclusive.ps1')
$gateLock = Enter-DqixExclusive -Name 'gate' -Operation 'Run-DqixFullGate' -TimeoutSeconds $LockTimeoutSeconds
try {
$gatePlan = Get-DqixGateSuitePlan -RepoRoot $Root
$suites = New-Object System.Collections.ArrayList
foreach ($planSuite in @($gatePlan.Suites)) {
    [void]$suites.Add([pscustomobject]@{
        File = [string]$planSuite.File
        Args = @($planSuite.Args)
        Path = [string]$planSuite.Path
    })
}
if ($suites.Count -eq 0 -and $Only.Count -eq 0 -and $Extra.Count -eq 0) { throw 'No suites found in the gate registry.' }

if ($Only.Count -gt 0) {
    $pick = New-Object System.Collections.ArrayList
    foreach ($name in $Only) {
        $hit = @($suites | Where-Object { $_.File -eq $name })
        if ($hit.Count -eq 0) { throw "Suite is not in the gate list: $name" }
        [void]$pick.Add($hit[0])
    }
    $suites = $pick
}
foreach ($extraPath in $Extra) {
    if (-not (Test-Path -LiteralPath $extraPath -PathType Leaf)) { throw "Extra suite not found: $extraPath" }
    [void]$suites.Add([pscustomobject]@{
        File = [IO.Path]::GetFileName($extraPath)
        Args = @()
        Path = (Resolve-Path -LiteralPath $extraPath).Path
    })
}
if ($suites.Count -eq 0) { throw 'No suites to run.' }

$outDir = $OutputDir
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
# Every suite gets an empty, valid standard input. A closed or hidden console made some suites
# read an invalid handle ("The handle is invalid."); an empty file ends such a read at once.
$stdin = Join-Path $outDir 'gate-stdin.txt'
Set-Content -LiteralPath $stdin -Value '' -NoNewline
"FULL GATE start of $($suites.Count) suites at $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" |
    Out-File -LiteralPath $Log -Encoding utf8

function Test-DqixSkipLine([string]$line) {
    if ($line -match '^\s*(SKIPPED:|SKIP:|SKIP\b)') { return $true }
    if ($line -match '^\s*WARNING:.*\bskip') { return $true }
    if ($line -match '(\d+) skipped' -and [int]$Matches[1] -gt 0) { return $true }
    return $false
}
function Remove-DqixGateTestOutput([string]$Path, [string]$Base) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $true }
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    $expectedPrefix = [IO.Path]::GetFullPath($Base).TrimEnd('\', '/') + '\dqix-g-'
    if (!$full.StartsWith($expectedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        "GATE-WARNING test_output_root_refused $full" | Out-File -LiteralPath $Log -Append -Encoding utf8
        return $false
    }
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        if (!(Test-Path -LiteralPath $full)) { return $true }
        try {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop
            return $true
        } catch {
            try {
                Get-ChildItem -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue | ForEach-Object {
                    $attributes = [IO.File]::GetAttributes($_.FullName)
                    if (($attributes -band [IO.FileAttributes]::ReadOnly) -ne 0) {
                        [IO.File]::SetAttributes($_.FullName, [IO.FileAttributes]($attributes -bxor [IO.FileAttributes]::ReadOnly))
                    }
                }
                [IO.Directory]::Delete('\\?\' + $full, $true)
                return $true
            } catch { }
            if ($attempt -lt 4) { Start-Sleep -Milliseconds (100 * ($attempt + 1)) }
        }
    }
    if (Test-Path -LiteralPath $full) {
        "GATE-WARNING test_output_cleanup_failed $full" | Out-File -LiteralPath $Log -Append -Encoding utf8
        return $false
    }
    return $true
}

function ConvertTo-DqixProcessArgument([string]$Value) {
    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') { return $Value }
    $quoted = New-Object Text.StringBuilder
    [void]$quoted.Append([char]34)
    $slashes = 0
    foreach ($character in $Value.ToCharArray()) {
        if ($character -eq [char]92) { $slashes++; continue }
        if ($character -eq [char]34) {
            for ($index = 0; $index -lt (2 * $slashes + 1); $index++) { [void]$quoted.Append([char]92) }
            [void]$quoted.Append([char]34)
            $slashes = 0
            continue
        }
        for ($index = 0; $index -lt $slashes; $index++) { [void]$quoted.Append([char]92) }
        [void]$quoted.Append($character)
        $slashes = 0
    }
    for ($index = 0; $index -lt (2 * $slashes); $index++) { [void]$quoted.Append([char]92) }
    [void]$quoted.Append([char]34)
    return $quoted.ToString()
}

function Invoke-DqixCapturedProcess([string]$FilePath, [string[]]$ArgumentList, [string]$WorkingDirectory, [string]$Label) {
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $FilePath
    $startInfo.Arguments = (@($ArgumentList | ForEach-Object { ConvertTo-DqixProcessArgument ([string]$_) }) -join ' ')
    $startInfo.WorkingDirectory = $WorkingDirectory
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $startInfo
    try {
        if (!$process.Start()) { throw "Could not start '$FilePath' for $Label." }
        # Drain both redirected streams concurrently so a full pipe cannot block the child.
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $stdoutText = $stdoutTask.GetAwaiter().GetResult()
        $stderrText = $stderrTask.GetAwaiter().GetResult()
        $exitCode = $process.ExitCode
    } catch {
        "GATE-BUILD launch/capture failure label=$Label file=$FilePath error=$($_.Exception.ToString())" |
            Out-File -LiteralPath $Log -Append -Encoding utf8
        throw
    } finally {
        $process.Dispose()
    }
    foreach ($line in ($stdoutText -split '\r?\n')) {
        if ($line.Length -gt 0) { "  $Label $line" | Out-File -LiteralPath $Log -Append -Encoding utf8 }
    }
    foreach ($line in ($stderrText -split '\r?\n')) {
        if ($line.Length -gt 0) { "  $Label STDERR: $line" | Out-File -LiteralPath $Log -Append -Encoding utf8 }
    }
    if ($exitCode -ne 0) { "GATE-BUILD child-exit label=$Label exit=$exitCode" | Out-File -LiteralPath $Log -Append -Encoding utf8 }
    return [pscustomobject]@{ ExitCode = $exitCode; StandardOutput = $stdoutText; StandardError = $stderrText }
}

# Build the desktop app before the suites, for both Release output folders the suites read.
$project = Join-Path $Root 'src\DqixDesktop\DqixDesktop.csproj'
if (Test-Path -LiteralPath $project -PathType Leaf) {
    $dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
        elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
        else { $command = Get-Command 'dotnet' -ErrorAction SilentlyContinue; if ($command) { $command.Source } else { $null } }
    if (!$dotnet) { throw 'gate build: no dotnet SDK found. Install .NET SDK 10.0.405 or set DQIX_DOTNET.' }
    $sdkResult = Invoke-DqixCapturedProcess -FilePath $dotnet -ArgumentList @('--version') -WorkingDirectory $Root -Label 'sdk-version'
    $sdk = [string]$sdkResult.StandardOutput
    if ($sdkResult.ExitCode -ne 0) { throw ('gate build: dotnet --version failed (exit ' + $sdkResult.ExitCode + '); captured output is above.') }
    "GATE-BUILD start sdk=$($sdk.Trim()) dotnet=$dotnet" | Out-File -LiteralPath $Log -Append -Encoding utf8
    # Build both Release outputs: helper suites may prefer the RID-specific DLL,
    # while the rest of the suite reads the plain Release output. Keep the test
    # RID build apphost-free so it does not produce a second launcher.
    $buildArgs = @('build', $project, '-c', 'Release', '--nologo', '-v', 'minimal')
    $buildClock = [Diagnostics.Stopwatch]::StartNew()
    $buildResult = Invoke-DqixCapturedProcess -FilePath $dotnet -ArgumentList $buildArgs -WorkingDirectory $Root -Label 'build'
    $buildCode = $buildResult.ExitCode
    if ($buildCode -ne 0) { throw ("gate build failed for net10.0-windows (exit $buildCode); captured output is above.") }
    "GATE-BUILD done net10.0-windows ms=$([int][Math]::Round($buildClock.Elapsed.TotalMilliseconds))" |
        Out-File -LiteralPath $Log -Append -Encoding utf8
    foreach ($relative in @('src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll', 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe')) {
        $built = Join-Path $Root $relative
        if (!(Test-Path -LiteralPath $built -PathType Leaf)) { throw ("gate build did not produce " + $relative) }
        $hash = (Get-FileHash -LiteralPath $built -Algorithm SHA256).Hash.ToLowerInvariant()
        "GATE-BUILD file $relative sha256=$($hash.Substring(0, 12)) bytes=$((Get-Item -LiteralPath $built).Length)" |
            Out-File -LiteralPath $Log -Append -Encoding utf8
    }
    $ridBuildArgs = @('build', $project, '-c', 'Release', '-r', 'win-x64', '--nologo', '-v', 'minimal', '-p:UseAppHost=false')
    $ridBuildClock = [Diagnostics.Stopwatch]::StartNew()
    $ridBuildResult = Invoke-DqixCapturedProcess -FilePath $dotnet -ArgumentList $ridBuildArgs -WorkingDirectory $Root -Label 'rid-build'
    $ridBuildCode = $ridBuildResult.ExitCode
    if ($ridBuildCode -ne 0) { throw ("gate win-x64 test build failed (exit $ridBuildCode); captured output is above.") }
    "GATE-BUILD done win-x64 ms=$([int][Math]::Round($ridBuildClock.Elapsed.TotalMilliseconds))" |
        Out-File -LiteralPath $Log -Append -Encoding utf8
    $ridAssembly = Join-Path $Root 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll'
    if (!(Test-Path -LiteralPath $ridAssembly -PathType Leaf)) { throw 'gate win-x64 test build did not produce the RID-specific desktop DLL.' }
    $ridHash = (Get-FileHash -LiteralPath $ridAssembly -Algorithm SHA256).Hash.ToLowerInvariant()
    "GATE-BUILD file src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll sha256=$($ridHash.Substring(0, 12)) bytes=$((Get-Item -LiteralPath $ridAssembly).Length)" |
        Out-File -LiteralPath $Log -Append -Encoding utf8
} else {
    "GATE-BUILD skipped no desktop project under $Root" | Out-File -LiteralPath $Log -Append -Encoding utf8
}

# Every full-gate run gets its own short test output root, so two runs on one machine (the CI
# runner and a local gate, or two local gates) cannot clear each other's same-tag run folders.
$configuredTestOutputBase = [string]$env:DQIX_GATE_TEST_OUTPUT_BASE
$localAppDataPath = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
$gateOutputBase = if (![string]::IsNullOrWhiteSpace($configuredTestOutputBase)) {
    [IO.Path]::GetFullPath($configuredTestOutputBase)
} elseif ([string]::IsNullOrWhiteSpace($localAppDataPath)) {
    [IO.Path]::GetTempPath().TrimEnd('\', '/')
} else {
    Join-Path $localAppDataPath 'Temp'
}
New-Item -ItemType Directory -Path $gateOutputBase -Force | Out-Null
$testOutputRoot = Join-Path $gateOutputBase ('dqix-g-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
New-Item -ItemType Directory -Path $testOutputRoot -Force | Out-Null
$previousTestOutputRoot = $env:DQIX_TEST_OUTPUT_ROOT
$previousDqixDotnet = $env:DQIX_DOTNET
$previousPath = $env:PATH
if ($dotnet -and (Test-Path -LiteralPath $dotnet -PathType Leaf)) {
    # Suites that compile helper projects must use the same pinned SDK as the
    # gate build. Some suites honor DQIX_DOTNET; prepend the SDK directory too
    # for legacy helpers that invoke the `dotnet` command directly.
    $env:DQIX_DOTNET = [IO.Path]::GetFullPath($dotnet)
    $sdkDirectory = Split-Path -Parent $env:DQIX_DOTNET
    $env:PATH = $sdkDirectory + ';' + $env:PATH
}
$env:DQIX_TEST_OUTPUT_ROOT = $testOutputRoot
"GATE-TEST-ROOT $testOutputRoot" | Out-File -LiteralPath $Log -Append -Encoding utf8
$pass = 0
$fail = 0
$skip = 0
$noCode = 0
try {
foreach ($suite in $suites) {
    $stem = [IO.Path]::GetFileNameWithoutExtension($suite.File)
    $out = Join-Path $outDir ($stem + '.out.txt')
    $err = Join-Path $outDir ($stem + '.err.txt')
    $argText = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $suite.Path + '"'
    foreach ($a in $suite.Args) { $argText += ' ' + $a }

    "START $($suite.File) $(Get-Date -Format 'HH:mm:ss')" | Out-File -LiteralPath $Log -Append -Encoding utf8

    $child = $null
    try {
        # Wait for the suite process itself, not its descendants. PowerShell's
        # Start-Process -Wait follows the process tree; dotnet tests can leave a
        # reusable MSBuild node behind after the suite exits, which hides the
        # suite's completed exit code for many minutes. Drain both pipes at once
        # so a verbose suite cannot block on either pipe buffer.
        $startInfo = New-Object Diagnostics.ProcessStartInfo
        $startInfo.FileName = 'powershell.exe'
        $startInfo.Arguments = $argText
        $startInfo.WorkingDirectory = $Root
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $true
        $startInfo.RedirectStandardInput = $true
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $child = New-Object Diagnostics.Process
        $child.StartInfo = $startInfo
        if (!$child.Start()) { throw 'Could not start gate suite process.' }
        $stdoutTask = $child.StandardOutput.ReadToEndAsync()
        $stderrTask = $child.StandardError.ReadToEndAsync()
        $child.StandardInput.Close()
        $child.WaitForExit()
        $stdoutText = $stdoutTask.GetAwaiter().GetResult()
        $stderrText = $stderrTask.GetAwaiter().GetResult()
        Set-Content -LiteralPath $out -Value $stdoutText -NoNewline -Encoding utf8
        Set-Content -LiteralPath $err -Value $stderrText -NoNewline -Encoding utf8
    } catch {
        $child = $null
    }

    $code = $null
    if ($null -ne $child) {
        try { $child.Refresh() } catch { }
        try {
            if ($child.HasExited) { $code = [int]$child.ExitCode }
        } catch {
            $code = $null
        }
    }

    $passLines = New-Object System.Collections.ArrayList
    $skipLines = New-Object System.Collections.ArrayList
    foreach ($file in @($out, $err)) {
        if (Test-Path -LiteralPath $file) {
            foreach ($line in [string[]](Get-Content -LiteralPath $file)) {
                $trimmed = $line.Trim()
                if ($trimmed -match '^PASS') { [void]$passLines.Add($trimmed) }
                if (Test-DqixSkipLine $line) { [void]$skipLines.Add($trimmed) }
            }
        }
    }

    if ($null -eq $code) {
        $noCode++
        $fail++
        "END $($suite.File) exit no-code $(Get-Date -Format 'HH:mm:ss')" |
            Out-File -LiteralPath $Log -Append -Encoding utf8
        continue
    }
    if ($code -eq 0) {
        if ($skipLines.Count -gt 0) {
            $skip++
            $label = 'skip'
        } else {
            $pass++
            $label = 'pass'
        }
    } else {
        $fail++
        $label = 'fail'
    }
    "END $($suite.File) exit $code $label $(Get-Date -Format 'HH:mm:ss')" |
        Out-File -LiteralPath $Log -Append -Encoding utf8
    if ($label -eq 'skip') {
        foreach ($line in $passLines) { "  PARTIAL PASS $line" | Out-File -LiteralPath $Log -Append -Encoding utf8 }
        foreach ($line in $skipLines) { "  SKIP $line" | Out-File -LiteralPath $Log -Append -Encoding utf8 }
    }
}

"SLICE SUMMARY suites=$($suites.Count) pass=$pass fail=$fail skip=$skip no-code=$noCode" |
    Out-File -LiteralPath $Log -Append -Encoding utf8
} finally {
    if ($null -eq $previousTestOutputRoot) { Remove-Item Env:DQIX_TEST_OUTPUT_ROOT -ErrorAction SilentlyContinue } else { $env:DQIX_TEST_OUTPUT_ROOT = $previousTestOutputRoot }
    if ($null -eq $previousDqixDotnet) { Remove-Item Env:DQIX_DOTNET -ErrorAction SilentlyContinue } else { $env:DQIX_DOTNET = $previousDqixDotnet }
    $env:PATH = $previousPath
    [void](Remove-DqixGateTestOutput $testOutputRoot $gateOutputBase)
}
} finally {
    Exit-DqixExclusive -Lease $gateLock
}
if ($fail -gt 0) { exit 1 }
exit 0
