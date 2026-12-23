<#
.SYNOPSIS
U1 actual-control research navigation acceptance and bounded UX audit.
.DESCRIPTION
Uses a tiny synthetic library and a disposable research project. It exercises the
real main form and research panel controls, records layout/accessibility findings,
and never reads a ROM, checkpoint or game asset. Font scaling is simulated; this is
not physical per-monitor DPI acceptance.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with Windows PowerShell -STA.'}
Push-Location (Split-Path -Parent $PSScriptRoot)
try { & "$PSScriptRoot\CompileAll2.ps1" } finally { Pop-Location }

$run=Join-Path $env:TEMP ('opencode\researchnav-'+[guid]::NewGuid().ToString('N').Substring(0,12))
$libraryRoot=Join-Path $run 'library'
[void][IO.Directory]::CreateDirectory($libraryRoot)
$script:checks=0
$findings=[Collections.Generic.List[object]]::new()
$script:viewports=[Collections.Generic.List[object]]::new()
$script:viewportArtifacts=[Collections.Generic.List[string]]::new()
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Control([string]$Name,[Windows.Forms.Control]$Root=$viewer){$found=$Root.Controls.Find($Name,$true);if($found.Length -ne 1){throw "Missing control: $Name"};return $found[0]}
function PanelControl([string]$Name){return Control $Name $panel}
function Pump([scriptblock]$Ready,[string]$Name,[int]$Seconds=60){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt $Seconds){throw "TIMEOUT: $Name"}
        Start-Sleep -Milliseconds 20
    }while($true)
}
function SelectResearchTab([int]$Index){$researchPages.SelectedIndex=$Index;[Windows.Forms.Application]::DoEvents()}
function FindLabels([Windows.Forms.Control]$Root){
    $result=@()
    foreach($child in $Root.Controls){
        if($child -is [Windows.Forms.Label]){$result+=$child}
        $result+=FindLabels $child
    }
    return $result
}
function Finding([int]$Rank,[string]$Area,[string]$Observation,[string]$Impact,[string]$Evidence){
    if($findings.Count -ge 6){return}
    $findings.Add([ordered]@{Rank=$Rank;Area=$Area;Observation=$Observation;Impact=$Impact;Evidence=$Evidence})
}
function SizeText([Windows.Forms.Control]$C){return ("{0}x{1}" -f $C.Width,$C.Height)}
function VisibleRect([Windows.Forms.Control]$C){
    if(!$C.Visible){return [Drawing.Rectangle]::Empty}
    $rect=$C.RectangleToScreen($C.ClientRectangle)
    for($p=$C.Parent;$null -ne $p;$p=$p.Parent){$rect=[Drawing.Rectangle]::Intersect($rect,$p.RectangleToScreen($p.ClientRectangle))}
    return $rect
}
function Reveal([Windows.Forms.Control]$C){
    for($p=$C.Parent;$null -ne $p;$p=$p.Parent){if($p -is [Windows.Forms.ScrollableControl] -and $p.AutoScroll){$p.ScrollControlIntoView($C)}}
    [Windows.Forms.Application]::DoEvents()
}
function CheckEvidenceViewport([string]$Label){
    SelectResearchTab 2
    Reveal (PanelControl 'InvestigationEvidencePanel')
    $d=VisibleRect $details;$p=VisibleRect $preview
    $script:viewports.Add([ordered]@{Condition=$Label;EvidenceWidth=$d.Width;EvidenceHeight=$d.Height;PreviewWidth=$p.Width;PreviewHeight=$p.Height})
    if($d.Height -lt 100 -or $p.Height -lt 100){for($c=$details;$null -ne $c;$c=$c.Parent){Write-Host ("LAYOUT {0}: bounds={1}; client={2}; viewport={3}" -f $c.Name,$c.Bounds,$c.ClientRectangle,(VisibleRect $c))}}
    Check ($d.Width -ge 150 -and $d.Height -ge 100 -and $p.Width -ge 120 -and $p.Height -ge 100) ("$Label evidence/preview usable clipped viewport: $($d.Width)x$($d.Height), $($p.Width)x$($p.Height)")
    $imageName='evidence-'+($Label -replace '[^a-zA-Z0-9]+','-')+'.png'
    $viewer.SaveWindowImage((Join-Path $run $imageName));$script:viewportArtifacts.Add($imageName)
    SelectResearchTab 0
    Reveal $goCitation
    $goCitation.PerformClick();[Windows.Forms.Application]::DoEvents()
    $v=VisibleRect $checkCitations
    Check ($v.Width -ge $checkCitations.ClientSize.Width -and $v.Height -ge $checkCitations.ClientSize.Height) "$Label citation jump reveals the entire citation action through all ancestor viewports"
}

# Tiny immutable synthetic library: no native game files or checkpoint are read.
$assets=@()
foreach($i in 1..3){
    $path=Join-Path $libraryRoot ("synthetic-{0}.png" -f $i)
    $bitmap=[Drawing.Bitmap]::new(4,4)
    try{
        $bitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,($i*60),10,20))
        $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
    }finally{$bitmap.Dispose()}
    $pixels=[DqixTextureCatalog]::Read($path)
    $assets+=[pscustomobject]@{AssetId="asset:synthetic-$i";SourceTexture="Synthetic texture $i";PixelHash=$pixels.Hash;Path=$path;ThumbnailPath=$path;Category='Test';Width='4';Height='4';OccurrenceCount='0'}
}
$pngHash=(Get-FileHash -LiteralPath $assets[0].Path -Algorithm SHA256).Hash
$library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets,[Management.Automation.PSObject[]]@(),$libraryRoot,[string[]]@())
$viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
$viewer.SuppressErrorDialogs=$true
$panel=$viewer.GetType().GetField('researchPanel',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($viewer)
$shell=$viewer.GetType().GetField('browserShell',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($viewer)
$panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
$panel.DefaultPortableRoot=Join-Path $run 'portable'
$primary=$null
try{
    $viewer.Show()
    Pump { $viewer.PageReady } 'synthetic viewer ready'
    $mode=Control 'ShellMode'
    Check ($mode.AccessibleName -eq 'Explore / research mode' -and $mode.Visible -and $mode.Enabled) 'actual mode control is visible, enabled and named'
    Check (!$shell.ShowTechnicalFields) 'Explore hides shared technical fields by default'
    $mode.PerformClick();[Windows.Forms.Application]::DoEvents()
    $inspectorTabs=Control 'InspectorTabs'
    Check ($shell.IsResearchMode -and $inspectorTabs.SelectedTab.Name -eq 'ResearchTab') 'actual mode control opens the Research inspector tab'
    Check ($panel.Visible -and [Object]::ReferenceEquals($panel.Shell,$shell)) 'research panel is visible and shares the shell model'

    $researchPages=PanelControl 'ResearchPages'
    $tabTexts=@($researchPages.TabPages|ForEach-Object {$_.Text})
    Check ($researchPages.TabPages.Count -eq 3 -and $tabTexts[0] -eq 'Proposals and local review' -and $tabTexts[1] -eq 'Import / export' -and $tabTexts[2] -eq 'Source investigation') 'three research sub-tabs expose proposals, exchange and source investigation'
    $openInvestigation=PanelControl 'OpenSourceInvestigation'
    Check ($openInvestigation.AccessibleName -eq 'Source investigation...' -and $openInvestigation.Visible -and $openInvestigation.Enabled) 'proposal page exposes a named Source investigation bridge'
    SelectResearchTab 0
    $openInvestigation.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($researchPages.SelectedIndex -eq 2) 'Source investigation bridge opens the investigation tab without running it'

    # A project is required before the investigation controls become meaningful.
    (PanelControl 'ProjectName').Text='U1 research navigation'
    $newProject=PanelControl 'NewProject'
    $newProject.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($null -ne $panel.Session -and $panel.Session.ProjectDirectory.Length -gt 0) ('disposable research project opens: '+$panel.StatusText)

    SelectResearchTab 2
    $investigate=PanelControl 'InvestigateMonsterPilot'
    $cancel=PanelControl 'CancelMonsterInvestigation'
    $useCitation=PanelControl 'UseInvestigationCitation'
    Check ($investigate.Visible -and $investigate.Enabled -and $investigate.AccessibleName -eq 'Investigate monster record 2') 'investigation action is reachable and named on the source-investigation tab'
    Check (!$cancel.Enabled -and !$useCitation.Enabled) 'cancel and citation actions start disabled until an investigation/citation exists'
    Check ($investigate.Text -match 'record 2' -and $investigate.AccessibleDescription -match 'record 2') 'investigation action discloses the bounded record 2 scope'

    $status=PanelControl 'InvestigationStatus'
    Check ($status.Text -match 'Bounded pilot: numeric record 2') 'investigation status states the bounded numeric pilot before any action'
    $details=PanelControl 'InvestigationDetails'
    $preview=PanelControl 'InvestigationPreview'
    $assetChoices=PanelControl 'InvestigationAssets'
    $referenceChoices=PanelControl 'InvestigationReferences'
    Check ($status.AccessibleName -eq 'Source investigation progress' -and $status.Text -match 'No ROM preparation') 'investigation status explains the read-only boundary before any action'
    Check ($details.AccessibleName -eq 'Source investigation evidence and limitations' -and $preview.AccessibleName -eq 'Original source-bound texture preview') 'observed evidence and preview expose accessible names'
    Check ($assetChoices.AccessibleName -eq 'Source-bound textures' -and $referenceChoices.AccessibleName -eq 'Relevant source functions') 'observed textures and source citations are separate named choice surfaces'

    # Selecting an observed asset identifies it in the session and in the proposals panel.
    $panel.SelectAsset('asset:synthetic-2','Synthetic texture 2');[Windows.Forms.Application]::DoEvents()
    $selectedLabel=@(FindLabels $panel|Where-Object {$_.Text -like '*asset:synthetic-2*'})|Select-Object -First 1
    Check ($null -ne $selectedLabel -and $selectedLabel.Text.Contains('Synthetic texture 2') -and $selectedLabel.Text.Contains('asset:synthetic-2')) 'selected asset identity is visibly written with label and id'
    Check ($selectedLabel.Name -eq 'SelectedResearchAsset' -and $selectedLabel.AccessibleName -eq 'Selected research asset') 'selected asset identity has a stable control name and accessible name'
    Check ($panel.Session.SelectedAssetId -eq 'asset:synthetic-2' -and $panel.Session.SelectedAssetLabel -eq 'Synthetic texture 2') 'selected asset identity is retained by the research session'
    $selectedControlName=if($null -ne $selectedLabel){[string]$selectedLabel.Name}else{''}
    $selectedAccessibleName=if($null -ne $selectedLabel){[string]$selectedLabel.AccessibleName}else{''}
    if([String]::IsNullOrEmpty($selectedControlName) -and [String]::IsNullOrEmpty($selectedAccessibleName)){
        Finding 4 'Understanding' 'Selected-asset identity is a free-text label with no control Name or AccessibleName.' 'Automation and assistive technology cannot locate the selected identity, and the label can be mistaken for static help text.' ('label text='+$selectedLabel.Text+'; Name='+$selectedControlName+'; AccessibleName='+$selectedAccessibleName)
    }

    $rationale=PanelControl 'ProposalRationale'
    $manual=PanelControl 'ManualReferenceAcknowledged'
    Check ($details.Visible -and !$rationale.Visible) 'observed investigation evidence is visually separate from the proposal form'
    SelectResearchTab 0
    Check (!$details.Visible -and $rationale.Visible) 'proposal form does not share the investigation evidence page'
    Check (!$manual.Checked) 'observed evidence never silently approves a semantic proposal'
    $storeBefore=[DqixResearchStore]::ExportJson($panel.Session.Store)

    # Proposal filter and shared browsing query stay distinct.
    $proposalFilter=PanelControl 'SearchProposals'
    $mainSearch=Control 'Search'
    $proposalFilter.Text='u1-filter-only';[Windows.Forms.Application]::DoEvents()
    Check ($shell.Query -eq 'u1-filter-only' -and $mainSearch.Text -eq '') 'proposal filter updates the shared query without overwriting the main browse search'
    $proposalFilter.Text='';[Windows.Forms.Application]::DoEvents()
    Check ($shell.Query -eq '' -and $mainSearch.Text -eq '') 'clearing the proposal filter leaves the main search untouched'
    # Equal result counts must not masquerade as completion of a new input.
    $generation=$viewer.CompletedSearchGeneration
    $mainSearch.Text='synthetic-1'
    Check ($viewer.CompletedSearchGeneration -eq $generation) 'search input does not advance the completed generation before debounce'
    Pump {$viewer.CompletedSearchGeneration -gt $generation -and $viewer.VisibleResultCount -eq 1} 'first synthetic search generation'
    $generation=$viewer.CompletedSearchGeneration
    $mainSearch.Text='synthetic-2'
    Check ($viewer.VisibleResultCount -eq 1 -and $viewer.CompletedSearchGeneration -eq $generation) 'equal stale result count exists but cannot satisfy a newer generation'
    Pump {$viewer.CompletedSearchGeneration -gt $generation -and $viewer.VisibleResultCount -eq 1} 'equal-count new search generation'
    Check ($viewer.CompletedSearchGeneration -gt $generation) 'equal-count query completes with a strictly newer search generation'
    $generation=$viewer.CompletedSearchGeneration;$mainSearch.Text=''
    Pump {$viewer.CompletedSearchGeneration -gt $generation -and $viewer.VisibleResultCount -eq 3 -and $viewer.PageReady} 'synthetic search reset'
    $panel.SelectAsset('asset:synthetic-2','Synthetic texture 2')

    # Inner-tab navigation retains the draft and selection.
    $proposalName=PanelControl 'ProposalName'
    $proposalName.Text='unsaved U1 draft'
    SelectResearchTab 2;SelectResearchTab 0
    Check ($proposalName.Text -eq 'unsaved U1 draft' -and $panel.Session.SelectedAssetId -eq 'asset:synthetic-2') 'switching research sub-tabs retains the draft and selected asset'
    Check ($panel.Session.Store.proposals.Count -eq 0 -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore) 'tab and asset navigation does not create or mutate a proposal'

    # Unavailable citation state is explicit, read-only and leaves the store unchanged.
    $panel.ReferenceIndexPath=Join-Path $run 'missing-reference-index.json'
    $citationSummary=PanelControl 'CitationSummary'
    $checkCitations=PanelControl 'CheckCitations'
    $checkCitations.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($citationSummary.Text -match '^Citation check unavailable:') 'missing reviewed citation index produces an explicit unavailable state'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore) 'unavailable citation check does not mutate the research store'
    $goCitation=PanelControl 'GoToCitationCheck'
    Check ($goCitation.Visible -and $goCitation.Enabled -and $goCitation.AccessibleName -eq 'Citation check...') 'proposal page exposes a named citation-check jump control'
    $goCitation.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($checkCitations.Focused -or $checkCitations.ContainsFocus) 'citation-check jump focuses the citation action'
    $visibleCitation=VisibleRect $checkCitations
    Check ($visibleCitation.Size -eq $checkCitations.ClientSize) 'citation-check jump makes the entire action visible, not only focused'
    $citationTop=$checkCitations.Top
    $citationPanelHeight=$panel.ClientSize.Height
    $panel.ReferenceIndexPath=$null

    # A synthetic library has no prepared workspace: the action must fail explicitly and stay idle.
    SelectResearchTab 2
    $investigate.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($null -ne $viewer.LastError -and $viewer.LastError -match 'prepared ROM workspace') 'investigation without prepared data reports an explicit unavailable reason'
    Check ($status.Text -match '^Investigation unavailable:' -and $status.Text -match 'prepared ROM workspace') 'investigation action itself shows the unavailable reason'
    Check (!$viewer.MonsterInvestigationBusy -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore) 'failed investigation stays idle and does not mutate research'
    $library.ModelOptions=[DqixModelOptions]::new()
    $library.ModelOptions.Workspace=$libraryRoot;$library.ModelOptions.CodeDirectory=Join-Path $run 'missing-source-index'
    $investigate.PerformClick()
    Pump {!$viewer.MonsterInvestigationBusy} 'asynchronous source-index failure'
    Check ($viewer.LastError -and $viewer.LastError -notmatch 'prepared ROM workspace' -and $status.Text -match '^Investigation unavailable:') 'worker failure replaces the stale viewer error and reports failure at the action'
    # Presentation-only success fixture: no proof seal or real investigation is claimed.
    $observation=[DqixMonsterNamingPilot+Result]::new();$observation.Monster=[DqixMonsterNamingPilot+Definition]::new()
    $observation.Monster.MonsterId=2;$observation.Monster.DisplayName='Synthetic presentation only'
    $viewer.GetType().GetMethod('PublishMonsterInvestigation',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($viewer,[object[]]@($observation))
    Check ([String]::IsNullOrEmpty($viewer.LastError) -and !$shell.HasError -and [String]::IsNullOrEmpty($shell.LastError)) 'successful result publication clears stale viewer and shell errors (synthetic presentation path only)'
    $privateFlags=[Reflection.BindingFlags]'NonPublic,Instance'
    $showError=$viewer.GetType().GetMethod('ShowError',$privateFlags)
    $showInvestigationError=$viewer.GetType().GetMethod('ShowInvestigationError',$privateFlags)
    $clearInvestigationError=$viewer.GetType().GetMethod('ClearInvestigationError',$privateFlags)
    $publish=$viewer.GetType().GetMethod('PublishMonsterInvestigation',$privateFlags)
    $shell.SetUnavailable('Synthetic non-texture section unavailable')
    $showInvestigationError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic investigation-owned error')))
    $publish.Invoke($viewer,[object[]]@($observation))
    Check ([String]::IsNullOrEmpty($viewer.LastError) -and $shell.IsUnavailable -and $shell.LastError -eq 'Synthetic non-texture section unavailable') 'investigation recovery restores prior non-texture shell state without inferring texture readiness'
    $showError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic unrelated preview error')))
    $publish.Invoke($viewer,[object[]]@($observation))
    Check ($viewer.LastError -eq 'Synthetic unrelated preview error' -and $shell.HasError -and $shell.LastError -eq $viewer.LastError) 'successful investigation never clears an unrelated preexisting viewer/shell error'
    $showInvestigationError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic investigation retry error')))
    $publish.Invoke($viewer,[object[]]@($observation))
    Check ($viewer.LastError -eq 'Synthetic unrelated preview error' -and $shell.LastError -eq $viewer.LastError) 'owned investigation error recovery preserves the earlier unrelated error'
    $showInvestigationError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic owned pending error')))
    $showError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic later unrelated error')))
    $publish.Invoke($viewer,[object[]]@($observation))
    Check ($viewer.LastError -eq 'Synthetic later unrelated error' -and $shell.HasError -and $shell.LastError -eq $viewer.LastError) 'an unrelated error arriving after investigation error ownership is not cleared by completion'
    $showInvestigationError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic same-text error')))
    $showError.Invoke($viewer,[object[]]@([InvalidOperationException]::new('Synthetic same-text error')))
    $publish.Invoke($viewer,[object[]]@($observation))
    Check ($viewer.LastError -eq 'Synthetic same-text error' -and $shell.HasError) 'error revisions prevent clearing an unrelated error even when its text matches an owned error'
    $library.ModelOptions=$null
    # Panel result/citation lifecycle can be exercised without any prepared data.
    $pin=[DqixResearchStore+CodeReference]::new()
    $pin.repository='example/research';$pin.commit=('a'*40);$pin.region='USA';$pin.module='arm9';$pin.address='0x02000000';$pin.symbol='Synthetic';$pin.contentFingerprint=('b'*64)
    $choices=[Collections.Generic.List[Collections.Generic.KeyValuePair[string,string]]]::new()
    $choices.Add([Collections.Generic.KeyValuePair[string,string]]::new('asset:synthetic-2','Synthetic texture 2'))
    $oldPreview=[Drawing.Bitmap]::new(4,4)
    try{$panel.SetInvestigationPreview($oldPreview)}finally{$oldPreview.Dispose()}
    Check ($null -ne $preview.Image) 'prior synthetic preview exists before replacing investigation results'
    $panel.ShowInvestigation('Synthetic observation','Synthetic evidence',$choices,[DqixResearchStore+CodeReference[]]@($pin))
    Check ($assetChoices.SelectedIndex -eq -1 -and $referenceChoices.SelectedIndex -eq -1 -and $null -eq $preview.Image -and !$useCitation.Enabled) 'new investigation never implicitly selects an asset, source function or preview'
    $assetChoices.SelectedIndex=0;$referenceChoices.SelectedIndex=0
    $panel.ApplyInvestigationCitation()
    Check ((PanelControl 'ReferenceCommit').Text -eq $pin.commit -and $rationale.Text.Contains($pin.contentFingerprint) -and !$manual.Checked) 'explicit citation choice copies immutable identity and fingerprint without approving a hypothesis'
    $pendingField=$panel.GetType().GetField('investigationCitation',[Reflection.BindingFlags]'NonPublic,Instance')
    Check ($null -ne $pendingField.GetValue($panel)) 'copied citation retains its structured pending identity'
    $panel.SetInvestigationBusy($true,'Synthetic retry',$true)
    Check ($null -eq $pendingField.GetValue($panel) -and $assetChoices.Items.Count -eq 0 -and $null -eq $preview.Image -and !$useCitation.Enabled) 'new investigation invalidates the prior pending citation and preview'
    $panel.ShowInvestigation('Synthetic failure','',$choices,[DqixResearchStore+CodeReference[]]@())
    $panel.SetInvestigationBusy($false,'Synthetic failure',$false)
    Check (!$useCitation.Enabled -and $null -eq $pendingField.GetValue($panel)) 'failure cannot reuse a prior citation'
    $panel.ShowInvestigation('Synthetic recovery','Synthetic evidence',$choices,[DqixResearchStore+CodeReference[]]@($pin))
    Check ($assetChoices.SelectedIndex -eq -1 -and $referenceChoices.SelectedIndex -eq -1 -and !$useCitation.Enabled) 'recovery requires fresh explicit choices'

    # Rapid inner-tab changes must not throw or lose the control tree.
    $indices=@(0,2,1)
    for($i=0;$i -lt 24;$i++){SelectResearchTab $indices[$i % 3]}
    SelectResearchTab 0
    Check ($researchPages.SelectedIndex -eq 0 -and $researchPages.TabPages.Count -eq 3 -and $null -ne (PanelControl 'InvestigationDetails')) '24 rapid research-tab changes leave a valid tab and intact controls'

    # Normal layout metrics and the supported minimum size.
    $viewer.Width=1300;$viewer.Height=740;$viewer.Refresh();[Windows.Forms.Application]::DoEvents()
    $normalPanel=SizeText $panel;$normalPages=$researchPages.Height
    $normalDetails=SizeText $details;$normalPreview=SizeText $preview
    CheckEvidenceViewport 'normal size'
    $viewer.SaveWindowImage((Join-Path $run 'research-normal.png'))
    $viewer.Width=980;$viewer.Height=650;$viewer.Refresh();$viewer.Update();[Windows.Forms.Application]::DoEvents()
    $minimumPanel=SizeText $panel;$minimumPages=$researchPages.Height
    Check ($viewer.Visible -and $viewer.ClientSize.Width -ge 900) 'minimum supported window remains open and responsive'
    CheckEvidenceViewport '980x650 minimum'
    $viewer.SaveWindowImage((Join-Path $run 'research-minimum.png'))
    $layoutCollapseRecorded=$false
    if($minimumPages -le 0){
        Finding 1 'Navigation' ('At the supported 980x650 minimum the research tab content collapses to '+$minimumPages+' px high.') 'The investigation action, evidence, proposal form and citation check are unreachable even though the viewer remains open.' ('panel='+$minimumPanel+'; ResearchPages height='+$minimumPages)
        $layoutCollapseRecorded=$true
    }
    $detailsHeight=[int](($normalDetails -split 'x')[1]);$previewHeight=[int](($normalPreview -split 'x')[1])
    if($detailsHeight -lt 100 -or $previewHeight -lt 100){
        Finding 3 'Understanding' ('At normal size the evidence text is '+$normalDetails+' and the preview is '+$normalPreview+'.') 'Evidence and limitations are too small to read alongside the proposal controls.' ('panel='+$normalPanel+'; details='+$normalDetails+'; preview='+$normalPreview)
    }
    $viewer.Width=1300;$viewer.Height=740;[Windows.Forms.Application]::DoEvents()

    # Theme propagation through the real research controls.
    $dark=$viewer.GetType().GetField('mainMenu',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer).Items['ViewMenu'].DropDownItems['ViewDarkTheme']
    $dark.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($panel.BackColor -eq [Drawing.Color]::FromArgb(32,34,40) -and $proposalFilter.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and $details.BackColor -eq [Drawing.Color]::FromArgb(38,41,47)) 'dark theme recolors the research panel, fields and evidence surface'
    $viewer.SaveWindowImage((Join-Path $run 'research-dark.png'))
    $dark.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($panel.BackColor -eq [System.Drawing.SystemColors]::Control -and $proposalFilter.BackColor -eq [System.Drawing.SystemColors]::Window) 'light theme restores the research controls'

    # Simulated font scaling, recorded honestly as a layout simulation.
    $viewer.Scale([Drawing.SizeF]::new(1.25,1.25));[Windows.Forms.Application]::DoEvents()
    $font125Pages=$researchPages.Height
    CheckEvidenceViewport 'simulated 1.25x scale'
    $viewer.SaveWindowImage((Join-Path $run 'research-font-125.png'))
    if($font125Pages -le 0 -and !$layoutCollapseRecorded){Finding 1 'Navigation' ('At simulated 1.25x font scaling the research tab content height is '+$font125Pages+' px.') 'Font scaling makes the research controls unreachable, not merely cramped.' ('ResearchPages height='+$font125Pages+'; panel='+(SizeText $panel));$layoutCollapseRecorded=$true}
    $viewer.Scale([Drawing.SizeF]::new(1.2,1.2));[Windows.Forms.Application]::DoEvents()
    $font150Pages=$researchPages.Height
    CheckEvidenceViewport 'simulated cumulative 1.5x scale'
    $viewer.SaveWindowImage((Join-Path $run 'research-font-150.png'))
    if($font150Pages -le 0 -and !$layoutCollapseRecorded){Finding 1 'Navigation' ('At simulated cumulative 1.5x font scaling the research tab content height is '+$font150Pages+' px.') 'The research content is unreachable at this simulated scale even though the window remains open.' ('ResearchPages height='+$font150Pages+'; panel='+(SizeText $panel));$layoutCollapseRecorded=$true}
    Check ($viewer.Visible -and $panel.Parent -ne $null) 'simulated cumulative 1.5x font scaling completes without an exception or detached panel'

    # Mnemonic uniqueness and accessible action names on the actual control tree.
    $mnemonics=@{}
    $duplicates=@()
    $actions=@()
    function Walk([Windows.Forms.Control]$Root){
        foreach($child in $Root.Controls){
            if($child -is [Windows.Forms.Button] -or $child -is [Windows.Forms.CheckBox] -or $child -is [Windows.Forms.TextBox] -or $child -is [Windows.Forms.ComboBox] -or $child -is [Windows.Forms.ListBox] -or $child -is [Windows.Forms.DataGridView]){
                $script:actions+=$child
                $text=[string]$child.Text
                if($text.Contains('&') -and !$text.Contains('&&')){
                    $index=$text.IndexOf('&')
                    if($index -ge 0 -and $index + 1 -lt $text.Length){
                        $key=$text.Substring($index+1,1).ToLowerInvariant()
                        if($mnemonics.ContainsKey($key)){$script:duplicates+=$key}else{$mnemonics[$key]=$child.Name}
                    }
                }
            }
            Walk $child
        }
    }
    $script:actions=@()
    $script:duplicates=@()
    Walk $panel
    Check ($duplicates.Count -eq 0) ('research controls contain no duplicate mnemonics: '+$mnemonics.Count+' mnemonic(s)')
    $unnamed=@($script:actions|Where-Object {[String]::IsNullOrWhiteSpace($_.AccessibleName)})
    Check ($script:actions.Count -gt 0 -and $unnamed.Count -eq 0) ('every research input/action exposes an accessible name; enumerated='+$script:actions.Count+'; unnamed='+(($unnamed|ForEach-Object {$_.Name}) -join ','))
    $unnamedProbe=[Windows.Forms.Button]::new()
    try{
        $panel.Controls.Add($unnamedProbe);$script:actions=@();Walk $panel
        Check (@($script:actions|Where-Object {[Object]::ReferenceEquals($_,$unnamedProbe) -and [String]::IsNullOrWhiteSpace($_.AccessibleName)}).Count -eq 1) 'accessibility walker includes an intentionally unnamed actionable control'
    }finally{$panel.Controls.Remove($unnamedProbe);$unnamedProbe.Dispose()}
    $viewer.SaveWindowImage((Join-Path $run 'research-font-final.png'))

    # Recorded artifacts are real images and the synthetic source bytes are untouched.
    $artifacts=@('research-normal.png','research-minimum.png','research-dark.png','research-font-125.png','research-font-150.png','research-font-final.png')+@($script:viewportArtifacts)
    $badArtifacts=@()
    foreach($name in $artifacts){
        $path=Join-Path $run $name
        if(!(Test-Path -LiteralPath $path)){$badArtifacts+=$name;continue}
        $image=$null
        try{$image=[Drawing.Image]::FromFile($path);if($image.Width -le 0 -or $image.Height -le 0){$badArtifacts+=$name}}catch{$badArtifacts+=$name}finally{if($null -ne $image){$image.Dispose()}}
    }
    Check ($badArtifacts.Count -eq 0) ('all '+$artifacts.Count+' recorded UI artifacts are readable images')
    Check ((Get-FileHash -LiteralPath $assets[0].Path -Algorithm SHA256).Hash -ceq $pngHash) 'all UI actions leave the synthetic source PNG byte-unchanged'
    Check ($findings.Count -eq 0) ('no residual automated UX findings; not human acceptance: '+$findings.Count)

    $metrics=[ordered]@{
        NormalPanel=$normalPanel;NormalResearchPagesHeight=$normalPages;NormalDetails=$normalDetails;NormalPreview=$normalPreview
        MinimumPanel=$minimumPanel;MinimumResearchPagesHeight=$minimumPages
        SimulatedFont125ResearchPagesHeight=$font125Pages;SimulatedFont150ResearchPagesHeight=$font150Pages
        CitationCheckTop=$citationTop;CitationColumnHeight=$citationPanelHeight
        ClippedEvidenceViewports=$script:viewports.ToArray()
        FindingsCount=$findings.Count;CheckCount=$script:checks
    }
    $sortedFindings=@($findings|Sort-Object {[int]$_.Rank})
    $audit=[ordered]@{
        SchemaVersion=1;Kind='dqix-u1-research-navigation-audit';GeneratedAt=[DateTime]::UtcNow.ToString('o')
        HumanReviewPerformed=$false;PhysicalDpiAcceptance='Not tested';RealInvestigationSuccess='Not tested; synthetic result presentation only'
        Scope='Owned WinForms research panel and main form; synthetic 4x4 PNG library and disposable project only; no ROM/checkpoint/game data; font scaling simulated, physical per-monitor DPI not claimed.'
        Checks=$script:checks;Metrics=$metrics;Findings=$sortedFindings
        Artifacts=@($artifacts|ForEach-Object {Join-Path $run $_})
    }
    [IO.File]::WriteAllText((Join-Path $run 'ux-audit.json'),($audit|ConvertTo-Json -Depth 8),(New-Object Text.UTF8Encoding($false)))
    Write-Output "PASS: $script:checks U1 research navigation checks; findings=$($findings.Count). Evidence: $run"
}catch{
    $primary=$_
    try{
        $failure=[ordered]@{SchemaVersion=1;Kind='dqix-u1-research-navigation-audit';Checks=$script:checks;Findings=$findings.ToArray();Error=$primary.Exception.ToString();Evidence=$run}
        [IO.File]::WriteAllText((Join-Path $run 'failure.json'),($failure|ConvertTo-Json -Depth 8),(New-Object Text.UTF8Encoding($false)))
    }catch{}
    throw
}finally{
    try{if($null -ne $viewer -and !$viewer.IsDisposed){$viewer.Dispose()}}catch{}
    try{if($null -ne $library -and $null -ne $library.Catalog){$library.Catalog.Dispose()}}catch{}
}
