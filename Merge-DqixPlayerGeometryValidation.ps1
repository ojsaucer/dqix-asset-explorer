[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ManifestPath,
    [Parameter(Mandatory=$true)][string]$ValidationPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
$validation=Get-Content $ValidationPath -Raw|ConvertFrom-Json
$byHash=@{};foreach($row in @($validation)){$byHash[$row.memberSHA256]=$row}
$merged=[Collections.Generic.List[object]]::new()
$paths=@();foreach($v in $ManifestPath){$paths+=($v -split ',')|?{$_ -and (Test-Path $_)}}
foreach($path in $paths){$items=Get-Content $path -Raw|ConvertFrom-Json;foreach($item in @($items)){$check=$byHash[$item.memberSHA256];$merged.Add([ordered]@{schemaVersion=1;archive=$item.archive;archiveSHA256=$item.archiveSHA256;memberName=$item.memberName;memberSHA256=$item.memberSHA256;memberBytes=$item.memberBytes;status=$item.status;geometryStatus=if($check){$check.status}else{'unknown'};parts=if($check){$check.parts}else{0};triangles=if($check){$check.triangles}else{0};joints=if($check){$check.joints}else{0};skeletonStatus='unknown';semanticStatus='unknown';sourcePath=$item.sourcePath;outputDirectory=$item.outputDirectory;provenance='measured-converter-and-geometry-pass'})}}
$dir=Split-Path $OutputPath -Parent;if($dir -and !(Test-Path $dir)){New-Item $dir -ItemType Directory -Force|Out-Null};$merged|Sort-Object archive,memberName|ConvertTo-Json -Depth 8|Set-Content $OutputPath -Encoding UTF8;Write-Host "Wrote $($merged.Count) merged player model rows."
