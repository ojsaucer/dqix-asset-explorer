<#
.SYNOPSIS
Reads Mobiclip frame headers from a real MODS file with the repository's own bit reader.
.DESCRIPTION
Real-checkpoint test. The layout comes from "The Mobiclip Formats" (quatric gist), sections 2.2 and
2.3. It checks that frame 0 is an intra frame in the DS variant with a quantizer in range, that the
next four frames are inter frames whose quantizer deltas stay in range, and that the reader refuses
to claim the picture body it does not decode.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\mobi-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$movie = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f/UNPACKED/data/data/movie/xenlon_OP_A.mods'
if (!(Test-Path -LiteralPath $movie)) { throw "Missing real checkpoint fixture: $movie" }
if ($null -eq ('DqixMobiclip' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

$bytes = [IO.File]::ReadAllBytes($movie)
$parsed = [DqixModsMovie]::Read($bytes, $movie)
$headers = New-Object System.Collections.Generic.List[object]
$quantizer = 0
for ($i = 0; $i -lt 5; $i++) {
    $offset = $parsed.FrameOffsets[$i]
    $size = $parsed.FrameSizes[$i]
    $payload = New-Object byte[] $size
    [Array]::Copy($bytes, $offset, $payload, 0, $size)
    $header = [DqixMobiclip]::ReadFrameHeader($payload, $quantizer)
    $headers.Add($header)
    $quantizer = $header.Quantizer
}

Assert 'Frame 0 is an intra frame' ($headers[0].Intra)
Assert 'Frame 0 uses the MODS variant, so YCgCo with planes V then U' (-not $headers[0].Moflex)
Assert 'Frame 0 has a quantizer inside 12..161' ([DqixMobiclip]::QuantizerInRange($headers[0]))
Assert 'Frame 0 header takes 10 bits' ($headers[0].BitsUsed -eq 10)
Assert 'Frames 1 to 4 are inter frames' ((-not $headers[1].Intra) -and (-not $headers[2].Intra) -and (-not $headers[3].Intra) -and (-not $headers[4].Intra))
Assert 'Frame 1 quantizer stays inside 12..161' ([DqixMobiclip]::QuantizerInRange($headers[1]))
Assert 'Frame 2 quantizer stays inside 12..161' ([DqixMobiclip]::QuantizerInRange($headers[2]))
Assert 'Frame 3 quantizer stays inside 12..161' ([DqixMobiclip]::QuantizerInRange($headers[3]))
Assert 'Frame 4 quantizer stays inside 12..161' ([DqixMobiclip]::QuantizerInRange($headers[4]))
Assert 'The reader says the picture body is not decoded' ([DqixMobiclip]::Explain() -match 'not decoded')

[ordered]@{
    Status = 'passed'; Assertions = $checks.Count; Movie = $movie
    Frame0 = $headers[0].Describe(); Running = ($headers | ForEach-Object { $_.Describe() })
    Checks = $checks.ToArray()
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) Mobiclip header assertions. Evidence: $TestRoot"
