<#
.SYNOPSIS
Collects native 8x8 OBG tiles separately from inspection-only assembled maps.
.DESCRIPTION
Requires actual source bytes to match the coverage ledger. Language remains
Unknown until full source contexts are reviewed. No guessed sheet dimensions.
#>
[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [Parameter(Mandatory=$true)][Alias('OutputDirectory')][string]$OutputPath,
    [string]$InventoryPath,
    [string]$CoveragePath
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED')}
if(!$InventoryPath){$InventoryPath=(Join-Path $Workspace 'TEXTURE_2D\files.csv')}
if(!$CoveragePath){$CoveragePath=(Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\binding-review-audit-20261013\coverage.csv')}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
if(!('DqixObg' -as [type])){Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing}
$output=[IO.Path]::GetFullPath($OutputPath)
if(Test-Path -LiteralPath $output){throw 'OBG output must be fresh.'}
$records=@(Import-Csv $InventoryPath|Where-Object {$_.Source -match '^data\\pack_lv5\\minimap\.gp2 > [^>]+\.obg$'}|Sort-Object Source)
if($records.Count -ne 268){throw 'Expected the complete 268-source verified minimap OBG corpus.'}
$ledger=@{}
Import-Csv $CoveragePath|Where-Object {$_.Source -match '^data\\pack_lv5\\minimap\.gp2 > [^>]+\.obg$'}|ForEach-Object {$ledger[$_.Source]=$_.SHA256}
[IO.Directory]::CreateDirectory("$output\images")|Out-Null
[IO.Directory]::CreateDirectory("$output\inspection")|Out-Null
$sources=[Collections.Generic.List[object]]::new()
$candidates=[Collections.Generic.List[object]]::new()
$namespace=Split-Path (Split-Path $InventoryPath -Parent) -Leaf
foreach($record in $records){
    $bytes=[IO.File]::ReadAllBytes($record.Path)
    $hash=(Get-FileHash -LiteralPath $record.Path -Algorithm SHA256).Hash.ToLowerInvariant()
    if(!$ledger.ContainsKey($record.Source) -or $ledger[$record.Source] -ine $hash){throw "OBG source differs from audit: $($record.Source)"}
    $native=[DqixObg]::Read($bytes)
    $name=[IO.Path]::GetFileNameWithoutExtension($record.Path)
    $preview="$output\inspection\$($record.Id).png"
    $bitmap=[DqixObg]::RenderMap($native)
    try{$bitmap.Save($preview,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
    $sources.Add([pscustomobject][ordered]@{
        Source=$record.Source;SourcePath=$record.Path;SourceSHA256=$hash;OriginalId=$namespace+':'+$record.Id
        Name=$name;Width=$native.WidthTiles*8;Height=$native.HeightTiles*8;TileCount=$native.TileCount
        PaletteOffset=8;PixelOffset=40;ScreenOffset=$native.ScreenOffset;PreviewPath=$preview
        Category='Environments';Language='Unknown';Disposition='inspection-language-review'
    })
    for($tile=0;$tile -lt $native.TileCount;$tile++){
        $path="$output\images\$($record.Id)_t$('{0:D4}' -f $tile).png"
        $bitmap=[DqixObg]::RenderTile($native,$tile)
        try{$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
        $binding=[ordered]@{SchemaVersion=1;Kind='obg-native-tile';TileIndex=$tile;SourceSHA256=$hash}|ConvertTo-Json -Compress
        $candidates.Add([pscustomobject][ordered]@{
            ImagePath=$path;Source=$record.Source;SourcePath=$record.Path
            SourceTexture=$name+('_tile{0:D4}' -f $tile);Palette='embedded:0'
            Evidence='Local ARM9 0203BB3C embedded palette/tiles; 0203B97C row-major layout; native tile not assembled preview'
            Kind='obg-tile';Category='Environments';Language='Unknown';OriginalId=$namespace+':'+$record.Id
            Layout="native 8x8; tile=$tile; bits=4; pixelOffset=$(40+32*$tile)"
            PaletteSource=$record.Source;PalettePath=$record.Path;Bindings=$binding
            DecodedSourcePath=$record.Path;WrapperChain=''
        })
    }
}
$candidates|Export-Csv "$output\candidates.csv" -NoTypeInformation -Encoding UTF8
$sources|Export-Csv "$output\obg-sources.csv" -NoTypeInformation -Encoding UTF8
[IO.File]::WriteAllText("$output\review.csv",'"Source","SourcePath","OriginalId","Reason"'+"`r`n")
[ordered]@{Sources=$sources.Count;NativeTileTargets=$candidates.Count;InspectionPreviews=$sources.Count
    NativeAdmissions=0;PaletteGuesses=0;AssembledPreviewsAreReplacementAssets=$false}|
    ConvertTo-Json|Set-Content "$output\summary.json" -Encoding UTF8
Get-Content "$output\summary.json" -Raw
