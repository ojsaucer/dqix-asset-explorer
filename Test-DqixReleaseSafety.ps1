[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixValidationProcess.ps1"
$run=Join-Path $env:TEMP ('opencode\dqix-release-safety-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){
    $message='';try{& $Action | Out-Null}catch{$message=$_.Exception.ToString()}
    Assert ($message -match $Pattern) "Expected rejection '$Pattern'; got '$message'."
}
# Two files with one name are two files that will be edited apart: DqixTextureViewer.cs sat in both places,
# the build compiled only src\DqixDesktop, and a whole day of texture-export fixes did nothing. Each allowed
# pair below is a host binding, and a new pair fails the build.
$hostBoundPairs=@{
    'DqixTextureViewer.cs'  = 'root copy binds PSObject for the PowerShell host; src copy binds DqixRow for the app'
    'DqixModelResources.cs' = 'same split: PSObject host against the app host'
    'DqixResearchStore.cs'  = 'same split: PSObject host against the app host'
    'DqixTextureCatalog.cs' = 'same split: PSObject host against the app host'
    'DqixTextureExport.cs'  = 'same split: PSObject host against the app host'
    'DqixViewerStartup.cs'  = 'same split: PSObject host against the app host'
}
$rootNames=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | ForEach-Object { $_.Name })
$srcNames=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src\DqixDesktop') -Filter '*.cs' -File | ForEach-Object { $_.Name })
$duplicated=@($rootNames | Where-Object { $srcNames -ccontains $_ })
$unexplained=@($duplicated | Where-Object { !$hostBoundPairs.ContainsKey($_) })
Assert ($unexplained.Count -eq 0) ('A source file exists at the root and under src\DqixDesktop with no recorded reason: ' + ($unexplained -join ', '))
foreach($name in $duplicated){Assert ($hostBoundPairs.ContainsKey($name)) "Paired source without a reason: $name"}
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
$spec=Get-Content -LiteralPath "$PSScriptRoot\dqix-release-files.json" -Raw | ConvertFrom-Json
# The desktop project compiles every root .cs. Each one must ship, or be named here as an analysis
# helper that only its own Measure-/Test- script runs. The counts are checked on both sides, so a new
# helper cannot slip out of the bundle unseen.
$analysisOnly=@('DqixAdditiveCohort.cs','DqixContactSheet.cs','DqixContextRefinement20261012.cs','DqixCoverage.cs','DqixSymbolNativeAudit.cs','DqixTextureGapAnalysis.cs','DqixTextureRoundTrip.cs')
$rootCs=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | ForEach-Object { $_.Name })
$shippedCs=@($spec.Files | Where-Object { $_ -like '*.cs' })
$testOnly=@($rootCs | Where-Object { $_ -like 'Test-*.cs' })
$unaccounted=@($rootCs | Where-Object { $shippedCs -notcontains $_ -and $testOnly -notcontains $_ -and $analysisOnly -notcontains $_ })
Assert ($unaccounted.Count -eq 0) ('A root .cs is neither in dqix-release-files.json nor named as analysis-only: ' + ($unaccounted -join ', '))
Assert (($shippedCs.Count + $testOnly.Count + $analysisOnly.Count) -eq $rootCs.Count) ('The release set and its exclusions do not add up: ' + $shippedCs.Count + ' shipped + ' + $testOnly.Count + ' test-only + ' + $analysisOnly.Count + ' analysis-only != ' + $rootCs.Count + ' root .cs')
$files=@(Get-ChildItem -LiteralPath $bundle.OutputDirectory -Recurse -File)
Assert ($files.Count -eq @($spec.Files).Count+1) 'Public bundle has unexpected files.'
Assert (@(Get-ChildItem -LiteralPath $bundle.OutputDirectory -Directory).Count -eq 0) 'Source-only bundle copied a private/tool directory.'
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
