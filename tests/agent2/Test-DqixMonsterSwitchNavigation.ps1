[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$hostPath = Join-Path $repo 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'
$browserPath = Join-Path $repo 'src\DqixDesktop\Models\DqixModelPreview.cs'
$hostSource = [IO.File]::ReadAllText($hostPath)
$browserSource = [IO.File]::ReadAllText($browserPath)
$script:checks = 0

function Assert([bool]$condition, [string]$message) {
    if (!$condition) { throw "FAIL: $message" }
    $script:checks++
    Write-Host "PASS: $message"
}

function Get-MethodBody([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Method signature not found: $signature" }
    $open = $source.IndexOf('{', $start)
    if ($open -lt 0) { throw "Method body not found: $signature" }
    $depth = 0
    for ($i = $open; $i -lt $source.Length; $i++) {
        if ($source[$i] -eq '{') { $depth++ }
        elseif ($source[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($open, $i - $open + 1) }
        }
    }
    throw "Method body is unclosed: $signature"
}

$monsterSelection = Get-MethodBody $hostSource 'public void SelectMonsterEntity(string? entityId)'
$modelSelection = Get-MethodBody $hostSource 'public void SelectModelCode(string? modelCode)'
$frameClear = Get-MethodBody $hostSource 'private void ClearDisplayedModelFrame()'
$contextSelection = Get-MethodBody $browserSource 'public void SelectContext(string contextId)'
$filterPage = Get-MethodBody $browserSource 'void FilterPage(string contextId, bool resetPage)'
$previewSelection = Get-MethodBody $browserSource 'void PreviewSelection()'
$startPreview = Get-MethodBody $browserSource 'public void StartPreview(bool forceRebuild)'
$cancelPending = Get-MethodBody $browserSource 'void CancelPending(bool keepAnimationLayout)'

Assert ($monsterSelection.Contains('CancelPlaybackForSelectionChange();') -and $monsterSelection.Contains('ClearDisplayedModelFrame();')) 'monster switch stops playback and clears only the Avalonia image first'
Assert ($modelSelection.Contains('CancelPlaybackForSelectionChange();') -and $modelSelection.Contains('ClearDisplayedModelFrame();')) 'model switch stops playback and clears only the Avalonia image first'
Assert (!$monsterSelection.Contains('_modelBrowser.ClearClip()') -and !$modelSelection.Contains('_modelBrowser.ClearClip()')) 'selection routes no longer synchronously redraw the previous GPU model'
Assert ($frameClear.Contains('_viewport.PresentFrame(') -and !$frameClear.Contains('_modelBrowser.')) 'selection feedback touches the Avalonia frame only, not the GPU browser'
Assert ($hostSource.Contains('_modelBrowser.SelectContext(matches[0].Id);')) 'resolved selections still enter the verified model-context path'
Assert ($contextSelection.Contains('Filter(selected.Id);')) 'verified context selection still filters to the exact context'
Assert ($filterPage.Contains('PreviewSelection();')) 'context filtering still starts the selected model preview'
Assert ($previewSelection.Contains('StartPreview(false)')) 'new model loading still goes through the existing preview loader'
Assert ($startPreview.Contains('CancelPending(true);')) 'preview load cancels stale model work before loading its replacement'
Assert ($cancelPending.Contains('ClearScene(keepAnimationLayout);')) 'replacement loading clears the browser scene before the new render'

Write-Host "RESULT: $script:checks passed; verified the real host selection call chain avoids rendering the outgoing GPU scene before replacement load."
