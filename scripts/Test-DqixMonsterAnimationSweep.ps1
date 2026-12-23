[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repoRoot=(Split-Path -Parent $PSScriptRoot)
. "$PSScriptRoot\DqixTestOutput.ps1"
$OutputDirectory=New-DqixTestRun 'masweep'
$workspace=$OutputDirectory
trap { $failure=$_; Clear-DqixTestRun -Path $OutputDirectory -Quiet; throw $failure }
foreach($name in @('','items','frames')){[void][IO.Directory]::CreateDirectory((Join-Path $OutputDirectory $name))}
$tokens=$null;$parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Invoke-DqixMonsterAnimationSweep.ps1'),[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count){throw ($parseErrors|Out-String)}
foreach($name in @('Local','Writable','Hash','TextHash','Json','ReadJson','Message','Category','SaveItem','ValidItem','PriorItem','Total','Summarize')){
    $node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true)
    if(!$node){throw "Missing sweep helper: $name"}
    . ([scriptblock]::Create($node.Extent.Text))
}
$checks=[Collections.Generic.List[object]]::new()
function Assert($name,[bool]$ok){$checks.Add([pscustomobject]@{Name=$name;Passed=$ok});if(!$ok){throw "FAIL: $name"}}
function Reject($name,[scriptblock]$action,$pattern){
    $message='';try{& $action|Out-Null}catch{$message=Message $_.Exception}
    Assert ($name+' ['+$message+']') ($message -match $pattern)
}
$wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
Add-Type -Path (Join-Path $repoRoot 'src\DqixDesktop\Tests\Test-DqixMonsterSweepChecks.cs') -ReferencedAssemblies @('System.Core',(Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'))
$positions=[Collections.Generic.List[Windows.Media.Media3D.Point3D]]::new()
foreach($point in @(@(0,0,0),@(1,0,0),@(0,1,0),@(999,999,999))){$positions.Add([Windows.Media.Media3D.Point3D]::new($point[0],$point[1],$point[2]))}
$indices=[Collections.Generic.List[int]]::new();foreach($i in @(0,1,2)){$indices.Add($i)}
$geometry=[DqixMonsterSweepChecks]::new([Collections.Generic.IList[Windows.Media.Media3D.Point3D][]]@(,$positions),[Collections.Generic.IList[int][]]@(,$indices))
$none=[Threading.CancellationToken]::None
$m=$geometry.Measure($none)
Assert 'Only referenced vertices affect sweep bounds' ($m.ReferencedVertices -eq 3 -and $m.Bounds.SizeX -eq 1 -and $m.Bounds.SizeZ -eq 0)
Assert 'Rest measurement is neutral' ($m.RestDisplacement -eq 0 -and $m.ClipDisplacement -eq 0 -and [Math]::Abs($m.ExtentRatio-1) -lt 1e-12)
$geometry.BeginClip();$positions[1]=[Windows.Media.Media3D.Point3D]::new(2,0,0);$m=$geometry.Measure($none)
Assert 'Motion and rest displacement are measured independently' ($m.RestDisplacement -eq 1 -and $m.ClipDisplacement -eq 1)
$geometry.BeginClip();$m=$geometry.Measure($none)
Assert 'A still non-rest clip is not falsely called motion' ($m.RestDisplacement -eq 1 -and $m.ClipDisplacement -eq 0)
$positions[2]=[Windows.Media.Media3D.Point3D]::new([double]::NaN,1,0)
Reject 'Nonfinite sampled poses fail explicitly' {$geometry.Measure($none)} 'Nonfinite'
$positions[2]=[Windows.Media.Media3D.Point3D]::new(0,1,0)
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject 'Geometry measurement observes cancellation' {$geometry.Measure($cancel.Token)} 'cancel'}finally{$cancel.Dispose()}
Reject 'Frame resolution is fixed and bounded' {[DqixMonsterSweepChecks]::Foreground([byte[]]::new(4))} '256x192'
$pixels=[byte[]]::new(256*192*4)
for($i=0;$i -lt $pixels.Length;$i+=4){$pixels[$i]=42;$pixels[$i+1]=32;$pixels[$i+2]=28;$pixels[$i+3]=255}
$emptyHash=[DqixMonsterSweepChecks]::PixelHash($pixels)
Assert 'Background is not counted as geometry' ([DqixMonsterSweepChecks]::Foreground($pixels) -eq 0)
$pixels[0]=43
Assert 'Pixel changes have precise foreground and hash evidence' ([DqixMonsterSweepChecks]::Foreground($pixels) -eq 1 -and [DqixMonsterSweepChecks]::PixelHash($pixels) -cne $emptyHash)
$profileKey='a'*64;$InvocationId=[guid]::NewGuid().ToString('N');$RetryFailures=$false;$clock=[Diagnostics.Stopwatch]::StartNew()
$source=Join-Path $OutputDirectory 'source.bin';$frame=Join-Path $OutputDirectory 'frames\fixture.png'
[IO.File]::WriteAllBytes($source,[byte[]]@(1,2,3));[IO.File]::WriteAllBytes($frame,[byte[]]@(4,5,6))
$id='b'*64
$row=[pscustomobject]@{SchemaVersion=1;ContextId=$id;Source='fixture.mon';ProfileKey=$profileKey;InvocationId=$InvocationId;Complete=$true;Status='passed';FailureClass='';Error='';SourceVerified=$true;
    AttachedClips=3;ParsedClips=3;SampledClips=3;RenderedClips=3;FailedClips=0;ReviewClips=0;TexturedParts=1;Parts=1;RestForeground=200;ElapsedSeconds=1;
    Dependencies=@([pscustomobject]@{Path=$source;SHA256=(Hash $source)});Artifacts=@([pscustomobject]@{Path='frames\fixture.png';SHA256=(Hash $frame)});Clips=@()}
SaveItem $row
Assert 'Complete source-bound receipts resume' ($null -ne (PriorItem $id))
[IO.File]::WriteAllBytes($source,[byte[]]@(1,2,4))
Assert 'Source edits invalidate resume' ($null -eq (PriorItem $id))
[IO.File]::WriteAllBytes($source,[byte[]]@(1,2,3))
[IO.File]::WriteAllBytes($frame,[byte[]]@(4,5,7))
Assert 'Frame edits invalidate resume' ($null -eq (PriorItem $id))
[IO.File]::WriteAllBytes($frame,[byte[]]@(4,5,6))
$receipt=Join-Path $OutputDirectory ('items\'+$id+'.json');[IO.File]::AppendAllText($receipt,' ')
Assert 'Edited receipt JSON is not silently trusted' ($null -eq (PriorItem $id))
SaveItem $row;$row.ProfileKey='c'*64;SaveItem $row
Assert 'Changed code or sampling profile invalidates resume' ($null -eq (PriorItem $id))
$row.ProfileKey=$profileKey;$row.Complete=$false;SaveItem $row
Assert 'Interrupted item is retried rather than reported complete' ($null -eq (PriorItem $id))
$row.Complete=$true;$row.Status='failed';$row.InvocationId=[guid]::NewGuid().ToString('N');SaveItem $row;$RetryFailures=$true
Assert 'Failure retries are explicit and per invocation' ($null -eq (PriorItem $id))
$row.InvocationId=$InvocationId;SaveItem $row
Assert 'A repeated failure is attempted only once per invocation' ($null -ne (PriorItem $id))
$RetryFailures=$false;$row.Status='passed';SaveItem $row
@([pscustomobject]@{ContextId=$id;Source='fixture.mon';AttachedClips=3})|Export-Csv (Join-Path $OutputDirectory 'targets.csv') -NoTypeInformation
$summary=Summarize 'complete'
Assert 'Aggregate reports count validated receipts' ($summary.ModelsCompleted -eq 1 -and $summary.ClipsSampled -eq 3)
[IO.File]::AppendAllText($receipt,' ');$summary=Summarize 'bounded-incomplete'
Assert 'Aggregate reports do not count stale receipts as complete' ($summary.ModelsCompleted -eq 0 -and $summary.ModelsRemaining -eq 1)
Reject 'Protected inputs cannot be used as sweep output' {Writable 'UNPACKED\sweep'} 'Protected'
Reject 'Workspace escapes are rejected' {Local '..\outside'} 'escapes'
Assert 'Parser limits remain distinct from bad poses' ((Category 'DAE exceeds eight MB.' 'load') -ceq 'conversion-or-parser-limit')
Assert 'Timeouts remain distinct from unsupported geometry' ((Category 'Model time budget exceeded.' 'load') -ceq 'budget-exceeded')
$checks|Export-Csv (Join-Path $OutputDirectory 'checks.csv') -NoTypeInformation
Write-Output "PASS: $($checks.Count) sweep checks. Output: $OutputDirectory"
Clear-DqixTestRun -Path $OutputDirectory -Quiet
