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
$temporary=Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-index-'+[Guid]::NewGuid().ToString('N'))
try {
    & (Join-Path $PSScriptRoot 'Build-DqixSemanticIndex.ps1') -Workspace $Workspace -Out $temporary -InventoryPath $InventoryPath -Force
    $semanticPath=Join-Path $temporary 'semantic-index.json'
    if(!(Test-Path -LiteralPath $semanticPath -PathType Leaf)){throw 'ROM semantic index generation did not produce semantic-index.json.'}
    $builderPath=Join-Path $repo 'src\DqixDesktop\Player\DqixEquipmentInventoryIndexBuilder.cs'
    if(-not ('DqixEquipmentInventoryIndexBuilder' -as [type])){Add-Type -Path $builderPath -ReferencedAssemblies System.Web.Extensions,System.Core}
    $count=[DqixEquipmentInventoryIndexBuilder]::Write($semanticPath,$OutputPath)
    Write-Output ("Wrote {0} named equipment rows from verified ROM semantic records: {1}" -f $count,[IO.Path]::GetFullPath($OutputPath))
} finally {
    if(Test-Path -LiteralPath $temporary){Remove-Item -LiteralPath $temporary -Recurse -Force -ErrorAction SilentlyContinue}
}
