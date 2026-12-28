# Agent 2 independent file readers for consolidated conversion tests. Dot-source after
# Add-Type -Path DqixIndependentReaders.cs. None of these functions call production readers.
Set-StrictMode -Version Latest

function Get-IndependentFileSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-IndependentColor555Parts([int]$Word) {
    $r5 = $Word -band 31
    $g5 = ($Word -shr 5) -band 31
    $b5 = ($Word -shr 10) -band 31
    return [pscustomobject]@{
        R = (($r5 -shl 3) -bor ($r5 -shr 2))
        G = (($g5 -shl 3) -bor ($g5 -shr 2))
        B = (($b5 -shl 3) -bor ($b5 -shr 2))
    }
}

# Parses and checks the exported editable palette JSON (palette.json) against the independent
# source palette and the inventory/source SHA-256. Returns a list of failure strings (empty = pass).
function Test-IndependentPaletteJson([string]$Path, $Source, [string]$SourceName, [string]$SourceSha, [string]$ExpectedFormat) {
    $failures = [Collections.Generic.List[string]]::new()
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { $failures.Add('palette.json is missing'); return $failures.ToArray() }
    try { $json = [IO.File]::ReadAllText($Path) | ConvertFrom-Json }
    catch { $failures.Add('palette.json does not parse as JSON: ' + $_.Exception.Message); return $failures.ToArray() }
    if ([string]$json.Kind -ne 'dqix-palette') { $failures.Add('Kind is not dqix-palette') }
    if ([int]$json.SchemaVersion -ne 1) { $failures.Add('SchemaVersion is not 1') }
    if ([string]$json.Format -ne $Source.Format -or [string]$json.Format -ne $ExpectedFormat) { $failures.Add('Format differs from the source/route') }
    if ([string]$json.Converter -ne 'palette-swatch') { $failures.Add('Converter is not palette-swatch') }
    if ([string]$json.SourceName -ne $SourceName) { $failures.Add('SourceName differs from the row OriginalPath') }
    if ([string]$json.SourceSHA256 -ne $SourceSha) { $failures.Add('SourceSHA256 differs from the source bytes hash') }
    if ([string]$json.Encoding -ne 'rgb555-le16') { $failures.Add('Encoding is not rgb555-le16') }
    $colors = @($json.Colors)
    if ([int]$json.ColorCount -ne $Source.Colors.Length -or $colors.Count -ne $Source.Colors.Length) { $failures.Add('ColorCount differs from the source') }
    $limit = [Math]::Min($colors.Count, $Source.Colors.Length)
    for ($i = 0; $i -lt $limit; $i++) {
        $c = $colors[$i]
        $word = [int]$Source.Colors[$i]
        $parts = Get-IndependentColor555Parts $word
        if ([int]$c.Index -ne $i -or [int]$c.Rgb555 -ne $word -or [int]$c.R -ne $parts.R -or [int]$c.G -ne $parts.G -or [int]$c.B -ne $parts.B) {
            $failures.Add('Color ' + $i + ' differs from the source word ' + $word)
            break
        }
    }
    if ($Source.Format -eq 'NCLR') {
        if ([int]$json.Bits -ne $Source.Bits) { $failures.Add('Bits differs from the NCLR TTLP format') }
        if ([int]$json.BankSize -ne $Source.BankSize) { $failures.Add('BankSize differs from the NCLR TTLP format') }
        $banks = @($json.Banks)
        if ($banks.Count -ne $Source.BankIds.Length) { $failures.Add('Banks count differs from the NCLR bank table') }
        $bankLimit = [Math]::Min($banks.Count, $Source.BankIds.Length)
        for ($i = 0; $i -lt $bankLimit; $i++) {
            $b = $banks[$i]
            if ([int]$b.Bank -ne [int]$Source.BankIds[$i] -or [int]$b.FirstColor -ne ($i * $Source.BankSize) -or [int]$b.ColorCount -ne $Source.BankSize) {
                $failures.Add('Bank entry ' + $i + ' differs from the NCLR PCMP/TTLP layout')
                break
            }
        }
    }
    else {
        if ($null -ne $json.PSObject.Properties['Bits']) { $failures.Add('BNCL JSON must not claim an explicit bit depth') }
        if ($null -ne $json.PSObject.Properties['Banks']) { $failures.Add('BNCL JSON must not claim an explicit bank table') }
    }
    return $failures.ToArray()
}

# Decodes palette.png with the independent PNG reader and compares every pixel to the swatch the
# source palette bytes require. Returns the reader's check object (Ok, Width, Height, PixelsCompared, Message).
function Test-IndependentPaletteSwatch([string]$Path, [byte[]]$SourceBytes) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return [pscustomobject]@{ Ok = $false; Width = 0; Height = 0; PixelsCompared = 0; Message = 'palette.png is missing' }
    }
    return [Dqix.Agent2.Test.DqixIndependentReaders]::CheckSwatch($SourceBytes, [IO.File]::ReadAllBytes($Path))
}

# Parses a written PNG with the independent decoder and returns its details or throws.
function Get-IndependentPng([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $png = [Dqix.Agent2.Test.DqixIndependentReaders]::ReadPng($bytes)
    return [pscustomobject]@{ Width = $png.Width; Height = $png.Height; ColorType = $png.ColorType; BitDepth = $png.BitDepth; ByteCount = $bytes.Length }
}
