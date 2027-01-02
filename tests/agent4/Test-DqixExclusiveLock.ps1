# Focused check for the one shared heavy-operation lock:
# take, refuse a second caller by holder/name, expire a stale lease, and release.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $repoRoot 'ci\Invoke-DqixExclusive.ps1')
$checks = 0
function Assert([bool]$Ok, [string]$Name) {
    if (!$Ok) { throw ("FAIL: " + $Name) }
    $script:checks++
    Write-Host ("PASS: " + $Name)
}
function Get-Record([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json)
}
$root = $null
$lease = $null
$lease2 = $null
$lease3 = $null
$lease4 = $null
try {
    $base = if (Test-Path -LiteralPath 'J:\' -PathType Container) { 'J:\dqix-agent4-workspace-2026-12-29' } else { $env:TEMP }
    $root = Join-Path $base ('focused-exclusive-lock-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
    $lockDir = Join-Path $root 'locks'
    [void][IO.Directory]::CreateDirectory($root)

    # 1. Take the shared lock and inspect its record.
    $lease = Enter-DqixExclusive -Name 'gate' -Operation 'focused holder' -Owner 'focused-owner' -Directory $lockDir -StaleAfterSeconds 3600
    $lockPath = Get-DqixExclusiveLockPath -Directory $lockDir
    Assert ($lease.LockPath -ieq $lockPath -and (Split-Path -Leaf $lockPath) -ceq 'operation.lock') 'one shared lock file is used for every heavy operation'
    Assert (Test-Path -LiteralPath $lockPath -PathType Leaf) 'taking the lock creates the shared lock file'
    $record = Get-Record $lockPath
    Assert ($null -ne $record -and [string]$record.name -ceq 'gate' -and [string]$record.operation -ceq 'focused holder' -and [string]$record.owner -ceq 'focused-owner') 'lock record names the operation, owner and holder'
    Assert ([int]$record.staleAfterSeconds -eq 3600 -and [string]$record.expiresAtUtc.Length -gt 0 -and [string]$record.token.Length -gt 0) 'lock record carries the bounded lease expiry'

    # 2. A second caller using a different operation name is refused and told the holder and name.
    $rejectText = ''
    try {
        $unexpected = Enter-DqixExclusive -Name 'coverage' -Operation 'focused second caller' -Directory $lockDir -TimeoutSeconds 0
        Exit-DqixExclusive -Lease $unexpected
    } catch { $rejectText = $_.Exception.Message }
    Assert ($rejectText -match "DQIX exclusive operation 'coverage' refused" -and $rejectText -match "held by operation 'gate'" -and $rejectText -match 'focused holder' -and $rejectText -match "Holder lock name: 'gate'") 'a second caller is refused and the message names the holder and holder name'

    # Also prove refusal across a real second PowerShell process.
    $worker = Join-Path $root 'second-caller.ps1'
    @'
param([string]$Helper, [string]$Directory)
$ErrorActionPreference = 'Stop'
. $Helper
try {
    $other = Enter-DqixExclusive -Name 'benchmark' -Operation 'child second caller' -Directory $Directory -TimeoutSeconds 0
    Exit-DqixExclusive -Lease $other
    Write-Output 'ACQUIRED'
} catch {
    Write-Output $_.Exception.Message
}
'@ | Set-Content -LiteralPath $worker -Encoding UTF8
    $childText = @(& (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File $worker -Helper (Join-Path $repoRoot 'ci\Invoke-DqixExclusive.ps1') -Directory $lockDir 2>&1 | ForEach-Object { [string]$_ }) -join "`n"
    Assert ($childText -notmatch 'ACQUIRED' -and $childText -match "DQIX exclusive operation 'benchmark' refused" -and $childText -match "held by operation 'gate'" -and $childText -match "Holder lock name: 'gate'") 'a separate process is refused by the shared lock and reports the holder'

    # 2b. A child of the process that holds the gate lease may run under that lease when it asks
    # for it (-AcceptEnclosingGateLease), and its release must not remove the parent's lock.
    # Another lock name, and a caller that is not a descendant of the holder, are still refused.
    $acceptRoot = Join-Path $root 'accept'
    $acceptDir = Join-Path $acceptRoot 'locks'
    [void][IO.Directory]::CreateDirectory($acceptDir)
    $parentWorker = Join-Path $acceptRoot 'parent-gate.ps1'
    $childWorker = Join-Path $acceptRoot 'child-caller.ps1'
    $acceptResult = Join-Path $acceptRoot 'result.txt'
    @'
param([string]$Helper, [string]$Directory, [string]$ChildScript, [string]$ResultPath)
$ErrorActionPreference = 'Stop'
. $Helper
$lease = Enter-DqixExclusive -Name 'gate' -Operation 'enclosing gate lease' -Directory $Directory -StaleAfterSeconds 3600
try {
    $childOut = @(& (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File $ChildScript -Helper $Helper -Directory $Directory 2>&1 | ForEach-Object { [string]$_ }) -join "`n"
    $current = Read-DqixExclusiveRecord -LockPath $lease.LockPath
    $lockText = if ($null -ne $current) { [string]$current.operation } else { '' }
    [IO.File]::WriteAllText($ResultPath, ($childOut + "`nOWNER_OPERATION=" + $lockText))
} finally { Exit-DqixExclusive -Lease $lease }
'@ | Set-Content -LiteralPath $parentWorker -Encoding UTF8
    @'
param([string]$Helper, [string]$Directory)
$ErrorActionPreference = 'Stop'
. $Helper
$inherited = Enter-DqixExclusive -Name 'gate' -Operation 'clean-room re-entry' -Directory $Directory -AcceptEnclosingGateLease
try {
    Write-Output ('INHERITED=' + [bool]$inherited.Inherited + ';STREAM_NULL=' + ($null -eq $inherited.Stream))
    Exit-DqixExclusive -Lease $inherited
    Write-Output ('PARENT_LOCK_KEPT=' + (Test-Path -LiteralPath $inherited.LockPath))
} catch { Write-Output ('ERROR=' + $_.Exception.Message) }
try {
    $otherName = Enter-DqixExclusive -Name 'coverage' -Operation 'wrong lock name' -Directory $Directory -AcceptEnclosingGateLease -TimeoutSeconds 0
    Exit-DqixExclusive -Lease $otherName
    Write-Output 'WRONG_NAME_ACQUIRED'
} catch { Write-Output ('WRONG_NAME_REFUSED=' + ($_.Exception.Message -match "DQIX exclusive operation 'coverage' refused")) }
'@ | Set-Content -LiteralPath $childWorker -Encoding UTF8
    $null = @(& (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File $parentWorker -Helper (Join-Path $repoRoot 'ci\Invoke-DqixExclusive.ps1') -Directory $acceptDir -ChildScript $childWorker -ResultPath $acceptResult 2>&1 | ForEach-Object { [string]$_ })
    $acceptText = if (Test-Path -LiteralPath $acceptResult) { [IO.File]::ReadAllText($acceptResult) } else { '' }
    Assert ($acceptText -match 'INHERITED=True;STREAM_NULL=True' -and $acceptText -match 'PARENT_LOCK_KEPT=True' -and $acceptText -match 'enclosing gate lease') 'a child of the gate holder runs under the enclosing gate lease and does not release it'
    Assert ($acceptText -match 'WRONG_NAME_REFUSED=True' -and $acceptText -notmatch 'WRONG_NAME_ACQUIRED') 'the enclosing-gate acceptance is limited to the gate lock name'

    # A caller that is not a descendant of the holder is refused even when it asks for acceptance.
    $foreignDir = Join-Path $root 'foreign'
    [void][IO.Directory]::CreateDirectory($foreignDir)
    $foreignReady = Join-Path $foreignDir 'ready.txt'
    $foreignStop = Join-Path $foreignDir 'stop.txt'
    $foreignHolder = Join-Path $foreignDir 'holder.ps1'
    @'
param([string]$Helper, [string]$Directory, [string]$Ready, [string]$Stop)
$ErrorActionPreference = 'Stop'
. $Helper
$lease = Enter-DqixExclusive -Name 'gate' -Operation 'foreign gate lease' -Directory $Directory -StaleAfterSeconds 3600
try {
    [IO.File]::WriteAllText($Ready, 'ready')
    while (!(Test-Path -LiteralPath $Stop)) { Start-Sleep -Milliseconds 100 }
} finally { Exit-DqixExclusive -Lease $lease }
'@ | Set-Content -LiteralPath $foreignHolder -Encoding UTF8
    $foreignInfo = [Diagnostics.ProcessStartInfo]::new()
    $foreignInfo.FileName = Join-Path $PSHOME 'powershell.exe'
    $foreignInfo.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $foreignHolder + '" -Helper "' + (Join-Path $repoRoot 'ci\Invoke-DqixExclusive.ps1') + '" -Directory "' + $foreignDir + '" -Ready "' + $foreignReady + '" -Stop "' + $foreignStop + '"'
    $foreignInfo.UseShellExecute = $false
    $foreignInfo.CreateNoWindow = $true
    $foreignProcess = [Diagnostics.Process]::new()
    $foreignProcess.StartInfo = $foreignInfo
    try {
        [void]$foreignProcess.Start()
        $readyWait = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path -LiteralPath $foreignReady) -and $readyWait.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 100 }
        Assert (Test-Path -LiteralPath $foreignReady) 'the foreign gate holder started'
        $foreignRecordBefore = Get-Record (Get-DqixExclusiveLockPath -Directory $foreignDir)
        $foreignReject = ''
        try {
            $foreignLease = Enter-DqixExclusive -Name 'gate' -Operation 'non-descendant caller' -Directory $foreignDir -AcceptEnclosingGateLease -TimeoutSeconds 0
            Exit-DqixExclusive -Lease $foreignLease
        } catch { $foreignReject = $_.Exception.Message }
        $foreignRecordAfter = Get-Record (Get-DqixExclusiveLockPath -Directory $foreignDir)
        Assert ($foreignReject -match "DQIX exclusive operation 'gate' refused" -and $foreignReject -match "held by operation 'gate' for 'foreign gate lease'") 'a non-descendant caller is still refused by an enclosing-gate request'
        Assert ($null -ne $foreignRecordBefore -and $null -ne $foreignRecordAfter -and [string]$foreignRecordAfter.token -ceq [string]$foreignRecordBefore.token) 'a live foreign token is refused and left unchanged'
    } finally {
        [IO.File]::WriteAllText($foreignStop, 'stop')
        [void]$foreignProcess.WaitForExit(10000)
        try { if (!$foreignProcess.HasExited) { $foreignProcess.Kill() } } catch { }
        $foreignProcess.Dispose()
    }

    # A short-lived helper may exit while a delegated work process is still running. The
    # operation record must name that work PID so a new caller cannot take its lock.
    $orphanDir = Join-Path $root 'orphaned-helper'
    [void][IO.Directory]::CreateDirectory($orphanDir)
    $orphanReady = Join-Path $orphanDir 'ready.txt'
    $orphanStop = Join-Path $orphanDir 'stop.txt'
    $orphanWorker = Join-Path $orphanDir 'worker.ps1'
    @'
param([string]$Ready, [string]$Stop)
$ErrorActionPreference = 'Stop'
[IO.File]::WriteAllText($Ready, 'ready')
while (!(Test-Path -LiteralPath $Stop)) { Start-Sleep -Milliseconds 100 }
'@ | Set-Content -LiteralPath $orphanWorker -Encoding UTF8
    $orphanInfo = [Diagnostics.ProcessStartInfo]::new()
    $orphanInfo.FileName = Join-Path $PSHOME 'powershell.exe'
    $orphanInfo.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $orphanWorker + '" -Ready "' + $orphanReady + '" -Stop "' + $orphanStop + '"'
    $orphanInfo.UseShellExecute = $false
    $orphanInfo.CreateNoWindow = $true
    $orphanProcess = [Diagnostics.Process]::new()
    $orphanProcess.StartInfo = $orphanInfo
    try {
        [void]$orphanProcess.Start()
        $orphanWait = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path -LiteralPath $orphanReady) -and $orphanWait.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 100 }
        Assert (Test-Path -LiteralPath $orphanReady) 'the delegated work process started'
        $apiDir = Join-Path $orphanDir 'work-pid-api'
        [void][IO.Directory]::CreateDirectory($apiDir)
        $apiLease = Enter-DqixExclusive -Name 'benchmark' -Operation 'delegated work process' -Directory $apiDir -WorkProcessId $orphanProcess.Id
        try {
            $apiRecord = Get-Record $apiLease.LockPath
            Assert ($null -ne $apiRecord -and [int]$apiRecord.processId -eq $orphanProcess.Id -and [int]$apiRecord.workProcessId -eq $orphanProcess.Id) 'the lock record names the delegated work process as its live holder'
        } finally { Exit-DqixExclusive -Lease $apiLease }
        $orphanPath = Get-DqixExclusiveLockPath -Directory $orphanDir
        $orphanToken = [guid]::NewGuid().ToString('N')
        $orphanStart = [DateTime]::UtcNow
        $orphanRecord = [ordered]@{
            schemaVersion = 1; kind = 'dqix-exclusive-lock'; name = 'benchmark'; owner = 'short-lived-helper';
            processId = 2147483000; workProcessId = $orphanProcess.Id; lockOwnerProcessId = 2147483001;
            machine = $env:COMPUTERNAME; startTimeUtc = $orphanStart.ToString('o'); staleAfterSeconds = 3600;
            expiresAtUtc = $orphanStart.AddHours(1).ToString('o'); operation = 'delegated memory probe'; token = $orphanToken
        }
        [IO.File]::WriteAllText($orphanPath, ($orphanRecord | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding($false)))
        $orphanReject = ''
        try {
            $unexpected = Enter-DqixExclusive -Name 'coverage' -Operation 'competing coverage run' -Directory $orphanDir -TimeoutSeconds 0
            Exit-DqixExclusive -Lease $unexpected
        } catch { $orphanReject = $_.Exception.Message }
        $orphanAfter = Get-Record $orphanPath
        Assert ($orphanReject -match "DQIX exclusive operation 'coverage' refused" -and $null -ne $orphanAfter -and [string]$orphanAfter.token -ceq $orphanToken) 'a job with an exited lock PID but live work is not treated as free'

        $treeDir = Join-Path $orphanDir 'helper-exited'
        [void][IO.Directory]::CreateDirectory($treeDir)
        $treeReady = Join-Path $treeDir 'ready.txt'
        $treeStop = Join-Path $treeDir 'stop.txt'
        $treeWorkerScript = Join-Path $treeDir 'work.ps1'
        $shortHelperScript = Join-Path $treeDir 'helper.ps1'
        $treePidPath = Join-Path $treeDir 'work-pid.txt'
        @'
param([string]$Ready, [string]$Stop)
$ErrorActionPreference = 'Stop'
[IO.File]::WriteAllText($Ready, 'ready')
while (!(Test-Path -LiteralPath $Stop)) { Start-Sleep -Milliseconds 100 }
'@ | Set-Content -LiteralPath $treeWorkerScript -Encoding UTF8
        @'
param([string]$Worker, [string]$Ready, [string]$Stop, [string]$PidFile)
$ErrorActionPreference = 'Stop'
$info = [Diagnostics.ProcessStartInfo]::new()
$info.FileName = Join-Path $PSHOME 'powershell.exe'
$info.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $Worker + '" -Ready "' + $Ready + '" -Stop "' + $Stop + '"'
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$child = [Diagnostics.Process]::new()
$child.StartInfo = $info
[void]$child.Start()
$wait = [Diagnostics.Stopwatch]::StartNew()
while (!(Test-Path -LiteralPath $Ready) -and $wait.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 100 }
[IO.File]::WriteAllText($PidFile, [string]$child.Id)
$child.Dispose()
'@ | Set-Content -LiteralPath $shortHelperScript -Encoding UTF8
        $helperInfo = [Diagnostics.ProcessStartInfo]::new()
        $helperInfo.FileName = Join-Path $PSHOME 'powershell.exe'
        $helperInfo.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $shortHelperScript + '" -Worker "' + $treeWorkerScript + '" -Ready "' + $treeReady + '" -Stop "' + $treeStop + '" -PidFile "' + $treePidPath + '"'
        $helperInfo.UseShellExecute = $false
        $helperInfo.CreateNoWindow = $true
        $helperProcess = [Diagnostics.Process]::new()
        $helperProcess.StartInfo = $helperInfo
        [void]$helperProcess.Start()
        $helperExited = $helperProcess.WaitForExit(10000)
        $deadHelperId = $helperProcess.Id
        Assert ($helperExited -and $helperProcess.HasExited) 'the lock helper exited while its work process stayed alive'
        $helperProcess.Dispose()
        $treeWait = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path -LiteralPath $treePidPath) -and $treeWait.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 100 }
        $treeWorkerId = if (Test-Path -LiteralPath $treePidPath) { [int][IO.File]::ReadAllText($treePidPath) } else { 0 }
        $treeReject = ''
        if ($treeWorkerId -gt 0) {
            $expiredStart = [DateTime]::UtcNow.AddHours(-2)
            $treeRecord = [ordered]@{
                schemaVersion = 1; kind = 'dqix-exclusive-lock'; name = 'benchmark'; owner = 'exited-helper';
                processId = $deadHelperId; machine = $env:COMPUTERNAME; startTimeUtc = $expiredStart.ToString('o');
                staleAfterSeconds = 60; expiresAtUtc = $expiredStart.AddSeconds(60).ToString('o');
                operation = 'probe worker after helper exit'; token = [guid]::NewGuid().ToString('N')
            }
            $treeLockPath = Get-DqixExclusiveLockPath -Directory $treeDir
            [IO.File]::WriteAllText($treeLockPath, ($treeRecord | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding($false)))
            try {
                $unexpected = Enter-DqixExclusive -Name 'coverage' -Operation 'helper-exit takeover' -Directory $treeDir -TimeoutSeconds 0
                Exit-DqixExclusive -Lease $unexpected
            } catch { $treeReject = $_.Exception.Message }
            $treeAfter = Get-Record $treeLockPath
            Assert ($treeReject -match "DQIX exclusive operation 'coverage' refused" -and $null -ne $treeAfter -and [string]$treeAfter.token -ceq [string]$treeRecord.token) 'a live delegated probe keeps its lock after the helper PID exits'
        } else {
            Assert $false 'a live delegated probe keeps its lock after the helper PID exits'
        }
        [IO.File]::WriteAllText($treeStop, 'stop')
        try { $treeProcess = [Diagnostics.Process]::GetProcessById($treeWorkerId); [void]$treeProcess.WaitForExit(10000); $treeProcess.Dispose() } catch { }
        $treeLockPath = Get-DqixExclusiveLockPath -Directory $treeDir
        if (Test-Path -LiteralPath $treeLockPath) { Remove-Item -LiteralPath $treeLockPath -Force }
    } finally {
        [IO.File]::WriteAllText($orphanStop, 'stop')
        [void]$orphanProcess.WaitForExit(10000)
        try { if (!$orphanProcess.HasExited) { $orphanProcess.Kill() } } catch { }
        $orphanProcess.Dispose()
        $orphanLock = Get-DqixExclusiveLockPath -Directory $orphanDir
        if (Test-Path -LiteralPath $orphanLock) { Remove-Item -LiteralPath $orphanLock -Force }
    }

    # 3. Release deletes the lock file and a later operation can take it.
    Exit-DqixExclusive -Lease $lease
    $lease = $null
    Assert (!(Test-Path -LiteralPath $lockPath)) 'release removes the shared lock file'
    $lease2 = Enter-DqixExclusive -Name 'rom-prep' -Operation 'after release' -Directory $lockDir -StaleAfterSeconds 1
    Assert (Test-Path -LiteralPath $lockPath -PathType Leaf) 'another operation can take the lock after release'

    # 4. Expiry alone cannot replace a live holder. Preserve the foreign token until it releases.
    Start-Sleep -Milliseconds 1300
    $liveRecord = Get-Record $lockPath
    $expiredLiveReject = ''
    try {
        $lease3 = Enter-DqixExclusive -Name 'benchmark' -Operation 'stale takeover' -Directory $lockDir -StaleAfterSeconds 1 -TimeoutSeconds 0
        Exit-DqixExclusive -Lease $lease3
        $lease3 = $null
    } catch { $expiredLiveReject = $_.Exception.Message }
    $recordStill = Get-Record $lockPath
    Assert ($expiredLiveReject -match "DQIX exclusive operation 'benchmark' refused" -and $null -ne $recordStill -and [string]$recordStill.token -ceq [string]$liveRecord.token) 'a live foreign token is refused and left unchanged'
    Exit-DqixExclusive -Lease $lease2
    $lease2 = $null
    Assert (!(Test-Path -LiteralPath $lockPath)) 'releasing the original holder removes its own lock file'

    # 5. A leftover expired lock file with no live handle is also replaced.
    $oldStart = [DateTime]::UtcNow.AddHours(-2)
    $oldMeta = [ordered]@{
        schemaVersion = 1; kind = 'dqix-exclusive-lock'; name = 'coverage'; owner = 'dead-owner'; processId = 2147483000;
        machine = $env:COMPUTERNAME; startTimeUtc = $oldStart.ToString('o'); staleAfterSeconds = 60;
        expiresAtUtc = $oldStart.AddSeconds(60).ToString('o'); operation = 'crashed coverage'; token = 'stale'
    }
    [IO.File]::WriteAllText($lockPath, ($oldMeta | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding($false)))
    $lease4 = Enter-DqixExclusive -Name 'gate' -Operation 'after stale file' -Directory $lockDir -StaleAfterSeconds 3600
    $record4 = Get-Record $lockPath
    Assert ($lease4.StaleReplaced -eq $true -and $null -ne $record4 -and [string]$record4.name -ceq 'gate') 'a leftover expired lock file expires on its own and is replaced'
    Exit-DqixExclusive -Lease $lease4
    $lease4 = $null
    Assert (!(Test-Path -LiteralPath $lockPath)) 'final release leaves no lock file behind'

    Write-Output ("PASS: {0} exclusive-operation lock checks." -f $checks)
} finally {
    foreach ($item in @($lease4, $lease3, $lease2, $lease)) {
        if ($null -ne $item) { try { Exit-DqixExclusive -Lease $item } catch { } }
    }
    if ($null -ne $root -and (Test-Path -LiteralPath $root)) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}
