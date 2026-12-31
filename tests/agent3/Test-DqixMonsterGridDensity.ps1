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
$preferences = Read-Source 'src\DqixAvalonia\Models\AppPreferences.cs'
$viewModel = Read-Source 'src\DqixAvalonia\ViewModels\MainWindowViewModel.cs'
$window = Read-Source 'src\DqixAvalonia\Views\MainWindow.axaml.cs'
$xaml = Read-Source 'src\DqixAvalonia\Views\MainWindow.axaml'
$theme = Read-Source 'src\DqixAvalonia\Styles\Theme.axaml'

Assert ($preferences.Contains('MonsterGridColumns { get; set; } = 3')) 'medium density has a persisted default'
Assert ($viewModel.Contains('Math.Clamp(_preferences.MonsterGridColumns, 2, 4)') -and $viewModel.Contains('_preferences.MonsterGridColumns = Math.Clamp(columns, 2, 4)')) 'stored density is clamped to the three supported column counts'
Assert ($window.Contains('OnMonsterGridSmallClick') -and $window.Contains('OnMonsterGridMediumClick') -and $window.Contains('OnMonsterGridLargeClick')) 'all three visible size steps have click handlers'
$densityMethod = [regex]::Match($window, '(?s)private void SetMonsterGridDensity\(int columns\)(.*?)(?=\r?\n    private )').Value
Assert ($densityMethod.Length -gt 0 -and $densityMethod.Contains('UpdateMonsterGridColumns') -and !$densityMethod.Contains('Thumbnail') -and !$densityMethod.Contains('LoadPreview')) 'density changes only layout and preferences, never requests a thumbnail'
Assert ($xaml.Contains('Columns="{Binding MonsterGridColumns}"') -and $xaml.Contains('MonsterGridDensityPanel') -and $xaml.Contains('Small thumbnails') -and $xaml.Contains('Medium thumbnails') -and $xaml.Contains('Large thumbnails')) 'size controls are visible with a bound grid column count'
Assert ($theme.Contains('ScrollViewer.densitySmall Border.monsterGridCardFrame') -and $theme.Contains('ScrollViewer.densityMedium Border.monsterGridCardFrame') -and $theme.Contains('ScrollViewer.densityLarge Border.monsterGridCardFrame')) 'small, medium and large steps change card height as well as columns'
Write-Output "MONSTER-GRID-DENSITY-CONTRACT|checks=$checks;steps=4,3,2;thumbnailGeneration=unchanged"
