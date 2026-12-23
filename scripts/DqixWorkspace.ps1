. "$PSScriptRoot\DqixFileSafety.ps1"
# A flat bundle/check-out owns only the reserved DQIX_DATA child. An explicitly
# marked portable root may instead contain app/ and data/ siblings. No migration
# or directory creation occurs during resolution.

# A bundle must never write inside its own folder. When the caller names no workspace and no prepared
# DQIX_DATA sits beside the code, the data root is the user's local application folder. The folder is
# only created by the caller that writes there; resolving a path creates nothing.
function Get-DqixUserDataRoot {
    $root = $null
    if ($env:LOCALAPPDATA) { $root = Join-Path $env:LOCALAPPDATA 'DQIXAssetExplorer' }
    if (!$root) { $root = Join-Path ([IO.Path]::GetTempPath()) 'DQIXAssetExplorer' }
    return Get-DqixLocalPath $root
}
# A build is readable only when every stage folder in it is accounted for. A folder with no receipt, a
# receipt for another stage key, or an unreadable receipt means the bytes on disk are not the bytes this
# code writes. The build is refused and the folder is named; nothing is deleted.
function Assert-DqixBuildStageFolders {
    param(
        [Parameter(Mandatory = $true)][string]$Build,
        [Parameter(Mandatory = $true)]$Registry,
        [hashtable]$StageKeys = @{}
    )
    if (!(Test-Path -LiteralPath $Build -PathType Container)) { return }
    $problems = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @($Registry.Keys)) {
        $directory = [string]$Registry[$name].Directory
        if ([string]::IsNullOrWhiteSpace($directory)) { continue }
        $folder = Join-Path $Build $directory
        if (!(Test-Path -LiteralPath $folder -PathType Container)) { continue }
        $receipt = Join-Path $Build ('stage-' + $name + '.json')
        if (!(Test-Path -LiteralPath $receipt -PathType Leaf)) { $problems.Add("$directory has no receipt stage-$name.json"); continue }
        try { $record = Get-Content -LiteralPath $receipt -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $problems.Add("stage-$name.json is unreadable"); continue }
        if ($record.Stage -cne $name) { $problems.Add("stage-$name.json names stage $($record.Stage)") }
        if ($StageKeys.ContainsKey($name) -and $record.StageKey -cne $StageKeys[$name]) { $problems.Add("$directory was written by a different stage key") }
    }
    if ($problems.Count -gt 0) {
        throw ('The build carries a stage folder that nothing accounts for: ' + $Build + '; ' + ($problems -join '; ') + '. Use a fresh build; no data is deleted.')
    }
}
function Resolve-DqixWorkspace([string]$Workspace, [string]$CodeDirectory=(Split-Path -Parent $PSScriptRoot)) {
    $code = Get-DqixLocalPath $CodeDirectory
    $portable = $code
    $default = Join-Path $code 'DQIX_DATA'
    $parent = [IO.Path]::GetDirectoryName($code.TrimEnd('\'))
    if ($parent -and [IO.Path]::GetFileName($code.TrimEnd('\')) -ieq 'app') {
        $marker = Join-Path $parent 'dqix-portable.json'
        if (Test-Path -LiteralPath $marker -PathType Leaf) {
            $null = Get-DqixLocalPath $marker
            $config = Get-Content -LiteralPath $marker -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($config.schemaVersion -ne 1 -or $config.applicationDirectory -cne 'app') {
                throw 'Unsupported portable layout marker; expected schemaVersion 1 and applicationDirectory app.'
            }
            $portable = Get-DqixLocalPath $parent
            $default = Join-Path $portable 'data'
        }
    }
    $source = 'default'
    if ($Workspace) { $source = 'parameter' }
    elseif ($env:DQIX_WORKSPACE) { $Workspace = $env:DQIX_WORKSPACE; $source = 'DQIX_WORKSPACE' }
    elseif ($env:DQIX_VIEWER_WORKSPACE) { $Workspace = $env:DQIX_VIEWER_WORKSPACE; $source = 'DQIX_VIEWER_WORKSPACE' }
    else {
        $Workspace = $default
        # No explicit workspace and no prepared DQIX_DATA beside the code: use the user-local data
        # root so a shipped bundle stays untouched. A prepared DQIX_DATA still wins, unchanged.
        if ($default -ieq (Join-Path $code 'DQIX_DATA') -and !(Test-Path -LiteralPath $default)) {
            $Workspace = Get-DqixUserDataRoot
            $source = 'user-local'
        }
    }
    [pscustomobject]@{PortableRoot=$portable;CodeDirectory=$code;Workspace=(Get-DqixLocalPath $Workspace);Source=$source}
}

function Assert-DqixPreparationWorkspace([string]$Workspace, [string]$RomPath, [string]$CodeDirectory=(Split-Path -Parent $PSScriptRoot)) {
    $data = Get-DqixLocalPath $Workspace
    $code = Get-DqixLocalPath $CodeDirectory
    $reserved = Get-DqixLocalPath (Join-Path $code 'DQIX_DATA')
    # Never allow data to contain code. The only code-child exception is the
    # reserved flat-layout data root, not an arbitrary application subdirectory.
    if ((Test-DqixInside $code $data) -or ((Test-DqixInside $data $code) -and $data.TrimEnd('\') -ine $reserved.TrimEnd('\'))) {
        throw "The data folder must not be the program folder, and must not contain it. Program folder: $code. Data folder: $data. Choose a separate folder for the prepared data, for example D:\DQIX_DATA."
    }
    if ($RomPath -and (Test-DqixInside (Get-DqixLocalPath $RomPath) $data)) {
        throw 'The ROM input must be outside the managed data workspace.'
    }
    # Protect every shipped input even if a future allowlist adds a reserved path.
    $specPath = Join-Path $code 'data\dqix-release-files.json'
    $spec = Get-Content -LiteralPath $specPath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($relative in @($spec.Files) + @($spec.Tool.Path)) {
        $inputPath = Get-DqixLocalPath (Join-Path $code $relative)
        if (Test-DqixInside $inputPath $data) { throw "Data workspace contains an application input: $relative" }
    }
    return $data
}
function Get-DqixRomScope([string]$Workspace, [string]$RomSHA256) {
    if ($RomSHA256 -notmatch '^[a-f0-9]{64}$') { throw 'A full ROM SHA256 is required.' }
    return Get-DqixLocalPath (Join-Path $Workspace $RomSHA256.Substring(0,16))
}
# Portable pointer paths are always relative to their declared root. Rooted paths,
# traversal/empty segments, stream/device syntax and reparse escapes are refused.
function Test-DqixSafeRelativePath([string]$RelativePath) {
    if ([string]::IsNullOrWhiteSpace($RelativePath) -or [IO.Path]::IsPathRooted($RelativePath)) { return $false }
    if ($RelativePath.StartsWith('\\') -or $RelativePath -match '^[A-Za-z]:') { return $false }
    foreach ($segment in ($RelativePath -split '[\\/]')) {
        if (!$segment -or $segment -eq '.' -or $segment -eq '..') { return $false }
        if ($segment -match '[:<>"|?*\x00-\x1f]') { return $false }
        if ($segment.EndsWith('.') -or $segment.EndsWith(' ')) { return $false }
        if ($segment -match '^(?i:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9\u00b9\u00b2\u00b3]|LPT[1-9\u00b9\u00b2\u00b3]) *(?:\..*)?$') { return $false }
    }
    return $true
}
function Resolve-DqixSafeRelativePath([string]$Root, [string]$RelativePath, [string]$Label) {
    if (!(Test-DqixSafeRelativePath $RelativePath)) {
        throw "$Label must be a non-rooted relative path without traversal, empty or reparse-unsafe segments."
    }
    $rootPath = Get-DqixLocalPath $Root
    $resolved = Get-DqixLocalPath (Join-Path $rootPath ($RelativePath -replace '/', '\'))
    if (!(Test-DqixInside $resolved $rootPath)) { throw "$Label escapes its managed root." }
    return $resolved
}
# Records a stable workspace-relative spelling for a file that must stay inside the
# prepared data root. Callers still validate the resolved bytes/hash before use.
function Get-DqixSafeRelativePath([string]$Path, [string]$Root, [string]$Label) {
    $full = Get-DqixLocalPath $Path
    $rootPath = Get-DqixLocalPath $Root
    if (!(Test-DqixInside $full $rootPath)) { throw "$Label is outside its managed root." }
    $base = $rootPath.TrimEnd('\')
    if ($full.Equals($base, [StringComparison]::OrdinalIgnoreCase)) { return '' }
    $relative = $full.Substring($base.Length).TrimStart('\')
    if (!(Test-DqixSafeRelativePath $relative)) { throw "$Label is not representable as a safe relative path." }
    return $relative
}
# A prepared pointer is the portable authority for paths. The checkpoint's legacy
# absolute DataWorkspace/ManifestDirectory must bind to that resolved data root before
# any caller (including the viewer startup) can use the checkpoint. Otherwise a later
# root move could silently open the previously recorded location instead of the new one.
function Assert-DqixCheckpointPathsBound([string]$CheckpointPath, [string]$DataRoot, [string]$Workspace) {
    $checkpoint = $null
    try { $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch {
        throw "Prepared workspace checkpoint is not valid JSON: $CheckpointPath"
    }
    $data = [IO.Path]::GetFullPath($DataRoot).TrimEnd('\')
    $stale = $false
    if ($checkpoint.PSObject.Properties['DataWorkspace'] -and $checkpoint.DataWorkspace -and [IO.Path]::IsPathRooted($checkpoint.DataWorkspace)) {
        $stale = [IO.Path]::GetFullPath($checkpoint.DataWorkspace).TrimEnd('\') -ine $data
    }
    if (!$stale -and $checkpoint.PSObject.Properties['ManifestDirectory'] -and $checkpoint.ManifestDirectory -and [IO.Path]::IsPathRooted($checkpoint.ManifestDirectory)) {
        $stale = !(Test-DqixInside ([IO.Path]::GetFullPath($checkpoint.ManifestDirectory)) $data)
    }
    if ($stale) {
        throw "Prepared workspace checkpoint still records its previous data path; relocation is required. Run Repair-DqixPreparedWorkspace.ps1 -Workspace '$Workspace' (plan first, then -Apply)."
    }
}
function Assert-DqixNoPendingRepair([string]$Path) {
    # Physical ancestry, never a checkpoint's possibly stale recorded data root.
    for ($directory = Get-DqixLocalPath $Path; $directory; $directory = [IO.Path]::GetDirectoryName($directory)) {
        if (Test-Path -LiteralPath (Join-Path $directory 'repair.recovery.json')) {
            throw "RecoveryRequired: interrupted prepared-workspace repair at $directory. Plan recovery with Repair-DqixPreparedWorkspace.ps1 -Scope '$directory' -Workspace '$([IO.Path]::GetDirectoryName($directory))' -Recover; no preparation was started."
        }
    }
}
function Assert-DqixWorkspaceNoPendingRepair([string]$Workspace) {
    $root = Get-DqixLocalPath $Workspace
    Assert-DqixNoPendingRepair $root
    if (!(Test-Path -LiteralPath $root -PathType Container)) { return }
    $candidates = New-Object 'System.Collections.Generic.List[string]'
    # Check direct scopes, plus the portable-root layout the launcher commonly
    # selects: <root>\DQIX_DATA\<rom>\<scope> and one parent containing a
    # portable root. -Force matters because a hidden pending scope must not be
    # invisible to the fail-closed guard.
    foreach ($child in @(Get-ChildItem -LiteralPath $root -Directory -Force)) {
        $candidates.Add($child.FullName)
        if ($child.Name -match '^(?:[a-f0-9]{16}|[a-f0-9]{64})$') { continue }
        $childData = Join-Path $child.FullName 'DQIX_DATA'
        if (Test-Path -LiteralPath $childData -PathType Container) { $candidates.Add($childData) }
    }
    $dataRoot = Join-Path $root 'DQIX_DATA'
    if (Test-Path -LiteralPath $dataRoot -PathType Container) { $candidates.Add($dataRoot) }
    foreach ($data in @($candidates | Where-Object { (Split-Path -Leaf $_) -eq 'DQIX_DATA' })) {
        foreach ($rom in @(Get-ChildItem -LiteralPath $data -Directory -Force)) {
            $candidates.Add($rom.FullName)
            foreach ($scope in @(Get-ChildItem -LiteralPath $rom.FullName -Directory -Force)) {
                $candidates.Add($scope.FullName)
            }
        }
    }
    foreach ($candidate in @($candidates | Select-Object -Unique)) {
        Assert-DqixNoPendingRepair $candidate
    }
}
function Read-DqixPreparedWorkspace([string]$Scope, [string]$RomSHA256) {
    $scopePath = Get-DqixLocalPath $Scope
    Assert-DqixNoPendingRepair $scopePath
    $pointer = Join-Path $scopePath 'prepared-workspace.json'
    if (!(Test-Path -LiteralPath $pointer -PathType Leaf)) { return $null }
    $null = Get-DqixLocalPath $pointer
    $result = Get-Content -LiteralPath $pointer -Raw -Encoding UTF8 | ConvertFrom-Json
    if (($result.SchemaVersion -ne 1 -and $result.SchemaVersion -ne 2) -or $result.Kind -ne 'dqix-prepared-workspace' -or
        $result.RomSHA256 -notmatch '^[a-f0-9]{64}$' -or ($RomSHA256 -and $result.RomSHA256 -cne $RomSHA256)) {
        throw 'Prepared workspace ROM identity differs.'
    }
    if ($result.CheckpointSHA256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Prepared workspace checkpoint changed or escapes its ROM scope.' }
    if ($result.SchemaVersion -eq 2) {
        if (!$result.PSObject.Properties['DataWorkspaceRelative'] -or !$result.PSObject.Properties['CheckpointRelative']) {
            throw 'Prepared workspace v2 pointer is missing its relative paths.'
        }
        $data = Resolve-DqixSafeRelativePath $scopePath $result.DataWorkspaceRelative 'DataWorkspaceRelative'
        $checkpoint = Resolve-DqixSafeRelativePath $data $result.CheckpointRelative 'CheckpointRelative'
    } else {
        if (!$result.PSObject.Properties['DataWorkspace'] -or !$result.DataWorkspace -or
            !$result.PSObject.Properties['Checkpoint'] -or !$result.Checkpoint) {
            throw 'Prepared workspace v1 pointer is missing its absolute paths.'
        }
        $data = Get-DqixLocalPath $result.DataWorkspace
        $checkpoint = Get-DqixLocalPath $result.Checkpoint
        if (!(Test-DqixInside $data $scopePath)) {
            throw "Prepared workspace uses a legacy absolute data path outside this ROM scope; relocation is required. Run Repair-DqixPreparedWorkspace.ps1 -Workspace '$([IO.Path]::GetDirectoryName($scopePath))' (plan first, then -Apply)."
        }
        if (!(Test-Path -LiteralPath $data -PathType Container)) {
            throw "Prepared workspace data is missing at $data; relocation or reconnect is required. Run Repair-DqixPreparedWorkspace.ps1 -Workspace '$([IO.Path]::GetDirectoryName($scopePath))'."
        }
        if (!(Test-DqixInside $checkpoint $data)) { throw 'Prepared workspace checkpoint changed or escapes its ROM scope.' }
    }
    if (!(Test-Path -LiteralPath $data -PathType Container) -or !(Test-Path -LiteralPath $checkpoint -PathType Leaf) -or
        (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash -ine $result.CheckpointSHA256) {
        throw 'Prepared workspace checkpoint changed or escapes its ROM scope.'
    }
    Assert-DqixCheckpointPathsBound $checkpoint $data ([IO.Path]::GetDirectoryName($scopePath))
    if (!('DqixDatabaseSchema' -as [type])) {
        Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Data\DqixDatabaseSchema.cs') -ReferencedAssemblies System.Web.Extensions, System.Core
    }
    $database = [DqixDatabaseSchema]::Check($data, $result.RomSHA256)
    if (!$database.Usable) { throw $database.Reason }
    if ($result.SchemaVersion -eq 2) {
        $resolved = [ordered]@{}
        foreach ($property in $result.PSObject.Properties) { $resolved[$property.Name] = $property.Value }
        $resolved['DataWorkspace'] = $data
        $resolved['Checkpoint'] = $checkpoint
        return [pscustomobject]$resolved
    }
    return $result
}
function Find-DqixCheckpoint([string]$Workspace) {
    $root = Get-DqixLocalPath $Workspace
    Assert-DqixWorkspaceNoPendingRepair $root
    $direct = @('viewer-checkpoint.json','checkpoint\viewer-checkpoint.json','cohort\checkpoint\viewer-checkpoint.json' |
        ForEach-Object { Join-Path $root $_ } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($direct.Count -gt 1) { throw 'Multiple checkpoints found; select an explicit -CheckpointPath.' }
    if ($direct.Count -eq 1) { return $direct[0] }
    $prepared = Read-DqixPreparedWorkspace $root ''
    if ($prepared) { return $prepared.Checkpoint }
    if (!(Test-Path -LiteralPath $root -PathType Container)) { return $null }
    $scopes = @(Get-ChildItem -LiteralPath $root -Directory -Force | Where-Object { $_.Name -match '^(?:[a-f0-9]{16}|[a-f0-9]{64})$' -and
        ((Test-Path -LiteralPath (Join-Path $_.FullName 'prepared-workspace.json')) -or
         (Test-Path -LiteralPath (Join-Path $_.FullName 'repair.recovery.json'))) })
    if ($scopes.Count -gt 1) { throw 'Multiple prepared ROMs found; select -RomPath or an explicit -CheckpointPath.' }
    if ($scopes.Count -eq 1) {
        $prepared = Read-DqixPreparedWorkspace $scopes[0].FullName ''
        if (!$prepared.RomSHA256.StartsWith($scopes[0].Name, [StringComparison]::Ordinal)) { throw 'ROM scope name differs from its full identity receipt.' }
        return $prepared.Checkpoint
    }
    # Development/source workspaces may retain the validated checkpoint directly
    # under a ROM scope and build scope even when no prepared-workspace pointer was
    # emitted. Search only this bounded, hash-shaped two-level layout; never recurse
    # through generated assets or infer a checkpoint from archive order.
    $nested = New-Object 'System.Collections.Generic.List[string]'
    foreach ($romScope in @(Get-ChildItem -LiteralPath $root -Directory -Force | Where-Object { $_.Name -match '^[a-f0-9]{16,64}$' })) {
        foreach ($candidate in @(Get-ChildItem -LiteralPath $romScope.FullName -Directory -Force)) {
            $checkpoint = Join-Path $candidate.FullName 'checkpoint\viewer-checkpoint.json'
            if (Test-Path -LiteralPath $checkpoint -PathType Leaf) { [void]$nested.Add($checkpoint) }
        }
    }
    if ($nested.Count -gt 1) { throw 'Multiple nested checkpoints found; select an explicit -CheckpointPath.' }
    if ($nested.Count -eq 1) { return $nested[0] }
    return $null
}
