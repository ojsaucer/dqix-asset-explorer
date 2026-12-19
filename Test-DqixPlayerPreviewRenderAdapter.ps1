[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$files=@('DqixViewerStartup.cs','DqixRow.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixEquipmentInventoryModel.cs','DqixPlayerPreview.cs','DqixPlayerPreviewSession.cs','DqixPlayerPreviewRenderAdapter.cs')|%{$(if (Test-Path -LiteralPath (Join-Path $root $_) -PathType Leaf) { Join-Path $root $_ } else { Join-Path $root ('src\DqixDesktop\' + $_) })}
$stub=Join-Path $env:TEMP ('DqixModelResourcesStub-'+[Guid]::NewGuid().ToString('N')+'.cs')
'public class DqixTextureEvidence { public class Texture { public int Width,Height,OriginalWidth,OriginalHeight,Params; } } public class DqixModelResources { public class Addressing { public bool TransformResolved; public int Width,Height,Flags; public double ScaleX,ScaleY,TranslateX,TranslateY,Rotation,UMultiplier,VMultiplier,UOffset,VOffset; } public static void ResolveTextureTransform(Addressing a, DqixTextureEvidence.Texture t) { } public static string Hash(string p, System.Threading.CancellationToken t) { return ""; } }'|Set-Content $stub -Encoding ASCII
try { Add-Type -Path ($files+$stub) -ReferencedAssemblies @('System.Drawing','System.Core','System.Xml','System.Xml.Linq','WindowsBase','PresentationCore') } finally { Remove-Item $stub -Force -ErrorAction SilentlyContinue }
$mesh=[DqixModelMesh]::new();$part=[DqixModelPart]::new()
$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(-1,0,0));$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(1,0,0));$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,1,0));$part.Indices.AddRange([int[]](0,1,2));$mesh.Parts.Add($part)
$input=[DqixPlayerPreviewRenderPart]::new();$input.PartId='synthetic';$input.Mesh=$mesh;$input.Binding=[DqixPlayerPreviewPartBinding]::new()
$inputs=[Collections.Generic.List[DqixPlayerPreviewRenderPart]]::new();$inputs.Add($input)
$bmp=[DqixPlayerPreviewRenderAdapter]::RenderRestPose($inputs,[DqixPlayerPreviewCamera]::new(),64,64,[Threading.CancellationToken]::None)
if($null -eq $bmp -or $bmp.Width -ne 64 -or $bmp.Height -ne 64){throw 'render adapter did not return requested frame'}
$bmp.Dispose();Write-Host 'Player preview render adapter test passed.'
