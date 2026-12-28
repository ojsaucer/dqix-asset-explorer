<#
.SYNOPSIS
Preparation cache helpers (Wave 4 F1) and resource-level incremental processing.
#>
if (!('DqixPreparationCache' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\DqixPreparationCache.cs') -ReferencedAssemblies @('System.Core','System')
}

function New-DqixPreparationCache {
    [CmdletBinding()]
    param([string]$Root)
    if ($Root) { return New-Object DqixPreparationCache -ArgumentList $Root }
    return New-Object DqixPreparationCache
}

function Test-DqixPreparationReceipt {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Receipt,
        [string]$SourceHash,
        [string]$Context,
        [string]$DependencyVersion,
        [string]$ToolVersion,
        [string]$OutputPath
    )
    $cache = New-Object DqixPreparationCache
    if ($PSBoundParameters.ContainsKey('Context')) {
        if ($PSBoundParameters.ContainsKey('OutputPath')) {
            return $cache.IsValidReceipt($Receipt, $SourceHash, $Context, $DependencyVersion, $ToolVersion, $OutputPath)
        }
        return $cache.IsValidReceipt($Receipt, $SourceHash, $Context, $DependencyVersion, $ToolVersion)
    }
    return $cache.IsValidReceipt($Receipt, $SourceHash, $DependencyVersion, $ToolVersion)
}

function New-DqixResourceStore {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root)
    return New-Object DqixResourceStore -ArgumentList $Root
}

function New-DqixResourceDescriptor {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Kind,
        [Parameter(Mandatory)][string]$SourcePath,
        [string]$ContainerChain = '',
        [Parameter(Mandatory)][string]$ContentSHA256,
        [long]$Bytes = 0,
        [string[]]$DependsOn = @(),
        [string]$Identity = ''
    )
    $descriptor = New-Object DqixResourceDescriptor
    $descriptor.Kind = $Kind
    $descriptor.SourcePath = $SourcePath
    $descriptor.ContainerChain = $ContainerChain
    $descriptor.ContentSHA256 = $ContentSHA256
    $descriptor.Bytes = $Bytes
    $descriptor.DependsOn = [string[]]@($DependsOn)
    if ($Identity) { $descriptor.Identity = $Identity }
    else { $descriptor.Identity = [DqixIncrementalResourceIdentity]::Build($Kind, $SourcePath, $ContainerChain) }
    return $descriptor
}

function ConvertTo-DqixResourceVersionMap {
    param([hashtable]$Map)
    $result = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    if ($null -ne $Map) {
        foreach ($key in @($Map.Keys)) { $result[[string]$key] = [string]$Map[$key] }
    }
    return $result
}

function Get-DqixResourceFileVersion {
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string[]]$Files)
    $lines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @($Files | Sort-Object)) {
        $path = $(if (Test-Path -LiteralPath (Join-Path $Root $name) -PathType Leaf) { Join-Path $Root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($Root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($Root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $Root ('src\DqixDesktop\' + $name) } ) })
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Resource decoder or processor file is missing: $name" }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $lines.Add($name + ':' + $hash)
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines.ToArray() -join "`n"))))).Replace('-','').ToLowerInvariant()
    } finally { $sha.Dispose() }
}

# Decoder versions are hashed from the decoder sources each resource kind uses. A viewer-only
# file (for example DqixTextureViewer.cs) is not listed, so a viewer edit changes no version.
function Get-DqixResourceDecoderVersions {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root)
    $map = [ordered]@{}
    $map['archive'] = Get-DqixResourceFileVersion -Root $Root -Files @('DqixNarc.cs','DqixAssetContainers.cs','DqixLzDecompressor.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixArchiveExtraction.cs')
    $map['texture'] = Get-DqixResourceFileVersion -Root $Root -Files @('DqixGraphics.cs','DqixTextureEvidence.cs')
    $map['model'] = Get-DqixResourceFileVersion -Root $Root -Files @('DqixModelGeometry.cs','DqixModelResources.cs')
    $map['preview'] = Get-DqixResourceFileVersion -Root $Root -Files @('DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixModelRaster.cs')
    $map['font'] = Get-DqixResourceFileVersion -Root $Root -Files @('DqixFonts.cs','DqixFontMaskExtractor.cs')
    $map['symbol'] = Get-DqixResourceFileVersion -Root $Root -Files @('DqixSymbols.cs','DqixRomSymbolExtractor.cs')
    return $map
}

# Processor versions are hashed from the stage bodies that produce each resource kind's
# artifacts. They are tracked separately from decoder versions.
function Get-DqixResourceProcessorVersions {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root)
    $map = [ordered]@{}
    $map['archive'] = Get-DqixResourceFileVersion -Root $Root -Files @('src/DqixDesktop/Preparation/TextureStage.cs')
    $map['texture'] = Get-DqixResourceFileVersion -Root $Root -Files @('src/DqixDesktop/Preparation/TextureStage.cs','src/DqixDesktop/Preparation/TwoDStage.cs')
    $map['model'] = Get-DqixResourceFileVersion -Root $Root -Files @('src/DqixDesktop/Preparation/CandidateStage.cs','src/DqixDesktop/Preparation/CandidateNitro.cs')
    $map['preview'] = Get-DqixResourceFileVersion -Root $Root -Files @('src/DqixDesktop/Preparation/CandidateStage.cs')
    $map['font'] = Get-DqixResourceFileVersion -Root $Root -Files @('src/DqixDesktop/Preparation/FontsStage.cs')
    $map['symbol'] = Get-DqixResourceFileVersion -Root $Root -Files @('src/DqixDesktop/Preparation/SymbolsStage.cs')
    return $map
}

function Get-DqixResourcePlan {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][DqixResourceStore]$Store,
        [Parameter(Mandatory)][DqixResourceDescriptor[]]$Resources,
        [Parameter(Mandatory)][hashtable]$DecoderVersions,
        [Parameter(Mandatory)][hashtable]$ProcessorVersions
    )
    return $Store.Plan($Resources, (ConvertTo-DqixResourceVersionMap $DecoderVersions), (ConvertTo-DqixResourceVersionMap $ProcessorVersions))
}

function Invoke-DqixIncrementalResourcePreparation {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][DqixResourceStore]$Store,
        [Parameter(Mandatory)][DqixResourceDescriptor[]]$Resources,
        [Parameter(Mandatory)][hashtable]$DecoderVersions,
        [Parameter(Mandatory)][hashtable]$ProcessorVersions,
        [Parameter(Mandatory)][scriptblock]$Processor,
        [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
    )
    $delegate = [DqixResourceProcessor]$Processor
    return $Store.Apply($Resources, (ConvertTo-DqixResourceVersionMap $DecoderVersions), (ConvertTo-DqixResourceVersionMap $ProcessorVersions), $delegate, $CancellationToken)
}
