<# Host close/dispose contract; full control workflow is Test-DqixEndToEndWorkflow. #>
[CmdletBinding()]param()
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\tests\workbench\ResearchControls.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\research-host-'+[guid]::NewGuid().ToString('N').Substring(0,12));[void][IO.Directory]::CreateDirectory($tmp)
$window=[DqixResearchWindow]::new()
try{
    $window.DefaultPortableRoot=$tmp;$window.Show();[Windows.Forms.Application]::DoEvents()
    ClickResearch $window.Panel 'NewProject'
    if($null -eq $window.Panel.Session){throw $window.Panel.StatusText}
    $path=$window.Panel.Session.ProjectDirectory
    SetResearch $window.Panel 'ProposalName' 'Partial unsaved editor draft'
    $window.Panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Cancel}
    $window.Close();[Windows.Forms.Application]::DoEvents()
    if(!$window.Visible -or $null -eq $window.Panel.Session){throw 'normal host close lost dirty editor despite Cancel'}
    $window.Panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    $window.Close();[Windows.Forms.Application]::DoEvents()
    if(Test-Path -LiteralPath (Join-Path $path 'project.lock')){throw 'host close retained project lease'}
    'PASS: research host actual New / dirty-editor Cancel / Discard close releases lease'
}finally{$window.Dispose()}
