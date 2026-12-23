<#
.SYNOPSIS
Validates PNG decoding, exported counts, and unchanged original source files.
.EXAMPLE
.\Test-DqixExport.ps1 -ExportPath .\TEXTURE_EXPORT
.DESCRIPTION
Writes png-index.csv and validation.json in the export directory. Any invalid
PNG, count mismatch, or changed original file makes validation fail. Successful
validation verifies the exported artifacts, not complete game-format coverage.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ExportPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $ExportPath).Path
Add-Type -AssemblyName System.Drawing
$failures = [Collections.Generic.List[object]]::new()
$images = [Collections.Generic.List[object]]::new()
$sha = [Security.Cryptography.SHA256]::Create()
$sourcesChecked = 0
$sourceChecksAvailable = $false
$pngFiles = @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter '*.png')
try {
    foreach ($file in $pngFiles) {
        $stream = $null
        $image = $null
        try {
            $stream = [IO.File]::OpenRead($file.FullName)
            $image = [Drawing.Image]::FromStream($stream, $false, $true)
            if ($image.RawFormat.Guid -ne [Drawing.Imaging.ImageFormat]::Png.Guid) {
                throw 'File extension is PNG but image encoding is not PNG.'
            }
            if ($image.Width -le 0 -or $image.Height -le 0) {
                throw 'Invalid image dimensions.'
            }
            # Force raster decoding rather than merely reading the PNG header.
            $bitmap = [Drawing.Bitmap]::new($image)
            try { $null = $bitmap.GetPixel($bitmap.Width - 1, $bitmap.Height - 1) }
            finally { $bitmap.Dispose() }
            $stream.Position = 0
            $images.Add([pscustomobject][ordered]@{
                Path = $file.FullName.Substring($root.Length + 1)
                Width = $image.Width; Height = $image.Height; Bytes = $file.Length
                SHA256 = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '')
            })
        }
        catch {
            $failures.Add([pscustomobject]@{ Path = $file.FullName; Error = $_.Exception.Message })
        }
        finally {
            if ($null -ne $image) { $image.Dispose() }
            if ($null -ne $stream) { $stream.Dispose() }
        }
    }
    $manifestPath = Join-Path $root 'files.csv'
    if (Test-Path -LiteralPath $manifestPath) {
        $sourceRecords = @(Import-Csv -LiteralPath $manifestPath)
        $sourceChecksAvailable = $sourceRecords.Count -gt 0 -and
            $sourceRecords[0].PSObject.Properties.Name -contains 'SHA256'
        if ($sourceChecksAvailable) {
        foreach ($record in ($sourceRecords | Where-Object { $_.Parent -eq '' })) {
            try {
                if (!$record.SHA256) { throw 'Original source has no recorded checksum.' }
                $stream = [IO.File]::OpenRead($record.Path)
                try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
                finally { $stream.Dispose() }
                if ($hash -ne $record.SHA256) { throw 'Original source checksum has changed.' }
                $sourcesChecked++
            }
            catch {
                $failures.Add([pscustomobject]@{ Path = $record.Path; Error = $_.Exception.Message })
            }
        }
        }
    }
    $conversionPath = Join-Path $root 'conversions.csv'
    if (Test-Path -LiteralPath $conversionPath) {
        $expected = (Import-Csv -LiteralPath $conversionPath | Measure-Object PNGs -Sum).Sum
        if ($pngFiles.Count -ne $expected) {
            $failures.Add([pscustomobject]@{
                Path = $root; Error = "PNG count mismatch: manifest $expected, disk $($pngFiles.Count)."
            })
        }
    }
    $imageManifestPath = Join-Path $root 'images.csv'
    if (Test-Path -LiteralPath $imageManifestPath) {
        $declaredImages = @(Import-Csv -LiteralPath $imageManifestPath)
        if ($pngFiles.Count -ne $declaredImages.Count) {
            $failures.Add([pscustomobject]@{
                Path = $root; Error = "Image manifest count $($declaredImages.Count) differs from disk count $($pngFiles.Count)."
            })
        }
        $byPath = @{}
        foreach ($imageRecord in $images) { $byPath[(Join-Path $root $imageRecord.Path)] = $imageRecord }
        foreach ($declared in $declaredImages) {
            if (!$byPath.ContainsKey($declared.Path)) {
                $failures.Add([pscustomobject]@{ Path = $declared.Path; Error = 'Declared image was not validated.' })
            }
            elseif ([int]$declared.Width -ne $byPath[$declared.Path].Width -or
                [int]$declared.Height -ne $byPath[$declared.Path].Height) {
                $failures.Add([pscustomobject]@{ Path = $declared.Path; Error = 'Image dimensions do not match manifest.' })
            }
        }
    }
}
finally {
    $sha.Dispose()
}
$images | Export-Csv -LiteralPath "$root\png-index.csv" -NoTypeInformation -Encoding UTF8
$result = [ordered]@{
    PNGFiles = $pngFiles.Count
    ValidatedPNGs = $images.Count
    UnchangedOriginals = $sourcesChecked
    OriginalChecksumsAvailable = $sourceChecksAvailable
    FailureCount = $failures.Count
    Failures = @($failures.ToArray())
    ArtifactValidationPassed = ($failures.Count -eq 0)
    FullGameCoverageVerified = $false
}
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$root\validation.json" -Encoding UTF8
$result | Format-List
if ($failures.Count -gt 0) {
    throw "Export validation failed. See $root\validation.json"
}
