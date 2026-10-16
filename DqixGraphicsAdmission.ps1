function Read-DqixSpriteLayoutEvidence([string]$Path, [string]$WorkspaceRoot, [bool]$Explicit) {
    $result = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) {
        if ($Explicit) { throw 'Explicit sprite-layout evidence file is missing.' }
        return ,$result
    }
    $evidence = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    if ($evidence.SchemaVersion -ne 1 -or !$evidence.RuntimeResources -or !$evidence.Approvals) {
        throw 'Invalid sprite-layout evidence schema.'
    }
    foreach ($resource in $evidence.RuntimeResources) {
        $full = [IO.Path]::GetFullPath((Join-Path $WorkspaceRoot $resource.RelativePath))
        if (!$full.StartsWith($WorkspaceRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or
            $resource.SHA256 -notmatch '^[0-9a-fA-F]{64}$' -or
            (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash -ine $resource.SHA256) {
            throw 'Sprite-layout runtime evidence changed or lies outside the workspace.'
        }
    }
    foreach ($approval in $evidence.Approvals) {
        if (!$approval.Source -or $approval.SourceSHA256 -notmatch '^[0-9a-fA-F]{64}$' -or
            $approval.PixelOrder -ne 'row-major' -or !$approval.Evidence -or
            $result.ContainsKey($approval.Source)) { throw 'Invalid or duplicate sprite-layout approval.' }
        $result.Add($approval.Source,$approval)
    }
    return ,$result
}
function Get-DqixSpriteLayoutApproval($Approvals, [string]$Source, [string]$SourcePath) {
    if (!$Approvals.ContainsKey($Source)) { return $null }
    $approval = $Approvals[$Source]
    if ((Get-FileHash -LiteralPath $SourcePath -Algorithm SHA256).Hash -ine $approval.SourceSHA256) {
        throw "Reviewed sprite-layout source bytes changed: $Source"
    }
    return $approval
}
