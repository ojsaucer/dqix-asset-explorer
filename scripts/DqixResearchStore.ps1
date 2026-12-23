<#
.SYNOPSIS
PowerShell helpers for DQIX research persistence and exchange.
#>
if (!('DqixResearchStore' -as [type])) {
    # One model assembly regardless of which research wrapper is imported first.
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixResearchStore.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Research\DqixResearchWorkflow.cs'))
}
$version=[DqixResearchStore].GetField('ImplementationVersion')
if (!$version -or $version.GetRawConstantValue() -cne 'dqix-research-2') { throw 'Stale research models loaded; use a fresh PowerShell process.' }

function New-DqixResearchStore {
    [CmdletBinding()]
    param()
    return [DqixResearchStore]::Create()
}

function Export-DqixResearch {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Store,
        [Parameter(Mandatory)][string]$OutputPath,
        [ValidateSet('Json','Markdown','Both')][string]$Format = 'Both'
    )
    [void][DqixResearchStore]::ExportJson($Store)
    $stem='research-report-'+[guid]::NewGuid().ToString('N')
    $jsonPath = Join-Path $OutputPath ($stem+'.json')
    $mdPath = Join-Path $OutputPath ($stem+'.md')
    [DqixResearchStore]::ValidateExportPath($jsonPath)
    [DqixResearchStore]::ValidateExportPath($mdPath)
    if (!(Test-Path -LiteralPath $OutputPath)) {
        New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null
    }
    if ($Format -in @('Json','Both')) {
        [DqixResearchStore]::ExportJson($Store, $jsonPath) | Out-Null
    }
    if ($Format -in @('Markdown','Both')) {
        [DqixResearchStore]::ExportMarkdown($Store, $mdPath) | Out-Null
    }
    return [pscustomobject]@{
        JsonPath = $jsonPath
        MarkdownPath = $mdPath
        Format = $Format
    }
}

function Import-DqixResearch {
    [CmdletBinding(DefaultParameterSetName='Preview')]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(ParameterSetName='Preview')][switch]$Preview,
        [Parameter(ParameterSetName='Apply')][switch]$Apply,
        [DqixResearchStore]$Target,
        [long]$MaxSizeBytes = [DqixResearchStore]::MaxPackageBytes,
        [int]$MaxDepth = [DqixResearchStore]::MaxDepth,
        [string]$AllowedRoot,
        [switch]$OverwriteConflicts
    )
    if (!(Test-Path -LiteralPath $Path)) { throw "Package not found: $Path" }
    if ((Get-Item -LiteralPath $Path).Length -gt [Math]::Min($MaxSizeBytes,[DqixResearchStore]::MaxPackageBytes)) { throw 'Package exceeds bounded size.' }
    $options = New-Object DqixResearchStore+ImportOptions
    $options.maxSizeBytes = $MaxSizeBytes
    $options.maxDepth = $MaxDepth
    if ($AllowedRoot) { $options.allowedRoot = $AllowedRoot }

    if ($Apply) {
        if (-not $Target) { $Target = [DqixResearchStore]::Create() }
        $json = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
        $result = [DqixResearchStore]::ApplyImport($Target, $json, $options, [bool]$OverwriteConflicts)
        return [pscustomobject]@{
            Target = $Target
            Result = $result
            Preview = $null
        }
    }

    $importPreview = [DqixResearchStore]::PreviewImportFile($Path, $options)
    return $importPreview
}

function Test-DqixResearchPackage {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [long]$MaxSizeBytes = [DqixResearchStore]::MaxPackageBytes,
        [int]$MaxDepth = [DqixResearchStore]::MaxDepth,
        [string]$AllowedRoot
    )
    $options = New-Object DqixResearchStore+ImportOptions
    $options.maxSizeBytes = $MaxSizeBytes
    $options.maxDepth = $MaxDepth
    if ($AllowedRoot) { $options.allowedRoot = $AllowedRoot }
    return [DqixResearchStore]::TestPackageFile($Path, $options)
}

# Schema migration is explicit and never implicit: opening/importing a schema-1
# package stays read-only. The plan never writes; Invoke-DqixResearchMigration
# writes only with -Apply and only from a Migratable plan (backup first).
function Resolve-DqixResearchPackage {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [long]$MaxSizeBytes = [DqixResearchStore]::MaxPackageBytes
    )
    if (!(Get-Command Get-DqixLocalPath -ErrorAction SilentlyContinue)) { . (Join-Path $PSScriptRoot 'DqixFileSafety.ps1') }
    $full = Get-DqixLocalPath $Path
    if (!(Test-Path -LiteralPath $full -PathType Leaf)) { throw "Package not found: $Path" }
    if ((Get-Item -LiteralPath $full).Length -gt [Math]::Min($MaxSizeBytes,[DqixResearchStore]::MaxPackageBytes)) { throw 'Package exceeds bounded size.' }
    return $full
}

function Get-DqixResearchMigrationPlan {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [long]$MaxSizeBytes = [DqixResearchStore]::MaxPackageBytes
    )
    $full = Resolve-DqixResearchPackage -Path $Path -MaxSizeBytes $MaxSizeBytes
    return [DqixResearchStore]::PlanMigrationFile($full)
}

function Invoke-DqixResearchMigration {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [switch]$Apply,
        [long]$MaxSizeBytes = [DqixResearchStore]::MaxPackageBytes
    )
    $full = Resolve-DqixResearchPackage -Path $Path -MaxSizeBytes $MaxSizeBytes
    if (!$Apply) { return [DqixResearchStore]::PlanMigrationFile($full) }
    return [DqixResearchStore]::ApplyMigrationFile($full)
}
