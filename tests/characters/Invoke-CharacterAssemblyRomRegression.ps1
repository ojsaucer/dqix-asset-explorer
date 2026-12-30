[CmdletBinding()]
param([string]$Rom = 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $root 'src\DqixDesktop\Containers\DqixNarc.cs'),
    (Join-Path $PSScriptRoot 'CharacterAssemblyRomRegression.cs')
) -ErrorAction Stop

[CharacterAssemblyRomRegression]::Run((Resolve-Path -LiteralPath $Rom).Path)
