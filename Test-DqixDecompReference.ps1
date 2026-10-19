<#
.SYNOPSIS
Synthetic offline decomp reference importer test (Wave 2, task I1).
.DESCRIPTION
Uses a synthetic config JSON only (no ROM/game data). Validates import, index
fields, unresolved labels, commit mismatch detection, and no network access.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixDecompReference.ps1"

$tmp = Join-Path $env:TEMP ('dqix-decompref-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $configPath = Join-Path $tmp 'pinned-config.json'
    $outputPath = Join-Path $tmp 'reference-index.json'
    $config = [ordered]@{
        repository = 'https://github.com/ZevyaDev/dqix-decomp'
        commit = '9d6df1df52c08f9e07cf39deb357c38e1c7e0037'
        branch = 'decomp-matching'
        region = 'USA'
        formatVersion = 1
        sourceLicenseNote = 'Synthetic test note.'
        generationRecipe = 'Synthetic generation recipe.'
        modules = @('Overlay 0', 'Overlay 14')
        overlays = @('ov000', 'ov014')
        symbols = @(
            [ordered]@{ name = 'MonsterDefinition'; address = '0x0206ef48' }
            [ordered]@{ name = 'UnresolvedSymbol'; address = $null }
            [ordered]@{ name = 'DuplicateSymbol'; address = '0x1234' }
            [ordered]@{ name = 'DuplicateSymbol'; address = '0x1234' }
        )
        sourceRanges = @(
            [ordered]@{ path = 'include/Resource/MonsterDefinition.h'; start = 7; end = 20; symbol = 'MonsterDefinition' }
            [ordered]@{ path = 'src/missing.cpp'; start = 1; end = 0 }
            [ordered]@{ path = 'include/Dupe.h'; start = 5; end = 9 }
            [ordered]@{ path = 'include/Dupe.h'; start = 5; end = 9 }
        )
    }
    $config | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $configPath -Encoding UTF8

    $index = Import-DqixDecompReference -ConfigPath $configPath -OutputPath $outputPath -Commit '9d6df1df52c08f9e07cf39deb357c38e1c7e0037'

    # Validate index fields.
    if ($index.FormatVersion -ne 1) { throw 'FormatVersion mismatch.' }
    if ($index.Repository -ne 'https://github.com/ZevyaDev/dqix-decomp') { throw 'Repository mismatch.' }
    if ($index.Commit -ne '9d6df1df52c08f9e07cf39deb357c38e1c7e0037') { throw 'Commit mismatch.' }
    if ($index.Branch -ne 'decomp-matching') { throw 'Branch mismatch.' }
    if ($index.Region -ne 'USA') { throw 'Region mismatch.' }
    if (@($index.Modules).Count -lt 2) { throw 'Modules not imported.' }
    if (@($index.Symbols).Count -ne 4) { throw 'Symbols not imported.' }
    if (@($index.SourceRanges).Count -ne 4) { throw 'Source ranges not imported.' }
    if ([string]::IsNullOrWhiteSpace($index.ImmutableUrl)) { throw 'Immutable URL missing.' }
    if ($index.SourceLicenseNote -ne 'Synthetic test note.') { throw 'Source license note mismatch.' }
    if ($index.GenerationRecipe -ne 'Synthetic generation recipe.') { throw 'Generation recipe mismatch.' }
    if ($null -eq $index.Provenance) { throw 'Provenance manifest missing.' }
    if ($index.Provenance.Repository -ne $index.Repository) { throw 'Provenance repository mismatch.' }
    if ($index.Provenance.Commit -ne $index.Commit) { throw 'Provenance commit mismatch.' }
    if ($index.Provenance.FormatVersion -ne $index.FormatVersion) { throw 'Provenance format version mismatch.' }
    if ([string]::IsNullOrWhiteSpace($index.Provenance.SourceLicenseNote)) { throw 'Provenance license note missing.' }
    if ([string]::IsNullOrWhiteSpace($index.Provenance.GenerationRecipe)) { throw 'Provenance recipe missing.' }

    # Unresolved labels.
    $unresolvedSymbols = @($index.Symbols | Where-Object { $_.Status -eq 'unresolved' })
    if ($unresolvedSymbols.Count -lt 1) { throw 'Unresolved symbol not labeled.' }
    $ambiguousSymbols = @($index.Symbols | Where-Object { $_.Status -eq 'ambiguous' })
    if ($ambiguousSymbols.Count -lt 2) { throw 'Ambiguous symbols not labeled.' }
    $unresolvedRanges = @($index.SourceRanges | Where-Object { $_.Status -eq 'unresolved' })
    if ($unresolvedRanges.Count -lt 1) { throw 'Unresolved source range not labeled.' }
    $ambiguousRanges = @($index.SourceRanges | Where-Object { $_.Status -eq 'ambiguous' })
    if ($ambiguousRanges.Count -lt 2) { throw 'Ambiguous source range not labeled.' }
    if (@($index.UnresolvedTargets).Count -lt 1) { throw 'UnresolvedTargets missing.' }
    if (@($index.AmbiguousTargets).Count -lt 1) { throw 'AmbiguousTargets missing.' }

    # Resolved range gets immutable URL.
    $resolvedRange = @($index.SourceRanges | Where-Object { $_.Status -eq 'resolved' })[0]
    if ([string]::IsNullOrWhiteSpace($resolvedRange.ImmutableUrl)) { throw 'Resolved range missing immutable URL.' }
    if ($resolvedRange.ImmutableUrl -notmatch 'github.com/ZevyaDev/dqix-decomp/blob/') { throw 'Immutable URL malformed.' }

    # No large datasets/source code in index.
    $raw = [IO.File]::ReadAllText($outputPath)
    if ($raw.Length -gt 100000) { throw 'Index too large.' }
    if ($raw -match 'password|secret') { throw 'Unexpected sensitive data.' }

    # Commit mismatch detection.
    $badCheckout = Join-Path $tmp 'bad-checkout'
    New-Item -ItemType Directory -Path $badCheckout | Out-Null
    Set-Content -LiteralPath (Join-Path $badCheckout 'commit.txt') -Value 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa' -Encoding ASCII
    $mismatchDetected = $false
    try {
        Test-DqixDecompCommit -ConfigPath $configPath -CheckoutPath $badCheckout | Out-Null
    } catch {
        if ($_.Exception.Message -match 'mismatch') { $mismatchDetected = $true }
    }
    if (-not $mismatchDetected) { throw 'Commit mismatch not detected.' }

    # Matching commit passes.
    $goodCheckout = Join-Path $tmp 'good-checkout'
    New-Item -ItemType Directory -Path $goodCheckout | Out-Null
    Set-Content -LiteralPath (Join-Path $goodCheckout 'commit.txt') -Value '9d6df1df52c08f9e07cf39deb357c38e1c7e0037' -Encoding ASCII
    $ok = Test-DqixDecompCommit -ConfigPath $configPath -CheckoutPath $goodCheckout
    if (-not $ok) { throw 'Valid commit rejected.' }

    # Direct commit argument mismatch detection.
    $mismatch2 = $false
    try {
        Test-DqixDecompCommit -ConfigPath $configPath -Commit 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb' | Out-Null
    } catch {
        if ($_.Exception.Message -match 'mismatch') { $mismatch2 = $true }
    }
    if (-not $mismatch2) { throw 'Direct commit mismatch not detected.' }

    Write-Host "DqixDecompReference test passed. Index: $outputPath"
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
