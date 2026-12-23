[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$DaePath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
$rows=@()
$paths=@();foreach($v in $DaePath){$paths+=($v -split ',')|?{$_ -and (Test-Path $_)}}
foreach($path in $paths){
    $xml=[xml](Get-Content -LiteralPath $path -Raw)
    $ns=New-Object System.Xml.XmlNamespaceManager($xml.NameTable);$ns.AddNamespace('c','http://www.collada.org/2005/11/COLLADASchema')
    $nodes=@($xml.SelectNodes('//c:library_visual_scenes//c:node',$ns))
    $joints=@($nodes|Where-Object {$_.type -eq 'JOINT' -or $_.id -match 'joint|bone|JNT'}|ForEach-Object {[string]$_.id})
    $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $rows+=[ordered]@{schemaVersion=1;path=$path;daeSHA256=$hash;jointCount=$joints.Count;jointNames=$joints;status='structural';compatibility='unknown';provenance='converted-dae'}
}
$dir=Split-Path $OutputPath -Parent;if($dir -and !(Test-Path $dir)){New-Item $dir -ItemType Directory -Force|Out-Null};$rows|ConvertTo-Json -Depth 8|Set-Content $OutputPath -Encoding UTF8;Write-Host "Wrote $($rows.Count) DAE skeleton rows."
