<#
.SYNOPSIS
Builds the universal inventory stage (UNIVERSAL_INVENTORY) from the ROM.
.DESCRIPTION
Calls the same shipped DqixUniversalInventory helper the C# inventory stage calls, so the
PowerShell preparation path runs all 13 stages of the shared stage table.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixFileSafety.ps1"
$RomPath = Get-DqixLocalPath $RomPath
$Workspace = Get-DqixLocalPath $Workspace
$OutputDirectory = Get-DqixLocalPath $OutputDirectory
if (!(Test-Path -LiteralPath $RomPath -PathType Leaf)) { throw "ROM not found: $RomPath" }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!('DqixUniversalInventory' -as [type])) {
    Add-Type -AssemblyName System.Drawing
    $helpers = @(
        @{ Type = 'DqixRomImport'; File = 'DqixRomImport.cs' },
        @{ Type = 'DqixAssetContainers'; File = 'DqixAssetContainers.cs' },
        @{ Type = 'DqixGpcVerifier'; File = 'DqixGpcVerifier.cs' },
        @{ Type = 'DqixGp2Extractor'; File = 'DqixGp2Extractor.cs' },
        @{ Type = 'DqixExportRules'; File = 'DqixExportRules.cs' },
        @{ Type = 'DqixLzDecompressor'; File = 'DqixLzDecompressor.cs' },
        @{ Type = 'NarcReader'; File = 'DqixNarc.cs' },
        @{ Type = 'DqixGraphics'; File = 'DqixGraphics.cs' },
        @{ Type = 'DqixCensusRules'; File = 'DqixCensusRules.cs' },
        @{ Type = 'DqixUniversalInventory'; File = 'DqixUniversalInventory.cs' }
    )
    $repoRoot = Split-Path -Parent $PSScriptRoot
    # Compile one closed helper unit; CodeDom can include types already loaded by earlier stages.
    $compileSources = @($helpers | ForEach-Object { $fileName = $_.File; $hit = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'src\DqixDesktop') -Recurse -File -Filter $fileName -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1); if ($hit.Count -gt 0) { $hit[0].FullName } else { Join-Path $repoRoot $fileName } })
    if ($compileSources.Count -gt 0) {
        $compiler = [Microsoft.CSharp.CSharpCodeProvider]::new()
        $parameters = [CodeDom.Compiler.CompilerParameters]::new()
        $parameters.GenerateInMemory = $true
        $parameters.GenerateExecutable = $false
        [void]$parameters.ReferencedAssemblies.Add('System.dll')
        [void]$parameters.ReferencedAssemblies.Add('System.Core.dll')
        [void]$parameters.ReferencedAssemblies.Add('System.Drawing.dll')
        $compiled = $compiler.CompileAssemblyFromFile($parameters, [string[]]$compileSources)
        if ($compiled.Errors.HasErrors) {
            $messages = @($compiled.Errors | Where-Object { !$_.IsWarning } | ForEach-Object { $_.ErrorText })
            throw ('Universal inventory helper compile failed: ' + ($messages -join '; '))
        }
        $script:DqixInventoryAssembly = $compiled.CompiledAssembly
    }
}
$CancellationToken.ThrowIfCancellationRequested()
$result = [DqixUniversalInventory]::Build($RomPath, $Workspace)
$CancellationToken.ThrowIfCancellationRequested()
$inventory = [DqixUniversalInventory]::Write($result, $OutputDirectory)
Write-Host "Universal inventory: $($result.Entries.Count) entries written to $inventory"
