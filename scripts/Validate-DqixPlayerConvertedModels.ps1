[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ManifestPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Continue'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $root 'src\DqixDesktop\DqixViewerStartup.cs'),(Join-Path $root 'src\DqixDesktop\Models\DqixModelGeometry.cs')) -ReferencedAssemblies @('System.Core','System.Xml','System.Xml.Linq','WindowsBase','PresentationCore')
$rows=[Collections.Generic.List[object]]::new()
$manifestPaths=@();foreach($value in $ManifestPath){$manifestPaths+=($value -split ',')|?{$_ -and (Test-Path -LiteralPath $_ -PathType Leaf)}}
if($manifestPaths.Count -eq 0){throw 'No valid manifests were supplied.'}
foreach($manifest in $manifestPaths){
    $parsed=Get-Content -LiteralPath $manifest -Raw|ConvertFrom-Json
    $items=if($parsed -is [System.Array]){ @($parsed) } else { @($parsed) }
    foreach($item in $items){
        $dae=Join-Path ([string]$item.outputDirectory) (([IO.Path]::GetFileNameWithoutExtension([string]$item.memberName))+'.dae')
        $status='failed';$reason='';$mesh=$null
        try{$mesh=[DqixModelGeometry]::Read($dae,[Threading.CancellationToken]::None);$status='parsed'}catch{$reason=$_.Exception.Message}
        $rows.Add([ordered]@{schemaVersion=1;archive=$item.archive;memberName=$item.memberName;memberSHA256=$item.memberSHA256;daePath=$dae;status=$status;reason=$reason;parts=if($mesh){$mesh.Parts.Count}else{0};triangles=if($mesh){$mesh.Triangles}else{0};joints=if($mesh){$mesh.Joints}else{0};skeletonStatus='unknown';semanticStatus='unknown';provenance='measured-geometry-parse'})
    }
}
$dir=Split-Path $OutputPath -Parent;if($dir -and !(Test-Path $dir)){New-Item $dir -ItemType Directory -Force|Out-Null};$rows|ConvertTo-Json -Depth 8|Set-Content $OutputPath -Encoding UTF8;Write-Host "Validated $($rows.Count) converted model rows."
