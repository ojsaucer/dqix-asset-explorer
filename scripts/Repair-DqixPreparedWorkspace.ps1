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
    [switch]$Apply,
    [switch]$Recover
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
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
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

function Get-DqixMapIndexFiles {
    param([string]$DataWorkspace)
    return @(
        (Join-Path $DataWorkspace 'TEXTURE_MAPS\obg-sources.csv'),
        (Join-Path $DataWorkspace 'TEXTURE_LIBRARY\obg-sources.csv')
    ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }
}

function Get-DqixMapInputEntry {
    param($Inputs)
    if ($null -eq $Inputs) { return $null }
    foreach ($property in $Inputs.PSObject.Properties) {
        if ([IO.Path]::GetFileName([string]$property.Name) -ieq 'obg-sources.csv') { return $property }
    }
    return $null
}

function Read-DqixRepairObgLayout([byte[]]$Bytes) {
    # Keep planning independent of the viewer's Add-Type assembly. Hashing and
    # layout validation both consume this same immutable byte snapshot.
    if ($Bytes.Length -lt 8 -or $Bytes[0] -eq 0 -or $Bytes[1] -eq 0 -or $Bytes[2] -ne 0) { throw 'Invalid OBG header/dimensions/mode.' }
    $count = [BitConverter]::ToUInt32($Bytes, 4)
    if ($count -lt 1 -or $count -gt 1024) { throw 'Invalid OBG tile count.' }
    $screen = 40 + 32 * [int]$count
    $entries = [int]$Bytes[0] * [int]$Bytes[1]
    if ($Bytes.Length -ne $screen + 2 * $entries) { throw 'OBG length does not match its exact native layout.' }
    for ($i = 0; $i -lt $entries; $i++) {
        $entry = [BitConverter]::ToUInt16($Bytes, $screen + 2 * $i)
        if (($entry -band 0xf000) -ne 0 -or ($entry -band 0x03ff) -ge $count) { throw 'Invalid OBG palette bank/tile reference.' }
    }
    return [pscustomobject]@{ WidthTiles = [int]$Bytes[0]; HeightTiles = [int]$Bytes[1]; TileCount = [int]$count; PaletteOffset = 8; PixelOffset = 40; ScreenOffset = $screen }
}

function Get-DqixMapRewritePlan {
    param([string]$DataWorkspace, [string]$OldRoot, [string]$CheckpointPath, [string]$Scope)
    $result = [ordered]@{
        Status = 'NotApplicable'
        Reason = 'No map source index is present.'
        Rows = 0
        ChangedRows = 0
        Files = @()
        DependentFiles = @()
        ChangedFiles = @()
        ContentSHA256 = $null
        Bytes = 0
        Content = $null
    }
    $data = Get-DqixLocalPath $DataWorkspace
    # The service's selected checkpoint is authoritative, including custom
    # safe paths. Never silently fall back to an unrelated default checkpoint.
    $checkpointPath = if ($CheckpointPath) { Get-DqixLocalPath $CheckpointPath } else { Join-Path $data 'checkpoint\viewer-checkpoint.json' }
    if (!(Test-DqixInside $checkpointPath $data)) { throw 'Map checkpoint escapes the selected data workspace.' }
    $checkpointRelative = Get-DqixPathSuffix $checkpointPath $data
    $files = @(Get-DqixMapIndexFiles $data)
    if ($files.Count -eq 0) {
        if (Test-Path -LiteralPath $checkpointPath -PathType Leaf) {
            try {
                $checkpointObject = Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
                $manifestEntries = @(if ($checkpointObject.PSObject.Properties['Manifests']) { $checkpointObject.Manifests | Where-Object { [string]$_.Name -ieq 'obg-sources.csv' } })
                $inputEntry = if ($checkpointObject.PSObject.Properties['Inputs']) { Get-DqixMapInputEntry $checkpointObject.Inputs } else { $null }
                if ($manifestEntries.Count -gt 0 -or $null -ne $inputEntry) {
                    $result.Status = 'Invalid'
                    $result.Reason = 'The checkpoint records a map index but both map index copies are missing; partial map repair is refused.'
                    return [pscustomobject]$result
                }
            } catch {
                $result.Status = 'Invalid'
                $result.Reason = "Checkpoint map-index state could not be read: $($_.Exception.Message)"
                return [pscustomobject]$result
            }
        }
        return [pscustomobject]$result
    }
    if ($files.Count -ne 2) {
        $result.Status = 'Invalid'
        $result.Reason = 'Both TEXTURE_MAPS and TEXTURE_LIBRARY obg-sources.csv copies must exist; partial map repair is refused.'
        $result.Files = @($files)
        return [pscustomobject]$result
    }
    $sourceIndex = $files[0]
    $firstHash = (Get-FileHash -LiteralPath $sourceIndex -Algorithm SHA256).Hash
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $firstHash) {
            $result.Status = 'Invalid'
            $result.Reason = 'The map index copies differ before repair.'
            $result.Files = @($files)
            return [pscustomobject]$result
        }
    }
    if (!(Test-Path -LiteralPath $checkpointPath -PathType Leaf)) {
        $result.Status = 'Invalid'; $result.Reason = 'Required map checkpoint is missing.'
        return [pscustomobject]$result
    }
    if (Test-Path -LiteralPath $checkpointPath -PathType Leaf) {
        $checkpointObject = Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $manifestEntries = @($checkpointObject.Manifests | Where-Object { [string]$_.Name -ieq 'obg-sources.csv' })
        if ($manifestEntries.Count -ne 1) {
            $result.Status = 'Invalid'
            $result.Reason = 'The checkpoint does not record the map index manifest hash.'
            $result.Files = @($files)
            return [pscustomobject]$result
        }
        if ([string]$manifestEntries[0].SHA256 -ine $firstHash) {
            $result.Status = 'Invalid'
            $result.Reason = 'The checkpoint map manifest hash differs from the current map index bytes.'
            $result.Files = @($files)
            return [pscustomobject]$result
        }
        $inputEntry = Get-DqixMapInputEntry $checkpointObject.Inputs
        if ($null -eq $inputEntry -or [string]$inputEntry.Value -ine $firstHash) {
            $result.Status = 'Invalid'
            $result.Reason = 'The checkpoint map Inputs hash differs from the current map index bytes.'
            $result.Files = @($files)
            return [pscustomobject]$result
        }
    }
    foreach ($receiptName in @('stage-maps.json', 'stage-library.json')) {
        $receiptPath = Join-Path $data $receiptName
        if (!(Test-Path -LiteralPath $receiptPath -PathType Leaf)) {
            $result.Status = 'Invalid'; $result.Reason = "Required map dependency receipt is missing: $receiptName"
            return [pscustomobject]$result
        }
        $receipt = Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $entries = @($receipt.Files | Where-Object { [IO.Path]::GetFileName([string]$_.Path) -ieq 'obg-sources.csv' })
        if ($entries.Count -ne 1 -or [string]$entries[0].SHA256 -ine $firstHash) {
            $result.Status = 'Invalid'
            $result.Reason = "The $receiptName map hash differs from the current map index bytes."
            $result.Files = @($files)
            return [pscustomobject]$result
        }
    }
    $checkpointReceiptPath = Join-Path $data 'stage-checkpoint.json'
    if (!(Test-Path -LiteralPath $checkpointReceiptPath -PathType Leaf)) {
        $result.Status = 'Invalid'; $result.Reason = 'Required stage-checkpoint.json receipt is missing.'
        return [pscustomobject]$result
    }
    $checkpointReceipt = Get-Content -LiteralPath $checkpointReceiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $checkpointEntries = @($checkpointReceipt.Files | Where-Object { [string]$_.Path -ieq $checkpointRelative })
    if ($checkpointEntries.Count -ne 1 -or $checkpointEntries[0].SHA256 -ine (Get-FileHash -LiteralPath $checkpointPath -Algorithm SHA256).Hash -or
        [long]$checkpointEntries[0].Bytes -ne (Get-Item -LiteralPath $checkpointPath).Length) {
        $result.Status = 'Invalid'; $result.Reason = 'stage-checkpoint.json does not bind the current checkpoint bytes.'
        return [pscustomobject]$result
    }
    $rows = @(Import-Csv -LiteralPath $sourceIndex)
    if ($rows.Count -eq 0) {
        $result.Status = 'Invalid'
        $result.Reason = 'The map source index is empty.'
        $result.Files = @($files)
        return [pscustomobject]$result
    }
    $rewritten = [Collections.Generic.List[object]]::new()
    if ($rows.Count -ne 268) {
        $result.Status = 'Invalid'; $result.Reason = 'Map inventory must contain exactly 268 rows.'
        return [pscustomobject]$result
    }
    $sources = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $originalIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $sourcePaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $changed = 0
    foreach ($row in $rows) {
        if ([string]::IsNullOrWhiteSpace($row.Source) -or !$sources.Add($row.Source)) {
            $result.Status = 'Invalid'; $result.Reason = 'Map inventory contains missing or duplicate Source identities.'
            return [pscustomobject]$result
        }
        foreach ($identity in @('Id', 'OriginalId')) {
            if ($row.PSObject.Properties[$identity]) {
                $added = if ($identity -eq 'Id') { $ids.Add($row.$identity) } else { $originalIds.Add($row.$identity) }
                if ([string]::IsNullOrWhiteSpace($row.$identity) -or !$added) {
                    $result.Status = 'Invalid'; $result.Reason = "Map inventory contains missing or duplicate $identity identities."
                    return [pscustomobject]$result
                }
            }
        }
        $value = [string]$row.SourcePath
        if ([string]::IsNullOrWhiteSpace($value)) {
            $result.Status = 'Invalid'
            $result.Reason = "Map row has no SourcePath: $($row.Source)"
            $result.Files = @($files)
            return [pscustomobject]$result
        }
        $target = $null
        $relative = $null
        if ([IO.Path]::IsPathRooted($value)) {
            $full = Get-DqixLocalPath $value
            if ($OldRoot -and (Test-DqixInside $full $OldRoot)) {
                $suffix = Get-DqixPathSuffix $full $OldRoot
                if (!$suffix) {
                    $result.Status = 'Invalid'
                    $result.Reason = "Legacy map source does not identify a file: $value"
                    $result.Files = @($files)
                    return [pscustomobject]$result
                }
                $target = Get-DqixLocalPath (Join-Path $data $suffix)
                $relative = Get-DqixSafeRelativePath $target $data 'OBG SourcePath'
                $changed++
            } elseif (Test-DqixInside $full $data) {
                $target = $full
                $relative = Get-DqixSafeRelativePath $target $data 'OBG SourcePath'
                $changed++
            } else {
                $result.Status = 'Invalid'
                $result.Reason = "Legacy absolute map source is outside the old and new prepared data workspace: $value"
                $result.Files = @($files)
                return [pscustomobject]$result
            }
        } else {
            if (!(Test-DqixSafeRelativePath $value)) {
                $result.Status = 'Invalid'
                $result.Reason = "Map SourcePath is not a safe relative path: $value"
                $result.Files = @($files)
                return [pscustomobject]$result
            }
            $target = Resolve-DqixSafeRelativePath $data $value 'OBG SourcePath'
            $relative = $value
        }
        if (!(Test-Path -LiteralPath $target -PathType Leaf)) {
            $result.Status = 'Invalid'
            $result.Reason = "Map source is missing after relocation: $relative"
            $result.Files = @($files)
            return [pscustomobject]$result
        }
        if (!$sourcePaths.Add([IO.Path]::GetFullPath($target))) {
            $result.Status = 'Invalid'; $result.Reason = 'Map inventory aliases multiple identities to the same source file.'
            return [pscustomobject]$result
        }
        $sourceBytes = [IO.File]::ReadAllBytes((Get-DqixLocalPath $target))
        if ((Get-DqixRepairBytesHash $sourceBytes) -ine $row.SourceSHA256) {
            $result.Status = 'Invalid'
            $result.Reason = "Map source hash differs after relocation: $relative"
            $result.Files = @($files)
            return [pscustomobject]$result
        }
        try {
            $native = Read-DqixRepairObgLayout $sourceBytes
            if ($native.WidthTiles * 8 -ne [int]$row.Width -or $native.HeightTiles * 8 -ne [int]$row.Height -or $native.TileCount -ne [int]$row.TileCount) { throw 'Map native dimensions/count differ.' }
            foreach ($field in @('PaletteOffset', 'PixelOffset', 'ScreenOffset')) {
                if ($row.PSObject.Properties[$field] -and [int]$row.$field -ne $native.$field) { throw 'Map native offsets differ.' }
            }
        } catch {
            $result.Status = 'Invalid'; $result.Reason = "Map native layout is invalid: $($_.Exception.Message)"
            return [pscustomobject]$result
        }
        $copy = [ordered]@{}
        foreach ($property in $row.PSObject.Properties) { $copy[$property.Name] = $property.Value }
        $copy['SourcePath'] = $relative
        $rewritten.Add([pscustomobject]$copy)
    }
    $text = (($rewritten | ConvertTo-Csv -NoTypeInformation) -join "`r`n") + "`r`n"
    $encoding = New-Object Text.UTF8Encoding($true)
    $bytes = $encoding.GetBytes($text)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '') }
    finally { $sha.Dispose() }
    $scopePath = if ($Scope) { Get-DqixLocalPath $Scope } else { Split-Path $data -Parent }
    for ($ancestor = $scopePath; !$Scope -and $ancestor; $ancestor = [IO.Path]::GetDirectoryName($ancestor)) {
        if (Test-Path -LiteralPath (Join-Path $ancestor 'rom-identity.json') -PathType Leaf) { $scopePath = $ancestor; break }
    }
    $dependents = @(
        $checkpointPath,
        (Join-Path $data 'stage-maps.json'),
        (Join-Path $data 'stage-library.json'),
        (Join-Path $data 'stage-checkpoint.json'),
        (Join-Path $scopePath 'prepared-workspace.json')
    ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }
    $result.Status = if ($changed -gt 0) { 'Rewrite' } else { 'Current' }
    $result.Reason = if ($changed -gt 0) { "Rewrite $changed legacy absolute map source paths to workspace-relative paths." } else { 'Map source paths are already workspace-relative and hash-bound.' }
    $result.Rows = $rows.Count
    $result.ChangedRows = $changed
    $result.Files = @($files)
    $result.DependentFiles = @($dependents)
    $result.ChangedFiles = @(@($files) + @($dependents))
    $result.ContentSHA256 = $hash
    $result.Bytes = $bytes.Length
    $result.Content = $bytes
    return [pscustomobject]$result
}

function Get-DqixRelocatedCheckpointJson {
    param($Checkpoint, [string]$OldRoot, [string]$NewRoot, [string]$MapSHA256 = $null)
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
                        $value = $input.Value
                        if ($MapSHA256 -and ([IO.Path]::GetFileName($name) -ieq 'obg-sources.csv')) { $value = $MapSHA256 }
                        $inputs[$name] = $value
                    }
                    $result[$property.Name] = [pscustomobject]$inputs
                } else {
                    $result[$property.Name] = $property.Value
                }
            }
            'Manifests' {
                $items = @()
                foreach ($entry in @($property.Value)) {
                    $copy = [ordered]@{}
                    foreach ($field in $entry.PSObject.Properties) { $copy[$field.Name] = $field.Value }
                    if ($MapSHA256 -and [string]$copy['Name'] -ieq 'obg-sources.csv') { $copy['SHA256'] = $MapSHA256 }
                    $items += [pscustomobject]$copy
                }
                $result[$property.Name] = @($items)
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
            ((Test-Path -LiteralPath (Join-Path $_.FullName 'prepared-workspace.json') -PathType Leaf) -or
             (Test-Path -LiteralPath (Join-Path $_.FullName 'repair.recovery.json')))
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
    if ((Test-Path -LiteralPath (Join-Path $scopePath 'repair.recovery.json')) -and
        (!(Get-Variable DqixRepairVerifyingScope -Scope Script -ErrorAction SilentlyContinue) -or $script:DqixRepairVerifyingScope -ine $scopePath)) {
        return New-DqixPreparedStatus 'RecoveryRequired' 'An interrupted repair requires explicit -Recover planning and -Recover -Apply rollback.' $scopePath
    }
    $pointerPath = Join-Path $scopePath 'prepared-workspace.json'
    if (!(Test-Path -LiteralPath $pointerPath -PathType Leaf)) {
        return New-DqixPreparedStatus 'Invalid' "No prepared-workspace.json pointer exists in $scopePath." $scopePath
    }
    $null = Get-DqixLocalPath $pointerPath
    try { $pointer = Get-Content -LiteralPath $pointerPath -Raw -Encoding UTF8 | ConvertFrom-Json }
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
    try { $identity = Get-Content -LiteralPath $identityPath -Raw -Encoding UTF8 | ConvertFrom-Json }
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
            $checkpointObject = Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8 | ConvertFrom-Json
            $pathRoot = if ($checkpointObject.PSObject.Properties['DataWorkspace'] -and $checkpointObject.DataWorkspace) { $checkpointObject.DataWorkspace } else { $data }
            $needsRewrite = Get-DqixCheckpointRewriteInfo $checkpointObject $pathRoot $data
            if (!$needsRewrite) {
                $mapCheck = Get-DqixMapRewritePlan $data $pathRoot $checkpoint $scopePath
                if ($mapCheck.Status -eq 'Invalid') {
                    return New-DqixPreparedStatus 'Invalid' $mapCheck.Reason $scopePath 2 $pointerRom $data $checkpoint $recordedHash $actualHash
                }
                if ($mapCheck.Status -eq 'Rewrite') { $needsRewrite = $true }
            }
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
            $checkpointObject = Get-Content -LiteralPath $oldCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
            $needsRewrite = Get-DqixCheckpointRewriteInfo $checkpointObject $oldData $oldData
            $mapCheck = Get-DqixMapRewritePlan $oldData $oldData $oldCheckpoint $scopePath
            if ($mapCheck.Status -eq 'Invalid') {
                return New-DqixPreparedStatus 'Invalid' $mapCheck.Reason $scopePath 1 $pointerRom $oldData $oldCheckpoint $oldData $oldCheckpoint $recordedHash $actualHash
            }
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
            $checkpointObject = Get-Content -LiteralPath $sourceCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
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
            $checkpointObject = Get-Content -LiteralPath $candidateCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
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

function Write-DqixAtomicBytes {
    param([string]$Path, [byte[]]$Bytes)
    $directory = [IO.Path]::GetDirectoryName($Path)
    $temp = Join-Path $directory ([IO.Path]::GetFileName($Path) + '.' + [guid]::NewGuid().ToString('N') + '.tmp')
    $stream = $null
    try {
        $stream = [IO.File]::Open($temp, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        $stream.Write($Bytes, 0, $Bytes.Length)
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

function Update-DqixStageReceipt {
    param([string]$Path, [string]$RelativePath, [string]$SHA256, [long]$Bytes, [switch]$PlanOnly)
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    $receipt = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    $found = $false
    foreach ($file in @($receipt.Files)) {
        if ([string]$file.Path -ieq $RelativePath) {
            $file.SHA256 = $SHA256
            $file.Bytes = $Bytes
            $found = $true
        }
    }
    if (!$found) { throw "Stage receipt does not record the changed file: $Path ($RelativePath)" }
    if ($PlanOnly) { return ($receipt | ConvertTo-Json -Depth 8) }
    Write-DqixAtomicText $Path ($receipt | ConvertTo-Json -Depth 8)
    return $true
}

function New-DqixRepairBackup {
    param([string]$Path, [string]$BackupDirectory)
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $Path = Get-DqixLocalPath $Path
    $backupRoot = Get-DqixLocalPath $BackupDirectory
    $backup = Get-DqixLocalPath (Join-Path $backupRoot ([IO.Path]::GetFileName($Path) + '.bak-' + $suffix))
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
    # Recovery must not require more filename headroom than the original write.
    $temp = Join-Path $directory ('.dqix-restore-' + [guid]::NewGuid().ToString('N') + '.tmp')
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

function Get-DqixRepairBytesHash([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Get-DqixRecoveryEntries([string]$Scope, [string]$RomSHA256) {
    $scopeFull = Get-DqixLocalPath $Scope
    $journalPath = Get-DqixLocalPath (Join-Path $scopeFull 'repair.recovery.json')
    $journal = Get-Content -LiteralPath $journalPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $identity = Get-Content -LiteralPath (Get-DqixLocalPath (Join-Path $scopeFull 'rom-identity.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
    $scopeName = [IO.Path]::GetFileName($scopeFull)
    if ($journal.SchemaVersion -ne 1 -or $journal.Kind -cne 'dqix-repair-recovery' -or
        $journal.RomSHA256 -notmatch '^[a-f0-9]{64}$' -or
        $identity.SchemaVersion -ne 1 -or $identity.Kind -cne 'dqix-rom-scope' -or
        $identity.RomSHA256 -cne $journal.RomSHA256 -or
        ($RomSHA256 -and $RomSHA256 -cne $journal.RomSHA256) -or
        $scopeName -notmatch '^(?:[a-f0-9]{16}|[a-f0-9]{64})$' -or !$journal.RomSHA256.StartsWith($scopeName)) {
        throw 'Recovery ROM/schema identity differs.'
    }
    $data = Resolve-DqixSafeRelativePath $scopeFull $journal.DataRelative 'recovery data'
    $checkpoint = Resolve-DqixSafeRelativePath $data $journal.CheckpointRelative 'recovery checkpoint'
    if ($journal.BackupDirectoryRelative -notmatch '^\.dqix-repair-backups\\[a-f0-9]{12}$') { throw 'Unexpected recovery backup directory.' }
    $backupRoot = Resolve-DqixSafeRelativePath $scopeFull $journal.BackupDirectoryRelative 'recovery backup directory'
    $allowed = @('prepared-workspace.json', (Get-DqixPathSuffix $checkpoint $scopeFull))
    foreach ($suffix in @('TEXTURE_MAPS\obg-sources.csv', 'TEXTURE_LIBRARY\obg-sources.csv', 'stage-maps.json', 'stage-library.json', 'stage-checkpoint.json')) {
        $allowed += Get-DqixPathSuffix (Join-Path $data $suffix) $scopeFull
    }
    if (@($journal.Files).Count -lt 2 -or @($journal.Files).Count -gt 7) { throw 'Invalid recovery target count.' }
    $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $entries = @()
    foreach ($file in @($journal.Files)) {
        $target = Resolve-DqixSafeRelativePath $scopeFull $file.Target 'recovery target'
        $backup = Resolve-DqixSafeRelativePath $scopeFull $file.Backup 'recovery original'
        $replacement = Resolve-DqixSafeRelativePath $scopeFull $file.Replacement 'recovery replacement'
        if ($allowed -inotcontains $file.Target -or !(Test-DqixInside $backup $backupRoot) -or !(Test-DqixInside $replacement $backupRoot)) { throw 'Recovery path is outside its allowlist.' }
        foreach ($path in @($target, $backup, $replacement)) {
            if (!$paths.Add($path)) { throw 'Duplicate or overlapping recovery path.' }
        }
        foreach ($pair in @(@($backup, $file.OriginalSHA256, $file.OriginalBytes), @($replacement, $file.ReplacementSHA256, $file.ReplacementBytes))) {
            if ($pair[1] -notmatch '^[a-fA-F0-9]{64}$' -or !(Test-Path -LiteralPath $pair[0] -PathType Leaf) -or
                (Get-FileHash -LiteralPath $pair[0] -Algorithm SHA256).Hash -ine $pair[1] -or (Get-Item -LiteralPath $pair[0]).Length -ne [long]$pair[2]) { throw 'Recovery retained bytes changed.' }
        }
        if (!(Test-Path -LiteralPath $target -PathType Leaf)) { throw 'Recovery target is missing.' }
        $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        if ($hash -ine $file.OriginalSHA256 -and $hash -ine $file.ReplacementSHA256) { throw 'Recovery target has unexpected third-state bytes; refusing all writes.' }
        $entries += [pscustomobject]@{ Target = $target; Backup = $backup; Replacement = $replacement; OriginalSHA256 = $file.OriginalSHA256; ReplacementSHA256 = $file.ReplacementSHA256 }
    }
    $pointerEntry = @($entries | Where-Object Target -eq (Join-Path $scopeFull 'prepared-workspace.json'))
    $checkpointEntry = @($entries | Where-Object Target -eq $checkpoint)
    if ($pointerEntry.Count -ne 1 -or $checkpointEntry.Count -ne 1) { throw 'Recovery lacks the pointer/checkpoint pair.' }
    $oldPointer = Get-Content -LiteralPath $pointerEntry[0].Backup -Raw -Encoding UTF8 | ConvertFrom-Json
    $oldCheckpoint = Get-Content -LiteralPath $checkpointEntry[0].Backup -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($oldPointer.Kind -cne 'dqix-prepared-workspace' -or $oldPointer.RomSHA256 -cne $journal.RomSHA256 -or $oldPointer.CheckpointSHA256 -ine $checkpointEntry[0].OriginalSHA256) { throw 'Recovery originals do not bind the checkpoint.' }
    $originalCheckpointRelative = if ($oldPointer.SchemaVersion -eq 1) { Get-DqixPathSuffix $oldPointer.Checkpoint $oldPointer.DataWorkspace } elseif ($oldPointer.SchemaVersion -eq 2) { $oldPointer.CheckpointRelative } else { throw 'Unsupported original pointer schema.' }
    if ($originalCheckpointRelative -ine $journal.CheckpointRelative) { throw 'Recovery checkpoint path is not bound to the original pointer.' }
    $oldRoot = [string]$oldCheckpoint.DataWorkspace
    $mapEntries = @($entries | Where-Object { [IO.Path]::GetFileName($_.Target) -ieq 'obg-sources.csv' })
    $mapHash = $null
    if ($mapEntries.Count -notin @(0, 2)) { throw 'Recovery must contain both map indexes or neither.' }
    $expectedTargets = @((Join-Path $scopeFull 'prepared-workspace.json'), $checkpoint)
    $originalMapManifest = @($oldCheckpoint.Manifests | Where-Object { $_.Name -ieq 'obg-sources.csv' })
    if ($originalMapManifest.Count -gt 0) {
        # Map-bearing prepared workspaces have a complete receipt chain. Derive
        # completeness from the original checkpoint, not the editable entry list.
        $expectedTargets += Join-Path $data 'stage-checkpoint.json'
        if ($mapEntries.Count -eq 2) {
            $expectedTargets += @((Join-Path $data 'TEXTURE_MAPS\obg-sources.csv'), (Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv'), (Join-Path $data 'stage-maps.json'), (Join-Path $data 'stage-library.json'))
        } else {
            foreach ($mapPath in @((Join-Path $data 'TEXTURE_MAPS\obg-sources.csv'), (Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv'))) {
                if ((Get-FileHash -LiteralPath (Get-DqixLocalPath $mapPath) -Algorithm SHA256).Hash -ine $originalMapManifest[0].SHA256) { throw 'Recovery omits changed map indexes.' }
            }
        }
    } elseif (Test-Path -LiteralPath (Join-Path $data 'stage-checkpoint.json')) { $expectedTargets += Join-Path $data 'stage-checkpoint.json' }
    if (@($entries).Count -ne $expectedTargets.Count -or @($expectedTargets | Where-Object { $_ -notin @($entries.Target) }).Count -gt 0) { throw 'Recovery transaction is incomplete or contains unexpected dependencies.' }
    if ($mapEntries.Count -eq 2) {
        if ($mapEntries[0].OriginalSHA256 -ine $mapEntries[1].OriginalSHA256 -or $mapEntries[0].ReplacementSHA256 -ine $mapEntries[1].ReplacementSHA256) { throw 'Recovery map copies differ.' }
        $mapHash = $mapEntries[0].ReplacementSHA256
        $oldRows = @(Import-Csv -LiteralPath $mapEntries[0].Backup)
        $newRows = @(Import-Csv -LiteralPath $mapEntries[0].Replacement)
        if ($oldRows.Count -ne $newRows.Count -or $oldRows.Count -ne 268) { throw 'Recovery map row counts differ.' }
        for ($i = 0; $i -lt $oldRows.Count; $i++) {
            $expected = $oldRows[$i]
            if ([IO.Path]::IsPathRooted($expected.SourcePath)) {
                $root = if (Test-DqixInside $expected.SourcePath $oldRoot) { $oldRoot } else { $data }
                $expected.SourcePath = Get-DqixPathSuffix $expected.SourcePath $root
            }
            $source = Resolve-DqixSafeRelativePath $data $expected.SourcePath 'recovery map source'
            if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ine $expected.SourceSHA256 -or
                ($expected | ConvertTo-Json -Compress) -cne ($newRows[$i] | ConvertTo-Json -Compress)) { throw 'Recovery replacement changes map evidence beyond relocation.' }
        }
    }
    $encoding = New-Object Text.UTF8Encoding($false)
    $expectedCheckpoint = Get-DqixRelocatedCheckpointJson $oldCheckpoint $oldRoot $data $mapHash
    if ((Get-DqixRepairBytesHash $encoding.GetBytes($expectedCheckpoint)) -ine $checkpointEntry[0].ReplacementSHA256) { throw 'Recovery checkpoint replacement is not the original relocation transform.' }
    $newPointer = Get-Content -LiteralPath $pointerEntry[0].Replacement -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($newPointer.SchemaVersion -ne 2 -or $newPointer.Kind -cne $oldPointer.Kind -or $newPointer.RomSHA256 -cne $oldPointer.RomSHA256 -or
        $newPointer.DataWorkspaceRelative -cne $journal.DataRelative -or $newPointer.CheckpointRelative -cne $journal.CheckpointRelative -or
        $newPointer.CheckpointSHA256 -ine $checkpointEntry[0].ReplacementSHA256) { throw 'Recovery pointer replacement differs from the transaction.' }
    foreach ($entry in @($entries | Where-Object { [IO.Path]::GetFileName($_.Target) -like 'stage-*.json' })) {
        $stage = [IO.Path]::GetFileName($entry.Target)
        $changed = switch ($stage) { 'stage-checkpoint.json' { $checkpointEntry[0] } 'stage-maps.json' { $mapEntries | Where-Object { $_.Target -ieq (Join-Path $data 'TEXTURE_MAPS\obg-sources.csv') } } 'stage-library.json' { $mapEntries | Where-Object { $_.Target -ieq (Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv') } } }
        if (!$changed) { throw 'Recovery receipt has no changed dependency.' }
        $json = Update-DqixStageReceipt $entry.Backup (Get-DqixPathSuffix $changed.Target $data) $changed.ReplacementSHA256 (Get-Item -LiteralPath $changed.Replacement).Length -PlanOnly
        if ((Get-DqixRepairBytesHash $encoding.GetBytes($json)) -ine $entry.ReplacementSHA256) { throw 'Recovery receipt replacement is not the original dependency update.' }
    }
    return $entries
}

function Repair-DqixPreparedWorkspace {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Workspace, [string]$Scope, [string]$RomSHA256, [string]$SourceDataWorkspace, [switch]$Apply, [switch]$Recover)
    if ($Recover -and $SourceDataWorkspace) { throw 'Recovery cannot be combined with source reconnect.' }
    $status = Get-DqixPreparedWorkspaceStatus -Workspace $Workspace -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace
    if (!$Apply -and !$Recover) { return Invoke-DqixPreparedRepairCore -Workspace $Workspace -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace }
    if (!$status.Scope) { return $status }
    $scopeFull = Get-DqixLocalPath $status.Scope
    $mutexKey = Get-DqixRepairBytesHash ([Text.Encoding]::UTF8.GetBytes($scopeFull.ToLowerInvariant()))
    $mutex = [Threading.Mutex]::new($false, ('Global\DqixRepair-' + $mutexKey))
    $locked = $false
    try {
        if ($Apply) {
            try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
            if (!$locked) { $status.Error = 'Another repair/recovery writer owns this ROM scope.'; return $status }
        }
        $pending = Test-Path -LiteralPath (Join-Path $scopeFull 'repair.recovery.json')
        if (!$Recover) {
            if ($pending) { $status.Error = 'RecoveryRequired: ordinary repair is refused while a recovery journal exists.'; return $status }
            return Invoke-DqixPreparedRepairCore -Workspace $Workspace -Scope $scopeFull -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace -Apply
        }
        if (!$pending) { $status.Error = 'No pending recovery journal exists.'; return $status }
        try {
            $entries = @(Get-DqixRecoveryEntries $scopeFull $RomSHA256)
            $status | Add-Member -NotePropertyName RecoveryReady -NotePropertyValue $true -Force
            $status.Backups = @($entries | ForEach-Object { $_.Backup })
            if (!$Apply) { return $status }
            for ($i = $entries.Count - 1; $i -ge 0; $i--) {
                # Revalidate the whole set before every mutation, including retries.
                $null = @(Get-DqixRecoveryEntries $scopeFull $RomSHA256)
                $entry = $entries[$i]
                if ((Get-FileHash -LiteralPath $entry.Target -Algorithm SHA256).Hash -ine $entry.OriginalSHA256) {
                    Restore-DqixRepairBackup $entry.Backup $entry.Target
                }
            }
            foreach ($entry in $entries) { if ((Get-FileHash -LiteralPath $entry.Target -Algorithm SHA256).Hash -ine $entry.OriginalSHA256) { throw 'Recovery verification failed.' } }
            [IO.File]::Delete((Join-Path $scopeFull 'repair.recovery.json'))
            $result = Get-DqixPreparedWorkspaceStatus -Workspace $Workspace -Scope $scopeFull -RomSHA256 $RomSHA256
            $result | Add-Member -NotePropertyName Recovered -NotePropertyValue $true
            $result.Backups = $status.Backups
            return $result
        } catch { $status.Error = 'Recovery refused: ' + $_.Exception.Message; return $status }
    } finally { if ($locked) { $mutex.ReleaseMutex() }; $mutex.Dispose() }
}

function Invoke-DqixPreparedRepairCore {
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
    $mapPlan = $null
    $validatedHashes = @{}
    if ($status.Status -eq 'Relocatable') {
        $validationTargets = @((Join-Path $status.Scope 'prepared-workspace.json'), $status.ProposedCheckpoint)
        foreach ($suffix in @('TEXTURE_MAPS\obg-sources.csv', 'TEXTURE_LIBRARY\obg-sources.csv', 'stage-maps.json', 'stage-library.json', 'stage-checkpoint.json')) {
            $validationTargets += Join-Path $status.ProposedDataWorkspace $suffix
        }
        foreach ($target in $validationTargets) {
            if (Test-Path -LiteralPath $target -PathType Leaf) { $validatedHashes[$target] = (Get-FileHash -LiteralPath (Get-DqixLocalPath $target) -Algorithm SHA256).Hash }
        }
        $mapPlan = Get-DqixMapRewritePlan $status.ProposedDataWorkspace $status.OldDataWorkspace $status.ProposedCheckpoint $status.Scope
        foreach ($target in $validatedHashes.Keys) {
            if ((Get-FileHash -LiteralPath (Get-DqixLocalPath $target) -Algorithm SHA256).Hash -ine $validatedHashes[$target]) {
                $status.Error = "Repair dependency changed during validation: $target"
                return $status
            }
        }
        $status | Add-Member -NotePropertyName MapRewrite -NotePropertyValue $mapPlan -Force
        if ($mapPlan.Status -eq 'Invalid') {
            $status.Error = "Refusing to write an invalid map index: $($mapPlan.Reason)"
            if ($Apply) { return $status }
        }
    }
    if (!$Apply -or $status.Status -eq 'Current') { return $status }
    if ($status.Status -ne 'Relocatable') {
        $status.Error = "Refusing to write from status $($status.Status): $($status.Reason)"
        return $status
    }
    if ($mapPlan.Status -eq 'Invalid') { return $status }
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
    $pointer = Get-Content -LiteralPath $pointerPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($pointer.SchemaVersion -notin @(1, 2)) {
        $status.Error = 'Only v1/v2 pointers can be relocated.'
        return $status
    }
    $backups = @()
    $written = [Collections.Generic.List[string]]::new()
    $backupByTarget = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    try {
        $targets = [Collections.Generic.List[string]]::new()
        $targets.Add($pointerPath)
        $targets.Add($workingCheckpoint)
        $dataFull = Get-DqixLocalPath $newData
        $checkpointReceiptPath = Join-Path $dataFull 'stage-checkpoint.json'
        if ((Test-Path -LiteralPath $checkpointReceiptPath -PathType Leaf) -and !$targets.Contains($checkpointReceiptPath)) {
            $targets.Add($checkpointReceiptPath)
        }
        if ($mapPlan.Status -eq 'Rewrite') {
            foreach ($file in @($mapPlan.ChangedFiles)) {
                if (!$targets.Contains($file)) { $targets.Add($file) }
            }
        }
        # Backups must not become unexpected outputs in receipt-managed stage
        # directories. Keep each repair's retained originals under the ROM scope.
        $backupDirectory = Get-DqixLocalPath (Join-Path $scopePath ('.dqix-repair-backups\' + [guid]::NewGuid().ToString('N').Substring(0, 12)))
        if (Test-Path -LiteralPath $backupDirectory) { throw 'Repair backup directory already exists; existing backups are retained.' }
        [void][IO.Directory]::CreateDirectory($backupDirectory)
        foreach ($target in $targets) {
            if (!(Test-Path -LiteralPath $target -PathType Leaf)) { throw "Repair dependency is missing: $target" }
            if (!$validatedHashes.ContainsKey($target) -or (Get-FileHash -LiteralPath (Get-DqixLocalPath $target) -Algorithm SHA256).Hash -ine $validatedHashes[$target]) { throw "Repair dependency changed since validation: $target" }
            $backup = New-DqixRepairBackup $target $backupDirectory
            $backups += $backup
            $backupByTarget[$target] = $backup
            if ((Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash -ine $validatedHashes[$target]) { throw "Repair original changed during backup: $target" }
        }

        $encoding = New-Object Text.UTF8Encoding($false)
        $replacements = [ordered]@{}
        $mapHash = $null
        if ($mapPlan.Status -eq 'Rewrite') {
            foreach ($file in @($mapPlan.Files)) {
                $replacements[$file] = [byte[]]$mapPlan.Content
            }
            $mapHash = $mapPlan.ContentSHA256
        }

        $checkpointObject = Get-Content -LiteralPath $workingCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
        $oldRoot = if ($status.OldDataWorkspace) { $status.OldDataWorkspace } else { $newData }
        $null = Get-DqixCheckpointRewriteInfo $checkpointObject $oldRoot $newData
        $checkpointJson = Get-DqixRelocatedCheckpointJson $checkpointObject $oldRoot $newData $mapHash
        $replacements[$workingCheckpoint] = $encoding.GetBytes($checkpointJson)
        $newCheckpointHash = Get-DqixRepairBytesHash $replacements[$workingCheckpoint]
        $checkpointBytes = $replacements[$workingCheckpoint].Length

        if ($mapPlan.Status -eq 'Rewrite') {
            foreach ($file in @($mapPlan.Files)) {
                $relativeMap = Get-DqixPathSuffix $file $dataFull
                $receiptName = if ($relativeMap.StartsWith('TEXTURE_MAPS\', [StringComparison]::OrdinalIgnoreCase)) { 'stage-maps.json' } else { 'stage-library.json' }
                $receiptPath = Join-Path $dataFull $receiptName
                if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
                    $replacements[$receiptPath] = $encoding.GetBytes((Update-DqixStageReceipt $receiptPath $relativeMap $mapHash $mapPlan.Bytes -PlanOnly))
                }
            }
        }
        if (Test-Path -LiteralPath $checkpointReceiptPath -PathType Leaf) {
            $checkpointRelative = Get-DqixPathSuffix $workingCheckpoint $dataFull
            $replacements[$checkpointReceiptPath] = $encoding.GetBytes((Update-DqixStageReceipt $checkpointReceiptPath $checkpointRelative $newCheckpointHash $checkpointBytes -PlanOnly))
        }

        $scopeFull = Get-DqixLocalPath $scopePath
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
        $replacements[$pointerPath] = $encoding.GetBytes(($newPointer | ConvertTo-Json -Depth 10))
        $entries = @()
        $index = 0
        foreach ($target in $replacements.Keys) {
            $original = $backupByTarget[$target]
            if ((Get-FileHash -LiteralPath (Get-DqixLocalPath $target) -Algorithm SHA256).Hash -ine (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash) {
                throw "Repair dependency changed during planning: $target"
            }
            $staged = Join-Path $backupDirectory ("$index.new")
            Write-DqixAtomicBytes $staged $replacements[$target]
            $entries += [ordered]@{
                Target = Get-DqixPathSuffix $target $scopeFull
                Backup = Get-DqixPathSuffix $original $scopeFull
                Replacement = Get-DqixPathSuffix $staged $scopeFull
                OriginalSHA256 = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
                OriginalBytes = (Get-Item -LiteralPath $original).Length
                ReplacementSHA256 = Get-DqixRepairBytesHash $replacements[$target]
                ReplacementBytes = $replacements[$target].Length
            }
            $index++
        }
        $journalPath = Join-Path $scopeFull 'repair.recovery.json'
        $journal = [ordered]@{ SchemaVersion = 1; Kind = 'dqix-repair-recovery'; RomSHA256 = $status.RomSHA256
            DataRelative = $dataRelative; CheckpointRelative = $checkpointRelative
            BackupDirectoryRelative = Get-DqixPathSuffix $backupDirectory $scopeFull; Files = $entries }
        Write-DqixAtomicText $journalPath ($journal | ConvertTo-Json -Depth 10)
        foreach ($entry in $entries) {
            $target = Resolve-DqixSafeRelativePath $scopeFull $entry.Target 'repair target'
            if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ine $entry.OriginalSHA256) { throw "Repair target changed: $target" }
            # Track before replacement: termination/failure after replacement must
            # never make rollback overlook a possibly changed target.
            $written.Add($target)
            Write-DqixAtomicBytes $target $replacements[$target]
            if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ine $entry.ReplacementSHA256) { throw 'Replacement verification failed.' }
        }

        $script:DqixRepairVerifyingScope = $scopeFull
        try { $newStatus = Get-DqixPreparedWorkspaceStatus -Workspace $status.Workspace -Scope $scopePath -RomSHA256 $status.RomSHA256 }
        finally { $script:DqixRepairVerifyingScope = $null }
        if ($newStatus.Status -ne 'Current') {
            throw "Post-write verification returned $($newStatus.Status): $($newStatus.Reason)"
        }
        if ($mapPlan.Status -eq 'Rewrite') {
            $postMap = Get-DqixMapRewritePlan $dataFull $dataFull $workingCheckpoint $scopeFull
            if ($postMap.Status -notin @('Current', 'NotApplicable')) {
                throw "Post-write map verification returned $($postMap.Status): $($postMap.Reason)"
            }
            $checkpointAfter = Get-Content -LiteralPath $workingCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
            $manifestEntry = @($checkpointAfter.Manifests | Where-Object { [string]$_.Name -ieq 'obg-sources.csv' })
            if ($manifestEntry.Count -ne 1 -or [string]$manifestEntry[0].SHA256 -ine $mapHash) {
                throw 'Checkpoint manifest hash was not updated for the map index.'
            }
            $inputAfter = Get-DqixMapInputEntry $checkpointAfter.Inputs
            if ($null -ne $inputAfter -and [string]$inputAfter.Value -ine $mapHash) {
                throw 'Checkpoint Inputs hash was not updated for the map index.'
            }
        }
        $newStatus | Add-Member -NotePropertyName MapRewrite -NotePropertyValue $mapPlan -Force
        $newStatus.Applied = $true
        $newStatus.Writes = @($written)
        $newStatus.Backups = @($backups)
        [IO.File]::Delete($journalPath)
        return $newStatus
    } catch {
        $failure = $_.Exception.Message
        $rollback = @()
        if ((Get-Variable journalPath -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath $journalPath)) {
            try {
                # Exception rollback has exactly the same tamper/third-state
                # preflight as explicit recovery; it must not clobber new edits.
                $recoveryEntries = @(Get-DqixRecoveryEntries $scopeFull $status.RomSHA256)
                for ($i = $recoveryEntries.Count - 1; $i -ge 0; $i--) {
                    $null = @(Get-DqixRecoveryEntries $scopeFull $status.RomSHA256)
                    $entry = $recoveryEntries[$i]
                    if ((Get-FileHash -LiteralPath $entry.Target -Algorithm SHA256).Hash -ine $entry.OriginalSHA256) { Restore-DqixRepairBackup $entry.Backup $entry.Target }
                    $rollback += "restored $($entry.Target)"
                }
                foreach ($entry in $recoveryEntries) { if ((Get-FileHash -LiteralPath $entry.Target -Algorithm SHA256).Hash -ine $entry.OriginalSHA256) { throw 'Rollback verification failed.' } }
                [IO.File]::Delete($journalPath)
            } catch {
                $status.Status = 'RecoveryRequired'
                $rollback += "rollback refused; journal and backups retained: $($_.Exception.Message)"
            }
        }
        $status.Error = $failure
        if ($rollback.Count) { $status.Error += ' Rollback: ' + ($rollback -join '; ') }
        $status.Backups = @($backups)
        $status | Add-Member -NotePropertyName MapRewrite -NotePropertyValue $mapPlan -Force
        return $status
    }
}

function Invoke-DqixRepairCli {
    param([string]$Workspace, [string]$Scope, [string]$RomSHA256, [string]$SourceDataWorkspace, [switch]$Apply, [switch]$Recover)
    if (!$Workspace) { throw 'The -Workspace parameter is required.' }
    $result = Repair-DqixPreparedWorkspace @PSBoundParameters
    if ($result.PSObject.Properties['MapRewrite']) {
        $result.MapRewrite = $result.MapRewrite | Select-Object * -ExcludeProperty Content
    }
    $result | ConvertTo-Json -Depth 8
    Write-Host ("Status: {0}{1}" -f $result.Status, $(if ($result.Applied) { ' (applied)' } else { '' }))
    if ($result.Error) { Write-Error $result.Error -ErrorAction Continue; exit 2 }
    if ($result.Status -in @('Current', 'Relocatable')) { exit 0 }
    exit 1
}

if ($MyInvocation.InvocationName -ne '.') {
    Invoke-DqixRepairCli -Workspace $Workspace -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace -Apply:$Apply -Recover:$Recover
}
