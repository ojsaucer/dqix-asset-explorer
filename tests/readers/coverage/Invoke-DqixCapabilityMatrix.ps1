# Capability matrix: one row per resource occurrence, eight directive fields.
#
# Read-only. It joins the census with the refusal study and the PAC measure, and fills each field
# from a rule, not from an impression. Vocabulary:
#   yes | no | not tested | unchecked | not proved (a structure that fits but is not shown to mean anything)
# A family claim is only `yes` when at least one measured example backs it; the example count is in
# claim_basis, and families with fewer than three are listed in the summary.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RefusalCsv,
    [string]$PacCsv,
    [string]$ChainRefusedCsv,
    [string]$SdatCsv,
    [string]$SampleCsv,
    [string]$SpriteCsv,
    [string]$TextureKindCsv,
    [string]$TextShapeCsv,
    [string]$TextBankCsv,
    [string]$NoShapeCsv,
    [string]$UnnamedCsv,
    [string]$BeffShapeCsv,
    [string]$Out = (Join-Path $env:TEMP 'a03-matrix')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

$rows = @(Import-Csv -LiteralPath $Census)
$ref = @{}
foreach ($r in (Import-Csv -LiteralPath $RefusalCsv)) { if (-not $ref.ContainsKey($r.path)) { $ref[$r.path] = $r } }
$pac = @{}
if ($PacCsv -and (Test-Path -LiteralPath $PacCsv)) {
    foreach ($p in (Import-Csv -LiteralPath $PacCsv)) { if (-not $pac.ContainsKey($p.path)) { $pac[$p.path] = $p } }
}
# Sampled rows carry a measured probe. Only a probe that proves a structure promotes the row.
$sampleProbe = @{}
if ($SampleCsv -and (Test-Path -LiteralPath $SampleCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $SampleCsv)) { if (-not $sampleProbe.ContainsKey($s.path)) { $sampleProbe[$s.path] = $s.probe } }
}
# Rows a reader loaded, rows split by their measured stamp, and text rows by their proved shape.
$spriteLoad = @{}
if ($SpriteCsv -and (Test-Path -LiteralPath $SpriteCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $SpriteCsv)) { $spriteLoad[$s.path] = $s }
}
$textureKind = @{}
if ($TextureKindCsv -and (Test-Path -LiteralPath $TextureKindCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $TextureKindCsv)) { $textureKind[$s.path] = [string]$s.probe }
}
$textShape = @{}
if ($TextShapeCsv -and (Test-Path -LiteralPath $TextShapeCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $TextShapeCsv)) { $textShape[$s.path] = $s }
}
$textBank = @{}
if ($TextBankCsv -and (Test-Path -LiteralPath $TextBankCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $TextBankCsv)) { $textBank[$s.path] = $s }
}
$noShapeFit = @{}
if ($NoShapeCsv -and (Test-Path -LiteralPath $NoShapeCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $NoShapeCsv)) { $noShapeFit[$s.path] = [string]$s.fit }
}
$unnamed = @{}
if ($UnnamedCsv -and (Test-Path -LiteralPath $UnnamedCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $UnnamedCsv)) { $unnamed[$s.path] = $s }
}
$beffShape = @{}
if ($BeffShapeCsv -and (Test-Path -LiteralPath $BeffShapeCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $BeffShapeCsv)) { $beffShape[$s.path] = $s }
}

# Whole families where a reader was run over every row and parsed all of them.
$familyEvidence = @{
    'battle-action' = @{ decoded = 'yes'; basis = 'reader: 930 of 930 parsed, 1,868 sections, 115,107 records' }
}

# `.pac` rows the census reads and the chain rule refuses: NARC at offset 5 (members) or 0 (physical).
$narcAt5 = New-Object 'System.Collections.Generic.HashSet[string]'
$narcAt0 = New-Object 'System.Collections.Generic.HashSet[string]'
if ($ChainRefusedCsv -and (Test-Path -LiteralPath $ChainRefusedCsv)) {
    foreach ($c in (Import-Csv -LiteralPath $ChainRefusedCsv)) {
        if ($c.layer -eq 'member') { [void]$narcAt5.Add($c.path) } else { [void]$narcAt0.Add($c.path) }
    }
}

# Measured export evidence, 2026-12-12. Each entry names the run and the count it produced.
$fmt = @{
    'text'           = @{ std = 'not tested'; limit = 'The text export read 177 of 303 files (16,888 strings, re-read 6,245/6,245 rows), but which of the 24,009 rows those files are is not proved, so no row is claimed here.'; basis = '177 of 303 files read (Invoke-DqixTextExport); row mapping not proved'; evidence = 'texts.csv, texts.json' }
    'data-table'     = @{ std = 'yes'; limit = 'Typed records only. Rows are widened to named columns; fields whose meaning is unproved are exported as raw numbers.'; basis = '5,050 records, 0 failures (Invoke-DqixItemSideExport)'; evidence = 'item-side-tables.csv, item-side-tables.json' }
    'texture'        = @{ std = 'yes'; limit = 'PNG replaces the NDS palette and tile bytes. The original NCLR/NSCR bytes and palette order are lost; alpha is inferred from the NDS color mode.'; basis = '11,326 PNG in TEXTURE_2D, 31,922 in TEXTURE_LIBRARY in the prepared build; 1 checked (PNG signature, IHDR 8x8 RGBA)'; evidence = 'prepared build TEXTURE_2D / TEXTURE_LIBRARY' }
    'texture-member' = @{ std = 'not tested'; limit = 'PNG export is claimed for the texture family only. A member texture was not checked here.'; basis = 'not checked by this agent'; evidence = '' }
    'sprite'         = @{ std = 'not tested'; limit = 'PNG export is claimed for the texture family only. A sprite sheet was not checked here.'; basis = 'not checked by this agent'; evidence = '' }
    'model'          = @{ std = 'not tested'; limit = 'The glTF writer belongs to Agent 3; I did not run it. glTF cannot carry NDS SBC/NSBTA-specific attributes.'; basis = 'not run by this agent'; evidence = '' }
    'animation'      = @{ std = 'not tested'; limit = 'GIF export belongs to Agent 4; I did not run it. GIF has no per-joint transform channel.'; basis = 'not run by this agent'; evidence = '' }
    'package'        = @{ std = 'no'; limit = 'A container has no standard interchange format. Export is the member list plus each member at its original bytes.'; basis = 'no standard format exists for NARC/PAC/GP2 wrappers'; evidence = '' }
    'script'         = @{ std = 'no'; limit = 'Game bytecode. No standard format exists; export is the original bytes plus a read-only disassembly listing.'; basis = 'no standard format exists'; evidence = '' }
    'event-script'   = @{ std = 'no'; limit = 'Game bytecode. No standard format exists; export is the original bytes.'; basis = 'no standard format exists'; evidence = '' }
    'collision'      = @{ std = 'no'; limit = 'Grid data with no standard format. Original bytes only.'; basis = 'no standard format exists'; evidence = '' }
    'map'            = @{ std = 'no'; limit = 'No standard map format. Placement is written as CSV rows; geometry is not.'; basis = 'map extent measured, no export run'; evidence = '' }
    'battle-action'  = @{ std = 'no'; limit = 'No standard format. Original bytes plus CSV when the table reader is run.'; basis = 'reader exists, export not run by me'; evidence = '' }
    'screen-layer'   = @{ std = 'no'; limit = 'No standard format. Original bytes only.'; basis = 'no export run'; evidence = '' }
    'minimap'        = @{ std = 'no'; limit = 'No standard format. Original bytes only.'; basis = 'no export run'; evidence = '' }
    'cell'           = @{ std = 'no'; limit = 'No standard format. Original bytes only.'; basis = 'no export run'; evidence = '' }
    'effect-table'   = @{ std = 'no'; limit = 'No standard format. Original bytes only.'; basis = 'no export run'; evidence = '' }
    'unknown'        = @{ std = 'no'; limit = 'Family not identified, so no export is claimed.'; basis = 'unidentified'; evidence = '' }
}
$previewNeverTested = @('text', 'texture', 'texture-member', 'sprite', 'model', 'animation', 'map', 'screen-layer', 'minimap', 'cell')

# How many rows of each family this agent measured itself. A family claim that rests on fewer than
# three examples is named in the summary, never extended from one case.
$examples = @{
    'text'     = 177
    'data-table' = 5050
    'texture'  = 1
    'animation' = 478
    'package'  = 121
    'audio-entry' = 5131
}

function Decoded($r) {
    $s = [string]$r.structure
    if ($narcAt5.Contains($r.path)) { return 'not proved' }
    if ($narcAt0.Contains($r.path)) { return 'yes' }
    if ($s -eq 'ok') { return 'yes' }
    if ($s -eq 'wrapped') { return 'yes' }
    if ($s -eq 'unchecked') { return 'unchecked' }
    if ($s -ne 'refused') { return 'unchecked' }
    $class = ''
    if ($ref.ContainsKey($r.path)) { $class = [string]$ref[$r.path].class }
    switch ($class) {
        'lz10-decoded' { return 'yes' }
        'lz10-decoded-is-file-size' { return 'yes' }
        'pac-chain' { if ([string]$r.path -match '\.pac$') { return 'not proved' } else { return 'yes' } }
        'pac-shaped-only' { return 'not proved' }
        'gpc-prefixed' { return 'no' }
        'bit-length-prefixed' { return 'no' }
        'plain-table' { return 'no' }
        default { return 'no' }
    }
}

$rowsOut = New-Object System.Collections.Generic.List[object]
foreach ($r in $rows) {
    $f = [string]$r.family
    $g = $fmt[$f]
    if (-not $g) { $g = @{ std = 'no'; limit = 'No export claimed for this family.'; basis = 'no measured example'; evidence = '' } }
    $decoded = Decoded $r
    $refusalReason = ''
    if ([string]$r.structure -eq 'refused') {
        $refusalReason = [string]$r.structure_detail
        if ($ref.ContainsKey($r.path)) { $refusalReason = $refusalReason + ' | class ' + [string]$ref[$r.path].class }
    }
    if ($narcAt5.Contains($r.path)) { $refusalReason = 'bit-length wrapper (u32 >> 3 = size, flags 0x1, zero byte) over a NARC at offset 5; the wrapper meaning is not proved' }
    $decodeBasis = 'census rule'
    if ($decoded -eq 'unchecked') { $decodeBasis = '-' }
    if ($decoded -eq 'not proved') { $decodeBasis = 'field checks only' }
    if ([string]$r.structure -eq 'refused' -and $ref.ContainsKey($r.path)) {
        $cls = [string]$ref[$r.path].class
        if ($cls -like 'lz10-decoded*' -or $cls -eq 'pac-chain') { $decodeBasis = 'measured here' }
    }
    # A sampled row is promoted on its own probe and nothing else. It never promotes a family.
    if ($sampleProbe.ContainsKey($r.path)) {
        $p = [string]$sampleProbe[$r.path]
        if ($p -eq 'LZ10 decodes') { $decoded = 'yes'; $decodeBasis = 'sampled here (LZ10 decodes)' }
        elseif ($p -eq 'stamp=CHAR' -or $p -eq 'stamp=PALT' -or $p -eq 'stamp=SCRN' -or $p -eq 'stamp=NCER') { $decoded = 'yes'; $decodeBasis = 'sampled here (' + $p + ')' }
    }
    # A whole family is promoted only when a reader was run over every row and parsed all of them.
    if ($familyEvidence.ContainsKey($f)) {
        $decoded = $familyEvidence[$f].decoded
        $decodeBasis = $familyEvidence[$f].basis
    }
    # map: the LZ10 layer is proved, the payload is not. The family stays `not proved` for it.
    if ($f -eq 'map') {
        $decoded = 'not proved'
        $decodeBasis = 'LZ10 wrapper proved on 24 of 24; payload not decoded'
    }
    # sprite: promoted only where the app loader returned.
    if ($spriteLoad.ContainsKey($r.path)) {
        $s = $spriteLoad[$r.path]
        if ([string]$s.status -eq 'loaded' -or [string]$s.status -eq 'loaded-after-wrapper') {
            $decoded = 'yes'; $decodeBasis = 'parsed by the app sprite loader, 1448 of 1526'
        }
    }
    # texture-member: split by the stamp the row really carries, not by the family name.
    if ($textureKind.ContainsKey($r.path)) {
        $k = $textureKind[$r.path]
        switch ($k) {
            'NARC@5' { $f = 'texture-member-narc'; $decoded = 'yes'; $decodeBasis = 'sampled here (NARC at offset 5, all rows measured)' }
            'stamp=SCRN' { $f = 'texture-screen'; $decoded = 'yes'; $decodeBasis = 'sampled here (stamp SCRN, all rows measured)' }
            'stamp=CHAR' { $f = 'texture-char'; $decoded = 'yes'; $decodeBasis = 'sampled here (stamp CHAR, all rows measured)' }
            'stamp=PALT' { $f = 'texture-palette'; $decoded = 'yes'; $decodeBasis = 'sampled here (stamp PALT, all rows measured)' }
            'stamp=RLCN' { $f = 'texture-rect'; $decoded = 'yes'; $decodeBasis = 'sampled here (stamp RLCN, all rows measured)' }
            'stamp=RGCN' { $f = 'texture-rect'; $decoded = 'yes'; $decodeBasis = 'sampled here (stamp RGCN, all rows measured)' }
            'LZ10 decodes' { $f = 'texture-member-lz10'; $decoded = 'not proved'; $decodeBasis = 'LZ10 wrapper proved; payload not decoded' }
            'size-x8-wrapper' { $f = 'texture-member-wrapper'; $decoded = 'not proved'; $decodeBasis = 'size-x8 wrapper proved; payload not decoded' }
            default { $f = 'texture-member-no-shape'; $decoded = 'unchecked'; $decodeBasis = '-' }
        }
    }
    # text: the bank reader decides, and a wrapper is not content.
    if ($textBank.ContainsKey($r.path)) {
        $b = $textBank[$r.path]
        switch ([string]$b.shape) {
            'bstr' { $decoded = 'yes'; $decodeBasis = 'bstr framing (text at +12), the framing the text export reads, 8421 rows' }
            'count-text-offset' { $decoded = 'yes'; $decodeBasis = 'count + text-offset header proved, 434 rows' }
            'size-x8-wrapper' { $decoded = 'not proved'; $decodeBasis = 'size-x8 wrapper proved; payload not decoded' }
            default {
                # The name must say what the bytes are: these are scenario/event scripts, not text banks.
                $f = 'scenario-script'
                $decodeBasis = 'no text framing fits; markup and inline strings on 13550 of 15071 rows, SB2 magic on 0'
            }
        }
    }
    # the old `unknown` family: the name must say what the bytes are, so it splits in two.
    if ($f -eq 'unknown' -and $unnamed.ContainsKey($r.path)) {
        $u = $unnamed[$r.path]
        switch ([string]$u.shape) {
            'bstr' { $f = 'text-unnamed'; $decoded = 'yes'; $decodeBasis = 'bstr framing (text at +12) proved on this row' }
            'count-text-offset' { $f = 'text-unnamed'; $decoded = 'yes'; $decodeBasis = 'count + text-offset header proved on this row' }
            default { $f = 'unnamed-bytes'; $decoded = 'unchecked'; $decodeBasis = 'no framing fits; name says only that the bytes are unnamed' }
        }
    }
    # .beff: a 4-byte head and 36 records of 16 bytes, proved on 4 of 4 580-byte rows.
    if ($beffShape.ContainsKey($r.path)) {
        $decoded = 'not proved'
        $decodeBasis = 'head 4 bytes + 36 records of 16 bytes, proved on 4 of 4 580-byte rows; fields not proved'
    }
    # texture-member rows with no stamp: the layout tests say which, if any, fits.
    if ($textureKind.ContainsKey($r.path) -and $f -eq 'texture-member-no-shape' -and $noShapeFit.ContainsKey($r.path)) {
        $fit = $noShapeFit[$r.path]
        if ($fit -like 'count-at-zero*') { $f = 'texture-member-table'; $decoded = 'yes'; $decodeBasis = 'count-at-zero table fits; first two offsets inside the row' }
        elseif ($fit -eq 'u16-table') { $decoded = 'not proved'; $decodeBasis = 'u16 table (many distinct values, no offset structure)' }
        elseif ($fit -eq 'offset-table') { $decoded = 'not proved'; $decodeBasis = 'offset table fits; records not decoded' }
    }
    # Names that say what the bytes are, measured by extension on the unchecked remainder. These run
    # last so a row promoted by a layout test keeps its proved name.
    if ($decoded -eq 'unchecked' -and $f -eq 'texture-member-no-shape' -and [string]$r.path -match '\.bcfg$') {
        $f = 'bcfg-config'; $decodeBasis = 'binary config, head 01 xx 00 00; no framing fits'
    }
    if ($decoded -eq 'unchecked' -and $f -eq 'unnamed-bytes' -and [string]$r.path -match '\.svn/') {
        $f = 'svn-metadata'; $decodeBasis = 'SVN repository file inside the archive (.svn/), not a game resource'
    }
    $rowsOut.Add([pscustomobject]@{
            occurrence_id              = $r.occurrence_id
            layer                      = $r.layer
            path                       = $r.path
            family                     = $f
            discovered                 = 'yes'
            identified                 = $(if ($f -eq 'unknown' -or $f -eq 'unnamed-bytes') { 'no' } else { 'yes' })
            structurally_decoded       = $decoded
            decode_basis               = $decodeBasis
            previewable                = $(if ($previewNeverTested -contains $f) { 'not tested' } else { 'no' })
            original_byte_exportable   = 'yes'
            standard_format_exportable = $g.std
            fidelity_limits            = $g.limit
            refusal_reason             = $refusalReason
            claim_basis                = $g.basis
            evidence                   = $g.evidence
        })
}
# SDAT entries: the audio population the census cannot see, added as its own family.
$sdatRows = 0
if ($SdatCsv -and (Test-Path -LiteralPath $SdatCsv)) {
    foreach ($s in (Import-Csv -LiteralPath $SdatCsv)) {
        $kinds = [ordered]@{
            'sequence'         = [int]$s.sequences
            'sequence-archive' = [int]$s.sequence_archives
            'bank'             = [int]$s.banks
            'wave-archive'     = [int]$s.wave_archives
            'sample'           = [int]$s.samples
            'stream'           = [int]$s.streams
        }
        foreach ($k in $kinds.Keys) {
            $count = $kinds[$k]
            # Only sequences, sequence archives, samples and streams have a measured standard export.
            $std = 'no'; $limit = 'A container list entry has no standard interchange format; the stored bytes are kept.'
            if ($k -eq 'sequence' -or $k -eq 'sequence-archive' -or $k -eq 'sample' -or $k -eq 'stream') {
                $std = 'yes'; $limit = 'WAV is a render, not the stored bytes; 17 notes of music sequence 1 have no key range and stay silent.'
            }
            for ($i = 1; $i -le $count; $i++) {
                $oid = 'sdat:' + $s.path + ':' + $k + ':' + $i
                $spath = $s.path + '#' + $k + '[' + $i + ']'
                $rowsOut.Add([pscustomobject]@{
                        occurrence_id              = $oid
                        layer                      = 'sdat'
                        path                       = $spath
                        family                     = 'audio-entry'
                        discovered                 = 'yes'
                        identified                 = 'yes'
                        structurally_decoded       = 'yes'
                        decode_basis               = 'measured here (SDAT list)'
                        previewable                = 'not tested'
                        original_byte_exportable   = 'yes'
                        standard_format_exportable = $std
                        fidelity_limits            = $limit
                        refusal_reason             = ''
                        claim_basis                = "SDAT list count from $($s.path)"
                        evidence                   = 'sdat-inventory.csv'
                    })
                $sdatRows++
            }
        }
    }
}
$csvPath = Join-Path $Out 'capability-matrix.csv'
$rowsOut | Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding UTF8

# Family summary: counts per status, so a family claim can be read without opening 70,211 rows.
$summary = foreach ($grp in ($rowsOut | Group-Object family | Sort-Object Count -Descending)) {
    $first = $grp.Group[0]
    [pscustomobject]@{
        family                     = $grp.Name
        rows                       = $grp.Count
        structurally_decoded_yes   = @($grp.Group | Where-Object { $_.structurally_decoded -eq 'yes' }).Count
        structurally_decoded_notp  = @($grp.Group | Where-Object { $_.structurally_decoded -eq 'not proved' }).Count
        structurally_decoded_no    = @($grp.Group | Where-Object { $_.structurally_decoded -eq 'no' }).Count
        unchecked                  = @($grp.Group | Where-Object { $_.structurally_decoded -eq 'unchecked' }).Count
        measured_here              = @($grp.Group | Where-Object { $_.decode_basis -eq 'measured here' }).Count
        measured_examples          = $(if ($examples.ContainsKey($grp.Name)) { $examples[$grp.Name] } else { 0 })
        previewable                = $first.previewable
        standard_format_exportable = $first.standard_format_exportable
        claim_basis                = $first.claim_basis
    }
}
$summary | Export-Csv -LiteralPath (Join-Path $Out 'capability-by-family.csv') -NoTypeInformation -Encoding UTF8

$totals = [pscustomobject]@{
    schema            = 'dqix-capability-matrix-1'
    rows              = $rowsOut.Count
    census_rows       = $rows.Count
    sdat_rows         = $sdatRows
    identified_yes    = @($rowsOut | Where-Object { $_.identified -eq 'yes' }).Count
    decoded_yes       = @($rowsOut | Where-Object { $_.structurally_decoded -eq 'yes' }).Count
    decoded_notproved = @($rowsOut | Where-Object { $_.structurally_decoded -eq 'not proved' }).Count
    decoded_no        = @($rowsOut | Where-Object { $_.structurally_decoded -eq 'no' }).Count
    unchecked         = @($rowsOut | Where-Object { $_.structurally_decoded -eq 'unchecked' }).Count
    std_yes           = @($rowsOut | Where-Object { $_.standard_format_exportable -eq 'yes' }).Count
    std_not_tested    = @($rowsOut | Where-Object { $_.standard_format_exportable -eq 'not tested' }).Count
    std_no            = @($rowsOut | Where-Object { $_.standard_format_exportable -eq 'no' }).Count
    families          = @($summary).Count
    families_under_three_examples = @($summary | Where-Object { $_.family -notin $examples.Keys -or $examples[$_.family] -lt 3 } | ForEach-Object { $_.family })
}
$totals | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'capability-totals.json') -Encoding UTF8
$totals | ConvertTo-Json | Write-Output
$summary | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
exit 0
