[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$Workspace=(Split-Path -Parent $PSScriptRoot)
$path=Join-Path $PSScriptRoot 'Invoke-DqixModelValidation.ps1'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Validation runner has syntax errors.'}
$frameCode=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.StringConstantExpressionAst] -and $node.Value.Contains('public static class DqixModelFrameChecks')},$true))
if($frameCode.Count -ne 1){throw 'Expected one production foreground-check implementation.'}
Add-Type -TypeDefinition $frameCode[0].Value
foreach($name in @('LocalPath','Hash','CanResume')){
    $function=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name},$true))
    if($function.Count -ne 1){throw "Expected one production function: $name"}
    . ([scriptblock]::Create($function[0].Extent.Text))
}
Add-Type -TypeDefinition 'public static class DqixViewerStartup { public static void NoLinks(string path) { if (System.IO.File.Exists(path) && (System.IO.File.GetAttributes(path) & System.IO.FileAttributes.ReparsePoint) != 0) throw new System.IO.IOException("Reparse point"); } }'
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Passed){
    if(!$Passed){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Name=$Name;Passed=$true})
}
function Reject([string]$Name,[scriptblock]$Action){
    $failed=$false;try{& $Action|Out-Null}catch [Management.Automation.MethodInvocationException]{$failed=$true}
    Assert $Name $failed
}
$pixels=[byte[]]::new(640*480*4)
for($i=0;$i -lt $pixels.Length;$i+=4){$pixels[$i]=42;$pixels[$i+1]=32;$pixels[$i+2]=28;$pixels[$i+3]=255}
Assert 'Exact background is zero foreground, not a successful model frame' ([DqixModelFrameChecks]::Foreground($pixels,640,480,80) -eq 0)
for($i=0;$i -lt 80*640*4;$i+=4){$pixels[$i]=255}
Assert 'Text overlay pixels are excluded from model success' ([DqixModelFrameChecks]::Foreground($pixels,640,480,80) -eq 0)
for($i=80*640*4;$i -lt 80*640*4+100*4;$i+=4){$pixels[$i]=255}
$count=[DqixModelFrameChecks]::Foreground($pixels,640,480,80)
Assert 'Exactly one hundred foreground pixels does not exceed required threshold' ($count -eq 100 -and !($count -gt 100))
$pixels[80*640*4+100*4]=255
$count=[DqixModelFrameChecks]::Foreground($pixels,640,480,80)
Assert 'One hundred and one foreground pixels exceeds required threshold' ($count -eq 101 -and $count -gt 100)
Reject 'Wrong byte count rejects explicitly' {[DqixModelFrameChecks]::Foreground([byte[]]::new(1),640,480,80)}
Reject 'Zero width rejects explicitly' {[DqixModelFrameChecks]::Foreground($pixels,0,480,80)}
Reject 'Negative skip rows reject explicitly' {[DqixModelFrameChecks]::Foreground($pixels,640,480,-1)}
Reject 'Empty capture region rejects explicitly' {[DqixModelFrameChecks]::Foreground($pixels,640,480,480)}
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'mv'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
[IO.Directory]::CreateDirectory($run)|Out-Null
$frame=Join-Path $run 'fixture-frame.bin'
[IO.File]::WriteAllBytes($frame,[byte[]]@(1,2,3,4))
$dependency=Join-Path $run 'fixture-canonical.bin'
[IO.File]::WriteAllBytes($dependency,[byte[]]@(1,2,3,4))
$prior=[pscustomobject]@{SchemaVersion=2;InputKey='exact';Complete=$true;Dependencies=@([pscustomobject]@{Path=$dependency;SHA256=(Hash $dependency)});FramePath=$frame;FrameSHA256=(Hash $frame);ActualOffscreenRendered=$true}
Assert 'Exact complete receipt with hash-matching frame is reusable' (CanResume $prior 'exact' $frame)
Assert 'Changed fingerprint invalidates receipt' (!(CanResume $prior 'changed' $frame))
$prior.Complete=$false
Assert 'Incomplete receipt is not reusable' (!(CanResume $prior 'exact' $frame))
$prior.Complete=$true;$prior.SchemaVersion=3
Assert 'Unknown receipt schema is not reused' (!(CanResume $prior 'exact' $frame))
$prior.SchemaVersion=2
Assert 'Frame cannot be redirected to another path' (!(CanResume $prior 'exact' (Join-Path $run 'different.bin')))
[IO.File]::WriteAllBytes($dependency,[byte[]]@(4,3,2,1))
Assert 'Changed canonical texture dependency invalidates receipt' (!(CanResume $prior 'exact' $frame))
[IO.File]::WriteAllBytes($dependency,[byte[]]@(1,2,3,4))
Remove-Item -LiteralPath $dependency
Assert 'Missing canonical texture dependency invalidates receipt' (!(CanResume $prior 'exact' $frame))
[IO.File]::WriteAllBytes($dependency,[byte[]]@(1,2,3,4))
[IO.File]::WriteAllBytes($frame,[byte[]]@(4,3,2,1))
Assert 'Modified captured pixels invalidate receipt' (!(CanResume $prior 'exact' $frame))
Remove-Item -LiteralPath $frame
Assert 'Missing captured frame invalidates receipt' (!(CanResume $prior 'exact' $frame))
$prior.FramePath='';$prior.FrameSHA256=''
Assert 'Rendered success without a frame is not reused' (!(CanResume $prior 'exact' $frame))
$prior.ActualOffscreenRendered=$false
Assert 'Explicit completed failure can resume without claiming rendering' (CanResume $prior 'exact' $frame)
Remove-Item -LiteralPath $dependency
[pscustomobject]@{Status='passed';Checks=$checks.Count;Tests=$checks;RunnerSHA256=(Hash $path);Qualification='Exact production frame-threshold and resume logic; NoLinks stub checks fixture file only, not a production path-guard certification.'}|
    ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $run 'completion.json') -Encoding UTF8
Write-Output "PASS: $($checks.Count) checks. Receipt: $(Join-Path $run 'completion.json')"
Clear-DqixTestRun -Path $run -Quiet
