[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixResearchWorkflow.ps1"
. "$PSScriptRoot\..\tests\workbench\ResearchFixture.ps1"
$script:checks=0
function Assert([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++}
function Reject([scriptblock]$Action,[string]$Name){$bad=$false;try{& $Action|Out-Null}catch{$bad=$true};Assert $bad $Name}
$store=New-ResearchFixtureStore;$wf=[DqixResearchWorkflow]::Create($store)
$wf.History.PushContext('q1','asset:one','ctx1','Explore')|Out-Null
$wf.History.PushContext('q2','asset:two','ctx2','Research')|Out-Null
Assert ($wf.History.Back().Query -eq 'q1' -and $wf.History.Forward().PreviewContext -eq 'ctx2') 'navigation preserves context both directions'
$editor=$wf.ProposalEditor;$editor.SelectAsset('asset:synthetic','Synthetic texture','',$store)
Assert (!$editor.ProposeName('test_name','test rationale',(New-ResearchFixturePin),'supported')) 'authorless proposal blocked'
$editor.Author='Synthetic author'
Assert ($editor.ProposeName('test_name','Synthetic manual hypothesis',(New-ResearchFixturePin),'verified')) 'complete synthetic editor proposal stored'
$id=$editor.ProposalId
Assert ($id.StartsWith('proposal:') -and $store.proposals.Count -eq 2) 'creation allocates unique persistent ID before export'
Assert ($editor.Uncertainty -eq 'hypothesis') 'editor cannot promote user-entered pin to verified'
Assert ($editor.ToFieldProposal($null).id -eq $id) 'materialization retains persistent ID'
Reject {$editor.ToFieldProposal('different-id')} 'persistent proposal cannot silently change identity'
Reject {$editor.MarkReviewed('','missing author')} 'anonymous review blocked'
$editor.MarkReviewed('Synthetic reviewer','Synthetic local review rationale')
Assert ($store.reviews.Count -eq 1 -and $store.reviews[0].recordId -eq $id) 'review persists against proposal ID, not asset'
Assert ($store.proposals[1].history.Count -eq 1 -and $store.proposals[1].claimState -eq 'Reviewed') 'review history and semantic state persisted together'
Assert ($editor.IsLocallyReviewed -and !$editor.IsUpstreamAccepted) 'local review never implies upstream acceptance'
Assert ($store.proposals[1].buildValidationStatus -eq 'NotValidated') 'local review never implies build validation'
$before=[DqixResearchStore]::ExportJson($store)
$incoming=[DqixResearchStore]::FromJson($before);$incoming.entities[0].label='Incoming changed label';$incoming.proposals[1].rationale='Incoming changed rationale'
$dialog=[DqixResearchWorkflow+ImportConflictDialogModel]::new();$dialog.Load($store,$incoming)
Assert ($dialog.Conflicts.Count -eq 2) 'dialog includes entity and proposal semantic conflicts'
$result=$dialog.Apply($store,$incoming,$null)
Assert (!$result.valid -and [DqixResearchStore]::ExportJson($store) -ceq $before) 'unresolved dialog cannot partially mutate target'
foreach($c in $dialog.Conflicts){$dialog.SetResolution($c.recordId,$c.recordType,[DqixResearchWorkflow+ConflictResolution]::KeepExisting)}
$result=$dialog.Apply($store,$incoming,$null)
Assert ($result.valid -and [DqixResearchStore]::ExportJson($store) -ceq $before) 'explicit keep-existing choices preserve complete original'
foreach($c in $dialog.Conflicts){$dialog.SetResolution($c.recordId,$c.recordType,[DqixResearchWorkflow+ConflictResolution]::ReplaceWithIncoming)}
$result=$dialog.Apply($store,$incoming,$null)
Assert ($result.valid -and [DqixResearchStore]::DetectConflicts($store,$incoming).Count -eq 0) 'explicit incoming choices use canonical atomic merge'
Assert ([DqixResearchWorkflow+UpstreamAcceptance]::ProposalLabel($store.proposals[1]) -match 'not accepted upstream') 'review label remains truthful'
$wf.Evidence.Load($store,'asset:synthetic');$wf.Relationships.Load($store,'asset:synthetic');$wf.Reviews.Load($store)
Assert ($wf.Evidence.Edges.Count -eq 1 -and $wf.Relationships.Outgoing.Count -eq 1 -and $wf.Reviews.Reviews.Count -eq 1) 'evidence/navigation/review models retain linked records'
Write-Output "PASS: $script:checks research workflow checks"
