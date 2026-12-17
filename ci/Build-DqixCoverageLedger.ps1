<# .SYNOPSIS
Builds the canonical per-resource coverage ledger and its machine-readable summary.

.DESCRIPTION
Reads the canonical 104,031-row universal inventory (pinned SHA-256) and the
existing per-row and family-level evidence in the repository and under the
acceptance evidence root. Writes one CSV row per inventory occurrence and one
summary JSON with explicit definitions, denominators, duplicate accounting and
source hashes. A capability with no evidence for a row is written as
`not_measured`; it is never written as `yes` or `pass`.

The script does not change the inventory schema or any product code, does not
open a viewer and does not write into a prepared workspace. It only reads the
sources it names in the summary.

.PARAMETER InventoryPath
The canonical universal-inventory.json. Default points to the accepted
reconciliation copy with SHA-256 8710c8d0...

.PARAMETER EvidenceRoot
Acceptance evidence root that holds the old-exe All Files receipt and the
accepted workspace TEXTURE_2D/files.csv join table.

.PARAMETER RepoRoot
Repository root. Defaults to the parent of this script's folder.

.PARAMETER LedgerPath
Output ledger CSV. Defaults to docs/workbench/coverage-ledger-2026-12-17.csv.

.PARAMETER SummaryPath
Output summary JSON. Defaults to docs/workbench/coverage-ledger-summary-2026-12-17.json.
#>
[CmdletBinding()]
param(
    [string]$InventoryPath = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json',
    [string]$EvidenceRoot = 'C:\Users\johnn\Desktop\v1-acceptance',
    [string]$RepoRoot = '',
    [string]$WorkspaceFilesCsv = '',
    [string]$LedgerPath = '',
    [string]$SummaryPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger-2026-12-17.csv' }
if ([string]::IsNullOrWhiteSpace($SummaryPath)) { $SummaryPath = Join-Path $Workbench 'coverage-ledger-summary-2026-12-17.json' }
if ([string]::IsNullOrWhiteSpace($WorkspaceFilesCsv)) {
    $WorkspaceFilesCsv = Join-Path $EvidenceRoot 'ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\TEXTURE_2D\files.csv'
}

$script:InventoryPin = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'
$script:ExpectedRows = 104031
$script:ExpectedNonGap = 96568
$script:SchemaVersion = 1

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
function Escape-Csv([string]$Text) {
    if ($null -eq $Text) { return '' }
    if ($Text -match '[",\r\n]') { return '"' + $Text.Replace('"', '""') + '"' }
    return $Text
}
function Add-UniqueText($List, [string]$Text) {
    $value = Normalize-Text $Text
    if ([string]::IsNullOrWhiteSpace($value)) { return }
    if (!$List.Contains($value)) { [void]$List.Add($value) }
}
function Get-StatusCount($Map, [string]$Key) {
    if ($Map.ContainsKey($Key)) { return [int]$Map[$Key] }
    return 0
}
function Pct([double]$Part, [double]$Whole) {
    if ($Whole -le 0) { return 0.0 }
    return [Math]::Round(100.0 * $Part / $Whole, 6)
}
function Read-Tsv([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Fail ('source file is missing: ' + $Path) }
    $rows = New-Object System.Collections.Generic.List[object]
    $reader = New-Object IO.StreamReader($Path, [Text.Encoding]::UTF8)
    try {
        $headerLine = $reader.ReadLine()
        if ($null -eq $headerLine) { return $rows }
        $headers = $headerLine.TrimStart([char]0xFEFF).Split([char]9)
        while ($null -ne ($line = $reader.ReadLine())) {
            if ($line.Length -eq 0) { continue }
            $parts = $line.Split([char]9)
            $obj = @{}
            for ($i = 0; $i -lt $headers.Count; $i++) {
                $val = if ($i -lt $parts.Count) { $parts[$i] } else { '' }
                if ($val.Length -ge 2 -and $val[0] -eq '"' -and $val[$val.Length - 1] -eq '"') { $val = $val.Substring(1, $val.Length - 2).Replace('""', '"') }
                $obj[$headers[$i]] = $val
            }
            [void]$rows.Add($obj)
        }
    } finally { $reader.Close() }
    return $rows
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
$routingRows = @(Import-Csv -LiteralPath $routingPath -Encoding UTF8)
$routeByKey = @{}
$unknownRoutes = New-Object System.Collections.Generic.List[object]
foreach ($r in $routingRows) {
    $key = ([string]$r.family).ToLowerInvariant() + '|' + ([string]$r.format).ToLowerInvariant()
    $info = @{
        outcome = ([string]$r.outcome).Trim().ToLowerInvariant()
        viewer = Normalize-Text ([string]$r.viewer)
        reason = Normalize-Text ([string]$r.viewer_or_reason)
        rows = [int]$r.rows
        placeholder = (([string]$r.viewer_or_reason).Contains('<inventory ParseMessage>'))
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

# ---------------------------------------------------------------- receipt evidence (old exe 915b7ac)

$receiptPath = Join-Path $EvidenceRoot 'a3-acceptance-2026-12-15\acceptance-run1\allfiles-acceptance-receipt.json'
$receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
$caseToRid = @{}
$sourceHashVerified = @{}
$rawSucceeds = @{}
$rawHashMatch = @{}
$metadataIds = @{}
$hexIds = @{}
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

# ---------------------------------------------------------------- converted export manifests

$exportPass = @{}
$exportFailed = @{}
$exportRefusal = @{}
$exportTokens = @{}
function Add-ExportRow([string]$Rid, [string]$Status, [string]$Reason, [string]$Token) {
    if (!$script:byId.ContainsKey($Rid)) { Fail ('export manifest id is not in the inventory: ' + $Rid) }
    if (!$script:exportTokens.ContainsKey($Rid)) { $script:exportTokens[$Rid] = New-Object System.Collections.Generic.HashSet[string] }
    [void]$script:exportTokens[$Rid].Add($Token)
    $statusValue = $Status.Trim().ToLowerInvariant()
    if ($statusValue -eq 'pass') {
        $script:exportPass[$Rid] = $true
    } elseif ($statusValue -eq 'refused' -or $statusValue -eq 'fail' -or $statusValue -eq 'error') {
        $script:exportFailed[$Rid] = $true
        $clean = Normalize-Text $Reason
        if ($clean.Length -gt 0) {
            if ($script:exportRefusal.ContainsKey($Rid)) {
                if ($script:exportRefusal[$Rid] -ne $clean) { $script:exportRefusal[$Rid] = $script:exportRefusal[$Rid] + ' ; ' + $clean }
            } else { $script:exportRefusal[$Rid] = $clean }
        }
    } else {
        Fail ('export manifest has unknown status ' + $Status + ' for ' + $Rid)
    }
}

$sourceRecords = New-Object System.Collections.ArrayList
function Add-SourceRecord([string]$Path, [string]$Role, $Rows, $JoinedRows, [string]$Note) {
    $relative = $Path
    if ($Path.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        $relative = $Path.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/')
    }
    $record = [ordered]@{
        Path       = $relative
        SHA256     = Get-Sha256 $Path
        Role       = $Role
        Rows       = if ($null -eq $Rows) { $null } else { [int]$Rows }
        JoinedRows = if ($null -eq $JoinedRows) { $null } else { [int]$JoinedRows }
        Note       = $Note
    }
    [void]$script:sourceRecords.Add($record)
}

# texture full-row manifest
$textureManifest = Join-Path $Workbench 'export-texture-full-manifest-2026-12-16.tsv'
$textureRows = @(Read-Tsv $textureManifest)
$textureJoined = 0
foreach ($r in $textureRows) {
    $path = [string]$r.identity
    if (!$byPath.ContainsKey($path)) { Fail ('texture manifest identity is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] ([string]$r.status) ([string]$r.reason) 'export-texture'
    $textureJoined++
}
Add-SourceRecord $textureManifest 'converted-export-per-row' $textureRows.Count $textureJoined 'identity equals inventory OriginalPath; status pass/refused'

# model full-row manifest
$modelManifest = Join-Path $Workbench 'export-model-full-manifest-2026-12-16.tsv'
$modelRows = @(Read-Tsv $modelManifest)
$modelJoined = 0
foreach ($r in $modelRows) {
    $path = [string]$r.identity
    if (!$byPath.ContainsKey($path)) { Fail ('model manifest identity is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] ([string]$r.status) ([string]$r.reason) 'export-model'
    $modelJoined++
}
Add-SourceRecord $modelManifest 'converted-export-per-row' $modelRows.Count $modelJoined 'identity equals inventory OriginalPath; status pass/refused'

# full-row manifest (sprite, collision, script, battle-action, event-script, minimap)
# cell/animation/movie/audio rows in this older manifest are superseded by the gap-closure manifest.
$fullRowManifest = Join-Path $Workbench 'export-full-row-manifest-2026-12-16.tsv'
$fullRowRows = @(Read-Tsv $fullRowManifest)
$fullRowJoined = 0
$fullRowSuperseded = 0
foreach ($r in $fullRowRows) {
    $fam = [string]$r.family
    if ($fam -eq 'cell' -or $fam -eq 'animation' -or $fam -eq 'movie' -or $fam -eq 'audio') { $fullRowSuperseded++; continue }
    if ($fam -eq 'sprite') {
        $rid = [string]$r.identity
        if (!$byId.ContainsKey($rid)) { Fail ('full-row sprite identity is not an inventory ResourceId: ' + $rid) }
    } else {
        $path = [string]$r.identity
        if ($fam -eq 'minimap') {
            $path = $path.Replace('\', '/')
            if ($path.StartsWith('data/')) { $path = 'data/data/' + $path.Substring(5) }
            $path = $path.Replace(' > ', '!')
        }
        if (!$byPath.ContainsKey($path)) { Fail ('full-row identity is not in the inventory: ' + $fam + ' ' + $path) }
        $rid = $byPath[$path]
    }
    Add-ExportRow $rid ([string]$r.status) ([string]$r.reason) 'export-full'
    $fullRowJoined++
}
Add-SourceRecord $fullRowManifest 'converted-export-per-row' $fullRowRows.Count $fullRowJoined ('sprite by ResourceId, others by OriginalPath (minimap identity normalized); ' + $fullRowSuperseded + ' cell/animation/movie/audio rows superseded by the gap-closure manifest')

# gap-closure manifest (animation, cell, cell-animation, movie, audio)
$gapClosureManifest = Join-Path $Workbench 'export-gap-closure-manifest-2026-12-16.tsv'
$gapRows = @(Read-Tsv $gapClosureManifest)
$neededPackageIds = @{}
foreach ($r in $gapRows) {
    if (([string]$r.family) -eq 'cell' -or ([string]$r.family) -eq 'cell-animation') {
        $identity = [string]$r.identity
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
    $fam = [string]$r.family
    if ($fam -eq 'cell' -or $fam -eq 'cell-animation') {
        $identity = [string]$r.identity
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
        $path = [string]$r.identity
        if (!$byPath.ContainsKey($path)) { Fail ('gap-closure animation identity is not in the inventory: ' + $path) }
        $rid = $byPath[$path]
    } elseif ($fam -eq 'movie' -or $fam -eq 'audio') {
        $key = $fam + '|' + [string]$r.name
        if (!$byFamilyName.ContainsKey($key) -or $byFamilyName[$key].Count -ne 1) { Fail ('gap-closure ' + $fam + ' name is not unique in the inventory: ' + [string]$r.name) }
        $rid = $byFamilyName[$key][0]
    } else {
        Fail ('gap-closure manifest has unexpected family: ' + $fam)
    }
    Add-ExportRow $rid ([string]$r.status) ([string]$r.reason) 'export-gap'
    $gapJoined++
}
Add-SourceRecord $gapClosureManifest 'converted-export-per-row' $gapRows.Count $gapJoined 'animation by OriginalPath; cell/cell-animation joined through TEXTURE_2D/files.csv package Id -> Source; movie/audio by unique OriginalFilename'
Add-SourceRecord $WorkspaceFilesCsv 'join-table' $cellFileLineCount $null 'accepted workspace TEXTURE_2D/files.csv; used only to join cell and cell-animation manifest rows to inventory paths'

# data-table text manifest
$dataTableManifest = Join-Path $Workbench 'export-data-table-manifest-2026-12-16.tsv'
$dataTableRows = @(Read-Tsv $dataTableManifest)
$dataTableJoined = 0
foreach ($r in $dataTableRows) {
    $path = [string]$r.path
    if (!$byPath.ContainsKey($path)) { Fail ('data-table manifest path is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] ([string]$r.status) ([string]$r.reason) 'export-datatable'
    $dataTableJoined++
}
Add-SourceRecord $dataTableManifest 'converted-export-per-row' $dataTableRows.Count $dataTableJoined 'path equals inventory OriginalPath; status pass/refused'

# typed numeric data-table manifest (kept separate from text)
$typedManifest = Join-Path $Workbench 'export-typed-numeric-full-manifest-2026-12-16.tsv'
$typedRows = @(Read-Tsv $typedManifest)
$typedJoined = 0
foreach ($r in $typedRows) {
    $path = [string]$r.path
    if (!$byPath.ContainsKey($path)) { Fail ('typed numeric manifest path is not in the inventory: ' + $path) }
    Add-ExportRow $byPath[$path] ([string]$r.status) ([string]$r.reason) 'export-typed'
    $typedJoined++
}
Add-SourceRecord $typedManifest 'converted-export-per-row' $typedRows.Count $typedJoined 'path equals inventory OriginalPath; kept separate from text export; a pass here can turn a text refusal into converted-export yes'

# font glyph manifest is not per inventory row
$fontManifest = Join-Path $Workbench 'export-font-full-manifest-2026-12-16.tsv'
$fontRows = @(Read-Tsv $fontManifest)
Add-SourceRecord $fontManifest 'converted-export-glyph-level' $fontRows.Count $null '539 glyph entries (537 PNG, 2 metadata-only) at glyph level; no ResourceId or MES-row mapping, so it does not fill per-row converted export'

Add-SourceRecord $routingPath 'route-table' $routingRows.Count $null '56 outcome rows across 53 family/format groups; per-row route outcome derived from case-insensitive family+format plus the unknown/unknown split: 4 pack_lv5 font-bank rows to Game fonts, 3 loose BIN rows to Loose BIN, 85 tdata CountOffset sections and 515 other rows to Generic inspector with named reasons; 7,463 unreferenced gap rows stay named no-panel'
Add-SourceRecord $InventoryPath 'inventory' $entries.Count $entries.Count 'canonical universal-inventory.json; pinned SHA-256; 27 families; 96,568 non-gap rows'
Add-SourceRecord $receiptPath 'acceptance-receipt-old-exe' $receipt.Checks.Count $null 'old exe 915b7ac All Files acceptance receipt; supplies per-row metadata (13), hex (11), raw export success/hash (101 distinct rows: 11 single + 100 batch, 10 rows in both), hash comparisons (11) and workspace-load timing'

# ---------------------------------------------------------------- family-level preview proof and named viewer proofs

$previewFamilyExpected = [ordered]@{
    'texture'       = 1495
    'sprite'        = 1526
    'minimap'       = 268
    'font'          = 25
    'cell-animation'= 108
    'movie'         = 6
}
$previewYes = @{}
$viewerYes = @{}
$previewCounts = @{}
foreach ($fam in $previewFamilyExpected.Keys) { $previewCounts[$fam] = 0 }
foreach ($entry in $entries) {
    $cat = [string]$entry['ResourceCategory']
    if ($previewCounts.ContainsKey($cat)) {
        $previewYes[[string]$entry['ResourceId']] = $true
        $previewCounts[$cat] = $previewCounts[$cat] + 1
    }
    if ($cat -eq 'movie') { $viewerYes[[string]$entry['ResourceId']] = $true }
}
foreach ($fam in $previewFamilyExpected.Keys) {
    $expected = [int]$previewFamilyExpected[$fam]
    if ($previewCounts[$fam] -ne $expected) { Fail ('preview family ' + $fam + ' has ' + $previewCounts[$fam] + ' rows, expected ' + $expected) }
}
foreach ($rid in $fontBankPaths.Keys) { $viewerYes[$rid] = $true }

# Named real rows with a headless main-window/panel proof in viewer-export-closeout-2026-12-16.md.
$namedProofPaths = @(
    'data/data/map/B01M05.amdj!B01M0500.bmdj',
    'data/data/bin/battleaction.dat!sp253.bact',
    'data/data/event/ev01130.gp2!ev01130.stb'
)
foreach ($p in $namedProofPaths) {
    if (!$byPath.ContainsKey($p)) { Fail ('named viewer-proof path is not in the inventory: ' + $p) }
    $rid = $byPath[$p]
    $viewerYes[$rid] = $true
    $previewYes[$rid] = $true
}

$evidenceDocs = @(
    @{ Path = (Join-Path $Workbench 'release-gate-export-evidence-2026-12-16.md'); Note = 'preview family-presence measures and export totals; source for the six full-resource-family preview families' },
    @{ Path = (Join-Path $Workbench 'viewer-export-closeout-2026-12-16.md'); Note = 'headless panel proofs and export limits' },
    @{ Path = (Join-Path $Workbench 'all-files-broken-viewer-associations-2026-12-16.md'); Note = 'per-viewer association audit; font 25/25 OpenMes preview and four pack_lv5 font-bank host proof' },
    @{ Path = (Join-Path $Workbench 'export-full-row-verification-2026-12-16.md'); Note = 'full-row export verification record' },
    @{ Path = (Join-Path $Workbench 'named-limits-register-2026-12-16.md'); Note = 'named refusals and limits; family-level baseline totals' },
    @{ Path = (Join-Path $Workbench 'universal-access-routing-audit-2026-12-17.md'); Note = 'current routing audit: specialized viewer, Generic inspector and named no-panel accounting; supersedes the 2026-12-16 counts' }
)
foreach ($doc in $evidenceDocs) {
    Add-SourceRecord $doc.Path 'evidence-doc' $null $null $doc.Note
}

# ---------------------------------------------------------------- per-row ledger and summary counters

$capNames = @(
    'inventory_accounted',
    'source_bytes_resolved',
    'source_hash_verified',
    'route_assigned',
    'viewer_opens',
    'metadata_inspection',
    'hex_inspection',
    'raw_export_succeeds',
    'raw_export_hash_match',
    'specialized_preview_succeeds',
    'converted_export_succeeds',
    'named_refusal_present',
    'gui_verification_status'
)
$capStatusValues = @('yes', 'no', 'not_measured', 'not_applicable', 'not_verified')

$statusCode = @{ 'yes' = 0; 'no' = 1; 'not_measured' = 2; 'not_applicable' = 3; 'not_verified' = 4 }
$capCountAll = New-Object 'int[]' (13 * 5)
$capCountNg = New-Object 'int[]' (13 * 5)
$capUniqueAll = New-Object 'object[]' 13
$capUniqueNg = New-Object 'object[]' 13
for ($i = 0; $i -lt 13; $i++) {
    $capUniqueAll[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
    $capUniqueNg[$i] = New-Object 'System.Collections.Generic.HashSet[string]'
}
$famNamesSorted = @($familySet.Keys | Sort-Object)
$famCount = $famNamesSorted.Count
$famIndex = @{}
for ($fi = 0; $fi -lt $famCount; $fi++) { $famIndex[$famNamesSorted[$fi]] = $fi }
$famRows = New-Object 'int[]' $famCount
$famNgArr = New-Object 'int[]' $famCount
$famRouteViewer = New-Object 'int[]' $famCount
$famRouteGeneric = New-Object 'int[]' $famCount
$famRouteNoPanel = New-Object 'int[]' $famCount
$famCountAll = New-Object 'int[]' ($famCount * 13 * 5)
$famCountNg = New-Object 'int[]' ($famCount * 13 * 5)
$famHashes = New-Object 'object[]' $famCount
$famNgHashes = New-Object 'object[]' $famCount
for ($fi = 0; $fi -lt $famCount; $fi++) {
    $famHashes[$fi] = New-Object 'System.Collections.Generic.HashSet[string]'
    $famNgHashes[$fi] = New-Object 'System.Collections.Generic.HashSet[string]'
}

$header = @(
    'schema_version','resource_id','content_sha256','original_path','family','format','layer','size_bytes',
    'non_gap','duplicate_occurrence','duplicate_of','extraction_availability',
    'inventory_accounted','source_bytes_resolved','source_hash_verified','route_assigned','route_outcome','route_target',
    'viewer_opens','metadata_inspection','hex_inspection','raw_export_succeeds','raw_export_hash_match',
    'specialized_preview_succeeds','converted_export_succeeds','named_refusal_present','named_refusal_reason',
    'gui_verification_status','evidence_refs'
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
        $dupOf = [string]$entry['DuplicateOf']
        $dupFlag = if ($dupOf.Length -gt 0) { 1 } else { 0 }
        $extraction = [string]$entry['ExtractionAvailability']
        $fi = $famIndex[$fam]
        $famBase = $fi * 65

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

        $srcOk = (([int64]$entry['Offset'] -ge 0) -and ([int64]$entry['CompressedSize'] -ge 0) -and ($sha.Length -eq 64))
        if (!$srcOk) { $sourceBytesNo++ }
        $srcVal = if ($srcOk) { 'yes' } else { 'no' }
        $hashVal = if ($sourceHashVerified.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $viewerVal = if ($viewerYes.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $metaVal = if ($metadataIds.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $hexVal = if ($hexIds.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $rawVal = if ($rawSucceeds.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $rawHashVal = if ($rawHashMatch.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        $previewVal = if ($previewYes.ContainsKey($rid)) { 'yes' } else { 'not_measured' }
        if ($exportPass.ContainsKey($rid)) { $convVal = 'yes' }
        elseif ($exportFailed.ContainsKey($rid)) { $convVal = 'no' }
        else { $convVal = 'not_measured' }
        $refusalVal = if ($reasonText.Length -gt 0) { 'yes' } else { 'not_applicable' }
        $vals = @('yes', $srcVal, $hashVal, 'yes', $viewerVal, $metaVal, $hexVal, $rawVal, $rawHashVal, $previewVal, $convVal, $refusalVal, 'not_verified')

        # inline capability counters
        for ($ci = 0; $ci -lt 13; $ci++) {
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

        # evidence refs and CSV line
        $refsText = 'inv;route'
        if ($workspaceHashVerified.ContainsKey($rid)) { $refsText = $refsText + ';inv-ws' }
        elseif ($sourceHashVerified.ContainsKey($rid)) { $refsText = $refsText + ';receipt-hash' }
        if ($metadataIds.ContainsKey($rid) -or $hexIds.ContainsKey($rid) -or $rawSucceeds.ContainsKey($rid)) { $refsText = $refsText + ';receipt' }
        if ($previewYes.ContainsKey($rid)) { $refsText = $refsText + ';preview-proof' }
        if ($viewerYes.ContainsKey($rid)) { $refsText = $refsText + ';viewer-proof' }
        if ($exportTokens.ContainsKey($rid)) {
            foreach ($tok in $exportTokens[$rid]) { $refsText = $refsText + ';' + $tok }
        }
        $pathEsc = if ($path.IndexOfAny($csvSpecials) -ge 0) { '"' + $path.Replace('"', '""') + '"' } else { $path }
        $targetEsc = if ($routeTarget.IndexOfAny($csvSpecials) -ge 0) { '"' + $routeTarget.Replace('"', '""') + '"' } else { $routeTarget }
        $reasonEsc = if ($reasonText.IndexOfAny($csvSpecials) -ge 0) { '"' + $reasonText.Replace('"', '""') + '"' } else { $reasonText }
        $line = [string]$script:SchemaVersion + ',' + $rid + ',' + $sha + ',' + $pathEsc + ',' + $fam + ',' + $fmt + ',' + $layer + ',' + $size + ',' + [string]$nonGap + ',' + [string]$dupFlag + ',' + $dupOf + ',' + $extraction + ',' + $vals[0] + ',' + $vals[1] + ',' + $vals[2] + ',' + $vals[3] + ',' + $routeOutcome + ',' + $targetEsc + ',' + $vals[4] + ',' + $vals[5] + ',' + $vals[6] + ',' + $vals[7] + ',' + $vals[8] + ',' + $vals[9] + ',' + $vals[10] + ',' + $vals[11] + ',' + $reasonEsc + ',' + $vals[12] + ',' + $refsText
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
if ($metadataIds.Count -ne 13 -or $hexIds.Count -ne 11 -or $rawSucceeds.Count -ne 101 -or $rawHashMatch.Count -ne 101) {
    Fail ('receipt row sets are metadata=' + $metadataIds.Count + ' hex=' + $hexIds.Count + ' raw=' + $rawSucceeds.Count + ' rawHashMatch=' + $rawHashMatch.Count + '; expected 13/11/101/101')
}

# ---------------------------------------------------------------- summary JSON

$capDefinitions = @(
    @{ Name = 'inventory_accounted'; Column = 'inventory_accounted'; Definition = 'The resource occurrence is present as one row in the canonical 104,031-row inventory.'; MeasuredRule = 'yes for every row read from universal-inventory.json SHA-256 8710c8d0...; this is accounting only, not support.' },
    @{ Name = 'source_bytes_resolved'; Column = 'source_bytes_resolved'; Definition = 'The occurrence has a concrete source byte range and a source content SHA-256 recorded in the inventory.'; MeasuredRule = 'yes when Offset >= 0, CompressedSize >= 0 and SHA256 is a 64-hex value; measured from the canonical inventory row.' },
    @{ Name = 'source_hash_verified'; Column = 'source_hash_verified'; Definition = 'The inventory SHA-256 was confirmed by an independent re-read of the source bytes or prepared workspace file.'; MeasuredRule = 'yes for the 7,521 workspace rows confirmed by inventory WorkspaceCheck (Matched 7,521, Mismatched 0) and for rows confirmed by the old-exe acceptance receipt hash comparisons and batch disk re-read checks; other rows not_measured.' },
    @{ Name = 'route_assigned'; Column = 'route_assigned'; Definition = 'The row has an explicit All Files router outcome: a specialized viewer target, the Generic inspector target or a named no-panel reason.'; MeasuredRule = 'yes for all 104,031 rows by joining the 53 family/format groups in universal-access-routing-audit-2026-12-17.csv (case-insensitive) and splitting unknown/unknown into 4 pack_lv5 font-bank viewer rows, 3 loose BIN viewer rows, 85 tdata CountOffset Generic inspector rows and 515 other Generic inspector rows.' },
    @{ Name = 'viewer_opens'; Column = 'viewer_opens'; Definition = 'A recorded per-row proof shows the routed viewer opened the row.'; MeasuredRule = 'yes only for rows with explicit named per-row host proof: four pack_lv5 font-bank rows (Game fonts), six movie rows (in-app preview 6/6) and three named headless panel rows; no full-row viewer-open manifest exists, so other rows are not_measured.' },
    @{ Name = 'metadata_inspection'; Column = 'metadata_inspection'; Definition = 'A recorded per-row proof shows All Files metadata inspection displayed the row fields.'; MeasuredRule = 'yes for 13 rows with passing metadata checks in the old-exe acceptance receipt; no full-row metadata manifest exists, so other rows are not_measured.' },
    @{ Name = 'hex_inspection'; Column = 'hex_inspection'; Definition = 'A recorded per-row proof shows All Files hex inspection read and labeled bytes for the row.'; MeasuredRule = 'yes for 11 rows with passing hex checks in the old-exe acceptance receipt; no full-row hex manifest exists, so other rows are not_measured.' },
    @{ Name = 'raw_export_succeeds'; Column = 'raw_export_succeeds'; Definition = 'A recorded per-row proof shows raw export wrote the original resource bytes.'; MeasuredRule = 'yes for 101 distinct rows in the old-exe acceptance receipt (11 single + 100 batch, 10 rows in both); no full-row raw-export manifest exists, so other rows are not_measured.' },
    @{ Name = 'raw_export_hash_match'; Column = 'raw_export_hash_match'; Definition = 'A recorded per-row proof shows the exported file SHA-256 equals the inventory source SHA-256.'; MeasuredRule = 'yes for the same 101 distinct rows whose saved file was re-read and matched the inventory SHA-256; other rows not_measured.' },
    @{ Name = 'specialized_preview_succeeds'; Column = 'specialized_preview_succeeds'; Definition = 'A recorded proof shows the specialized viewer/read path produced the row preview.'; MeasuredRule = 'yes for the six full-resource-family preview families (texture 1,495; sprite 1,526; minimap 268; font 25; cell-animation 108; movie 6 = 3,428 rows) plus three named headless panel rows; partial/sample families are not_measured per row.' },
    @{ Name = 'converted_export_succeeds'; Column = 'converted_export_succeeds'; Definition = 'A recorded per-row converted export wrote a verified output for the row.'; MeasuredRule = 'yes when a per-row export manifest records pass; no when a manifest records refused/fail; not_measured when no per-row manifest exists. Family-level aggregate evidence for package, text, font glyphs and map is not applied to individual rows.' },
    @{ Name = 'named_refusal_present'; Column = 'named_refusal_present'; Definition = 'A named refusal or failure reason is recorded for the row; the reason text is in named_refusal_reason.'; MeasuredRule = 'yes when a route no-panel reason or Generic inspector named reason, inventory ParseMessage on a refused row, or export manifest refusal reason is present; not_applicable when no reason is recorded.' },
    @{ Name = 'gui_verification_status'; Column = 'gui_verification_status'; Definition = 'Separate manual/GUI acceptance state for the row; automated evidence is never a manual GUI pass.'; MeasuredRule = 'not_verified for every row because no per-row GUI verification manifest exists; manual acceptance is recorded separately.' }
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
        PercentYesOfAllRows    = Pct $allYes $script:ExpectedRows
        PercentYesOfNonGapRows = Pct $ngYes $script:ExpectedNonGap
        UniqueContentHashesWithYesAll    = $uniqueAll
        UniqueContentHashesWithYesNonGap = $uniqueNg
        PercentUniqueContentHashesWithYesAll    = Pct $uniqueAll 55471
        PercentUniqueContentHashesWithYesNonGap = Pct $uniqueNg 55295
        Denominators     = @{ OccurrencesAll = $script:ExpectedRows; OccurrencesNonGap = $script:ExpectedNonGap; UniqueContentHashesAll = 55471; UniqueContentHashesNonGap = 55295 }
    }
    if ($Def.Name -eq 'gui_verification_status') {
        $obj['PercentVerifiedOfNonGapRows'] = Pct 0 $script:ExpectedNonGap
        $obj['PercentNotVerifiedOfNonGapRows'] = Pct ([int]$script:capCountNg[$Index * 5 + 4]) $script:ExpectedNonGap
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
    $famBase = $fi * 65
    $capYesAll = [ordered]@{}
    $capYesNonGap = [ordered]@{}
    $capNoNonGap = [ordered]@{}
    $capNotMeasuredNonGap = [ordered]@{}
    for ($ci = 0; $ci -lt 13; $ci++) {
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

# performance measurements (existing, not re-run this turn)
$perfPath = Join-Path $EvidenceRoot 'a3-acceptance-2026-12-15\perf-suite\performance.csv'
$perfRows = @(Import-Csv -LiteralPath $perfPath -Encoding UTF8)
$perfValues = New-Object System.Collections.ArrayList
foreach ($p in $perfRows) {
    [void]$perfValues.Add([ordered]@{
        Measure = [string]$p.Measure
        Value   = [string]$p.Value
        Status  = [string]$p.Status
    })
}
Add-SourceRecord $perfPath 'performance-measurements-old-exe' $perfRows.Count $null '2026-12-15 named load metrics on the old exe/workspace; not re-run in this turn; routing stage has no separate timing; texture page and model first frame not measured'

$ledgerHash = Get-Sha256 $LedgerPath
$ledgerBytes = (Get-Item -LiteralPath $LedgerPath).Length

$summaryObject = [ordered]@{
    SchemaVersion = $script:SchemaVersion
    Kind = 'dqix-resource-coverage-summary'
    BaselineDate = '2026-12-17'
    Ledger = [ordered]@{
        Path = (Resolve-Path -LiteralPath $LedgerPath).Path.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/')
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
    }
    Denominators = [ordered]@{
        AllOccurrences = $script:ExpectedRows
        NonGapOccurrences = $script:ExpectedNonGap
        GapOccurrences = ($script:ExpectedRows - $script:ExpectedNonGap)
        UniqueContentHashesAll = $allHashes.Count
        UniqueContentHashesNonGap = $nonGapHashes.Count
        Note = 'Percentages are reported separately for occurrences and unique content hashes. The primary coverage denominator requested for non-gap coverage is 96,568 rows; a unique-content percentage uses 55,295 distinct non-gap hashes. Duplicate occurrences are never added to unique content hashes.'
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
        Rule = 'One ledger row is one inventory occurrence, keyed by ResourceId. content_sha256 is the unique content key. Unique content hash counts are distinct SHA-256 values among matching rows; they are reported beside occurrence counts and are not added to them.'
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
        PercentSpecializedViewerOfNonGapRows = Pct $routeViewerNonGap $script:ExpectedNonGap
        PercentGenericInspectorOfNonGapRows = Pct $routeGenericNonGap $script:ExpectedNonGap
        PercentNoPanelOfNonGapRows = Pct $routeNoPanelNonGap $script:ExpectedNonGap
        Rule = 'Route assigned is yes for every row with a specialized viewer target, the Generic inspector target or a named no-panel reason. Specialized viewer and Generic inspector are counted separately and together form ViewerTargets (HasViewer=true). Routing is not viewer-open or preview proof.'
    }
    Capabilities = @($capabilities.ToArray())
    FamilySummary = @($familySummary.ToArray())
    Sources = @($sourceRecords.ToArray())
    MissingEvidence = @(
        [ordered]@{ Capability = 'source_hash_verified'; Status = 'partial per-row evidence'; Detail = '7,521 workspace rows have inventory WorkspaceCheck match; receipt adds sampled re-reads. The remaining on-demand rows have an inventory-computed SHA-256 but no recorded independent re-read; they are not_measured.' },
        [ordered]@{ Capability = 'viewer_opens'; Status = 'no per-row manifest'; Detail = 'Only 13 rows have named per-row host proof (4 pack_lv5 font banks, 6 movie rows, 3 headless panel rows). Family-level preview measures are not a per-row viewer-open manifest.' },
        [ordered]@{ Capability = 'metadata_inspection'; Status = 'sample only'; Detail = '13 rows from the old-exe acceptance receipt; no full-row metadata inspection manifest.' },
        [ordered]@{ Capability = 'hex_inspection'; Status = 'sample only'; Detail = '11 rows from the old-exe acceptance receipt; no full-row hex inspection manifest.' },
        [ordered]@{ Capability = 'raw_export_succeeds'; Status = 'sample only'; Detail = '101 distinct rows from the old-exe acceptance receipt (11 single + 100 batch, 10 rows in both); no full-row raw export manifest for 96,568 non-gap rows.' },
        [ordered]@{ Capability = 'raw_export_hash_match'; Status = 'sample only'; Detail = 'Same 101 distinct rows; no full-row raw export hash manifest.' },
        [ordered]@{ Capability = 'specialized_preview_succeeds'; Status = 'family-level full proof for 6 families + 3 named rows'; Detail = 'Texture, sprite, minimap, font, cell-animation and movie are full-resource-family; partial/headless/sample families have no per-row preview manifest; 9 families have no preview evidence.' },
        [ordered]@{ Capability = 'converted_export_succeeds'; Status = 'partial per-row manifests'; Detail = 'Per-row manifests cover 31,727 rows across 14 families; the family-level aggregate of 18 families / 89,653 rows also includes package, text, font glyph-level and map evidence without per-row ResourceId joins, so those rows stay not_measured per row.' },
        [ordered]@{ Capability = 'gui_verification_status'; Status = 'no per-row GUI evidence'; Detail = 'No per-row GUI acceptance manifest exists. Old-exe manual acceptance covers the Movies cycle only; manual and automated states stay separate.' },
        [ordered]@{ Capability = 'All Files route per-row manifest'; Status = 'derived from table'; Detail = 'The routing audit CSV is 56 family/format outcome rows (53 groups), not a 104,031-row outcome file. Agent 1 should emit a per-row route manifest to replace the derived join.' }
    )
    PerformanceMeasurements = [ordered]@{
        Source = 'a3-acceptance-2026-12-15/perf-suite/performance.csv (2026-12-15; old exe/workspace; not re-run in this turn)'
        ReceiptLoad = [ordered]@{ WallMs = [int]$receipt.Load.WallMs; PageLoadMs = [int]$receipt.Load.PageLoadMs; UiTicks = [int]$receipt.Load.UiTicks; UiMaxGapMs = [double]$receipt.Load.UiMaxGapMs; Source = 'allfiles-acceptance-receipt.json old exe 915b7ac' }
        Measures = @($perfValues.ToArray())
        Gaps = @('No separate routing-stage timing exists.', 'Preview measurements cover map_2d 3 ms, model 46 ms, movie 5 ms and audio 18 ms; texture_page and model_preview_first_frame are not measured.', 'No full-row raw-export or full-row preview wall time is recorded in this baseline.')
    }
    ManualVsAutomated = [ordered]@{
        AutomatedEvidence = 'Old-exe All Files receipt 670/670 checks (exe 915b7ac); budgeted per-row row sets; export manifests recorded 2026-12-16; clean-room headless 14/14 on fresh 8250392 exe (2026-12-16/17) is acceptance evidence outside this per-row ledger.'
        ManualEvidence = 'Per-row GUI status is not_verified for every row. No GUI screen was viewed for this baseline. Owner acceptance exists only for the old Movies cycle and is not per-row.'
        Rule = 'Manual and automated acceptance states stay separate. A synthetic test, a sample, a family-level probe or an automated headless proof is not a manual GUI pass.'
    }
    HandoffRequired = [ordered]@{
        Agent1 = @(
            'Per-row route manifest for all 104,031 rows: schema_version, resource_id, content_sha256, original_path, family, format, route_outcome (viewer/generic-inspector/no-panel), route_target, reason, main_window_hosted (true/false/unknown), inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms.',
            'Per-row raw export manifest for every attempted row (target: all 96,568 non-gap rows): resource_id, content_sha256, original_path, status (pass/refused/fail), output_sha256, output_bytes, hash_matches_source (true/false), reason, inventory_sha256, code_commit, exe_sha256, workspace_build, run_id, elapsed_ms. Raw copy must be byte-identical; no re-encode.',
            'Per-row metadata and hex inspection manifest for the same walk: resource_id, content_sha256, status, fields_shown or bytes_read, first64_sha256, reason, code_commit, run_id.',
            'Per-row viewer-open manifest for routed rows: resource_id, content_sha256, viewer_target, status (opens/refused/fail), reason, gui_or_headless, code_commit, run_id.'
        )
        Agent2 = @(
            'Per-row preview manifest: schema_version, resource_id, content_sha256, original_path, family, viewer_target, scope (full_row/sample), status (pass/refused/fail), preview_kind, output_count, output_sha256, reason, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms.',
            'Per-row converted export manifest: schema_version, resource_id, source_sha256, original_path, family, export_kind, status (pass/refused/fail), output_count, output_bytes, output_sha256, verification_mode, reason, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms. Existing manifests need resource_id and source_sha256 added; never join by leaf name alone.',
            'If font glyph export or map/text/package family evidence is to count per row, emit a join table from each output or member to inventory resource_id and content_sha256; otherwise those rows stay not_measured in the per-row ledger.',
            'Preview and export refused rows must carry the exact reason string and status refused; skips and not-attempted rows must not be marked pass; sample runs must say scope=sample.'
        )
        Both = @(
            'Use the canonical inventory SHA-256 8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee and ResourceId + content_sha256 as the join key.',
            'Record code commit, exe SHA-256, workspace build and run id on every manifest; do not change the inventory schema.',
            'Do not add synthetic tests, samples or family-level probes as per-row yes; per-row evidence needs one record per attempted ResourceId.'
        )
    }
}

$summaryFolder = Split-Path -Parent ([IO.Path]::GetFullPath($SummaryPath))
if (!(Test-Path -LiteralPath $summaryFolder)) { [void][IO.Directory]::CreateDirectory($summaryFolder) }
$summaryJson = $summaryObject | ConvertTo-Json -Depth 12
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText($SummaryPath, $summaryJson + "`r`n", $utf8NoBom)

Write-Host ('PASS coverage ledger rows=' + $rowsWritten + ' non_gap=' + $nonGapWritten + ' ledger_bytes=' + $ledgerBytes + ' ledger_sha256=' + $ledgerHash)
Write-Host ('PASS duplicate accounting occurrences=' + $rowsWritten + ' unique_hashes=' + $allHashes.Count + ' duplicate_occurrences=' + ($rowsWritten - $allHashes.Count) + ' duplicate_groups=' + $duplicateGroups)
Write-Host ('PASS route accounting specialized_viewer=' + $routeViewerAll + ' generic_inspector=' + $routeGenericAll + ' no_panel=' + $routeNoPanelAll + ' non_gap_specialized_viewer=' + $routeViewerNonGap + ' non_gap_generic_inspector=' + $routeGenericNonGap + ' non_gap_no_panel=' + $routeNoPanelNonGap + ' targets=' + $routeTargets.Count)
foreach ($cap in $capabilities) {
    Write-Host ('CAP ' + $cap.Name + ' yes_nongap=' + $cap.YesNonGapRows + ' / ' + $script:ExpectedNonGap + ' = ' + $cap.PercentYesOfNonGapRows + '% (all rows ' + $cap.YesAllRows + ' / ' + $script:ExpectedRows + ' = ' + $cap.PercentYesOfAllRows + '%)')
}
