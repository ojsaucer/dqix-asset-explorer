<#
.SYNOPSIS
Plans or applies prepared-workspace pointer/checkpoint relocation and reconnect.
.DESCRIPTION
Default is a read-only plan. -Apply creates retained backups, rewrites only the
known absolute path fields of the checkpoint, recomputes CheckpointSHA256 and writes
a portable v2 prepared-workspace.json. A moved v1 pointer is accepted only when the
ROM identity and recorded checkpoint hash still match. No data is copied, rebuilt or
deleted; changed hashes are never accepted.
#>
[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$Scope,
    [string]$RomSHA256,
    [string]$SourceDataWorkspace,
    [switch]$Apply
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!(Get-Command Test-DqixSafeRelativePath -ErrorAction SilentlyContinue)) {
    . "$PSScriptRoot\DqixWorkspace.ps1"
}

function New-DqixPreparedStatus {
    param(
        [string]$Status,
        [string]$Reason,
        [string]$Scope = $null,
        [int]$PointerSchemaVersion = 0,
        [string]$RomSHA256 = $null,
        [string]$OldDataWorkspace = $null,
        [string]$OldCheckpoint = $null,
        [string]$ProposedDataWorkspace = $null,
        [string]$ProposedCheckpoint = $null,
        [string]$RecordedCheckpointSHA256 = $null,
        [string]$ActualCheckpointSHA256 = $null,
        [object[]]$Candidates = @(),
        [bool]$NeedsCheckpointRewrite = $false
    )
    return [pscustomobject][ordered]@{
        Status = $Status
        Reason = $Reason
        Workspace = $null
        Scope = $Scope
        PointerSchemaVersion = $PointerSchemaVersion
        RomSHA256 = $RomSHA256
        OldDataWorkspace = $OldDataWorkspace
        OldCheckpoint = $OldCheckpoint
        ProposedDataWorkspace = $ProposedDataWorkspace
        ProposedCheckpoint = $ProposedCheckpoint
        RecordedCheckpointSHA256 = $RecordedCheckpointSHA256
        ActualCheckpointSHA256 = $ActualCheckpointSHA256
        Candidates = @($Candidates)
        NeedsCheckpointRewrite = $NeedsCheckpointRewrite
        Applied = $false
        Writes = @()
        Backups = @()
        Error = $null
    }
}

function Get-DqixCheckpointRomMatches {
    param([string]$CheckpointPath, [string]$RomSHA256)
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
    if ($checkpoint.PSObject.Properties['RomSHA256'] -and $checkpoint.RomSHA256) {
        return $checkpoint.RomSHA256 -ceq $RomSHA256
    }
    # Older checkpoints omitted RomSHA256; the scope identity receipt is then the
    # only ROM binding, and it was checked before this call.
    return $true
}

function Get-DqixPathSuffix {
    param([string]$Path, [string]$Root)
    $full = [IO.Path]::GetFullPath($Path)
    $base = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($full.Equals($base, [StringComparison]::OrdinalIgnoreCase)) { return '' }
    if ($full.StartsWith($base + '\', [StringComparison]::OrdinalIgnoreCase)) {
        return $full.Substring($base.Length).TrimStart('\')
    }
    throw "Path '$Path' is not under '$Root'."
}

function Get-DqixCheckpointRewriteInfo {
    param($Checkpoint, [string]$OldRoot, [string]$NewRoot)
    $needs = $false
    if ($Checkpoint.PSObject.Properties['DataWorkspace']) {
        $value = $Checkpoint.DataWorkspace
        if ($value) {
            if (!([IO.Path]::GetFullPath($value).Equals([IO.Path]::GetFullPath($NewRoot), [StringComparison]::OrdinalIgnoreCase))) {
                $needs = $true
            }
        }
    }
    if ($Checkpoint.PSObject.Properties['ManifestDirectory'] -and $Checkpoint.ManifestDirectory) {
        $value = $Checkpoint.ManifestDirectory
        if ([IO.Path]::IsPathRooted($value)) {
            $full = [IO.Path]::GetFullPath($value)
            $inOld = Test-DqixInside $full $OldRoot
            $inNew = Test-DqixInside $full $NewRoot
            if ($inOld -and !$inNew) { $needs = $true }
            elseif (!$inOld -and !$inNew) {
                throw "Checkpoint ManifestDirectory is outside both the recorded and proposed data workspace: $value"
            }
        }
    }
    if ($Checkpoint.PSObject.Properties['BaselineManifestDirectory'] -and $Checkpoint.BaselineManifestDirectory) {
        $value = $Checkpoint.BaselineManifestDirectory
        if ([IO.Path]::IsPathRooted($value) -and
            (Test-DqixInside ([IO.Path]::GetFullPath($value)) $OldRoot) -and
            !(Test-DqixInside ([IO.Path]::GetFullPath($value)) $NewRoot)) { $needs = $true }
    }
    if ($Checkpoint.PSObject.Properties['Inputs'] -and $Checkpoint.Inputs -is [pscustomobject]) {
        foreach ($property in $Checkpoint.Inputs.PSObject.Properties) {
            if ([IO.Path]::IsPathRooted($property.Name) -and
                (Test-DqixInside ([IO.Path]::GetFullPath($property.Name)) $OldRoot) -and
                !(Test-DqixInside ([IO.Path]::GetFullPath($property.Name)) $NewRoot)) {
                $needs = $true
            }
        }
    }
    return $needs
}

function Convert-DqixRelocatedPath {
    param([string]$Value, [string]$OldRoot, [string]$NewRoot)
    if (!$Value -or !([IO.Path]::IsPathRooted($Value))) { return $Value }
    $full = [IO.Path]::GetFullPath($Value)
    if (!(Test-DqixInside $full $OldRoot)) { return $Value }
    $suffix = Get-DqixPathSuffix $full $OldRoot
    if ($suffix) { return (Join-Path $NewRoot $suffix) }
    return $NewRoot
}

function Get-DqixRelocatedCheckpointJson {
    param($Checkpoint, [string]$OldRoot, [string]$NewRoot)
    $result = [ordered]@{}
    foreach ($property in $Checkpoint.PSObject.Properties) {
        switch ($property.Name) {
            'DataWorkspace' { $result[$property.Name] = $NewRoot }
            'ManifestDirectory' { $result[$property.Name] = Convert-DqixRelocatedPath $property.Value $OldRoot $NewRoot }
            'BaselineManifestDirectory' { $result[$property.Name] = Convert-DqixRelocatedPath $property.Value $OldRoot $NewRoot }
            'Inputs' {
                if ($property.Value -is [pscustomobject]) {
                    $inputs = [ordered]@{}
                    foreach ($input in $property.Value.PSObject.Properties) {
                        $name = Convert-DqixRelocatedPath $input.Name $OldRoot $NewRoot
                        if ($inputs.Contains($name)) { throw "Checkpoint Inputs path collision after relocation: $name" }
                        $inputs[$name] = $input.Value
                    }
                    $result[$property.Name] = [pscustomobject]$inputs
                } else {
                    $result[$property.Name] = $property.Value
                }
            }
            default { $result[$property.Name] = $property.Value }
        }
    }
    return ($result | ConvertTo-Json -Depth 100)
}

function Get-DqixPreparedCandidate {
    param([string]$ScopePath, [string]$CheckpointRelative, [string]$RomSHA256, [string]$RecordedHash)
    $candidates = @()
    foreach ($directory in @(Get-ChildItem -LiteralPath $ScopePath -Directory -ErrorAction Stop)) {
        try { $data = Get-DqixLocalPath $directory.FullName } catch { continue }
        $checkpoint = Join-Path $data $CheckpointRelative
        if (!(Test-Path -LiteralPath $checkpoint -PathType Leaf)) { continue }
        try {
            $actual = (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
            if ($actual -ine $RecordedHash) { continue }
            if (!(Get-DqixCheckpointRomMatches $checkpoint $RomSHA256)) { continue }
        } catch { continue }
        $candidates += [pscustomobject]@{DataWorkspace=$data;Checkpoint=$checkpoint;ActualCheckpointSHA256=$actual}
    }
    return @($candidates)
}

function Get-DqixPreparedWorkspaceStatus {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Workspace,
        [string]$Scope,
        [string]$RomSHA256,
        [string]$SourceDataWorkspace
    )
    $workspacePath = Get-DqixLocalPath $Workspace
    if (!$RomSHA256) { $RomSHA256 = '' }
    if ($RomSHA256 -and $RomSHA256 -notmatch '^[a-f0-9]{64}$') {
        return New-DqixPreparedStatus 'Invalid' 'A full lowercase ROM SHA256 is required when supplied.'
    }
    $scopePath = $null
    if ($Scope) {
        $scopePath = Get-DqixLocalPath $Scope
    } elseif ($RomSHA256) {
        $scopePath = Get-DqixRomScope $workspacePath $RomSHA256
    } else {
        if (!(Test-Path -LiteralPath $workspacePath -PathType Container)) {
            return New-DqixPreparedStatus 'Invalid' "Workspace directory does not exist: $workspacePath"
        }
        $found = @(Get-ChildItem -LiteralPath $workspacePath -Directory | Where-Object {
            $_.Name -match '^(?:[a-f0-9]{16}|[a-f0-9]{64})$' -and
            (Test-Path -LiteralPath (Join-Path $_.FullName 'prepared-workspace.json') -PathType Leaf)
        })
        if ($found.Count -gt 1) {
            $status = New-DqixPreparedStatus 'Ambiguous' 'Multiple prepared ROM scopes exist; select -Scope or -RomSHA256.'
            $status.Candidates = @($found | ForEach-Object { $_.FullName })
            return $status
        }
        if ($found.Count -eq 0) {
            return New-DqixPreparedStatus 'Invalid' "No prepared-workspace.json pointer was found under $workspacePath."
        }
        $scopePath = Get-DqixLocalPath $found[0].FullName
    }
    if (!(Test-Path -LiteralPath $scopePath -PathType Container)) {
        return New-DqixPreparedStatus 'Disconnected' "ROM scope directory does not exist: $scopePath"
    }
    $pointerPath = Join-Path $scopePath 'prepared-workspace.json'
    if (!(Test-Path -LiteralPath $pointerPath -PathType Leaf)) {
        return New-DqixPreparedStatus 'Invalid' "No prepared-workspace.json pointer exists in $scopePath." $scopePath
    }
    $null = Get-DqixLocalPath $pointerPath
    try { $pointer = Get-Content -LiteralPath $pointerPath -Raw | ConvertFrom-Json }
    catch { return New-DqixPreparedStatus 'Invalid' "Prepared workspace pointer is not valid JSON: $($_.Exception.Message)" $scopePath }

    if ($pointer.PSObject.Properties['Kind'] -and $pointer.Kind -cne 'dqix-prepared-workspace') {
        return New-DqixPreparedStatus 'Invalid' 'Prepared workspace pointer Kind differs.' $scopePath
    }
    if (!($pointer.PSObject.Properties['Kind']) -or $pointer.Kind -cne 'dqix-prepared-workspace' -or
        !($pointer.PSObject.Properties['RomSHA256']) -or $pointer.RomSHA256 -notmatch '^[a-f0-9]{64}$') {
        return New-DqixPreparedStatus 'Invalid' 'Prepared workspace pointer is missing a valid Kind/RomSHA256.' $scopePath
    }
    $pointerRom = $pointer.RomSHA256
    if ($RomSHA256 -and $pointerRom -cne $RomSHA256) {
        return New-DqixPreparedStatus 'Invalid' 'Prepared workspace ROM identity differs from the requested identity.' $scopePath $pointer.SchemaVersion $pointerRom
    }
    if (!($pointer.PSObject.Properties['SchemaVersion']) -or $pointer.SchemaVersion -notin @(1, 2)) {
        return New-DqixPreparedStatus 'Invalid' 'Unsupported prepared workspace pointer schema version.' $scopePath 0 $pointerRom
    }
    if (!($pointer.PSObject.Properties['CheckpointSHA256']) -or $pointer.CheckpointSHA256 -notmatch '^[a-fA-F0-9]{64}$') {
        return New-DqixPreparedStatus 'Invalid' 'Prepared workspace pointer has no valid CheckpointSHA256.' $scopePath $pointer.SchemaVersion $pointerRom
    }

    $scopeName = [IO.Path]::GetFileName($scopePath.TrimEnd('\'))
    if ($scopeName -match '^[a-f0-9]{16}$') {
        if (!$pointerRom.StartsWith($scopeName, [StringComparison]::Ordinal)) {
            return New-DqixPreparedStatus 'Invalid' 'ROM scope directory name differs from the full ROM identity.' $scopePath $pointer.SchemaVersion $pointerRom
        }
    } elseif ($scopeName -match '^[a-f0-9]{64}$') {
        if ($pointerRom -cne $scopeName) {
            return New-DqixPreparedStatus 'Invalid' 'ROM scope directory name differs from the full ROM identity.' $scopePath $pointer.SchemaVersion $pointerRom
        }
    } else {
        return New-DqixPreparedStatus 'Invalid' 'Selected directory is not a prepared ROM scope.' $scopePath $pointer.SchemaVersion $pointerRom
    }

    $identityPath = Join-Path $scopePath 'rom-identity.json'
    if (!(Test-Path -LiteralPath $identityPath -PathType Leaf)) {
        return New-DqixPreparedStatus 'Invalid' 'ROM scope identity receipt is missing.' $scopePath $pointer.SchemaVersion $pointerRom
    }
    try { $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json }
    catch { return New-DqixPreparedStatus 'Invalid' 'ROM scope identity receipt is not valid JSON.' $scopePath $pointer.SchemaVersion $pointerRom }
    if ($identity.SchemaVersion -ne 1 -or $identity.Kind -cne 'dqix-rom-scope' -or $identity.RomSHA256 -cne $pointerRom) {
        return New-DqixPreparedStatus 'Invalid' 'ROM scope identity receipt differs from the pointer.' $scopePath $pointer.SchemaVersion $pointerRom
    }

    $recordedHash = $pointer.CheckpointSHA256
    $oldData = $null
    $oldCheckpoint = $null
    $relativeCheckpoint = $null

    if ($pointer.SchemaVersion -eq 2) {
        if (!($pointer.PSObject.Properties['DataWorkspaceRelative']) -or !($pointer.PSObject.Properties['CheckpointRelative'])) {
            return New-DqixPreparedStatus 'Invalid' 'Prepared workspace v2 pointer is missing relative paths.' $scopePath 2 $pointerRom
        }
        try {
            $data = Resolve-DqixSafeRelativePath $scopePath $pointer.DataWorkspaceRelative 'DataWorkspaceRelative'
            $checkpoint = Resolve-DqixSafeRelativePath $data $pointer.CheckpointRelative 'CheckpointRelative'
        } catch {
            return New-DqixPreparedStatus 'Invalid' $_.Exception.Message $scopePath 2 $pointerRom
        }
        if (!(Test-Path -LiteralPath $data -PathType Container)) {
            return New-DqixPreparedStatus 'Disconnected' "Prepared data workspace is missing: $data" $scopePath 2 $pointerRom $data $checkpoint
        }
        if (!(Test-Path -LiteralPath $checkpoint -PathType Leaf)) {
            return New-DqixPreparedStatus 'Disconnected' "Prepared checkpoint is missing: $checkpoint" $scopePath 2 $pointerRom $data $checkpoint
        }
        $actualHash = (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
        if ($actualHash -ine $recordedHash) {
            return New-DqixPreparedStatus 'Invalid' 'Checkpoint hash differs from the recorded CheckpointSHA256.' $scopePath 2 $pointerRom $data $checkpoint $recordedHash $actualHash
        }
        if (!(Get-DqixCheckpointRomMatches $checkpoint $pointerRom)) {
            return New-DqixPreparedStatus 'Invalid' 'Checkpoint ROM identity differs.' $scopePath 2 $pointerRom $data $checkpoint $recordedHash $actualHash
        }
        try {
            $checkpointObject = Get-Content -LiteralPath $checkpoint -Raw | ConvertFrom-Json
            $pathRoot = if ($checkpointObject.PSObject.Properties['DataWorkspace'] -and $checkpointObject.DataWorkspace) { $checkpointObject.DataWorkspace } else { $data }
            $needsRewrite = Get-DqixCheckpointRewriteInfo $checkpointObject $pathRoot $data
        } catch {
            return New-DqixPreparedStatus 'Invalid' $_.Exception.Message $scopePath 2 $pointerRom $data $checkpoint $recordedHash $actualHash
        }
        if ($needsRewrite) {
            return New-DqixPreparedStatus 'Relocatable' 'Checkpoint still contains paths from its previously recorded data root.' $scopePath 2 $pointerRom $pathRoot $checkpoint $data $checkpoint $recordedHash $actualHash @() $true
        }
        return New-DqixPreparedStatus 'Current' 'Pointer resolves within this scope and all hashes match.' $scopePath 2 $pointerRom $data $checkpoint $data $checkpoint $recordedHash $actualHash
    }

    if (!($pointer.PSObject.Properties['DataWorkspace']) -or !$pointer.DataWorkspace -or
        !($pointer.PSObject.Properties['Checkpoint']) -or !$pointer.Checkpoint) {
        return New-DqixPreparedStatus 'Invalid' 'Prepared workspace v1 pointer is missing absolute paths.' $scopePath 1 $pointerRom
    }
    try {
        $oldData = Get-DqixLocalPath $pointer.DataWorkspace
        $oldCheckpoint = Get-DqixLocalPath $pointer.Checkpoint
    } catch {
        return New-DqixPreparedStatus 'Invalid' $_.Exception.Message $scopePath 1 $pointerRom
    }
    if (!(Test-DqixInside $oldCheckpoint $oldData)) {
        return New-DqixPreparedStatus 'Invalid' 'Checkpoint escapes its recorded data workspace.' $scopePath 1 $pointerRom $oldData $oldCheckpoint
    }
    $relativeCheckpoint = Get-DqixPathSuffix $oldCheckpoint $oldData
    if (!$relativeCheckpoint) {
        return New-DqixPreparedStatus 'Invalid' 'Checkpoint path does not identify a file.' $scopePath 1 $pointerRom $oldData $oldCheckpoint
    }
    $oldLeaf = [IO.Path]::GetFileName($oldData.TrimEnd('\'))
    if (!$oldLeaf) {
        return New-DqixPreparedStatus 'Invalid' 'Recorded data workspace has no usable directory name.' $scopePath 1 $pointerRom $oldData $oldCheckpoint
    }
    $candidateData = Join-Path $scopePath $oldLeaf
    $candidateCheckpoint = Join-Path $candidateData $relativeCheckpoint
    $oldExists = Test-Path -LiteralPath $oldData -PathType Container
    $candidateExists = Test-Path -LiteralPath $candidateData -PathType Container

    if ($oldExists -and $candidateExists -and $oldData -ine $candidateData) {
        $status = New-DqixPreparedStatus 'Ambiguous' 'Both the recorded data workspace and the same-named scope candidate exist; resolve manually.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash
        $status.Candidates = @($oldData, $candidateData)
        return $status
    }

    $candidates = @(Get-DqixPreparedCandidate $scopePath $relativeCheckpoint $pointerRom $recordedHash)
    if ($candidates.Count -gt 1) {
        $status = New-DqixPreparedStatus 'Ambiguous' 'More than one data workspace under this scope matches the recorded checkpoint hash and ROM identity.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash
        $status.Candidates = @($candidates | ForEach-Object { $_.DataWorkspace })
        return $status
    }

    if ($oldExists -and (Test-DqixInside $oldData $scopePath)) {
        if (!(Test-Path -LiteralPath $oldCheckpoint -PathType Leaf)) {
            return New-DqixPreparedStatus 'Disconnected' "Recorded checkpoint is missing: $oldCheckpoint" $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash
        }
        $actualHash = (Get-FileHash -LiteralPath $oldCheckpoint -Algorithm SHA256).Hash
        if ($actualHash -ine $recordedHash) {
            return New-DqixPreparedStatus 'Invalid' 'Checkpoint hash differs from the recorded CheckpointSHA256.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash $actualHash
        }
        if (!(Get-DqixCheckpointRomMatches $oldCheckpoint $pointerRom)) {
            return New-DqixPreparedStatus 'Invalid' 'Checkpoint ROM identity differs.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash $actualHash
        }
        try {
            $checkpointObject = Get-Content -LiteralPath $oldCheckpoint -Raw | ConvertFrom-Json
            $needsRewrite = Get-DqixCheckpointRewriteInfo $checkpointObject $oldData $oldData
        } catch {
            return New-DqixPreparedStatus 'Invalid' $_.Exception.Message $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash $actualHash
        }
        if ($needsRewrite) {
            return New-DqixPreparedStatus 'Relocatable' 'Checkpoint paths need rebinding to the in-place data workspace.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash $actualHash @() $true
        }
        return New-DqixPreparedStatus 'Current' 'Legacy v1 pointer resolves in place and all hashes match.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash $actualHash
    }

    if (!$oldExists -and !$candidateExists -and $SourceDataWorkspace) {
        try { $sourceData = Get-DqixLocalPath $SourceDataWorkspace } catch {
            return New-DqixPreparedStatus 'Disconnected' "Reconnect source is invalid: $($_.Exception.Message)" $scopePath 1 $pointerRom $oldData $oldCheckpoint
        }
        if (!(Test-Path -LiteralPath $sourceData -PathType Container)) {
            return New-DqixPreparedStatus 'Disconnected' "Reconnect source data workspace does not exist: $sourceData" $scopePath 1 $pointerRom $oldData $oldCheckpoint
        }
        if (!(Test-DqixInside $sourceData $scopePath)) {
            return New-DqixPreparedStatus 'Disconnected' 'Reconnect source is outside the current ROM scope; a portable pointer cannot contain traversal.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $sourceData (Join-Path $sourceData $relativeCheckpoint)
        }
        $sourceCheckpoint = Join-Path $sourceData $relativeCheckpoint
        if (!(Test-Path -LiteralPath $sourceCheckpoint -PathType Leaf)) {
            return New-DqixPreparedStatus 'Disconnected' "Reconnect source does not contain the same relative checkpoint: $sourceCheckpoint" $scopePath 1 $pointerRom $oldData $oldCheckpoint $sourceData $sourceCheckpoint
        }
        $actualHash = (Get-FileHash -LiteralPath $sourceCheckpoint -Algorithm SHA256).Hash
        if ($actualHash -ine $recordedHash) {
            return New-DqixPreparedStatus 'Invalid' 'Reconnect source checkpoint hash differs from the recorded hash.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $sourceData $sourceCheckpoint $recordedHash $actualHash
        }
        if (!(Get-DqixCheckpointRomMatches $sourceCheckpoint $pointerRom)) {
            return New-DqixPreparedStatus 'Invalid' 'Reconnect source checkpoint ROM identity differs.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $sourceData $sourceCheckpoint $recordedHash $actualHash
        }
        try {
            $checkpointObject = Get-Content -LiteralPath $sourceCheckpoint -Raw | ConvertFrom-Json
            $pathRoot = if ($checkpointObject.PSObject.Properties['DataWorkspace'] -and $checkpointObject.DataWorkspace) { $checkpointObject.DataWorkspace } else { $sourceData }
            $needsRewrite = Get-DqixCheckpointRewriteInfo $checkpointObject $pathRoot $sourceData
        } catch {
            return New-DqixPreparedStatus 'Invalid' $_.Exception.Message $scopePath 1 $pointerRom $oldData $oldCheckpoint $sourceData $sourceCheckpoint $recordedHash $actualHash
        }
        return New-DqixPreparedStatus 'Relocatable' 'Explicit reconnect source matches ROM identity and the recorded checkpoint hash.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $sourceData $sourceCheckpoint $recordedHash $actualHash @() $true
    }

    if (!$oldExists -and !$candidateExists) {
        return New-DqixPreparedStatus 'Disconnected' "Prepared data workspace is no longer under this scope. Use Repair-DqixPreparedWorkspace -SourceDataWorkspace to reconnect a matching under-scope copy." $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash
    }

    if (!$oldExists -and $candidateExists) {
        if (!(Test-Path -LiteralPath $candidateCheckpoint -PathType Leaf)) {
            return New-DqixPreparedStatus 'Disconnected' "Candidate checkpoint is missing: $candidateCheckpoint" $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash
        }
        $actualHash = (Get-FileHash -LiteralPath $candidateCheckpoint -Algorithm SHA256).Hash
        if ($actualHash -ine $recordedHash) {
            return New-DqixPreparedStatus 'Invalid' 'Candidate checkpoint hash differs from the recorded CheckpointSHA256.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash $actualHash
        }
        if (!(Get-DqixCheckpointRomMatches $candidateCheckpoint $pointerRom)) {
            return New-DqixPreparedStatus 'Invalid' 'Candidate checkpoint ROM identity differs.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash $actualHash
        }
        try {
            $checkpointObject = Get-Content -LiteralPath $candidateCheckpoint -Raw | ConvertFrom-Json
            $stateRoot = if ($checkpointObject.PSObject.Properties['DataWorkspace'] -and $checkpointObject.DataWorkspace) { $checkpointObject.DataWorkspace } else { $oldData }
            $needsRewrite = Get-DqixCheckpointRewriteInfo $checkpointObject $stateRoot $candidateData
        } catch {
            return New-DqixPreparedStatus 'Invalid' $_.Exception.Message $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash $actualHash
        }
        return New-DqixPreparedStatus 'Relocatable' 'The same-named data workspace exists under this scope and still matches the recorded hash.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash $actualHash @() $needsRewrite
    }

    if ($oldExists) {
        return New-DqixPreparedStatus 'Disconnected' 'Recorded prepared data exists outside the current scope; a portable pointer cannot contain traversal.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash
    }
    return New-DqixPreparedStatus 'Disconnected' 'Prepared data cannot be located.' $scopePath 1 $pointerRom $oldData $oldCheckpoint $candidateData $candidateCheckpoint $recordedHash
}

function Write-DqixAtomicText {
    param([string]$Path, [string]$Text)
    $directory = [IO.Path]::GetDirectoryName($Path)
    $temp = Join-Path $directory ([IO.Path]::GetFileName($Path) + '.' + [guid]::NewGuid().ToString('N') + '.tmp')
    $encoding = New-Object Text.UTF8Encoding($false)
    $bytes = $encoding.GetBytes($Text)
    $stream = $null
    try {
        $stream = [IO.File]::Open($temp, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
        $stream.Dispose()
        $stream = $null
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            [IO.File]::Replace($temp, $Path, [NullString]::Value)
        } else {
            [IO.File]::Move($temp, $Path)
        }
    } catch {
        if ($null -ne $stream) { $stream.Dispose() }
        if (Test-Path -LiteralPath $temp) { [IO.File]::Delete($temp) }
        throw
    }
}

function New-DqixRepairBackup {
    param([string]$Path)
    $suffix = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $backup = $Path + '.bak-' + $suffix
    if (Test-Path -LiteralPath $backup) { throw "Backup destination already exists: $backup" }
    [IO.File]::Copy($Path, $backup, $false)
    $sourceHash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    $backupHash = (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash
    if ($sourceHash -ine $backupHash -or (Get-Item -LiteralPath $backup).Length -ne (Get-Item -LiteralPath $Path).Length) {
        throw "Backup verification failed; original retained: $backup"
    }
    return $backup
}

function Restore-DqixRepairBackup {
    param([string]$Backup, [string]$Target)
    $directory = [IO.Path]::GetDirectoryName($Target)
    $temp = Join-Path $directory ([IO.Path]::GetFileName($Target) + '.' + [guid]::NewGuid().ToString('N') + '.restore.tmp')
    $stream = $null
    try {
        [IO.File]::Copy($Backup, $temp, $false)
        $stream = [IO.File]::Open($temp, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $stream.Flush($true)
        $stream.Dispose()
        $stream = $null
        [IO.File]::Replace($temp, $Target, [NullString]::Value)
    } catch {
        if ($null -ne $stream) { $stream.Dispose() }
        if (Test-Path -LiteralPath $temp) { [IO.File]::Delete($temp) }
        throw
    }
    if ((Get-FileHash -LiteralPath $Target -Algorithm SHA256).Hash -ine (Get-FileHash -LiteralPath $Backup -Algorithm SHA256).Hash) {
        throw "Restored file differs from retained backup: $Target"
    }
}

function Repair-DqixPreparedWorkspace {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Workspace,
        [string]$Scope,
        [string]$RomSHA256,
        [string]$SourceDataWorkspace,
        [switch]$Apply
    )
    $status = Get-DqixPreparedWorkspaceStatus -Workspace $Workspace -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace
    $status.Workspace = Get-DqixLocalPath $Workspace
    if (!$Apply -or $status.Status -eq 'Current') { return $status }
    if ($status.Status -ne 'Relocatable') {
        $status.Error = "Refusing to write from status $($status.Status): $($status.Reason)"
        return $status
    }
    $scopePath = $status.Scope
    $pointerPath = Join-Path $scopePath 'prepared-workspace.json'
    $newData = $status.ProposedDataWorkspace
    $workingCheckpoint = $status.ProposedCheckpoint
    if (!(Test-Path -LiteralPath $newData -PathType Container)) {
        $status.Status = 'Disconnected'
        $status.Error = "Proposed data workspace is missing: $newData"
        return $status
    }
    if (!(Test-Path -LiteralPath $workingCheckpoint -PathType Leaf)) {
        $status.Status = 'Disconnected'
        $status.Error = "Proposed checkpoint is missing: $workingCheckpoint"
        return $status
    }
    $actual = (Get-FileHash -LiteralPath $workingCheckpoint -Algorithm SHA256).Hash
    if ($actual -ine $status.RecordedCheckpointSHA256) {
        $status.Status = 'Invalid'
        $status.ActualCheckpointSHA256 = $actual
        $status.Error = 'Checkpoint changed before apply; the recorded hash no longer matches.'
        return $status
    }
    $pointer = Get-Content -LiteralPath $pointerPath -Raw | ConvertFrom-Json
    if ($pointer.SchemaVersion -notin @(1, 2)) {
        $status.Error = 'Only v1/v2 pointers can be relocated.'
        return $status
    }
    $backups = @()
    $checkpointBackup = $null
    $pointerBackup = $null
    $checkpointWritten = $false
    $pointerWritten = $false
    try {
        $pointerBackup = New-DqixRepairBackup $pointerPath
        $backups += $pointerBackup
        $checkpointBackup = New-DqixRepairBackup $workingCheckpoint
        $backups += $checkpointBackup

        $checkpointObject = Get-Content -LiteralPath $workingCheckpoint -Raw | ConvertFrom-Json
        $oldRoot = if ($status.OldDataWorkspace) { $status.OldDataWorkspace } else { $newData }
        $checkpointJson = Get-DqixRelocatedCheckpointJson $checkpointObject $oldRoot $newData
        Write-DqixAtomicText $workingCheckpoint $checkpointJson
        $checkpointWritten = $true
        $newCheckpointHash = (Get-FileHash -LiteralPath $workingCheckpoint -Algorithm SHA256).Hash

        $scopeFull = Get-DqixLocalPath $scopePath
        $dataFull = Get-DqixLocalPath $newData
        $dataRelative = Get-DqixPathSuffix $dataFull $scopeFull
        $checkpointRelative = Get-DqixPathSuffix $workingCheckpoint $dataFull
        if (!(Test-DqixSafeRelativePath $dataRelative) -or !(Test-DqixSafeRelativePath $checkpointRelative)) {
            throw 'Relocated paths are not representable as portable relative paths.'
        }
        $newPointer = [ordered]@{
            SchemaVersion = 2
            Kind = 'dqix-prepared-workspace'
            RomSHA256 = $pointer.RomSHA256
            Fingerprint = $(if ($pointer.PSObject.Properties['Fingerprint']) { $pointer.Fingerprint } else { $null })
            DataWorkspaceRelative = $dataRelative
            CheckpointRelative = $checkpointRelative
            CheckpointSHA256 = $newCheckpointHash
        }
        Write-DqixAtomicText $pointerPath ($newPointer | ConvertTo-Json -Depth 10)
        $pointerWritten = $true

        $newStatus = Get-DqixPreparedWorkspaceStatus -Workspace $status.Workspace -Scope $scopePath -RomSHA256 $status.RomSHA256
        if ($newStatus.Status -ne 'Current') {
            throw "Post-write verification returned $($newStatus.Status): $($newStatus.Reason)"
        }
        $newStatus.Applied = $true
        $newStatus.Writes = @($pointerPath, $workingCheckpoint)
        $newStatus.Backups = @($backups)
        return $newStatus
    } catch {
        $failure = $_.Exception.Message
        $rollback = @()
        if ($pointerWritten) {
            try { Restore-DqixRepairBackup $pointerBackup $pointerPath; $rollback += "pointer restored from $pointerBackup" }
            catch { $rollback += "pointer rollback failed: $($_.Exception.Message)" }
        }
        if ($checkpointWritten) {
            try { Restore-DqixRepairBackup $checkpointBackup $workingCheckpoint; $rollback += "checkpoint restored from $checkpointBackup" }
            catch { $rollback += "checkpoint rollback failed: $($_.Exception.Message)" }
        }
        $status.Error = $failure
        if ($rollback.Count) { $status.Error += ' Rollback: ' + ($rollback -join '; ') }
        $status.Backups = @($backups)
        return $status
    }
}

function Invoke-DqixRepairCli {
    param([string]$Workspace, [string]$Scope, [string]$RomSHA256, [string]$SourceDataWorkspace, [switch]$Apply)
    if (!$Workspace) { throw 'The -Workspace parameter is required.' }
    $result = Repair-DqixPreparedWorkspace @PSBoundParameters
    $result | ConvertTo-Json -Depth 8
    Write-Host ("Status: {0}{1}" -f $result.Status, $(if ($result.Applied) { ' (applied)' } else { '' }))
    if ($result.Error) { Write-Error $result.Error -ErrorAction Continue; exit 2 }
    if ($result.Status -in @('Current', 'Relocatable')) { exit 0 }
    exit 1
}

if ($MyInvocation.InvocationName -ne '.') {
    Invoke-DqixRepairCli -Workspace $Workspace -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace -Apply:$Apply
}
