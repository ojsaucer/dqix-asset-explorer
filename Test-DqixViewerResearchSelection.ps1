<# Synthetic main-form selection -> leased research regression. No ROM preparation. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh PowerShell STA process.'}
Push-Location $PSScriptRoot
try { & "$PSScriptRoot\CompileAll2.ps1" } finally { Pop-Location }
. "$PSScriptRoot\tests\workbench\ResearchFixture.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\vrs-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$libraryRoot=Join-Path $tmp 'library';[void][IO.Directory]::CreateDirectory($libraryRoot)
$script:checks=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Control([string]$Name){$found=$panel.Controls.Find($Name,$true);if($found.Length -ne 1){throw "Missing research control: $Name"};return $found[0]}
function Input([string]$Name,[string]$Value){(Control $Name).Text=$Value}
function Click([string]$Name){
    $button=Control $Name
    for($parent=$button.Parent;$null -ne $parent;$parent=$parent.Parent){if($parent -is [Windows.Forms.TabPage]){$parent.Parent.SelectedTab=$parent}}
    [Windows.Forms.Application]::DoEvents()
    if(!$button.Enabled){throw "Disabled control: $Name | $($panel.StatusText)"}
    $button.PerformClick();[Windows.Forms.Application]::DoEvents()
}
$assets=@()
foreach($i in 1..2){
    $path=Join-Path $libraryRoot "synthetic-$i.png"
    $bitmap=[Drawing.Bitmap]::new(4,4)
    try{$bitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,($i*60),10,20));$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
    $pixels=[DqixTextureCatalog]::Read($path)
    $assets+=[pscustomobject]@{AssetId="asset:synthetic-$i";SourceTexture="Synthetic texture $i";PixelHash=$pixels.Hash;Path=$path;Category='Test';Width='4';Height='4';OccurrenceCount='0'}
}
$library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets,[Management.Automation.PSObject[]]@(),$libraryRoot,[string[]]@())
$viewer=[DqixTextureViewer]::new($library,(Join-Path $tmp 'selections'))
$panel=$viewer.GetType().GetField('researchPanel',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($viewer)
$panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
try{
    $viewer.Show();[Windows.Forms.Application]::DoEvents()
    $viewer.Inspect($library.Items[0])
    Check ($panel.Workflow.ProposalEditor.AssetId -eq 'asset:synthetic-1') 'actual main-form inspection reaches research before opening a project'
    $panel.DefaultPortableRoot=Join-Path $tmp 'portable'
    Input 'ProjectName' 'First synthetic project';Click 'NewProject'
    Check ($null -ne $panel.Session) ('actual main-form project creation opens session: '+$panel.StatusText)
    $first=$panel.Session.ProjectDirectory
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-1') 'opening a project adopts the actual previously selected asset'
    Check ([Object]::ReferenceEquals($panel.Workflow.Store,$panel.Session.Store)) 'workflow uses the current leased project store'
    $viewer.Inspect($library.Items[1])
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2') 'actual main-form inspection updates the durable research session'
    Check ([Object]::ReferenceEquals($panel.Workflow.ProposalEditor.Store,$panel.Session.Store)) 'main-form selection never reattaches the original borrowed store'
    $pin=New-ResearchFixturePin
    $panel.add_InvestigationAssetRequested([Action[string]]{param($id) $viewer.Inspect($library.ById[$id]);$image=$library.ReadNative($library.ById[$id]);try{$panel.SetInvestigationPreview($image)}finally{$image.Dispose()} })
    $choices=[Collections.Generic.List[Collections.Generic.KeyValuePair[string,string]]]::new()
    foreach($asset in $library.Items){$choices.Add([Collections.Generic.KeyValuePair[string,string]]::new($asset.Id,$asset.Name))}
    $panel.SetInvestigationBusy($false,'Synthetic investigation, not game evidence')
    $panel.ShowInvestigation('Synthetic source chain for control testing only.','Synthetic fixture record -> named member -> texture; no real-ROM claim.',$choices,[DqixResearchStore+CodeReference[]]@($pin))
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-1') 'investigation texture chooser uses the actual viewer selection bridge'
    (Control 'InvestigationAssets').SelectedIndex=1
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2') 'second investigated texture selects the corresponding research asset'
    Check ($null -ne (Control 'InvestigationPreview').Image) 'investigation shows a copied original texture preview'
    (Control 'InvestigationReferences').SelectedIndex=0
    Input 'ProposalName' 'synthetic_texture_role';Input 'Author' 'Synthetic author';Input 'ProposalRationale' 'Synthetic integration test, not real game evidence'
    # The main viewer independently revalidates real source observations before
    # handling its citation button. This synthetic presentation is not such a proof;
    # test the panel's copy operation directly, without bypassing real validation.
    $panel.ApplyInvestigationCitation()
    Check ((Control 'ProposalRationale').Text.Contains('Synthetic integration test') -and (Control 'ProposalRationale').Text.Contains($pin.commit)) 'source citation appends to rationale without replacing user text'
    Check (!(Control 'ManualReferenceAcknowledged').Checked) 'using a citation does not silently acknowledge the semantic naming hypothesis'
    (Control 'ManualReferenceAcknowledged').Checked=$true
    Input 'ReferenceRepository' $pin.repository;Input 'ReferenceCommit' $pin.commit;Input 'ReferenceModule' $pin.module;Input 'ReferenceAddress' $pin.address
    (Control 'ReferenceRegion').SelectedItem=$pin.region
    Click 'CreateProposal';Click 'SaveResearch'
    Check ($panel.Session.Store.proposals.Count -eq 1) 'actual selected texture can produce and save a hypothesis through controls'
    $proposal=$panel.Session.Store.proposals[0].id
    Check ($panel.Session.Store.proposals[0].entityId -eq 'asset:synthetic-2') 'saved proposal targets the texture selected in the main viewer'
    Input 'ProposalName' 'synthetic_unsaved_edit'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Cancel}
    $viewer.Inspect($library.Items[0])
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2' -and (Control 'ProposalName').Text -eq 'synthetic_unsaved_edit') 'Cancel preserves draft and research selection while browsing another texture'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Yes}
    $viewer.Inspect($library.Items[0])
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-1') 'explicit store-in-memory confirmation permits research navigation'
    Check ($panel.Session.Store.proposals[0].proposedName -eq 'synthetic_unsaved_edit' -and $panel.Session.Store.proposals[0].entityId -eq 'asset:synthetic-2') 'navigation stores draft against its original asset, never the incoming asset'
    Check ((Control 'ProposalName').Text -eq '' -and !(Control 'ManualReferenceAcknowledged').Checked) 'incoming asset does not inherit old editor text or acknowledged code reference'
    Check ($panel.Session.Dirty) 'stored draft still requires durable Save'
    Click 'SaveResearch'
    Input 'ProjectName' 'Second synthetic project';Click 'NewProject'
    $second=$panel.Session.ProjectDirectory
    Check ($second -ne $first -and $panel.Session.Store.proposals.Count -eq 0) 'project switch creates a distinct leased research store'
    $viewer.Inspect($library.Items[1])
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2' -and [Object]::ReferenceEquals($panel.Workflow.ProposalEditor.Store,$panel.Session.Store)) 'selection after project switch binds only the new session'
    Input 'ProjectPath' $first;Click 'OpenProject'
    Check ($panel.Session.Store.proposals[0].id -eq $proposal -and $panel.Session.Store.proposals[0].proposedName -eq 'synthetic_unsaved_edit') 'reopen retains saved proposal identity and draft edit'
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2') 'reopen retains the last main-viewer research selection'
    $viewer.Inspect($library.Items[0])
    Check ([Object]::ReferenceEquals($panel.Workflow.ProposalEditor.Store,$panel.Session.Store)) 'reopened project stays correctly bound after another inspection'
    Input 'ProposalName' 'unfinished history draft'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Cancel}
    Click 'Back'
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-1' -and (Control 'ProposalName').Text -eq 'unfinished history draft') 'Cancel back navigation retains editor and history position'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    Click 'Back'
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2' -and (Control 'ProposalName').Text -eq '') 'explicit discard allows back navigation without retargeting a draft'
    Click 'Forward'
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-1') 'forward navigation restores selected asset after cancelled back attempt'
    Click 'CloseProject'
    $viewer.Inspect($library.Items[1])
    Check ($null -eq $panel.Session -and $panel.Workflow.ProposalEditor.AssetId -eq 'asset:synthetic-2') 'closing research leaves normal asset browsing available'
    Write-Output "PASS: $script:checks main-viewer research selection checks. Synthetic evidence: $tmp"
}finally{
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    $viewer.Dispose()
}
