[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$NativeDirectory,
    [Parameter(Mandatory = $true)][string]$ApiculaDirectory,
    [Parameter(Mandatory = $true)][string]$OutputJson,
    [string]$ProbePng = 'i0007205.png'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public sealed class DqixCapturePixelDiff { public bool Equal; public int Different; public string First; }
public static class DqixCapturePixelCompare {
 static int C(byte[] p,int i){return p[i] | (p[i+1]<<8) | (p[i+2]<<16) | (p[i+3]<<24);}
 public static DqixCapturePixelDiff Compare(string ap,string np,int maxSamples){using(Bitmap a=new Bitmap(ap))using(Bitmap n=new Bitmap(np)){if(a.Width!=n.Width||a.Height!=n.Height)return new DqixCapturePixelDiff{Equal=false,Different=-1,First="dimension mismatch"};Rectangle r=new Rectangle(0,0,a.Width,a.Height);BitmapData ad=a.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);BitmapData nd=n.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);int d=0;string first="";try{byte[] ab=new byte[a.Width*4],nb=new byte[n.Width*4];for(int y=0;y<a.Height;y++){Marshal.Copy(IntPtr.Add(ad.Scan0,y*ad.Stride),ab,0,ab.Length);Marshal.Copy(IntPtr.Add(nd.Scan0,y*nd.Stride),nb,0,nb.Length);for(int x=0;x<a.Width;x++){int i=x*4;if(ab[i]!=nb[i]||ab[i+1]!=nb[i+1]||ab[i+2]!=nb[i+2]||ab[i+3]!=nb[i+3]){d++;if(d<=maxSamples){if(first.Length>0)first+="; ";first+=x+","+y+" apicula=#"+C(ab,i).ToString("X8")+" native=#"+C(nb,i).ToString("X8");}}}}}finally{a.UnlockBits(ad);n.UnlockBits(nd);}return new DqixCapturePixelDiff{Equal=d==0,Different=d,First=first};}}
}
'@
function Get-Index([string]$Directory) {
    $index = @{}
    foreach ($row in (Import-Csv -LiteralPath (Join-Path $Directory 'candidates.csv'))) {
        $name = [IO.Path]::GetFileName([string]$row.ImagePath)
        $row | Add-Member -NotePropertyName PngName -NotePropertyValue $name
        $index[$name] = $row
    }
    return $index
}
function Get-Key($Row) { return ([string]$Row.Source)+"`n"+([string]$Row.SourceTexture)+"`n"+([string]$Row.Palette)+"`n"+([string]$Row.Kind)+"`n"+([string]$Row.OriginalId) }
$nativeDirectory=[IO.Path]::GetFullPath($NativeDirectory);$apiculaDirectory=[IO.Path]::GetFullPath($ApiculaDirectory);$OutputJson=[IO.Path]::GetFullPath($OutputJson)
$native=Get-Index $nativeDirectory;$apicula=Get-Index $apiculaDirectory
$nativeNames=@(Get-ChildItem -LiteralPath (Join-Path $nativeDirectory 'images') -File -Filter '*.png'|Select-Object -ExpandProperty Name|Sort-Object)
$apiculaNames=@(Get-ChildItem -LiteralPath (Join-Path $apiculaDirectory 'images') -File -Filter '*.png'|Select-Object -ExpandProperty Name|Sort-Object)
$nativeNameSet=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal);foreach($name in $nativeNames){$null=$nativeNameSet.Add($name)}
$apiculaNameSet=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal);foreach($name in $apiculaNames){$null=$apiculaNameSet.Add($name)}
$common=@($apiculaNames|Where-Object {$native.ContainsKey($_)});$sameAtName=0;$differentAtName=0;$firstDiff=$null;$nameExamples=New-Object 'System.Collections.Generic.List[object]'
foreach($name in $common){$a=$apicula[$name];$n=$native[$name];if((Get-Key $a)-ceq(Get-Key $n)){$sameAtName++}else{$differentAtName++;if($null -eq $firstDiff){$firstDiff=$name};if($nameExamples.Count -lt 12){$nameExamples.Add([ordered]@{png=$name;apicula=[ordered]@{source=$a.Source;texture=$a.SourceTexture;palette=$a.Palette;kind=$a.Kind;originalId=$a.OriginalId};native=[ordered]@{source=$n.Source;texture=$n.SourceTexture;palette=$n.Palette;kind=$n.Kind;originalId=$n.OriginalId}})}}}
$nativeOnlyNames=@(foreach($name in $nativeNames){if(!$apiculaNameSet.Contains($name)){$name}})
$apiculaOnlyNames=@(foreach($name in $apiculaNames){if(!$nativeNameSet.Contains($name)){$name}})
$nativeOnlyRows=@($nativeOnlyNames|ForEach-Object{$r=$native[$_];[ordered]@{png=$_;source=$r.Source;texture=$r.SourceTexture;palette=$r.Palette;kind=$r.Kind;originalId=$r.OriginalId;evidence=$r.Evidence;bindings=$r.Bindings}})
$apiculaOnlyRows=@($apiculaOnlyNames|ForEach-Object{$r=$apicula[$_];[ordered]@{png=$_;source=$r.Source;texture=$r.SourceTexture;palette=$r.Palette;kind=$r.Kind;originalId=$r.OriginalId;evidence=$r.Evidence;bindings=$r.Bindings}})
$nativeKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal);$nativeByKey=@{};foreach($r in $native.Values){$k=Get-Key $r;$null=$nativeKeys.Add($k);if(!$nativeByKey.ContainsKey($k)){$nativeByKey[$k]=$r}}
$apiculaKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal);$apiculaByKey=@{};foreach($r in $apicula.Values){$k=Get-Key $r;$null=$apiculaKeys.Add($k);if(!$apiculaByKey.ContainsKey($k)){$apiculaByKey[$k]=$r}}
$nativeOnlyKeys=@($nativeKeys|Where-Object {!$apiculaKeys.Contains($_)});$apiculaOnlyKeys=@($apiculaKeys|Where-Object {!$nativeKeys.Contains($_)});$nativeOnlySemanticRows=@(foreach($key in $nativeOnlyKeys){$r=$nativeByKey[$key];[ordered]@{source=$r.Source;texture=$r.SourceTexture;palette=$r.Palette;kind=$r.Kind;originalId=$r.OriginalId;png=$r.PngName;evidence=$r.Evidence;bindings=$r.Bindings}});$apiculaOnlySemanticRows=@(foreach($key in $apiculaOnlyKeys){$r=$apiculaByKey[$key];[ordered]@{source=$r.Source;texture=$r.SourceTexture;palette=$r.Palette;kind=$r.Kind;originalId=$r.OriginalId;png=$r.PngName;evidence=$r.Evidence;bindings=$r.Bindings}});$semanticProbe=$null
foreach($key in $nativeKeys){if($apiculaKeys.Contains($key)){ $n=$nativeByKey[$key];$a=$apiculaByKey[$key];if($n.PngName -ne $a.PngName){$cmp=[DqixCapturePixelCompare]::Compare([string]$a.ImagePath,[string]$n.ImagePath,8);$semanticProbe=[ordered]@{source=$n.Source;texture=$n.SourceTexture;palette=$n.Palette;kind=$n.Kind;apiculaPng=$a.PngName;nativePng=$n.PngName;differentPixels=$cmp.Different;firstPixelValues=$cmp.First};break}}}
$maptNative=@($native.Values|Where-Object {$_.SourceTexture -eq 'mapt_142'}|Select-Object -First 1)[0];$maptApicula=@($apicula.Values|Where-Object {$_.SourceTexture -eq 'mapt_142'}|Select-Object -First 1)[0];$maptProbe=$null;if($maptNative -and $maptApicula){$cmp=[DqixCapturePixelCompare]::Compare([string]$maptApicula.ImagePath,[string]$maptNative.ImagePath,8);$maptProbe=[ordered]@{source=$maptNative.Source;texture=$maptNative.SourceTexture;palette=$maptNative.Palette;kind=$maptNative.Kind;apiculaPng=$maptApicula.PngName;nativePng=$maptNative.PngName;differentPixels=$cmp.Different;firstPixelValues=$cmp.First}}
$sameNameProbe=$null;if($native.ContainsKey($ProbePng) -and $apicula.ContainsKey($ProbePng)){$a=$apicula[$ProbePng];$n=$native[$ProbePng];$cmp=[DqixCapturePixelCompare]::Compare([string]$a.ImagePath,[string]$n.ImagePath,8);$sameNameProbe=[ordered]@{png=$ProbePng;apiculaSource=$a.Source;apiculaTexture=$a.SourceTexture;apiculaPalette=$a.Palette;nativeSource=$n.Source;nativeTexture=$n.SourceTexture;nativePalette=$n.Palette;differentPixels=$cmp.Different;firstPixelValues=$cmp.First}}
$result=[ordered]@{schemaVersion=1;kind='dqix-candidate-parity-input-boundary';nativeRows=$native.Count;apiculaRows=$apicula.Count;nativePngs=$nativeNames.Count;apiculaPngs=$apiculaNames.Count;commonPngNames=$common.Count;missingFromNative=0;extraInNative=$nativeOnlyNames.Count;extraInApicula=$apiculaOnlyNames.Count;sameSemanticIdentityAtSamePngName=$sameAtName;differentSemanticIdentityAtSamePngName=$differentAtName;firstIndexDivergence=$firstDiff;firstDivergenceExamples=$nameExamples.ToArray();nativeOnlyPngRows=$nativeOnlyRows;apiculaOnlyPngRows=$apiculaOnlyRows;nativeOnlySemanticKeyCount=$nativeOnlyKeys.Count;apiculaOnlySemanticKeyCount=$apiculaOnlyKeys.Count;nativeOnlySemanticRows=$nativeOnlySemanticRows;apiculaOnlySemanticRows=$apiculaOnlySemanticRows;sameSemanticResourceDifferentIndexPixelProbe=$semanticProbe;mapt142DifferentIndexPixelProbe=$maptProbe;sameNumericNamePixelProbe=$sameNameProbe;outputNamesAreSequenceIds=$true}
$parent=Split-Path -Parent $OutputJson;[void][IO.Directory]::CreateDirectory($parent);$result|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $OutputJson -Encoding UTF8;$result|ConvertTo-Json -Depth 5
