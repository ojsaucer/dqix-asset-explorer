<#
.SYNOPSIS
Reads the pack_lv5 font bank headers and checks the rules the shipped reader uses.

.DESCRIPTION
fi_*.bin starts with "1.1\0" and five u32 words: count, pairs, pairOffset, entries, keys.
fd_*.bin starts with "1.0\0" and four u32 words: widthBits, height, size, pixels.

Checks: height is 12; size equals widthBits/8 * height; pixels + size equals the
file length; pairOffset, entries and keys sit after the header, do not overlap,
and stay inside the file.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\pack_lv5'
)
$ErrorActionPreference = 'Stop'

function Read-U32([byte[]]$b, [int]$o) {
    [uint32]($b[$o] -bor ([uint32]$b[$o+1] -shl 8) -bor ([uint32]$b[$o+2] -shl 16) -bor ([uint32]$b[$o+3] -shl 24))
}
function Read-U16([byte[]]$b, [int]$o) { [int]$b[$o] -bor (([int]$b[$o+1]) -shl 8) }

foreach ($bank in @('s7', 'me')) {
    foreach ($kind in @('fi', 'fd')) {
        $name = '{0}_{1}.bin' -f $kind, $bank
        $path = Join-Path $Root $name
        $b = [IO.File]::ReadAllBytes($path)
        $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $stamp = [Text.Encoding]::ASCII.GetString($b, 0, 3) + '\0'
        "$name  bytes=$($b.Length)  sha256=$sha  stamp='$stamp'"
        if ($kind -eq 'fi') {
            $count = Read-U32 $b 4; $pairs = Read-U32 $b 8; $pairOffset = Read-U32 $b 12
            $entries = Read-U32 $b 16; $keys = Read-U32 $b 20
            "  words: count=$count pairs=$pairs pairOffset=$pairOffset entries=$entries keys=$keys"
            $ok = ($pairOffset -ge 24) -and ($entries -ge $pairOffset + $pairs * 4) -and
                  ($keys -ge $entries + $count * 8) -and ($keys -le $b.Length) -and
                  ($entries + $count * 8 -le $b.Length) -and ($pairOffset + $pairs * 4 -le $b.Length)
            "  tables in order and in bounds: $ok  (last glyph entry ends at $($entries + $count * 8), file $($b.Length))"
            $first = Read-U32 $b $entries
            "  entry[0]: key=$first width=$([int][sbyte]$b[$entries + 4]) flags=0x$($b[$entries + 5].ToString('x2')) bitOffset=$(Read-U16 $b ($entries + 6))"
            $n = [Math]::Min(12, $b.Length - $first)
            "  entry[0] key bytes at $($first): $([BitConverter]::ToString($b, $first, $n))"
        }
        else {
            $widthBits = Read-U16 $b 4; $height = Read-U16 $b 6; $size = Read-U32 $b 8; $pixels = Read-U32 $b 12
            "  words: widthBits=$widthBits height=$height size=$size pixels=$pixels"
            $ok = ($widthBits -gt 0) -and ($widthBits % 8 -eq 0) -and ($height -eq 12) -and
                  ($size -eq ($widthBits / 8) * $height) -and ($pixels -ge 16) -and
                  (($pixels + $size) -eq $b.Length)
            "  rules hold: $ok  (pixels+size=$($pixels + $size), file $($b.Length))"
        }
    }
}
