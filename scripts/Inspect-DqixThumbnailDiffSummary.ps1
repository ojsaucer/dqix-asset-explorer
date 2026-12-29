param([Parameter(Mandatory=$true)][string]$Path)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$j=Get-Content -LiteralPath $Path -Raw|ConvertFrom-Json
$result=@(foreach($p in $j.perPart){$uv=$p.uvComponentDiff;$pos=$p.positionComponentDiff;$first='';if($uv.firstDifference){$first=('{0}:{1}->{2}' -f $uv.firstDifference.item,$uv.firstDifference.left,$uv.firstDifference.right)};[pscustomobject]@{Index=$p.partIndex;Material=$p.native.materialName;Triangles=@($p.native.triangleCount,$p.apicula.triangleCount);TextureBytesEqual=$p.sameTextureBytes;IndicesEqual=$p.sameIndexHash;PositionMaxDelta=$pos.maximumAbsoluteComponentDelta;PositionChanges=$pos.componentValuesDifferent;UVs=@($uv.leftCount,$uv.rightCount);UVChanges=$uv.componentValuesDifferent;UVOneMinusY=$uv.oneMinusYMatches;UVMaxDelta=$uv.maximumAbsoluteComponentDelta;FirstUVDifference=$first;NativeAlpha=$p.native.nativeAlpha;ApiculaAlpha=$p.apicula.nativeAlpha;NativeDoubleSided=$p.native.doubleSided;ApiculaDoubleSided=$p.apicula.doubleSided;NativeHidden=$p.native.hidden;ApiculaHidden=$p.apicula.hidden}})
$result|Format-Table -AutoSize
