[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CandidateAnalysisJson,
    [Parameter(Mandatory=$true)][string]$MissingReasonsJson,
    [Parameter(Mandatory=$true)][string]$ThumbnailBoundaryJson,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$c=Get-Content -LiteralPath $CandidateAnalysisJson -Raw -Encoding UTF8|ConvertFrom-Json
$m=Get-Content -LiteralPath $MissingReasonsJson -Raw -Encoding UTF8|ConvertFrom-Json
$t=Get-Content -LiteralPath $ThumbnailBoundaryJson -Raw -Encoding UTF8|ConvertFrom-Json
$missing=@(foreach($r in $m.rows){$reason='';if(([string]$r.texture) -eq 'd_m701_00'){$reason='Apicula info palette string retains surrounding quotes; exact palette lookup fails.'}else{$reason='Apicula info rejects model render script: unknown render command opcode 0x48.'};[ordered]@{png=$r.nativePng;source=$r.source;texture=$r.texture;palette=$r.palette;originalId=$r.originalId;apiculaReview=$r.apiculaReview;cause=$reason}})
function Get-TextureHash($Texture){if(!$Texture){return $null};return [string]$Texture.rgbaSha256}
$parts=@(foreach($p in $t.perPart){[ordered]@{partIndex=$p.partIndex;material=$p.native.materialName;nativeTextureName=$p.native.textureName;apiculaTextureName=$p.apicula.textureName;nativeTextureRGBA=(Get-TextureHash $p.native.resolvedTexture);apiculaTextureRGBA=(Get-TextureHash $p.apicula.resolvedTexture);texturePixelsEqual=[bool]$p.sameTextureBytes;triangles=@($p.native.triangleCount,$p.apicula.triangleCount);indicesEqual=[bool]$p.sameIndexHash;nativeUVCount=$p.native.uvCount;apiculaUVCount=$p.apicula.uvCount;uvChangedComponents=$p.uvComponentDiff.componentValuesDifferent;oneMinusYMatches=$p.uvComponentDiff.oneMinusYMatches;firstUvDifference=$p.uvComponentDiff.firstDifference;positionMaxAbsoluteDelta=$p.positionComponentDiff.maximumAbsoluteComponentDelta;nativeAlpha=$p.native.nativeAlpha;apiculaAlpha=$p.apicula.nativeAlpha;nativeDoubleSided=$p.native.doubleSided;apiculaDoubleSided=$p.apicula.doubleSided;nativeHidden=$p.native.hidden;apiculaHidden=$p.apicula.hidden;nativeFlatColor=$p.native.flatColor;apiculaFlatColor=$p.apicula.flatColor}})
$result=[ordered]@{
 schemaVersion=1
 kind='dqix-native-pixel-diff-cause-evidence'
 evidenceRoot='J:\dqix-native-pixel-diff-cause-2026-12-29'
 candidateStage=[ordered]@{
  nativePngs=[int]$c.nativePngs;apiculaPngs=[int]$c.apiculaPngs
  equalNumericNames=[int]$c.commonPngNames;sameCandidateIdentityAtName=[int]$c.sameSemanticIdentityAtSamePngName;differentCandidateIdentityAtName=[int]$c.differentSemanticIdentityAtSamePngName
  pixelDifferentPairsFromPriorRun=13901;differentIdentityPairsPixelEqual=22
  nativeOnlySemanticIdentityCount=[int]$c.nativeOnlySemanticKeyCount;apiculaOnlySemanticIdentityCount=[int]$c.apiculaOnlySemanticKeyCount
  causeGroups=[ordered]@{quotedPaletteReference=1;unsupportedRenderOpcode=8}
  missingCandidates=$missing
  indexDivergence=$c.firstIndexDivergence
  trailingNativeNumericNames=@('i0021128.png','i0021129.png','i0021130.png','i0021131.png','i0021132.png','i0021133.png','i0021134.png','i0021135.png','i0021136.png')
  relevantLogs=@('context02262_part1.txt','context02263_part1.txt','context02266_part1.txt','context02267_part1.txt')
  interpretation='The candidate stage writes decoded source textures/sprites/tiles; it does not rasterize model parts. Same numeric PNG names are sequence IDs, not stable resource identities.'
 }
 thumbnail=[ordered]@{
  model=$t.model;sourceSha256=$t.sourceSha256;differentPixels=[int]$t.differentPixels
  outputDirectory=$t.outputDirectory;nativeImage='native.png';apiculaImage='apicula.png'
  nativePartCount=[int]$t.nativePartCount;apiculaPartCount=[int]$t.apiculaPartCount
  nativeSourceColorCount=[int]$t.nativeSourceColorCount;apiculaSourceColorCount=[int]$t.apiculaSourceColorCount
  renderOptions=$t.renderOptions;camera=$t.camera;parts=$parts
  boundary=$t.boundary
 }
}
$parent=Split-Path -Parent $OutputPath;[void][IO.Directory]::CreateDirectory($parent)
$result|ConvertTo-Json -Depth 14|Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Output "Wrote compact pixel-diff evidence: $OutputPath"
