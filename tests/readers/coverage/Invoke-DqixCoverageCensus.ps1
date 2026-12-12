# Unified coverage census: the eight populations, kept apart, with the reconciliation rule.
#
# Read-only. It reads the direct ROM census and the release allowlist, and it reads a prepared
# workspace only when one is named. It never prepares, extracts or writes into a workspace.
#
# Populations, never added together:
#   1. physical ROM files      census layer 'rom'
#   2. nested archive members  census layer 'member'
#   3. resource occurrences    every census row
#   4. unique contents         distinct sha256
#   5. workspace artifacts     files under a prepared workspace's stage directories
#   6. code and metadata       entries of dqix-release-files.json
#   7. refused containers      rows whose structure detail says refused
#   8. duplicate contents      rows whose sha256 appears more than once
#
# Exit 0 only when every rule in docs/specs/coverage-method.md holds.
[CmdletBinding()]
param(
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$ReleaseAllowlist = 'dqix-release-files.json',
    [string]$WorkspaceRoot = '',
    [string]$Out = (Join-Path $env:TEMP 'a03-coverage')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

$failures = New-Object System.Collections.Generic.List[string]
$limitations = New-Object System.Collections.Generic.List[string]

if (-not (Test-Path -LiteralPath $Census)) { throw "census not found: $Census" }
$rows = Import-Csv -LiteralPath $Census
if ($rows.Count -eq 0) { throw "census has no rows: $Census" }
foreach ($need in @('layer', 'path', 'container', 'member_name', 'size', 'sha256', 'family', 'structure', 'structure_detail')) {
    if (-not ($rows[0].PSObject.Properties.Name -contains $need)) { throw "census has no column: $need" }
}

# --- 1, 2, 3: the layers and the occurrences -------------------------------------------
$physical = @($rows | Where-Object { $_.layer -eq 'rom' })
$nested = @($rows | Where-Object { $_.layer -eq 'member' })
$occurrences = $rows.Count
$otherLayer = @($rows | Where-Object { $_.layer -ne 'rom' -and $_.layer -ne 'member' })
if ($physical.Count + $nested.Count -ne $occurrences) { $failures.Add("R1 layer split does not add up: $($physical.Count) + $($nested.Count) != $occurrences") }
if ($otherLayer.Count -ne 0) { $failures.Add("R1 unknown layer values: $($otherLayer.Count)") }

# --- 4 and 8: unique contents and duplicates -------------------------------------------
$byHash = @{}
foreach ($r in $rows) {
    $h = [string]$r.sha256
    if ($h -eq '') { $failures.Add("R2 row without a hash: $($r.path)"); continue }
    if (-not $byHash.ContainsKey($h)) { $byHash[$h] = New-Object System.Collections.Generic.List[object] }
    $byHash[$h].Add($r)
}
$uniqueContents = $byHash.Count
if ($uniqueContents -gt $occurrences) { $failures.Add("R2 more unique contents ($uniqueContents) than occurrences ($occurrences)") }

$duplicateRows = 0
$duplicateGroups = 0
$duplicateBytes = [long]0
foreach ($h in $byHash.Keys) {
    $group = $byHash[$h]
    if ($group.Count -le 1) { continue }
    $duplicateGroups++
    $duplicateRows += $group.Count
    $one = [long]$group[0].size
    $duplicateBytes += $one * ($group.Count - 1)
}
$singletonRows = $occurrences - $duplicateRows
if ($duplicateRows + $singletonRows -ne $occurrences) { $failures.Add("R2 duplicate split does not add up") }

# --- 7: refusals ------------------------------------------------------------------------
$refused = @($rows | Where-Object { $_.structure -like '*refused*' })
$refusedNoReason = @($refused | Where-Object { [string]$_.structure_detail -eq '' })
if ($refusedNoReason.Count -ne 0) { $failures.Add("R3 $($refusedNoReason.Count) refused rows give no reason") }
$wrapped = @($rows | Where-Object { $_.structure -eq 'wrapped' })
$ok = @($rows | Where-Object { $_.structure -like 'ok*' })
$unchecked = @($rows | Where-Object { $_.structure -eq 'unchecked' })
$stateSum = $refused.Count + $wrapped.Count + $ok.Count + $unchecked.Count
if ($stateSum -ne $occurrences) { $failures.Add("R4 structure states sum to $stateSum, not $occurrences") }

# --- 6: code and metadata ---------------------------------------------------------------
$codeCount = 0
$codeMissing = New-Object System.Collections.Generic.List[string]
if (Test-Path -LiteralPath $ReleaseAllowlist) {
    $allow = Get-Content -LiteralPath $ReleaseAllowlist -Raw | ConvertFrom-Json
    $codeCount = @($allow.Files).Count
    foreach ($f in $allow.Files) { if (-not (Test-Path -LiteralPath $f)) { $codeMissing.Add([string]$f) } }
    if ($codeCount -eq 0) { $failures.Add("R5 release allowlist holds no files") }
    if ($codeMissing.Count -ne 0) { $limitations.Add("R5 $($codeMissing.Count) allowlisted files are not in this tree (they are release-tree paths, not census rows)") }
}
else { $limitations.Add("R5 release allowlist not found at $ReleaseAllowlist; code and metadata not counted") }

# --- 5: workspace artifacts -------------------------------------------------------------
$workspaceCount = 0
$unpackedFiles = 0
$unpackedHashes = @{}
$reconciliation = 'not-run'
if ($WorkspaceRoot -ne '') {
    if (-not (Test-Path -LiteralPath $WorkspaceRoot)) { $failures.Add("R6 workspace not found: $WorkspaceRoot") }
    else {
        $files = @(Get-ChildItem -LiteralPath $WorkspaceRoot -Recurse -File -ErrorAction SilentlyContinue)
        $workspaceCount = $files.Count
        $unpacked = Join-Path $WorkspaceRoot 'UNPACKED'
        if (Test-Path -LiteralPath $unpacked) {
            $u = @(Get-ChildItem -LiteralPath $unpacked -Recurse -File -ErrorAction SilentlyContinue)
            $unpackedFiles = $u.Count
            $reconciliation = 'compared'
            # Compare by path, not by count: every file under UNPACKED/data must be a file-table
            # entry, and every file-table entry must be on disk. Files outside data/ are the five
            # boot files the extractor writes from ROM header fields plus its own member index;
            # each is named here, so an unknown extra fails instead of passing as a round number.
            $declaredRootFiles = @('header.bin', 'arm9.bin', 'arm7.bin', 'y7.bin', 'y9.bin', 'catalog-members-1.tsv')
            $censusPaths = New-Object 'System.Collections.Generic.HashSet[string]'
            foreach ($p in $physical) { [void]$censusPaths.Add(([string]$p.path).Replace('\', '/')) }
            $onDisk = New-Object 'System.Collections.Generic.HashSet[string]'
            $rootExtras = New-Object System.Collections.Generic.List[string]
            foreach ($f in $u) {
                $rel = $f.FullName.Substring($unpacked.Length).TrimStart([char]'\', [char]'/')
                $rel = $rel.Replace('\', '/')
                if ($declaredRootFiles -contains $rel) { $rootExtras.Add($rel) }
                else { [void]$onDisk.Add($rel) }
            }
            $extraNotInCensus = @($onDisk | Where-Object { -not $censusPaths.Contains($_) })
            $missingFromDisk = @($censusPaths | Where-Object { -not $onDisk.Contains($_) })
            if ($extraNotInCensus.Count -ne 0) { $failures.Add("R6 $($extraNotInCensus.Count) UNPACKED files are not file-table entries; first: $($extraNotInCensus[0])") }
            if ($missingFromDisk.Count -ne 0) { $failures.Add("R6 $($missingFromDisk.Count) file-table entries are not in UNPACKED; first: $(@($missingFromDisk)[0])") }
            $limitations.Add("R6 declared extras written beside the file table: $($rootExtras.Count) ($(($rootExtras | Sort-Object) -join ', '))")
        }
        else { $limitations.Add("R6 workspace has no UNPACKED directory") }
    }
}
else { $limitations.Add("R6 no workspace named, so the prepared inventory is not reconciled in this run") }

# --- per-family table over both layers --------------------------------------------------
$populations = New-Object System.Collections.Generic.List[object]
$families = @($rows | ForEach-Object { [string]$_.family } | Sort-Object -Unique)
foreach ($fam in $families) {
    $inFam = @($rows | Where-Object { [string]$_.family -eq $fam })
    $hashes = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($r in $inFam) { [void]$hashes.Add([string]$r.sha256) }
    $populations.Add([pscustomobject]@{
            family = $fam
            physical_files = @($inFam | Where-Object { $_.layer -eq 'rom' }).Count
            nested_members = @($inFam | Where-Object { $_.layer -eq 'member' }).Count
            occurrences = $inFam.Count
            unique_contents = $hashes.Count
            refused = @($inFam | Where-Object { $_.structure -like '*refused*' }).Count
            wrapped = @($inFam | Where-Object { $_.structure -eq 'wrapped' }).Count
            unchecked = @($inFam | Where-Object { $_.structure -eq 'unchecked' }).Count
        })
}
$populations = @($populations | Sort-Object -Property occurrences -Descending)

$refusalRows = New-Object System.Collections.Generic.List[object]
foreach ($r in $refused) {
    $refusalRows.Add([pscustomobject]@{
            layer = $r.layer; path = $r.path; container = $r.container; member = $r.member_name
            family = $r.family; signature = $r.signature; reason = $r.structure_detail
        })
}

$populations | Export-Csv -LiteralPath (Join-Path $Out 'coverage-populations.csv') -NoTypeInformation -Encoding UTF8
$refusalRows | Export-Csv -LiteralPath (Join-Path $Out 'coverage-refusals.csv') -NoTypeInformation -Encoding UTF8

$summary = [pscustomobject]@{
    schema = 'dqix-coverage-census-1'
    census = $Census
    physical_rom_files = $physical.Count
    nested_archive_members = $nested.Count
    resource_occurrences = $occurrences
    unique_contents = $uniqueContents
    duplicate_rows = $duplicateRows
    duplicate_groups = $duplicateGroups
    duplicate_bytes = $duplicateBytes
    singleton_rows = $singletonRows
    refused = $refused.Count
    wrapped = $wrapped.Count
    ok = $ok.Count
    unchecked = $unchecked.Count
    code_and_metadata = $codeCount
    workspace_artifacts = $workspaceCount
    workspace_unpacked_files = $unpackedFiles
    workspace_reconciliation = $reconciliation
    families = $families.Count
    failures = @($failures)
    limitations = @($limitations)
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'coverage-summary.json') -Encoding UTF8

$refusalByReason = @($refused | Group-Object -Property { [string]$_.structure_detail } | Sort-Object -Property Count -Descending)
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("census: $Census")
$lines.Add("physical ROM files:    $($physical.Count)")
$lines.Add("nested archive members: $($nested.Count)")
$lines.Add("resource occurrences:  $occurrences")
$lines.Add("unique contents:       $uniqueContents")
$lines.Add("duplicate rows:        $duplicateRows in $duplicateGroups groups ($duplicateBytes bytes)")
$lines.Add("refused: $($refused.Count)  wrapped: $($wrapped.Count)  ok: $($ok.Count)  unchecked: $($unchecked.Count)")
$lines.Add("code and metadata:     $codeCount allowlisted files")
$lines.Add("workspace:             $reconciliation (artifacts $workspaceCount, UNPACKED $unpackedFiles)")
$lines.Add('')
$lines.Add('refusals by reason:')
foreach ($g in $refusalByReason) { $lines.Add(("  {0}  {1}" -f $g.Count, $g.Name)) }
$lines.Add('')
$lines.Add('largest families (occurrences / unique / refused):')
foreach ($p in ($populations | Select-Object -First 12)) {
    $lines.Add(("  {0}: {1} / {2} / {3}" -f $p.family, $p.occurrences, $p.unique_contents, $p.refused))
}
foreach ($l in $limitations) { $lines.Add("LIMIT: $l") }
foreach ($f in $failures) { $lines.Add("FAIL: $f") }
$lines | Set-Content -LiteralPath (Join-Path $Out 'coverage-report.txt') -Encoding UTF8
$lines | ForEach-Object { Write-Output $_ }
if ($failures.Count -ne 0) { exit 1 }
exit 0
