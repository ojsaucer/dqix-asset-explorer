<#
.SYNOPSIS
Runs the headless half of the V1.0 standalone Windows acceptance plan (A4-01..A4-38).

.DESCRIPTION
Runs a fresh portable exe in a new root: copies the exe alone into an app folder, checks
-Version and refusals, prepares a fresh workspace from the ROM, then runs ValidateOnly,
SelfCheck, PerformanceProbe, ConverterProbe, MovieBatch and MoviePlay. In resume mode
(-ResumePrepared) it reuses an existing prepared root without copying the exe or running
-Prepare again, and checks the existing prepared build. It records hashes
and snapshots before and after. It does not open a visible window, does not edit the gate
or tests/registry.json, does not call accept:release, and never writes to the ROM or an
accepted workspace. The remaining visual checks are in
docs/workbench/v1-0-acceptance-checklist-2026-12-16-agent4.md.

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixAcceptance.ps1 -ExePath C:\fresh\DQIXAssetExplorer.exe -RomPath C:\rom\dqix.nds -Root C:\fresh\acceptance-01 -ExpectedVersion 0.8.0+<commit>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ExePath,
    [string]$RomPath = '',
    [Parameter(Mandatory=$true)][string]$Root,
    [string]$ExpectedVersion = '',
    [string]$AcceptedCheckpoint = '',
    [int]$PrepareTimeoutMinutes = 120,
    [int]$ProbeTimeoutMinutes = 15,
    [int]$PlayTimeoutMinutes = 5,
    [switch]$DryRun,
    [switch]$ResumePrepared
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this script with Windows PowerShell -STA.' }
$ExePath = [IO.Path]::GetFullPath($ExePath)
$Root = [IO.Path]::GetFullPath($Root)
if (!(Test-Path -LiteralPath $ExePath -PathType Leaf)) { throw "Executable not found: $ExePath" }
if ([string]::IsNullOrWhiteSpace($RomPath)) {
    if (!$DryRun) { throw 'ROM path is required unless -DryRun is used.' }
} else {
    $RomPath = [IO.Path]::GetFullPath($RomPath)
    if (!(Test-Path -LiteralPath $RomPath -PathType Leaf)) { throw "ROM not found: $RomPath" }
}
if ((Test-Path -LiteralPath $Root) -and !$ResumePrepared) { throw "The root already exists: $Root. Pass a new, empty path, or -ResumePrepared to reuse an existing prepared root; never reuse an accepted workspace." }
if ($ResumePrepared -and !(Test-Path -LiteralPath $Root -PathType Container)) { throw "Resume needs an existing root: $Root" }

$appDir = Join-Path $Root 'app'
$ws = Join-Path $Root 'ws'
$outDir = Join-Path $Root 'out'
$evidence = Join-Path $Root 'evidence'
$scratch = Join-Path $Root 'scratch'
$dirs = @($Root, $outDir, $evidence, $scratch)
if (!$DryRun) { $dirs = @($Root, $appDir, $ws, $outDir, $evidence, $scratch) }
foreach ($dir in $dirs) {
    [void][IO.Directory]::CreateDirectory($dir)
}
if ($DryRun) {
    $exe = $ExePath
} else {
    $exe = Join-Path $appDir 'DQIXAssetExplorer.exe'
    if (!$ResumePrepared) {
        [IO.File]::Copy($ExePath, $exe, $false)
    } elseif (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw "Resume needs the copied exe in the existing root: $exe"
    }
}
$script:checks = New-Object 'System.Collections.Generic.List[object]'
$script:failed = 0

function Add-Check([string]$Id, [string]$Name, [bool]$Passed, [string]$Detail) {
    $status = if ($Passed) { 'PASS' } else { 'FAIL' }
    if (!$Passed) { $script:failed++ }
    $script:checks.Add([pscustomobject]@{ Id = $Id; Name = $Name; Result = $status; Detail = $Detail })
    Write-Host ("{0} {1} {2} - {3}" -f $status, $Id, $Name, $Detail)
}
function Quote-Arg([string]$Value) {
    return '"' + ($Value -replace '"', '\"') + '"'
}
function Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function StaffLines([string]$Text, [string]$Pattern) {
    return @($Text -split "`r?`n" | Where-Object { $_ -match $Pattern })
}
function Invoke-Dqix([string]$ArgumentLine, [string]$LogName, [int]$TimeoutMinutes) {
    $out = Join-Path $evidence ($LogName + '.out.txt')
    $err = Join-Path $evidence ($LogName + '.err.txt')
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $exe -ArgumentList $ArgumentLine -PassThru -NoNewWindow `
        -RedirectStandardOutput $out -RedirectStandardError $err
    $null = $process.Handle
    if (!$process.WaitForExit($TimeoutMinutes * 60000)) {
        try { $process.Kill() } catch { }
        throw ("{0} timed out after {1} minute(s); see {2}" -f $LogName, $TimeoutMinutes, $out)
    }
    $clock.Stop()
    $outText = if (Test-Path -LiteralPath $out) { Get-Content -LiteralPath $out -Raw -ErrorAction SilentlyContinue } else { '' }
    $errText = if (Test-Path -LiteralPath $err) { Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue } else { '' }
    if ($null -eq $outText) { $outText = '' }
    if ($null -eq $errText) { $errText = '' }
    Write-Host ("  ran {0}: exit {1} in {2:N1} s" -f $LogName, $process.ExitCode, $clock.Elapsed.TotalSeconds)
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Out = $outText; Err = $errText; Seconds = $clock.Elapsed.TotalSeconds; Log = $LogName }
}
function Get-DqixNames([string]$Dir) {
    if (!(Test-Path -LiteralPath $Dir)) { return @() }
    return @(Get-ChildItem -LiteralPath $Dir -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '(?i)dqix' } |
        ForEach-Object { $_.FullName } | Sort-Object)
}
function Get-ProcessNames {
    return @(Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue)
}

$exeHashBefore = Sha256 $exe
if ($ResumePrepared -and !$DryRun -and ($exeHashBefore -ne (Sha256 $ExePath))) {
    throw "The exe in the existing root does not match -ExePath; use a new root or the matching exe: $exe"
}
$romItem = if ($RomPath) { Get-Item -LiteralPath $RomPath } else { $null }
$romHashBefore = if ($RomPath) { Sha256 $RomPath } else { '' }
$acceptedHashBefore = if ($AcceptedCheckpoint -and (Test-Path -LiteralPath $AcceptedCheckpoint -PathType Leaf)) { Sha256 $AcceptedCheckpoint } else { '' }
$watchDirs = @(
    [Environment]::GetFolderPath('DesktopDirectory'),
    [Environment]::GetFolderPath('MyDocuments'),
    $env:LOCALAPPDATA,
    $env:TEMP
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique
$watchBefore = @{}
foreach ($dir in $watchDirs) { $watchBefore[$dir] = Get-DqixNames $dir }
$existingProcs = @(Get-ProcessNames)
$runStart = Get-Date
Write-Host ("acceptance root: {0}" -f $Root)
Write-Host ("mode: {0}" -f $(if ($DryRun) { 'dry-run (no copy, no preparation)' } else { 'full headless acceptance' }))
Write-Host ("exe: {0} ({1} bytes, sha256 {2})" -f $ExePath, (Get-Item $ExePath).Length, $exeHashBefore)
if ($romItem) { Write-Host ("ROM: {0} ({1} bytes, sha256 {2}, read-only={3})" -f $RomPath, $romItem.Length, $romHashBefore, $romItem.IsReadOnly) }
else { Write-Host 'ROM: (none; dry-run)' }
Write-Host ("existing DQIX process count: {0}" -f $existingProcs.Count)

# A4-01 and A4-29: version, hash, and a clean single-exe folder.
$ver = Invoke-Dqix '-Version' 'version' 2
$versionOk = ($ver.ExitCode -eq 0) -and ($ver.Out -match 'DQIX Asset Explorer 1\.0\.0\+') -and
    ($ver.Out -match ('sha256:\s*' + [regex]::Escape($exeHashBefore))) -and ($ver.Out -match [regex]::Escape($exe))
if ($ExpectedVersion) { $versionOk = $versionOk -and $ver.Out.Contains($ExpectedVersion) }
if ($DryRun) {
    Write-Host ("DRY-RUN A4-01 -Version format/path/SHA-256 match={0}; output: {1}; single-exe clean-folder copy needs the fresh exe." -f $versionOk, ($ver.Out.Trim() -replace "`r?`n", ' | '))
    if (!$versionOk) { throw 'Dry-run -Version output did not match the exe path and SHA-256.' }
    Write-Host 'DRY-RUN A4-29 single-exe copy needs the fresh portable exe.'
} else {
    Add-Check 'A4-01' 'single exe -Version, version, path and SHA-256 match' $versionOk (($ver.Out.Trim() -replace "`r?`n", ' | '))
    $appFiles = @(Get-ChildItem -LiteralPath $appDir -Force | ForEach-Object Name | Sort-Object)
    $singleOk = ($appFiles.Count -eq 1) -and ($appFiles[0] -eq 'DQIXAssetExplorer.exe') -and ($ver.ExitCode -eq 0)
    Add-Check 'A4-29' 'copied single exe runs from an otherwise empty folder with no sibling DLLs' $singleOk ('folder: ' + ($appFiles -join ', '))
}

# A4-03: missing workspace and corrupt checkpoint must be plain refusals with exit code 2.
$missingWs = Join-Path $scratch 'missing-workspace'
$missing = Invoke-Dqix ('-ValidateOnly -Workspace ' + (Quote-Arg $missingWs)) 'refuse-missing-workspace' 3
$missingOk = ($missing.ExitCode -eq 2) -and ($missing.Err -match 'workspace folder is not there') -and ($missing.Err -notmatch '(?m)^\s+at ') -and ($missing.Err -notmatch 'Exception')
$badWs = Join-Path $scratch 'corrupt-workspace'
$badCheckpointDir = Join-Path $badWs 'a5bbe96f69256d97\b-000000000000\checkpoint'
[void][IO.Directory]::CreateDirectory($badCheckpointDir)
[IO.File]::WriteAllText((Join-Path $badCheckpointDir 'viewer-checkpoint.json'), '{ this is not valid json')
$bad = Invoke-Dqix ('-ValidateOnly -Workspace ' + (Quote-Arg $badWs)) 'refuse-corrupt-checkpoint' 3
$badPlain = ($bad.Err -match 'workspace|checkpoint|prepared') -and ($bad.Err -notmatch '(?m)^\s+at ') -and ($bad.Err -notmatch 'Exception')
$badOk = ($bad.ExitCode -eq 2) -and $badPlain
Add-Check 'A4-03' 'missing workspace and corrupt checkpoint refuse with a plain sentence and exit 2' ($missingOk -and $badOk) ("missing exit={0}; corrupt exit={1}; missing={2}; corrupt={3}" -f $missing.ExitCode, $bad.ExitCode, ($missing.Err.Trim() -split "`r?`n")[0], ($bad.Err.Trim() -split "`r?`n")[0])

# A4-22: deliberate startup crash writes only the workspace Diagnostics file.
$diagWs = Join-Path $scratch 'diagnostic-workspace'
[void][IO.Directory]::CreateDirectory($diagWs)
$diag = Invoke-Dqix ('-DiagnosticProbe -Workspace ' + (Quote-Arg $diagWs)) 'diagnostic-probe' 3
$diagFile = Join-Path $diagWs 'Diagnostics\startup-error.txt'
$diagOk = ($diag.ExitCode -eq 11) -and (Test-Path -LiteralPath $diagFile -PathType Leaf) -and
    ((Get-Content -LiteralPath $diagFile -Raw) -match 'Forced startup crash')
Add-Check 'A4-22' 'startup crash writes Diagnostics\startup-error.txt inside the named workspace' $diagOk ("exit={0}; file={1}" -f $diag.ExitCode, (Test-Path -LiteralPath $diagFile))

if ($DryRun) {
    Write-Host 'DRY-RUN: stopping after non-preparation checks; A4-29/A4-30/A4-04/A4-32/A4-35/A4-36/A4-34 need the fresh portable exe and a fresh prepared workspace.'
} else {
# A4-35: fresh preparation from the ROM (skipped in resume mode; the prepared build is verified below).
$prepareExit = 0
if ($ResumePrepared) {
    if (!(Test-Path -LiteralPath $ws -PathType Container)) { throw "Resume needs an existing prepared workspace: $ws" }
    $prepareLog = Join-Path $evidence 'prepare.out.txt'
    $prepareText = if (Test-Path -LiteralPath $prepareLog -PathType Leaf) { Get-Content -LiteralPath $prepareLog -Raw -Encoding UTF8 } else { '' }
    $prepareOk = $prepareText -match '(?m)^Complete: True\s*$'
    Write-Host 'resume: using the existing prepared workspace; -Prepare was not run again'
} else {
    $prepare = Invoke-Dqix ('-Prepare ' + (Quote-Arg $RomPath) + ' -Workspace ' + (Quote-Arg $ws) + ' -NoOpen') 'prepare' $PrepareTimeoutMinutes
    $prepareExit = $prepare.ExitCode
    $prepareOk = ($prepareExit -eq 0) -and ($prepare.Out -match '(?m)^Complete: True\s*$')
}
$builds = @(Get-ChildItem -LiteralPath $ws -Recurse -Directory -Depth 2 -Filter 'b-*' -ErrorAction SilentlyContinue)
$build = if ($builds.Count -eq 1) { $builds[0].FullName } else { '' }
$checkpoint = if ($build) { Join-Path $build 'checkpoint\viewer-checkpoint.json' } else { '' }
$inventory = if ($build) { Join-Path $build 'UNIVERSAL_INVENTORY\universal-inventory.json' } else { '' }
$receipts = if ($build) { @(Get-ChildItem -LiteralPath $build -File -Filter 'stage-*.json' -ErrorAction SilentlyContinue) } else { @() }
$nonExecuted = @()
foreach ($receipt in $receipts) {
    $record = Get-Content -LiteralPath $receipt.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]$record.Mode -cne 'executed') { $nonExecuted += ($receipt.Name + '=' + [string]$record.Mode) }
}
$ck = $null
if ($checkpoint -and (Test-Path -LiteralPath $checkpoint -PathType Leaf)) {
    $ck = Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8 | ConvertFrom-Json
}
$prepDetails = @()
$prepDetails += ("exit=" + $prepareExit)
if ($ResumePrepared) { $prepDetails += 'resume=True' }
$prepDetails += ("builds=" + $builds.Count)
$prepDetails += ("receipts=" + $receipts.Count)
$prepDetails += ("nonExecuted=" + $nonExecuted.Count)
if ($ck) { $prepDetails += ("assets=" + $ck.CanonicalAssets + "/occurrences=" + $ck.Occurrences + "/status=" + $ck.Status + "/artifact=" + $ck.ArtifactValidated) }
$prepOk = $prepareOk -and ($builds.Count -eq 1) -and $build -and $checkpoint -and (Test-Path -LiteralPath $checkpoint -PathType Leaf) -and
    (-not (Test-Path -LiteralPath (Join-Path $build 'INCOMPLETE.txt'))) -and ($receipts.Count -eq 12) -and ($nonExecuted.Count -eq 0) -and
    $ck -and ([string]$ck.Status -ceq 'validated') -and ($ck.ArtifactValidated -eq $true) -and
    ([int]$ck.CanonicalAssets -eq 16026) -and ([int]$ck.Occurrences -eq 21042) -and
    $inventory -and (Test-Path -LiteralPath $inventory -PathType Leaf)
Add-Check 'A4-35' 'fresh preparation completes with 12 executed stages, validated checkpoint and inventory' $prepOk ($prepDetails -join '; ')
if (!$build -or !$checkpoint -or !(Test-Path -LiteralPath $checkpoint -PathType Leaf)) {
    Write-Host 'Preparation did not produce a usable build; remaining checks cannot run. Record them as NOT TESTED.'
    $script:checks | Export-Csv -LiteralPath (Join-Path $evidence 'headless-results.tsv') -Delimiter "`t" -NoTypeInformation -Encoding UTF8
    exit 1
}

# A4-30: embedded tools and contracts materialize inside the workspace.
$apicula = Join-Path $ws 'Runtime\tools\apicula-latest-windows\apicula.exe'
$ffmpeg = Join-Path $ws 'Runtime\tools\ffmpeg.exe'
$contractDir = Join-Path $ws 'Runtime\contract'
$codeDir = Join-Path $ws 'Runtime\code'
$toolsOk = (Test-Path -LiteralPath $apicula -PathType Leaf) -and (Test-Path -LiteralPath $ffmpeg -PathType Leaf) -and
    ((Sha256 $apicula) -eq 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8') -and
    ((Sha256 $ffmpeg) -eq '6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d') -and
    (Test-Path -LiteralPath $contractDir -PathType Container) -and (@(Get-ChildItem -LiteralPath $contractDir -File -ErrorAction SilentlyContinue).Count -ge 3) -and
    (Test-Path -LiteralPath $codeDir -PathType Container) -and (@(Get-ChildItem -LiteralPath $codeDir -File -ErrorAction SilentlyContinue).Count -ge 1)
Add-Check 'A4-30' 'Runtime tools, contract and code materialize in the workspace at pinned hashes' $toolsOk ("apicula={0}; ffmpeg={1}; contractFiles={2}; codeFiles={3}" -f (Test-Path -LiteralPath $apicula), (Test-Path -LiteralPath $ffmpeg), @(Get-ChildItem -LiteralPath $contractDir -File -ErrorAction SilentlyContinue).Count, @(Get-ChildItem -LiteralPath $codeDir -File -ErrorAction SilentlyContinue).Count)

# A4-04 (headless part): open timing and exit code on an existing prepared workspace.
$validate = Invoke-Dqix ('-ValidateOnly -Workspace ' + (Quote-Arg $ws)) 'validate-only' $ProbeTimeoutMinutes
$validateOk = ($validate.ExitCode -eq 0) -and ($validate.Out -match 'startup ok \(Ready\)') -and ($validate.Out -notmatch '(?m)^FAIL')
Add-Check 'A4-04' 'headless open of existing prepared workspace returns exit 0 (visual loading/close observed separately)' $validateOk ("exit={0}; seconds={1:N1}; line={2}" -f $validate.ExitCode, $validate.Seconds, (@($validate.Out -split "`r?`n" | Where-Object { $_ -match '^startup ok' }) -join ' '))
$self = Invoke-Dqix ('-SelfCheck -Workspace ' + (Quote-Arg $ws)) 'self-check' $ProbeTimeoutMinutes
$selfOk = ($self.ExitCode -eq 0) -and ($self.Out -match 'SELF-CHECK: all sections opened') -and ($self.Out -notmatch '(?m)^FAIL')
Add-Check 'A4-32' 'ValidateOnly reports startup ok (Ready) and SelfCheck opens all sections' ($validateOk -and $selfOk) ("validate exit={0}; self check exit={1}; sections={2}" -f $validate.ExitCode, $self.ExitCode, (@($self.Out -split "`r?`n" | Where-Object { $_ -match '^(PASS|FAIL): section opens' }).Count))

# A4-36: performance, converter, movie batch and movie playback probes.
$probeOut = Join-Path $outDir 'probe'
$perf = Invoke-Dqix ('-PerformanceProbe -Workspace ' + (Quote-Arg $ws) + ' -Inventory ' + (Quote-Arg $inventory) + ' -Out ' + (Quote-Arg $probeOut)) 'performance-probe' $ProbeTimeoutMinutes
$perfOk = ($perf.ExitCode -eq 0) -and ($perf.Out -match '(?m)^PERF\|') -and ($perf.Out -notmatch '(?m)^FAIL')
$conv = Invoke-Dqix ('-ConverterProbe -Workspace ' + (Quote-Arg $ws)) 'converter-probe' $ProbeTimeoutMinutes
$convOk = ($conv.ExitCode -eq 0) -and ($conv.Out -match 'converter:\s*\S') -and ($conv.Out -notmatch 'not found')
Add-Check 'A4-36a' 'PerformanceProbe and ConverterProbe exit 0 with metrics and resolved tools' ($perfOk -and $convOk) ("perf exit={0}; converter exit={1}" -f $perf.ExitCode, $conv.ExitCode)
$movies = Join-Path $outDir 'movies'
[void][IO.Directory]::CreateDirectory($movies)
$batch = Invoke-Dqix ('-MovieBatch -Workspace ' + (Quote-Arg $ws) + ' -Build ' + (Quote-Arg $build) + ' -Out ' + (Quote-Arg $movies) + ' -RomPath ' + (Quote-Arg $RomPath)) 'movie-batch' $ProbeTimeoutMinutes
$expectedMovies = @{
    'TD_nouhin_DS_form.mp4' = '07186ADACFA06E90C54B57D4B8B112DA1E62C11088E5E4323B1F39485DB5A24E'
    'to_be_conteinued_A.mp4' = '863C0B2DC9AAE0B1F96AB1A933503DAE8017FA0294FB4CEA529D000A191C4307'
    'to_be_conteinued_B.mp4' = 'A29B152543F83F1017BD75213F9A024F7AA14C05137DCC8FD51C938B87337ED1'
    'xenlon_DR_henshu_DS.mp4' = '98D15BDDE1210A25535B55E22513901DAB06A49A55C72BE9E106776DF068A57C'
    'xenlon_OP_A.mp4' = '7C57734762FBE5ED1CCEC454FECD918F1691E85CDFEBE66D9A750B8439E4595D'
    'xenlon_OP_B.mp4' = '0E59DA78E191FFD0689EF5FBFA2FDEA283EE197E5984D390492208178DC9C888'
}
$movieHashOk = $true
foreach ($name in $expectedMovies.Keys) {
    $path = Join-Path $movies $name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { $movieHashOk = $false; continue }
    if ((Sha256 $path).ToUpperInvariant() -ne $expectedMovies[$name]) { $movieHashOk = $false }
}
$batchOk = ($batch.ExitCode -eq 0) -and ($batch.Out -match 'movie rows 6') -and ($batch.Out -match 'mp4 files written: 6 of 6') -and
    ($batch.Out -match 'movies proved 6; refused or unverified 0; rows 6') -and ($batch.Out -match 'staging leftovers: 0') -and $movieHashOk
Add-Check 'A4-36b' 'MovieBatch writes 6 of 6 MP4 files with reference hashes and 0 staging leftovers' $batchOk ("exit={0}; files={1}; hashesMatch={2}" -f $batch.ExitCode, @(Get-ChildItem -LiteralPath $movies -Filter '*.mp4' -File -ErrorAction SilentlyContinue).Count, $movieHashOk)
$moviePath = Join-Path $build 'UNPACKED\data\data\movie\TD_nouhin_DS_form.mods'
$playOut = Join-Path $outDir 'play'
$play = Invoke-Dqix ('-MoviePlay ' + (Quote-Arg $moviePath) + ' -Workspace ' + (Quote-Arg $ws) + ' -Out ' + (Quote-Arg $playOut)) 'movie-play' $PlayTimeoutMinutes
$playSeconds = 0.0
$secondsMatch = [regex]::Match($play.Out, '(?m)^play seconds:\s*([0-9.]+)')
if ($secondsMatch.Success) { $playSeconds = [double]::Parse($secondsMatch.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture) }
$playOk = ($play.ExitCode -eq 0) -and ($play.Out -match 'declared frames: 1196') -and ($play.Out -match 'frames shown: 1196') -and
    ($play.Out -match 'declared rate: 12 fps') -and ($play.Out -match 'player rate: 12 fps') -and ($playSeconds -ge 90)
Add-Check 'A4-36c' 'MoviePlay plays 1196 frames at 12 fps in about 100 s' $playOk ("exit={0}; playSeconds={1:N1}" -f $play.ExitCode, $playSeconds)
}

# A4-02/A4-28/A4-38: no write beside the exe, no new DQIX temp/AppData leftovers, hashes unchanged.
if (!$DryRun) {
    $appFilesAfter = @(Get-ChildItem -LiteralPath $appDir -Force | ForEach-Object Name | Sort-Object)
    $noBeside = ($appFilesAfter.Count -eq 1) -and ($appFilesAfter[0] -eq 'DQIXAssetExplorer.exe')
    Add-Check 'A4-02' 'headless runs write nothing beside the exe (visible window checks are manual)' $noBeside ('app folder: ' + ($appFilesAfter -join ', '))
}
$newDqix = @()
foreach ($dir in $watchBefore.Keys) {
    $after = Get-DqixNames $dir
    $new = @($after | Where-Object { $watchBefore[$dir] -notcontains $_ -and $_ -ne $Root -and !$_.StartsWith($Root + '\') })
    foreach ($item in $new) { $newDqix += $item }
}
$snapOk = ($newDqix.Count -eq 0)
Add-Check 'A4-28' 'no new DQIX names appear in Desktop, Documents, LocalAppData or TEMP outside the fresh root' $snapOk ($newDqix -join '; ')
$exeHashAfter = Sha256 $exe
$procsAfter = @(Get-ProcessNames)
if ($DryRun) {
    $dryRunCloseOk = ($exeHashAfter -eq $exeHashBefore) -and ($procsAfter.Count -eq 0)
    Add-Check 'A4-38-dry' 'dry-run: exe hash unchanged and no DQIX process left (full closeout needs fresh exe, ROM and root)' $dryRunCloseOk ("exeSame={0}; processes={1}" -f ($exeHashAfter -eq $exeHashBefore), $procsAfter.Count)
} else {
    $romHashAfter = Sha256 $RomPath
    $acceptedHashAfter = if ($acceptedHashBefore) { Sha256 $AcceptedCheckpoint } else { '' }
    $closeOk = ($exeHashAfter -eq $exeHashBefore) -and ($romHashAfter -eq $romHashBefore) -and
        ($acceptedHashBefore -eq $acceptedHashAfter) -and ($procsAfter.Count -eq 0)
    Add-Check 'A4-38' 'exe and ROM hashes unchanged, accepted checkpoint unchanged if named, no DQIX process left' $closeOk ("exeSame={0}; romSame={1}; acceptedSame={2}; processes={3}" -f ($exeHashAfter -eq $exeHashBefore), ($romHashAfter -eq $romHashBefore), ($acceptedHashBefore -eq $acceptedHashAfter), $procsAfter.Count)
}

$resultFile = Join-Path $evidence 'headless-results.tsv'
$script:checks | Export-Csv -LiteralPath $resultFile -Delimiter "`t" -NoTypeInformation -Encoding UTF8
$total = $script:checks.Count
$passed = $total - $script:failed
Write-Host ("HEADLESS RESULT: {0} passed, {1} failed of {2}; results: {3}" -f $passed, $script:failed, $total, $resultFile)
Write-Host ("elapsed: {0:N1} minutes" -f ((Get-Date) - $runStart).TotalMinutes)
if ($script:failed -gt 0) { exit 1 }
exit 0
