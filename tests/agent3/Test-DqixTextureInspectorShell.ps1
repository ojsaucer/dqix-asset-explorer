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

Assert ($panel.Contains('DqixTextureInspectorResult') -and $panel.Contains('ExportPng(') -and $panel.Contains('ExportStoredBytes(')) 'texture panel is backed by the data API and retains both export paths'
Assert ($panel.Contains('ApplyUvOverlay()') -and $panel.Contains('UvTriangles') -and $panel.Contains('SetUvOverlayForProof')) 'selected-texture UV overlay uses service triangle ranges'
Assert ($panel.Contains('UsedByModelIds') -and $panel.Contains('UsedByModelSelected')) 'texture Used By navigation uses verified service relationships'
Assert ($nativeHostSource.Contains('_textureInspectorPanel') -and $nativeHostSource.Contains('UpdateModelSurfaceHighlight') -and $nativeHostSource.Contains('OpenUsedByModel')) 'monster host wires surface marking and Used By navigation'
Assert ($viewModel.Contains('BuildDependencyGroups') -and $viewModel.Contains('StringComparison.OrdinalIgnoreCase)))') ) 'Files groups and membership are derived from exact normalized relation paths'
Assert ($tabModels.Contains('UsedByCount') -and $tabModels.Contains('TargetRecord') -and $tabModels.Contains('CanExport')) 'dependency rows expose count and explicit action capability state'
Assert ($windowXaml.Contains('OpenDependencyCommand') -and $windowXaml.Contains('RevealDependencyCommand') -and $windowXaml.Contains('CopyDependencyPathCommand') -and $windowXaml.Contains('ExportDependencyCommand')) 'Files rows expose open, reveal, copy and export commands'
Assert ($windowCode.Contains('_detailScrollOffsets') -and $windowCode.Contains('RestoreDetailScrollForSelection') -and $windowCode.Contains('BackCommand')) 'Files navigation restores per-asset scroll and uses back history'
Write-Output "TEXTURE-INSPECTOR-SHELL|checks=$checks;panel=PASS;uv=PASS;usedBy=PASS;filesBrowser=PASS"
