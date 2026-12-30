<# .SYNOPSIS
Builds the canonical per-occurrence coverage ledger, summary JSON and human-readable report.

.DESCRIPTION
Reads the canonical 104,031-row universal inventory (pinned SHA-256) and the
per-row and named evidence in the repository and under the acceptance evidence
root. Writes one CSV row per inventory occurrence (duplicate occurrences kept
independent), one machine-readable summary JSON with definitions, denominators,
timings and source hashes, and one human-readable Markdown summary.

Directive fields are separate columns: discovery, source_bytes_resolved,
classification, routing, metadata, hex_inspection, raw_export,
raw_export_hash_match, hash_verification, preview, preview_family_run,
converted_export, gui_verification and failure/failure_reason.

Preview proof types are separate extra columns and summary fields, added
2026-12-26: proof_reader_evidence, proof_visible_geometry,
proof_material_binding, proof_animation_playback and proof_gui_opening.
They never change the preview pass count: a flat-shaded geometry render is
visible geometry only, and a partial BCFG clip-name table is partial reader
evidence, not verified material binding, animation playback or a GUI open.
Each measured proof total names the manifest code commit that supports it.

A capability with no per-row evidence for a row is written as `not_measured`;
it is never written as `yes` or `pass`. Family-level aggregate evidence is
recorded separately and never applied to a row. Agent 1 raw-export and Agent 2
preview/converted-export manifests are read from the paths documented in
docs/workbench/manifests/README.md when present.

The script does not change the inventory schema or product code, does not open
a viewer and does not write into a prepared workspace.

.PARAMETER InventoryPath
The canonical universal-inventory.json. Default points to the accepted
reconciliation copy with SHA-256 8710c8d0...

.PARAMETER EvidenceRoot
Acceptance evidence root that holds the old-exe All Files receipt and the
accepted workspace TEXTURE_2D/files.csv join table.

.PARAMETER RepoRoot
Repository root. Defaults to the parent of this script's folder.

.PARAMETER LedgerPath
Output ledger CSV. Defaults to docs/workbench/coverage-ledger.csv.

.PARAMETER SummaryPath
Output summary JSON. Defaults to docs/workbench/coverage-ledger-summary.json.

.PARAMETER SummaryMarkdownPath
Output human-readable summary. Defaults to docs/workbench/coverage-ledger-summary.md.

.PARAMETER TimingsCsvPath
Named timing records. Defaults to docs/workbench/coverage-timings.csv.
#>
[CmdletBinding()]
param(
    [string]$InventoryPath = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$EvidenceRoot = (Join-Path $env:TEMP 'v1-acceptance'),
    [string]$RepoRoot = '',
    [string]$WorkspaceFilesCsv = '',
    [string]$LedgerPath = '',
    [string]$SummaryPath = '',
    [string]$SummaryMarkdownPath = '',
    [string]$TimingsCsvPath = '',
    [string]$Agent1RawExportManifestPath = '',
    [string]$Agent2PreviewManifestPath = '',
    [string]$Agent2PreviewCompletionManifestPath = '',
    [string]$Agent2PreviewScopedManifestPath = '',
    [string]$Agent2ConvertedExportManifestPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Invoke-DqixExclusive.ps1')
$coverageLock = Enter-DqixExclusive -Name 'coverage' -Operation 'coverage ledger build'
try {
$script:StartedAt = Get-Date
$script:PreviewRenderStateSet = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial')
$script:PreviewKnownStateSet = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial','blank_png','empty_geometry','refused_named')
$script:PreviewReaderKinds = @('text-table-parsed','tdata-table-parsed','nat-string-bank','nat-table','beff-table','li5-table','battle-action-panel-table','event-script-panel-table','script-panel-table','script-dat-table','sound-defines-table','loose-bin-table','package-member-list','package-container-listing','gpc-package-member-list','bats-script-table','mes-font-metrics')

if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$script:EvidenceRoot = $EvidenceRoot
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($SummaryPath)) { $SummaryPath = Join-Path $Workbench 'coverage-ledger-summary.json' }
if ([string]::IsNullOrWhiteSpace($SummaryMarkdownPath)) { $SummaryMarkdownPath = Join-Path $Workbench 'coverage-ledger-summary.md' }
if ([string]::IsNullOrWhiteSpace($TimingsCsvPath)) { $TimingsCsvPath = Join-Path $Workbench 'coverage-timings.csv' }
if ([string]::IsNullOrWhiteSpace($WorkspaceFilesCsv)) {
    $WorkspaceFilesCsv = Join-Path $EvidenceRoot 'ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\TEXTURE_2D\files.csv'
}

$script:InventoryPin = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'
$script:ExpectedRows = 104031
$script:ExpectedNonGap = 96568
$script:SchemaVersion = 2
$script:BaselineDate = '2026-12-18'
$script:NotApplicableReasonAlignmentPadding = 'erased-0xFF inter-file alignment padding to 512-byte file boundary'
$script:NotApplicableReasonRomTail = 'erased-0xFF ROM tail'
$script:NotApplicableReasonDsiExtendedHeader = 'DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset'
$script:NotApplicableReasonSvnMetadata = 'Subversion administrative metadata path (.svn) inside an archive container; version-control working copy with .svn-base payload, not a game resource'
$script:NotApplicableReasonSource = 'work/v1-unreferenced-research commit 561e52adad851dc884555ab595824188f5704099 (docs/workbench/v1-unreferenced-research-2026-12-23.md and tests/coverage/Invoke-DqixUnreferencedGapProof.py)'

Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
public static class DqixDelimitedReader {
    public static List<Dictionary<string,string>> ReadTable(string path) {
        var rows = new List<Dictionary<string,string>>();
        using (var reader = new StreamReader(path, Encoding.UTF8)) {
            string headerLine = reader.ReadLine();
            if (headerLine == null) return rows;
            char delimiter = headerLine.IndexOf('\t') >= 0 ? '\t' : ',';
            string[] headers = ParseLine(headerLine, delimiter);
            for (int i = 0; i < headers.Length; i++) {
                headers[i] = headers[i].TrimStart('\uFEFF').Trim().ToLowerInvariant();
            }
            string line;
            while ((line = reader.ReadLine()) != null) {
                if (line.Length == 0) continue;
                string[] fields = ParseLine(line, delimiter);
                var obj = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < headers.Length; i++) {
                    obj[headers[i]] = i < fields.Length ? fields[i] : "";
                }
                rows.Add(obj);
            }
        }
        return rows;
    }
    public static string[] ParseLine(string line, char delimiter) {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++) {
            char c = line[i];
            if (inQuotes) {
                if (c == '"') {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else { inQuotes = false; }
                } else { sb.Append(c); }
            } else {
                if (c == '"') { inQuotes = true; }
                else if (c == delimiter) { fields.Add(sb.ToString()); sb.Length = 0; }
                else { sb.Append(c); }
            }
        }
        fields.Add(sb.ToString());
        return fields.ToArray();
    }
}
"@

function Fail([string]$Text) { throw ('COVERAGE LEDGER FAILED: ' + $Text) }
function Get-Sha256([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Fail ('source file is missing: ' + $Path) }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Normalize-Text([string]$Text) {
    if ($null -eq $Text) { return '' }
    $value = $Text.Replace("`r", ' ').Replace("`n", ' ').Trim()
    while ($value.Contains('  ')) { $value = $value.Replace('  ', ' ') }
    return $value
}
function Pct([double]$Part, [double]$Whole) {
    if ($Whole -le 0) { return 0.0 }
    return [Math]::Round(100.0 * $Part / $Whole, 6)
}
function Read-Table([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Fail ('source file is missing: ' + $Path) }
    return [DqixDelimitedReader]::ReadTable($Path)
}
function Field($Row, [string]$Name) {
    if ($Row.ContainsKey($Name)) { return [string]$Row[$Name] }
    return ''
}

# Section 8 preview/capability helpers. Shared by the manifest ingestion and the
# per-row ledger loop; tests/agent3/Invoke-DqixLedgerSection8Proof.ps1 invokes
# these exact functions on synthetic manifest rows.
function Get-PreviewRenderStateSet {
    return $script:PreviewRenderStateSet
}
function Get-PreviewKnownStateSet {
    return $script:PreviewKnownStateSet
}
function Resolve-PreviewStateForKind([string]$Kind, [string]$Scope) {
    $k = if ($null -eq $Kind) { '' } else { $Kind.Trim().ToLowerInvariant() }
    $s = if ($null -eq $Scope) { '' } else { $Scope.Trim().ToLowerInvariant() }
    if ($s -eq 'partial' -or $k -eq 'bcfg-clip-name-table-partial') { return 'reader_partial' }
    if ($s -eq 'visible_geometry' -or $k -eq 'native-nsbmd-geometry-visible-flat-render' -or $k -eq 'native-nsbmd-geometry-render') { return 'geometry_only_flat_shaded' }
    if ($script:PreviewReaderKinds -contains $k) { return 'reader_only' }
    return 'rendered_visible_geometry'
}
function Get-PreviewLedgerMetadata([string]$ExplicitPreviewState, [string]$ExplicitPixelState, [string]$ExplicitUnitKind, [string]$ExplicitUnitId, [string]$Scope, [string]$Kind, [string]$Rid, [bool]$IsPass) {
    $state = if ($null -eq $ExplicitPreviewState) { '' } else { $ExplicitPreviewState.Trim().ToLowerInvariant() }
    $pixel = if ($null -eq $ExplicitPixelState) { '' } else { $ExplicitPixelState.Trim().ToLowerInvariant() }
    $unitKind = if ($null -eq $ExplicitUnitKind) { '' } else { $ExplicitUnitKind.Trim().ToLowerInvariant() }
    $unitId = if ($null -eq $ExplicitUnitId) { '' } else { $ExplicitUnitId.Trim() }
    $reject = ''
    if ($state.Length -gt 0) {
        $known = Get-PreviewKnownStateSet
        if ($known -notcontains $state) { $reject = 'preview pass rejected: preview_state=' + $state + ' is not a known preview state' }
        elseif ((Get-PreviewRenderStateSet) -notcontains $state) { $reject = 'preview pass rejected: preview_state=' + $state + ' is not a render' }
    } elseif ($IsPass) {
        $state = Resolve-PreviewStateForKind $Kind $Scope
    } else {
        $state = 'refused_named'
    }
    if ($IsPass -and $reject.Length -eq 0 -and $unitKind.Length -gt 0 -and @('occurrence','assembled_area') -notcontains $unitKind) {
        $reject = 'preview pass rejected: unit_kind=' + $unitKind + ' is not occurrence or assembled_area'
    }
    if ($IsPass -and $reject.Length -eq 0 -and @('blank_transparent','blank_flat_colour') -contains $pixel) {
        $reject = 'preview pass rejected: pixel_state=' + $pixel + ' is blank'
    }
    if ($pixel.Length -eq 0) { $pixel = 'not_recorded' }
    $unit = if ($unitKind -eq 'assembled_area') { 'assembled_area' } else { 'occurrence' }
    if ($unitId.Length -eq 0) { $unitId = $Rid }
    return [pscustomobject]@{
        PreviewState = $state
        PixelState = $pixel
        PreviewUnit = $unit
        PreviewUnitId = $unitId
        RejectReason = $reject
    }
}
function Resolve-PreviewScopedOverlay([bool]$CompletionExplicit, [bool]$CompletionPassed, [string]$CompletionRefusalReason, [bool]$ScopedPass, [string]$RowId) {
    $reject = ''
    $fail = ''
    $conflict = $false
    $updateRowMetadata = $true
    if ($ScopedPass) {
        if ($CompletionExplicit) {
            $updateRowMetadata = $false
            if (!$CompletionPassed) {
                $reason = if ([string]::IsNullOrWhiteSpace($CompletionRefusalReason)) { 'named refusal' } else { $CompletionRefusalReason }
                $reject = 'preview scoped pass rejected: current completion manifest refuses this row: ' + $reason
                $conflict = $true
            }
        }
    } elseif ($CompletionExplicit) {
        $updateRowMetadata = $false
        if ($CompletionPassed) { $fail = 'Agent 2 preview scoped manifest refuses a row the current completion manifest passes: ' + $RowId }
    }
    return [pscustomobject]@{
        RejectReason = $reject
        FailMessage = $fail
        Conflict = $conflict
        UpdateRowMetadata = $updateRowMetadata
    }
}
function Get-Section8CapabilityValues([int]$NonGap, [string]$PreviewState, [string]$PixelState, [string]$ProofGeometry, [string]$ProofMaterial, [string]$HashVal, [string]$RawVal, [string]$RawHashVal) {
    if ($NonGap -eq 0) { return @('not_applicable','not_applicable','not_applicable','not_applicable','not_applicable','not_applicable') }
    $geometry = if ($ProofGeometry -eq 'yes') { 'yes' } else { 'not_run' }
    if ($ProofMaterial -eq 'yes' -and $PixelState -eq 'rendered' -and $PreviewState -eq 'rendered_textured') { $textured = 'yes' }
    elseif ($ProofMaterial -eq 'no') { $textured = 'no' }
    else { $textured = 'not_verified' }
    $export = 'not_run'
    $semantic = 'not_run'
    $relationship = 'not_run'
    if ($HashVal -eq 'yes' -and $RawVal -eq 'yes' -and $RawHashVal -eq 'yes') { $independent = 'yes' }
    elseif ($HashVal -eq 'no') { $independent = 'no' }
    else { $independent = 'not_run' }
    return @($geometry, $textured, $export, $semantic, $relationship, $independent)
}

# ---------------------------------------------------------------- inventory

$inventoryHash = Get-Sha256 $InventoryPath
if ($inventoryHash -ne $script:InventoryPin) {
    Fail ('inventory SHA-256 is ' + $inventoryHash + ', expected the canonical pin ' + $script:InventoryPin)
}
$inventoryBytes = (Get-Item -LiteralPath $InventoryPath).Length

Add-Type -AssemblyName System.Web.Extensions
$serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$serializer.MaxJsonLength = [int]::MaxValue
$stream = [IO.File]::OpenRead($InventoryPath)
$reader = New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8)
$inventoryText = $reader.ReadToEnd()
$reader.Close(); $stream.Close()
$inventory = $serializer.DeserializeObject($inventoryText)
$inventoryText = $null
$entries = $inventory['Entries']
$inventorySummary = $inventory['Summary']
if ($entries.Count -ne $script:ExpectedRows) { Fail ('inventory row count is ' + $entries.Count + ', expected ' + $script:ExpectedRows) }

$byId = @{}
$byPath = @{}
$byFamilyName = @{}
$familySet = @{}
foreach ($entry in $entries) {
    $rid = [string]$entry['ResourceId']
    $path = [string]$entry['OriginalPath']
    $sha = [string]$entry['SHA256']
    $fam = [string]$entry['ResourceCategory']
    if ([string]::IsNullOrWhiteSpace($rid) -or [string]::IsNullOrWhiteSpace($sha)) { Fail 'inventory row is missing ResourceId or SHA256' }
    if ($byId.ContainsKey($rid)) { Fail ('duplicate inventory ResourceId: ' + $rid) }
    $byId[$rid] = $entry
    if ($byPath.ContainsKey($path)) { Fail ('duplicate inventory OriginalPath: ' + $path) }
    $byPath[$path] = $rid
    $familySet[$fam] = $true
    $nameKey = $fam + '|' + [string]$entry['OriginalFilename']
    if (!$byFamilyName.ContainsKey($nameKey)) { $byFamilyName[$nameKey] = New-Object System.Collections.Generic.List[string] }
    [void]$byFamilyName[$nameKey].Add($rid)
}

# ---------------------------------------------------------------- routing table

$routingPath = Join-Path $Workbench 'universal-access-routing-audit-2026-12-17.csv'
$routingRows = @(Read-Table $routingPath)
$routeByKey = @{}
$unknownRoutes = New-Object System.Collections.Generic.List[object]
foreach ($r in $routingRows) {
    $famKey = (Field $r 'family').ToLowerInvariant()
    $fmtKey = (Field $r 'format').ToLowerInvariant()
    $key = $famKey + '|' + $fmtKey
    $info = @{
        outcome = (Field $r 'outcome').Trim().ToLowerInvariant()
        viewer = Normalize-Text (Field $r 'viewer')
        reason = Normalize-Text (Field $r 'viewer_or_reason')
        rows = [int](Field $r 'rows')
        placeholder = ((Field $r 'viewer_or_reason').Contains('<inventory ParseMessage>'))
    }
    if ($key -eq 'unknown|unknown') { [void]$unknownRoutes.Add($info); continue }
    if ($routeByKey.ContainsKey($key)) { Fail ('routing table has more than one row for ' + $key) }
    $routeByKey[$key] = $info
}
$unknownViewer = @($unknownRoutes | Where-Object { $_['outcome'] -eq 'viewer' })
$unknownGeneric = @($unknownRoutes | Where-Object { $_['outcome'] -eq 'generic-inspector' })
$unknownNoPanel = @($unknownRoutes | Where-Object { $_['outcome'] -eq 'no-panel' })
if ($unknownNoPanel.Count -ne 0) { Fail 'routing table unknown/unknown split has unexpected no-panel rows' }
$unknownGameFonts = @($unknownViewer | Where-Object { $_['viewer'] -eq 'Game fonts' -and $_['rows'] -eq 4 })
$unknownLooseBin = @($unknownViewer | Where-Object { $_['viewer'] -eq 'Loose BIN' -and $_['rows'] -eq 3 })
$unknownTdata = @($unknownGeneric | Where-Object { $_['reason'].Contains('tdata') -and $_['rows'] -eq 85 })
$unknownOther = @($unknownGeneric | Where-Object { $_['reason'].StartsWith('Unknown entry: no specialized viewer') -and $_['rows'] -eq 515 })
if ($unknownViewer.Count -ne 2 -or $unknownGameFonts.Count -ne 1 -or $unknownLooseBin.Count -ne 1) { Fail 'routing table unknown/unknown viewer split is not 4 Game fonts + 3 Loose BIN' }
if ($unknownGeneric.Count -ne 2 -or $unknownTdata.Count -ne 1 -or $unknownOther.Count -ne 1) { Fail 'routing table unknown/unknown generic-inspector split is not 85 tdata + 515 other' }
$unknownGameFontsTarget = [string]$unknownGameFonts[0]['viewer']
$unknownLooseBinTarget = [string]$unknownLooseBin[0]['viewer']
$unknownTdataReason = [string]$unknownTdata[0]['reason']
$unknownOtherReason = [string]$unknownOther[0]['reason']
$fontBankPaths = @{}
foreach ($p in @('data/data/pack_lv5/fi_s7.bin', 'data/data/pack_lv5/fd_s7.bin', 'data/data/pack_lv5/fi_me.bin', 'data/data/pack_lv5/fd_me.bin')) {
    if (!$byPath.ContainsKey($p)) { Fail ('routing font-bank exception path is not in the inventory: ' + $p) }
    $fontBankPaths[$byPath[$p]] = $true
}
$looseBinPaths = @{}
foreach ($p in @('data/data/bin/mapname.bin', 'data/data/pack_lv5/minimap.gp2!shipMPos.bin', 'data/data/prm/mons_dmy.bin')) {
    if (!$byPath.ContainsKey($p)) { Fail ('routing loose-BIN exception path is not in the inventory: ' + $p) }
    $looseBinPaths[$byPath[$p]] = $true
}

# ---------------------------------------------------------------- shared evidence sets

$exportPass = @{}
$exportFailed = @{}
$exportRefusal = @{}
$commonConverted = @{}
$exportTokens = @{}
$rawSucceeds = @{}
$rawHashMatch = @{}
$rawFailed = @{}
$rawFailureReason = @{}
$sourceHashVerified = @{}
$previewPass = @{}
$previewFailed = @{}
$previewFailureReason = @{}
$previewProofKind = @{}
$previewPassScope = @{}
$previewPassSource = @{}
$renderedPreviewState = @{}
$renderedPixelState = @{}
$renderedPreviewUnit = @{}
$renderedPreviewUnitId = @{}
$rowPreviewState = @{}
$rowPixelState = @{}
$rowPreviewUnit = @{}
$rowPreviewUnitId = @{}
$canonicalKindCounts = @{}
$completionKindCounts = @{}
$scopedKindCounts = @{}
$previewEvidenceCommit = ''
$completionEvidenceCommit = ''
$previewScopedEvidenceCommit = ''
$previewScopedManifestHash = ''
$previewScopedPathForSummary = ''
$previewScopedInRepo = $false
$previewScopedRelPath = ''
$scopedPassRows = 0
$scopedRefusedRows = 0
$scopedReplacedPassRows = 0
$scopedRevokedPassRows = 0
# Proof type classification by manifest preview_kind. These sets only describe
# the proof each pass actually records; they do not change the preview=yes count.
$proofReaderKinds = @('text-table-parsed','tdata-table-parsed','nat-string-bank','nat-table','beff-table','li5-table','battle-action-panel-table','event-script-panel-table','script-panel-table','script-dat-table','sound-defines-table','loose-bin-table','package-member-list','package-container-listing','gpc-package-member-list','bats-script-table','mes-font-metrics')
$proofPartialReaderKinds = @('bcfg-clip-name-table-partial')
$proofGeometryKinds = @('native-nsbmd-geometry-render','sprite-render','collision-view-render','minimap-obg-render','nitro-cell-view-render','animation-frame-preview-render','nitro-cell-animation-render')
$proofAnimationFrameKinds = @('animation-frame-preview-render','nitro-cell-animation-render')
$metadataIds = @{}
$hexIds = @{}

function Add-Token([string]$Rid, [string]$Token) {
    if (!$script:exportTokens.ContainsKey($Rid)) { $script:exportTokens[$Rid] = New-Object 'System.Collections.Generic.HashSet[string]' }
    [void]$script:exportTokens[$Rid].Add($Token)
}
function Add-FailureReason($Map, [string]$Rid, [string]$Reason, [string]$Kind) {
    $clean = Normalize-Text $Reason
    if ($clean.Length -eq 0) { Fail ($Kind + ' failure has no named reason for ' + $Rid) }
    if ($Map.ContainsKey($Rid)) {
        if ($Map[$Rid] -ne $clean -and !([string]$Map[$Rid]).Contains($clean)) { $Map[$Rid] = [string]$Map[$Rid] + ' ; ' + $clean }
    } else { $Map[$Rid] = $clean }
}
function Add-RawRow([string]$Rid, [string]$SourceSha, [string]$Status, [string]$OutputSha, [string]$HashMatches, [string]$Reason, [string]$Token, [string]$OutputBytes = '', [string]$ByteLabel = 'output_bytes') {
    if (!$script:byId.ContainsKey($Rid)) { Fail ('raw export manifest resource_id is not in the inventory: ' + $Rid) }
    $entry = $script:byId[$Rid]
    $invSha = ([string]$entry['SHA256']).ToLowerInvariant()
    if ($SourceSha.Length -gt 0 -and $SourceSha.ToLowerInvariant() -ne $invSha) {
        Fail ('raw export manifest content_sha256 does not equal the inventory SHA-256 for ' + $Rid)
    }
    Add-Token $Rid $Token
    $sv = $Status.Trim().ToLowerInvariant()
    $cleanReason = Normalize-Text $Reason
    if ($sv -eq 'pass') {
        if ($script:rawFailed.ContainsKey($Rid)) { Fail ('raw export manifest has both pass and failure for ' + $Rid) }
        $okHash = ($OutputSha.Length -eq 64 -and $OutputSha.ToLowerInvariant() -eq $invSha)
        if (!$okHash) {
            $why = if ($cleanReason.Length -gt 0) { 'raw export refused: ' + $cleanReason } else { 'raw export pass rejected: exported_sha256 does not equal inventory_sha256' }
            Add-FailureReason $script:rawFailureReason $Rid $why 'raw export'
            $script:rawFailed[$Rid] = $true
            return
        }
        if ($OutputBytes.Length -gt 0) {
            $invSize = [int64]$entry['Size']
            $parsedBytes = [int64]0
            $okBytes = ([int64]::TryParse($OutputBytes.Trim(), [ref]$parsedBytes) -and $parsedBytes -eq $invSize)
            if (!$okBytes) {
                $why = if ($cleanReason.Length -gt 0) { 'raw export refused: ' + $cleanReason } else { 'raw export pass rejected: ' + $ByteLabel + ' does not equal inventory byte size' }
                Add-FailureReason $script:rawFailureReason $Rid $why 'raw export'
                $script:rawFailed[$Rid] = $true
                return
            }
        }
        $script:rawSucceeds[$Rid] = $true
        $script:rawHashMatch[$Rid] = $true
        $script:sourceHashVerified[$Rid] = $true
    } else {
        if ($script:rawSucceeds.ContainsKey($Rid)) { Fail ('raw export manifest has both pass and failure for ' + $Rid) }
        if ($cleanReason.Length -eq 0) { $cleanReason = 'raw export result=' + $(if ($sv.Length -gt 0) { $sv } else { 'missing' }) }
        $script:rawFailed[$Rid] = $true
        Add-FailureReason $script:rawFailureReason $Rid $cleanReason 'raw export'
    }
}
function Add-ExportRow([string]$Rid, [string]$Status, [string]$Reason, [string]$Token, [bool]$Common = $false) {
    if (!$script:byId.ContainsKey($Rid)) { Fail ('export manifest id is not in the inventory: ' + $Rid) }
    Add-Token $Rid $Token
    $statusValue = $Status.Trim().ToLowerInvariant()
    if ($statusValue -eq 'pass') {
        $script:exportPass[$Rid] = $true
        if ($Common) { $script:commonConverted[$Rid] = 'yes' }
    } elseif ($statusValue -eq 'refused' -or $statusValue -eq 'fail' -or $statusValue -eq 'error') {
        $script:exportFailed[$Rid] = $true
        if ($Common -and !$script:commonConverted.ContainsKey($Rid)) { $script:commonConverted[$Rid] = 'no' }
        Add-FailureReason $script:exportRefusal $Rid $Reason 'converted export'
    } else {
        Fail ('export manifest has unknown status ' + $Status + ' for ' + $Rid)
    }
}

$sourceRecords = New-Object System.Collections.ArrayList
function Add-SourceRecord([string]$Path, [string]$Role, $Rows, $JoinedRows, [string]$Note, [string]$EvidenceCommit = '') {
    $relative = $Path
    if ($Path.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        $relative = $Path.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/')
    }
    $record = [ordered]@{
        Path           = $relative
        SHA256         = Get-Sha256 $Path
        Role           = $Role
        Rows           = if ($null -eq $Rows) { $null } else { [int]$Rows }
        JoinedRows     = if ($null -eq $JoinedRows) { $null } else { [int]$JoinedRows }
        EvidenceCommit = $EvidenceCommit
        Note           = $Note
    }
    [void]$script:sourceRecords.Add($record)
}

# Sound common-format proof manifest (BEFF effect-table and SADL sound-defines rows).
$commonSound = @{}
$soundCommonManifestPath = Join-Path $Workbench 'export-sound-common-format-manifest-2026-12-23.tsv'
if (Test-Path -LiteralPath $soundCommonManifestPath -PathType Leaf) {
    $soundCommonRows = @(Read-Table $soundCommonManifestPath)
    $soundCommonJoined = 0
    foreach ($r in $soundCommonRows) {
        $origPath = (Field $r 'original_path').Trim()
        $st = (Field $r 'status').Trim().ToLowerInvariant()
        if ($origPath.Length -eq 0) { Fail 'sound common-format manifest row has an empty original_path' }
        if (!$byPath.ContainsKey($origPath)) { Fail ('sound common-format manifest original_path is not in the inventory: ' + $origPath) }
        if ($st -ne 'pass' -and $st -ne 'refused') { Fail ('sound common-format manifest status is not pass/refused: ' + $st + ' for ' + $origPath) }
        $commonSound[[string]$byPath[$origPath]] = if ($st -eq 'pass') { 'yes' } else { 'no' }
        $soundCommonJoined++
    }
    Add-SourceRecord $soundCommonManifestPath 'converted-export-per-row' $soundCommonRows.Count $soundCommonJoined 'identity equals inventory OriginalPath; status pass/refused; BEFF effect-table CSV/JSON/raw and SADL sound-defines CSV/JSON/raw proof checked with independent Python readers'
}

# Package common-format proof manifest (ZIP of member files plus manifest.json per package row).
$commonPackage = @{}
$packageCommonManifestPath = Join-Path $Workbench 'export-package-common-format-manifest-2026-12-23.tsv'
if (Test-Path -LiteralPath $packageCommonManifestPath -PathType Leaf) {
    $packageCommonRows = @(Read-Table $packageCommonManifestPath)
    $packageCommonJoined = 0
    foreach ($r in $packageCommonRows) {
        $rid = (Field $r 'resource_id').Trim()
        $st = (Field $r 'status').Trim().ToLowerInvariant()
        if ($rid.Length -eq 0) { Fail 'package common-format manifest row has an empty resource_id' }
        if (!$byId.ContainsKey($rid)) { Fail ('package common-format manifest resource_id is not in the inventory: ' + $rid) }
        if ($st -ne 'pass' -and $st -ne 'refused') { Fail ('package common-format manifest status is not pass/refused: ' + $st + ' for ' + $rid) }
        $proofOk = $st -eq 'pass' -and (Field $r 'zip_reader') -eq 'pass' -and (Field $r 'sevenzip_test') -eq 'pass' -and (Field $r 'child_hashes') -eq 'pass' -and ((Field $r 'zip_sha256') -match '^[0-9a-f]{64}$')
        $commonPackage[$rid] = if ($proofOk) { 'yes' } else { 'no' }
        $packageCommonJoined++
    }
    Add-SourceRecord $packageCommonManifestPath 'converted-export-per-row' $packageCommonRows.Count $packageCommonJoined 'identity equals inventory ResourceId; status pass/refused; package ZIP of member files plus manifest.json; pass requires zip_reader, sevenzip_test, child_hashes all pass and a 64-hex zip_sha256; zero-member GPC2 rows refused with offset, header bytes and format id'
}

# Coverage-completion common-format proof manifest (battle-action, collision, event-script, script, unknown, map, font).
$commonCompletion = @{}
$completionManifestPath = Join-Path $Workbench 'export-coverage-completion-manifest-2026-12-23.tsv'
if (Test-Path -LiteralPath $completionManifestPath -PathType Leaf) {
    $completionRows = @(Read-Table $completionManifestPath)
    $completionJoined = 0; $completionPass = 0; $completionRefused = 0
    $completionGroups = @{}
    foreach ($r in $completionRows) {
        $rid = (Field $r 'resource_id').Trim()
        $origPath = (Field $r 'original_path').Trim()
        $fam = (Field $r 'family').Trim()
        $fmt = (Field $r 'format').Trim()
        $st = (Field $r 'status').Trim().ToLowerInvariant()
        $group = (Field $r 'refusal_group').Trim()
        $reason = (Field $r 'reason').Trim()
        $outKind = (Field $r 'output_kind').Trim().ToLowerInvariant()
        $outSha = (Field $r 'output_sha256').Trim().ToLowerInvariant()
        $outCountText = (Field $r 'output_count').Trim()
        $verifier = (Field $r 'verifier').Trim()
        if ($rid.Length -eq 0) { Fail 'coverage-completion manifest row has an empty resource_id' }
        if (!$byId.ContainsKey($rid)) { Fail ('coverage-completion manifest resource_id is not in the inventory: ' + $rid) }
        if ([string]$byId[$rid]['ResourceCategory'] -ne $fam) { Fail ('coverage-completion manifest family does not match inventory for ' + $rid) }
        if ($origPath -ne [string]$byId[$rid]['OriginalPath']) { Fail ('coverage-completion manifest original_path does not match inventory for ' + $rid) }
        if ($commonCompletion.ContainsKey($rid)) { Fail ('coverage-completion manifest has duplicate resource_id ' + $rid) }
        Add-Token $rid 'export-coverage-completion'
        if ($st -eq 'pass') {
            if ($outKind.Length -eq 0) { Fail ('coverage-completion pass has no output_kind for ' + $rid) }
            $outCount = 0
            if (![int]::TryParse($outCountText, [ref]$outCount) -or $outCount -lt 1) { Fail ('coverage-completion pass has bad output_count for ' + $rid) }
            if ($outSha -notmatch '^[0-9a-f]{64}$') { Fail ('coverage-completion pass has bad output_sha256 for ' + $rid) }
            if ($verifier -notmatch '^python .*checks pass$') { Fail ('coverage-completion pass has no independent verifier record for ' + $rid) }
            $csv = (Field $r 'check_csv').Trim(); $json = (Field $r 'check_json').Trim(); $text = (Field $r 'check_text').Trim(); $obj = (Field $r 'check_obj').Trim()
            $png = (Field $r 'check_png').Trim(); $gltf = (Field $r 'check_gltf').Trim(); $fontbank = (Field $r 'check_fontbank').Trim()
            $anyPass = $false
            foreach ($chk in @($csv, $json, $text, $obj, $png, $gltf, $fontbank)) { if ($chk -eq 'pass') { $anyPass = $true } }
            if (!$anyPass) { Fail ('coverage-completion pass has no passing verifier check for ' + $rid) }
            if ($fam -eq 'battle-action' -and ($csv -ne 'pass' -or $json -ne 'pass')) { Fail ('battle-action pass lacks CSV/JSON checks for ' + $rid) }
            if ($fam -eq 'collision' -and $obj -ne 'pass') { Fail ('collision pass lacks OBJ check for ' + $rid) }
            if ($fam -eq 'event-script' -and ($json -ne 'pass' -or $text -ne 'pass')) { Fail ('event-script pass lacks JSON/TXT checks for ' + $rid) }
            if ($fam -eq 'script' -and $fmt -eq 'DAT' -and ($csv -ne 'pass' -or $json -ne 'pass')) { Fail ('script DAT pass lacks CSV/JSON checks for ' + $rid) }
            if ($fam -eq 'script' -and $fmt -ne 'DAT' -and ($json -ne 'pass' -or $text -ne 'pass')) { Fail ('script pass lacks JSON/TXT checks for ' + $rid) }
            if ($fam -eq 'unknown' -and $outKind -eq 'png-folder' -and $fontbank -ne 'pass') { Fail ('font-bank pass lacks font sheet check for ' + $rid) }
            if ($fam -eq 'unknown' -and $outKind -ne 'png-folder' -and ($json -ne 'pass' -or $text -ne 'pass') -and ($csv -ne 'pass' -or $json -ne 'pass')) { Fail ('unknown pass lacks expected JSON/TXT or CSV/JSON checks for ' + $rid) }
            if ($fam -eq 'font' -and $png -ne 'pass') { Fail ('font pass lacks PNG check for ' + $rid) }
            if ($fam -eq 'map' -and $gltf -ne 'pass') { Fail ('map pass lacks glTF check for ' + $rid) }
            $commonCompletion[$rid] = 'yes'; $completionPass++
        } elseif ($st -eq 'refused') {
            if ($reason.Length -eq 0) { Fail ('coverage-completion refusal has no ROM reason for ' + $rid) }
            if ($reason -notmatch 'inventory offset \d+' -or $reason -notmatch ', header ' -or $reason -notmatch ', format id [^,;]+') { Fail ('coverage-completion refusal lacks offset/header/format evidence for ' + $rid) }
            if ($group.Length -eq 0) { Fail ('coverage-completion refusal has no refusal_group for ' + $rid) }
            $commonCompletion[$rid] = 'no'
            Add-FailureReason $exportRefusal $rid $reason 'converted export'
            if (!$completionGroups.ContainsKey($group)) { $completionGroups[$group] = 0 }
            $completionGroups[$group] = [int]$completionGroups[$group] + 1
            $completionRefused++
        } else { Fail ('coverage-completion manifest status is not pass/refused: ' + $st + ' for ' + $rid) }
        $completionJoined++
    }
    if ($completionRows.Count -ne 5796 -or $completionPass -ne 5185 -or $completionRefused -ne 611) { Fail ('coverage-completion manifest rows/pass/refused ' + $completionRows.Count + '/' + $completionPass + '/' + $completionRefused + ', expected 5796/5185/611') }
    if ([int]$completionGroups['placeholder-16b'] -ne 250 -or [int]$completionGroups['svn-metadata'] -ne 265 -or [int]$completionGroups['tmap-tdata-countoffset'] -ne 85 -or [int]$completionGroups['MES-zero-glyphs'] -ne 1 -or [int]$completionGroups['map-no-visible-model-geometry'] -ne 2 -or [int]$completionGroups['map-missing-shared-texture-bank'] -ne 8) { Fail 'coverage-completion refusal groups do not match 250/265/85/1/2/8' }
    Add-SourceRecord $completionManifestPath 'converted-export-per-row' $completionRows.Count $completionJoined 'identity equals inventory ResourceId, OriginalPath and family; 5,185 pass (battle-action CSV/JSON, collision OBJ, event-script JSON/TXT, script JSON/TXT and DAT CSV/JSON, unknown BATS JSON/TXT and loose BIN CSV/JSON and font-bank PNG folder, map glTF scene, font MES PNG sheet) checked by independent Python readers and a Blender sample; 611 named refusals carry inventory offset, header bytes, format id and refusal_group into failure_reason'
    $completionProofPath = Join-Path $Workbench 'export-coverage-completion-proof-2026-12-23.tsv'
    if (Test-Path -LiteralPath $completionProofPath -PathType Leaf) {
        Add-SourceRecord $completionProofPath 'evidence-doc' $null $null 'coverage-completion proof summary: 5,796 rows, 5,185 passes, 611 named refusals in 6 groups (250 placeholder-16b, 265 svn-metadata, 85 tmap-tdata-countoffset, 1 MES-zero-glyphs, 2 map-no-visible-model-geometry, 8 map-missing-shared-texture-bank); real-ROM run with 0 row failures'
    }
}

# ---------------------------------------------------------------- receipt evidence (old exe 915b7ac)

$receiptPath = Join-Path $EvidenceRoot 'a3-acceptance-2026-12-15\acceptance-run1\allfiles-acceptance-receipt.json'
$receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
$caseToRid = @{}
foreach ($h in $receipt.HashComparisons) {
    $rid = [string]$h.ResourceId
    $case = [string]$h.Case
    if (!$byId.ContainsKey($rid)) { Fail ('receipt HashComparisons id is not in the inventory: ' + $rid) }
    $caseToRid[$case] = $rid
    if (([string]$h.InventorySHA256) -eq ([string]$h.SourceBytesSHA256) -and ([string]$h.InventorySHA256).Length -eq 64) {
        $sourceHashVerified[$rid] = $true
    }
}
$singleSucceeded = @{}
$singleHashMatched = @{}
foreach ($check in $receipt.Checks) {
    $test = [string]$check.Test
    $passed = [bool]$check.Passed
    if (!$passed) { continue }
    $m = [regex]::Match($test, '^(\S+) single extraction writes one file without failure$')
    if ($m.Success) { $singleSucceeded[$m.Groups[1].Value] = $true }
    $m = [regex]::Match($test, '^(\S+) saved file re-read from disk has the inventory SHA-256$')
    if ($m.Success) { $singleHashMatched[$m.Groups[1].Value] = $true }
    $m = [regex]::Match($test, '^Batch file (\S+) re-read from disk matches the inventory SHA-256$')
    if ($m.Success) {
        $rid = $m.Groups[1].Value
        if (!$byId.ContainsKey($rid)) { Fail ('receipt batch id is not in the inventory: ' + $rid) }
        $rawSucceeds[$rid] = $true
        $rawHashMatch[$rid] = $true
        $sourceHashVerified[$rid] = $true
        Add-Token $rid 'raw-receipt'
    }
    $m = [regex]::Match($test, '^metadata: row (\S+) shows all 24 fields$')
    if ($m.Success) {
        $rid = $m.Groups[1].Value
        if (!$byId.ContainsKey($rid)) { Fail ('receipt metadata id is not in the inventory: ' + $rid) }
        $metadataIds[$rid] = $true
    }
    $m = [regex]::Match($test, '^hex (\S+) .* equals the shared read path$')
    if ($m.Success) {
        $rid = $m.Groups[1].Value
        if (!$byId.ContainsKey($rid)) { Fail ('receipt hex id is not in the inventory: ' + $rid) }
        $hexIds[$rid] = $true
    }
}
foreach ($case in $singleSucceeded.Keys) {
    if (!$caseToRid.ContainsKey($case)) { Fail ('receipt single case has no ResourceId mapping: ' + $case) }
    if ($singleHashMatched.ContainsKey($case)) {
        $rid = $caseToRid[$case]
        $rawSucceeds[$rid] = $true
        $rawHashMatch[$rid] = $true
        $sourceHashVerified[$rid] = $true
        Add-Token $rid 'raw-receipt'
    }
}

# Workspace hash verification from the inventory's own WorkspaceCheck.
$workspaceHashVerified = @{}
foreach ($entry in $entries) {
    $rid = [string]$entry['ResourceId']
    if (([string]$entry['ExtractionAvailability']) -eq 'workspace' -and ([string]$entry['WorkspacePath']).Length -gt 0) {
        $workspaceHashVerified[$rid] = $true
        $sourceHashVerified[$rid] = $true
    }
}
$workspaceCheck = $inventorySummary['WorkspaceCheck']
if (([bool]$workspaceCheck['Checked']) -ne $true -or ([int]$workspaceCheck['MismatchedCount']) -ne 0 -or ([int]$workspaceCheck['Matched']) -ne $workspaceHashVerified.Count) {
    Fail 'inventory WorkspaceCheck does not confirm every workspace file matched its inventory hash'
}

# ---------------------------------------------------------------- existing converted export manifests

# texture full-row manifest
$textureManifest = Join-Path $Workbench 'export-texture-full-manifest-2026-12-16.tsv'
$textureRows = @(Read-Table $textureManifest)
$textureJoined = 0
foreach ($r in $textureRows) {
    $path = Field $r 'identity'
    if (!$byPath.ContainsKey($path)) { Fail ('texture manifest identity is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] (Field $r 'status') (Field $r 'reason') 'export-texture' $true
    $textureJoined++
}
Add-SourceRecord $textureManifest 'converted-export-per-row' $textureRows.Count $textureJoined 'identity equals inventory OriginalPath; status pass/refused'

# model full-row manifest
$modelManifest = Join-Path $Workbench 'export-model-full-manifest-2026-12-16.tsv'
$modelRows = @(Read-Table $modelManifest)
$modelJoined = 0
foreach ($r in $modelRows) {
    $path = Field $r 'identity'
    if (!$byPath.ContainsKey($path)) { Fail ('model manifest identity is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] (Field $r 'status') (Field $r 'reason') 'export-model' $true
    $modelJoined++
}
Add-SourceRecord $modelManifest 'converted-export-per-row' $modelRows.Count $modelJoined 'identity equals inventory OriginalPath; status pass/refused'

# full-row manifest (sprite, collision, script, battle-action, event-script, minimap)
$fullRowManifest = Join-Path $Workbench 'export-full-row-manifest-2026-12-16.tsv'
$fullRowRows = @(Read-Table $fullRowManifest)
$fullRowJoined = 0
$fullRowSuperseded = 0
foreach ($r in $fullRowRows) {
    $fam = Field $r 'family'
    if ($fam -eq 'cell' -or $fam -eq 'animation' -or $fam -eq 'movie' -or $fam -eq 'audio') { $fullRowSuperseded++; continue }
    if ($fam -eq 'sprite') {
        $rid = Field $r 'identity'
        if (!$byId.ContainsKey($rid)) { Fail ('full-row sprite identity is not an inventory ResourceId: ' + $rid) }
    } else {
        $path = Field $r 'identity'
        if ($fam -eq 'minimap') {
            $path = $path.Replace('\', '/')
            if ($path.StartsWith('data/')) { $path = 'data/data/' + $path.Substring(5) }
            $path = $path.Replace(' > ', '!')
        }
        if (!$byPath.ContainsKey($path)) { Fail ('full-row identity is not in the inventory: ' + $fam + ' ' + $path) }
        $rid = $byPath[$path]
    }
    Add-ExportRow $rid (Field $r 'status') (Field $r 'reason') 'export-full' ($fam -eq 'sprite' -or $fam -eq 'minimap')
    $fullRowJoined++
}
Add-SourceRecord $fullRowManifest 'converted-export-per-row' $fullRowRows.Count $fullRowJoined ('sprite by ResourceId, others by OriginalPath (minimap identity normalized); ' + $fullRowSuperseded + ' cell/animation/movie/audio rows superseded by the gap-closure manifest')

# gap-closure manifest (animation, cell, cell-animation, movie, audio)
$gapClosureManifest = Join-Path $Workbench 'export-gap-closure-manifest-2026-12-16.tsv'
$gapRows = @(Read-Table $gapClosureManifest)
$neededPackageIds = @{}
foreach ($r in $gapRows) {
    $fam = Field $r 'family'
    if ($fam -eq 'cell' -or $fam -eq 'cell-animation') {
        $identity = Field $r 'identity'
        if (!$identity.StartsWith('UNPACKED/', [System.StringComparison]::Ordinal)) {
            $parts = $identity.Split('/')
            if ($parts.Count -ge 5 -and $parts[0] -eq 'TEXTURE_2D' -and $parts[1] -eq 'pac') { $neededPackageIds[$parts[2]] = $true }
        }
    }
}
$fileSourceById = @{}
$cellFileLineCount = 0
$cellFileReader = New-Object IO.StreamReader($WorkspaceFilesCsv, [Text.Encoding]::UTF8)
try {
    $firstLine = $true
    while ($null -ne ($line = $cellFileReader.ReadLine())) {
        if ($firstLine) { $firstLine = $false; continue }
        if ($line.Length -eq 0) { continue }
        $cellFileLineCount++
        if ($line -match '^"([^"]*)","[^"]*","[^"]*","([^"]*)"') {
            $fid = $Matches[1]
            if ($neededPackageIds.ContainsKey($fid)) { $fileSourceById[$fid] = $Matches[2] }
        }
    }
} finally { $cellFileReader.Close() }
$gapJoined = 0
foreach ($r in $gapRows) {
    $fam = Field $r 'family'
    if ($fam -eq 'cell' -or $fam -eq 'cell-animation') {
        $identity = Field $r 'identity'
        if ($identity.StartsWith('UNPACKED/', [System.StringComparison]::Ordinal)) {
            $path = $identity.Substring(9)
        } else {
            $parts = $identity.Split('/')
            if ($parts.Count -lt 5 -or $parts[0] -ne 'TEXTURE_2D' -or $parts[1] -ne 'pac') { Fail ('gap-closure cell identity has an unknown shape: ' + $identity) }
            $pkg = $parts[2]
            $fileName = $parts[4]
            if (!$fileSourceById.ContainsKey($pkg)) { Fail ('gap-closure cell package is not in TEXTURE_2D/files.csv: ' + $pkg) }
            $src = ([string]$fileSourceById[$pkg]).Replace('\', '/')
            if ($src.StartsWith('data/')) { $src = 'data/data/' + $src.Substring(5) }
            $src = $src.Replace(' > ', '!')
            $path = $src + '!' + $fileName
        }
        if (!$byPath.ContainsKey($path)) { Fail ('gap-closure cell identity does not map to inventory: ' + $identity + ' -> ' + $path) }
        $rid = $byPath[$path]
    } elseif ($fam -eq 'animation') {
        $path = Field $r 'identity'
        if (!$byPath.ContainsKey($path)) { Fail ('gap-closure animation identity is not in the inventory: ' + $path) }
        $rid = $byPath[$path]
    } elseif ($fam -eq 'movie' -or $fam -eq 'audio') {
        $key = $fam + '|' + (Field $r 'name')
        if (!$byFamilyName.ContainsKey($key) -or $byFamilyName[$key].Count -ne 1) { Fail ('gap-closure ' + $fam + ' name is not unique in the inventory: ' + (Field $r 'name')) }
        $rid = $byFamilyName[$key][0]
    } else {
        Fail ('gap-closure manifest has unexpected family: ' + $fam)
    }
    Add-ExportRow $rid (Field $r 'status') (Field $r 'reason') 'export-gap' $true
    $gapJoined++
}
Add-SourceRecord $gapClosureManifest 'converted-export-per-row' $gapRows.Count $gapJoined 'animation by OriginalPath; cell/cell-animation joined through TEXTURE_2D/files.csv package Id -> Source; movie/audio by unique OriginalFilename'
Add-SourceRecord $WorkspaceFilesCsv 'join-table' $cellFileLineCount $null 'accepted workspace TEXTURE_2D/files.csv; used only to join cell and cell-animation manifest rows to inventory paths'

# data-table text manifest
$dataTableManifest = Join-Path $Workbench 'export-data-table-manifest-2026-12-16.tsv'
$dataTableRows = @(Read-Table $dataTableManifest)
$dataTableJoined = 0
foreach ($r in $dataTableRows) {
    $path = Field $r 'path'
    if (!$byPath.ContainsKey($path)) { Fail ('data-table manifest path is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] (Field $r 'status') (Field $r 'reason') 'export-datatable' $true
    $dataTableJoined++
}
Add-SourceRecord $dataTableManifest 'converted-export-per-row' $dataTableRows.Count $dataTableJoined 'path equals inventory OriginalPath; status pass/refused'

# typed numeric data-table manifest (kept separate from text)
$typedManifest = Join-Path $Workbench 'export-typed-numeric-full-manifest-2026-12-16.tsv'
$typedRows = @(Read-Table $typedManifest)
$typedJoined = 0
foreach ($r in $typedRows) {
    $path = Field $r 'path'
    if (!$byPath.ContainsKey($path)) { Fail ('typed numeric manifest path is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] (Field $r 'status') (Field $r 'reason') 'export-typed' $true
    $typedJoined++
}
Add-SourceRecord $typedManifest 'converted-export-per-row' $typedRows.Count $typedJoined 'path equals inventory OriginalPath; kept separate from text export; a pass here can turn a text refusal into converted-export yes'

# data-table common-format proof manifest (60 open rows: 46 parsed NAT CSV/JSON passes, 14 named refusals).
$dataTableCommonManifestPath = Join-Path $Workbench 'export-data-table-common-format-manifest-2026-12-23.tsv'
if (Test-Path -LiteralPath $dataTableCommonManifestPath -PathType Leaf) {
    $dtcRows = @(Read-Table $dataTableCommonManifestPath)
    $dtcJoined = 0; $dtcPass = 0; $dtcRefused = 0
    foreach ($r in $dtcRows) {
        $rid = (Field $r 'resource_id').Trim()
        $origPath = (Field $r 'original_path').Trim()
        $st = (Field $r 'status').Trim().ToLowerInvariant()
        $reason = (Field $r 'reason').Trim()
        if ($rid.Length -eq 0) { Fail 'data-table common-format manifest row has an empty resource_id' }
        if (!$byId.ContainsKey($rid)) { Fail ('data-table common-format manifest resource_id is not in the inventory: ' + $rid) }
        if ([string]$byId[$rid]['ResourceCategory'] -ne 'data-table') { Fail ('data-table common-format manifest row is not data-table: ' + $rid) }
        if ($origPath.Length -gt 0 -and $origPath -ne [string]$byId[$rid]['OriginalPath']) { Fail ('data-table common-format manifest original_path does not match the inventory for ' + $rid) }
        if ($st -ne 'pass' -and $st -ne 'refused') { Fail ('data-table common-format manifest status is not pass/refused: ' + $st + ' for ' + $rid) }
        Add-Token $rid 'export-datatable-common'
        if ($st -eq 'pass') {
            $commonConverted[$rid] = 'yes'
            $dtcPass++
        } else {
            if ($reason.Length -eq 0) { Fail ('data-table common-format refusal has no ROM reason for ' + $rid) }
            $commonConverted[$rid] = 'no'
            Add-FailureReason $exportRefusal $rid $reason 'converted export'
            $dtcRefused++
        }
        $dtcJoined++
    }
    if ($dtcRows.Count -ne 60 -or $dtcPass -ne 46 -or $dtcRefused -ne 14) { Fail ('data-table common-format manifest rows/pass/refused ' + $dtcRows.Count + '/' + $dtcPass + '/' + $dtcRefused + ', expected 60/46/14') }
    Add-SourceRecord $dataTableCommonManifestPath 'converted-export-per-row' $dtcRows.Count $dtcJoined '60 open data-table rows; identity equals inventory ResourceId and OriginalPath; 46 parsed NAT members pass CSV/JSON checked with Microsoft Excel 16.0 and Python 3.11 csv/json; 14 named refusals carry their exact ROM reason into failure_reason'
    $dataTableProofPath = Join-Path $Workbench 'export-data-table-common-format-proof-2026-12-23.tsv'
    if (Test-Path -LiteralPath $dataTableProofPath -PathType Leaf) {
        Add-SourceRecord $dataTableProofPath 'evidence-doc' $null $null 'data-table common-format proof summary: 60 open rows, 46 CSV/JSON export passes, 14 named refusals with exact ROM reasons; independent Excel and Python CSV/JSON checks'
    }
}

# Texture-member converted-export manifests, refreshed 2026-12-28.
# Active evidence is the fresh single-row ExportConverted run on
# work/agent2-consolidated-converted-export-2026-12-28 at 05005d2 (Agent 2 consolidated
# converter, 2026-12-28) for all 5,609 texture members. The 2026-12-27 converted manifest
# and the 2026-12-23 common-format manifest stay as row-by-row history. This refresh
# changes texture-member rows only.
$commonMember = @{}
$memberReconciliation = $null
$memberCommonManifestPath = Join-Path $Workbench 'export-texture-member-converted-export-manifest-2026-12-28.tsv'
$memberPreviousManifestPath = Join-Path $Workbench 'export-texture-member-converted-export-manifest-2026-12-27.tsv'
$memberOldManifestPath = Join-Path $Workbench 'export-texture-member-common-format-manifest-2026-12-23.tsv'
$memberFreshCommonPath = Join-Path $Workbench 'export-texture-member-common-format-manifest-2026-12-28.tsv'
if (!(Test-Path -LiteralPath $memberCommonManifestPath -PathType Leaf)) { Fail 'texture-member 2026-12-28 converted-export manifest is missing' }
if (!(Test-Path -LiteralPath $memberPreviousManifestPath -PathType Leaf)) { Fail 'texture-member 2026-12-27 history manifest is missing' }
if (!(Test-Path -LiteralPath $memberOldManifestPath -PathType Leaf)) { Fail 'texture-member 2026-12-23 history manifest is missing' }
if (!(Test-Path -LiteralPath $memberFreshCommonPath -PathType Leaf)) { Fail 'texture-member 2026-12-28 common-format manifest is missing' }
$tmcOldRows = @(Read-Table $memberOldManifestPath)
$tmcOldById = @{}
$tmcOldPass = 0; $tmcOldRefused = 0
$tmcOldGroups = @{}
foreach ($r in $tmcOldRows) {
    $orid = (Field $r 'resource_id').Trim()
    $ost = (Field $r 'status').Trim().ToLowerInvariant()
    $og = (Field $r 'refusal_group').Trim()
    if ($orid.Length -eq 0) { Fail 'texture-member 2026-12-23 manifest row has an empty resource_id' }
    if ($tmcOldById.ContainsKey($orid)) { Fail ('texture-member 2026-12-23 manifest has duplicate resource_id ' + $orid) }
    if ($ost -eq 'pass') {
        if ($og.Length -ne 0) { Fail ('texture-member 2026-12-23 manifest pass row has a refusal_group ' + $orid) }
        $tmcOldPass++
    } elseif ($ost -eq 'refused') {
        if ($og -ne 'NCGR no grid' -and $og -ne 'BCFG header variants' -and $og -ne 'BNSC pairing' -and $og -ne 'BNCG palette') { Fail ('texture-member 2026-12-23 manifest refusal has unknown refusal_group ' + $og + ' for ' + $orid) }
        if (!$tmcOldGroups.ContainsKey($og)) { $tmcOldGroups[$og] = 0 }
        $tmcOldGroups[$og] = [int]$tmcOldGroups[$og] + 1
        $tmcOldRefused++
    } else { Fail ('texture-member 2026-12-23 manifest status is not pass/refused: ' + $ost + ' for ' + $orid) }
    $tmcOldById[$orid] = @{ Status = $ost; Group = $og }
}
if ($tmcOldRows.Count -ne 5609 -or $tmcOldPass -ne 4820 -or $tmcOldRefused -ne 789) { Fail ('texture-member 2026-12-23 manifest rows/pass/refused ' + $tmcOldRows.Count + '/' + $tmcOldPass + '/' + $tmcOldRefused + ', expected 5609/4820/789') }
if ([int]$tmcOldGroups['NCGR no grid'] -ne 224 -or [int]$tmcOldGroups['BCFG header variants'] -ne 126 -or [int]$tmcOldGroups['BNSC pairing'] -ne 291 -or [int]$tmcOldGroups['BNCG palette'] -ne 148) { Fail 'texture-member 2026-12-23 manifest refusal groups do not match 224 NCGR no grid / 126 BCFG header variants / 291 BNSC pairing / 148 BNCG palette' }

$tmcPrevRows = @(Read-Table $memberPreviousManifestPath)
$tmcPrevById = @{}
$tmcPrevPass = 0; $tmcPrevRefused = 0
$tmcPrevGroups = @{}
foreach ($r in $tmcPrevRows) {
    $prid = (Field $r 'resource_id').Trim()
    $pst = (Field $r 'status').Trim().ToLowerInvariant()
    $pgrp = (Field $r 'refusal_group').Trim()
    if ($prid.Length -eq 0) { Fail 'texture-member 2026-12-27 manifest row has an empty resource_id' }
    if ($tmcPrevById.ContainsKey($prid)) { Fail ('texture-member 2026-12-27 manifest has duplicate resource_id ' + $prid) }
    if ($pst -eq 'pass') {
        if ($pgrp.Length -ne 0) { Fail ('texture-member 2026-12-27 manifest pass row has a refusal_group ' + $prid) }
        $tmcPrevPass++
    } elseif ($pst -eq 'refused') {
        if (@('ambiguous palette bank binding','missing or ambiguous BNCL palette pairing','ambiguous tile-index fit','no fitting sibling BNCG tileset','OBJ sprite pairing ambiguous or unproved','unsupported affine object','incomplete NCGR tile coverage','no confirmed converted export route') -notcontains $pgrp) { Fail ('texture-member 2026-12-27 manifest refusal has unknown refusal_group ' + $pgrp + ' for ' + $prid) }
        if (!$tmcPrevGroups.ContainsKey($pgrp)) { $tmcPrevGroups[$pgrp] = 0 }
        $tmcPrevGroups[$pgrp] = [int]$tmcPrevGroups[$pgrp] + 1
        $tmcPrevRefused++
    } else { Fail ('texture-member 2026-12-27 manifest status is not pass/refused: ' + $pst + ' for ' + $prid) }
    $tmcPrevById[$prid] = @{ Status = $pst; Group = $pgrp }
}
if ($tmcPrevRows.Count -ne 5609 -or $tmcPrevPass -ne 4683 -or $tmcPrevRefused -ne 926) { Fail ('texture-member 2026-12-27 manifest rows/pass/refused ' + $tmcPrevRows.Count + '/' + $tmcPrevPass + '/' + $tmcPrevRefused + ', expected 5609/4683/926') }
if ([int]$tmcPrevGroups['ambiguous palette bank binding'] -ne 81 -or [int]$tmcPrevGroups['missing or ambiguous BNCL palette pairing'] -ne 146 -or [int]$tmcPrevGroups['ambiguous tile-index fit'] -ne 52 -or [int]$tmcPrevGroups['no fitting sibling BNCG tileset'] -ne 15 -or [int]$tmcPrevGroups['OBJ sprite pairing ambiguous or unproved'] -ne 99 -or [int]$tmcPrevGroups['unsupported affine object'] -ne 14 -or [int]$tmcPrevGroups['incomplete NCGR tile coverage'] -ne 10 -or [int]$tmcPrevGroups['no confirmed converted export route'] -ne 509 -or $tmcPrevGroups.Count -ne 8) { Fail 'texture-member 2026-12-27 manifest refusal causes do not match 81/146/52/15/99/14/10/509' }

$tmcRows = @(Read-Table $memberCommonManifestPath)
$tmcJoined = 0; $tmcPass = 0; $tmcRefused = 0
$tmcGroups = @{}
$tmcFormatPass = @{}; $tmcFormatRefused = @{}
$tmcConverters = @{}
$tmcPrevGroupNowPass = @{}; $tmcPrevGroupNowRefused = @{}
$tmcPrevPassNowRefusedFmt = @{}
$tmcPrevPassNowPass = 0; $tmcPrevPassNowRefused = 0
$tmcPrevRefusedNowPass = 0; $tmcPrevRefusedNowRefused = 0
$tmcPrevGroupChanged = 0
$tmcBaseGroupNowPass = @{}; $tmcBaseGroupNowRefused = @{}
$tmcBasePassNowRefusedFmt = @{}
$tmcBasePassNowPass = 0; $tmcBasePassNowRefused = 0
$tmcBaseRefusedNowPass = 0; $tmcBaseRefusedNowRefused = 0
foreach ($r in $tmcRows) {
    $rid = (Field $r 'resource_id').Trim()
    $famVal = (Field $r 'family').Trim()
    $origPath = (Field $r 'original_path').Trim()
    $fmtVal = (Field $r 'format').Trim().ToUpperInvariant()
    $st = (Field $r 'status').Trim().ToLowerInvariant()
    $converter = (Field $r 'converter').Trim().ToLowerInvariant()
    $group = (Field $r 'refusal_group').Trim()
    $reason = (Field $r 'reason').Trim()
    $oldStatus = (Field $r 'old_status').Trim().ToLowerInvariant()
    $oldGroup = (Field $r 'old_refusal_group').Trim()
    $contentSha = (Field $r 'content_sha256').Trim().ToLowerInvariant()
    if ($rid.Length -eq 0) { Fail 'texture-member converted-export manifest row has an empty resource_id' }
    if (!$byId.ContainsKey($rid)) { Fail ('texture-member converted-export manifest resource_id is not in the inventory: ' + $rid) }
    if ([string]$byId[$rid]['ResourceCategory'] -ne 'texture-member' -or $famVal -ne 'texture-member') { Fail ('texture-member converted-export manifest row is not texture-member: ' + $rid) }
    if ($origPath -ne [string]$byId[$rid]['OriginalPath']) { Fail ('texture-member converted-export manifest original_path does not match the inventory for ' + $rid) }
    if (@('BCFG','BNCG','BNSC','NCGR','BNCL','NCLR') -notcontains $fmtVal) { Fail ('texture-member converted-export manifest has unknown format ' + $fmtVal + ' for ' + $rid) }
    if ($commonMember.ContainsKey($rid)) { Fail ('texture-member converted-export manifest has duplicate resource_id ' + $rid) }
    if (!$tmcOldById.ContainsKey($rid)) { Fail ('texture-member converted-export manifest row is missing from the 2026-12-23 manifest: ' + $rid) }
    if (!$tmcPrevById.ContainsKey($rid)) { Fail ('texture-member converted-export manifest row is missing from the 2026-12-27 manifest: ' + $rid) }
    if ([string]$tmcPrevById[$rid]['Status'] -ne $oldStatus -or [string]$tmcPrevById[$rid]['Group'] -ne $oldGroup) { Fail ('texture-member converted-export manifest old_status/old_refusal_group does not match the 2026-12-27 manifest for ' + $rid) }
    Add-Token $rid 'export-texture-member'
    if ($st -eq 'pass') {
        if (@('bcfg-clips','bncg-tile','bnsc-screen','ncgr-cells','palette-swatch') -notcontains $converter) { Fail ('texture-member converted-export pass has unknown converter ' + $converter + ' for ' + $rid) }
        if ($group.Length -ne 0 -or $reason.Length -ne 0) { Fail ('texture-member converted-export pass has a refusal group or reason for ' + $rid) }
        if ($contentSha -notmatch '^[0-9a-f]{64}$' -or $contentSha -ne ([string]$byId[$rid]['SHA256']).ToLowerInvariant()) { Fail ('texture-member converted-export pass content_sha256 does not equal the inventory SHA-256 for ' + $rid) }
        $commonMember[$rid] = 'yes'
        $tmcPass++
        if (!$tmcConverters.ContainsKey($converter)) { $tmcConverters[$converter] = 0 }
        $tmcConverters[$converter] = [int]$tmcConverters[$converter] + 1
        if (!$tmcFormatPass.ContainsKey($fmtVal)) { $tmcFormatPass[$fmtVal] = 0 }
        $tmcFormatPass[$fmtVal] = [int]$tmcFormatPass[$fmtVal] + 1
    } elseif ($st -eq 'refused') {
        if ($reason.Length -eq 0) { Fail ('texture-member converted-export refusal has no ROM reason for ' + $rid) }
        $okGroup = $false
        if ($fmtVal -eq 'BNCG' -and ($group -eq 'ambiguous palette bank binding' -or $group -eq 'missing or ambiguous BNCL palette pairing')) { $okGroup = $true }
        if ($fmtVal -eq 'BNSC' -and ($group -eq 'missing or ambiguous BNCL palette pairing' -or $group -eq 'ambiguous tile-index fit' -or $group -eq 'no fitting sibling BNCG tileset')) { $okGroup = $true }
        if ($fmtVal -eq 'NCGR' -and ($group -eq 'OBJ sprite pairing ambiguous or unproved' -or $group -eq 'unsupported affine object' -or $group -eq 'incomplete NCGR tile coverage')) { $okGroup = $true }
        if (($fmtVal -eq 'BNCL' -or $fmtVal -eq 'NCLR') -and $group -eq 'no confirmed converted export route') { $okGroup = $true }
        if (!$okGroup) { Fail ('texture-member converted-export refusal has unknown refusal_group ' + $group + ' for format ' + $fmtVal + ' (' + $rid + ')') }
        $wantConverter = ''
        if ($fmtVal -eq 'BNCG') { $wantConverter = 'bncg-tile' }
        elseif ($fmtVal -eq 'BNSC') { $wantConverter = 'bnsc-screen' }
        elseif ($fmtVal -eq 'NCGR') { $wantConverter = 'ncgr-cells' }
        if ($converter -ne $wantConverter) { Fail ('texture-member converted-export refusal converter ' + $converter + ' does not match format ' + $fmtVal + ' for ' + $rid) }
        if ($contentSha.Length -ne 0) { Fail ('texture-member converted-export refusal has a content_sha256 for ' + $rid) }
        $commonMember[$rid] = 'no'
        Add-FailureReason $exportRefusal $rid $reason 'converted export'
        if (!$tmcGroups.ContainsKey($group)) { $tmcGroups[$group] = 0 }
        $tmcGroups[$group] = [int]$tmcGroups[$group] + 1
        if (!$tmcFormatRefused.ContainsKey($fmtVal)) { $tmcFormatRefused[$fmtVal] = 0 }
        $tmcFormatRefused[$fmtVal] = [int]$tmcFormatRefused[$fmtVal] + 1
        $tmcRefused++
    } else { Fail ('texture-member converted-export manifest status is not pass/refused: ' + $st + ' for ' + $rid) }
    if ($oldStatus -eq 'pass') {
        if ($st -eq 'pass') { $tmcPrevPassNowPass++ }
        else {
            $tmcPrevPassNowRefused++
            if (!$tmcPrevPassNowRefusedFmt.ContainsKey($fmtVal)) { $tmcPrevPassNowRefusedFmt[$fmtVal] = 0 }
            $tmcPrevPassNowRefusedFmt[$fmtVal] = [int]$tmcPrevPassNowRefusedFmt[$fmtVal] + 1
        }
    } else {
        if ($st -eq 'pass') {
            $tmcPrevRefusedNowPass++
            if (!$tmcPrevGroupNowPass.ContainsKey($oldGroup)) { $tmcPrevGroupNowPass[$oldGroup] = 0 }
            $tmcPrevGroupNowPass[$oldGroup] = [int]$tmcPrevGroupNowPass[$oldGroup] + 1
        } else {
            $tmcPrevRefusedNowRefused++
            if (!$tmcPrevGroupNowRefused.ContainsKey($oldGroup)) { $tmcPrevGroupNowRefused[$oldGroup] = 0 }
            $tmcPrevGroupNowRefused[$oldGroup] = [int]$tmcPrevGroupNowRefused[$oldGroup] + 1
            if ($oldGroup -ne $group) { $tmcPrevGroupChanged++ }
        }
    }
    $baseStatus = [string]$tmcOldById[$rid]['Status']; $baseGroup = [string]$tmcOldById[$rid]['Group']
    if ($baseStatus -eq 'pass') {
        if ($st -eq 'pass') { $tmcBasePassNowPass++ }
        else {
            $tmcBasePassNowRefused++
            if (!$tmcBasePassNowRefusedFmt.ContainsKey($fmtVal)) { $tmcBasePassNowRefusedFmt[$fmtVal] = 0 }
            $tmcBasePassNowRefusedFmt[$fmtVal] = [int]$tmcBasePassNowRefusedFmt[$fmtVal] + 1
        }
    } else {
        if ($st -eq 'pass') {
            $tmcBaseRefusedNowPass++
            if (!$tmcBaseGroupNowPass.ContainsKey($baseGroup)) { $tmcBaseGroupNowPass[$baseGroup] = 0 }
            $tmcBaseGroupNowPass[$baseGroup] = [int]$tmcBaseGroupNowPass[$baseGroup] + 1
        } else {
            $tmcBaseRefusedNowRefused++
            if (!$tmcBaseGroupNowRefused.ContainsKey($baseGroup)) { $tmcBaseGroupNowRefused[$baseGroup] = 0 }
            $tmcBaseGroupNowRefused[$baseGroup] = [int]$tmcBaseGroupNowRefused[$baseGroup] + 1
        }
    }
    $tmcJoined++
}
if ($tmcRows.Count -ne 5609 -or $tmcPass -ne 5205 -or $tmcRefused -ne 404) { Fail ('texture-member converted-export manifest rows/pass/refused ' + $tmcRows.Count + '/' + $tmcPass + '/' + $tmcRefused + ', expected 5609/5205/404') }
if ($tmcOldById.Count -ne 5609 -or $tmcPrevById.Count -ne 5609) { Fail ('texture-member history manifest IDs do not cover the fresh manifest: ' + $tmcOldById.Count + '/' + $tmcPrevById.Count) }
if ([int]$tmcGroups['ambiguous palette bank binding'] -ne 81 -or [int]$tmcGroups['missing or ambiguous BNCL palette pairing'] -ne 146 -or
    [int]$tmcGroups['ambiguous tile-index fit'] -ne 52 -or [int]$tmcGroups['no fitting sibling BNCG tileset'] -ne 15 -or
    [int]$tmcGroups['OBJ sprite pairing ambiguous or unproved'] -ne 86 -or [int]$tmcGroups['unsupported affine object'] -ne 14 -or
    [int]$tmcGroups['incomplete NCGR tile coverage'] -ne 10 -or ($tmcGroups.ContainsKey('no confirmed converted export route') -and [int]$tmcGroups['no confirmed converted export route'] -ne 0) -or
    $tmcGroups.Count -ne 7) {
    Fail 'texture-member converted-export refusal causes do not match 81 ambiguous palette bank binding / 146 missing or ambiguous BNCL palette pairing / 52 ambiguous tile-index fit / 15 no fitting sibling BNCG tileset / 86 OBJ sprite pairing ambiguous or unproved / 14 unsupported affine object / 10 incomplete NCGR tile coverage / 0 no confirmed converted export route'
}
if ([int]$tmcFormatPass['BCFG'] -ne 3778 -or [int]$tmcFormatRefused['BCFG'] -ne 0 -or
    [int]$tmcFormatPass['BNCG'] -ne 272 -or [int]$tmcFormatRefused['BNCG'] -ne 136 -or
    [int]$tmcFormatPass['BNSC'] -ne 532 -or [int]$tmcFormatRefused['BNSC'] -ne 158 -or
    [int]$tmcFormatPass['NCGR'] -ne 114 -or [int]$tmcFormatRefused['NCGR'] -ne 110 -or
    [int]$tmcFormatPass['BNCL'] -ne 370 -or ($tmcFormatRefused.ContainsKey('BNCL') -and [int]$tmcFormatRefused['BNCL'] -ne 0) -or
    [int]$tmcFormatPass['NCLR'] -ne 139 -or ($tmcFormatRefused.ContainsKey('NCLR') -and [int]$tmcFormatRefused['NCLR'] -ne 0)) {
    Fail 'texture-member converted-export format counts do not match BCFG 3778/0, BNCG 272/136, BNSC 532/158, NCGR 114/110, BNCL 370/0, NCLR 139/0'
}
if ([int]$tmcConverters['bcfg-clips'] -ne 3778 -or [int]$tmcConverters['bnsc-screen'] -ne 532 -or [int]$tmcConverters['bncg-tile'] -ne 272 -or [int]$tmcConverters['ncgr-cells'] -ne 114 -or [int]$tmcConverters['palette-swatch'] -ne 509 -or ($tmcConverters.Count -ne 5)) {
    Fail 'texture-member converted-export pass converters do not match bcfg-clips 3778 / bnsc-screen 532 / bncg-tile 272 / ncgr-cells 114 / palette-swatch 509'
}
if ($tmcPrevPassNowPass -ne 4683 -or $tmcPrevPassNowRefused -ne 0 -or $tmcPrevRefusedNowPass -ne 522 -or $tmcPrevRefusedNowRefused -ne 404) {
    Fail ('texture-member 2026-12-27 transitions do not match 4683 pass/pass, 0 pass/refused, 522 refused/pass, 404 refused/refused: ' + $tmcPrevPassNowPass + '/' + $tmcPrevPassNowRefused + '/' + $tmcPrevRefusedNowPass + '/' + $tmcPrevRefusedNowRefused)
}
if ($tmcPrevGroupChanged -ne 0) { Fail ('texture-member refused rows changed refusal cause from 2026-12-27: ' + $tmcPrevGroupChanged) }
if ([int]$tmcPrevGroupNowPass['no confirmed converted export route'] -ne 509 -or [int]$tmcPrevGroupNowPass['OBJ sprite pairing ambiguous or unproved'] -ne 13 -or ($tmcPrevGroupNowPass.Count -ne 2)) {
    Fail 'texture-member 2026-12-27 refused rows now converted do not match no confirmed converted export route 509 / OBJ sprite pairing ambiguous or unproved 13'
}
if ([int]$tmcPrevGroupNowRefused['ambiguous palette bank binding'] -ne 81 -or [int]$tmcPrevGroupNowRefused['missing or ambiguous BNCL palette pairing'] -ne 146 -or [int]$tmcPrevGroupNowRefused['ambiguous tile-index fit'] -ne 52 -or [int]$tmcPrevGroupNowRefused['no fitting sibling BNCG tileset'] -ne 15 -or [int]$tmcPrevGroupNowRefused['OBJ sprite pairing ambiguous or unproved'] -ne 86 -or [int]$tmcPrevGroupNowRefused['unsupported affine object'] -ne 14 -or [int]$tmcPrevGroupNowRefused['incomplete NCGR tile coverage'] -ne 10 -or ($tmcPrevGroupNowRefused.ContainsKey('no confirmed converted export route') -and [int]$tmcPrevGroupNowRefused['no confirmed converted export route'] -ne 0) -or $tmcPrevGroupNowRefused.Count -ne 7) {
    Fail 'texture-member 2026-12-27 refused rows still refused do not match 81/146/52/15/86/14/10'
}
if ($tmcBasePassNowPass -ne 4818 -or $tmcBasePassNowRefused -ne 2 -or $tmcBaseRefusedNowPass -ne 387 -or $tmcBaseRefusedNowRefused -ne 402) {
    Fail ('texture-member 2026-12-23 transitions do not match 4818 pass/pass, 2 pass/refused, 387 refused/pass, 402 refused/refused: ' + $tmcBasePassNowPass + '/' + $tmcBasePassNowRefused + '/' + $tmcBaseRefusedNowPass + '/' + $tmcBaseRefusedNowRefused)
}
if ([int]$tmcBasePassNowRefusedFmt['BNSC'] -ne 2 -or $tmcBasePassNowRefusedFmt.Count -ne 1) { Fail 'texture-member 2026-12-23 passes now refused do not match BNSC 2' }
if ([int]$tmcBaseGroupNowPass['BCFG header variants'] -ne 126 -or [int]$tmcBaseGroupNowPass['BNCG palette'] -ne 12 -or [int]$tmcBaseGroupNowPass['BNSC pairing'] -ne 135 -or [int]$tmcBaseGroupNowPass['NCGR no grid'] -ne 114 -or $tmcBaseGroupNowPass.Count -ne 4 -or
    [int]$tmcBaseGroupNowRefused['BNCG palette'] -ne 136 -or [int]$tmcBaseGroupNowRefused['BNSC pairing'] -ne 156 -or [int]$tmcBaseGroupNowRefused['NCGR no grid'] -ne 110 -or $tmcBaseGroupNowRefused.Count -ne 3) {
    Fail 'texture-member 2026-12-23 refusal group transitions do not match BCFG 126/0, BNCG palette 12/136, BNSC pairing 135/156, NCGR no grid 114/110'
}
$tmcFreshCommonRows = @(Read-Table $memberFreshCommonPath)
$tmcCommonPass = 0; $tmcCommonRefused = 0
$tmcCommonKinds = @{}
$tmcCommonGroups = @{}
foreach ($r in $tmcFreshCommonRows) {
    $crid = (Field $r 'resource_id').Trim()
    $cfamVal = (Field $r 'family').Trim()
    $corigPath = (Field $r 'original_path').Trim()
    $cfmtVal = (Field $r 'format').Trim().ToUpperInvariant()
    $cst = (Field $r 'status').Trim().ToLowerInvariant()
    $ckind = (Field $r 'export_kind').Trim().ToLowerInvariant()
    $cgroup = (Field $r 'refusal_group').Trim()
    $creason = (Field $r 'reason').Trim()
    if ($crid.Length -eq 0 -or !$byId.ContainsKey($crid)) { Fail ('texture-member new common-format manifest row has an unknown resource_id: ' + $crid) }
    if ([string]$byId[$crid]['ResourceCategory'] -ne 'texture-member' -or $cfamVal -ne 'texture-member') { Fail ('texture-member new common-format manifest row is not texture-member: ' + $crid) }
    if ($corigPath -ne [string]$byId[$crid]['OriginalPath']) { Fail ('texture-member new common-format manifest original_path does not match the inventory for ' + $crid) }
    if (@('BCFG','BNCG','BNSC','NCGR','BNCL','NCLR') -notcontains $cfmtVal) { Fail ('texture-member new common-format manifest has unknown format ' + $cfmtVal + ' for ' + $crid) }
    if (!$commonMember.ContainsKey($crid)) { Fail ('texture-member new common-format manifest row is missing from the 2026-12-28 converted manifest: ' + $crid) }
    if ($cst -eq 'pass') {
        if ($ckind -ne 'csv' -and $ckind -ne 'png') { Fail ('texture-member new common-format manifest pass has unknown export_kind ' + $ckind + ' for ' + $crid) }
        if ($cgroup.Length -ne 0 -or $creason.Length -ne 0) { Fail ('texture-member new common-format manifest pass has a refusal group or reason for ' + $crid) }
        if ([string]$commonMember[$crid] -ne 'yes') { Fail ('texture-member new common-format manifest pass disagrees with the 2026-12-28 converted manifest for ' + $crid) }
        if (!$tmcCommonKinds.ContainsKey($ckind)) { $tmcCommonKinds[$ckind] = 0 }
        $tmcCommonKinds[$ckind] = [int]$tmcCommonKinds[$ckind] + 1
        $tmcCommonPass++
    } elseif ($cst -eq 'refused') {
        if ($ckind.Length -ne 0) { Fail ('texture-member new common-format manifest refusal has an export_kind for ' + $crid) }
        if ($creason.Length -eq 0 -or ($cfmtVal -eq 'BNCG' -and $cgroup -ne 'ambiguous palette bank binding' -and $cgroup -ne 'missing or ambiguous BNCL palette pairing') -or ($cfmtVal -eq 'BNSC' -and $cgroup -ne 'missing or ambiguous BNCL palette pairing' -and $cgroup -ne 'ambiguous tile-index fit' -and $cgroup -ne 'no fitting sibling BNCG tileset') -or ($cfmtVal -eq 'NCGR' -and $cgroup -ne 'OBJ sprite pairing ambiguous or unproved' -and $cgroup -ne 'unsupported affine object' -and $cgroup -ne 'incomplete NCGR tile coverage')) { Fail ('texture-member new common-format manifest refusal cause is invalid for ' + $crid) }
        if ([string]$commonMember[$crid] -ne 'no') { Fail ('texture-member new common-format manifest refusal disagrees with the 2026-12-28 converted manifest for ' + $crid) }
        if (!$tmcCommonGroups.ContainsKey($cgroup)) { $tmcCommonGroups[$cgroup] = 0 }
        $tmcCommonGroups[$cgroup] = [int]$tmcCommonGroups[$cgroup] + 1
        $tmcCommonRefused++
    } else { Fail ('texture-member new common-format manifest status is not pass/refused: ' + $cst + ' for ' + $crid) }
}
if ($tmcFreshCommonRows.Count -ne 5609 -or $tmcCommonPass -ne 5205 -or $tmcCommonRefused -ne 404) { Fail ('texture-member new common-format manifest rows/pass/refused ' + $tmcFreshCommonRows.Count + '/' + $tmcCommonPass + '/' + $tmcCommonRefused + ', expected 5609/5205/404') }
if ([int]$tmcCommonKinds['csv'] -ne 3778 -or [int]$tmcCommonKinds['png'] -ne 1427 -or $tmcCommonKinds.Count -ne 2) { Fail 'texture-member new common-format manifest export kinds do not match csv 3778 / png 1427' }
if ([int]$tmcCommonGroups['ambiguous palette bank binding'] -ne 81 -or [int]$tmcCommonGroups['missing or ambiguous BNCL palette pairing'] -ne 146 -or [int]$tmcCommonGroups['ambiguous tile-index fit'] -ne 52 -or [int]$tmcCommonGroups['no fitting sibling BNCG tileset'] -ne 15 -or [int]$tmcCommonGroups['OBJ sprite pairing ambiguous or unproved'] -ne 86 -or [int]$tmcCommonGroups['unsupported affine object'] -ne 14 -or [int]$tmcCommonGroups['incomplete NCGR tile coverage'] -ne 10 -or $tmcCommonGroups.Count -ne 7) { Fail 'texture-member new common-format manifest refusal causes do not match 81/146/52/15/86/14/10' }
$memberReconciliation = [ordered]@{
    Scope = 'texture-member only; all other families are unchanged'
    RefreshedDate = '2026-12-28'
    Evidence = 'Fresh single-row ExportConverted and common-format run on work/agent2-consolidated-converted-export-2026-12-28 at 05005d2 for all 5,609 texture members; Agent 2 consolidated converted export 2026-12-28'
    FreshManifest = 'docs/workbench/export-texture-member-converted-export-manifest-2026-12-28.tsv'
    CommonFormatManifest = 'docs/workbench/export-texture-member-common-format-manifest-2026-12-28.tsv'
    PreviousManifest = 'docs/workbench/export-texture-member-converted-export-manifest-2026-12-27.tsv'
    OldManifest = 'docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv'
    Rows = 5609
    FreshConverted = 5205
    FreshRefused = 404
    PreviousConverted = 4683
    PreviousRefused = 926
    PreviousRefusedNowConverted = 522
    PreviousPassNowRefused = 0
    PreviousRefusedStillRefused = 404
    PreviousPassStillConverted = 4683
    OldConverted = 4820
    OldRefused = 789
    OldRefusedNowConverted = 387
    OldPassNowRefused = 2
    OldRefusedStillRefused = 402
    OldPassStillConverted = 4818
    CommonFormat = [ordered]@{
        Rows = 5609
        Converted = 5205
        Refused = 404
        PngPass = 1427
        CsvPass = 3778
        CsvPngPass = 0
        MatchesConvertedManifest = $true
    }
    OldGroups = @(
        [ordered]@{ Group = 'BNCG palette'; OldRows = 148; FreshConverted = 12; FreshRefused = 136; Causes = 'ambiguous palette bank binding 81; missing or ambiguous BNCL palette pairing 55' },
        [ordered]@{ Group = 'BNSC pairing'; OldRows = 291; FreshConverted = 135; FreshRefused = 156; Causes = 'missing or ambiguous BNCL palette pairing 91; ambiguous tile-index fit 50; no fitting sibling BNCG tileset 15' },
        [ordered]@{ Group = 'NCGR no grid'; OldRows = 224; FreshConverted = 114; FreshRefused = 110; Causes = 'OBJ sprite pairing ambiguous or unproved 86; unsupported affine object 14; incomplete NCGR tile coverage 10' },
        [ordered]@{ Group = 'BCFG header variants'; OldRows = 126; FreshConverted = 126; FreshRefused = 0; Causes = 'none: f396a08 LZ10-aware BCFG decode; writer/reader gap, not missing data' }
    )
    FreshRefusals = @(
        [ordered]@{ Cause = 'ambiguous palette bank binding'; Format = 'BNCG'; Rows = 81; PreviousSource = '2026-12-27 ambiguous palette bank binding 81' },
        [ordered]@{ Cause = 'missing or ambiguous BNCL palette pairing'; Format = 'BNCG+BNSC'; Rows = 146; PreviousSource = '2026-12-27 missing or ambiguous BNCL palette pairing 146' },
        [ordered]@{ Cause = 'ambiguous tile-index fit'; Format = 'BNSC'; Rows = 52; PreviousSource = '2026-12-27 ambiguous tile-index fit 52' },
        [ordered]@{ Cause = 'no fitting sibling BNCG tileset'; Format = 'BNSC'; Rows = 15; PreviousSource = '2026-12-27 no fitting sibling BNCG tileset 15' },
        [ordered]@{ Cause = 'OBJ sprite pairing ambiguous or unproved'; Format = 'NCGR'; Rows = 86; PreviousSource = '2026-12-27 OBJ sprite pairing ambiguous or unproved 99; 13 now convert through NCGR R1/R2 OBJ cell conversion' },
        [ordered]@{ Cause = 'unsupported affine object'; Format = 'NCGR'; Rows = 14; PreviousSource = '2026-12-27 unsupported affine object 14' },
        [ordered]@{ Cause = 'incomplete NCGR tile coverage'; Format = 'NCGR'; Rows = 10; PreviousSource = '2026-12-27 incomplete NCGR tile coverage 10' },
        [ordered]@{ Cause = 'no confirmed converted export route'; Format = 'BNCL+NCLR'; Rows = 0; PreviousSource = '2026-12-27 no confirmed converted export route 509; now empty: BNCL/NCLR palette-swatch route added' }
    )
    EmptyCauses = @('no confirmed converted export route (509 rows on 2026-12-27; now 0)')
    NewCauses = @()
    PreviousGroups = @(
        [ordered]@{ Group = 'ambiguous palette bank binding'; PreviousRows = 81; FreshConverted = 0; FreshRefused = 81 }
        [ordered]@{ Group = 'missing or ambiguous BNCL palette pairing'; PreviousRows = 146; FreshConverted = 0; FreshRefused = 146 }
        [ordered]@{ Group = 'ambiguous tile-index fit'; PreviousRows = 52; FreshConverted = 0; FreshRefused = 52 }
        [ordered]@{ Group = 'no fitting sibling BNCG tileset'; PreviousRows = 15; FreshConverted = 0; FreshRefused = 15 }
        [ordered]@{ Group = 'OBJ sprite pairing ambiguous or unproved'; PreviousRows = 99; FreshConverted = 13; FreshRefused = 86 }
        [ordered]@{ Group = 'unsupported affine object'; PreviousRows = 14; FreshConverted = 0; FreshRefused = 14 }
        [ordered]@{ Group = 'incomplete NCGR tile coverage'; PreviousRows = 10; FreshConverted = 0; FreshRefused = 10 }
        [ordered]@{ Group = 'no confirmed converted export route'; PreviousRows = 509; FreshConverted = 509; FreshRefused = 0 }
    )
    WhyDifferent = 'Against 2026-12-27 (4,683 / 926), 522 refused rows now convert (509 BNCL/NCLR palette-swatch rows and 13 NCGR OBJ sprite-pairing rows), 404 still refuse with the same seven causes, 4,683 old passes still convert, and 0 old passes regress. Against 2026-12-23 (4,820 / 789), 387 old refusals now convert (BCFG 126, BNCG 12, BNSC 135, NCGR 114), 402 still refuse, 2 old BNSC PNG passes still refuse under the strict tile-fit pairing, and 4,818 old passes still convert. The consolidated converter adds the BNCL/NCLR palette-swatch route and connects NCGR R1/R2 OBJ cell output to the shared texture-member service; these 5,205 / 404 totals equal Agent 2 consolidated export report totals (5,205 / 404).'
    Denominators = [ordered]@{ Inventory = 104031; HistoricalNonGap = 96568; ApplicableAssets = 96318; PlaceholdersNotApplicable = 250; RangesOutOfApplicable = 7463; TextureOccurrenceDenominator = 5609 }
}
Add-SourceRecord $memberCommonManifestPath 'converted-export-per-row' $tmcRows.Count $tmcJoined 'active texture-member converted-export evidence (2026-12-28 refresh, replaces the 2026-12-27 manifest for texture-member rows only; all other families unchanged); 5,609 rows: 5,205 pass (3,778 BCFG bcfg-clips, 532 BNSC bnsc-screen, 272 BNCG bncg-tile, 114 NCGR ncgr-cells, 509 BNCL/NCLR palette-swatch) and 404 named refusals (81 ambiguous palette bank binding, 146 missing or ambiguous BNCL palette pairing, 52 ambiguous tile-index fit, 15 no fitting sibling BNCG tileset, 86 OBJ sprite pairing ambiguous or unproved, 14 unsupported affine object, 10 incomplete NCGR tile coverage, 0 no confirmed converted export route); identity equals inventory ResourceId, OriginalPath and SHA-256 for pass rows; fresh run on work/agent2-consolidated-converted-export-2026-12-28 at 05005d2, Agent 2 consolidated converted export 2026-12-28'
Add-SourceRecord $memberFreshCommonPath 'converted-export-per-row-common-format' $tmcFreshCommonRows.Count $tmcFreshCommonRows.Count 'regenerated 2026-12-28 texture-member common-format manifest from the same consolidated service (All Files PNG exporter for image members and BCFG clip-list CSV exporter); 5,609 rows: 5,205 pass (3,778 csv, 1,427 png, 0 csv+png) and 404 named refusals; pass/refused set and causes agree row by row with the 2026-12-28 converted-export manifest'
Add-SourceRecord $memberPreviousManifestPath 'converted-export-per-row-history' $tmcPrevRows.Count $tmcRows.Count 'superseded 2026-12-27 texture-member converted-export manifest kept for reconciliation history only (4,683 pass, 926 named refusals in 8 causes); no ledger value comes from this file; old_status/old_refusal_group in the 2026-12-28 manifest are compared row by row with this file'
Add-SourceRecord $memberOldManifestPath 'converted-export-per-row-history' $tmcOldRows.Count $tmcRows.Count 'superseded 2026-12-23 texture-member common-format manifest kept for reconciliation history only (4,820 pass, 789 named refusals in 4 groups); no ledger value comes from this file; 2026-12-23 group numbers are compared row by row with the 2026-12-28 manifest'
$memberProofPath = Join-Path $Workbench 'export-texture-member-common-format-proof-2026-12-23.tsv'
if (Test-Path -LiteralPath $memberProofPath -PathType Leaf) {
    Add-SourceRecord $memberProofPath 'evidence-doc' $null $null 'texture-member common-format proof summary for the superseded 2026-12-23 manifest: 5,609 rows, 4,820 passes (1,288 PNG files + 3,652 BCFG clip-list CSV files), 789 named refusals in 4 groups; superseded for texture-member converted export by the 2026-12-28 manifest (5,205 pass, 404 refused)'
}

# font glyph manifest is not per inventory row
$fontManifest = Join-Path $Workbench 'export-font-full-manifest-2026-12-16.tsv'
$fontRows = @(Read-Table $fontManifest)
Add-SourceRecord $fontManifest 'converted-export-glyph-level' $fontRows.Count $null '539 glyph entries (537 PNG, 2 metadata-only) at glyph level; no ResourceId or MES-row mapping, so it does not fill per-row converted export'

# ---------------------------------------------------------------- Agent 1 landed per-row raw-export samples

$samplesPath = Join-Path $Workbench 'universal-access-raw-export-samples-2026-12-17.csv'
$sampleRows = @(Read-Table $samplesPath)
$samplesJoined = 0
foreach ($r in $sampleRows) {
    $rid = Field $r 'resource_id'
    if (!$byId.ContainsKey($rid)) { Fail ('raw-export sample resource_id is not in the inventory: ' + $rid) }
    $entry = $byId[$rid]
    $origPath = Field $r 'original_path'
    if ($origPath.Length -gt 0 -and $origPath -ne [string]$entry['OriginalPath']) { Fail ('raw-export sample original_path does not match the inventory for ' + $rid) }
    $invSha = Field $r 'inventory_sha256'
    if ($invSha -ne [string]$entry['SHA256']) { Fail ('raw-export sample inventory_sha256 does not match the inventory for ' + $rid) }
    $savedSha = Field $r 'saved_sha256'
    $hashMatches = if ($savedSha.Length -eq 64 -and $savedSha -eq [string]$entry['SHA256']) { 'true' } else { 'false' }
    Add-RawRow $rid $invSha (Field $r 'status') $savedSha $hashMatches (Field $r 'error') 'raw-agent1-samples'
    $samplesJoined++
}
Add-SourceRecord $samplesPath 'raw-export-per-row-samples' $sampleRows.Count $samplesJoined '154 deterministic strata disk-export samples from Agent 1 audit; saved_sha256 equals inventory_sha256; applied to the 154 matching occurrences only'

$rawFamiliesPath = Join-Path $Workbench 'universal-access-raw-export-families-2026-12-17.csv'
$rawFamilyRows = @(Read-Table $rawFamiliesPath)
$rawAggRows = 0; $rawAggReadHash = 0; $rawAggReadFail = 0; $rawAggSampleRows = 0; $rawAggSamplePass = 0; $rawAggSampleBytes = 0
$rawAggByFamily = New-Object System.Collections.ArrayList
foreach ($r in $rawFamilyRows) {
    $rows = [int](Field $r 'rows')
    $readHash = [int](Field $r 'read_hash_verified')
    $readFail = [int](Field $r 'read_failures')
    $sampleRowsCount = [int](Field $r 'sample_rows')
    $samplePass = [int](Field $r 'sample_pass')
    $sampleBytes = [int64](Field $r 'sample_bytes')
    $rawAggRows += $rows
    $rawAggReadHash += $readHash
    $rawAggReadFail += $readFail
    $rawAggSampleRows += $sampleRowsCount
    $rawAggSamplePass += $samplePass
    $rawAggSampleBytes += $sampleBytes
    [void]$rawAggByFamily.Add([ordered]@{
        Family = Field $r 'family'; Rows = $rows; ReadHashVerified = $readHash; ReadFailures = $readFail
        SampleRows = $sampleRowsCount; SamplePass = $samplePass; SampleFail = [int](Field $r 'sample_fail'); SampleBytes = $sampleBytes
    })
}
if ($rawAggRows -ne $script:ExpectedRows -or $rawAggReadHash -ne $script:ExpectedRows -or $rawAggReadFail -ne 0 -or $rawAggSamplePass -ne $rawAggSampleRows) {
    Fail ('raw-export family aggregate does not match 104031 read+hash matched rows: rows=' + $rawAggRows + ' read_hash=' + $rawAggReadHash + ' failures=' + $rawAggReadFail)
}
Add-SourceRecord $rawFamiliesPath 'raw-export-family-aggregate' $rawFamilyRows.Count $null 'Agent 1 audit family-level aggregate: 104031/104031 rows streamed and SHA-256 matched in memory; 154/154 strata samples; 0 failures. Not applied per row because it has no per-occurrence rows.'

$rawAuditDoc = Join-Path $Workbench 'universal-access-raw-export-audit-2026-12-17.md'
$routingAuditDoc = Join-Path $Workbench 'universal-access-routing-audit-2026-12-17.md'
$loadTimesDoc = Join-Path $Workbench 'load-times-2026-12-18.md'
$loadMetricsDoc = Join-Path $Workbench 'load-metrics-2026-12-15.md'

# ---------------------------------------------------------------- expected Agent 1 and Agent 2 manifests

function Resolve-OptionalManifest([string]$ExplicitPath, [string]$LeafName, [string]$Pattern, [string[]]$ExtraRelativePaths = @()) {
    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        $p = if ([IO.Path]::IsPathRooted($ExplicitPath)) { $ExplicitPath } else { Join-Path $RepoRoot $ExplicitPath }
        if (!(Test-Path -LiteralPath $p -PathType Leaf)) { Fail ('explicit manifest is missing: ' + $p) }
        return (Resolve-Path -LiteralPath $p).Path
    }
    $candidates = New-Object System.Collections.Generic.List[string]
    foreach ($rel in $ExtraRelativePaths) {
        $p = Join-Path $RepoRoot $rel
        if (Test-Path -LiteralPath $p -PathType Leaf) { [void]$candidates.Add((Resolve-Path -LiteralPath $p).Path) }
    }
    foreach ($dir in @('docs\workbench\manifests', 'docs\workbench')) {
        $fullDir = Join-Path $RepoRoot $dir
        if (!(Test-Path -LiteralPath $fullDir)) { continue }
        $fixed = Join-Path $fullDir $LeafName
        if (Test-Path -LiteralPath $fixed -PathType Leaf) { [void]$candidates.Add((Resolve-Path -LiteralPath $fixed).Path) }
        $globbed = @(Get-ChildItem -LiteralPath $fullDir -Filter $Pattern -File -ErrorAction SilentlyContinue | Sort-Object Name)
        foreach ($g in $globbed) { [void]$candidates.Add($g.FullName) }
    }
    $unique = @($candidates | Sort-Object -Unique)
    if ($unique.Count -eq 0) { return '' }
    if ($unique.Count -gt 1) { Fail ('more than one candidate manifest matches ' + $Pattern + ': ' + ($unique -join ', ')) }
    return $unique[0]
}

$agent1ManifestPath = Resolve-OptionalManifest $Agent1RawExportManifestPath 'agent1-raw-export-manifest.csv' 'agent1-raw-export-manifest*.csv' @('docs\workbench\agent1-raw-export-2026-12-18\universal-raw-export-manifest-2026-12-18.csv')
$agent2PreviewPath = Resolve-OptionalManifest $Agent2PreviewManifestPath 'agent2-preview-manifest.csv' 'agent2-preview-manifest*.csv'
$agent2PreviewCompletionPath = Resolve-OptionalManifest $Agent2PreviewCompletionManifestPath 'agent2-preview-completion-2026-12-25.csv' 'agent2-preview-completion*.csv'
$agent2PreviewScopedPath = Resolve-OptionalManifest $Agent2PreviewScopedManifestPath 'preview-completion-scoped-2026-12-26.csv' 'preview-completion-scoped*.csv' @('docs\workbench\manifests\preview-completion-scoped-2026-12-26.csv', 'docs\workbench\preview-completion-scoped-2026-12-26.csv')
$agent2ConvertedPath = Resolve-OptionalManifest $Agent2ConvertedExportManifestPath 'agent2-converted-export-manifest.csv' 'agent2-converted-export-manifest*.csv'

if ($agent1ManifestPath.Length -gt 0) {
    $rows = @(Read-Table $agent1ManifestPath)
    $joined = 0
    foreach ($r in $rows) {
        $rid = Field $r 'resource_id'
        if ($rid.Length -eq 0) { $rid = Field $r 'occurrence_id' }
        $srcSha = Field $r 'content_sha256'
        if ($srcSha.Length -eq 0) { $srcSha = Field $r 'source_sha256' }
        if ($srcSha.Length -eq 0) { $srcSha = Field $r 'inventory_sha256' }
        $status = Field $r 'status'
        if ($status.Length -eq 0) { $status = Field $r 'export_result' }
        $outSha = Field $r 'output_sha256'
        if ($outSha.Length -eq 0) { $outSha = Field $r 'exported_sha256' }
        $outBytes = Field $r 'output_bytes'
        if ($outBytes.Length -eq 0) { $outBytes = Field $r 'exported_bytes' }
        $reason = Field $r 'reason'
        if ($reason.Length -eq 0) { $reason = Field $r 'failure_reason' }
        Add-RawRow $rid $srcSha $status $outSha (Field $r 'hash_matches_source') $reason 'raw-agent1-manifest' $outBytes 'exported_bytes'
        $joined++
    }
    Add-SourceRecord $agent1ManifestPath 'raw-export-per-row-manifest' $rows.Count $joined 'Agent 1 full per-row raw-export manifest; columns occurrence_id/inventory_sha256/export_result/exported_sha256/exported_bytes mapped to resource_id/content_sha256/status/output_sha256/output_bytes; pass counted only when result is PASS and both exported SHA-256 and bytes equal the inventory; applied per row'
}

if ($agent2PreviewPath.Length -gt 0) {
    $rows = @(Read-Table $agent2PreviewPath)
    $joined = 0
    $previewPassRows = 0
    $previewRefusedRows = 0
    $previewCommits = New-Object 'System.Collections.Generic.HashSet[string]'
    $seenPreview = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($r in $rows) {
        $rid = (Field $r 'resource_id').Trim()
        if ($rid.Length -eq 0) { Fail 'Agent 2 preview manifest row has an empty resource_id' }
        if (!$seenPreview.Add($rid)) { Fail ('Agent 2 preview manifest has duplicate resource_id ' + $rid) }
        if (!$byId.ContainsKey($rid)) { Fail ('Agent 2 preview manifest resource_id is not in the inventory: ' + $rid) }
        $entry = $byId[$rid]
        $invSha = ([string]$entry['SHA256']).ToLowerInvariant()
        $srcSha = (Field $r 'content_sha256').Trim().ToLowerInvariant()
        if ($srcSha.Length -eq 0) { Fail ('Agent 2 preview manifest content_sha256 is empty for ' + $rid) }
        if ($srcSha -ne $invSha) { Fail ('Agent 2 preview manifest content_sha256 does not equal the inventory SHA-256 for ' + $rid) }
        $pinVal = (Field $r 'inventory_sha256').Trim().ToLowerInvariant()
        if ($pinVal.Length -gt 0 -and $pinVal -ne $script:InventoryPin) { Fail ('Agent 2 preview manifest inventory_sha256 does not equal the canonical inventory pin for ' + $rid) }
        $scopeVal = (Field $r 'scope').Trim().ToLowerInvariant()
        $outShaVal = (Field $r 'output_sha256').Trim().ToLowerInvariant()
        $reasonVal = Field $r 'reason'
        $kindVal = (Field $r 'preview_kind').Trim().ToLowerInvariant()
        $commitVal = (Field $r 'code_commit').Trim().ToLowerInvariant()
        if ($commitVal.Length -gt 0) { [void]$previewCommits.Add($commitVal) }
        Add-Token $rid 'preview-agent2'
        $sv = (Field $r 'status').Trim().ToLowerInvariant()
        if ($sv -eq 'pass') {
            if ($previewFailed.ContainsKey($rid)) { Fail ('Agent 2 preview manifest has both pass and failure for ' + $rid) }
            $reject = ''
            if ($scopeVal.Length -eq 0) { $scopeVal = 'full_row' }
            elseif (@('full_row','visible_geometry','partial') -notcontains $scopeVal) { $reject = 'preview pass rejected: scope=' + $scopeVal + ' is not full_row, visible_geometry or partial' }
            elseif ($outShaVal.Length -gt 0 -and $outShaVal -notmatch '^[0-9a-f]{64}$') { $reject = 'preview pass rejected: output_sha256 is not a 64-hex SHA-256' }
            $meta = Get-PreviewLedgerMetadata (Field $r 'preview_state') (Field $r 'pixel_state') (Field $r 'unit_kind') (Field $r 'unit_id') $scopeVal $kindVal $rid $true
            if ($meta.RejectReason.Length -gt 0) { $reject = if ($reject.Length -gt 0) { $reject + '; ' + $meta.RejectReason } else { $meta.RejectReason } }
            $rowPreviewState[$rid] = $meta.PreviewState; $rowPixelState[$rid] = $meta.PixelState; $rowPreviewUnit[$rid] = $meta.PreviewUnit; $rowPreviewUnitId[$rid] = $meta.PreviewUnitId
            if ($reject.Length -gt 0) {
                if ($reasonVal.Trim().Length -gt 0) { $reject = $reject + '; ' + (Normalize-Text $reasonVal) }
                $previewFailed[$rid] = $true
                Add-FailureReason $previewFailureReason $rid $reject 'preview'
                $previewRefusedRows++
            } else {
                $previewPass[$rid] = $true
                $previewProofKind[$rid] = if ($kindVal.Length -gt 0) { $kindVal } else { 'unnamed-preview-kind' }
                $previewPassScope[$rid] = $scopeVal
                $previewPassSource[$rid] = 'canonical'
                $renderedPreviewState[$rid] = $meta.PreviewState; $renderedPixelState[$rid] = $meta.PixelState; $renderedPreviewUnit[$rid] = $meta.PreviewUnit; $renderedPreviewUnitId[$rid] = $meta.PreviewUnitId
                if (!$canonicalKindCounts.ContainsKey($previewProofKind[$rid])) { $canonicalKindCounts[$previewProofKind[$rid]] = 0 }
                $canonicalKindCounts[$previewProofKind[$rid]] = [int]$canonicalKindCounts[$previewProofKind[$rid]] + 1
                $previewPassRows++
            }
        } else {
            if ($previewPass.ContainsKey($rid)) { Fail ('Agent 2 preview manifest has both pass and failure for ' + $rid) }
            if ($reasonVal.Trim().Length -eq 0) { Fail ('Agent 2 preview manifest ' + $sv + ' row has no named reason for ' + $rid) }
            $meta = Get-PreviewLedgerMetadata (Field $r 'preview_state') (Field $r 'pixel_state') (Field $r 'unit_kind') (Field $r 'unit_id') $scopeVal $kindVal $rid $false
            $rowPreviewState[$rid] = $meta.PreviewState; $rowPixelState[$rid] = $meta.PixelState; $rowPreviewUnit[$rid] = $meta.PreviewUnit; $rowPreviewUnitId[$rid] = $meta.PreviewUnitId
            $previewFailed[$rid] = $true
            Add-FailureReason $previewFailureReason $rid $reasonVal 'preview'
            $previewRefusedRows++
        }
        $joined++
    }
    $previewCommitText = (@($previewCommits | Sort-Object) -join ',')
    if ($previewCommitText.Length -eq 0) { Fail 'Agent 2 preview manifest records no code_commit' }
    $previewEvidenceCommit = $previewCommitText
    Add-SourceRecord $agent2PreviewPath 'preview-per-row-manifest' $rows.Count $joined ('Agent 2 per-row preview manifest; actual columns resource_id, content_sha256, status, reason, original_path, family, viewer_target, scope, preview_kind, output_count, output_sha256, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms; joined by resource_id and content_sha256; pass=' + $previewPassRows + ', refused/fail=' + $previewRefusedRows + '; applied per row only when status is PASS, content_sha256 equals the inventory SHA-256, inventory_sha256 equals the pin, scope is full_row, visible_geometry or partial (scope none is a refusal, never a pass) and any supplied output_sha256 is a 64-hex SHA-256') $previewCommitText
}

if ($agent2PreviewCompletionPath.Length -gt 0) {
    $rows = @(Read-Table $agent2PreviewCompletionPath)
    $joined = 0
    $completionPassRows = 0
    $completionRefusedRows = 0
    $completionCommits = New-Object 'System.Collections.Generic.HashSet[string]'
    $seenCompletion = New-Object 'System.Collections.Generic.HashSet[string]'
    $completionExplicitRows = @{}
    foreach ($r in $rows) {
        $rid = (Field $r 'resource_id').Trim()
        if ($rid.Length -eq 0) { Fail 'Agent 2 preview completion manifest row has an empty resource_id' }
        if (!$seenCompletion.Add($rid)) { Fail ('Agent 2 preview completion manifest has duplicate resource_id ' + $rid) }
        if (!$byId.ContainsKey($rid)) { Fail ('Agent 2 preview completion manifest resource_id is not in the inventory: ' + $rid) }
        $entry = $byId[$rid]
        $invSha = ([string]$entry['SHA256']).ToLowerInvariant()
        $srcSha = (Field $r 'content_sha256').Trim().ToLowerInvariant()
        if ($srcSha.Length -eq 0) { Fail ('Agent 2 preview completion manifest content_sha256 is empty for ' + $rid) }
        if ($srcSha -ne $invSha) { Fail ('Agent 2 preview completion manifest content_sha256 does not equal the inventory SHA-256 for ' + $rid) }
        $pinVal = (Field $r 'inventory_sha256').Trim().ToLowerInvariant()
        if ($pinVal.Length -gt 0 -and $pinVal -ne $script:InventoryPin) { Fail ('Agent 2 preview completion manifest inventory_sha256 does not equal the canonical inventory pin for ' + $rid) }
        $scopeVal = (Field $r 'scope').Trim().ToLowerInvariant()
        $outShaVal = (Field $r 'output_sha256').Trim().ToLowerInvariant()
        $reasonVal = Field $r 'reason'
        $kindVal = (Field $r 'preview_kind').Trim().ToLowerInvariant()
        $commitVal = (Field $r 'code_commit').Trim().ToLowerInvariant()
        if ($commitVal.Length -gt 0) { [void]$completionCommits.Add($commitVal) }
        if ((Field $r 'preview_state').Trim().Length -gt 0) { $completionExplicitRows[$rid] = $true }
        Add-Token $rid 'preview-agent2-completion'
        $sv = (Field $r 'status').Trim().ToLowerInvariant()
        if ($sv -eq 'pass') {
            $reject = ''
            if ($scopeVal.Length -eq 0) { $scopeVal = 'full_row' }
            elseif (@('full_row','visible_geometry','partial') -notcontains $scopeVal) { $reject = 'preview completion pass rejected: scope=' + $scopeVal + ' is not full_row, visible_geometry or partial' }
            elseif ($outShaVal.Length -gt 0 -and $outShaVal -notmatch '^[0-9a-f]{64}$') { $reject = 'preview completion pass rejected: output_sha256 is not a 64-hex SHA-256' }
            $meta = Get-PreviewLedgerMetadata (Field $r 'preview_state') (Field $r 'pixel_state') (Field $r 'unit_kind') (Field $r 'unit_id') $scopeVal $kindVal $rid $true
            if ($meta.RejectReason.Length -gt 0) { $reject = if ($reject.Length -gt 0) { $reject + '; ' + $meta.RejectReason } else { $meta.RejectReason } }
            $rowPreviewState[$rid] = $meta.PreviewState; $rowPixelState[$rid] = $meta.PixelState; $rowPreviewUnit[$rid] = $meta.PreviewUnit; $rowPreviewUnitId[$rid] = $meta.PreviewUnitId
            if ($reject.Length -gt 0) {
                if ($reasonVal.Trim().Length -gt 0) { $reject = $reject + '; ' + (Normalize-Text $reasonVal) }
                $previewFailed[$rid] = $true
                $previewFailureReason[$rid] = $reject
                $completionRefusedRows++
            } else {
                if ($previewFailed.ContainsKey($rid)) { $previewFailed.Remove($rid) }
                if ($previewFailureReason.ContainsKey($rid)) { $previewFailureReason.Remove($rid) }
                $previewPass[$rid] = $true
                $previewProofKind[$rid] = if ($kindVal.Length -gt 0) { $kindVal } else { 'unnamed-preview-kind' }
                $previewPassScope[$rid] = $scopeVal
                $previewPassSource[$rid] = 'completion'
                $renderedPreviewState[$rid] = $meta.PreviewState; $renderedPixelState[$rid] = $meta.PixelState; $renderedPreviewUnit[$rid] = $meta.PreviewUnit; $renderedPreviewUnitId[$rid] = $meta.PreviewUnitId
                if (!$completionKindCounts.ContainsKey($previewProofKind[$rid])) { $completionKindCounts[$previewProofKind[$rid]] = 0 }
                $completionKindCounts[$previewProofKind[$rid]] = [int]$completionKindCounts[$previewProofKind[$rid]] + 1
                $completionPassRows++
            }
        } else {
            if ($reasonVal.Trim().Length -eq 0) { Fail ('Agent 2 preview completion manifest ' + $sv + ' row has no named reason for ' + $rid) }
            $meta = Get-PreviewLedgerMetadata (Field $r 'preview_state') (Field $r 'pixel_state') (Field $r 'unit_kind') (Field $r 'unit_id') $scopeVal $kindVal $rid $false
            $rowPreviewState[$rid] = $meta.PreviewState; $rowPixelState[$rid] = $meta.PixelState; $rowPreviewUnit[$rid] = $meta.PreviewUnit; $rowPreviewUnitId[$rid] = $meta.PreviewUnitId
            $previewFailed[$rid] = $true
            $previewFailureReason[$rid] = Normalize-Text $reasonVal
            $completionRefusedRows++
        }
        $joined++
    }
    $completionCommitText = (@($completionCommits | Sort-Object) -join ',')
    if ($completionCommitText.Length -eq 0) { Fail 'Agent 2 preview completion manifest records no code_commit' }
    $completionEvidenceCommit = $completionCommitText
    Add-SourceRecord $agent2PreviewCompletionPath 'preview-completion-per-row-manifest' $rows.Count $joined ('Agent 2 preview completion supplement for the previously preview=no non-gap rows; new pass rows override the canonical refusal only after SHA-256/inventory pin/scope/output SHA validation (scopes full_row, visible_geometry and partial accepted; scope none refused); pass=' + $completionPassRows + ', refused=' + $completionRefusedRows + '; named refusal reasons recorded for every remaining row; proof types are recorded in separate columns: flat-shaded geometry renders are visible geometry only, partial BCFG clip-name tables are partial reader evidence') $completionCommitText
}

if ($agent2PreviewScopedPath.Length -gt 0) {
    $rows = @(Read-Table $agent2PreviewScopedPath)
    $previewScopedManifestHash = Get-Sha256 $agent2PreviewScopedPath
    $previewScopedPathForSummary = $agent2PreviewScopedPath
    $previewScopedInRepo = $agent2PreviewScopedPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)
    $previewScopedRelPath = if ($previewScopedInRepo) { $agent2PreviewScopedPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/') } else { $agent2PreviewScopedPath }
    $joined = 0
    $scopedConflictRejected = 0
    $scopedCommits = New-Object 'System.Collections.Generic.HashSet[string]'
    $seenScoped = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($r in $rows) {
        $rid = (Field $r 'resource_id').Trim()
        if ($rid.Length -eq 0) { Fail 'Agent 2 preview scoped manifest row has an empty resource_id' }
        if (!$seenScoped.Add($rid)) { Fail ('Agent 2 preview scoped manifest has duplicate resource_id ' + $rid) }
        if (!$byId.ContainsKey($rid)) { Fail ('Agent 2 preview scoped manifest resource_id is not in the inventory: ' + $rid) }
        if (!$previewPassSource.ContainsKey($rid) -and !$previewFailed.ContainsKey($rid)) { Fail ('Agent 2 preview scoped manifest row is not covered by the preview completion manifest: ' + $rid) }
        $entry = $byId[$rid]
        $invSha = ([string]$entry['SHA256']).ToLowerInvariant()
        $srcSha = (Field $r 'content_sha256').Trim().ToLowerInvariant()
        if ($srcSha.Length -eq 0) { Fail ('Agent 2 preview scoped manifest content_sha256 is empty for ' + $rid) }
        if ($srcSha -ne $invSha) { Fail ('Agent 2 preview scoped manifest content_sha256 does not equal the inventory SHA-256 for ' + $rid) }
        $pinVal = (Field $r 'inventory_sha256').Trim().ToLowerInvariant()
        if ($pinVal.Length -gt 0 -and $pinVal -ne $script:InventoryPin) { Fail ('Agent 2 preview scoped manifest inventory_sha256 does not equal the canonical inventory pin for ' + $rid) }
        $scopeVal = (Field $r 'scope').Trim().ToLowerInvariant()
        $outShaVal = (Field $r 'output_sha256').Trim().ToLowerInvariant()
        $reasonVal = Field $r 'reason'
        $kindVal = (Field $r 'preview_kind').Trim().ToLowerInvariant()
        $commitVal = (Field $r 'code_commit').Trim().ToLowerInvariant()
        if ($commitVal.Length -gt 0) { [void]$scopedCommits.Add($commitVal) }
        Add-Token $rid 'preview-agent2-scoped'
        $sv = (Field $r 'status').Trim().ToLowerInvariant()
        $oldSource = if ($previewPassSource.ContainsKey($rid)) { [string]$previewPassSource[$rid] } else { '' }
        $oldKind = if ($previewProofKind.ContainsKey($rid)) { [string]$previewProofKind[$rid] } else { '' }
        $completionExplicit = $completionExplicitRows.ContainsKey($rid)
        $completionPassed = $previewPass.ContainsKey($rid)
        $completionRefusal = if ($previewFailed.ContainsKey($rid)) { [string]$previewFailureReason[$rid] } else { '' }
        $overlay = Resolve-PreviewScopedOverlay $completionExplicit $completionPassed $completionRefusal ($sv -eq 'pass') $rid
        if ($overlay.Conflict) { $scopedConflictRejected++ }
        if ($sv -eq 'pass') {
            $reject = ''
            if ($scopeVal -eq 'none') { $reject = 'preview scoped pass rejected: scope=none is a refusal, never a pass' }
            elseif (@('full_row','visible_geometry','partial') -notcontains $scopeVal) { $reject = 'preview scoped pass rejected: scope=' + $(if ($scopeVal.Length -gt 0) { $scopeVal } else { 'empty' }) + ' is not full_row, visible_geometry or partial' }
            elseif ($outShaVal.Length -gt 0 -and $outShaVal -notmatch '^[0-9a-f]{64}$') { $reject = 'preview scoped pass rejected: output_sha256 is not a 64-hex SHA-256' }
            $meta = Get-PreviewLedgerMetadata (Field $r 'preview_state') (Field $r 'pixel_state') (Field $r 'unit_kind') (Field $r 'unit_id') $scopeVal $kindVal $rid $true
            if ($meta.RejectReason.Length -gt 0) { $reject = if ($reject.Length -gt 0) { $reject + '; ' + $meta.RejectReason } else { $meta.RejectReason } }
            if ($overlay.RejectReason.Length -gt 0) { $reject = if ($reject.Length -gt 0) { $reject + '; ' + $overlay.RejectReason } else { $overlay.RejectReason } }
            if ($overlay.UpdateRowMetadata) {
                $rowPreviewState[$rid] = $meta.PreviewState; $rowPixelState[$rid] = $meta.PixelState; $rowPreviewUnit[$rid] = $meta.PreviewUnit; $rowPreviewUnitId[$rid] = $meta.PreviewUnitId
            }
            if ($reject.Length -gt 0) {
                if ($reasonVal.Trim().Length -gt 0) { $reject = $reject + '; ' + (Normalize-Text $reasonVal) }
                if ($oldSource -eq 'completion' -and $oldKind.Length -gt 0 -and $completionKindCounts.ContainsKey($oldKind)) {
                    $completionKindCounts[$oldKind] = [int]$completionKindCounts[$oldKind] - 1
                    if ([int]$completionKindCounts[$oldKind] -le 0) { $completionKindCounts.Remove($oldKind) }
                }
                if ($previewPass.ContainsKey($rid)) { if ($oldSource -eq 'completion') { $scopedRevokedPassRows++ }; $previewPass.Remove($rid) }
                if ($previewProofKind.ContainsKey($rid)) { $previewProofKind.Remove($rid) }
                if ($previewPassScope.ContainsKey($rid)) { $previewPassScope.Remove($rid) }
                if ($previewPassSource.ContainsKey($rid)) { $previewPassSource.Remove($rid) }
                if ($renderedPreviewState.ContainsKey($rid)) { $renderedPreviewState.Remove($rid) }
                if ($renderedPixelState.ContainsKey($rid)) { $renderedPixelState.Remove($rid) }
                if ($renderedPreviewUnit.ContainsKey($rid)) { $renderedPreviewUnit.Remove($rid) }
                if ($renderedPreviewUnitId.ContainsKey($rid)) { $renderedPreviewUnitId.Remove($rid) }
                $previewFailed[$rid] = $true
                $previewFailureReason[$rid] = $reject
                $scopedRefusedRows++
            } else {
                if ($oldSource -eq 'completion' -and $oldKind.Length -gt 0 -and $completionKindCounts.ContainsKey($oldKind)) {
                    $completionKindCounts[$oldKind] = [int]$completionKindCounts[$oldKind] - 1
                    if ([int]$completionKindCounts[$oldKind] -le 0) { $completionKindCounts.Remove($oldKind) }
                    $scopedReplacedPassRows++
                }
                if ($previewFailed.ContainsKey($rid)) { $previewFailed.Remove($rid) }
                if ($previewFailureReason.ContainsKey($rid)) { $previewFailureReason.Remove($rid) }
                $previewPass[$rid] = $true
                $previewProofKind[$rid] = if ($kindVal.Length -gt 0) { $kindVal } else { 'unnamed-preview-kind' }
                $previewPassScope[$rid] = $scopeVal
                $previewPassSource[$rid] = 'scoped'
                if ($overlay.UpdateRowMetadata) {
                    $renderedPreviewState[$rid] = $meta.PreviewState; $renderedPixelState[$rid] = $meta.PixelState; $renderedPreviewUnit[$rid] = $meta.PreviewUnit; $renderedPreviewUnitId[$rid] = $meta.PreviewUnitId
                }
                if (!$scopedKindCounts.ContainsKey($previewProofKind[$rid])) { $scopedKindCounts[$previewProofKind[$rid]] = 0 }
                $scopedKindCounts[$previewProofKind[$rid]] = [int]$scopedKindCounts[$previewProofKind[$rid]] + 1
                $scopedPassRows++
            }
        } else {
            if ($reasonVal.Trim().Length -eq 0) { Fail ('Agent 2 preview scoped manifest ' + $sv + ' row has no named reason for ' + $rid) }
            if ($overlay.FailMessage.Length -gt 0) { Fail $overlay.FailMessage }
            if ($overlay.UpdateRowMetadata) {
                $meta = Get-PreviewLedgerMetadata (Field $r 'preview_state') (Field $r 'pixel_state') (Field $r 'unit_kind') (Field $r 'unit_id') $scopeVal $kindVal $rid $false
                $rowPreviewState[$rid] = $meta.PreviewState; $rowPixelState[$rid] = $meta.PixelState; $rowPreviewUnit[$rid] = $meta.PreviewUnit; $rowPreviewUnitId[$rid] = $meta.PreviewUnitId
            }
            if ($oldSource -eq 'completion') {
                if ($oldKind.Length -gt 0 -and $completionKindCounts.ContainsKey($oldKind)) {
                    $completionKindCounts[$oldKind] = [int]$completionKindCounts[$oldKind] - 1
                    if ([int]$completionKindCounts[$oldKind] -le 0) { $completionKindCounts.Remove($oldKind) }
                }
                if ($previewPass.ContainsKey($rid)) { $previewPass.Remove($rid); $scopedRevokedPassRows++ }
                if ($previewProofKind.ContainsKey($rid)) { $previewProofKind.Remove($rid) }
                if ($previewPassScope.ContainsKey($rid)) { $previewPassScope.Remove($rid) }
                if ($previewPassSource.ContainsKey($rid)) { $previewPassSource.Remove($rid) }
                if ($renderedPreviewState.ContainsKey($rid)) { $renderedPreviewState.Remove($rid) }
                if ($renderedPixelState.ContainsKey($rid)) { $renderedPixelState.Remove($rid) }
                if ($renderedPreviewUnit.ContainsKey($rid)) { $renderedPreviewUnit.Remove($rid) }
                if ($renderedPreviewUnitId.ContainsKey($rid)) { $renderedPreviewUnitId.Remove($rid) }
            }
            $previewFailed[$rid] = $true
            $previewFailureReason[$rid] = Normalize-Text $reasonVal
            $scopedRefusedRows++
        }
        $joined++
    }
    $scopedCommitText = (@($scopedCommits | Sort-Object) -join ',')
    if ($scopedCommitText.Length -eq 0) { Fail 'Agent 2 preview scoped manifest records no code_commit' }
    $previewScopedEvidenceCommit = if ($previewScopedInRepo) { $scopedCommitText } else { $previewScopedManifestHash }
    $scopedRelNote = if ($previewScopedInRepo) { 'manifest is committed in the repository; EvidenceCommit is its recorded code_commit ' + $scopedCommitText } else { 'manifest is not committed yet; EvidenceCommit is the manifest SHA-256 ' + $previewScopedManifestHash + '; recorded code_commit is ' + $scopedCommitText + '; Agent 2 owns the commit decision' }
    Add-SourceRecord $agent2PreviewScopedPath 'preview-completion-scoped-per-row-manifest' $rows.Count $joined ('Agent 2 scoped preview completion manifest: same 13,605 previously preview=no non-gap rows with explicit pass scope; pass scopes full_row, visible_geometry and partial are accepted, scope none is a refusal and never a pass; scope visible_geometry records reader evidence no, visible geometry yes, material binding no, animation playback no, GUI opening not_verified; scope partial records reader evidence partial and visible geometry no; final pass=' + $scopedPassRows + ' (previous scoped pass 11,721), refused=' + $scopedRefusedRows + ' (previous scoped refused 1,884); ' + $scopedConflictRejected + ' scoped overlay conflicts rejected against the current completion manifest; 7 blank PNG renders stay refused; the 3 non-visible renders stay refused; ' + $scopedRelNote) $previewScopedEvidenceCommit
}

if ($agent2ConvertedPath.Length -gt 0) {
    $rows = @(Read-Table $agent2ConvertedPath)
    $joined = 0
    $convPassRows = 0
    $convRefusedRows = 0
    $seenConv = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($r in $rows) {
        $rid = (Field $r 'resource_id').Trim()
        if ($rid.Length -eq 0) { Fail 'Agent 2 converted-export manifest row has an empty resource_id' }
        if (!$seenConv.Add($rid)) { Fail ('Agent 2 converted-export manifest has duplicate resource_id ' + $rid) }
        if (!$byId.ContainsKey($rid)) { Fail ('Agent 2 converted-export manifest resource_id is not in the inventory: ' + $rid) }
        $entry = $byId[$rid]
        $invSha = ([string]$entry['SHA256']).ToLowerInvariant()
        $srcSha = (Field $r 'source_sha256').Trim().ToLowerInvariant()
        if ($srcSha.Length -eq 0) { $srcSha = (Field $r 'content_sha256').Trim().ToLowerInvariant() }
        if ($srcSha.Length -eq 0) { Fail ('Agent 2 converted-export manifest source_sha256 is empty for ' + $rid) }
        if ($srcSha -ne $invSha) { Fail ('Agent 2 converted-export manifest source_sha256 does not equal the inventory SHA-256 for ' + $rid) }
        $pinVal = (Field $r 'inventory_sha256').Trim().ToLowerInvariant()
        if ($pinVal.Length -gt 0 -and $pinVal -ne $script:InventoryPin) { Fail ('Agent 2 converted-export manifest inventory_sha256 does not equal the canonical inventory pin for ' + $rid) }
        $outShaVal = (Field $r 'output_sha256').Trim().ToLowerInvariant()
        $outBytesVal = (Field $r 'output_bytes').Trim()
        $reasonVal = Field $r 'reason'
        Add-Token $rid 'export-agent2'
        $sv = (Field $r 'status').Trim().ToLowerInvariant()
        $commonFamily = @('animation','audio','cell','cell-animation','effect-table','minimap','model','movie','sound-defines','sprite','text','texture') -contains ([string]$entry['ResourceCategory'])
        if ($sv -eq 'pass') {
            $reject = ''
            if ($outShaVal.Length -eq 0) { $reject = 'converted export pass rejected: output_sha256 is missing' }
            elseif ($outShaVal -notmatch '^[0-9a-f]{64}$') { $reject = 'converted export pass rejected: output_sha256 is not a 64-hex SHA-256' }
            else {
                $parsedBytes = [int64]0
                if (!([int64]::TryParse($outBytesVal, [ref]$parsedBytes) -and $parsedBytes -ge 0)) { $reject = 'converted export pass rejected: output_bytes is missing or not a non-negative integer' }
            }
            if ($reject.Length -gt 0) {
                if ($reasonVal.Trim().Length -gt 0) { $reject = $reject + '; ' + (Normalize-Text $reasonVal) }
                $exportFailed[$rid] = $true
                if ($commonFamily) { $commonConverted[$rid] = 'no' }
                Add-FailureReason $exportRefusal $rid $reject 'converted export'
                $convRefusedRows++
            } else {
                $exportPass[$rid] = $true
                if ($commonFamily) { $commonConverted[$rid] = 'yes' }
                $convPassRows++
            }
        } else {
            if ($reasonVal.Trim().Length -eq 0) { Fail ('Agent 2 converted-export manifest ' + $sv + ' row has no named reason for ' + $rid) }
            $exportFailed[$rid] = $true
            if ($commonFamily -and !$commonConverted.ContainsKey($rid)) { $commonConverted[$rid] = 'no' }
            Add-FailureReason $exportRefusal $rid $reasonVal 'converted export'
            $convRefusedRows++
        }
        $joined++
    }
    Add-SourceRecord $agent2ConvertedPath 'converted-export-per-row-manifest' $rows.Count $joined ('Agent 2 per-row converted-export manifest; actual columns resource_id, source_sha256, status, reason, original_path, family, export_kind, output_count, output_bytes, output_sha256, verification_mode, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms; source_sha256 mapped to content_sha256; joined by resource_id and source_sha256; pass=' + $convPassRows + ', refused/fail=' + $convRefusedRows + '; applied per row only when status is PASS, source_sha256 equals the inventory SHA-256, inventory_sha256 equals the pin, and output_sha256 is a 64-hex SHA-256 and output_bytes is a non-negative integer')
}

$expectedManifests = [ordered]@{
    Agent1RawExport = [ordered]@{
        ExpectedPath = 'docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv'
        AcceptedPattern = 'docs/workbench/agent1-raw-export-*/universal-raw-export-manifest*.csv or docs/workbench/manifests/agent1-raw-export-manifest*.csv'
        Status = if ($agent1ManifestPath.Length -gt 0) { 'loaded' } else { 'not_found' }
        LoadedPath = if ($agent1ManifestPath.Length -gt 0) { if ($agent1ManifestPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) { $agent1ManifestPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/') } else { $agent1ManifestPath } } else { '' }
        RequiredColumns = @('occurrence_id','inventory_sha256','export_result','exported_sha256','exported_bytes')
        OptionalColumns = @('source_path','family','format','layer','depth','parent_occurrence_id','duplicate_of','byte_size','exported_file_name','failure_reason','route_viewer','resource_id','content_sha256','status','output_sha256','output_bytes','hash_matches_source','reason')
        ColumnMapping = @{ resource_id = 'occurrence_id'; content_sha256 = 'inventory_sha256'; status = 'export_result'; output_sha256 = 'exported_sha256'; output_bytes = 'exported_bytes'; reason = 'failure_reason' }
        AppliesTo = 'raw_export, raw_export_hash_match, hash_verification, failure/failure_reason'
    }
    Agent2Preview = [ordered]@{
        ExpectedPath = 'docs/workbench/manifests/agent2-preview-manifest.csv'
        AcceptedPattern = 'docs/workbench/manifests/agent2-preview-manifest*.csv or docs/workbench/agent2-preview-manifest*.csv'
        Status = if ($agent2PreviewPath.Length -gt 0) { 'loaded' } else { 'not_found' }
        LoadedPath = if ($agent2PreviewPath.Length -gt 0) { if ($agent2PreviewPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) { $agent2PreviewPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/') } else { $agent2PreviewPath } } else { '' }
        RequiredColumns = @('resource_id','content_sha256','status','reason')
        OptionalColumns = @('original_path','family','viewer_target','scope','preview_kind','output_count','output_sha256','inventory_sha256','code_commit','exe_sha256','run_id','elapsed_ms','output_path','pixel_state','non_background_pixels','image_width','image_height','preview_state','unit_kind','unit_id','child_resource_ids')
        ColumnMapping = @{ content_sha256 = 'content_sha256'; inventory_sha256 = 'inventory_pin'; status = 'status'; reason = 'reason'; output_sha256 = 'output_sha256'; output_count = 'output_count'; scope = 'scope' }
        PassRule = 'preview=yes only when status is PASS, content_sha256 equals the canonical inventory SHA-256, inventory_sha256 (when present) equals the inventory pin, scope is full_row, visible_geometry or partial and any supplied output_sha256 is a 64-hex SHA-256; scope none is a refusal, never a pass; any refused/fail or rejected row stays a refusal or failure with its named reason.'
        AppliesTo = 'preview, failure/failure_reason'
        EvidenceCommit = $previewEvidenceCommit
    }
    Agent2PreviewCompletion = [ordered]@{
        ExpectedPath = 'docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv'
        AcceptedPattern = 'docs/workbench/manifests/agent2-preview-completion*.csv or docs/workbench/agent2-preview-completion*.csv'
        Status = if ($agent2PreviewCompletionPath.Length -gt 0) { 'loaded' } else { 'not_found' }
        LoadedPath = if ($agent2PreviewCompletionPath.Length -gt 0) { if ($agent2PreviewCompletionPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) { $agent2PreviewCompletionPath.Substring($RepoRoot.Length).TrimStart([char[]]@('\','/')).Replace('\','/') } else { $agent2PreviewCompletionPath } } else { '' }
        RequiredColumns = @('resource_id','content_sha256','status','reason')
        OptionalColumns = @('original_path','family','viewer_target','scope','preview_kind','output_count','output_sha256','inventory_sha256','code_commit','exe_sha256','run_id','elapsed_ms','output_path','pixel_state','non_background_pixels','image_width','image_height','preview_state','unit_kind','unit_id','child_resource_ids')
        PassRule = 'preview=yes only after supplement status PASS, content_sha256 equals the canonical inventory SHA-256, inventory_sha256 equals the inventory pin, scope is full_row, visible_geometry or partial and any supplied output_sha256 is a 64-hex SHA-256; scope none is a refusal, never a pass; every refused supplement row keeps its named reason.'
        AppliesTo = 'preview, failure/failure_reason (supplement for rows that were preview=no)'
        EvidenceCommit = $completionEvidenceCommit
    }
    Agent2PreviewScoped = [ordered]@{
        ExpectedPath = 'docs/workbench/manifests/preview-completion-scoped-2026-12-26.csv'
        AcceptedPattern = 'docs/workbench/manifests/preview-completion-scoped*.csv or docs/workbench/preview-completion-scoped*.csv or -Agent2PreviewScopedManifestPath'
        Status = if ($agent2PreviewScopedPath.Length -gt 0) { 'loaded' } else { 'not_found' }
        LoadedPath = $previewScopedRelPath
        RequiredColumns = @('resource_id','content_sha256','status','reason','scope')
        OptionalColumns = @('original_path','family','viewer_target','preview_kind','output_count','output_sha256','inventory_sha256','code_commit','exe_sha256','run_id','elapsed_ms','output_path','pixel_state','non_background_pixels','image_width','image_height','preview_state','unit_kind','unit_id','child_resource_ids')
        PassRule = 'Overlay on the 13,605 completion rows. preview=yes only when status is PASS, content_sha256 equals the canonical inventory SHA-256, inventory_sha256 equals the inventory pin, scope is full_row, visible_geometry or partial and any supplied output_sha256 is a 64-hex SHA-256; scope none is a refusal, never a pass. A scoped refusal revokes a pass from the unscoped supplement. Final ledger pass 11,727 (previous scoped 11,721), refused 1,878 (previous scoped 1,884); the refreshed probe refuses 7 blank PNG renders and measures 13 texture-member conversions from the strict pairing rule; the 3 non-visible renders stay refused. A visible_geometry pass records reader evidence no, visible geometry yes, material binding no, animation playback no, GUI opening not_verified. A partial pass records reader evidence partial and visible geometry no.'
        AppliesTo = 'preview, failure/failure_reason, proof type columns (overlay for rows in the completion supplement)'
        EvidenceCommit = $previewScopedEvidenceCommit
        ManifestSHA256 = $previewScopedManifestHash
        ManifestCommitted = $previewScopedInRepo
        Note = if ($previewScopedInRepo) { 'The scoped manifest is committed at ' + $previewScopedRelPath + '. ManifestSHA256 is its SHA-256; EvidenceCommit is the recorded code_commit ' + $previewScopedEvidenceCommit + '.' } else { 'The scoped manifest is not committed yet. EvidenceCommit carries the manifest SHA-256 when the manifest is outside the repository; Agent 2 owns the commit decision.' }
    }
    Agent2ConvertedExport = [ordered]@{
        ExpectedPath = 'docs/workbench/manifests/agent2-converted-export-manifest.csv'
        AcceptedPattern = 'docs/workbench/manifests/agent2-converted-export-manifest*.csv or docs/workbench/agent2-converted-export-manifest*.csv'
        Status = if ($agent2ConvertedPath.Length -gt 0) { 'loaded' } else { 'not_found' }
        LoadedPath = if ($agent2ConvertedPath.Length -gt 0) { if ($agent2ConvertedPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) { $agent2ConvertedPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/') } else { $agent2ConvertedPath } } else { '' }
        RequiredColumns = @('resource_id','source_sha256','status','reason')
        OptionalColumns = @('original_path','family','export_kind','output_count','output_bytes','output_sha256','verification_mode','inventory_sha256','code_commit','exe_sha256','run_id','elapsed_ms')
        ColumnMapping = @{ source_sha256 = 'content_sha256'; inventory_sha256 = 'inventory_pin'; status = 'status'; reason = 'reason'; output_sha256 = 'output_sha256'; output_bytes = 'output_bytes'; output_count = 'output_count'; verification_mode = 'verification_mode' }
        PassRule = 'converted_export=yes only when status is PASS, source_sha256 equals the canonical inventory SHA-256, inventory_sha256 (when present) equals the inventory pin, output_sha256 is a 64-hex SHA-256 and output_bytes is a non-negative integer; any refused/fail or rejected row stays a refusal or failure with its named reason.'
        AppliesTo = 'converted_export, failure/failure_reason'
    }
    ContractDoc = 'docs/workbench/manifests/README.md'
}

# ---------------------------------------------------------------- family-level preview evidence and named per-row proof

$previewFamilyExpected = [ordered]@{
    'texture'       = 1495
    'sprite'        = 1526
    'minimap'       = 268
    'font'          = 25
    'cell-animation'= 108
    'movie'         = 6
}
$previewFamilyRun = @{}
$previewCounts = @{}
foreach ($fam in $previewFamilyExpected.Keys) { $previewCounts[$fam] = 0 }
foreach ($entry in $entries) {
    $cat = [string]$entry['ResourceCategory']
    if ($previewCounts.ContainsKey($cat)) {
        $previewFamilyRun[[string]$entry['ResourceId']] = $true
        $previewCounts[$cat] = $previewCounts[$cat] + 1
    }
}
foreach ($fam in $previewFamilyExpected.Keys) {
    $expected = [int]$previewFamilyExpected[$fam]
    if ($previewCounts[$fam] -ne $expected) { Fail ('preview family ' + $fam + ' has ' + $previewCounts[$fam] + ' rows, expected ' + $expected) }
}

# Named real rows with a headless main-window/panel proof in viewer-export-closeout-2026-12-16.md.
$namedPreviewPaths = @(
    'data/data/map/B01M05.amdj!B01M0500.bmdj',
    'data/data/bin/battleaction.dat!sp253.bact',
    'data/data/event/ev01130.gp2!ev01130.stb'
)
$namedPreviewYes = @{}
foreach ($p in $namedPreviewPaths) {
    if (!$byPath.ContainsKey($p)) { Fail ('named preview-proof path is not in the inventory: ' + $p) }
    $namedPreviewYes[$byPath[$p]] = $true
    if (!$previewProofKind.ContainsKey($byPath[$p])) { $previewProofKind[$byPath[$p]] = 'named-headless-panel' }
}

$evidenceDocs = @(
    @{ Path = (Join-Path $Workbench 'release-gate-export-evidence-2026-12-16.md'); Note = 'preview family-level aggregate measures and export totals; source for the six full-resource-family preview families reported as preview_family_run, not per-row preview' },
    @{ Path = (Join-Path $Workbench 'viewer-export-closeout-2026-12-16.md'); Note = 'headless panel proofs and export limits; source for named per-row preview proofs and export timings' },
    @{ Path = (Join-Path $Workbench 'all-files-broken-viewer-associations-2026-12-16.md'); Note = 'per-viewer association audit; font family-level preview count and four pack_lv5 font-bank host proof' },
    @{ Path = (Join-Path $Workbench 'export-full-row-verification-2026-12-16.md'); Note = 'full-row export verification record' },
    @{ Path = (Join-Path $Workbench 'named-limits-register-2026-12-16.md'); Note = 'named refusals and limits; family-level baseline totals' },
    @{ Path = $routingAuditDoc; Note = 'current routing audit: specialized viewer, Generic inspector and named no-panel accounting; supersedes the 2026-12-16 counts' },
    @{ Path = $rawAuditDoc; Note = 'Agent 1 universal raw-export audit 2026-12-17; family-level in-memory read+hash aggregate and 154 per-row disk samples' },
    @{ Path = $loadTimesDoc; Note = 'Agent 1 2026-12-18 load metric definitions and preparation/startup measurements (load.prep_rom, load.prep_stage.*, load.workspace_open, load.startup.*)' },
    @{ Path = $loadMetricsDoc; Note = 'fixed named load metric names and earlier measurements; definitions remain canonical' },
    @{ Path = (Join-Path $Workbench 'manifests\README.md'); Note = 'expected Agent 1 and Agent 2 per-resource manifest paths and columns' },
    @{ Path = (Join-Path $Workbench 'data-table-common-export-2026-12-23.md'); Note = 'data-table common-format CSV/JSON export proof for the 60 open rows: 46 pass, 14 named refusals with ROM reasons' },
    @{ Path = (Join-Path $Workbench 'q2f-texture-member-export-2026-12-23.md'); Note = 'texture-member common-format PNG and BCFG clip-list export proof for the superseded 2026-12-23 manifest: 4,820 pass, 789 named refusals in 4 groups; texture-member converted export now uses the 2026-12-28 manifest (5,205 pass, 404 refused)' },
    @{ Path = (Join-Path $Workbench 'q2g-package-export-2026-12-23.md'); Note = 'package common-format ZIP export proof: 8,191 pass, 2 zero-member GPC2 refusals' },
    @{ Path = (Join-Path $Workbench 'export-partial-refusals-2026-12-23.tsv'); Note = 'measured refusal groups for the open partial families under the 2026-12-23 evidence: text 1,452 no, texture-member 789 no (superseded for texture members by 404 refused on 2026-12-28) and data-table 14 no are Agent 3 exporters; animation 19, cell 10, sound-defines 1, model 1 and package 2 are recorded with exact reasons' },
    @{ Path = (Join-Path $Workbench 'v1-coverage-reconciliation-2026-12-23.md'); Note = 'Agent 2 coverage-completion report: per-family converted-export table, 18 Dec baseline comparison, proof evidence, partial-family refusal groups, defects, gate results and remaining priorities' }
)
foreach ($doc in $evidenceDocs) {
    Add-SourceRecord $doc.Path 'evidence-doc' $null $null $doc.Note
}

# ---------------------------------------------------------------- timings

$timingRows = @(Read-Table $TimingsCsvPath)
if ($timingRows.Count -eq 0) { Fail 'coverage-timings.csv has no rows' }
$timingValues = New-Object System.Collections.ArrayList
foreach ($t in $timingRows) {
    $metric = (Field $t 'metric').Trim()
    if ($metric.Length -eq 0) { Fail 'coverage-timings.csv row has no metric name' }
    $status = (Field $t 'status').Trim()
    $rawValue = (Field $t 'value_ms').Trim()
    $valueMs = $null
    if ($status -eq 'measured') {
        if ($rawValue.Length -eq 0) { Fail ('measured timing has no value_ms: ' + $metric) }
        $valueMs = [int64]$rawValue
    } elseif ($rawValue.Length -gt 0) {
        $valueMs = [int64]$rawValue
    }
    [void]$timingValues.Add([ordered]@{
        Metric     = $metric
        ValueMs    = $valueMs
        Status     = $status
        MeasuredAt = Field $t 'measured_at'
        Source     = Field $t 'source'
        Note       = Field $t 'note'
    })
}
Add-SourceRecord $TimingsCsvPath 'timing-measurements' $timingRows.Count $null 'Named timing records for preparation (load.prep_rom, load.prep_stage.*), startup (load.workspace_open, load.startup.*, load.window_cold_start), inventory, routing, raw export, preview and export operations; every value names its measured source.'

Add-SourceRecord $routingPath 'route-table' $routingRows.Count $null '56 outcome rows across 53 family/format groups; per-row route outcome derived from case-insensitive family+format plus the unknown/unknown split: 4 pack_lv5 font-bank rows to Game fonts, 3 loose BIN rows to Loose BIN, 85 tdata CountOffset sections and 515 other rows to Generic inspector with named reasons; 7,463 unreferenced gap rows stay named no-panel'
Add-SourceRecord $InventoryPath 'inventory' $entries.Count $entries.Count 'canonical universal-inventory.json; pinned SHA-256; 27 families; 96,568 non-gap rows'
Add-SourceRecord $receiptPath 'acceptance-receipt-old-exe' $receipt.Checks.Count $null 'old exe 915b7ac All Files acceptance receipt; supplies per-row metadata (13), hex (11), raw export success/hash (101 distinct rows: 11 single + 100 batch, 10 rows in both), hash comparisons (11) and workspace-load timing'

# ---------------------------------------------------------------- per-row ledger and summary counters

$capNames = @(
    'discovery',
    'source_bytes_resolved',
    'classification',
    'routing',
    'metadata',
    'hex_inspection',
    'raw_export',
    'raw_export_hash_match',
    'hash_verification',
    'preview',
    'preview_family_run',
    'converted_export',
    'gui_verification',
    'failure'
)
$capStatusValues = @('yes', 'no', 'not_measured', 'not_applicable', 'not_verified')
$statusCode = @{ 'yes' = 0; 'no' = 1; 'not_measured' = 2; 'not_applicable' = 3; 'not_verified' = 4 }
$capCount = $capNames.Count
$capCountAll = New-Object 'int[]' ($capCount * 5)
$capCountNg = New-Object 'int[]' ($capCount * 5)
$capUniqueAll = New-Object 'object[]' $capCount
$capUniqueNg = New-Object 'object[]' $capCount
for ($i = 0; $i -lt $capCount; $i++) {
    $capUniqueAll[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
    $capUniqueNg[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
}
$proofFieldNames = @('reader_evidence','visible_geometry','material_binding','animation_playback','gui_opening')
$proofStatusValues = @('yes','partial','no','not_measured','not_verified','not_applicable')
$proofStatusIndex = @{ 'yes' = 0; 'partial' = 1; 'no' = 2; 'not_measured' = 3; 'not_verified' = 4; 'not_applicable' = 5 }
$proofCountAllArr = New-Object 'int[]' 30
$proofCountNgArr = New-Object 'int[]' 30
$bcfgNameTables = 0
$scopedBcfgNameTables = 0
$proofKindMap = @{}
foreach ($k in $proofReaderKinds) { $proofKindMap[$k] = @('yes','no','not_verified','not_verified','not_verified') }
foreach ($k in $proofPartialReaderKinds) { $proofKindMap[$k] = @('partial','no','not_verified','not_verified','not_verified') }
foreach ($k in $proofGeometryKinds) {
    $animStatus = if ($proofAnimationFrameKinds -contains $k) { 'no' } else { 'not_verified' }
    $proofKindMap[$k] = @('no','yes','no',$animStatus,'not_verified')
}
$proofKindMap['named-headless-panel'] = @('no','no','not_verified','not_verified','not_verified')
# Scope-driven proof mapping for the scoped completion manifest. A visible_geometry
# pass proves visible geometry only. A partial pass records partial reader evidence.
$proofVisibleScopeMap = @('no','yes','no','no','not_verified')
$proofPartialScopeMap = @('partial','no','not_verified','not_verified','not_verified')
$proofDefaultPass = @('no','no','not_verified','not_verified','not_verified')
$proofNoPreview = @('not_measured','not_measured','not_verified','not_verified','not_verified')
$proofGap = @('not_applicable','not_applicable','not_applicable','not_applicable','not_applicable')
$proofKindPassCounts = @{}
$famNamesSorted = @($familySet.Keys | Sort-Object)
$famCount = $famNamesSorted.Count
$famIndex = @{}
for ($fi = 0; $fi -lt $famCount; $fi++) { $famIndex[$famNamesSorted[$fi]] = $fi }
$famRows = New-Object 'int[]' $famCount
$famNgArr = New-Object 'int[]' $famCount
$famRouteViewer = New-Object 'int[]' $famCount
$famRouteGeneric = New-Object 'int[]' $famCount
$famRouteNoPanel = New-Object 'int[]' $famCount
$famCountAll = New-Object 'int[]' ($famCount * $capCount * 5)
$famCountNg = New-Object 'int[]' ($famCount * $capCount * 5)
$famHashes = New-Object 'object[]' $famCount
$famNgHashes = New-Object 'object[]' $famCount
for ($fi = 0; $fi -lt $famCount; $fi++) {
    $famHashes[$fi] = New-Object 'System.Collections.Generic.HashSet[string]'
    $famNgHashes[$fi] = New-Object 'System.Collections.Generic.HashSet[string]'
}
$commonStatusIndex = @{ 'yes' = 0; 'no' = 1; 'not_run' = 2; 'not_applicable' = 3 }
$commonCountAll = New-Object 'int[]' 4
$commonCountNonGap = New-Object 'int[]' 4
$commonFamCount = New-Object 'int[]' ($famCount * 4)
$commonPkgRows = 0; $commonPkgPreviewYes = 0; $commonPkgYes = 0; $commonPkgPreviewWithoutExport = 0
$section8CapNames = @('geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification')
$section8StatusValues = @('yes','no','not_run','not_verified','not_applicable')
$section8StatusIndex = @{ 'yes' = 0; 'no' = 1; 'not_run' = 2; 'not_verified' = 3; 'not_applicable' = 4 }
$section8CountAll = New-Object 'int[]' 30
$section8CountNg = New-Object 'int[]' 30
$previewStateNames = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial','blank_png','empty_geometry','refused_named','not_measured','gap_not_applicable')
$previewStateCountAll = @{}
$previewStateCountNg = @{}
foreach ($psn in $previewStateNames) { $previewStateCountAll[$psn] = 0; $previewStateCountNg[$psn] = 0 }

$header = @(
    'schema_version','resource_id','content_sha256','original_path','family','format','layer','size_bytes',
    'non_gap','duplicate_occurrence','duplicate_of','extraction_availability',
    'discovery','source_bytes_resolved','classification','classification_status',
    'routing','route_outcome','route_target',
    'metadata','hex_inspection',
    'raw_export','raw_export_hash_match','hash_verification',
    'preview','preview_family_run','converted_export','converted_export_common_format',
    'gui_verification',
    'failure','failure_reason','evidence_refs','not_applicable_reason',
    'proof_reader_evidence','proof_visible_geometry','proof_material_binding','proof_animation_playback','proof_gui_opening',
    'preview_state','pixel_state','preview_unit','preview_unit_id',
    'geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification'
)

$ledgerFolder = Split-Path -Parent ([IO.Path]::GetFullPath($LedgerPath))
if (!(Test-Path -LiteralPath $ledgerFolder)) { [void][IO.Directory]::CreateDirectory($ledgerFolder) }
$writer = New-Object IO.StreamWriter($LedgerPath, $false, (New-Object System.Text.UTF8Encoding($false)))
$routeViewerAll = 0; $routeGenericAll = 0; $routeNoPanelAll = 0
$routeViewerNonGap = 0; $routeGenericNonGap = 0; $routeNoPanelNonGap = 0
$unknownFontRows = 0; $unknownLooseRows = 0; $unknownTdataRows = 0; $unknownOtherRows = 0
$specializedTargets = New-Object 'System.Collections.Generic.HashSet[string]'
$genericTargets = New-Object 'System.Collections.Generic.HashSet[string]'
$routeTargets = New-Object 'System.Collections.Generic.HashSet[string]'
$rowsWritten = 0
$nonGapWritten = 0
$duplicateRows = 0
$reasonRows = 0
$allHashes = New-Object 'System.Collections.Generic.HashSet[string]'
$nonGapHashes = New-Object 'System.Collections.Generic.HashSet[string]'
$sourceBytesNo = 0
$classificationIdentified = 0; $classificationProbable = 0; $classificationUnknown = 0; $classificationGap = 0
$naReasonPadding = 0; $naReasonTail = 0; $naReasonDsi = 0; $naReasonSvn = 0
$rawFailedCount = 0

$csvSpecials = [char[]]@(',', '"', "`r", "`n")
try {
    $writer.WriteLine(($header -join ','))
    foreach ($entry in $entries) {
        $rid = [string]$entry['ResourceId']
        $sha = [string]$entry['SHA256']
        $path = [string]$entry['OriginalPath']
        $fam = [string]$entry['ResourceCategory']
        $fmt = [string]$entry['DetectedFormat']
        $layer = [string]$entry['Layer']
        $size = [string]$entry['Size']
        $nonGap = if ($fam -eq 'unreferenced') { 0 } else { 1 }
        # Proven not-applicable reason on every unreferenced gap row; empty on every non-gap row.
        $naReason = ''
        if ($nonGap -eq 0) {
            if ($layer -ne 'gap') { Fail ('unreferenced row is not layer=gap: ' + $rid) }
            if ($rid -eq 'gap:0x00000200' -and [int64]$size -eq 15872) {
                $naReason = $script:NotApplicableReasonDsiExtendedHeader; $naReasonDsi++
            } elseif ($rid -eq 'gap:0x0F5F7C3C' -and [int64]$size -eq 10519492) {
                $naReason = $script:NotApplicableReasonRomTail; $naReasonTail++
            } elseif ([int64]$size -ge 4 -and [int64]$size -le 508 -and (([int64]$entry['Offset'] + [int64]$size) % 512) -eq 0) {
                $naReason = $script:NotApplicableReasonAlignmentPadding; $naReasonPadding++
            } else {
                Fail ('unreferenced row has no proven gap reason: ' + $rid)
            }
        } elseif ($layer -eq 'gap') {
            Fail ('layer=gap row is not family unreferenced: ' + $rid)
        } elseif ($fam -eq 'unknown' -and (($path.Replace('\','/')) -match '\.svn(/|$)')) {
            $naReason = $script:NotApplicableReasonSvnMetadata; $naReasonSvn++
        }
        $dupOf = [string]$entry['DuplicateOf']
        $dupFlag = if ($dupOf.Length -gt 0) { 1 } else { 0 }
        $extraction = [string]$entry['ExtractionAvailability']
        $fi = $famIndex[$fam]
        $famBase = $fi * $capCount * 5

        # classification from the canonical inventory row (per-row evidence)
        if ($nonGap -eq 0) {
            $classStatus = 'gap'
            $classVal = 'not_applicable'
            $classificationGap++
        } else {
            $rawIdStatus = ([string]$entry['IdentificationStatus']).Trim().ToLowerInvariant()
            if ($rawIdStatus -eq 'identified') { $classStatus = 'identified'; $classVal = 'yes'; $classificationIdentified++ }
            elseif ($rawIdStatus -eq 'probable') { $classStatus = 'probable'; $classVal = 'yes'; $classificationProbable++ }
            elseif ($rawIdStatus -eq 'unknown' -or $rawIdStatus.Length -eq 0) { $classStatus = 'unknown'; $classVal = 'no'; $classificationUnknown++ }
            else { Fail ('inventory IdentificationStatus is unexpected for ' + $rid + ': ' + $rawIdStatus) }
        }

        # route outcome per row (no function calls in this loop)
        $routeReason = ''
        if ($fam -eq 'unknown' -and $fmt -eq 'unknown') {
            if ($fontBankPaths.ContainsKey($rid)) {
                $routeOutcome = 'viewer'; $routeTarget = $unknownGameFontsTarget; $unknownFontRows++
            } elseif ($looseBinPaths.ContainsKey($rid)) {
                $routeOutcome = 'viewer'; $routeTarget = $unknownLooseBinTarget; $unknownLooseRows++
            } elseif ($path -match 'tdata_[a-z]+\.pac!') {
                $routeOutcome = 'generic-inspector'; $routeTarget = 'Generic inspector'; $routeReason = $unknownTdataReason; $unknownTdataRows++
            } else {
                $routeOutcome = 'generic-inspector'; $routeTarget = 'Generic inspector'; $routeReason = $unknownOtherReason; $unknownOtherRows++
            }
        } else {
            $routeInfo = $routeByKey[$fam.ToLowerInvariant() + '|' + $fmt.ToLowerInvariant()]
            if ($null -eq $routeInfo) { Fail ('no routing row for ' + $fam + '|' + $fmt + ' (' + $rid + ')') }
            $routeOutcome = [string]$routeInfo['outcome']
            if ($routeOutcome -eq 'viewer') {
                $routeTarget = [string]$routeInfo['viewer']
            } elseif ($routeOutcome -eq 'generic-inspector') {
                $routeTarget = [string]$routeInfo['viewer']
                $routeReason = [string]$routeInfo['reason']
            } elseif ([bool]$routeInfo['placeholder']) {
                $pm = ([string]$entry['ParseMessage']).Replace("`r", ' ').Replace("`n", ' ').Trim()
                if ($pm.Length -eq 0) { $routeTarget = 'Refused entry: no parse message recorded.' }
                else { $routeTarget = 'Refused entry: ' + $pm }
                $routeReason = $routeTarget
            } else {
                $routeTarget = [string]$routeInfo['reason']
                $routeReason = $routeTarget
            }
        }
        if ([string]::IsNullOrWhiteSpace($routeTarget)) { Fail ('empty route target for ' + $rid) }
        if ($routeOutcome -eq 'viewer') {
            $routeViewerAll++; $famRouteViewer[$fi] = $famRouteViewer[$fi] + 1
            [void]$specializedTargets.Add($routeTarget); [void]$routeTargets.Add($routeTarget)
        } elseif ($routeOutcome -eq 'generic-inspector') {
            $routeGenericAll++; $famRouteGeneric[$fi] = $famRouteGeneric[$fi] + 1
            [void]$genericTargets.Add($routeTarget); [void]$routeTargets.Add($routeTarget)
        } else {
            $routeNoPanelAll++; $famRouteNoPanel[$fi] = $famRouteNoPanel[$fi] + 1
        }
        if ($nonGap -eq 1) {
            if ($routeOutcome -eq 'viewer') { $routeViewerNonGap++ }
            elseif ($routeOutcome -eq 'generic-inspector') { $routeGenericNonGap++ }
            else { $routeNoPanelNonGap++ }
        }

        # reasons, built inline
        $reasonText = ''
        if (([string]$entry['ParsingStatus']) -eq 'refused') {
            $reasonText = ([string]$entry['ParseMessage']).Replace("`r", ' ').Replace("`n", ' ').Trim()
        }
        if ($routeOutcome -ne 'viewer' -and $routeReason.Length -gt 0) {
            if ($reasonText.Length -eq 0) { $reasonText = $routeReason }
            elseif ($reasonText -ne $routeReason -and !$reasonText.Contains($routeReason)) { $reasonText = $reasonText + ' | ' + $routeReason }
        }
        if ($exportRefusal.ContainsKey($rid)) {
            $er = [string]$exportRefusal[$rid]
            if ($reasonText.Length -eq 0) { $reasonText = $er }
            elseif ($reasonText -ne $er -and !$reasonText.Contains($er)) { $reasonText = $reasonText + ' | ' + $er }
        }
        if ($rawFailureReason.ContainsKey($rid)) {
            $rr = [string]$rawFailureReason[$rid]
            if ($reasonText.Length -eq 0) { $reasonText = $rr }
            elseif ($reasonText -ne $rr -and !$reasonText.Contains($rr)) { $reasonText = $reasonText + ' | ' + $rr }
        }
        if ($previewFailureReason.ContainsKey($rid)) {
            $pr = [string]$previewFailureReason[$rid]
            if ($reasonText.Length -eq 0) { $reasonText = $pr }
            elseif ($reasonText -ne $pr -and !$reasonText.Contains($pr)) { $reasonText = $reasonText + ' | ' + $pr }
        }

        $srcOk = (([int64]$entry['Offset'] -ge 0) -and ([int64]$entry['CompressedSize'] -ge 0) -and ($sha.Length -eq 64))
        if (!$srcOk) { $sourceBytesNo++ }
        $srcVal = if ($srcOk) { 'yes' } else { 'no' }
        $discVal = 'yes'
        $classCapVal = $classVal
        $routeVal = 'yes'
        $metaVal = if ($metadataIds.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $hexVal = if ($hexIds.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        if ($rawSucceeds.ContainsKey($rid)) { $rawVal = 'yes' }
        elseif ($rawFailed.ContainsKey($rid)) { $rawVal = 'no'; $rawFailedCount++ }
        else { $rawVal = 'not_measured' }
        if ($rawHashMatch.ContainsKey($rid)) { $rawHashVal = 'yes' }
        elseif ($rawFailed.ContainsKey($rid)) { $rawHashVal = 'no' }
        else { $rawHashVal = 'not_measured' }
        $hashVal = if ($sourceHashVerified.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $previewStateVal = if ($rowPreviewState.ContainsKey($rid)) { [string]$rowPreviewState[$rid] } else { '' }
        $pixelStateVal = if ($rowPixelState.ContainsKey($rid)) { [string]$rowPixelState[$rid] } else { 'not_recorded' }
        $previewUnitVal = if ($rowPreviewUnit.ContainsKey($rid)) { [string]$rowPreviewUnit[$rid] } else { 'occurrence' }
        $previewUnitIdVal = if ($rowPreviewUnitId.ContainsKey($rid)) { [string]$rowPreviewUnitId[$rid] } else { $rid }
        if ($nonGap -eq 0) {
            $previewVal = 'not_measured'
            $previewStateVal = 'gap_not_applicable'
            $pixelStateVal = 'not_applicable'
        } elseif ($previewPass.ContainsKey($rid)) {
            if ($renderedPreviewState.ContainsKey($rid)) { $previewStateVal = [string]$renderedPreviewState[$rid] }
            if ($renderedPixelState.ContainsKey($rid)) { $pixelStateVal = [string]$renderedPixelState[$rid] }
            if ($renderedPreviewUnit.ContainsKey($rid)) { $previewUnitVal = [string]$renderedPreviewUnit[$rid] }
            if ($renderedPreviewUnitId.ContainsKey($rid)) { $previewUnitIdVal = [string]$renderedPreviewUnitId[$rid] }
            if ((Get-PreviewRenderStateSet) -contains $previewStateVal) { $previewVal = 'yes' } else { $previewVal = 'no' }
        } elseif ($namedPreviewYes.ContainsKey($rid)) {
            if ($previewStateVal.Length -eq 0) { $previewStateVal = 'rendered_visible_geometry' }
            if ((Get-PreviewRenderStateSet) -contains $previewStateVal) { $previewVal = 'yes' } else { $previewVal = 'no' }
        } elseif ($previewFailed.ContainsKey($rid)) {
            $previewVal = 'no'
            if ($previewStateVal.Length -eq 0) { $previewStateVal = 'refused_named' }
        } else {
            $previewVal = 'not_measured'
            if ($previewStateVal.Length -eq 0) { $previewStateVal = 'not_measured' }
        }
        if ($previewStateVal.Length -eq 0) { $previewStateVal = 'not_measured' }
        if (!$previewStateCountAll.ContainsKey($previewStateVal)) { $previewStateCountAll[$previewStateVal] = 0; $previewStateCountNg[$previewStateVal] = 0 }
        $previewStateCountAll[$previewStateVal] = [int]$previewStateCountAll[$previewStateVal] + 1
        if ($nonGap -eq 1) { $previewStateCountNg[$previewStateVal] = [int]$previewStateCountNg[$previewStateVal] + 1 }
        $previewFamilyVal = if ($previewFamilyRun.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        if ($exportPass.ContainsKey($rid)) { $convVal = 'yes' }
        elseif ($exportFailed.ContainsKey($rid)) { $convVal = 'no' }
        else { $convVal = 'not_measured' }
        if ($fam -eq 'unreferenced') { $commonVal = 'not_applicable' }
        elseif ($commonCompletion.ContainsKey($rid)) { $commonVal = [string]$commonCompletion[$rid] }
        elseif ($commonPackage.ContainsKey($rid)) { $commonVal = [string]$commonPackage[$rid] }
        elseif ($commonSound.ContainsKey($rid)) { $commonVal = [string]$commonSound[$rid] }
        elseif ($commonMember.ContainsKey($rid)) { $commonVal = [string]$commonMember[$rid] }
        elseif ($commonConverted.ContainsKey($rid)) { $commonVal = [string]$commonConverted[$rid] }
        else { $commonVal = 'no' }
        $commonCode = $commonStatusIndex[$commonVal]
        $commonCountAll[$commonCode] = $commonCountAll[$commonCode] + 1
        $commonFamCount[$fi * 4 + $commonCode] = $commonFamCount[$fi * 4 + $commonCode] + 1
        if ($nonGap -eq 1) { $commonCountNonGap[$commonCode] = $commonCountNonGap[$commonCode] + 1 }
        if ($fam -eq 'package') {
            $commonPkgRows++
            if ($previewVal -eq 'yes') { $commonPkgPreviewYes++; if ($commonVal -ne 'yes') { $commonPkgPreviewWithoutExport++ } }
            if ($commonVal -eq 'yes') { $commonPkgYes++ }
        }
        $guiVal = 'not_verified'
        $failureVal = if ($reasonText.Length -gt 0) { 'yes' } else { 'not_applicable' }
        # Proof types are recorded separately from the preview pass. A pass never moves a
        # row into a stronger proof class than the manifest kind records.
        $pKind = if ($previewProofKind.ContainsKey($rid)) { [string]$previewProofKind[$rid] } else { '' }
        $pScope = if ($previewPassScope.ContainsKey($rid)) { [string]$previewPassScope[$rid] } else { '' }
        if ($nonGap -eq 0) { $pv = $proofGap }
        elseif ($pKind.Length -eq 0) { $pv = $proofNoPreview }
        elseif ($pKind -eq 'bcfg-clip-name-table-partial') {
            # The PNG contains clip names. Count the final row once, after overlays.
            $pv = $proofKindMap[$pKind]
            $bcfgNameTables++
            if ($pScope -eq 'partial') { $scopedBcfgNameTables++ }
        }
        elseif ($pScope -eq 'visible_geometry') { $pv = $proofVisibleScopeMap }
        elseif ($pScope -eq 'partial') { $pv = $proofPartialScopeMap }
        elseif ($proofKindMap.ContainsKey($pKind)) { $pv = $proofKindMap[$pKind] }
        else { $pv = $proofDefaultPass }
        $proofReaderVal = $pv[0]; $proofGeometryVal = $pv[1]; $proofMaterialVal = $pv[2]; $proofAnimationVal = $pv[3]; $proofGuiVal = $pv[4]
        $sec8Vals = Get-Section8CapabilityValues $nonGap $previewStateVal $pixelStateVal $proofGeometryVal $proofMaterialVal $hashVal $rawVal $rawHashVal
        for ($s8 = 0; $s8 -lt $section8CapNames.Count; $s8++) {
            $v8 = $sec8Vals[$s8]
            $c8 = $section8StatusIndex[$v8]
            $idx8 = $s8 * 5 + $c8
            $section8CountAll[$idx8] = $section8CountAll[$idx8] + 1
            if ($nonGap -eq 1) { $section8CountNg[$idx8] = $section8CountNg[$idx8] + 1 }
        }
        $pi0 = $proofStatusIndex[$proofReaderVal]; $proofCountAllArr[$pi0] = $proofCountAllArr[$pi0] + 1
        $pi1 = 6 + $proofStatusIndex[$proofGeometryVal]; $proofCountAllArr[$pi1] = $proofCountAllArr[$pi1] + 1
        $pi2 = 12 + $proofStatusIndex[$proofMaterialVal]; $proofCountAllArr[$pi2] = $proofCountAllArr[$pi2] + 1
        $pi3 = 18 + $proofStatusIndex[$proofAnimationVal]; $proofCountAllArr[$pi3] = $proofCountAllArr[$pi3] + 1
        $pi4 = 24 + $proofStatusIndex[$proofGuiVal]; $proofCountAllArr[$pi4] = $proofCountAllArr[$pi4] + 1
        if ($nonGap -eq 1) {
            $proofCountNgArr[$pi0] = $proofCountNgArr[$pi0] + 1
            $proofCountNgArr[$pi1] = $proofCountNgArr[$pi1] + 1
            $proofCountNgArr[$pi2] = $proofCountNgArr[$pi2] + 1
            $proofCountNgArr[$pi3] = $proofCountNgArr[$pi3] + 1
            $proofCountNgArr[$pi4] = $proofCountNgArr[$pi4] + 1
        }
        if ($pKind.Length -gt 0) {
            if (!$proofKindPassCounts.ContainsKey($pKind)) { $proofKindPassCounts[$pKind] = 0 }
            $proofKindPassCounts[$pKind] = [int]$proofKindPassCounts[$pKind] + 1
        }
        $vals = @($discVal, $srcVal, $classCapVal, $routeVal, $metaVal, $hexVal, $rawVal, $rawHashVal, $hashVal, $previewVal, $previewFamilyVal, $convVal, $guiVal, $failureVal)

        # inline capability counters
        for ($ci = 0; $ci -lt $capCount; $ci++) {
            $v = $vals[$ci]
            $si = $statusCode[$v]
            $idx = $ci * 5 + $si
            $capCountAll[$idx] = $capCountAll[$idx] + 1
            $famCountAll[$famBase + $idx] = $famCountAll[$famBase + $idx] + 1
            if ($nonGap -eq 1) {
                $capCountNg[$idx] = $capCountNg[$idx] + 1
                $famCountNg[$famBase + $idx] = $famCountNg[$famBase + $idx] + 1
            }
            if ($v -eq 'yes') {
                [void]$capUniqueAll[$ci].Add($sha)
                if ($nonGap -eq 1) { [void]$capUniqueNg[$ci].Add($sha) }
            }
        }
        $famRows[$fi] = $famRows[$fi] + 1
        if ($nonGap -eq 1) { $famNgArr[$fi] = $famNgArr[$fi] + 1; [void]$famNgHashes[$fi].Add($sha) }
        [void]$famHashes[$fi].Add($sha)
        [void]$allHashes.Add($sha)
        if ($nonGap -eq 1) { [void]$nonGapHashes.Add($sha) }
        if ($dupFlag -eq 1) { $duplicateRows++ }
        if ($reasonText.Length -gt 0) { $reasonRows++ }
        $rowsWritten++
        if ($nonGap -eq 1) { $nonGapWritten++ }

        # evidence refs
        $refsText = 'inv;route'
        if ($workspaceHashVerified.ContainsKey($rid)) { $refsText = $refsText + ';inv-ws' }
        elseif ($sourceHashVerified.ContainsKey($rid)) { $refsText = $refsText + ';hash-verified' }
        if ($metadataIds.ContainsKey($rid) -or $hexIds.ContainsKey($rid)) { $refsText = $refsText + ';receipt' }
        if ($rawSucceeds.ContainsKey($rid) -or $rawFailed.ContainsKey($rid)) { $refsText = $refsText + ';raw-export' }
        if ($previewFamilyRun.ContainsKey($rid)) { $refsText = $refsText + ';preview-family' }
        if ($namedPreviewYes.ContainsKey($rid)) { $refsText = $refsText + ';preview-proof' }
        if ($exportTokens.ContainsKey($rid)) {
            foreach ($tok in $exportTokens[$rid]) { $refsText = $refsText + ';' + $tok }
        }
        $pathEsc = if ($path.IndexOfAny($csvSpecials) -ge 0) { '"' + $path.Replace('"', '""') + '"' } else { $path }
        $targetEsc = if ($routeTarget.IndexOfAny($csvSpecials) -ge 0) { '"' + $routeTarget.Replace('"', '""') + '"' } else { $routeTarget }
        $reasonEsc = if ($reasonText.IndexOfAny($csvSpecials) -ge 0) { '"' + $reasonText.Replace('"', '""') + '"' } else { $reasonText }
        $naReasonEsc = if ($naReason.IndexOfAny($csvSpecials) -ge 0) { '"' + $naReason.Replace('"', '""') + '"' } else { $naReason }
        $line = [string]$script:SchemaVersion + ',' + $rid + ',' + $sha + ',' + $pathEsc + ',' + $fam + ',' + $fmt + ',' + $layer + ',' + $size + ',' + [string]$nonGap + ',' + [string]$dupFlag + ',' + $dupOf + ',' + $extraction + ',' + $vals[0] + ',' + $vals[1] + ',' + $vals[2] + ',' + $classStatus + ',' + $vals[3] + ',' + $routeOutcome + ',' + $targetEsc + ',' + $vals[4] + ',' + $vals[5] + ',' + $vals[6] + ',' + $vals[7] + ',' + $vals[8] + ',' + $vals[9] + ',' + $vals[10] + ',' + $vals[11] + ',' + $commonVal + ',' + $vals[12] + ',' + $vals[13] + ',' + $reasonEsc + ',' + $refsText + ',' + $naReasonEsc + ',' + $proofReaderVal + ',' + $proofGeometryVal + ',' + $proofMaterialVal + ',' + $proofAnimationVal + ',' + $proofGuiVal + ',' + $previewStateVal + ',' + $pixelStateVal + ',' + $previewUnitVal + ',' + $previewUnitIdVal + ',' + $sec8Vals[0] + ',' + $sec8Vals[1] + ',' + $sec8Vals[2] + ',' + $sec8Vals[3] + ',' + $sec8Vals[4] + ',' + $sec8Vals[5]
        $writer.WriteLine($line)
    }
} finally {
    $writer.Close()
}

# ---------------------------------------------------------------- invariant checks

if ($rowsWritten -ne $script:ExpectedRows) { Fail ('wrote ' + $rowsWritten + ' rows, expected ' + $script:ExpectedRows) }
if ($nonGapWritten -ne $script:ExpectedNonGap) { Fail ('wrote ' + $nonGapWritten + ' non-gap rows, expected ' + $script:ExpectedNonGap) }
if ($allHashes.Count -ne 55471) { Fail ('distinct content hashes ' + $allHashes.Count + ' did not match 55,471') }
if ($nonGapHashes.Count -ne 55295) { Fail ('distinct non-gap content hashes ' + $nonGapHashes.Count + ' did not match 55,295') }
if ($duplicateRows -ne ($rowsWritten - $allHashes.Count)) { Fail 'DuplicateOf rows do not equal rows minus distinct content hashes' }
if ($routeViewerAll -ne 95922 -or $routeGenericAll -ne 646 -or $routeNoPanelAll -ne 7463) { Fail ('route totals specialized/generic/no-panel ' + $routeViewerAll + '/' + $routeGenericAll + '/' + $routeNoPanelAll + ' do not match 95,922/646/7,463') }
if ($routeViewerNonGap -ne 95922 -or $routeGenericNonGap -ne 646 -or $routeNoPanelNonGap -ne 0) { Fail ('non-gap route totals specialized/generic/no-panel ' + $routeViewerNonGap + '/' + $routeGenericNonGap + '/' + $routeNoPanelNonGap + ' do not match 95,922/646/0') }
if ($unknownFontRows -ne 4 -or $unknownLooseRows -ne 3 -or $unknownTdataRows -ne 85 -or $unknownOtherRows -ne 515) { Fail ('unknown/unknown split ' + $unknownFontRows + '/' + $unknownLooseRows + '/' + $unknownTdataRows + '/' + $unknownOtherRows + ' does not match 4/3/85/515') }
if ($specializedTargets.Count -ne 21 -or $genericTargets.Count -ne 1 -or $routeTargets.Count -ne 22) { Fail ('route target count specialized=' + $specializedTargets.Count + ' generic=' + $genericTargets.Count + ' total=' + $routeTargets.Count + ' does not match 21/1/22') }
if ($sourceBytesNo -ne 0) { Fail ($sourceBytesNo.ToString() + ' rows have an unresolved source byte range') }
if ($metadataIds.Count -ne 13 -or $hexIds.Count -ne 11 -or $rawSucceeds.Count -lt 101 -or $rawHashMatch.Count -ne $rawSucceeds.Count) {
    Fail ('receipt row sets are metadata=' + $metadataIds.Count + ' hex=' + $hexIds.Count + ' raw=' + $rawSucceeds.Count + ' rawHashMatch=' + $rawHashMatch.Count + '; expected metadata=13 hex=11 raw>=101 rawHashMatch=raw')
}
if ($classificationGap -ne 7463) { Fail ('classification gap rows ' + $classificationGap + ' did not match 7,463') }
if ($naReasonPadding -ne 7461 -or $naReasonTail -ne 1 -or $naReasonDsi -ne 1) { Fail ('not-applicable reasons padding/tail/dsi ' + $naReasonPadding + '/' + $naReasonTail + '/' + $naReasonDsi + ' did not match 7,461/1/1') }
if ($classificationIdentified -ne [int]$inventorySummary['IdentifiedEntries']) { Fail ('classification identified ' + $classificationIdentified + ' did not match inventory IdentifiedEntries ' + $inventorySummary['IdentifiedEntries']) }
if ($classificationProbable -ne [int]$inventorySummary['ProbableEntries']) { Fail ('classification probable ' + $classificationProbable + ' did not match inventory ProbableEntries ' + $inventorySummary['ProbableEntries']) }
if (($classificationUnknown + $classificationGap) -ne [int]$inventorySummary['UnknownEntries']) { Fail ('classification unknown+gap ' + ($classificationUnknown + $classificationGap) + ' did not match inventory UnknownEntries ' + $inventorySummary['UnknownEntries']) }

# ---------------------------------------------------------------- summary JSON

$capDefinitions = @(
    @{ Name = 'discovery'; Column = 'discovery'; Definition = 'The occurrence is discovered and present as one row in the canonical 104,031-row inventory.'; MeasuredRule = 'yes for every row read from universal-inventory.json SHA-256 8710c8d0...; accounting only, not support.' },
    @{ Name = 'source_bytes_resolved'; Column = 'source_bytes_resolved'; Definition = 'The occurrence has a concrete source byte range and a source content SHA-256 recorded in the inventory.'; MeasuredRule = 'yes when Offset >= 0, CompressedSize >= 0 and SHA256 is a 64-hex value; measured from the canonical inventory row.' },
    @{ Name = 'classification'; Column = 'classification'; Definition = 'The occurrence has a family/format classification from the canonical inventory identification status (identified or probable).'; MeasuredRule = 'yes when inventory IdentificationStatus is identified or probable; no when unknown; not_applicable for unreferenced gap rows. classification_status records identified/probable/unknown/gap per row.' },
    @{ Name = 'routing'; Column = 'routing'; Definition = 'The row has an explicit All Files router outcome: a specialized viewer target, the Generic inspector target or a named no-panel reason.'; MeasuredRule = 'yes for all 104,031 rows by joining the 53 family/format groups in universal-access-routing-audit-2026-12-17.csv (case-insensitive) and splitting unknown/unknown into 4 pack_lv5 font-bank viewer rows, 3 loose BIN viewer rows, 85 tdata CountOffset Generic inspector rows and 515 other Generic inspector rows.' },
    @{ Name = 'metadata'; Column = 'metadata'; Definition = 'A recorded per-row proof shows All Files metadata inspection displayed the row fields.'; MeasuredRule = 'yes for 13 rows with passing metadata checks in the old-exe acceptance receipt; no full-row metadata manifest exists, so other rows are not_measured.' },
    @{ Name = 'hex_inspection'; Column = 'hex_inspection'; Definition = 'A recorded per-row proof shows All Files hex inspection read and labeled bytes for the row.'; MeasuredRule = 'yes for 11 rows with passing hex checks in the old-exe acceptance receipt; no full-row hex manifest exists, so other rows are not_measured.' },
    @{ Name = 'raw_export'; Column = 'raw_export'; Definition = 'A recorded per-row proof shows raw export wrote the original resource bytes to disk.'; MeasuredRule = 'yes when a per-row raw-export record says pass with exported SHA-256 and exported byte size equal to the canonical inventory row (Agent 1 full manifest 96,568 rows plus old-exe receipt 101 rows and Agent 1 154 sample rows; overlaps counted once); no when a per-row record says refused/fail or its exported hash/bytes do not match the inventory; otherwise not_measured. Agent 1 family aggregate in-memory read+hash is not disk export and is not applied per row.' },
    @{ Name = 'raw_export_hash_match'; Column = 'raw_export_hash_match'; Definition = 'A recorded per-row proof shows the exported file SHA-256 and byte size equal the inventory source SHA-256 and byte size.'; MeasuredRule = 'yes for the same rows counted in raw_export because every accepted pass has matching exported SHA-256 and byte size; no when raw_export is no; not_measured otherwise.' },
    @{ Name = 'hash_verification'; Column = 'hash_verification'; Definition = 'The inventory SHA-256 was confirmed by an independent per-row re-read of source bytes, prepared workspace file or exported disk file.'; MeasuredRule = 'yes for the 7,521 workspace rows confirmed by inventory WorkspaceCheck (Matched 7,521, Mismatched 0), receipt hash comparisons and disk re-read rows, and Agent 1 full per-row raw-export manifest rows (96,568 non-gap rows) plus the 154 sample rows; not_measured for rows with only an aggregate count or inventory-computed hash.' },
    @{ Name = 'preview'; Column = 'preview'; Definition = 'A recorded per-row proof shows the specialized viewer/read path produced the row preview.'; MeasuredRule = 'yes only for per-row proof records: the 3 named headless panel rows plus PASS rows from the Agent 2 per-row preview manifest at docs/workbench/manifests/agent2-preview-manifest.csv (104,031 rows: 82,963 pass, 21,068 refused) and the preview completion manifest at docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv (13,605 rows: final pass 11,727, refused 1,878; previous scoped overlay pass 11,721, refused 1,884; 7 blank PNG refusals and 13 measured texture-member conversions from the full probe); a preview pass is accepted only when status is PASS, content_sha256 equals the canonical inventory SHA-256, inventory_sha256 equals the pin, scope is full_row, visible_geometry or partial and any supplied output_sha256 is a 64-hex hash; scope none is a refusal, never a pass; no when a per-row preview record says refused/fail or a pass is rejected; otherwise not_measured. Overlaps with the named proof rows are counted once. Family-level aggregate proof is kept separate in preview_family_run.' },
    @{ Name = 'preview_family_run'; Column = 'preview_family_run'; Definition = 'Supplementary family-level aggregate evidence: the row belongs to one of six resource families with a recorded full-family preview run (texture 1,495; sprite 1,526; minimap 268; font 25; cell-animation 108; movie 6 = 3,428 rows).'; MeasuredRule = 'yes for those 3,428 rows from release-gate-export-evidence-2026-12-16.md; this is aggregate family evidence, not a per-row preview manifest, and is reported separately from preview.' },
    @{ Name = 'converted_export'; Column = 'converted_export'; Definition = 'A recorded per-row converted export manifest wrote a verified output for the row.'; MeasuredRule = 'yes when a per-row export manifest records PASS and any supplied output hash/bytes are valid, including the Agent 2 per-row converted-export manifest at docs/workbench/manifests/agent2-converted-export-manifest.csv (104,031 rows: 83,579 pass, 20,452 refused); an Agent 2 pass is accepted only when status is PASS, source_sha256 equals the canonical inventory SHA-256, inventory_sha256 equals the pin, output_sha256 is a 64-hex SHA-256 and output_bytes is a non-negative integer; no when a manifest records refused/fail or a pass is rejected; not_measured when no per-row manifest exists. Family-level aggregate evidence and glyph-level font manifest rows are not applied to individual rows without a ResourceId join. Agent 2 partial outputs (BCFG clip lists, one audio sequence per archive, first sequence only) count only as recorded by its manifest; package, font, map and model-preview refusals stay named refusals.' },
    @{ Name = 'gui_verification'; Column = 'gui_verification'; Definition = 'Separate manual/GUI acceptance state for the row; automated evidence is never a manual GUI pass.'; MeasuredRule = 'not_verified for every row because no per-row GUI verification manifest exists; manual acceptance is recorded separately.' },
    @{ Name = 'failure'; Column = 'failure'; Definition = 'A named refusal or failure reason is recorded for this occurrence (parse refusal, failed/refused raw/preview/converted export, no-panel route reason or Generic inspector limitation reason); the exact text is in failure_reason.'; MeasuredRule = 'yes when failure_reason is non-empty; not_applicable when no reason is recorded. The affected occurrence is this row resource_id.' }
)

function Build-CapabilityObject([int]$Index, $Def) {
    $allCounts = [ordered]@{}
    $ngCounts = [ordered]@{}
    for ($code = 0; $code -lt 5; $code++) {
        $v = $script:capStatusValues[$code]
        $allCounts[$v] = [int]$script:capCountAll[$Index * 5 + $code]
        $ngCounts[$v] = [int]$script:capCountNg[$Index * 5 + $code]
    }
    $allYes = [int]$script:capCountAll[$Index * 5 + 0]
    $ngYes = [int]$script:capCountNg[$Index * 5 + 0]
    $uniqueAll = [int]$script:capUniqueAll[$Index].Count
    $uniqueNg = [int]$script:capUniqueNg[$Index].Count
    $obj = [ordered]@{
        Name             = [string]$Def.Name
        Column           = [string]$Def.Column
        Definition       = [string]$Def.Definition
        MeasuredRule     = [string]$Def.MeasuredRule
        CountsAllRows    = $allCounts
        CountsNonGapRows = $ngCounts
        YesAllRows       = $allYes
        YesNonGapRows    = $ngYes
        NoAllRows        = [int]$script:capCountAll[$Index * 5 + 1]
        NoNonGapRows     = [int]$script:capCountNg[$Index * 5 + 1]
        NotMeasuredAllRows    = [int]$script:capCountAll[$Index * 5 + 2]
        NotMeasuredNonGapRows = [int]$script:capCountNg[$Index * 5 + 2]
        NotApplicableAllRows    = [int]$script:capCountAll[$Index * 5 + 3]
        NotApplicableNonGapRows = [int]$script:capCountNg[$Index * 5 + 3]
        NotVerifiedAllRows    = [int]$script:capCountAll[$Index * 5 + 4]
        NotVerifiedNonGapRows = [int]$script:capCountNg[$Index * 5 + 4]
        PercentYesOfAllRows    = Pct $allYes $script:ExpectedRows
        PercentYesOfNonGapRows = Pct $ngYes $script:ExpectedNonGap
        PercentDenominatorAllRows = $script:ExpectedRows
        PercentDenominatorNonGapRows = $script:ExpectedNonGap
        UniqueContentHashesWithYesAll    = $uniqueAll
        UniqueContentHashesWithYesNonGap = $uniqueNg
        PercentUniqueContentHashesWithYesAll    = Pct $uniqueAll 55471
        PercentUniqueContentHashesWithYesNonGap = Pct $uniqueNg 55295
        Denominators     = @{ OccurrencesAll = $script:ExpectedRows; OccurrencesNonGap = $script:ExpectedNonGap; UniqueContentHashesAll = 55471; UniqueContentHashesNonGap = 55295 }
    }
    return $obj
}

$capabilities = New-Object System.Collections.ArrayList
for ($ci = 0; $ci -lt $capDefinitions.Count; $ci++) {
    [void]$capabilities.Add((Build-CapabilityObject $ci $capDefinitions[$ci]))
}

$familySummary = New-Object System.Collections.ArrayList
for ($fi = 0; $fi -lt $famCount; $fi++) {
    $fam = $famNamesSorted[$fi]
    $famBase = $fi * $capCount * 5
    $capYesAll = [ordered]@{}
    $capYesNonGap = [ordered]@{}
    $capNoNonGap = [ordered]@{}
    $capNotMeasuredNonGap = [ordered]@{}
    for ($ci = 0; $ci -lt $capCount; $ci++) {
        $cap = $capNames[$ci]
        $capYesAll[$cap] = [int]$famCountAll[$famBase + $ci * 5 + 0]
        $capYesNonGap[$cap] = [int]$famCountNg[$famBase + $ci * 5 + 0]
        $capNoNonGap[$cap] = [int]$famCountNg[$famBase + $ci * 5 + 1]
        $capNotMeasuredNonGap[$cap] = [int]$famCountNg[$famBase + $ci * 5 + 2]
    }
    [void]$familySummary.Add([ordered]@{
        Family = $fam
        Rows = [int]$famRows[$fi]
        NonGapRows = [int]$famNgArr[$fi]
        UniqueContentHashes = $famHashes[$fi].Count
        UniqueContentHashesNonGap = $famNgHashes[$fi].Count
        DuplicateOccurrences = ([int]$famRows[$fi] - $famHashes[$fi].Count)
        RouteViewerRows = [int]$famRouteViewer[$fi]
        RouteGenericInspectorRows = [int]$famRouteGeneric[$fi]
        RouteNoPanelRows = [int]$famRouteNoPanel[$fi]
        YesAllRows = $capYesAll
        YesNonGapRows = $capYesNonGap
        NoNonGapRows = $capNoNonGap
        NotMeasuredNonGapRows = $capNotMeasuredNonGap
    })
}
$familyNames = $famNamesSorted

$duplicateGroups = 0
$duplicateGroupOccurrences = 0
$hashCounts = @{}
foreach ($entry in $entries) {
    $h = [string]$entry['SHA256']
    if (!$hashCounts.ContainsKey($h)) { $hashCounts[$h] = 0 }
    $hashCounts[$h] = [int]$hashCounts[$h] + 1
}
foreach ($h in $hashCounts.Keys) {
    if ([int]$hashCounts[$h] -gt 1) { $duplicateGroups++; $duplicateGroupOccurrences += [int]$hashCounts[$h] }
}

$ledgerHash = Get-Sha256 $LedgerPath
$ledgerBytes = (Get-Item -LiteralPath $LedgerPath).Length
$ledgerRel = $LedgerPath
if ($ledgerPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    $ledgerRel = $LedgerPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/')
}
$summaryRel = $SummaryPath
if ($SummaryPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    $summaryRel = $SummaryPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/')
}
$mdRel = $SummaryMarkdownPath
if ($SummaryMarkdownPath.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    $mdRel = $SummaryMarkdownPath.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/')
}

$previousCapabilities = [ordered]@{
    inventory_accounted = @{ YesAll = 104031; YesNonGap = 96568 }
    source_bytes_resolved = @{ YesAll = 104031; YesNonGap = 96568 }
    source_hash_verified = @{ YesAll = 7582; YesNonGap = 7581 }
    route_assigned = @{ YesAll = 104031; YesNonGap = 96568 }
    viewer_opens = @{ YesAll = 13; YesNonGap = 13 }
    metadata_inspection = @{ YesAll = 13; YesNonGap = 12 }
    hex_inspection = @{ YesAll = 11; YesNonGap = 10 }
    raw_export_succeeds = @{ YesAll = 101; YesNonGap = 100 }
    raw_export_hash_match = @{ YesAll = 101; YesNonGap = 100 }
    specialized_preview_succeeds = @{ YesAll = 3431; YesNonGap = 3431 }
    converted_export_succeeds = @{ YesAll = 31624; YesNonGap = 31624 }
    named_refusal_present = @{ YesAll = 8527; YesNonGap = 1064 }
    gui_verification_status = @{ YesAll = 0; YesNonGap = 0 }
}

$commonFamilySummary = [ordered]@{}
for ($fi = 0; $fi -lt $famCount; $fi++) {
    $fn = $famNamesSorted[$fi]
    $commonFamilySummary[$fn] = [ordered]@{
        Rows = [int]$famRows[$fi]
        PreviewYes = [int]$familySummary[$fi].YesNonGapRows['preview']
        Yes = [int]$commonFamCount[$fi * 4 + 0]
        No = [int]$commonFamCount[$fi * 4 + 1]
        NotRun = [int]$commonFamCount[$fi * 4 + 2]
        NotApplicable = [int]$commonFamCount[$fi * 4 + 3]
        TargetFormat = ''
        ExistsToday = ''
    }
}

$previewCapIndex = [Array]::IndexOf($capNames, 'preview')
$newPreviewYesAll = [int]$capCountAll[$previewCapIndex * 5 + 0]
$newPreviewYesNg = [int]$capCountNg[$previewCapIndex * 5 + 0]
# Previous preview pass counts from the 3ba3821 ledger summary (schema 2, 2026-12-26).
$previousPreviewYesAll = 94684
$previousPreviewYesNg = 94684
# The refreshed full probe refuses 7 blank PNG renders (6 flat colour, 1 all-transparent)
# and measures 13 texture-member conversions from the strict NCGR pairing rule:
# 94,684 -> 94,684 - 7 + 13 = 94,690. The 3 non-visible model renders stay refused.
$expectedPreviewYesAll = 94690
$expectedPreviewYesNg = 94690
if ($agent2PreviewScopedPath.Length -eq 0) { Fail 'scoped preview completion manifest is required for the scoped pass policy' }
if ($scopedPassRows -ne 11727 -or $scopedRefusedRows -ne 1878) { Fail ('scoped completion manifest totals pass=' + $scopedPassRows + ' refused=' + $scopedRefusedRows + ' do not match expected pass=11727 refused=1878 (previous scoped pass=11721 refused=1884)') }
if ($scopedConflictRejected -ne 0) { Fail ('scoped overlay conflict rejections ' + $scopedConflictRejected + ', expected 0 because both manifests come from the same full probe') }
if ($scopedRevokedPassRows -ne 0) { Fail ('scoped completion manifest revoked ' + $scopedRevokedPassRows + ' passes, expected 0 because the current completion manifest already refuses the non-visible renders') }
$kindSum = 0
foreach ($k in $canonicalKindCounts.Keys) { $kindSum += [int]$canonicalKindCounts[$k] }
foreach ($k in $completionKindCounts.Keys) { $kindSum += [int]$completionKindCounts[$k] }
foreach ($k in $scopedKindCounts.Keys) { $kindSum += [int]$scopedKindCounts[$k] }
if ($kindSum -ne $newPreviewYesAll) { Fail ('preview proof-kind rows ' + $kindSum + ' do not equal preview=yes rows ' + $newPreviewYesAll) }
if ($newPreviewYesAll -ne $expectedPreviewYesAll -or $newPreviewYesNg -ne $expectedPreviewYesNg) { Fail ('preview pass count ' + $newPreviewYesAll + '/' + $newPreviewYesNg + ' does not equal expected ' + $expectedPreviewYesAll + '/' + $expectedPreviewYesNg + ' (previous ' + $previousPreviewYesAll + '/' + $previousPreviewYesNg + '; 7 blank PNG refusals and 13 texture-member conversions measured)') }
$proofCountsAllObj = [ordered]@{}
$proofCountsNgObj = [ordered]@{}
for ($pfi = 0; $pfi -lt $proofFieldNames.Count; $pfi++) {
    $pf = $proofFieldNames[$pfi]
    $pa = [ordered]@{}; $pn = [ordered]@{}
    for ($psi = 0; $psi -lt $proofStatusValues.Count; $psi++) {
        $ps = $proofStatusValues[$psi]
        $pa[$ps] = [int]$proofCountAllArr[$pfi * 6 + $psi]
        $pn[$ps] = [int]$proofCountNgArr[$pfi * 6 + $psi]
    }
    $proofCountsAllObj[$pf] = $pa
    $proofCountsNgObj[$pf] = $pn
}
function Get-ProofClass([string]$Kind) {
    if ($proofPartialReaderKinds -contains $Kind) { return 'partial-reader-evidence' }
    if ($proofReaderKinds -contains $Kind) { return 'reader-evidence' }
    if ($Kind -eq 'native-nsbmd-geometry-render' -or $Kind -eq 'native-nsbmd-geometry-visible-flat-render') { return 'visible-geometry-flat-shaded-texturing-off' }
    if ($proofGeometryKinds -contains $Kind) { return 'visible-geometry-render' }
    if ($Kind -eq 'named-headless-panel') { return 'named-headless-panel' }
    return 'bitmap-render'
}
$proofKindRows = New-Object System.Collections.ArrayList
foreach ($k in @($canonicalKindCounts.Keys | Sort-Object)) {
    [void]$proofKindRows.Add([ordered]@{
        Kind = $k
        Manifest = 'docs/workbench/manifests/agent2-preview-manifest.csv'
        Rows = [int]$canonicalKindCounts[$k]
        EvidenceCommit = $previewEvidenceCommit
        ProofClass = Get-ProofClass $k
    })
}
foreach ($k in @($completionKindCounts.Keys | Sort-Object)) {
    [void]$proofKindRows.Add([ordered]@{
        Kind = $k
        Manifest = 'docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv'
        Rows = [int]$completionKindCounts[$k]
        EvidenceCommit = $completionEvidenceCommit
        ProofClass = Get-ProofClass $k
    })
}
foreach ($k in @($scopedKindCounts.Keys | Sort-Object)) {
    [void]$proofKindRows.Add([ordered]@{
        Kind = $k
        Manifest = $previewScopedRelPath
        Rows = [int]$scopedKindCounts[$k]
        EvidenceCommit = $previewScopedEvidenceCommit
        ProofClass = Get-ProofClass $k
    })
}

$section8Defs = @(
    @{ Name = 'geometry_rendering'; Unit = 'occurrence'; EvidenceRule = 'Scope visible_geometry, native NSBMD flat geometry, sprite, collision, minimap, nitro-cell or animation-frame render; evidence is proof_visible_geometry.'; PassRule = 'yes only when the row has visible geometry or bitmap pixels (proof_visible_geometry=yes); not_run when no render evidence exists; not_applicable for unreferenced gaps.' },
    @{ Name = 'textured_rendering'; Unit = 'occurrence'; EvidenceRule = 'Verified material/texture binding proof proof_material_binding=yes plus decoded PNG pixel_state=rendered and preview_state=rendered_textured.'; PassRule = 'yes only when bound textures were applied and output pixels are non-blank; no for flat-shaded or unbound renders; not_verified when binding evidence is absent; not_applicable for gaps.' },
    @{ Name = 'export_fidelity'; Unit = 'occurrence'; EvidenceRule = 'Separate per-row fidelity check of a converted export output against the source; file existence and source hash verification are not fidelity.'; PassRule = 'yes only with a recorded per-row fidelity proof; not_run when no fidelity manifest exists; not_applicable for gaps.' },
    @{ Name = 'semantic_naming'; Unit = 'entity'; EvidenceRule = 'Entity-level verified semantic name evidence, not occurrence preview rows.'; PassRule = 'yes for entities with a verified semantic name; not_run in the occurrence CSV column because this capability is counted by entity in the CapabilityDefinitions block and evidence docs; not_applicable for gaps.' },
    @{ Name = 'relationship_resolution'; Unit = 'edge'; EvidenceRule = 'Edge-level verified relationship evidence between entities, not occurrence preview rows.'; PassRule = 'yes for edges with a verified relationship; not_run in the occurrence CSV column because this capability is counted by edge in the CapabilityDefinitions block and evidence docs; not_applicable for gaps.' },
    @{ Name = 'independent_verification'; Unit = 'evidence_claim'; EvidenceRule = 'Independent per-row raw-byte hash verification: hash_verification=yes, raw_export=yes and raw_export_hash_match=yes.'; PassRule = 'yes only when all three proofs are yes; no when hash_verification is no; not_run when any prerequisite is not recorded; not_applicable for gaps.' }
)
$section8CapObjects = New-Object System.Collections.ArrayList
foreach ($sd in $section8Defs) {
    $si8 = [Array]::IndexOf($section8CapNames, [string]$sd.Name)
    $all8 = [ordered]@{}; $ng8 = [ordered]@{}
    for ($c8 = 0; $c8 -lt $section8StatusValues.Count; $c8++) {
        $sv8 = $section8StatusValues[$c8]
        $all8[$sv8] = [int]$section8CountAll[$si8 * 5 + $c8]
        $ng8[$sv8] = [int]$section8CountNg[$si8 * 5 + $c8]
    }
    [void]$section8CapObjects.Add([ordered]@{
        Name = [string]$sd.Name; Column = [string]$sd.Name; Unit = [string]$sd.Unit
        EvidenceRule = [string]$sd.EvidenceRule; PassRule = [string]$sd.PassRule
        CountsAllRows = $all8; CountsNonGapRows = $ng8
        YesAllRows = [int]$section8CountAll[$si8 * 5 + 0]; YesNonGapRows = [int]$section8CountNg[$si8 * 5 + 0]
    })
}
$previewStateCountsAllObj = [ordered]@{}; $previewStateCountsNgObj = [ordered]@{}
foreach ($psn in $previewStateNames) { $previewStateCountsAllObj[$psn] = [int]$previewStateCountAll[$psn]; $previewStateCountsNgObj[$psn] = [int]$previewStateCountNg[$psn] }
$capabilityDefinitionsBlock = [ordered]@{
    AddedDate = '2026-12-26'
    Document = 'docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md'
    Columns = @('preview_state','pixel_state','preview_unit','preview_unit_id','geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification')
    Values = @('yes','no','not_run','not_verified','not_applicable')
    PreviewState = [ordered]@{
        CountRule = 'preview=yes covers only rendered_textured, rendered_visible_geometry, geometry_only_flat_shaded, reader_only and reader_partial. blank_png and empty_geometry never count as a render; a manifest pass with one of those states is rejected as a refusal. Pixel state is read from the probe manifest field; missing values are recorded as not_recorded (not_applicable for gaps).'
        RenderStates = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial')
        NonRenderStates = @('blank_png','empty_geometry')
        CountsAllRows = $previewStateCountsAllObj
        CountsNonGapRows = $previewStateCountsNgObj
    }
    PreviewUnit = [ordered]@{
        Values = @('occurrence','assembled_area')
        Rule = 'preview_unit is assembled_area when the probe manifest unit_kind is assembled_area; otherwise occurrence. preview_unit_id is the manifest unit_id when present; otherwise resource_id.'
    }
    Note = 'This block records the section 8 capability definitions. semantic_naming and relationship_resolution are entity/edge capabilities and are not counted as occurrence passes in the CSV; their measured values and evidence paths remain in the Agent 1 capability definitions doc. Existing capability columns and the 14-item Capabilities array are unchanged by these added columns.'
    Capabilities = @($section8CapObjects.ToArray())
}

$summaryObject = [ordered]@{
    SchemaVersion = $script:SchemaVersion
    Kind = 'dqix-resource-coverage-summary'
    BaselineDate = $script:BaselineDate
    Ledger = [ordered]@{
        Path = $ledgerRel
        SchemaVersion = $script:SchemaVersion
        RowCount = $rowsWritten
        NonGapRowCount = $nonGapWritten
        Bytes = $ledgerBytes
        SHA256 = $ledgerHash
        Generator = 'ci/Build-DqixCoverageLedger.ps1'
    }
    Inventory = [ordered]@{
        Path = $InventoryPath
        SHA256 = $inventoryHash
        Bytes = $inventoryBytes
        RowCount = $entries.Count
        FamilyCount = $familyNames.Count
        NonGapDenominator = $script:ExpectedNonGap
        RomSHA256 = [string]$inventory['Rom']['SHA256']
        SummaryDeclaredTotalEntries = [int]$inventorySummary['TotalEntries']
        SummaryDeclaredDuplicateOccurrences = [int]$inventorySummary['DuplicateOccurrences']
        SummaryDeclaredUniqueContents = [int]$inventorySummary['UniqueContents']
        SummaryDeclaredDuplicateGroups = [int]$inventorySummary['DuplicateGroups']
        SummaryDeclaredIdentifiedEntries = [int]$inventorySummary['IdentifiedEntries']
        SummaryDeclaredProbableEntries = [int]$inventorySummary['ProbableEntries']
        SummaryDeclaredUnknownEntries = [int]$inventorySummary['UnknownEntries']
        SummaryDeclaredRefusedEntries = [int]$inventorySummary['RefusedEntries']
    }
    Denominators = [ordered]@{
        AllOccurrences = $script:ExpectedRows
        NonGapOccurrences = $script:ExpectedNonGap
        GapOccurrences = ($script:ExpectedRows - $script:ExpectedNonGap)
        UniqueContentHashesAll = $allHashes.Count
        UniqueContentHashesNonGap = $nonGapHashes.Count
        Note = 'Every percentage in this summary names its denominator. Primary non-gap coverage uses 96,568 occurrences; all-row percentages use 104,031 occurrences; unique-content percentages use 55,295 distinct non-gap hashes (55,471 all rows). Duplicate occurrences are never added to unique content hashes. 104,031 is inventory accounting, not fully supported assets.'
    }
    DuplicateAccounting = [ordered]@{
        OccurrencesTotal = $rowsWritten
        NonGapOccurrences = $nonGapWritten
        GapOccurrences = $rowsWritten - $nonGapWritten
        UniqueContentHashesAll = $allHashes.Count
        UniqueContentHashesNonGap = $nonGapHashes.Count
        DuplicateOccurrences = ($rowsWritten - $allHashes.Count)
        DuplicateRowsMarkedByDuplicateOf = $duplicateRows
        DuplicateGroups = $duplicateGroups
        OccurrencesInDuplicateGroups = $duplicateGroupOccurrences
        Rule = 'One ledger row is one inventory occurrence, keyed by ResourceId. Duplicate occurrences are kept as independent rows. content_sha256 is the unique content key; unique content hash counts are reported beside occurrence counts and are not added to them.'
    }
    ClassificationAccounting = [ordered]@{
        Identified = $classificationIdentified
        Probable = $classificationProbable
        UnknownNonGap = $classificationUnknown
        Gap = $classificationGap
        Total = ($classificationIdentified + $classificationProbable + $classificationUnknown + $classificationGap)
        Rule = 'classification=yes for identified or probable inventory rows; no for unknown non-gap rows; not_applicable for the 7,463 unreferenced gap rows. classification_status records the per-row value.'
    }
    NotApplicableReasonAccounting = [ordered]@{
        Column = 'not_applicable_reason'
        RowCount = ($naReasonPadding + $naReasonTail + $naReasonDsi + $naReasonSvn)
        AlignmentPaddingRows = $naReasonPadding
        RomTailRows = $naReasonTail
        DsiExtendedHeaderRows = $naReasonDsi
        SvnMetadataRows = $naReasonSvn
        AlignmentPaddingReason = $script:NotApplicableReasonAlignmentPadding
        RomTailReason = $script:NotApplicableReasonRomTail
        DsiExtendedHeaderReason = $script:NotApplicableReasonDsiExtendedHeader
        SvnMetadataReason = $script:NotApplicableReasonSvnMetadata
        Rule = 'not_applicable_reason is recorded on every row whose converted_export_common_format is not_applicable: the 7,463 unreferenced gap rows (7,461 erased-0xFF inter-file alignment padding rows, 1 erased-0xFF ROM tail row, 1 DSi extended-header platform metadata row) and the 265 unknown .svn version-control metadata rows. Every other row has an empty not_applicable_reason. Row counts, family and denominators are unchanged.'
        Source = $script:NotApplicableReasonSource + '; non-applicable proof 2026-12-25 (docs/workbench/non-applicable-proof-2026-12-25.tsv, tests/coverage/Invoke-DqixNonApplicableProof.ps1)'
    }
    RouteAccounting = [ordered]@{
        SpecializedViewerAllRows = $routeViewerAll
        GenericInspectorAllRows = $routeGenericAll
        NamedNoPanelAllRows = $routeNoPanelAll
        SpecializedViewerNonGapRows = $routeViewerNonGap
        GenericInspectorNonGapRows = $routeGenericNonGap
        NamedNoPanelNonGapRows = $routeNoPanelNonGap
        ViewerTargetsAllRows = ($routeViewerAll + $routeGenericAll)
        ViewerTargetsNonGapRows = ($routeViewerNonGap + $routeGenericNonGap)
        DistinctSpecializedViewerTargets = $specializedTargets.Count
        DistinctGenericInspectorTargets = $genericTargets.Count
        DistinctDestinationTargets = $routeTargets.Count
        PercentSpecializedViewerOfAllRows = Pct $routeViewerAll $script:ExpectedRows
        PercentSpecializedViewerOfNonGapRows = Pct $routeViewerNonGap $script:ExpectedNonGap
        PercentGenericInspectorOfAllRows = Pct $routeGenericAll $script:ExpectedRows
        PercentGenericInspectorOfNonGapRows = Pct $routeGenericNonGap $script:ExpectedNonGap
        PercentNoPanelOfAllRows = Pct $routeNoPanelAll $script:ExpectedRows
        PercentNoPanelOfNonGapRows = Pct $routeNoPanelNonGap $script:ExpectedNonGap
        Rule = 'Routing=yes for every row with a specialized viewer target, the Generic inspector target or a named no-panel reason. Specialized viewer and Generic inspector are counted separately and together form ViewerTargets (HasViewer=true). Routing is not viewer-open or preview proof.'
    }
    Capabilities = @($capabilities.ToArray())
    CapabilityDefinitions = $capabilityDefinitionsBlock
    ProofTypes = [ordered]@{
        BcfgNameTables = $bcfgNameTables
        PartialScopeBcfgNameTables = $scopedBcfgNameTables
        AddedDate = '2026-12-26'
        Columns = @('proof_reader_evidence','proof_visible_geometry','proof_material_binding','proof_animation_playback','proof_gui_opening')
        Rule = 'Proof types are recorded separately from the preview pass count. preview=yes still means the recorded manifest produced a preview artifact. A preview pass is not renamed or removed; it is not promoted either. The scoped manifest accepts pass scopes full_row, visible_geometry and partial; scope none is a refusal, never a pass, so 3 non-visible renders are now refused, the refreshed full probe refuses 7 blank PNG renders (6 flat colour, 1 all-transparent) as blank_png, and 13 texture-member rows are measured passes from the strict NCGR pairing rule. A visible_geometry scope pass records reader evidence no, visible geometry yes, material binding no, animation playback no and GUI opening not_verified. A partial scope pass records reader evidence partial and visible geometry no. A flat-shaded native NSBMD geometry render proves visible geometry only (texturing off, so material binding is no). A frame render of an animation is not animation playback. Headless proof and rendered images are not an actual GUI opening; gui opening stays not_verified because no per-row GUI manifest exists.'
        PreviewPassCounts = [ordered]@{
            PreviousYesAllRows = $previousPreviewYesAll
            PreviousYesNonGapRows = $previousPreviewYesNg
            CurrentYesAllRows = $newPreviewYesAll
            CurrentYesNonGapRows = $newPreviewYesNg
            Changed = ($previousPreviewYesAll -ne $newPreviewYesAll -or $previousPreviewYesNg -ne $newPreviewYesNg)
            ScopedCompletionManifest = [ordered]@{
                PreviousPass = 11721
                PreviousRefused = 1884
                CurrentPass = $scopedPassRows
                CurrentRefused = $scopedRefusedRows
                RevokedPasses = $scopedRevokedPassRows
                Note = 'Old and new totals are shown side by side: current pass 11,727 (previous scoped 11,721), refused 1,878 (previous scoped 1,884). The refreshed full probe refuses 7 blank PNG renders (6 flat colour, 1 all-transparent) and measures 13 texture-member conversions; the 3 non-visible renders stay refused.'
            }
            Note = 'Old and new preview pass counts are shown side by side. The scoped pass policy accepts scopes full_row, visible_geometry and partial; scope none is a refusal, never a pass. The 3 non-visible renders stay refused, the full probe refuses 7 blank PNG renders, and 13 texture-member conversions are measured, so preview=yes moves from 94,684 to 94,690.'
        }
        Definitions = [ordered]@{
            reader_evidence = 'yes when the recorded preview kind is a parsed reader/table/list proof; partial when it is a partial BCFG clip-name table (including scope partial); no when the preview is a bitmap/geometry render with no reader evidence, including every visible_geometry scope pass; not_measured when no preview pass is recorded; not_applicable for unreferenced gaps.'
            visible_geometry = 'yes when the recorded preview kind renders visible geometry or sprite pixels (native-nsbmd-geometry-render, native-nsbmd-geometry-visible-flat-render, sprite-render, collision-view-render, minimap-obg-render, nitro-cell-view-render, animation-frame-preview-render, nitro-cell-animation-render), and for visible_geometry passes excluding BCFG name tables; no for other preview kinds; not_measured when no preview pass is recorded; not_applicable for gaps.'
            material_binding = 'no for rendered geometry previews and for every scope visible_geometry pass because the manifest records no verified material binding (native NSBMD is flat-shaded with texturing off); not_verified for every other row because no per-row verified material-binding manifest exists; not_applicable for gaps.'
            animation_playback = 'no for animation frame preview kinds (animation-frame-preview-render, nitro-cell-animation-render) and for every scope visible_geometry pass, which record a still frame only and not playback; not_verified for every other row because no per-row animation-playback manifest exists; not_applicable for gaps.'
            gui_opening = 'not_verified for every non-gap row because no per-row actual GUI-open manifest exists; a headless panel selftest or a rendered bitmap is not a GUI opening; not_applicable for gaps.'
        }
        CountsAllRows = $proofCountsAllObj
        CountsNonGapRows = $proofCountsNgObj
        ByPreviewKind = @($proofKindRows.ToArray())
        EvidenceCommits = [ordered]@{
            Agent2Preview = $previewEvidenceCommit
            Agent2PreviewCompletion = $completionEvidenceCommit
            Agent2PreviewScoped = $previewScopedEvidenceCommit
            Agent2PreviewScopedManifestSHA256 = $previewScopedManifestHash
            Agent2PreviewScopedManifestCommitted = $previewScopedInRepo
            Rule = 'Each measured proof total names the manifest code_commit that supports it, or the manifest SHA-256 when the manifest is not committed yet. Read-only documentation rows and inventory rows have no code commit and are not counted as preview proof.'
        }
    }
    ConvertedExportCommonFormat = [ordered]@{
        Column = 'converted_export_common_format'
        SettledDate = '2026-12-23T04:50:00'
        ReconciledDate = '2026-12-28'
        ReconciledScope = 'texture-member rows only; all other families are unchanged'
        Definition = 'The converted export expectation is that the file type is exported instantly to a popular file format. For example, any MIDI sequence must export directly to a format that a separate, unrelated third-party MIDI editor can open. This concept applies to all filetypes. A row counts as converted-export capable only when the app writes a file a common third-party tool can open: images to PNG, models to glTF/GLB/OBJ, audio to WAV/MIDI, movies to MP4, tables and text to CSV/JSON/TXT. Raw-copy export of the stored bytes never counts. A rendered PNG of a table or a preview screenshot is not a converted export for a table or model row.'
        MeasuredRule = 'yes when the app writes a common-format file (images PNG; models glTF/GLB/OBJ; audio WAV/MIDI; movies MP4; tables and text CSV/JSON/TXT) and a per-row proof or app export path supports it; no when no qualifying exporter exists or the recorded export refuses; not_run when the app has an exporter in code but no per-row full run exists; not_applicable for gap rows with no source file. The converted_export column stays as recorded manifest evidence and is not this definition.'
        Values = @('yes','no','not_run','not_applicable')
        CountsAllRows = [ordered]@{ yes = [int]$commonCountAll[0]; no = [int]$commonCountAll[1]; not_run = [int]$commonCountAll[2]; not_applicable = [int]$commonCountAll[3]; sum = [int]($commonCountAll[0] + $commonCountAll[1] + $commonCountAll[2] + $commonCountAll[3]) }
        CountsNonGapRows = [ordered]@{ yes = [int]$commonCountNonGap[0]; no = [int]$commonCountNonGap[1]; not_run = [int]$commonCountNonGap[2]; not_applicable = [int]$commonCountNonGap[3]; sum = [int]($commonCountNonGap[0] + $commonCountNonGap[1] + $commonCountNonGap[2] + $commonCountNonGap[3]) }
        Package = [ordered]@{ Rows = [int]$commonPkgRows; PreviewYes = [int]$commonPkgPreviewYes; ConvertedExportYes = [int]$commonPkgYes; PreviewPassingWithoutConvertedExport = [int]$commonPkgPreviewWithoutExport }
        Families = $commonFamilySummary
        TextureMemberReconciliation = $memberReconciliation
        Measurement = @('docs/workbench/converted-export-measurement-2026-12-23.md','docs/workbench/converted-export-measurement-2026-12-23.csv','tests/coverage/Measure-DqixConvertedExport.ps1')
    }
    FamilySummary = @($familySummary.ToArray())
    Sources = @($sourceRecords.ToArray())
    ExpectedManifests = $expectedManifests
    ExternalAggregateEvidence = [ordered]@{
        Agent1RawAudit = [ordered]@{
            FamilyAggregatePath = 'docs/workbench/universal-access-raw-export-families-2026-12-17.csv'
            TotalRows = $rawAggRows
            ReadHashVerified = $rawAggReadHash
            ReadFailures = $rawAggReadFail
            SampleRows = $rawAggSampleRows
            SamplePass = $rawAggSamplePass
            SampleBytes = $rawAggSampleBytes
            TotalBytesStreamed = 547648458
            AppliedPerRow = $false
            ClaimBoundary = 'Agent 1 family aggregate read and hashed all 104,031 rows in memory with 0 failures; it remains aggregate-only and is not applied per row. Agent 1 full per-row raw-export manifest landed at docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv with 96,568 non-gap rows (all PASS, exported SHA-256 and exported bytes equal the inventory) and is applied per row in addition to the old receipt and 154 sample rows.'
            ByFamily = @($rawAggByFamily.ToArray())
        }
        NamedFamilyLevelPreview = [ordered]@{
            Families = @('texture','sprite','minimap','font','cell-animation','movie')
            Rows = 3428
            AppliedColumn = 'preview_family_run'
            NotAppliedColumn = 'preview'
            Note = 'Family-level aggregate evidence is stored in preview_family_run and is never counted as per-row preview. Per-row preview becomes yes only from a named per-row proof or the Agent 2 per-row preview manifest loaded at docs/workbench/manifests/agent2-preview-manifest.csv.'
        }
    }
    MissingEvidence = @(
        [ordered]@{ Capability = 'raw_export'; Status = 'complete per-row evidence for non-gap rows'; Detail = 'Agent 1 full per-row manifest at docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv is loaded and applied per row: 96,568 rows, all PASS, exported SHA-256 and exported bytes equal the inventory; pass is counted only when export_result is PASS and both values match. Old-exe receipt 101 rows and 154 sample rows are also included with overlaps counted once. The 7,463 unreferenced gap rows have no file to export.' },
        [ordered]@{ Capability = 'hash_verification'; Status = 'complete per-row evidence for non-gap rows'; Detail = 'Independent per-row hash verification covers workspace rows (7,521 WorkspaceCheck matched), receipt re-reads, Agent 1 154 sample rows and the Agent 1 full per-row raw-export manifest (96,568 non-gap rows). The 104,031-row in-memory read+hash family aggregate is recorded separately and not applied per row.' },
        [ordered]@{ Capability = 'metadata'; Status = 'sample only'; Detail = '13 rows from the old-exe acceptance receipt; no full-row metadata inspection manifest. Agent 1 audit reports 646 generic rows metadata-checked individually, but no per-row manifest file is committed.' },
        [ordered]@{ Capability = 'hex_inspection'; Status = 'sample only'; Detail = '11 rows from the old-exe acceptance receipt; no full-row hex inspection manifest. Agent 1 audit reports 646 generic rows hex-read individually, but no per-row manifest file is committed.' },
        [ordered]@{ Capability = 'preview'; Status = 'complete per-row manifest loaded'; Detail = 'Agent 2 per-row preview manifest at docs/workbench/manifests/agent2-preview-manifest.csv is loaded and applied per row: 104,031 rows, 82,963 pass, 21,068 named refusals. PASS rows count only when content_sha256 equals the inventory SHA-256, inventory_sha256 equals the pin, scope is full_row, visible_geometry or partial (scope none is a refusal, never a pass) and any supplied output_sha256 is a 64-hex hash. The 3 named headless panel proof rows are also included with overlaps counted once. Family-level full-family proof for 6 families / 3,428 rows stays in preview_family_run and is not applied to preview.' },
        [ordered]@{ Capability = 'converted_export'; Status = 'complete per-row manifest loaded'; Detail = 'Agent 2 per-row converted-export manifest at docs/workbench/manifests/agent2-converted-export-manifest.csv is loaded and applied per row: 104,031 rows, 83,579 pass, 20,452 named refusals. PASS rows count only when source_sha256 equals the inventory SHA-256, inventory_sha256 equals the pin, output_sha256 is a 64-hex SHA-256 and output_bytes is a non-negative integer. Existing per-row manifests (31,727 rows across 14 families) are still read and overlaps are counted once. Font 539 glyph entries have no ResourceId/MES-row join and family-level aggregates are not applied per row. Agent 2 partial outputs (BCFG clip lists, one audio sequence per archive, first sequence only) count only as recorded by its manifest; package, font, map and model-preview refusals stay named refusals.' },
        [ordered]@{ Capability = 'gui_verification'; Status = 'no per-row GUI evidence'; Detail = 'No per-row GUI acceptance manifest exists. Old-exe manual acceptance covers the Movies cycle only; manual and automated states stay separate.' },
        [ordered]@{ Capability = 'routing per-row manifest'; Status = 'derived from table'; Detail = 'The routing audit CSV is 56 family/format outcome rows (53 groups), not a 104,031-row outcome file. Per-row route values are derived by family/format join and the documented unknown/unknown split.' }
    )
    PerformanceMeasurements = [ordered]@{
        Source = 'docs/workbench/coverage-timings.csv (named load.* metrics) and old-exe All Files receipt load timing'
        CanonicalTimingsPath = 'docs/workbench/coverage-timings.csv'
        Measures = @($timingValues.ToArray())
        ReceiptLoad = [ordered]@{ WallMs = [int]$receipt.Load.WallMs; PageLoadMs = [int]$receipt.Load.PageLoadMs; UiTicks = [int]$receipt.Load.UiTicks; UiMaxGapMs = [double]$receipt.Load.UiMaxGapMs; Source = 'allfiles-acceptance-receipt.json old exe 915b7ac' }
        Gaps = @('load.model_preview_first_frame, load.texture_page and load.area_3d need a real window or a valid area path and are not measured.', 'load.startup.catalog_cache_build is only measured when the catalog cache is missing.', 'No separate wall time for the 646 generic-row disk exports; the all-row in-memory read+hash and 154 sample disk exports have measured timings.', 'No full-row preview timing exists for texture-member/data-table/package beyond the recorded family export totals.')
        Rule = 'Timing values are measurements, not coverage evidence. Every metric keeps its load.* name and names the measured source in the timings CSV.'
    }
    HistoricalComparison = [ordered]@{
        PreviousReport = [ordered]@{
            Date = '2026-12-17'
            Path = 'docs/workbench/coverage-ledger-summary-2026-12-17.json'
            LedgerPath = 'docs/workbench/coverage-ledger-2026-12-17.csv'
            LedgerSHA256 = 'f1ee54a6e7bee6b590aa08f6c0b8156b375271f5cd09e19397bd81b4610b7880'
            SchemaVersion = 1
            Capabilities = $previousCapabilities
        }
        ChangesInThisReport = @(
            'Schema version 2 keeps one record per occurrence with directive fields: discovery, source_bytes_resolved, classification, routing, metadata, hex_inspection, raw_export, raw_export_hash_match, hash_verification, preview, preview_family_run, converted_export, gui_verification, failure/failure_reason.',
            'classification is now an explicit per-row field from inventory IdentificationStatus (identified 34,650; probable 60,807; unknown non-gap 1,111; gap 7,463).',
            'preview is now per-row evidence only (3 named headless proof rows). Old family-level aggregate (6 families / 3,428 rows) is kept in preview_family_run and is not a per-row preview percentage.',
            'raw_export, raw_export_hash_match and hash_verification now include Agent 1 landed 154 per-row raw-export sample rows in addition to the old receipt 101 rows; overlaps counted once.',
            'Agent 1 full per-row raw-export manifest (docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv, 96,568 rows, all PASS) is now ingested with column mapping occurrence_id->resource_id, inventory_sha256->content_sha256, export_result->status, exported_sha256->output_sha256 and exported_bytes->output_bytes. A pass counts only when exported hash and bytes equal the inventory; any other row stays a refusal or failure.',
            'metadata and hex_inspection keep the sampled receipt evidence only; Agent 1 aggregate counts without per-row manifest rows are not applied.',
            'Named timing records are committed in docs/workbench/coverage-timings.csv for preparation, startup, inventory, routing, preview and export operations.',
            'Canonical output paths are stable: docs/workbench/coverage-ledger.csv, docs/workbench/coverage-ledger-summary.json and docs/workbench/coverage-ledger-summary.md.',
            'Stale earlier coverage reports (resource-coverage-summary.json, resource-coverage.csv, resource-coverage-by-family.csv, whole-rom-coverage report content, per-resource-capability and inventory-coverage-2026-12-15 bodies, viewer-coverage-audit body) were removed or replaced by superseded pointers.',
            'Agent 2 per-row preview manifest (docs/workbench/manifests/agent2-preview-manifest.csv, 104,031 rows, SHA-256 194daa23357e2f47d4c9da446ee10f4d352d229e18667fd657d05f99c80451f6) is now ingested with actual columns resource_id, content_sha256, status, reason, original_path, family, viewer_target, scope, preview_kind, output_count, output_sha256, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms. content_sha256 is checked against the inventory SHA-256 and inventory_sha256 against the inventory pin; preview=yes only when status is PASS, scope is full_row and any supplied output_sha256 is a 64-hex hash; 82,963 pass and 21,068 named refusals.',
            'Agent 2 per-row converted-export manifest (docs/workbench/manifests/agent2-converted-export-manifest.csv, 104,031 rows, SHA-256 f36fd1152f29209cff4e4646397ae3be6d0234475639d1eccdc70ae1dabafafd) is now ingested with actual columns resource_id, source_sha256, status, reason, original_path, family, export_kind, output_count, output_bytes, output_sha256, verification_mode, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms. source_sha256 is mapped to content_sha256 and checked against the inventory SHA-256; converted_export=yes only when status is PASS, output_sha256 is a 64-hex hash and output_bytes is a non-negative integer; 83,579 pass and 20,452 named refusals.',
            ('Added separate proof-type fields (2026-12-26): proof_reader_evidence, proof_visible_geometry, proof_material_binding, proof_animation_playback and proof_gui_opening in the ledger CSV and summary.ProofTypes. Present preview pass counts stay visible beside the old counts (94,690 yes non-gap, 1,878 no non-gap; previous committed 94,684 yes, 1,884 no): the scoped completion manifest pass scopes full_row, visible_geometry and partial are accepted and scope none is a refusal, never a pass; 8,662 supplement rows are 96 x 96 flat-shaded native NSBMD geometry renders with texturing off now marked scope visible_geometry (visible geometry yes, reader no, material binding no, animation playback no), the scoped BCFG clip-name tables record partial reader evidence and no visible geometry, 3 non-visible renders stay refused, the refreshed full probe refuses 7 blank PNG renders (6 flat colour, 1 all-transparent), and measures 13 texture-member conversions from the strict NCGR pairing rule. Completion manifest pass 11,727 (previous scoped 11,721), refused 1,878 (previous scoped 1,884). ' + $(if ($previewScopedInRepo) { 'Each proof total shows the manifest code_commit that supports it.' } else { 'Each proof total shows the manifest code_commit or the uncommitted manifest SHA-256 beside it.' })),
            'Both Agent 2 manifest SHA-256 values are recorded in summary.Sources; the verifier requires both manifests loaded at their canonical paths and checks those source hashes.',
            'Texture-member converted-export measure reconciled on 2026-12-27 (texture members only): the fresh single-row ExportConverted run on release dd89b9c gives 4,683 converted and 926 refused, against 4,820 converted and 789 refused in the 2026-12-23 manifest (374 old refusals now convert, 415 still refuse, 511 old PNG passes now refuse: 370 BNCL and 139 NCLR have no converted route and 2 BNSC rows fail strict tile fit). All-row converted_export_common_format yes/no 93,585/2,983 -> 93,448/3,120; applicable converted export 93,585/96,318 -> 93,448/96,318; all denominators are unchanged and every other family is unchanged.',
            'Texture-member converted-export measure refreshed on 2026-12-28 (texture members only): the fresh single-row ExportConverted and common-format run on work/agent2-consolidated-converted-export-2026-12-28 at 05005d2 gives 5,205 converted and 404 refused, against 4,683 converted and 926 refused in the 2026-12-27 manifest and 4,820 converted and 789 refused in the 2026-12-23 manifest. Against 2026-12-27, 522 refused rows now convert (509 BNCL/NCLR palette-swatch rows and 13 NCGR OBJ sprite-pairing rows), 404 still refuse in the same seven causes (no confirmed converted export route is now empty), 4,683 old passes still convert and 0 old passes regress. All-row converted_export_common_format yes/no 93,448/3,120 -> 93,970/2,598; applicable converted export 93,448/96,318 -> 93,970/96,318; all denominators are unchanged and every other family is unchanged.',
            'Added ledger column not_applicable_reason on the 7,463 unreferenced gap rows: 7,461 erased-0xFF inter-file alignment padding rows to a 512-byte file boundary, 1 erased-0xFF ROM tail row, and 1 DSi extended-header platform metadata row. Row counts, family and denominators are unchanged; non-gap rows have an empty not_applicable_reason.'
        )
    }
    ManualVsAutomated = [ordered]@{
        AutomatedEvidence = 'Old-exe All Files receipt 670/670 checks (exe 915b7ac); per-row converted-export manifests recorded 2026-12-16; Agent 1 2026-12-18 full per-row raw-export manifest and 2026-12-17 samples and family aggregate; clean-room headless runs are acceptance evidence outside this per-row ledger.'
        ManualEvidence = 'Per-row GUI status is not_verified for every row. No GUI screen was viewed for this baseline. Owner acceptance exists only for the old Movies cycle and is not per-row.'
        Rule = 'Manual and automated acceptance states stay separate. A synthetic test, a sample, a family-level probe or an automated headless proof is not a manual GUI pass.'
    }
    HandoffRequired = [ordered]@{
        Agent1 = @(
            'Agent 1 full per-row raw-export manifest landed at docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv with columns occurrence_id, source_path, family, format, layer, depth, parent_occurrence_id, duplicate_of, byte_size, inventory_sha256, exported_file_name, exported_bytes, exported_sha256, export_result, failure_reason, route_viewer. The generator reads it directly and maps occurrence_id->resource_id, inventory_sha256->content_sha256, export_result->status, exported_sha256->output_sha256 and exported_bytes->output_bytes. Keep this file unchanged; do not edit or copy it.',
            'Per-row route manifest for all 104,031 rows: schema_version, resource_id, content_sha256, original_path, family, format, route_outcome (viewer/generic-inspector/no-panel), route_target, reason, main_window_hosted (true/false/unknown), inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms.',
            'Per-row metadata and hex inspection manifest for every attempted row: resource_id, content_sha256, status, fields_shown or bytes_read, first64_sha256, reason, code_commit, run_id.',
            'Per-row viewer-open manifest for routed rows: resource_id, content_sha256, viewer_target, status (opens/refused/fail), reason, gui_or_headless, code_commit, run_id.'
        )
        Agent2 = @(
            'Per-row preview manifest landed at docs/workbench/manifests/agent2-preview-manifest.csv with columns resource_id, content_sha256, status, reason, original_path, family, viewer_target, scope, preview_kind, output_count, output_sha256, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms (104,031 rows: 82,963 pass, 21,068 refused). The generator reads it directly and requires status PASS, matching content_sha256/inventory_sha256 and full_row scope for a pass. Keep this file unchanged; do not edit or copy it.',
            'Per-row converted-export manifest landed at docs/workbench/manifests/agent2-converted-export-manifest.csv with columns resource_id, source_sha256, status, reason, original_path, family, export_kind, output_count, output_bytes, output_sha256, verification_mode, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms (104,031 rows: 83,579 pass, 20,452 refused). The generator maps source_sha256 to content_sha256 and requires status PASS plus valid output_sha256/output_bytes and matching source_sha256/inventory_sha256 for a pass. Keep this file unchanged; do not edit or copy it.',
            'If font glyph export, map rows, package converted export or model/movie/audio per-row preview evidence is to count per row, emit a join table from each output or member to inventory resource_id and content_sha256; otherwise those rows stay named refusals or not_measured in the per-row ledger.',
            'Preview and export refused rows must carry the exact reason string and status refused; skips and not-attempted rows must not be marked pass; sample runs must say scope=sample.'
        )
        Both = @(
            'Use the canonical inventory SHA-256 8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee and ResourceId + content_sha256 as the join key.',
            'Record code commit, exe SHA-256, workspace build and run id on every manifest; do not change the inventory schema.',
            'Do not add synthetic tests, samples or family-level probes as per-row yes; per-row evidence needs one record per attempted ResourceId. The ledger generator reads the fixed manifest paths first and fails on more than one matching candidate.'
        )
    }
}

# ---------------------------------------------------------------- human-readable summary

function Build-MarkdownSummary($S) {
    $sb = New-Object System.Text.StringBuilder
    function Add-Line([string]$Text) { [void]$sb.AppendLine($Text) }
    Add-Line ('# Canonical Resource Coverage Ledger - ' + $S.BaselineDate)
    Add-Line ''
    Add-Line 'Generated by `ci/Build-DqixCoverageLedger.ps1` from the pinned canonical inventory and recorded per-row evidence. Do not edit this file by hand; rerun the generator.'
    Add-Line ''
    Add-Line '## Canonical outputs'
    Add-Line ''
    Add-Line '| File | Role |'
    Add-Line '| --- | --- |'
    Add-Line ('| `' + $S.Ledger.Path + '` | One row per inventory occurrence, duplicate occurrences independent; schema version ' + $S.Ledger.SchemaVersion + '; ' + $S.Ledger.RowCount + ' data rows; ' + $S.Ledger.Bytes + ' bytes; SHA-256 `' + $S.Ledger.SHA256 + '`. |')
    Add-Line '| `docs/workbench/coverage-ledger-summary.json` | Machine-readable summary: definitions, denominators, counts, sources, expected manifests, timings and historical comparison. |'
    Add-Line '| `docs/workbench/coverage-ledger-summary.md` | This human-readable summary. |'
    Add-Line '| `docs/workbench/coverage-timings.csv` | Named `load.*` timing measurements with sources. |'
    Add-Line '| `docs/workbench/manifests/README.md` | Expected Agent 1 raw-export and Agent 2 preview/converted-export manifest paths and columns. |'
    Add-Line ''
    Add-Line '## Denominators'
    Add-Line ''
    Add-Line ('- All inventory occurrences: **' + $S.Denominators.AllOccurrences + '**. This is inventory accounting, not fully supported assets.')
    Add-Line ('- Non-gap occurrences: **' + $S.Denominators.NonGapOccurrences + '** (' + $S.Denominators.AllOccurrences + ' minus ' + $S.Denominators.GapOccurrences + ' `unreferenced` gap occurrences). Every non-gap percentage names this denominator.')
    Add-Line ('- Unique content hashes: **' + $S.Denominators.UniqueContentHashesAll + '** all rows, **' + $S.Denominators.UniqueContentHashesNonGap + '** non-gap. Duplicate occurrences are not added to unique content hashes.')
    Add-Line '- A capability with no per-row evidence for a case is `not_measured`; it is never `yes` or `pass`.'
    Add-Line ''
    Add-Line '## Coverage by directive field'
    Add-Line ''
    Add-Line '| Field | yes all / 104,031 | yes non-gap / 96,568 | % of all 104,031 | % of non-gap 96,568 | no non-gap | not_measured non-gap | not_applicable non-gap | not_verified non-gap | unique non-gap yes / 55,295 | % unique non-gap / 55,295 |'
    Add-Line '| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |'
    foreach ($c in $S.Capabilities) {
        Add-Line ('| `' + $c.Name + '` | ' + $c.YesAllRows + ' | ' + $c.YesNonGapRows + ' | ' + ('{0:F6}' -f $c.PercentYesOfAllRows) + '% | ' + ('{0:F6}' -f $c.PercentYesOfNonGapRows) + '% | ' + $c.NoNonGapRows + ' | ' + $c.NotMeasuredNonGapRows + ' | ' + $c.NotApplicableNonGapRows + ' | ' + $c.NotVerifiedNonGapRows + ' | ' + $c.UniqueContentHashesWithYesNonGap + ' | ' + ('{0:F6}' -f $c.PercentUniqueContentHashesWithYesNonGap) + '% |')
    }
    Add-Line ''
    Add-Line '`preview_family_run` is supplementary family-level aggregate evidence (six full-family preview runs, 3,428 rows). It is not a per-row preview manifest and is not counted in `preview`. `raw_export_hash_match` is the hash-match subset of `raw_export`; `hash_verification` also includes workspace and receipt hash checks.'
    Add-Line ''
    Add-Line '## Preview proof types (separate fields; preview pass counts shown old and new)'
    Add-Line ''
    Add-Line ('Preview pass counts side by side: previous ledger preview=yes ' + $S.ProofTypes.PreviewPassCounts.PreviousYesAllRows + ' all rows / ' + $S.ProofTypes.PreviewPassCounts.PreviousYesNonGapRows + ' non-gap; current ledger preview=yes ' + $S.ProofTypes.PreviewPassCounts.CurrentYesAllRows + ' all rows / ' + $S.ProofTypes.PreviewPassCounts.CurrentYesNonGapRows + ' non-gap; changed=' + $S.ProofTypes.PreviewPassCounts.Changed + '. Adding these proof fields does not widen the preview definition; the full probe refuses 7 blank PNG renders and measures 13 texture-member conversions, so preview=yes moves from 94,684 to 94,690.')
    Add-Line ''
    Add-Line ('Scoped completion manifest totals side by side: pass ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.CurrentPass + ' (old ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.PreviousPass + '), refused ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.CurrentRefused + ' (old ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.PreviousRefused + '); revoked passes ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.RevokedPasses + '. ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.Note)
    Add-Line ''
    Add-Line ('BCFG clip-name tables: ' + $S.ProofTypes.BcfgNameTables + ' preview passes, including ' + $S.ProofTypes.PartialScopeBcfgNameTables + ' with partial scope. These count as partial reader evidence and contribute zero visible geometry passes.')
    Add-Line ''
    Add-Line '| Proof field | yes | partial | no | not_measured | not_verified | not_applicable | Evidence commit |'
    Add-Line '| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |'
    $proofCommitLabel = ($S.ProofTypes.EvidenceCommits.Agent2Preview + ' (canonical preview manifest), ' + $S.ProofTypes.EvidenceCommits.Agent2PreviewCompletion + ' (preview completion supplement), ' + $S.ProofTypes.EvidenceCommits.Agent2PreviewScoped + $(if ($S.ExpectedManifests.Agent2PreviewScoped.ManifestCommitted) { ' (scoped completion manifest; recorded code_commit)' } else { ' (scoped completion manifest; uncommitted SHA-256)' }))
    foreach ($pf in @('reader_evidence','visible_geometry','material_binding','animation_playback','gui_opening')) {
        $cAll = $S.ProofTypes.CountsAllRows[$pf]
        Add-Line ('| `proof_' + $pf + '` | ' + $cAll.yes + ' | ' + $cAll.partial + ' | ' + $cAll.no + ' | ' + $cAll.not_measured + ' | ' + $cAll.not_verified + ' | ' + $cAll.not_applicable + ' | ' + $proofCommitLabel + ' |')
    }
    Add-Line ''
    Add-Line ('Rule: ' + $S.ProofTypes.Rule)
    Add-Line ''
    Add-Line '| Field | Definition |'
    Add-Line '| --- | --- |'
    foreach ($pf in @('reader_evidence','visible_geometry','material_binding','animation_playback','gui_opening')) {
        Add-Line ('| `proof_' + $pf + '` | ' + ([string]$S.ProofTypes.Definitions[$pf]).Replace('|', '/') + ' |')
    }
    Add-Line ''
    Add-Line '| Manifest | preview_kind | Proof class | Rows | Evidence commit |'
    Add-Line '| --- | --- | --- | ---: | --- |'
    foreach ($pk in $S.ProofTypes.ByPreviewKind) {
        Add-Line ('| `' + $pk.Manifest + '` | `' + $pk.Kind + '` | ' + $pk.ProofClass + ' | ' + $pk.Rows + ' | `' + $pk.EvidenceCommit + '` |')
    }
    Add-Line ''
    Add-Line '## Section 8 preview state and capability columns'
    Add-Line ''
    Add-Line ('Definitions document: `' + $S.CapabilityDefinitions.Document + '`.')
    Add-Line ''
    Add-Line ('Preview count rule: ' + $S.CapabilityDefinitions.PreviewState.CountRule)
    Add-Line ''
    Add-Line '| preview_state | all rows | non-gap rows |'
    Add-Line '| --- | ---: | ---: |'
    foreach ($st in $S.CapabilityDefinitions.PreviewState.CountsAllRows.Keys) {
        Add-Line ('| `' + $st + '` | ' + $S.CapabilityDefinitions.PreviewState.CountsAllRows[$st] + ' | ' + $S.CapabilityDefinitions.PreviewState.CountsNonGapRows[$st] + ' |')
    }
    Add-Line ''
    Add-Line '| Capability column | Unit | yes non-gap | Evidence rule | Pass rule |'
    Add-Line '| --- | --- | ---: | --- | --- |'
    foreach ($sc in $S.CapabilityDefinitions.Capabilities) {
        Add-Line ('| `' + $sc.Column + '` | ' + $sc.Unit + ' | ' + $sc.YesNonGapRows + ' | ' + ([string]$sc.EvidenceRule).Replace('|', '/') + ' | ' + ([string]$sc.PassRule).Replace('|', '/') + ' |')
    }
    Add-Line ''
    Add-Line '## Definitions'
    Add-Line ''
    Add-Line '| Field | Definition | Measured rule |'
    Add-Line '| --- | --- | --- |'
    foreach ($c in $S.Capabilities) {
        if ($c.Name -eq 'converted_export') {
            Add-Line ('| `' + $c.Name + '` | A recorded per-row converted export manifest wrote a verified output for the row. This column is manifest evidence only; it is not the common-format definition. A row counts as converted-export capable only when the app writes a file a common third-party tool can open (images to PNG, models to glTF/GLB/OBJ, audio to WAV/MIDI, movies to MP4, tables and text to CSV/JSON/TXT); see `converted_export_common_format`. Raw-copy export of the stored bytes never counts. | ' + ([string]$c.MeasuredRule).Replace('|', '/') + ' |')
            continue
        }
        Add-Line ('| `' + $c.Name + '` | ' + ([string]$c.Definition).Replace('|', '/') + ' | ' + ([string]$c.MeasuredRule).Replace('|', '/') + ' |')
    }
    Add-Line ('| `converted_export_common_format` | ' + ([string]$S.ConvertedExportCommonFormat.Definition).Replace('|', '/') + ' | ' + ([string]$S.ConvertedExportCommonFormat.MeasuredRule).Replace('|', '/') + ' |')
    Add-Line ('| `not_applicable_reason` | The proven reason the row is not applicable: 7,463 unreferenced ROM gaps with no source file or viewer, plus 265 unknown rows under Subversion `.svn` metadata paths. Empty for every other row. | Recorded on the 7,463 `unreferenced` gap rows (7,461 erased-0xFF inter-file alignment padding, 1 erased-0xFF ROM tail, 1 DSi extended-header platform metadata) and the 265 `.svn` version-control metadata rows. Row counts, family and denominators are unchanged. |')
    Add-Line ''
    Add-Line '## Duplicate, gap and classification accounting'
    Add-Line ''
    Add-Line ('- Occurrences: ' + $S.DuplicateAccounting.OccurrencesTotal + '; non-gap: ' + $S.DuplicateAccounting.NonGapOccurrences + '; gap: ' + $S.DuplicateAccounting.GapOccurrences + '.')
    Add-Line ('- Unique content hashes all rows: ' + $S.DuplicateAccounting.UniqueContentHashesAll + '; non-gap: ' + $S.DuplicateAccounting.UniqueContentHashesNonGap + '.')
    Add-Line ('- Duplicate occurrences (`duplicate_of` non-empty): ' + $S.DuplicateAccounting.DuplicateOccurrences + '; duplicate groups: ' + $S.DuplicateAccounting.DuplicateGroups + '; occurrences in duplicate groups: ' + $S.DuplicateAccounting.OccurrencesInDuplicateGroups + '.')
    Add-Line ('- Classification: identified ' + $S.ClassificationAccounting.Identified + '; probable ' + $S.ClassificationAccounting.Probable + '; unknown non-gap ' + $S.ClassificationAccounting.UnknownNonGap + '; gap ' + $S.ClassificationAccounting.Gap + '; total ' + $S.ClassificationAccounting.Total + '.')
    Add-Line ('- Not-applicable gap reasons (`not_applicable_reason`); row counts and denominators unchanged:')
    Add-Line ('  - `' + $S.NotApplicableReasonAccounting.AlignmentPaddingReason + '`: ' + $S.NotApplicableReasonAccounting.AlignmentPaddingRows + ' rows.')
    Add-Line ('  - `' + $S.NotApplicableReasonAccounting.RomTailReason + '`: ' + $S.NotApplicableReasonAccounting.RomTailRows + ' row (`gap:0x0F5F7C3C`).')
    Add-Line ('  - `' + $S.NotApplicableReasonAccounting.DsiExtendedHeaderReason + '`: ' + $S.NotApplicableReasonAccounting.DsiExtendedHeaderRows + ' row (`gap:0x00000200`).')
    Add-Line ('  - `' + $S.NotApplicableReasonAccounting.SvnMetadataReason + '`: ' + $S.NotApplicableReasonAccounting.SvnMetadataRows + ' rows.')
    Add-Line ''
    Add-Line '## Route accounting'
    Add-Line ''
    Add-Line ('- Specialized viewer rows: ' + $S.RouteAccounting.SpecializedViewerAllRows + ' all rows, ' + $S.RouteAccounting.SpecializedViewerNonGapRows + ' non-gap (' + ('{0:F6}' -f $S.RouteAccounting.PercentSpecializedViewerOfNonGapRows) + '% of 96,568).')
    Add-Line ('- Generic inspector rows: ' + $S.RouteAccounting.GenericInspectorAllRows + ' all rows, ' + $S.RouteAccounting.GenericInspectorNonGapRows + ' non-gap (' + ('{0:F6}' -f $S.RouteAccounting.PercentGenericInspectorOfNonGapRows) + '% of 96,568).')
    Add-Line ('- Viewer targets together: ' + $S.RouteAccounting.ViewerTargetsAllRows + ' all rows, ' + $S.RouteAccounting.ViewerTargetsNonGapRows + ' non-gap.')
    Add-Line ('- Named no-panel rows: ' + $S.RouteAccounting.NamedNoPanelAllRows + ' all rows, all unreferenced gaps; ' + $S.RouteAccounting.NamedNoPanelNonGapRows + ' non-gap.')
    Add-Line ('- Distinct destination targets: ' + $S.RouteAccounting.DistinctSpecializedViewerTargets + ' specialized viewer + ' + $S.RouteAccounting.DistinctGenericInspectorTargets + ' Generic inspector = ' + $S.RouteAccounting.DistinctDestinationTargets + '.')
    Add-Line ''
    Add-Line '## Family summary'
    Add-Line ''
    Add-Line '| Family | Rows | Non-gap | Unique hashes non-gap | Viewer | Generic | No-panel | raw_export yes | hash_verification yes | converted_export yes | preview yes | failure yes | converted_export_common_format yes |'
    Add-Line '| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |'
    foreach ($f in $S.FamilySummary) {
        $cfam = $S.ConvertedExportCommonFormat.Families[$f.Family]
        Add-Line ('| ' + $f.Family + ' | ' + $f.Rows + ' | ' + $f.NonGapRows + ' | ' + $f.UniqueContentHashesNonGap + ' | ' + $f.RouteViewerRows + ' | ' + $f.RouteGenericInspectorRows + ' | ' + $f.RouteNoPanelRows + ' | ' + $f.YesNonGapRows['raw_export'] + ' | ' + $f.YesNonGapRows['hash_verification'] + ' | ' + $f.YesNonGapRows['converted_export'] + ' | ' + $f.YesNonGapRows['preview'] + ' | ' + $f.YesNonGapRows['failure'] + ' | ' + $cfam.Yes + ' |')
    }
    Add-Line ''
    Add-Line '## Converted export in a common file format (Jay definition, 2026-12-23)'
    Add-Line ''
    Add-Line ([string]$S.ConvertedExportCommonFormat.Definition)
    Add-Line ''
    Add-Line ('| `converted_export_common_format` | Rows |')
    Add-Line '| --- | ---: |'
    Add-Line ('| yes | ' + $S.ConvertedExportCommonFormat.CountsAllRows.yes + ' |')
    Add-Line ('| no | ' + $S.ConvertedExportCommonFormat.CountsAllRows.no + ' |')
    Add-Line ('| not_run | ' + $S.ConvertedExportCommonFormat.CountsAllRows.not_run + ' |')
    Add-Line ('| not_applicable | ' + $S.ConvertedExportCommonFormat.CountsAllRows.not_applicable + ' |')
    Add-Line ('| sum | ' + $S.ConvertedExportCommonFormat.CountsAllRows.sum + ' |')
    Add-Line ''
    Add-Line ('The ' + $S.NotApplicableReasonAccounting.RowCount + ' `not_applicable` rows show their proven reason in the `not_applicable_reason` ledger column:')
    Add-Line ''
    Add-Line '| not_applicable_reason | Rows |'
    Add-Line '| --- | ---: |'
    Add-Line ('| ' + $S.NotApplicableReasonAccounting.AlignmentPaddingReason + ' | ' + $S.NotApplicableReasonAccounting.AlignmentPaddingRows + ' |')
    Add-Line ('| ' + $S.NotApplicableReasonAccounting.RomTailReason + ' | ' + $S.NotApplicableReasonAccounting.RomTailRows + ' |')
    Add-Line ('| ' + $S.NotApplicableReasonAccounting.DsiExtendedHeaderReason + ' | ' + $S.NotApplicableReasonAccounting.DsiExtendedHeaderRows + ' |')
    Add-Line ('| ' + $S.NotApplicableReasonAccounting.SvnMetadataReason + ' | ' + $S.NotApplicableReasonAccounting.SvnMetadataRows + ' |')
    Add-Line ''
    Add-Line '| Family | Rows | Preview yes | Target format | Converted export exists today | yes | no | not_run | not_applicable |'
    Add-Line '| --- | ---: | ---: | --- | --- | ---: | ---: | ---: | ---: |'
    foreach ($fs in $S.FamilySummary) {
        $cfam = $S.ConvertedExportCommonFormat.Families[$fs.Family]
        Add-Line ('| ' + $fs.Family + ' | ' + $fs.Rows + ' | ' + $cfam.PreviewYes + ' | ' + [string]$cfam.TargetFormat + ' | ' + [string]$cfam.ExistsToday + ' | ' + $cfam.Yes + ' | ' + $cfam.No + ' | ' + $cfam.NotRun + ' | ' + $cfam.NotApplicable + ' |')
    }
    Add-Line ''
    Add-Line ('- Package rows: ' + $S.ConvertedExportCommonFormat.Package.Rows + ' ledger rows, ' + $S.ConvertedExportCommonFormat.Package.PreviewYes + ' passed preview. Package rows with a converted export in a common file format: ' + $S.ConvertedExportCommonFormat.Package.ConvertedExportYes + ' of ' + $S.ConvertedExportCommonFormat.Package.Rows + ' total rows (' + $S.ConvertedExportCommonFormat.Package.ConvertedExportYes + ' pass; ' + ($S.ConvertedExportCommonFormat.Package.Rows - $S.ConvertedExportCommonFormat.Package.ConvertedExportYes) + ' zero-member GPC2 rows refused by name; ' + $S.ConvertedExportCommonFormat.Package.PreviewPassingWithoutConvertedExport + ' preview-passing rows without a converted export). Package ZIP export writes member files plus manifest.json; raw package copy stays separate.')
    $noCommonYet = @()
    foreach ($f in $S.FamilySummary) {
        if ($f.Family -eq 'unreferenced') { continue }
        if ([int]$S.ConvertedExportCommonFormat.Families[$f.Family].Yes -eq 0) { $noCommonYet += ('`' + $f.Family + '`') }
    }
    Add-Line ('- Families with no converted export yet: ' + ($noCommonYet -join ', ') + '. `map` and `font` are measured per row by the 2026-12-23 coverage-completion proof; remaining zero-export families keep their recorded named refusals; `unreferenced` gaps are `not_applicable`.')
    Add-Line '- Full per-family measurement: docs/workbench/converted-export-measurement-2026-12-23.md and .csv (tests/coverage/Measure-DqixConvertedExport.ps1).'
    Add-Line ''
    Add-Line '### Texture-member converted-export reconciliation (texture members only, 2026-12-28)'
    Add-Line ''
    $tmr = $S.ConvertedExportCommonFormat.TextureMemberReconciliation
    $nfmt = { param($n) ([int]$n).ToString('N0', [System.Globalization.CultureInfo]::InvariantCulture) }
    Add-Line ('This reconciliation covers texture members only (' + (& $nfmt $tmr.Rows) + ' rows); every other family''s rows are unchanged. It replaces the 2026-12-27 texture-member manifest numbers with the fresh single-row `ExportConverted` and common-format run on `work/agent2-consolidated-converted-export-2026-12-28` at `05005d2` (Agent 2 consolidated converted export 2026-12-28), and compares separately against the 2026-12-27 converted manifest and the 2026-12-23 common-format manifest.')
    Add-Line ''
    Add-Line ('- Texture-member converted / refused: **' + (& $nfmt $tmr.FreshConverted) + ' / ' + (& $nfmt $tmr.FreshRefused) + '** fresh, against **' + (& $nfmt $tmr.PreviousConverted) + ' / ' + (& $nfmt $tmr.PreviousRefused) + '** in the 2026-12-27 manifest and **' + (& $nfmt $tmr.OldConverted) + ' / ' + (& $nfmt $tmr.OldRefused) + '** in the 2026-12-23 manifest. These totals equal Agent 2 consolidated export report totals (5,205 / 404).')
    Add-Line ('- Against 2026-12-27: ' + $tmr.PreviousRefusedNowConverted + ' refused rows now convert (' + $tmr.PreviousGroups[7].FreshConverted + ' BNCL/NCLR no-route rows and ' + $tmr.PreviousGroups[4].FreshConverted + ' NCGR OBJ sprite-pairing rows), ' + $tmr.PreviousRefusedStillRefused + ' still refuse, ' + $tmr.PreviousPassNowRefused + ' old passes regress, and ' + $tmr.PreviousPassStillConverted + ' old passes still convert.')
    Add-Line ('- Against 2026-12-23: ' + $tmr.OldRefusedNowConverted + ' of ' + $tmr.OldRefused + ' old refusals now convert and ' + $tmr.OldRefusedStillRefused + ' still refuse; the other ' + $tmr.OldPassNowRefused + ' fresh refusals were old PNG passes (BNSC rows that fail strict tile-fit pairing).')
    Add-Line ''
    Add-Line '| Old 2026-12-23 refusal group | Old rows | Fresh converted | Fresh refused | Fresh refusal causes |'
    Add-Line '| --- | ---: | ---: | ---: | --- |'
    foreach ($og in $tmr.OldGroups) { Add-Line ('| ' + $og.Group + ' | ' + $og.OldRows + ' | ' + $og.FreshConverted + ' | ' + $og.FreshRefused + ' | ' + $og.Causes + ' |') }
    Add-Line ('| **Total** | **' + $tmr.OldRefused + '** | **' + $tmr.OldRefusedNowConverted + '** | **' + $tmr.OldRefusedStillRefused + '** | |')
    Add-Line ''
    Add-Line ('All ' + (& $nfmt $tmr.FreshRefused) + ' fresh refusals by cause, as recorded in the ledger `failure_reason`:')
    Add-Line ''
    Add-Line '| Fresh refusal cause | Format | Rows | 2026-12-27 source |'
    Add-Line '| --- | --- | ---: | --- |'
    foreach ($fr in $tmr.FreshRefusals) { Add-Line ('| ' + $fr.Cause + ' | ' + $fr.Format + ' | ' + $fr.Rows + ' | ' + $fr.PreviousSource + ' |') }
    Add-Line ('| **Total** | | **' + (& $nfmt $tmr.FreshRefused) + '** | 2026-12-27 refusals still refused ' + $tmr.PreviousRefusedStillRefused + ' |')
    Add-Line ''
    Add-Line '| 2026-12-27 refusal cause | 2026-12-27 rows | Fresh converted | Fresh refused |'
    Add-Line '| --- | ---: | ---: | ---: |'
    foreach ($pg in $tmr.PreviousGroups) { Add-Line ('| ' + $pg.Group + ' | ' + $pg.PreviousRows + ' | ' + $pg.FreshConverted + ' | ' + $pg.FreshRefused + ' |') }
    Add-Line ('| **Total** | **' + $tmr.PreviousRefused + '** | **' + $tmr.PreviousRefusedNowConverted + '** | **' + $tmr.PreviousRefusedStillRefused + '** |')
    Add-Line ''
    Add-Line ('- Common-format manifest (regenerated 2026-12-28 from the same consolidated service): **' + (& $nfmt $tmr.CommonFormat.Converted) + ' / ' + (& $nfmt $tmr.CommonFormat.Refused) + '** pass/refused; pass rows split **' + (& $nfmt $tmr.CommonFormat.CsvPass) + ' CSV** (BCFG clip lists) + **' + (& $nfmt $tmr.CommonFormat.PngPass) + ' PNG** (image members) + **' + $tmr.CommonFormat.CsvPngPass + ' CSV+PNG**; pass/refused set and causes agree row by row with the converted-export manifest.')
    Add-Line ('- Empty causes: ' + ($(if (@($tmr.EmptyCauses).Count -gt 0) { $tmr.EmptyCauses -join '; ' } else { 'none' })) + '. New causes: ' + ($(if (@($tmr.NewCauses).Count -gt 0) { $tmr.NewCauses -join '; ' } else { 'none' })) + '.')
    Add-Line ''
    Add-Line ('Why the numbers differ: ' + $tmr.WhyDifferent)
    Add-Line ''
    $oldCommonYes = [int]$S.ConvertedExportCommonFormat.CountsAllRows.yes + ([int]$tmr.OldConverted - [int]$tmr.FreshConverted)
    $oldCommonNo = [int]$S.ConvertedExportCommonFormat.CountsAllRows.no - ([int]$tmr.OldConverted - [int]$tmr.FreshConverted)
    $applicableDenom = [int]$S.Denominators.NonGapOccurrences - 250
    Add-Line ('Denominators are unchanged: **' + (& $nfmt $S.Denominators.AllOccurrences) + '** inventory occurrences, **' + (& $nfmt $S.Denominators.NonGapOccurrences) + '** historical non-gap occurrences, **' + (& $nfmt $applicableDenom) + '** applicable assets after 250 payload-free placeholders and ' + (& $nfmt $S.Denominators.GapOccurrences) + ' proved ranges leave the applicable counts, and **' + (& $nfmt $tmr.Rows) + '** texture-member occurrences. Only texture-member rows of the converted-export measure changed: all-row common-format yes/no moved ' + (& $nfmt $oldCommonYes) + '/' + (& $nfmt $oldCommonNo) + ' -> ' + (& $nfmt $S.ConvertedExportCommonFormat.CountsAllRows.yes) + '/' + (& $nfmt $S.ConvertedExportCommonFormat.CountsAllRows.no) + ', and applicable converted export moved ' + (& $nfmt $oldCommonYes) + '/' + (& $nfmt $applicableDenom) + ' -> ' + (& $nfmt $S.ConvertedExportCommonFormat.CountsAllRows.yes) + '/' + (& $nfmt $applicableDenom) + '. Every other family is unchanged.')
    Add-Line ''
    Add-Line '## Evidence manifests and aggregate evidence'
    Add-Line ''
    Add-Line ('Agent 1 raw-export manifest: loaded at `' + $S.ExpectedManifests.Agent1RawExport.LoadedPath + '` (status: ' + $S.ExpectedManifests.Agent1RawExport.Status + ').')
    Add-Line ('Agent 2 preview manifest: loaded at `' + $S.ExpectedManifests.Agent2Preview.LoadedPath + '` (status: ' + $S.ExpectedManifests.Agent2Preview.Status + '); 104,031 rows, 82,963 pass, 21,068 named refusals; pass requires content_sha256 equal to the inventory SHA-256, scope full_row, visible_geometry or partial (scope none refused) and a valid output_sha256 when present.')
    Add-Line ('Agent 2 preview completion supplement: loaded at `' + $S.ExpectedManifests.Agent2PreviewCompletion.LoadedPath + '` (status: ' + $S.ExpectedManifests.Agent2PreviewCompletion.Status + '); 13,605 rows originally preview=no, with recorded pass outputs, named refusal reasons and the full-probe fields (pixel_state, preview_state, unit fields); 7 blank PNG renders are refused and 13 texture-member rows are measured passes.')
    Add-Line ('Agent 2 scoped preview completion manifest: loaded at `' + $S.ExpectedManifests.Agent2PreviewScoped.LoadedPath + '` (status: ' + $S.ExpectedManifests.Agent2PreviewScoped.Status + ', committed=' + $S.ExpectedManifests.Agent2PreviewScoped.ManifestCommitted + '); 13,605 rows with explicit pass scope; pass scopes full_row, visible_geometry and partial accepted, scope none refused. Pass ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.CurrentPass + ' (old ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.PreviousPass + '), refused ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.CurrentRefused + ' (old ' + $S.ProofTypes.PreviewPassCounts.ScopedCompletionManifest.PreviousRefused + '). Evidence value: ' + $S.ExpectedManifests.Agent2PreviewScoped.EvidenceCommit + $(if ($S.ExpectedManifests.Agent2PreviewScoped.ManifestCommitted) { ' (recorded code_commit; manifest committed at ' + $S.ExpectedManifests.Agent2PreviewScoped.LoadedPath + ').' } else { ' (manifest SHA-256 while uncommitted).' }))
    Add-Line ('Agent 2 converted-export manifest: loaded at `' + $S.ExpectedManifests.Agent2ConvertedExport.LoadedPath + '` (status: ' + $S.ExpectedManifests.Agent2ConvertedExport.Status + '); 104,031 rows, 83,579 pass, 20,452 named refusals; pass requires source_sha256 equal to the inventory SHA-256 and valid output_sha256/output_bytes.')
    Add-Line ''
    Add-Line ('Agent 1 family aggregate recorded 104,031 rows read and SHA-256 matched in memory (' + $S.ExternalAggregateEvidence.Agent1RawAudit.ReadFailures + ' failures), 154/154 strata disk samples and 16,616,117 sample bytes. It has no per-occurrence rows and is not applied to the per-row ledger. Per-row disk raw-export evidence is the Agent 1 full manifest (96,568 non-gap rows, all PASS), the 154-row sample CSV and the old-exe receipt.')
    Add-Line ''
    Add-Line '## Performance measurements (named metrics)'
    Add-Line ''
    Add-Line '| Metric | Value (ms) | Status | Measured | Source / note |'
    Add-Line '| --- | ---: | --- | --- | --- |'
    foreach ($m in $S.PerformanceMeasurements.Measures) {
        $v = if ($null -eq $m.ValueMs) { '' } else { [string]$m.ValueMs }
        Add-Line ('| `' + $m.Metric + '` | ' + $v + ' | ' + $m.Status + ' | ' + $m.MeasuredAt + ' | ' + ([string]$m.Note).Replace('|', '/') + ' (' + $m.Source + ') |')
    }
    Add-Line ''
    Add-Line ('Old-exe All Files receipt load: WallMs ' + $S.PerformanceMeasurements.ReceiptLoad.WallMs + ', PageLoadMs ' + $S.PerformanceMeasurements.ReceiptLoad.PageLoadMs + ', UiTicks ' + $S.PerformanceMeasurements.ReceiptLoad.UiTicks + ', UiMaxGapMs ' + $S.PerformanceMeasurements.ReceiptLoad.UiMaxGapMs + '.')
    Add-Line ''
    Add-Line '## Historical comparison with the previous report (2026-12-17 schema 1)'
    Add-Line ''
    Add-Line '| Previous capability | yes all rows | yes non-gap rows | Current field or mapping | Current yes all | Current yes non-gap |'
    Add-Line '| --- | ---: | ---: | --- | ---: | ---: |'
    $capMap = @{}
    foreach ($c in $S.Capabilities) { $capMap[$c.Name] = $c }
    $prevRows = @(
        @('inventory_accounted', 'discovery'),
        @('source_bytes_resolved', 'source_bytes_resolved'),
        @('source_hash_verified', 'hash_verification'),
        @('route_assigned', 'routing'),
        @('metadata_inspection', 'metadata'),
        @('hex_inspection', 'hex_inspection'),
        @('raw_export_succeeds', 'raw_export'),
        @('raw_export_hash_match', 'raw_export_hash_match'),
        @('specialized_preview_succeeds', 'preview + preview_family_run (method changed: per-row preview separated)'),
        @('converted_export_succeeds', 'converted_export'),
        @('named_refusal_present', 'failure'),
        @('gui_verification_status', 'gui_verification')
    )
    foreach ($pr in $prevRows) {
        $pname = $pr[0]; $cname = $pr[1]
        $pv = $S.HistoricalComparison.PreviousReport.Capabilities[$pname]
        $curAll = ''; $curNg = ''
        if ($capMap.ContainsKey($cname)) { $curAll = [string]$capMap[$cname].YesAllRows; $curNg = [string]$capMap[$cname].YesNonGapRows }
        Add-Line ('| `' + $pname + '` | ' + $pv.YesAll + ' | ' + $pv.YesNonGap + ' | ' + $cname + ' | ' + $curAll + ' | ' + $curNg + ' |')
    }
    Add-Line '| `viewer_opens` | 13 | 13 | no separate field in schema 2; per-row preview proof is in `preview` and viewer evidence is listed in HandoffRequired | | |'
    Add-Line ''
    Add-Line 'Changes in this report:'
    Add-Line ''
    foreach ($ch in $S.HistoricalComparison.ChangesInThisReport) { Add-Line ('- ' + $ch) }
    Add-Line ''
    Add-Line '## Limits and missing evidence'
    Add-Line ''
    foreach ($mi in $S.MissingEvidence) { Add-Line ('- `' + $mi.Capability + '` (' + $mi.Status + '): ' + $mi.Detail) }
    Add-Line ''
    Add-Line '## Sources'
    Add-Line ''
    Add-Line '| Source | Role | Rows | Joined | Evidence commit | SHA-256 | Note |'
    Add-Line '| --- | --- | ---: | ---: | --- | --- | --- |'
    foreach ($src in $S.Sources) {
        $rowsVal = if ($null -eq $src.Rows) { '' } else { [string]$src.Rows }
        $joinedVal = if ($null -eq $src.JoinedRows) { '' } else { [string]$src.JoinedRows }
        $commitVal = if ($src.Contains('EvidenceCommit') -and -not [string]::IsNullOrWhiteSpace([string]$src.EvidenceCommit)) { '`' + [string]$src.EvidenceCommit + '`' } else { '' }
        Add-Line ('| `' + $src.Path + '` | ' + $src.Role + ' | ' + $rowsVal + ' | ' + $joinedVal + ' | ' + $commitVal + ' | `' + $src.SHA256 + '` | ' + ([string]$src.Note).Replace('|', '/') + ' |')
    }
    Add-Line ''
    Add-Line '## Reproduce'
    Add-Line ''
    Add-Line '```powershell'
    Add-Line 'powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Build-DqixCoverageLedger.ps1'
    Add-Line 'powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1'
    Add-Line '```'
    Add-Line ''
    Add-Line 'In CI the verifier runs without the external inventory, recomputes every count and percentage from the committed 104,031-row ledger CSV, and writes the CI coverage artifact directory.'
    Add-Line ''
    return $sb.ToString()
}

$markdownText = Build-MarkdownSummary $summaryObject
$mdFolder = Split-Path -Parent ([IO.Path]::GetFullPath($SummaryMarkdownPath))
if (!(Test-Path -LiteralPath $mdFolder)) { [void][IO.Directory]::CreateDirectory($mdFolder) }
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText($SummaryMarkdownPath, $markdownText, $utf8NoBom)
$mdHash = Get-Sha256 $SummaryMarkdownPath
$mdBytes = (Get-Item -LiteralPath $SummaryMarkdownPath).Length

# Insert the Markdown summary block after Ledger so it is part of the JSON manifest.
$finalSummary = [ordered]@{}
foreach ($key in $summaryObject.Keys) {
    $finalSummary[$key] = $summaryObject[$key]
    if ($key -eq 'Ledger') {
        $finalSummary['SummaryMarkdown'] = [ordered]@{
            Path = $mdRel
            Bytes = $mdBytes
            SHA256 = $mdHash
            Generator = 'ci/Build-DqixCoverageLedger.ps1'
        }
    }
}

$summaryFolder = Split-Path -Parent ([IO.Path]::GetFullPath($SummaryPath))
if (!(Test-Path -LiteralPath $summaryFolder)) { [void][IO.Directory]::CreateDirectory($summaryFolder) }
$summaryJson = $finalSummary | ConvertTo-Json -Depth 12
[IO.File]::WriteAllText($SummaryPath, $summaryJson + "`r`n", $utf8NoBom)

. (Join-Path $PSScriptRoot 'DqixCoverageClassification.ps1')
$null = Publish-DqixCoverageClassification $LedgerPath $SummaryPath $SummaryMarkdownPath $RepoRoot
$ledgerHash = Get-Sha256 $LedgerPath
$ledgerBytes = (Get-Item -LiteralPath $LedgerPath).Length
$mdHash = Get-Sha256 $SummaryMarkdownPath
$elapsed = [int64]((Get-Date) - $script:StartedAt).TotalMilliseconds
Write-Host ('PASS coverage ledger rows=' + $rowsWritten + ' non_gap=' + $nonGapWritten + ' ledger_bytes=' + $ledgerBytes + ' ledger_sha256=' + $ledgerHash)
Write-Host ('PASS summary_json=' + $SummaryPath + ' summary_markdown=' + $SummaryMarkdownPath + ' markdown_sha256=' + $mdHash)
Write-Host ('PASS duplicate accounting occurrences=' + $rowsWritten + ' unique_hashes=' + $allHashes.Count + ' duplicate_occurrences=' + ($rowsWritten - $allHashes.Count) + ' duplicate_groups=' + $duplicateGroups)
Write-Host ('PASS route accounting specialized_viewer=' + $routeViewerAll + ' generic_inspector=' + $routeGenericAll + ' no_panel=' + $routeNoPanelAll + ' non_gap_specialized_viewer=' + $routeViewerNonGap + ' non_gap_generic_inspector=' + $routeGenericNonGap + ' non_gap_no_panel=' + $routeNoPanelNonGap + ' targets=' + $routeTargets.Count)
Write-Host ('PASS classification identified=' + $classificationIdentified + ' probable=' + $classificationProbable + ' unknown_nongap=' + $classificationUnknown + ' gap=' + $classificationGap)
foreach ($cap in $capabilities) {
    Write-Host ('CAP ' + $cap.Name + ' yes_nongap=' + $cap.YesNonGapRows + ' / ' + $script:ExpectedNonGap + ' = ' + $cap.PercentYesOfNonGapRows + '% (all rows ' + $cap.YesAllRows + ' / ' + $script:ExpectedRows + ' = ' + $cap.PercentYesOfAllRows + '%)')
}
Write-Host ('PASS coverage ledger build elapsed_ms=' + $elapsed)

} finally {
    Exit-DqixExclusive -Lease $coverageLock
}
