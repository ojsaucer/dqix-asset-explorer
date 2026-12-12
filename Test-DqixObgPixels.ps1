<#
.SYNOPSIS
Independently verifies every collected OBG tile pixel and assembled preview.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CandidateDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $output){throw 'Pixel proof output must be fresh.'}
Add-Type -AssemblyName System.Drawing
Add-Type -Path "$PSScriptRoot\DqixExportRules.cs","$PSScriptRoot\DqixTextureCatalog.cs" -ReferencedAssemblies @('System.Drawing',[Management.Automation.PSObject].Assembly.Location)
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.IO;
public static class ObgIndependentPixels
{
    static int Color(byte[] b, int index) {
        if (index == 0) return 0;
        int value = b[8+index*2] | b[9+index*2]<<8;
        int r=value&31, g=(value>>5)&31, bl=(value>>10)&31;
        return unchecked((int)0xff000000) | ((r<<3)|(r>>2))<<16 | ((g<<3)|(g>>2))<<8 | (bl<<3)|(bl>>2);
    }
    public static long Verify(string source, string[] tiles, string preview) {
        byte[] b=File.ReadAllBytes(source);
        int count=BitConverter.ToInt32(b,4), width=b[0]*8, height=b[1]*8;
        if (b[2]!=0 || count!=tiles.Length || b.Length!=40+count*32+width*height/32)
            throw new InvalidDataException("Independent OBG bounds differ.");
        int[][] decoded=new int[count][];
        long checkedPixels=0;
        for (int tile=0;tile<count;tile++) {
            decoded[tile]=new int[64];
            using (Bitmap png=new Bitmap(tiles[tile])) {
                if (png.Width!=8 || png.Height!=8) throw new InvalidDataException("Non-native tile dimensions.");
                for (int p=0;p<64;p++) {
                    int packed=b[40+tile*32+p/2];
                    int index=(packed>>(4*(p%2)))&15;
                    int expected=Color(b,index), actual=png.GetPixel(p%8,p/8).ToArgb();
                    if (actual!=expected) throw new InvalidDataException("Native tile pixel mismatch.");
                    decoded[tile][p]=actual; checkedPixels++;
                }
            }
        }
        using (Bitmap map=new Bitmap(preview)) {
            if(map.Width!=width || map.Height!=height) throw new InvalidDataException("Map preview dimensions differ.");
            for(int y=0;y<height;y++) for(int x=0;x<width;x++) {
                int offset=40+count*32+((y/8)*b[0]+x/8)*2;
                int entry=b[offset]|b[offset+1]<<8, tx=x%8,ty=y%8;
                if((entry&1024)!=0)tx=7-tx;
                if((entry&2048)!=0)ty=7-ty;
                if(map.GetPixel(x,y).ToArgb()!=decoded[entry&1023][ty*8+tx])
                    throw new InvalidDataException("Independent native-tile map reconstruction differs.");
                checkedPixels++;
            }
        }
        return checkedPixels;
    }
}
'@
$sources=@(Import-Csv "$CandidateDirectory\obg-sources.csv")
$rows=@(Import-Csv "$CandidateDirectory\candidates.csv")
$groups=@{};foreach($source in $sources){$groups[$source.Source]=[string[]]::new([int]$source.TileCount)}
foreach($row in $rows){
    $index=[int]($row.Bindings|ConvertFrom-Json).TileIndex
    if($groups[$row.Source][$index]){throw 'Duplicate native tile candidate index.'}
    $groups[$row.Source][$index]=$row.ImagePath
}
$pixels=0L
foreach($source in $sources){
    if((Get-FileHash $source.SourcePath -Algorithm SHA256).Hash -ine $source.SourceSHA256){throw 'Source changed.'}
    $pixels+=[ObgIndependentPixels]::Verify($source.SourcePath,$groups[$source.Source],$source.PreviewPath)
}
[IO.Directory]::CreateDirectory($output)|Out-Null
[ordered]@{Status='passed';Sources=$sources.Count;NativeTiles=$rows.Count;ExactPixelComparisons=$pixels
    IndependentDecoder=$true;AllNativeTilesReconstructLayouts=$true;OriginalsModified=$false}|
    ConvertTo-Json|Set-Content "$output\summary.json" -Encoding UTF8
Get-Content "$output\summary.json" -Raw
