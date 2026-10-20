<#
.SYNOPSIS
Synthetic offline decomp reference test (Wave 2, task I1; reviewed generator R06).

.DESCRIPTION
Synthetic fixtures only (invented names; no ROM/game data and no upstream decomp
files are copied). Legacy config-import checks are kept, and the reviewed
exact-only generator is covered end to end: resolved entries with distinct
binary/source-line fields and commit-bound URLs, every failure reason, no-fuzzy
guarantees, commit mismatch fail-closed, determinism, and small metadata-only
output.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixDecompReference.ps1"

$legacyChecks = 0
$reviewedChecks = 0
function Assert-Legacy([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL (legacy): $Message" }; $script:legacyChecks++ }
function Assert-Reviewed([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL (reviewed): $Message" }; $script:reviewedChecks++ }

$tmp = Join-Path $env:TEMP ('dqix-decompref-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    # ---------------------------------------------- legacy config import (kept)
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

    Assert-Legacy ($index.FormatVersion -eq 1) 'FormatVersion mismatch.'
    Assert-Legacy ($index.Repository -eq 'https://github.com/ZevyaDev/dqix-decomp') 'Repository mismatch.'
    Assert-Legacy ($index.Commit -eq '9d6df1df52c08f9e07cf39deb357c38e1c7e0037') 'Commit mismatch.'
    Assert-Legacy ($index.Branch -eq 'decomp-matching') 'Branch mismatch.'
    Assert-Legacy ($index.Region -eq 'USA') 'Region mismatch.'
    Assert-Legacy (@($index.Modules).Count -ge 2) 'Modules not imported.'
    Assert-Legacy (@($index.Symbols).Count -eq 4) 'Symbols not imported.'
    Assert-Legacy (@($index.SourceRanges).Count -eq 4) 'Source ranges not imported.'
    Assert-Legacy (-not [string]::IsNullOrWhiteSpace($index.ImmutableUrl)) 'Immutable URL missing.'
    Assert-Legacy ($index.SourceLicenseNote -eq 'Synthetic test note.') 'Source license note mismatch.'
    Assert-Legacy ($index.GenerationRecipe -eq 'Synthetic generation recipe.') 'Generation recipe mismatch.'
    Assert-Legacy ($null -ne $index.Provenance) 'Provenance manifest missing.'
    Assert-Legacy ($index.Provenance.Repository -eq $index.Repository) 'Provenance repository mismatch.'
    Assert-Legacy ($index.Provenance.Commit -eq $index.Commit) 'Provenance commit mismatch.'
    Assert-Legacy ($index.Provenance.FormatVersion -eq $index.FormatVersion) 'Provenance format version mismatch.'
    Assert-Legacy (-not [string]::IsNullOrWhiteSpace($index.Provenance.SourceLicenseNote)) 'Provenance license note missing.'
    Assert-Legacy (-not [string]::IsNullOrWhiteSpace($index.Provenance.GenerationRecipe)) 'Provenance recipe missing.'

    $unresolvedSymbols = @($index.Symbols | Where-Object { $_.Status -eq 'unresolved' })
    Assert-Legacy ($unresolvedSymbols.Count -ge 1) 'Unresolved symbol not labeled.'
    $ambiguousSymbols = @($index.Symbols | Where-Object { $_.Status -eq 'ambiguous' })
    Assert-Legacy ($ambiguousSymbols.Count -ge 2) 'Ambiguous symbols not labeled.'
    $unresolvedRanges = @($index.SourceRanges | Where-Object { $_.Status -eq 'unresolved' })
    Assert-Legacy ($unresolvedRanges.Count -ge 1) 'Unresolved source range not labeled.'
    $ambiguousRanges = @($index.SourceRanges | Where-Object { $_.Status -eq 'ambiguous' })
    Assert-Legacy ($ambiguousRanges.Count -ge 2) 'Ambiguous source range not labeled.'
    Assert-Legacy (@($index.UnresolvedTargets).Count -ge 1) 'UnresolvedTargets missing.'
    Assert-Legacy (@($index.AmbiguousTargets).Count -ge 1) 'AmbiguousTargets missing.'

    $resolvedRange = @($index.SourceRanges | Where-Object { $_.Status -eq 'resolved' })[0]
    Assert-Legacy (-not [string]::IsNullOrWhiteSpace($resolvedRange.ImmutableUrl)) 'Resolved range missing immutable URL.'
    Assert-Legacy ($resolvedRange.ImmutableUrl -match 'github.com/ZevyaDev/dqix-decomp/blob/') 'Immutable URL malformed.'

    $rawLegacy = [IO.File]::ReadAllText($outputPath)
    Assert-Legacy ($rawLegacy.Length -lt 100000) 'Index too large.'
    Assert-Legacy ($rawLegacy -notmatch 'password|secret') 'Unexpected sensitive data.'

    $badCheckout = Join-Path $tmp 'bad-checkout'
    New-Item -ItemType Directory -Path $badCheckout | Out-Null
    Set-Content -LiteralPath (Join-Path $badCheckout 'commit.txt') -Value 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa' -Encoding ASCII
    $mismatchDetected = $false
    try {
        Test-DqixDecompCommit -ConfigPath $configPath -CheckoutPath $badCheckout | Out-Null
    } catch {
        if ($_.Exception.Message -match 'mismatch') { $mismatchDetected = $true }
    }
    Assert-Legacy $mismatchDetected 'Commit mismatch not detected.'

    $goodCheckout = Join-Path $tmp 'good-checkout'
    New-Item -ItemType Directory -Path $goodCheckout | Out-Null
    Set-Content -LiteralPath (Join-Path $goodCheckout 'commit.txt') -Value '9d6df1df52c08f9e07cf39deb357c38e1c7e0037' -Encoding ASCII
    $ok = Test-DqixDecompCommit -ConfigPath $configPath -CheckoutPath $goodCheckout
    Assert-Legacy $ok 'Valid commit rejected.'

    $mismatch2 = $false
    try {
        Test-DqixDecompCommit -ConfigPath $configPath -Commit 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb' | Out-Null
    } catch {
        if ($_.Exception.Message -match 'mismatch') { $mismatch2 = $true }
    }
    Assert-Legacy $mismatch2 'Direct commit mismatch not detected.'

    # ------------------------------------ reviewed generator synthetic fixtures
    # Invented names only. No upstream decomp or game files are copied; the
    # "checkout" is a marker file plus synthetic config trees.
    $fakeCheckout = Join-Path $tmp 'fake-checkout'
    $fixtureCommit = 'cafebabecafebabecafebabecafebabecafebabe'
    $arm9Dir = Join-Path $fakeCheckout 'config\usa\arm9'
    $itcmDir = Join-Path $arm9Dir 'itcm'
    $ov777Dir = Join-Path $arm9Dir 'overlays\ov777'
    foreach ($dir in @($arm9Dir, $itcmDir, $ov777Dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Set-Content -LiteralPath (Join-Path $fakeCheckout 'commit.txt') -Value $fixtureCommit -Encoding ASCII

    function Write-FixtureFile([string]$Path,[string]$Text,[bool]$Crlf) {
        $dir = Split-Path -Parent $Path
        if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $content = if ($Crlf) { $Text -replace "`n", "`r`n" } else { $Text }
        [IO.File]::WriteAllText($Path, $content, (New-Object Text.UTF8Encoding($false)))
    }

    function Get-NormalizedSha256([string]$Path) {
        $bytes = [IO.File]::ReadAllBytes($Path)
        $stream = New-Object IO.MemoryStream
        for ($i = 0; $i -lt $bytes.Length; $i++) {
            if ($bytes[$i] -eq 13 -and ($i + 1) -lt $bytes.Length -and $bytes[$i + 1] -eq 10) { continue }
            $stream.WriteByte($bytes[$i])
        }
        $sha = [Security.Cryptography.SHA256]::Create()
        $hash = $sha.ComputeHash($stream.ToArray())
        return ([BitConverter]::ToString($hash) -replace '-','').ToLowerInvariant()
    }

    function New-SourceFixture([string]$RelPath,[string[]]$Lines,[bool]$Crlf) {
        $path = Join-Path $fakeCheckout ($RelPath -replace '/','\')
        Write-FixtureFile $path (($Lines -join "`n") + "`n") $Crlf
        return (Get-NormalizedSha256 $path)
    }

    # Real-format symbols.txt fixtures (kind:function(...) / kind:data(...)).
    $arm9SymbolText = @(
        'alpha_func kind:function(thumb,size=0x8) addr:0x02000100'
        'GammaFunc kind:function(thumb,size=0x8) addr:0x02000120'
        'dupe_func kind:function(arm,size=0x10) addr:0x02000140'
        'dupe_func kind:function(thumb,size=0x4) addr:0x02000148'
        'late_func kind:function(arm,size=0x10) addr:0x02000160'
        'delta_func kind:function(arm,size=0x4) addr:0x02000174'
        'epsilon_func kind:function(thumb,size=0x4) addr:0x02000188'
        'zeta_func kind:function(thumb,size=0x4) addr:0x02000190'
        '_ZN7FakeBox7DoWorkEv kind:function(arm,size=0x30) addr:0x020001a0'
        'missing_src_func kind:function(thumb,size=0x4) addr:0x020001d8'
        'hash_func kind:function(thumb,size=0x4) addr:0x020001e8'
        'bounds_func kind:function(thumb,size=0x4) addr:0x020001f8'
        'kind_data kind:data(byte[16]) addr:0x02000200'
        'amb_a_func kind:function(arm,size=0x8) addr:0x02000330'
    ) -join "`n"
    Write-FixtureFile (Join-Path $arm9Dir 'symbols.txt') ($arm9SymbolText + "`n") $false
    Write-FixtureFile (Join-Path $itcmDir 'symbols.txt') ("itcm_func kind:function(arm,size=0x4) addr:0x01ff8000`n") $false
    Write-FixtureFile (Join-Path $ov777Dir 'symbols.txt') ("ov777_func kind:function(arm,size=0x8) addr:0x021e0000`n") $false

    # Real-format delinks.txt fixtures: global header sections, // comments,
    # complete, multi-section file blocks (one with two .text ranges).
    $arm9DelinkText = @(
        '    .text start:0x02000000 end:0x02001000 kind:code align:32'
        '    .data start:0x02000200 end:0x02000210 kind:data align:4'
        '//    complete'
        '//    .text start:0x02000900 end:0x02000910'
        ''
        'src/alpha_case.cpp:'
        '    complete'
        '    .text start:0x02000100 end:0x02000110'
        ''
        'src/gamma_case.cpp:'
        '    complete'
        '    .text start:0x02000120 end:0x02000130'
        ''
        'src/dupe_case.cpp:'
        '    complete'
        '    .text start:0x02000140 end:0x02000150'
        ''
        'src/late_case.cpp:'
        '    complete'
        '    .text start:0x02000150 end:0x02000160'
        '    .text start:0x02000160 end:0x02000170'
        ''
        'src/delta_case.cpp:'
        '    complete'
        '    .text start:0x02000170 end:0x02000180'
        ''
        'src/zeta_case.cpp:'
        '    complete'
        '    .text start:0x02000198 end:0x020001a0'
        ''
        'src/mangled_case.cpp:'
        '    complete'
        '    .text start:0x020001a0 end:0x020001d0'
        '    .data start:0x02000200 end:0x02000210'
        ''
        'src/missing_case_file.cpp:'
        '    complete'
        '    .text start:0x020001d0 end:0x020001e0'
        ''
        'src/hash_case.cpp:'
        '    complete'
        '    .text start:0x020001e0 end:0x020001f0'
        ''
        'src/bounds_case.cpp:'
        '    complete'
        '    .text start:0x020001f0 end:0x02000200'
        ''
        'src/amb_a.cpp:'
        '    complete'
        '    .text start:0x02000300 end:0x02000340'
        ''
        'src/amb_b.cpp:'
        '    complete'
        '    .text start:0x02000320 end:0x02000360'
    ) -join "`n"
    Write-FixtureFile (Join-Path $arm9Dir 'delinks.txt') ($arm9DelinkText + "`n") $false
    Write-FixtureFile (Join-Path $itcmDir 'delinks.txt') ("src/itcm_case.cpp:`n    complete`n    .text start:0x01ff8000 end:0x01ff8004`n") $false
    Write-FixtureFile (Join-Path $ov777Dir 'delinks.txt') ("src/ov777_case.cpp:`n    complete`n    .text start:0x021e0000 end:0x021e0008`n") $false

    # Source fixtures (some CRLF on disk to exercise normalization; hashes are
    # computed from the normalized bytes). src/missing_case_file.cpp is never
    # created on purpose.
    $alphaHash = New-SourceFixture 'src/alpha_case.cpp' @('alpha line one','MARKER_ALPHA_CONTENT','alpha line three','alpha line four','alpha line five','alpha line six','alpha line seven','alpha line eight','alpha line nine','alpha line ten') $true
    $gammaHash = New-SourceFixture 'src/gamma_case.cpp' @('gamma one','gamma two','gamma three','gamma four','gamma five','gamma six','gamma seven','gamma eight') $false
    $lateHash = New-SourceFixture 'src/late_case.cpp' @('late one','late two','late three','late four') $false
    $dupeHash = New-SourceFixture 'src/dupe_case.cpp' @('dupe one','dupe two','dupe three') $false
    $deltaHash = New-SourceFixture 'src/delta_case.cpp' @('delta one','delta two','delta three','delta four') $false
    $epsilonHash = New-SourceFixture 'src/epsilon_case.cpp' @('epsilon one','epsilon two') $false
    $zetaHash = New-SourceFixture 'src/zeta_case.cpp' @('zeta one','zeta two') $false
    $mangledHash = New-SourceFixture 'src/mangled_case.cpp' @('mangled one','mangled two','mangled three','mangled four','mangled five') $false
    $ambAHash = New-SourceFixture 'src/amb_a.cpp' @('amb a one','amb a two') $false
    $ambBHash = New-SourceFixture 'src/amb_b.cpp' @('amb b one','amb b two') $false
    $hashCaseHash = New-SourceFixture 'src/hash_case.cpp' @('hash one','hash two','hash three') $false
    $boundsHash = New-SourceFixture 'src/bounds_case.cpp' @('bounds one','bounds two','bounds three','bounds four','bounds five','bounds six') $false
    $ov777Hash = New-SourceFixture 'src/ov777_case.cpp' @('ov777 one','ov777 two') $false
    $itcmHash = New-SourceFixture 'src/itcm_case.cpp' @('itcm one','itcm two') $false
    $definitionHash = New-SourceFixture 'include/definition_fixture.h' @('#define FIXTURE_ONE 1','struct FixtureTwo { int a; };','fixture line three','fixture line four','fixture line five','fixture line six','fixture line seven','fixture line eight') $false

    function New-FixtureRef([string]$Key,[string]$Module,[string]$Symbol,[string]$BinaryStart,[string]$BinaryEnd,[string]$SourcePath,[int]$StartLine,[int]$EndLine,[string]$Hash) {
        return [ordered]@{
            Key = $Key
            Module = $Module
            Symbol = $Symbol
            BinaryStart = $BinaryStart
            BinaryEndExclusive = $BinaryEnd
            SourcePath = $SourcePath
            SourceStartLine = $StartLine
            SourceEndLine = $EndLine
            SourceSHA256 = $Hash
        }
    }

    $fixtureRepository = 'https://github.com/synthetic/fixture-decomp'
    $reviewedManifest = [ordered]@{
        SchemaVersion = 1
        Repository = $fixtureRepository
        Commit = $fixtureCommit
        Region = 'USA'
        License = 'Synthetic-Fixture-License'
        References = @(
            (New-FixtureRef 'alpha-resolved' 'arm9' 'alpha_func' '0x02000100' '0x02000108' 'src/alpha_case.cpp' 2 6 $alphaHash)
            (New-FixtureRef 'late-second-range' 'arm9' 'late_func' '0x02000160' '0x02000168' 'src/late_case.cpp' 1 2 $lateHash)
            (New-FixtureRef 'mangled-resolved' 'arm9' '_ZN7FakeBox7DoWorkEv' '0x020001a0' '0x020001c8' 'src/mangled_case.cpp' 1 3 $mangledHash)
            (New-FixtureRef 'overlay-resolved' 'ov777' 'ov777_func' '0x021e0000' '0x021e0008' 'src/ov777_case.cpp' 1 2 $ov777Hash)
            (New-FixtureRef 'itcm-resolved' 'itcm' 'itcm_func' '0x01ff8000' '0x01ff8004' 'src/itcm_case.cpp' 1 2 $itcmHash)
            (New-FixtureRef 'definition-only' 'arm9' '' '' '' 'include/definition_fixture.h' 2 5 $definitionHash)
            (New-FixtureRef 'case-diff' 'arm9' 'gammafunc' '0x02000120' '0x02000128' 'src/gamma_case.cpp' 1 4 $gammaHash)
            (New-FixtureRef 'addr-diff' 'arm9' 'delta_func' '0x02000178' '0x0200017c' 'src/delta_case.cpp' 1 3 $deltaHash)
            (New-FixtureRef 'dup-symbol' 'arm9' 'dupe_func' '0x02000140' '0x02000148' 'src/dupe_case.cpp' 1 2 $dupeHash)
            (New-FixtureRef 'no-block' 'arm9' 'epsilon_func' '0x02000188' '0x0200018c' 'src/epsilon_case.cpp' 1 1 $epsilonHash)
            (New-FixtureRef 'bad-range' 'arm9' 'zeta_func' '0x02000190' '0x02000194' 'src/zeta_case.cpp' 1 1 $zetaHash)
            (New-FixtureRef 'ambiguous-range' 'arm9' 'amb_a_func' '0x02000330' '0x02000338' 'src/amb_a.cpp' 1 1 $ambAHash)
            (New-FixtureRef 'missing-source' 'arm9' 'missing_src_func' '0x020001d8' '0x020001dc' 'src/missing_case_file.cpp' 1 1 $hashCaseHash)
            (New-FixtureRef 'hash-mismatch' 'arm9' 'hash_func' '0x020001e8' '0x020001ec' 'src/hash_case.cpp' 1 2 ('0' * 64))
            (New-FixtureRef 'lines-oob' 'arm9' 'bounds_func' '0x020001f8' '0x020001fc' 'src/bounds_case.cpp' 5 999 $boundsHash)
            (New-FixtureRef 'unknown-module' 'notamodule' 'mystery_func' '0x02000210' '0x02000214' 'include/definition_fixture.h' 2 5 $definitionHash)
        )
    }
    $reviewedManifestPath = Join-Path $tmp 'synthetic-reviewed-manifest.json'
    $reviewedManifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $reviewedManifestPath -Encoding UTF8

    $reviewedOutPath = Join-Path $tmp 'reviewed-index.json'
    $reviewed = New-DqixDecompReferenceIndex -ManifestPath $reviewedManifestPath -CheckoutPath $fakeCheckout -OutputPath $reviewedOutPath

    function Get-SymbolByKey($Index,[string]$Key) {
        $hits = @($Index.Symbols | Where-Object { $_.Key -eq $Key })
        if ($hits.Count -ne 1) { throw "FAIL (reviewed): expected exactly one symbol entry for '$Key', found $($hits.Count)." }
        return $hits[0]
    }
    function Get-RangeByKey($Index,[string]$Key) {
        $hits = @($Index.SourceRanges | Where-Object { $_.Key -eq $Key })
        if ($hits.Count -ne 1) { throw "FAIL (reviewed): expected exactly one source range for '$Key', found $($hits.Count)." }
        return $hits[0]
    }
    function Assert-UnresolvedReason($Index,[string]$Key,[string]$Reason) {
        $hits = @($Index.UnresolvedTargets | Where-Object { $_.Target -eq $Key -and $_.Reason -eq $Reason })
        if ($hits.Count -lt 1) { throw "FAIL (reviewed): expected unresolved target '$Key' with reason '$Reason'." }
        $script:reviewedChecks++
    }
    function Assert-AmbiguousReason($Index,[string]$Key,[string]$Reason) {
        $hits = @($Index.AmbiguousTargets | Where-Object { $_.Target -eq $Key -and $_.Reason -eq $Reason })
        if ($hits.Count -lt 1) { throw "FAIL (reviewed): expected ambiguous target '$Key' with reason '$Reason'." }
        $script:reviewedChecks++
    }

    # Index-level field separation, provenance, and commit binding.
    Assert-Reviewed ($reviewed.FormatVersion -eq 2) 'format version must be 2'
    Assert-Reviewed ($reviewed.Repository -eq $fixtureRepository) 'repository'
    Assert-Reviewed ($reviewed.Commit -eq $fixtureCommit) 'commit'
    Assert-Reviewed ($reviewed.Region -eq 'USA') 'region'
    Assert-Reviewed ($reviewed.Provenance.Commit -eq $fixtureCommit) 'provenance commit'
    Assert-Reviewed ($reviewed.Provenance.FormatVersion -eq 2) 'provenance format version'
    Assert-Reviewed ($reviewed.Provenance.Region -eq 'USA') 'provenance region'
    Assert-Reviewed ($reviewed.Provenance.SourceLicenseNote -match 'Synthetic-Fixture-License') 'provenance license note'
    Assert-Reviewed (-not [string]::IsNullOrWhiteSpace($reviewed.Provenance.GenerationRecipe)) 'provenance recipe'
    Assert-Reviewed ([string]::IsNullOrWhiteSpace($reviewed.Provenance.GeneratedAtUtc)) 'no wall-clock timestamp in provenance'
    Assert-Reviewed ($reviewed.ImmutableUrl -eq "https://github.com/synthetic/fixture-decomp/tree/$fixtureCommit") 'commit-bound repository url'
    Assert-Reviewed (($reviewed.Modules -join ',') -eq 'arm9,ov777,itcm') 'modules actually used'
    Assert-Reviewed (($reviewed.Overlays -join ',') -eq 'ov777') 'overlays actually used'
    Assert-Reviewed (@($reviewed.Symbols).Count -eq 15) 'symbol entry count'
    Assert-Reviewed (@($reviewed.SourceRanges).Count -eq 16) 'source range count'
    Assert-Reviewed (@($reviewed.UnresolvedTargets).Count -eq 8) 'unresolved target count'
    Assert-Reviewed (@($reviewed.AmbiguousTargets).Count -eq 2) 'ambiguous target count'
    Assert-Reviewed (@($reviewed.Symbols | Where-Object { $_.Status -eq 'resolved' }).Count -eq 11) 'resolved symbol count'
    Assert-Reviewed (@($reviewed.SourceRanges | Where-Object { $_.Status -eq 'resolved' }).Count -eq 13) 'resolved source range count'

    # Resolved case: exact symbol, exact address, distinct binary vs source-line
    # fields, commit-bound URL, and the symbol link.
    $alphaSymbol = Get-SymbolByKey $reviewed 'alpha-resolved'
    Assert-Reviewed ($alphaSymbol.Name -eq 'alpha_func') 'alpha exact name'
    Assert-Reviewed ($alphaSymbol.Address -eq '0x02000100') 'alpha exact address'
    Assert-Reviewed ($alphaSymbol.Module -eq 'arm9') 'alpha module'
    Assert-Reviewed ($alphaSymbol.Status -eq 'resolved') 'alpha symbol resolved'
    Assert-Reviewed ($alphaSymbol.Kind -eq 'function') 'alpha kind'
    Assert-Reviewed ($alphaSymbol.SourcePath -eq 'src/alpha_case.cpp') 'alpha symbol source link'
    $alphaRange = Get-RangeByKey $reviewed 'alpha-resolved'
    Assert-Reviewed ($alphaRange.Status -eq 'resolved') 'alpha range resolved'
    Assert-Reviewed ($alphaRange.Symbol -eq 'alpha_func') 'alpha range symbol link'
    Assert-Reviewed ($alphaRange.BinaryStart -eq '0x02000100' -and $alphaRange.BinaryEndExclusive -eq '0x02000108') 'alpha binary range preserved verbatim'
    Assert-Reviewed ($alphaRange.Start -eq 2 -and $alphaRange.End -eq 6) 'alpha source line numbers'
    Assert-Reviewed ($alphaRange.StartLine -eq 2 -and $alphaRange.EndLine -eq 6) 'alpha source line aliases'
    Assert-Reviewed ($alphaRange.Start -ne 0x02000100) 'binary start must not be conflated into Start'
    Assert-Reviewed ($alphaRange.SourceSHA256 -eq $alphaHash) 'alpha source hash echoed'
    Assert-Reviewed ($alphaRange.Commit -eq $fixtureCommit) 'alpha range commit'
    Assert-Reviewed ($alphaRange.ImmutableUrl -eq "https://github.com/synthetic/fixture-decomp/blob/$fixtureCommit/src/alpha_case.cpp#L2-L6") 'alpha commit-bound url'
    Assert-Reviewed ($alphaRange.Url -eq $alphaRange.ImmutableUrl) 'alpha url alias'

    $mangledSymbol = Get-SymbolByKey $reviewed 'mangled-resolved'
    Assert-Reviewed ($mangledSymbol.Name -ceq '_ZN7FakeBox7DoWorkEv') 'mangled name preserved verbatim'
    Assert-Reviewed ($mangledSymbol.Status -eq 'resolved') 'mangled symbol resolved'

    # A file block with two .text ranges resolves inside the second range.
    $lateRange = Get-RangeByKey $reviewed 'late-second-range'
    Assert-Reviewed ($lateRange.Status -eq 'resolved') 'second .text range resolves'
    Assert-Reviewed ((Get-SymbolByKey $reviewed 'late-second-range').Status -eq 'resolved') 'late symbol resolved'

    # Overlay and itcm module mapping.
    $ovSymbol = Get-SymbolByKey $reviewed 'overlay-resolved'
    Assert-Reviewed ($ovSymbol.Status -eq 'resolved' -and $ovSymbol.Module -eq 'ov777') 'overlay module resolves'
    Assert-Reviewed ((Get-RangeByKey $reviewed 'overlay-resolved').ImmutableUrl -eq "https://github.com/synthetic/fixture-decomp/blob/$fixtureCommit/src/ov777_case.cpp#L1-L2") 'overlay commit-bound url'
    $itcmSymbol = Get-SymbolByKey $reviewed 'itcm-resolved'
    Assert-Reviewed ($itcmSymbol.Status -eq 'resolved' -and $itcmSymbol.Module -eq 'itcm') 'itcm module resolves'

    # Source-only definition reference: no symbol entry, resolved source range.
    $definitionRange = Get-RangeByKey $reviewed 'definition-only'
    Assert-Reviewed ($definitionRange.Status -eq 'resolved') 'definition source-only resolves'
    Assert-Reviewed ([string]::IsNullOrWhiteSpace($definitionRange.Symbol)) 'definition has no symbol link'
    Assert-Reviewed ([string]::IsNullOrWhiteSpace($definitionRange.BinaryStart)) 'definition has no binary range'
    Assert-Reviewed ($definitionRange.ImmutableUrl -eq "https://github.com/synthetic/fixture-decomp/blob/$fixtureCommit/include/definition_fixture.h#L2-L5") 'definition url'
    Assert-Reviewed (@($reviewed.Symbols | Where-Object { [string]::IsNullOrWhiteSpace($_.Name) }).Count -eq 0) 'no empty-name symbol entries'

    # Failure cases: every reason is exact and no case-insensitive/fuzzy path
    # can ever resolve.
    Assert-Reviewed ((Get-SymbolByKey $reviewed 'case-diff').Status -eq 'unresolved') 'case-different name must not resolve'
    Assert-Reviewed ((Get-SymbolByKey $reviewed 'case-diff').Reason -eq 'no-exact-symbol') 'case-different reason'
    Assert-UnresolvedReason $reviewed 'case-diff' 'no-exact-symbol'
    Assert-Reviewed ((Get-RangeByKey $reviewed 'case-diff').Status -eq 'resolved') 'case-diff source stays independent'

    Assert-Reviewed ((Get-SymbolByKey $reviewed 'addr-diff').Status -eq 'unresolved') 'address mismatch unresolved'
    Assert-Reviewed ((Get-SymbolByKey $reviewed 'addr-diff').Reason -eq 'address-mismatch') 'address mismatch reason'
    Assert-UnresolvedReason $reviewed 'addr-diff' 'address-mismatch'

    Assert-Reviewed ((Get-SymbolByKey $reviewed 'dup-symbol').Status -eq 'ambiguous') 'duplicate symbol ambiguous'
    Assert-Reviewed ((Get-SymbolByKey $reviewed 'dup-symbol').Reason -eq 'duplicate-symbol') 'duplicate symbol reason'
    Assert-AmbiguousReason $reviewed 'dup-symbol' 'duplicate-symbol'

    Assert-Reviewed ((Get-SymbolByKey $reviewed 'no-block').Status -eq 'resolved') 'missing delinks block leaves symbol resolved'
    Assert-UnresolvedReason $reviewed 'no-block' 'delinks-block-missing'

    Assert-Reviewed ((Get-SymbolByKey $reviewed 'bad-range').Status -eq 'resolved') 'bad delinks range leaves symbol resolved'
    Assert-UnresolvedReason $reviewed 'bad-range' 'delinks-range-mismatch'

    Assert-Reviewed ((Get-SymbolByKey $reviewed 'ambiguous-range').Status -eq 'resolved') 'ambiguous delinks keeps symbol resolved'
    Assert-AmbiguousReason $reviewed 'ambiguous-range' 'ambiguous-file-range'

    $missingRange = Get-RangeByKey $reviewed 'missing-source'
    Assert-Reviewed ($missingRange.Status -eq 'unresolved' -and $missingRange.Reason -eq 'source-missing') 'source missing reason'
    Assert-Reviewed ([string]::IsNullOrWhiteSpace($missingRange.ImmutableUrl)) 'unresolved range has no url'
    Assert-UnresolvedReason $reviewed 'missing-source' 'source-missing'

    $hashRange = Get-RangeByKey $reviewed 'hash-mismatch'
    Assert-Reviewed ($hashRange.Status -eq 'unresolved' -and $hashRange.Reason -eq 'source-hash-mismatch') 'source hash mismatch reason'
    Assert-UnresolvedReason $reviewed 'hash-mismatch' 'source-hash-mismatch'

    $boundsRange = Get-RangeByKey $reviewed 'lines-oob'
    Assert-Reviewed ($boundsRange.Status -eq 'unresolved' -and $boundsRange.Reason -eq 'source-line-range-out-of-bounds') 'line bounds reason'
    Assert-UnresolvedReason $reviewed 'lines-oob' 'source-line-range-out-of-bounds'

    Assert-Reviewed ((Get-SymbolByKey $reviewed 'unknown-module').Status -eq 'unresolved') 'unknown module unresolved'
    Assert-Reviewed ((Get-SymbolByKey $reviewed 'unknown-module').Reason -eq 'unknown-module') 'unknown module reason'
    Assert-UnresolvedReason $reviewed 'unknown-module' 'unknown-module'
    Assert-Reviewed ((Get-RangeByKey $reviewed 'unknown-module').Status -eq 'resolved') 'unknown module keeps independent source check'

    foreach ($reason in @('no-exact-symbol','address-mismatch','delinks-block-missing','delinks-range-mismatch','source-missing','source-hash-mismatch','source-line-range-out-of-bounds','unknown-module')) {
        Assert-Reviewed (@($reviewed.UnresolvedTargets | Where-Object { $_.Reason -eq $reason }).Count -ge 1) "unresolved reason recorded: $reason"
    }
    Assert-Reviewed (@($reviewed.AmbiguousTargets | Where-Object { $_.Reason -eq 'duplicate-symbol' }).Count -ge 1) 'ambiguous reason recorded: duplicate-symbol'
    Assert-Reviewed (@($reviewed.AmbiguousTargets | Where-Object { $_.Reason -eq 'ambiguous-file-range' }).Count -ge 1) 'ambiguous reason recorded: ambiguous-file-range'
    Assert-Reviewed (@($reviewed.UnresolvedTargets | Where-Object { $_.Status -ne 'unresolved' }).Count -eq 0) 'unresolved target statuses'
    Assert-Reviewed (@($reviewed.AmbiguousTargets | Where-Object { $_.Status -ne 'ambiguous' }).Count -eq 0) 'ambiguous target statuses'

    # Commit mismatch: fail closed, no output file written.
    $badManifest = Get-Content -LiteralPath $reviewedManifestPath -Raw | ConvertFrom-Json
    $badManifest.Commit = 'deadbeefdeadbeefdeadbeefdeadbeefdeadbeef'
    $badManifestPath = Join-Path $tmp 'synthetic-mismatch-manifest.json'
    $badManifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $badManifestPath -Encoding UTF8
    $mismatchOutputPath = Join-Path $tmp 'mismatch-index.json'
    $mismatchDetectedReviewed = $false
    try {
        [void][DqixDecompReference]::GenerateReviewedIndex($badManifestPath, $fakeCheckout, $mismatchOutputPath)
    } catch {
        if ($_.Exception.Message -match 'mismatch') { $mismatchDetectedReviewed = $true }
    }
    Assert-Reviewed $mismatchDetectedReviewed 'reviewed commit mismatch detected'
    Assert-Reviewed (-not (Test-Path -LiteralPath $mismatchOutputPath)) 'commit mismatch writes no output file'

    # Determinism: two runs over the same inputs are byte-identical.
    $detA = Join-Path $tmp 'determinism-a.json'
    $detB = Join-Path $tmp 'determinism-b.json'
    [void][DqixDecompReference]::GenerateReviewedIndex($reviewedManifestPath, $fakeCheckout, $detA)
    [void][DqixDecompReference]::GenerateReviewedIndex($reviewedManifestPath, $fakeCheckout, $detB)
    $bytesA = [IO.File]::ReadAllBytes($detA)
    $bytesB = [IO.File]::ReadAllBytes($detB)
    Assert-Reviewed ($bytesA.Length -eq $bytesB.Length) 'determinism size'
    $identical = $true
    for ($i = 0; $i -lt $bytesA.Length; $i++) {
        if ($bytesA[$i] -ne $bytesB[$i]) { $identical = $false; break }
    }
    Assert-Reviewed $identical 'determinism bytes'
    Assert-Reviewed ($bytesA.Length -lt 100000) 'reviewed index size'
    $reviewedRaw = [IO.File]::ReadAllText($reviewedOutPath)
    Assert-Reviewed ($reviewedRaw -notmatch 'password|secret') 'no sensitive data'
    Assert-Reviewed ($reviewedRaw -notmatch 'MARKER_ALPHA_CONTENT') 'no source text bundled'
    Assert-Reviewed ($reviewedRaw -notmatch '"GeneratedAtUtc":\s+"') 'no timestamp string values'
    Assert-Reviewed ($reviewedRaw -notmatch '\d{4}-\d{2}-\d{2}T') 'no ISO timestamps anywhere'

    # Real-format parser cases (synthetic text, exact bytes preserved).
    $parsedSymbols = [DqixDecompReference]::ParseSymbolsText("thumb_sym kind:function(thumb,size=0x4) addr:0x0200006a`ndata_sym kind:data(byte[104]) addr:0x02000000`n_ZN7Model3D7SetTEX0EP8NSBXXTex kind:function(arm,size=0x8) addr:0x02001234", 'arm9')
    Assert-Reviewed ($parsedSymbols.Count -eq 3) 'parser symbol count'
    Assert-Reviewed ($parsedSymbols[0].Name -eq 'thumb_sym' -and $parsedSymbols[0].Address -eq '0x0200006a') 'parser function symbol'
    Assert-Reviewed ($parsedSymbols[0].Kind -eq 'function') 'parser function kind'
    Assert-Reviewed ($parsedSymbols[1].Kind -eq 'data' -and $parsedSymbols[1].Address -eq '0x02000000') 'parser data kind'
    Assert-Reviewed ($parsedSymbols[2].Name -ceq '_ZN7Model3D7SetTEX0EP8NSBXXTex') 'parser mangled name verbatim'

    $blockText = "    .text start:0x02000000 end:0x02001000 kind:code align:32`n//    complete`n//    .text start:0x02000900 end:0x02000910`n`nsrc/one.cpp:`n    complete`n    .text start:0x02000100 end:0x02000110`n`nsrc/two.cpp:`n    .text start:0x02000200 end:0x02000210`n    .text start:0x02000210 end:0x02000220`n"
    $parsedBlocks = [DqixDecompReference]::ParseDelinksBlocks($blockText)
    Assert-Reviewed ($parsedBlocks.Count -eq 2) 'delinks block count'
    Assert-Reviewed ($parsedBlocks[0].Path -eq 'src/one.cpp' -and $parsedBlocks[0].Ranges.Count -eq 1) 'global sections not attached'
    Assert-Reviewed ($parsedBlocks[1].Ranges.Count -eq 2) 'two .text ranges parsed'
    Assert-Reviewed ($parsedBlocks[1].Ranges[1].Kind -eq '.text' -and $parsedBlocks[1].Ranges[1].Start -eq 0x02000210) 'second range values'
    $globalAttached = $false
    foreach ($block in $parsedBlocks) {
        foreach ($range in $block.Ranges) {
            if ($range.Start -eq 0x02000000) { $globalAttached = $true }
        }
    }
    Assert-Reviewed (-not $globalAttached) 'global header range never attached to a file'

    Write-Host "DqixDecompReference test passed. Legacy checks: $legacyChecks; reviewed generator checks: $reviewedChecks; total: $($legacyChecks + $reviewedChecks)."
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
