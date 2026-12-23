<# .SYNOPSIS
Builds a candidate-only symbol inspection package from the workspace's UNPACKED ROM.
No historical package, private proof or pre-rendered PNG is required.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [string]$PackageRelative='SYMBOL_LIBRARY_ROM'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths "$PSScriptRoot\..\src\DqixDesktop\Symbols\DqixRomSymbolExtractor.cs"
$root=[IO.Path]::GetFullPath($Workspace)
$pin=[DqixRomSymbolExtractor]::Build($root,$PackageRelative)
[pscustomobject]@{PackageRelative=$PackageRelative;ManifestSHA256=$pin;GameColorsProven=$false}
