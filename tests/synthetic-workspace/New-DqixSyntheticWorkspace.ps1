# Deterministic synthetic workspace generator.
#
# Builds a complete prepared-workspace fixture for the DQIX asset explorer from a single
# integer seed. Every byte is original synthetic content: no game data, no ROM, no derived
# assets. The output uses the same layout and contracts as a real preparation, so the normal
# discovery and startup path accepts it.
#
# Determinism contract:
#   - output is byte-identical for the same seed on Windows and Linux,
#   - no timestamps, random GUIDs or machine paths appear in generated files,
#   - all text files use UTF-8 without BOM and LF line endings,
#   - paths inside generated files use forward slashes only.
#
# Usage:
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/synthetic-workspace/New-DqixSyntheticWorkspace.ps1 -OutputPath J:/dqix-synthetic-workspace/run1 -Seed 20270102
#
# The workspace contains synthetic-expected.json: the generator's own computed expectations
# (counts, statistics sums, relationships, file hashes) for tests to check the app against.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [int]$Seed = 20270102,
    [switch]$Force
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:GeneratorName = 'DQIX Synthetic Workspace Generator/1.0'
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Invariant = [System.Globalization.CultureInfo]::InvariantCulture
$script:Files = New-Object 'System.Collections.Generic.Dictionary[string,byte[]]'
$script:ExportRows = New-Object 'System.Collections.Generic.List[object]'
$script:ExportCounter = 0

function Get-Inv([object]$Value) {
    if ($null -eq $Value) { return '' }
    return [Convert]::ToString($Value, $script:Invariant)
}

# ---------------------------------------------------------------------------
# Deterministic pseudo-random source (xorshift32; state derived only from seed)
# ---------------------------------------------------------------------------
$script:RngState = [uint32](([uint64]($Seed -band 0x7FFFFFFF) -bxor [uint64]2654435769) -band [uint64]4294967295)
if ($script:RngState -eq 0) { $script:RngState = [uint32]0x6D2B79F5 }
function Next-SynthUInt32 {
    $x = [uint64]$script:RngState
    $x = $x -bxor (($x -shl 13) -band [uint64]4294967295)
    $x = $x -bxor ($x -shr 17)
    $x = $x -bxor (($x -shl 5) -band [uint64]4294967295)
    $script:RngState = [uint32]($x -band [uint64]4294967295)
    return $script:RngState
}
function Next-SynthRange([int]$Min, [int]$Max) {
    $v = [uint64](Next-SynthUInt32)
    $span = [uint64]($Max - $Min + 1)
    return $Min + [int]($v % $span)
}

# ---------------------------------------------------------------------------
# Hashes and text encoding helpers
# ---------------------------------------------------------------------------
function Get-Sha256Hex([byte[]]$Bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash($Bytes)
        return ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}
function Get-TextBytes([string]$Text) { return ,$script:Utf8.GetBytes($Text) }
function Get-HashOfText([string]$Text) { return Get-Sha256Hex (Get-TextBytes $Text) }
function Add-SynthFile([string]$RelativePath, [byte[]]$Bytes) {
    if ($RelativePath.Contains('\')) { throw "Generated path must use forward slashes: $RelativePath" }
    $script:Files[$RelativePath] = $Bytes
}

# ---------------------------------------------------------------------------
# Deterministic JSON writer (ordered keys, LF, ASCII-safe escaping)
# ---------------------------------------------------------------------------
function ConvertTo-SynthJsonString([string]$Text) {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    foreach ($ch in $Text.ToCharArray()) {
        $code = [int]$ch
        if ($code -eq 34) { [void]$sb.Append('\"') }
        elseif ($code -eq 92) { [void]$sb.Append('\\') }
        elseif ($code -eq 8) { [void]$sb.Append('\b') }
        elseif ($code -eq 12) { [void]$sb.Append('\f') }
        elseif ($code -eq 10) { [void]$sb.Append('\n') }
        elseif ($code -eq 13) { [void]$sb.Append('\r') }
        elseif ($code -eq 9) { [void]$sb.Append('\t') }
        elseif ($code -lt 32 -or $code -gt 126) {
            [void]$sb.Append('\u' + $code.ToString('x4', $script:Invariant))
        }
        else { [void]$sb.Append($ch) }
    }
    [void]$sb.Append('"')
    return $sb.ToString()
}
function ConvertTo-SynthJsonAt([object]$Value, [int]$Depth) {
    if ($null -eq $Value) { return 'null' }
    if ($Value -is [string]) { return ConvertTo-SynthJsonString $Value }
    if ($Value -is [bool]) { if ($Value) { return 'true' } else { return 'false' } }
    if ($Value -is [int] -or $Value -is [long] -or $Value -is [uint32] -or $Value -is [uint64] -or
        $Value -is [int16] -or $Value -is [uint16] -or $Value -is [byte]) {
        return [Convert]::ToString($Value, $script:Invariant)
    }
    if ($Value -is [double] -or $Value -is [single] -or $Value -is [decimal]) {
        return [Convert]::ToString($Value, $script:Invariant)
    }
    $pad = ' ' * ($Depth * 2)
    $padInner = ' ' * (($Depth + 1) * 2)
    if ($Value -is [System.Collections.IDictionary]) {
        if ($Value.Count -eq 0) { return '{}' }
        $parts = New-Object 'System.Collections.Generic.List[string]'
        foreach ($key in $Value.Keys) {
            $encoded = ConvertTo-SynthJsonAt $Value[$key] ($Depth + 1)
            $parts.Add($padInner + (ConvertTo-SynthJsonString ([string]$key)) + ': ' + $encoded)
        }
        return "{`n" + [string]::Join(",`n", $parts.ToArray()) + "`n" + $pad + '}'
    }
    if ($Value -is [System.Collections.IEnumerable]) {
        $parts = New-Object 'System.Collections.Generic.List[string]'
        foreach ($item in $Value) {
            $parts.Add($padInner + (ConvertTo-SynthJsonAt $item ($Depth + 1)))
        }
        if ($parts.Count -eq 0) { return '[]' }
        return "[`n" + [string]::Join(",`n", $parts.ToArray()) + "`n" + $pad + ']'
    }
    throw "Unsupported JSON value type: $($Value.GetType().FullName)"
}
function ConvertTo-SynthJson([object]$Value) { return ConvertTo-SynthJsonAt $Value 0 }

# ---------------------------------------------------------------------------
# Deterministic RFC 4180 CSV writer (quoted fields, LF, UTF-8 no BOM)
# ---------------------------------------------------------------------------
function ConvertTo-SynthCsvField([string]$Text) {
    return '"' + $Text.Replace('"', '""') + '"'
}
function ConvertTo-SynthCsv($Headers, $Rows) {
    $sb = New-Object System.Text.StringBuilder
    $first = $true
    foreach ($header in $Headers) {
        if (!$first) { [void]$sb.Append(',') }
        [void]$sb.Append((ConvertTo-SynthCsvField ([string]$header)))
        $first = $false
    }
    [void]$sb.Append("`n")
    foreach ($row in $Rows) {
        for ($i = 0; $i -lt $Headers.Count; $i++) {
            if ($i -gt 0) { [void]$sb.Append(',') }
            [void]$sb.Append((ConvertTo-SynthCsvField (Get-Inv $row[$i])))
        }
        [void]$sb.Append("`n")
    }
    return $sb.ToString()
}
function New-SynthCsvRow($Headers, $Map) {
    $row = New-Object 'System.Collections.Generic.List[object]'
    foreach ($header in $Headers) {
        if (!$Map.Contains($header)) { throw "CSV column not supplied: $header" }
        $row.Add($Map[$header])
    }
    return ,$row.ToArray()
}

# ---------------------------------------------------------------------------
# PNG writer: stored (uncompressed) zlib blocks, deterministic on every runtime
# ---------------------------------------------------------------------------
# Nitro headers and payloads are little-endian; PNG chunks and CRC/Adler words stay big-endian.
function Set-SynthU16([byte[]]$Buffer, [int]$At, [uint64]$Value) {
    $Buffer[$At] = [byte]($Value -band 0xFF)
    $Buffer[$At + 1] = [byte](($Value -shr 8) -band 0xFF)
}
function Set-SynthU32([byte[]]$Buffer, [int]$At, [uint64]$Value) {
    $Buffer[$At] = [byte]($Value -band 0xFF)
    $Buffer[$At + 1] = [byte](($Value -shr 8) -band 0xFF)
    $Buffer[$At + 2] = [byte](($Value -shr 16) -band 0xFF)
    $Buffer[$At + 3] = [byte](($Value -shr 24) -band 0xFF)
}
function Add-SynthBe32([System.Collections.Generic.List[byte]]$List, [uint64]$Value) {
    [void]$List.Add([byte](($Value -shr 24) -band 0xFF))
    [void]$List.Add([byte](($Value -shr 16) -band 0xFF))
    [void]$List.Add([byte](($Value -shr 8) -band 0xFF))
    [void]$List.Add([byte]($Value -band 0xFF))
}
function Get-SynthCrc32([byte[]]$Bytes) {
    $crc = [uint64]4294967295
    foreach ($b in $Bytes) {
        $crc = $crc -bxor [uint64]$b
        for ($k = 0; $k -lt 8; $k++) {
            if (($crc -band 1) -ne 0) {
                $crc = (($crc -shr 1) -bxor [uint64]3988292384) -band [uint64]4294967295
            }
            else { $crc = $crc -shr 1 }
        }
    }
    return [uint32](($crc -bxor [uint64]4294967295) -band [uint64]4294967295)
}
function Get-SynthAdler32([byte[]]$Bytes) {
    $a = [uint64]1; $b = [uint64]0
    foreach ($byteValue in $Bytes) {
        $a = ($a + [uint64]$byteValue) % 65521
        $b = ($b + $a) % 65521
    }
    return [uint32](($b -shl 16) -bor $a)
}
function Add-SynthPngChunk([System.Collections.Generic.List[byte]]$Out, [string]$Type, [byte[]]$Data) {
    $dataLen = 0
    if ($null -ne $Data) { $dataLen = $Data.Length }
    Add-SynthBe32 $Out ([uint64]$dataLen)
    $typeBytes = [System.Text.Encoding]::ASCII.GetBytes($Type)
    foreach ($b in $typeBytes) { [void]$Out.Add($b) }
    $crcBytes = New-Object 'System.Collections.Generic.List[byte]'
    foreach ($b in $typeBytes) { [void]$crcBytes.Add($b) }
    if ($null -ne $Data) { foreach ($b in $Data) { [void]$Out.Add($b); [void]$crcBytes.Add($b) } }
    Add-SynthBe32 $Out ([uint64](Get-SynthCrc32 $crcBytes.ToArray()))
}
function New-SynthPng([int]$Width, [int]$Height, [byte[]]$Rgba) {
    $raw = New-Object 'System.Collections.Generic.List[byte]'
    for ($y = 0; $y -lt $Height; $y++) {
        [void]$raw.Add([byte]0)
        $offset = $y * $Width * 4
        for ($i = 0; $i -lt ($Width * 4); $i++) { [void]$raw.Add($Rgba[$offset + $i]) }
    }
    $rawBytes = $raw.ToArray()
    $idat = New-Object 'System.Collections.Generic.List[byte]'
    [void]$idat.Add([byte]0x78); [void]$idat.Add([byte]0x01)
    $position = 0
    $total = $rawBytes.Length
    do {
        $blockLength = [Math]::Min(65535, $total - $position)
        $final = 0
        if ($position + $blockLength -ge $total) { $final = 1 }
        [void]$idat.Add([byte]$final)
        $nlen = $blockLength -bxor 0xFFFF
        [void]$idat.Add([byte]($blockLength -band 0xFF))
        [void]$idat.Add([byte](($blockLength -shr 8) -band 0xFF))
        [void]$idat.Add([byte]($nlen -band 0xFF))
        [void]$idat.Add([byte](($nlen -shr 8) -band 0xFF))
        for ($i = 0; $i -lt $blockLength; $i++) { [void]$idat.Add($rawBytes[$position + $i]) }
        $position += $blockLength
    } while ($position -lt $total)
    $adler = Get-SynthAdler32 $rawBytes
    Add-SynthBe32 $idat ([uint64]$adler)
    $out = New-Object 'System.Collections.Generic.List[byte]'
    foreach ($b in [byte[]]@(137, 80, 78, 71, 13, 10, 26, 10)) { [void]$out.Add($b) }
    $ihdr = New-Object 'System.Collections.Generic.List[byte]'
    Add-SynthBe32 $ihdr ([uint64]$Width)
    Add-SynthBe32 $ihdr ([uint64]$Height)
    [void]$ihdr.Add([byte]8); [void]$ihdr.Add([byte]6)
    [void]$ihdr.Add([byte]0); [void]$ihdr.Add([byte]0); [void]$ihdr.Add([byte]0)
    Add-SynthPngChunk $out 'IHDR' $ihdr.ToArray()
    Add-SynthPngChunk $out 'IDAT' $idat.ToArray()
    Add-SynthPngChunk $out 'IEND' (New-Object byte[] 0)
    return ,$out.ToArray()
}
function New-SynthTexturePixels([byte[]]$Texels, [int[]]$Palette) {
    $width = 8; $height = 8
    $rgba = New-Object byte[] ($width * $height * 4)
    for ($p = 0; $p -lt ($width * $height); $p++) {
        $packed = $Texels[$p -shr 1]
        if (($p -band 1) -eq 0) { $index = $packed -band 0x0F } else { $index = ($packed -shr 4) -band 0x0F }
        $color = $Palette[$index]
        $r5 = ($color -shr 10) -band 0x1F
        $g5 = ($color -shr 5) -band 0x1F
        $b5 = $color -band 0x1F
        $offset = $p * 4
        $rgba[$offset] = [byte](($r5 -shl 3) -bor ($r5 -shr 2))
        $rgba[$offset + 1] = [byte](($g5 -shl 3) -bor ($g5 -shr 2))
        $rgba[$offset + 2] = [byte](($b5 -shl 3) -bor ($b5 -shr 2))
        if ($index -eq 0) { $rgba[$offset + 3] = [byte]0 } else { $rgba[$offset + 3] = [byte]255 }
    }
    return ,$rgba
}
function Get-SynthPixelHash([int]$Width, [int]$Height, [byte[]]$Rgba) {
    $buffer = New-Object 'System.Collections.Generic.List[byte]'
    [void]$buffer.Add([byte]($Width -band 0xFF))
    [void]$buffer.Add([byte](($Width -shr 8) -band 0xFF))
    [void]$buffer.Add([byte](($Width -shr 16) -band 0xFF))
    [void]$buffer.Add([byte](($Width -shr 24) -band 0xFF))
    [void]$buffer.Add([byte]($Height -band 0xFF))
    [void]$buffer.Add([byte](($Height -shr 8) -band 0xFF))
    [void]$buffer.Add([byte](($Height -shr 16) -band 0xFF))
    [void]$buffer.Add([byte](($Height -shr 24) -band 0xFF))
    foreach ($b in $Rgba) { [void]$buffer.Add($b) }
    return Get-Sha256Hex $buffer.ToArray()
}

# ---------------------------------------------------------------------------
# Synthetic Nitro-style binary builders (same layouts as tests/qa, original content)
# ---------------------------------------------------------------------------
function Set-SynthAscii([byte[]]$Buffer, [int]$At, [string]$Text) {
    $bytes = [System.Text.Encoding]::ASCII.GetBytes($Text)
    [Buffer]::BlockCopy($bytes, 0, $Buffer, $At, [Math]::Min($bytes.Length, 16))
}
function New-SynthModel([string]$ModelName, [string]$TextureName) {
    $bmd = New-Object byte[] 0x220
    Set-SynthAscii $bmd 0 'BMD0'
    Set-SynthU16 $bmd 4 0xFEFF
    Set-SynthU16 $bmd 6 2
    Set-SynthU32 $bmd 8 0x220
    Set-SynthU16 $bmd 0x0C 0x10
    Set-SynthU16 $bmd 0x0E 1
    Set-SynthU32 $bmd 0x10 0x14
    Set-SynthAscii $bmd 0x14 'MDL0'
    Set-SynthU32 $bmd 0x18 0x20C
    $bmd[0x1C] = 0; $bmd[0x1D] = 1
    Set-SynthU16 $bmd 0x1E 0x28
    Set-SynthU16 $bmd 0x20 8
    Set-SynthU16 $bmd 0x22 0x10
    Set-SynthU32 $bmd 0x24 0x17F
    Set-SynthU32 $bmd 0x28 0x00010045
    Set-SynthU16 $bmd 0x2C 4
    Set-SynthU16 $bmd 0x2E 8
    Set-SynthU32 $bmd 0x30 0x30
    Set-SynthAscii $bmd 0x34 $ModelName
    $model = 0x44
    Set-SynthU32 $bmd ($model + 0x00) 0x1DC
    Set-SynthU32 $bmd ($model + 0x04) 0x1C4
    Set-SynthU32 $bmd ($model + 0x08) 0x110
    Set-SynthU32 $bmd ($model + 0x0C) 0x70
    Set-SynthU32 $bmd ($model + 0x10) 0
    $bmd[$model + 0x17] = 1
    $bmd[$model + 0x18] = 1
    $bmd[$model + 0x19] = 1
    Set-SynthU16 $bmd ($model + 0x24) 4
    Set-SynthU16 $bmd ($model + 0x26) 1
    Set-SynthU16 $bmd ($model + 0x28) 2
    Set-SynthU16 $bmd ($model + 0x2A) 1
    $nodes = $model + 0x40
    $bmd[$nodes] = 0; $bmd[$nodes + 1] = 1
    Set-SynthU16 $bmd ($nodes + 2) 0x28
    Set-SynthU16 $bmd ($nodes + 4) 8
    Set-SynthU16 $bmd ($nodes + 6) 0x10
    Set-SynthU32 $bmd ($nodes + 8) 0x17F
    Set-SynthU32 $bmd ($nodes + 0x0C) 0x00010045
    Set-SynthU16 $bmd ($nodes + 0x10) 4
    Set-SynthU16 $bmd ($nodes + 0x12) 8
    Set-SynthU32 $bmd ($nodes + 0x14) 0x28
    Set-SynthAscii $bmd ($nodes + 0x18) 'root'
    Set-SynthU16 $bmd ($nodes + 0x28) 7
    $shapes = $model + 0x70
    $bmd[$shapes] = 0; $bmd[$shapes + 1] = 1
    Set-SynthU16 $bmd ($shapes + 2) 0x28
    Set-SynthU16 $bmd ($shapes + 4) 8
    Set-SynthU16 $bmd ($shapes + 6) 0x10
    Set-SynthU32 $bmd ($shapes + 8) 0x17F
    Set-SynthU32 $bmd ($shapes + 0x0C) 0x00010045
    Set-SynthU16 $bmd ($shapes + 0x10) 4
    Set-SynthU16 $bmd ($shapes + 0x12) 8
    Set-SynthU32 $bmd ($shapes + 0x14) 0x28
    Set-SynthAscii $bmd ($shapes + 0x18) 'body'
    $shape = 0xDC
    Set-SynthU16 $bmd ($shape + 0x02) 0x10
    Set-SynthU32 $bmd ($shape + 0x08) 0x10
    Set-SynthU32 $bmd ($shape + 0x0C) 60
    $commands = $shape + 0x10
    $bmd[$commands] = 0x40
    $bmd[$commands + 1] = 0x22
    $bmd[$commands + 2] = 0x23
    $bmd[$commands + 3] = 0x22
    Set-SynthU32 $bmd ($commands + 4) 1
    $second = $commands + 24
    $bmd[$second] = 0x23
    $bmd[$second + 1] = 0x22
    $bmd[$second + 2] = 0x23
    $bmd[$second + 3] = 0x00
    Set-SynthU32 $bmd ($second + 4) 0x1000
    Set-SynthU32 $bmd ($second + 16) (0x1000 -bor (0x1000 -shl 16))
    $third = $second + 24
    $bmd[$third] = 0x00
    $bmd[$third + 1] = 0x00
    $bmd[$third + 2] = 0x23
    $bmd[$third + 3] = 0x41
    Set-SynthU32 $bmd ($third + 4) 0x1000
    $list = $model + 0x110
    Set-SynthU16 $bmd $list 0x58
    Set-SynthU16 $bmd ($list + 2) 0x8C
    $materials = $list + 4
    $bmd[$materials] = 0; $bmd[$materials + 1] = 1
    Set-SynthU16 $bmd ($materials + 2) 0x28
    Set-SynthU16 $bmd ($materials + 4) 8
    Set-SynthU16 $bmd ($materials + 6) 0x10
    Set-SynthU32 $bmd ($materials + 8) 0x17F
    Set-SynthU32 $bmd ($materials + 0x0C) 0x00010045
    Set-SynthU16 $bmd ($materials + 0x10) 4
    Set-SynthU16 $bmd ($materials + 0x12) 8
    Set-SynthU32 $bmd ($materials + 0x14) 0x2C
    Set-SynthAscii $bmd ($materials + 0x18) 'skin'
    $material = $list + 0x2C
    Set-SynthU16 $bmd ($material + 0x02) 0x2C
    Set-SynthU32 $bmd ($material + 0x04) 0x7FFF7FFF
    Set-SynthU32 $bmd ($material + 0x0C) 0x001F0000
    Set-SynthU32 $bmd ($material + 0x18) ([uint64]4294967295)
    Set-SynthU16 $bmd ($material + 0x1E) 0x1FCE
    Set-SynthU16 $bmd ($material + 0x20) 8
    Set-SynthU16 $bmd ($material + 0x22) 8
    Set-SynthU32 $bmd ($material + 0x24) 0x1000
    Set-SynthU32 $bmd ($material + 0x28) 0x1000
    $pairing = $list + 0x58
    $bmd[$pairing] = 0; $bmd[$pairing + 1] = 1
    Set-SynthU16 $bmd ($pairing + 0x0C) 0
    Set-SynthU16 $bmd ($pairing + 0x10) 4
    Set-SynthU16 $bmd ($pairing + 0x14) 0x6F
    $bmd[$pairing + 0x16] = 1
    Set-SynthAscii $bmd ($pairing + 0x18) $TextureName
    $palettePairing = 0x1E0
    $bmd[$palettePairing] = 0; $bmd[$palettePairing + 1] = 1
    Set-SynthU16 $bmd ($palettePairing + 0x0C) 0
    Set-SynthU16 $bmd ($palettePairing + 0x10) 4
    Set-SynthU16 $bmd ($palettePairing + 0x14) (($palettePairing + 0x17) - $list)
    $bmd[$palettePairing + 0x16] = 1
    Set-SynthAscii $bmd ($palettePairing + 0x18) 'palette_0'
    $renderCommands = 0x208
    $bmd[$renderCommands] = 0x06; $bmd[$renderCommands + 1] = 0; $bmd[$renderCommands + 2] = 0; $bmd[$renderCommands + 3] = 0
    $bmd[$renderCommands + 4] = 0x04; $bmd[$renderCommands + 5] = 0
    $bmd[$renderCommands + 6] = 0x05; $bmd[$renderCommands + 7] = 0
    $bmd[$renderCommands + 8] = 0x01
    return ,$bmd
}
function New-SynthBank([string]$TextureName, [int[]]$Palette, [byte[]]$Texels) {
    $tex = 20
    $paletteSize = 512
    $texLength = 0xB0 + $paletteSize
    $b = New-Object byte[] ($tex + $texLength)
    Set-SynthAscii $b 0 'BTX0'
    Set-SynthU16 $b 4 0xFEFF
    Set-SynthU32 $b 8 $b.Length
    Set-SynthU16 $b 12 16
    Set-SynthU16 $b 14 1
    Set-SynthU32 $b 16 $tex
    Set-SynthAscii $b $tex 'TEX0'
    Set-SynthU32 $b ($tex + 4) $texLength
    Set-SynthU16 $b ($tex + 0x0E) 0x3C
    Set-SynthU32 $b ($tex + 0x14) 0x90
    Set-SynthU16 $b ($tex + 0x30) 64
    Set-SynthU32 $b ($tex + 0x34) 0x68
    Set-SynthU32 $b ($tex + 0x38) 0xB0
    $textureDictionary = $tex + 0x3C
    $b[$textureDictionary] = 0; $b[$textureDictionary + 1] = 1
    Set-SynthU16 $b ($textureDictionary + 0x10) 8
    Set-SynthU16 $b ($textureDictionary + 0x12) 8
    Set-SynthU32 $b ($textureDictionary + 0x14) ((3 -shl 26) -bor (1 -shl 29))
    Set-SynthAscii $b ($textureDictionary + 0x1C) $TextureName
    $paletteDictionary = $tex + 0x68
    $b[$paletteDictionary] = 0; $b[$paletteDictionary + 1] = 1
    Set-SynthU16 $b ($paletteDictionary + 0x10) 4
    Set-SynthU16 $b ($paletteDictionary + 0x14) 22
    Set-SynthAscii $b ($paletteDictionary + 0x18) 'palette_0'
    for ($i = 0; $i -lt 32; $i++) { $b[$tex + 0x90 + $i] = $Texels[$i] }
    for ($i = 0; $i -lt 16; $i++) { Set-SynthU16 $b ($tex + 0xB0 + 2 * $i) ([uint64]$Palette[$i]) }
    return ,$b
}
function New-SynthClip([int]$Frames) {
    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($stream)
    try {
        $section = 0x14
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('BCA0'))
        $writer.Write([uint16]0xFEFF)
        $writer.Write([uint16]0)
        $writer.Write([uint32]0)
        $writer.Write([uint16]0x10)
        $writer.Write([uint16]1)
        $writer.Write([uint32]$section)
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('JNT0'))
        $writer.Write([uint32]0)
        $name = New-Object byte[] 16
        [Array]::Copy([System.Text.Encoding]::ASCII.GetBytes('idle'), $name, 4)
        $dictionary = 0x28
        $writer.Write([byte]0); $writer.Write([byte]1)
        $writer.Write([uint16]$dictionary); $writer.Write([uint16]0)
        $writer.Write([uint16]0x10)
        $writer.Write([uint32]0)
        $writer.Write([uint32]0x00080004)
        $writer.Write([uint16]4); $writer.Write([uint16]8)
        $writer.Write([uint32](8 + $dictionary))
        $writer.Write($name)
        $trackOffset = 0x16
        $trackSize = 4 + 12 + 4 + 24
        $pivotOffset = $trackOffset + $trackSize
        $basisOffset = $pivotOffset + 6
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('J')); $writer.Write([byte]0)
        $writer.Write([System.Text.Encoding]::ASCII.GetBytes('AC'))
        $writer.Write([uint16]$Frames); $writer.Write([uint16]1)
        $writer.Write([int32]0)
        $writer.Write([uint32]$pivotOffset); $writer.Write([uint32]$basisOffset)
        $writer.Write([uint16]$trackOffset)
        $writer.Write([uint16]0x3938); $writer.Write([byte]0); $writer.Write([byte]0)
        for ($i = 0; $i -lt 3; $i++) { $writer.Write([int32]0x1000) }
        $writer.Write([uint16]0x8000); $writer.Write([uint16]0)
        for ($i = 0; $i -lt 3; $i++) { $writer.Write([int32]0x1000); $writer.Write([int32]0) }
        $writer.Write([uint16]0); $writer.Write([int16]4096); $writer.Write([int16]0)
        for ($i = 0; $i -lt 10; $i++) { $writer.Write([byte]0) }
        $writer.Flush()
        $bytes = $stream.ToArray()
        Set-SynthU32 $bytes 8 ([uint64]$bytes.Length)
        Set-SynthU32 $bytes ($section + 4) ([uint64]($bytes.Length - $section))
        return ,$bytes
    }
    finally { $writer.Dispose(); $stream.Dispose() }
}

# ---------------------------------------------------------------------------
# Export inventory rows
# ---------------------------------------------------------------------------
function Add-SynthExportRow([string]$Parent, [string]$Source, [string]$Path, [string]$Signature,
    [string]$Extension, [byte[]]$Bytes, [string]$Status, [string]$CanonicalId, [string]$Detail) {
    $script:ExportCounter++
    $id = 'f' + $script:ExportCounter.ToString('D6', $script:Invariant)
    $row = [ordered]@{
        Id = $id; Parent = $Parent; Source = $Source; Path = $Path; Signature = $Signature
        Extension = $Extension; Bytes = $Bytes.Length; SHA256 = (Get-Sha256Hex $Bytes)
        Status = $Status; CanonicalId = $CanonicalId; Detail = $Detail
    }
    $script:ExportRows.Add($row)
    return $id
}

# ---------------------------------------------------------------------------
# Generated record definitions (original synthetic content)
# ---------------------------------------------------------------------------
$monsterDefs = @(
    [ordered]@{ Number = 1; Name = 'Synth Blob'; Stem = 'blob'; Model = 'synth_blob'; Bestiary = 901; Case = 'normal' },
    [ordered]@{ Number = 2; Name = 'Synth Sentinel'; Stem = 'sentinel'; Model = 'synth_sentinel'; Bestiary = 902; Case = 'normal' },
    [ordered]@{ Number = 3; Name = 'Synth Ember'; Stem = 'ember'; Model = 'synth_ember'; Bestiary = 903; Case = 'normal' },
    [ordered]@{ Number = 4; Name = 'Synth Gale'; Stem = 'gale'; Model = 'synth_gale'; Bestiary = 904; Case = 'normal' },
    [ordered]@{ Number = 5; Name = 'Synth Phantom'; Stem = 'phantom'; Model = 'synth_absent'; Bestiary = 905; Case = 'missing' },
    [ordered]@{ Number = 6; Name = 'Synth Cipher'; Stem = 'cipher'; Model = 'synth_cipher'; Bestiary = 906; Case = 'unsupported' }
)
$equipmentDefs = @(
    [ordered]@{ EntityId = 'equipment:0001'; EquipmentId = 1; ItemId = 2001; EntryIndex = 0; Name = 'Synth Blade'; Category = 'Weapon'; CategoryLetter = 'a'; Stem = 'equip_blade'; TextureName = 'equip_blade'; LinkedItem = 'item:0002' },
    [ordered]@{ EntityId = 'equipment:0002'; EquipmentId = 2; ItemId = 2002; EntryIndex = 1; Name = 'Synth Ward'; Category = 'Armour'; CategoryLetter = 'b'; Stem = 'equip_ward'; TextureName = 'equip_ward'; LinkedItem = 'item:0001' }
)
$itemDefs = @(
    [ordered]@{ EntityId = 'item:0001'; ItemId = 1001; Name = 'Synth Herb'; Category = 'Consumable'; Stem = 'item_herb'; TextureName = 'item_herb'; Occurrences = 1; LinkedEquipment = 'equipment:0002' },
    [ordered]@{ EntityId = 'item:0002'; ItemId = 1002; Name = 'Synth Crystal'; Category = 'Material'; Stem = 'item_crystal'; TextureName = 'item_crystal'; Occurrences = 2; LinkedEquipment = 'equipment:0001' }
)

# ---------------------------------------------------------------------------
# Build binary assets, PNG previews and export inventory
# ---------------------------------------------------------------------------
$textureResults = New-Object 'System.Collections.Generic.List[object]'
$textureByKey = @{}

function New-SynthTextureAsset([string]$Key, [string]$Category, [string]$Subcategory, [string]$TextureName,
    [string]$BankRel, [string]$Source, [string]$OriginalId, [string]$AssetPrefix,
    [string]$ModelRel, [scriptblock]$ModelProvider) {
    # Palette and 4bpp texel grid generated from the seed.
    $palette = New-Object int[] 16
    $palette[0] = 0
    for ($i = 1; $i -lt 16; $i++) {
        $r = Next-SynthRange 0 31
        $g = Next-SynthRange 0 31
        $b = Next-SynthRange 0 31
        $palette[$i] = ($r -shl 10) -bor ($g -shl 5) -bor $b
    }
    $texels = New-Object byte[] 32
    for ($i = 0; $i -lt 32; $i++) {
        $low = Next-SynthRange 1 15
        $high = Next-SynthRange 1 15
        $texels[$i] = [byte]($low -bor ($high -shl 4))
    }
    $bankBytes = New-SynthBank $TextureName $palette $texels
    $bankHash = Get-Sha256Hex $bankBytes
    $rgba = New-SynthTexturePixels $texels $palette
    $pngBytes = New-SynthPng 8 8 $rgba
    $pixelHash = Get-SynthPixelHash 8 8 $rgba
    $assetId = $AssetPrefix + '_' + $pixelHash.Substring(0, 16)
    $assetPath = "textures/$Category/$assetId.png"
    $thumbPath = "thumbnails/$assetId.png"

    $modelInfo = $null
    if ($null -ne $ModelProvider) {
        $modelInfo = & $ModelProvider
    }
    $sourcePath = $BankRel
    $sourceSha = $bankHash
    $metadataJson = ''
    $bindings = 'synthetic:icon'
    if ($null -ne $modelInfo) {
        $sourcePath = $ModelRel
        $sourceSha = $modelInfo.ModelHash
        $metadata = [ordered]@{
            SchemaVersion = 1
            Source = $Source
            SourceSHA256 = $modelInfo.ModelHash
            Kind = 'nitro-texture'
            DecodedRelativePath = $ModelRel
            DecodedSHA256 = $modelInfo.ModelHash
            NativeLayout = 'synthetic 8x8; 4bpp indexed'
            Bindings = "$ModelRel #MDL0:0:model:0:material:0"
            Width = 8
            Height = 8
            PalettePath = $BankRel
            PaletteSHA256 = $bankHash
            Synthetic = $true
        }
        $metadataJson = ConvertTo-SynthJson $metadata
        $bindings = "$ModelRel #MDL0:0:model:0:material:0"
    }
    else {
        # Non-model texture rows still carry valid JSON metadata with no DecodedRelativePath, so
        # the model index skips them instead of attempting to parse an empty string as model metadata.
        $metadata = [ordered]@{
            SchemaVersion = 1
            Source = $Source
            SourceSHA256 = $bankHash
            Kind = 'synthetic-texture'
            PalettePath = $BankRel
            PaletteSHA256 = $bankHash
            Synthetic = $true
        }
        $metadataJson = ConvertTo-SynthJson $metadata
    }

    $commonSource = $Source
    $stableKey = Get-HashOfText ("synthetic|" + $OriginalId + "|" + $TextureName + "|" + $Category)
    $asset = [ordered]@{
        Key = $Key; AssetId = $assetId; Category = $Category; Subcategory = $Subcategory
        TextureName = $TextureName; Path = $assetPath; ThumbnailPath = $thumbPath
        PixelHash = $pixelHash; Source = $commonSource; SourcePath = $sourcePath
        SourceSHA256 = $sourceSha; OriginalId = $OriginalId; Layout = 'synthetic 8x8; 4bpp indexed'
        PalettePath = $BankRel; Bindings = $bindings; ReplacementMetadata = $metadataJson
        StableSourceKey = $stableKey; NamespaceId = 'synthetic:texture:' + $Key
        Width = 8; Height = 8; OccurrenceCount = 0; BankRel = $BankRel; BankHash = $bankHash
        ModelRel = $ModelRel; ModelHash = $(if ($null -ne $modelInfo) { $modelInfo.ModelHash } else { '' })
        ModelExportId = $(if ($null -ne $modelInfo) { $modelInfo.ModelExportId } else { '' })
    }
    $textureResults.Add($asset)
    $textureByKey[$Key] = $asset

    # Export inventory rows: bank, optional model and clip, PNG preview and thumbnail.
    $parent = ''
    if ($null -ne $modelInfo) { $parent = $modelInfo.Parent }
    [void](Add-SynthExportRow '' $commonSource $BankRel 'BTX0' '.nsbtx' $bankBytes 'exported' ($assetId + ':palette') 'Synthetic BTX0 indexed texture bank with 16-entry palette')
    if ($null -ne $modelInfo) {
        [void](Add-SynthExportRow $parent $commonSource $ModelRel 'BMD0' '.nsbmd' $modelInfo.ModelBytes 'exported' $assetId 'Synthetic BMD0 quad geometry')
        [void](Add-SynthExportRow $parent $commonSource $modelInfo.ClipRel 'BCA0' '.nsbca' $modelInfo.ClipBytes 'exported' ('synthetic:anim:' + $Key) 'Synthetic BCA0 one-bone skeletal clip')
    }
    [void](Add-SynthExportRow '' $commonSource ("TEXTURE_LIBRARY/" + $assetPath) 'PNG' '.png' $pngBytes 'exported' $assetId 'Synthetic PNG preview of indexed texture')
    [void](Add-SynthExportRow '' $commonSource ("TEXTURE_LIBRARY/" + $thumbPath) 'PNG' '.png' $pngBytes 'exported' $assetId 'Synthetic PNG thumbnail of indexed texture')

    Add-SynthFile $BankRel $bankBytes
    Add-SynthFile ("TEXTURE_LIBRARY/" + $assetPath) $pngBytes
    Add-SynthFile ("TEXTURE_LIBRARY/" + $thumbPath) $pngBytes
    if ($null -ne $modelInfo) {
        Add-SynthFile $ModelRel $modelInfo.ModelBytes
        Add-SynthFile $modelInfo.ClipRel $modelInfo.ClipBytes
    }
    return $asset
}

# Monster textures plus their BMD0 models and BCA0 clips (four normal cases only).
for ($m = 0; $m -lt 4; $m++) {
    $def = $monsterDefs[$m]
    $modelRel = "UNPACKED/models/$($def.Model).nsbmd"
    $clipRel = "UNPACKED/models/$($def.Model).nsbca"
    $bankRel = "UNPACKED/models/$($def.Model)_tex.nsbtx"
    $source = "synthetic/chara/$($def.Stem).chr > $($def.Model).nsbmd"
    $textureName = $def.Stem
    $modelName = $def.Model
    $provider = {
        $modelBytes = New-SynthModel $modelName $textureName
        $modelHash = Get-Sha256Hex $modelBytes
        $frames = Next-SynthRange 4 12
        $clipBytes = New-SynthClip $frames
        # New-SynthTextureAsset adds the bank row before the model row, so the model's row ID is +2.
        $modelExportId = 'f' + ($script:ExportCounter + 2).ToString('D6', $script:Invariant)
        return @{
            ModelBytes = $modelBytes; ModelHash = $modelHash; ClipBytes = $clipBytes
            ClipRel = $clipRel; Parent = ('synthetic:model:' + $def.Stem); ModelExportId = $modelExportId
        }
    }.GetNewClosure()
    $asset = New-SynthTextureAsset ('monster_' + $def.Stem) 'Monsters' 'monster-texture' $textureName $bankRel $source ("synthetic:texture:" + $def.Stem) ('synth_' + $def.Stem) $modelRel $provider
    # Align the occurrence OriginalId with the export model row ID.
    $asset.OriginalId = 'TEXTURE_EXPORT:' + $asset.ModelExportId
}

# Equipment and item icon textures.
foreach ($def in $equipmentDefs) {
    $bankRel = "UNPACKED/icons/$($def.Stem).nsbtx"
    $source = "synthetic/items/$($def.Stem).spr"
    $asset = New-SynthTextureAsset ('equipment_' + $def.Stem) 'Items_Equipment' 'item-icon' $def.TextureName $bankRel $source ("synthetic:texture:icon_" + $def.Stem) ('synth_' + $def.Stem) '' $null
}
foreach ($def in $itemDefs) {
    $bankRel = "UNPACKED/icons/$($def.Stem).nsbtx"
    $source = "synthetic/items/$($def.Stem).spr"
    $asset = New-SynthTextureAsset ('item_' + $def.Stem) 'Items_Equipment' 'item-icon' $def.TextureName $bankRel $source ("synthetic:texture:icon_" + $def.Stem) ('synth_' + $def.Stem) '' $null
}

# Unsupported resource case: exists, but its signature is not a supported Nitro format.
$unsupportedRel = 'UNPACKED/unsupported/synth_cipher.bin'
$unsupportedBytes = Get-TextBytes "SYNX synthetic unsupported resource case; seed=$Seed; no game data`n"
$unsupportedHash = Get-Sha256Hex $unsupportedBytes
[void](Add-SynthExportRow '' 'synthetic/unsupported/synth_cipher.bin' $unsupportedRel 'SYNX' '.bin' $unsupportedBytes 'unsupported' 'synthetic:unsupported:synth_cipher' 'Synthetic unsupported-format resource case; not a Nitro format')
Add-SynthFile $unsupportedRel $unsupportedBytes

# Missing resource path: intentionally absent from the workspace.
$missingRel = 'UNPACKED/models/synth_absent.nsbmd'

# ---------------------------------------------------------------------------
# Texture library manifests (assets.csv, occurrences.csv)
# ---------------------------------------------------------------------------
$assetHeaders = ('ImagePath,Source,SourcePath,SourceTexture,Palette,Evidence,Kind,Category,Language,OriginalId,Layout,' +
    'PaletteSource,PalettePath,Bindings,ClassificationEvidence,ClassificationConfidence,StableSourceKey,SourceRelativePath,' +
    'SourceSHA256,ArchiveChain,ReplacementMetadata,Subcategory,LanguageEvidence,ReplacementReadiness,SourceContextCategory,' +
    'SourceContextSubcategory,SourceContextEvidence,SourceContextConfidence,ContextRefinementRule,ContextRefinementReason,' +
    'NamespaceId,AssetId,PixelHash,Path,ThumbnailPath,Width,Height,Tags,OccurrenceCount').Split(',')
$occurrenceHeaders = ('ImagePath,Source,SourcePath,SourceTexture,Palette,Evidence,Kind,Category,Language,OriginalId,Layout,' +
    'PaletteSource,PalettePath,Bindings,ClassificationEvidence,ClassificationConfidence,StableSourceKey,SourceRelativePath,' +
    'SourceSHA256,ArchiveChain,ReplacementMetadata,Subcategory,LanguageEvidence,ReplacementReadiness,SourceContextCategory,' +
    'SourceContextSubcategory,SourceContextEvidence,SourceContextConfidence,ContextRefinementRule,ContextRefinementReason,' +
    'NamespaceId,AssetId,CanonicalPath,DevelopmentCopy').Split(',')

# Compute occurrence counts from generated occurrences.
$occurrencePlan = New-Object 'System.Collections.Generic.List[object]'
foreach ($asset in $textureResults) {
    $count = 1
    if ($asset.Key -eq 'item_item_crystal') { $count = 2 }
    $asset.OccurrenceCount = $count
    for ($n = 0; $n -lt $count; $n++) {
        $occSource = $asset.Source
        if ($n -gt 0) { $occSource = 'synthetic/shop/' + $asset.TextureName + '.spr' }
        $occurrencePlan.Add([ordered]@{ Asset = $asset; Source = $occSource; Index = $n })
    }
}

$assetRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($asset in $textureResults) {
    $map = [ordered]@{
        ImagePath = 'TEXTURE_LIBRARY/' + $asset.Path
        Source = $asset.Source
        SourcePath = $asset.SourcePath
        SourceTexture = $asset.TextureName
        Palette = 'palette_0'
        Evidence = 'synthetic'
        Kind = 'nitro-texture'
        Category = $asset.Category
        Language = 'Neutral'
        OriginalId = $asset.OriginalId
        Layout = $asset.Layout
        PaletteSource = $asset.Source
        PalettePath = $asset.PalettePath
        Bindings = $asset.Bindings
        ClassificationEvidence = 'synthetic'
        ClassificationConfidence = 'high'
        StableSourceKey = $asset.StableSourceKey
        SourceRelativePath = $asset.SourcePath
        SourceSHA256 = $asset.SourceSHA256
        ArchiveChain = 'synthetic'
        ReplacementMetadata = $asset.ReplacementMetadata
        Subcategory = $asset.Subcategory
        LanguageEvidence = 'synthetic'
        ReplacementReadiness = 'MappedReadOnly'
        SourceContextCategory = $asset.Category
        SourceContextSubcategory = $asset.Subcategory
        SourceContextEvidence = 'synthetic'
        SourceContextConfidence = 'high'
        ContextRefinementRule = 'synthetic'
        ContextRefinementReason = 'Original synthetic workspace asset'
        NamespaceId = $asset.NamespaceId
        AssetId = $asset.AssetId
        PixelHash = $asset.PixelHash
        Path = $asset.Path
        ThumbnailPath = $asset.ThumbnailPath
        Width = $asset.Width
        Height = $asset.Height
        Tags = $asset.Category
        OccurrenceCount = $asset.OccurrenceCount
    }
    $assetRows.Add((New-SynthCsvRow $assetHeaders $map))
}
$occurrenceRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($entry in $occurrencePlan) {
    $asset = $entry.Asset
    $map = [ordered]@{
        ImagePath = 'TEXTURE_LIBRARY/' + $asset.Path
        Source = $entry.Source
        SourcePath = $asset.SourcePath
        SourceTexture = $asset.TextureName
        Palette = 'palette_0'
        Evidence = 'synthetic'
        Kind = 'nitro-texture'
        Category = $asset.Category
        Language = 'Neutral'
        OriginalId = $asset.OriginalId
        Layout = $asset.Layout
        PaletteSource = $asset.Source
        PalettePath = $asset.PalettePath
        Bindings = $asset.Bindings
        ClassificationEvidence = 'synthetic'
        ClassificationConfidence = 'high'
        StableSourceKey = $asset.StableSourceKey
        SourceRelativePath = $asset.SourcePath
        SourceSHA256 = $asset.SourceSHA256
        ArchiveChain = 'synthetic'
        ReplacementMetadata = $asset.ReplacementMetadata
        Subcategory = $asset.Subcategory
        LanguageEvidence = 'synthetic'
        ReplacementReadiness = 'MappedReadOnly'
        SourceContextCategory = $asset.Category
        SourceContextSubcategory = $asset.Subcategory
        SourceContextEvidence = 'synthetic'
        SourceContextConfidence = 'high'
        ContextRefinementRule = 'synthetic'
        ContextRefinementReason = 'Original synthetic workspace asset'
        NamespaceId = $asset.NamespaceId
        AssetId = $asset.AssetId
        CanonicalPath = $asset.Path
        DevelopmentCopy = ''
    }
    $occurrenceRows.Add((New-SynthCsvRow $occurrenceHeaders $map))
}

$exportHeaders = 'Id,Parent,Source,Path,Signature,Extension,Bytes,SHA256,Status,CanonicalId,Detail'.Split(',')
$exportRowsCsv = New-Object 'System.Collections.Generic.List[object]'
foreach ($row in $script:ExportRows) { $exportRowsCsv.Add((New-SynthCsvRow $exportHeaders $row)) }

$filesCsvBytes = Get-TextBytes (ConvertTo-SynthCsv $exportHeaders $exportRowsCsv)
$assetsCsvBytes = Get-TextBytes (ConvertTo-SynthCsv $assetHeaders $assetRows)
$occurrencesCsvBytes = Get-TextBytes (ConvertTo-SynthCsv $occurrenceHeaders $occurrenceRows)
Add-SynthFile 'TEXTURE_EXPORT/files.csv' $filesCsvBytes
Add-SynthFile 'TEXTURE_LIBRARY/assets.csv' $assetsCsvBytes
Add-SynthFile 'TEXTURE_LIBRARY/occurrences.csv' $occurrencesCsvBytes

# ---------------------------------------------------------------------------
# Synthetic gameplay records (exportable CSVs computed from the same values)
# ---------------------------------------------------------------------------
$monsterRecords = New-Object 'System.Collections.Generic.List[object]'
foreach ($def in $monsterDefs) {
    $commonDrop = $itemDefs[(Next-SynthRange 0 1)].ItemId
    $rareDrop = $itemDefs[(Next-SynthRange 0 1)].ItemId
    $record = [ordered]@{
        EntityId = ('monster:' + $def.Number.ToString('D4', $script:Invariant))
        MonsterNumber = $def.Number
        BestiaryNumber = $def.Bestiary
        Name = $def.Name
        ModelCode = $def.Model
        maxHp = Next-SynthRange 60 140
        maxMp = Next-SynthRange 10 60
        attack = Next-SynthRange 20 70
        defence = Next-SynthRange 15 60
        agility = Next-SynthRange 15 65
        experience = Next-SynthRange 25 120
        gold = Next-SynthRange 5 80
        commonDrop = $commonDrop
        rareDrop = $rareDrop
        extraActions = 'attack'
        actionNumbers = '1'
        Case = $def.Case
        Stem = $def.Stem
        Model = $def.Model
    }
    # Resistances derived from the seed and stored as readable strings.
    $elementParts = New-Object 'System.Collections.Generic.List[string]'
    foreach ($element in @('fire', 'ice', 'wind', 'earth', 'light', 'dark')) {
        $elementParts.Add($element + ':' + (Next-SynthRange 0 5) * 10)
    }
    $record.elementResistances = [string]::Join(';', $elementParts.ToArray())
    $ailmentParts = New-Object 'System.Collections.Generic.List[string]'
    foreach ($ailment in @('poison', 'sleep', 'confusion', 'paralysis')) {
        $ailmentParts.Add($ailment + ':' + (Next-SynthRange 0 4) * 10)
    }
    $record.ailmentResistances = [string]::Join(';', $ailmentParts.ToArray())
    $record.plainAttackResistance = Next-SynthRange 0 5 * 5
    $monsterRecords.Add($record)
}

$monsterHeaders = 'MonsterId,MonsterNumber,BestiaryNumber,Name,ModelCode,maxHp,maxMp,attack,defence,agility,experience,gold,commonDrop,rareDrop,Case'.Split(',')
$monsterCsvRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($r in $monsterRecords) {
    $map = [ordered]@{
        MonsterId = $r.EntityId; MonsterNumber = $r.MonsterNumber; BestiaryNumber = $r.BestiaryNumber
        Name = $r.Name; ModelCode = $r.ModelCode; maxHp = $r.maxHp; maxMp = $r.maxMp
        attack = $r.attack; defence = $r.defence; agility = $r.agility; experience = $r.experience
        gold = $r.gold; commonDrop = $r.commonDrop; rareDrop = $r.rareDrop; Case = $r.Case
    }
    $monsterCsvRows.Add((New-SynthCsvRow $monsterHeaders $map))
}
$equipmentHeaders = 'EquipmentId,ItemId,EquipmentEntryIndex,Name,Category,CategoryLetter'.Split(',')
$equipmentCsvRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($def in $equipmentDefs) {
    $map = [ordered]@{
        EquipmentId = $def.EntityId; ItemId = $def.ItemId; EquipmentEntryIndex = $def.EntryIndex
        Name = $def.Name; Category = $def.Category; CategoryLetter = $def.CategoryLetter
    }
    $equipmentCsvRows.Add((New-SynthCsvRow $equipmentHeaders $map))
}
$itemHeaders = 'ItemId,Name,Category'.Split(',')
$itemCsvRows = New-Object 'System.Collections.Generic.List[object]'
foreach ($def in $itemDefs) {
    $map = [ordered]@{ ItemId = $def.ItemId; Name = $def.Name; Category = $def.Category }
    $itemCsvRows.Add((New-SynthCsvRow $itemHeaders $map))
}
$monsterRecordBytes = Get-TextBytes (ConvertTo-SynthCsv $monsterHeaders $monsterCsvRows)
$equipmentRecordBytes = Get-TextBytes (ConvertTo-SynthCsv $equipmentHeaders $equipmentCsvRows)
$itemRecordBytes = Get-TextBytes (ConvertTo-SynthCsv $itemHeaders $itemCsvRows)
Add-SynthFile 'SYNTHETIC_RECORDS/monsters.csv' $monsterRecordBytes
Add-SynthFile 'SYNTHETIC_RECORDS/equipment.csv' $equipmentRecordBytes
Add-SynthFile 'SYNTHETIC_RECORDS/items.csv' $itemRecordBytes
$monsterRecordHash = Get-Sha256Hex $monsterRecordBytes
$equipmentRecordHash = Get-Sha256Hex $equipmentRecordBytes
$itemRecordHash = Get-Sha256Hex $itemRecordBytes

# ---------------------------------------------------------------------------
# Synthetic ROM identity and semantic index
# ---------------------------------------------------------------------------
$romSha = Get-HashOfText ("DQIX-SYNTHETIC-WORKSPACE-NOT-A-ROM|seed=" + $Seed)

function New-SynthEvidence([string]$Source, [string]$Record, [string]$Note) {
    return [ordered]@{ Source = $Source; Record = $Record; Note = $Note }
}
function New-SynthResource([string]$ResourceId, [string]$RelativePath, [string]$Family, [string]$Role,
    [string]$Confidence, [string]$Source, [string]$Record, [string]$Note) {
    return [ordered]@{
        ResourceId = $ResourceId; RelativePath = $RelativePath; Family = $Family; Role = $Role
        Confidence = $Confidence; Evidence = (New-SynthEvidence $Source $Record $Note)
    }
}
function New-SynthRelationship([string]$Type, [string]$TargetResourceId, [string]$TargetEntityId,
    [string]$Confidence, [string]$Source, [string]$Record, [string]$Note) {
    return [ordered]@{
        Type = $Type; TargetResourceId = $TargetResourceId; TargetEntityId = $TargetEntityId
        Confidence = $Confidence; Evidence = (New-SynthEvidence $Source $Record $Note)
    }
}
function New-SynthField([object]$Value, [string]$State, [string]$Unit, [string]$SourceTable, [string]$Offset, [string]$Note) {
    return [ordered]@{
        State = $State
        Value = $Value
        Unit = $Unit
        Provenance = [ordered]@{ SourceTable = $SourceTable; Offset = $Offset; Note = $Note }
    }
}

$entities = New-Object 'System.Collections.Generic.List[object]'
$expectedMonsters = New-Object 'System.Collections.Generic.List[object]'
$statSumKeys = @('maxHp', 'maxMp', 'attack', 'defence', 'agility', 'experience', 'gold')
$statSums = [ordered]@{}
foreach ($key in $statSumKeys) { $statSums[$key] = 0 }
$verifiedResourceTotal = 0
$verifiedRelationshipTotal = 0
$missingResourceTotal = 0
$unsupportedResourceTotal = 0
$verifiedNameCount = 0

$itemById = @{}
foreach ($def in $itemDefs) { $itemById[$def.ItemId] = $def }

# Monsters.
foreach ($r in $monsterRecords) {
    $def = $monsterDefs[$r.MonsterNumber - 1]
    $name = $r.Name
    $names = New-Object 'System.Collections.Generic.List[object]'
    $names.Add([ordered]@{
        Language = 'en'; Name = $name; Kind = 'in-game'; Confidence = 'verified'; Synthetic = $true
        Evidence = (New-SynthEvidence 'SYNTHETIC_RECORDS/monsters.csv' ("monster=" + $r.EntityId + ";row=" + ($r.MonsterNumber - 1)) 'Original synthetic monster name')
    })
    $verifiedNameCount++
    $resources = New-Object 'System.Collections.Generic.List[object]'
    $relationships = New-Object 'System.Collections.Generic.List[object]'
    $unresolved = New-Object 'System.Collections.Generic.List[string]'
    $modelAvailability = 'verified'
    $textureKey = 'monster_' + $def.Stem

    $resources.Add((New-SynthResource ('synthetic:record:monster:' + $r.MonsterNumber.ToString('D4', $script:Invariant)) 'SYNTHETIC_RECORDS/monsters.csv' 'resource' 'gameplay-record' 'verified' 'SYNTHETIC_RECORDS/monsters.csv' ("sha256=" + $monsterRecordHash) 'Synthetic gameplay record table'))
    $verifiedResourceTotal++

    if ($def.Case -eq 'normal') {
        $asset = $textureByKey[$textureKey]
        $modelRel = "UNPACKED/models/$($def.Model).nsbmd"
        $bankRel = "UNPACKED/models/$($def.Model)_tex.nsbtx"
        $clipRel = "UNPACKED/models/$($def.Model).nsbca"
        $modelId = 'synthetic:model:' + $def.Stem
        $textureId = 'synthetic:texture:' + $def.Stem
        $animId = 'synthetic:anim:' + $def.Stem
        $resources.Add((New-SynthResource $modelId $modelRel 'model' 'model' 'verified' 'synthetic' ("sha256=" + $asset.ModelHash) 'Generated synthetic BMD0 quad geometry'))
        $resources.Add((New-SynthResource $textureId $bankRel 'palette' 'embedded-texture' 'verified' 'synthetic' ("sha256=" + $asset.BankHash) 'Generated synthetic BTX0 indexed texture and palette'))
        $resources.Add((New-SynthResource $animId $clipRel 'model' 'animation' 'verified' 'synthetic' ("sha256=" + (Get-Sha256Hex $script:Files[$clipRel])) 'Generated synthetic BCA0 one-bone skeletal clip'))
        $verifiedResourceTotal += 3
        $relationships.Add((New-SynthRelationship 'model' $modelId '' 'verified' 'synthetic' ("monster=" + $r.EntityId) 'Synthetic model resource bound to this monster record'))
        $relationships.Add((New-SynthRelationship 'embedded-texture' $textureId '' 'verified' 'synthetic' ("monster=" + $r.EntityId) 'Synthetic indexed texture bound to this model'))
        $relationships.Add((New-SynthRelationship 'animation' $animId '' 'verified' 'synthetic' ("monster=" + $r.EntityId) 'Synthetic skeletal clip bound to this model'))
        $verifiedRelationshipTotal += 3
    }
    elseif ($def.Case -eq 'missing') {
        $modelAvailability = 'missing'
        $resources.Add((New-SynthResource ('synthetic:model:' + $def.Stem) $missingRel 'model' 'model' 'missing' 'synthetic' 'case=missing' 'Missing resource case: this synthetic path is intentionally absent'))
        $missingResourceTotal++
        $relationships.Add((New-SynthRelationship 'model' ('synthetic:model:' + $def.Stem) '' 'missing' 'synthetic' ('monster=' + $r.EntityId) 'Missing model resource case: target file is absent'))
        $unresolved.Add('model:' + $missingRel)
    }
    else {
        $modelAvailability = 'unsupported'
        $resources.Add((New-SynthResource 'synthetic:unsupported:synth_cipher' $unsupportedRel 'resource' 'model' 'unsupported' 'synthetic' ('sha256=' + $unsupportedHash) 'Unsupported resource case: file exists but signature SYNX is not a supported Nitro format'))
        $unsupportedResourceTotal++
        $relationships.Add((New-SynthRelationship 'model' 'synthetic:unsupported:synth_cipher' '' 'unsupported' 'synthetic' ('monster=' + $r.EntityId) 'Unsupported model resource case: present file cannot be parsed'))
        $unresolved.Add('model:' + $unsupportedRel)
    }

    # Verified drop relationships to generated item records.
    foreach ($dropKind in @('commonDrop', 'rareDrop')) {
        $dropValue = [int]$r[$dropKind]
        if ($itemById.ContainsKey($dropValue)) {
            $targetId = $itemById[$dropValue].EntityId
            $relationships.Add((New-SynthRelationship 'drop' '' $targetId 'verified' 'SYNTHETIC_RECORDS/monsters.csv' ("monster=" + $r.EntityId + ";" + $dropKind + "=" + $dropValue) 'Verified synthetic drop-table relationship'))
            $verifiedRelationshipTotal++
        }
        else { $unresolved.Add($dropKind + ':item:' + $dropValue) }
    }

    $fields = [ordered]@{
        internalMonsterId = (New-SynthField $r.MonsterNumber 'Verified' 'id' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Synthetic internal monster number')
        bestiaryNumber = (New-SynthField $r.BestiaryNumber 'Verified' 'number' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Synthetic bestiary number')
        localizedNames = (New-SynthField ('en=' + $name) 'Verified' 'text' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Synthetic English display name')
        modelCode = (New-SynthField $r.ModelCode 'Verified' 'text' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Synthetic model code')
        maxHp = (New-SynthField $r.maxHp 'Verified' 'HP' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic maximum HP')
        maxMp = (New-SynthField $r.maxMp 'Verified' 'MP' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic maximum MP')
        attack = (New-SynthField $r.attack 'Verified' 'stat' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic attack')
        defence = (New-SynthField $r.defence 'Verified' 'stat' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic defence')
        agility = (New-SynthField $r.agility 'Verified' 'stat' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic agility')
        experience = (New-SynthField $r.experience 'Verified' 'XP' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic experience')
        gold = (New-SynthField $r.gold 'Verified' 'gold' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic gold')
        elementResistances = (New-SynthField $r.elementResistances 'Verified' 'text' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic element resistances')
        plainAttackResistance = (New-SynthField $r.plainAttackResistance 'Verified' 'percent' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic plain-attack resistance')
        ailmentResistances = (New-SynthField $r.ailmentResistances 'Verified' 'text' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic ailment resistances')
        commonDrop = (New-SynthField $r.commonDrop 'Verified' 'item ID' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic common drop item ID')
        rareDrop = (New-SynthField $r.rareDrop 'Verified' 'item ID' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic rare drop item ID')
        extraActions = (New-SynthField $r.extraActions 'Verified' 'text' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic extra actions')
        actionNumbers = (New-SynthField $r.actionNumbers 'Verified' 'list' 'SYNTHETIC_RECORDS/monsters.csv' ("row=" + ($r.MonsterNumber - 1)) 'Generated synthetic action numbers')
    }
    foreach ($key in $statSumKeys) { $statSums[$key] = [int]$statSums[$key] + [int]$r[$key] }

    $metadata = [ordered]@{
        Synthetic = $true; Case = $r.Case; ModelAvailability = $modelAvailability
        Family = 'synthetic'; TextureCount = $(if ($def.Case -eq 'normal') { 1 } else { 0 })
        AnimationCount = $(if ($def.Case -eq 'normal') { 1 } else { 0 })
        # Legacy Metadata keys mirror the same values as MonsterData.Fields for older page readers.
        Hp = $r.maxHp; Mp = $r.maxMp; Attack = $r.attack; Defense = $r.defence
        Agility = $r.agility; Experience = $r.experience; Gold = $r.gold
        UnresolvedRelationships = $unresolved
    }
    $entity = [ordered]@{
        EntityId = $r.EntityId; EntityType = 'monster'; Names = $names
        Internal = [ordered]@{ MonsterNumber = $r.MonsterNumber; BestiaryNumber = $r.BestiaryNumber }
        Resources = $resources; Relationships = $relationships; Metadata = $metadata
        MonsterData = [ordered]@{ Fields = $fields }
    }
    $entities.Add($entity)
    $expectedMonsters.Add([ordered]@{
        EntityId = $r.EntityId; Name = $name; BestiaryNumber = $r.BestiaryNumber; ModelCode = $r.ModelCode
        Case = $r.Case; ModelAvailability = $modelAvailability; maxHp = $r.maxHp; maxMp = $r.maxMp
        attack = $r.attack; defence = $r.defence; agility = $r.agility; experience = $r.experience; gold = $r.gold
        commonDrop = $r.commonDrop; rareDrop = $r.rareDrop
    })
}

# Equipment entities.
$expectedEquipment = New-Object 'System.Collections.Generic.List[object]'
foreach ($def in $equipmentDefs) {
    $asset = $textureByKey['equipment_' + $def.Stem]
    $names = New-Object 'System.Collections.Generic.List[object]'
    $names.Add([ordered]@{
        Language = 'en'; Name = $def.Name; Kind = 'in-game'; Confidence = 'verified'; Synthetic = $true
        Evidence = (New-SynthEvidence 'SYNTHETIC_RECORDS/equipment.csv' ('equipment=' + $def.EntityId) 'Original synthetic equipment name')
    })
    $verifiedNameCount++
    $resources = New-Object 'System.Collections.Generic.List[object]'
    $iconResourceId = 'synthetic:texture:icon_' + $def.Stem
    $resources.Add((New-SynthResource $iconResourceId $asset.SourcePath 'palette' 'icon' 'verified' 'synthetic' ('sha256=' + $asset.BankHash) 'Generated synthetic item icon bank'))
    $verifiedResourceTotal++
    $resources.Add((New-SynthResource ('synthetic:record:equipment:' + $def.EquipmentId.ToString('D4', $script:Invariant)) 'SYNTHETIC_RECORDS/equipment.csv' 'resource' 'gameplay-record' 'verified' 'SYNTHETIC_RECORDS/equipment.csv' ('sha256=' + $equipmentRecordHash) 'Synthetic equipment record table'))
    $verifiedResourceTotal++
    $relationships = New-Object 'System.Collections.Generic.List[object]'
    $relationships.Add((New-SynthRelationship 'icon' $iconResourceId '' 'verified' 'SYNTHETIC_RECORDS/equipment.csv' ('equipment=' + $def.EntityId) 'Verified synthetic icon relationship'))
    $relationships.Add((New-SynthRelationship 'equipment' '' $def.LinkedItem 'verified' 'SYNTHETIC_RECORDS/equipment.csv' ('equipment=' + $def.EntityId) 'Verified synthetic equipment-to-item relationship'))
    $verifiedRelationshipTotal += 2
    $metadata = [ordered]@{
        Synthetic = $true; Category = $def.Category; CategoryLetter = $def.CategoryLetter; ItemId = $def.ItemId
        ModelAvailability = 'no-dedicated-model'
        ItemIcon = [ordered]@{ ResourceId = $iconResourceId; RelativePath = ('TEXTURE_LIBRARY/' + $asset.Path); Member = $asset.AssetId; Confidence = 'verified' }
    }
    $entities.Add([ordered]@{
        EntityId = $def.EntityId; EntityType = 'equipment'; Names = $names
        Internal = [ordered]@{ ItemId = $def.ItemId; EquipmentId = $def.EquipmentId; EquipmentEntryIndex = $def.EntryIndex }
        Resources = $resources; Relationships = $relationships; Metadata = $metadata
    })
    $expectedEquipment.Add([ordered]@{
        EntityId = $def.EntityId; Name = $def.Name; ItemId = $def.ItemId; Category = $def.Category
        LinkedItem = $def.LinkedItem; IconAssetId = $asset.AssetId
    })
}

# Item entities.
$expectedItems = New-Object 'System.Collections.Generic.List[object]'
foreach ($def in $itemDefs) {
    $asset = $textureByKey['item_' + $def.Stem]
    $names = New-Object 'System.Collections.Generic.List[object]'
    $names.Add([ordered]@{
        Language = 'en'; Name = $def.Name; Kind = 'in-game'; Confidence = 'verified'; Synthetic = $true
        Evidence = (New-SynthEvidence 'SYNTHETIC_RECORDS/items.csv' ('item=' + $def.EntityId) 'Original synthetic item name')
    })
    $verifiedNameCount++
    $resources = New-Object 'System.Collections.Generic.List[object]'
    $iconResourceId = 'synthetic:texture:icon_' + $def.Stem
    $resources.Add((New-SynthResource $iconResourceId $asset.SourcePath 'palette' 'icon' 'verified' 'synthetic' ('sha256=' + $asset.BankHash) 'Generated synthetic item icon bank'))
    $verifiedResourceTotal++
    $resources.Add((New-SynthResource ('synthetic:record:item:' + $def.ItemId.ToString('D4', $script:Invariant)) 'SYNTHETIC_RECORDS/items.csv' 'resource' 'gameplay-record' 'verified' 'SYNTHETIC_RECORDS/items.csv' ('sha256=' + $itemRecordHash) 'Synthetic item record table'))
    $verifiedResourceTotal++
    $relationships = New-Object 'System.Collections.Generic.List[object]'
    $relationships.Add((New-SynthRelationship 'icon' $iconResourceId '' 'verified' 'SYNTHETIC_RECORDS/items.csv' ('item=' + $def.EntityId) 'Verified synthetic item icon relationship'))
    $verifiedRelationshipTotal++
    if ($def.LinkedEquipment.Length -gt 0) {
        $relationships.Add((New-SynthRelationship 'equipment' '' $def.LinkedEquipment 'verified' 'SYNTHETIC_RECORDS/items.csv' ('item=' + $def.EntityId) 'Verified synthetic item-to-equipment relationship'))
        $verifiedRelationshipTotal++
    }
    $metadata = [ordered]@{
        Synthetic = $true; Category = $def.Category; ItemId = $def.ItemId
        ItemIcon = [ordered]@{ ResourceId = $iconResourceId; RelativePath = ('TEXTURE_LIBRARY/' + $asset.Path); Member = $asset.AssetId; Confidence = 'verified' }
    }
    $entities.Add([ordered]@{
        EntityId = $def.EntityId; EntityType = 'item'; Names = $names
        Internal = [ordered]@{ ItemId = $def.ItemId }
        Resources = $resources; Relationships = $relationships; Metadata = $metadata
    })
    $expectedItems.Add([ordered]@{
        EntityId = $def.EntityId; Name = $def.Name; ItemId = $def.ItemId; Category = $def.Category
        IconAssetId = $asset.AssetId
    })
}

$semanticIndex = [ordered]@{
    Kind = 'dqix-semantic-index'
    SchemaVersion = 1
    Generator = $script:GeneratorName
    Synthetic = $true
    RomSHA256 = $romSha
    Entities = $entities
}
$semanticIndexBytes = Get-TextBytes (ConvertTo-SynthJson $semanticIndex)
$semanticIndexHash = Get-Sha256Hex $semanticIndexBytes
Add-SynthFile 'SEMANTIC_INDEX/semantic-index.json' $semanticIndexBytes
$semanticManifest = [ordered]@{
    Kind = 'dqix-semantic-index-manifest'
    SchemaVersion = 1
    Generator = $script:GeneratorName
    Status = 'complete'
    Synthetic = $true
    RomSHA256 = $romSha
    SourceFingerprint = (Get-HashOfText ('Synthetic source fingerprint|seed=' + $Seed))
    Output = [ordered]@{ Path = 'semantic-index.json'; SHA256 = $semanticIndexHash; Bytes = $semanticIndexBytes.Length }
    Counts = [ordered]@{ Entities = $entities.Count; VerifiedNames = $verifiedNameCount; Inferred = 0; Ambiguous = 0 }
}
$semanticManifestBytes = Get-TextBytes (ConvertTo-SynthJson $semanticManifest)
Add-SynthFile 'SEMANTIC_INDEX/semantic-index.manifest.json' $semanticManifestBytes

# ---------------------------------------------------------------------------
# Checkpoint (normal startup entry point)
# ---------------------------------------------------------------------------
$checkpoint = [ordered]@{
    SchemaVersion = 1
    Status = 'validated'
    Synthetic = $true
    Seed = $Seed
    RomSHA256 = $romSha
    ManifestDirectory = 'TEXTURE_LIBRARY'
    DataWorkspace = '.'
    CanonicalAssets = $textureResults.Count
    Occurrences = $occurrencePlan.Count
    Manifests = @(
        [ordered]@{ Name = 'assets.csv'; SHA256 = (Get-Sha256Hex $assetsCsvBytes) },
        [ordered]@{ Name = 'occurrences.csv'; SHA256 = (Get-Sha256Hex $occurrencesCsvBytes) }
    )
}
$checkpointBytes = Get-TextBytes (ConvertTo-SynthJson $checkpoint)
Add-SynthFile 'checkpoint/viewer-checkpoint.json' $checkpointBytes

# ---------------------------------------------------------------------------
# Universal inventory (All Files page source)
# ---------------------------------------------------------------------------
$exportMetaByPath = @{}
foreach ($row in $script:ExportRows) { $exportMetaByPath[[string]$row['Path']] = $row }
$invPaths = New-Object 'System.Collections.Generic.List[string]'
foreach ($key in $script:Files.Keys) { $invPaths.Add($key) }
$invPaths.Sort([StringComparer]::Ordinal)
$inventoryEntries = New-Object 'System.Collections.Generic.List[object]'
$seenInventoryHash = @{}
$invOffset = [uint64]0
$invDuplicateOccurrences = 0
$invIdentified = 0; $invProbable = 0; $invUnknown = 0; $invRefused = 0
for ($i = 0; $i -lt $invPaths.Count; $i++) {
    $rel = $invPaths[$i]
    $bytes = $script:Files[$rel]
    $sha = Get-Sha256Hex $bytes
    $id = 'fat:' + $i.ToString($script:Invariant)
    $leaf = $rel.Substring($rel.LastIndexOf('/') + 1)
    $ext = [System.IO.Path]::GetExtension($leaf).ToLowerInvariant()
    $format = 'unknown'; $signature = '(empty)'; $confidence = 'none'
    $category = 'unknown'; $parsing = 'not-attempted'; $identification = 'unknown'; $parseMessage = ''
    if ($exportMetaByPath.ContainsKey($rel)) {
        $er = $exportMetaByPath[$rel]
        $token = [string]$er['Signature']
        if ($token -eq 'PNG') {
            $format = 'PNG'; $signature = '0x89504e47'; $confidence = 'probable'
            $category = 'texture'; $parsing = 'not-attempted'; $identification = 'probable'
        }
        elseif ($token -eq 'SYNX') {
            $format = 'SYNX'; $signature = 'SYNX'; $confidence = 'none'
            $category = 'unknown'; $parsing = 'refused'; $identification = 'unknown'
            $parseMessage = 'Synthetic unsupported signature SYNX; not a supported Nitro format'
        }
        else {
            $format = $token; $signature = $token; $confidence = 'confirmed'
            if ($token -eq 'BMD0') { $category = 'model'; $parsing = 'validated'; $identification = 'identified' }
            elseif ($token -eq 'BCA0') { $category = 'animation'; $parsing = 'validated'; $identification = 'identified' }
            elseif ($token -eq 'BTX0') { $category = 'texture'; $parsing = 'validated'; $identification = 'identified' }
        }
    }
    elseif ($ext -eq '.json') {
        $format = 'JSON'; $confidence = 'probable'; $category = 'data-table'
        $identification = 'probable'
    }
    elseif ($ext -eq '.csv') {
        $format = 'CSV'; $confidence = 'probable'; $category = 'data-table'
        $identification = 'probable'
    }
    if ($identification -eq 'identified') { $invIdentified++ }
    elseif ($identification -eq 'probable') { $invProbable++ }
    else { $invUnknown++ }
    if ($parsing -eq 'refused') { $invRefused++ }
    $duplicateOf = ''
    if ($seenInventoryHash.ContainsKey($sha)) {
        $duplicateOf = [string]$seenInventoryHash[$sha]
        $invDuplicateOccurrences++
    }
    else { $seenInventoryHash[$sha] = $id }
    $inventoryEntries.Add([ordered]@{
        OriginalFilename = $leaf; ResourceId = $id; SourceContainer = 'ROM'
        OriginalPath = ('data/synthetic/' + $rel); Offset = [long]$invOffset
        CompressedSize = [long]$bytes.Length; DecompressedSize = [long]-1
        DetectedFormat = $format; DetectionConfidence = $confidence; ResourceCategory = $category
        ParentResourceId = ''; ChildCount = 0; ExtractionAvailability = 'workspace'
        ParsingStatus = $parsing; IdentificationStatus = $identification; WorkspacePath = $rel
        Size = [long]$bytes.Length; SHA256 = $sha; Signature = $signature; ParseMessage = $parseMessage
        DuplicateOf = $duplicateOf; Depth = 0; Layer = 'rom'
        Note = 'Synthetic workspace file; no ROM or game data is used'
    })
    $invOffset += [uint64]$bytes.Length
}
$inventorySummary = [ordered]@{
    TotalEntries = $inventoryEntries.Count
    Layers = [ordered]@{ RomFiles = $inventoryEntries.Count; ArchiveMembers = 0; NonFatRegions = 0; Gaps = 0 }
    UniqueContents = $inventoryEntries.Count - $invDuplicateOccurrences
    DuplicateOccurrences = $invDuplicateOccurrences
    IdentifiedEntries = $invIdentified; ProbableEntries = $invProbable; UnknownEntries = $invUnknown; RefusedEntries = $invRefused
    Extraction = [ordered]@{ Workspace = $inventoryEntries.Count; OnDemand = 0; Mismatch = 0; Unavailable = 0 }
}
$inventory = [ordered]@{
    SchemaVersion = 1
    Kind = 'dqix-universal-resource-inventory'
    Rom = [ordered]@{
        SHA256 = $romSha; Bytes = [long]$invOffset; GameCode = 'SYNT'
        Title = 'Synthetic Workspace (not a ROM)'; MakerCode = 'SYNT'
    }
    Method = 'synthetic-workspace-generator'
    Summary = $inventorySummary
    Entries = $inventoryEntries
}
$inventoryBytes = Get-TextBytes (ConvertTo-SynthJson $inventory)
Add-SynthFile 'UNIVERSAL_INVENTORY/universal-inventory.json' $inventoryBytes

# ---------------------------------------------------------------------------
# Generator expectations (computed only from generated content)
# ---------------------------------------------------------------------------
$fileEntries = New-Object 'System.Collections.Generic.List[object]'
$sortedPaths = New-Object 'System.Collections.Generic.List[string]'
foreach ($key in $script:Files.Keys) { $sortedPaths.Add($key) }
$sortedPaths.Sort([StringComparer]::Ordinal)
foreach ($path in $sortedPaths) {
    $bytes = $script:Files[$path]
    $fileEntries.Add([ordered]@{
        Path = $path; Bytes = $bytes.Length; SHA256 = (Get-Sha256Hex $bytes)
    })
}
$expectedTextures = New-Object 'System.Collections.Generic.List[object]'
foreach ($asset in $textureResults) {
    $expectedTextures.Add([ordered]@{
        AssetId = $asset.AssetId; Category = $asset.Category; Subcategory = $asset.Subcategory
        TextureName = $asset.TextureName; Path = $asset.Path; ThumbnailPath = $asset.ThumbnailPath
        Width = $asset.Width; Height = $asset.Height; PixelHash = $asset.PixelHash
        OccurrenceCount = $asset.OccurrenceCount; MediaType = 'nitro-texture'; SourcePath = $asset.SourcePath
        SourceSHA256 = $asset.SourceSHA256; BankPath = $asset.BankRel; ModelPath = $asset.ModelRel
        ReplacementMetadataPresent = ($asset.ModelRel.Length -gt 0)
    })
}
$cases = @(
    [ordered]@{ Id = 'monster-records'; Purpose = 'Six original synthetic monster records with complete 18-field MonsterData statistics and provenance.'; Targets = @('monster:0001', 'monster:0002', 'monster:0003', 'monster:0004', 'monster:0005', 'monster:0006') },
    [ordered]@{ Id = 'model-geometry'; Purpose = 'Four synthetic BMD0 quad models named synth_blob, synth_sentinel, synth_ember and synth_gale.'; Targets = @('UNPACKED/models/synth_blob.nsbmd', 'UNPACKED/models/synth_sentinel.nsbmd', 'UNPACKED/models/synth_ember.nsbmd', 'UNPACKED/models/synth_gale.nsbmd') },
    [ordered]@{ Id = 'indexed-textures-palettes'; Purpose = 'Eight synthetic BTX0 8x8 4bpp indexed texture banks with generated 16-entry palettes and matching PNG previews.'; Targets = @('TEXTURE_LIBRARY/assets.csv', 'TEXTURE_LIBRARY/occurrences.csv') },
    [ordered]@{ Id = 'animation'; Purpose = 'Four synthetic BCA0 one-bone clips with seed-derived frame counts, attached to their models through the export inventory.'; Targets = @('UNPACKED/models/synth_blob.nsbca', 'UNPACKED/models/synth_sentinel.nsbca', 'UNPACKED/models/synth_ember.nsbca', 'UNPACKED/models/synth_gale.nsbca') },
    [ordered]@{ Id = 'statistics-and-verified-relationships'; Purpose = 'Monster statistics and verified relationships are generated here and their expected sums, counts and targets are recorded in synthetic-expected.json.'; Targets = @('SEMANTIC_INDEX/semantic-index.json', 'synthetic-expected.json') },
    [ordered]@{ Id = 'equipment-and-items'; Purpose = 'Two synthetic equipment entities and two synthetic item entities with icon textures and verified cross-links.'; Targets = @('equipment:0001', 'equipment:0002', 'item:0001', 'item:0002') },
    [ordered]@{ Id = 'missing-resource'; Purpose = 'Monster:0005 references UNPACKED/models/synth_absent.nsbmd, which is intentionally absent from the workspace.'; Targets = @('monster:0005', 'UNPACKED/models/synth_absent.nsbmd') },
    [ordered]@{ Id = 'unsupported-resource'; Purpose = 'Monster:0006 references UNPACKED/unsupported/synth_cipher.bin, a present file with unsupported signature SYNX.'; Targets = @('monster:0006', 'UNPACKED/unsupported/synth_cipher.bin') },
    [ordered]@{ Id = 'exportable-assets'; Purpose = 'TEXTURE_EXPORT/files.csv lists every generated binary and PNG preview with byte length and SHA-256; SYNTHETIC_RECORDS holds the generated record tables.'; Targets = @('TEXTURE_EXPORT/files.csv', 'SYNTHETIC_RECORDS/monsters.csv', 'SYNTHETIC_RECORDS/equipment.csv', 'SYNTHETIC_RECORDS/items.csv') }
)
$expected = [ordered]@{
    Kind = 'dqix-synthetic-workspace-expected'
    SchemaVersion = 1
    Synthetic = $true
    ContainsGameData = $false
    Generator = $script:GeneratorName
    Seed = $Seed
    RomSHA256 = $romSha
    Purpose = 'Expectations computed by the generator from its own generated content. Tests check the app against these values, not against values read from the app.'
    Layout = [ordered]@{
        Checkpoint = 'checkpoint/viewer-checkpoint.json'
        Manifests = 'TEXTURE_LIBRARY'
        SemanticIndex = 'SEMANTIC_INDEX/semantic-index.json'
        ExportInventory = 'TEXTURE_EXPORT/files.csv'
        GeneratedRecords = 'SYNTHETIC_RECORDS'
        UnpackedAssets = 'UNPACKED'
        UniversalInventory = 'UNIVERSAL_INVENTORY/universal-inventory.json'
        ExpectedManifest = 'synthetic-expected.json'
    }
    Cases = $cases
    Expectations = [ordered]@{
        Checkpoint = [ordered]@{
            SchemaVersion = 1; Status = 'validated'; ManifestDirectory = 'TEXTURE_LIBRARY'
            CanonicalAssets = $textureResults.Count; Occurrences = $occurrencePlan.Count
            RomSHA256 = $romSha
        }
        Entities = [ordered]@{
            Total = $entities.Count; Monsters = $monsterDefs.Count; Equipment = $equipmentDefs.Count
            Items = $itemDefs.Count; VerifiedNames = $verifiedNameCount
        }
        Resources = [ordered]@{
            Verified = $verifiedResourceTotal; Missing = $missingResourceTotal; Unsupported = $unsupportedResourceTotal
        }
        Relationships = [ordered]@{
            Verified = $verifiedRelationshipTotal; Missing = 1; Unsupported = 1
        }
        Models = [ordered]@{
            ModelCount = 4; AnimationCount = 4; TextureBankCount = $textureResults.Count
            MissingResourcePath = $missingRel; UnsupportedResourcePath = $unsupportedRel
            UnsupportedSignature = 'SYNX'
        }
        MonsterStatSums = $statSums
        Monsters = $expectedMonsters
        Equipment = $expectedEquipment
        Items = $expectedItems
        Textures = $expectedTextures
        Files = $fileEntries
    }
}
$expectedBytes = Get-TextBytes (ConvertTo-SynthJson $expected)
$expectedRel = 'synthetic-expected.json'

# ---------------------------------------------------------------------------
# Write output
# ---------------------------------------------------------------------------
$fullOutput = [System.IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $fullOutput) {
    $existing = @([System.IO.Directory]::GetFileSystemEntries($fullOutput))
    if ($existing.Count -gt 0 -and !$Force) {
        throw "Output path is not empty: $fullOutput . Pass -Force to replace it."
    }
    if ($Force) { [System.IO.Directory]::Delete($fullOutput, $true) }
}
[void][System.IO.Directory]::CreateDirectory($fullOutput)
foreach ($path in $sortedPaths) {
    $full = [System.IO.Path]::Combine($fullOutput, $path.Replace('/', [System.IO.Path]::DirectorySeparatorChar))
    $dir = [System.IO.Path]::GetDirectoryName($full)
    if (![System.IO.Directory]::Exists($dir)) { [void][System.IO.Directory]::CreateDirectory($dir) }
    [System.IO.File]::WriteAllBytes($full, $script:Files[$path])
}
$expectedPath = [System.IO.Path]::Combine($fullOutput, $expectedRel)
[System.IO.File]::WriteAllBytes($expectedPath, $expectedBytes)

Write-Output ("SYNTHETIC WORKSPACE: $fullOutput")
Write-Output ("SEED: $Seed")
Write-Output ("ROM SHA256 (synthetic marker, not a ROM): $romSha")
Write-Output ("FILES: $($script:Files.Count + 1) (including $expectedRel)")
Write-Output ("ENTITIES: $($entities.Count) (monsters=$($monsterDefs.Count), equipment=$($equipmentDefs.Count), items=$($itemDefs.Count))")
Write-Output ("TEXTURES: $($textureResults.Count) canonical assets, $($occurrencePlan.Count) occurrences")
Write-Output ("EXPECTED: $expectedPath")
