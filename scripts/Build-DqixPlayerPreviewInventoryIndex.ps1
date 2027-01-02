[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$OutputPath,
    [string]$InventoryPath=''
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$Workspace=[IO.Path]::GetFullPath($Workspace)
if([string]::IsNullOrWhiteSpace($InventoryPath)){$InventoryPath=Join-Path $Workspace 'UNIVERSAL_INVENTORY\universal-inventory.json'}
$semanticPath=Join-Path $Workspace 'SEMANTIC_INDEX\semantic-index.json'
$manifestPath=Join-Path $Workspace 'SEMANTIC_INDEX\semantic-index.manifest.json'
if(!(Test-Path -LiteralPath $InventoryPath -PathType Leaf)){throw "Prepared universal inventory is missing: $InventoryPath"}
if(!(Test-Path -LiteralPath $semanticPath -PathType Leaf) -or !(Test-Path -LiteralPath $manifestPath -PathType Leaf)){
    throw 'The equipment index stage requires the receipt-backed SEMANTIC_INDEX stage output.'
}
$manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
if($manifest.Kind -ne 'dqix-semantic-index-manifest' -or $manifest.Status -ne 'complete' -or $manifest.Output.Path -ne 'semantic-index.json'){
    throw 'The prepared semantic index manifest is incomplete or unsupported.'
}
$semanticInfo=Get-Item -LiteralPath $semanticPath
$semanticHash=(Get-FileHash -LiteralPath $semanticPath -Algorithm SHA256).Hash
if($semanticInfo.Length -ne [long]$manifest.Output.Bytes -or $semanticHash -ne [string]$manifest.Output.SHA256){
    throw 'The prepared semantic index does not match its manifest.'
}
$builderPath=Join-Path $repo 'src\DqixDesktop\Player\DqixEquipmentInventoryIndexBuilder.cs'
if(-not ('DqixEquipmentInventoryIndexBuilder' -as [type])){Add-Type -Path $builderPath -ReferencedAssemblies System.Web.Extensions,System.Core}
$count=[DqixEquipmentInventoryIndexBuilder]::Write($semanticPath,$OutputPath)
Write-Output ("Wrote {0} named equipment rows from the receipt-backed semantic index: {1}" -f $count,[IO.Path]::GetFullPath($OutputPath))
