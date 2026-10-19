<# Opt-in actual-viewer pilot using existing prepared data. Never prepares/extracts a ROM. #>
[CmdletBinding()]param([Parameter(Mandatory=$true)][string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run a fresh PowerShell STA process.'}
$checkpoint=(Resolve-Path -LiteralPath $CheckpointPath).Path
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\mwp-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpoint -CacheDirectory (Join-Path $tmp 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$viewer=[DqixTextureViewer]::new($startup.Library,(Join-Path $tmp 'selections'))
$panel=$viewer.GetType().GetField('researchPanel',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($viewer)
$script:checks=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Control([string]$Name){$found=$panel.Controls.Find($Name,$true);if($found.Length -ne 1){throw "Missing control: $Name"};return $found[0]}
function Input([string]$Name,[string]$Value){(Control $Name).Text=$Value}
function Click([string]$Name){
    $button=Control $Name
    for($parent=$button.Parent;$null -ne $parent;$parent=$parent.Parent){if($parent -is [Windows.Forms.TabPage]){$parent.Parent.SelectedTab=$parent}}
    [Windows.Forms.Application]::DoEvents()
    if(!$button.Enabled){throw "Disabled control: $Name | $($panel.StatusText)"}
    $button.PerformClick();[Windows.Forms.Application]::DoEvents()
}
function PumpInvestigation{
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        $message=(Control 'InvestigationStatus').Text
        if($message -match '^Investigation unavailable:|^Investigation cancelled'){throw $message}
        if(!$viewer.MonsterInvestigationBusy){return}
        if($clock.Elapsed.TotalSeconds -gt 120){throw 'Bounded investigation timeout; no preparation retry allowed.'}
        Start-Sleep -Milliseconds 20
    }while($true)
}
$panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
try{
    $viewer.Show();[Windows.Forms.Application]::DoEvents()
    Check ($viewer.Visible -and $viewer.Handle -ne [IntPtr]::Zero) 'actual main viewer opens from existing prepared data'
    $panel.DefaultPortableRoot=Join-Path $tmp 'portable'
    Input 'ProjectName' 'Private source-backed pilot demonstration';Click 'NewProject'
    Check ($null -ne $panel.Session) ('actual research project is opened: '+$panel.StatusText)
    $project=$panel.Session.ProjectDirectory
    Click 'InvestigateMonsterPilot';PumpInvestigation
    $result=$viewer.LastMonsterInvestigation
    Check ($null -ne $result -and $result.DataChainComplete) 'actual source investigation button completes the bounded data chain'
    Check ($result.Monster.MonsterId -eq 2 -and $result.Monster.DisplayName.Length -gt 0 -and $result.Monster.ModelName.Length -gt 0) 'numeric record identity and names are observed rather than visually guessed'
    $ids=$result.ResolvedAssetIds()
    Check ($ids.Count -eq 2 -and @($result.AssetMatches | Where-Object Status -ne 'Exact').Count -eq 0) 'two native textures bind exactly to the existing browser catalog'
    Check ((Control 'InvestigationDetails').Text.Contains($result.ProofId) -and (Control 'InvestigationDetails').Text.Contains($result.NativeLeafSHA256)) 'UI displays the source-bound evidence identity and native resource hash'
    Check ($result.Limitations.Count -gt 0 -and (Control 'InvestigationDetails').Text.Contains('Limitations:')) 'UI discloses source-layout and semantic limitations'
    Check ((Control 'InvestigationReferences').SelectedIndex -eq -1) 'source function selection is explicit, not an automatic naming assignment'
    Check ($viewer.InspectedAssetId -eq $panel.Session.SelectedAssetId -and $ids -contains $panel.Session.SelectedAssetId) 'investigated texture is selected in both real viewer and project session'
    Check ($null -ne (Control 'InvestigationPreview').Image) 'actual original texture preview is shown inside the investigation'
    [DqixMonsterNamingPilot]::Revalidate($result,[Threading.CancellationToken]::None)
    Check $true 'published observation still revalidates before citation'
    $reference=@($result.SourceReferences | Where-Object Key -eq 'combat-model-loader')[0]
    $list=Control 'InvestigationReferences';$chosen=-1
    for($i=0;$i -lt $list.Items.Count;$i++){if($list.Items[$i].ToString().Contains($reference.Symbol)){$chosen=$i;break}}
    Check ($chosen -ge 0) 'reviewed combat loader is available as a source citation'
    $list.SelectedIndex=$chosen
    Input 'ProposalName' 'local_control_demo_candidate'
    Input 'Author' 'Automated local demonstration'
    Input 'ProposalRationale' 'Control demonstration only. This proposed semantic name has not been verified.'
    Click 'UseInvestigationCitation';PumpInvestigation
    Check ((Control 'ReferenceCommit').Text -eq $result.SourceCommit -and (Control 'ReferenceAddress').Text -eq $reference.BinaryStart) 'citation button revalidates inputs and copies the explicitly chosen pinned source'
    Check ((Control 'ProposalRationale').Text.Contains($result.ProofId) -and (Control 'ProposalRationale').Text.Contains('Control demonstration only')) 'proposal preserves user rationale plus source-bound evidence citation'
    Check ((Control 'ProposalRationale').Text.Contains($reference.ImmutableUrl) -and (Control 'ProposalRationale').Text.Contains($reference.SourceSHA256)) 'proposal retains immutable source lines and reviewed source-file hash'
    Check (!(Control 'ManualReferenceAcknowledged').Checked) 'source linkage does not silently approve a human naming hypothesis'
    (Control 'ManualReferenceAcknowledged').Checked=$true
    Click 'CreateProposal';Click 'SaveResearch'
    Check ($panel.Session.Store.proposals.Count -eq 1 -and !$panel.Session.Dirty) ('actual proposal is saved through durable writer: '+$panel.StatusText)
    $proposal=$panel.Session.Store.proposals[0];$id=$proposal.id
    Check ($proposal.entityId -eq $panel.Session.SelectedAssetId -and $proposal.codeReference.symbol -eq $reference.Symbol) 'saved proposal links the exact selected browser asset and reviewed code reference'
    Check ($proposal.claimState -eq 'Hypothesis' -and $proposal.referenceProvenance -eq 'user-claim' -and $proposal.buildValidationStatus -eq 'NotValidated') 'human proposal remains hypothesis, separate from resource observation and build validation'
    Input 'Reviewer' 'Automated local reviewer';Input 'ReviewRationale' 'Local workflow review only, not upstream semantic approval'
    Click 'ReviewProposal';Click 'SaveResearch'
    $report=Join-Path $project 'outputs\source-backed-demo.json';Input 'ReportPath' $report;Click 'ExportReport'
    Check ((Test-Path -LiteralPath $report) -and (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($report,'.md')))) 'actual export writes a metadata report and Markdown to a fresh private path'
    $export=[DqixResearchStore]::FromJson([IO.File]::ReadAllText($report))
    Check ($export.proposals[0].rationale.Contains($result.ProofId) -and $export.proposals[0].codeReference.commit -eq $result.SourceCommit) 'shareable report retains proof identity and exact source pin'
    Click 'CloseProject';Input 'ProjectPath' $project;Click 'OpenProject'
    Check ($panel.Session.Store.proposals[0].id -eq $id -and $panel.Session.Store.reviews[0].recordId -eq $id) 'source-backed proposal and linked local review survive durable reopen'
    (Control 'InvestigationAssets').SelectedIndex=1
    Check ($panel.Session.SelectedAssetId -eq $ids[1] -and $viewer.InspectedAssetId -eq $ids[1]) 'second native texture is independently navigable after reopening'
    Click 'CloseProject'
    Write-Output "PASS: $script:checks real-data main-viewer workflow checks. Private reports retained outside release: $tmp"
}finally{
    $panel.ConfirmSaveDiscardCancel=[Func[string,Windows.Forms.DialogResult]]{param($message) return [Windows.Forms.DialogResult]::No}
    try{$viewer.Dispose()}catch{Write-Warning ('Owned test window cleanup failed: '+$_.Exception.Message)}
    if($null -ne $startup.Library.Catalog){$startup.Library.Catalog.Dispose()}
}
