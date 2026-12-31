[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$hostSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'))
$browserSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelPreview.cs'))
$skinSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelRaster.cs'))
$script:checks = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Host "PASS: $Message"
}
function Body([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Method not found: $Signature" }
    $open = $Text.IndexOf('{', $start); $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq '{') { $depth++ }
        elseif ($Text[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $Text.Substring($open, $i - $open + 1) } }
    }
    throw "Unclosed method: $Signature"
}
$hierarchy = Body $hostSource 'private void RefreshBoneHierarchy()'
$facts = Body $hostSource 'private void UpdateBoneFacts()'
$picker = Body $browserSource 'public bool SelectJointAt('
$selection = Body $browserSource 'public void SelectJoint(int index)'
$rest = Body $hostSource 'private void StepFrame(int delta)'
$frameControls = Body $hostSource 'private void UpdateFrameControls()'
$clipPlay = Body $hostSource 'private void PlayClipOnce(ClipChoice clip, bool restart)'
Assert ($hierarchy.Contains('Header = "Joint "') -and !$hierarchy.Contains('JointNames')) 'hierarchy labels use only stored joint ordinals'
Assert ($hierarchy.Contains('mesh.JointParent![index]') -and $facts.Contains('Parent ID: ')) 'parent ids come from the stored parent table'
Assert ($hostSource.Contains('_boneTree.SelectionChanged') -and $hostSource.Contains('_modelBrowser.JointSelectionChanged += OnJointSelectionChanged')) 'tree selection and viewport selection share one selected joint'
Assert ($selection.Contains('JointSelectionChanged') -and $selection.Contains('index >= mesh.JointParent.Length')) 'selection validates stored joint ids and not vertex indices'
Assert ($hostSource.Contains('_modelBrowser.SelectJointAt(') -and $picker.Contains('JointWorldPositions')) 'viewport hit selection projects the current posed joint markers'
Assert ($facts.Contains('DqixModelSkin.JointLocalMatrix') -and $facts.Contains('0.000')) 'selected facts use sampled local transforms with fixed decimals'
Assert ($skinSource.Contains('public static Matrix3D JointLocalMatrix') -and $skinSource.Contains('SampleSmooth(tracks[i], seconds)')) 'local transform sampling uses the renderer clip tracks'
Assert ($frameControls.Contains('frames > 0 && !_restPoseActive') -and $rest.Contains('if (_restPoseActive) return')) 'rest pose disables slider and frame stepping'
Assert ($clipPlay.IndexOf('if (_restPoseActive)', [StringComparison]::Ordinal) -lt $clipPlay.IndexOf('BeginOneShot(clip, restart)', [StringComparison]::Ordinal) -and $clipPlay.Contains('return;')) 'clip selection is intercepted while Rest pose remains on'
Assert ($hostSource.Contains('selectedJointIndex') -and $browserSource.Contains('JointSelectionChanged(-1)') -or $browserSource.Contains('jointChanged(-1)')) 'model replacement clears the selected joint'
Assert ($hostSource.Contains('FindBoneNode(_boneTree.Items, jointIndex)') -and $hostSource.Contains('_boneTree.SelectedItem = selected') -and $hostSource.Contains('selected.IsSelected = true')) 'selected id is reflected by the matching hierarchy row'
Write-Host "RESULT: $script:checks focused bone-selection contract checks passed."
