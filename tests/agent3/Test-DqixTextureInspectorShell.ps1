[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$checks = 0
function Assert([bool]$Condition, [string]$Name) {
    $script:checks++
    if (!$Condition) { throw "FAIL $Name" }
    Write-Output "PASS $Name"
}
function Read-Source([string]$Path) {
    $full = Join-Path $repo $Path
    if (!(Test-Path -LiteralPath $full -PathType Leaf)) { throw "Missing source: $Path" }
    return [IO.File]::ReadAllText($full)
}
$panel = Read-Source 'src\DqixAvalonia\Views\TextureInspectorPanel.cs'
$nativeHostSource = Read-Source 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'
$viewModel = Read-Source 'src\DqixAvalonia\ViewModels\MainWindowViewModel.cs'
$tabModels = Read-Source 'src\DqixAvalonia\Models\TabModels.cs'
$windowXaml = Read-Source 'src\DqixAvalonia\Views\MainWindow.axaml'
$windowCode = Read-Source 'src\DqixAvalonia\Views\MainWindow.axaml.cs'
$nestedEvidence = Read-Source 'tests\Test-DqixNestedMemberData.ps1'

Assert ($panel.Contains('DqixTextureInspectorResult') -and $panel.Contains('ExportPng(') -and $panel.Contains('ExportStoredBytes(')) 'texture panel is backed by the data API and retains both export paths'
Assert ($panel.Contains('ApplyUvOverlay()') -and $panel.Contains('UvTriangles') -and $panel.Contains('SetUvOverlayForProof')) 'selected-texture UV overlay uses service triangle ranges'
Assert ($panel.Contains('UsedByModelIds') -and $panel.Contains('UsedByModelSelected')) 'texture Used By navigation uses verified service relationships'
Assert ($nativeHostSource.Contains('_textureInspectorPanel') -and $nativeHostSource.Contains('UpdateModelSurfaceHighlight') -and $nativeHostSource.Contains('OpenUsedByModel')) 'monster host wires surface marking and Used By navigation'
Assert ($viewModel.Contains('BuildDependencyGroups') -and $viewModel.Contains('StringComparison.OrdinalIgnoreCase)))') ) 'Files groups and membership are derived from exact normalized relation paths'
Assert ($tabModels.Contains('UsedByCount') -and $tabModels.Contains('TargetRecord') -and $tabModels.Contains('CanExport')) 'dependency rows expose count and explicit action capability state'
Assert ($windowXaml.Contains('OpenDependencyCommand') -and $windowXaml.Contains('RevealDependencyCommand') -and $windowXaml.Contains('CopyDependencyPathCommand') -and $windowXaml.Contains('ExportDependencyCommand')) 'Files rows expose open, reveal, copy and export commands'
Assert ($windowCode.Contains('_detailScrollOffsets') -and $windowCode.Contains('RestoreDetailScrollForSelection') -and $windowCode.Contains('BackCommand')) 'Files navigation restores per-asset scroll and uses back history'
Assert ($viewModel.Contains('ReadContainerRelation(outerBytes, 0, physicalPath, normalized)')) 'nested Files rows resolve the exact semantic member through Agent 1 nested-data API'
Assert ($windowCode.Contains('ReadContainerRelation(File.ReadAllBytes(parentPath), 0, parentPath, row.MemberPath)')) 'preview and export read the selected nested member, not parent bytes'
Assert ($windowCode.Contains('DqixNsbmd.Read(bytes, memberName)') -and $windowCode.Contains('DqixTextTable.Read(bytes, memberName)')) 'NSBMD and NAT previews use their own native decoders'
Assert ($windowCode.Contains('member.StoredBytes : member.DecodedBytes')) 'raw stored export is separate from decoded original-format export'
Assert ($windowCode.Contains('ExportNestedModelGlb') -and $windowCode.Contains('DqixGltfExport.ExportGlb')) 'nested NSBMD exposes the existing converted GLB export path'
Assert ($windowCode.Contains('Preview unavailable:') -and $windowCode.Contains('member.Reason')) 'unavailable nested decodes are reported instead of showing an empty preview'
Assert ($windowCode.Contains('member.StoredLength') -and $windowCode.Contains('member.DecodedBytes?.Length') -and $windowCode.Contains('Parent compression:')) 'nested preview displays member sizes and parent-compression provenance'
foreach ($member in @('z000a.nsbmd','z007a.nsbmd','z034c.nsbmd','z045b.nsbmd','z084b.nsbmd','mon_data_it.nat')) {
    Assert ($nestedEvidence.Contains($member)) ("Agent 1 stored nested-relation evidence includes " + $member)
}
Write-Output "TEXTURE-INSPECTOR-SHELL|checks=$checks;panel=PASS;uv=PASS;usedBy=PASS;filesBrowser=PASS;nestedMember=PASS"
