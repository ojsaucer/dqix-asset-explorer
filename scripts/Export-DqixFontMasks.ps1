<#
.SYNOPSIS
Builds the FONT_MASK_LIBRARY package from the unpacked ROM.
.DESCRIPTION
Extracts font masks from the unpacked ROM (data/data/pack_lv5/) and generates
the FONT_MASK_LIBRARY package with manifest.json, seal.json, 537 PNG masks,
127 spacing records, and evidence files.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RomRoot,
    [Parameter(Mandatory=$true)][string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot\DqixFileSafety.ps1"

$root = Get-DqixLocalPath $RomRoot
if (!(Test-Path -LiteralPath $root -PathType Container)) { throw "ROM root directory not found: $root" }

$packLv5 = Join-Path $root 'data\data\pack_lv5'
if (!(Test-Path -LiteralPath $packLv5 -PathType Container)) { throw "pack_lv5 directory not found: $packLv5" }

$output = Assert-DqixFreshOutput $OutputPath @($root)
$workspaceRoot = Split-Path -Parent $root
if ((Split-Path -Leaf $root) -ine 'UNPACKED' -or (Split-Path -Leaf $output) -ine 'FONT_MASK_LIBRARY' -or (Split-Path -Parent $output) -ine $workspaceRoot) {
    throw 'Use sibling UNPACKED and FONT_MASK_LIBRARY directories under one data workspace.'
}

$missing = @()
foreach ($name in @('fi_s7.bin','fi_me.bin','fd_s7.bin','fd_me.bin','font_lv5.gp2')) {
    $p = Join-Path $packLv5 $name
    if (!(Test-Path -LiteralPath $p -PathType Leaf)) { $missing += $name }
}
if ($missing.Count -gt 0) { throw "Missing font source files: $($missing -join ', ')" }

# Reuse the fingerprinted helper closure; DqixFileSafety has already loaded the
# separate preparation-path type, so do not compile it into a second assembly.
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixFontMaskExtractor.cs"

$outputFull = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $outputFull) { throw 'Font mask output must be a fresh directory.' }

Write-Host "Extracting font masks from ROM..."
try {
$library = [DqixFontMaskExtractor]::Extract($root, $outputFull)
[DqixFontMaskExtractor]::WritePackage($library, $outputFull)

# Verify the package
$manifestPath = Join-Path $outputFull 'manifest.json'
if (!(Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'manifest.json was not created.' }
$sealPath = Join-Path $outputFull 'seal.json'
if (!(Test-Path -LiteralPath $sealPath -PathType Leaf)) { throw 'seal.json was not created.' }

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$seal = Get-Content -LiteralPath $sealPath -Raw | ConvertFrom-Json
$manifestHash = (Get-FileHash -LiteralPath (Join-Path $outputFull 'manifest.json') -Algorithm SHA256).Hash

if ($seal.ManifestSHA256 -ine $manifestHash) { throw 'seal.json manifest hash does not match manifest.json.' }

$maskCount = @(Get-ChildItem -LiteralPath (Join-Path $outputFull 'masks') -Filter *.png).Count
if ($manifest.EntryCount -ne 539) { throw "Manifest entry count mismatch: $($manifest.EntryCount) vs 539" }
if ($manifest.PngCount -ne 537) { throw "Manifest PNG count mismatch: $($manifest.PngCount) vs 537" }
if ($maskCount -ne 537) { throw "PNG file count mismatch: $maskCount vs 537" }
$verified = [DqixFontLibrary]::new($workspaceRoot, $null, $manifestHash)
foreach ($entry in $verified.Manifest.Entries) {
    $image = $verified.ReadNative($entry.Id)
    if ($null -ne $image) { $image.Dispose() }
}
} catch {
    if (Test-Path -LiteralPath $outputFull -PathType Container) {
        [IO.File]::WriteAllText((Join-Path $outputFull 'INCOMPLETE.txt'), 'Font package validation failed; do not use.')
    }
    throw
}

Write-Host "FONT_MASK_LIBRARY created successfully at $output"
Write-Host "  Entries: $($manifest.EntryCount) (PNG: $($manifest.PngCount), Metadata: $($manifest.EntryCount - $manifest.PngCount))"
Write-Host "  Spacing: $($manifest.SpacingCount)"
Write-Host "  PNG files: $maskCount"
Write-Host "  Manifest SHA256: $manifestHash"

$seal | ConvertTo-Json -Depth 4
