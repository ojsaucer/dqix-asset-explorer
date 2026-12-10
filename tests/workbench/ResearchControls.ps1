if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Research control tests require -STA.'}
$repo=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$files=@('DqixDurableJson.cs','DqixPortableProject.cs','DqixExportRules.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs') | ForEach-Object {Join-Path $repo $_}
Add-Type -Path $files -ReferencedAssemblies @('System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Runtime.Serialization','System.Xml')
function ResearchControl($Panel,[string]$Name){$found=$Panel.Controls.Find($Name,$true);if($found.Length -ne 1){throw "Missing/ambiguous actual control: $Name"};return $found[0]}
function ClickResearch($Panel,[string]$Name){
    $button=ResearchControl $Panel $Name
    for($p=$button.Parent;$null -ne $p;$p=$p.Parent){if($p -is [Windows.Forms.TabPage]){$p.Parent.SelectedTab=$p}}
    [Windows.Forms.Application]::DoEvents()
    Write-Verbose ("Actual control: "+$Name+" | "+$Panel.StatusText)
    if(!$button.Enabled){throw "Actual control disabled: $Name | $($Panel.StatusText)"}
    $button.PerformClick();[Windows.Forms.Application]::DoEvents()
}
function SetResearch($Panel,[string]$Name,[string]$Text){(ResearchControl $Panel $Name).Text=$Text}
