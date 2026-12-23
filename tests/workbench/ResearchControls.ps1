if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Research control tests require -STA.'}
$repo=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$files=@('DqixDurableJson.cs','DqixPortableProject.cs','DqixExportRules.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs') | ForEach-Object {$(if (Test-Path -LiteralPath (Join-Path $repo $_) -PathType Leaf) { Join-Path $repo $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $repo ('src\DqixDesktop\' + $_) } ) })}
. "$repo\scripts\DqixHostCompile.ps1"
Add-DqixHostCoreTypes -Root $repo -Paths $files -References @('System.Windows.Forms')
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
