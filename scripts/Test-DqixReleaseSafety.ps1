[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixValidationProcess.ps1"
$run=Join-Path $env:TEMP ('opencode\dqix-release-safety-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
$codeRoot=Split-Path -Parent $PSScriptRoot
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){
    $message='';try{& $Action | Out-Null}catch{$message=$_.Exception.ToString()}
    Assert ($message -match $Pattern) "Expected rejection '$Pattern'; got '$message'."
}
# Paired helpers live only under src\DqixDesktop. The release ships them under their flat names from
# that single source; a reappearing root copy or a missing source copy fails here.
$pairedSources=@('DqixModelResources.cs','DqixResearchStore.cs','DqixTextureCatalog.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixViewerStartup.cs')
$rootNames=@(Get-ChildItem -LiteralPath $codeRoot -Filter '*.cs' -File | ForEach-Object { $_.Name })
foreach($name in $pairedSources){
    Assert (!(Test-Path -LiteralPath (Join-Path $codeRoot $name) -PathType Leaf)) "Root copy of paired source exists: $name"
    Assert (Test-Path -LiteralPath ($( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } )) -PathType Leaf) "Single source copy is missing: src\DqixDesktop\$name"
}
$existing=Join-Path $run 'existing';[void][IO.Directory]::CreateDirectory($existing)
$sentinel=Join-Path $existing 'keep.txt';[IO.File]::WriteAllText($sentinel,'keep')
Reject {& "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $existing -SourceOnly} 'fresh'
Assert ([IO.File]::ReadAllText($sentinel) -ceq 'keep') 'Existing output was modified.'
Reject {& "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $PSScriptRoot -SourceOnly} 'fresh'
Reject {& "$PSScriptRoot\Test-DqixCleanRoom.ps1" -RomPath $sentinel -Workspace $existing} 'fresh'
Assert ([IO.File]::ReadAllText($sentinel) -ceq 'keep') 'Clean-room test modified an existing workspace.'
$source=Join-Path $run 'protected';[void][IO.Directory]::CreateDirectory($source)
$alias=Join-Path $run 'alias';$null=New-Item -ItemType Junction -Path $alias -Target $source
Reject {Assert-DqixFreshOutput (Join-Path $alias 'output')} 'Reparse'
$bundle=& "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath (Join-Path $run 'bundle') -SourceOnly -Zip
$spec=Get-Content -LiteralPath "$PSScriptRoot\..\data\dqix-release-files.json" -Raw | ConvertFrom-Json
# The desktop project compiles every root .cs. Each one must ship, or be named here as an analysis
# helper that only its own Measure-/Test- script runs. The counts are checked on both sides, so a new
# helper cannot slip out of the bundle unseen.
$analysisOnly=@('src/DqixDesktop/Analysis/DqixAdditiveCohort.cs','src/DqixDesktop/Analysis/DqixContactSheet.cs','src/DqixDesktop/Analysis/DqixContextRefinement20261012.cs','src/DqixDesktop/Analysis/DqixCoverage.cs','src/DqixDesktop/Analysis/DqixSymbolNativeAudit.cs','src/DqixDesktop/Analysis/DqixTextureGapAnalysis.cs','src/DqixDesktop/Analysis/DqixTextureRoundTrip.cs')
$srcRoot=Join-Path $codeRoot 'src\DqixDesktop'
$allSrcCs=@(Get-ChildItem -LiteralPath $srcRoot -Recurse -File -Filter '*.cs' | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | ForEach-Object { 'src/DqixDesktop/' + $_.FullName.Substring($srcRoot.Length+1).Replace('\','/') })
$applicationSources=@('src/DqixDesktop/DqixJsonSerializer.cs','src/DqixDesktop/DqixPackageJson.cs','src/DqixDesktop/DqixRow.cs','src/DqixDesktop/Program.cs','src/DqixDesktop/SystemWebScriptSerialization.cs',
    'src/DqixDesktop/Preparation/ApplicationFiles.cs','src/DqixDesktop/Preparation/AtomicFile.cs','src/DqixDesktop/Preparation/CandidateNitro.cs','src/DqixDesktop/Preparation/CandidateStage.cs','src/DqixDesktop/Preparation/CheckpointStage.cs','src/DqixDesktop/Preparation/ContextStage.cs','src/DqixDesktop/Preparation/ExtractionStage.cs','src/DqixDesktop/Preparation/FontsStage.cs','src/DqixDesktop/Preparation/InventoryStage.cs','src/DqixDesktop/Preparation/LegacySources.cs','src/DqixDesktop/Preparation/LibraryStage.cs','src/DqixDesktop/Preparation/LibraryText.cs','src/DqixDesktop/Preparation/MapStage.cs','src/DqixDesktop/Preparation/MetadataStage.cs','src/DqixDesktop/Preparation/PreparationIdentity.cs','src/DqixDesktop/Preparation/PreparationPaths.cs','src/DqixDesktop/Preparation/PreparationRefusal.cs','src/DqixDesktop/Preparation/PreparationTransaction.cs','src/DqixDesktop/Preparation/PrepareService.cs','src/DqixDesktop/Preparation/RecoveryStage.cs','src/DqixDesktop/Preparation/RomPicker.cs','src/DqixDesktop/Preparation/StageManifest.cs','src/DqixDesktop/Preparation/StageReceipt.cs','src/DqixDesktop/Preparation/StageResources.cs','src/DqixDesktop/Preparation/StageTable.cs','src/DqixDesktop/Preparation/SymbolsStage.cs','src/DqixDesktop/Preparation/TextureStage.cs','src/DqixDesktop/Preparation/TwoDStage.cs',
    'src/DqixDesktop/Shell/AllFilesPage.cs','src/DqixDesktop/Shell/AnimationsPage.cs','src/DqixDesktop/Shell/DqixMenuTheme.cs','src/DqixDesktop/Shell/DqixShellLayout.cs','src/DqixDesktop/Shell/DqixThemedSplit.cs','src/DqixDesktop/Shell/DqixThemedTabs.cs','src/DqixDesktop/Shell/DqixWindowTheme.cs','src/DqixDesktop/Shell/MovieListing.cs','src/DqixDesktop/Shell/MoviesPage.cs',
    'src/DqixDesktop/Workspace/BuildActivation.cs','src/DqixDesktop/Workspace/BundledSources.cs','src/DqixDesktop/Workspace/CheckpointLocator.cs','src/DqixDesktop/Workspace/PreparedPaths.cs','src/DqixDesktop/Workspace/PreparedWorkspaceStatus.cs','src/DqixDesktop/Workspace/RuntimeLayout.cs','src/DqixDesktop/Workspace/SectionCheck.cs','src/DqixDesktop/Workspace/SourceRepairDialog.cs','src/DqixDesktop/Workspace/StartupService.cs','src/DqixDesktop/Workspace/WorkspaceContract.cs','src/DqixDesktop/Workspace/WorkspaceLocator.cs','src/DqixDesktop/Workspace/WorkspaceRepair.cs')
$sourceCs=@($allSrcCs | Where-Object { $applicationSources -notcontains $_ })
$shippedCs=@($spec.Files | Where-Object { $_ -like '*.cs' })
$testOnly=@($sourceCs | Where-Object { $_ -like '*/Tests/Test-*.cs' })
$overlap=@($analysisOnly | Where-Object { $_ -in $shippedCs -or $_ -in $testOnly })
Assert ($overlap.Count -eq 0) ('An analysis-only source is classified in another group: ' + ($overlap -join ', '))
$unaccounted=@($sourceCs | Where-Object { $shippedCs -notcontains $_ -and $testOnly -notcontains $_ -and $analysisOnly -notcontains $_ })
Assert ($unaccounted.Count -eq 0) ('A source .cs is neither in dqix-release-files.json nor named as analysis-only: ' + ($unaccounted -join ', '))
Assert (($shippedCs.Count + $testOnly.Count + $analysisOnly.Count) -eq $sourceCs.Count) ('The release set and its exclusions do not add up: ' + $shippedCs.Count + ' shipped + ' + $testOnly.Count + ' test-only + ' + $analysisOnly.Count + ' analysis-only != ' + $sourceCs.Count + ' source .cs')
$files=@(Get-ChildItem -LiteralPath $bundle.OutputDirectory -Recurse -File)
Assert ($files.Count -eq @($spec.Files).Count+1) 'Public bundle has unexpected files.'
Assert (@(Get-ChildItem -LiteralPath $bundle.OutputDirectory -Directory -Recurse | Where-Object { $_.Name -in @('tools','apicula-latest-windows','bin','obj','TEXTURE_LIBRARY','TEXTURE_EXPORT') }).Count -eq 0) 'Source-only bundle copied a private/tool directory.'
Assert (Test-Path -LiteralPath $bundle.ZipPath -PathType Leaf) 'Release zip missing.'
$release=Get-Content -LiteralPath (Join-Path $bundle.OutputDirectory 'release-manifest.json') -Raw | ConvertFrom-Json
foreach($file in $release.Files){
    Assert ((Get-FileHash -LiteralPath (Join-Path $bundle.OutputDirectory $file.Path) -Algorithm SHA256).Hash -ceq $file.SHA256) 'Release hash differs.'
}
$notice=Join-Path $bundle.OutputDirectory 'THIRD-PARTY-NOTICES.txt'
Move-Item -LiteralPath $notice -Destination ($notice+'.held')
Assert (@(Get-ChildItem -LiteralPath $bundle.OutputDirectory -Filter '*.ps1' -File).Count -eq 0) 'the source bundle still ships a script'
try{Reject {& "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $bundle.OutputDirectory -SourceOnly} 'missing or empty'}
finally{Move-Item -LiteralPath ($notice+'.held') -Destination $notice}
# Default discovery must reject ambiguity instead of taking the first ROM.
$root=Join-Path $run 'workspaces';[void][IO.Directory]::CreateDirectory($root)
foreach($name in @(('a'*64),('b'*64))){$dir=Join-Path $root $name;[void][IO.Directory]::CreateDirectory($dir);[IO.File]::WriteAllText((Join-Path $dir 'prepared-workspace.json'),'{}')}
Reject {Find-DqixCheckpoint $root} 'Multiple prepared ROMs'
Assert (!(Find-DqixCheckpoint (Join-Path $run 'nonexistent'))) 'Unprepared root returned a checkpoint.'
foreach($hash in @(('a'*64),('b'*64))){
    $scope=Join-Path $root $hash;$data=Join-Path $scope 'build-test';[void][IO.Directory]::CreateDirectory($data)
    $checkpoint=Join-Path $data 'viewer-checkpoint.json';[IO.File]::WriteAllText($checkpoint,'{"SchemaVersion":1}')
    [ordered]@{SchemaVersion=1;Kind='dqix-prepared-workspace';RomSHA256=$hash;DataWorkspace=$data;Checkpoint=$checkpoint;CheckpointSHA256=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $scope 'prepared-workspace.json') -Encoding UTF8
}
$chosen=Read-DqixPreparedWorkspace (Join-Path $root ('b'*64)) ('b'*64)
Assert ($chosen.RomSHA256 -ceq ('b'*64)) 'Explicit ROM selection chose a different identity.'
Reject {Read-DqixPreparedWorkspace (Join-Path $root ('a'*64)) ('b'*64)} 'identity differs'
[IO.File]::AppendAllText($chosen.Checkpoint,' ')
Reject {Read-DqixPreparedWorkspace (Join-Path $root ('b'*64)) ('b'*64)} 'checkpoint changed'
# ValidateOnly must fail promptly without opening the first-run ROM picker.
$empty=Join-Path $run 'empty-workspace'
$process=Invoke-DqixValidationProcess ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$PSScriptRoot+'\Start-DqixTextureViewer.ps1" -Workspace "'+$empty+'" -ValidateOnly') (Join-Path $run 'no-checkpoint') 30000
Assert ($process.ExitCode -ne 0 -and [IO.File]::ReadAllText((Join-Path $run 'no-checkpoint.stderr')) -match 'No prepared checkpoint') 'Headless startup falsely succeeded without a catalog.'
Write-Output "PASS: $checks release/path/discovery checks. Synthetic fixtures retained: $run"
