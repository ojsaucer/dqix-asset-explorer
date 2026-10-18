[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixValidationProcess.ps1"
$run=Join-Path $env:TEMP ('opencode\dqix-process-tests-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Fixture([string]$Name,[string]$Code){$file=Join-Path $run ($Name+'.ps1');[IO.File]::WriteAllText($file,$Code);return $file}
$ok=Fixture 'ok' 'Write-Output "completed"; exit 0'
$result=Invoke-DqixValidationProcess ('-NoProfile -File "'+$ok+'"') (Join-Path $run 'ok') 30000
Assert ($null -ne $result.ExitCode -and $result.ExitCode -eq 0) 'Successful child lost its exit code.'
Assert ([IO.File]::ReadAllText((Join-Path $run 'ok.stdout')).Contains('completed')) 'Successful stdout missing.'
$bad=Fixture 'bad' '[Console]::Error.WriteLine("intentional"); exit 7'
$result=Invoke-DqixValidationProcess ('-NoProfile -File "'+$bad+'"') (Join-Path $run 'bad') 30000
Assert ($result.ExitCode -eq 7) 'Nonzero child lost its exit code.'
Assert ([IO.File]::ReadAllText((Join-Path $run 'bad.stderr')).Contains('intentional')) 'Error stream missing.'
$large=Fixture 'large' 'for($i=0;$i -lt 2000;$i++){[Console]::Out.WriteLine("out-"+$i+("x"*100));[Console]::Error.WriteLine("err-"+$i+("y"*100))};exit 0'
$result=Invoke-DqixValidationProcess ('-NoProfile -File "'+$large+'"') (Join-Path $run 'large') 30000
Assert ($result.ExitCode -eq 0) 'Concurrent large-stream child failed.'
Assert ([IO.File]::ReadAllText((Join-Path $run 'large.stdout')).Contains('out-1999')) 'Large stdout was truncated.'
Assert ([IO.File]::ReadAllText((Join-Path $run 'large.stderr')).Contains('err-1999')) 'Large stderr was truncated.'
$sleep=Fixture 'sleep' 'Start-Sleep -Seconds 30'
$message='';try{Invoke-DqixValidationProcess ('-NoProfile -File "'+$sleep+'"') (Join-Path $run 'sleep') 1000|Out-Null}catch{$message=$_.Exception.Message}
Assert ($message -match 'timed out') 'Timeout did not fail the child.'
Write-Output "PASS: $checks validation process/stream checks. Synthetic fixtures retained: $run"
