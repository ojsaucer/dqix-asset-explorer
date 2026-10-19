. "$PSScriptRoot\DqixFileSafety.ps1"
# A flat bundle/check-out owns only the reserved DQIX_DATA child. An explicitly
# marked portable root may instead contain app/ and data/ siblings. No migration
# or directory creation occurs during resolution.
function Resolve-DqixWorkspace([string]$Workspace, [string]$CodeDirectory = $PSScriptRoot) {
    $code = Get-DqixLocalPath $CodeDirectory
    $portable = $code
    $default = Join-Path $code 'DQIX_DATA'
    $parent = [IO.Path]::GetDirectoryName($code.TrimEnd('\'))
    if ($parent -and [IO.Path]::GetFileName($code.TrimEnd('\')) -ieq 'app') {
        $marker = Join-Path $parent 'dqix-portable.json'
        if (Test-Path -LiteralPath $marker -PathType Leaf) {
            $null = Get-DqixLocalPath $marker
            $config = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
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
    else { $Workspace = $default }
    [pscustomobject]@{PortableRoot=$portable;CodeDirectory=$code;Workspace=(Get-DqixLocalPath $Workspace);Source=$source}
}

function Assert-DqixPreparationWorkspace([string]$Workspace, [string]$RomPath, [string]$CodeDirectory = $PSScriptRoot) {
    $data = Get-DqixLocalPath $Workspace
    $code = Get-DqixLocalPath $CodeDirectory
    $reserved = Get-DqixLocalPath (Join-Path $code 'DQIX_DATA')
    # Never allow data to contain code. The only code-child exception is the
    # reserved flat-layout data root, not an arbitrary application subdirectory.
    if ((Test-DqixInside $code $data) -or ((Test-DqixInside $data $code) -and $data.TrimEnd('\') -ine $reserved.TrimEnd('\'))) {
        throw 'Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.'
    }
    if ($RomPath -and (Test-DqixInside (Get-DqixLocalPath $RomPath) $data)) {
        throw 'The ROM input must be outside the managed data workspace.'
    }
    # Protect every shipped input even if a future allowlist adds a reserved path.
    $specPath = Join-Path $code 'dqix-release-files.json'
    $spec = Get-Content -LiteralPath $specPath -Raw | ConvertFrom-Json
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
function Read-DqixPreparedWorkspace([string]$Scope, [string]$RomSHA256) {
    $scopePath = Get-DqixLocalPath $Scope
    $pointer = Join-Path $scopePath 'prepared-workspace.json'
    if (!(Test-Path -LiteralPath $pointer -PathType Leaf)) { return $null }
    $null = Get-DqixLocalPath $pointer
    $result = Get-Content -LiteralPath $pointer -Raw | ConvertFrom-Json
    if ($result.SchemaVersion -ne 1 -or $result.Kind -ne 'dqix-prepared-workspace' -or $result.RomSHA256 -notmatch '^[a-f0-9]{64}$' -or
        ($RomSHA256 -and $result.RomSHA256 -cne $RomSHA256)) { throw 'Prepared workspace ROM identity differs.' }
    $data = Get-DqixLocalPath $result.DataWorkspace
    $checkpoint = Get-DqixLocalPath $result.Checkpoint
    if (!(Test-DqixInside $data $scopePath) -or !(Test-DqixInside $checkpoint $data) -or
        $result.CheckpointSHA256 -notmatch '^[a-fA-F0-9]{64}$' -or
        (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash -ine $result.CheckpointSHA256) { throw 'Prepared workspace checkpoint changed or escapes its ROM scope.' }
    return $result
}
function Find-DqixCheckpoint([string]$Workspace) {
    $root = Get-DqixLocalPath $Workspace
    $direct = @('viewer-checkpoint.json','checkpoint\viewer-checkpoint.json','cohort\checkpoint\viewer-checkpoint.json' |
        ForEach-Object { Join-Path $root $_ } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($direct.Count -gt 1) { throw 'Multiple checkpoints found; select an explicit -CheckpointPath.' }
    if ($direct.Count -eq 1) { return $direct[0] }
    $prepared = Read-DqixPreparedWorkspace $root ''
    if ($prepared) { return $prepared.Checkpoint }
    if (!(Test-Path -LiteralPath $root -PathType Container)) { return $null }
    $scopes = @(Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -match '^(?:[a-f0-9]{16}|[a-f0-9]{64})$' -and
        (Test-Path -LiteralPath (Join-Path $_.FullName 'prepared-workspace.json')) })
    if ($scopes.Count -gt 1) { throw 'Multiple prepared ROMs found; select -RomPath or an explicit -CheckpointPath.' }
    if ($scopes.Count -eq 1) {
        $prepared = Read-DqixPreparedWorkspace $scopes[0].FullName ''
        if (!$prepared.RomSHA256.StartsWith($scopes[0].Name, [StringComparison]::Ordinal)) { throw 'ROM scope name differs from its full identity receipt.' }
        return $prepared.Checkpoint
    }
    return $null
}
