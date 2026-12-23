[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$InputPath,
    [string]$MatrixPath = (Join-Path $PSScriptRoot '..\docs\workbench\ASSET-COVERAGE-ACCEPTANCE-MATRIX.json')
)
$ErrorActionPreference='Stop'
$parsed=Get-Content -LiteralPath $InputPath -Raw | ConvertFrom-Json
$caps=if($parsed -is [System.Array]){ @($parsed) } else { @($parsed) }
$matrix=Get-Content -LiteralPath $MatrixPath -Raw | ConvertFrom-Json
$families=@{}
foreach($row in $matrix.families){ $families["$($row.assetFamily)|$($row.nativeSignature)"]=$row }
$total=[ordered]@{viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=0}
foreach($cap in $caps){
    $family=[string]$cap.assetFamily; $sig=[string]$cap.nativeSignature
    $key="$family|$sig"
    if(-not $families.ContainsKey($key)){
        $row=[pscustomobject]@{assetFamily=$family;nativeSignature=$sig;viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=0}
        $matrix.families=@($matrix.families)+$row; $families[$key]=$row
    }
    $status=[string]$cap.previewStatus
    $bucket=switch -Regex ($status){ '^Viewable$' {'viewable';break} '^MetadataOnly$' {'metadataOnly';break} '^Corrupted$' {'corrupted';break} '^AssemblyRequired$' {'assemblyRequired';break} default {'unsupported'} }
    $families[$key].$bucket=[int]$families[$key].$bucket+1
    $total[$bucket]++
}
$matrix.totals=[pscustomobject]$total
$generated=[DateTime]::UtcNow.ToString('o')
if($matrix.PSObject.Properties['generatedAt']){$matrix.generatedAt=$generated}else{Add-Member -InputObject $matrix -NotePropertyName generatedAt -NotePropertyValue $generated}
if($matrix.PSObject.Properties['provenance']){$matrix.provenance='measured'}else{Add-Member -InputObject $matrix -NotePropertyName provenance -NotePropertyValue 'measured'}
$matrix | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $MatrixPath -Encoding UTF8
Write-Host "Updated coverage matrix: $MatrixPath"
