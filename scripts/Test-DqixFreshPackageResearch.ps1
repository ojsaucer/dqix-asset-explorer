<#
.SYNOPSIS
Candidate-specific research acceptance harness using packaged files only.
.DESCRIPTION
Runs the actual packaged viewer/research controls against an existing prepared
checkpoint. It never prepares a ROM, never copies game data, and never writes to
the checkpoint or source files. Research projects and reports are written only
under the explicit portable/output roots.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$AppDirectory,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$PortableRoot,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [ValidateSet('development','candidate')][string]$EvidenceLabel = 'development',
    [string]$DiagnosticLog
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run a fresh PowerShell STA process.' }

$script:checks = 0
$script:actions = [Collections.Generic.List[string]]::new()
function Check([bool]$Ok, [string]$Name) {
    if (!$Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Note([string]$Action) { $script:actions.Add($Action) }
function Hash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Write-Utf8([string]$Path, [string]$Text) {
    $directory = [IO.Path]::GetDirectoryName($Path)
    [void][IO.Directory]::CreateDirectory($directory)
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function SnapshotFiles([string[]]$Paths) {
    $result = [ordered]@{}
    foreach ($path in $Paths) { if (Test-Path -LiteralPath $path -PathType Leaf) { $result[$path] = Hash $path } }
    return ($result | ConvertTo-Json -Depth 3)
}
function Control([string]$Name) {
    $found = $panel.Controls.Find($Name, $true)
    if ($found.Length -ne 1) { throw "Missing control: $Name" }
    return $found[0]
}
function Input([string]$Name, [string]$Value) { (Control $Name).Text = $Value }
function Click([string]$Name) {
    $button = Control $Name
    for ($parent = $button.Parent; $null -ne $parent; $parent = $parent.Parent) {
        if ($parent -is [Windows.Forms.TabPage]) { $parent.Parent.SelectedTab = $parent }
    }
    [Windows.Forms.Application]::DoEvents()
    if (!$button.Enabled) { throw "Disabled control: $Name | $($panel.StatusText)" }
    $button.PerformClick(); [Windows.Forms.Application]::DoEvents()
}
function PumpInvestigation {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        $message = (Control 'InvestigationStatus').Text
        if ($message -match '^Investigation unavailable:|^Investigation cancelled') { throw $message }
        if (!$viewer.MonsterInvestigationBusy) { return }
        if ($clock.Elapsed.TotalSeconds -gt 180) { throw 'Bounded investigation timeout; no preparation retry allowed.' }
        Start-Sleep -Milliseconds 20
    } while ($true)
}
function PumpReady([scriptblock]$Ready, [int]$Seconds = 60) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if (& $Ready) { return }
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw 'UI operation timed out.' }
        Start-Sleep -Milliseconds 20
    } while ($true)
}

$app = [IO.Path]::GetFullPath($AppDirectory)
$checkpoint = [IO.Path]::GetFullPath($CheckpointPath)
$portable = [IO.Path]::GetFullPath($PortableRoot)
$output = [IO.Path]::GetFullPath($OutputRoot)
$repo = [IO.Path]::GetFullPath($PSScriptRoot)
if (!(Test-Path -LiteralPath $app -PathType Container)) { throw "Packaged app directory is missing: $app" }
if (!(Test-Path -LiteralPath $checkpoint -PathType Leaf)) { throw "Checkpoint is missing: $checkpoint" }
if ($app.TrimEnd('\').Equals($repo.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase) -or
    $app.StartsWith($repo.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'This harness requires packaged files outside the repository checkout; pass the extracted bundle as -AppDirectory.'
}
if ($checkpoint.StartsWith($repo.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing a repository-bound/private checkpoint; pass the candidate checkpoint under its prepared data root.'
}
if (!(Test-Path -LiteralPath (Join-Path $app 'release-manifest.json') -PathType Leaf)) {
    throw 'The app directory is not an extracted release bundle (release-manifest.json missing).'
}
if (Test-Path -LiteralPath $portable) { throw "Portable root must be fresh: $portable" }
if (Test-Path -LiteralPath $output) { throw "Output root must be fresh: $output" }
[void][IO.Directory]::CreateDirectory($output)
[void][IO.Directory]::CreateDirectory($portable)
if ($DiagnosticLog) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
public static class DqixFreshPackageDiagnostics {
    public static string Path;
    public static void FirstChance(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args) {
        try {
            Exception e = args.Exception;
            if (e != null && e.Message != null && e.Message.IndexOf("Stale or modified proof", StringComparison.Ordinal) >= 0) {
                File.AppendAllText(Path, DateTime.UtcNow.ToString("o") + " " + e.GetType().FullName + ": " + e.Message + "\r\n" + e.StackTrace + "\r\n\r\n", Encoding.UTF8);
            }
        } catch { }
    }
}
'@
    $diagnosticPath = [IO.Path]::GetFullPath($DiagnosticLog)
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($diagnosticPath))
    [DqixFreshPackageDiagnostics]::Path = $diagnosticPath
    $diagnosticDelegate = [Delegate]::CreateDelegate([EventHandler[System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs]], [DqixFreshPackageDiagnostics].GetMethod('FirstChance'))
    [AppDomain]::CurrentDomain.add_FirstChanceException($diagnosticDelegate)
}

$checkpointObject = Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8 | ConvertFrom-Json
$dataRoot = [IO.Path]::GetFullPath($checkpointObject.DataWorkspace)
if ($dataRoot.StartsWith($repo.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing a checkpoint whose prepared data is inside the repository checkout.'
}
$evidence = [ordered]@{
    SchemaVersion = 1
    Kind = 'dqix-fresh-package-research'
    EvidenceLabel = $EvidenceLabel
    HumanReviewPerformed = $false
    StartedAt = [DateTime]::UtcNow.ToString('o')
    Harness = $PSCommandPath
    AppDirectory = $app
    Checkpoint = $checkpoint
    CheckpointSHA256 = Hash $checkpoint
    DataWorkspace = $dataRoot
    RomSHA256 = [string]$checkpointObject.RomSHA256
    PortableRoot = $portable
    OutputRoot = $output
    Environment = [ordered]@{
        PowerShell = $PSVersionTable.PSVersion.ToString()
        CLR = [Environment]::Version.ToString()
        OS = [Environment]::OSVersion.VersionString
        Apartment = [Threading.Thread]::CurrentThread.ApartmentState.ToString()
    }
    PackageFiles = [ordered]@{
        ReleaseManifest = Hash (Join-Path $app 'release-manifest.json')
        Viewer = Hash (Join-Path $app 'src\DqixDesktop\DqixTextureViewer.cs')
        ResearchPanel = Hash (Join-Path $app 'src\DqixDesktop\Research\DqixResearchPanel.cs')
        ResearchStore = Hash (Join-Path $app 'src\DqixDesktop\DqixResearchStore.cs')
        MonsterNamingPilot = Hash (Join-Path $app 'src\DqixDesktop\Models\DqixMonsterNamingPilot.cs')
        ViewerStartup = Hash (Join-Path $app 'src\DqixDesktop\DqixViewerStartup.cs')
        TextureEvidence = Hash (Join-Path $app 'src\DqixDesktop\Graphics\DqixTextureEvidence.cs')
        Startup = Hash (Join-Path $app 'Initialize-DqixViewerStartup.ps1')
        Launcher = Hash (Join-Path $app 'Start-DqixTextureViewer.ps1')
    }
    Actions = @()
    Checks = 0
    Outputs = @()
    PrimaryFailure = $null
}
if ($DiagnosticLog) { $evidence['DiagnosticLog'] = $diagnosticPath }
$viewer = $null
$panel = $null
$startup = $null
$storeSnapshot = $null
$sourceHashes = $null
try {
    Note 'Compile and load packaged startup helpers from the extracted bundle'
    $startup = & "$app\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpoint -CacheDirectory (Join-Path $output 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    Check ($null -ne $startup -and $null -ne $startup.Library) 'Packaged startup helper loaded a library'
    Check ($startup.Checkpoint -ieq $checkpoint -and $startup.DataWorkspace -ieq $dataRoot) 'Packaged startup resolves the supplied candidate checkpoint and data root'
    Check ($startup.Library.Items.Count -gt 0 -and $startup.Maps.Count -ge 0) 'Packaged prepared catalog is nonempty'
    Note "Catalog assets=$($startup.Library.Items.Count) occurrences=$($startup.Library.OccurrenceCount) maps=$($startup.Maps.Count)"
    $evidence['Catalog'] = [ordered]@{
        Assets = $startup.Library.Items.Count
        Occurrences = $startup.Library.OccurrenceCount
        SpriteSources = $startup.Library.Sprites.Count
        MapSources = $startup.Maps.Count
        CacheState = $startup.CacheState
        Fingerprint = $startup.Fingerprint
    }

    $viewer = [DqixTextureViewer]::new($startup.Library, (Join-Path $output 'selections'))
    $viewer.SuppressErrorDialogs = $true
    $panel = $viewer.GetType().GetField('researchPanel', [Reflection.BindingFlags]'NonPublic,Instance').GetValue($viewer)
    if ($null -eq $panel) { throw 'The actual viewer did not expose its research panel.' }
    $panel.ConfirmSaveDiscardCancel = [Func[string, Windows.Forms.DialogResult]] { param($message) return [Windows.Forms.DialogResult]::No }
    $panel.ConfirmRecovery = [Func[string, bool]] { param($message) return $true }
    $panel.DefaultPortableRoot = $portable
    $viewer.Show()
    PumpReady { $viewer.PageReady -and $viewer.InspectorReady } 120
    Check ($viewer.Visible -and $viewer.Handle -ne [IntPtr]::Zero) 'Actual packaged viewer window opens'

    Note 'Open a fresh research project under the explicit portable root'
    Input 'ProjectName' 'Fresh package research acceptance'
    Click 'NewProject'
    Check ($null -ne $panel.Session) ('Actual project session opened: ' + $panel.StatusText)
    $project = $panel.Session.ProjectDirectory
    $firstProject = $project
    $evidence['Outputs'] += $project

    Note 'Run the bounded source investigation for numeric record ID 2'
    Click 'InvestigateMonsterPilot'; PumpInvestigation
    $result = $viewer.LastMonsterInvestigation
    Check ($null -ne $result -and $result.DataChainComplete) 'Source investigation completes its bounded data chain'
    Check ($result.Monster.MonsterId -eq 2 -and $result.Monster.DisplayName.Length -gt 0) 'Numeric record identity and observed display name are present'
    $ids = @($result.ResolvedAssetIds())
    Check ($ids.Count -eq 2 -and @($result.AssetMatches | Where-Object Status -ne 'Exact').Count -eq 0) 'Two native textures bind exactly to the packaged browser catalog'
    $evidence['Investigation'] = [ordered]@{
        ProofId = $result.ProofId
        ContextId = $result.ContextId
        MonsterId = $result.Monster.MonsterId
        DisplayName = $result.Monster.DisplayName
        ModelName = $result.Monster.ModelName
        SourceCommit = $result.SourceCommit
        SourceIndexSHA256 = $result.SourceIndexSHA256
        NativeLeafSHA256 = $result.NativeLeafSHA256
        AssetIds = $ids
        Limitations = @($result.Limitations)
        UnverifiedReasons = @($result.UnverifiedReasons)
    }
    $sourceHashes = [ordered]@{}
    $filesField = $result.GetType().GetField('Files', [Reflection.BindingFlags]'NonPublic,Instance')
    if ($null -eq $filesField) { throw 'Packaged proof does not expose its tracked input set.' }
    $files = $filesField.GetValue($result)
    $sourcePaths = @($files.Keys)
    foreach ($path in $sourcePaths) { $sourceHashes[$path] = Hash $path }
    Note "Recorded $($sourceHashes.Count) source/input hashes before research mutation tests"

    Check ((Control 'InvestigationDetails').Text.Contains($result.ProofId) -and (Control 'InvestigationDetails').Text.Contains($result.NativeLeafSHA256)) 'Investigation UI shows proof identity and native leaf hash'
    Check ((Control 'InvestigationReferences').SelectedIndex -eq -1) 'Source function choice remains explicit, not automatic'
    (Control 'InvestigationAssets').SelectedIndex = 0
    [Windows.Forms.Application]::DoEvents()
    $selectedId = $panel.Session.SelectedAssetId
    Check ($ids -contains $selectedId -and $viewer.InspectedAssetId -eq $selectedId) 'Selecting the observed texture identifies it in both viewer and project'
    $evidence['SelectedAssetId'] = $selectedId

    $reference = @($result.SourceReferences | Where-Object Key -eq 'combat-model-loader')[0]
    $list = Control 'InvestigationReferences'
    $chosen = -1
    for ($i = 0; $i -lt $list.Items.Count; $i++) { if ($list.Items[$i].ToString().Contains($reference.Symbol)) { $chosen = $i; break } }
    Check ($chosen -ge 0) 'Reviewed combat-loader source is available as an explicit citation choice'
    $list.SelectedIndex = $chosen
    [Windows.Forms.Application]::DoEvents()
    Input 'ProposalName' 'fresh_package_local_hypothesis'
    Input 'Author' 'Automated local demonstration'
    Input 'ProposalRationale' 'Purpose-only hypothesis from the observed ID 2 texture and explicit pinned source. Not verified semantics.'
    Click 'UseInvestigationCitation'; PumpInvestigation
    Check ((Control 'ReferenceCommit').Text -eq $result.SourceCommit -and (Control 'ReferenceAddress').Text -eq $reference.BinaryStart) 'Citation action copies the explicit pinned commit/address after revalidation'
    Check ((Control 'ProposalRationale').Text.Contains($result.ProofId) -and (Control 'ProposalRationale').Text.Contains($reference.ImmutableUrl) -and (Control 'ProposalRationale').Text.Contains($reference.SourceSHA256)) 'Proposal evidence retains proof identity, immutable source URL and reviewed source hash'
    Check (!(Control 'ManualReferenceAcknowledged').Checked) 'Source linkage does not silently approve the semantic hypothesis'
    (Control 'ManualReferenceAcknowledged').Checked = $true
    Click 'CreateProposal'; Click 'SaveResearch'
    $proposal = $panel.Session.Store.proposals[0]
    $proposalId = $proposal.id
    Check ($panel.Session.Store.proposals.Count -eq 1 -and !$panel.Session.Dirty) 'Proposal is committed through the durable packaged writer'
    Check ($proposal.entityId -eq $selectedId -and $proposal.author -eq 'Automated local demonstration') 'Proposal links the selected browser identity and records authorship'
    $pinFingerprint = $proposal.codeReference.contentFingerprint
    Check ($proposal.codeReference.symbol -eq $reference.Symbol -and $proposal.codeReference.commit -eq $result.SourceCommit -and $proposal.codeReference.address -eq $reference.BinaryStart -and ($null -eq $pinFingerprint -or $pinFingerprint -eq $reference.SourceSHA256)) 'Stored proposal pin matches the explicitly selected reviewed source (optional fingerprint accepted only when equal)'
    $evidence['SourcePinContentFingerprint'] = $pinFingerprint
    if ($null -eq $pinFingerprint) { $evidence['SourcePinFingerprintNote'] = 'Optional structured fingerprint is null; the reviewed source-file SHA256 remains in the proposal rationale text.' }
    Check ($proposal.claimState -eq 'Hypothesis' -and $proposal.referenceProvenance -eq 'user-claim' -and $proposal.buildValidationStatus -eq 'NotValidated') 'Stored proposal remains a local hypothesis with no fabricated Verified edge'

    Note 'Close and reopen the project to verify durable identity and selection'
    Click 'CloseProject'
    Check ($null -eq $panel.Session) 'Close releases the project lease'
    Input 'ProjectPath' $firstProject
    Click 'OpenProject'
    Check ($null -ne $panel.Session -and $panel.Session.Store.proposals[0].id -eq $proposalId) 'Reopen restores the same proposal identity'
    Check ($panel.Session.Store.proposals[0].codeReference.commit -eq $result.SourceCommit) 'Reopen retains the exact source pin'
    Check ($panel.Session.SelectedAssetId -eq $selectedId) 'Reopen retains the investigated asset selection'
    $proposalGrid = Control 'Proposals'
    if ($proposalGrid.Rows.Count -gt 0) {
        $proposalGrid.ClearSelection()
        $proposalGrid.Rows[0].Selected = $true
        $proposalGrid.CurrentCell = $proposalGrid.Rows[0].Cells[0]
        [Windows.Forms.Application]::DoEvents()
    }
    Check ($panel.SelectedProposalId -eq $proposalId) 'Reopen allows the same proposal to be selected for local review'

    Note 'Record an automated local review (not an independent human review)'
    Input 'Reviewer' 'Automated local reviewer'
    Input 'ReviewRationale' 'Automated local review only; not independent human acceptance or upstream verification.'
    Click 'ReviewProposal'; Click 'SaveResearch'
    Check ($panel.Session.Store.reviews.Count -eq 1 -and $panel.Session.Store.reviews[0].recordId -eq $proposalId) 'Local review is linked to the proposal'
    Check ($panel.Session.Store.proposals[0].claimState -eq 'Reviewed' -and $panel.Session.Store.proposals[0].buildValidationStatus -eq 'NotValidated') 'Reviewed state remains local and build validation is unchanged'
    $evidence['Review'] = [ordered]@{
        Reviewer = 'Automated local reviewer'
        RecordId = $proposalId
        IndependentHumanReview = $false
        Rationale = $panel.Session.Store.reviews[0].rationale
    }

    Note 'Export a metadata-only report outside the project'
    $report = Join-Path $output 'primary-report.json'
    Input 'ReportPath' $report
    Click 'ExportReport'
    Check ((Test-Path -LiteralPath $report) -and (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($report, '.md')))) 'Export writes JSON and Markdown metadata'
    $export = [DqixResearchStore]::FromJson([IO.File]::ReadAllText($report))
    Check ($export.proposals[0].id -eq $proposalId -and $export.proposals[0].rationale.Contains($result.ProofId) -and $export.proposals[0].codeReference.commit -eq $result.SourceCommit) 'Export retains proposal identity, proof citation and source pin'
    $evidence['Report'] = $report
    $evidence['Outputs'] += $report
    $evidence['Outputs'] += [IO.Path]::ChangeExtension($report, '.md')

    Note 'Import into a second project and exercise a deliberate same-ID conflict'
    Input 'ProjectName' 'Fresh package import acceptance'
    Click 'NewProject'
    $secondProject = $panel.Session.ProjectDirectory
    Check ($secondProject -ne $firstProject -and $panel.Session.Store.proposals.Count -eq 0) 'Second project opens with an empty store'
    Input 'ImportPath' $report
    Click 'PreviewImport'
    Check ($panel.Session.Store.proposals.Count -eq 0) 'Import preview does not mutate the second store'
    Click 'ApplyImport'; Click 'SaveResearch'
    Check ($panel.Session.Store.proposals.Count -eq 1 -and $panel.Session.Store.reviews.Count -eq 1) 'Import preserves proposal and linked local review'
    $evidence['Outputs'] += $secondProject

    $incoming = [DqixResearchStore]::FromJson([IO.File]::ReadAllText($report))
    $incoming.entities[0].label = 'Incoming conflicting label'
    $incoming.proposals[0].rationale = 'Incoming explicit purpose rationale'
    $incoming.proposals[0].offset = 0
    $incoming.proposals[0].bitRange = [DqixResearchStore+BitRange]@{ start = 4; length = 4 }
    $incoming.proposals[0].claimState = 'Hypothesis'
    $conflict = Join-Path $output 'conflict.json'
    Write-Utf8 $conflict ([DqixResearchStore]::ExportJson($incoming))
    $existingEntityLabel = $panel.Session.Store.entities[0].label
    $beforeConflict = [DqixResearchStore]::ExportJson($panel.Session.Store)
    Input 'ImportPath' $conflict
    Click 'PreviewImport'
    $grid = Control 'ImportConflicts'
    Check ($grid.Rows.Count -eq 2) 'Conflict preview lists exactly the entity and proposal decisions'
    Click 'ApplyImport'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $beforeConflict) 'Unresolved conflict refuses all mutation'
    foreach ($row in $grid.Rows) {
        $row.Cells['Choice'].Value = if ($row.Cells['Type'].Value -eq 'Entity') { 'Keep existing' } else { 'Use incoming' }
    }
    Click 'ApplyImport'; Click 'SaveResearch'
    Check ($panel.Session.Store.entities[0].label -eq $existingEntityLabel) 'Keep-existing entity choice retains the existing identity'
    Check ($panel.Session.Store.proposals[0].rationale -eq 'Incoming explicit purpose rationale') 'Use-incoming proposal choice stores the incoming rationale'
    Check ($panel.Session.Store.proposals[0].bitRange.start -eq 4 -and $panel.Session.Store.proposals[0].bitRange.length -eq 4) 'Accepted incoming proposal fields are stored'
    Click 'CloseProject'; Input 'ProjectPath' $secondProject; Click 'OpenProject'
    Check ($panel.Session.Store.proposals[0].bitRange.length -eq 4 -and $panel.Session.Store.reviews[0].recordId -eq $proposalId) 'Resolved conflict and review linkage survive reopen'

    Note 'Exercise cancellation and unavailable citation states without durable mutation'
    $beforeState = [DqixResearchStore]::ExportJson($panel.Session.Store)
    $panel.SetInvestigationBusy($true, 'Synthetic cancellation state')
    Click 'CancelMonsterInvestigation'
    [Windows.Forms.Application]::DoEvents()
    Check (!$viewer.MonsterInvestigationBusy) 'Cancellation control returns the investigation to idle'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $beforeState) 'Cancellation does not mutate the research store'
    $panel.SetInvestigationBusy($false, '')
    $panel.ReferenceIndexPath = Join-Path $output 'missing-reference-index.json'
    Click 'CheckCitations'
    Check ((Control 'CitationSummary').Text -match '^Citation check unavailable:') 'Missing reviewed index produces an explicit unavailable state'
    Check ([DqixResearchStore]::ExportJson($panel.Session.Store) -ceq $beforeState) 'Unavailable citation check does not mutate the research store'
    $panel.ReferenceIndexPath = $null

    Note 'Tampered-source refusal via a disposable copy (original input bytes untouched)'
    $projectResearch = Join-Path $secondProject 'research\research.json'
    $researchBefore = Hash $projectResearch
    $originalKey = @($files.Keys)[0]
    $originalValue = $files[$originalKey]
    $tampered = Join-Path $output 'tampered-source.bin'
    Copy-Item -LiteralPath $originalKey -Destination $tampered
    [IO.File]::AppendAllText($tampered, 'tampered')
    $files.Remove($originalKey) | Out-Null
    $files[$tampered] = $originalValue
    $tamperMessage = ''
    try { [DqixMonsterNamingPilot]::Revalidate($result, [Threading.CancellationToken]::None) } catch { $tamperMessage = $_.Exception.ToString() }
    $files.Remove($tampered) | Out-Null
    $files[$originalKey] = $originalValue
    Check ($tamperMessage -match 'Original input changed') 'Tampered disposable source copy is refused by proof revalidation'
    Check ((Hash $projectResearch) -ceq $researchBefore) 'Tampered-source refusal leaves durable research bytes unchanged'
    $restored = $true
    try { [DqixMonsterNamingPilot]::Revalidate($result, [Threading.CancellationToken]::None) } catch { $restored = $false }
    Check $restored 'Restored original inputs still revalidate'

    Note 'Verify original source/input bytes were never modified'
    $changed = @()
    foreach ($path in $sourceHashes.Keys) { if ((Hash $path) -ne $sourceHashes[$path]) { $changed += $path } }
    Check ($changed.Count -eq 0) 'All recorded original source/input hashes are byte-unchanged'
    $evidence['SourceHashes'] = $sourceHashes

    $evidence['Checks'] = $script:checks
    $evidence['Actions'] = @($script:actions)
    $evidence['FinishedAt'] = [DateTime]::UtcNow.ToString('o')
    $evidence['Result'] = 'Pass'
    Write-Utf8 (Join-Path $output 'evidence.json') ($evidence | ConvertTo-Json -Depth 10)
    Write-Output "PASS: $script:checks packaged research checks ($EvidenceLabel). Evidence: $output"
} catch {
    $failure = $_
    $evidence['Checks'] = $script:checks
    $evidence['Actions'] = @($script:actions)
    $evidence['FinishedAt'] = [DateTime]::UtcNow.ToString('o')
    $evidence['Result'] = 'Fail'
    $evidence['PrimaryFailure'] = $failure.Exception.ToString()
    try { Write-Utf8 (Join-Path $output 'failure.json') ($evidence | ConvertTo-Json -Depth 10) } catch { }
    throw
} finally {
    if ($null -ne $panel) { try { $panel.ConfirmSaveDiscardCancel = [Func[string, Windows.Forms.DialogResult]] { param($message) return [Windows.Forms.DialogResult]::No } } catch { } }
    if ($null -ne $viewer) { try { $viewer.Dispose() } catch { } }
    if ($null -ne $startup -and $null -ne $startup.Library -and $null -ne $startup.Library.Catalog) { try { $startup.Library.Catalog.Dispose() } catch { } }
}
