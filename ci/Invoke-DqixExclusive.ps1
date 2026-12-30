# Shared machine-wide exclusive-operation lock for heavy DQIX work.
#
# Dot-source this file, then:
#   . .\ci\Invoke-DqixExclusive.ps1
#   $lease = Enter-DqixExclusive -Name gate -Operation 'full ROM-free gate'
#   try { ... } finally { Exit-DqixExclusive -Lease $lease }
#
# Every heavy operation (gate, rom-prep, workspace, coverage, benchmark) uses the same lock
# file: J:\dqix-locks\operation.lock (or $env:DQIX_LOCK_DIR, or -Directory). One holder at a
# time. A second caller is refused and told the holder's lock name, operation, owner, process,
# machine and start time. The holder keeps an open FileStream (ReadWrite, sharing Read and
# Delete), so a killed process releases the OS handle at once. A lease expires after
# -StaleAfterSeconds (default 14400 = 4 hours); an expired lease can be replaced by the next
# caller. Normal exit deletes only this lease's own lock file. Focused tests and source work do
# not take a lock.

function Get-DqixExclusiveDirectory {
    param([string]$Directory)
    if (![string]::IsNullOrWhiteSpace($Directory)) { return [IO.Path]::GetFullPath($Directory) }
    if (![string]::IsNullOrWhiteSpace($env:DQIX_LOCK_DIR)) { return [IO.Path]::GetFullPath($env:DQIX_LOCK_DIR) }
    return 'J:\dqix-locks'
}

function Get-DqixExclusiveLockPath {
    param([string]$Directory = '')
    return (Join-Path (Get-DqixExclusiveDirectory -Directory $Directory) 'operation.lock')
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

function Get-DqixExclusiveRecordField {
    param($Record, [string]$Field)
    if ($null -eq $Record) { return '' }
    $property = $Record.PSObject.Properties[$Field]
    if ($null -eq $property -or $null -eq $property.Value) { return '' }
    return [string]$property.Value
}

function Test-DqixExclusiveRecordExpired {
    param($Record, [DateTime]$NowUtc, [int]$FallbackStaleAfterSeconds)
    if ($null -eq $Record) { return $false }
    $expiresText = Get-DqixExclusiveRecordField -Record $Record -Field 'expiresAtUtc'
    if (![string]::IsNullOrWhiteSpace($expiresText)) {
        try {
            $expires = [DateTimeOffset]::Parse($expiresText, [Globalization.CultureInfo]::InvariantCulture)
            if ($expires.UtcDateTime -le $NowUtc.ToUniversalTime()) { return $true }
        } catch { }
    }
    $startText = Get-DqixExclusiveRecordField -Record $Record -Field 'startTimeUtc'
    if (![string]::IsNullOrWhiteSpace($startText)) {
        try {
            $started = [DateTimeOffset]::Parse($startText, [Globalization.CultureInfo]::InvariantCulture).UtcDateTime
            $limit = $FallbackStaleAfterSeconds
            $recordedLimit = Get-DqixExclusiveRecordField -Record $Record -Field 'staleAfterSeconds'
            if (![string]::IsNullOrWhiteSpace($recordedLimit)) {
                $parsedLimit = 0
                if ([int]::TryParse($recordedLimit, [ref]$parsedLimit) -and $parsedLimit -gt 0) { $limit = $parsedLimit }
            }
            if ($limit -gt 0 -and ($NowUtc.ToUniversalTime() - $started).TotalSeconds -ge $limit) { return $true }
        } catch { }
    }
    return $false
}

function Enter-DqixExclusive {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][ValidateSet('gate', 'rom-prep', 'workspace', 'coverage', 'benchmark')][string]$Name,
        [string]$Operation = '',
        [string]$Owner = '',
        [double]$TimeoutSeconds = 0,
        [string]$Directory = '',
        [ValidateRange(1, 604800)][int]$StaleAfterSeconds = 14400
    )
    $lockDir = Get-DqixExclusiveDirectory -Directory $Directory
    if (!(Test-Path -LiteralPath $lockDir -PathType Container)) {
        try { [void][IO.Directory]::CreateDirectory($lockDir) }
        catch {
            throw ("DQIX lock '{0}' cannot use lock directory '{1}': {2}" -f $Name, $lockDir, $_.Exception.Message)
        }
    }
    $lockPath = Get-DqixExclusiveLockPath -Directory $Directory
    if ([string]::IsNullOrWhiteSpace($Owner)) { $Owner = ($env:USERNAME + '@' + $env:COMPUTERNAME) }
    if ([string]::IsNullOrWhiteSpace($Operation)) { $Operation = $Name }
    $started = [DateTime]::UtcNow
    $expires = $started.AddSeconds($StaleAfterSeconds)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $waitedNotified = $false
    $token = [Guid]::NewGuid().ToString('N')
    $previousRecord = Read-DqixExclusiveRecord -LockPath $lockPath
    $staleReplaced = $false
    $takeoverAttempts = 0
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
                    staleAfterSeconds = $StaleAfterSeconds
                    expiresAtUtc     = $expires.ToString('o')
                    operation        = $Operation
                    workingDirectory = (Get-Location).Path
                    token            = $token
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
            if ($null -ne $previousRecord) {
                if (Test-DqixExclusiveRecordExpired -Record $previousRecord -NowUtc $started -FallbackStaleAfterSeconds $StaleAfterSeconds) {
                    $staleReplaced = $true
                }
            }
            return [pscustomobject]@{
                Name              = $Name
                LockPath          = $lockPath
                Owner             = $Owner
                Operation         = $Operation
                StartedUtc        = $started
                ExpiresUtc        = $expires
                StaleAfterSeconds = $StaleAfterSeconds
                Token             = $token
                StaleReplaced     = $staleReplaced
                PreviousRecord    = $previousRecord
                Stream            = $stream
            }
        } catch {
            if ($null -ne $stream) { try { $stream.Dispose() } catch { } }
            $errorMessage = $_.Exception.Message
            $record = Read-DqixExclusiveRecord -LockPath $lockPath
            $expired = Test-DqixExclusiveRecordExpired -Record $record -NowUtc ([DateTime]::UtcNow) -FallbackStaleAfterSeconds $StaleAfterSeconds
            if ($expired -and $takeoverAttempts -lt 3) {
                $takeoverAttempts++
                try {
                    if (Test-Path -LiteralPath $lockPath -PathType Leaf) { [IO.File]::Delete($lockPath) }
                    $previousRecord = $record
                    continue
                } catch { }
            }
            $elapsed = $watch.Elapsed.TotalSeconds
            if ($TimeoutSeconds -le 0 -or $elapsed -ge $TimeoutSeconds) {
                $holderName = 'unknown'
                $holderText = 'another process (lock metadata is missing or unreadable)'
                if ($null -ne $record) {
                    $holderName = Get-DqixExclusiveRecordField -Record $record -Field 'name'
                    if ([string]::IsNullOrWhiteSpace($holderName)) { $holderName = 'unknown' }
                    $holderOwner = Get-DqixExclusiveRecordField -Record $record -Field 'owner'
                    $holderPid = Get-DqixExclusiveRecordField -Record $record -Field 'processId'
                    $holderMachine = Get-DqixExclusiveRecordField -Record $record -Field 'machine'
                    $holderSince = Get-DqixExclusiveRecordField -Record $record -Field 'startTimeUtc'
                    $holderOperation = Get-DqixExclusiveRecordField -Record $record -Field 'operation'
                    $holderText = ("operation '{0}' for '{1}' by {2} (process {3} on {4}, since {5})" -f $holderName, $holderOperation, $holderOwner, $holderPid, $holderMachine, $holderSince)
                }
                throw ("DQIX exclusive operation '{0}' refused: the shared heavy-operation lock is held by {1}. Caller: '{0}' ({2}). Holder lock name: '{3}'. Lock file: '{4}'. Waited {5:N1}s. Wait for the holder to finish, or rerun with -TimeoutSeconds to wait longer. ({6})" -f $Name, $holderText, $Operation, $holderName, $lockPath, $elapsed, $errorMessage)
            }
            if (!$waitedNotified) {
                $waitedNotified = $true
                if ($null -ne $record) {
                    $holderName = Get-DqixExclusiveRecordField -Record $record -Field 'name'
                    $holderOwner = Get-DqixExclusiveRecordField -Record $record -Field 'owner'
                    $holderPid = Get-DqixExclusiveRecordField -Record $record -Field 'processId'
                    $holderSince = Get-DqixExclusiveRecordField -Record $record -Field 'startTimeUtc'
                    Write-Host ("DQIX lock '{0}' is busy (holder '{1}', owner {2}, pid {3}, since {4}); waiting up to {5}s..." -f $Name, $holderName, $holderOwner, $holderPid, $holderSince, $TimeoutSeconds)
                } else {
                    Write-Host ("DQIX lock '{0}' is busy (holder metadata unreadable); waiting up to {1}s..." -f $Name, $TimeoutSeconds)
                }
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
        try {
            if ($Lease.PSObject.Properties['LockPath'] -and $Lease.PSObject.Properties['Token']) {
                $current = Read-DqixExclusiveRecord -LockPath $Lease.LockPath
                if ($null -ne $current -and (Get-DqixExclusiveRecordField -Record $current -Field 'token') -ceq [string]$Lease.Token) {
                    [IO.File]::Delete($Lease.LockPath)
                }
            }
        } catch { }
        try { $stream.Dispose() } catch { }
    }
}
