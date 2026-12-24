[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$files=@('DqixViewerStartup.cs','DqixRow.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixEquipmentInventoryModel.cs','DqixPlayerPreview.cs','DqixPlayerPreviewSession.cs','DqixPlayerPreviewRenderAdapter.cs')|%{$(if (Test-Path -LiteralPath (Join-Path $root $_) -PathType Leaf) { Join-Path $root $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $_) } ) })}
$stub=Join-Path $env:TEMP ('DqixModelResourcesStub-'+[Guid]::NewGuid().ToString('N')+'.cs')
'public class DqixTextureEvidence { public class Texture { public int Width,Height,OriginalWidth,OriginalHeight,Params; } } public class DqixModelResources { public class Addressing { public bool TransformResolved; public int Width,Height,Flags; public double ScaleX,ScaleY,TranslateX,TranslateY,Rotation,UMultiplier,VMultiplier,UOffset,VOffset; } public static void ResolveTextureTransform(Addressing a, DqixTextureEvidence.Texture t) { } public static string Hash(string p, System.Threading.CancellationToken t) { return ""; } }'|Set-Content $stub -Encoding ASCII
try { Add-Type -Path ($files+$stub) -ReferencedAssemblies @('System.Drawing','System.Core','System.Xml','System.Xml.Linq','WindowsBase','PresentationCore') } finally { Remove-Item $stub -Force -ErrorAction SilentlyContinue }
$mesh=[DqixModelMesh]::new();$part=[DqixModelPart]::new()
$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(-1,0,0));$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(1,0,0));$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,1,0));$part.Indices.AddRange([int[]](0,1,2));$mesh.Parts.Add($part)
$input=[DqixPlayerPreviewRenderPart]::new();$input.PartId='synthetic';$input.Mesh=$mesh;$input.Binding=[DqixPlayerPreviewPartBinding]::new()
$inputs=[Collections.Generic.List[DqixPlayerPreviewRenderPart]]::new();$inputs.Add($input)
$bmp=[DqixPlayerPreviewRenderAdapter]::RenderRestPose($inputs,[DqixPlayerPreviewCamera]::new(),64,64,[Threading.CancellationToken]::None)
if($null -eq $bmp -or $bmp.Width -ne 64 -or $bmp.Height -ne 64){throw 'render adapter did not return requested frame'}
$bmp.Dispose()
function RenderInput([DqixModelPart]$Part){
    $m=[DqixModelMesh]::new();$m.Parts.Add($Part)
    $inp=[DqixPlayerPreviewRenderPart]::new();$inp.PartId='synthetic';$inp.Mesh=$m;$inp.Binding=[DqixPlayerPreviewPartBinding]::new()
    $list=[Collections.Generic.List[DqixPlayerPreviewRenderPart]]::new();$list.Add($inp)
    return [DqixPlayerPreviewRenderAdapter]::RenderRestPose($list,[DqixPlayerPreviewCamera]::new(),64,64,[Threading.CancellationToken]::None)
}
function ForegroundCount($Bitmap){
    $count=0
    for($y=0;$y -lt $Bitmap.Height;$y++){for($x=0;$x -lt $Bitmap.Width;$x++){ $p=$Bitmap.GetPixel($x,$y); if($p.R -ne 28 -or $p.G -ne 32 -or $p.B -ne 42){$count++} }}
    return $count
}
function Assert([string]$Name,[bool]$Ok){ if(-not $Ok){throw ('FAIL: '+$Name)}; Write-Host ('PASS: '+$Name) }
$backPart=[DqixModelPart]::new();$backPart.MaterialIndex=0;$backPart.MaterialName='back';$backPart.HasFlatColor=$true;$backPart.FlatR=200;$backPart.FlatG=40;$backPart.FlatB=40
foreach($q in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$backPart.Positions.Add($q)}
foreach($i in @(0,2,1)){$backPart.Indices.Add($i)}
$backPart.DoubleSided=$false
$single=RenderInput $backPart
$singleCount=ForegroundCount $single
Assert 'Single-sided back-facing part alone renders two-sided instead of vanishing in player preview' ($singleCount -gt 100)
$single.Dispose()
$backPart.DoubleSided=$true
$double=RenderInput $backPart
$doubleCount=ForegroundCount $double
Assert 'Double-sided back-facing part keeps both faces in player preview' ($doubleCount -gt 100)
$double.Dispose()
$alphaPart=[DqixModelPart]::new();$alphaPart.MaterialIndex=0;$alphaPart.MaterialName='alpha';$alphaPart.HasFlatColor=$true;$alphaPart.FlatR=0;$alphaPart.FlatG=0;$alphaPart.FlatB=255;$alphaPart.NativeAlpha=16;$alphaPart.HasAlpha=$true
foreach($q in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$alphaPart.Positions.Add($q)}
foreach($i in @(0,1,2)){$alphaPart.Indices.Add($i)}
$alphaBmp=RenderInput $alphaPart
$center=$alphaBmp.GetPixel(32,32)
Assert 'Player preview clone keeps NativeAlpha opacity with alpha evidence' ($center.B -lt 200 -and $center.B -gt 80 -and $center.R -gt 0)
$alphaBmp.Dispose()
$zeroPart=[DqixModelPart]::new();$zeroPart.MaterialIndex=0;$zeroPart.MaterialName='zero';$zeroPart.HasFlatColor=$true;$zeroPart.FlatR=0;$zeroPart.FlatG=0;$zeroPart.FlatB=255;$zeroPart.NativeAlpha=0
foreach($q in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$zeroPart.Positions.Add($q)}
foreach($i in @(0,1,2)){$zeroPart.Indices.Add($i)}
$zeroBmp=RenderInput $zeroPart
$zeroCenter=$zeroBmp.GetPixel(32,32)
Assert 'Player preview hides a NativeAlpha 0 part instead of drawing it opaque' ($zeroCenter.B -eq 42 -and $zeroCenter.G -eq 32 -and $zeroCenter.R -eq 28 -and (ForegroundCount $zeroBmp) -eq 0)
$zeroBmp.Dispose()
Write-Host 'Player preview render adapter test passed.'
