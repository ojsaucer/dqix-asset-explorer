[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ManifestPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
$rows=[Collections.Generic.List[object]]::new();$paths=@();foreach($v in $ManifestPath){$paths+=($v -split ',')|?{$_ -and (Test-Path $_)}}
foreach($manifest in $paths){
    $items=Get-Content $manifest -Raw|ConvertFrom-Json
    foreach($item in @($items)){
        $dae=Join-Path ([string]$item.outputDirectory) (([IO.Path]::GetFileNameWithoutExtension([string]$item.memberName))+'.dae')
        $names=@();$status='failed';$reason=''
        try{$xml=[xml](Get-Content $dae -Raw);$ns=New-Object System.Xml.XmlNamespaceManager($xml.NameTable);$ns.AddNamespace('c','http://www.collada.org/2005/11/COLLADASchema');$nodes=@($xml.SelectNodes('//c:library_visual_scenes//c:node',$ns));$names=@($nodes|?{$_.type -eq 'JOINT' -or $_.id -match 'joint|bone|JNT'}|%{[string]$_.id});$status='parsed'}catch{$reason=$_.Exception.Message}
        $rows.Add([ordered]@{schemaVersion=1;archive=$item.archive;memberName=$item.memberName;memberSHA256=$item.memberSHA256;daeSHA256=if(Test-Path $dae){(Get-FileHash $dae -Algorithm SHA256).Hash.ToLowerInvariant()}else{''};status=$status;reason=$reason;jointCount=$names.Count;jointNames=$names;skeletonStatus='unknown';compatibility='unknown';provenance='converted-dae'})
    }
}
$dir=Split-Path $OutputPath -Parent;if($dir -and !(Test-Path $dir)){New-Item $dir -ItemType Directory -Force|Out-Null};$rows|ConvertTo-Json -Depth 8|Set-Content $OutputPath -Encoding UTF8;Write-Host "Wrote $($rows.Count) skeleton rows."
