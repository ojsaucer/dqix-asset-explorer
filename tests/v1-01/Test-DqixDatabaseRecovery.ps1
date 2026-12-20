# Synthetic database-integrity regression checks (Agent 3, 2026-12-19).
# No ROM, no full preparation, no real prepared workspace is modified.
# Covers interrupted stage transactions at the staged and direct stage boundaries,
# tampered and missing cache records, incomplete builds, migration + workspace move,
# and the fresh-generation fallback.
param(
    [string]$App = '',
    [string]$Dotnet = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $App) {
    foreach ($candidate in @(
        (Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll'),
        (Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll')
    )) { if (Test-Path -LiteralPath $candidate -PathType Leaf) { $App = $candidate; break } }
}
if (-not $App -or -not (Test-Path -LiteralPath $App -PathType Leaf)) {
    Write-Host 'SKIP Test-DqixDatabaseRecovery: build the desktop project first; DQIXAssetExplorer.dll was not found.'
    return
}
if (-not $Dotnet) {
    $local = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
    $Dotnet = if (Test-Path -LiteralPath $local -PathType Leaf) { $local } else { 'dotnet' }
}
$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if (-not $Ok) { throw ("FAIL: " + $Name + $(if ($Detail) { ' - ' + $Detail } else { '' })) }
    $script:checks++
    Write-Host ('PASS: ' + $Name)
}
function Write-Utf8([string]$Path, [string]$Text) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Hash([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Snapshot([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root -PathType Container)) { return '' }
    return (@(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Where-Object { $_.Name -ne '.preparation.lock' } | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length).TrimStart('\'), $_.Length, (Hash $_.FullName)
    }) -join "`n")
}
function Tree([string]$Folder) {
    if (-not (Test-Path -LiteralPath $Folder -PathType Container)) { return '' }
    return (@(Get-ChildItem -LiteralPath $Folder -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Folder.Length).TrimStart('\'), $_.Length, (Hash $_.FullName)
    }) -join "`n")
}
function Invoke-Cli([string[]]$Arguments) {
    $psi = [Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $Dotnet
    $line = @('"' + $App + '"')
    foreach ($argument in $Arguments) {
        if ($argument.StartsWith('-')) { $line += $argument } else { $line += ('"' + $argument + '"') }
    }
    $psi.Arguments = ($line -join ' ')
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object Text.UTF8Encoding($false)
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $psi
    if (-not $process.Start()) { throw 'The application process did not start.' }
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(180000)) { $process.Kill(); throw 'The application process timed out.' }
    [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($out, $err), 10000)
    return [pscustomobject]@{ Exit = $process.ExitCode; Text = (($out.Result + "`n" + $err.Result).Trim()) }
}
function Assert-NoTransactionResidue([string]$Build) {
    $residue = @(Get-ChildItem -LiteralPath $Build -Recurse -Force -File -ErrorAction SilentlyContinue | Where-Object {
        $_.Name -match '\.tmp-|preparation-transaction\.json$|\.partial$'
    })
    Assert ([IO.Path]::GetFileName($Build) + ' has no transaction residue') ($residue.Count -eq 0) (($residue | ForEach-Object FullName) -join ', ')
    $leftovers = @(Get-ChildItem -LiteralPath $Build -Force -Directory -ErrorAction SilentlyContinue | Where-Object {
        $_.Name -match '\.staging-|\.previous-'
    })
    Assert ([IO.Path]::GetFileName($Build) + ' has no staging or previous folders') ($leftovers.Count -eq 0) (($leftovers | ForEach-Object Name) -join ', ')
}
$rom = 'a' * 64
$run = Join-Path $env:TEMP ('dqix-db-recovery-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)
$sep = [IO.Path]::DirectorySeparatorChar
function New-StageBuild([string]$Name) {
    $build = Join-Path $run $Name
    $export = Join-Path $build 'TEXTURE_EXPORT'
    [void][IO.Directory]::CreateDirectory($export)
    Write-Utf8 (Join-Path $export 'synthetic.bin') 'synthetic input, not game data'
    Write-Utf8 (Join-Path $export 'files.csv') ("Id,OriginalId,Parent,Source,Path,Status,Signature`r`n1,1,0,synthetic,TEXTURE_EXPORT\synthetic.bin,unresolved,`r`n")
    return $build
}
function New-Journal([string]$Build, [string]$Id, [string]$Stage, [string]$Directory, [bool]$Staged, [bool]$HadPrevious, $ReceiptBefore, $StagingName) {
    $record = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-preparation-transaction'
        TransactionId = $Id
        Stage = $Stage
        Directory = $Directory
        Mode = $(if ($Staged) { 'staged' } else { 'direct' })
        HadPrevious = $HadPrevious
        ReceiptBefore = $ReceiptBefore
        Staging = $StagingName
        StartedUtc = (Get-Date).ToUniversalTime().ToString('o')
    }
    Write-Utf8 (Join-Path $Build 'preparation-transaction.json') ($record | ConvertTo-Json -Depth 5)
}
function Stage([string]$Build, [string]$Name, [string]$Rom = $rom) {
    return Invoke-Cli @('-Stage', $Name, '-Build', $Build, '-SourceRoot', $repo, '-RomSHA256', $Rom)
}

try {
    # ---- 1. Interrupted preparation transactions: staged (2d) and direct (recovery) ----
    Write-Host '--- section: interrupted stage transactions'
    $buildA = New-StageBuild 'tx-2d'
    $first = Stage $buildA '2d'
    Assert 'the baseline 2d stage exits 0' ($first.Exit -eq 0) $first.Text
    $outA = Join-Path $buildA 'TEXTURE_2D'
    $receiptA = Join-Path $buildA 'stage-2d.json'
    $cleanOut = Tree $outA
    Assert 'the baseline 2d stage writes output and receipt' ((Test-Path -LiteralPath (Join-Path $outA 'summary.json')) -and (Test-Path -LiteralPath $receiptA))
    $receiptHashA = Hash $receiptA

    # 1a. kept-committed: the record matches the folder, so the finished output is kept.
    $id = '11111111111111111111111111111111'
    New-Journal $buildA $id '2d' 'TEXTURE_2D' $true $true $receiptHashA ('.2d.staging-' + $id)
    Write-Utf8 (Join-Path $buildA ('.2d.staging-' + $id + '\junk.txt')) 'partial staging'
    Write-Utf8 (Join-Path $buildA ('TEXTURE_2D.previous-' + $id + '\junk.txt')) 'stale previous'
    Write-Utf8 (Join-Path $buildA '.2d.partial') 'staged'
    $r = Stage $buildA '2d'
    Assert 'kept-committed recovery exits 0' ($r.Exit -eq 0) $r.Text
    Assert 'kept-committed recovery is reported' ($r.Text -match 'Recovered the interrupted 2d attempt: kept-committed')
    Assert 'kept-committed recovery keeps the finished output byte for byte' ((Tree $outA) -ceq $cleanOut)
    Assert 'kept-committed recovery reuses the stage' ($r.Text -match 'Reused completed stage: 2d')
    $record = Get-Content -LiteralPath (Join-Path $buildA ('recovery-' + $id + '.json')) -Raw | ConvertFrom-Json
    Assert 'kept-committed recovery record names its action' ($record.Action -eq 'kept-committed' -and $record.Stage -eq '2d')
    Assert-NoTransactionResidue $buildA

    # 1b. kept-previous-in-place: no kept-aside folder and the older output is still here.
    $id = '22222222222222222222222222222222'
    Remove-Item -LiteralPath $receiptA -Force
    New-Journal $buildA $id '2d' 'TEXTURE_2D' $true $true ('d' * 64) ('.2d.staging-' + $id)
    Write-Utf8 (Join-Path $buildA ('.2d.staging-' + $id + '\junk.txt')) 'partial staging'
    $r = Stage $buildA '2d'
    Assert 'kept-previous-in-place recovery exits 0' ($r.Exit -eq 0) $r.Text
    Assert 'kept-previous-in-place recovery is reported' ($r.Text -match 'Recovered the interrupted 2d attempt: kept-previous-in-place')
    $record = Get-Content -LiteralPath (Join-Path $buildA ('recovery-' + $id + '.json')) -Raw | ConvertFrom-Json
    Assert 'kept-previous-in-place recovery record names its action' ($record.Action -eq 'kept-previous-in-place')
    Assert 'the stage is redone after a missing receipt and restores the clean output' ((Tree $outA) -ceq $cleanOut -and ((Get-Content -LiteralPath $receiptA -Raw | ConvertFrom-Json).Mode -eq 'executed'))
    Assert-NoTransactionResidue $buildA

    # 1c. dropped-unfinished: an unfinished attempt with no earlier output is dropped.
    $buildB = New-StageBuild 'tx-drop'
    $id = '33333333333333333333333333333333'
    Write-Utf8 (Join-Path $buildB 'TEXTURE_2D\junk.txt') 'unfinished output'
    Write-Utf8 (Join-Path $buildB ('.2d.staging-' + $id + '\junk.txt')) 'partial staging'
    Write-Utf8 (Join-Path $buildB '.2d.partial') 'staged'
    New-Journal $buildB $id '2d' 'TEXTURE_2D' $true $false $null ('.2d.staging-' + $id)
    $r = Stage $buildB '2d'
    Assert 'dropped-unfinished recovery exits 0' ($r.Exit -eq 0) $r.Text
    Assert 'dropped-unfinished recovery is reported' ($r.Text -match 'Recovered the interrupted 2d attempt: dropped-unfinished')
    $record = Get-Content -LiteralPath (Join-Path $buildB ('recovery-' + $id + '.json')) -Raw | ConvertFrom-Json
    Assert 'dropped-unfinished recovery record names its action' ($record.Action -eq 'dropped-unfinished')
    Assert 'dropped-unfinished removes the junk and writes a clean stage' (-not (Test-Path -LiteralPath (Join-Path $buildB 'TEXTURE_2D\junk.txt')) -and (Test-Path -LiteralPath (Join-Path $buildB 'TEXTURE_2D\summary.json')) -and ((Get-Content -LiteralPath (Join-Path $buildB 'stage-2d.json') -Raw | ConvertFrom-Json).Mode -eq 'executed'))
    Assert-NoTransactionResidue $buildB

    # 1d. restored-previous on the direct stage "recovery": previous output and matching receipt return.
    $buildC = New-StageBuild 'tx-recovery'
    $firstRecovery = Stage $buildC 'recovery'
    Assert 'the baseline direct recovery stage exits 0' ($firstRecovery.Exit -eq 0) $firstRecovery.Text
    $recoveryOut = Join-Path $buildC 'TEXTURE_WRAPPED'
    $recoveryReceipt = Join-Path $buildC 'stage-recovery.json'
    $oldRecoveryOut = Tree $recoveryOut
    $oldRecoveryReceiptHash = Hash $recoveryReceipt
    $id = '44444444444444444444444444444444'
    Move-Item -LiteralPath $recoveryOut -Destination (Join-Path $buildC ('TEXTURE_WRAPPED.previous-' + $id))
    Write-Utf8 (Join-Path $recoveryOut 'partial.txt') 'unfinished direct output'
    New-Journal $buildC $id 'recovery' 'TEXTURE_WRAPPED' $false $true $oldRecoveryReceiptHash $null
    $r = Stage $buildC 'recovery'
    Assert 'restored-previous recovery exits 0' ($r.Exit -eq 0) $r.Text
    Assert 'restored-previous recovery is reported for the direct stage' ($r.Text -match 'Recovered the interrupted recovery attempt: restored-previous')
    Assert 'restored-previous output is back byte for byte' ((Tree $recoveryOut) -ceq $oldRecoveryOut)
    Assert 'restored-previous keeps the matching receipt and reuses the stage' ((Hash $recoveryReceipt) -eq $oldRecoveryReceiptHash -and $r.Text -match 'Reused completed stage: recovery')
    $record = Get-Content -LiteralPath (Join-Path $buildC ('recovery-' + $id + '.json')) -Raw | ConvertFrom-Json
    Assert 'restored-previous recovery record names its action' ($record.Action -eq 'restored-previous')
    Assert-NoTransactionResidue $buildC

    # 1e. Ambiguous recovery refuses and keeps every byte and the journal.
    $buildD = New-StageBuild 'tx-ambiguous'
    $id = '55555555555555555555555555555555'
    New-Journal $buildD $id '2d' 'TEXTURE_2D' $true $true ('e' * 64) $null
    $before = Snapshot $buildD
    $r = Stage $buildD '2d'
    Assert 'ambiguous recovery is refused' ($r.Exit -ne 0 -and -not (Test-Path -LiteralPath (Join-Path $buildD 'TEXTURE_2D')) -and -not (Test-Path -LiteralPath (Join-Path $buildD ('TEXTURE_2D.previous-' + $id))))
    Assert 'ambiguous recovery changes no byte and keeps the journal' ((Snapshot $buildD) -ceq $before -and (Test-Path -LiteralPath (Join-Path $buildD 'preparation-transaction.json')))

    # 1f. A journal path that escapes the build is refused with no writes.
    $buildE = New-StageBuild 'tx-escape'
    $id = '66666666666666666666666666666666'
    $outside = Join-Path $run 'outside'
    [void][IO.Directory]::CreateDirectory($outside)
    New-Journal $buildE $id '2d' '..\outside' $true $true $null $null
    $before = Snapshot $buildE
    $r = Stage $buildE '2d'
    Assert 'an escaping journal path is refused' ($r.Exit -ne 0 -and -not (Test-Path -LiteralPath (Join-Path $buildE 'TEXTURE_2D')))
    Assert 'an escaping journal path changes no byte' ((Snapshot $buildE) -ceq $before)

    # 1g. A journal with an unsupported kind is refused with no writes.
    $id = '77777777777777777777777777777777'
    Write-Utf8 (Join-Path $buildE 'preparation-transaction.json') ('{"SchemaVersion":1,"Kind":"other","TransactionId":"' + $id + '","Stage":"2d","Directory":"TEXTURE_2D"}')
    $before = Snapshot $buildE
    $r = Stage $buildE '2d'
    Assert 'an unsupported journal kind is refused' ($r.Exit -ne 0 -and -not (Test-Path -LiteralPath (Join-Path $buildE 'TEXTURE_2D')))
    Assert 'an unsupported journal kind changes no byte' ((Snapshot $buildE) -ceq $before)

    # 1h. An orphan partial marker and staging folder without a journal are cleaned up.
    $buildF = New-StageBuild 'tx-orphan'
    Write-Utf8 (Join-Path $buildF ('.2d.staging-orphan\junk.txt')) 'partial staging'
    Write-Utf8 (Join-Path $buildF '.2d.partial') 'staged'
    $r = Stage $buildF '2d'
    Assert 'an orphan partial marker without a journal is cleaned and the stage runs' ($r.Exit -eq 0 -and (Test-Path -LiteralPath (Join-Path $buildF 'TEXTURE_2D\summary.json')))
    Assert 'the orphan staging folder and marker are gone' (-not (Test-Path -LiteralPath (Join-Path $buildF '.2d.staging-orphan')) -and -not (Test-Path -LiteralPath (Join-Path $buildF '.2d.partial')))

    # ---- 2. Corrupt cache output, missing receipt, and incomplete prepared builds ----
    Write-Host '--- section: corrupt cache entries and missing records'
    $buildG = New-StageBuild 'cache'
    $r = Stage $buildG '2d'
    Assert 'the cache baseline 2d stage exits 0' ($r.Exit -eq 0) $r.Text
    $cacheOut = Join-Path $buildG 'TEXTURE_2D'
    $cacheReceipt = Join-Path $buildG 'stage-2d.json'
    $cacheClean = Tree $cacheOut
    [IO.File]::AppendAllText((Join-Path $cacheOut 'files.csv'), "tampered`r`n")
    $r = Stage $buildG '2d'
    Assert 'a tampered output with a valid receipt is detected and redone' ($r.Exit -eq 0 -and $r.Text -match 'Stage record does not match its output' -and $r.Text -match 'Completed stage: 2d')
    Assert 'the redone stage restores the recorded output and receipt' ((Tree $cacheOut) -ceq $cacheClean -and ((Get-Content -LiteralPath $cacheReceipt -Raw | ConvertFrom-Json).Mode -eq 'executed'))
    Assert-NoTransactionResidue $buildG
    Remove-Item -LiteralPath $cacheReceipt -Force
    $r = Stage $buildG '2d'
    Assert 'a missing stage receipt with an existing output is redone' ($r.Exit -eq 0 -and $r.Text -match 'Completed stage: 2d')
    Assert 'the redone stage writes an executed receipt and keeps the output clean' ((Test-Path -LiteralPath $cacheReceipt -PathType Leaf) -and ((Get-Content -LiteralPath $cacheReceipt -Raw | ConvertFrom-Json).Mode -eq 'executed') -and (Tree $cacheOut) -ceq $cacheClean)
    Assert-NoTransactionResidue $buildG
    # D1 regression: a corrupt receipt is a damaged cache entry and the stage is redone cleanly.
    Write-Utf8 $cacheReceipt '{bad'
    $r = Stage $buildG '2d'
    Assert 'a corrupt stage receipt is detected and the stage is redone' ($r.Exit -eq 0 -and $r.Text -match 'Stage record cannot be read' -and $r.Text -match 'Completed stage: 2d') $r.Text
    Assert 'the redo replaces the corrupt receipt with an executed receipt and clean output' ((Get-Content -LiteralPath $cacheReceipt -Raw | ConvertFrom-Json).Mode -eq 'executed' -and (Tree $cacheOut) -ceq $cacheClean)
    Assert-NoTransactionResidue $buildG
    $validReceipt = [IO.File]::ReadAllText($cacheReceipt)
    Write-Utf8 $cacheReceipt $validReceipt.Substring(0, 20)
    $r = Stage $buildG '2d'
    Assert 'a truncated stage receipt is detected and the stage is redone' ($r.Exit -eq 0 -and $r.Text -match 'Stage record cannot be read' -and $r.Text -match 'Completed stage: 2d') $r.Text
    Assert 'the redo after a truncated receipt restores clean output and a valid receipt' ((Get-Content -LiteralPath $cacheReceipt -Raw | ConvertFrom-Json).Mode -eq 'executed' -and (Tree $cacheOut) -ceq $cacheClean)
    Assert-NoTransactionResidue $buildG
    Write-Utf8 $cacheReceipt '{}'
    $r = Stage $buildG '2d'
    Assert 'an incomplete stage receipt is treated as unusable and redone' ($r.Exit -eq 0 -and $r.Text -match 'Stage record is incomplete; redoing 2d' -and $r.Text -match 'Completed stage: 2d') $r.Text
    Assert 'the redo after an incomplete receipt restores clean output and a valid receipt' ((Get-Content -LiteralPath $cacheReceipt -Raw | ConvertFrom-Json).Mode -eq 'executed' -and (Tree $cacheOut) -ceq $cacheClean)
    Assert-NoTransactionResidue $buildG

    # Complete synthetic prepared build for activation, repair and migration checks.
    $identityRun = Invoke-Cli @('-Identity', '-Workspace', $run, '-SourceRoot', $repo, '-RomSHA256', $rom)
    Assert 'the shipped identity computes the stage keys' ($identityRun.Exit -eq 0) $identityRun.Text
    $keys = @{}
    foreach ($line in ($identityRun.Text -split "`r?`n")) {
        if ($line -match '^\s+([A-Za-z0-9]+)\s*=\s*([0-9a-f]{64})\s*$') { $keys[$Matches[1]] = $Matches[2] }
    }
    Assert 'the identity names the checkpoint stage key' ($keys.ContainsKey('checkpoint') -and $keys['checkpoint'] -match '^[0-9a-f]{64}$')
    function New-PreparedBuild([string]$Scope, [string]$BuildName) {
        $build = Join-Path $Scope $BuildName
        $manifests = Join-Path $build 'TEXTURE_LIBRARY'
        $checkpoint = Join-Path $build 'checkpoint\viewer-checkpoint.json'
        [void][IO.Directory]::CreateDirectory($manifests)
        Write-Utf8 (Join-Path $Scope 'rom-identity.json') ([ordered]@{ SchemaVersion = 1; Kind = 'dqix-rom-scope'; RomSHA256 = $rom } | ConvertTo-Json)
        Write-Utf8 (Join-Path $manifests 'assets.csv') ("AssetId,Path`r`nsynthetic,synthetic.png`r`n")
        Write-Utf8 (Join-Path $manifests 'occurrences.csv') ("AssetId,CanonicalPath`r`n")
        $assets = Hash (Join-Path $manifests 'assets.csv')
        $occ = Hash (Join-Path $manifests 'occurrences.csv')
        Write-Utf8 $checkpoint ([ordered]@{
            SchemaVersion = 1; Status = 'validated'; DataWorkspace = $build; ManifestDirectory = $manifests
            RomSHA256 = $rom; CanonicalAssets = 1; Occurrences = 0
            Inputs = [ordered]@{ 'assets.csv' = $assets; 'occurrences.csv' = $occ }
            Manifests = @([ordered]@{ Name = 'assets.csv'; SHA256 = $assets }, [ordered]@{ Name = 'occurrences.csv'; SHA256 = $occ })
        } | ConvertTo-Json -Depth 8)
        $checkpointHash = Hash $checkpoint
        Write-Utf8 (Join-Path $build 'preparation-identity.json') ([ordered]@{
            SchemaVersion = 1; Kind = 'dqix-preparation-identity'; RomSHA256 = $rom; Build = $BuildName
            Stages = @([ordered]@{ Stage = 'checkpoint'; Directory = 'checkpoint'; StageKey = $keys['checkpoint'] })
        } | ConvertTo-Json -Depth 8)
        Write-Utf8 (Join-Path $build 'stage-checkpoint.json') ([ordered]@{
            SchemaVersion = 1; Stage = 'checkpoint'; Directory = 'checkpoint'; RomSHA256 = $rom; StageKey = $keys['checkpoint']
            Mode = 'executed'; Files = @([ordered]@{ Path = 'checkpoint\viewer-checkpoint.json'; SHA256 = $checkpointHash; Bytes = (Get-Item -LiteralPath $checkpoint).Length })
        } | ConvertTo-Json -Depth 8)
        return [pscustomobject]@{ Root = (Split-Path -Parent $Scope); Scope = $Scope; Build = $build; Checkpoint = $checkpoint; ManifestDirectory = $manifests }
    }

    $incompleteRoot = Join-Path $run 'incomplete'
    $incompleteScope = Join-Path $incompleteRoot $rom.Substring(0, 16)
    [void][IO.Directory]::CreateDirectory($incompleteScope)
    $incompleteBuild = (New-PreparedBuild $incompleteScope 'b-aaaaaaaaaaaa').Build
    $incompletePointer = Join-Path $incompleteScope 'prepared-workspace.json'
    Write-Utf8 $incompletePointer ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-prepared-workspace'; RomSHA256 = $rom; Fingerprint = ('f' * 64)
        DataWorkspace = $incompleteBuild; Checkpoint = (Join-Path $incompleteBuild 'checkpoint\viewer-checkpoint.json')
        CheckpointSHA256 = (Hash (Join-Path $incompleteBuild 'checkpoint\viewer-checkpoint.json'))
    } | ConvertTo-Json -Depth 6)
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'a complete synthetic build repairs as current' ($r.Text -match 'Repair state: current' -and $r.Text -match 'Repair action: none') $r.Text

    $receiptPath = Join-Path $incompleteBuild 'stage-checkpoint.json'
    $savedReceipt = [IO.File]::ReadAllBytes($receiptPath)
    Remove-Item -LiteralPath $receiptPath -Force
    $before = Snapshot $incompleteScope
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'a build with a missing stage receipt is not accepted' ($r.Text -notmatch 'Repair state: current' -and $r.Text -match 'no record|missing stage record|incomplete') $r.Text
    Assert 'a missing stage receipt is not silently rewritten' ((Snapshot $incompleteScope) -ceq $before)
    [IO.File]::WriteAllBytes($receiptPath, $savedReceipt)

    Write-Utf8 $receiptPath '{ broken receipt'
    $before = Snapshot $incompleteScope
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'a build with a corrupt stage receipt is not accepted' ($r.Text -notmatch 'Repair state: current' -and $r.Text -notmatch 'Repair state: stale' -and $r.Text -match 'cannot be read|damaged') $r.Text
    Assert 'a corrupt stage receipt is not silently rewritten' ((Snapshot $incompleteScope) -ceq $before)
    [IO.File]::WriteAllBytes($receiptPath, $savedReceipt)

    $checkpointPath = Join-Path $incompleteBuild 'checkpoint\viewer-checkpoint.json'
    $savedCheckpoint = [IO.File]::ReadAllBytes($checkpointPath)
    Write-Utf8 $checkpointPath '{ broken checkpoint'
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'a build with a corrupt checkpoint is refused' ($r.Text -notmatch 'Repair state: current' -and $r.Text -match 'refused|damaged|cannot be read') $r.Text
    [IO.File]::WriteAllBytes($checkpointPath, $savedCheckpoint)

    $occurrences = Join-Path $incompleteBuild 'TEXTURE_LIBRARY\occurrences.csv'
    $savedOccurrences = [IO.File]::ReadAllBytes($occurrences)
    Remove-Item -LiteralPath $occurrences -Force
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'a build with a missing manifest is refused and named' ($r.Text -match 'Repair action: refused' -and $r.Text -match 'missing manifest') $r.Text
    [IO.File]::WriteAllBytes($occurrences, $savedOccurrences)

    $marker = Join-Path $incompleteBuild 'INCOMPLETE.txt'
    Write-Utf8 $marker 'Preparation is incomplete.'
    $before = Snapshot $incompleteScope
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'a build with INCOMPLETE.txt is not accepted' ($r.Text -notmatch 'Repair state: current' -and $r.Text -match 'INCOMPLETE\.txt') $r.Text
    Assert 'an incomplete build is not silently rewritten' ((Snapshot $incompleteScope) -ceq $before)
    Remove-Item -LiteralPath $marker -Force
    $r = Invoke-Cli @('-Repair', '-Workspace', $incompleteRoot)
    Assert 'the build is current again after the damage is removed' ($r.Text -match 'Repair state: current') $r.Text

    # ---- 3. Migration, moved workspace, and fresh-generation fallback ----
    Write-Host '--- section: migration, workspace move and fresh generation'
    $movedRoot = Join-Path $run 'migration root'
    $movedScope = Join-Path $movedRoot $rom.Substring(0, 16)
    [void][IO.Directory]::CreateDirectory($movedScope)
    $mig = New-PreparedBuild $movedScope 'b-testbuild'
    $pointerPath = Join-Path $movedScope 'prepared-workspace.json'
    Write-Utf8 $pointerPath ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-prepared-workspace'; RomSHA256 = $rom; Fingerprint = ('f' * 64)
        DataWorkspace = $mig.Build; Checkpoint = $mig.Checkpoint; CheckpointSHA256 = (Hash $mig.Checkpoint)
    } | ConvertTo-Json -Depth 6)
    $checkpointBeforeHash = Hash $mig.Checkpoint
    $r = Invoke-Cli @('-MigrateDatabase', '-Scope', $movedScope)
    Assert 'a legacy synthetic database migrates 1 -> 2' ($r.Exit -eq 0 -and $r.Text -match 'schema 1 -> 2' -and $r.Text -match 'Pointer schema: 2') $r.Text
    $pointerAfter = Get-Content -LiteralPath $pointerPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $manifestAfter = Get-Content -LiteralPath (Join-Path $mig.Build 'prepared-database.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert 'the migrated pointer is portable schema 2' ($pointerAfter.SchemaVersion -eq 2 -and $pointerAfter.DataWorkspaceRelative -eq 'b-testbuild' -and $pointerAfter.CheckpointRelative -eq 'checkpoint\viewer-checkpoint.json')
    Assert 'the migrated manifest records schema 2 and legacy origin' ($manifestAfter.SchemaVersion -eq 2 -and $manifestAfter.MigratedFrom -eq 1 -and $manifestAfter.RomSHA256 -eq $rom)
    Assert 'migration preserves the checkpoint byte for byte' ((Hash $mig.Checkpoint) -eq $checkpointBeforeHash)
    $r = Invoke-Cli @('-MigrateDatabase', '-Scope', $movedScope)
    Assert 'a repeated migration is a no-op' ($r.Exit -eq 0 -and $r.Text -match 'Database migration: none') $r.Text

    # Move the whole workspace to a path with spaces, then repair and reopen it.
    $newRoot = Join-Path $run 'moved workspace with spaces'
    Move-Item -LiteralPath $movedRoot -Destination $newRoot
    $newScope = Join-Path $newRoot $rom.Substring(0, 16)
    $newBuild = Join-Path $newScope 'b-testbuild'
    $newCheckpoint = Join-Path $newBuild 'checkpoint\viewer-checkpoint.json'
    $r = Invoke-Cli @('-Repair', '-Workspace', $newRoot)
    Assert 'a moved schema-2 workspace is repaired or already current' ($r.Exit -eq 0 -and $r.Text -match 'Repair state: current|Repair action: rewritten') $r.Text
    $reopened = Get-Content -LiteralPath $newCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert 'after the move the checkpoint names its new build' ($reopened.DataWorkspace -eq $newBuild -and $reopened.ManifestDirectory -eq (Join-Path $newBuild 'TEXTURE_LIBRARY'))
    $pointerMoved = Get-Content -LiteralPath (Join-Path $newScope 'prepared-workspace.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    # D2 regression: repair updates the schema-2 pointer hash so discovery accepts the pointer again.
    Assert 'the moved pointer stays portable schema 2 with relative paths' ($pointerMoved.SchemaVersion -eq 2 -and $pointerMoved.DataWorkspaceRelative -eq 'b-testbuild' -and $pointerMoved.CheckpointRelative -eq 'checkpoint\viewer-checkpoint.json')
    Assert 'the moved pointer matches the repaired checkpoint hash' ($pointerMoved.CheckpointSHA256 -ieq (Hash $newCheckpoint))
    $afterRepair = Snapshot $newScope
    $r = Invoke-Cli @('-Repair', '-Workspace', $newRoot)
    Assert 'a second repair of the moved workspace reports current and is an idempotent no-op' ($r.Exit -eq 0 -and $r.Text -match 'Repair state: current' -and $r.Text -match 'Repair action: none' -and (Snapshot $newScope) -ceq $afterRepair) $r.Text
    $r = Invoke-Cli @('-MigrateDatabase', '-Scope', $newScope)
    Assert 'the moved migrated database still reports migration none' ($r.Exit -eq 0 -and $r.Text -match 'Database migration: none') $r.Text

    # Fresh-generation fallback: a complete new generation can be activated while the old one stays.
    $genRoot = Join-Path $run 'generation'
    $genScope = Join-Path $genRoot $rom.Substring(0, 16)
    [void][IO.Directory]::CreateDirectory($genScope)
    $genA = New-PreparedBuild $genScope 'b-aaaaaaaaaaaa'
    $genBPath = Join-Path $genScope 'b-bbbbbbbbbbbb'
    [void][IO.Directory]::CreateDirectory($genBPath)
    $aCheckpointBefore = Hash $genA.Checkpoint
    $aManifestsBefore = Tree $genA.ManifestDirectory
    # The probe itself creates the B checkpoint after proving a missing B checkpoint cannot replace A.
    $r = Invoke-Cli @('-ActivationProbe', $genScope, '-BuildA', $genA.Build, '-BuildB', $genBPath)
    Assert 'fresh-generation activation probe exits 0' ($r.Exit -eq 0) $r.Text
    Assert 'the fresh generation B can become the active pointer' ($r.Text -match 'pointer names B: True')
    Assert 'the older generation A is not deleted by activation' ($r.Text -match 'A still exists: True' -and (Test-Path -LiteralPath $genA.Checkpoint) -and (Hash $genA.Checkpoint) -eq $aCheckpointBefore -and (Tree $genA.ManifestDirectory) -ceq $aManifestsBefore)
    $genPointer = Get-Content -LiteralPath (Join-Path $genScope 'prepared-workspace.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert 'the activation pointer names build B in schema 2' ($genPointer.SchemaVersion -eq 2 -and $genPointer.DataWorkspaceRelative -eq 'b-bbbbbbbbbbbb')

    # An incomplete fresh build that is pointed at is still refused by discovery/repair.
    $badRoot = Join-Path $run 'incomplete-generation'
    $badScope = Join-Path $badRoot $rom.Substring(0, 16)
    [void][IO.Directory]::CreateDirectory($badScope)
    $badBuild = New-PreparedBuild $badScope 'b-cccccccccccc'
    Write-Utf8 (Join-Path $badBuild.Build 'INCOMPLETE.txt') 'Preparation is incomplete.'
    Write-Utf8 (Join-Path $badScope 'prepared-workspace.json') ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-prepared-workspace'; RomSHA256 = $rom; Fingerprint = ('f' * 64)
        DataWorkspace = $badBuild.Build; Checkpoint = $badBuild.Checkpoint; CheckpointSHA256 = (Hash $badBuild.Checkpoint)
    } | ConvertTo-Json -Depth 6)
    $before = Snapshot $badScope
    $r = Invoke-Cli @('-Repair', '-Workspace', $badRoot)
    Assert 'an incomplete fresh build is never reported as current' ($r.Text -notmatch 'Repair state: current' -and $r.Text -match 'INCOMPLETE\.txt|incomplete') $r.Text
    Assert 'refusing an incomplete fresh build changes no byte' ((Snapshot $badScope) -ceq $before)

    Write-Host ''
    Write-Host ("PASS: {0} database recovery regression checks. Evidence: {1}" -f $script:checks, $run)
    exit 0
} catch {
    Write-Host ("FAIL: {0}" -f $_.Exception.Message)
    Write-Host ("Evidence retained: {0}" -f $run)
    exit 1
}
