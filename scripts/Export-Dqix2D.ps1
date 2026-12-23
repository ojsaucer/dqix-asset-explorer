<#
.SYNOPSIS
Exports DQIX SPR, CHAR/PALT/SCRN and Nintendo NCGR/NCLR/NSCR graphics to a fresh directory.
.DESCRIPTION
Use -ManifestPath for a CSV containing Path, Source, Id, Status, or -InputDirectory.
Relative manifest paths are resolved against the manifest's directory. Every input is
inventoried; recognized 2D extensions/signatures override upstream skip statuses.
The known .svn-base suffix is ignored only for format selection and basename
pairing; original member names, paths and provenance are retained unchanged.
Files inside .svn\prop-base are explicitly inventoried as SVN metadata without
attempting image decoding, even if their names end in .spr.svn-base. Files inside
.svn\text-base remain eligible for normal graphics decoding.
Known archive-extracted, duplicate-archive and nitro-input records outside this pass
are inventoried without reading their bytes. Generic unresolved/failed records are
still inspected; unknown formats require only a four-byte header read.
Progress is printed after every 500 inventoried/processed files and at phase boundaries.
PAC members are
extracted recursively into unique entry directories without changing source assets.
PNG provenance is in images.csv; files.csv includes input and extracted-member status.
failed.csv and unresolved.csv always exist, even when empty. summary.json deliberately
has Complete=false: animation, Nitro cell layouts and .lia composition are not decoded.

Pairing is confined to the same source directory or PAC member group: exact basename
first, otherwise a unique palette/tileset in that group. Multiple candidates are
reported, not selected by size or guessed prefix. All 4bpp raw tile palette banks
are retained, even when screens exist. Screen PNGs are individual layers, NOT a
claim of complete game-screen composition. Index zero is transparent in every bank.
SPR version 3 uses 4bpp; version 4 uses 8bpp (validated on local n001a_test and
dqa_rox). Exponent 4 parts are supported (validated on local waku).
Standard Nitro NCGR supports tiled and explicitly dimensioned linear 4bpp/8bpp.
NCLR PCMP sparse bank IDs are retained; absent banks are never invented. NCGR 1D
tile sheets use a documented display-only 32-column arrangement, not cell geometry.
NSCR text maps use DS 32x32-tile panel order; affine and extended-affine maps are
supported. NCER/NANR composition and VRAM-transfer animation remain unresolved.

Examples:
  .\Export-Dqix2D.ps1 -ManifestPath .\TEXTURE_EXPORT\files.csv -OutputDirectory .\TEXTURE_2D
  .\Export-Dqix2D.ps1 -InputDirectory .\my_samples -OutputDirectory .\my_2d_output
#>
[CmdletBinding(DefaultParameterSetName = 'Manifest')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Manifest')][string]$ManifestPath,
    [Parameter(Mandatory = $true, ParameterSetName = 'Directory')][string]$InputDirectory,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateRange(1, 64)][int]$MaxPacDepth = 16,
    [ValidateRange(1, 2048)][int]$MaxInputMiB = 512,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('DqixGraphics' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs') -ReferencedAssemblies System.Drawing
}

$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Output must be a fresh directory: $output" }
# Same rule as PreparationPaths: report paths are relative to the build folder. The script writes
# straight to the declared output, so no staging folder or GUID reaches a report.
function Get-DqixPreparationRelativePath([string]$Root, [string]$Path) {
    if ([string]::IsNullOrEmpty($Path)) { return $Path }
    if (-not [IO.Path]::IsPathRooted($Path)) { return $Path }
    $full = [IO.Path]::GetFullPath($Path)
    $tree = [IO.Path]::GetFullPath($Root).TrimEnd([char[]]@('\','/'))
    if ([string]::Equals($full, $tree, [StringComparison]::OrdinalIgnoreCase)) { return '.' }
    if ($full.StartsWith($tree + '\', [StringComparison]::OrdinalIgnoreCase)) { return $full.Substring($tree.Length + 1) }
    $anchors = @('UNPACKED','FONT_MASK_LIBRARY','SYMBOL_LIBRARY_ROM','TEXTURE_EXPORT','TEXTURE_2D','TEXTURE_MAPS','TEXTURE_WRAPPED','TEXTURE_CANDIDATES','TEXTURE_CONTEXT','TEXTURE_METADATA','TEXTURE_LIBRARY','TEXTURE_EFFECTS','checkpoint','UNIVERSAL_INVENTORY')
    $parts = @($full.Replace('\','/').Split([char[]]@('/'), [StringSplitOptions]::RemoveEmptyEntries))
    for ($start = 0; $start -lt $parts.Count; $start++) {
        foreach ($anchor in $anchors) {
            if ([string]::Equals($parts[$start], $anchor, [StringComparison]::OrdinalIgnoreCase)) {
                return ($parts[$start..($parts.Count - 1)] -join '\')
            }
        }
    }
    return $Path
}
$inputRows = @()
if ($PSCmdlet.ParameterSetName -eq 'Manifest') {
    $manifest = (Resolve-Path -LiteralPath $ManifestPath).Path
    $basePath = Split-Path -Parent $manifest
    $dataRoot = Split-Path -Parent $basePath
    if ([string]::IsNullOrEmpty($dataRoot)) { $dataRoot = $basePath }
    $inputRows = @(Import-Csv -LiteralPath $manifest)
    if ($inputRows.Count -gt 0) {
        foreach ($column in @('Path', 'Source', 'Id', 'Status')) {
            if ($inputRows[0].PSObject.Properties.Name -notcontains $column) {
                throw "Manifest is missing required column: $column"
            }
        }
    }
}
else {
    $basePath = (Resolve-Path -LiteralPath $InputDirectory).Path
    if (-not (Test-Path -LiteralPath $basePath -PathType Container)) { throw 'InputDirectory is not a directory.' }
    $dataRoot = Split-Path -Parent $basePath
    if ([string]::IsNullOrEmpty($dataRoot)) { $dataRoot = $basePath }
    if ($output.StartsWith($basePath.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'OutputDirectory must not be inside InputDirectory.'
    }
    $inputRows = @(Get-ChildItem -LiteralPath $basePath -File -Recurse | Sort-Object FullName | ForEach-Object {
        [pscustomobject]@{ Path = $_.FullName; Source = $_.FullName.Substring($basePath.TrimEnd('\').Length + 1); Id = ''; Status = 'input' }
    })
}

New-Item -ItemType Directory -Path $output | Out-Null
$files = New-Object 'System.Collections.Generic.List[object]'
$images = New-Object 'System.Collections.Generic.List[object]'
$issues = New-Object 'System.Collections.Generic.List[object]'
$queue = New-Object 'System.Collections.Generic.Queue[object]'
$counter = 0
$processed = 0

function New-Record($path, $source, $originalId, $upstream, $parent, $group, $member, $depth, $signature = '') {
    $script:counter++
    $record = [pscustomobject]@{
        Id = ('d{0:d7}' -f $script:counter); OriginalId = $originalId; Parent = $parent
        Source = $source; Path = $path; UpstreamStatus = $upstream; Member = $member
        Group = $group; Depth = $depth; Kind = ''; Status = 'pending'; Detail = ''
        Signature = $signature; Family = 'DQIX'; Data = $null; Paired = $false
    }
    $files.Add($record)
    return $record
}
function Issue($record, [string]$status, [string]$reason) {
    $issues.Add([pscustomobject]@{
        Id = $record.Id; OriginalId = $record.OriginalId; Parent = $record.Parent
        Source = $record.Source; Path = $record.Path; Kind = $record.Kind
        Status = $status; Detail = $reason
    })
    if ($record.Status -ne 'failed') { $record.Status = $status }
    $record.Detail = ($record.Detail + ' ' + $reason).Trim()
}
function Read-Bytes($record) {
    $item = Get-Item -LiteralPath $record.Path
    if ($item.PSIsContainer) { throw 'Input path is a directory.' }
    if ($item.Length -gt [long]$MaxInputMiB * 1MB) { throw "Input exceeds MaxInputMiB=$MaxInputMiB." }
    return ,([IO.File]::ReadAllBytes($record.Path))
}
function Read-Magic($record) {
    $stream = [IO.File]::OpenRead($record.Path)
    try {
        $header = New-Object byte[] 4
        $count = $stream.Read($header, 0, 4)
        if ($count -eq 4) { return [Text.Encoding]::ASCII.GetString($header) }
        return ''
    }
    finally { $stream.Dispose() }
}
function Format-Name([string]$member) {
    return ([IO.Path]::GetFileName($member) -replace '(?i)\.svn-base$', '')
}
function Save-Image($record, $bitmap, [string]$name, [string]$kind, $palette, $tiles, $frame, $bank, [string]$pairing) {
    $folder = Join-Path (Join-Path $output 'png') $record.Id
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    $target = Join-Path $folder ($name + '.png')
    try {
        if (Test-Path -LiteralPath $target) { throw "Refusing PNG overwrite: $target" }
        $bitmap.Save($target, [Drawing.Imaging.ImageFormat]::Png)
        $images.Add([pscustomobject]@{
            Id = $record.Id; OriginalId = $record.OriginalId; Source = $record.Source
            InputPath = $record.Path; Path = $target; Kind = $kind
            Frame = $frame; PaletteBank = $bank; Width = $bitmap.Width; Height = $bitmap.Height
            PaletteId = $(if ($null -ne $palette) { $palette.Id } else { '' })
            PaletteSource = $(if ($null -ne $palette) { $palette.Source } else { '' })
            TilesId = $(if ($null -ne $tiles) { $tiles.Id } else { '' })
            TilesSource = $(if ($null -ne $tiles) { $tiles.Source } else { '' })
            Pairing = $pairing
        })
    }
    finally { $bitmap.Dispose() }
}
function Choose-Pair($record, $candidates, [string]$kind) {
    $stem = [IO.Path]::GetFileNameWithoutExtension((Format-Name $record.Member))
    $exact = @($candidates | Where-Object { [IO.Path]::GetFileNameWithoutExtension((Format-Name $_.Member)) -eq $stem })
    if ($exact.Count -eq 1) { return [pscustomobject]@{ Record = $exact[0]; Method = 'exact-basename' } }
    if ($exact.Count -eq 0 -and $candidates.Count -eq 1) {
        return [pscustomobject]@{ Record = $candidates[0]; Method = 'unique-in-group' }
    }
    $ids = @($candidates | ForEach-Object { $_.Id + ':' + $_.Member }) -join '; '
    Issue $record 'unresolved' "Missing or ambiguous $kind pairing. Candidates: [$ids]"
    return $null
}
function Write-Report([string]$name, $rows, [string[]]$columns) {
    $path = Join-Path $output $name
    $items = @($rows)
    if ($items.Count -gt 0) {
        $projected = @(foreach ($item in $items) {
            $fields = [ordered]@{}
            foreach ($column in $columns) {
                $value = if ($item.PSObject.Properties[$column]) { $item.$column } else { '' }
                if ($column -eq 'Path' -or $column -eq 'InputPath') {
                    $value = Get-DqixPreparationRelativePath $dataRoot ([string]$value)
                }
                $fields[$column] = $value
            }
            [pscustomobject]$fields
        })
        $projected | Export-Csv -LiteralPath $path -NoTypeInformation -Encoding UTF8
    }
    else { ('"' + ($columns -join '","') + '"') | Set-Content -LiteralPath $path -Encoding UTF8 }
}

Write-Host ("DQIX 2D: inventorying {0} inputs; output {1}" -f $inputRows.Count, $output)
foreach ($row in $inputRows) {
    $CancellationToken.ThrowIfCancellationRequested()
    $path = [string]$row.Path
    try {
        if (-not [IO.Path]::IsPathRooted($path)) {
            $fromBase = Join-Path $basePath $path
            if (Test-Path -LiteralPath $fromBase) { $path = $fromBase }
            elseif ($path -match '^(UNPACKED|FONT_MASK_LIBRARY|SYMBOL_LIBRARY_ROM|TEXTURE_EXPORT|TEXTURE_2D|TEXTURE_MAPS|TEXTURE_WRAPPED|TEXTURE_CANDIDATES|TEXTURE_CONTEXT|TEXTURE_METADATA|TEXTURE_LIBRARY|TEXTURE_EFFECTS|checkpoint|UNIVERSAL_INVENTORY)([\\/]|$)' -or (Test-Path -LiteralPath (Join-Path $dataRoot $path))) { $path = Join-Path $dataRoot $path }
            else { $path = $fromBase }
        }
        $path = [IO.Path]::GetFullPath($path)
        $group = 'dir:' + (Get-DqixPreparationRelativePath $dataRoot ([IO.Path]::GetDirectoryName($path))).ToLowerInvariant()
        $signature = if ($row.PSObject.Properties.Name -contains 'Signature') { [string]$row.Signature } else { '' }
        $record = New-Record $path ([string]$row.Source) ([string]$row.Id) ([string]$row.Status) '' $group ([IO.Path]::GetFileName($path)) 0 $signature
        $queue.Enqueue($record)
    }
    catch {
        $record = New-Record $path ([string]$row.Source) ([string]$row.Id) ([string]$row.Status) '' '' '' 0
        Issue $record 'failed' $_.Exception.Message
    }
    if ($files.Count % 500 -eq 0) { Write-Host ("DQIX 2D: inventoried {0}/{1} inputs" -f $files.Count, $inputRows.Count) }
}

Write-Host ("DQIX 2D: processing {0} queued inputs" -f $queue.Count)
while ($queue.Count -gt 0) {
    $CancellationToken.ThrowIfCancellationRequested()
    $record = $queue.Dequeue()
    try {
        $formatName = Format-Name $record.Member
        $ext = [IO.Path]::GetExtension($formatName).ToLowerInvariant()
        $metadataPaths = @($record.Path, $record.Source, $record.Member) -join '|'
        if (($metadataPaths -replace '/', '\') -match '(?:^|[\\:|])\.svn\\prop-base(?:\\|$)') {
            $record.Kind = 'SVN-metadata'
            Issue $record 'skipped-metadata' 'No payload read: .svn\prop-base stores Subversion property metadata, not the graphics named by its .svn-base filename.'
            continue
        }
        $known2D = $ext -in @('.spr', '.pac', '.bncg', '.bncl', '.bnsc', '.ncgr', '.nclr', '.nscr', '.ncg', '.ncl', '.nsc') -or $record.Signature -in @('CHAR', 'PALT', 'SCRN', 'RGCN', 'RLCN', 'RCSN')
        if (-not $known2D -and $record.UpstreamStatus -in @('archive-extracted', 'duplicate-archive', 'nitro-input')) {
            $record.Kind = $ext
            Issue $record 'skipped-upstream' "No payload read: upstream status '$($record.UpstreamStatus)' identifies an already handled archive or Nitro input outside this pass; retained as inventory, not claimed rendered."
            continue
        }
        $magic = Read-Magic $record
        $record.Signature = $magic
        $supported = $ext -eq '.spr' -or ($ext -eq '.pac' -and $magic -ne 'NARC') -or $magic -in @('CHAR', 'PALT', 'SCRN', 'RGCN', 'RLCN', 'RCSN')
        if ($supported) { $bytes = Read-Bytes $record }
        # Never infer LZ10 compression from SPR's legitimate 10 00 03 00 header.
        if ($ext -eq '.spr') {
            $record.Kind = 'SPR'
            $sprite = [DqixGraphics]::ReadSprite($bytes)
            for ($f = 0; $f -lt $sprite.Frames.Count; $f++) {
                Save-Image $record ([DqixGraphics]::RenderFrame($sprite, $f)) ('frame_{0:d4}' -f $f) 'sprite-frame' $null $null $f '' 'embedded-palette'
            }
            $record.Status = 'exported'
            $record.Detail = "$($sprite.Frames.Count) static frames; version $($sprite.Version), $($sprite.Bits)bpp; $($sprite.TrailingBytes) trailing bytes."
            if ($sprite.TrailingBytes -gt 0) {
                Issue $record 'partial' 'Trailing SPR animation metadata is not decoded; all static frames exported.'
            }
        }
        elseif ($magic -eq 'CHAR') { $record.Kind = 'CHAR'; $record.Data = [DqixGraphics]::ReadTiles($bytes); $record.Status = 'decoded' }
        elseif ($magic -eq 'PALT') { $record.Kind = 'PALT'; $record.Data = [DqixGraphics]::ReadPalette($bytes); $record.Status = 'decoded' }
        elseif ($magic -eq 'SCRN') { $record.Kind = 'SCRN'; $record.Data = [DqixGraphics]::ReadScreen($bytes); $record.Status = 'decoded' }
        elseif ($magic -eq 'RGCN') { $record.Kind = 'NCGR'; $record.Family = 'Nitro'; $record.Data = [DqixGraphics]::ReadNcgr($bytes); $record.Status = 'decoded' }
        elseif ($magic -eq 'RLCN') { $record.Kind = 'NCLR'; $record.Family = 'Nitro'; $record.Data = [DqixGraphics]::ReadNclr($bytes); $record.Status = 'decoded' }
        elseif ($magic -eq 'RCSN') { $record.Kind = 'NSCR'; $record.Family = 'Nitro'; $record.Data = [DqixGraphics]::ReadNscr($bytes); $record.Status = 'decoded' }
        elseif ($ext -eq '.pac' -and $magic -ne 'NARC') {
            $record.Kind = 'PAC'
            if ($record.Depth -ge $MaxPacDepth) { throw "PAC recursion exceeds MaxPacDepth=$MaxPacDepth." }
            if ($formatName -match '^tdata_[^.]+\.pac$') {
                Issue $record 'unresolved' 'tdata language PAC format is not the supported named-entry chain.'
                continue
            }
            $entries = [DqixGraphics]::ReadPac($bytes)
            $index = 0
            foreach ($entry in $entries) {
                $entryRoot = Join-Path (Join-Path (Join-Path $output 'pac') $record.Id) ('entry_{0:d5}' -f $index)
                $target = Join-Path $entryRoot $entry.Name
                [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
                $stream = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
                try { $stream.Write($entry.Data, 0, $entry.Data.Length) } finally { $stream.Dispose() }
                $memberDir = [IO.Path]::GetDirectoryName($entry.Name)
                $child = New-Record $target ($record.Source + '::' + $entry.Name) $record.OriginalId 'pac-member' $record.Id ('pac:' + $record.Id + ':' + $memberDir.ToLowerInvariant()) $entry.Name ($record.Depth + 1)
                $queue.Enqueue($child)
                $index++
            }
            $record.Status = 'extracted'
            $record.Detail = "$($entries.Count) members; extraction does not imply all members were rendered."
        }
        else {
            $record.Kind = if ($magic -eq 'NARC') { 'NARC' } elseif ($ext -eq '.lia') { 'LIA' } else { $ext }
            Issue $record 'unresolved' 'Not decoded by this pass (includes NCER/NANR cell/animation composition, NARC, layouts, unknown and non-image data); consult upstream provenance.'
        }
    }
    catch { Issue $record 'failed' $_.Exception.Message }
    finally {
        $processed++
        if ($processed % 500 -eq 0) {
            Write-Host ("DQIX 2D: processed {0} files, {1} queued, {2} PNGs, {3} issues" -f $processed, $queue.Count, $images.Count, $issues.Count)
        }
    }
}

$groups = @($files | Where-Object { $_.Kind -in @('CHAR', 'PALT', 'SCRN', 'NCGR', 'NCLR', 'NSCR') -and $null -ne $_.Data } | Group-Object -Property Group,Family)
Write-Host ("DQIX 2D: pairing/rendering {0} graphics groups" -f $groups.Count)
$renderedGroups = 0
foreach ($group in $groups) {
    $CancellationToken.ThrowIfCancellationRequested()
    $tilesets = @($group.Group | Where-Object { $_.Kind -in @('CHAR', 'NCGR') })
    $palettes = @($group.Group | Where-Object { $_.Kind -in @('PALT', 'NCLR') })
    $screens = @($group.Group | Where-Object { $_.Kind -in @('SCRN', 'NSCR') })
    foreach ($tiles in $tilesets) {
        $pair = Choose-Pair $tiles $palettes 'palette'
        if ($null -eq $pair) { continue }
        $palette = $pair.Record
        try {
            if ($palette.Kind -eq 'NCLR') { $bankIds = @($palette.Data.Banks) }
            else {
                $banks = if ($tiles.Data.Bits -eq 4) { $palette.Data.Length / 16 } else { 1 }
                if ($tiles.Data.Bits -eq 4 -and $palette.Data.Length % 16 -ne 0) { throw 'Partial 4bpp palette bank is not supported.' }
                $bankIds = @(0..($banks - 1))
            }
            foreach ($bank in $bankIds) {
                Save-Image $tiles ([DqixGraphics]::RenderTiles($tiles.Data, $palette.Data, $bank)) ('tiles_bank_{0:d2}' -f $bank) 'raw-tiles' $palette $tiles '' $bank $pair.Method
            }
            $palette.Paired = $true
            $tiles.Status = 'exported'
            $tiles.Detail = "$($bankIds.Count) raw tile palette variants. These are tile sheets, not cell/layout composition."
            if ($tiles.Kind -eq 'NCGR') {
                $tiles.Detail += " $($tiles.Data.Bits)bpp; linear=$($tiles.Data.Linear); displayOnlyDimensions=$($tiles.Data.DisplayDimensions); OBJ mapping=$($tiles.Data.Mapping)."
                if ($tiles.Data.VramTransfer) { Issue $tiles 'partial' 'NCGR VRAM-transfer data exported raw; transfer/cell animation is not composed.' }
            }
            if ($screens.Count -eq 0) { Issue $tiles 'partial' 'No screen mapping in group; raw tile sheets only.' }
        }
        catch { Issue $tiles 'failed' $_.Exception.Message }
    }
    foreach ($screen in $screens) {
        $tilePair = Choose-Pair $screen $tilesets 'tileset'
        if ($null -eq $tilePair) { continue }
        $tiles = $tilePair.Record
        $palettePair = Choose-Pair $screen $palettes 'palette'
        if ($null -eq $palettePair) { continue }
        $palette = $palettePair.Record
        try {
            Save-Image $screen ([DqixGraphics]::RenderScreen($tiles.Data, $palette.Data, $screen.Data)) 'screen' 'screen-layer' $palette $tiles '' 'per-entry' ($tilePair.Method + ';' + $palettePair.Method)
            $screen.Status = 'exported'
            $screen.Detail = 'Individual screen layer; .lia positioning and game-screen composition are not decoded.'
            $palette.Paired = $true
            $tiles.Paired = $true
        }
        catch { Issue $screen 'failed' $_.Exception.Message }
    }
    foreach ($palette in $palettes) {
        if ($palette.Paired) { $palette.Status = 'used'; $palette.Detail = 'Palette used by one or more exported images.' }
        else { Issue $palette 'unresolved' 'Palette has no successfully rendered pairing.' }
    }
    foreach ($tiles in $tilesets) {
        if ($screens.Count -gt 0 -and -not $tiles.Paired -and $tiles.Status -eq 'exported') {
            Issue $tiles 'partial' 'No successfully paired screen mapping; raw tile sheets only.'
        }
    }
    $renderedGroups++
    if ($renderedGroups % 500 -eq 0) { Write-Host ("DQIX 2D: rendered {0}/{1} groups, {2} PNGs" -f $renderedGroups, $groups.Count, $images.Count) }
}

$fileColumns = @('Id', 'OriginalId', 'Parent', 'Source', 'Path', 'UpstreamStatus', 'Member', 'Group', 'Depth', 'Signature', 'Family', 'Kind', 'Status', 'Detail')
$issueColumns = @('Id', 'OriginalId', 'Parent', 'Source', 'Path', 'Kind', 'Status', 'Detail')
Write-Report 'files.csv' $files.ToArray() $fileColumns
Write-Report 'images.csv' $images.ToArray() @('Id', 'OriginalId', 'Source', 'InputPath', 'Path', 'Kind', 'Frame', 'PaletteBank', 'Width', 'Height', 'PaletteId', 'PaletteSource', 'TilesId', 'TilesSource', 'Pairing')
Write-Report 'failed.csv' @($issues | Where-Object Status -eq 'failed') $issueColumns
Write-Report 'unresolved.csv' @($issues | Where-Object Status -ne 'failed') $issueColumns
$summary = [ordered]@{
    Complete = $false
    InputCount = $inputRows.Count
    InventoriedFiles = $files.Count
    PngCount = $images.Count
    StaticFrames = @($images | Where-Object Kind -eq 'sprite-frame').Count
    TileSheets = @($images | Where-Object Kind -eq 'raw-tiles').Count
    ScreenLayers = @($images | Where-Object Kind -eq 'screen-layer').Count
    Failed = @($issues | Where-Object Status -eq 'failed').Count
    Unresolved = @($issues | Where-Object Status -ne 'failed').Count
    SkippedUpstream = @($files | Where-Object Status -eq 'skipped-upstream').Count
    SkippedMetadata = @($files | Where-Object Status -eq 'skipped-metadata').Count
            OutputDirectory = Get-DqixPreparationRelativePath $dataRoot $output
    Limitations = @(
        'SPR animation metadata is not decoded; local version-3 4bpp and version-4 8bpp static frames are supported.',
        'Nitro NCGR/NCLR raw textures and NSCR layers are supported; NCER/NANR cells, animations, VRAM transfers and tdata PAC are not composed.',
        'NCGR tiled 1D display dimensions are not sprite geometry; linear NCGR without a reliable pitch is rejected. Unknown Nitro variants and missing PCMP banks are explicit failures.',
        'Ambiguous palettes/tilesets are reported, never guessed; grouping is directory or PAC-member directory.',
        'Screen layers and raw tiles are not complete game-screen compositions; .lia positioning is undecoded.',
        'Unknown, non-image and upstream-handled formats remain explicitly unresolved in this pass.'
    )
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding UTF8
Write-Host ("DQIX 2D: finished {0} files, {1} PNGs, {2} failed, {3} unresolved (including {4} upstream and {5} metadata skips); Complete=false" -f $files.Count, $images.Count, $summary.Failed, $summary.Unresolved, $summary.SkippedUpstream, $summary.SkippedMetadata)
[pscustomobject]$summary
