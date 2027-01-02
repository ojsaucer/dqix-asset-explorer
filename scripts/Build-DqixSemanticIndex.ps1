<#
.SYNOPSIS
Build the v1 DQIX semantic index for a prepared workspace without re-running preparation stages.

.DESCRIPTION
Runs in Windows PowerShell 5.1. Compiles the standalone generator with existing container/texture helpers
(DqixGpcVerifier, DqixAssetContainers, DqixGp2Extractor, DqixExportRules, DqixTextureEvidence) and writes
SEMANTIC_INDEX\semantic-index.json, semantic-index.manifest.json, state.json and evidence TSVs.
The manifest is set to complete only after a whole successful generation. A rerun with unchanged source
identity and schema version returns unchanged unless -Force is supplied.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$Out = '',
    [string]$InventoryPath = '',
    [switch]$Force
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not ('DqixSemanticIndexGenerator' -as [type])) {
    $files = @(
        'src/DqixCore/Containers/DqixGpcVerifier.cs',
        'src/DqixCore/Export/DqixExportRules.cs',
        'src/DqixCore/Containers/DqixGp2Extractor.cs',
        'src/DqixCore/Containers/DqixAssetContainers.cs',
        'src/DqixCore/Containers/DqixLzDecompressor.cs',
        'src/DqixDesktop/Graphics/DqixTextureEvidence.cs',
        'src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs',
        'src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs'
    ) | ForEach-Object { Join-Path $repo $_ }
    Add-Type -Path $files -ReferencedAssemblies @('System.Drawing', 'System.Web.Extensions')
}
$summary = [DqixSemanticIndexGenerator]::Run($Workspace, $Out, $InventoryPath, [bool]$Force)
Write-Output $summary
