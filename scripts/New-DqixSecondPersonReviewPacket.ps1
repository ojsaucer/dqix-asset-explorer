<#
.SYNOPSIS
Builds a metadata-only second-person review packet for a portable research project.

.DESCRIPTION
The packet lets another person independently import the project's exported research,
inspect it, add their own review through the app, and return a package. It contains
only metadata: the research export (JSON + Markdown), byte copies of the reviewed
pilot source manifest, reference index and review guide, and a deterministic
packet-manifest.json with per-file sizes/SHA256 and an explicit redaction list.

Guarantees:
- Performs no writes until every refusal condition has passed; refusals write nothing.
- Refuses a leased project (`project.lock` present). Stale-owner inspection is
  explicit and never automatic.
- Never copies project.json, romSource identity, external source paths, history
  archives, or any game bytes, and never writes an absolute source-project path
  into a packet file.
- Two builds with the same inputs and PacketId are byte-identical, including
  packet-manifest.json (GeneratedAtUtc is null; no wall-clock values).
- Verifies the project tree and the three input files are unchanged after the build.

Dot-sourcing this file only defines functions (Get-DqixReviewPacketReadiness,
New-DqixSecondPersonReviewPacket, Get-DqixProjectTreeDigest and internal helpers)
and loads the storage models when absent.
#>
[CmdletBinding()]
param(
    [string]$ProjectDirectory,
    [string]$OutputDirectory,
    [string]$PacketId,
    [string]$ManifestPath,
    [string]$ReferenceIndexPath,
    [string]$ReviewGuidePath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$reviewPacketRoot = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName

# Capture the run request, then drop this script's own parameter variables.
# Dot-sourcing a parameterized script assigns those names in the caller's scope,
# so leaving them would clobber ordinary caller assignments.
$requestProjectDirectory = $ProjectDirectory
$requestOutputDirectory = $OutputDirectory
$requestPacketId = $PacketId
$requestManifestPath = $ManifestPath
$requestReferenceIndexPath = $ReferenceIndexPath
$requestReviewGuidePath = $ReviewGuidePath
Remove-Variable -Name ProjectDirectory, OutputDirectory, PacketId, ManifestPath, ReferenceIndexPath, ReviewGuidePath -ErrorAction SilentlyContinue

$reviewPacketDependencyFiles = @()
if (!('DqixDurableJson' -as [type])) { $reviewPacketDependencyFiles += 'DqixDurableJson.cs' }
if (!('DqixPortableProject' -as [type])) { $reviewPacketDependencyFiles += 'DqixPortableProject.cs' }
if (!('DqixResearchStore' -as [type])) { $reviewPacketDependencyFiles += @('DqixResearchStore.cs','DqixExportRules.cs', 'DqixResearchWorkflow.cs') }
if ($reviewPacketDependencyFiles.Count -gt 0) {
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root $reviewPacketRoot -Paths @($reviewPacketDependencyFiles | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $reviewPacketRoot $_) -PathType Leaf) { Join-Path $reviewPacketRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($reviewPacketRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($reviewPacketRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $reviewPacketRoot ('src\DqixDesktop\' + $_) } ) }) })
}

function Get-DqixReviewPacketInputPaths {
    [CmdletBinding()]
    param(
        [string]$ManifestPath,
        [string]$ReferenceIndexPath,
        [string]$ReviewGuidePath
    )
    $manifest = if ([String]::IsNullOrWhiteSpace($ManifestPath)) { Join-Path $reviewPacketRoot 'data\dqix-monster-naming-pilot-sources.json' } else { [IO.Path]::GetFullPath($ManifestPath) }
    $index = if ([String]::IsNullOrWhiteSpace($ReferenceIndexPath)) { Join-Path $reviewPacketRoot 'data\reference-index\reference-index.json' } else { [IO.Path]::GetFullPath($ReferenceIndexPath) }
    $guide = if ([String]::IsNullOrWhiteSpace($ReviewGuidePath)) { Join-Path $reviewPacketRoot 'docs\workbench\second-person-review-packet.md' } else { [IO.Path]::GetFullPath($ReviewGuidePath) }
    return [pscustomobject]@{ Manifest = $manifest; ReferenceIndex = $index; ReviewGuide = $guide }
}

function Test-DqixReviewPacketInputs {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Inputs)
    foreach ($entry in @(@('pilot manifest', $Inputs.Manifest), @('reference index', $Inputs.ReferenceIndex), @('review guide', $Inputs.ReviewGuide))) {
        if (!(Test-Path -LiteralPath $entry[1] -PathType Leaf)) { return "Input file missing: $($entry[0]) ($($entry[1]))." }
        if ((Get-Item -LiteralPath $entry[1]).Length -eq 0) { return "Input file is empty: $($entry[0]) ($($entry[1]))." }
    }
    return $null
}

function Get-DqixProjectTreeDigest {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDirectory,
        [string]$ExcludePath
    )
    $root = [DqixDurableJson]::SafePath($ProjectDirectory).TrimEnd('\')
    $exclude = $null
    if (![String]::IsNullOrWhiteSpace($ExcludePath)) {
        try {
            $candidate = [DqixDurableJson]::SafePath($ExcludePath).TrimEnd('\')
            if ([DqixDurableJson]::Inside($candidate, $root)) { $exclude = $candidate }
        } catch { }
    }
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $pending = New-Object 'System.Collections.Generic.Stack[string]'
    $pending.Push($root)
    while ($pending.Count -gt 0) {
        $current = $pending.Pop()
        if ($null -ne $exclude -and $current.Equals($exclude, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $relative = $current.Substring($root.Length).TrimStart('\')
        if ($relative.Length -gt 0) { $lines.Add('dir ' + $relative) }
        foreach ($file in [IO.Directory]::GetFiles($current)) {
            $full = [DqixDurableJson]::SafePath($file)
            $rel = $full.Substring($root.Length + 1)
            $lines.Add('file ' + $rel + ' ' + (Get-Item -LiteralPath $full).Length + ' ' + [DqixDurableJson]::Hash($full))
        }
        foreach ($child in [IO.Directory]::GetDirectories($current)) { $pending.Push([DqixDurableJson]::SafePath($child)) }
    }
    $lines.Sort([StringComparer]::Ordinal)
    return [DqixDurableJson]::HashText([String]::Join("`n", $lines))
}

function Get-DqixReviewPacketReadiness {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDirectory,
        [string]$OutputDirectory,
        [string]$ManifestPath,
        [string]$ReferenceIndexPath,
        [string]$ReviewGuidePath
    )
    # Read-only: performs no writes and creates nothing.
    $status = [pscustomobject]@{ Ready = $false; Reason = '' }
    if ([String]::IsNullOrWhiteSpace($ProjectDirectory)) { $status.Reason = 'ProjectDirectory is required.'; return $status }
    $project = $null
    try { $project = [DqixDurableJson]::SafePath($ProjectDirectory).TrimEnd('\') } catch { $status.Reason = 'Project directory is not a valid local path: ' + $_.Exception.Message; return $status }
    if (Test-Path -LiteralPath (Join-Path $project 'project.lock')) { $status.Reason = 'Project is leased (project.lock exists). Close the project first; stale-owner inspection is explicit.'; return $status }
    if (!(Test-Path -LiteralPath (Join-Path $project 'project.json') -PathType Leaf)) { $status.Reason = 'Not a portable research project: project.json is missing.'; return $status }
    try { [DqixPortableProject]::OpenProject($project) | Out-Null } catch { $status.Reason = 'Project cannot be opened: ' + $_.Exception.Message; return $status }
    $research = Join-Path $project 'research\research.json'
    if (!(Test-Path -LiteralPath $research -PathType Leaf)) { $status.Reason = 'Research has not been saved yet (research\research.json is missing).'; return $status }
    $store = $null
    try { $store = [DqixResearchStore]::FromJson([DqixDurableJson]::ReadText($research)) } catch { $status.Reason = 'Research cannot be exported: ' + $_.Exception.Message; return $status }
    if ($store.IsReadOnly) { $status.Reason = 'Legacy schema-1 research is retained read-only; explicit migration is required before a review packet can be built.'; return $status }
    $missing = Test-DqixReviewPacketInputs (Get-DqixReviewPacketInputPaths -ManifestPath $ManifestPath -ReferenceIndexPath $ReferenceIndexPath -ReviewGuidePath $ReviewGuidePath)
    if ($missing) { $status.Reason = $missing; return $status }
    if (![String]::IsNullOrWhiteSpace($OutputDirectory)) {
        $output = $null
        try { $output = [DqixDurableJson]::SafePath($OutputDirectory).TrimEnd('\') } catch { $status.Reason = 'Output directory is not a valid local path: ' + $_.Exception.Message; return $status }
        if ([DqixDurableJson]::Inside($output, (Join-Path $project 'research'))) { $status.Reason = 'Output directory must not be inside the project research directory: ' + $output; return $status }
        if (Test-Path -LiteralPath $output) {
            if (!(Test-Path -LiteralPath $output -PathType Container)) { $status.Reason = 'Output path exists and is not a directory: ' + $output; return $status }
            if (@(Get-ChildItem -LiteralPath $output -Force).Count -gt 0) { $status.Reason = 'Output directory exists and is not empty: ' + $output; return $status }
        }
    }
    $status.Ready = $true
    $status.Reason = 'Ready to build the second-person review packet.'
    return $status
}

function New-DqixSecondPersonReviewPacket {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDirectory,
        [Parameter(Mandatory)][string]$OutputDirectory,
        [string]$PacketId,
        [string]$ManifestPath,
        [string]$ReferenceIndexPath,
        [string]$ReviewGuidePath
    )
    $readiness = Get-DqixReviewPacketReadiness -ProjectDirectory $ProjectDirectory -OutputDirectory $OutputDirectory -ManifestPath $ManifestPath -ReferenceIndexPath $ReferenceIndexPath -ReviewGuidePath $ReviewGuidePath
    if (!$readiness.Ready) { throw [IO.InvalidDataException]::new('Review packet refused: ' + $readiness.Reason) }

    $project = [DqixDurableJson]::SafePath($ProjectDirectory).TrimEnd('\')
    $info = [DqixPortableProject]::OpenProject($project)
    $inputs = Get-DqixReviewPacketInputPaths -ManifestPath $ManifestPath -ReferenceIndexPath $ReferenceIndexPath -ReviewGuidePath $ReviewGuidePath
    $missing = Test-DqixReviewPacketInputs $inputs
    if ($missing) { throw [IO.InvalidDataException]::new('Review packet refused: ' + $missing) }
    if ([String]::IsNullOrWhiteSpace($PacketId)) { $PacketId = 'review-' + $info.ProjectId }
    if ($PacketId -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$') { throw [IO.InvalidDataException]::new('Review packet refused: PacketId must be a file-name-safe identifier.') }

    $store = [DqixResearchStore]::FromJson([DqixDurableJson]::ReadText((Join-Path $project 'research\research.json')))
    if ($store.IsReadOnly) { throw [IO.InvalidDataException]::new('Review packet refused: Legacy schema-1 research is retained read-only; explicit migration is required.') }
    $researchJson = [DqixResearchStore]::ExportJson($store)
    $researchMarkdown = [DqixResearchStore]::ExportMarkdown($store)
    $output = [DqixDurableJson]::SafePath($OutputDirectory).TrimEnd('\')

    # The build must not modify the project or the checkout: capture digests of the
    # project tree (excluding a fresh output subtree inside the project) and of the
    # three input files before any write, and re-verify them after the packet.
    $treeBefore = Get-DqixProjectTreeDigest -ProjectDirectory $project -ExcludePath $output
    $inputHashes = @{}
    foreach ($entry in @($inputs.Manifest, $inputs.ReferenceIndex, $inputs.ReviewGuide)) { $inputHashes[$entry] = [DqixDurableJson]::Hash($entry) }

    $fileNames = @('research-export.json', 'research-export.md', 'pilot-manifest.json', 'reference-index.json', 'review-guide.md')
    if (!(Test-Path -LiteralPath $output)) { [void][IO.Directory]::CreateDirectory($output) }
    [DqixDurableJson]::WriteNew((Join-Path $output $fileNames[0]), $researchJson)
    [DqixDurableJson]::WriteNew((Join-Path $output $fileNames[1]), $researchMarkdown)
    [DqixDurableJson]::CopyNew($inputs.Manifest, (Join-Path $output $fileNames[2]))
    [DqixDurableJson]::CopyNew($inputs.ReferenceIndex, (Join-Path $output $fileNames[3]))
    [DqixDurableJson]::CopyNew($inputs.ReviewGuide, (Join-Path $output $fileNames[4]))

    $manifest = New-Object 'System.Collections.Generic.Dictionary[string,object]'
    $manifest.Add('PacketSchemaVersion', 1)
    $manifest.Add('PacketId', $PacketId)
    $manifest.Add('ProjectId', $info.ProjectId)
    $manifest.Add('ProjectName', $info.DisplayName)
    $manifest.Add('ResearchSchemaVersion', [DqixResearchStore]::SchemaVersion)
    $fileEntries = New-Object 'System.Collections.Generic.List[object]'
    foreach ($name in $fileNames) {
        $full = Join-Path $output $name
        $entry = New-Object 'System.Collections.Generic.Dictionary[string,object]'
        $entry.Add('Name', $name)
        $entry.Add('Bytes', (Get-Item -LiteralPath $full).Length)
        $entry.Add('SHA256', [DqixDurableJson]::Hash($full))
        $fileEntries.Add($entry)
    }
    $manifest.Add('Files', $fileEntries)
    $redactions = New-Object 'System.Collections.Generic.List[object]'
    $redactions.Add('romSource identity (kind/relativePath/fullHash/sizeBytes) omitted')
    $redactions.Add('external source paths omitted')
    $redactions.Add('only current research state exported (history archives stay private)')
    $manifest.Add('Redactions', $redactions)
    $manifest.Add('GeneratedAtUtc', $null)
    [DqixDurableJson]::WriteNew((Join-Path $output 'packet-manifest.json'), [DqixDurableJson]::Serialize($manifest))

    $treeAfter = Get-DqixProjectTreeDigest -ProjectDirectory $project -ExcludePath $output
    if ($treeAfter -cne $treeBefore) { throw [IO.IOException]::new('Project tree changed during the packet build; the packet was still written to the output directory. Review the project directory.') }
    foreach ($entry in @($inputs.Manifest, $inputs.ReferenceIndex, $inputs.ReviewGuide)) {
        if ([DqixDurableJson]::Hash($entry) -cne $inputHashes[$entry]) { throw [IO.IOException]::new('An input file changed during the packet build; the packet may be inconsistent.') }
    }

    return [pscustomobject]@{
        PacketDirectory = $output
        PacketId = $PacketId
        PacketManifestPath = Join-Path $output 'packet-manifest.json'
        ProjectId = $info.ProjectId
        Files = $fileNames
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    New-DqixSecondPersonReviewPacket -ProjectDirectory $requestProjectDirectory -OutputDirectory $requestOutputDirectory -PacketId $requestPacketId -ManifestPath $requestManifestPath -ReferenceIndexPath $requestReferenceIndexPath -ReviewGuidePath $requestReviewGuidePath
}
Remove-Variable -Name requestProjectDirectory, requestOutputDirectory, requestPacketId, requestManifestPath, requestReferenceIndexPath, requestReviewGuidePath -ErrorAction SilentlyContinue
