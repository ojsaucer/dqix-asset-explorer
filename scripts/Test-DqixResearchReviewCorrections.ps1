<# Synthetic persisted-project citation/lifecycle regressions. No ROM or prepared workspace. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'STA required.'}
Push-Location (Split-Path -Parent $PSScriptRoot)
try{& "$PSScriptRoot\CompileAll2.ps1"}finally{Pop-Location}
$root=Join-Path $env:LOCALAPPDATA ('Temp\opencode\research-review-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($root)
$script:checks=0
function Check([bool]$Value,[string]$Name){if(!$Value){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function C([string]$Name){return $panel.Controls.Find($Name,$true)[0]}
function InvokePanel([string]$Name){$panel.GetType().GetMethod($Name,[Reflection.BindingFlags]'NonPublic,Instance').Invoke($panel,@())|Out-Null}
function AssertMatch {
    InvokePanel 'CheckStoredCitations'
    Check (@((C 'CitationResults').Items|Where-Object {$_ -match ': Match'}).Count -gt 0) 'synthetic reviewed-index match is present before invalidation'
}
function AssertInvalidated([string]$Context){Check ((C 'CitationResults').Items.Count -eq 0 -and (C 'CitationSummary').Text -match '^Citation check not current:') "$Context clears stale match rows and summary"}
function Draft([string]$Name){
    (C 'ProposalName').Text=$Name;(C 'Author').Text='Synthetic author';(C 'ProposalRationale').Text='Pin A evidence only'
    (C 'ReferenceRepository').Text=$pinA.repository;(C 'ReferenceCommit').Text=$pinA.commit;(C 'ReferenceRegion').SelectedItem=$pinA.region
    (C 'ReferenceModule').Text=$pinA.module;(C 'ReferenceAddress').Text=$pinA.address;(C 'ReferenceSymbol').Text=$pinA.symbol;(C 'ManualReferenceAcknowledged').Checked=$true
}
$form=[Windows.Forms.Form]::new();$form.Size=[Drawing.Size]::new(1000,750)
$panel=[DqixResearchPanel]::new();$form.Controls.Add($panel)
$panel.DefaultPortableRoot=Join-Path $root 'portable'
$panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($m) return [Windows.Forms.DialogResult]::No}
$panel.ConfirmRecovery=[Func[string,bool]]{param($m) return $true}
$pinA=[DqixResearchStore+CodeReference]::new();$pinA.repository='example/research';$pinA.commit='a'*40;$pinA.region='USA';$pinA.module='arm9';$pinA.address='0x02000000';$pinA.symbol='SyntheticA'
$pinB=[DqixResearchStore+CodeReference]::new();$pinB.repository='example/research';$pinB.commit='b'*40;$pinB.region='USA';$pinB.module='arm9';$pinB.address='0x02000004';$pinB.symbol='SyntheticB';$pinB.contentFingerprint='c'*64
$choices=[Collections.Generic.List[Collections.Generic.KeyValuePair[string,string]]]::new()
$choices.Add([Collections.Generic.KeyValuePair[string,string]]::new('asset:two','Synthetic two'))
$index=Join-Path $root 'synthetic-index.json'
$document=[ordered]@{FormatVersion=2;Repository='example/research';Commit=$pinA.commit;Region='USA';Modules=@('arm9');Overlays=@();SourceRanges=@();Symbols=@(@{Name=$pinA.symbol;Symbol=$pinA.symbol;Address=$pinA.address;Module='arm9';Status='resolved';Resolution='resolved';SourcePath='src/synthetic.cpp'})}
[IO.File]::WriteAllText($index,($document|ConvertTo-Json -Depth 8))
$panel.ReferenceIndexPath=$index
try{
    $form.Show();[Windows.Forms.Application]::DoEvents();InvokePanel 'NewProject'
    $panel.SelectAsset('asset:two','Synthetic two')
    $panel.ShowInvestigation('Synthetic B','Pin B evidence',$choices,[DqixResearchStore+CodeReference[]]@($pinB))
    (C 'InvestigationAssets').SelectedIndex=0;(C 'InvestigationReferences').SelectedIndex=0
    Check ((C 'UseInvestigationCitation').Enabled) 'new draft permits citation with explicit matching texture/function choices'
    $panel.SelectAsset('asset:other','Other')
    Check (!(C 'UseInvestigationCitation').Enabled) 'browse-away immediately disables citation action'
    $panel.SelectAsset('asset:two','Synthetic two')
    Check ((C 'UseInvestigationCitation').Enabled) 'browse-back immediately enables eligible draft citation action'
    $panel.SelectAsset('asset:two','Synthetic two')
    Check ((C 'UseInvestigationCitation').Enabled) 'same-identity SelectAsset refresh retains correct action state'

    # The citation action owns its failure state: over-length text must not leave a
    # pending citation, partial editor mutation, or a misleading "ready" status.
    $pendingField=$panel.GetType().GetField('investigationCitation',[Reflection.BindingFlags]'NonPublic,Instance')
    (C 'ProposalRationale').Text='x'*4096
    $overflowRationale=(C 'ProposalRationale').Text;$overflowCommit=(C 'ReferenceCommit').Text;$overflowModule=(C 'ReferenceModule').Text
    $overflowRejected=$false
    try{$panel.ApplyInvestigationCitation()}catch{$overflowRejected=$_.Exception.Message -match 'field limit'}
    Check $overflowRejected 'over-length citation application is refused'
    Check ((C 'InvestigationStatus').Text -match '^Citation not copied:' -and (C 'InvestigationStatus').Text -match 'field limit') 'over-length citation failure is reported at the investigation action'
    Check ($null -eq $pendingField.GetValue($panel) -and (C 'ProposalRationale').Text -ceq $overflowRationale -and (C 'ReferenceCommit').Text -ceq $overflowCommit -and (C 'ReferenceModule').Text -ceq $overflowModule) 'over-length citation leaves no pending citation or partial editor changes'
    Check ((C 'UseInvestigationCitation').Enabled) 'over-length citation failure refreshes the action back to eligible'
    (C 'ProposalRationale').Text='Short synthetic rationale'
    $panel.ApplyInvestigationCitation()
    $appliedRationale=(C 'ProposalRationale').Text
    Check ($appliedRationale.Contains($pinB.commit) -and $appliedRationale.Contains('Short synthetic rationale')) 'successful citation appends the immutable identity to the rationale'
    Check (!(C 'UseInvestigationCitation').Enabled -and (C 'UseInvestigationCitation').AccessibleDescription -match 'already copied') 'successful citation disables the action and explains why'
    $duplicateRejected=$false
    try{$panel.ApplyInvestigationCitation()}catch{$duplicateRejected=$_.Exception.Message -match 'already in the draft'}
    Check ($duplicateRejected -and (C 'ProposalRationale').Text -ceq $appliedRationale) 'a repeated citation action cannot append the same citation text twice'
    Check ($null -ne $pendingField.GetValue($panel) -and !(C 'UseInvestigationCitation').Enabled -and (C 'UseInvestigationCitation').AccessibleDescription -match 'already copied') 'a refused duplicate keeps the applied citation and disabled action'
    $thirdRejected=$false
    try{$panel.ApplyInvestigationCitation()}catch{$thirdRejected=$_.Exception.Message -match 'already in the draft'}
    $citationOccurrences=([regex]::Matches((C 'ProposalRationale').Text,[regex]::Escape($pinB.commit))).Count
    Check ($thirdRejected -and $citationOccurrences -eq 1 -and (C 'ProposalRationale').Text -ceq $appliedRationale) 'a third action still cannot append a duplicate after refusal'

    Draft 'existing_pin_A';InvokePanel 'Propose';InvokePanel 'SaveResearch'
    $originalProject=$panel.Session.ProjectDirectory;$researchPath=$panel.Session.ResearchPath
    $beforeStore=[DqixResearchStore]::ExportJson($panel.Session.Store);$beforeHash=(Get-FileHash $researchPath).Hash
    $beforeRationale=(C 'ProposalRationale').Text;$beforeCommit=(C 'ReferenceCommit').Text
    $panel.ShowInvestigation('Synthetic B','Pin B evidence',$choices,[DqixResearchStore+CodeReference[]]@($pinB))
    (C 'InvestigationAssets').SelectedIndex=0;(C 'InvestigationReferences').SelectedIndex=0
    Check ($null -ne $panel.SelectedProposalId -and !(C 'UseInvestigationCitation').Enabled -and (C 'UseInvestigationCitation').AccessibleDescription -match 'stored proposal') 'stored proposal explicitly disables citation replacement'
    $rejected=$false
    try{$panel.ApplyInvestigationCitation()}catch{$rejected=$_.Exception.Message -match 'new proposal draft'}
    Check $rejected 'direct citation application to stored proposal is guarded'
    Check ((C 'InvestigationStatus').Text -match '^Citation not copied:' -and (C 'InvestigationStatus').Text -match 'new proposal draft' -and $null -eq $pendingField.GetValue($panel)) 'stored-proposal refusal is reported at the investigation action without a pending citation'
    Check ((C 'ProposalRationale').Text -ceq $beforeRationale -and (C 'ReferenceCommit').Text -ceq $beforeCommit -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $beforeStore) 'refused pin B changes neither editor nor pin A store/evidence'
    Check ((Get-FileHash $researchPath).Hash -ceq $beforeHash) 'refused citation leaves persisted research byte-identical'
    InvokePanel 'SaveResearch'
    $persisted=[DqixResearchStore]::FromJson([IO.File]::ReadAllText($researchPath))
    Check ($persisted.proposals[0].codeReference.commit -eq $pinA.commit -and $persisted.proposals[0].rationale -eq 'Pin A evidence only' -and !$persisted.proposals[0].rationale.Contains('Pin B')) 'later Save cannot persist pin A with rejected pin B rationale'

    AssertMatch
    $panel.ReferenceIndexPath=Join-Path $root 'another-index.json';AssertInvalidated 'reference index context change'
    $panel.ReferenceIndexPath=$index;AssertMatch
    $panel.ShowSourceRepairMessage('Synthetic source context notification');AssertInvalidated 'project source context notification'
    AssertMatch
    (C 'ProposalName').Text='updated_pin_A';InvokePanel 'EditProposal';AssertInvalidated 'proposal update'
    AssertMatch
    (C 'ProposalRationale').Text='Edited pin A rationale';InvokePanel 'SaveResearch';AssertInvalidated 'Save committing an editor mutation'
    AssertMatch
    (C 'Reviewer').Text='Synthetic reviewer';(C 'ReviewRationale').Text='Local only';InvokePanel 'ReviewProposal';AssertInvalidated 'local review mutation'
    InvokePanel 'SaveResearch';AssertMatch
    InvokePanel 'RecoverResearch';AssertInvalidated 'recovery/reload'
    AssertMatch
    $incoming=[DqixResearchStore]::FromJson([DqixResearchStore]::ExportJson($panel.Session.Store))
    $incoming.proposals.Add([DqixResearchStore+FieldProposal]@{id='proposal:imported';entityId='asset:two';parentType='Asset';proposedName='imported_pin_A';rationale='Pin A evidence only';author='Importer';createdAt=[DqixResearchStore]::Now();updatedAt=[DqixResearchStore]::Now();referenceProvenance='user-claim';codeReference=$pinA})
    $importPath=Join-Path $root 'import.json';[IO.File]::WriteAllText($importPath,[DqixResearchStore]::ExportJson($incoming))
    (C 'ImportPath').Text=$importPath;InvokePanel 'PreviewImport'
    foreach($row in (C 'ImportConflicts').Rows){$row.Cells['Choice'].Value='Keep existing'}
    InvokePanel 'ApplyImport'
    Check ($panel.Session.Store.proposals.Count -eq 2) 'synthetic import adds a real new proposal'
    AssertInvalidated 'successful import mutation'
    InvokePanel 'SaveResearch';AssertMatch
    $panel.SelectAsset('asset:other','Other');$panel.SelectAsset('asset:two','Synthetic two');Draft 'third_pin_A';InvokePanel 'Propose'
    AssertInvalidated 'new proposal mutation'
    InvokePanel 'SaveResearch';AssertMatch
    (C 'ProjectName').Text='second project';InvokePanel 'NewProject';AssertInvalidated 'project switch'
    Check ($panel.Session.Store.proposals.Count -eq 0) 'replacement project has no previous project records'
    $panel.SelectAsset('asset:two','Synthetic two');Draft 'second_project_pin_A';InvokePanel 'Propose';InvokePanel 'SaveResearch';AssertMatch
    Check ($panel.TryCloseSession()) 'synthetic project closes successfully'
    AssertInvalidated 'project close'
    (C 'ProjectPath').Text=$originalProject;InvokePanel 'OpenProject';AssertInvalidated 'project reopen'
    Check ($panel.Session.Store.proposals.Count -eq 3) 'reopened original retains its own saved proposals'
    Write-Output "PASS: $script:checks synthetic research review correction checks. Evidence: $root"
}finally{$form.Dispose()}
