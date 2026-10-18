function Assert-DqixCatalogIntegrity([string]$ManifestDirectory, [string]$SourceRoot, [Threading.CancellationToken]$CancellationToken) {
    $assets = @(Import-Csv -LiteralPath (Join-Path $ManifestDirectory 'assets.csv'))
    $occurrences = @(Import-Csv -LiteralPath (Join-Path $ManifestDirectory 'occurrences.csv'))
    if ($assets.Count -eq 0 -or $occurrences.Count -eq 0) { throw 'A validated catalog must contain assets and occurrences.' }
    $byId = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $pixelHashes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $images = @{}
    $sourceHashes = @{}
    function CanonicalPath([string]$Relative) {
        if (!$Relative -or [IO.Path]::IsPathRooted($Relative)) { throw 'Canonical paths must be relative.' }
        $p = Get-DqixLocalPath (Join-Path $ManifestDirectory $Relative)
        if (!(Test-DqixInside $p $ManifestDirectory) -or $p -ieq $ManifestDirectory) { throw 'Canonical path escapes manifests.' }
        return $p
    }
    function NativePath([string]$Path) {
        $p = Get-DqixLocalPath $Path
        if (!(Test-DqixInside $p $SourceRoot)) { throw 'Native input escapes source root.' }
        if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw "Missing native input: $p" }
        return $p
    }
    function VerifySource($Row) {
        if (!$Row.PSObject.Properties['SourceSHA256'] -or $Row.SourceSHA256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Missing native source fingerprint.' }
        $p = NativePath $Row.SourcePath
        if (!$sourceHashes.ContainsKey($p)) { $sourceHashes[$p] = [DqixPreparationFiles]::Hash($p,$CancellationToken) }
        if ($sourceHashes[$p] -ine $Row.SourceSHA256) { throw 'Native source hash differs from its catalog identity.' }
    }
    foreach ($asset in $assets) {
        $CancellationToken.ThrowIfCancellationRequested()
        if (!$asset.AssetId -or $byId.ContainsKey($asset.AssetId) -or $asset.PixelHash -cnotmatch '^[0-9a-f]{64}$' -or
            $asset.Language -notin @('English','Neutral') -or $asset.Kind -notin @('nitro-texture','sprite-part','native-tile-sheet','obg-tile') -or
            !$asset.Source -or !$asset.SourcePath -or !$asset.OriginalId -or !$asset.Evidence -or !$asset.Layout) { throw 'Invalid or duplicate canonical asset/provenance.' }
        $path = CanonicalPath $asset.Path
        $pixels = [DqixTextureCatalog]::Read($path)
        if ($pixels.Hash -cne $asset.PixelHash -or $pixels.Width -ne [int]$asset.Width -or $pixels.Height -ne [int]$asset.Height -or
            !$pixelHashes.Add($pixels.Hash)) { throw 'Canonical pixel identity/dimensions or deduplication differs.' }
        $null = [DqixTextureCatalog]::Read((CanonicalPath $asset.ThumbnailPath))
        VerifySource $asset
        $byId.Add($asset.AssetId, @{Asset=$asset;Path=$path;Count=0})
    }
    foreach ($row in $occurrences) {
        $CancellationToken.ThrowIfCancellationRequested()
        if (!$row.AssetId -or !$byId.ContainsKey($row.AssetId)) { throw 'Occurrence has no canonical asset.' }
        $entry = $byId[$row.AssetId]
        if ((CanonicalPath $row.CanonicalPath) -ine $entry.Path) { throw 'Occurrence canonical path differs.' }
        if (!$row.Source -or !$row.OriginalId -or !$row.Evidence -or !$row.Layout) { throw 'Occurrence lacks native provenance.' }
        $native = NativePath $row.ImagePath
        VerifySource $row
        if (!$images.ContainsKey($native)) { $images[$native] = [DqixTextureCatalog]::Read($native) }
        $pixels = $images[$native]
        if ($pixels.Hash -cne $entry.Asset.PixelHash -or $pixels.Width -ne [int]$entry.Asset.Width -or $pixels.Height -ne [int]$entry.Asset.Height) {
            throw 'Occurrence native pixels differ from canonical asset.'
        }
        $entry.Count++
    }
    foreach ($entry in $byId.Values) {
        if ($entry.Count -lt 1 -or $entry.Count -ne [int]$entry.Asset.OccurrenceCount) { throw 'Canonical occurrence count differs.' }
    }
    return [pscustomobject]@{Assets=$assets.Count;Occurrences=$occurrences.Count;NativeImages=$images.Count}
}
