<#
.SYNOPSIS
Resumably builds and validates a new library without overwriting any release.
.DESCRIPTION
Work directories retain approved source PNGs referenced by provenance. Checkpoints
are invalidated when code, configuration, or input-manifest hashes change.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$BaselineCandidateDirectory,
    [string]$SupplementalCandidateDirectory,
    [string]$RecoveryDirectory,
    [string]$RoundTripReportPath,
    [switch]$DiscoverWrappedResources,
    [switch]$Resume
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$BaselineCandidateDirectory){$BaselineCandidateDirectory=(Join-Path $PSScriptRoot 'TEXTURE_CANDIDATES_COMBINED')}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$output=[IO.Path]::GetFullPath($OutputDirectory)
$work=$output+'.work'
if (Test-Path -LiteralPath $output) { throw "Release already exists; choose a new output directory: $output" }
if ((Test-Path -LiteralPath $work) -and !$Resume) { throw "Work directory exists; use -Resume or choose fresh output: $work" }
[IO.Directory]::CreateDirectory($work)|Out-Null
$lock=[IO.File]::Open("$work\run.lock",'OpenOrCreate','ReadWrite','None')
try {
    $baseline=(Resolve-Path -LiteralPath $BaselineCandidateDirectory).Path
    if ($DiscoverWrappedResources -and ($RecoveryDirectory -or $SupplementalCandidateDirectory)) {
        throw 'Automatic wrapper discovery cannot be combined with supplied recovery/supplemental directories.'
    }
    $inputs=[Collections.Generic.List[string]]::new()
    foreach ($name in @('candidates.csv','review.csv')) { $inputs.Add("$baseline\$name") }
    $supplement=''
    if ($SupplementalCandidateDirectory) {
        $supplement=(Resolve-Path -LiteralPath $SupplementalCandidateDirectory).Path
        foreach ($name in @('candidates.csv','review.csv')) { $inputs.Add("$supplement\$name") }
    }
    $recovery=''
    if ($RecoveryDirectory) {
        $recovery=(Resolve-Path -LiteralPath $RecoveryDirectory).Path
        foreach ($name in @('resources.csv','review.csv')) { $inputs.Add("$recovery\$name") }
    }
    $roundTripReport=''
    if ($RoundTripReportPath) {
        $roundTripReport=(Resolve-Path -LiteralPath $RoundTripReportPath).Path
        $inputs.Add($roundTripReport)
        $proof=Get-Content -LiteralPath $roundTripReport -Raw|ConvertFrom-Json
        if ($proof.Status -ne 'passed') { throw 'Round-trip report must contain passing proofs.' }
    }
    foreach ($name in @('Get-DqixTextureCandidates.ps1','DqixTextureEvidence.cs','DqixGraphics.cs',
        'DqixAssetContainers.cs','DqixGraphicsAdmission.ps1','dqix-sprite-layout-evidence.json',
        'Set-DqixCandidateContext.ps1','dqix-context-rules.json','dqix-language-evidence.json',
        'Recover-DqixWrappedNitro.ps1',
        'Add-DqixReplacementMetadata.ps1','Build-DqixTextureLibrary.ps1','DqixTextureCatalog.cs',
        'Test-CuratedDqixLibrary.ps1','Audit-DqixTextureCoverage.ps1','DqixCoverage.cs','DqixNarc.cs','DqixGpcVerifier.cs','DqixExportRules.cs',
        'DqixTextureRoundTrip.cs','dqix-decomp-leads.json','dqix-asset-links.json',
        'Invoke-DqixLibraryPipeline.ps1','TEXTURE_EXPORT\files.csv','TEXTURE_2D\files.csv')) {
        $path=$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })
        if (Test-Path -LiteralPath $path -PathType Leaf) { $inputs.Add($path) }
    }
    $fingerprints=[ordered]@{ SchemaVersion=1; Baseline=$baseline; Supplemental=$supplement; Recovery=$recovery;
        DiscoverWrappedResources=[bool]$DiscoverWrappedResources; RoundTripReport=$roundTripReport; Inputs=@() }
    foreach ($path in $inputs) {
        $fingerprints.Inputs+=[ordered]@{ Path=$path; Hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    }
    $fingerprintJson=$fingerprints|ConvertTo-Json -Depth 6
    if (Test-Path -LiteralPath "$work\fingerprint.json") {
        if ((Get-Content -LiteralPath "$work\fingerprint.json" -Raw).Trim() -cne $fingerprintJson.Trim()) {
            throw 'Stale checkpoint: code/configuration/input manifests changed. Choose a fresh output; no automatic reuse.'
        }
    }
    else { $fingerprintJson|Set-Content -LiteralPath "$work\fingerprint.json" -Encoding UTF8 }
    function Stage([string]$Name,[scriptblock]$Action) {
        $marker="$work\$Name.complete.json"
        if (Test-Path -LiteralPath $marker) {
            $checkpoint=Get-Content -LiteralPath $marker -Raw|ConvertFrom-Json
            foreach ($artifact in $checkpoint.Artifacts) {
                if (!(Test-Path -LiteralPath $artifact.Path -PathType Leaf) -or
                    (Get-FileHash -LiteralPath $artifact.Path -Algorithm SHA256).Hash -cne $artifact.Hash) {
                    throw "Checkpoint artifact changed/missing for stage $Name; use a fresh output."
                }
            }
            Write-Host "Resuming after verified stage: $Name"
            return
        }
        $target="$work\$Name"
        if (Test-Path -LiteralPath $target) {
            $interrupted="$target.interrupted-"+[DateTime]::UtcNow.Ticks
            Move-Item -LiteralPath $target -Destination $interrupted
            Write-Warning "Preserved incomplete stage as $interrupted"
        }
        Write-Host "Running stage: $Name"
        & $Action
        if (!$?) { throw "Stage failed: $Name" }
        $artifacts=@()
        foreach ($file in (Get-ChildItem -LiteralPath $target -Recurse -File)) {
            $artifacts+=@{ Path=$file.FullName; Hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
        }
        if ($artifacts.Count -eq 0) { throw "Stage $Name produced no checkpointable outputs." }
        @{ Stage=$Name; Artifacts=$artifacts }|ConvertTo-Json -Depth 5|
            Set-Content -LiteralPath $marker -Encoding UTF8
    }
    if ($DiscoverWrappedResources) {
        Stage 'recovery' {
            & "$PSScriptRoot\Recover-DqixWrappedNitro.ps1" -OutputDirectory "$work\recovery" -SourceArchives @()
        }
        Stage 'supplemental' {
            $inventory=@{}
            foreach ($row in (Import-Csv -LiteralPath "$PSScriptRoot\TEXTURE_EXPORT\files.csv")) {
                $inventory['TEXTURE_EXPORT:'+$row.Id]=$row
            }
            $new=@(Import-Csv -LiteralPath "$work\recovery\resources.csv"|Where-Object {
                $inventory[$_.RootOriginalId].Extension -notin @('.nsbmd','.nsbtx','.nsbtp')
            })
            $new|Export-Csv -LiteralPath "$work\supplemental-resources.csv" -NoTypeInformation -Encoding UTF8
            & "$PSScriptRoot\..\Get-DqixTextureCandidates.ps1" -OutputDirectory "$work\supplemental" `
                -AdditionalResourcesPath "$work\supplemental-resources.csv" -AdditionalResourcesOnly
        }
        $recovery="$work\recovery"; $supplement="$work\supplemental"
    }
    Stage 'combined' {
        [IO.Directory]::CreateDirectory("$work\combined")|Out-Null
        $rows=[Collections.Generic.List[object]]::new()
        $reviews=[Collections.Generic.List[object]]::new()
        foreach ($directory in @($baseline,$supplement)) {
            if (!$directory) { continue }
            foreach ($row in (Import-Csv -LiteralPath "$directory\candidates.csv")) { $rows.Add($row) }
            foreach ($row in (Import-Csv -LiteralPath "$directory\review.csv")) { $reviews.Add($row) }
        }
        if ($recovery) {
            foreach ($row in (Import-Csv -LiteralPath "$recovery\review.csv")) { $reviews.Add($row) }
        }
        $columns=[Collections.Generic.List[string]]::new()
        $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($row in $rows) {
            foreach ($property in $row.PSObject.Properties) {
                if ($seen.Add($property.Name)) { $columns.Add($property.Name) }
            }
        }
        $rows|Select-Object -Property $columns.ToArray()|
            Export-Csv -LiteralPath "$work\combined\candidates.csv" -NoTypeInformation -Encoding UTF8
        $reviews|Export-Csv -LiteralPath "$work\combined\review.csv" -NoTypeInformation -Encoding UTF8
    }
    Stage 'context' {
        & "$PSScriptRoot\Set-DqixCandidateContext.ps1" -CandidateDirectory "$work\combined" -OutputDirectory "$work\context"
    }
    Stage 'metadata' {
        $resourcePaths=@()
        if ($recovery) { $resourcePaths=@("$recovery\resources.csv") }
        & "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -CandidateDirectory "$work\context" `
            -OutputDirectory "$work\metadata" -AdditionalResourcesPaths $resourcePaths
    }
    Stage 'library' {
        & "$PSScriptRoot\..\Build-DqixTextureLibrary.ps1" -CandidatePath "$work\metadata\candidates.csv" `
            -ReviewPath "$work\metadata\review.csv" -OutputDirectory "$work\library"
        & "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory "$work\library"
    }
    Stage 'coverage' {
        $arguments=@{ LibraryDirectory="$work\library"; CandidatePath="$work\metadata\candidates.csv"; OutputDirectory="$work\coverage" }
        if ($recovery) { $arguments.RecoveryManifestPath=@("$recovery\resources.csv") }
        & "$PSScriptRoot\Audit-DqixTextureCoverage.ps1" @arguments
    }
    $validation=Get-Content -LiteralPath "$work\library\validation.json" -Raw|ConvertFrom-Json
    if (!$validation.Passed) { throw 'Cannot publish a library with artifact validation failures.' }
    # Revalidate even when resuming a previously completed library stage.
    & "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory "$work\library"
    $coverage=Get-Content -LiteralPath "$work\coverage\summary.json" -Raw|ConvertFrom-Json
    if (!$coverage.PSObject.Properties['CoverageAudited'] -or !$coverage.CoverageAudited) {
        throw 'Cannot publish an audited release: coverage ledger contains unaudited/global input failures.'
    }
    if (!(Test-Path -LiteralPath "$work\library\coverage")) {
        Copy-Item -LiteralPath "$work\coverage" -Destination "$work\library\coverage" -Recurse
    }
    $verifiedFormats=@()
    if ($roundTripReport) {
        Copy-Item -LiteralPath $roundTripReport -Destination "$work\library\roundtrip-report.json"
        $verifiedFormats=@($proof.Capabilities|Where-Object Status -eq 'implemented')
    }
    $release=[ordered]@{
        SchemaVersion=2; ArtifactValidated=$true; CoverageAudited=$true; FullyExported=$false
        RoundTripVerifiedFormats=$verifiedFormats; CoverageSummary=$coverage; ProvenanceWorkDirectory=$work
        Note='Coverage dispositions include unresolved blockers. Mapping does not imply encoding support.'
    }
    $release|ConvertTo-Json -Depth 10|Set-Content -LiteralPath "$work\library\release.json" -Encoding UTF8
    $summaryPath="$work\library\summary.json"
    $summary=Get-Content -LiteralPath $summaryPath -Raw|ConvertFrom-Json
    foreach ($field in @('ArtifactValidated','CoverageAudited')) {
        $summary|Add-Member -NotePropertyName $field -NotePropertyValue $true -Force
    }
    $summary|Add-Member -NotePropertyName FullyExported -NotePropertyValue $false -Force
    $summary|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $summaryPath -Encoding UTF8
    Move-Item -LiteralPath "$work\library" -Destination $output
    Write-Host "Published validated library: $output"
    Write-Host 'FullyExported remains false; inspect coverage blockers and per-format round-trip reports.'
}
finally { $lock.Dispose() }
