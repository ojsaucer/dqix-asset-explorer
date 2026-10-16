<#
.SYNOPSIS
Validates an existing staged library and audits coverage without rebuilding or publishing.
.DESCRIPTION
Checks the original pipeline inputs and completed preparation checkpoints before
using the staged library. Always revalidates images and sources; private reports
are evidence from this run, not permission to skip future integrity checks.
Interrupted coverage output is preserved. No upload or publication is performed.
#>
[CmdletBinding()]
param(
    [string]$WorkDirectory,
    [switch]$ValidationOnly
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$WorkDirectory){$WorkDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$work = (Resolve-Path -LiteralPath $WorkDirectory).Path
$lock = [IO.File]::Open("$work\run.lock", 'OpenOrCreate', 'ReadWrite', 'None')
$report = [ordered]@{
    SchemaVersion = 1
    Status = 'running'
    ArtifactValidated = $false
    CoverageAudited = $false
    FullyExported = $false
    PublicPublicationAuthorized = $false
    PublicationPerformed = $false
    LibraryDirectory = "$work\library"
    StartedAtUTC = [DateTime]::UtcNow.ToString('o')
    Note = 'Private staged outputs only. Future runs must revalidate images and source bytes.'
}
function Save-PrivateReport {
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$work\private-validation.json" -Encoding UTF8
}
try {
    Save-PrivateReport
    $fingerprint = Get-Content -LiteralPath "$work\fingerprint.json" -Raw | ConvertFrom-Json
    foreach ($input in $fingerprint.Inputs) {
        if (!(Test-Path -LiteralPath $input.Path -PathType Leaf) -or
            (Get-FileHash -LiteralPath $input.Path -Algorithm SHA256).Hash -cne $input.Hash) {
            throw "Original pipeline input changed or missing: $($input.Path)"
        }
    }
    foreach ($stage in @('combined', 'context', 'metadata')) {
        $checkpoint = Get-Content -LiteralPath "$work\$stage.complete.json" -Raw | ConvertFrom-Json
        foreach ($artifact in $checkpoint.Artifacts) {
            if (!(Test-Path -LiteralPath $artifact.Path -PathType Leaf) -or
                (Get-FileHash -LiteralPath $artifact.Path -Algorithm SHA256).Hash -cne $artifact.Hash) {
                throw "Preparation checkpoint artifact changed or missing: $($artifact.Path)"
            }
        }
    }
    $library = "$work\library"
    $summary = Get-Content -LiteralPath "$library\summary.json" -Raw | ConvertFrom-Json
    if ($summary.InvalidImages -ne 0 -or $summary.CopyFailures -ne 0 -or
        $summary.CanonicalAssets -ne $summary.FullResolutionPngs) {
        throw 'Staged construction summary is not eligible for full validation.'
    }
    Write-Host 'Validating existing private library without rebuilding PNGs.'
    & "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory $library
    $validation = Get-Content -LiteralPath "$library\validation.json" -Raw | ConvertFrom-Json
    if (!$validation.Passed) { throw 'Private library artifact/source validation failed.' }
    $report.ArtifactValidated = $true
    $report['ValidationReport'] = "$library\validation.json"
    $report['ValidatedAtUTC'] = [DateTime]::UtcNow.ToString('o')
    $report.Status = 'artifact-validated'
    Save-PrivateReport
    if ($ValidationOnly) {
        Write-Host 'Private artifact/source validation completed. Coverage was not requested; nothing was published.'
        return
    }
    $coverage = "$work\coverage"
    if (Test-Path -LiteralPath $coverage) {
        $interrupted = $coverage + '.previous-' + [DateTime]::UtcNow.Ticks
        Move-Item -LiteralPath $coverage -Destination $interrupted
        Write-Host "Preserved previous coverage output: $interrupted"
    }
    $arguments = @{
        LibraryDirectory = $library
        CandidatePath = "$work\metadata\candidates.csv"
        OutputDirectory = $coverage
    }
    if ($fingerprint.Recovery) {
        $arguments.RecoveryManifestPaths = @("$($fingerprint.Recovery)\resources.csv")
    }
    Write-Host 'Auditing coverage locally; unresolved graphics remain blockers.'
    & "$PSScriptRoot\Audit-DqixTextureCoverage.ps1" @arguments
    $coverageSummary = Get-Content -LiteralPath "$coverage\summary.json" -Raw | ConvertFrom-Json
    if (!$coverageSummary.CoverageAudited) { throw 'Coverage audit contains unaudited/global input failures.' }
    $report.CoverageAudited = $true
    $report.Status = 'complete'
    $report['CoverageReport'] = "$coverage\summary.json"
    $report['AuditedAtUTC'] = [DateTime]::UtcNow.ToString('o')
    Save-PrivateReport
    Write-Host 'Private validation and coverage audit completed. Nothing was published or uploaded.'
}
catch {
    $report.Status = 'failed'
    $report['Error'] = $_.Exception.Message
    Save-PrivateReport
    throw
}
finally { $lock.Dispose() }
