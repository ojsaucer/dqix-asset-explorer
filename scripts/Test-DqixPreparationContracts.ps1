[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
# Never block on an interactive confirmation when this suite runs from a console.
$ConfirmPreference='None'
. "$PSScriptRoot\DqixWorkspace.ps1"
$run=Join-Path $env:TEMP ('opencode\dqix-prep-contracts-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};Assert ($message -match $Pattern) "Expected '$Pattern', got '$message'."}
# Import the actual stage verifier without executing the real ROM pipeline.
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Invoke-DqixRomPreparation.ps1'),[ref]$null,[ref]$null)
foreach($name in @('Progress','Get-StageKey','Get-StageDependencies','Get-StageUpstream','Find-StageDonor','Test-StageReusePathLeak','Write-StageReceipt','Stage','ResourceChild')){
    $fn=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true)
    . ([scriptblock]::Create($fn.Extent.Text))
}
Write-Host 'step: stage verification'
$data=Join-Path $run 'stages';[void][IO.Directory]::CreateDirectory($data)
$fingerprint='f'*64;$applicationFingerprint='e'*64;$identity=[pscustomobject]@{SHA256=('a'*64)};$ProgressState=$null
$CancellationToken=[Threading.CancellationToken]::None;$script:stageActions=0
$action={ $script:stageActions++;[void][IO.Directory]::CreateDirectory((Join-Path $data 'unit'));[IO.File]::WriteAllText((Join-Path $data 'unit\one.txt'),'original') }
Stage 'unit' 'unit' $action
Stage 'unit' 'unit' $action
Assert ($script:stageActions -eq 1) 'Verified stage was executed again.'
[IO.File]::WriteAllText((Join-Path $data 'unit\one.txt'),'changed')
Reject {Stage 'unit' 'unit' $action} 'Stage output changed'
[IO.File]::WriteAllText((Join-Path $data 'unit\one.txt'),'original')
$receipt=Join-Path $data 'stage-unit.json';$saved=[IO.File]::ReadAllBytes($receipt)
$record=Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json;$record.Files=@($record.Files[0],$record.Files[0]);$record|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $receipt -Encoding UTF8
Reject {Stage 'unit' 'unit' $action} 'Duplicate stage output'
[IO.File]::WriteAllBytes($receipt,$saved)
$identity.SHA256=('a'*16)+('b'*48)
Reject {Stage 'unit' 'unit' $action} 'Stale stage receipt'
$identity.SHA256='a'*64
[void][IO.Directory]::CreateDirectory((Join-Path $data 'interrupted'))
Reject {Stage 'interrupted' 'interrupted' {throw 'Must not execute'}} 'Incomplete stage'
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel();$CancellationToken=$cancel.Token
try{Reject {Stage 'cancelled' 'cancelled' {throw 'Must not execute'}} 'cancel'}finally{$cancel.Dispose();$CancellationToken=[Threading.CancellationToken]::None}
# Context classification must read the data workspace's 2D inventory, not a
# development TEXTURE_2D folder beside the application scripts.
Write-Host 'step: context classification'
$input=Join-Path $run 'candidates';[void][IO.Directory]::CreateDirectory($input)
[pscustomobject]@{Source='synthetic.spr';SourcePath=(Join-Path $run 'native.bin');ImagePath=(Join-Path $run 'native.png');Category='Unclassified';Language='Neutral';Kind='sprite-part';OriginalId='fixture:1'} |
    Export-Csv -LiteralPath (Join-Path $input 'candidates.csv') -NoTypeInformation
[IO.File]::WriteAllText((Join-Path $input 'review.csv'),'"Source","SourcePath","OriginalId","Reason"'+"`r`n")
[void][IO.Directory]::CreateDirectory((Join-Path $run 'TEXTURE_2D'))
[pscustomobject]@{Id='d1';Source='synthetic-failed';Path='synthetic.bin';Status='failed';Detail='fixture failure'} | Export-Csv -LiteralPath (Join-Path $run 'TEXTURE_2D\files.csv') -NoTypeInformation
$out=Join-Path $run 'context'
& "$PSScriptRoot\Set-DqixCandidateContext.ps1" -Workspace $run -CandidateDirectory $input -OutputDirectory $out | Out-Null
$summary=Get-Content -LiteralPath (Join-Path $out 'summary.json') -Raw|ConvertFrom-Json
Assert ($summary.Existing2DFailuresCarriedIntoReview -eq 1) 'Context stage read a different workspace inventory.'
Assert (@(Import-Csv -LiteralPath (Join-Path $out 'candidates.csv')).Count -eq 1) 'Context stage lost the synthetic candidate.'
# The optimized native receipt implementation must preserve every guard, including
# empty directory junctions (not just reparse ancestors of enumerated files).
Write-Host 'step: native receipt guards'
$snapshot=Join-Path $run 'snapshot';[void][IO.Directory]::CreateDirectory((Join-Path $snapshot 'sub'))
[IO.File]::WriteAllText((Join-Path $snapshot 'one.txt'),'first')
[IO.File]::WriteAllText((Join-Path $snapshot 'sub\two.txt'),'second')
$none=[Threading.CancellationToken]::None
$files=[DqixPreparationFiles]::Capture($snapshot,$run,$none)
Assert ($files.Length -eq 2) 'Native capture omitted or added files.'
foreach($file in $files){Assert ((Get-FileHash -LiteralPath (Join-Path $run $file.Path) -Algorithm SHA256).Hash -ceq $file.SHA256) 'Native SHA256 differs from independent Get-FileHash.'}
$paths=[string[]]@($files|ForEach-Object {$_.Path});$hashes=[string[]]@($files|ForEach-Object {$_.SHA256})
[DqixPreparationFiles]::Verify($snapshot,$run,$paths,$hashes,$none)
Assert $true 'Native verification rejected its valid snapshot.'
$extra=Join-Path $snapshot 'extra.txt';[IO.File]::WriteAllText($extra,'extra')
Reject {[DqixPreparationFiles]::Verify($snapshot,$run,$paths,$hashes,$none)} 'file set changed'
Remove-Item -LiteralPath $extra
[IO.File]::WriteAllText((Join-Path $snapshot 'one.txt'),'changed')
Reject {[DqixPreparationFiles]::Verify($snapshot,$run,$paths,$hashes,$none)} 'Stage output changed'
[IO.File]::WriteAllText((Join-Path $snapshot 'one.txt'),'first')
Reject {[DqixPreparationFiles]::Verify($snapshot,$run,[string[]]@('..\outside.txt'),[string[]]@($hashes[0]),$none)} 'Stage output changed'
Reject {[DqixPreparationFiles]::Verify($snapshot,$run,[string[]]@((Join-Path $snapshot 'one.txt')),[string[]]@($hashes[0]),$none)} 'relative paths'
Reject {[DqixPreparationFiles]::Verify($snapshot,$run,[string[]]@($paths[0],$paths[0]),[string[]]@($hashes[0],$hashes[0]),$none)} 'Duplicate stage output'
$empty=Join-Path $run 'empty';[void][IO.Directory]::CreateDirectory($empty)
$null=New-Item -ItemType Junction -Path (Join-Path $snapshot 'empty-link') -Target $empty
Reject {[DqixPreparationFiles]::Capture($snapshot,$run,$none)} 'Reparse'
Reject {[DqixPreparationFiles]::Verify($snapshot,$run,$paths,$hashes,$none)} 'Reparse'
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject {[DqixPreparationFiles]::Hash((Join-Path $snapshot 'one.txt'),$cancel.Token)} 'cancel'}finally{$cancel.Dispose()}
Write-Host 'step: resource children'
ResourceChild 'synthetic-resource-success' '-Command "Write-Output ''fixture success''; exit 0"'
Assert ([IO.File]::ReadAllText((Join-Path $data 'synthetic-resource-success-generation.log')) -match 'fixture success') 'Resource child output was not drained/recorded.'
Reject {ResourceChild 'synthetic-resource-failure' '-Command "Write-Error ''fixture failure''; exit 9"'} 'Resource generation failed'
$cancel=[Threading.CancellationTokenSource]::new();$cancel.CancelAfter(300);$CancellationToken=$cancel.Token;$clock=[Diagnostics.Stopwatch]::StartNew()
try{
    Reject {ResourceChild 'synthetic-resource-cancel' '-Command "Start-Sleep -Seconds 30"'} 'cancel'
    Assert ($clock.Elapsed.TotalSeconds -lt 10) 'Resource child did not stop promptly after cancellation.'
}finally{$cancel.Dispose();$CancellationToken=[Threading.CancellationToken]::None}
Write-Host 'step: relative preparation paths and old absolute read fallback'
. "$PSScriptRoot\DqixPreparationStages.ps1"
$pathRoot=Join-Path $run 'new\b-new';$oldBuild='C:\oldspot\b-old'
$oldTexture=$oldBuild+'\TEXTURE_2D\png\a.png'
Assert ((ConvertTo-DqixBuildRelativePath $pathRoot $oldTexture) -ceq 'TEXTURE_2D\png\a.png') 'Old absolute stage path did not convert to a build-relative path.'
Assert ((Resolve-DqixBuildPath $pathRoot $oldTexture) -ceq (Join-Path $pathRoot 'TEXTURE_2D\png\a.png')) 'Old absolute stage path did not map to the active build.'
Assert ((Resolve-DqixBuildPath $pathRoot 'TEXTURE_2D/png/a.png') -ceq (Join-Path $pathRoot 'TEXTURE_2D\png\a.png')) 'Relative stage path did not resolve against the active build.'
$outsidePath='C:\elsewhere\input.bin'
Assert ((ConvertTo-DqixBuildRelativePath $pathRoot $outsidePath) -ceq $outsidePath) 'A path outside any build was rewritten.'
Assert ((Resolve-DqixBuildPath $pathRoot $outsidePath) -ceq $outsidePath) 'A path outside any build was rebound.'
if (!('Dqix.Preparation.PreparationPaths' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\PreparationPaths.cs')
}
$cRoot=Join-Path $run 'csharp\b-new'
Assert ([Dqix.Preparation.PreparationPaths]::Relative($cRoot,$oldTexture) -ceq 'TEXTURE_2D\png\a.png') 'C# Relative did not move an old build path to a relative path.'
Assert ([Dqix.Preparation.PreparationPaths]::Resolve($cRoot,$oldTexture) -ceq (Join-Path $cRoot 'TEXTURE_2D\png\a.png')) 'C# Resolve did not map an old absolute path to the active build.'
Assert ([Dqix.Preparation.PreparationPaths]::Resolve($cRoot,'TEXTURE_2D\png\a.png') -ceq (Join-Path $cRoot 'TEXTURE_2D\png\a.png')) 'C# Resolve did not resolve a relative path against the build.'
Assert ([Dqix.Preparation.PreparationPaths]::Relative($cRoot,(Join-Path $cRoot 'UNPACKED\data\x.bin')) -ceq 'UNPACKED\data\x.bin') 'C# Relative changed an active-build path differently.'
Assert ([Dqix.Preparation.PreparationPaths]::Resolve($cRoot,$outsidePath) -ceq $outsidePath) 'C# Resolve rebound a path outside any build.'
Assert ([Dqix.Preparation.PreparationPaths]::SanitizeText($cRoot,($cRoot+'\TEXTURE_2D\png\a.png failed')) -ceq 'TEXTURE_2D\png\a.png failed') 'C# SanitizeText left the build root in a log line.'
Write-Output "PASS: $checks preparation stage/context contracts. Synthetic fixtures retained: $run"
