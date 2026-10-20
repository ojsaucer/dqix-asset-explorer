<#
.SYNOPSIS
Minimal repair/reconnect dialog for prepared-workspace relocation and project ROM source status.
.DESCRIPTION
The dialog and its helper functions are thin callers of the existing, tested
services: Get-DqixPreparedWorkspaceStatus / Repair-DqixPreparedWorkspace
(Repair-DqixPreparedWorkspace.ps1) and the project source status/connect/clear
functions (DqixPortableProject.ps1). No new mutation logic exists here.

Every function plans first and never writes without an explicit confirmation:
- Get-DqixSourceRepairPlan is read-only.
- Invoke-DqixSourceRepairApply applies only when the plan still reports
  Relocatable and the -Confirm script block answers truthy.
- Request-DqixStartupRepair writes only for a Relocatable plan and a truthy
  answer; Current/Ambiguous/Invalid/Disconnected plans never write.
- Open-DqixSourceRepairForm asks before every mutation unless
  -SuppressConfirmations is supplied (documented test/automation hook; it only
  answers the confirmation, it never changes service behavior).

Dot-sourcing this file only defines functions. The visual dialog opens when the
script is run (or with -Window). Its project section is status-only: while a
project is open in the viewer, project source connect/clear happen in the
viewer's Research tab, which already owns the project lease. The
Connect-DqixSourceRepairSource / Clear-DqixSourceRepairSource helpers remain for
lease-free CLI/standalone use; an external project source is accepted for that
session only and is never persisted.
#>
[CmdletBinding()]
param(
    [string]$Scope,
    [string]$RomSHA256,
    [string]$ProjectDirectory,
    [switch]$SuppressConfirmations,
    [switch]$Window
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Capture the request, then drop this script's own parameter variables. Dot-sourcing a
# parameterized script assigns (and type-constrains) those names in the caller's scope,
# so leaving them would break ordinary caller assignments such as $window or $scope.
$requestScope = $Scope
$requestRomSHA256 = $RomSHA256
$requestProjectDirectory = $ProjectDirectory
$requestSuppressConfirmations = [bool]$SuppressConfirmations
$requestOpenWindow = [bool]$Window
Remove-Variable -Name Scope, RomSHA256, ProjectDirectory, SuppressConfirmations, Window -ErrorAction SilentlyContinue

# Dot-sourcing Repair-DqixPreparedWorkspace.ps1 declares $Workspace/$Scope/... in the
# caller's scope too. Keep and restore the caller's values of exactly those names.
$callerVariables = @{}
foreach ($dependencyName in @('Workspace', 'Scope', 'RomSHA256', 'SourceDataWorkspace', 'Apply')) {
    $dependencyVariable = Get-Variable -Name $dependencyName -ErrorAction SilentlyContinue
    $callerVariables[$dependencyName + ':present'] = [bool]$dependencyVariable
    if ($dependencyVariable) { $callerVariables[$dependencyName] = $dependencyVariable.Value }
}
if (!(Get-Command Test-DqixSafeRelativePath -ErrorAction SilentlyContinue)) { . "$PSScriptRoot\DqixWorkspace.ps1" }
if (!(Get-Command Get-DqixPreparedWorkspaceStatus -ErrorAction SilentlyContinue)) { . "$PSScriptRoot\Repair-DqixPreparedWorkspace.ps1" }
foreach ($dependencyName in @('Workspace', 'Scope', 'RomSHA256', 'SourceDataWorkspace', 'Apply')) {
    Remove-Variable -Name $dependencyName -ErrorAction SilentlyContinue
    if ($callerVariables[$dependencyName + ':present']) {
        Set-Variable -Name $dependencyName -Value $callerVariables[$dependencyName]
    }
}
Remove-Variable -Name callerVariables -ErrorAction SilentlyContinue

# The project source wrappers (DqixPortableProject.ps1) are imported on first use so
# that dot-sourcing this dialog does not compile the project storage types in the
# caller's process. The import runs in a child scope; its DQIX wrapper functions are
# published into this script's scope, and the compiled types are process-wide anyway.
function Initialize-DqixSourceRepairProjectHelpers {
    if (Get-Command Get-DqixProjectSourceStatus -ErrorAction SilentlyContinue) { return }
    $before = @(Get-ChildItem Function: | ForEach-Object { $_.Name })
    $helpers = & {
        . "$PSScriptRoot\DqixPortableProject.ps1"
        Get-ChildItem Function: | Where-Object { $_.Name -like '*Dqix*' -and $before -notcontains $_.Name } | ForEach-Object { $_ }
    }
    if (!(Get-Variable -Name DqixProjectLeases -Scope Script -ErrorAction SilentlyContinue)) {
        $null = New-Variable -Name DqixProjectLeases -Value @{} -Scope Script
    }
    foreach ($helper in $helpers) { Set-Item -Path ('Function:script:' + $helper.Name) -Value $helper.ScriptBlock }
    if (!(Get-Command Get-DqixProjectSourceStatus -ErrorAction SilentlyContinue)) {
        throw 'The project source helpers are unavailable; project source status and reconnect cannot run.'
    }
}

# Resolves a user-supplied scope. Accepted inputs are a prepared ROM scope
# directory (contains prepared-workspace.json), a prepared data workspace below
# such a scope (the viewer passes library.ModelOptions.Workspace), or a prepared
# workspace root whose single scope is discovered by the service.
function Resolve-DqixSourceRepairPlanTargets {
    param([string]$Scope, [string]$RomSHA256)
    $result = [pscustomobject][ordered]@{ Workspace = $null; Scope = $null; RomSHA256 = $null; Error = $null }
    if ($RomSHA256) {
        if ($RomSHA256 -cnotmatch '^[a-f0-9]{64}$') {
            $result.Error = 'A full lowercase ROM SHA256 is required when supplied.'
            return $result
        }
        $result.RomSHA256 = $RomSHA256
    }
    if ([string]::IsNullOrWhiteSpace($Scope)) {
        $result.Error = 'A prepared ROM scope or data workspace path is required.'
        return $result
    }
    try { $path = Get-DqixLocalPath $Scope } catch { $result.Error = $_.Exception.Message; return $result }
    if (!(Test-Path -LiteralPath $path -PathType Container)) {
        $result.Error = "Directory does not exist: $path"
        return $result
    }
    if (Test-Path -LiteralPath (Join-Path $path 'prepared-workspace.json') -PathType Leaf) {
        $result.Scope = $path
        $result.Workspace = [IO.Path]::GetDirectoryName($path.TrimEnd('\'))
        return $result
    }
    $ancestor = $path.TrimEnd('\')
    for ($level = 0; $level -lt 3; $level++) {
        $ancestor = [IO.Path]::GetDirectoryName($ancestor)
        if ([string]::IsNullOrEmpty($ancestor)) { break }
        if ([IO.Path]::GetFileName($ancestor) -notmatch '^(?:[a-f0-9]{16}|[a-f0-9]{64})$') { continue }
        if (Test-Path -LiteralPath (Join-Path $ancestor 'prepared-workspace.json') -PathType Leaf) {
            $result.Scope = $ancestor
            $result.Workspace = [IO.Path]::GetDirectoryName($ancestor)
            return $result
        }
    }
    $result.Workspace = $path
    return $result
}

function Format-DqixSourceRepairPlanSummary {
    param($Plan)
    $lines = [Collections.Generic.List[string]]::new()
    if ($Plan.Prepared) {
        $lines.Add('Prepared workspace: ' + $Plan.Prepared.Status)
        $lines.Add('Reason: ' + $Plan.Prepared.Reason)
        if ($Plan.Scope) { $lines.Add('ROM scope: ' + $Plan.Scope) }
        if ($Plan.Prepared.OldDataWorkspace) { $lines.Add('Recorded data workspace: ' + $Plan.Prepared.OldDataWorkspace) }
        if ($Plan.Prepared.ProposedDataWorkspace) { $lines.Add('Proposed data workspace: ' + $Plan.Prepared.ProposedDataWorkspace) }
        if ($Plan.Prepared.OldCheckpoint) { $lines.Add('Recorded checkpoint: ' + $Plan.Prepared.OldCheckpoint) }
        if ($Plan.Prepared.ProposedCheckpoint) { $lines.Add('Proposed checkpoint: ' + $Plan.Prepared.ProposedCheckpoint) }
        if ($Plan.Prepared.RomSHA256) { $lines.Add('ROM SHA256: ' + $Plan.Prepared.RomSHA256) }
        if ($Plan.Prepared.Error) { $lines.Add('Error: ' + $Plan.Prepared.Error) }
    } elseif ($Plan.Error) {
        $lines.Add('Prepared workspace: unavailable - ' + $Plan.Error)
    } else {
        $lines.Add('Prepared workspace: unavailable')
    }
    if ($Plan.Project) {
        $lines.Add('')
        $lines.Add('Project source: ' + $Plan.Project.Reason)
        if ($Plan.Project.Kind) { $lines.Add('Stored kind: ' + $Plan.Project.Kind) }
        if ($Plan.Project.RelativePath) { $lines.Add('Stored relative path: ' + $Plan.Project.RelativePath) }
        if ($Plan.Project.Message) { $lines.Add($Plan.Project.Message) }
    } elseif ($Plan.ProjectError) {
        $lines.Add('')
        $lines.Add('Project source: unavailable - ' + $Plan.ProjectError)
    } elseif ($Plan.ProjectDirectory) {
        $lines.Add('')
        $lines.Add('Project source: unavailable')
    }
    return ($lines -join "`r`n")
}

function Format-DqixSourceRepairApplyPrompt {
    param($Plan)
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('Repair this prepared workspace now?')
    $lines.Add('')
    $lines.Add($Plan.Summary)
    $lines.Add('')
    $lines.Add('Only the known checkpoint path fields and the prepared pointer are rewritten, the checkpoint hash is recomputed and a portable v2 pointer is written. Retained backups are created first. Nothing is copied, rebuilt or deleted, and a declined or ambiguous state is never written.')
    return ($lines -join "`r`n")
}

# Read-only. Returns the prepared-workspace plan/status and, when
# -ProjectDirectory is supplied, the project source status. No writes.
function Get-DqixSourceRepairPlan {
    [CmdletBinding()]
    param(
        [string]$Scope,
        [string]$RomSHA256,
        [string]$SourceDataWorkspace,
        [string]$ProjectDirectory
    )
    $targets = Resolve-DqixSourceRepairPlanTargets -Scope $Scope -RomSHA256 $RomSHA256
    $prepared = $null
    $planError = $targets.Error
    if (!$planError -and $targets.Workspace) {
        if (!(Get-Command Get-DqixPreparedWorkspaceStatus -ErrorAction SilentlyContinue)) {
            $planError = 'The prepared-workspace repair service is unavailable.'
        } else {
            try {
                $prepared = Get-DqixPreparedWorkspaceStatus -Workspace $targets.Workspace -Scope $targets.Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace
            } catch { $planError = $_.Exception.Message }
        }
    }
    $project = $null
    $projectError = $null
    if ($ProjectDirectory) {
        try {
            Initialize-DqixSourceRepairProjectHelpers
            $project = Get-DqixProjectSourceStatus -ProjectDir $ProjectDirectory
        } catch { $projectError = $_.Exception.Message }
    }
    # Prefer the scope the service actually resolved (a workspace root discovers it).
    $resolvedScope = $targets.Scope
    if (!$resolvedScope -and $prepared -and $prepared.Scope) { $resolvedScope = $prepared.Scope }
    $plan = [pscustomobject][ordered]@{
        Scope = $resolvedScope
        Workspace = $targets.Workspace
        RomSHA256 = $RomSHA256
        ProjectDirectory = $ProjectDirectory
        SourceDataWorkspace = $SourceDataWorkspace
        Prepared = $prepared
        Project = $project
        ProjectError = $projectError
        Repairable = [bool]($prepared -and $prepared.Status -eq 'Relocatable')
        Error = $planError
        Summary = ''
    }
    $plan.Summary = Format-DqixSourceRepairPlanSummary -Plan $plan
    return $plan
}

function New-DqixSourceRepairRefusal {
    param($Plan, [string]$Message)
    return [pscustomobject][ordered]@{
        Status = $(if ($Plan -and $Plan.Prepared) { $Plan.Prepared.Status } else { 'Invalid' })
        Reason = $Message
        Scope = $(if ($Plan) { $Plan.Scope } else { $null })
        RomSHA256 = $(if ($Plan) { $Plan.RomSHA256 } else { $null })
        Applied = $false
        Writes = @()
        Backups = @()
        Error = $Message
    }
}

# Plans first, asks -Confirm with a human-readable summary, and only then calls
# the service apply. The service itself refuses any status other than
# Relocatable, so a declined, ambiguous, invalid or unlocated plan can never
# write. Returns the service result including Applied/Writes/Backups.
function Invoke-DqixSourceRepairApply {
    [CmdletBinding()]
    param(
        [string]$Scope,
        [string]$RomSHA256,
        [string]$SourceDataWorkspace,
        [string]$ProjectDirectory,
        [Parameter(Mandatory)][scriptblock]$Confirm
    )
    $plan = Get-DqixSourceRepairPlan -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace -ProjectDirectory $ProjectDirectory
    if (!$plan.Prepared) {
        return New-DqixSourceRepairRefusal $plan 'The prepared workspace plan is unavailable; nothing was written.'
    }
    $status = $plan.Prepared
    if ($status.Status -eq 'Current') { return $status }
    $located = [bool]($status.Status -eq 'Disconnected' -and $SourceDataWorkspace)
    if ($status.Status -ne 'Relocatable' -and !$located) {
        $status.Error = "Refusing to repair from status $($status.Status): $($status.Reason)"
        return $status
    }
    $answer = $false
    try { $answer = & $Confirm (Format-DqixSourceRepairApplyPrompt -Plan $plan) }
    catch { $status.Error = 'Confirmation failed: ' + $_.Exception.Message; return $status }
    if (!$answer) { $status.Error = 'Repair declined; no files were written.'; return $status }
    $targets = Resolve-DqixSourceRepairPlanTargets -Scope $Scope -RomSHA256 $RomSHA256
    if (!$targets.Workspace) { $status.Error = 'The prepared workspace root could not be resolved; nothing was written.'; return $status }
    return Repair-DqixPreparedWorkspace -Workspace $targets.Workspace -Scope $targets.Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace -Apply
}

# Startup helper: plans and repairs once for a Relocatable plan after the
# caller's confirmation. Current/Ambiguous/Invalid/Disconnected plans and a
# declined answer never write. Returns the outcome so the caller can retry
# discovery once when Applied is true.
function Request-DqixStartupRepair {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Scope,
        [string]$RomSHA256,
        [string]$SourceDataWorkspace,
        [Parameter(Mandatory)][scriptblock]$Confirm
    )
    $plan = Get-DqixSourceRepairPlan -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace
    $outcome = [pscustomobject][ordered]@{
        Applied = $false
        Status = $(if ($plan.Prepared) { $plan.Prepared.Status } else { 'Invalid' })
        Summary = $plan.Summary
        Error = $plan.Error
        Result = $plan.Prepared
        Plan = $plan
    }
    if ($plan.Error -or !$plan.Prepared) { return $outcome }
    if ($plan.Prepared.Status -ne 'Relocatable') { return $outcome }
    $result = Invoke-DqixSourceRepairApply -Scope $Scope -RomSHA256 $RomSHA256 -SourceDataWorkspace $SourceDataWorkspace -Confirm $Confirm
    $outcome.Result = $result
    $outcome.Applied = [bool]$result.Applied
    $outcome.Status = $result.Status
    $outcome.Error = $result.Error
    $refreshed = Get-DqixSourceRepairPlan -Scope $Scope -RomSHA256 $RomSHA256
    $outcome.Plan = $refreshed
    $outcome.Summary = $refreshed.Summary
    return $outcome
}

# Verifies an explicit source file against the stored project identity. An
# external (outside-project) file is accepted for this session only and is never
# persisted; an inside-project file is persisted through the existing lease and
# transactional save. Nothing is written before -Confirm answers truthy.
function Connect-DqixSourceRepairSource {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDirectory,
        [Parameter(Mandatory)][string]$ExplicitPath,
        [Parameter(Mandatory)][scriptblock]$Confirm
    )
    $outcome = [pscustomobject][ordered]@{
        Accepted = $false; Persisted = $false; SessionPath = $null; RelativePath = $null
        Reason = $null; Message = $null; Note = ''; Error = $null
    }
    Initialize-DqixSourceRepairProjectHelpers
    $stored = Get-DqixProjectSourceStatus -ProjectDir $ProjectDirectory
    if ($stored.Reason -eq 'no-source') { $outcome.Error = 'The project has no stored ROM source identity to verify against.'; return $outcome }
    $answer = $false
    try {
        $answer = & $Confirm ("Verify this source file against the stored full-hash identity?`r`n`r`n$ExplicitPath`r`n`r`nIdentity is accepted only on an exact full SHA256 and length match. A file inside the project is persisted through the existing project save; an external file stays session-only and is never persisted.")
    } catch { $outcome.Error = 'Confirmation failed: ' + $_.Exception.Message; return $outcome }
    if (!$answer) { $outcome.Error = 'Connect declined; nothing was written.'; return $outcome }
    $result = Connect-DqixProjectRomSource -ProjectDir $ProjectDirectory -ExplicitPath $ExplicitPath
    $outcome.Reason = $result.Reason
    $outcome.Message = $result.Message
    $outcome.SessionPath = $result.SessionPath
    if (!$result.Accepted) { $outcome.Error = "Source not accepted ($($result.Reason)): $($result.Message)"; return $outcome }
    $outcome.Accepted = $true
    if ($result.InsideProject) {
        try {
            # The service re-resolves and re-verifies this project-relative path through
            # its own reparse/containment and hash checks before any write.
            $projectFull = [DqixDurableJson]::SafePath($ProjectDirectory).TrimEnd('\')
            $sessionFull = [DqixDurableJson]::SafePath($result.SessionPath)
            if (![DqixDurableJson]::Inside($sessionFull, $projectFull)) { throw 'The accepted source is not inside the project directory.' }
            $relative = $sessionFull.Substring($projectFull.Length).TrimStart('\')
            if ([string]::IsNullOrEmpty($relative)) { throw 'The accepted source has no project-relative path.' }
            $kind = if ($stored.Kind) { $stored.Kind } else { 'external-link' }
            Set-DqixProjectRomSource -ProjectDir $ProjectDirectory -Kind $kind -RelativePath $relative -FullHash $result.ExpectedHash -SizeBytes $result.ExpectedBytes
            $outcome.Persisted = $true
            $outcome.RelativePath = $relative
            $outcome.Note = 'Verified in-project source persisted as romSource: ' + $relative
        } catch {
            $outcome.Error = 'Source verified for this session, but persisting it failed: ' + $_.Exception.Message
            $outcome.Note = 'Verified source accepted for this session only; not persisted: ' + $result.SessionPath
        }
    } else {
        $outcome.Note = 'External source accepted for this session only; not persisted: ' + $result.SessionPath
    }
    return $outcome
}

# Clears only romSource through the existing lease and transactional save. The
# source file, research files and every other project field are untouched.
function Clear-DqixSourceRepairSource {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDirectory,
        [Parameter(Mandatory)][scriptblock]$Confirm
    )
    $outcome = [pscustomobject][ordered]@{ Cleared = $false; Note = ''; Error = $null }
    Initialize-DqixSourceRepairProjectHelpers
    $stored = Get-DqixProjectSourceStatus -ProjectDir $ProjectDirectory
    if ($stored.Reason -eq 'no-source') { $outcome.Note = 'The project has no stored romSource to clear.'; return $outcome }
    $answer = $false
    try {
        $answer = & $Confirm ("Clear the stored romSource from this project?`r`n`r`nStored relative path: $($stored.RelativePath)`r`n`r`nOnly the romSource field is removed; the source file, research files and all other fields are retained.")
    } catch { $outcome.Error = 'Confirmation failed: ' + $_.Exception.Message; return $outcome }
    if (!$answer) { $outcome.Error = 'Clear declined; nothing was written.'; return $outcome }
    Clear-DqixProjectRomSource -ProjectDir $ProjectDirectory
    $outcome.Cleared = $true
    $outcome.Note = 'Stored romSource cleared; the source file and research files are retained.'
    return $outcome
}

# The visual dialog. On open it shows the plan/status text only; every plan
# mutation asks for confirmation unless -SuppressConfirmations (documented
# test/automation hook that answers the confirmation only - the services are
# unchanged). The project section is status-only: project source connect/clear
# run in the viewer's Research tab through its in-process lease.
function Open-DqixSourceRepairForm {
    [CmdletBinding()]
    param(
        [string]$Scope,
        [string]$RomSHA256,
        [string]$ProjectDirectory,
        [switch]$SuppressConfirmations
    )
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $formState = @{
        Scope = $Scope
        RomSHA256 = $RomSHA256
        ProjectDirectory = $ProjectDirectory
        SourceDataWorkspace = $null
        Notice = ''
        Plan = $null
    }
    $confirm = $null
    if ($SuppressConfirmations) {
        $confirm = { param([string]$Text) return $true }
    } else {
        $confirm = { param([string]$Text) return ([Windows.Forms.MessageBox]::Show($Text, 'DQIX source repair confirmation', [Windows.Forms.MessageBoxButtons]::YesNo, [Windows.Forms.MessageBoxIcon]::Question) -eq [Windows.Forms.DialogResult]::Yes) }
    }
    function New-SourceRepairButton([string]$Name, [string]$Text) {
        $button = [Windows.Forms.Button]::new()
        $button.Name = $Name
        $button.Text = $Text
        $button.AccessibleName = $Text
        $button.AutoSize = $true
        $button.Margin = [Windows.Forms.Padding]::new(4)
        return $button
    }
    $form = [Windows.Forms.Form]::new()
    $form.Name = 'DqixSourceRepairForm'
    $form.Text = 'DQIX source repair and reconnect'
    $form.Width = 900
    $form.Height = 620
    $form.MinimumSize = [Drawing.Size]::new(720, 460)
    $form.StartPosition = [Windows.Forms.FormStartPosition]::CenterScreen
    $flow = [Windows.Forms.FlowLayoutPanel]::new()
    $flow.Dock = [Windows.Forms.DockStyle]::Fill
    $flow.FlowDirection = [Windows.Forms.FlowDirection]::TopDown
    $flow.WrapContents = $false
    $flow.AutoScroll = $true
    $flow.Padding = [Windows.Forms.Padding]::new(12)
    $planCaption = [Windows.Forms.Label]::new()
    $planCaption.Text = 'Prepared workspace plan and status. Read-only until you confirm a repair; no ROM preparation or extraction runs here.'
    $planCaption.AutoSize = $true
    $planCaption.MaximumSize = [Drawing.Size]::new(850, 0)
    $readyLabel = [Windows.Forms.Label]::new()
    $readyLabel.Name = 'SourceRepairReady'
    $readyLabel.AutoSize = $true
    $readyLabel.MaximumSize = [Drawing.Size]::new(850, 0)
    $readyLabel.BorderStyle = [Windows.Forms.BorderStyle]::FixedSingle
    $readyLabel.Padding = [Windows.Forms.Padding]::new(6)
    $planButtons = [Windows.Forms.FlowLayoutPanel]::new()
    $planButtons.AutoSize = $true
    $planButtons.WrapContents = $false
    $projectCaption = [Windows.Forms.Label]::new()
    $projectCaption.Text = 'Project source status (read-only here). While a project is open in the viewer, connect or clear its stored source in the Research tab; this dialog cannot share the project lease, so it never mutates project sources.'
    $projectCaption.AutoSize = $true
    $projectCaption.MaximumSize = [Drawing.Size]::new(850, 0)
    $projectLabel = [Windows.Forms.Label]::new()
    $projectLabel.Name = 'ProjectSourceStatus'
    $projectLabel.AutoSize = $true
    $projectLabel.MaximumSize = [Drawing.Size]::new(850, 0)
    $projectLabel.BorderStyle = [Windows.Forms.BorderStyle]::FixedSingle
    $projectLabel.Padding = [Windows.Forms.Padding]::new(6)
    $projectButtons = [Windows.Forms.FlowLayoutPanel]::new()
    $projectButtons.AutoSize = $true
    $projectButtons.WrapContents = $false
    $repairButton = New-SourceRepairButton 'RepairNow' 'Repair prepared workspace now'
    $locateButton = New-SourceRepairButton 'LocateData' 'Locate data workspace'
    $closeButton = New-SourceRepairButton 'Close' 'Close'
    $planButtons.Controls.AddRange([Windows.Forms.Control[]]@($repairButton, $locateButton))
    $projectButtons.Controls.AddRange([Windows.Forms.Control[]]@($closeButton))
    $flow.Controls.AddRange([Windows.Forms.Control[]]@($planCaption, $readyLabel, $planButtons, $projectCaption, $projectLabel, $projectButtons))
    $form.Controls.Add($flow)

    function Refresh-SourceRepairForm {
        $plan = Get-DqixSourceRepairPlan -Scope $formState.Scope -RomSHA256 $formState.RomSHA256 -SourceDataWorkspace $formState.SourceDataWorkspace -ProjectDirectory $formState.ProjectDirectory
        $formState.Plan = $plan
        $text = $plan.Summary
        if ($formState.Notice) { $text += "`r`n`r`n" + $formState.Notice }
        $readyLabel.Text = $text
        if ($plan.Project) {
            $projectText = 'Project source: ' + $plan.Project.Reason
            if ($plan.Project.Kind) { $projectText += "`r`nStored kind: " + $plan.Project.Kind }
            if ($plan.Project.RelativePath) { $projectText += "`r`nStored relative path: " + $plan.Project.RelativePath }
            if ($plan.Project.Message) { $projectText += "`r`n" + $plan.Project.Message }
        } elseif ($plan.ProjectError) {
            $projectText = 'Project source: unavailable - ' + $plan.ProjectError
        } elseif ($formState.ProjectDirectory) {
            $projectText = 'Project source: unavailable'
        } else {
            $projectText = 'No project selected. Open a research project in the viewer; its stored source is shown and changed in the Research tab.'
        }
        if ($formState.ProjectDirectory) {
            $projectText += "`r`n`r`nProject source changes happen in the viewer's Research tab while the project is open; this dialog holds no project lease and does not offer them."
        }
        $projectLabel.Text = $projectText
        $repairButton.Enabled = [bool]($plan.Prepared -and $plan.Prepared.Status -eq 'Relocatable')
        $locateButton.Enabled = [bool]($plan.Prepared -and $plan.Prepared.Status -eq 'Disconnected')
        return $plan
    }
    function Invoke-SourceRepairFormStep([scriptblock]$Action) {
        try { & $Action } catch { $formState.Notice = 'ERROR: ' + $_.Exception.Message }
        try { Refresh-SourceRepairForm | Out-Null } catch { $readyLabel.Text = 'ERROR: ' + $_.Exception.Message }
        [Windows.Forms.Application]::DoEvents()
    }

    $repairButton.add_Click({
        Invoke-SourceRepairFormStep {
            $plan = $formState.Plan
            if (!$plan -or !$plan.Prepared) { throw 'The prepared workspace plan is unavailable.' }
            if ($plan.Prepared.Status -eq 'Current') { $formState.Notice = 'The prepared pointer is already current; nothing was written.'; return }
            if ($plan.Prepared.Status -ne 'Relocatable') { throw "The plan is not repairable ($($plan.Prepared.Status)): $($plan.Prepared.Reason)" }
            $result = Invoke-DqixSourceRepairApply -Scope $formState.Scope -RomSHA256 $formState.RomSHA256 -SourceDataWorkspace $formState.SourceDataWorkspace -ProjectDirectory $formState.ProjectDirectory -Confirm $confirm
            if ($result.Applied) {
                $backups = @($result.Backups)
                $formState.Notice = "Repair applied. Retained backups: " + ($backups -join '; ')
            } else {
                $formState.Notice = 'Repair did not complete: ' + $(if ($result.Error) { $result.Error } else { 'the plan is no longer relocatable.' })
            }
        }
    })
    $locateButton.add_Click({
        Invoke-SourceRepairFormStep {
            $dialog = [Windows.Forms.FolderBrowserDialog]::new()
            try {
                $dialog.Description = 'Choose the relocated data workspace that stays under the ROM scope and still matches the recorded ROM identity and checkpoint hash. Nothing is copied.'
                $dialog.ShowNewFolderButton = $false
                if ($dialog.ShowDialog($form) -ne [Windows.Forms.DialogResult]::OK) { return }
                $formState.SourceDataWorkspace = $dialog.SelectedPath
            } finally { $dialog.Dispose() }
            $plan = Get-DqixSourceRepairPlan -Scope $formState.Scope -RomSHA256 $formState.RomSHA256 -SourceDataWorkspace $formState.SourceDataWorkspace
            if ($plan.Prepared -and $plan.Prepared.Status -eq 'Relocatable') {
                $formState.Notice = 'The located data workspace matches the recorded identity and checkpoint hash; the repair button is now enabled.'
            } elseif ($plan.Prepared) {
                $formState.Notice = "The located data workspace is not accepted ($($plan.Prepared.Status)): $($plan.Prepared.Reason)"
            } else {
                $formState.Notice = 'The located data workspace could not be planned: ' + $plan.Error
            }
        }
    })
    $closeButton.add_Click({ $form.Close() })
    $form.add_Shown({
        param($sender, $eventArgs)
        try {
            if (!('DqixSourceRepairShell.WindowNative' -as [type])) {
                Add-Type -Namespace DqixSourceRepairShell -Name WindowNative -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr hWnd, int nCmdShow);'
            }
            [void][DqixSourceRepairShell.WindowNative]::ShowWindow($sender.Handle, 5)
        } catch { }
    })
    try {
        Refresh-SourceRepairForm | Out-Null
        [Windows.Forms.Application]::Run($form)
    } finally {
        $form.Dispose()
    }
}

if ($MyInvocation.InvocationName -ne '.' -or $requestOpenWindow) {
    Open-DqixSourceRepairForm -Scope $requestScope -RomSHA256 $requestRomSHA256 -ProjectDirectory $requestProjectDirectory -SuppressConfirmations:$requestSuppressConfirmations
}
# Leave only the dialog functions (and any caller values restored above) in this scope.
Remove-Variable -Name requestScope, requestRomSHA256, requestProjectDirectory, requestSuppressConfirmations, requestOpenWindow -ErrorAction SilentlyContinue
