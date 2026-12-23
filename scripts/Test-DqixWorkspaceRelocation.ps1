<#
.SYNOPSIS
Synthetic relocation/reconnect tests for hash-bound prepared workspaces.
.DESCRIPTION
No ROM, game data or preparation is used. Every fixture is authored metadata under a
unique temp directory. The packaged viewer is not launched; the actual startup script
is exercised only with -ValidateOnly against a synthetic relocated checkpoint.
#>
[CmdletBinding()]
param()
# Retired 2026-12-10: the release no longer ships or needs the PowerShell launcher and repair script.
Write-Host 'SKIP: retired suite - it tests the PowerShell launcher and repair script, which the release no longer ships.'
exit 0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\Repair-DqixPreparedWorkspace.ps1"
. "$PSScriptRoot\DqixPortableProject.ps1"
. "$PSScriptRoot\DqixResearchStore.ps1"
. "$PSScriptRoot\DqixResearchWorkflow.ps1"

$script:checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
}
function Reject([scriptblock]$Action, [string]$Pattern) {
    $message = ''
    try { & $Action | Out-Null } catch { $message = $_.Exception.ToString() }
    Assert ($message -match $Pattern) "Expected rejection '$Pattern'; got '$message'."
}
function Write-Utf8([string]$Path, [string]$Text) {
    $directory = [IO.Path]::GetDirectoryName($Path)
    [void][IO.Directory]::CreateDirectory($directory)
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Get-TestSnapshot([string]$Root) {
    if (!(Test-Path -LiteralPath $Root -PathType Container)) { return '' }
    return (@(Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length).TrimStart('\'), $_.Length,
            (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }) -join "`n")
}
function Assert-NoResidue([string]$Root) {
    $residue = @(Get-ChildItem -LiteralPath $Root -Recurse -File | Where-Object {
        $_.Name -match '\.tmp$|\.journal$|\.recovery\.json$'
    })
    Assert ($residue.Count -eq 0) "Unexpected temp/journal residue: $(@($residue | ForEach-Object FullName) -join ', ')"
}
function Invoke-TestChild([string]$Script, [string]$Arguments, [int]$TimeoutMs = 240000) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    $start.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $Script + '" ' + $Arguments
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (!$process.Start()) { throw 'Child process failed to start.' }
        $out = $process.StandardOutput.ReadToEndAsync()
        $err = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit($TimeoutMs)) {
            $process.Kill()
            throw "Child timed out: $Script"
        }
        [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($out, $err), 10000)
        return [pscustomobject]@{ ExitCode = $process.ExitCode; Stdout = $out.Result; Stderr = $err.Result }
    } finally {
        if (!$process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
}
function New-TestFixture {
    param(
        [string]$Run,
        [string]$Name,
        [string]$RomSHA256,
        [string]$CheckpointRomSHA256
    )
    if (!$CheckpointRomSHA256) { $CheckpointRomSHA256 = $RomSHA256 }
    $root = Join-Path $Run $Name
    $scope = Join-Path $root $RomSHA256.Substring(0, 16)
    $data = Join-Path $scope 'b-relocation-build'
    $manifests = Join-Path $data 'manifests'
    $baseline = Join-Path $data 'baseline'
    $checkpoint = Join-Path $data 'checkpoint\viewer-checkpoint.json'
    [void][IO.Directory]::CreateDirectory($manifests)
    [void][IO.Directory]::CreateDirectory($baseline)
    [IO.File]::WriteAllText((Join-Path $baseline 'keep.txt'), 'synthetic baseline')
    Write-Utf8 (Join-Path $scope 'rom-identity.json') ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-rom-scope'; RomSHA256 = $RomSHA256
    } | ConvertTo-Json)
    Write-Utf8 (Join-Path $manifests 'assets.csv') (
        "AssetId,SourceTexture,PixelHash,Path,Category,Width,Height,OccurrenceCount`r`n" +
        "Asset:reloc,Synthetic,deadbeef,synthetic.png,test,1,1,0`r`n")
    Write-Utf8 (Join-Path $manifests 'occurrences.csv') "AssetId,CanonicalPath`r`n"
    $assetsHash = (Get-FileHash -LiteralPath (Join-Path $manifests 'assets.csv') -Algorithm SHA256).Hash
    $occurrencesHash = (Get-FileHash -LiteralPath (Join-Path $manifests 'occurrences.csv') -Algorithm SHA256).Hash
    $checkpointObject = [ordered]@{
        SchemaVersion = 1
        Status = 'validated'
        ArtifactValidated = $true
        PublicationPerformed = $false
        DataWorkspace = $data
        ManifestDirectory = $manifests
        RomSHA256 = $CheckpointRomSHA256
        CanonicalAssets = 1
        Occurrences = 0
        PreservedBaselineAssets = 0
        PreservedBaselineOccurrences = 0
        BaselineManifestDirectory = $baseline
        Inputs = [ordered]@{
            (Join-Path $manifests 'assets.csv') = $assetsHash
            'external-note.txt' = 'preserve-external-key'
        }
        Sentinel = 'must-survive-relocation'
        Manifests = @(
            [ordered]@{ Name = 'assets.csv'; SHA256 = $assetsHash },
            [ordered]@{ Name = 'occurrences.csv'; SHA256 = $occurrencesHash }
        )
    }
    Write-Utf8 $checkpoint ($checkpointObject | ConvertTo-Json -Depth 10)
    $pointer = Join-Path $scope 'prepared-workspace.json'
    Write-Utf8 $pointer ([ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-prepared-workspace'
        RomSHA256 = $RomSHA256
        Fingerprint = 'synthetic-fingerprint'
        DataWorkspace = $data
        Checkpoint = $checkpoint
        CheckpointSHA256 = (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
    } | ConvertTo-Json -Depth 6)
    return [pscustomobject]@{
        Root = $root; Scope = $scope; Data = $data; Manifests = $manifests
        Checkpoint = $checkpoint; Pointer = $pointer; RomSHA256 = $RomSHA256
        CheckpointSHA256 = (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
    }
}
function Write-V2Pointer {
    param([string]$Scope, [string]$RomSHA256, [string]$DataRelative, [string]$CheckpointRelative, [string]$CheckpointSHA256 = ('a' * 64))
    Write-Utf8 (Join-Path $Scope 'prepared-workspace.json') ([ordered]@{
        SchemaVersion = 2
        Kind = 'dqix-prepared-workspace'
        RomSHA256 = $RomSHA256
        Fingerprint = 'synthetic-fingerprint'
        DataWorkspaceRelative = $DataRelative
        CheckpointRelative = $CheckpointRelative
        CheckpointSHA256 = $CheckpointSHA256
    } | ConvertTo-Json)
}

# A short, self-contained root keeps this suite independent of the caller's ambient
# TEMP depth: the retained transaction journals beside a project need path headroom,
# and that boundary is covered by Test-DqixRepairRestorePathLength.ps1 instead.
$run = Join-Path $env:TEMP ('wq' + [guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($run)
$rom = 'a' * 64
try {
    # A. In-place v1 remains readable and apply is a no-op.
    $fixture = New-TestFixture -Run $run -Name 'workspace A' -RomSHA256 $rom
    $status = Get-DqixPreparedWorkspaceStatus -Workspace $fixture.Root -RomSHA256 $rom
    Assert ($status.Status -eq 'Current') "In-place v1 status was $($status.Status): $($status.Reason)"
    Assert ($status.OldDataWorkspace -ieq $fixture.Data -and $status.ProposedDataWorkspace -ieq $fixture.Data) 'In-place plan paths differ.'
    Assert ($status.RecordedCheckpointSHA256 -ieq $status.ActualCheckpointSHA256) 'In-place recorded/actual hashes differ.'
    $before = Get-TestSnapshot $run
    $noop = Repair-DqixPreparedWorkspace -Workspace $fixture.Root -RomSHA256 $rom -Apply
    Assert ($noop.Status -eq 'Current' -and !$noop.Applied -and @($noop.Writes).Count -eq 0) 'In-place apply was not a no-op.'
    Assert ((Get-TestSnapshot $run) -ceq $before) 'In-place apply changed files.'
    $read = Read-DqixPreparedWorkspace $fixture.Scope $rom
    Assert ($read.Checkpoint -ieq $fixture.Checkpoint) 'In-place reader resolved a different checkpoint.'
    Assert ((Find-DqixCheckpoint $fixture.Root) -ieq $fixture.Checkpoint) 'In-place checkpoint discovery failed.'

    # B. Move the whole root. Plan must not write; stale v1 must not resolve silently.
    $oldRoot = $fixture.Root
    $movedRoot = Join-Path $run 'workspace B with spaces'
    Move-Item -LiteralPath $oldRoot -Destination $movedRoot
    $scopeB = Join-Path $movedRoot $rom.Substring(0, 16)
    $dataB = Join-Path $scopeB 'b-relocation-build'
    $pointerB = Join-Path $scopeB 'prepared-workspace.json'
    $checkpointB = Join-Path $dataB 'checkpoint\viewer-checkpoint.json'
    $movedBefore = Get-TestSnapshot $run
    $plan = Get-DqixPreparedWorkspaceStatus -Workspace $movedRoot -RomSHA256 $rom
    Assert ($plan.Status -eq 'Relocatable') "Moved plan status was $($plan.Status): $($plan.Reason)"
    Assert ($plan.OldDataWorkspace -ieq $fixture.Data -and $plan.ProposedDataWorkspace -ieq $dataB) 'Moved plan old/proposed paths differ.'
    Assert ($plan.RecordedCheckpointSHA256 -ieq $plan.ActualCheckpointSHA256) 'Moved plan hashes differ.'
    Assert ($plan.NeedsCheckpointRewrite) 'Moved plan did not request checkpoint path rebinding.'
    Assert ((Get-TestSnapshot $run) -ceq $movedBefore) 'Plan changed files.'
    $planOnly = Repair-DqixPreparedWorkspace -Workspace $movedRoot -RomSHA256 $rom
    Assert ($planOnly.Status -eq 'Relocatable' -and !$planOnly.Applied -and @($planOnly.Writes).Count -eq 0) 'Default call was not plan-only.'
    Assert ((Get-TestSnapshot $run) -ceq $movedBefore) 'Default call changed files.'
    Reject { Read-DqixPreparedWorkspace $scopeB $rom } 'relocation is required'
    Reject { Find-DqixCheckpoint $movedRoot } 'relocation is required'

    # C. Apply creates backups, rewrites only known path fields, and writes v2.
    $applied = Repair-DqixPreparedWorkspace -Workspace $movedRoot -RomSHA256 $rom -Apply
    Assert ($applied.Status -eq 'Current' -and $applied.Applied) "Apply did not complete: $($applied.Status) $($applied.Error)"
    Assert (@($applied.Backups).Count -eq 2 -and @($applied.Writes).Count -eq 2) 'Apply did not report two backups and two writes.'
    foreach ($backup in @($applied.Backups)) { Assert (Test-Path -LiteralPath $backup -PathType Leaf) "Backup missing: $backup" }
    Assert (@(Get-ChildItem -LiteralPath $movedRoot -Recurse -File | Where-Object Name -like '*.bak-*').Count -eq 2) 'Expected exactly two retained backups.'
    $pointerRaw = [IO.File]::ReadAllText($pointerB)
    $pointerJson = $pointerRaw | ConvertFrom-Json
    Assert ($pointerJson.SchemaVersion -eq 2 -and $pointerJson.Kind -eq 'dqix-prepared-workspace') 'Pointer was not upgraded to v2.'
    Assert ($pointerJson.RomSHA256 -ceq $rom -and $pointerJson.Fingerprint -ceq 'synthetic-fingerprint') 'v2 pointer identity fields changed.'
    Assert ($pointerJson.DataWorkspaceRelative -eq 'b-relocation-build') "Unexpected DataWorkspaceRelative: $($pointerJson.DataWorkspaceRelative)"
    Assert ($pointerJson.CheckpointRelative -eq 'checkpoint\viewer-checkpoint.json') "Unexpected CheckpointRelative: $($pointerJson.CheckpointRelative)"
    Assert ($pointerRaw -notmatch [regex]::Escape($oldRoot) -and $pointerRaw -notmatch '[A-Za-z]:\\') 'v2 pointer leaked an absolute path.'
    $backupPointer = @($applied.Backups | Where-Object { $_ -like '*prepared-workspace.json.bak-*' })[0]
    $backupCheckpoint = @($applied.Backups | Where-Object { $_ -like '*viewer-checkpoint.json.bak-*' })[0]
    Assert (((Get-Content -LiteralPath $backupPointer -Raw) | ConvertFrom-Json).SchemaVersion -eq 1) 'Pointer backup is not the original v1 pointer.'
    Assert ((Get-FileHash -LiteralPath $backupCheckpoint -Algorithm SHA256).Hash -ieq $fixture.CheckpointSHA256) 'Checkpoint backup changed bytes.'
    $checkpointJson = Get-Content -LiteralPath $checkpointB -Raw | ConvertFrom-Json
    Assert ($checkpointJson.DataWorkspace -ieq $dataB) 'Checkpoint DataWorkspace was not rebound.'
    Assert ($checkpointJson.ManifestDirectory -ieq (Join-Path $dataB 'manifests')) 'Checkpoint ManifestDirectory was not rebound.'
    Assert ($checkpointJson.BaselineManifestDirectory -ieq (Join-Path $dataB 'baseline')) 'BaselineManifestDirectory was not rebound.'
    Assert ($checkpointJson.Sentinel -ceq 'must-survive-relocation') 'Unknown checkpoint fields were not preserved.'
    Assert ($checkpointJson.Inputs.'external-note.txt' -ceq 'preserve-external-key') 'Non-path Inputs key was not preserved.'
    Assert (!$checkpointJson.Inputs.PSObject.Properties[(Join-Path $fixture.Manifests 'assets.csv')]) 'Old absolute Inputs key was retained.'
    Assert ($checkpointJson.Inputs.PSObject.Properties[(Join-Path $dataB 'manifests\assets.csv')].Value -ceq (Get-FileHash -LiteralPath (Join-Path $dataB 'manifests\assets.csv') -Algorithm SHA256).Hash) 'Rebound Inputs hash differs.'
    Assert ($checkpointJson.Manifests.Count -eq 2 -and $checkpointJson.Manifests[0].SHA256 -ceq (Get-FileHash -LiteralPath (Join-Path $dataB 'manifests\assets.csv') -Algorithm SHA256).Hash) 'Manifest hashes changed during relocation.'
    $readB = Read-DqixPreparedWorkspace $scopeB $rom
    Assert ($readB.SchemaVersion -eq 2 -and $readB.Checkpoint -ieq $checkpointB -and $readB.DataWorkspace -ieq $dataB) 'v2 reader did not resolve the relocated paths.'
    Assert ((Find-DqixCheckpoint $movedRoot) -ieq $checkpointB) 'Checkpoint discovery failed after repair.'
    $afterApply = Get-TestSnapshot $run
    $second = Repair-DqixPreparedWorkspace -Workspace $movedRoot -RomSHA256 $rom -Apply
    Assert ($second.Status -eq 'Current' -and !$second.Applied -and @($second.Writes).Count -eq 0) 'Second apply was not an idempotent no-op.'
    Assert ((Get-TestSnapshot $run) -ceq $afterApply) 'Second apply changed files.'
    Assert-NoResidue $run

    # Move again: the v2 pointer contains no stored drive letter, but the checkpoint
    # path fields are still absolute and now stale, so the reader must fail closed
    # until an explicit repair re-binds them. The pointer itself must not have to be
    # rebuilt by hand.
    $rootC = Join-Path $run 'workspace C spaces'
    Move-Item -LiteralPath $movedRoot -Destination $rootC
    $scopeC = Join-Path $rootC $rom.Substring(0, 16)
    $checkpointC = Join-Path $scopeC 'b-relocation-build\checkpoint\viewer-checkpoint.json'
    Push-Location $run
    try {
        Reject { Read-DqixPreparedWorkspace $scopeC $rom } 'relocation is required'
        Assert ((Get-DqixPreparedWorkspaceStatus -Workspace $rootC -RomSHA256 $rom).Status -eq 'Relocatable') 'Locating a moved v2 workspace did not offer checkpoint rebinding.'
    } finally { Pop-Location }
    $reapplied = Repair-DqixPreparedWorkspace -Workspace $rootC -RomSHA256 $rom -Apply
    Assert ($reapplied.Status -eq 'Current' -and $reapplied.Applied) "Second relocation repair failed: $($reapplied.Error)"
    $movedV2 = Read-DqixPreparedWorkspace $scopeC $rom
    Assert ($movedV2.Checkpoint -ieq $checkpointC -and $movedV2.DataWorkspace -ieq (Join-Path $scopeC 'b-relocation-build')) 'Relocated v2 reader depends on process CWD or drive letter.'
    # Build a scratch source-only app and substitute ONLY its synthetic evidence
    # fixture, exactly as Test-DqixPortableStartup does. The relocated checkpoint is
    # then validated by the actual startup script in a fresh process; no preparation
    # and no game data are involved.
    $bundle = Join-Path $run 'synthetic app'
    & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $bundle -SourceOnly | Out-Null
    $resource = Join-Path $scopeC 'b-relocation-build\synthetic-resource.txt'
    [IO.File]::WriteAllText($resource, 'synthetic relocation evidence, not game data')
    $resourceHash = (Get-FileHash -LiteralPath $resource -Algorithm SHA256).Hash
    Write-Utf8 (Join-Path $bundle 'data\dqix-sprite-layout-evidence.json') (@{
        SchemaVersion = 1
        RuntimeResources = @(@{ RelativePath = 'synthetic-resource.txt'; SHA256 = $resourceHash })
        Approvals = @(@{ Source = 'synthetic'; SourceSHA256 = $resourceHash; PixelOrder = 'row-major'; Evidence = 'test fixture' })
    } | ConvertTo-Json -Depth 5)
    $startup = Invoke-TestChild (Join-Path $bundle 'Start-DqixTextureViewer.ps1') (
        '-CheckpointPath "' + $checkpointC + '" -Workspace "' + (Join-Path $run 'startup workspace') + '" -ValidateOnly')
    Assert ($startup.ExitCode -eq 0 -and $startup.Stdout -match 'CanonicalAssets\s*:\s*1') "Relocated checkpoint did not validate without preparation. Exit=$($startup.ExitCode) Err=$($startup.Stderr)"

    # D. Durable project + linked proposal/review survives a root move.
    $projectRootA = Join-Path $run 'project root A'
    $projectRoot = New-DqixPortableRoot -Path $projectRootA
    $projectId = New-DqixProject -Root $projectRoot -DisplayName 'Relocation "Identity"'
    $projectDirA = Join-Path $projectRoot "projects\$projectId"
    $pin = New-Object DqixResearchStore+CodeReference
    $pin.repository = 'synthetic/fixture'; $pin.commit = ('b' * 40); $pin.region = 'USA'; $pin.module = 'overlay_14'; $pin.address = '0x02100000'
    $store = [DqixResearchStore]::Create()
    $entity = New-Object DqixResearchStore+Entity
    $entity.id = 'asset:durable-reloc'; $entity.type = 'asset'; $entity.label = 'Durable relocation fixture'
    [DqixResearchStore]::AddEntity($store, $entity) | Out-Null
    $claim = New-Object DqixResearchStore+Claim
    $claim.id = 'claim:durable-reloc'; $claim.entityId = $entity.id; $claim.state = 'Hypothesis'; $claim.author = 'Synthetic author'
    $claim.rationale = 'Synthetic durable claim; no proof'; $claim.createdAt = '2026-10-19T00:00:00.0000000+00:00'; $claim.updatedAt = $claim.createdAt; $claim.sourcePin = $pin
    [DqixResearchStore]::AddClaim($store, $claim) | Out-Null
    $workflow = [DqixResearchWorkflow]::Create($store)
    $editor = $workflow.ProposalEditor
    $editor.SelectAsset($entity.id, $entity.label, '', $store)
    $editor.Author = 'Synthetic author'
    Assert ($editor.ProposeName('relocated_purpose_name', 'Synthetic purpose hypothesis', $pin, 'supported')) 'Proposal was not created.'
    $proposalId = $editor.ProposalId
    $editor.MarkReviewed('Synthetic reviewer', 'Synthetic local review; not upstream acceptance')
    $reviewId = $store.reviews[0].id
    Assert ($store.reviews[0].recordId -eq $proposalId) 'Review did not link to the proposal ID.'
    $lease = [DqixPortableProject]::AcquireLock($projectDirA)
    try {
        [void][DqixPortableProject]::WriteResearchJson($lease, 'research\research.json', [DqixResearchStore]::ExportJson($store), [Action[string]]{ param($json) [DqixResearchStore]::ValidateWritableJson($json) }, $null, $false)
    } finally { $lease.Dispose() }
    $projectRootB = Join-Path $run 'project root B with spaces'
    Move-Item -LiteralPath $projectRootA -Destination $projectRootB
    $projectDirB = Join-Path $projectRootB "projects\$projectId"
    $opened = Open-DqixProject $projectDirB
    Assert ($opened.ProjectId -eq $projectId -and $opened.DisplayName -eq 'Relocation "Identity"') 'Reopened project identity changed.'
    $storeB = [DqixResearchStore]::FromJson([IO.File]::ReadAllText((Join-Path $projectDirB 'research\research.json')))
    $proposalB = [DqixResearchStore]::FindProposal($storeB, $proposalId)
    $reviewB = [DqixResearchStore]::FindReview($storeB, $reviewId)
    Assert ($null -ne $proposalB -and $proposalB.entityId -eq $entity.id -and $proposalB.author -eq 'Synthetic author') 'Proposal identity was lost on move.'
    Assert ($proposalB.claimState -eq 'Reviewed' -and @($proposalB.history).Count -eq 1) 'Proposal review state/history was lost on move.'
    Assert ($null -ne $reviewB -and $reviewB.recordId -eq $proposalId -and $reviewB.reviewer -eq 'Synthetic reviewer') 'Review linkage was lost on move.'
    Assert ($null -ne [DqixResearchStore]::FindClaim($storeB, 'claim:durable-reloc')) 'Claim was lost on move.'

    # E. Negative: checkpoint hash, ROM identity.
    $hashFixture = New-TestFixture -Run $run -Name 'negative hash' -RomSHA256 $rom
    $hashRoot = Join-Path $run 'negative hash moved'
    Move-Item -LiteralPath $hashFixture.Root -Destination $hashRoot
    $hashScope = Join-Path $hashRoot $rom.Substring(0, 16)
    [IO.File]::AppendAllText((Join-Path $hashScope 'b-relocation-build\checkpoint\viewer-checkpoint.json'), ' ')
    $hashStatus = Get-DqixPreparedWorkspaceStatus -Workspace $hashRoot -RomSHA256 $rom
    Assert ($hashStatus.Status -eq 'Invalid' -and $hashStatus.ActualCheckpointSHA256 -cne $hashStatus.RecordedCheckpointSHA256) 'Checkpoint hash mismatch was not Invalid.'
    $hashApply = Repair-DqixPreparedWorkspace -Workspace $hashRoot -RomSHA256 $rom -Apply
    Assert (!$hashApply.Applied -and @($hashApply.Backups).Count -eq 0) 'Hash mismatch apply wrote or backed up files.'
    $romFixture = New-TestFixture -Run $run -Name 'negative rom' -RomSHA256 $rom -CheckpointRomSHA256 ('d' * 64)
    $romRoot = Join-Path $run 'negative rom moved'
    Move-Item -LiteralPath $romFixture.Root -Destination $romRoot
    Assert ((Get-DqixPreparedWorkspaceStatus -Workspace $romRoot -RomSHA256 $rom).Status -eq 'Invalid') 'Checkpoint ROM mismatch was not Invalid.'
    Assert (!(Repair-DqixPreparedWorkspace -Workspace $romRoot -RomSHA256 $rom -Apply).Applied) 'ROM mismatch apply wrote files.'

    # F. Negative: unsafe v2 relative fields and reparse escape.
    $pointerLab = New-TestFixture -Run $run -Name 'pointer lab' -RomSHA256 $rom
    Write-V2Pointer $pointerLab.Scope $rom '..\outside' 'checkpoint\viewer-checkpoint.json'
    Assert ((Get-DqixPreparedWorkspaceStatus -Workspace $pointerLab.Root -RomSHA256 $rom).Status -eq 'Invalid') 'Traversal pointer was not Invalid.'
    Reject { Read-DqixPreparedWorkspace $pointerLab.Scope $rom } 'non-rooted relative|traversal'
    Write-V2Pointer $pointerLab.Scope $rom 'C:\outside' 'checkpoint\viewer-checkpoint.json'
    Reject { Read-DqixPreparedWorkspace $pointerLab.Scope $rom } 'non-rooted relative|traversal'
    Write-V2Pointer $pointerLab.Scope $rom 'b-relocation-build\\checkpoint' 'checkpoint\viewer-checkpoint.json'
    Reject { Read-DqixPreparedWorkspace $pointerLab.Scope $rom } 'non-rooted relative|traversal|empty'
    Write-V2Pointer $pointerLab.Scope $rom 'b-relocation-build' '..\..\outside.json'
    Reject { Read-DqixPreparedWorkspace $pointerLab.Scope $rom } 'non-rooted relative|traversal'
    $junction = Join-Path $pointerLab.Scope 'junction-data'
    [void][IO.Directory]::CreateDirectory((Join-Path $run 'junction target'))
    New-Item -ItemType Junction -Path $junction -Target (Join-Path $run 'junction target') | Out-Null
    Write-V2Pointer $pointerLab.Scope $rom 'junction-data' 'checkpoint\viewer-checkpoint.json'
    Reject { Read-DqixPreparedWorkspace $pointerLab.Scope $rom } 'Reparse'
    Assert ((Get-DqixPreparedWorkspaceStatus -Workspace $pointerLab.Root -RomSHA256 $rom).Status -eq 'Invalid') 'Reparse pointer was not Invalid.'

    # G. Negative: missing data; disconnected/external and wrong reconnect sources.
    $missingFixture = New-TestFixture -Run $run -Name 'negative missing' -RomSHA256 $rom
    $missingRoot = Join-Path $run 'negative missing moved'
    Move-Item -LiteralPath $missingFixture.Root -Destination $missingRoot
    $missingScope = Join-Path $missingRoot $rom.Substring(0, 16)
    $detached = Join-Path $run 'detached data'
    Move-Item -LiteralPath (Join-Path $missingScope 'b-relocation-build') -Destination $detached
    $missingStatus = Get-DqixPreparedWorkspaceStatus -Workspace $missingRoot -RomSHA256 $rom
    Assert ($missingStatus.Status -eq 'Disconnected') "Missing data status was $($missingStatus.Status): $($missingStatus.Reason)"
    Assert (!(Repair-DqixPreparedWorkspace -Workspace $missingRoot -RomSHA256 $rom -Apply).Applied) 'Missing data apply wrote files.'
    $external = Get-DqixPreparedWorkspaceStatus -Workspace $missingRoot -RomSHA256 $rom -SourceDataWorkspace $detached
    Assert ($external.Status -eq 'Disconnected' -and $external.Reason -match 'outside the current ROM scope') 'External reconnect source was accepted or misreported.'
    $reconnect = Join-Path $missingScope 'reconnected-build'
    Move-Item -LiteralPath $detached -Destination $reconnect
    $reconnected = Repair-DqixPreparedWorkspace -Workspace $missingRoot -RomSHA256 $rom -SourceDataWorkspace $reconnect -Apply
    Assert ($reconnected.Status -eq 'Current' -and $reconnected.Applied) "Under-scope reconnect failed: $($reconnected.Error)"
    $reconnectPointer = Get-Content -LiteralPath (Join-Path $missingScope 'prepared-workspace.json') -Raw | ConvertFrom-Json
    Assert ($reconnectPointer.DataWorkspaceRelative -eq 'reconnected-build') 'Reconnect did not write the under-scope location.'
    Assert ((Read-DqixPreparedWorkspace $missingScope $rom).DataWorkspace -ieq $reconnect) 'Reconnected pointer did not resolve the source data.'

    $wrongFixture = New-TestFixture -Run $run -Name 'negative wrong source' -RomSHA256 $rom
    $wrongRoot = Join-Path $run 'negative wrong source moved'
    Move-Item -LiteralPath $wrongFixture.Root -Destination $wrongRoot
    $wrongScope = Join-Path $wrongRoot $rom.Substring(0, 16)
    $wrongData = Join-Path $wrongScope 'wrong-reconnect'
    Move-Item -LiteralPath (Join-Path $wrongScope 'b-relocation-build') -Destination $wrongData
    [IO.File]::AppendAllText((Join-Path $wrongData 'checkpoint\viewer-checkpoint.json'), ' ')
    $wrongStatus = Repair-DqixPreparedWorkspace -Workspace $wrongRoot -RomSHA256 $rom -SourceDataWorkspace $wrongData -Apply
    Assert (!$wrongStatus.Applied -and $wrongStatus.Status -ne 'Current' -and $wrongStatus.Error) 'Wrong reconnect source was accepted.'

    # H. Negative: old path retained, multiple candidates, opposite relocation.
    $copyFixture = New-TestFixture -Run $run -Name 'negative copy' -RomSHA256 $rom
    $copyRoot = Join-Path $run 'negative copy moved'
    Copy-Item -LiteralPath $copyFixture.Root -Destination $copyRoot -Recurse
    $copyStatus = Get-DqixPreparedWorkspaceStatus -Workspace $copyRoot -RomSHA256 $rom
    Assert ($copyStatus.Status -eq 'Ambiguous' -and @($copyStatus.Candidates).Count -eq 2) "Old+new paths were not Ambiguous: $($copyStatus.Status)"
    Assert (!(Repair-DqixPreparedWorkspace -Workspace $copyRoot -RomSHA256 $rom -Apply).Applied) 'Ambiguous apply wrote files.'
    $multiFixture = New-TestFixture -Run $run -Name 'negative multiple' -RomSHA256 $rom
    $multiRoot = Join-Path $run 'negative multiple moved'
    Move-Item -LiteralPath $multiFixture.Root -Destination $multiRoot
    $multiScope = Join-Path $multiRoot $rom.Substring(0, 16)
    Copy-Item -LiteralPath (Join-Path $multiScope 'b-relocation-build') -Destination (Join-Path $multiScope 'duplicate-build') -Recurse
    $multiStatus = Get-DqixPreparedWorkspaceStatus -Workspace $multiRoot -RomSHA256 $rom
    Assert ($multiStatus.Status -eq 'Ambiguous' -and @($multiStatus.Candidates).Count -eq 2) "Multiple candidates were not Ambiguous: $($multiStatus.Status)"
    Assert (!(Repair-DqixPreparedWorkspace -Workspace $multiRoot -RomSHA256 $rom -Apply).Applied) 'Multiple-candidate apply wrote files.'

    # I. Failed apply retains original bytes and backups; retry succeeds.
    $failFixture = New-TestFixture -Run $run -Name 'negative failed apply' -RomSHA256 $rom
    $failRoot = Join-Path $run 'negative failed apply moved'
    Move-Item -LiteralPath $failFixture.Root -Destination $failRoot
    $failScope = Join-Path $failRoot $rom.Substring(0, 16)
    $failPointer = Join-Path $failScope 'prepared-workspace.json'
    $failCheckpoint = Join-Path $failScope 'b-relocation-build\checkpoint\viewer-checkpoint.json'
    $pointerBefore = (Get-FileHash -LiteralPath $failPointer -Algorithm SHA256).Hash
    $checkpointBefore = (Get-FileHash -LiteralPath $failCheckpoint -Algorithm SHA256).Hash
    $failItem = Get-Item -LiteralPath $failPointer
    $failItem.Attributes = $failItem.Attributes -bor [IO.FileAttributes]::ReadOnly
    $restored = $false
    try {
        $failed = Repair-DqixPreparedWorkspace -Workspace $failRoot -RomSHA256 $rom -Apply
        Assert (!$failed.Applied -and $failed.Error) 'Read-only pointer unexpectedly applied.'
        Assert ((Get-FileHash -LiteralPath $failPointer -Algorithm SHA256).Hash -ceq $pointerBefore) 'Failed apply changed the pointer bytes.'
        Assert ((Get-FileHash -LiteralPath $failCheckpoint -Algorithm SHA256).Hash -ceq $checkpointBefore) 'Failed apply did not restore the checkpoint bytes.'
        Assert (@($failed.Backups).Count -eq 2 -and @($failed.Backups | Where-Object { Test-Path -LiteralPath $_ }).Count -eq 2) 'Failed apply did not retain its backups.'
    } finally {
        $failItem.Attributes = 'Normal'
        $restored = $true
    }
    Assert ($restored) 'Read-only attribute was not reset.'
    $retry = Repair-DqixPreparedWorkspace -Workspace $failRoot -RomSHA256 $rom -Apply
    Assert ($retry.Status -eq 'Current' -and $retry.Applied) "Retry after failed apply did not succeed: $($retry.Error)"
    Assert ((Get-DqixPreparedWorkspaceStatus -Workspace $failRoot -RomSHA256 $rom).Status -eq 'Current') 'Retry result is not Current.'

    # J. Pointer/checkpoint recorded roots disagree: apply must refuse, roll back
    # byte-exactly and retain both backups instead of leaving a half-rewritten pair.
    $mismatchFixture = New-TestFixture -Run $run -Name 'negative mismatched roots' -RomSHA256 $rom
    $mismatchRoot = Join-Path $run 'negative mismatched roots moved'
    Move-Item -LiteralPath $mismatchFixture.Root -Destination $mismatchRoot
    $mismatchScope = Join-Path $mismatchRoot $rom.Substring(0, 16)
    $mismatchPointerPath = Join-Path $mismatchScope 'prepared-workspace.json'
    $mismatchCheckpoint = Join-Path $mismatchScope 'b-relocation-build\checkpoint\viewer-checkpoint.json'
    $mismatchJson = Get-Content -LiteralPath $mismatchPointerPath -Raw | ConvertFrom-Json
    $fakeOld = 'Y:\mismatched-old-root\b-relocation-build'
    $mismatchJson.DataWorkspace = $fakeOld
    $mismatchJson.Checkpoint = $fakeOld + '\checkpoint\viewer-checkpoint.json'
    Write-Utf8 $mismatchPointerPath ($mismatchJson | ConvertTo-Json -Depth 5)
    $mismatchPointerBefore = (Get-FileHash -LiteralPath $mismatchPointerPath -Algorithm SHA256).Hash
    $mismatchCheckpointBefore = (Get-FileHash -LiteralPath $mismatchCheckpoint -Algorithm SHA256).Hash
    $mismatch = Repair-DqixPreparedWorkspace -Workspace $mismatchRoot -RomSHA256 $rom -Apply
    Assert (!$mismatch.Applied -and $mismatch.Error) 'Mismatched recorded roots unexpectedly applied.'
    Assert ((Get-FileHash -LiteralPath $mismatchPointerPath -Algorithm SHA256).Hash -ceq $mismatchPointerBefore) 'Mismatched-root apply changed the pointer bytes.'
    Assert ((Get-FileHash -LiteralPath $mismatchCheckpoint -Algorithm SHA256).Hash -ceq $mismatchCheckpointBefore) 'Mismatched-root apply did not restore the checkpoint bytes.'
    Assert (@($mismatch.Backups).Count -eq 2 -and @($mismatch.Backups | Where-Object { Test-Path -LiteralPath $_ }).Count -eq 2) "Mismatched-root apply did not retain its backups: $($mismatch.Error)"
    Assert-NoResidue $run

    # Recovery supports the same safe custom checkpoint path accepted by apply.
    $custom = New-TestFixture -Run $run -Name 'custom' -RomSHA256 $rom
    $customCheckpoint = Join-Path $custom.Data 'checkpoint\custom.json'
    Move-Item -LiteralPath $custom.Checkpoint -Destination $customCheckpoint
    $customPointer = Get-Content -LiteralPath $custom.Pointer -Raw -Encoding UTF8 | ConvertFrom-Json
    $customPointer.Checkpoint = $customCheckpoint
    Write-Utf8 $custom.Pointer ($customPointer | ConvertTo-Json -Depth 8)
    $customMoved = Join-Path $run 'custom-moved'
    Move-Item -LiteralPath $custom.Root -Destination $customMoved
    $customScope = Join-Path $customMoved $rom.Substring(0,16)
    $interrupt = Join-Path $run 'custom-interrupt.ps1'
    Write-Utf8 $interrupt @'
param([string]$RepairScript,[string]$Root,[string]$Rom)
. $RepairScript
$script:atomic = (Get-Command Write-DqixAtomicText).ScriptBlock
function Write-DqixAtomicText([string]$Path,[string]$Text) {
    & $script:atomic $Path $Text
    if ([IO.Path]::GetFileName($Path) -eq 'repair.recovery.json') { [Diagnostics.Process]::GetCurrentProcess().Kill() }
}
Repair-DqixPreparedWorkspace -Workspace $Root -RomSHA256 $Rom -Apply
'@
    $customCrash = Invoke-TestChild $interrupt ('-RepairScript "' + (Join-Path $PSScriptRoot 'Repair-DqixPreparedWorkspace.ps1') + '" -Root "' + $customMoved + '" -Rom ' + $rom)
    Assert ($customCrash.ExitCode -ne 0 -and (Test-Path -LiteralPath (Join-Path $customScope 'repair.recovery.json'))) 'Custom-path apply published an interruption-protected transaction.'
    $customRecovery = Repair-DqixPreparedWorkspace -Workspace $customMoved -RomSHA256 $rom -Recover -Apply
    Assert ($customRecovery.Recovered -and !$customRecovery.Error) "Custom-path recovery succeeded: $($customRecovery.Error)"
    $customApply = Repair-DqixPreparedWorkspace -Workspace $customMoved -RomSHA256 $rom -Apply
    Assert ($customApply.Applied -and $customApply.Status -eq 'Current') "Custom-path repair succeeded after recovery: $($customApply.Error)"

    Write-Output "PASS: $script:checks prepared-workspace relocation checks"
} finally {
    Get-ChildItem -LiteralPath $run -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Attributes = 'Normal' } catch { }
    }
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
