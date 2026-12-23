[CmdletBinding()]
param([string]$ArtifactDirectory)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$ArtifactDirectory){$ArtifactDirectory=Get-DqixTestRoot 'ga';$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing
. "$PSScriptRoot\DqixGraphicsAdmission.ps1"
$run=Join-Path $ArtifactDirectory ('admission_'+[Guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $ArtifactDirectory -Quiet}; throw $failure }
[IO.Directory]::CreateDirectory($run)|Out-Null
$tests=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $tests.Add(@{Test=$Name;Passed=$true})
}
function Reject([string]$Name,[scriptblock]$Action,[string]$Reason){
    $failed=$false
    try{& $Action|Out-Null}catch{$failed=$_.Exception.ToString() -like "*$Reason*"}
    Assert $Name $failed
}
$tiles=[DqixGraphics+Tiles]::new()
$tiles.Width=3;$tiles.Height=1;$tiles.Count=3;$tiles.Bits=4
$tiles.Pixels=New-Object byte[] 96
for($i=0;$i -lt 64;$i++){$tiles.Pixels[$i]=0x11}
$screen=[DqixGraphics+Screen]::new()
$screen.Width=2;$screen.Height=1;$screen.Entries=[uint16[]]@(0,0x1001)
$banks=[DqixGraphics]::ResolveTileBanks($tiles,[DqixGraphics+Screen[]]@($screen))
Assert 'Different native tiles retain their genuinely referenced banks' (($banks -join ',') -eq '0,1,-1')
$colors=New-Object uint16[] 32
$colors[1]=31;$colors[17]=0x3e0
$bitmap=[DqixGraphics]::RenderTiles($tiles,$colors,$banks)
try{
    Assert 'Per-tile bank rendering preserves native sheet geometry' ($bitmap.Width -eq 24 -and $bitmap.Height -eq 8)
    Assert 'Bank zero tile is red' ($bitmap.GetPixel(0,0).R -eq 255 -and $bitmap.GetPixel(0,0).G -eq 0)
    Assert 'Bank one tile is green' ($bitmap.GetPixel(8,0).G -eq 255 -and $bitmap.GetPixel(8,0).R -eq 0)
    Assert 'Unreferenced zero tile has transparent black RGBA without a guessed palette' ($bitmap.GetPixel(16,0).ToArgb() -eq 0)
}finally{$bitmap.Dispose()}
$conflict=[DqixGraphics+Screen]::new();$conflict.Entries=[uint16[]]@(1)
Reject 'Conflicting genuine banks remain blockers' {[DqixGraphics]::ResolveTileBanks($tiles,[DqixGraphics+Screen[]]@($screen,$conflict))} 'multiple genuine'
$tiles.Pixels[64]=1
Reject 'Unreferenced colored tile cannot borrow a bank' {[DqixGraphics]::ResolveTileBanks($tiles,[DqixGraphics+Screen[]]@($screen))} 'Unreferenced nontransparent'
Reject 'Forged transparent sentinel cannot hide colored pixels' {[DqixGraphics]::RenderTiles($tiles,$colors,$banks)} 'must be transparent'
$tiles.Pixels[64]=0
Reject 'Missing referenced palette bank is rejected' {[DqixGraphics]::RenderTiles($tiles,[uint16[]]@(0)*16,$banks)} 'exceeds available'
Reject 'Bank-map length mismatch is rejected' {[DqixGraphics]::RenderTiles($tiles,$colors,[int[]]@(0))} 'length mismatch'
$tiles.DisplayDimensions=$true
Reject 'Inferred geometry cannot become native palette evidence' {[DqixGraphics]::ResolveTileBanks($tiles,[DqixGraphics+Screen[]]@($screen))} 'geometry'
$tiles.DisplayDimensions=$false
$screen.Entries=[uint16[]]@(3)
Reject 'Out-of-range native tile references fail' {[DqixGraphics]::ResolveTileBanks($tiles,[DqixGraphics+Screen[]]@($screen))} 'absent native'
[IO.File]::WriteAllText("$run\runtime.bin",'synthetic runtime proof')
[IO.File]::WriteAllText("$run\source.bin",'synthetic sprite source')
$approval=@{Source='data\menu\test.gp2 > test_en.spr';SourceSHA256=(Get-FileHash "$run\source.bin").Hash;PixelOrder='row-major';Evidence='synthetic bounded runtime/source proof'}
$evidence=@{SchemaVersion=1;RuntimeResources=@(@{RelativePath='runtime.bin';SHA256=(Get-FileHash "$run\runtime.bin").Hash});Approvals=@($approval)}
$evidence|ConvertTo-Json -Depth 5|Set-Content "$run\evidence.json" -Encoding UTF8
$approved=Read-DqixSpriteLayoutEvidence "$run\evidence.json" $run $true
Assert 'Exact source with verified bytes receives its reviewed layout' ($null -ne (Get-DqixSpriteLayoutApproval $approved $approval.Source "$run\source.bin"))
Assert 'An unrelated source cannot inherit a wide-layout approval' ($null -eq (Get-DqixSpriteLayoutApproval $approved 'data\menu\unknown.spr' "$run\source.bin"))
[IO.File]::AppendAllText("$run\source.bin",'changed')
Reject 'Changed sprite bytes invalidate the approval' {Get-DqixSpriteLayoutApproval $approved $approval.Source "$run\source.bin"} 'source bytes changed'
[IO.File]::AppendAllText("$run\runtime.bin",'changed')
Reject 'Changed runtime bytes invalidate all route evidence' {Read-DqixSpriteLayoutEvidence "$run\evidence.json" $run $true} 'runtime evidence changed'
Reject 'Explicit missing route evidence is not silently ignored' {Read-DqixSpriteLayoutEvidence "$run\missing.json" $run $true} 'missing'
$tests|ConvertTo-Json -Depth 4|Set-Content "$run\assertions.json" -Encoding UTF8
Write-Host "$($tests.Count) graphics-admission assertions passed. Artifacts: $run"
if($ownTestRoot){Clear-DqixTestRun -Path $ArtifactDirectory -Quiet}
