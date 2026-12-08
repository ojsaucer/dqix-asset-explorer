<#
.SYNOPSIS
Explicit candidate/cohort-aware performance entry point.
.DESCRIPTION
This legacy entry point no longer reads the repository's historical checkpoint or
hardcoded counts. It delegates to Measure-DqixCandidatePerformance.ps1 with explicit
candidate, checkpoint, cache and output arguments. Use -NavigationOnly to skip the
optional model measurement; use -Profile to retain trace samples.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$AppDirectory,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$CacheRoot,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [string]$DataWorkspace,
    [ValidateSet('development','candidate')][string]$EvidenceLabel = 'development',
    [ValidateRange(3,10)][int]$WarmSamples = 3,
    [ValidateRange(30,1800)][int]$TimeoutSeconds = 300,
    [switch]$NavigationOnly,
    [switch]$Profile
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\Measure-DqixCandidatePerformance.ps1" @PSBoundParameters
exit $LASTEXITCODE
