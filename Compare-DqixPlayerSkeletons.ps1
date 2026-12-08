[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$SkeletonReportPath,
    [Parameter(Mandatory=$true)][string]$BaseMemberName,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
$parsed=Get-Content $SkeletonReportPath -Raw|ConvertFrom-Json
$rows=if($parsed -is [System.Array]){ @($parsed) } else { @($parsed) }
$base=$rows|Where-Object { $_.memberName -eq $BaseMemberName }|Select-Object -First 1
if($null -eq $base){throw "Base skeleton not found: $BaseMemberName"}
$out=@();foreach($row in $rows){
    $sameCount=($row.jointCount -eq $base.jointCount)
    $sameNames=($sameCount -and ((@($row.jointNames)-join '|') -ceq (@($base.jointNames)-join '|')))
    $status=if($row.memberName -eq $baseMemberName){'base'}elseif($sameNames){'structural-candidate'}elseif($row.jointCount -eq 1){'rigid-attachment-candidate'}else{'structural-mismatch'}
    $out+=[ordered]@{schemaVersion=1;baseMember=$BaseMemberName;memberName=$row.memberName;baseJointCount=$base.jointCount;sourceJointCount=$row.jointCount;sameJointCount=$sameCount;sameJointNames=$sameNames;status=$status;compatibility='unknown';reason=if($status -eq 'rigid-attachment-candidate'){'Rigid attachment bone remains unknown.'}elseif($status -eq 'structural-mismatch'){'Joint count/order differs; native compatibility not established.'}else{'Structural comparison only.'};provenance='dae-structural-comparison'}
}
$dir=Split-Path $OutputPath -Parent;if($dir -and !(Test-Path $dir)){New-Item $dir -ItemType Directory -Force|Out-Null};$out|ConvertTo-Json -Depth 8|Set-Content $OutputPath -Encoding UTF8;Write-Host "Wrote $($out.Count) structural comparisons."
