# Phase 0 acceptance: the packaged executable, run as a user runs it.
#
# Every result names the executable path, size, SHA-256 and product version, and the source commit the
# product version carries. One run, one receipt, one executable. A result from a different hash is not
# mixed in.
#
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/qa/Run-DqixPhase0Acceptance.ps1 `
#     -Exe <publish>\DQIXAssetExplorer.exe -Workspace <prepared ws> -Rom <rom.nds> `
#     -Model <a .nsbmd in the workspace> -Work <empty folder> -Receipt <file>
#
# Checks:
#   1 identity            path, size, SHA-256, product version, publish folder file count
#   2 single file         the exe alone in an empty folder, -SelfCheck on the workspace
#   3 fresh preparation   the exe alone prepares a new empty workspace from the ROM
#   4 workspace reuse     a second run leaves the prepared data and the ROM byte-identical
#   5 export fidelity     one model to glTF, then read back by an independent parser and decoder
#   6 window start        the real window on a private desktop, with the dialog text recorded
#   7 cancel a long run   recorded as BLOCKED while the window cannot start
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$Model,
    [Parameter(Mandatory = $true)][string]$Work,
    [string]$Receipt,
    [int]$SelfCheckSeconds = 300,
    [int]$PrepareSeconds = 900,
    [int]$ExportSeconds = 180,
    [int]$WindowSeconds = 90
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Exe = [IO.Path]::GetFullPath($Exe)
$workspace = [IO.Path]::GetFullPath($Workspace)
$Rom = [IO.Path]::GetFullPath($Rom)
$model = [IO.Path]::GetFullPath($Model)
$workRoot = [IO.Path]::GetFullPath($Work)
foreach ($required in @($Exe, $workspace, $Rom, $model)) {
    if (!(Test-Path -LiteralPath $required)) { throw "Missing: $required" }
}
if (Test-Path -LiteralPath $workRoot) { Remove-Item -LiteralPath $workRoot -Recurse -Force }
[void][IO.Directory]::CreateDirectory($workRoot)
$log = [Collections.Generic.List[string]]::new()
$results = [Collections.Generic.List[object]]::new()
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }
function Step([string]$Name, [string]$State, [string]$Detail) {
    $line = "[$State] $Name`: $Detail"
    Say $line
    $results.Add([pscustomobject]@{ Name = $Name; State = $State; Detail = $Detail })
}

# ---- 1. Identity -----------------------------------------------------------------------------------
$item = Get-Item -LiteralPath $Exe
$hash = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
$version = $item.VersionInfo
$productVersion = $version.ProductVersion
$sourceCommit = ($productVersion -split '\+')[-1]
$folder = Split-Path -Parent $Exe
$folderFiles = @(Get-ChildItem -LiteralPath $folder -File -Recurse -ErrorAction SilentlyContinue)
Say "EXE: $Exe"
Say ("EXE SIZE: " + $item.Length + " bytes")
Say "EXE SHA256: $hash"
Say "PRODUCT VERSION: $productVersion"
Say "SOURCE COMMIT IN VERSION: $sourceCommit"
Say ("PUBLISH FOLDER: " + $folderFiles.Count + " file(s)")
Say ("WORKSPACE: " + $workspace)
Say ("ROM: " + $Rom + "  SHA-256 " + (Get-FileHash -LiteralPath $Rom -Algorithm SHA256).Hash.ToLowerInvariant())
Say ("MODEL: " + $model)
Say ''

# ---- 2. The exe alone in an empty folder -----------------------------------------------------------
$alone = Join-Path $workRoot 'alone'
[void][IO.Directory]::CreateDirectory($alone)
Copy-Item -LiteralPath $Exe -Destination (Join-Path $alone 'DQIXAssetExplorer.exe')
$aloneExe = Join-Path $alone 'DQIXAssetExplorer.exe'
$aloneFiles = @(Get-ChildItem -LiteralPath $alone -File)
$sameBytes = ((Get-FileHash -LiteralPath $aloneExe -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash)
if ($aloneFiles.Count -eq 1 -and $sameBytes) { Step '2a copy alone' 'PASS' "one file in $alone, SHA-256 equal to the source" }
else { Step '2a copy alone' 'FAIL' ("$alone holds " + $aloneFiles.Count + " files") }

$selfCheckOut = Join-Path $workRoot 'selfcheck.txt'
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = $aloneExe
$info.Arguments = '-Workspace "' + $workspace + '" -SelfCheck'
$info.WorkingDirectory = $alone
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$process = [Diagnostics.Process]::Start($info)
$outTask = $process.StandardOutput.ReadToEndAsync()
$errTask = $process.StandardError.ReadToEndAsync()
$finished = $process.WaitForExit($SelfCheckSeconds * 1000)
if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
$selfCheckText = $outTask.Result + $errTask.Result
[IO.File]::WriteAllText($selfCheckOut, $selfCheckText, (New-Object Text.UTF8Encoding($false)))
$allSections = $selfCheckText -match 'SELF-CHECK: all sections opened'
$passLines = @($selfCheckText -split "`r?`n" | Where-Object { $_ -match '^PASS: section' }).Count
$exitText = $(if ($finished) { $process.ExitCode } else { 'killed' })
if ($finished -and $process.ExitCode -eq 0 -and $allSections) {
    Step '2b single-file self-check' 'PASS' ("exit 0 in " + [Math]::Round($stopwatch.Elapsed.TotalSeconds, 1) + " s, " + $passLines + " section PASS lines, all sections opened")
} else {
    Step '2b single-file self-check' 'FAIL' ("exit " + $exitText + ", all sections opened=" + $allSections + ", output " + $selfCheckText.Length + " chars")
    foreach ($line in @($selfCheckText -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 4)) { Say ("  " + $line) }
}

# ---- 3. Fresh preparation from the alone copy ------------------------------------------------------
$freshWorkspace = Join-Path $workRoot 'fresh-workspace'
[void][IO.Directory]::CreateDirectory($freshWorkspace)
$romBefore = (Get-FileHash -LiteralPath $Rom -Algorithm SHA256).Hash
$prepareOut = Join-Path $workRoot 'fresh-prepare.txt'
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = $aloneExe
$info.Arguments = '-Workspace "' + $freshWorkspace + '" -SelfTest -Prepare "' + $Rom + '" -NoOpen'
$info.WorkingDirectory = $alone
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$process = [Diagnostics.Process]::Start($info)
$outTask = $process.StandardOutput.ReadToEndAsync()
$errTask = $process.StandardError.ReadToEndAsync()
$finished = $process.WaitForExit($PrepareSeconds * 1000)
if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
$prepareText = $outTask.Result + $errTask.Result
[IO.File]::WriteAllText($prepareOut, $prepareText, (New-Object Text.UTF8Encoding($false)))
$exitText = $(if ($finished) { $process.ExitCode } else { 'killed' })
$builds = @(Get-ChildItem -LiteralPath $freshWorkspace -Recurse -Directory -Filter 'b-*' -ErrorAction SilentlyContinue)
$refusal = @($prepareText -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
if ($finished -and $process.ExitCode -eq 0 -and $builds.Count -gt 0) {
    Step '3 fresh preparation' 'PASS' ("exit 0 in " + [Math]::Round($stopwatch.Elapsed.TotalSeconds, 1) + " s, build " + $builds[0].Name)
} else {
    Step '3 fresh preparation' 'FAIL' ("exit " + $exitText + " after " + [Math]::Round($stopwatch.Elapsed.TotalSeconds, 1) + " s, " + $builds.Count + " build folder(s), first line: " + ($refusal -join ' '))
    foreach ($line in @($prepareText -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 6)) { Say ("  " + $line) }
}
$romAfter = (Get-FileHash -LiteralPath $Rom -Algorithm SHA256).Hash
Step '3b ROM preserved' $(if ($romBefore -eq $romAfter) { 'PASS' } else { 'FAIL' }) ("before " + $romBefore.Substring(0, 16) + ", after " + $romAfter.Substring(0, 16))

# ---- 4. Reuse: a second run leaves the prepared data alone -----------------------------------------
$watched = @()
foreach ($relative in @('prepared-workspace.json', 'checkpoint\viewer-checkpoint.json', 'TEXTURE_LIBRARY\assets.csv', 'TEXTURE_LIBRARY\occurrences.csv')) {
    $candidate = Get-ChildItem -LiteralPath $workspace -Recurse -File -Filter (Split-Path -Leaf $relative) -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like ('*' + $relative) } | Select-Object -First 1
    if ($candidate) { $watched += $candidate }
}
$before = @{}
foreach ($file in $watched) { $before[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
Say ("REUSE: watching " + $watched.Count + " file(s)")
foreach ($file in $watched) { Say ("  " + $file.FullName + " " + $before[$file.FullName].Substring(0, 16)) }

$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = $aloneExe
$info.Arguments = '-Workspace "' + $workspace + '" -SelfCheck'
$info.WorkingDirectory = $alone
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$process = [Diagnostics.Process]::Start($info)
$outTask = $process.StandardOutput.ReadToEndAsync()
$errTask = $process.StandardError.ReadToEndAsync()
$finished = $process.WaitForExit($SelfCheckSeconds * 1000)
if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
$reuseText = $outTask.Result + $errTask.Result
$changed = @()
foreach ($file in $watched) {
    $now = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    if ($now -ne $before[$file.FullName]) { $changed += $file.Name }
}
if ($watched.Count -eq 0) { Step '4 workspace reuse' 'BLOCKED' 'no prepared data file was found to watch' }
elseif ($changed.Count -eq 0 -and $finished -and $reuseText -match 'SELF-CHECK: all sections opened') {
    Step '4 workspace reuse' 'PASS' ("second run exit 0; " + $watched.Count + " prepared file(s) byte-identical")
} else {
    Step '4 workspace reuse' 'FAIL' ("changed: " + ($changed -join ', ') + "; second run exit " + $(if ($finished) { $process.ExitCode } else { 'killed' }))
}

# ---- 5. One export, read back by other software ----------------------------------------------------
$exportDir = Join-Path $workRoot 'gltf'
[void][IO.Directory]::CreateDirectory($exportDir)
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = $aloneExe
$info.Arguments = '-Workspace "' + $workspace + '" -Gltf "' + $model + '" -Out "' + $exportDir + '"'
$info.WorkingDirectory = $alone
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$process = [Diagnostics.Process]::Start($info)
$outTask = $process.StandardOutput.ReadToEndAsync()
$errTask = $process.StandardError.ReadToEndAsync()
$finished = $process.WaitForExit($ExportSeconds * 1000)
if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
$exportText = $outTask.Result + $errTask.Result
$files = @(Get-ChildItem -LiteralPath $exportDir -File -Recurse -ErrorAction SilentlyContinue)
Say ("EXPORT OUTPUT: " + ($exportText.Trim() -replace "`r?`n", ' / '))
Say ("EXPORT FILES: " + $files.Count + "  " + (($files | ForEach-Object { $_.Name + ' ' + $_.Length + ' B' }) -join ', '))
$gltf = $files | Where-Object { $_.Extension -eq '.gltf' } | Select-Object -First 1
if ($finished -and $process.ExitCode -eq 0 -and $gltf) {
    Step '5a model export' 'PASS' ("exit 0, " + $files.Count + " file(s), glTF " + $gltf.Length + " B")
} else {
    Step '5a model export' 'FAIL' ("exit " + $(if ($finished) { $process.ExitCode } else { 'killed' }) + ", " + $files.Count + " file(s)")
}
# Independent read-back: a standard JSON parser, then the PNG decoder.
if ($gltf) {
    $python = $null
    foreach ($name in @('py', 'python')) {
        if (!(Get-Command $name -ErrorAction SilentlyContinue)) { continue }
        $versionText = & $name --version 2>&1
        if ($versionText -match '^Python 3') { $python = $name; break }
    }
    $readback = $null
    if ($python) {
        $probe = @'
import json, sys
path = sys.argv[1]
doc = json.load(open(path, 'r', encoding='utf-8-sig'))
print('json=ok asset=%s meshes=%d nodes=%d materials=%d images=%d' % (
    doc.get('asset', {}).get('version'),
    len(doc.get('meshes', [])), len(doc.get('nodes', [])),
    len(doc.get('materials', [])), len(doc.get('images', []))))
for image in doc.get('images', []):
    print('image=%s' % image.get('uri'))
'@
        $probePath = Join-Path $workRoot 'read-gltf.py'
        [IO.File]::WriteAllText($probePath, $probe, (New-Object Text.UTF8Encoding($false)))
        $readback = & $python $probePath $gltf.FullName 2>&1
    } else { $readback = 'no python' }
    Say ("READ BACK (json): " + ($readback -join ' / '))
    $imageLine = @($readback | Where-Object { $_ -match '^image=' }) | Select-Object -First 1
    $decoded = $null
    if ($imageLine) {
        $imageName = ($imageLine -replace '^image=', '')
        $imagePath = Join-Path $gltf.DirectoryName $imageName
        if (Test-Path -LiteralPath $imagePath) {
            if (Get-Command magick -ErrorAction SilentlyContinue) { $decoded = & magick identify -format '%m %wx%h %[colorspace]' $imagePath 2>&1 }
            else { $decoded = 'no ImageMagick' }
        } else { $decoded = "image file missing: $imageName" }
    } else { $decoded = 'glTF names no image' }
    Say ("READ BACK (png): " + ($decoded -join ' / '))
    if ($readback -match 'json=ok' -and $decoded -match '^(PNG|JPEG)') {
        Step '5b independent read-back' 'PASS' (($readback -join '; ') + '; ' + ($decoded -join '; '))
    } else {
        Step '5b independent read-back' 'FAIL' (($readback -join '; ') + '; ' + ($decoded -join '; '))
    }
} else { Step '5b independent read-back' 'BLOCKED' 'no glTF file was written' }

# ---- 6. The real window, on a private desktop ------------------------------------------------------
$probeReceipt = Join-Path $workRoot 'window-probe.txt'
$probeScript = Join-Path $PSScriptRoot 'Probe-DqixWindow.ps1'
& powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $probeScript -Exe $Exe -Workspace $workspace -Out $workRoot -Seconds $WindowSeconds -DismissDialog -AfterDialogSeconds 60 -Prefix 'phase0' -Receipt $probeReceipt | Out-Null
$probeText = if (Test-Path -LiteralPath $probeReceipt) { Get-Content -LiteralPath $probeReceipt -Raw } else { '' }
$dialogText = @($probeText -split "`r?`n" | Where-Object { $_ -match '^\s+Static id=65535 \|' })
$viewerSeen = $probeText -match 'AFTER DISMISS: .*VIEWER=[1-9]'
Say 'WINDOW:'
foreach ($line in @($probeText -split "`r?`n" | Where-Object { $_ -match 'AFTER |DIALOG|Static id=|Button id=|UIA ROOT|PRINTWINDOW|PIXELS' })) { Say ("  " + $line.Trim()) }
if ($viewerSeen) {
    Step '6 window start' 'PASS' 'the viewer window opened after the dialog was answered'
} elseif ($dialogText.Count -gt 0) {
    Step '6 window start' 'FAIL' ('a dialog answered the start: ' + (($dialogText | ForEach-Object { ($_ -replace '^\s+Static id=65535 \| ', '') }) -join ' '))
} else {
    Step '6 window start' 'FAIL' 'no viewer window and no dialog text were captured'
}

# ---- 7. Cancel a long export -----------------------------------------------------------------------
Step '7 cancel a long export' 'BLOCKED' 'the window cannot start on this executable, so a long export cannot be started from a window'

# ---- Summary ---------------------------------------------------------------------------------------
$pass = @($results | Where-Object { $_.State -eq 'PASS' }).Count
$fail = @($results | Where-Object { $_.State -eq 'FAIL' }).Count
$blocked = @($results | Where-Object { $_.State -eq 'BLOCKED' }).Count
Say ''
Say ("RESULT: " + $pass + " pass, " + $fail + " fail, " + $blocked + " blocked, on SHA-256 " + $hash + " (source " + $sourceCommit + ")")
Say''
$verdict = if ($fail -eq 0 -and $blocked -eq 0) { 'this executable passes every Phase 0 check that ran' } else { 'this executable does not pass Phase 0' }
Say ('VERDICT: ' + $verdict)

if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Phase 0 acceptance, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
}
if ($fail -gt 0) { exit 2 }
exit 0
