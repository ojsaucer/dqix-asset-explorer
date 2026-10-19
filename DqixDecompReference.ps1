<#
.SYNOPSIS
Offline decomp reference importer (Wave 2, task I1).

.DESCRIPTION
Imports a pinned decomp configuration (region, module/overlay list, symbols,
source ranges) and writes a small redistributable reference index JSON with
provenance. No network access is used and no build scripts or commands supplied
by imported metadata are executed. Checkouts are validated by reading commit
identifiers only.

Integration instructions:
1. Ensure DqixDecompReference.cs is beside this module (same directory).
2. Compile on first use:
   if (!('DqixDecompReference' -as [type])) {
       Add-Type -Path "$PSScriptRoot\DqixDecompReference.cs" -ReferencedAssemblies @('System.Web.Extensions','System.Core')
   }
3. Prepare a pinned config JSON with at least repository, commit, region, modules
   (or overlays), symbols, and sourceRanges. Provenance fields may be supplied or
   defaults are used.
4. Run:
   Import-DqixDecompReference -ConfigPath .\pinned-config.json -OutputPath .\reference-index\decomp-reference.json
   Test-DqixDecompCommit -ConfigPath .\pinned-config.json -CheckoutPath .\optional-checkout
5. Consume the generated index offline. ImmutableUrl fields are commit-bound.
6. To validate a checkout commit, call Test-DqixDecompCommit. It throws on mismatch.

.EXAMPLE
Import-DqixDecompReference -ConfigPath .\config.json -OutputPath .\index.json -Commit 9d6df1df52c08f9e07cf39deb357c38e1c7e0037
#>
if (!('DqixDecompReference' -as [type])) {
    $source = Join-Path $PSScriptRoot 'DqixDecompReference.cs'
    if (!(Test-Path -LiteralPath $source)) { throw "Missing DqixDecompReference.cs: $source" }
    Add-Type -Path $source -ReferencedAssemblies @('System.Web.Extensions','System.Core')
}

function Import-DqixDecompReference {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][Alias('Config','ConfigurationPath')][string]$ConfigPath,
        [Parameter(Mandatory)][Alias('Output','IndexPath','DestinationPath')][string]$OutputPath,
        [string]$Commit
    )
    $ErrorActionPreference = 'Stop'
    $configFull = [IO.Path]::GetFullPath($ConfigPath)
    if (!(Test-Path -LiteralPath $configFull -PathType Leaf)) { throw "Config not found: $configFull" }
    $outputFull = [IO.Path]::GetFullPath($OutputPath)
    [DqixDecompReference]::WriteIndex($configFull, $outputFull, $Commit)
    $json = [IO.File]::ReadAllText($outputFull)
    return ($json | ConvertFrom-Json)
}

function Test-DqixDecompCommit {
    [CmdletBinding()]
    param(
        [Alias('Config','ConfigurationPath')][string]$ConfigPath,
        [Alias('Checkout','Path','CheckoutDirectory','Directory')][string]$CheckoutPath,
        [string]$Commit,
        [Alias('Actual','CheckoutCommit')][string]$ActualCommit,
        [Alias('Expected')][string]$ExpectedCommit
    )
    $ErrorActionPreference = 'Stop'

    $expected = $ExpectedCommit
    if ([string]::IsNullOrWhiteSpace($expected) -and -not [string]::IsNullOrWhiteSpace($ConfigPath)) {
        $configFull = [IO.Path]::GetFullPath($ConfigPath)
        if (!(Test-Path -LiteralPath $configFull -PathType Leaf)) { throw "Config not found: $configFull" }
        $expected = [DqixDecompReference]::GetConfigCommit($configFull)
    }
    if ([string]::IsNullOrWhiteSpace($expected) -and -not [string]::IsNullOrWhiteSpace($Commit) -and [string]::IsNullOrWhiteSpace($CheckoutPath) -and [string]::IsNullOrWhiteSpace($ActualCommit)) {
        $expected = $Commit
    }

    $actual = $ActualCommit
    if ([string]::IsNullOrWhiteSpace($actual) -and -not [string]::IsNullOrWhiteSpace($CheckoutPath)) {
        $actual = [DqixDecompReference]::ReadCheckoutCommit([IO.Path]::GetFullPath($CheckoutPath))
    }
    if ([string]::IsNullOrWhiteSpace($actual) -and -not [string]::IsNullOrWhiteSpace($Commit) -and (-not [string]::IsNullOrWhiteSpace($CheckoutPath) -or -not [string]::IsNullOrWhiteSpace($ConfigPath))) {
        # When a checkout/config is present, -Commit represents an actual checkout commit.
        $actual = $Commit
    }
    if ([string]::IsNullOrWhiteSpace($actual)) {
        $actual = $Commit
    }
    if ([string]::IsNullOrWhiteSpace($expected)) { throw 'Expected commit is required (config or -ExpectedCommit).' }
    if ([string]::IsNullOrWhiteSpace($actual)) { throw 'Actual commit is required (checkout path or -Commit/-ActualCommit).' }

    if (-not [DqixDecompReference]::CommitMatches($expected, $actual)) {
        throw "Decomp commit mismatch: expected $expected, actual $actual"
    }
    return $true
}

function Get-DqixDecompReferenceCommit {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ConfigPath)
    $configFull = [IO.Path]::GetFullPath($ConfigPath)
    return [DqixDecompReference]::GetConfigCommit($configFull)
}
