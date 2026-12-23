<#
.SYNOPSIS
Tests strict mode-0 OBG parsing and rendering without modifying original assets.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 process:
  powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-DqixObg.ps1
Synthetic tests are self-contained. If the research CSV is available, every
listed source is read and checked; available research PNGs are compared pixel
for pixel. Use -ProofCsv to supply another location, or -RequireCorpus to require
all 268 sources and all three research previews. No fixture files are written.
#>
[CmdletBinding()]
param(
    [string]$ProofCsv,
    [switch]$RequireCorpus
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$ProofCsv) { $ProofCsv = Join-Path $PSScriptRoot 'regional-map-evidence\obg-source-layout-proof.csv' }
Add-Type -AssemblyName System.Drawing
if (-not ('DqixObg' -as [type])) {
    if ('DqixGraphics' -as [type]) {
        throw 'Run this script in a fresh PowerShell process to load the updated DqixGraphics.cs.'
    }
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs') -ReferencedAssemblies System.Drawing
}
$script:assertions = 0
$script:rejections = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:assertions++
}
function Reject([string]$Name, [scriptblock]$Action, [type]$Expected = [IO.InvalidDataException]) {
    $exception = $null
    try { & $Action | Out-Null } catch {
        $exception = $_.Exception
        while ($null -ne $exception.InnerException) { $exception = $exception.InnerException }
    }
    Assert $Name ($null -ne $exception -and $Expected.IsInstanceOfType($exception))
    $script:rejections++
}
function W16([byte[]]$Bytes, [int]$Offset, [int]$Value) {
    $Bytes[$Offset] = $Value -band 255
    $Bytes[$Offset + 1] = ($Value -shr 8) -band 255
}
function W32([byte[]]$Bytes, [int]$Offset, [long]$Value) {
    for ($i = 0; $i -lt 4; $i++) { $Bytes[$Offset + $i] = ($Value -shr (8 * $i)) -band 255 }
}
function Fixture([int]$Width = 3, [int]$Height = 2, [int]$Count = 3) {
    $bytes = New-Object byte[] (40 + 32 * $Count + 2 * $Width * $Height)
    $bytes[0] = $Width; $bytes[1] = $Height; $bytes[3] = 0xb5
    W32 $bytes 4 $Count
    W16 $bytes 8 0xffff
    W16 $bytes 10 0x801f
    W16 $bytes 12 0x03e0
    W16 $bytes 14 0x7c00
    W16 $bytes 16 0x4210
    W16 $bytes 38 0x7fff
    return ,$bytes
}

# Bytes and expected index rows are specified independently, not decoded by the test.
$bytes = Fixture
[byte[]]$nativeTile = @(
    0x21, 0x43, 0x0f, 0x12,
    0x10, 0x20, 0x30, 0x40,
    0x11, 0x22, 0x33, 0x44,
    0x0f, 0x1f, 0x2f, 0x3f,
    0x04, 0x03, 0x02, 0x01,
    0x12, 0x34, 0xf0, 0x21,
    0x00, 0x00, 0x00, 0x00,
    0xf4, 0x32, 0x10, 0x41
)
[int[]]$indices = @(
    1,2,3,4,15,0,2,1,
    0,1,0,2,0,3,0,4,
    1,1,2,2,3,3,4,4,
    15,0,15,1,15,2,15,3,
    4,0,3,0,2,0,1,0,
    2,1,4,3,0,15,1,2,
    0,0,0,0,0,0,0,0,
    4,15,2,3,0,1,1,4
)
$colors = @{
    0 = 0
    1 = [Drawing.Color]::FromArgb(255,255,0,0).ToArgb()
    2 = [Drawing.Color]::FromArgb(255,0,255,0).ToArgb()
    3 = [Drawing.Color]::FromArgb(255,0,0,255).ToArgb()
    4 = [Drawing.Color]::FromArgb(255,132,132,132).ToArgb()
    15 = [Drawing.Color]::FromArgb(255,255,255,255).ToArgb()
}
$nativeTile.CopyTo($bytes, 40)
for ($i = 0; $i -lt 32; $i++) {
    $bytes[72 + $i] = 0x11
    $bytes[104 + $i] = 0x22
}
[int[]]$screen = @(0, 0x400, 0x800, 0xc00, 1, 0)
for ($i = 0; $i -lt $screen.Length; $i++) { W16 $bytes (136 + $i * 2) $screen[$i] }
$unchanged = [Convert]::ToBase64String($bytes)
$resource = [DqixObg]::Read($bytes)
Assert 'native header' ($resource.WidthTiles -eq 3 -and $resource.HeightTiles -eq 2 -and $resource.Mode -eq 0 -and $resource.HeaderByte3 -eq 0xb5)
Assert 'native offsets and lengths' ($resource.PaletteOffset -eq 8 -and $resource.PixelOffset -eq 40 -and $resource.ScreenOffset -eq 136 -and $resource.TileCount -eq 3 -and $resource.Pixels.Length -eq 96 -and $resource.Entries.Length -eq 6 -and $resource.Palette.Length -eq 16)
Assert 'palette zero and bit15 preserved' ($resource.Palette[0] -eq 0xffff -and $resource.Palette[1] -eq 0x801f)
Assert 'entry flags preserved' (($resource.Entries -join ',') -eq ($screen -join ','))
Assert 'raw native pixels preserved' ([Convert]::ToBase64String($resource.Pixels) -eq [Convert]::ToBase64String($bytes, 40, 96))

$tile = [DqixObg]::RenderTile($resource, 0)
$map = [DqixObg]::RenderMap($resource)
try {
    Assert 'single native tile geometry' ($tile.Width -eq 8 -and $tile.Height -eq 8)
    Assert 'native map geometry' ($map.Width -eq 24 -and $map.Height -eq 16)
    for ($y = 0; $y -lt 8; $y++) {
        for ($x = 0; $x -lt 8; $x++) {
            Assert "native pixel $x,$y" ($tile.GetPixel($x,$y).ToArgb() -eq $colors[$indices[$y * 8 + $x]])
        }
    }
    # Explicit source-coordinate transforms independently specify each screen cell.
    for ($cell = 0; $cell -lt 6; $cell++) {
        for ($y = 0; $y -lt 8; $y++) {
            for ($x = 0; $x -lt 8; $x++) {
                $sx = $x; $sy = $y
                if ($cell -eq 1 -or $cell -eq 3) { $sx = 7 - $x }
                if ($cell -eq 2 -or $cell -eq 3) { $sy = 7 - $y }
                $expected = $colors[$indices[$sy * 8 + $sx]]
                if ($cell -eq 4) { $expected = $colors[1] }
                $dx = ($cell % 3) * 8 + $x
                $dy = [int][Math]::Floor($cell / 3) * 8 + $y
                Assert "map cell $cell pixel $x,$y" ($map.GetPixel($dx,$dy).ToArgb() -eq $expected)
            }
        }
    }
} finally { $tile.Dispose(); $map.Dispose() }
$unused = [DqixObg]::RenderTile($resource, 2)
try {
    for ($y = 0; $y -lt 8; $y++) {
        for ($x = 0; $x -lt 8; $x++) {
            Assert "unreferenced tile pixel $x,$y" ($unused.GetPixel($x,$y).ToArgb() -eq $colors[2])
        }
    }
} finally { $unused.Dispose() }
Assert 'read and rendering do not mutate input' ([Convert]::ToBase64String($bytes) -eq $unchanged)
Assert 'rendering preserves native palette zero' ($resource.Palette[0] -eq 0xffff)
$copy = [byte[]]$bytes.Clone()
$detached = [DqixObg]::Read($copy)
$copy[8] = 0; $copy[40] = 0; $copy[136] = 1
Assert 'resource arrays detached from input' ($detached.Palette[0] -eq 0xffff -and $detached.Pixels[0] -eq 0x21 -and $detached.Entries[0] -eq 0)

Reject 'null input' { [DqixObg]::Read($null) } ([ArgumentNullException])
Reject 'null tile resource' { [DqixObg]::RenderTile($null, 0) } ([ArgumentNullException])
Reject 'null map resource' { [DqixObg]::RenderMap($null) } ([ArgumentNullException])
Reject 'negative render index' { [DqixObg]::RenderTile($resource, -1) } ([ArgumentOutOfRangeException])
Reject 'past-end render index' { [DqixObg]::RenderTile($resource, 3) } ([ArgumentOutOfRangeException])
for ($length = 0; $length -lt $bytes.Length; $length++) {
    $bad = New-Object byte[] $length
    [Array]::Copy($bytes, $bad, $length)
    Reject "truncated at $length" { [DqixObg]::Read($bad) }
}
foreach ($extra in @(1, 2, 32)) {
    $bad = New-Object byte[] ($bytes.Length + $extra)
    $bytes.CopyTo($bad, 0)
    Reject "trailing $extra bytes" { [DqixObg]::Read($bad) }
}
for ($mode = 1; $mode -le 255; $mode++) {
    $bad = [byte[]]$bytes.Clone(); $bad[2] = $mode
    Reject "unsupported mode $mode" { [DqixObg]::Read($bad) }
}
foreach ($dimension in @(0, 1)) {
    $bad = [byte[]]$bytes.Clone(); $bad[$dimension] = 0
    Reject "zero dimension $dimension" { [DqixObg]::Read($bad) }
    $bad = [byte[]]$bytes.Clone(); $bad[$dimension]++
    Reject "dimension length mismatch $dimension" { [DqixObg]::Read($bad) }
}
foreach ($count in @(0L, 1025L, 65536L, 134217728L, 2147483647L, 2147483648L, 4294967295L)) {
    $bad = [byte[]]$bytes.Clone(); W32 $bad 4 $count
    Reject "unsafe tile count $count" { [DqixObg]::Read($bad) }
}
for ($bank = 1; $bank -le 15; $bank++) {
    $bad = [byte[]]$bytes.Clone(); W16 $bad 146 (($bank -shl 12) -bor 0xc00)
    Reject "nonzero palette bank $bank" { [DqixObg]::Read($bad) }
}
foreach ($index in @(3, 1023)) {
    $bad = [byte[]]$bytes.Clone(); W16 $bad 146 ($index -bor 0xc00)
    Reject "out-of-range screen tile $index" { [DqixObg]::Read($bad) }
}
$minimal = [DqixObg]::Read((Fixture 1 1 1))
Assert 'minimum dimensions and count' ($minimal.ScreenOffset -eq 72 -and $minimal.Entries.Length -eq 1)
$maximum = Fixture 255 255 1024
W16 $maximum ($maximum.Length - 2) 0xfff
$maxResource = [DqixObg]::Read($maximum)
Assert 'maximum dimensions, count, index and flips' ($maxResource.WidthTiles -eq 255 -and $maxResource.HeightTiles -eq 255 -and $maxResource.TileCount -eq 1024 -and $maxResource.Entries.Length -eq 65025 -and $maxResource.Entries[65024] -eq 0xfff)
$last = [DqixObg]::RenderTile($maxResource, 1023)
try { Assert 'maximum native tile renders' ($last.Width -eq 8 -and $last.Height -eq 8 -and $last.GetPixel(0,0).A -eq 0) }
finally { $last.Dispose() }
for ($header = 0; $header -le 255; $header++) {
    $bytes[3] = $header
    Assert "uninterpreted header byte $header" ([DqixObg]::Read($bytes).HeaderByte3 -eq $header)
}

$syntheticAssertions = $script:assertions
$corpusCount = 0
$previewCount = 0
$previewPixels = 0
if (Test-Path -LiteralPath $ProofCsv -PathType Leaf) {
    $rows = @(Import-Csv -LiteralPath $ProofCsv)
    Assert 'research corpus contains exactly 268 rows' ($rows.Count -eq 268)
    foreach ($row in $rows) {
        $source = [IO.File]::ReadAllBytes($row.SourcePath)
        $obg = [DqixObg]::Read($source)
        Assert "corpus native layout $($row.Source)" (
            $obg.WidthTiles -eq [int]$row.WidthTiles -and
            $obg.HeightTiles -eq [int]$row.HeightTiles -and
            $obg.Mode -eq [int]$row.Mode -and
            $obg.HeaderByte3 -eq [int]$row.OpaqueUnconsumedHeaderByte -and
            $obg.TileCount -eq [int]$row.TileCount -and
            $obg.PaletteOffset -eq [int]$row.PaletteOffset -and
            $obg.Palette.Length -eq [int]$row.PaletteColors -and
            $obg.PixelOffset -eq [int]$row.PixelOffset -and
            $obg.Pixels.Length -eq [int]$row.PixelLength -and
            $obg.ScreenOffset -eq [int]$row.ScreenOffset -and
            $obg.Entries.Length -eq [int]$row.ScreenEntries -and
            $source.Length -eq [int]$row.ExactFileLength
        )
        $corpusCount++
        if ($row.Preview -and (Test-Path -LiteralPath $row.Preview -PathType Leaf)) {
            $actual = [DqixObg]::RenderMap($obg)
            $expected = $null
            try {
                $expected = New-Object Drawing.Bitmap $row.Preview
                Assert "research preview geometry $($row.Source)" ($actual.Width -eq $expected.Width -and $actual.Height -eq $expected.Height)
                for ($y = 0; $y -lt $actual.Height; $y++) {
                    for ($x = 0; $x -lt $actual.Width; $x++) {
                        if ($actual.GetPixel($x,$y).ToArgb() -ne $expected.GetPixel($x,$y).ToArgb()) {
                            throw "FAIL: research preview $($row.Source) pixel $x,$y"
                        }
                        $previewPixels++
                    }
                }
                Assert "research preview pixel equality $($row.Source)" $true
                $previewCount++
            } finally {
                $actual.Dispose()
                if ($null -ne $expected) { $expected.Dispose() }
            }
        }
    }
} elseif ($RequireCorpus) {
    throw "Research source-layout proof CSV not accessible: $ProofCsv"
} else {
    Write-Output "SKIP Obg research corpus validation: proof CSV is not accessible at $ProofCsv. The synthetic OBG checks did run."
}
if ($RequireCorpus) {
    Assert 'required corpus validated' ($corpusCount -eq 268)
    Assert 'required research previews compared' ($previewCount -eq 3)
}
[pscustomobject]@{
    Passed = $true
    SyntheticAssertions = $syntheticAssertions
    ExpectedRejections = $script:rejections
    CorpusSourcesRead = $corpusCount
    ResearchPreviewsEqual = $previewCount
    ResearchPixelsCompared = $previewPixels
    TotalAssertions = $script:assertions
}
