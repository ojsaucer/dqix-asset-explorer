[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$NativeDirectory,
    [Parameter(Mandatory=$true)][string]$ApiculaDirectory,
    [Parameter(Mandatory=$true)][string]$OutputJson
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
public sealed class DqixDecodedPixels { public int Width; public int Height; public string Hash; }
public static class DqixDecodedPixelHash {
    static Bitmap Decode(string path) {
        using (Bitmap source = new Bitmap(path)) {
            Bitmap result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result)) g.DrawImageUnscaled(source, 0, 0);
            return result;
        }
    }
    public static DqixDecodedPixels Read(string path) {
        using (Bitmap image = Decode(path)) {
            Rectangle rect = new Rectangle(0, 0, image.Width, image.Height);
            BitmapData data = image.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                using (SHA256 sha = SHA256.Create()) {
                    byte[] prefix = Encoding.ASCII.GetBytes(image.Width.ToString() + "x" + image.Height.ToString() + ":");
                    sha.TransformBlock(prefix, 0, prefix.Length, prefix, 0);
                    byte[] row = new byte[image.Width * 4];
                    for (int y = 0; y < image.Height; y++) {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                        sha.TransformBlock(row, 0, row.Length, row, 0);
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    return new DqixDecodedPixels { Width=image.Width, Height=image.Height, Hash=BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant() };
                }
            } finally { image.UnlockBits(data); }
        }
    }
    public static int DifferentPixels(string left, string right) {
        using (Bitmap a = Decode(left)) using (Bitmap b = Decode(right)) {
            if (a.Width != b.Width || a.Height != b.Height) return -1;
            Rectangle rect = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData ad = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData bd = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int different=0;
            try {
                byte[] ar=new byte[a.Width*4], br=new byte[a.Width*4];
                for (int y=0; y<a.Height; y++) {
                    Marshal.Copy(IntPtr.Add(ad.Scan0, y*ad.Stride), ar, 0, ar.Length);
                    Marshal.Copy(IntPtr.Add(bd.Scan0, y*bd.Stride), br, 0, br.Length);
                    for (int x=0; x<ar.Length; x+=4) if(ar[x]!=br[x]||ar[x+1]!=br[x+1]||ar[x+2]!=br[x+2]||ar[x+3]!=br[x+3]) different++;
                }
            } finally { a.UnlockBits(ad); b.UnlockBits(bd); }
            return different;
        }
    }
}
'@
function Get-ManifestRows([string]$Directory,[string]$Side) {
    $manifest=Join-Path $Directory 'candidates.csv'
    if(!(Test-Path -LiteralPath $manifest -PathType Leaf)){throw "$Side candidate manifest missing: $manifest"}
    $rows=New-Object 'System.Collections.Generic.List[object]'
    foreach($row in (Import-Csv -LiteralPath $manifest)){
        $path=[IO.Path]::GetFullPath([string]$row.ImagePath)
        if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "$Side manifest image missing: $path"}
        $source=[string]$row.Source;$at=$source.IndexOf(' > ',[StringComparison]::Ordinal)
        if($at -ge 0){$archive=$source.Substring(0,$at);$member=$source.Substring($at+3)}else{$archive=$source;$member=[string]$row.SourcePath}
        $identity=[ordered]@{
            archivePath=$archive;memberIdentity=$member;sourcePath=[string]$row.SourcePath
            textureIdentity=[string]$row.SourceTexture;paletteIdentity=[string]$row.Palette
            kind=[string]$row.Kind;decodeLayout=[string]$row.Layout;paletteSource=[string]$row.PaletteSource
            palettePath=[string]$row.PalettePath;memberId=[string]$row.OriginalId;wrapperChain=[string]$row.WrapperChain
        }
        $key=ConvertTo-Json -InputObject @($identity.archivePath,$identity.memberIdentity,$identity.sourcePath,$identity.textureIdentity,$identity.paletteIdentity,$identity.kind,$identity.decodeLayout,$identity.paletteSource,$identity.palettePath,$identity.memberId,$identity.wrapperChain) -Compress
        $pixels=[DqixDecodedPixelHash]::Read($path);$name=[IO.Path]::GetFileName($path);$ordinal=0
        if($name -match '^i(\d+)\.png$'){$ordinal=[int64]$Matches[1]}
        $rows.Add([pscustomobject]@{Side=$Side;Identity=$identity;Key=$key;ImagePath=$path;PngName=$name;Ordinal=$ordinal;PixelHash=$pixels.Hash;Width=$pixels.Width;Height=$pixels.Height;Row=$row})
    }
    return ,$rows
}
function Group-Rows($Rows) {
    $groups=[System.Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach($row in $Rows){if(!$groups.ContainsKey($row.Key)){$groups.Add($row.Key,(New-Object 'System.Collections.ArrayList'))};[void]$groups[$row.Key].Add($row)}
    return ,$groups
}
function Get-HashBuckets($Rows) {
    $groups=@{};foreach($row in $Rows){$hash=[string]$row.PixelHash;if(!$groups.ContainsKey($hash)){$groups[$hash]=New-Object 'System.Collections.ArrayList'};[void]$groups[$hash].Add($row)};return $groups
}
function Get-DisplayIdentity($Row) { return [ordered]@{archivePath=$Row.Identity.archivePath;memberIdentity=$Row.Identity.memberIdentity;sourcePath=$Row.Identity.sourcePath;textureIdentity=$Row.Identity.textureIdentity;paletteIdentity=$Row.Identity.paletteIdentity;decodeLayout=$Row.Identity.decodeLayout;kind=$Row.Identity.kind;memberId=$Row.Identity.memberId} }
$native=Get-ManifestRows ([IO.Path]::GetFullPath($NativeDirectory)) 'native';$apicula=Get-ManifestRows ([IO.Path]::GetFullPath($ApiculaDirectory)) 'apicula'
$ng=Group-Rows $native;$ag=Group-Rows $apicula
$keys=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($k in $ng.Keys){$null=$keys.Add($k)};foreach($k in $ag.Keys){$null=$keys.Add($k)}
$matched=0;$equal=0;$different=0;$nativeOnly=0;$apiculaOnly=0;$reordered=0
$differenceSamples=New-Object 'System.Collections.Generic.List[object]';$reorderedSamples=New-Object 'System.Collections.Generic.List[object]'
$nativeOnlyRows=New-Object 'System.Collections.Generic.List[object]';$apiculaOnlyRows=New-Object 'System.Collections.Generic.List[object]'
foreach($key in $keys){
    $nr=@();if($ng.ContainsKey($key)){$nr=@($ng[$key])}
    $ar=@();if($ag.ContainsKey($key)){$ar=@($ag[$key])}
    $pairCount=[Math]::Min($nr.Count,$ar.Count);$matched+=$pairCount
    $nb=Get-HashBuckets $nr;$ab=Get-HashBuckets $ar;$identityEqual=0
    foreach($hash in $nb.Keys){
        if($ab.ContainsKey($hash)){
            $count=[Math]::Min($nb[$hash].Count,$ab[$hash].Count);$identityEqual+=$count
            for($i=0;$i -lt $count;$i++){
                if($nb[$hash][$i].PngName -cne $ab[$hash][$i].PngName){$reordered++;if($reorderedSamples.Count -lt 8){$reorderedSamples.Add([ordered]@{identity=(Get-DisplayIdentity $nb[$hash][$i]);nativePng=$nb[$hash][$i].PngName;apiculaPng=$ab[$hash][$i].PngName;pixelHash=$hash})}}
            }
        }
    }
    $equal+=$identityEqual;$different+=($pairCount-$identityEqual)
    if($pairCount -gt $identityEqual -and $differenceSamples.Count -lt 8){
        $nRemain=New-Object 'System.Collections.Generic.List[object]';$aRemain=New-Object 'System.Collections.Generic.List[object]'
        foreach($hash in $nb.Keys){$over=if($ab.ContainsKey($hash)){$nb[$hash].Count-[Math]::Min($nb[$hash].Count,$ab[$hash].Count)}else{$nb[$hash].Count};for($i=0;$i -lt $over;$i++){$nRemain.Add($nb[$hash][$i])}}
        foreach($hash in $ab.Keys){$over=if($nb.ContainsKey($hash)){$ab[$hash].Count-[Math]::Min($ab[$hash].Count,$nb[$hash].Count)}else{$ab[$hash].Count};for($i=0;$i -lt $over;$i++){$aRemain.Add($ab[$hash][$i])}}
        for($i=0;$i -lt [Math]::Min($nRemain.Count,$aRemain.Count) -and $differenceSamples.Count -lt 8;$i++){
            $n=$nRemain[$i];$a=$aRemain[$i];$px=[DqixDecodedPixelHash]::DifferentPixels($n.ImagePath,$a.ImagePath)
            $differenceSamples.Add([ordered]@{identity=(Get-DisplayIdentity $n);nativePng=$n.PngName;apiculaPng=$a.PngName;pixelDifferentCount=$px;nativePixelHash=$n.PixelHash;apiculaPixelHash=$a.PixelHash})
        }
    }
    $nExtra=[Math]::Max(0,$nr.Count-$ar.Count);$aExtra=[Math]::Max(0,$ar.Count-$nr.Count);$nativeOnly+=$nExtra;$apiculaOnly+=$aExtra
    for($i=0;$i -lt [Math]::Min($nExtra,8-$nativeOnlyRows.Count);$i++){$nativeOnlyRows.Add([ordered]@{identity=(Get-DisplayIdentity $nr[$pairCount+$i]);png=$nr[$pairCount+$i].PngName;evidence=[string]$nr[$pairCount+$i].Row.Evidence;bindings=[string]$nr[$pairCount+$i].Row.Bindings})}
    for($i=0;$i -lt [Math]::Min($aExtra,8-$apiculaOnlyRows.Count);$i++){$apiculaOnlyRows.Add([ordered]@{identity=(Get-DisplayIdentity $ar[$pairCount+$i]);png=$ar[$pairCount+$i].PngName;evidence=[string]$ar[$pairCount+$i].Row.Evidence;bindings=[string]$ar[$pairCount+$i].Row.Bindings})}
}
$ns=@($native|Sort-Object Ordinal);$as=@($apicula|Sort-Object Ordinal);$first=$null
for($i=0;$i -lt [Math]::Min($ns.Count,$as.Count);$i++){
    if($ns[$i].Key -cne $as[$i].Key){$first=[ordered]@{ordinal=$i+1;nativePng=$ns[$i].PngName;apiculaPng=$as[$i].PngName;native=(Get-DisplayIdentity $ns[$i]);apicula=(Get-DisplayIdentity $as[$i])};break}
}
$result=[ordered]@{
    schemaVersion=1;kind='dqix-stable-candidate-identity-pixel-comparison'
    nativeDirectory=[IO.Path]::GetFullPath($NativeDirectory);apiculaDirectory=[IO.Path]::GetFullPath($ApiculaDirectory)
    identityFields=@('archivePath','memberIdentity','sourcePath','textureIdentity','paletteIdentity','kind','decodeLayout','paletteSource','palettePath','memberId','wrapperChain')
    multiplicityPreserved=$true
    pixelHash='SHA-256 of width, height, and normalized decoded 32-bit ARGB pixels; generated PNG names are not inputs to identity or pixel equality'
    counts=[ordered]@{nativeOutputs=$native.Count;apiculaOutputs=$apicula.Count;matchedPairs=$matched;pixelEqual=$equal;pixelDifferent=$different;nativeOnly=$nativeOnly;apiculaOnly=$apiculaOnly;reorderedPixelEqualPairs=$reordered;firstOrderDivergence=$first}
    classification=[ordered]@{reordered=$reordered;additionalValidOutput=$nativeOnly;missing=$apiculaOnly;realDecodeDefect=$different}
    samples=[ordered]@{reordered=$reorderedSamples.ToArray();additionalValid=$nativeOnlyRows.ToArray();missing=$apiculaOnlyRows.ToArray();realDecodeDefect=$differenceSamples.ToArray()}
}
$OutputJson=[IO.Path]::GetFullPath($OutputJson);[void][IO.Directory]::CreateDirectory((Split-Path -Parent $OutputJson))
$result|ConvertTo-Json -Depth 14|Set-Content -LiteralPath $OutputJson -Encoding UTF8
Write-Output 'Stable identity comparison';$result.counts|Format-List
Write-Output 'Classification';$result.classification|Format-List
Write-Output "Wrote $OutputJson"
