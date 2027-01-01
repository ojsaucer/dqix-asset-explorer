param([string]$CandidateDirectory,[string]$OutputDirectory,[string]$Workspace='')
if(!$Workspace){$Workspace=Split-Path -Parent $PSScriptRoot}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixWorkspaceSourcePaths.ps1')
$workspaceRoot=[IO.Path]::GetFullPath($Workspace)
if(Test-Path -LiteralPath $OutputDirectory){throw 'Verified raw metadata output must be fresh.'}
Add-Type -AssemblyName System.Drawing
Add-Type -Path @("$Workspace\src\DqixDesktop\Containers\DqixAssetContainers.cs","$Workspace\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$Workspace\src\DqixDesktop\Export\DqixExportRules.cs","$Workspace\src\DqixDesktop\Graphics\DqixRawMaterialContext.cs","$Workspace\src\DqixDesktop\Graphics\DqixTextureEvidence.cs","$Workspace\DqixTextureCatalog.cs") -ReferencedAssemblies @('System.Drawing','System.Core','System.Web.Extensions',[Management.Automation.PSObject].Assembly.Location)
$serializer=New-Object Web.Script.Serialization.JavaScriptSerializer
$serializer.MaxJsonLength=16777216
$rows=@(Import-Csv -LiteralPath "$CandidateDirectory\candidates.csv")
if($rows.Count -eq 0 -or $rows.Count -gt 256){throw 'Verified raw metadata is bounded to1..256 explicit targets.'}
$checks=[Collections.Generic.List[object]]::new()
foreach($row in $rows){
    $m=$row.ReplacementMetadata|ConvertFrom-Json
    if(!$m.VerifiedRawMaterialContext -or !$m.OriginalIndexProof -or $m.Source -cne $row.Source -or $m.EncodingVerified -or
        $row.Kind -cne 'nitro-texture' -or !$row.OriginalId){throw 'Missing explicit raw material/source proof.'}
    $sourcePath=Resolve-DqixWorkspaceSourcePath -Workspace $workspaceRoot -SourcePath $row.SourcePath
    $sourceHash=(Get-FileHash -LiteralPath $sourcePath).Hash.ToLowerInvariant()
    $decoded=Join-Path $Workspace $m.DecodedRelativePath
    if($sourceHash -cne $m.SourceSHA256 -or $row.SourceSHA256 -cne $sourceHash -or
        $m.PaletteSHA256 -cne $sourceHash -or $m.PaletteSource -cne $row.Source){throw 'Source/palette association changed.'}
    $proof=$serializer.Deserialize(($m.OriginalIndexProof|ConvertTo-Json -Depth 30 -Compress),[DqixRawMaterialContext+Proof])
    $original=[DqixRawMaterialContext]::VerifyOriginalLeaf($Workspace,$proof)
    $context=New-Object DqixTextureEvidence+StaticMaterialBinding
    $context.BlockOffset=[int]$m.ModelBlockOffset;$context.ModelIndex=[int]$m.ModelIndex;$context.MaterialIndex=[int]$m.MaterialIndex
    $context.TextureNameBytes=[Convert]::FromBase64String($m.TextureNameBytes)
    $context.PaletteNameBytes=[Convert]::FromBase64String($m.PaletteNameBytes)
    $resolver=[Func[byte[]]]{return ,$original}.GetNewClosure()
    $pair=[DqixTextureEvidence]::ReadVerifiedRawMaterial($decoded,$m.DecodedSHA256,$resolver,$context,
        [int]$m.TextureBlockOffset,[int]$m.TextureEntryIndex,[int]$m.PaletteBlockOffset,[int]$m.PaletteEntryIndex)
    if($pair.Texture.Width -ne [int]$m.Width -or $pair.Texture.Height -ne [int]$m.Height -or
        $pair.Texture.DataOffset -ne [int]$m.PixelOffset -or $pair.Palette.DataOffset -ne [int]$m.PaletteOffset -or
        $pair.Texture.Format -ne [int]$m.DSFormat -or $pair.Texture.Data.Length -ne [int]$m.PixelLength -or
        $pair.Palette.Data.Length -ne [int]$m.PaletteLength){throw 'Native geometry/offset/format changed.'}
    if($row.SourceTexture -cne ('raw16:'+([BitConverter]::ToString($pair.Texture.NameBytes)).Replace('-','')) -or
        $row.Palette -cne ('raw16:'+([BitConverter]::ToString($pair.Palette.NameBytes)).Replace('-',''))){throw 'Raw identity label differs.'}
    $nativeImage=[DqixTextureEvidence]::Decode($pair.Texture,$pair.Palette)
    $approvedImage=New-Object Drawing.Bitmap $row.ImagePath
    try{
        if($nativeImage.Width -ne $approvedImage.Width -or $nativeImage.Height -ne $approvedImage.Height){throw 'Approved native image geometry differs.'}
        for($y=0;$y -lt $nativeImage.Height;$y++){for($x=0;$x -lt $nativeImage.Width;$x++){
            if($nativeImage.GetPixel($x,$y).ToArgb() -ne $approvedImage.GetPixel($x,$y).ToArgb()){throw 'Approved image differs from verified original material pixels.'}
        }}
        if([DqixTextureCatalog]::Read($row.ImagePath).Hash -cne $row.PixelHash){throw 'Approved pixel identity differs.'}
    }finally{$nativeImage.Dispose();$approvedImage.Dispose()}
    $m.EncodingVerified=$false
    $row.ReplacementMetadata=$m|ConvertTo-Json -Depth 30 -Compress
    $row.ReplacementReadiness='MappedReadOnly'
    $checks.Add([pscustomobject]@{Source=$row.Source;OriginalId=$row.OriginalId;TextureEntryIndex=$m.TextureEntryIndex;
        SourceSHA256=$sourceHash;DecodedSHA256=$m.DecodedSHA256;VerifiedOriginalIndexProof=$true;VerifiedCommonMaterialIndex=$true})
}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
$rows|Export-Csv -LiteralPath "$OutputDirectory\candidates.csv" -NoTypeInformation -Encoding UTF8
Copy-Item -LiteralPath "$CandidateDirectory\review.csv" -Destination "$OutputDirectory\review.csv"
$checks|ConvertTo-Json -Depth 8|Set-Content -LiteralPath "$OutputDirectory\verified-raw-contexts.json" -Encoding UTF8
[pscustomobject]@{Mapped=$rows.Count;Blocked=0;OriginalIndexProofsVerified=$rows.Count;DefaultReadRelaxed=$false}
