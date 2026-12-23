# Regression suite for test output hygiene.
#
# A test or helper must not write generated output, exports, caches or temp files inside the
# repository. A long ignored path under scripts/TEST_* made the Windows runner fail at Git checkout
# with "Filename too long" before any suite ran. This suite checks:
#   1. the shared output helper resolves to a short folder outside the repository;
#   2. no tracked file sits in a generated output folder;
#   3. no ROM-free gate suite builds its output path inside the repository;
#   4. a real generating suite (PreviewBackground) leaves the repository unchanged (including
#      ignored files) and removes its external run folder after a passed run;
#   5. the helper removes output after a passed run, a failed run and an interrupted run;
#   6. ci/Clear-DqixJobOutput.ps1 removes old generated folders, including paths longer than
#      the Windows 260-character limit, keeps user data and tracked files, and refuses a folder
#      that contains a tracked file.
$ErrorActionPreference='Stop'
$checks=New-Object System.Collections.ArrayList
function Assert([bool]$Condition,[string]$Message){ if(!$Condition){ throw ('FAIL: ' + $Message) }; [void]$checks.Add($Message) }
function Get-ExitCode([int]$Code){ return $Code }

$repoRoot=Split-Path -Parent $PSScriptRoot
$helper=Join-Path $PSScriptRoot 'DqixTestOutput.ps1'
Assert (Test-Path -LiteralPath $helper -PathType Leaf) 'the shared test output helper exists'
. $helper

$git=(Get-Command git -ErrorAction Stop).Source
function Invoke-Git([string]$Tree,[string[]]$GitArgs){
    $out=@(& $git -C $Tree @GitArgs 2>&1)
    return [pscustomobject]@{ Code=$LASTEXITCODE; Lines=@($out | ForEach-Object { [string]$_ }) }
}
function Get-RepoSnapshot{
    $r=Invoke-Git $repoRoot @('status','--ignored','--porcelain')
    Assert ($r.Code -eq 0) 'git status reports the repository state'
    return @($r.Lines | Sort-Object)
}

# 1. Helper root: short and outside the repository.
$outputRoot=Get-DqixTestOutputRoot
Assert (Test-DqixPathInsideRepository -Path $repoRoot -RepoRoot $repoRoot) 'repository root is inside itself'
Assert (Test-DqixPathInsideRepository -Path (Join-Path $PSScriptRoot 'x.txt') -RepoRoot $repoRoot) 'scripts folder is inside the repository'
Assert (!(Test-DqixPathInsideRepository -Path $outputRoot -RepoRoot $repoRoot)) ('default output root is outside the repository: ' + $outputRoot)
Assert ($outputRoot.Length -le 80) ('default output root is short enough for long generated paths (' + $outputRoot.Length + ' characters)')
$tagRoot=Get-DqixTestRoot 'hyg'
Assert ($tagRoot.Length -le 90) ('tag output root stays short (' + $tagRoot.Length + ' characters)')
$refused=$false
try { Clear-DqixTestRun -Path (Join-Path $repoRoot 'scripts\TEST_PREVIEW_BACKGROUND') } catch { $refused=$true }
Assert $refused 'helper refuses to remove a folder inside the repository'

# 2. No tracked file sits in a generated output folder.
$tracked=Invoke-Git $repoRoot @('ls-files')
Assert ($tracked.Code -eq 0) 'git ls-files lists the tracked files'
$trackedOutput=@($tracked.Lines | Where-Object { $_ -match '(^|/)(TEST_[A-Z0-9_]+|COVERAGE_TEST_[^/]*|SYMBOL_BUILD_WORK|VIEWER_USER_DATA|exports)(/|$)|\.work/' })
Assert ($trackedOutput.Count -eq 0) ('no tracked file sits in a generated output folder: ' + ($trackedOutput | Select-Object -First 3 | Out-String).Trim())

# 3. Static check of the ROM-free gate suites.
$readiness=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Test-DqixPublicReadiness.ps1')
$gateSuites=@([regex]::Matches($readiness,"@\{File='([^']+\.ps1)';Args=") | ForEach-Object { $_.Groups[1].Value })
Assert ($gateSuites.Count -ge 100) ('gate suite list parsed (' + $gateSuites.Count + ' suites)')
$trackedSet=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach($line in $tracked.Lines){ [void]$trackedSet.Add(($line -replace '\\','/')) }
$inRepoTarget='(?im)Join-Path\s+(?:\(Split-Path\s+-Parent\s+\$PSScriptRoot\)|\$PSScriptRoot)\s*\(?\s*[''"](?:TEST_|COVERAGE_TEST_|SYMBOL_BUILD_WORK|VIEWER_USER_DATA)'
$workWriter='(?im)(\$[A-Za-z_]*(?:Run|Root|Out|Output|Dir|Directory|Test|Work|Workspace|Session|Cache|Report|Export|Temp|Scratch|Path|Folder)[A-Za-z_]*)\s*=\s*Join-Path\s+(?:\(Split-Path\s+-Parent\s+\$PSScriptRoot\)|\$PSScriptRoot)\s*\(?\s*[''"]TEXTURE_LIBRARY_V2\.work'
$writerParam='(?im)\$(?:TestRoot|ArtifactDirectory|OutputDirectory|SessionFilesRoot|ReportDirectory|ExportRoot|WorkDirectory)\s*=\s*Join-Path\s+(?:\(Split-Path\s+-Parent\s+\$PSScriptRoot\)|\$PSScriptRoot)'
$literalRepo='(?im)(\$PSScriptRoot|Split-Path\s+-Parent\s+\$PSScriptRoot)[\\/]+''?\s*(?:TEXTURE_LIBRARY_V2\.work|TEST_|COVERAGE_TEST_|SYMBOL_BUILD_WORK|VIEWER_USER_DATA)'
$offenders=New-Object System.Collections.ArrayList
foreach($name in $gateSuites){
    $relative=if(Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf){ 'scripts/' + $name } elseif(Test-Path -LiteralPath (Join-Path $repoRoot $name) -PathType Leaf){ $name } else { $name }
    if(!$trackedSet.Contains($relative)){ continue }
    $text=Get-Content -Raw -LiteralPath (Join-Path $repoRoot $relative)
    foreach($rule in @(@('in-repo target',$inRepoTarget),@('work writer',$workWriter),@('writer default',$writerParam))){
        if($text -match $rule[1]){ [void]$offenders.Add(($relative + ' [' + $rule[0] + ']')) }
    }
    if($text -match $literalRepo -and $text -notmatch 'DqixTestOutput\.ps1'){ [void]$offenders.Add(($relative + ' [literal repo path without helper]')) }
}
Assert ($offenders.Count -eq 0) ('no gate suite builds an output path inside the repository: ' + ($offenders -join '; '))

# 4. Real generating suite leaves the repository unchanged and removes its external run.
$scratch=New-DqixTestRun 'hygctl'
$before=Get-RepoSnapshot
$pbLog=Join-Path $scratch 'preview-background.log'
$pbErr=Join-Path $scratch 'preview-background.err'
$pb=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',(Join-Path $PSScriptRoot 'Test-DqixPreviewBackground.ps1')) -RedirectStandardOutput $pbLog -RedirectStandardError $pbErr -WindowStyle Hidden -Wait -PassThru
Assert ($pb.ExitCode -eq 0) ('Test-DqixPreviewBackground.ps1 passes in the hygiene run (exit ' + $pb.ExitCode + ')')
$after=Get-RepoSnapshot
$newStatus=@(Compare-Object -ReferenceObject $before -DifferenceObject $after -ErrorAction SilentlyContinue)
Assert ($newStatus.Count -eq 0) ('generating suite leaves repository status unchanged, including ignored files: ' + (($newStatus | Select-Object -First 4 | ForEach-Object { $_.InputObject }) -join ' | '))
$pbRoot=Join-Path $outputRoot 'pb'
$pbRuns=@()
if(Test-Path -LiteralPath $pbRoot){ $pbRuns=@(Get-ChildItem -LiteralPath $pbRoot -Directory -ErrorAction SilentlyContinue) }
Assert ($pbRuns.Count -eq 0) ('preview background run folder is removed after a passed run (left: ' + (($pbRuns | ForEach-Object { $_.Name }) -join ',') + ')')

# 5. Helper cleanup after passed, failed and interrupted runs.
$child=Join-Path $scratch 'child.ps1'
@'
param([string]$Mode,[string]$Helper,[string]$RunFile,[string]$Marker)
$ErrorActionPreference='Stop'
. $Helper
$run=New-DqixTestRun 'hygt'
Set-Content -LiteralPath $RunFile -Value $run -Encoding UTF8
Set-Content -LiteralPath (Join-Path $run 'output.txt') -Value 'generated' -Encoding UTF8
if($Mode -eq 'pass'){ Clear-DqixTestRun -Path $run; exit 0 }
if($Mode -eq 'fail'){ try { throw 'simulated suite failure' } catch { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure } }
Set-Content -LiteralPath $Marker -Value 'ready' -Encoding UTF8
Start-Sleep -Seconds 120
'@ | Set-Content -LiteralPath $child -Encoding UTF8
$tagRoot=Get-DqixTestRoot 'hygt'
function Get-TagRuns([string]$Root){ if(Test-Path -LiteralPath $Root){ return @(Get-ChildItem -LiteralPath $Root -Directory -ErrorAction SilentlyContinue) } return @() }
$runFile=Join-Path $scratch 'pass.run'
$p=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',$child,'-Mode','pass','-Helper',$helper,'-RunFile',$runFile) -WindowStyle Hidden -Wait -PassThru
Assert ($p.ExitCode -eq 0) 'passed child run exits 0'
Assert ((Get-TagRuns $tagRoot).Count -eq 0) 'passed run removes its external run folder'
$runFile=Join-Path $scratch 'fail.run'
$p=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',$child,'-Mode','fail','-Helper',$helper,'-RunFile',$runFile) -RedirectStandardError (Join-Path $scratch 'fail.err') -WindowStyle Hidden -Wait -PassThru
Assert ($p.ExitCode -ne 0) 'failed child run exits non-zero'
Assert ((Get-TagRuns $tagRoot).Count -eq 0) 'failed run removes its external run folder'
$runFile=Join-Path $scratch 'int.run'; $marker=Join-Path $scratch 'int.marker'
$p=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',$child,'-Mode','sleep','-Helper',$helper,'-RunFile',$runFile,'-Marker',$marker) -WindowStyle Hidden -PassThru
$deadline=(Get-Date).AddSeconds(20)
while(!(Test-Path -LiteralPath $marker) -and (Get-Date) -lt $deadline){ Start-Sleep -Milliseconds 100 }
Assert (Test-Path -LiteralPath $marker) 'interrupted child reached its run folder'
$oldRun=(Get-Content -LiteralPath $runFile -Raw).Trim()
& taskkill.exe /PID $p.Id /T /F *> $null
[void]$p.WaitForExit(10000)
Assert (!(Test-DqixPathInsideRepository -Path $oldRun -RepoRoot $repoRoot)) 'interrupted run folder is outside the repository'
Assert (Test-Path -LiteralPath $oldRun) 'killed run leaves its external run folder behind'
$resumed=New-DqixTestRun 'hygt'
Assert (!(Test-Path -LiteralPath $oldRun)) 'next run of the same suite removes the interrupted run folder'
$resumedRuns=@(Get-TagRuns $tagRoot)
Assert ($resumedRuns.Count -eq 1) 'only the new run folder remains after stale cleanup'
Clear-DqixTestRun -Path $resumed
Assert ((Get-TagRuns $tagRoot).Count -eq 0) 'new run folder removes cleanly'
$afterHelper=Get-RepoSnapshot
$helperDiff=@(Compare-Object -ReferenceObject $before -DifferenceObject $afterHelper -ErrorAction SilentlyContinue)
Assert ($helperDiff.Count -eq 0) 'helper lifecycle checks leave repository status unchanged'

# 6. ci/Clear-DqixJobOutput.ps1 on a synthetic checkout.
$clearScript=Join-Path $PSScriptRoot '..\ci\Clear-DqixJobOutput.ps1'
$syn=Join-Path $scratch 'syn-repo'
[void][IO.Directory]::CreateDirectory($syn)
$gitInit=Invoke-Git $syn @('init','-q')
Assert ($gitInit.Code -eq 0) 'synthetic checkout initialized'
[void](Invoke-Git $syn @('config','user.email','hygiene@example.invalid'))
[void](Invoke-Git $syn @('config','user.name','Hygiene Test'))
[void][IO.Directory]::CreateDirectory((Join-Path $syn 'src'))
Set-Content -LiteralPath (Join-Path $syn 'src\keep.txt') -Value 'tracked' -Encoding UTF8
[void](Invoke-Git $syn @('add','src/keep.txt'))
[void](Invoke-Git $syn @('commit','-q','-m','base'))
[void][IO.Directory]::CreateDirectory((Join-Path $syn 'USER_DATA'))
Set-Content -LiteralPath (Join-Path $syn 'USER_DATA\keep.txt') -Value 'user' -Encoding UTF8
foreach($folder in @('TEST_OLD','COVERAGE_TEST_X','TEXTURE_LIBRARY_V2.work','SYMBOL_BUILD_WORK')){ [void][IO.Directory]::CreateDirectory((Join-Path $syn $folder)); Set-Content -LiteralPath (Join-Path $syn ($folder + '\out.txt')) -Value 'generated' -Encoding UTF8 }
$longRelative='scripts\TEST_LONG'
$extendedLong='\\?\' + (Join-Path $syn $longRelative)
[void][IO.Directory]::CreateDirectory($extendedLong)
for($i=0;$i -lt 7;$i++){
    $segment=('d' + $i + '_' + ('x' * 36))
    $extendedLong=$extendedLong + '\' + $segment
    [void][IO.Directory]::CreateDirectory($extendedLong)
}
$longFile=$extendedLong + '\generated-export-file-with-a-long-name.png'
[IO.File]::WriteAllText($longFile,'generated')
$longFull=$longFile.Substring(4)
Assert ($longFull.Substring($syn.Length + 1).Length -gt 260) ('synthetic long generated path is longer than 260 characters (' + ($longFull.Length - $syn.Length - 1) + ')')
$trackedFolder=Join-Path $syn 'TEST_TRACKED'
[void][IO.Directory]::CreateDirectory($trackedFolder)
Set-Content -LiteralPath (Join-Path $trackedFolder 'tracked.txt') -Value 'authored' -Encoding UTF8
[void](Invoke-Git $syn @('add','-f','TEST_TRACKED/tracked.txt'))
$refuse=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',$clearScript,'-RepoRoot',$syn) -RedirectStandardOutput (Join-Path $scratch 'clear-refuse.log') -WindowStyle Hidden -Wait -PassThru
$refuseLog=Get-Content -Raw -LiteralPath (Join-Path $scratch 'clear-refuse.log')
Assert ($refuse.ExitCode -ne 0) 'cleanup fails when a matching folder holds a tracked file'
Assert ($refuseLog -match 'Refusing to remove TEST_TRACKED') 'cleanup names the refused tracked folder'
Assert ((Test-Path -LiteralPath (Join-Path $trackedFolder 'tracked.txt')) -and (Test-Path -LiteralPath (Join-Path $syn 'USER_DATA\keep.txt')) -and (Test-Path -LiteralPath (Join-Path $syn 'src\keep.txt'))) 'cleanup keeps tracked files and user data on refusal'
[void](Invoke-Git $syn @('rm','--cached','-q','TEST_TRACKED/tracked.txt'))
$clean=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',$clearScript,'-RepoRoot',$syn) -RedirectStandardOutput (Join-Path $scratch 'clear-ok.log') -WindowStyle Hidden -Wait -PassThru
$cleanLog=Get-Content -Raw -LiteralPath (Join-Path $scratch 'clear-ok.log')
Assert ($clean.ExitCode -eq 0) ('cleanup passes on generated output folders (exit ' + $clean.ExitCode + ', log: ' + ($cleanLog -replace '\s+',' ').Trim() + ')')
foreach($folder in @('TEST_OLD','COVERAGE_TEST_X','TEXTURE_LIBRARY_V2.work','SYMBOL_BUILD_WORK','TEST_TRACKED','scripts\TEST_LONG')){
    Assert (!(Test-Path -LiteralPath (Join-Path $syn $folder))) ('cleanup removed generated folder ' + $folder)
}
Assert (![IO.Directory]::Exists($extendedLong)) 'cleanup removed the tree that held a path longer than 260 characters'
Assert ((Test-Path -LiteralPath (Join-Path $syn 'USER_DATA\keep.txt')) -and (Test-Path -LiteralPath (Join-Path $syn 'src\keep.txt'))) 'cleanup keeps user data and tracked source'

Clear-DqixTestRun -Path $scratch -Quiet
Write-Output ("PASS: $($checks.Count) test output hygiene checks passed.")
exit 0
