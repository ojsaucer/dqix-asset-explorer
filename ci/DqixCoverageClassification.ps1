# Classification schema for the canonical coverage ledger. The first 48 fields
# retain the probe evidence. The new fields describe its coverage applicability.
$DqixClassificationColumns = @('resource_identity','resource_identification','resource_understanding','visual_preview','applicable_converted_export','coverage_exclusion','range_offset')
$DqixClassificationProof = '52e74d3:docs/workbench/proof-pack-coverage-gaps-2026-12-26.md'

function Get-DqixPlaceholderEvidence([string]$RepoRoot) {
    $manifest = Join-Path $RepoRoot 'docs/workbench/export-coverage-completion-manifest-2026-12-23.tsv'
    if ((Get-FileHash -LiteralPath $manifest).Hash -ne 'B57D79ED1F502378F1F914F1B673CC3532C4B1519DDAD61104DDAE774F76A1BA') {
        throw 'The accepted empty-placeholder evidence manifest changed'
    }
    $proof = @{}
    foreach ($row in (Import-Csv -LiteralPath $manifest -Delimiter "`t")) {
        if ($row.refusal_group -ne 'placeholder-16b') { continue }
        if ($row.status -ne 'refused' -or $row.size_bytes -ne '16' -or
            $row.content_sha256 -notmatch '^[0-9a-f]{64}$' -or $proof.ContainsKey($row.resource_id)) {
            throw 'Invalid empty-placeholder evidence'
        }
        $proof.Add($row.resource_id, $row.content_sha256)
    }
    if ($proof.Count -ne 250 -or @($proof.Values | Sort-Object -Unique).Count -ne 1) { throw 'Expected 250 matching empty-placeholder occurrences' }
    return $proof
}

function Get-DqixClassificationFields($Fields, $Columns, $Placeholders) {
    $id = $Fields[$Columns.resource_id]
    $identity = 'resource'
    $identified = switch ($Fields[$Columns.classification_status]) {
        identified { 'yes' }
        probable { 'probable' }
        default { 'unresolved' }
    }
    $understood = 'not_verified'
    $preview = 'not_measured'
    $converted = $Fields[$Columns.converted_export_common_format]
    $reason = ''
    $offset = ''
    if ($Fields[$Columns.non_gap] -eq '0') {
        if ($id -notmatch '^gap:0x[0-9a-f]{8}$') { throw "Invalid range ID $id" }
        $offset = $id.Substring(4)
        switch ($id) {
            'gap:0x00000200' { $identity = 'extended_header_metadata'; $reason = 'proven_platform_metadata' }
            'gap:0x0F5F7C3C' { $identity = 'erased_rom_tail'; $reason = 'proven_erased_rom_tail' }
            default { $identity = 'alignment_padding'; $reason = 'proven_erased_alignment_padding' }
        }
    } elseif ($Placeholders.ContainsKey($id)) {
        if ($Fields[$Columns.content_sha256] -cne $Placeholders[$id] -or $Fields[$Columns.size_bytes] -ne '16' -or
            $Fields[$Columns.raw_export] -ne 'yes' -or $Fields[$Columns.raw_export_hash_match] -ne 'yes') {
            throw "Placeholder identity or raw integrity differs for $id"
        }
        $identity = 'empty_placeholder'
        $reason = 'independently_verified_payload_free'
    }
    if ($reason) {
        $identified = $understood = 'yes'
        $preview = $converted = 'not_applicable'
    } else {
        if ($converted -eq 'not_applicable') { $converted = 'not_run' }
        if ($Fields[$Columns.preview] -eq 'no') { $preview = 'no' }
        elseif ($Fields[$Columns.preview] -eq 'yes' -and $Fields[$Columns.pixel_state] -eq 'rendered' -and
            $Fields[$Columns.preview_state] -in @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded')) { $preview = 'yes' }
    }
    return @($identity,$identified,$understood,$preview,$converted,$reason,$offset)
}

function Read-DqixCoverageClassification([string]$LedgerPath, $Placeholders, [string]$OutputPath = '') {
    Add-Type -AssemblyName Microsoft.VisualBasic
    $parser = [Microsoft.VisualBasic.FileIO.TextFieldParser]::new($LedgerPath)
    $parser.SetDelimiters(',')
    $parser.TrimWhiteSpace = $false
    $writer = $null
    $totals = [ordered]@{
        Evidence = $DqixClassificationProof
        InventoryRows = 0
        Identity = [ordered]@{ resource=0; alignment_padding=0; erased_rom_tail=0; extended_header_metadata=0; empty_placeholder=0 }
        Identification = [ordered]@{ yes=0; probable=0; unresolved=0 }
        Understanding = [ordered]@{ yes=0; not_verified=0 }
        ApplicableVisualPreview = [ordered]@{ yes=0; no=0; not_measured=0; not_applicable=0 }
        ApplicableConvertedExport = [ordered]@{ yes=0; no=0; not_run=0; not_applicable=0 }
        RawExportAndHashIntegrity = [ordered]@{ yes=0; unverified=0 }
        TextureMembers = [ordered]@{ rows=0; preview_refused=0; common_export_refused=0; export_refused_preview_pass=0; revoked_blank=0 }
        Relationships = [ordered]@{ EquipmentWithoutOwnNumberModel=233; EquipmentDefinitions=944; ToolsWithoutDedicatedModel=234; ToolDefinitions=234; MissingIconLinks=384; IconEntityDefinitions=2122; UniqueItemsWithMissingIcon=193; UniqueItemDefinitions=1178; AreasWithoutAdmitted2DLink=219; AreaDefinitions=669; BlockedAmongUnlinked=5 }
        VisualFidelity = [ordered]@{ ProvenWholeSet=$false; HistoricalBindingExceptionModels=117; HistoricalBindingExceptionParts=183; VisiblePinkModels=116; VisiblePinkParts=182 }
        ArbitraryAbsoluteRomReadsVerified = $false
    }
    try {
        $header = $parser.ReadFields()
        $columns = @{}
        for ($j=0; $j -lt $header.Length; $j++) { $columns.Add($header[$j],$j) }
        if ($OutputPath) {
            if ($header.Length -ne 48) { throw 'Classification migration needs the 48-column evidence ledger' }
            $writer = [IO.StreamWriter]::new($OutputPath,$false,[Text.UTF8Encoding]::new($false))
            $writer.WriteLine(($header + $DqixClassificationColumns) -join ',')
        } elseif (($header[48..54] -join ',') -cne ($DqixClassificationColumns -join ',') -or $header.Length -ne 55) {
            throw 'Unexpected classification schema'
        }
        while (!$parser.EndOfData) {
            $f = $parser.ReadFields()
            $totals.InventoryRows++
            $values = @(Get-DqixClassificationFields $f $columns $Placeholders)
            if ($writer) {
                if ($f.Length -ne 48 -or $f[0] -ne '2') { throw 'Invalid schema-2 evidence row' }
                $f[0] = '3'
                $serialized = foreach ($field in $f) {
                    if ($field -match '[,"\r\n]') { '"' + $field.Replace('"','""') + '"' } else { $field }
                }
                $writer.WriteLine((@($serialized) + $values) -join ',')
            } elseif ($f.Length -ne 55 -or $f[0] -ne '3' -or ($f[48..54] -join ',') -cne ($values -join ',')) {
                throw "Incorrect classification fields on row $($totals.InventoryRows)"
            }
            $totals.Identity[$values[0]]++
            $totals.Identification[$values[1]]++
            $totals.Understanding[$values[2]]++
            $totals.ApplicableVisualPreview[$values[3]]++
            $totals.ApplicableConvertedExport[$values[4]]++
            if ($f[$columns.raw_export] -eq 'yes' -and $f[$columns.raw_export_hash_match] -eq 'yes' -and $f[$columns.hash_verification] -eq 'yes') {
                $totals.RawExportAndHashIntegrity.yes++
            } else { $totals.RawExportAndHashIntegrity.unverified++ }
            if ($f[$columns.family] -eq 'texture-member') {
                $totals.TextureMembers.rows++
                if ($f[$columns.preview] -eq 'no') { $totals.TextureMembers.preview_refused++ }
                if ($f[$columns.converted_export_common_format] -eq 'no') {
                    $totals.TextureMembers.common_export_refused++
                    if ($f[$columns.preview] -eq 'yes') { $totals.TextureMembers.export_refused_preview_pass++ }
                }
                if ($f[$columns.preview_state] -eq 'blank_png') { $totals.TextureMembers.revoked_blank++ }
            }
        }
    } finally {
        $parser.Close()
        if ($writer) { $writer.Dispose() }
    }
    return $totals
}
function Format-DqixCoverageClassification($C) {
    $visual = $C.InventoryRows - $C.ApplicableVisualPreview.not_applicable
    $converted = $C.InventoryRows - $C.ApplicableConvertedExport.not_applicable
    @"

## Coverage classification and remaining research

The accepted independent proof pack is ``$DqixClassificationProof``. Inventory scope remains $($C.InventoryRows) occurrences. The original evidence columns retain the probe results. Use the classification columns for the updated measures below.

| Measure | Verified | Denominator | Rule |
| --- | ---: | ---: | --- |
| Resource identification | $($C.Identification.yes) | $($C.InventoryRows) | Inventory identified rows plus independently identified ranges and placeholders. Probable and unresolved stay separate. |
| Resource understanding | $($C.Understanding.yes) | $($C.InventoryRows) | This directive establishes full understanding for the proved ranges and placeholders. Other rows require separate understanding evidence. |
| Applicable visual preview | $($C.ApplicableVisualPreview.yes) | $visual | Counts rendered pixels in a visual state. Reader-only and legacy passes without pixel evidence remain unmeasured for this measure. |
| Applicable converted export | $($C.ApplicableConvertedExport.yes) | $converted | Counts the common-format export evidence. |
| Raw export and hash integrity | $($C.RawExportAndHashIntegrity.yes) | $($C.InventoryRows) | All inventory records remain in scope. A pass requires raw export, raw hash match, and hash verification. |

Visual preview and converted export each exclude 7,463 proved ranges and 250 payload-free placeholders. The asset denominator falls from 96,568 non-gap occurrences to 96,318. Other applicability is kept in scope pending evidence, including unresolved resources. The former 94,690 general preview passes include reader evidence. They are a separate historical measure. For texture members the proof pack counts 409 general preview refusals, from 402 original refusals plus 7 revoked blank renders, and $($C.TextureMembers.common_export_refused) common-format export refusals, including $($C.TextureMembers.export_refused_preview_pass) general preview passes (524 under the superseded 2026-12-27 manifest; 380 under the 2026-12-23 manifest). This 2026-12-28 reconciliation covers texture members only: the fresh converted-export run on work/agent2-consolidated-converted-export-2026-12-28 at 05005d2 gives 5,205 converted and 404 refused against 4,683 converted and 926 refused in the 2026-12-27 manifest and 4,820 converted and 789 refused in the 2026-12-23 manifest. All denominators are unchanged (104,031 inventory occurrences, 96,568 historical non-gap occurrences, 96,318 applicable assets, 250 placeholders not applicable, 7,463 ranges out of applicable counts), the texture occurrence denominator remains 5,609, and every other family's rows are unchanged.

The range classifications are 7,461 erased alignment padding ranges, one erased ROM tail and one extended-header platform metadata range. Offsets, sizes, hashes and records are retained. Arbitrary runtime reads of absolute ROM offsets remain unverified.

Relationship coverage uses the proof pack's entity and area denominators. Equipment has 233 of 944 definitions without an own-number model. All 234 tools remain normal assets. **No dedicated model found** is a label. Icon relationships have 384 missing links across 2,122 equipment and item entities, representing 193 of 1,178 unique item IDs. The area audit found 219 of 669 3D areas without an admitted 2D link, including 5 blocked. A missing dedicated resource leaves any runtime fallback unverified.

Visual fidelity has no verified whole-set denominator. Historical evidence records 117 models and 183 parts with binding exceptions, including 116 visibly pink models and 182 visibly pink parts. Rendered pixels establish output, while fidelity requires separate native binding evidence.
"@
}

function Publish-DqixCoverageClassification([string]$LedgerPath,[string]$SummaryPath,[string]$MarkdownPath,[string]$RepoRoot) {
    $temp = $LedgerPath + '.classification-' + [guid]::NewGuid().ToString('N')
    try {
        $c = Read-DqixCoverageClassification $LedgerPath (Get-DqixPlaceholderEvidence $RepoRoot) $temp
        $summary = Get-Content -LiteralPath $SummaryPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $summary.SchemaVersion = $summary.Ledger.SchemaVersion = 3
        $summary.Ledger.Bytes = (Get-Item -LiteralPath $temp).Length
        $summary.Ledger.SHA256 = (Get-FileHash -LiteralPath $temp).Hash.ToLowerInvariant()
        $summary | Add-Member NoteProperty CoverageClassification $c
        $encoding = [Text.UTF8Encoding]::new($false)
        $markdown = [IO.File]::ReadAllText($MarkdownPath).Replace('schema version 2;', 'schema version 3;')
        $line = '| `' + $summary.Ledger.Path + '` |'
        $old = @($markdown -split '\r?\n' | Where-Object { $_.StartsWith($line) })
        if ($old.Count -ne 1) { throw 'Missing unique ledger identity in Markdown' }
        $markdown = $markdown.Replace($old[0], "$line Schema 3, $($c.InventoryRows) rows, $($summary.Ledger.Bytes) bytes, SHA-256 ``$($summary.Ledger.SHA256)``. |")
        $markdown += (Format-DqixCoverageClassification $c) + "`r`n"
        $md = [IO.Path]::GetFullPath($MarkdownPath)
        [IO.File]::WriteAllText($md,$markdown,$encoding)
        $summary.SummaryMarkdown.Bytes = (Get-Item -LiteralPath $md).Length
        $summary.SummaryMarkdown.SHA256 = (Get-FileHash -LiteralPath $md).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText([IO.Path]::GetFullPath($SummaryPath),($summary | ConvertTo-Json -Depth 16) + "`r`n",$encoding)
        [IO.File]::Replace([IO.Path]::GetFullPath($temp),[IO.Path]::GetFullPath($LedgerPath),[NullString]::Value)
        return $c
    } finally { [IO.File]::Delete([IO.Path]::GetFullPath($temp)) }
}
