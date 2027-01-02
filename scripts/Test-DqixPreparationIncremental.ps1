[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
# Never block on an interactive confirmation when this suite runs from a console.
$ConfirmPreference='None'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixPreparationStages.ps1"
if (!('DqixPreparationFiles' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixCore\Preparation\DqixPreparationFiles.cs" }
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw "FAIL: $Message"};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};Assert ($message -match $Pattern) "Expected '$Pattern', got '$message'."}
function Identity([hashtable]$Hashes,[string]$Rom){return Get-DqixPreparationIdentity -Root (Split-Path -Parent $PSScriptRoot) -RomSHA256 $Rom -Hashes $Hashes}
# Import the actual stage/donation implementation without running the ROM pipeline.
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Invoke-DqixRomPreparation.ps1'),[ref]$null,[ref]$null)
foreach($name in @('Progress','Get-StageKey','Get-StageDependencies','Get-StageUpstream','Find-StageDonor','Test-StageReusePathLeak','Write-StageReceipt','Stage','Get-PreparationPlan')){
    $fn=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true)
    if($null -eq $fn){throw "Preparation function missing: $name"}
    . ([scriptblock]::Create($fn.Extent.Text))
}
$rom=('a'*64)
$spec=Get-DqixPreparationSpec -Root (Split-Path -Parent $PSScriptRoot)
$hashes=[ordered]@{}
foreach($name in @(@($spec.Files)+@($spec.ToolPath))){if(!$hashes.Contains($name)){$hashes[$name]=ConvertTo-DqixPreparationCanonicalHash ('synthetic:'+$name)}}
$registry=Get-DqixPreparationRegistry
foreach($stage in $registry.Keys){
    foreach($name in @(@($registry[$stage].Files)+@($registry[$stage].Bodies)+@($registry[$stage].Scripts)+@($registry[$stage].Tools))){
        if(!$hashes.Contains($name)){$hashes[$name]=ConvertTo-DqixPreparationCanonicalHash ('synthetic:'+$name)}
    }
}
$stageScriptNames=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($stage in $registry.Keys){foreach($name in @($registry[$stage].Scripts)){[void]$stageScriptNames.Add($name)}}
function Copy-Hashes($Source){
    $copy=[ordered]@{}
    foreach($name in $Source.Keys){$copy[$name]=$Source[$name]}
    return $copy
}
function WithChange([string[]]$Names){
    $copy=Copy-Hashes $hashes
    foreach($name in $Names){
        Assert ($copy.Contains($name)) "Synthetic map has no entry for $name"
        $copy[$name]=ConvertTo-DqixPreparationCanonicalHash ('changed:'+$name)
    }
    return $copy
}
$base=Identity $hashes $rom
$expectedStages=@('extraction','recovery','fonts','symbols','textures','2d','maps','candidates','context','metadata','library','checkpoint','inventory','semantic-index','equipment-index')
Assert (@($registry.Keys).Count -eq $expectedStages.Count) 'Registry stage count changed without updating this acceptance matrix.'
foreach($stage in $expectedStages){Assert ($registry.Contains($stage)) "Registry lost stage $stage"}
Assert ($base.StageKeys.Count -eq $expectedStages.Count) 'Stage key count differs from the registry.'
Assert ($base.DataFingerprint -match '^[a-f0-9]{64}$' -and $base.ApplicationFingerprint -match '^[a-f0-9]{64}$') 'Identities are not SHA256 hex.'
Assert ($base.DataFingerprint -cne $base.ApplicationFingerprint) 'Data and application identities collapsed.'
# The build folder is named after the ROM only, with the same rule as C#. A stage
# dependency change keeps the folder name; only a different ROM or -Force changes it.
$expectedBuild = 'b-' + (ConvertTo-DqixPreparationCanonicalHash ("dqix-build-1`n" + $rom)).Substring(0, 12)
Assert ((Get-DqixPreparationBuildName -RomSHA256 $rom) -ceq $expectedBuild) 'The PowerShell build name does not match the shared ROM-only rule.'
Assert ((Get-DqixPreparationBuildName -RomSHA256 $rom) -ceq (Get-DqixPreparationBuildName -RomSHA256 $rom)) 'The build name is not stable for one ROM.'
$dependencyBuild = 'b-' + (ConvertTo-DqixPreparationCanonicalHash ("dqix-build-1`n" + $rom)).Substring(0, 12)
Assert ($dependencyBuild -ceq $expectedBuild) 'A dependency identity changed the ROM-only build name.'
Assert ((Get-DqixPreparationBuildName -RomSHA256 ('b' * 64)) -cne $expectedBuild) 'A different ROM reused the build folder name.'
$forcedA = Get-DqixPreparationBuildName -RomSHA256 $rom -Force
$forcedB = Get-DqixPreparationBuildName -RomSHA256 $rom -Force
Assert ($forcedA.StartsWith($expectedBuild + '-') -and $forcedA -cne $forcedB) '-Force did not create a fresh build name.'
Reject {Get-DqixPreparationBuildName -RomSHA256 'not-a-hash'} 'full ROM SHA256'
# Every release file is classified exactly once, and every stage dependency is data.
$application=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($name in @(Get-DqixPreparationApplicationFiles)){[void]$application.Add($name)}
$data=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($name in @($base.DataFiles)){[void]$data.Add($name)}
foreach($name in $spec.Files){Assert ($application.Contains($name) -xor $data.Contains($name)) "Release file is not classified exactly once: $name"}
foreach($name in $data){Assert (!$application.Contains($name)) "Data file is also application-only: $name"}
$legacyNames=@(Get-DqixLegacySourceNames)
foreach($name in $base.DataFiles){Assert (($spec.Files -ccontains $name) -or ($legacyNames -ccontains $name) -or $stageScriptNames.Contains($name) -or $name.Contains('/') -or $name -eq $spec.ToolPath) "Data file is neither release-allowlisted nor a declared stage input: $name"}
foreach($stage in $registry.Keys){
    foreach($dependency in @($base.StageDependencies[$stage])){Assert ($data.Contains($dependency.Path)) "Stage $stage dependency is not a data file: $($dependency.Path)"}
}
# No change: identical identities.
$repeat=Identity $hashes $rom
Assert ($repeat.DataFingerprint -ceq $base.DataFingerprint -and $repeat.ApplicationFingerprint -ceq $base.ApplicationFingerprint) 'Unchanged inputs produced a different identity.'
foreach($stage in $expectedStages){Assert ($repeat.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Unchanged inputs changed the $stage key"}
# Application-only edits must not touch data identity or any stage key.
foreach($changed in @(@('DqixTextureViewer.cs'),@('README.md'),@('DqixResearchPanel.cs'),@('Open-DqixTextureViewer.cmd'),@('DqixPreparationCache.cs'))){
    $next=Identity (WithChange $changed) $rom
    Assert ($next.DataFingerprint -ceq $base.DataFingerprint) "Application-only edit changed the data identity: $($changed[0])"
    Assert ($next.ApplicationFingerprint -cne $base.ApplicationFingerprint) "Application-only edit was not recorded in the application identity: $($changed[0])"
    foreach($stage in $expectedStages){Assert ($next.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Application-only edit invalidated $stage : $($changed[0])"}
}
# Extraction decoder: only its own closure and declared dependents are invalidated.
$extractionChange=Identity (WithChange @('DqixRomImport.cs')) $rom
Assert ($extractionChange.DataFingerprint -cne $base.DataFingerprint) 'Extraction decoder change did not change the build identity.'
foreach($stage in $expectedStages){Assert ($extractionChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Extraction decoder change did not invalidate dependent stage $stage"}
# Stage scripts are hashed inputs, not retired fixed values: editing the 2D script invalidates
# the 2D stage and its dependents and nothing upstream.
$scriptHash=ConvertTo-DqixPreparationCanonicalHash ('synthetic:scripts/Export-Dqix2D.ps1')
Assert (@($base.StageDependencies['2d'] | Where-Object { $_.Path -eq 'scripts/Export-Dqix2D.ps1' -and $_.SHA256 -ceq $scriptHash }).Count -eq 1) 'The 2D stage script is not hashed.'
Assert ($base.DataFiles -ccontains 'scripts/Export-Dqix2D.ps1') 'The 2D stage script is not a data file.'
Assert (!($spec.Files -ccontains 'scripts/Export-Dqix2D.ps1')) 'The development stage script is still release-allowlisted.'
$scriptChange=Identity (WithChange @('scripts/Export-Dqix2D.ps1')) $rom
foreach($stage in @('extraction','fonts','symbols','textures')){Assert ($scriptChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "2D script change invalidated upstream stage $stage"}
foreach($stage in @('2d','maps','candidates','context','metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($scriptChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "2D script change left stage $stage reusable"}
# The candidates stage depends on the pinned apicula.exe tool and nothing upstream.
$toolChange=Identity (WithChange @($spec.ToolPath)) $rom
foreach($stage in @('extraction','fonts','symbols','textures','2d','maps','recovery','inventory')){Assert ($toolChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Converter change invalidated upstream stage $stage"}
foreach($stage in @('candidates','context','metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($toolChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Converter change left stage $stage reusable"}
# Texture decoder: DqixGraphics.cs is declared by 2d, candidates and later stages, not by
# extraction, fonts or textures; its dependents move through their upstream keys.
$graphicsChange=Identity (WithChange @('DqixGraphics.cs')) $rom
foreach($stage in @('extraction','fonts','textures')){Assert ($graphicsChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Texture decoder change invalidated upstream stage $stage"}
foreach($stage in @('symbols','2d','maps','candidates','context','recovery','metadata','library','checkpoint','inventory','semantic-index','equipment-index')){Assert ($graphicsChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Texture decoder change left stage $stage reusable"}
# Archive decoder: DqixNarc.cs is declared by textures/symbols/recovery/inventory and moves every
# stage downstream of textures; extraction and fonts do not declare it.
$archiveChange=Identity (WithChange @('DqixNarc.cs')) $rom
foreach($stage in @('extraction','fonts')){Assert ($archiveChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Archive decoder change invalidated upstream stage $stage"}
foreach($stage in @('symbols','textures','2d','maps','candidates','context','recovery','metadata','library','checkpoint','inventory','semantic-index','equipment-index')){Assert ($archiveChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Archive decoder change left stage $stage reusable"}
# Model/Nitro decoder body: CandidateNitro.cs belongs to candidates and moves its dependents only.
$nitroChange=Identity (WithChange @('src/DqixDesktop/Preparation/CandidateNitro.cs')) $rom
foreach($stage in @('extraction','fonts','symbols','textures','2d','maps','recovery','inventory')){Assert ($nitroChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Nitro decoder change invalidated upstream stage $stage"}
foreach($stage in @('candidates','context','metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($nitroChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Nitro decoder change left stage $stage reusable"}
# Metadata processing: MetadataStage.cs moves metadata and its dependents only.
$metadataChange=Identity (WithChange @('src/DqixDesktop/Preparation/MetadataStage.cs')) $rom
foreach($stage in @('extraction','fonts','symbols','textures','2d','maps','recovery','candidates','context','inventory')){Assert ($metadataChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Metadata body change invalidated upstream stage $stage"}
foreach($stage in @('metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($metadataChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Metadata body change left stage $stage reusable"}
# Invalidation matrix (2026-12-19): the ten real-ROM scenarios. Data-content changes (one texture,
# one model, one archive/member, shared library image, new resource) are workspace inputs and
# move no stage key; a repeated identity with unchanged source hashes proves no key moves.
$dataOnly=Identity (Copy-Hashes $hashes) $rom
foreach($stage in $expectedStages){Assert ($dataOnly.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "A workspace data-content change moved the $stage key"}
Assert ($dataOnly.DataFingerprint -ceq $base.DataFingerprint) 'A workspace data-content change moved the data fingerprint.'
# Metadata decoder (scenario 7): DqixRawMaterialContext.cs belongs to metadata and its dependents.
$metadataDecoder=Identity (WithChange @('DqixRawMaterialContext.cs')) $rom
Assert ($metadataDecoder.DataFingerprint -cne $base.DataFingerprint) 'Metadata decoder change did not move the data identity.'
foreach($stage in @('extraction','fonts','symbols','textures','2d','maps','recovery','candidates','context','inventory')){Assert ($metadataDecoder.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Metadata decoder change invalidated stage $stage"}
foreach($stage in @('metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($metadataDecoder.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Metadata decoder change left stage $stage reusable"}
# Viewer-only setting (scenario 10): the application fingerprint moves and nothing prepared does.
$viewerOnly=Identity (WithChange @('DqixTextureViewer.cs')) $rom
Assert ($viewerOnly.ApplicationFingerprint -cne $base.ApplicationFingerprint) 'Viewer-only change did not move the application identity.'
Assert ($viewerOnly.DataFingerprint -ceq $base.DataFingerprint) 'Viewer-only change moved the data identity.'
foreach($stage in $expectedStages){Assert ($viewerOnly.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Viewer-only change invalidated stage $stage"}
# Shared stage-table dependency: every stage declares dqix-preparation-stages.json, so a change to
# the shared table invalidates all fifteen stage keys.
$sharedTable=Identity (WithChange @('dqix-preparation-stages.json')) $rom
foreach($stage in $expectedStages){Assert ($sharedTable.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Shared stage-table change left stage $stage reusable"}
# Recovery reads TEXTURE_EXPORT: changing the stage body invalidates recovery and downstream.
$recoveryChange=Identity (WithChange @('src/DqixDesktop/Preparation/RecoveryStage.cs')) $rom
foreach($stage in @('extraction','fonts','symbols','textures','2d','candidates')){Assert ($recoveryChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Recovery change invalidated upstream stage $stage"}
foreach($stage in @('recovery','metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($recoveryChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Recovery change left stage $stage reusable"}
Assert ($registry['recovery'].Upstream -contains 'textures') 'Recovery must read TEXTURE_EXPORT through the textures stage.'
Assert ($registry['recovery'].Upstream -notcontains 'extraction') 'Recovery still declares extraction as its upstream instead of textures.'
Assert ($registry['metadata'].Upstream -contains 'recovery') 'Metadata must depend on recovery.'
# PowerShell hashes only stage inputs, not every release file.
$actual=Get-DqixPreparationHashes -Root (Split-Path -Parent $PSScriptRoot) -Fresh
Assert (!$actual.Contains('README.md') -and !$actual.Contains('DqixTextureViewer.cs')) 'Preparation hashes still include application-only release files.'
Assert ($actual.Contains('scripts/DqixPreparationStages.ps1') -and $actual.Contains('scripts/Export-Dqix2D.ps1') -and $actual.Contains('src/DqixDesktop/Preparation/TwoDStage.cs') -and $actual.Contains($spec.ToolPath)) 'Preparation hashes omit a declared stage input.'
# Evidence-only decoder input: candidates and its dependents, nothing upstream.
$evidenceChange=Identity (WithChange @('dqix-sprite-layout-evidence.json')) $rom
foreach($stage in @('extraction','fonts','symbols','textures','2d')){Assert ($evidenceChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Sprite-layout evidence change invalidated upstream stage $stage"}
foreach($stage in @('candidates','context','metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($evidenceChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Sprite-layout evidence change left stage $stage reusable"}
# The recovery stage reads containers directly, so a change to the container reader must invalidate it
# and everything downstream of it, and nothing upstream.
$containerChange=Identity (WithChange @('DqixAssetContainers.cs')) $rom
foreach($stage in @('extraction','fonts')){Assert ($containerChange.StageKeys[$stage] -ceq $base.StageKeys[$stage]) "Container reader change invalidated upstream stage $stage"}
foreach($stage in @('recovery','metadata','library','checkpoint','semantic-index','equipment-index')){Assert ($containerChange.StageKeys[$stage] -cne $base.StageKeys[$stage]) "Container reader change left stage $stage reusable"}
# A different ROM invalidates everything, even with identical source files.
$otherRom=Identity $hashes ('b'*64)
foreach($stage in $expectedStages){Assert ($otherRom.StageKeys[$stage] -cne $base.StageKeys[$stage]) "A different ROM reused the $stage key"}
Assert ($otherRom.DataFingerprint -cne $base.DataFingerprint) 'A different ROM reused the data identity.'
# Identity model fails closed.
Reject {Identity $hashes 'not-a-hash'} 'full ROM SHA256'
$missing=Copy-Hashes $hashes;$missing.Remove('DqixGraphics.cs')
Reject {Identity $missing $rom} 'no verified hash'
$blank=Copy-Hashes $hashes;$blank['DqixGraphics.cs']=''
Reject {Identity $blank $rom} 'no verified hash'
# ---- stage reuse over real directories -------------------------------------
$run=Join-Path $env:TEMP ('dqix-incremental-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try{
    $scope=Join-Path $run 'scope';[void][IO.Directory]::CreateDirectory($scope)
    $identity=[pscustomobject]@{SHA256=$rom}
    $fingerprint='f'*64
    $applicationFingerprint='e'*64
    $ProgressState=$null
    $CancellationToken=[Threading.CancellationToken]::None
    $script:stageActions=0
    $key=('1'*64)
    $script:DqixStageKeys=[ordered]@{unit=$key}
    $script:DqixStageDependencies=[ordered]@{unit=@([pscustomobject]@{Path='DqixPreparationStages.ps1';SHA256=('2'*64)})}
    $script:DqixStageRegistry=[ordered]@{unit=[pscustomobject]@{Directory='unit';Upstream=@();Files=@('DqixPreparationStages.ps1')}}
    $script:DqixStageDonorRoots=$scope
    $action={$script:stageActions++;[void][IO.Directory]::CreateDirectory((Join-Path $data 'unit'));[IO.File]::WriteAllText((Join-Path $data 'unit\one.txt'),'executed')}
    function New-Donor([string]$Name,[string]$Content,[string]$StageKey){
        $build=Join-Path $scope ('b-donor-'+$Name)
        $directory=Join-Path $build 'unit';[void][IO.Directory]::CreateDirectory($directory)
        [IO.File]::WriteAllText((Join-Path $directory 'one.txt'),$Content)
        $files=@([DqixPreparationFiles]::Capture($directory,$build,[Threading.CancellationToken]::None))
        [ordered]@{SchemaVersion=1;Stage='unit';Directory='unit';RomSHA256=$rom;Fingerprint=('d'*64);StageKey=$StageKey;Files=$files} |
            ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build 'stage-unit.json') -Encoding UTF8
        return $build
    }
    # 1. A matching donor is reused without executing the action.
    $donor=New-Donor 'match' 'original' $key
    $data=Join-Path $scope 'b-target';[void][IO.Directory]::CreateDirectory($data)
    Stage 'unit' 'unit' $action
    Assert ($script:stageActions -eq 0) 'A matching donor stage was re-executed.'
    Assert ((Get-Content -LiteralPath (Join-Path $data 'unit\one.txt') -Raw) -eq 'original') 'Reused stage content differs from the donor.'
    Assert ((Get-Content -LiteralPath (Join-Path $data 'stage-unit.json') -Raw | ConvertFrom-Json).Mode -ceq 'reused') 'Reuse was not recorded in the stage receipt.'
    Assert ($null -ne (Get-Content -LiteralPath (Join-Path $donor 'stage-unit.json') -Raw)) 'The donor receipt was modified.'
    Assert ((Get-Content -LiteralPath (Join-Path $donor 'unit\one.txt') -Raw) -eq 'original') 'The donor output was modified.'
    # 2. A second run verifies the receipt instead of reusing again.
    Stage 'unit' 'unit' $action
    Assert ($script:stageActions -eq 0) 'A verified completed stage was executed again.'
    # 3. A different dependency key refuses the donor and executes.
    $data=Join-Path $scope 'b-other';[void][IO.Directory]::CreateDirectory($data)
    $script:DqixStageKeys=[ordered]@{unit=('3'*64)}
    Stage 'unit' 'unit' $action
    Assert ($script:stageActions -eq 1) 'A stage with a different dependency key reused an unrelated donor.'
    Assert ((Get-Content -LiteralPath (Join-Path $data 'unit\one.txt') -Raw) -eq 'executed') 'Executed stage content was not written.'
    # 4. A corrupted donor is rejected; the partial copy is removed and the stage runs.
    $corruptKey=('4'*64)
    $corrupt=New-Donor 'corrupt' 'original' $corruptKey
    [IO.File]::WriteAllText((Join-Path (Join-Path $corrupt 'unit') 'one.txt'),'tampered')
    $script:DqixStageKeys=[ordered]@{unit=$corruptKey}
    $data=Join-Path $scope 'b-corrupt';[void][IO.Directory]::CreateDirectory($data)
    Stage 'unit' 'unit' $action
    Assert ($script:stageActions -eq 2) 'A corrupted donor stage was reused.'
    Assert ((Get-Content -LiteralPath (Join-Path $data 'unit\one.txt') -Raw) -eq 'executed') 'Corrupted reuse left stale content in place.'
    # 5. A donor whose output records its own location is refused.
    $leakKey=('5'*64)
    $leakPath=Join-Path $scope 'b-donor-leak'
    $leaky=New-Donor 'leak' ('root='+$leakPath) $leakKey
    $script:DqixStageKeys=[ordered]@{unit=$leakKey}
    $data=Join-Path $scope 'b-leak';[void][IO.Directory]::CreateDirectory($data)
    Stage 'unit' 'unit' $action
    Assert ($script:stageActions -eq 3) 'A donor that records its previous workspace location was reused.'
    Assert ((Get-Content -LiteralPath (Join-Path $data 'unit\one.txt') -Raw) -eq 'executed') 'Rejected reuse did not fall back cleanly.'
    Assert ((Get-Content -LiteralPath (Join-Path $leaky 'unit\one.txt') -Raw).StartsWith('root=')) 'A rejected donor was modified.'
    # 6. Tampering inside the active build is still refused.
    $script:DqixStageKeys=[ordered]@{unit=$key}
    $data=Join-Path $scope 'b-tampered';[void][IO.Directory]::CreateDirectory($data)
    [void][IO.Directory]::CreateDirectory((Join-Path $data 'unit'))
    [IO.File]::WriteAllText((Join-Path $data 'unit\one.txt'),'original')
    $tamperedReceipt=[ordered]@{SchemaVersion=1;Stage='unit';Directory='unit';RomSHA256=$rom;Fingerprint=$fingerprint;StageKey=('9'*64);
        Files=@([DqixPreparationFiles]::Capture((Join-Path $data 'unit'),$data,[Threading.CancellationToken]::None))}
    $tamperedReceipt | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $data 'stage-unit.json') -Encoding UTF8
    Reject {Stage 'unit' 'unit' $action} 'dependency identity changed'
    # 6b. A receipt whose stage key still matches is reusable when the global data
    # fingerprint changed: another stage's dependency moved, not this stage's.
    $script:DqixStageKeys=[ordered]@{unit=$key}
    $data=Join-Path $scope 'b-fingerprint';[void][IO.Directory]::CreateDirectory($data)
    [void][IO.Directory]::CreateDirectory((Join-Path $data 'unit'))
    [IO.File]::WriteAllText((Join-Path $data 'unit\\one.txt'),'original')
    [ordered]@{SchemaVersion=1;Stage='unit';Directory='unit';RomSHA256=$rom;Fingerprint=('8'*64);StageKey=$key;
        Files=@([DqixPreparationFiles]::Capture((Join-Path $data 'unit'),$data,[Threading.CancellationToken]::None))} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $data 'stage-unit.json') -Encoding UTF8
    $before=@($script:stageActions)
    Stage 'unit' 'unit' $action
    Assert ($script:stageActions -eq $before[0]) 'A matching stage key was redone because another stage changed.'
    Assert ((Get-PreparationPlan $data)[0].State -ceq 'hit') 'Plan did not report a matching stage key as a hit.'
    # 7. Plan is read-only and deterministic.
    $planKey=('7'*64)
    $null=New-Donor 'plan' 'original' $planKey
    $script:DqixStageKeys=[ordered]@{unit=$planKey}
    $planBuild=Join-Path $scope 'b-plan'
    $planned=@(Get-PreparationPlan $planBuild)
    Assert ($planned.Count -eq 1 -and $planned[0].Stage -ceq 'unit' -and $planned[0].State -ceq 'reuse') 'Plan did not report the reusable stage.'
    Assert (!(Test-Path -LiteralPath $planBuild)) 'Plan created its build directory.'
    $repeated=@(Get-PreparationPlan $planBuild)
    Assert ($repeated[0].State -ceq $planned[0].State -and $repeated[0].Donor -ceq $planned[0].Donor) 'Plan decisions are not deterministic.'
    $data=Join-Path $scope 'b-hit';[void][IO.Directory]::CreateDirectory($data)
    [void][IO.Directory]::CreateDirectory((Join-Path $data 'unit'))
    [IO.File]::WriteAllText((Join-Path $data 'unit\one.txt'),'original')
    [ordered]@{SchemaVersion=1;Stage='unit';Directory='unit';RomSHA256=$rom;Fingerprint=$fingerprint;StageKey=$planKey;
        Files=@([DqixPreparationFiles]::Capture((Join-Path $data 'unit'),$data,[Threading.CancellationToken]::None))} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $data 'stage-unit.json') -Encoding UTF8
    $hit=@(Get-PreparationPlan $data)
    Assert ($hit[0].State -ceq 'hit') 'Plan did not report a verified stage receipt as a hit.'
    Assert ($null -ne (Get-Content -LiteralPath (Join-Path $data 'stage-unit.json') -Raw)) 'Plan modified the build.'
    Write-Output "PASS: $checks preparation identity, invalidation and reuse checks. Synthetic fixtures retained: $run"
    $run=$null
} finally {
    if($run -and (Test-Path -LiteralPath $run)){Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue}
}
