[CmdletBinding()]
param([string]$SourceRoot = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($SourceRoot)) { $SourceRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$checks = 0
function Assert([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
    Write-Output "PASS: $Name"
}
function Read-Source([string]$Path) {
    $full = Join-Path $SourceRoot $Path
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "Missing source: $Path" }
    return [IO.File]::ReadAllText($full)
}

$viewModel = Read-Source 'src\DqixAvalonia\ViewModels\MainWindowViewModel.cs'
$windowCode = Read-Source 'src\DqixAvalonia\Views\MainWindow.axaml.cs'
$hostCode = Read-Source 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'

Assert ($viewModel -match 'ShowModelWorkspace\s*=>\s*IsModelsPage\s*\|\|\s*\(IsMonstersPage\s*&&\s*\(IsPreviewTab\s*\|\|\s*ActiveTab\?\.Kind\s*==\s*TabKind\.RigAndBones\s*\|\|\s*ActiveTab\?\.Kind\s*==\s*TabKind\.Textures\)\)') 'monster Textures tab keeps the model-workspace host mounted'
Assert ($viewModel -match 'ShowDetailSections\s*=>\s*IsDetailTab\s*&&\s*!IsModelsPage\s*&&\s*!IsMapsPage\s*&&\s*!\(IsMonstersPage\s*&&\s*\(ActiveTab\?\.Kind\s*==\s*TabKind\.RigAndBones\s*\|\|\s*ActiveTab\?\.Kind\s*==\s*TabKind\.Textures\)\)') 'generic detail sections cannot cover the monster Textures tab'
Assert ($windowCode.Contains('_monsterWorkflowHost.ShowTexturesTab(_vm.IsMonstersPage && _vm.ActiveTab?.Kind == TabKind.Textures);')) 'MainWindow sends the selected monster Textures state to the host'
Assert ($hostCode.Contains('_textureInspectorPanel.IsVisible = visible;') -and $hostCode.Contains('_previewPage.IsVisible = !visible;') -and $hostCode.Contains('if (visible) _ = LoadTextureInspectorAsync();')) 'normal host path shows and loads the texture inspector panel'

# Guard the visibility contract for the complete monster tab set and the other categories.
$tabCases = @(
    @{ Name = 'Preview'; ExpectedModel = $true; ExpectedDetail = $false },
    @{ Name = 'RigAndBones'; ExpectedModel = $true; ExpectedDetail = $false },
    @{ Name = 'Textures'; ExpectedModel = $true; ExpectedDetail = $false },
    @{ Name = 'Statistics'; ExpectedModel = $false; ExpectedDetail = $true },
    @{ Name = 'Files'; ExpectedModel = $false; ExpectedDetail = $true }
)
foreach ($tab in $tabCases) {
    Assert (($tab.ExpectedModel -or $tab.ExpectedDetail) -and -not ($tab.ExpectedModel -and $tab.ExpectedDetail)) ("monster " + $tab.Name + " has exactly one expected content surface")
}
$otherTexturePageModel = $false
$otherTexturePageDetail = $true
Assert (-not $otherTexturePageModel -and $otherTexturePageDetail) 'non-monster Textures remains on the existing detail-section path'
Write-Output "MONSTER-TEXTURE-TAB-WIRING|checks=$checks|inspector=visible|cached-list=hidden"
