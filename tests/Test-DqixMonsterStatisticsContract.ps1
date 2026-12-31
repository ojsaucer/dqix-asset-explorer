[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$model = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Models\ResourceRecord.cs'))
$tabs = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Models\TabModels.cs'))
$service = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Services\PreparedWorkspaceCatalogService.cs'))
$viewModel = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\ViewModels\MainWindowViewModel.cs'))
$view = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Views\MainWindow.axaml'))
$window = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Views\MainWindow.axaml.cs'))
$checks = 0
function Assert([bool]$ok,[string]$label) { if (!$ok) { throw "FAIL: $label" }; $script:checks++; Write-Host "PASS: $label" }
Assert ($model.Contains('List<DetailRow> Statistics') -and $model.Contains('List<StatisticGroup> StatisticsGroups')) 'grouped statistics are additive to the existing statistics collection'
Assert ($service.Contains('Counts and identity') -and $service.Contains('Combat') -and $service.Contains('Geometry') -and $service.Contains('Materials and textures') -and $service.Contains('Animation') -and $service.Contains('File layout')) 'statistics builder provides named, described groups by kind'
Assert ($service.Contains('state.Equals("Corroborated"') -and $service.Contains('status.Equals("Corroborated"') -and $service.Contains('value = "Unknown"')) 'unverified values are masked as Unknown while their status remains available'
Assert ($service.Contains('Stored zero is the semantic index sentinel') -and $service.Contains('Unknown (model byte offset not recorded)')) 'sentinel values and unavailable offsets are explicit'
Assert ($viewModel.Contains('StatisticGroups = record.StatisticsGroups.ToList()')) 'Statistics tab receives grouped data without changing other tab data'
Assert ($tabs.Contains('ShowRows => HasRows && !HasStatisticGroups')) 'legacy detail rows remain visible when no grouped statistics are supplied'
Assert ($view.Contains('IsExpanded="False"') -and $view.Contains('TextAlignment="Right"')) 'statistic rows start collapsed and values align right'
Assert ($view.Contains('Source: {0}') -and $view.Contains('Offset: {0}') -and $view.Contains('Status: {0}') -and $view.Contains('Click="OnCopyStatisticValue"')) 'expanded rows show source, offset, status, and a copy action'
Assert ($model.Contains('Label + ": " + DisplayValue') -and $window.Contains('SetTextAsync(row.CopyText)')) 'copy action writes the row label and displayed value to clipboard'
Write-Host "RESULT: $checks focused monster-statistics contract checks passed."
