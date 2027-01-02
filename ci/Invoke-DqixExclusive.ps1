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

function Get-DqixProcessParentId {
    param([int]$ProcessId)
    if ($ProcessId -le 0) { return 0 }
    try {
        $proc = Get-CimInstance -ClassName Win32_Process -Filter ("ProcessId = {0}" -f $ProcessId) -ErrorAction Stop
        if ($null -ne $proc -and $null -ne $proc.ParentProcessId) { return [int]$proc.ParentProcessId }
        return 0
    } catch { }
    try {
        $proc = Get-WmiObject -Class Win32_Process -Filter ("ProcessId = {0}" -f $ProcessId) -ErrorAction Stop
        if ($null -ne $proc -and $null -ne $proc.ParentProcessId) { return [int]$proc.ParentProcessId }
    } catch { }
    return 0
}

function Test-DqixProcessIsAncestor {
    param([int]$AncestorId, [int]$ProcessId = $PID)
    if ($AncestorId -le 0 -or $ProcessId -le 0) { return $false }
    if ($AncestorId -eq $ProcessId) { return $false }
    $current = $ProcessId
    for ($depth = 0; $depth -lt 64; $depth++) {
        $parent = Get-DqixProcessParentId -ProcessId $current
        if ($parent -le 0) { return $false }
        if ($parent -eq $AncestorId) { return $true }
        if ($parent -eq $current) { return $false }
        $current = $parent
    }
    return $false
}

function Test-DqixExclusiveHolderProcessLive {
    param([Parameter(Mandatory = $true)]$Record)
    $machine = Get-DqixExclusiveRecordField -Record $Record -Field 'machine'
    # A delegated job may outlive the process that created the lease. Both the work PID and
    # lease-owner PID are recorded and either live process keeps the lock held.
    if ([string]::IsNullOrWhiteSpace($machine) -or $machine -ine $env:COMPUTERNAME) { return $true }
    foreach ($field in @('processId', 'workProcessId', 'lockOwnerProcessId')) {
        $pidText = Get-DqixExclusiveRecordField -Record $Record -Field $field
        if ([string]::IsNullOrWhiteSpace($pidText)) { continue }
        $processId = 0
        if (![int]::TryParse($pidText, [ref]$processId) -or $processId -le 0) { return $true }
        $process = $null
        try {
            $process = [Diagnostics.Process]::GetProcessById($processId)
            try { if (!$process.HasExited) { return $true } } catch { return $true }
        } catch [ArgumentException] {
            # This recorded process exited. Check the next identity field; a surviving work
            # process may still own the operation.
        } catch {
            return $true
        } finally {
            if ($null -ne $process) { $process.Dispose() }
        }
    }
    $holderPid = 0
    $holderPidText = Get-DqixExclusiveRecordField -Record $Record -Field 'processId'
    if ([int]::TryParse($holderPidText, [ref]$holderPid) -and $holderPid -gt 0) {
        $descendantState = Test-DqixExclusiveProcessHasLiveChild -ProcessId $holderPid
        if ($null -eq $descendantState -or $descendantState) { return $true }
    }
    # A dead helper PID does not prove that its delegated job ended. Retain a fresh lease until
    # its bounded expiry; expired records with no live work/owner PID can be recovered.
    return !(Test-DqixExclusiveRecordExpired -Record $Record -NowUtc ([DateTime]::UtcNow) -FallbackStaleAfterSeconds 14400)
}

function Test-DqixExclusiveProcessHasLiveChild {
    param([Parameter(Mandatory = $true)][int]$ProcessId)
    try {
        $processes = @(Get-CimInstance -ClassName Win32_Process -Property ProcessId, ParentProcessId -ErrorAction Stop)
    } catch {
        try { $processes = @(Get-WmiObject -Class Win32_Process -ErrorAction Stop) }
        catch { return $null }
    }
    foreach ($process in $processes) {
        $parentId = 0
        $childId = 0
        if ([int]::TryParse([string]$process.ParentProcessId, [ref]$parentId) -and
            [int]::TryParse([string]$process.ProcessId, [ref]$childId) -and
            $parentId -eq $ProcessId -and $childId -ne $ProcessId) { return $true }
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
        [ValidateRange(1, 604800)][int]$StaleAfterSeconds = 14400,
        # For helpers that delegate work, name the process that remains alive for the job.
        [ValidateRange(1, 2147483647)][int]$WorkProcessId = 0,
        # Only used by Test-DqixCleanRoom.ps1: when the gate process that holds the gate lease
        # is a real ancestor of this process, run under that lease instead of refusing.
        # Any other holder, any other lock name and any non-descendant caller is still refused.
        [switch]$AcceptEnclosingGateLease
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
    if ($WorkProcessId -le 0) { $WorkProcessId = $PID }
    $workProcess = $null
    try {
        $workProcess = [Diagnostics.Process]::GetProcessById($WorkProcessId)
        if ($workProcess.HasExited) { throw "Work process $WorkProcessId has exited; refusing to create a lock for completed work." }
    } catch [ArgumentException] {
        throw "Work process $WorkProcessId does not exist; refusing to create a lock for unknown work."
    } finally {
        if ($null -ne $workProcess) { $workProcess.Dispose() }
    }
    $started = [DateTime]::UtcNow
    $expires = $started.AddSeconds($StaleAfterSeconds)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $waitedNotified = $false
    $token = [Guid]::NewGuid().ToString('N')
    $previousRecord = Read-DqixExclusiveRecord -LockPath $lockPath
    $staleReplaced = $false
    while ($true) {
        $stream = $null
        try {
            $share = [IO.FileShare]::Read -bor [IO.FileShare]::Delete
            $stream = New-Object IO.FileStream($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, $share)
            $currentRecord = Read-DqixExclusiveRecord -LockPath $lockPath
            if ($stream.Length -gt 0 -and $null -eq $currentRecord) {
                throw 'Existing exclusive lock metadata is unreadable; refusing to overwrite it.'
            }
            if ($null -ne $currentRecord) {
                $currentToken = Get-DqixExclusiveRecordField -Record $currentRecord -Field 'token'
                if ([string]::IsNullOrWhiteSpace($currentToken)) {
                    throw 'Existing exclusive lock has no ownership token; refusing to overwrite it.'
                }
                if (Test-DqixExclusiveHolderProcessLive -Record $currentRecord) {
                    throw ("Existing exclusive lock token '{0}' belongs to a live or unverifiable holder; refusing to overwrite it." -f $currentToken)
                }
                $staleReplaced = Test-DqixExclusiveRecordExpired -Record $currentRecord -NowUtc $started -FallbackStaleAfterSeconds $StaleAfterSeconds
                $previousRecord = $currentRecord
            }
            try {
                $meta = [ordered]@{
                    schemaVersion    = 1
                    kind             = 'dqix-exclusive-lock'
                    name             = $Name
                    owner            = $Owner
                    processId        = $WorkProcessId
                    workProcessId    = $WorkProcessId
                    lockOwnerProcessId = $PID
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
            if ($AcceptEnclosingGateLease -and $Name -ceq 'gate' -and $null -ne $record) {
                $holderName = Get-DqixExclusiveRecordField -Record $record -Field 'name'
                $holderMachine = Get-DqixExclusiveRecordField -Record $record -Field 'machine'
                $holderPid = 0
                $holderPidText = Get-DqixExclusiveRecordField -Record $record -Field 'lockOwnerProcessId'
                if ([string]::IsNullOrWhiteSpace($holderPidText)) { $holderPidText = Get-DqixExclusiveRecordField -Record $record -Field 'processId' }
                $holderPidOk = [int]::TryParse($holderPidText, [ref]$holderPid)
                if ($holderName -ceq 'gate' -and ![string]::IsNullOrWhiteSpace($holderMachine) -and $holderMachine -ieq $env:COMPUTERNAME -and $holderPidOk -and (Test-DqixProcessIsAncestor -AncestorId $holderPid)) {
                    return [pscustomobject]@{
                        Name              = $Name
                        LockPath          = $lockPath
                        Owner             = (Get-DqixExclusiveRecordField -Record $record -Field 'owner')
                        Operation         = (Get-DqixExclusiveRecordField -Record $record -Field 'operation')
                        StartedUtc        = $started
                        ExpiresUtc        = $expires
                        StaleAfterSeconds = $StaleAfterSeconds
                        Token             = ''
                        StaleReplaced     = $false
                        Inherited         = $true
                        InheritedFromPid  = $holderPid
                        PreviousRecord    = $record
                        Stream            = $null
                    }
                }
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
