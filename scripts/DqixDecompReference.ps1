<#
.SYNOPSIS
Offline decomp reference importer and reviewed index generator (Wave 2, task I1; R06 fix).

.DESCRIPTION
Two offline paths share this module. Neither uses network access, executes build
scripts, or executes commands supplied by imported metadata. Checkouts are
validated by reading commit identifiers only.

Reviewed path (exact-only, generates format-2 indexes):
  New-DqixDecompReferenceIndex -ManifestPath .\data\dqix-monster-naming-pilot-sources.json `
      -CheckoutPath ..\dqix-decomp -OutputPath .\data\reference-index\reference-index.json
  Reads a reviewed source manifest (SchemaVersion/Repository/Commit/Region/
  License/References), requires the checkout commit to match the manifest commit,
  and resolves each reference by exact rules only: exact symbol name (ordinal),
  exact address equality, kind:function, per-source delinks .text containment,
  and source SHA256 (CRLF normalized to LF) plus line bounds. The output is
  deterministic JSON (UTF-8, LF, no timestamps) with provenance and exact failure
  reasons for unresolved/ambiguous targets. No fuzzy, substring, or
  case-insensitive matching exists on this path.

Legacy path (bespoke pinned config import, retained):
  Import-DqixDecompReference -ConfigPath .\pinned-config.json -OutputPath .\reference-index\decomp-reference.json
  Test-DqixDecompCommit -ConfigPath .\pinned-config.json -CheckoutPath .\optional-checkout
  Consume the generated index offline. ImmutableUrl fields are commit-bound.

Integration instructions:
1. Ensure DqixDecompReference.cs is beside this module (same directory).
2. Compile on first use:
   if (!('DqixDecompReference' -as [type])) {
       Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Core\DqixDecompReference.cs" -ReferencedAssemblies @('System.Web.Extensions','System.Core')
   }
3. Generate the reviewed index from the pilot manifest and pinned checkout (read-only).
4. To validate a checkout commit, call Test-DqixDecompCommit. It throws on mismatch.

.EXAMPLE
New-DqixDecompReferenceIndex -ManifestPath .\data\dqix-monster-naming-pilot-sources.json -CheckoutPath ..\dqix-decomp -OutputPath .\data\reference-index\reference-index.json

.EXAMPLE
Import-DqixDecompReference -ConfigPath .\config.json -OutputPath .\index.json -Commit 9d6df1df52c08f9e07cf39deb357c38e1c7e0037
#>
if (!('DqixDecompReference' -as [type])) {
    $source = Join-Path $PSScriptRoot '..\src\DqixDesktop\Core\DqixDecompReference.cs'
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

function New-DqixDecompReferenceIndex {
    <#
    .SYNOPSIS
    Generate the reviewed exact-only decomp reference index (format 2).
    .DESCRIPTION
    Reads the reviewed source manifest, requires the checkout commit to match,
    resolves each reference by exact rules only, and writes deterministic JSON
    (UTF-8, LF, no timestamps, no source text). Throws on a manifest validation
    failure or commit mismatch; the output file is not written when validation
    fails. The checkout is read-only.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][Alias('Manifest')][string]$ManifestPath,
        [Parameter(Mandatory)][Alias('Checkout','CheckoutDirectory','Directory')][string]$CheckoutPath,
        [Parameter(Mandatory)][Alias('Output','IndexPath','DestinationPath')][string]$OutputPath
    )
    $ErrorActionPreference = 'Stop'
    $manifestFull = [IO.Path]::GetFullPath($ManifestPath)
    if (!(Test-Path -LiteralPath $manifestFull -PathType Leaf)) { throw "Reviewed manifest not found: $manifestFull" }
    $checkoutFull = [IO.Path]::GetFullPath($CheckoutPath)
    if (!(Test-Path -LiteralPath $checkoutFull -PathType Container)) { throw "Checkout not found: $checkoutFull" }
    $outputFull = [IO.Path]::GetFullPath($OutputPath)
    [DqixDecompReference]::GenerateReviewedIndex($manifestFull, $checkoutFull, $outputFull) | Out-Null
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
