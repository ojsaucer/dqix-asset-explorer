<# Synthetic main-form selection -> leased research regression. No ROM preparation. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh PowerShell STA process.'}
Push-Location (Split-Path -Parent $PSScriptRoot)
try { & "$PSScriptRoot\CompileAll2.ps1" } finally { Pop-Location }
. "$PSScriptRoot\..\tests\workbench\ResearchFixture.ps1"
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
$viewer.SuppressErrorDialogs=$true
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
    $choices=[Collections.Generic.List[Collections.Generic.KeyValuePair[string,string]]]::new()
    foreach($asset in $library.Items){$choices.Add([Collections.Generic.KeyValuePair[string,string]]::new($asset.Id,$asset.Name))}
    $panel.SetInvestigationBusy($false,'Synthetic investigation, not game evidence')
    $panel.ShowInvestigation('Synthetic source chain for control testing only.','Synthetic fixture record -> named member -> texture; no real-ROM claim.',$choices,[DqixResearchStore+CodeReference[]]@($pin))
    Check ((Control 'InvestigationAssets').SelectedIndex -eq -1) 'investigation publication does not implicitly change selected research asset'
    (Control 'InvestigationAssets').SelectedIndex=0
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-1') 'investigation texture chooser uses the actual viewer selection bridge'
    (Control 'InvestigationAssets').SelectedIndex=1
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2') 'second investigated texture selects the corresponding research asset'
    Check ($null -ne (Control 'InvestigationPreview').Image) 'investigation shows a copied original texture preview'
    # A tampered/missing native PNG must fail without leaving the previous
    # investigation preview visible as if it belonged to the new selection.
    $previewControl=Control 'InvestigationPreview'
    $tamperPath=$library.Items[1].Path
    $originalBytes=[IO.File]::ReadAllBytes($tamperPath)
    try{
        [IO.File]::WriteAllBytes($tamperPath,[Text.Encoding]::ASCII.GetBytes('not a PNG'))
        (Control 'InvestigationAssets').SelectedIndex=0
        Check ($null -ne $previewControl.Image) 'a valid investigated texture publishes a preview before the failure probe'
        (Control 'InvestigationAssets').SelectedIndex=1
        Check ($null -eq $previewControl.Image -and $panel.StatusText -match '^ERROR:') 'tampered investigation PNG clears the previous preview and reports the load failure'
        Check ((Control 'InvestigationStatus').Text -match '^Investigation asset unavailable:') 'tampered investigation PNG reports the failure at the texture chooser'
    }finally{[IO.File]::WriteAllBytes($tamperPath,$originalBytes)}
    (Control 'InvestigationAssets').SelectedIndex=0
    (Control 'InvestigationAssets').SelectedIndex=1
    Check ($null -ne $previewControl.Image) 'the restored investigated texture publishes a preview again'
    # Cancel at the unsaved-editor prompt must retain the previous investigation
    # target and must not publish a preview for the rejected incoming texture.
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Cancel}
    Input 'ProposalName' 'unsaved investigation cancel probe'
    $beforeCancelAsset=$panel.Session.SelectedAssetId
    (Control 'InvestigationAssets').SelectedIndex=0
    Check ($panel.Session.SelectedAssetId -eq $beforeCancelAsset -and $null -eq $previewControl.Image) 'Cancel retains the investigated texture and publishes no preview for the rejected selection'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    (Control 'InvestigationAssets').SelectedIndex=1
    Check ($null -ne $previewControl.Image) 'the original investigation target can be reselected after Cancel'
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
    # Actual main form, same process: the panel mutates project sources through the
    # session's own held lease. A second (cross-process) lease acquisition would fail.
    Check ($null -ne $panel.Session.Lease) 'the leased session exposes its held project lease read-only'
    $projectDir=$panel.Session.ProjectDirectory
    $romDir=Join-Path $projectDir 'rom';[void][IO.Directory]::CreateDirectory($romDir)
    $sourceBytes=New-Object byte[] 1024
    for($i=0;$i -lt 1024;$i++){$sourceBytes[$i]=[byte](($i*7+11)%251)}
    $seedSource=Join-Path $romDir 'seed.nds';[IO.File]::WriteAllBytes($seedSource,$sourceBytes)
    $sourceHash=[DqixDurableJson]::Hash($seedSource)
    [DqixPortableProject]::SetProjectRomSource($panel.Session.Lease,'owned-copy','rom\seed.nds',$sourceHash,1024)
    Remove-Item -LiteralPath $seedSource
    $relocatedSource=Join-Path $romDir 'relocated.nds';[IO.File]::WriteAllBytes($relocatedSource,$sourceBytes)
    $projectJson=Join-Path $projectDir 'project.json'
    $researchFile=Join-Path $projectDir 'research\research.json'
    $researchHash=[DqixDurableJson]::Hash($researchFile)
    $panel.ConnectProjectSource($relocatedSource)
    $manifest=[DqixDurableJson]::Parse([IO.File]::ReadAllText($projectJson))
    Check ($manifest['romSource']['relativePath'] -ceq 'rom\relocated.nds' -and $manifest['romSource']['fullHash'] -ceq $sourceHash -and $manifest['romSource']['sizeBytes'] -eq 1024) 'panel connect persists the verified in-project source as a project-relative romSource'
    Check ((Control 'ProjectSourceStatus').Text -match 'connected' -and (Control 'ProjectSourceStatus').Text -match [regex]::Escape('rom\relocated.nds')) 'project-source status reports the connected relative path'
    Check ((Control 'ConnectProjectSource').Enabled -and (Control 'ClearProjectSource').Enabled) 'a connected writable project enables both project-source controls'
    $externalDir=Join-Path $tmp 'external source directory';[void][IO.Directory]::CreateDirectory($externalDir)
    $externalSource=Join-Path $externalDir 'identical.nds';[IO.File]::WriteAllBytes($externalSource,$sourceBytes)
    $manifestBefore=[IO.File]::ReadAllText($projectJson)
    # With the stored in-project file absent, the accepted external path must stay
    # visible through the open session instead of reverting to missing.
    Remove-Item -LiteralPath $relocatedSource
    $panel.ConnectProjectSource($externalSource)
    Check ([IO.File]::ReadAllText($projectJson) -ceq $manifestBefore) 'an external identical source is accepted session-only and persists nothing'
    Check ($panel.StatusText -match 'not persisted' -and $panel.StatusText -match [regex]::Escape($externalSource)) 'the session-only acceptance is visible with the external path and no persistence'
    Check ($panel.Session.HasSessionSource -and $panel.Session.SessionSourcePath -ceq [DqixDurableJson]::SafePath($externalSource)) 'external acceptance retains the exact verified path in memory for the session'
    $sessionStatus=$panel.Session.GetProjectSourceStatus()
    Check ($sessionStatus.Connected -and $sessionStatus.Reason -eq 'connected' -and $sessionStatus.SessionOnly -and $sessionStatus.ResolvedPath -ceq [DqixDurableJson]::SafePath($externalSource) -and $sessionStatus.Kind -eq 'owned-copy' -and $sessionStatus.RelativePath -ceq 'rom\relocated.nds' -and $sessionStatus.ActualHash -ceq $sourceHash -and $sessionStatus.ActualBytes -eq 1024) 'session source status re-verifies the external file against the stored identity'
    Check ((Control 'ProjectSourceStatus').Text -match 'connected \(external, session-only\)' -and (Control 'ProjectSourceStatus').Text -match [regex]::Escape($externalSource)) 'project-source status shows the retained external path as session-only'
    $wrongSource=Join-Path $romDir 'wrong.nds'
    $wrongBytes=New-Object byte[] 1024;[Array]::Copy($sourceBytes,$wrongBytes,1024);$wrongBytes[0]=[byte]($wrongBytes[0]+1)
    [IO.File]::WriteAllBytes($wrongSource,$wrongBytes)
    $manifestBefore=[IO.File]::ReadAllText($projectJson)
    $panel.ConnectProjectSource($wrongSource)
    Check ([IO.File]::ReadAllText($projectJson) -ceq $manifestBefore) 'a wrong-hash in-project source is refused with project.json bytes unchanged'
    Check ($panel.StatusText -match 'differs|not connected') 'the refused source reports the local verification error in the panel status'
    Check ($panel.Session.HasSessionSource -and $panel.Session.SessionSourcePath -ceq [DqixDurableJson]::SafePath($externalSource)) 'a wrong-hash attempt leaves the accepted session source intact'
    Check ((Control 'ProjectSourceStatus').Text -match 'connected \(external, session-only\)' -and (Control 'ProjectSourceStatus').Text -match [regex]::Escape($externalSource)) 'a wrong-hash attempt leaves the session-only connected display intact'
    Remove-Item -LiteralPath $externalSource
    $expired=$panel.Session.GetProjectSourceStatus()
    Check (!$panel.Session.HasSessionSource -and !$expired.Connected -and $expired.Reason -eq 'missing') 'deleting the external file clears the session source on the next status read'
    Check ($expired.Message -match 'no longer verifies' -and $expired.Message -match 'missing' -and [IO.File]::ReadAllText($projectJson) -ceq $manifestBefore) 'an expired session source reports the stored missing reason and writes nothing'
    [IO.File]::WriteAllBytes($externalSource,$sourceBytes)
    $panel.ConnectProjectSource($externalSource)
    Check ($panel.Session.HasSessionSource -and $panel.Session.SessionSourcePath -ceq [DqixDurableJson]::SafePath($externalSource)) 'the recreated external file is accepted again for the session'
    [IO.File]::WriteAllBytes($relocatedSource,$sourceBytes)
    $panel.ConnectProjectSource($relocatedSource)
    Check (!$panel.Session.HasSessionSource) 'persisting the verified in-project source clears the external session source'
    Check ((Control 'ProjectSourceStatus').Text -match 'connected' -and (Control 'ProjectSourceStatus').Text -match [regex]::Escape('rom\relocated.nds') -and (Control 'ProjectSourceStatus').Text -notmatch 'session-only') 'status returns to the stored project-relative source after in-project persistence'
    $panel.ConfirmProjectSourceClear=[Func[string,bool]]{param($message) return $false}
    $manifestBefore=[IO.File]::ReadAllText($projectJson)
    $panel.ClearProjectSource()
    Check ([IO.File]::ReadAllText($projectJson) -ceq $manifestBefore -and [DqixPortableProject]::GetProjectSourceStatus($projectDir).Reason -eq 'connected') 'a declined source clear keeps the stored source and writes nothing'
    $panel.ConfirmProjectSourceClear=[Func[string,bool]]{param($message) return $true}
    $panel.ClearProjectSource()
    $cleared=[DqixDurableJson]::Parse([IO.File]::ReadAllText($projectJson))
    Check ($cleared.ContainsKey('romSource') -and $null -eq $cleared['romSource']) 'the panel clear removes only the romSource field'
    Check ([DqixDurableJson]::Hash($researchFile) -ceq $researchHash) 'the panel clear keeps research bytes'
    Check (Test-Path -LiteralPath $relocatedSource) 'the panel clear leaves the source file untouched'
    Check ((Control 'ProjectSourceStatus').Text -match 'no-source' -and !(Control 'ConnectProjectSource').Enabled -and !(Control 'ClearProjectSource').Enabled) 'a cleared project reports no-source and disables both project-source controls'
    Click 'CloseProject'
    $viewer.Inspect($library.Items[1])
    Check ($null -eq $panel.Session -and $panel.Workflow.ProposalEditor.AssetId -eq 'asset:synthetic-2') 'closing research leaves normal asset browsing available'
    Check ((Control 'ProjectSourceStatus').Text -match 'No project' -and !(Control 'ConnectProjectSource').Enabled -and !(Control 'ClearProjectSource').Enabled) 'closing the project reports no project and disables the source controls'
    Input 'ProjectPath' $projectDir;Click 'OpenProject'
    Check ($null -ne $panel.Session -and $panel.Session.Store.proposals[0].proposedName -eq 'synthetic_unsaved_edit') 'the research panel remains usable after session close/reopen'
    Check ((Control 'ProjectSourceStatus').Text -match 'no-source') 'the reopened project reports its no-source status'
    Write-Output "PASS: $script:checks main-viewer research selection checks. Synthetic evidence: $tmp"
}finally{
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    $viewer.Dispose()
}
