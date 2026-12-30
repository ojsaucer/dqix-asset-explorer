[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$ApiculaPath,
    [Parameter(Mandatory = $true)][string]$OutputRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Workspace = [IO.Path]::GetFullPath($Workspace)
$ApiculaPath = [IO.Path]::GetFullPath($ApiculaPath)
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace does not exist: $Workspace" }
if (!(Test-Path -LiteralPath $ApiculaPath -PathType Leaf)) { throw "Apicula does not exist: $ApiculaPath" }
if (![IO.Path]::GetPathRoot($OutputRoot).StartsWith('J:', [StringComparison]::OrdinalIgnoreCase)) { throw "OutputRoot must be on J:; got $OutputRoot" }
if (Test-Path -LiteralPath $OutputRoot) { throw "OutputRoot already exists: $OutputRoot" }
[void][IO.Directory]::CreateDirectory($OutputRoot)

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$shimPath = Join-Path $env:TEMP ('dqix-candidate-capture-shim-' + [Guid]::NewGuid().ToString('N') + '.cs')
@'
using System;
using System.IO;
namespace Dqix.Data { public sealed class DqixJsonSerializer { public object DeserializeObject(string json) { return new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json); } } }
namespace Dqix.Working {
    public static class DqixBundledSources { public static string ContractFile(string root, string name) { string moved = Path.Combine(root, "data", name); return File.Exists(moved) ? moved : Path.Combine(root, name); } }
    public static class DqixRuntimeLayout { public static string Workspace; public static string ApiculaSHA256 = "b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8"; public static string ConverterPath; public static string FindConverter(string first, string second) { return ConverterPath; } }
}
'@ | Set-Content -LiteralPath $shimPath -Encoding UTF8
function Find-Source([string]$Name) {
    $direct = Join-Path $repo ($Name -replace '/', '\')
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src\DqixDesktop') -Recurse -File -Filter $Name -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1)
    if ($found.Count -gt 0) { return $found[0].FullName }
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
} finally { if (Test-Path -LiteralPath $shimPath) { Remove-Item -LiteralPath $shimPath -Force } }

[Dqix.Working.DqixRuntimeLayout]::Workspace = $Workspace
[Dqix.Working.DqixRuntimeLayout]::ConverterPath = $ApiculaPath
$runs = New-Object 'System.Collections.Generic.List[object]'
foreach ($mode in @('native', 'apicula')) {
    if ($mode -eq 'apicula') { $env:DQIX_CANDIDATE_APICULA_FALLBACK = '1' }
    else { Remove-Item Env:DQIX_CANDIDATE_APICULA_FALLBACK -ErrorAction SilentlyContinue }
    $out = Join-Path $OutputRoot $mode
    $messages = New-Object 'System.Collections.Generic.List[string]'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $summary = [Dqix.Preparation.CandidateStage]::RunFull($Workspace, $repo, $out, [Action[string]]{ param($message) $messages.Add([string]$message) }, [Threading.CancellationToken]::None, $null)
    $clock.Stop()
    $rows = @(Import-Csv -LiteralPath (Join-Path $out 'candidates.csv'))
    $pngCount = @(Get-ChildItem -LiteralPath (Join-Path $out 'images') -File -Filter '*.png').Count
    $runs.Add([ordered]@{ path = $mode; outputDirectory = $out; milliseconds = [Math]::Round($clock.Elapsed.TotalMilliseconds, 3); candidateRows = $rows.Count; pngs = $pngCount; nitroContexts = $summary.NitroContexts; logTail = @($messages | Select-Object -Last 4) })
}
Remove-Item Env:DQIX_CANDIDATE_APICULA_FALLBACK -ErrorAction SilentlyContinue
$receipt = [ordered]@{ schemaVersion = 1; kind = 'dqix-candidate-parity-input-capture'; workspace = $Workspace; apiculaPath = $ApiculaPath; paths = $runs.ToArray(); outputRoot = $OutputRoot; note = 'Stage outputs intentionally retained on J: for candidate row and pixel inspection; no product source or ROM was modified.' }
$receipt | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $OutputRoot 'capture.json') -Encoding UTF8
$receipt | ConvertTo-Json -Depth 5
