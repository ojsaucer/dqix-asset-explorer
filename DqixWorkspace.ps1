. "$PSScriptRoot\DqixFileSafety.ps1"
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
