param([string]$OutputDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$OutputDirectory){$OutputDirectory=New-DqixTestRun 'cb' -PathOnly;$ownTestRoot=$true}
$root=[IO.Path]::GetFullPath($OutputDirectory)
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $root -Quiet}; throw $failure }
if(Test-Path -LiteralPath $root){throw 'Test output must be fresh.'}
foreach($name in @('manifests','originals','images')){[IO.Directory]::CreateDirectory((Join-Path $root $name))|Out-Null}
[IO.File]::WriteAllText((Join-Path $root 'originals\source.bin'),'original')
[IO.File]::WriteAllText((Join-Path $root 'images\texture.png'),'baseline bytes; image decoding is tested by the cohort pipeline')
[pscustomobject]@{AssetId='a';Path='..\images\texture.png';PixelHash=('1'*64)}|Export-Csv -LiteralPath (Join-Path $root 'manifests\assets.csv') -NoTypeInformation
$script:checks=0
function Assert([bool]$Value,[string]$Message){if(!$Value){throw $Message};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){
    $caught=$false
    try{& $Action|Out-Null}catch{if($_.Exception.Message -notmatch $Pattern){throw};$caught=$true}
    Assert $caught "Expected rejection: $Pattern"
}
$capture=@{ManifestDirectory=(Join-Path $root 'manifests');OriginalDirectory=(Join-Path $root 'originals');OutputDirectory=(Join-Path $root 'baseline')}
$result=& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" @capture
Assert ($result.Files -eq 3 -and $result.CanonicalPNGFiles -eq 1 -and $result.OriginalFiles -eq 1) 'Capture counts.'
$verified=& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" -BaselineDirectory $capture.OutputDirectory
Assert ($verified.Status -eq 'verified') 'Unchanged baseline verifies.'
Reject {& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" @capture} 'fresh'
[IO.File]::WriteAllText((Join-Path $root 'images\texture.png'),'changed')
Reject {& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" -BaselineDirectory $capture.OutputDirectory} 'bytes changed'
[IO.File]::WriteAllText((Join-Path $root 'images\texture.png'),'baseline bytes; image decoding is tested by the cohort pipeline')
[IO.File]::WriteAllText((Join-Path $root 'originals\added.bin'),'extra')
Reject {& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" -BaselineDirectory $capture.OutputDirectory} 'set changed'
Remove-Item -LiteralPath (Join-Path $root 'originals\added.bin')
Remove-Item -LiteralPath (Join-Path $root 'originals\source.bin')
Reject {& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" -BaselineDirectory $capture.OutputDirectory} 'disappeared'
[IO.File]::WriteAllText((Join-Path $root 'originals\source.bin'),'original')
[IO.File]::AppendAllText((Join-Path $capture.OutputDirectory 'files.csv'),'tamper')
Reject {& "$PSScriptRoot\Snapshot-DqixCoverageBaseline.ps1" -BaselineDirectory $capture.OutputDirectory} 'records changed'
$report=[pscustomobject]@{Status='passed';Assertions=$script:checks;Output=$root}
$report|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $root 'test-report.json') -Encoding UTF8
$report
if($ownTestRoot){Clear-DqixTestRun -Path $root -Quiet}
