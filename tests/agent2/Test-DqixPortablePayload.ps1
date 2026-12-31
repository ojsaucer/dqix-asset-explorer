[CmdletBinding()]
param(
    [string]$LauncherExe,
    [string]$EvidenceRoot,
    [switch]$SkipAppStart
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$launcherSource = Join-Path $repo 'src\DqixLauncher\Program.cs'
$movieToolsSource = Join-Path $repo 'src\DqixDesktop\Media\DqixMovieTools.cs'
$desktopProject = Join-Path $repo 'src\DqixDesktop\DqixDesktop.csproj'
$publishScript = Join-Path $repo 'scripts\Publish-DqixAvaloniaPortable.ps1'
$legacyScript = Join-Path $repo 'scripts\Build-DqixSingleFile.ps1'
$expectedApp = 'DQIXAssetExplorer.Avalonia.exe'
$expectedApiculaPath = 'apicula-latest-windows\apicula.exe'
$expectedManifestName = 'dqix-preparation-manifest.json'

function Assert([bool]$Ok, [string]$Message) {
    if (-not $Ok) { throw "FAIL: $Message" }
    $script:checks++
}

$checks = 0
$launcherText = [IO.File]::ReadAllText($launcherSource)
$appProgramText = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Program.cs'))
$publishText = [IO.File]::ReadAllText($publishScript)
$appNameMatch = [regex]::Match($launcherText, '(?m)^\s*const string AppExe = "([^"]+)";')
Assert $appNameMatch.Success 'Could not read the launcher app name.'
Assert ($appNameMatch.Groups[1].Value -ceq $expectedApp) "Launcher expects '$($appNameMatch.Groups[1].Value)', not '$expectedApp'."
Assert ($launcherText.Contains('apicula-latest-windows\\apicula.exe')) 'Launcher RuntimeTools no longer names the apicula payload path.'
Assert ($publishText.Contains('-p:DqixPreparationManifest=$preparationManifest')) 'Portable publisher does not pass the generated preparation manifest into the Avalonia publish.'
Assert ($publishText.Contains("Join-Path `$appStage '$expectedManifestName'")) 'Portable publisher does not stage the preparation manifest beside the extracted Avalonia app.'
$movieToolsText = [IO.File]::ReadAllText($movieToolsSource)
Assert ($movieToolsText.Contains('DQIXAssetExplorer.Tools.ffmpeg.exe')) 'Movie runtime no longer names the pinned FFmpeg resource.'
$desktopProjectText = [IO.File]::ReadAllText($desktopProject)
Assert ($desktopProjectText.Contains('tools\ffmpeg\ffmpeg.exe') -and $desktopProjectText.Contains('DQIXAssetExplorer.Tools.ffmpeg.exe')) 'Desktop project no longer embeds the FFmpeg resource under the expected name.'

$apiculaPinMatch = [regex]::Match($publishText, '\$expectedApiculaSha256\s*=\s*''([0-9a-f]{64})''')
$ffmpegPinMatch = [regex]::Match($publishText, '\$expectedFfmpegSha256\s*=\s*''([0-9a-f]{64})''')
Assert $apiculaPinMatch.Success 'Publish script has no pinned apicula SHA-256.'
Assert $ffmpegPinMatch.Success 'Publish script has no pinned FFmpeg SHA-256.'
$expectedApiculaSha = $apiculaPinMatch.Groups[1].Value.ToLowerInvariant()
$expectedFfmpegSha = $ffmpegPinMatch.Groups[1].Value.ToLowerInvariant()
$appResourceMatch = [regex]::Match($appProgramText, '(?m)^\s*private const string FfmpegResourceName = "([^"]+)";')
$appFfmpegPinMatch = [regex]::Match($appProgramText, '(?m)^\s*private const string FfmpegSha256 = "([0-9a-f]{64})";')
Assert $appResourceMatch.Success 'Avalonia app has no declared FFmpeg resource identity.'
Assert ($appResourceMatch.Groups[1].Value -ceq 'DQIXAssetExplorer.Tools.ffmpeg.exe') 'Avalonia app resource identity differs from the Desktop resource.'
Assert $appFfmpegPinMatch.Success 'Avalonia app has no pinned FFmpeg SHA-256.'
Assert ($appFfmpegPinMatch.Groups[1].Value.ToLowerInvariant() -ceq $expectedFfmpegSha) 'Avalonia app and publisher FFmpeg SHA-256 pins differ.'

if ([string]::IsNullOrWhiteSpace($EvidenceRoot)) {
    $base = if (Test-Path -LiteralPath 'J:\') { 'J:\dqix-build-payload-guard-2026-12-31' } else { Join-Path $env:TEMP 'dqix-build-payload-guard' }
    $EvidenceRoot = Join-Path $base ([guid]::NewGuid().ToString('N'))
}
New-Item -ItemType Directory -Path $EvidenceRoot -Force | Out-Null

if ([string]::IsNullOrWhiteSpace($LauncherExe)) {
    $outDir = Join-Path $EvidenceRoot 'package'
    $stageTemp = Join-Path $EvidenceRoot 'publish-temp'
    New-Item -ItemType Directory -Path $stageTemp -Force | Out-Null
    $oldTemp = $env:TEMP; $oldTmp = $env:TMP
    try {
        $env:TEMP = $stageTemp; $env:TMP = $stageTemp
        & (Join-Path $repo 'scripts\Publish-DqixAvaloniaPortable.ps1') -OutputDirectory $outDir
    }
    finally { $env:TEMP = $oldTemp; $env:TMP = $oldTmp }
    $commit = (& git -C $repo rev-parse --short=8 HEAD).Trim()
    $LauncherExe = Join-Path $outDir ("DQIXAssetExplorer-{0}.exe" -f $commit)
    Assert (Test-Path -LiteralPath $LauncherExe -PathType Leaf) 'Publish script returned without a final portable exe.'

    # The old desktop-only command must fail before it creates an output folder or executable.
    $legacyOut = Join-Path $EvidenceRoot 'legacy-should-not-exist'
    $legacyMessage = ''
    try { & $legacyScript -OutDir $legacyOut } catch { $legacyMessage = $_.Exception.Message }
    Assert ($legacyMessage -match 'Use scripts\\Publish-DqixAvaloniaPortable\.ps1') 'Legacy builder did not refuse with the Avalonia publish instruction.'
    Assert (-not (Test-Path -LiteralPath $legacyOut)) 'Legacy builder created output before refusing.'
    Write-Host 'PASS: legacy DqixDesktop packager refuses before creating output'
    Write-Host "PASS: gate built and validated $LauncherExe; bytes=$((Get-Item -LiteralPath $LauncherExe).Length)"
    return
}

$LauncherExe = [IO.Path]::GetFullPath($LauncherExe)
Assert (Test-Path -LiteralPath $LauncherExe -PathType Leaf) "Launcher executable is missing: $LauncherExe"
$exeBytes = (Get-Item -LiteralPath $LauncherExe).Length
$exeSha = (Get-FileHash -LiteralPath $LauncherExe -Algorithm SHA256).Hash.ToLowerInvariant()
$payloadZip = Join-Path $EvidenceRoot 'payload-from-exe.zip'

# NativeAOT stores the embedded DqixPayload.zip bytes in the PE image. Locate the ZIP end record,
# derive its resource start from the central-directory offsets, and copy only that byte range.
if (-not ('DqixPortablePayloadByteProbe' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class DqixPortablePayloadByteProbe
{
    public static long[] ExtractEmbeddedZip(string exePath, string outputPath)
    {
        byte[] image = File.ReadAllBytes(exePath);
        for (int i = image.Length - 22; i >= 0; i--)
        {
            if (image[i] != 0x50 || image[i + 1] != 0x4b || image[i + 2] != 0x05 || image[i + 3] != 0x06) continue;
            uint centralSize = BitConverter.ToUInt32(image, i + 12);
            uint centralOffset = BitConverter.ToUInt32(image, i + 16);
            int commentLength = image[i + 20] | (image[i + 21] << 8);
            long start = (long)i - centralSize - centralOffset;
            long length = (long)i + 22 + commentLength - start;
            if (start < 0 || length <= 0 || start + length > image.Length || length > int.MaxValue) continue;
            int p = (int)start;
            if (image[p] != 0x50 || image[p + 1] != 0x4b || image[p + 2] != 0x03 || image[p + 3] != 0x04) continue;
            using (FileStream output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(image, p, (int)length);
            return new long[] { start, length };
        }
        throw new InvalidDataException("No embedded DqixPayload.zip was found in the launcher PE.");
    }

    public static long FindExactBytes(string imagePath, string expectedPath)
    {
        byte[] image = File.ReadAllBytes(imagePath);
        byte[] expected = File.ReadAllBytes(expectedPath);
        if (expected.Length == 0 || expected.Length > image.Length) return -1;
        int first = expected[0];
        int at = -1;
        while ((at = Array.IndexOf(image, (byte)first, at + 1)) >= 0 && at <= image.Length - expected.Length)
        {
            bool equal = true;
            int prefix = Math.Min(32, expected.Length);
            for (int j = 1; j < prefix; j++) if (image[at + j] != expected[j]) { equal = false; break; }
            if (!equal) continue;
            int offset = 0;
            while (offset < expected.Length)
            {
                int count = Math.Min(1 << 20, expected.Length - offset);
                for (int j = 0; j < count; j++) if (image[at + offset + j] != expected[offset + j]) { equal = false; break; }
                if (!equal) break;
                offset += count;
            }
            if (equal) return at;
        }
        return -1;
    }
}
'@
}
$location = [DqixPortablePayloadByteProbe]::ExtractEmbeddedZip($LauncherExe, $payloadZip)
$payloadBytes = (Get-Item -LiteralPath $payloadZip).Length
$payloadSha = (Get-FileHash -LiteralPath $payloadZip -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "PAYLOAD_EXE|bytes=$exeBytes|sha256=$exeSha"
Write-Host "PAYLOAD_ZIP|bytes=$payloadBytes|sha256=$payloadSha|start=$($location[0])"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($payloadZip)
$appExePath = $null
$apiculaEntry = $null
try {
    $entries = @{}
    foreach ($entry in $zip.Entries) { $entries[$entry.FullName.Replace('/', '\')] = $entry }
    $appEntry = $entries[$expectedApp]
    Assert ($null -ne $appEntry -and $appEntry.Length -gt 0) "Embedded payload is missing $expectedApp. EXE bytes=$exeBytes sha256=$exeSha payload bytes=$payloadBytes sha256=$payloadSha"

    $manifestEntry = $entries[$expectedManifestName]
    Assert ($null -ne $manifestEntry -and $manifestEntry.Length -gt 0) "Embedded payload is missing $expectedManifestName. EXE bytes=$exeBytes sha256=$exeSha"
    $manifestStream = $manifestEntry.Open()
    try {
        $manifestMemory = [IO.MemoryStream]::new()
        try {
            $manifestStream.CopyTo($manifestMemory)
            $manifestBytes = $manifestMemory.ToArray()
        }
        finally { $manifestMemory.Dispose() }
    }
    finally { $manifestStream.Dispose() }
    $manifestText = [Text.Encoding]::UTF8.GetString($manifestBytes)
    $manifestHasher = [Security.Cryptography.SHA256]::Create()
    try { $manifestSha = [BitConverter]::ToString($manifestHasher.ComputeHash($manifestBytes)).Replace('-', '').ToLowerInvariant() }
    finally { $manifestHasher.Dispose() }
    try { $manifestObject = ConvertFrom-Json -InputObject $manifestText -ErrorAction Stop }
    catch { throw "Packaged preparation manifest is not valid JSON: $($_.Exception.Message)" }
    Assert ($manifestObject.SchemaVersion -eq 1 -and @($manifestObject.Stages).Count -gt 0) 'Packaged preparation manifest has schema 1 and names preparation stages.'
    Write-Host "PAYLOAD_PREPARATION_MANIFEST|bytes=$($manifestEntry.Length)|sha256=$manifestSha|stages=$(@($manifestObject.Stages).Count)"

    $apiculaEntry = $entries[$expectedApiculaPath]
    Assert ($null -ne $apiculaEntry -and $apiculaEntry.Length -gt 0) "Embedded payload is missing $expectedApiculaPath. EXE bytes=$exeBytes sha256=$exeSha"
    $apiculaStream = $apiculaEntry.Open()
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $apiculaActualSha = [BitConverter]::ToString($sha.ComputeHash($apiculaStream)).Replace('-', '').ToLowerInvariant() }
        finally { $sha.Dispose() }
    }
    finally { $apiculaStream.Dispose() }
    Assert ($apiculaActualSha -ceq $expectedApiculaSha) "Embedded apicula hash mismatch: expected $expectedApiculaSha, found $apiculaActualSha."
    Write-Host "PAYLOAD_APICULA|bytes=$($apiculaEntry.Length)|sha256=$apiculaActualSha"

    $appExePath = Join-Path $EvidenceRoot $expectedApp
    $appStream = $appEntry.Open()
    try {
        $appFile = [IO.File]::Open($appExePath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $appStream.CopyTo($appFile) } finally { $appFile.Dispose() }
    }
    finally { $appStream.Dispose() }
    $appHostSha = (Get-FileHash -LiteralPath $appExePath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "PAYLOAD_APP|name=$expectedApp|bytes=$($appEntry.Length)|sha256=$appHostSha"
}
finally { $zip.Dispose() }

$ffmpegSource = Join-Path $repo 'tools\ffmpeg\ffmpeg.exe'
if (Test-Path -LiteralPath $ffmpegSource -PathType Leaf) {
    $ffmpegSourceSha = (Get-FileHash -LiteralPath $ffmpegSource -Algorithm SHA256).Hash.ToLowerInvariant()
    Assert ($ffmpegSourceSha -ceq $expectedFfmpegSha) "Pinned FFmpeg input hash mismatch: expected $expectedFfmpegSha, found $ffmpegSourceSha."
    $ffmpegOffset = [DqixPortablePayloadByteProbe]::FindExactBytes($appExePath, $ffmpegSource)
    Assert ($ffmpegOffset -ge 0) "Pinned FFmpeg bytes were not found inside $expectedApp."
    Write-Host "PAYLOAD_FFMPEG|bytes=$((Get-Item -LiteralPath $ffmpegSource).Length)|sha256=$ffmpegSourceSha|appOffset=$ffmpegOffset"
}
else { throw "Pinned FFmpeg source is unavailable for embedded-payload verification: $ffmpegSource" }

if (-not $SkipAppStart) {
    function Invoke-ProcessWithConcurrentOutputDrain([Diagnostics.ProcessStartInfo]$StartInfo, [int]$TimeoutMilliseconds) {
        $StartInfo.UseShellExecute = $false
        $StartInfo.CreateNoWindow = $true
        $StartInfo.RedirectStandardInput = $true
        $StartInfo.RedirectStandardOutput = $true
        $StartInfo.RedirectStandardError = $true
        $process = [Diagnostics.Process]::new()
        $process.StartInfo = $StartInfo
        try {
            if (-not $process.Start()) { throw 'Could not start child process.' }
            $process.StandardInput.Close()
            # Drain both redirected pipes before waiting. Reading one pipe to EOF before the
            # other can deadlock when a child fills the pipe that is not currently being read.
            $stdoutTask = $process.StandardOutput.ReadToEndAsync()
            $stderrTask = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit($TimeoutMilliseconds)) {
                try { $process.Kill() } catch { }
                try { [void]$process.WaitForExit(5000) } catch { }
                throw "Child process timed out after $TimeoutMilliseconds ms."
            }
            [void]$process.WaitForExit()
            return @{
                ExitCode = $process.ExitCode
                StandardOutput = $stdoutTask.GetAwaiter().GetResult()
                StandardError = $stderrTask.GetAwaiter().GetResult()
            }
        }
        finally { $process.Dispose() }
    }

    # Regression: both streams exceed a Windows anonymous-pipe buffer. The old sequential
    # ReadToEnd path could wait for stdout EOF while the child was blocked filling stderr.
    $pipeProbeInfo = [Diagnostics.ProcessStartInfo]::new()
    $pipeProbeInfo.FileName = Join-Path $PSHOME 'powershell.exe'
    $pipeProbeCommand = "[Console]::Out.Write(('O' * 262144)); [Console]::Error.Write(('E' * 262144))"
    $pipeProbeInfo.Arguments = '-NoProfile -NonInteractive -Command "' + $pipeProbeCommand + '"'
    $pipeProbe = Invoke-ProcessWithConcurrentOutputDrain -StartInfo $pipeProbeInfo -TimeoutMilliseconds 30000
    Assert ($pipeProbe.ExitCode -eq 0 -and $pipeProbe.StandardOutput.Length -eq 262144 -and $pipeProbe.StandardError.Length -eq 262144) 'Concurrent stdout/stderr pipe-drain regression probe failed or timed out.'
    Write-Host 'PASS: child stdout and stderr pipes drain concurrently beyond pipe capacity'

    function Invoke-LauncherPayloadProbe([string]$Workspace) {
        New-Item -ItemType Directory -Path $Workspace -Force | Out-Null
        $psi = New-Object Diagnostics.ProcessStartInfo
        $psi.FileName = $LauncherExe
        $psi.Arguments = '--verify-portable-payload -Workspace "' + $Workspace.Replace('"', '\"') + '"'
        $psi.WorkingDirectory = $EvidenceRoot
        $captured = Invoke-ProcessWithConcurrentOutputDrain -StartInfo $psi -TimeoutMilliseconds 180000
        return @{ ExitCode = $captured.ExitCode; Output = $captured.StandardOutput + $captured.StandardError }
    }

    $expectedFolder = $payloadSha.Substring(0, 16)
    $freshWorkspace = Join-Path $EvidenceRoot 'workspace-fresh'
    $fresh = Invoke-LauncherPayloadProbe $freshWorkspace
    $freshApp = Join-Path $freshWorkspace ("Runtime\app\{0}\{1}" -f $expectedFolder, $expectedApp)
    Assert ($fresh.ExitCode -eq 0) "Fresh-workspace launcher probe failed ($($fresh.ExitCode)): $($fresh.Output)"
    Assert (Test-Path -LiteralPath $freshApp -PathType Leaf) "Fresh workspace did not materialise $freshApp. $($fresh.Output)"
    Assert ($fresh.Output -match [regex]::Escape("FFMPEG_RESOURCE|DQIXAssetExplorer.Tools.ffmpeg.exe|139274240|$expectedFfmpegSha")) "Fresh-workspace child did not confirm FFmpeg: $($fresh.Output)"
    Assert ($fresh.Output -match 'PREPARATION_MANIFEST\|b-[0-9a-f]{12}\|stages=[1-9][0-9]*') "Fresh-workspace child did not resolve the packaged preparation manifest through the preparation identity path: $($fresh.Output)"
    Assert (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $freshApp) $expectedManifestName) -PathType Leaf) 'Fresh workspace materialised the preparation manifest beside the app executable.'

    $existingWorkspace = Join-Path $EvidenceRoot 'workspace-existing-stale'
    $staleApp = Join-Path $existingWorkspace 'Runtime\app\0000000000000000'
    New-Item -ItemType Directory -Path $staleApp -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $staleApp 'old-build.marker') -Value 'old hash folder'
    $existing = Invoke-LauncherPayloadProbe $existingWorkspace
    $existingApp = Join-Path $existingWorkspace ("Runtime\app\{0}\{1}" -f $expectedFolder, $expectedApp)
    Assert ($existing.ExitCode -eq 0) "Existing-workspace launcher probe failed ($($existing.ExitCode)): $($existing.Output)"
    Assert (Test-Path -LiteralPath $existingApp -PathType Leaf) "Existing workspace did not materialise the current payload folder. $($existing.Output)"
    Assert (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $existingApp) $expectedManifestName) -PathType Leaf) 'Stale workspace update materialised the preparation manifest beside the app executable.'
    Assert (Test-Path -LiteralPath (Join-Path $staleApp 'old-build.marker')) 'Old hash folder was not preserved during update.'

    $corruptWorkspace = Join-Path $EvidenceRoot 'workspace-existing-corrupt-current'
    $corruptTarget = Join-Path $corruptWorkspace ("Runtime\app\{0}" -f $expectedFolder)
    New-Item -ItemType Directory -Path $corruptTarget -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $corruptTarget $expectedApp) -Value 'partial old file'
    Set-Content -LiteralPath (Join-Path $corruptTarget 'payload.sha256') -Value 'wrong hash'
    $repaired = Invoke-LauncherPayloadProbe $corruptWorkspace
    $repairedApp = Join-Path $corruptTarget $expectedApp
    Assert ($repaired.ExitCode -eq 0) "Corrupt-current-folder launcher probe failed ($($repaired.ExitCode)): $($repaired.Output)"
    Assert ((Get-Item -LiteralPath $repairedApp).Length -eq $appEntry.Length) 'Launcher did not replace the corrupt current-hash app folder.'
    Assert ((Get-Content -LiteralPath (Join-Path $corruptTarget 'payload.sha256') -Raw).Trim() -ceq $payloadSha) 'Replaced app folder has the wrong payload stamp.'
    Write-Host 'PAYLOAD_LAUNCHER_START|headless=passed|fresh=passed|stale-workspace=passed|corrupt-current-folder=passed|ui=not-started'
}
else { Write-Host 'PAYLOAD_APP_START|skipped-by-request|structural-payload-check-only' }

$report = [ordered]@{
    Launcher = $LauncherExe
    LauncherBytes = $exeBytes
    LauncherSha256 = $exeSha
    EmbeddedPayloadBytes = $payloadBytes
    EmbeddedPayloadSha256 = $payloadSha
    PayloadStartOffset = $location[0]
    AppExecutable = $expectedApp
    AppBytes = (Get-Item -LiteralPath $appExePath).Length
    AppSha256 = $appHostSha
    ApiculaBytes = $apiculaEntry.Length
    ApiculaSha256 = $apiculaActualSha
    FfmpegBytes = (Get-Item -LiteralPath $ffmpegSource).Length
    FfmpegSha256 = $ffmpegSourceSha
    AppStartProbe = (-not $SkipAppStart)
    PassedChecks = $checks
}
$reportPath = Join-Path $EvidenceRoot 'payload-check.json'
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $reportPath -Encoding UTF8
Write-Host "PASS: $checks portable payload checks; report $reportPath"

if ([string]::IsNullOrWhiteSpace($PSBoundParameters['LauncherExe'])) {
    Write-Host "PASS: gate-built payload $LauncherExe; bytes=$exeBytes sha256=$exeSha"
}
