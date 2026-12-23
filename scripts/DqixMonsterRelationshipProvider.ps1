<#
.SYNOPSIS
Monster/bestiary relationship provider helpers (Wave 3 L1).
#>
if (!('DqixMonsterRelationshipProvider' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Models\DqixMonsterRelationshipProvider.cs') -ReferencedAssemblies @('System.Core','System.Web.Extensions')
}

function ConvertTo-DqixMonsterRecord {
    param($o)
    $r = New-Object DqixMonsterRecord
    if ($o.MonsterId) { $r.MonsterId = [string]$o.MonsterId }
    if ($o.ModelStem) { $r.ModelStem = [string]$o.ModelStem }
    if ($o.ArchivePath) { $r.ArchivePath = [string]$o.ArchivePath }
    if ($o.TextureIds) { foreach ($t in $o.TextureIds) { $r.TextureIds.Add([string]$t) } }
    if ($o.CodeSymbol) { $r.CodeSymbol = [string]$o.CodeSymbol }
    if ($o.CodeAddress) { $r.CodeAddress = [string]$o.CodeAddress }
    if ($o.Repository) { $r.Repository = [string]$o.Repository }
    if ($o.Commit) { $r.Commit = [string]$o.Commit }
    if ($o.Region) { $r.Region = [string]$o.Region }
    if ($o.Module) { $r.Module = [string]$o.Module }
    if ($o.PSObject.Properties['MissingEvidence']) { $r.MissingEvidence = [bool]$o.MissingEvidence }
    if ($o.PSObject.Properties['SourceVerified']) { $r.SourceVerified = [bool]$o.SourceVerified }
    return $r
}

function Invoke-DqixMonsterRelationshipBuild {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$InputPath,
        [string]$OutputPath
    )
    if (!(Test-Path -LiteralPath $InputPath)) { throw "Input not found: $InputPath" }
    $raw = Get-Content -LiteralPath $InputPath -Raw
    $parsed = $raw | ConvertFrom-Json
    $list = New-Object 'System.Collections.Generic.List[DqixMonsterRecord]'
    if ($parsed -is [array]) {
        foreach ($o in $parsed) { $list.Add((ConvertTo-DqixMonsterRecord $o)) }
    } else {
        $list.Add((ConvertTo-DqixMonsterRecord $parsed))
    }
    $result = [DqixMonsterRelationshipProvider]::Build($list)
    if ($OutputPath) {
        $dir = Split-Path -Parent $OutputPath
        if ($dir -and !(Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
    }
    return $result
}