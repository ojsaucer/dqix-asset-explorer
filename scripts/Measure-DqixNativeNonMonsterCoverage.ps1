[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [ValidateSet('chara_pd','chara_pc','weapons-held-items','3d-maps','effects')]
    [string]$OnlyFamily = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if (!(Test-Path -LiteralPath $CheckpointPath -PathType Leaf)) { throw "Checkpoint does not exist: $CheckpointPath" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($output.StartsWith('\\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputDirectory must be a local drive.' }
[IO.Directory]::CreateDirectory($output) | Out-Null
$run = Join-Path $output ('run-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$token = [Threading.CancellationToken]::None
$library = $null
try {
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $checkpointBuild = Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    if (![IO.Path]::IsPathRooted([string]$checkpoint.DataWorkspace)) { $checkpoint.DataWorkspace = [IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.DataWorkspace))) }
    if (![IO.Path]::IsPathRooted([string]$checkpoint.ManifestDirectory)) { $checkpoint.ManifestDirectory = [IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.ManifestDirectory))) }
    if ($checkpoint.PSObject.Properties['ResourcePackages']) { $checkpoint.PSObject.Properties.Remove('ResourcePackages') }
    $startupCheckpoint = Join-Path $run 'viewer-checkpoint.json'
    $checkpoint | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
    $startup = & (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint `
        -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) `
        -CancellationToken $token
    $library = $startup.Library
    $options = $library.ModelOptions
    $options.CacheDirectory = 'VIEWER_USER_DATA\model-cache'
    $options.ConverterPath = Join-Path $run 'apicula-not-installed.exe'
    $resources = [DqixModelResources]::new($library, $options)
    $index = $resources.BuildIndex($token, $null)

    $families = [ordered]@{ 'chara_pd'=[Collections.Generic.List[object]]::new(); 'chara_pc'=[Collections.Generic.List[object]]::new(); 'weapons-held-items'=[Collections.Generic.List[object]]::new(); '3d-maps'=[Collections.Generic.List[object]]::new(); 'effects'=[Collections.Generic.List[object]]::new() }
    foreach ($context in $index.Contexts) {
        $group = [DqixModelCatalogGroups]::GroupOf($context)
        $source = [string]$context.Source
        if ($group -eq [DqixModelCatalogGroups]::Characters) {
            if ($source -match '(?i)(^|[\\/])chara_pd\.gp2\s*>') { $families['chara_pd'].Add($context) }
            elseif ($source -match '(?i)(^|[\\/])chara_pc\.gp2\s*>') { $families['chara_pc'].Add($context) }
        } elseif ($group -eq [DqixModelCatalogGroups]::Items) { $families['weapons-held-items'].Add($context) }
        elseif ($group -eq [DqixModelCatalogGroups]::Maps) { $families['3d-maps'].Add($context) }
        elseif ($group -eq [DqixModelCatalogGroups]::Effects) { $families['effects'].Add($context) }
    }
    $selectedFamilies = if ([string]::IsNullOrWhiteSpace($OnlyFamily)) { @($families.Keys) } else { @($OnlyFamily) }
    $familyRows = [ordered]@{}
    foreach ($family in $selectedFamilies) {
        $contexts = @($families[$family] | Sort-Object Source,NativePath,NativeSHA256)
        Write-Output ("FAMILY {0}: contexts={1}; Apicula present=False" -f $family,$contexts.Count)
        $rows = [Collections.Generic.List[object]]::new()
        $ordinal = 0
        foreach ($c in $contexts) {
            $ordinal++
            $cache = Join-Path $run (($family -replace '[^A-Za-z0-9]','_') + '-' + $ordinal.ToString('D5'))
            $nativeLoaded = $false; $skin = $false; $clips = 0; $movement = 0.0; $moveClip = $null; $loadRefusal = $null; $skinRefusal = $null
            try {
                if ($c.IndexError) { throw "Semantic index context error: $($c.IndexError)" }
                $result = $resources.LoadNative($c,$cache,$token,$null)
                $nativeLoaded = $result -and $result.Mesh -and $result.Mesh.Vertices -gt 0 -and $result.Mesh.Triangles -gt 0
                if (!$nativeLoaded) { throw 'Native loader returned no drawable mesh.' }
                $mesh = $result.Mesh
                $skin = [DqixModelSkin]::Supported($mesh)
                $clips = $mesh.Clips.Count
                if (!$skin) { $skinRefusal = 'Mesh has no complete renderer-supported skin influence arrays.' }
                if ($skin) {
                    for ($ci=0; $ci -lt $mesh.Clips.Count; $ci++) {
                        $clip = $mesh.Clips[$ci]
                        $frames = [DqixModelSkin]::Frames($clip); $rate = [DqixModelSkin]::SampleRate($clip)
                        if ($frames -lt 2 -or $rate -le 0) { continue }
                        [DqixModelSkin]::Pose($mesh,$ci,0.0)
                        $first = @($mesh.Parts | ForEach-Object { ,@($_.Positions) })
                        $clipMaximum = 0.0
                        for ($frame=1; $frame -lt $frames; $frame++) {
                            [DqixModelSkin]::Pose($mesh,$ci,($frame / $rate))
                            $pose = @($mesh.Parts | ForEach-Object { ,@($_.Positions) })
                            for ($pi=0; $pi -lt [Math]::Min($first.Count,$pose.Count); $pi++) {
                                for ($v=0; $v -lt [Math]::Min($first[$pi].Count,$pose[$pi].Count); $v++) {
                                    $a=$first[$pi][$v]; $b=$pose[$pi][$v]
                                    $dx=$b.X-$a.X; $dy=$b.Y-$a.Y; $dz=$b.Z-$a.Z
                                    $d=[Math]::Sqrt($dx*$dx+$dy*$dy+$dz*$dz)
                                    if ($d -gt $clipMaximum) { $clipMaximum=$d }
                                }
                            }
                        }
                        if ($clipMaximum -gt $movement) { $movement=$clipMaximum; $moveClip=$clip.Name }
                    }
                }
            } catch {
                $loadRefusal = $_.Exception.GetBaseException().Message
                if ($loadRefusal -match 'no render-script draws') {
                    try {
                        $raw = [DqixNsbmd]::ReadGeometry([IO.File]::ReadAllBytes($c.NativePath),$c.NativePath)
                        $vertices=0; $triangles=0
                        foreach ($shape in $raw.Shapes) { $vertices += $shape.Positions.Count; $triangles += [int]($shape.Triangles.Count / 3) }
                        $loadRefusal += " (decoded nodes=$($raw.Nodes.Count), shapes=$($raw.Shapes.Count), vertices=$vertices, triangles=$triangles, materials=$($raw.Materials.Count), draws=$($raw.RenderDraws.Count))"
                    } catch { $loadRefusal += ' (diagnostic read failed: ' + $_.Exception.GetBaseException().Message + ')' }
                }
                if (!$nativeLoaded) { $skin=$false; $clips=0; $movement=0.0 }
            } finally { if (Test-Path -LiteralPath $cache) { Remove-Item -LiteralPath $cache -Recurse -Force } }
            $ruleChosenBindings = [Collections.Generic.List[object]]::new()
            $bindingDiagnosticError = $null
            $exportBindings = $null
            try {
                $exportBindings = $resources.ResolveExportBindings($c,$token)
                foreach ($binding in $exportBindings) {
                    try {
                        if ([string]$binding.Provenance -like 'rule-chosen same-container GP2 bank*') {
                            $ruleChosenBindings.Add([ordered]@{ material=$binding.Material; materialName=$binding.MaterialName; textureName=$binding.TextureName; paletteName=$binding.PaletteName; candidateCount=$binding.BindingCandidateCount; chosenBankIdentity=$binding.ChosenBankIdentity; pixelSha256=$binding.ContentSHA256; width=$binding.Width; height=$binding.Height })
                        }
                    } finally { $binding.Dispose() }
                }
            } catch { $bindingDiagnosticError = $_.Exception.GetBaseException().Message }
            $refusal = if ($loadRefusal) { $loadRefusal } elseif ($skinRefusal) { $skinRefusal } else { $null }
            $rows.Add([ordered]@{ family=$family; source=$c.Source; nativePath=$c.NativePath; nativeSha256=$c.NativeSHA256; contextId=$c.Id; nativeLoad=$nativeLoaded; skinSupported=$skin; clipCount=$clips; maxVertexDisplacement=$movement; movementClip=$moveClip; loadRefusal=$loadRefusal; skinRefusal=$skinRefusal; refusal=$refusal; ruleChosenBankBindings=$ruleChosenBindings.ToArray(); bindingDiagnosticError=$bindingDiagnosticError })
            if ($loadRefusal -or $skinRefusal) { Write-Output ("{0} {1}/{2} load={3} skin={4} clips={5} displacement={6:0.######} REFUSAL={7}" -f $family,$ordinal,$contexts.Count,$nativeLoaded,$skin,$clips,$movement,$refusal) }
            elseif ($ordinal % 50 -eq 0 -or $ordinal -eq $contexts.Count) { Write-Output ("{0} {1}/{2} load={3} skin={4}" -f $family,$ordinal,$contexts.Count,$nativeLoaded,$skin) }
        }
        $familyRows[$family] = $rows.ToArray()
    }
    function Get-RuleChosenBindingCount {
        param([object[]]$Rows)
        [int]$count = 0
        foreach ($row in $Rows) {
            if ($null -ne $row) { $count += @($row.ruleChosenBankBindings).Count }
        }
        return $count
    }
    $summary = [ordered]@{}
    foreach ($family in $selectedFamilies) {
        $rows = @($familyRows[$family])
        $summary[$family] = [ordered]@{ contexts=$rows.Count; nativeLoad=@($rows | Where-Object nativeLoad).Count; skinSupported=@($rows | Where-Object skinSupported).Count; animationMoves=@($rows | Where-Object { $_.maxVertexDisplacement -gt 0.000001 }).Count; loadRefusals=@($rows | Where-Object loadRefusal).Count; skinRefusals=@($rows | Where-Object skinRefusal).Count; ruleChosenBankBindings=(Get-RuleChosenBindingCount -Rows $rows) }
    }
    $allRows = @($selectedFamilies | ForEach-Object { $familyRows[$_] })
    $refusalGroups = @($allRows | Where-Object { $_.refusal } | Group-Object { [string]$_.refusal } | Sort-Object Count -Descending | ForEach-Object { [ordered]@{ reason=$_.Name; count=$_.Count } })
    $ruleChosenBindingCount = Get-RuleChosenBindingCount -Rows $allRows
    $bindingDiagnosticFailures = @($allRows | Where-Object bindingDiagnosticError).Count
    $report = [ordered]@{ schemaVersion=1; result='completed'; semanticIndex='DqixModelResources.BuildIndex + DqixModelCatalogGroups.GroupOf'; apiculaPresent=(Test-Path -LiteralPath $options.ConverterPath); familyCounts=$summary; allCounts=[ordered]@{ contexts=$allRows.Count; nativeLoad=@($allRows | Where-Object nativeLoad).Count; skinSupported=@($allRows | Where-Object skinSupported).Count; animationMoves=@($allRows | Where-Object { $_.maxVertexDisplacement -gt 0.000001 }).Count; ruleChosenBankBindings=$ruleChosenBindingCount; bindingDiagnosticFailures=$bindingDiagnosticFailures }; refusalGroups=$refusalGroups; rows=$allRows; outputRoot=$run }
    $reportPath=Join-Path $output ('native-nonmonster-coverage-' + [IO.Path]::GetFileName($run) + '.json')
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $reportPath -Encoding UTF8
    Write-Output ("TOTAL contexts={0} load={1} skin={2} moving={3}; report={4}" -f $allRows.Count,$report.allCounts.nativeLoad,$report.allCounts.skinSupported,$report.allCounts.animationMoves,$reportPath)
} finally { if ($library -and $library.Catalog) { $library.Catalog.Dispose() } }
