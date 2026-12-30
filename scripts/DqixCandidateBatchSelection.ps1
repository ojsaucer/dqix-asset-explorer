function Resolve-DqixCandidateBatchPath {
    param(
        [Parameter(Mandatory = $true)][string]$Workspace,
        [Parameter(Mandatory = $true)][string]$Path
    )
    if ([IO.Path]::IsPathRooted($Path)) { return [IO.Path]::GetFullPath($Path) }
    return [IO.Path]::GetFullPath((Join-Path $Workspace $Path))
}

function Assert-DqixCandidateBatchCount {
    param(
        [Parameter(Mandatory = $true)][int]$SelectedCount,
        [Parameter(Mandatory = $true)][int]$RequestedCount,
        [Parameter(Mandatory = $true)][int]$ManifestRows,
        [Parameter(Mandatory = $true)][int]$ScannedCount
    )
    if ($SelectedCount -eq 0) {
        throw "Candidate selector returned 0 of $RequestedCount requested contexts (manifest rows=$ManifestRows, scanned contexts=$ScannedCount). Check manifest path resolution and context-list membership."
    }
    if ($SelectedCount -lt $RequestedCount) {
        throw "Candidate selector returned $SelectedCount of $RequestedCount requested contexts (manifest rows=$ManifestRows, scanned contexts=$ScannedCount)."
    }
}
