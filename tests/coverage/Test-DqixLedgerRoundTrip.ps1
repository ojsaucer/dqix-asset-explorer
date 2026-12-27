# Run the production CSV writer and row verifier without loading inventory or release evidence.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$RepoRoot = $root
. (Join-Path $root 'ci/DqixCoverageClassification.ps1')
$builder = [IO.File]::ReadAllText((Join-Path $root 'ci\Build-DqixCoverageLedger.ps1'))
$verifier = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Verify-DqixCoverageLedger.ps1'))

# Select bounded code from the two scripts, never from fixture data. Fail on moved boundaries.
function Block([string]$source, [string]$start, [string]$end) {
    $i = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing start: $start" }
    $j = $source.IndexOf($end, $i + $start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing end: $end" }
    return [scriptblock]::Create($source.Substring($i, $j - $i))
}
. (Block $builder '$script:SchemaVersion = ' "`n")
. (Block $builder 'function Get-PreviewRenderStateSet' '# ---------------------------------------------------------------- inventory')
. (Block $builder '$proofReaderKinds = @(' '$metadataIds =')
. (Block $builder '$bcfgNameTables = 0' '$proofKindPassCounts =')
. (Block $builder '$header = @(' '$ledgerFolder =')
. (Block $builder '$csvSpecials = ' "`n")
$writeHeader = Block $builder '$writer.WriteLine(($header' 'foreach ($entry in $entries)'
$proof = Block $builder '$pKind = if ($previewProofKind' 'for ($s8 = 0;'
$writeRow = Block $builder '$pathEsc = if ($path.IndexOfAny' "`n    }"
$fixtureColumns = @{ resource_id=0; classification_status=1; non_gap=2; content_sha256=3; size_bytes=4;
    raw_export=5; raw_export_hash_match=6; preview=7; pixel_state=8; preview_state=9; converted_export_common_format=10 }
$proofHash = 'a' * 64
$placeholderFields = @('fixture:empty','unknown','1',$proofHash,'16','yes','yes','no','not_png','refused_named','no')
$placeholderProof = @{'fixture:empty'=$proofHash}
$classified = Get-DqixClassificationFields $placeholderFields $fixtureColumns $placeholderProof
if (($classified -join ',') -cne 'empty_placeholder,yes,yes,not_applicable,not_applicable,independently_verified_payload_free,') {
    throw 'Verified empty placeholder did not enter understanding only'
}
$unresolved = Get-DqixClassificationFields $placeholderFields $fixtureColumns @{}
if (($unresolved -join ',') -cne 'resource,unresolved,not_verified,no,no,,') {
    throw 'A refused resource without exclusion evidence left the applicable measures'
}
$rangeKinds = [ordered]@{'gap:0x00000200'='extended_header_metadata';'gap:0x0F5F7C3C'='erased_rom_tail';'gap:0x0009FD00'='alignment_padding'}
foreach ($rid in $rangeKinds.Keys) {
    $range = $placeholderFields.Clone()
    $range[0] = $rid
    $range[2] = '0'
    $result = Get-DqixClassificationFields $range $fixtureColumns @{}
    if ($result[0] -ne $rangeKinds[$rid] -or $result[1] -ne 'yes' -or $result[2] -ne 'yes' -or
        $result[3] -ne 'not_applicable' -or $result[4] -ne 'not_applicable' -or $result[6] -ne $rid.Substring(4)) {
        throw "Incorrect range classification for $rid"
    }
}
$LedgerPath = [IO.Path]::GetTempFileName()
try {
    $writer = [IO.StreamWriter]::new($LedgerPath, $false, [Text.UTF8Encoding]::new($false))
    try {
        . $writeHeader
        $nonGap = 1; $dupFlag = 0; $dupOf = ''; $size = 12; $layer = 'member'
        $extraction = 'available'; $classStatus = 'identified'; $routeOutcome = 'viewer'
        $routeTarget = 'fixture'; $reasonText = ''; $naReason = ''; $commonVal = 'no'
        $rawVal = $rawHashVal = $hashVal = 'yes'
        $refsText = 'fixture;preview-agent2-scoped'
        $previewProofKind = @{table='bcfg-clip-name-table-partial'; mesh='native-nsbmd-geometry-visible-flat-render'}
        $previewPassScope = @{table='partial'; mesh='visible_geometry'}
        foreach ($rid in 'table','mesh') {
            if ($rid -eq 'table') { $fmt='BCFG'; $fam='texture-member'; $sha='a'*64 }
            else { $fmt='NSBMD'; $fam='model'; $sha='b'*64 }
            $path = "fixture,$rid"
            $meta = Get-PreviewLedgerMetadata '' 'rendered' 'occurrence' '' $previewPassScope[$rid] $previewProofKind[$rid] $rid $true
            if ($meta.RejectReason) { throw $meta.RejectReason }
            $previewStateVal = $meta.PreviewState; $pixelStateVal = $meta.PixelState
            $previewUnitVal = $meta.PreviewUnit; $previewUnitIdVal = $meta.PreviewUnitId
            $vals = @('yes') * 12 + @('not_verified','not_applicable')
            . $proof
            . $writeRow
        }
    } finally { $writer.Dispose() }
    if ($bcfgNameTables -ne 1 -or $scopedBcfgNameTables -ne 1) { throw 'Incorrect name-table totals' }
    $expected = @{
        table='yes,partial,no,not_verified,not_verified,not_verified,reader_partial,rendered,occurrence,table,not_run,not_verified'
        mesh='yes,no,yes,no,no,not_verified,geometry_only_flat_shaded,rendered,occurrence,mesh,yes,no'
    }
    foreach ($row in (Import-Csv $LedgerPath)) {
        $actual = @($row.preview,$row.proof_reader_evidence,$row.proof_visible_geometry,$row.proof_material_binding,
            $row.proof_animation_playback,$row.proof_gui_opening,$row.preview_state,$row.pixel_state,
            $row.preview_unit,$row.preview_unit_id,$row.geometry_rendering,$row.textured_rendering) -join ','
        if ($actual -cne $expected[$row.resource_id]) { throw "Unexpected $($row.resource_id) fields: $actual" }
    }
    . (Block $verifier '$CapNames = @(' 'Add-Type -AssemblyName System.Web.Extensions')
    $init = Block $verifier '$capCountAll = New-Object' '$packageProofPath ='
    $scan = Block $verifier '$PreviewStateNames = @(' 'if ($rows -ne $ExpectedRows)'
    $classifiedPath = $LedgerPath + '.classified'
    try {
        $counts = Read-DqixCoverageClassification $LedgerPath @{} $classifiedPath
        if ($counts.ApplicableVisualPreview.yes -ne 1 -or $counts.ApplicableVisualPreview.not_measured -ne 1) {
            throw 'Visual coverage must count the mesh only'
        }
        [IO.File]::Copy($classifiedPath,$LedgerPath,$true)
        $null = Read-DqixCoverageClassification $LedgerPath @{}
    } finally { [IO.File]::Delete($classifiedPath) }
    $ledgerHash = Get-Sha256 $LedgerPath
    . $init
    . $scan
    if ($rows -ne 2 -or $header.Count -ne 55 -or $bcfgNameTables -ne 1 -or $scopedBcfgNameTables -ne 1) {
        throw 'Expected 55 columns, two verified rows and one scoped BCFG table'
    }
    # A stale reader must reject a changed column even when the field count is unchanged.
    $text = [IO.File]::ReadAllText($LedgerPath).Replace('geometry_rendering','unexpected_geometry')
    [IO.File]::WriteAllText($LedgerPath, $text)
    try { . $init; . $scan; throw 'Accepted a renamed column' }
    catch { if ($_.Exception.Message -notlike '*ledger header column*unexpected_geometry*') { throw } }
    Write-Host 'PASS ledger round trip: 55 columns, BCFG table, visible mesh, renamed column rejected'
} finally { [IO.File]::Delete($LedgerPath) }
