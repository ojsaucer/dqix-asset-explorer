[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$ApiculaPath,
    [Parameter(Mandatory = $true)][string]$ArtifactDirectory,
    [string]$RetainedNativeDirectory,
    [string]$RetainedApiculaDirectory,
    [switch]$CompareOnly,
    [ValidateRange(3, 3)][int]$Pairs = 3,
    [ValidateRange(250, 500)][int]$TempBudgetMb = 400
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($CompareOnly) {
    if (!$RetainedNativeDirectory -or !$RetainedApiculaDirectory) { throw '-CompareOnly requires both retained output directories.' }
    $compareScript = Join-Path $PSScriptRoot 'Compare-DqixCandidateOutputs.ps1'
    & $compareScript -NativeDirectory $RetainedNativeDirectory -ApiculaDirectory $RetainedApiculaDirectory -OutputJson (Join-Path $ArtifactDirectory 'candidate-stable-identity-comparison.json')
    if (!$?) { throw 'Stable candidate comparison failed.' }
    exit 0
}
if (!$Workspace -or !$ApiculaPath) { throw 'Measurement mode requires -Workspace and -ApiculaPath. Use -CompareOnly for retained outputs.' }
$Workspace = [IO.Path]::GetFullPath($Workspace)
$ApiculaPath = [IO.Path]::GetFullPath($ApiculaPath)
$ArtifactDirectory = [IO.Path]::GetFullPath($ArtifactDirectory)
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace does not exist: $Workspace" }
if (!(Test-Path -LiteralPath $ApiculaPath -PathType Leaf)) { throw "Apicula does not exist: $ApiculaPath" }
$free = (Get-PSDrive -Name ([IO.Path]::GetPathRoot($Workspace).TrimEnd('\').Substring(0, 1))).Free
if ($free -lt ($TempBudgetMb * 1MB)) { throw "Free-space guard failed before stage outputs: free=$free budget=$($TempBudgetMb * 1MB)." }
[void][IO.Directory]::CreateDirectory($ArtifactDirectory)

Add-Type -AssemblyName System.Drawing
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$shimPath = Join-Path $env:TEMP ('dqix-full-candidate-stage-shim-' + [Guid]::NewGuid().ToString('N') + '.cs')
@'
using System;
using System.Collections.Generic;
using System.IO;
namespace Dqix.Data {
    public sealed class DqixJsonSerializer {
        public object DeserializeObject(string json) {
            return new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        }
    }
}
namespace Dqix.Working {
    public static class DqixBundledSources {
        public static string ContractFile(string root, string name) {
            string moved = Path.Combine(root, "data", name);
            return File.Exists(moved) ? moved : Path.Combine(root, name);
        }
    }
    public static class DqixRuntimeLayout {
        public static string Workspace;
        public static string ApiculaSHA256 = "b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8";
        public static string ConverterPath;
        public static string FindConverter(string first, string second) { return ConverterPath; }
    }
}
'@ | Set-Content -LiteralPath $shimPath -Encoding UTF8
function Find-Source([string]$Name) {
    $direct = Join-Path $repo ($Name -replace '/', '\')
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    if ($Name -notmatch '[\\/]') {
        $found = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src\DqixDesktop') -Recurse -File -Filter $Name -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1)
        if ($found.Count -gt 0) { return $found[0].FullName }
    }
    throw "Candidate stage source was not found: $Name"
}
$sourceNames = @(
    'DqixPreparationCache.cs', 'src/DqixDesktop/Preparation/PreparationPaths.cs',
    'src/DqixDesktop/Preparation/StageResources.cs', 'DqixGraphics.cs', 'DqixNarc.cs',
    'DqixGpcVerifier.cs', 'DqixLzDecompressor.cs', 'DqixAssetContainers.cs', 'DqixGp2Extractor.cs',
    'DqixExportRules.cs', 'DqixTextureEvidence.cs', 'DqixPreparationFiles.cs',
    'src/DqixDesktop/Preparation/CandidateStage.cs', 'src/DqixDesktop/Preparation/CandidateNitro.cs',
    'src/DqixDesktop/Preparation/DqixNativeNitroPatternReader.cs'
)
try {
    $sourcePaths = @($sourceNames | ForEach-Object { Find-Source $_ })
    Add-Type -Path (@($shimPath) + $sourcePaths) -ReferencedAssemblies @('System.Drawing', 'System.Core', 'System.Web.Extensions') -ErrorAction Stop
} finally {
    if (Test-Path -LiteralPath $shimPath) { Remove-Item -LiteralPath $shimPath -Force }
}
[Dqix.Working.DqixRuntimeLayout]::Workspace = $Workspace
[Dqix.Working.DqixRuntimeLayout]::ConverterPath = $ApiculaPath

function Resolve-InputPath([string]$Value) {
    if ([IO.Path]::IsPathRooted($Value)) { return [IO.Path]::GetFullPath($Value) }
    return [IO.Path]::GetFullPath((Join-Path $Workspace $Value))
}
function Get-ProductContextList {
    $manifest = Join-Path $Workspace 'TEXTURE_EXPORT\files.csv'
    if (!(Test-Path -LiteralPath $manifest -PathType Leaf)) { throw "Candidate stage manifest is missing: $manifest" }
    $names = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($row in (Import-Csv -LiteralPath $manifest)) {
        if ($row.Signature -notin @('BMD0', 'BTX0', 'BTP0')) { continue }
        if ($row.Extension -notin @('.nsbmd', '.nsbtx', '.nsbtp')) { continue }
        if ($row.Source -match '[\\/]\.svn[\\/]') { continue }
        $input = Resolve-InputPath ([string]$row.Path)
        if (!(Test-Path -LiteralPath $input -PathType Leaf)) { continue }
        $region = [regex]::Match([string]$row.Source, '^data\\map\\([^\\ >.]+)\.(ambl|amdj) > ')
        $context = if ($region.Success) { 'TEXTURE_EXPORT:map-region:' + $region.Groups[1].Value } else { 'TEXTURE_EXPORT:' + [string]$row.Parent }
        $null = $names.Add($context)
    }
    return @($names | Sort-Object)
}
function Get-TreeBytes([string]$Root) {
    [long]$sum = 0
    foreach ($file in Get-ChildItem -LiteralPath $Root -File -Recurse) { $sum += $file.Length }
    return $sum
}
function Invoke-CandidateStage([string]$PathMode, [string]$OutputDirectory, [string]$Order) {
    if (Test-Path -LiteralPath $OutputDirectory) { throw "Fresh stage output already exists: $OutputDirectory" }
    if ($PathMode -eq 'apicula') { $env:DQIX_CANDIDATE_APICULA_FALLBACK = '1' }
    else { Remove-Item Env:DQIX_CANDIDATE_APICULA_FALLBACK -ErrorAction SilentlyContinue }
    $logs = New-Object 'System.Collections.Generic.List[string]'
    $logger = [Action[string]]{ param($message) $logs.Add([string]$message) }
    $startUtc = [DateTime]::UtcNow
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $summary = [Dqix.Preparation.CandidateStage]::RunFull($Workspace, $repo, $OutputDirectory, $logger, [Threading.CancellationToken]::None, $null)
    $clock.Stop()
    $pngs = @(Get-ChildItem -LiteralPath $OutputDirectory -Filter '*.png' -File -Recurse)
    return [pscustomobject]@{
        path = $PathMode; order = $Order; startUtc = $startUtc.ToString('o'); endUtc = [DateTime]::UtcNow.ToString('o')
        milliseconds = $clock.Elapsed.TotalMilliseconds; candidateOccurrences = $summary.CandidateOccurrences
        reviewItems = $summary.ReviewItems; images = $summary.Images; nitroContexts = $summary.NitroContexts
        outputFiles = @(Get-ChildItem -LiteralPath $OutputDirectory -File -Recurse).Count
        pngs = $pngs.Count; outputBytes = Get-TreeBytes $OutputDirectory
        outputDirectory = $OutputDirectory; logTail = @($logs | Select-Object -Last 12)
    }
}
function Save-Json([string]$Path, [object]$Value) {
    $Value | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath $Path -Encoding UTF8
}

$contexts = @(Get-ProductContextList)
if ($contexts.Count -eq 0) { throw 'Candidate stage input context list resolved to zero contexts.' }
$contextPath = Join-Path $ArtifactDirectory 'candidate-stage-contexts-all.json'
Save-Json $contextPath $contexts
$tempRoot = Join-Path $env:TEMP ('dqix-full-candidate-stage-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tempRoot)
$pairResults = New-Object 'System.Collections.Generic.List[object]'
$runs = New-Object 'System.Collections.Generic.List[object]'
$peakPairBytes = [long]0
$oldCurrentDirectory = [Environment]::CurrentDirectory
try {
    [Environment]::CurrentDirectory = $tempRoot
    for ($pair = 1; $pair -le $Pairs; $pair++) {
        $order = if (($pair % 2) -eq 1) { @('native', 'apicula') } else { @('apicula', 'native') }
        $pairOutputs = @{}
        foreach ($mode in $order) {
            $output = Join-Path $tempRoot ("pair-{0}-{1}" -f $pair, $mode)
            $freeNow = (Get-PSDrive -Name ([IO.Path]::GetPathRoot($tempRoot).TrimEnd('\').Substring(0, 1))).Free
            if ($freeNow -lt ($TempBudgetMb * 1MB)) { throw "Free-space guard failed before $mode stage: free=$freeNow budget=$($TempBudgetMb * 1MB)." }
            $run = Invoke-CandidateStage $mode $output ("pair-{0}" -f $pair)
            if ($run.nitroContexts -ne $contexts.Count) {
                throw "Product context list does not match CandidateStage.RunFull: derived=$($contexts.Count), stage=$($run.nitroContexts)."
            }
            $pairOutputs[$mode] = $output
            $runs.Add($run)
            Save-Json (Join-Path $ArtifactDirectory ("candidate-stage-run-{0}.json" -f $runs.Count)) $run
            $currentPairBytes = 0
            foreach ($candidateOutput in $pairOutputs.Values) { if (Test-Path -LiteralPath $candidateOutput) { $currentPairBytes += Get-TreeBytes $candidateOutput } }
            if ($currentPairBytes -gt $peakPairBytes) { $peakPairBytes = $currentPairBytes }
        }
        $stableComparisonPath = Join-Path $ArtifactDirectory ("candidate-stage-pair-{0}-stable-identity.json" -f $pair)
        & (Join-Path $PSScriptRoot 'Compare-DqixCandidateOutputs.ps1') -NativeDirectory $pairOutputs.native -ApiculaDirectory $pairOutputs.apicula -OutputJson $stableComparisonPath
        if (!$?) { throw "Stable identity comparison failed for pair $pair." }
        $stableComparison = Get-Content -LiteralPath $stableComparisonPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $pairResults.Add([ordered]@{
            pair = $pair; nativeMilliseconds = ($runs | Where-Object { $_.order -eq "pair-$pair" -and $_.path -eq 'native' } | Select-Object -Last 1).milliseconds
            apiculaMilliseconds = ($runs | Where-Object { $_.order -eq "pair-$pair" -and $_.path -eq 'apicula' } | Select-Object -Last 1).milliseconds
            nativePngs = $stableComparison.counts.nativeOutputs; apiculaPngs = $stableComparison.counts.apiculaOutputs
            matchedPairs = $stableComparison.counts.matchedPairs; pixelEqual = $stableComparison.counts.pixelEqual
            pixelDifferent = $stableComparison.counts.pixelDifferent; nativeOnly = $stableComparison.counts.nativeOnly
            apiculaOnly = $stableComparison.counts.apiculaOnly; reorderedPixelEqualPairs = $stableComparison.counts.reorderedPixelEqualPairs
            firstOrderDivergence = $stableComparison.counts.firstOrderDivergence
            classifications = $stableComparison.classification; samples = $stableComparison.samples
        })
        foreach ($candidateOutput in $pairOutputs.Values) { Remove-Item -LiteralPath $candidateOutput -Recurse -Force }
        Save-Json (Join-Path $ArtifactDirectory ("candidate-stage-pair-{0}.json" -f $pair)) $pairResults[$pairResults.Count - 1]
    }
} finally {
    Remove-Item Env:DQIX_CANDIDATE_APICULA_FALLBACK -ErrorAction SilentlyContinue
    [Environment]::CurrentDirectory = $oldCurrentDirectory
    if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force }
}
$nativeTimes = @($runs | Where-Object path -eq 'native' | ForEach-Object { [double]$_.milliseconds } | Sort-Object)
$apiculaTimes = @($runs | Where-Object path -eq 'apicula' | ForEach-Object { [double]$_.milliseconds } | Sort-Object)
$result = [ordered]@{
    schemaVersion = 1; kind = 'dqix-full-candidate-stage-paired-sample'; date = [DateTime]::UtcNow.ToString('o')
    workspace = $Workspace; exactContextList = [IO.Path]::GetFileName($contextPath); contextCount = $contexts.Count
    sampleScope = 'CandidateStage.RunFull on all product Nitro context groups and the prepared workspace 2D inputs; no ROM scan, extraction, texture stage, or library/index stage.'
    tempBudgetMb = $TempBudgetMb; peakPairOutputBytes = $peakPairBytes
    native = [ordered]@{ medianMilliseconds = $nativeTimes[1]; minMilliseconds = $nativeTimes[0]; maxMilliseconds = $nativeTimes[-1]; spreadMilliseconds = $nativeTimes[-1] - $nativeTimes[0] }
    apicula = [ordered]@{ medianMilliseconds = $apiculaTimes[1]; minMilliseconds = $apiculaTimes[0]; maxMilliseconds = $apiculaTimes[-1]; spreadMilliseconds = $apiculaTimes[-1] - $apiculaTimes[0] }
    parityExact = (@($pairResults | Where-Object { $_.nativeOnly -gt 0 -or $_.apiculaOnly -gt 0 -or $_.pixelDifferent -gt 0 }).Count -eq 0)
    pairs = $pairResults.ToArray(); runs = $runs.ToArray()
}
Save-Json (Join-Path $ArtifactDirectory 'candidate-stage-paired-summary.json') $result
Write-Output ("Finished: full candidate stage sample, contexts={0}, native median={1} ms, Apicula median={2} ms, parityExact={3}, pairs={4}." -f $contexts.Count, $result.native.medianMilliseconds, $result.apicula.medianMilliseconds, $result.parityExact, $pairResults.Count)

