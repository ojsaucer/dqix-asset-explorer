[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if (!(Test-Path -LiteralPath $CheckpointPath -PathType Leaf)) { throw "Checkpoint does not exist: $CheckpointPath" }
$output=[IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory((Split-Path -Parent $output)) | Out-Null
$run=Join-Path (Split-Path -Parent $output) ('binding-tag-scan-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$token=[Threading.CancellationToken]::None
$library=$null
try {
    $checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $checkpointBuild=Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    if (![IO.Path]::IsPathRooted([string]$checkpoint.DataWorkspace)) { $checkpoint.DataWorkspace=[IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.DataWorkspace))) }
    if (![IO.Path]::IsPathRooted([string]$checkpoint.ManifestDirectory)) { $checkpoint.ManifestDirectory=[IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.ManifestDirectory))) }
    if ($checkpoint.PSObject.Properties['ResourcePackages']) { $checkpoint.PSObject.Properties.Remove('ResourcePackages') }
    $startupCheckpoint=Join-Path $run 'viewer-checkpoint.json'
    $checkpoint | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
    $startup=& (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint `
        -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) `
        -CancellationToken $token
    $library=$startup.Library
    $options=$library.ModelOptions
    $options.CacheDirectory='VIEWER_USER_DATA\model-cache'
    $options.ConverterPath=Join-Path $run 'apicula-not-installed.exe'
    $resources=[DqixModelResources]::new($library,$options)
    $index=$resources.BuildIndex($token,$null)
    $familyRows=[ordered]@{ 'chara_pd'=[Collections.Generic.List[object]]::new(); 'chara_pc'=[Collections.Generic.List[object]]::new(); 'weapons-held-items'=[Collections.Generic.List[object]]::new(); '3d-maps'=[Collections.Generic.List[object]]::new() }
    foreach ($context in $index.Contexts) {
        $group=[DqixModelCatalogGroups]::GroupOf($context)
        $source=[string]$context.Source
        if ($group -eq [DqixModelCatalogGroups]::Characters) {
            if ($source -match '(?i)(^|[\\/])chara_pd\.gp2\s*>') { $familyRows['chara_pd'].Add($context) }
            elseif ($source -match '(?i)(^|[\\/])chara_pc\.gp2\s*>') { $familyRows['chara_pc'].Add($context) }
        } elseif ($group -eq [DqixModelCatalogGroups]::Items) { $familyRows['weapons-held-items'].Add($context) }
        elseif ($group -eq [DqixModelCatalogGroups]::Maps) { $familyRows['3d-maps'].Add($context) }
    }
    $rows=[Collections.Generic.List[object]]::new()
    $counts=[ordered]@{}
    foreach ($family in $familyRows.Keys) {
        $contexts=@($familyRows[$family] | Sort-Object Source,NativePath,NativeSHA256)
        [int]$familyTagCount=0
        Write-Output ("FAMILY {0}: resolver-only contexts={1}; Apicula absent" -f $family,$contexts.Count)
        $ordinal=0
        foreach ($context in $contexts) {
            $ordinal++
            $tags=[Collections.Generic.List[object]]::new()
            $bindingError=$null
            try {
                $bindings=$resources.ResolveExportBindings($context,$token)
                foreach ($binding in $bindings) {
                    try {
                        if ([string]$binding.Provenance -like 'rule-chosen same-container GP2 bank*') {
                            $tags.Add([ordered]@{ material=$binding.Material; materialName=$binding.MaterialName; textureName=$binding.TextureName; paletteName=$binding.PaletteName; candidateCount=$binding.BindingCandidateCount; chosenBankIdentity=$binding.ChosenBankIdentity; pixelSha256=$binding.ContentSHA256 })
                        }
                    } finally { $binding.Dispose() }
                }
            } catch { $bindingError=$_.Exception.GetBaseException().Message }
            $familyTagCount += $tags.Count
            $rows.Add([ordered]@{ family=$family; contextId=$context.Id; source=$context.Source; nativePath=$context.NativePath; ruleChosenBankBindings=$tags.ToArray(); bindingDiagnosticError=$bindingError })
            if ($ordinal % 500 -eq 0 -or $ordinal -eq $contexts.Count) { Write-Output ("{0} {1}/{2}; chosen bindings so far={3}" -f $family,$ordinal,$contexts.Count,$familyTagCount) }
        }
        $counts[$family]=[ordered]@{ contexts=$contexts.Count; ruleChosenBankBindings=$familyTagCount }
    }
    [int]$allTagCount=0
    foreach ($family in $counts.Keys) { $allTagCount += [int]$counts[$family].ruleChosenBankBindings }
    $report=[ordered]@{ schemaVersion=1; result='completed'; method='ResolveExportBindings only; no native model load, skin evaluation, or animation sampling'; apiculaPresent=(Test-Path -LiteralPath $options.ConverterPath); familyCounts=$counts; contextCount=$rows.Count; ruleChosenBankBindings=$allTagCount; bindingDiagnosticFailures=@($rows | Where-Object bindingDiagnosticError).Count; rows=$rows.ToArray() }
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $output -Encoding UTF8
    Write-Output ("TOTAL resolver-only contexts={0}; chosen bindings={1}; report={2}" -f $report.contextCount,$report.ruleChosenBankBindings,$output)
} finally { if ($library -and $library.Catalog) { $library.Catalog.Dispose() } }
