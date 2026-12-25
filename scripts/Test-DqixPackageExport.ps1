<#
.SYNOPSIS
Synthetic tests for package common-format export (ZIP archive of member files plus manifest.json).
.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA with no ROM. Covers NARC, PAC, GPC1, GPC2 (including compressed
members), prefixed GPC1, CountOffset, LZ10-decoded members, path-style member names, collision
disambiguation, safe stems, zero-member GPC2 named refusal with header evidence, independent ZIP
reload through System.IO.Compression.ZipFile, UTF-8 stored ZIP headers, panel, archive browser and
All Files page export hooks. Artifacts stay under %TEMP%.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (-not ('DqixPackageZip' -as [type])) {
    . (Join-Path $PSScriptRoot 'CompileAll2.ps1')
}
$run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-package-export-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name (artifacts: $run)" }
}
function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) { foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) } }
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Align4([int]$v) { return (($v + 3) -band -4) }
function Sha-Bytes([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Save-Bytes([string]$name, [byte[]]$bytes) {
    $path = Join-Path $run $name
    $dir = Split-Path -Parent $path
    if (-not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllBytes($path, $bytes)
    return $path
}
function New-Lz10([byte[]]$payload) {
    $l = New-List
    $l.Add([byte]0x10)
    $n = $payload.Length
    $l.Add([byte]($n -band 0xFF)); $l.Add([byte](($n -shr 8) -band 0xFF)); $l.Add([byte](($n -shr 16) -band 0xFF))
    $pos = 0
    while ($pos -lt $n) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $n; $j++) { $l.Add($payload[$pos]); $pos++ }
    }
    return ,([byte[]]$l.ToArray())
}
function New-Narc([string[]]$names, [object[]]$datas) {
    $payload = New-List
    $entries = New-List
    for ($i = 0; $i -lt $names.Length; $i++) {
        $d = [byte[]]$datas[$i]
        $start = $payload.Count
        Add-Bytes $payload $d
        Add-U32 $entries $start
        Add-U32 $entries $payload.Count
    }
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'; Add-U32 $btaf (12 + 8 * $names.Length); Add-U16 $btaf $names.Length; Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()
    $namesTable = New-List
    foreach ($n in $names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $namesTable.Add([byte]$nb.Length); Add-Bytes $namesTable $nb
    }
    $namesTable.Add([byte]0)
    $btnfData = New-List
    Add-U32 $btnfData 8; Add-U16 $btnfData 0; Add-U16 $btnfData 1
    Add-Bytes $btnfData $namesTable.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'; Add-U32 $btnf (8 + $btnfData.Count); Add-Bytes $btnf $btnfData.ToArray()
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'; Add-U32 $gmif (8 + $payload.Count); Add-Bytes $gmif $payload.ToArray()
    $total = 16 + $btaf.Count + $btnf.Count + $gmif.Count
    $out = New-List
    Add-Ascii $out 'NARC'
    Add-U16 $out 0xFFFE; Add-U16 $out 0x0100
    Add-U32 $out $total
    Add-U16 $out 0x10; Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray()
    Add-Bytes $out $btnf.ToArray()
    Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}
function New-NarcTree([string]$memberPath, [byte[]]$data) {
    $segments = $memberPath.Split('/')
    if ($segments.Length -lt 2) { throw 'New-NarcTree needs at least one directory segment.' }
    $dirs = $segments[0..($segments.Length - 2)]
    $leaf = $segments[$segments.Length - 1]
    $dirCount = 1 + $dirs.Length
    $blobs = New-Object 'object[]' $dirCount
    for ($d = 0; $d -lt $dirCount; $d++) {
        $blob = New-List
        if ($d -lt $dirs.Length) {
            $seg = $dirs[$d]
            $sb = [Text.Encoding]::ASCII.GetBytes($seg)
            $blob.Add([byte](0x80 -bor $sb.Length)); Add-Bytes $blob $sb
            Add-U16 $blob (0xF000 + $d + 1)
        } else {
            $lb = [Text.Encoding]::ASCII.GetBytes($leaf)
            $blob.Add([byte]$lb.Length); Add-Bytes $blob $lb
        }
        $blob.Add([byte]0)
        $blobs[$d] = [byte[]]$blob.ToArray()
    }
    $namesStart = $dirCount * 8
    $offset = $namesStart
    $offsets = New-Object int[] $dirCount
    for ($d = 0; $d -lt $dirCount; $d++) { $offsets[$d] = $offset; $offset += $blobs[$d].Length }
    $btnfData = New-List
    for ($d = 0; $d -lt $dirCount; $d++) {
        Add-U32 $btnfData $offsets[$d]
        Add-U16 $btnfData 0
        Add-U16 $btnfData $(if ($d -eq 0) { $dirCount } else { 0 })
    }
    foreach ($b in $blobs) { Add-Bytes $btnfData $b }
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'; Add-U32 $btnf (8 + $btnfData.Count); Add-Bytes $btnf $btnfData.ToArray()
    $payload = New-List
    Add-Bytes $payload $data
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'; Add-U32 $btaf 20; Add-U16 $btaf 1; Add-U16 $btaf 0
    Add-U32 $btaf 0; Add-U32 $btaf $data.Length
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'; Add-U32 $gmif (8 + $payload.Count); Add-Bytes $gmif $payload.ToArray()
    $out = New-List
    Add-Ascii $out 'NARC'
    Add-U16 $out 0xFFFE; Add-U16 $out 0x0100
    Add-U32 $out (16 + $btaf.Count + $btnf.Count + $gmif.Count)
    Add-U16 $out 0x10; Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray(); Add-Bytes $out $btnf.ToArray(); Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}
function New-Gpc1([string]$name, [byte[]]$data) {
    $nb = [Text.Encoding]::ASCII.GetBytes($name)
    $names = New-List
    Add-Bytes $names $nb
    $names.Add([byte]0)
    $namesOffset = 32
    $dataOffset = Align4 ($namesOffset + $names.Count)
    if ((($dataOffset + $data.Length) % 4) -ne 0) { throw 'GPC fixture data must end on a 4-byte boundary.' }
    $l = New-List
    Add-Ascii $l 'GPC1'
    Add-U16 $l 1; Add-U16 $l 5; Add-U16 $l ($namesOffset / 4); Add-U16 $l ($dataOffset / 4); Add-U16 $l 0; Add-U16 $l 0
    Add-U32 $l ($data.Length / 4)
    Add-U32 $l ([DqixGpcVerifier]::NameCRC([byte[]]$nb))
    Add-U32 $l 0; Add-U32 $l $data.Length
    Add-Bytes $l $names.ToArray()
    while ($l.Count -lt $dataOffset) { $l.Add([byte]0) }
    Add-Bytes $l $data
    return ,([byte[]]$l.ToArray())
}
function New-GpcMethod0([byte[]]$data) {
    $l = New-List
    Add-U32 $l ([long]$data.Length -shl 3)
    Add-Bytes $l $data
    return ,([byte[]]$l.ToArray())
}
function New-GpcMethod4Literals([byte[]]$data) {
    $l = New-List
    Add-U32 $l (([long]$data.Length -shl 3) -bor 4)
    $pos = 0
    while ($pos -lt $data.Length) {
        $take = [Math]::Min(128, $data.Length - $pos)
        $l.Add([byte]($take - 1))
        for ($j = 0; $j -lt $take; $j++) { $l.Add($data[$pos + $j]) }
        $pos += $take
    }
    return ,([byte[]]$l.ToArray())
}
function New-GpcC([string]$signature, [bool]$uncompressed, [string[]]$names, [object[]]$stored) {
    $count = $stored.Length
    $table = New-List
    $payload = New-List
    $nameBytesAll = New-List
    $previousCrc = [uint32]0
    for ($i = 0; $i -lt $count; $i++) {
        $candidate = $names[$i]
        $nb = [Text.Encoding]::ASCII.GetBytes($candidate)
        $crc = [DqixGpcVerifier]::NameCRC([byte[]]$nb)
        $suffix = 0
        while ($i -gt 0 -and [uint32]$crc -le $previousCrc) {
            $candidate = $names[$i] + '_' + $suffix
            $nb = [Text.Encoding]::ASCII.GetBytes($candidate)
            $crc = [DqixGpcVerifier]::NameCRC([byte[]]$nb)
            $suffix++
        }
        $previousCrc = [uint32]$crc
        $data = [byte[]]$stored[$i]
        while (($payload.Count % 4) -ne 0) { $payload.Add([byte]0) }
        Add-U32 $table $previousCrc
        Add-U32 $table ($payload.Count / 4)
        Add-U32 $table $data.Length
        Add-Bytes $payload $data
        Add-Bytes $nameBytesAll $nb
        $nameBytesAll.Add([byte]0)
    }
    while (($payload.Count % 4) -ne 0) { $payload.Add([byte]0) }
    while (($nameBytesAll.Count % 4) -ne 0) { $nameBytesAll.Add([byte]0) }
    $tableBytes = [byte[]]$table.ToArray()
    $namesBytes = [byte[]]$nameBytesAll.ToArray()
    $tableChunk = if ($signature -eq 'GPC2') { New-GpcMethod0 $tableBytes } else { $tableBytes }
    $namesChunk = if ($signature -eq 'GPC2') { New-GpcMethod0 $namesBytes } else { $namesBytes }
    $tableOffset = 20
    $namesOffset = $tableOffset + $tableChunk.Length
    $dataOffset = $namesOffset + $namesChunk.Length
    $flags = [long]($payload.Count / 4)
    if ($signature -eq 'GPC2' -and $uncompressed) { $flags = $flags -bor 0x10000000 }
    $out = New-List
    Add-Ascii $out $signature
    Add-U16 $out $count; Add-U16 $out ($tableOffset / 4); Add-U16 $out ($namesOffset / 4); Add-U16 $out ($dataOffset / 4)
    if ($signature -eq 'GPC2') { Add-U16 $out ($tableBytes.Length / 4); Add-U16 $out ($namesBytes.Length / 4) }
    else { Add-U16 $out 0; Add-U16 $out 0 }
    Add-U32 $out $flags
    Add-Bytes $out $tableChunk; Add-Bytes $out $namesChunk; Add-Bytes $out $payload.ToArray()
    return ,([byte[]]$out.ToArray())
}
function New-PacMany([string[]]$names, [object[]]$datas) {
    $out = New-List
    for ($i = 0; $i -lt $names.Length; $i++) {
        $data = [byte[]]$datas[$i]
        $step = [int](((80 + $data.Length) + 15) -band -16)
        $record = New-Object byte[] $step
        $nb = [Text.Encoding]::ASCII.GetBytes($names[$i])
        [Array]::Copy($nb, 0, $record, 0, $nb.Length)
        [Array]::Copy([BitConverter]::GetBytes([int]80), 0, $record, 64, 4)
        [Array]::Copy([BitConverter]::GetBytes([int]$data.Length), 0, $record, 68, 4)
        [Array]::Copy([BitConverter]::GetBytes([int]$step), 0, $record, 72, 4)
        [Array]::Copy($data, 0, $record, 80, $data.Length)
        Add-Bytes $out $record
    }
    Add-Bytes $out (New-Object byte[] 80)
    return ,([byte[]]$out.ToArray())
}
function New-CountOffset([object[]]$datas) {
    $count = $datas.Length
    $header = 4 + 4 * $count
    $l = New-List
    Add-U32 $l $count
    $cursor = $header
    for ($i = 0; $i -lt $count; $i++) { Add-U32 $l $cursor; $cursor += ([byte[]]$datas[$i]).Length }
    foreach ($d in $datas) { Add-Bytes $l ([byte[]]$d) }
    return ,([byte[]]$l.ToArray())
}
function Read-ZipBytes([string]$Path) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $byName = @{}
        foreach ($entry in $archive.Entries) {
            $stream = $entry.Open()
            $memory = New-Object IO.MemoryStream
            try { $stream.CopyTo($memory) } finally { $stream.Dispose() }
            $byName[$entry.FullName] = [pscustomobject]@{ Name = $entry.FullName; Bytes = $memory.ToArray(); Length = $entry.Length }
            $memory.Dispose()
        }
        return ,$byName
    } finally { $archive.Dispose() }
}
function Assert-PackageZip([string]$Path, [string]$Label, [int]$ExpectedMembers) {
    Assert "$Label ZIP file exists" (Test-Path -LiteralPath $Path -PathType Leaf)
    $bytes = [IO.File]::ReadAllBytes($Path)
    Assert "$Label ZIP starts with PK local header" ($bytes.Length -gt 30 -and $bytes[0] -eq 0x50 -and $bytes[1] -eq 0x4B -and $bytes[2] -eq 0x03 -and $bytes[3] -eq 0x04)
    $flags = [int]$bytes[6] -bor ([int]$bytes[7] -shl 8)
    $method = [int]$bytes[8] -bor ([int]$bytes[9] -shl 8)
    Assert "$Label ZIP uses UTF-8 names and stored method 0" (($flags -band 0x0800) -ne 0 -and $method -eq 0)
    $ascii = [Text.Encoding]::GetEncoding(28591).GetString($bytes)
    Assert "$Label ZIP has central directory and end record" ($ascii.Contains("PK$([char]1)$([char]2)") -and $ascii.Contains("PK$([char]5)$([char]6)"))
    $entries = Read-ZipBytes $Path
    Assert "$Label ZIP has manifest plus expected member entries" ($entries.ContainsKey('manifest.json') -and $entries.Count -eq ($ExpectedMembers + 1))
    $manifestText = [Text.Encoding]::UTF8.GetString([byte[]]$entries['manifest.json'].Bytes)
    $manifest = $manifestText | ConvertFrom-Json
    Assert "$Label manifest schema, kind and count" ([int]$manifest.schemaVersion -eq 1 -and [string]$manifest.kind -eq 'dqix-package-zip' -and [int]$manifest.memberCount -eq $ExpectedMembers -and @($manifest.members).Count -eq $ExpectedMembers)
    $seen = @{}
    $totalBytes = [long]0
    foreach ($member in @($manifest.members)) {
        $zipPath = [string]$member.zipPath
        Assert "$Label manifest zipPath is safe and unique: $zipPath" (-not [string]::IsNullOrEmpty($zipPath) -and -not $zipPath.StartsWith('/') -and -not $zipPath.Contains('\') -and -not $zipPath.Contains('..') -and -not $zipPath.Contains(':') -and -not $seen.ContainsKey($zipPath))
        $seen[$zipPath] = $true
        Assert "$Label ZIP has member entry: $zipPath" ($entries.ContainsKey($zipPath))
        $memberBytes = [byte[]]$entries[$zipPath].Bytes
        Assert "$Label member bytes match manifest bytes and SHA-256: $zipPath" ($memberBytes.Length -eq [int]$member.decodedBytes -and (Sha-Bytes $memberBytes) -ceq [string]$member.sha256)
        $totalBytes += $memberBytes.Length
    }
    Assert "$Label manifest totalMemberBytes matches members" ([long]$manifest.totalMemberBytes -eq $totalBytes)
    return [pscustomobject]@{ Manifest = $manifest; Entries = $entries; Hash = (Sha-Bytes $bytes) }
}
function Wait-Until([scriptblock]$Condition, [int]$TimeoutMilliseconds = 10000) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not (& $Condition) -and $watch.ElapsedMilliseconds -lt $TimeoutMilliseconds) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    [Windows.Forms.Application]::DoEvents()
    return [bool](& $Condition)
}

# ---------------------------------------------------------------------------
# Fixtures
# ---------------------------------------------------------------------------
$alpha = [Text.Encoding]::ASCII.GetBytes('alpha-payload-0123456789')
$beta = New-Object byte[] 33
for ($i = 0; $i -lt $beta.Length; $i++) { $beta[$i] = [byte](($i * 3 + 7) -band 0xFF) }
$gamma = [Text.Encoding]::ASCII.GetBytes('gamma-unicode-test-data')
$lzPayload = [Text.Encoding]::ASCII.GetBytes('lz10 decoded member payload 1234567890')
$lzBytes = New-Lz10 $lzPayload
$plain = [Text.Encoding]::ASCII.GetBytes('plain')

$narcBytes = New-Narc -names @('alpha.bin', 'beta.bin', 'gamma.txt') -datas @($alpha, $beta, $gamma)
$narcLzBytes = New-Narc -names @('packed.bin', 'plain.bin') -datas @($lzBytes, $plain)
$pathNarcBytes = New-NarcTree -memberPath 'G:/XENLON/build/map/foo.chr' -data $alpha
$pacBytes = New-PacMany -names @('sprite.bin', 'other.bin') -datas @($alpha, $beta)
$dupPacBytes = New-PacMany -names @('dup.bin', 'dup.bin') -datas @($alpha, $beta)
$gpc1Bytes = New-Gpc1 -name 'm.bin' -data ([byte[]](0x41, 0x42, 0x43, 0x44))
$prefix = [int]($gpc1Bytes.Length -shl 3)
$packedGpc1 = New-Object byte[] (4 + $gpc1Bytes.Length)
[Array]::Copy([BitConverter]::GetBytes($prefix), 0, $packedGpc1, 0, 4)
[Array]::Copy($gpc1Bytes, 0, $packedGpc1, 4, $gpc1Bytes.Length)
$gpc2Bytes = New-GpcC -signature 'GPC2' -uncompressed $false -names @('one.bin', 'two.bin') -stored @((New-GpcMethod0 $alpha), (New-GpcMethod4Literals $beta))
$countBytes = New-CountOffset -datas @($alpha, $beta)
$emptyGpc2 = [byte[]](0x47, 0x50, 0x43, 0x32, 0x00, 0x00, 0x05, 0x00, 0x06, 0x00, 0x07, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00)
$emptyHeader = '47 50 43 32 00 00 05 00 06 00 07 00 00 00 00 00'
Assert 'synthetic zero-member GPC2 fixture has the documented 28-byte header' ($emptyGpc2.Length -eq 28 -and [DqixPackageZip]::HeaderHex($emptyGpc2, 16) -ceq $emptyHeader)

function New-Source([string]$id, [string]$path, [string]$format, [long]$offset, [byte[]]$raw, [string]$sha = '') {
    $source = [DqixPackageZipSource]::new()
    $source.ResourceId = $id; $source.OriginalPath = $path; $source.Format = $format; $source.Layer = 'rom'; $source.Offset = $offset; $source.SizeBytes = $raw.Length
    if ([string]::IsNullOrEmpty($sha)) { $source.ExpectedSha256 = Sha-Bytes $raw } else { $source.ExpectedSha256 = $sha }
    return $source
}
function Assert-RefusalMessage([string]$Label, [string]$Actual, [string]$Pattern) {
    Assert "$Label names the refusal reason" ($Actual -match $Pattern)
}

# ---------------------------------------------------------------------------
# 1. Direct exporter across every package family
# ---------------------------------------------------------------------------
$outDir = Join-Path $run 'direct-out'; [void][IO.Directory]::CreateDirectory($outDir)
$narcPath = Join-Path $outDir 'demo.zip'
$narcSource = New-Source 'fat:100' 'data/data/demo.narc' 'NARC' 4096 $narcBytes
$narcResult = [DqixPackageZip]::ReadAndWrite($narcBytes, 'demo.narc', 'data/data/demo.narc', $narcSource, $narcPath)
$narcZip = Assert-PackageZip $narcPath 'NARC' 3
Assert 'NARC result hash and bytes match the written ZIP' ($narcResult.ZipSHA256 -ceq $narcZip.Hash -and $narcResult.ZipBytes -eq ([IO.FileInfo]::new($narcPath)).Length -and $narcResult.MemberCount -eq 3)
Assert 'NARC manifest names the source and inventory metadata' ($narcZip.Manifest.containerKind -eq 'NARC' -and $narcZip.Manifest.source.resourceId -eq 'fat:100' -and $narcZip.Manifest.source.originalPath -eq 'data/data/demo.narc' -and $narcZip.Manifest.source.sha256 -ceq (Sha-Bytes $narcBytes) -and $narcZip.Manifest.source.inventoryOffset -eq 4096)
Assert 'NARC members keep their bytes and names' ((Sha-Bytes ([byte[]]$narcZip.Entries['alpha.bin'].Bytes)) -ceq (Sha-Bytes $alpha) -and (Sha-Bytes ([byte[]]$narcZip.Entries['beta.bin'].Bytes)) -ceq (Sha-Bytes $beta) -and (Sha-Bytes ([byte[]]$narcZip.Entries['gamma.txt'].Bytes)) -ceq (Sha-Bytes $gamma))

$lzPath = Join-Path $outDir 'lz.zip'
[void][DqixPackageZip]::ReadAndWrite($narcLzBytes, 'lz.narc', 'lz.narc', (New-Source 'fat:101' 'lz.narc' 'NARC' 0 $narcLzBytes), $lzPath)
$lzZip = Assert-PackageZip $lzPath 'LZ10 NARC' 2
$lzEntry = @($lzZip.Manifest.members | Where-Object { $_.originalName -eq 'packed.bin' })[0]
Assert 'LZ10-decoded member is stored decoded and flagged in the manifest' ((Sha-Bytes ([byte[]]$lzZip.Entries['packed.bin'].Bytes)) -ceq (Sha-Bytes $lzPayload) -and $lzEntry.decodedFromLz10 -eq $true -and $lzEntry.compression -eq 'LZ10' -and [int]$lzEntry.decodedBytes -eq $lzPayload.Length)

$pathNarcPath = Join-Path $outDir 'path.zip'
$pathNarcResult = [DqixPackageZip]::ReadAndWrite($pathNarcBytes, 'G:/XENLON/build/map/foo.chr', 'data/data/map.narc', (New-Source 'fat:102' 'data/data/map.narc' 'NARC' 0 $pathNarcBytes), $pathNarcPath)
$pathZip = Assert-PackageZip $pathNarcPath 'Path-name NARC' 1
Assert 'Full-path member name is preserved in the manifest and sanitised in the ZIP path' ($pathZip.Manifest.members[0].originalName -eq 'G:/XENLON/build/map/foo.chr' -and $pathZip.Manifest.members[0].zipPath -eq 'G_/XENLON/build/map/foo.chr' -and $pathNarcResult.ZipSHA256 -ceq $pathZip.Hash)

$pacPath = Join-Path $outDir 'pac.zip'
$pacSource = New-Source 'fat:103' 'data/data/demo.pac' 'PAC' 8192 $pacBytes
$pacResult = [DqixPackageZip]::ReadAndWrite($pacBytes, 'demo.pac', 'data/data/demo.pac', $pacSource, $pacPath)
$pacZip = Assert-PackageZip $pacPath 'PAC' 2
Assert 'PAC members keep names, bytes and source metadata' ($pacZip.Manifest.containerKind -eq 'PAC' -and $pacResult.MemberCount -eq 2 -and (Sha-Bytes ([byte[]]$pacZip.Entries['sprite.bin'].Bytes)) -ceq (Sha-Bytes $alpha) -and (Sha-Bytes ([byte[]]$pacZip.Entries['other.bin'].Bytes)) -ceq (Sha-Bytes $beta))

$dupPacPath = Join-Path $outDir 'dup.zip'
$dupPacResult = [DqixPackageZip]::ReadAndWrite($dupPacBytes, 'dup.pac', 'dup.pac', (New-Source 'fat:104' 'dup.pac' 'PAC' 0 $dupPacBytes), $dupPacPath)
$dupZip = Assert-PackageZip $dupPacPath 'Duplicate-name PAC' 2
$dupNames = @($dupZip.Manifest.members | ForEach-Object { $_.zipPath })
$dupFlags = @($dupZip.Manifest.members | ForEach-Object { [bool]$_.renamedForCollision })
Assert 'Duplicate member names get unique ZIP paths with the second marked renamed' ($dupNames.Count -eq 2 -and $dupNames[0] -eq 'dup.bin' -and $dupNames[1] -eq 'dup-2.bin' -and $dupFlags[0] -eq $false -and $dupFlags[1] -eq $true -and $dupPacResult.MemberCount -eq 2)

$gpc1Path = Join-Path $outDir 'gpc1.zip'
$gpc1Result = [DqixPackageZip]::ReadAndWrite($gpc1Bytes, 'demo.gpc', 'demo.gpc', (New-Source 'fat:105' 'demo.gpc' 'GPC1' 0 $gpc1Bytes), $gpc1Path)
$gpc1Zip = Assert-PackageZip $gpc1Path 'GPC1' 1
Assert 'GPC1 member keeps its bytes and manifest container kind' ($gpc1Zip.Manifest.containerKind -eq 'GPC1' -and $gpc1Result.MemberCount -eq 1 -and (Sha-Bytes ([byte[]]$gpc1Zip.Entries['m.bin'].Bytes)) -ceq (Sha-Bytes ([byte[]](0x41, 0x42, 0x43, 0x44))))

$packedPath = Join-Path $outDir 'packed-gpc1.zip'
$packedResult = [DqixPackageZip]::ReadAndWrite($packedGpc1, 'packed.gp1', 'packed.gp1', (New-Source 'fat:106' 'packed.gp1' 'GPC1' 0 $packedGpc1), $packedPath)
$packedZip = Assert-PackageZip $packedPath 'Prefixed GPC1' 1
Assert 'Prefixed GPC1 keeps the inner member bytes and records its container kind' ($packedZip.Manifest.containerKind -match '^(prefixed-)?GPC1$' -and $packedZip.Manifest.wrapper -eq $packedResult.Wrapper -and (Sha-Bytes ([byte[]]$packedZip.Entries['m.bin'].Bytes)) -ceq (Sha-Bytes ([byte[]](0x41, 0x42, 0x43, 0x44))))
$lzGpc1Path = Join-Path $outDir 'lz-gpc1.zip'
$lzGpc1 = New-Lz10 $gpc1Bytes
$lzGpc1Result = [DqixPackageZip]::ReadAndWrite($lzGpc1, 'wrapped.gpc', 'wrapped.gpc', (New-Source 'fat:110' 'wrapped.gpc' 'GPC1' 0 $lzGpc1), $lzGpc1Path)
$lzGpc1Zip = Assert-PackageZip $lzGpc1Path 'LZ10-wrapped GPC1' 1
Assert 'LZ10-wrapped GPC1 records the LZ10 wrapper and keeps the member bytes' ($lzGpc1Zip.Manifest.containerKind -eq 'GPC1' -and $lzGpc1Zip.Manifest.wrapper -eq 'LZ10' -and $lzGpc1Result.Wrapper -eq 'LZ10' -and (Sha-Bytes ([byte[]]$lzGpc1Zip.Entries['m.bin'].Bytes)) -ceq (Sha-Bytes ([byte[]](0x41, 0x42, 0x43, 0x44))))

$gpc2Path = Join-Path $outDir 'gpc2.zip'
$gpc2Result = [DqixPackageZip]::ReadAndWrite($gpc2Bytes, 'demo.gp2', 'demo.gp2', (New-Source 'fat:107' 'demo.gp2' 'GPC2' 0 $gpc2Bytes), $gpc2Path)
$gpc2Zip = Assert-PackageZip $gpc2Path 'GPC2' 2
Assert 'GPC2 compressed members are stored decoded with compression evidence' ($gpc2Zip.Manifest.containerKind -eq 'GPC2' -and $gpc2Result.MemberCount -eq 2 -and (Sha-Bytes ([byte[]]$gpc2Zip.Entries['one.bin'].Bytes)) -ceq (Sha-Bytes $alpha) -and (Sha-Bytes ([byte[]]$gpc2Zip.Entries['two.bin'].Bytes)) -ceq (Sha-Bytes $beta))
$gpc2Members = @($gpc2Zip.Manifest.members | ForEach-Object { $_.originalName + ':' + $_.compression })
Assert 'GPC2 manifest records each member compression method' ($gpc2Members[0] -eq 'one.bin:method-0' -and $gpc2Members[1] -eq 'two.bin:method-4')

$countPath = Join-Path $outDir 'count.zip'
$countResult = [DqixPackageZip]::ReadAndWrite($countBytes, 'count.pac', 'count.pac', (New-Source 'fat:108' 'count.pac' 'CountOffset' 0 $countBytes), $countPath)
$countZip = Assert-PackageZip $countPath 'CountOffset' 2
Assert 'CountOffset members are unnamed and keep their bytes in order' ($countZip.Manifest.containerKind -eq 'CountOffset' -and $countResult.MemberCount -eq 2 -and $countZip.Manifest.members[0].originalName -eq '' -and $countZip.Manifest.members[0].zipPath -eq '0000.bin' -and $countZip.Manifest.members[1].zipPath -eq '0001.bin' -and (Sha-Bytes ([byte[]]$countZip.Entries['0000.bin'].Bytes)) -ceq (Sha-Bytes $alpha) -and (Sha-Bytes ([byte[]]$countZip.Entries['0001.bin'].Bytes)) -ceq (Sha-Bytes $beta))

# ---------------------------------------------------------------------------
# 2. Named refusals and export safety rules
# ---------------------------------------------------------------------------
$emptyPath = Join-Path $outDir 'empty.zip'
$emptyMessage = ''
try { [void][DqixPackageZip]::ReadAndWrite($emptyGpc2, 'empty.gp2', 'data/data/scenario/D06G0.gp2', (New-Source 'fat:6638' 'data/data/scenario/D06G0.gp2' 'GPC2' 171801600 $emptyGpc2), $emptyPath) }
catch { $emptyMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
Assert-RefusalMessage 'Zero-member GPC2 export refusal' $emptyMessage ('GPC2 package has 0 members and no member files to package \(format id GPC2; inventory offset 171801600; header bytes ' + [regex]::Escape($emptyHeader) + '\)')
Assert 'Zero-member GPC2 refusal writes no ZIP and leaves no partial file' (-not (Test-Path -LiteralPath $emptyPath) -and @(Get-ChildItem -LiteralPath $outDir -Filter '*.partial-*' -ErrorAction SilentlyContinue).Count -eq 0)

$unknownMessage = ''
try { [void][DqixPackageZip]::ReadAndWrite([byte[]](1, 2, 3, 4), 'plain.bin', 'plain.bin', (New-Source 'fat:109' 'plain.bin' 'unknown' 0 ([byte[]](1, 2, 3, 4))), (Join-Path $outDir 'unknown.zip')) }
catch { $unknownMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
Assert-RefusalMessage 'Unknown package header refusal' $unknownMessage 'Not a supported package: format id unknown; header bytes 01 02 03 04'
Assert 'Unknown package refusal writes no ZIP' (-not (Test-Path -LiteralPath (Join-Path $outDir 'unknown.zip')))

$shaMessage = ''
try { [void][DqixPackageZip]::ReadAndWrite($narcBytes, 'demo.narc', 'demo.narc', (New-Source 'fat:100' 'demo.narc' 'NARC' 0 $narcBytes ('0' * 64)), (Join-Path $outDir 'bad-sha.zip')) }
catch { $shaMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
Assert-RefusalMessage 'Source SHA-256 mismatch refusal' $shaMessage 'Package source SHA-256 .* differs from the inventory SHA-256'
Assert 'Source SHA-256 refusal writes no ZIP' (-not (Test-Path -LiteralPath (Join-Path $outDir 'bad-sha.zip')))

$missingFolderMessage = ''
try { [void][DqixPackageZip]::ReadAndWrite($narcBytes, 'demo.narc', 'demo.narc', $narcSource, (Join-Path $run 'missing-folder\none.zip')) }
catch { $missingFolderMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
Assert-RefusalMessage 'Missing destination folder refusal' $missingFolderMessage 'destination folder must already exist'

$overwriteMessage = ''
try { [void][DqixPackageZip]::ReadAndWrite($narcBytes, 'demo.narc', 'demo.narc', $narcSource, $narcPath) }
catch { $overwriteMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
Assert-RefusalMessage 'Existing ZIP destination refusal' $overwriteMessage 'already holds|already exists'
Assert 'Existing ZIP destination keeps the original bytes and leaves no partial file' ((Sha-Bytes ([IO.File]::ReadAllBytes($narcPath))) -ceq $narcZip.Hash -and @(Get-ChildItem -LiteralPath $outDir -Filter '*.partial-*' -ErrorAction SilentlyContinue).Count -eq 0)

Assert 'SafeStem sanitises invalid filename characters' ([DqixPackageZip]::SafeStem('ms04_??anatos.gp2') -eq 'ms04___anatos')
Assert 'SafeStem prefixes reserved Windows device names' ([DqixPackageZip]::SafeStem('CON.gp2') -eq '_CON' -and [DqixPackageZip]::SafeStem('com1.pac') -eq '_com1' -and [DqixPackageZip]::SafeStem('nul') -eq '_nul')
Assert 'SafeStem falls back for empty or separator names' ([DqixPackageZip]::SafeStem('') -eq 'package' -and [DqixPackageZip]::SafeStem('a/b/c.gp2') -eq 'c' -and [DqixPackageZip]::SafeStem('..') -eq 'package')
Assert 'SafeStem trims long stems to 96 characters' (([DqixPackageZip]::SafeStem(('x' * 140) + '.gp2')).Length -le 96)
Assert 'IsPackageRow accepts package category and supported formats only' ([DqixPackageZip]::IsPackageRow('package', 'unknown') -and [DqixPackageZip]::IsPackageRow('texture-member', 'NARC') -and [DqixPackageZip]::IsPackageRow('rom', 'CountOffset') -and -not [DqixPackageZip]::IsPackageRow('texture-member', 'BNCG'))
Assert 'HeaderHex renders uppercase bytes and (empty) for no bytes' ([DqixPackageZip]::HeaderHex([byte[]](0xAB, 0x01), 16) -eq 'AB 01' -and [DqixPackageZip]::HeaderHex($null, 16) -eq '(empty)')

# ---------------------------------------------------------------------------
# 3. Package panel: ZIP button, GPC2, prefixed GPC1, CountOffset, empty refusal, raw export kept
# ---------------------------------------------------------------------------
$panelRoot = Join-Path $run 'panel-root'; [void][IO.Directory]::CreateDirectory($panelRoot)
[IO.File]::WriteAllBytes((Join-Path $panelRoot 'demo.narc'), $narcBytes)
[IO.File]::WriteAllBytes((Join-Path $panelRoot 'one.gp2'), $gpc2Bytes)
[IO.File]::WriteAllBytes((Join-Path $panelRoot 'packed.gp1'), $packedGpc1)
[IO.File]::WriteAllBytes((Join-Path $panelRoot 'count.pac'), $countBytes)
[IO.File]::WriteAllBytes((Join-Path $panelRoot 'empty.gp2'), $emptyGpc2)
$panelOut = Join-Path $run 'panel-out'; [void][IO.Directory]::CreateDirectory($panelOut)
$panel = [DqixPackagePanel]::new($panelRoot)
try {
    Assert 'Package panel exposes the ExportPackageZip button' (@($panel.Controls.Find('ExportPackageZip', $true)).Count -ge 1)
    $panel.SelectPackagePath((Join-Path $panelRoot 'demo.narc'))
    Assert 'Package panel loads the NARC fixture' (Wait-Until { $panel.MemberCount -eq 3 })
    $panelRawOut = Join-Path $run 'panel-raw'; [void][IO.Directory]::CreateDirectory($panelRawOut)
    $rawDir = $panel.ExportMembersTo($panelRawOut)
    Assert 'Package panel raw member export still writes every raw member' (@(Get-ChildItem -LiteralPath $rawDir -File -Recurse).Count -eq 3)
    $panelZipHash = $panel.ExportZipTo((Join-Path $panelOut 'panel-narc.zip'))
    $panelNarc = Assert-PackageZip (Join-Path $panelOut 'panel-narc.zip') 'Panel NARC' 3
    Assert 'Package panel ZIP writes, records and hashes its result' ($panel.LastZipResult -ne $null -and $panelZipHash -ceq $panelNarc.Hash -and $panel.StatusText -match 'Wrote package ZIP' -and $panel.LastZipResult.MemberCount -eq 3)

    $panel.SelectPackagePath((Join-Path $panelRoot 'one.gp2'))
    Assert 'Package panel loads the GPC2 fixture' (Wait-Until { $panel.MemberCount -eq 2 -and $panel.SelectedContainerKind -eq 'GPC2' })
    $panelGpc2Hash = $panel.ExportZipTo((Join-Path $panelOut 'panel-gpc2.zip'))
    $panelGpc2 = Assert-PackageZip (Join-Path $panelOut 'panel-gpc2.zip') 'Panel GPC2' 2
    Assert 'Package panel GPC2 ZIP writes decoded members' ($panelGpc2Hash -ceq $panelGpc2.Hash -and $panelGpc2.Manifest.containerKind -eq 'GPC2' -and (Sha-Bytes ([byte[]]$panelGpc2.Entries['one.bin'].Bytes)) -ceq (Sha-Bytes $alpha) -and (Sha-Bytes ([byte[]]$panelGpc2.Entries['two.bin'].Bytes)) -ceq (Sha-Bytes $beta))

    $panel.SelectPackagePath((Join-Path $panelRoot 'packed.gp1'))
    Assert 'Package panel loads the prefixed GPC1 fixture' (Wait-Until { $panel.MemberCount -eq 1 -and $panel.SelectedContainerKind -match 'GPC1' })
    [void]$panel.ExportZipTo((Join-Path $panelOut 'panel-packed.zip'))
    $panelPacked = Assert-PackageZip (Join-Path $panelOut 'panel-packed.zip') 'Panel prefixed GPC1' 1
    Assert 'Package panel prefixed GPC1 ZIP records its kind and wrapper' ($panelPacked.Manifest.containerKind -match '^(prefixed-)?GPC1$' -and $panel.LastZipResult.Wrapper -eq $panelPacked.Manifest.wrapper)

    $panel.SelectPackagePath((Join-Path $panelRoot 'count.pac'))
    Assert 'Package panel loads the CountOffset fixture' (Wait-Until { $panel.MemberCount -eq 2 -and $panel.SelectedContainerKind -match '^count\+offset$' })
    [void]$panel.ExportZipTo((Join-Path $panelOut 'panel-count.zip'))
    $panelCount = Assert-PackageZip (Join-Path $panelOut 'panel-count.zip') 'Panel CountOffset' 2
    Assert 'Package panel CountOffset ZIP names its container' ($panelCount.Manifest.containerKind -eq 'CountOffset')

    $panel.SelectPackagePath((Join-Path $panelRoot 'empty.gp2'))
    Assert 'Package panel reports the empty GPC2 refusal' (Wait-Until { $panel.LastError -match 'A package with no members is not a package' })
    $panelEmptyMessage = ''
    try { [void]$panel.ExportZipTo((Join-Path $panelOut 'panel-empty.zip')) }
    catch { $panelEmptyMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
    Assert-RefusalMessage 'Package panel zero-member GPC2 refusal' $panelEmptyMessage ('GPC2 package has 0 members and no member files to package \(format id GPC2; header bytes ' + [regex]::Escape($emptyHeader) + '\)')
    Assert 'Package panel zero-member refusal writes no ZIP' (-not (Test-Path -LiteralPath (Join-Path $panelOut 'panel-empty.zip')))
} finally { $panel.Dispose() }

# ---------------------------------------------------------------------------
# 4. Archive browser: top-level package row ZIP export and refusal
# ---------------------------------------------------------------------------
$browserOkRoot = Join-Path $run 'browser-ok-root'; [void][IO.Directory]::CreateDirectory($browserOkRoot)
[IO.File]::WriteAllBytes((Join-Path $browserOkRoot 'demo.narc'), $narcBytes)
$browserOut = Join-Path $run 'browser-out'; [void][IO.Directory]::CreateDirectory($browserOut)
$browser = [DqixAllFilesBrowser]::new(64)
try {
    $browser.LoadFromRoot($browserOkRoot)
    $browser.SelectIndex(0)
    Assert 'Archive browser exposes the ExportArchiveZip button' (@($browser.Controls.Find('ExportArchiveZip', $true)).Count -ge 1)
    Assert 'Archive browser control report lists ExportArchiveZip' ($browser.ArchiveControlReport().Contains('ExportArchiveZip='))
    $browserZip = [DqixPackageZip]::SafeStem('browser-narc') + '.zip'
    $browserZipPath = Join-Path $browserOut $browserZip
    $browserHash = $browser.ExportSelectedArchiveZip($browserZipPath)
    $browserResult = Assert-PackageZip $browserZipPath 'Browser NARC' 3
    Assert 'Archive browser ZIP export writes and hashes the package' ($browserHash -ceq $browserResult.Hash -and $browser.StatusText -match 'wrote package ZIP' -and $browserResult.Manifest.source.originalPath -eq 'demo.narc')
    Assert 'Archive browser keeps raw/member export controls' (@($browser.Controls.Find('ExportWholeArchive', $true)).Count -ge 1 -and @($browser.Controls.Find('ExportArchiveMemberPng', $true)).Count -ge 1)
} finally { $browser.Dispose() }

$browserEmptyRoot = Join-Path $run 'browser-empty-root'; [void][IO.Directory]::CreateDirectory($browserEmptyRoot)
[IO.File]::WriteAllBytes((Join-Path $browserEmptyRoot 'empty.gp2'), $emptyGpc2)
$browserEmpty = [DqixAllFilesBrowser]::new(64)
try {
    $browserEmpty.LoadFromRoot($browserEmptyRoot)
    $browserEmpty.SelectIndex(0)
    $emptyBrowserZip = Join-Path $browserOut 'browser-empty.zip'
    $emptyBrowserHash = $browserEmpty.ExportSelectedArchiveZip($emptyBrowserZip)
    Assert 'Archive browser refuses the zero-member GPC2 by name with header evidence' ($null -eq $emptyBrowserHash -and $browserEmpty.StatusText -match 'package ZIP export refused: GPC2 package has 0 members' -and $browserEmpty.StatusText -match [regex]::Escape($emptyHeader) -and -not (Test-Path -LiteralPath $emptyBrowserZip))
} finally { $browserEmpty.Dispose() }

$browserPlainRoot = Join-Path $run 'browser-plain-root'; [void][IO.Directory]::CreateDirectory($browserPlainRoot)
[IO.File]::WriteAllBytes((Join-Path $browserPlainRoot 'plain.bin'), [byte[]](1, 2, 3, 4))
$browserPlain = [DqixAllFilesBrowser]::new(64)
try {
    $browserPlain.LoadFromRoot($browserPlainRoot)
    $browserPlain.SelectIndex(0)
    $plainBrowserZip = Join-Path $browserOut 'browser-plain.zip'
    $plainBrowserHash = $browserPlain.ExportSelectedArchiveZip($plainBrowserZip)
    Assert 'Archive browser refuses a non-package row by name' ($null -eq $plainBrowserHash -and $browserPlain.StatusText -match 'package ZIP export refused: Not a supported package' -and -not (Test-Path -LiteralPath $plainBrowserZip))
} finally { $browserPlain.Dispose() }

# ---------------------------------------------------------------------------
# 5. All Files page: one minimal synthetic NDS ROM and package inventory rows
# ---------------------------------------------------------------------------
$rootNames = @('demo.narc', 'path.narc', 'demo.pac', 'dup.pac', 'demo.gpc', 'packed.gp1', 'demo.gp2', 'count.pac', 'empty.gp2', 'plain.bin')
$rootDatas = @($narcBytes, $pathNarcBytes, $pacBytes, $dupPacBytes, $gpc1Bytes, $packedGpc1, $gpc2Bytes, $countBytes, $emptyGpc2, [byte[]](1, 2, 3, 4))
$rootSub = New-List
foreach ($n in $rootNames) { $nb = [Text.Encoding]::ASCII.GetBytes($n); $rootSub.Add([byte]$nb.Length); Add-Bytes $rootSub $nb }
$rootSub.Add([byte]0)
$fnt = New-List
Add-U32 $fnt 16; Add-U16 $fnt 0; Add-U16 $fnt 1
Add-U32 $fnt (16 + $rootSub.Count); Add-U16 $fnt 8; Add-U16 $fnt 0
Add-Bytes $fnt $rootSub.ToArray()
$fntBytes = [byte[]]$fnt.ToArray()
$fileData = New-Object 'object[]' $rootDatas.Length
for ($i = 0; $i -lt $rootDatas.Length; $i++) { $fileData[$i] = [byte[]]$rootDatas[$i] }
$arm9 = New-Object byte[] 0x40; $arm7 = New-Object byte[] 0x40
for ($i = 0; $i -lt 0x40; $i++) { $arm9[$i] = [byte](0xA0 + ($i % 16)); $arm7[$i] = [byte](0x50 + ($i % 16)) }
$y9 = New-Object byte[] 32; [Array]::Copy([BitConverter]::GetBytes([int]9), 0, $y9, 24, 4)
$fntOff = 0x2A0
$fatOff = Align4 ($fntOff + $fntBytes.Length)
$dataStart = Align4 ($fatOff + 8 * $fileData.Length)
$cursor = $dataStart
$fatEntries = New-List
$starts = New-Object int[] $fileData.Length
for ($i = 0; $i -lt $fileData.Length; $i++) {
    $d = [byte[]]$fileData[$i]
    $starts[$i] = $cursor
    Add-U32 $fatEntries $cursor
    $cursor += $d.Length
    Add-U32 $fatEntries $cursor
}
$fatBytes = [byte[]]$fatEntries.ToArray()
$rom = New-Object byte[] $cursor
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('DQIXTEST'), 0, $rom, 0, 8)
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $rom, 12, 4)
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $rom, 16, 2)
function Set-RomU32([byte[]]$b, [int]$off, [long]$v) { [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4) }
Set-RomU32 $rom 0x20 0x200; Set-RomU32 $rom 0x2C $arm9.Length
Set-RomU32 $rom 0x30 0x240; Set-RomU32 $rom 0x3C $arm7.Length
Set-RomU32 $rom 0x40 $fntOff; Set-RomU32 $rom 0x44 $fntBytes.Length
Set-RomU32 $rom 0x48 $fatOff; Set-RomU32 $rom 0x4C $fatBytes.Length
Set-RomU32 $rom 0x50 0x280; Set-RomU32 $rom 0x54 $y9.Length
Set-RomU32 $rom 0x68 0
[Array]::Copy($arm9, 0, $rom, 0x200, $arm9.Length)
[Array]::Copy($arm7, 0, $rom, 0x240, $arm7.Length)
[Array]::Copy($y9, 0, $rom, 0x280, $y9.Length)
[Array]::Copy($fntBytes, 0, $rom, $fntOff, $fntBytes.Length)
[Array]::Copy($fatBytes, 0, $rom, $fatOff, $fatBytes.Length)
for ($i = 0; $i -lt $fileData.Length; $i++) { $d = [byte[]]$fileData[$i]; [Array]::Copy($d, 0, $rom, $starts[$i], $d.Length) }
$romPath = Save-Bytes 'rom\allfiles-rom.nds' $rom
$workspace = Join-Path $run 'allfiles-ws'; [void][IO.Directory]::CreateDirectory($workspace)
$formats = @('NARC', 'NARC', 'PAC', 'PAC', 'GPC1', 'GPC1', 'GPC2', 'CountOffset', 'GPC2', 'unknown')
$entries = [Collections.Generic.List[object]]::new()
for ($i = 0; $i -lt $rootNames.Length; $i++) {
    $name = $rootNames[$i]
    $fmt = $formats[$i]
    $cat = if ($i -lt 9) { 'package' } else { 'texture-member' }
    $entries.Add([ordered]@{
        OriginalFilename = $name; ResourceId = ('fat:' + $i); SourceContainer = 'ROM'; OriginalPath = $name
        Offset = $starts[$i]; CompressedSize = $rootDatas[$i].Length; DecompressedSize = $rootDatas[$i].Length
        DetectedFormat = $fmt; DetectionConfidence = 'verified'; ResourceCategory = $cat
        ParentResourceId = ''; ChildCount = 0; ExtractionAvailability = 'on-demand'; ParsingStatus = 'parsed'
        IdentificationStatus = 'identified'; WorkspacePath = ''; Size = $rootDatas[$i].Length
        SHA256 = (Sha-Bytes ([byte[]]$rootDatas[$i])); Signature = ''; ParseMessage = ''; DuplicateOf = ''; Depth = 0; Layer = 'rom'; Note = ''
    })
}
$inventory = [ordered]@{ SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; Entries = $entries }
$invPath = Save-Bytes 'allfiles-ws\UNIVERSAL_INVENTORY\universal-inventory.json' ([Text.Encoding]::UTF8.GetBytes(($inventory | ConvertTo-Json -Depth 6)))
$pageForm = New-Object Windows.Forms.Form
$pageForm.Name = 'PackageExportTestForm'; $pageForm.ShowInTaskbar = $false; $pageForm.StartPosition = 'Manual'
$pageForm.Location = New-Object Drawing.Point(-20000, -20000); $pageForm.Size = New-Object Drawing.Size(1360, 900)
$page = [Dqix.Working.AllFilesPage]::new()
$pageForm.Controls.Add($page)
try {
    [void]$pageForm.Handle; [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()
    $page.SetWorkspace($workspace)
    $page.SetInventoryPath($invPath)
    $page.SetRomPath($romPath)
    Assert 'All Files page loads the synthetic package inventory' ($page.LoadInventory($invPath) -and $page.IsLoaded -and $page.Inventory.Entries.Count -eq $rootNames.Length)
    Assert 'All Files row selection enables Export ZIP for a package row and disables it for a non-package row' ($page.SelectRowById('fat:0') -and (@($page.Controls.Find('ExportPackageZip', $true))[0].Enabled) -and $page.SelectRowById('fat:9') -and -not (@($page.Controls.Find('ExportPackageZip', $true))[0].Enabled))
    Assert 'All Files page keeps the raw Extract selected button' (@($page.Controls.Find('ExtractSelectedFiles', $true)).Count -ge 1)

    $allOut = Join-Path $run 'allfiles-out'; [void][IO.Directory]::CreateDirectory($allOut)
    $expectedCounts = @(3, 1, 2, 2, 1, 1, 2, 2)
    for ($i = 0; $i -lt 8; $i++) {
        $row = $page.Inventory.Find('fat:' + $i)
        $dest = Join-Path $allOut ('pkg-' + $i + '.zip')
        $hash = $page.ExportPackageZip($row, $dest)
        $zip = Assert-PackageZip $dest ('All Files ' + $formats[$i] + ' row ' + $i) $expectedCounts[$i]
        Assert ('All Files row ' + $i + ' ZIP hash, source identity and status') ($hash -ceq $zip.Hash -and $zip.Manifest.source.resourceId -eq $row.ResourceId -and $zip.Manifest.source.sha256 -ceq ([string]$row.SHA256).ToLowerInvariant() -and $page.StatusText -match 'All Files: exported package ZIP')
    }
    $allPathZip = Assert-PackageZip (Join-Path $allOut 'pkg-1.zip') 'All Files path-name NARC' 1
    Assert 'All Files path-name row keeps the full original name and safe ZIP path' ($allPathZip.Manifest.members[0].originalName -eq 'G:/XENLON/build/map/foo.chr' -and $allPathZip.Manifest.members[0].zipPath -eq 'G_/XENLON/build/map/foo.chr')
    $allEmptyRow = $page.Inventory.Find('fat:8')
    $allEmptyMessage = ''
    try { [void]$page.ExportPackageZip($allEmptyRow, (Join-Path $allOut 'pkg-empty.zip')) }
    catch { $allEmptyMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
    Assert-RefusalMessage 'All Files zero-member GPC2 row refusal' $allEmptyMessage ('GPC2 package has 0 members and no member files to package \(format id GPC2; inventory offset ' + $allEmptyRow.Offset + '; header bytes ' + [regex]::Escape($emptyHeader) + '\)')
    Assert 'All Files zero-member row refusal writes no ZIP' (-not (Test-Path -LiteralPath (Join-Path $allOut 'pkg-empty.zip')))
    $allPlainRow = $page.Inventory.Find('fat:9')
    $allPlainMessage = ''
    try { [void]$page.ExportPackageZip($allPlainRow, (Join-Path $allOut 'pkg-plain.zip')) }
    catch { $allPlainMessage = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message } }
    Assert-RefusalMessage 'All Files non-package row refusal' $allPlainMessage 'Package ZIP export supports NARC, PAC, GPC1, GPC2 and CountOffset package rows; this row is unknown'
    Assert 'All Files IsPackageRow matches the row category and format' ($page.IsPackageRow($page.Inventory.Find('fat:0')) -and -not $page.IsPackageRow($allPlainRow))
} finally { $page.Dispose(); $pageForm.Dispose() }

Write-Output ('PASS: ' + $checks.Count + ' package-export assertions. Artifacts: ' + $run)
