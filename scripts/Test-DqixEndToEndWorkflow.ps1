<# Actual owned WinForms controls + durable synthetic projects. No ROM/proof claim. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\tests\workbench\ResearchControls.ps1"
. "$PSScriptRoot\..\tests\workbench\ResearchFixture.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\research-controls-'+[guid]::NewGuid().ToString('N').Substring(0,12));[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0
function Assert([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++}
function Reject([scriptblock]$Action,[string]$Name){$bad=$false;try{& $Action|Out-Null}catch{$bad=$true};Assert $bad $Name}
$window=[DqixResearchWindow]::new();$window.Text='DQIX SYNTHETIC research control test (owned window)';$panel=$window.Panel
$panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
$panel.ConfirmRecovery=[Func[string,bool]]{param($message) return $true}
try {
    $window.Show();[Windows.Forms.Application]::DoEvents()
    Assert ($window.Visible -and $window.Handle -ne [IntPtr]::Zero) 'owned actual form is shown'
    $panel.DefaultPortableRoot=Join-Path $tmp 'portable';SetResearch $panel 'ProjectName' 'Synthetic project one'
    ClickResearch $panel 'NewProject'
    Assert ($null -ne $panel.Session) ('new project control opens exclusive session: '+$panel.StatusText)
    $first=$panel.Session.ProjectDirectory
    SetResearch $panel 'ProposalName' 'synthetic_monster_texture';SetResearch $panel 'ProposalRationale' 'Synthetic hypothesis for test only';SetResearch $panel 'Author' 'Synthetic author one'
    ClickResearch $panel 'CreateProposal'
    Assert ($panel.Session.Store.proposals.Count -eq 0) 'missing selected asset/reference blocked without mutation'
    $panel.SelectAsset('asset:synthetic','Synthetic fixture texture')
    ClickResearch $panel 'CreateProposal'
    Assert ($panel.Session.Store.proposals.Count -eq 0 -and $panel.StatusText -match 'hypothesis') 'no-proof state requires explicit manual acknowledgement'
    (ResearchControl $panel 'ManualReferenceAcknowledged').Checked=$true
    $pin=New-ResearchFixturePin
    SetResearch $panel 'ReferenceRepository' $pin.repository;SetResearch $panel 'ReferenceCommit' 'abc';SetResearch $panel 'ReferenceModule' $pin.module;SetResearch $panel 'ReferenceAddress' $pin.address
    (ResearchControl $panel 'ReferenceRegion').SelectedItem=$pin.region
    ClickResearch $panel 'CreateProposal'
    Assert ($panel.Session.Store.proposals.Count -eq 0) 'malformed manual pin cannot create proposal'
    SetResearch $panel 'ReferenceCommit' $pin.commit
    ClickResearch $panel 'CreateProposal'
    Assert ($panel.Session.Store.proposals.Count -eq 1) ('actual create handler stores proposal: '+$panel.StatusText)
    $id=$panel.Session.Store.proposals[0].id
    Assert ($id.StartsWith('proposal:') -and $panel.Session.Store.proposals[0].author -eq 'Synthetic author one') 'ID and authorship allocated at creation, not export'
    Assert ($panel.Session.Store.entities.Count -eq 2 -and $panel.Session.Store.relationships.Count -eq 1) 'manual hypothesis retains asset and scoped code identities'
    Assert ($panel.Session.Store.relationships[0].uncertainty -eq 'hypothesis' -and $panel.Session.Store.proposals[0].referenceProvenance -eq 'user-claim') 'synthetic input is never promoted to proof'
    ClickResearch $panel 'SaveResearch'
    Assert (!$panel.Session.Dirty -and (Test-Path -LiteralPath $panel.Session.ResearchPath)) 'actual Save control commits durable research'
    $saved=[IO.File]::ReadAllText($panel.Session.ResearchPath)
    ClickResearch $panel 'CloseProject'
    Assert ($null -eq $panel.Session -and !(Test-Path -LiteralPath (Join-Path $first 'project.lock'))) 'Close control releases session ownership'
    SetResearch $panel 'ProjectPath' $first;ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.Store.entities.Count -eq 2 -and $panel.Session.Store.relationships.Count -eq 1 -and $panel.Session.Store.proposals[0].id -eq $id) 'Open control restores every saved graph/proposal identity'
    Assert ($panel.Workflow.Store -eq $panel.Session.Store) 'workflow always references current session store'
    SetResearch $panel 'ProposalName' 'synthetic_edit_committed_by_save';SetResearch $panel 'ProposalRationale' 'Synthetic editor update committed by Save, not Export'
    ClickResearch $panel 'SaveResearch'
    Assert ($panel.Session.Store.proposals[0].proposedName -eq 'synthetic_edit_committed_by_save' -and !$panel.Session.Dirty) 'Save control commits pending editor changes before durable write'
    SetResearch $panel 'Reviewer' 'Synthetic reviewer two';SetResearch $panel 'ReviewRationale' 'Synthetic local review, no source proof or build validation'
    ClickResearch $panel 'ReviewProposal';ClickResearch $panel 'SaveResearch';ClickResearch $panel 'CloseProject'
    SetResearch $panel 'ProjectPath' $first;ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.Store.reviews.Count -eq 1 -and $panel.Session.Store.reviews[0].recordId -eq $id) 'review control persists proposal-linked review'
    Assert ($panel.Session.Store.proposals[0].history.Count -eq 1 -and $panel.Session.Store.reviews[0].reviewer -eq 'Synthetic reviewer two') 'review identity author and history survive close/reopen'
    Assert ($panel.Session.Store.proposals[0].claimState -eq 'Reviewed' -and $panel.Session.Store.proposals[0].buildValidationStatus -eq 'NotValidated') 'Reviewed remains local, separate from build validation'
    $report=Join-Path $first 'outputs\explicit-report.json';SetResearch $panel 'ReportPath' $report
    ClickResearch $panel 'ExportReport'
    Assert ((Test-Path -LiteralPath $report) -and (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($report,'.md')))) 'actual export writes chosen JSON and paired Markdown'
    $before=[DqixResearchStore]::ExportJson($panel.Session.Store)
    ClickResearch $panel 'ExportReport'
    Assert (@(Get-ChildItem -LiteralPath (Join-Path $first 'outputs') -Filter '*.json').Count -eq 2 -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $before) 'repeated export uses fresh paths without extra proposals or mutation'
    SetResearch $panel 'ReportPath' (Join-Path $first 'research\forbidden.json');ClickResearch $panel 'ExportReport'
    Assert (!(Test-Path -LiteralPath (Join-Path $first 'research\forbidden.json'))) 'export handler cannot act as durable research writer'
    SetResearch $panel 'ProjectName' 'Synthetic second project';ClickResearch $panel 'NewProject'
    $second=$panel.Session.ProjectDirectory
    Assert ($second -ne $first -and $panel.Session.Store.proposals.Count -eq 0) 'New control switches session/store without stale references'
    Assert (!(Test-Path -LiteralPath (Join-Path $first 'project.lock'))) 'switch releases previous lease'
    SetResearch $panel 'ImportPath' $report;ClickResearch $panel 'PreviewImport'
    Assert ($panel.Session.Store.proposals.Count -eq 0) 'actual import preview does not mutate store'
    ClickResearch $panel 'ApplyImport';ClickResearch $panel 'SaveResearch'
    Assert ($panel.Session.Store.entities.Count -eq 2 -and $panel.Session.Store.relationships.Count -eq 1 -and $panel.Session.Store.reviews.Count -eq 1) 'actual import preserves entities relationships proposals and reviews'
    $archive=Join-Path $second 'research\history'
    $archiveCount=@(Get-ChildItem -LiteralPath $archive -Filter '*.json').Count
    Assert ($archiveCount -eq 2) 'successful import retains raw prior and incoming packages through durable writer'
    $before=[DqixResearchStore]::ExportJson($panel.Session.Store)
    ClickResearch $panel 'PreviewImport';ClickResearch $panel 'ApplyImport'
    Assert ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $before) 'duplicate control import is lossless/nonmutating'
    Assert (@(Get-ChildItem -LiteralPath $archive -Filter '*.json').Count -eq $archiveCount) 'duplicate import does not create spurious history copies'
    $incoming=[DqixResearchStore]::FromJson([IO.File]::ReadAllText($report))
    $incoming.entities[0].label='Incoming explicit conflicting label'
    $incoming.proposals[0].rationale='Incoming explicit changed purpose rationale';$incoming.proposals[0].offset=0;$incoming.proposals[0].bitRange=[DqixResearchStore+BitRange]@{start=4;length=4};$incoming.proposals[0].claimState='Hypothesis'
    $conflictPath=Join-Path $tmp 'conflicts.json';[IO.File]::WriteAllText($conflictPath,[DqixResearchStore]::ExportJson($incoming))
    SetResearch $panel 'ImportPath' $conflictPath;ClickResearch $panel 'PreviewImport'
    $grid=ResearchControl $panel 'ImportConflicts'
    Assert ($grid.Rows.Count -eq 2) 'actual conflict grid contains entity and proposal decisions'
    ClickResearch $panel 'ApplyImport'
    Assert ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $before) 'unresolved conflicts refuse all mutation'
    foreach($row in $grid.Rows){$row.Cells['Choice'].Value=if($row.Cells['Type'].Value -eq 'Entity'){'Keep existing'}else{'Use incoming'}}
    ClickResearch $panel 'ApplyImport'
    Assert ($panel.Session.Store.entities[0].label -eq 'Synthetic fixture texture' -and $panel.Session.Store.proposals[0].bitRange.start -eq 4) 'actual per-conflict choices preserve existing entity and accept proposal fields'
    ClickResearch $panel 'SaveResearch';ClickResearch $panel 'CloseProject';SetResearch $panel 'ProjectPath' $second;ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.Store.proposals[0].bitRange.length -eq 4 -and $panel.Session.Store.reviews[0].recordId -eq $id) 'resolved semantic changes and linked history persist through reopening'
    # Import claims as well, through actual controls, to exercise all collections.
    $fixture=New-ResearchFixtureStore;$fixturePath=Join-Path $tmp 'claims-fixture.json';[IO.File]::WriteAllText($fixturePath,[DqixResearchStore]::ExportJson($fixture))
    SetResearch $panel 'ImportPath' $fixturePath;ClickResearch $panel 'PreviewImport';ClickResearch $panel 'ApplyImport';ClickResearch $panel 'SaveResearch'
    Assert ($panel.Session.Store.claims.Count -eq 1 -and $panel.Session.Store.proposals.Count -eq 2) 'claim records also retained through actual import controls'
    ClickResearch $panel 'CloseProject';SetResearch $panel 'ProjectPath' $second;ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.Store.claims.Count -eq 1 -and $panel.Session.Store.relationships.Count -eq 2) 'all collections survive full session reopen'
    $before=[DqixResearchStore]::ExportJson($panel.Session.Store)
    $corrupt=Join-Path $tmp 'corrupt.json';[IO.File]::WriteAllText($corrupt,'{"schemaVersion":2,"claims":[{}]}')
    SetResearch $panel 'ImportPath' $corrupt;ClickResearch $panel 'PreviewImport'
    Assert (!(ResearchControl $panel 'ApplyImport').Enabled -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $before) 'corrupt import control preview disables apply without mutation'
    Reject {[DqixResearchSession]::Open($second)} 'second research writer rejected while control session owns lease'
    SetResearch $panel 'ProposalName' 'unsaved_interrupted_edit';SetResearch $panel 'ProposalRationale' 'Synthetic interruption test';ClickResearch $panel 'UpdateProposal'
    $panel.SaveFaultInjector=[Action[string]]{param($stage) if($stage -eq 'after-stage'){throw [IO.IOException]::new('synthetic interrupted control save')} }
    ClickResearch $panel 'SaveResearch'
    Assert ($panel.Session.PendingRecovery -and !(ResearchControl $panel 'SaveResearch').Enabled) 'actual interrupted Save control exposes pending recovery and blocks writes'
    $panel.SaveFaultInjector=$null
    $panel.ConfirmRecovery=[Func[string,bool]]{param($message) return $false}
    ClickResearch $panel 'RecoverResearch'
    Assert ($panel.Session.PendingRecovery -and $panel.Session.Dirty) 'cancelled recovery retains unsaved memory and journal'
    $panel.ConfirmRecovery=[Func[string,bool]]{param($message) return $true}
    ClickResearch $panel 'RecoverResearch'
    Assert (!$panel.Session.PendingRecovery -and !$panel.Session.Dirty -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $before) 'explicit recovery control reloads original saved state without deleting evidence'
    SetResearch $panel 'ProposalName' 'unsaved_switch_edit';SetResearch $panel 'ProposalRationale' 'Retain on invalid switch';ClickResearch $panel 'UpdateProposal'
    $dirty=[DqixResearchStore]::ExportJson($panel.Session.Store)
    SetResearch $panel 'ProjectPath' (Join-Path $tmp 'not-a-project');ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.ProjectDirectory -eq $second -and [DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $dirty) 'invalid replacement session cannot abandon dirty current store'
    $futureId=[DqixPortableProject]::CreateProject($panel.DefaultPortableRoot,'Future synthetic research')
    $future=Join-Path $panel.DefaultPortableRoot ('projects\'+$futureId)
    $futureRaw=$before.Replace('"schemaVersion":2','"schemaVersion":999');[IO.File]::WriteAllText((Join-Path $future 'research\research.json'),$futureRaw)
    SetResearch $panel 'ProjectPath' $future;ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.ProjectDirectory -eq $second -and $panel.Session.Dirty) 'newer replacement research cannot abandon dirty active session'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Cancel}
    ClickResearch $panel 'CloseProject'
    Assert ($null -ne $panel.Session -and $panel.Session.Dirty) 'Cancel close retains dirty session and ownership'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    ClickResearch $panel 'CloseProject'
    Assert ($null -eq $panel.Session -and [IO.File]::ReadAllText((Join-Path $second 'research\research.json')) -ceq $before) 'Discard closes without overwriting saved bytes'
    SetResearch $panel 'ProjectPath' $future;ClickResearch $panel 'OpenProject'
    Assert ($panel.Session.IsReadOnly -and !(ResearchControl $panel 'SaveResearch').Enabled -and (ResearchControl $panel 'ResearchEvidence').Text.Contains($futureRaw)) 'unsupported schema opens explicit raw read-only review with writes disabled'
    ClickResearch $panel 'CloseProject'
    Assert ([IO.File]::ReadAllText((Join-Path $future 'research\research.json')) -ceq $futureRaw) 'unsupported research original bytes survive review/close unchanged'
    SetResearch $panel 'ProjectPath' $second;ClickResearch $panel 'OpenProject'
    SetResearch $panel 'ProposalName' 'saved_by_explicit_close_confirmation';SetResearch $panel 'ProposalRationale' 'Save on normal close without losing pending editor text'
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::Yes}
    ClickResearch $panel 'CloseProject'
    Assert ($null -eq $panel.Session -and [IO.File]::ReadAllText((Join-Path $second 'research\research.json')).Contains('saved_by_explicit_close_confirmation')) 'normal close Save confirmation uses transaction service before releasing lease'
    Write-Output "PASS: $script:checks actual research control workflow checks. Evidence: $tmp"
} finally {$window.Dispose()}
