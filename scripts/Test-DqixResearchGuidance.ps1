<#
.SYNOPSIS
Synthetic control regression for optional Research guided help and persisted review details.
.DESCRIPTION
Uses the actual WinForms research panel controls and disposable metadata-only projects.
It never reads a ROM, prepared workspace, private checkpoint or the owner's project.
Opening/expanding/hiding help must not mutate the store, draft, pin or asset selection.
After save, close and reopen, selecting the stored proposal must show the linked local
review's reviewer, rationale and timestamp in the panel, not only the Reviewed state.
#>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with Windows PowerShell -STA.'}
. "$PSScriptRoot\..\tests\workbench\ResearchControls.ps1"

$root=Join-Path $env:LOCALAPPDATA ('Temp\opencode\rg-'+[guid]::NewGuid().ToString('N').Substring(0,6))
[void][IO.Directory]::CreateDirectory($root)
$script:checks=0
$form=$null
$panel=$null
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function C([string]$Name){return ResearchControl $panel $Name}
function InvokePanel([string]$Name){$panel.GetType().GetMethod($Name,[Reflection.BindingFlags]'NonPublic,Instance').Invoke($panel,@())|Out-Null}
function DraftSnapshot(){
    return [ordered]@{
        Name=(C 'ProposalName').Text;Author=(C 'Author').Text;Rationale=(C 'ProposalRationale').Text
        Reviewer=(C 'Reviewer').Text;ReviewRationale=(C 'ReviewRationale').Text
        Repository=(C 'ReferenceRepository').Text;Commit=(C 'ReferenceCommit').Text
        Region=[string](C 'ReferenceRegion').SelectedItem;Module=(C 'ReferenceModule').Text
        Address=(C 'ReferenceAddress').Text;Symbol=(C 'ReferenceSymbol').Text
        Manual=(C 'ManualReferenceAcknowledged').Checked
    }
}
function SameDraft($A,$B){
    foreach($key in $A.Keys){if([string]$A[$key] -cne [string]$B[$key]){return $false}}
    return $true
}
function VisibleRect([Windows.Forms.Control]$Control){
    if(!$Control.Visible){return [Drawing.Rectangle]::Empty}
    $rect=$Control.RectangleToScreen($Control.ClientRectangle)
    for($p=$Control.Parent;$null -ne $p;$p=$p.Parent){$rect=[Drawing.Rectangle]::Intersect($rect,$p.RectangleToScreen($p.ClientRectangle))}
    return $rect
}
function Reveal([Windows.Forms.Control]$Control){
    for($p=$Control.Parent;$null -ne $p;$p=$p.Parent){if($p -is [Windows.Forms.ScrollableControl] -and $p.AutoScroll){$p.ScrollControlIntoView($Control)}}
    [Windows.Forms.Application]::DoEvents()
}
try{
    $form=[Windows.Forms.Form]::new()
    $form.Text='DQIX SYNTHETIC research guidance test (owned window)'
    $form.Size=[Drawing.Size]::new(1000,750)
    $panel=[DqixResearchPanel]::new()
    $form.Controls.Add($panel)
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    $panel.ConfirmRecovery=[Func[string,bool]]{param($message) return $true}
    $panel.DefaultPortableRoot=Join-Path $root 'portable'
    $form.Show();[Windows.Forms.Application]::DoEvents()

    # Optional help is discoverable, named and closed initially.
    $toggle=C 'ToggleResearchGuide'
    $helpPanel=C 'ResearchGuidePanel'
    $helpBox=C 'ResearchGuideText'
    $helpDetail=C 'ToggleResearchGuideDetail'
    $helpSimple=C 'ShowResearchVerySimple'
    $helpHide=C 'HideResearchGuide'
    Check ($toggle -is [Windows.Forms.Button] -and $toggle.Visible -and $toggle.Enabled -and $toggle.TabStop) 'Guided help is a visible, enabled, tabbable action'
    Check ($toggle.AccessibleName -match 'Guided help' -and $toggle.AccessibleDescription -match 'changes no research') 'Guided help exposes an explanatory accessible name and no-mutation description'
    Check ($toggle.Text -notmatch '(?i)dummy|idiot|for dummies') 'Guided help uses a respectful label, not a dummies label'
    Check ($helpPanel -is [Windows.Forms.Panel] -and $helpPanel.AccessibleName -eq 'Guided research help' -and !$helpPanel.Visible) 'Guided help panel exists with an accessible name and starts hidden'
    Check ($helpBox.ReadOnly -and $helpBox.Multiline -and $helpBox.TabStop -and (C 'ToggleResearchGuideDetail').TabStop -and $helpHide.TabStop) 'Guided help text and its actions are read-only/multiline and keyboard reachable'

    SetResearch $panel 'ProjectName' 'Synthetic guidance project'
    ClickResearch $panel 'NewProject'
    Check ($null -ne $panel.Session -and $panel.Session.ProjectDirectory.Length -gt 0) ('disposable research project opens: '+$panel.StatusText)
    $project=$panel.Session.ProjectDirectory
    $panel.SelectAsset('asset:synthetic','Synthetic fixture texture')

    # A complete draft is present before help opens. It must remain byte/identity stable.
    $pin=[DqixResearchStore+CodeReference]::new()
    $pin.repository='dqix-synthetic-fixture/not-a-real-repository';$pin.commit='a'*40;$pin.region='USA';$pin.module='overlay_14';$pin.address='0x02100000';$pin.symbol='SyntheticGuidance'
    SetResearch $panel 'ProposalName' 'synthetic_guidance_hypothesis'
    SetResearch $panel 'Author' 'Synthetic guidance author'
    SetResearch $panel 'ProposalRationale' 'Observation only so far; no semantic proof and uncertainty remains explicit.'
    SetResearch $panel 'Reviewer' 'Synthetic local reviewer'
    SetResearch $panel 'ReviewRationale' 'Synthetic local review; no upstream acceptance or build validation.'
    SetResearch $panel 'ReferenceRepository' $pin.repository
    SetResearch $panel 'ReferenceCommit' $pin.commit
    (C 'ReferenceRegion').SelectedItem=$pin.region
    SetResearch $panel 'ReferenceModule' $pin.module
    SetResearch $panel 'ReferenceAddress' $pin.address
    SetResearch $panel 'ReferenceSymbol' $pin.symbol
    $draftBefore=DraftSnapshot
    $storeBefore=[DqixResearchStore]::ExportJson($panel.Session.Store)
    $assetBefore=$panel.Session.SelectedAssetId
    $proposalBefore=$panel.SelectedProposalId
    Check (!$proposalBefore -and (C 'Proposals').Rows.Count -eq 0) 'help test starts with no stored proposal'

    $toggle.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($helpPanel.Visible -and $helpBox.Visible) 'Guided help toggle opens the help panel'
    Check ($helpBox.Focused -or $helpBox.ContainsFocus) 'Opening guided help moves keyboard focus to the help text'
    Check ((C 'HideResearchGuide').Visible -and (C 'ToggleResearchGuideDetail').Visible) 'Guided help exposes visible hide and progressive-disclosure actions'
    $concise=$helpBox.Text.ToLowerInvariant()
    foreach($term in @('observation','hypothesis','citation','proof','region','revision','uncertainty','local review','save','import','conflict','build validation','record 2','not upstream acceptance','export')){
        Check ($concise.Contains($term)) ('concise help explains: '+$term)
    }
    Check ($concise.Contains('not whichever asset is selected')) 'concise help distinguishes the fixed numeric record 2 pilot from an arbitrary selected asset'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore) 'opening help leaves the research store unchanged'
    Check ($panel.Session.SelectedAssetId -eq $assetBefore -and $panel.SelectedProposalId -eq $proposalBefore) 'opening help leaves asset and proposal selection unchanged'
    Check (SameDraft $draftBefore (DraftSnapshot)) 'opening help leaves every editor/pin field and the manual acknowledgement unchanged'
    Check (!(C 'ManualReferenceAcknowledged').Checked -and (C 'Proposals').Rows.Count -eq 0) 'opening help does not acknowledge a manual reference or create a proposal'

    (C 'ToggleResearchGuideDetail').PerformClick();[Windows.Forms.Application]::DoEvents()
    $detail=$helpBox.Text.ToLowerInvariant()
    foreach($term in @('evidence limitations','standalone','flat public bundle','reference-index.json','not verification','save research','preview import','keep existing','use incoming','record 2')){
        Check ($detail.Contains($term)) ('detailed help explains: '+$term)
    }
    Check ((C 'ToggleResearchGuideDetail').Text -match 'concise') 'expanded help offers a concise-steps return action'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore -and (SameDraft $draftBefore (DraftSnapshot)) -and $panel.Session.SelectedAssetId -eq $assetBefore -and $panel.SelectedProposalId -eq $proposalBefore) 'expanding help mutates no store, draft, pin or selection'

    Check ($helpSimple.Visible -and $helpSimple.Enabled -and $helpSimple.TabStop -and $helpSimple.AccessibleName -match 'first-time') 'a separate, accessible very-simple first-time mode is discoverable'
    $helpSimple.PerformClick();[Windows.Forms.Application]::DoEvents()
    $verySimple=$helpBox.Text.ToLowerInvariant()
    Check ($verySimple -match 'super-simple first try' -and $verySimple.Contains('1. pick a picture') -and $verySimple.Contains('ask for help')) 'very-simple mode uses short numbered steps and invites questions'
    Check ($verySimple.Contains('call it a guess') -and $verySimple.Contains('does not prove your guess is right') -and $verySimple.Contains('local note')) 'very-simple wording preserves hypothesis, citation and local-review limits'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore -and (SameDraft $draftBefore (DraftSnapshot)) -and $panel.Session.SelectedAssetId -eq $assetBefore) 'very-simple guidance does not change research or the current draft'

    (C 'HideResearchGuide').PerformClick();[Windows.Forms.Application]::DoEvents()
    Check (!$helpPanel.Visible) 'Hide guided help closes the panel'
    Check ($toggle.Focused -or $toggle.ContainsFocus) 'Hiding guided help returns focus to the visible toggle'
    $toggle.PerformClick();[Windows.Forms.Application]::DoEvents()
    $toggle.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check (!$helpPanel.Visible -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $storeBefore) 'using the toggle itself opens and closes help without research mutation'

    # Create and save a proposal plus a linked local review through actual controls.
    (C 'ManualReferenceAcknowledged').Checked=$true
    ClickResearch $panel 'CreateProposal'
    Check ($panel.Session.Store.proposals.Count -eq 1) ('actual Create control stores the hypothesis: '+$panel.StatusText)
    $proposalId=$panel.SelectedProposalId
    Check ($null -ne $proposalId) 'created proposal is selected for local review'
    ClickResearch $panel 'ReviewProposal'
    Check ($panel.Session.Store.reviews.Count -eq 1 -and $panel.Session.Store.reviews[0].recordId -eq $proposalId) 'actual Review control links a local review to the selected proposal'
    ClickResearch $panel 'SaveResearch'
    $saved=[DqixResearchStore]::FromJson([IO.File]::ReadAllText($panel.Session.ResearchPath))
    $review=$saved.reviews[0]
    Check ($saved.proposals[0].claimState -eq 'Reviewed' -and $saved.proposals[0].buildValidationStatus -eq 'NotValidated') 'saved state keeps Reviewed separate from build validation'
    Check ($review.reviewer -eq 'Synthetic local reviewer' -and $review.rationale.Length -gt 0 -and $review.timestamp.Length -gt 0) 'saved review contains reviewer, rationale and timestamp'

    # Reopen and select the stored row; the review details must be discoverable in the panel.
    ClickResearch $panel 'CloseProject'
    Check ($null -eq $panel.Session) 'CloseProject releases the disposable lease'
    SetResearch $panel 'ProjectPath' $project
    ClickResearch $panel 'OpenProject'
    Check ($null -ne $panel.Session -and $panel.Session.Store.proposals[0].id -eq $proposalId) 'reopen restores the same proposal identity'
    $grid=C 'Proposals'
    Check ($grid.Rows.Count -eq 1) 'reopen shows the stored proposal row'
    $grid.ClearSelection();$grid.Rows[0].Selected=$true;$grid.CurrentCell=$grid.Rows[0].Cells[0]
    [Windows.Forms.Application]::DoEvents()
    Check ($panel.SelectedProposalId -eq $proposalId) 'selecting the reopened row selects the stored proposal'
    $evidence=(C 'ResearchEvidence').Text
    Check ($evidence.Contains('When: '+$review.timestamp)) 'reopened evidence shows the review timestamp label and value'
    Check ($evidence.Contains('Reviewer: '+$review.reviewer)) 'reopened evidence shows the review reviewer label and value'
    Check ($evidence.Contains('Rationale: '+$review.rationale)) 'reopened evidence shows the review rationale label and value'
    Check ($evidence.Contains('Local reviews: 1') -and $evidence.Contains('not upstream acceptance')) 'reopened evidence labels the count and local-only review meaning'
    $summary=(C 'SelectedReviewSummary').Text
    Check ($summary.Contains('1 review') -and $summary.Contains($review.reviewer) -and $summary.Contains($review.timestamp)) 'review history summary names the latest stored reviewer and timestamp'
    $historyJump=C 'ShowReviewHistory'
    $historyJumpRect=VisibleRect $historyJump
    Check ($historyJump.Visible -and $historyJump.AccessibleName -eq 'Show review history' -and $historyJumpRect.Width -gt 0 -and $historyJumpRect.Height -gt 0) 'Show review history is visibly reachable before scrolling the proposal editor'
    $historyJump.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($historyJump.Visible -and $historyJump.AccessibleName -eq 'Show review history' -and ((C 'ResearchEvidence').Focused -or (C 'ResearchEvidence').ContainsFocus)) 'an explicit Show review history action navigates focus to the selected proposal review details'

    # Supported minimum size with help open: required actions remain reachable by scrolling.
    $form.ClientSize=[Drawing.Size]::new(370,560);$form.PerformLayout();[Windows.Forms.Application]::DoEvents()
    $toggle.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($helpPanel.Visible -and $helpBox.Height -ge 80 -and $helpBox.Width -ge 120) 'guided help remains readable at the supported minimum size'
    $right=$helpPanel.Parent
    Check ($right -is [Windows.Forms.FlowLayoutPanel] -and $right.AutoScroll) 'help keeps the editor column scrollable instead of collapsing required actions'
    foreach($name in @('CreateProposal','UpdateProposal','ReviewProposal','Reviewer','ReviewRationale')){
        Check ((C $name).Height -gt 0 -and (C $name).Width -gt 0) ('required action/field keeps nonzero layout: '+$name)
    }
    Reveal (C 'ReviewProposal')
    $visibleReview=VisibleRect (C 'ReviewProposal')
    Check ($visibleReview.Width -gt 0 -and $visibleReview.Height -gt 0) 'required review action is reachable in a visible viewport with help open'
    Reveal $helpHide
    $visibleHide=VisibleRect $helpHide
    Check ($visibleHide.Width -gt 0 -and $visibleHide.Height -gt 0) 'guided help hide action remains reachable at minimum size'
    $helpHide.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check (!$helpPanel.Visible -and $helpBox.Text.Length -gt 0) 'hiding help at minimum size retains its text for the next open'

    Write-Output "PASS: $script:checks synthetic research guidance checks. Evidence: $root"
}finally{
    if($null -ne $panel){try{if($null -ne $panel.Session){$panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No};$panel.TryCloseSession()|Out-Null}}catch{}}
    if($null -ne $form){try{$form.Dispose()}catch{}}
}
