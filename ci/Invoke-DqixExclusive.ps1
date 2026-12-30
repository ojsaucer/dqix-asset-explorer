# Shared machine-wide lock for expensive DQIX operations.
#
# Dot-source this file, then:
#   . .\ci\Invoke-DqixExclusive.ps1
#   $lease = Enter-DqixExclusive -Name gate -Operation 'full ROM-free gate'
#   try { ... } finally { Exit-DqixExclusive -Lease $lease }
#
# Locks are files under J:\dqix-locks (or $env:DQIX_LOCK_DIR, or -Directory). The holder
# keeps an open FileStream (ReadWrite, sharing Read and Delete), so a killed process releases
# the OS handle at once and the next operation can acquire the same lock file. Normal exit
# deletes the file. The file records the owner, process, machine, operation and UTC start
# time while held. Named operations: gate, rom-prep, workspace, coverage, benchmark. Focused tests and
# source work do not take a lock.

function Get-DqixExclusiveDirectory {
    param([string]$Directory)
    if (![string]::IsNullOrWhiteSpace($Directory)) { return [IO.Path]::GetFullPath($Directory) }
    if (![string]::IsNullOrWhiteSpace($env:DQIX_LOCK_DIR)) { return [IO.Path]::GetFullPath($env:DQIX_LOCK_DIR) }
    return 'J:\dqix-locks'
}

function Read-DqixExclusiveRecord {
    param([string]$LockPath)
    try {
        $share = [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete
        $stream = New-Object IO.FileStream($LockPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, $share)
        try {
            $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8)
            try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
        } finally { $stream.Dispose() }
        if (![string]::IsNullOrWhiteSpace($text)) { return ($text | ConvertFrom-Json) }
    } catch { }
    return $null
}

function Enter-DqixExclusive {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][ValidateSet('gate', 'rom-prep', 'workspace', 'coverage', 'benchmark')][string]$Name,
        [string]$Operation = '',
        [string]$Owner = '',
        [double]$TimeoutSeconds = 0,
        [string]$Directory = ''
    )
    $lockDir = Get-DqixExclusiveDirectory -Directory $Directory
    if (!(Test-Path -LiteralPath $lockDir -PathType Container)) {
        try { [void][IO.Directory]::CreateDirectory($lockDir) }
        catch {
            throw ("DQIX lock '{0}' cannot use lock directory '{1}': {2}" -f $Name, $lockDir, $_.Exception.Message)
        }
    }
    $lockPath = Join-Path $lockDir ($Name + '.lock')
    if ([string]::IsNullOrWhiteSpace($Owner)) { $Owner = ($env:USERNAME + '@' + $env:COMPUTERNAME) }
    if ([string]::IsNullOrWhiteSpace($Operation)) { $Operation = $Name }
    $started = [DateTime]::UtcNow
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $waitedNotified = $false
    while ($true) {
        $stream = $null
        try {
            $share = [IO.FileShare]::Read -bor [IO.FileShare]::Delete
            $stream = New-Object IO.FileStream($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, $share)
            try {
                $meta = [ordered]@{
                    schemaVersion    = 1
                    kind             = 'dqix-exclusive-lock'
                    name             = $Name
                    owner            = $Owner
                    processId        = $PID
                    machine          = $env:COMPUTERNAME
                    startTimeUtc     = $started.ToString('o')
                    operation        = $Operation
                    workingDirectory = (Get-Location).Path
                }
                $json = $meta | ConvertTo-Json -Compress
                $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($json)
                $stream.SetLength(0)
                $stream.Write($bytes, 0, $bytes.Length)
                $stream.Flush($true)
            } catch {
                $stream.Dispose()
                $stream = $null
                throw
            }
            return [pscustomobject]@{
                Name        = $Name
                LockPath    = $lockPath
                Owner       = $Owner
                Operation   = $Operation
                StartedUtc  = $started
                Stream      = $stream
            }
        } catch {
            if ($null -ne $stream) { try { $stream.Dispose() } catch { } }
            $errorMessage = $_.Exception.Message
            $elapsed = $watch.Elapsed.TotalSeconds
            if ($TimeoutSeconds -le 0 -or $elapsed -ge $TimeoutSeconds) {
                $record = Read-DqixExclusiveRecord -LockPath $lockPath
                $holder = 'another process'
                if ($null -ne $record) {
                    $holder = ("owner={0} process={1} machine={2} since={3} operation={4}" -f $record.owner, $record.processId, $record.machine, $record.startTimeUtc, $record.operation)
                }
                throw ("DQIX exclusive operation '{0}' is busy: lock file '{1}' is held by {2}. Waited {3:N1}s. Wait for the other operation to finish, or rerun with -TimeoutSeconds to wait longer. ({4})" -f $Name, $lockPath, $holder, $elapsed, $errorMessage)
            }
            if (!$waitedNotified) {
                $waitedNotified = $true
                $record = Read-DqixExclusiveRecord -LockPath $lockPath
                $holder = if ($null -ne $record) { ("{0} pid {1} since {2}" -f $record.owner, $record.processId, $record.startTimeUtc) } else { 'another process' }
                Write-Host ("DQIX lock '{0}' is busy ({1}); waiting up to {2}s..." -f $Name, $holder, $TimeoutSeconds)
            }
            Start-Sleep -Milliseconds 200
        }
    }
}

function Exit-DqixExclusive {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)]$Lease)
    if ($null -eq $Lease -or $null -eq $Lease.PSObject.Properties['Stream']) { return }
    $stream = $Lease.Stream
    $Lease.Stream = $null
    if ($null -ne $stream) {
        try { [IO.File]::Delete($Lease.LockPath) } catch { }
        try { $stream.Dispose() } catch { }
    }
}
