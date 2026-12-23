<# .SYNOPSIS
Real-ROM proof run for the package common-format export (ZIP archive of member files plus manifest.json).

.DESCRIPTION
Reads the canonical 104,031-row inventory, the accepted prepared workspace and the release ROM,
validates their pinned SHA-256 values, then processes every package ledger row (NARC, PAC, GPC1,
GPC2 and CountOffset occurrences, including nested packages and duplicates):
  - materializes the package bytes through the existing inventory store and checks size and SHA-256
    against the inventory row;
  - exports the row through DqixPackageZip.ReadAndWrite to a temporary ZIP archive (members plus
    manifest.json);
  - reopens every produced ZIP with System.IO.Compression.ZipFile, reads manifest.json and every
    member entry, checks the manifest source SHA-256 and member count, and compares every member
    hash with the ZIP entry bytes and with the inventory child rows;
  - runs 7-Zip (7z.exe t) on every produced ZIP as the separate third-party archive editor;
  - records a named refusal with the exact inventory offset, stored header bytes and format id for
    packages with no member files (the two valid zero-member GPC2 headers);
  - deletes the temporary ZIP after its checks so no ROM-derived archive stays in the repository
    or the temp folder.

Writes one per-row TSV manifest (-ManifestPath) only. Exit code 0 means all rows got a verified
export or a named refusal, and no proof check failed.
#>
[CmdletBinding()]
param(
    [string]$Inventory = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json',
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$Rom = 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds',
    [string]$LedgerPath = '',
    [string]$ManifestPath = '',
    [string]$AuditDir = '',
    [string]$SevenZipPath = 'C:\Program Files\7-Zip\7z.exe',
    [string[]]$OnlyIds = @(),
    [int]$MaxRows = 0,
    [switch]$KeepAudit
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $RepoRoot 'docs\workbench\coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $RepoRoot 'docs\workbench\export-package-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($AuditDir)) { $AuditDir = Join-Path $env:TEMP ('dqix-package-common-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
foreach ($path in @($Inventory, $Rom, $LedgerPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace folder is missing: ' + $Workspace) }
if (!(Test-Path -LiteralPath (Join-Path $Workspace 'UNPACKED') -PathType Container)) { throw ('Prepared workspace UNPACKED folder is missing: ' + $Workspace) }
if (!(Test-Path -LiteralPath $SevenZipPath -PathType Leaf)) { throw ('7-Zip is required for the independent archive check: ' + $SevenZipPath) }
if ($null -eq ('DqixPackageZip' -as [type])) { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') }
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -AssemblyName System.Web.Extensions

$script:StartedAt = Get-Date
$InventorySha = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'
$RomSha = 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'

function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Clean([object]$Value) {
    if ($null -eq $Value) { return '' }
    return ([string]$Value).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ').Trim()
}
function Write-Tsv([string]$Path, [string[]]$Header, [System.Collections.Generic.List[string[]]]$Rows) {
    $text = New-Object System.Text.StringBuilder
    [void]$text.AppendLine(($Header -join "`t"))
    foreach ($row in $Rows) {
        $cells = New-Object string[] $Header.Count
        for ($i = 0; $i -lt $Header.Count; $i++) { $cells[$i] = if ($i -lt $row.Length) { Clean $row[$i] } else { '' } }
        [void]$text.AppendLine(($cells -join "`t"))
    }
    [IO.File]::WriteAllText($Path, $text.ToString(), (New-Object System.Text.UTF8Encoding($false)))
}
function Header-Hex([byte[]]$Bytes) {
    if ($null -eq $Bytes -or $Bytes.Length -eq 0) { return '(empty)' }
    $count = [Math]::Min(16, $Bytes.Length)
    $parts = New-Object string[] $count
    for ($i = 0; $i -lt $count; $i++) { $parts[$i] = $Bytes[$i].ToString('X2') }
    return ($parts -join ' ')
}
function Get-ExceptionMessage($ErrorRecord) {
    $text = $ErrorRecord.Exception.Message
    if ($ErrorRecord.Exception.InnerException) { $text = $ErrorRecord.Exception.InnerException.Message }
    if (-not [string]::IsNullOrEmpty($env:DQIX_PROOF_DEBUG)) { $text = $text + ' STACK ' + $ErrorRecord.ScriptStackTrace }
    return $text
}
function Test-ZipWithSevenZip([string]$ZipPath) {
    $output = & $SevenZipPath t $ZipPath '-bso0' '-bsp0' 2>&1
    if ($LASTEXITCODE -ne 0) { throw ('7-Zip test failed for ' + [IO.Path]::GetFileName($ZipPath) + ' (exit ' + $LASTEXITCODE + '): ' + (($output | Select-Object -Last 3) -join ' ')) }
    return 'pass'
}
function Verify-ZipArchive([string]$ZipPath, $Row, $ExpectedChildren, [byte[]]$Raw) {
    $archive = [IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $entryByName = @{}
        foreach ($entry in $archive.Entries) {
            if ($entryByName.ContainsKey($entry.FullName)) { throw ('duplicate ZIP entry: ' + $entry.FullName) }
            $entryByName[$entry.FullName] = $entry
        }
        if (!$entryByName.ContainsKey('manifest.json')) { throw 'ZIP has no manifest.json entry' }
        $reader = New-Object IO.StreamReader($entryByName['manifest.json'].Open(), [Text.Encoding]::UTF8)
        try { $manifestText = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $manifest = $manifestText | ConvertFrom-Json
        if ([int]$manifest.schemaVersion -ne 1 -or [string]$manifest.kind -ne 'dqix-package-zip') { throw 'manifest schemaVersion/kind mismatch' }
        if ([string]$manifest.source.sha256 -ne [string]$Row.SHA256) { throw ('manifest source SHA-256 differs from inventory: ' + [string]$manifest.source.sha256) }
        if ([string]$manifest.source.resourceId -ne [string]$Row.ResourceId) { throw ('manifest resourceId differs from inventory row: ' + [string]$manifest.source.resourceId) }
        if ([string]$manifest.source.originalPath -ne [string]$Row.OriginalPath) { throw ('manifest originalPath differs from inventory row: ' + [string]$manifest.source.originalPath) }
        $members = @($manifest.members)
        if ([int]$manifest.memberCount -ne $members.Count) { throw ('manifest memberCount ' + $manifest.memberCount + ' differs from members list ' + $members.Count) }
        if ($entryByName.Count -ne ($members.Count + 1)) { throw ('ZIP entry count ' + $entryByName.Count + ' differs from member count + manifest ' + ($members.Count + 1)) }
        $seenPaths = @{}
        $hashCounts = @{}
        $memberBytes = [int64]0
        foreach ($member in $members) {
            $zipPath = [string]$member.zipPath
            if ([string]::IsNullOrWhiteSpace($zipPath) -or $zipPath.StartsWith('/') -or $zipPath.Contains('\') -or $zipPath.Contains('..') -or $zipPath.Contains(':')) { throw ('unsafe manifest zipPath: ' + $zipPath) }
            if ($seenPaths.ContainsKey($zipPath)) { throw ('duplicate manifest zipPath: ' + $zipPath) }
            $seenPaths[$zipPath] = $true
            if (!$entryByName.ContainsKey($zipPath)) { throw ('ZIP lacks member entry: ' + $zipPath) }
            if ([string]$member.sha256 -notmatch '^[0-9a-f]{64}$') { throw ('manifest member sha256 is not 64-hex: ' + $zipPath) }
            $entry = $entryByName[$zipPath]
            $stream = $entry.Open()
            $buffer = New-Object IO.MemoryStream
            try { $stream.CopyTo($buffer) } finally { $stream.Dispose() }
            $bytes = $buffer.ToArray(); $buffer.Dispose()
            if ($bytes.Length -ne [int]$member.decodedBytes) { throw ('ZIP member length differs from manifest for ' + $zipPath) }
            $actualHash = Get-BytesSha256 $bytes
            if ($actualHash -cne [string]$member.sha256) { throw ('ZIP member SHA-256 differs from manifest for ' + $zipPath) }
            $memberBytes += $bytes.Length
            $key = $actualHash + '|' + $bytes.Length.ToString()
            if (!$hashCounts.ContainsKey($key)) { $hashCounts[$key] = 0 }
            $hashCounts[$key] = [int]$hashCounts[$key] + 1
        }
        if ([int64]$manifest.totalMemberBytes -ne $memberBytes) { throw ('manifest totalMemberBytes ' + $manifest.totalMemberBytes + ' differs from read member bytes ' + $memberBytes) }
        $indexedChildren = New-Object 'System.Collections.Generic.List[object]'
        foreach ($childEntry in $ExpectedChildren) {
            $childId = [string]$childEntry.ResourceId
            $suffix = $childId.Substring($childId.LastIndexOf('!') + 1)
            $number = 0
            if (![int]::TryParse($suffix, [ref]$number)) { throw ('inventory child id ' + $childId + ' has no numeric tail') }
            $indexedChildren.Add([pscustomobject]@{ Number = $number; Row = $childEntry })
        }
        $ordered = @($indexedChildren | Sort-Object Number | ForEach-Object { $_.Row })
        if ($ordered.Count -ne $members.Count) { throw ('inventory child count ' + $ordered.Count + ' differs from member count ' + $members.Count) }
        for ($i = 0; $i -lt $ordered.Count; $i++) {
            $child = $ordered[$i]; $member = $members[$i]
            if ([int]$member.index -ne $i) { throw ('manifest member index ' + $member.index + ' differs from position ' + $i) }
            $childName = [string]$child.OriginalFilename
            $memberName = [string]$member.originalName
            $nameMatches = $memberName -ceq $childName -or $memberName.EndsWith('/' + $childName)
            if (!$nameMatches -and $childName.IndexOf('?') -ge 0) {
                $leafName = $memberName.Substring($memberName.LastIndexOf('/') + 1)
                $wild = New-Object System.Text.StringBuilder
                [void]$wild.Append('^')
                $lastWasQuestion = $false
                foreach ($nameChar in $childName.ToCharArray()) {
                    if ($nameChar -eq '?') {
                        if (!$lastWasQuestion) { [void]$wild.Append('.*') }
                        $lastWasQuestion = $true
                    } else {
                        [void]$wild.Append([regex]::Escape([string]$nameChar))
                        $lastWasQuestion = $false
                    }
                }
                [void]$wild.Append('$')
                if ($leafName -match $wild.ToString()) { $nameMatches = $true }
            }
            if ($memberName.Length -gt 0 -and !$nameMatches) { throw ('member name ' + $memberName + ' differs from inventory child ' + $childName + ' at index ' + $i) }
            if ($memberName.Length -eq 0 -and $childName.Length -gt 0 -and $childName -notmatch '^\d{4}\.bin$') { throw ('unnamed member differs from named inventory child ' + $childName) }
            $childSha = ([string]$child.SHA256).ToLowerInvariant()
            $childSize = [int64]$child.Size
            $childCompressedSize = [int64]$child.CompressedSize
            $childDecompressedSize = [int64]$child.DecompressedSize
            # Inventory direct children of a package hold the stored, compressed member
            # bytes (Size/SHA256) when the member is LZ10-wrapped. The wrapper is named
            # in ParseMessage for decoded known formats, DetectedFormat is LZ10 for
            # unknown inner data, and decoded NARC children show only the decoded size.
            $childIsStoredCompressed = ([string]$child.DetectedFormat -ieq 'LZ10') -or ([string]$child.ParseMessage -match '^LZ10 wrapper') -or ($childDecompressedSize -gt 0 -and $childCompressedSize -eq $childSize -and $childDecompressedSize -ne $childSize)
            $storedMatches = $false
            if ([bool]$member.decodedFromLz10 -and [int64]$member.storedBytes -eq $childSize) {
                $offset = [int64]$member.storedOffset
                if ($offset -ge 0 -and $offset + $childSize -le $Raw.LongLength) {
                    $slice = New-Object byte[] ([int]$childSize)
                    [Array]::Copy($Raw, [int]$offset, $slice, 0, [int]$childSize)
                    if ((Get-BytesSha256 $slice) -cne $childSha) { throw ('LZ10 child ' + $childName + ' stored slice differs from inventory SHA-256') }
                    $decoded = [DqixLzDecompressor]::Decompress($slice)
                    if ($null -eq $decoded) { throw ('LZ10 child ' + $childName + ' did not decode') }
                    if ((Get-BytesSha256 $decoded) -cne ([string]$member.sha256) -or $decoded.Length -ne [int]$member.decodedBytes) { throw ('LZ10 child ' + $childName + ' decoded bytes differ from the ZIP member') }
                    $storedMatches = $true
                }
            }
            if ($childIsStoredCompressed -and !$storedMatches) { throw ('compressed inventory child ' + $childName + ' stored slice does not match the package bytes') }
            if ($childIsStoredCompressed -or ($storedMatches -and $childDecompressedSize -gt 0 -and [int]$member.decodedBytes -eq $childDecompressedSize -and $childCompressedSize -eq $childSize)) {
                if (-not [bool]$member.decodedFromLz10) { throw ('inventory LZ10 child ' + $childName + ' was not decoded in the ZIP') }
                if ($childDecompressedSize -gt 0 -and [int]$member.decodedBytes -ne $childDecompressedSize) { throw ('LZ10 child ' + $childName + ' decoded size differs from inventory decoded size') }
            } else {
                if ([int]$member.decodedBytes -ne $childSize) { throw ('member ' + $memberName + ' size differs from inventory child size at index ' + $i) }
                if (([string]$member.sha256) -cne $childSha) { throw ('member ' + $memberName + ' hash differs from inventory child at index ' + $i) }
            }
        }
        return @{ Members = $members.Count; Bytes = $memberBytes; Manifest = 'pass'; ChildHashes = 'pass' }
    } finally { $archive.Dispose() }
}

Write-Host ('checking pinned inputs: inventory=' + (Get-FileSha256 $Inventory) + ' rom=' + (Get-FileSha256 $Rom))
if ((Get-FileSha256 $Inventory) -cne $InventorySha) { throw 'Inventory SHA-256 differs from the canonical pin.' }
if ((Get-FileSha256 $Rom) -cne $RomSha) { throw 'ROM SHA-256 differs from the canonical pin.' }

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$byId = @{}
foreach ($entry in $inv.Entries) { $byId[[string]$entry.ResourceId] = $entry }
$childByParent = @{}
foreach ($entry in $inv.Entries) {
    $parent = [string]$entry.ParentResourceId
    if ([string]::IsNullOrEmpty($parent)) { continue }
    if (!$childByParent.ContainsKey($parent)) { $childByParent[$parent] = New-Object 'System.Collections.Generic.List[object]' }
    $childByParent[$parent].Add($entry)
}

# Read the package rows from the canonical ledger so row order and identities are the ledger's own.
$pkgRows = New-Object 'System.Collections.Generic.List[object]'
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Length; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        if ($f[$ci['family']] -ne 'package') { continue }
        $id = $f[$ci['resource_id']]
        if (!$byId.ContainsKey($id)) { throw ('ledger package row is missing from the inventory: ' + $id) }
        $pkgRows.Add([pscustomobject]@{ ResourceId = $id; OriginalPath = $f[$ci['original_path']]; Format = $f[$ci['format']]; Layer = $f[$ci['layer']]
            ContentSha256 = $f[$ci['content_sha256']].ToLowerInvariant(); SizeBytes = [int64]$f[$ci['size_bytes']] })
    }
} finally { $parser.Close() }
if ($OnlyIds.Count -gt 0) {
    $filtered = New-Object 'System.Collections.Generic.List[object]'
    foreach ($candidate in $pkgRows) { if ($OnlyIds -contains $candidate.ResourceId) { $filtered.Add($candidate) } }
    $pkgRows = $filtered
}
if ($MaxRows -gt 0 -and $pkgRows.Count -gt $MaxRows) {
    $limited = New-Object 'System.Collections.Generic.List[object]'
    for ($take = 0; $take -lt $MaxRows; $take++) { $limited.Add($pkgRows[$take]) }
    $pkgRows = $limited
}
Write-Host ('ledger package rows: ' + $pkgRows.Count + $(if ($OnlyIds.Count -gt 0 -or $MaxRows -gt 0) { ' (subset)' } else { '' }))
if ($OnlyIds.Count -eq 0 -and $MaxRows -eq 0 -and $pkgRows.Count -ne 8193) { throw ('expected 8193 package ledger rows, got ' + $pkgRows.Count) }

$audit = [IO.Path]::GetFullPath($AuditDir)
if (Test-Path -LiteralPath $audit) { Remove-Item -LiteralPath $audit -Recurse -Force }
[void][IO.Directory]::CreateDirectory($audit)
$stage = Join-Path $audit 'stage'; [void][IO.Directory]::CreateDirectory($stage)
$zipDir = Join-Path $audit 'zips'; [void][IO.Directory]::CreateDirectory($zipDir)

$manifestRows = New-Object 'System.Collections.Generic.List[string[]]'
$manifestColumns = @('resource_id','original_path','family','format','layer','status','reason','content_sha256','size_bytes','offset','header_hex','format_id','zip_sha256','zip_bytes','member_count','member_bytes','manifest_json','zip_reader','sevenzip_test','child_hashes','wrapper')
$passed = 0; $refused = 0; $failed = 0; $sevenPass = 0; $zipReaderPass = 0; $childPass = 0
$formatCounts = @{}

$session = [DqixResourceAccess]::Open($Rom)
try {
    $index = 0
    foreach ($ledgerRow in $pkgRows) {
        $index++
        $row = $byId[$ledgerRow.ResourceId]
        $formatCounts[[string]$row.DetectedFormat] = [int]$formatCounts[[string]$row.DetectedFormat] + 1
        $headerHex = ''; $raw = $null
        $status = 'failed'; $reason = ''; $zipSha = ''; $zipBytes = 0; $memberCount = 0; $memberBytes = 0
        $manifestJson = 'not_applicable'; $zipReader = 'not_applicable'; $sevenZip = 'not_applicable'; $childHashes = 'not_applicable'; $wrapper = ''
        $dest = Join-Path $zipDir ($index.ToString('D5') + '-' + ($row.ResourceId -replace '[^A-Za-z0-9]', '_') + '.zip')
        try {
            $file = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $row, $Workspace, $stage)
            try { $raw = [IO.File]::ReadAllBytes($file) } finally { try { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue } catch { } }
            $headerHex = Header-Hex $raw
            if ($raw.Length -ne [int64]$row.Size) { throw ('materialized length ' + $raw.Length + ' differs from inventory size ' + $row.Size) }
            $rawHash = Get-BytesSha256 $raw
            if ($rawHash -cne ([string]$row.SHA256).ToLowerInvariant()) { throw ('materialized SHA-256 ' + $rawHash + ' differs from inventory ' + $row.SHA256) }
            $src = [DqixPackageZipSource]::new()
            $src.ResourceId = [string]$row.ResourceId; $src.OriginalPath = [string]$row.OriginalPath; $src.Format = [string]$row.DetectedFormat
            $src.Layer = [string]$row.Layer; $src.Offset = [int64]$row.Offset; $src.SizeBytes = [int64]$row.Size
            $src.ExpectedSha256 = ([string]$row.SHA256).ToLowerInvariant()
            try {
                $result = [DqixPackageZip]::ReadAndWrite($raw, [string]$row.OriginalFilename, [string]$row.OriginalPath, $src, $dest)
            } catch {
                $message = Get-ExceptionMessage $_
                if ($message -match 'package has 0 members and no member files') {
                    $status = 'refused'; $reason = $message; $refused++
                } else {
                    $status = 'failed'; $reason = $message; $failed++
                    Write-Host ('FAIL ' + $row.ResourceId + ' fmt=' + $row.DetectedFormat + ' : ' + $message)
                }
                $manifestRows.Add([string[]]@($row.ResourceId, $row.OriginalPath, 'package', $row.DetectedFormat, $row.Layer, $status, $reason, ([string]$row.SHA256).ToLowerInvariant(),
                    [string]$row.Size, [string]$row.Offset, $headerHex, [string]$row.DetectedFormat, $zipSha, [string]$zipBytes, [string]$memberCount, [string]$memberBytes,
                    $manifestJson, $zipReader, $sevenZip, $childHashes, $wrapper))
                continue
            }
            $zipSha = $result.ZipSHA256; $zipBytes = $result.ZipBytes; $memberCount = $result.MemberCount; $memberBytes = $result.MemberBytes; $wrapper = $result.Wrapper
            $children = New-Object 'System.Collections.Generic.List[object]'
            if ($childByParent.ContainsKey([string]$row.ResourceId)) { $children = $childByParent[[string]$row.ResourceId] }
            $verify = Verify-ZipArchive $dest $row $children $raw
            $manifestJson = [string]$verify.Manifest
            $zipReader = 'pass'; $zipReaderPass++
            $childHashes = [string]$verify.ChildHashes; $childPass++
            $sevenZip = Test-ZipWithSevenZip $dest
            if ($sevenZip -eq 'pass') { $sevenPass++ }
            $status = 'pass'; $passed++
            $manifestRows.Add([string[]]@($row.ResourceId, $row.OriginalPath, 'package', $row.DetectedFormat, $row.Layer, $status, $reason, ([string]$row.SHA256).ToLowerInvariant(),
                [string]$row.Size, [string]$row.Offset, $headerHex, [string]$row.DetectedFormat, $zipSha, [string]$zipBytes, [string]$memberCount, [string]$memberBytes,
                $manifestJson, $zipReader, $sevenZip, $childHashes, $wrapper))
        } catch {
            $status = 'failed'; $reason = Get-ExceptionMessage $_
            if ([string]::IsNullOrEmpty($headerHex) -and $null -ne $raw -and $raw.Length -gt 0) { $headerHex = Header-Hex $raw }
            $failed++
            Write-Host ('FAIL ' + $row.ResourceId + ' fmt=' + $row.DetectedFormat + ' : ' + $reason)
            $manifestRows.Add([string[]]@($row.ResourceId, $row.OriginalPath, 'package', $row.DetectedFormat, $row.Layer, $status, $reason, ([string]$row.SHA256).ToLowerInvariant(),
                [string]$row.Size, [string]$row.Offset, $headerHex, [string]$row.DetectedFormat, $zipSha, [string]$zipBytes, [string]$memberCount, [string]$memberBytes,
                $manifestJson, $zipReader, $sevenZip, $childHashes, $wrapper))
        } finally {
            if (!$KeepAudit -and (Test-Path -LiteralPath $dest)) { try { Remove-Item -LiteralPath $dest -Force -ErrorAction SilentlyContinue } catch { } }
        }
        if (($index % 250) -eq 0 -or $index -eq $pkgRows.Count) {
            Write-Host ('progress ' + $index + '/' + $pkgRows.Count + ' pass=' + $passed + ' refused=' + $refused + ' failed=' + $failed)
        }
    }
} finally {
    $session.Dispose()
}

Write-Tsv $ManifestPath $manifestColumns $manifestRows
if (!$KeepAudit) { try { Remove-Item -LiteralPath $audit -Recurse -Force -ErrorAction SilentlyContinue } catch { } }
$elapsed = [int64]((Get-Date) - $script:StartedAt).TotalMilliseconds
$summary = 'package proof: rows=' + $pkgRows.Count + ' pass=' + $passed + ' refused=' + $refused + ' failed=' + $failed +
    ' zip_reader_pass=' + $zipReaderPass + ' sevenzip_pass=' + $sevenPass + ' child_hash_pass=' + $childPass + ' elapsed_ms=' + $elapsed
Write-Host $summary
foreach ($k in ($formatCounts.Keys | Sort-Object)) { Write-Host ('format ' + $k + ': ' + $formatCounts[$k]) }
if ($failed -ne 0) { throw ('package proof has ' + $failed + ' failed row(s); see ' + $ManifestPath) }
if (($passed + $refused) -ne $pkgRows.Count) { throw 'package proof rows do not add up' }
if ($sevenPass -ne $passed -or $zipReaderPass -ne $passed) { throw 'not every passing ZIP passed the independent checks' }
Write-Host ('PASS package common-format proof: ' + $summary + ' manifest=' + $ManifestPath)
