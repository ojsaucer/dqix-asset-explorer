<#
.SYNOPSIS
Builds an evidence-backed source-layout catalog, not another blind PNG dump.
.DESCRIPTION
Reads existing inventories only. Nitro pairs must be explicitly referenced by
materials/patterns or use direct color. Related map AMBL/AMDJ archives share a
region context; unrelated archives never share a global name lookup. SPR parts
are exported separately in their stored row-major layout. Multi-bank 2D sheets
require an unambiguous bank mapping; reconstructed screens/frames are excluded.
Native PALT sheets may use separately evidenced tile banks. Unreferenced all-zero
tiles remain palette-independent transparent pixels, never invented bank assignments.
Wide v4 sprites require exact-source/SHA256 and pinned-runtime layout evidence.
.PARAMETER SourceArchives
Optionally limits Nitro collection to exact original archive source names, such as
data\pack_lv5\chara_pc.gp2. This recovery mode skips the independent 2D pass.
Large archives use bounded metadata batches while retaining one resolution context.
.PARAMETER StaticMaterialBindingsOnly
Opt-in bounded pilot: read exact 16-byte model pairing names and common material
indices. Only self-contained strict-valid model/TEX0 resources are admitted;
external palettes, raw-inspection-only data and pattern animation are not admitted.
.EXAMPLE
.\Get-DqixTextureCandidates.ps1 -OutputDirectory .\TEXTURE_CANDIDATES_SAMPLE -SampleGroups 12
.EXAMPLE
.\Get-DqixTextureCandidates.ps1 -OutputDirectory .\TEXTURE_CANDIDATES
#>
[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [string]$OutputPath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateRange(0, 10000)][int]$SampleGroups = 0,
    [string[]]$SourceArchives = @(),
    [string]$AdditionalResourcesPath,
    [switch]$AdditionalResourcesOnly,
    [switch]$FailedSpritesOnly,
    [string]$TwoDimensionalDirectory,
    [switch]$TwoDimensionalOnly,
    [switch]$StaticMaterialBindingsOnly,
    [switch]$ObgOnly,
    [string]$SpriteLayoutEvidencePath,
    [string[]]$TwoDimensionalSources=@(),
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace=$PSScriptRoot}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED\data')}
if(!$OutputPath){if($OutputDirectory){$OutputPath=$OutputDirectory}else{$OutputPath=(Join-Path $Workspace 'TEXTURE_CANDIDATES')}}
if(!$OutputDirectory){$OutputDirectory=$OutputPath}
if(!$TwoDimensionalDirectory){$TwoDimensionalDirectory=(Join-Path $Workspace 'TEXTURE_2D')}
if(!$SpriteLayoutEvidencePath){$SpriteLayoutEvidencePath=$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'data\dqix-sprite-layout-evidence.json') -PathType Leaf) { Join-Path $PSScriptRoot 'data\dqix-sprite-layout-evidence.json' } else { Join-Path $PSScriptRoot 'dqix-sprite-layout-evidence.json' })}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if($ObgOnly){
    if($AdditionalResourcesOnly -or $AdditionalResourcesPath -or $FailedSpritesOnly -or $StaticMaterialBindingsOnly -or
        $SourceArchives.Count -gt 0 -or $SampleGroups -gt 0 -or $TwoDimensionalSources.Count -gt 0){
        throw 'ObgOnly is a complete, separate verified minimap source pass.'
    }
    & "$PSScriptRoot\Get-DqixObgCandidates.ps1" -OutputDirectory $OutputPath -InventoryPath (Join-Path $TwoDimensionalDirectory 'files.csv')
    return
}
. "$PSScriptRoot\DqixGraphicsAdmission.ps1"
$spriteLayoutApprovals = Read-DqixSpriteLayoutEvidence $SpriteLayoutEvidencePath $Workspace ($PSBoundParameters.ContainsKey('SpriteLayoutEvidencePath'))
if ($AdditionalResourcesOnly -and !$AdditionalResourcesPath) { throw 'AdditionalResourcesOnly requires AdditionalResourcesPath.' }
if ($StaticMaterialBindingsOnly -and (!$AdditionalResourcesOnly -and $SourceArchives.Count -eq 0)) {
    throw 'The static binding pilot requires AdditionalResourcesOnly or exact SourceArchives.'
}
if ($FailedSpritesOnly -and ($AdditionalResourcesOnly -or $AdditionalResourcesPath -or $SourceArchives.Count -gt 0)) {
    throw 'FailedSpritesOnly must run separately from Nitro resource/archive filters.'
}
if ($TwoDimensionalOnly -and ($AdditionalResourcesOnly -or $AdditionalResourcesPath -or $SourceArchives.Count -gt 0)) {
    throw 'TwoDimensionalOnly must run separately from Nitro resource/archive filters.'
}
if($TwoDimensionalSources.Count -gt 0 -and !$TwoDimensionalOnly){throw 'Exact 2D source filters require TwoDimensionalOnly.'}
$twoSourceFilter=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($source in $TwoDimensionalSources){$null=$twoSourceFilter.Add($source)}
$twoRoot=(Resolve-Path -LiteralPath $TwoDimensionalDirectory).Path.TrimEnd('\')
$twoNamespace=[IO.Path]::GetFileName($twoRoot)
Add-Type -AssemblyName System.Drawing
if (!('DqixGraphics' -as [type])) { Add-Type -Path "$PSScriptRoot\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing }
if (!('DqixTextureEvidence' -as [type])) { Add-Type -Path "$PSScriptRoot\src\DqixDesktop\Graphics\DqixTextureEvidence.cs" -ReferencedAssemblies System.Drawing }
$output = [IO.Path]::GetFullPath($OutputPath)
$data = [IO.Path]::GetFullPath($Workspace)
# Same rule as PreparationPaths: report paths are relative to the build folder, with read fallback
# for old absolute paths and paths written under another build folder.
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
function Resolve-DqixPreparationPath([string]$Root, [string]$Path) {
    if ([string]::IsNullOrEmpty($Path)) { return $Path }
    $tree = [IO.Path]::GetFullPath($Root).TrimEnd([char[]]@('\','/'))
    if (-not [IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath((Join-Path $tree $Path.Replace('/','\')))
    }
    $full = [IO.Path]::GetFullPath($Path)
    if ([string]::Equals($full, $tree, [StringComparison]::OrdinalIgnoreCase)) { return $full }
    if ($full.StartsWith($tree + '\', [StringComparison]::OrdinalIgnoreCase)) { return $full }
    $relative = Get-DqixPreparationRelativePath $tree $full
    if (-not [IO.Path]::IsPathRooted($relative) -and $relative -ne $full) {
        return [IO.Path]::GetFullPath((Join-Path $tree $relative.Replace('/','\')))
    }
    return $full
}
function ConvertTo-DqixSanitizedText([string]$Root, [string]$Text) {
    if ([string]::IsNullOrEmpty($Text)) { return $Text }
    $tree = [IO.Path]::GetFullPath($Root).TrimEnd([char[]]@('\','/'))
    $forward = $tree.Replace('\','/')
    return $Text.Replace($tree + '\', '').Replace($tree + '/', '').Replace($forward + '/', '').Replace($tree, '.')
}
if (Test-Path -LiteralPath $output) { throw "Choose a new candidate directory: $output" }
[IO.Directory]::CreateDirectory("$output\images") | Out-Null
[IO.Directory]::CreateDirectory("$output\logs") | Out-Null
$candidates = [Collections.Generic.List[object]]::new()
$review = [Collections.Generic.List[object]]::new()
$sources = @{}
$byPath = @{}
$allRecords = [Collections.Generic.List[object]]::new()
$sha = [Security.Cryptography.SHA256]::Create()
$sequence = 0

function Get-Language([string]$Source) {
    $found = @([regex]::Matches($Source, '(?i)(?:_|-)(en|de|fr|es|it|jp|ja)(?=[_.\\ >-]|$)') |
        ForEach-Object { $_.Groups[1].Value.ToLowerInvariant() } | Sort-Object -Unique)
    if ($found.Count -gt 1) { return 'Unknown' }
    if ($found.Count -eq 1) { if ($found[0] -eq 'en') { return 'English' }; return $found[0] }
    if ($Source -match '(?i)(?:^|[\\ >_])(font|message|mes|word|text|label)(?:[\\ >_.-]|$)') { return 'Unknown' }
    return 'Neutral'
}
function Get-Category([string]$Source) {
    if ($Source -match '(?i)\\enemy\\|\\enemy\.gp2') { return 'Monsters' }
    if ($Source -match '(?i)\\map\\|\\tmap\\|\\minimap\.gp2') { return 'Environments' }
    if ($Source -match '(?i)\\effect\\|\\skill\\') { return 'Effects' }
    if ($Source -match '(?i)\\menu\\') { return 'UI' }
    if ($Source -match '(?i)\\chara\\|\\chara_sub\\|\\chara_(mp|pc|pd)\.gp2') { return 'Characters' }
    if ($Source -match '(?i)(?:^|[\\ >])(?:bg_|obj_|arrow[0-9]|cursor|window)') { return 'UI' }
    return 'Unclassified'
}
function Add-Review($Record, [string]$Reason) {
    $review.Add([pscustomobject]@{ Source = $Record.Source; SourcePath = $Record.Path; OriginalId = $Record.Key; Reason = $Reason })
}
function Add-Image($Record, [Drawing.Bitmap]$Bitmap, [string]$Name, [string]$Palette,
    [string]$Evidence, [string]$Kind, [string]$Layout, $PaletteRecord, [string]$Bindings) {
    $script:sequence++
    $path = "$output\images\i{0:D7}.png" -f $script:sequence
    try { $Bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png) }
    finally { $Bitmap.Dispose() }
    $candidates.Add([pscustomobject][ordered]@{
        ImagePath = $path; Source = $Record.Source; SourcePath = $Record.Path
        SourceTexture = $Name; Palette = $Palette; Evidence = $Evidence; Kind = $Kind
        Category = Get-Category $Record.Source; Language = Get-Language $Record.Source
        OriginalId = $Record.Key; Layout = $Layout
        PaletteSource = $(if ($null -ne $PaletteRecord) { $PaletteRecord.Source } else { '' })
        PalettePath = $(if ($null -ne $PaletteRecord) { $PaletteRecord.Path } else { '' })
        Bindings = $Bindings
        DecodedSourcePath = $(if ($Record.PSObject.Properties['Decoded']) { $Record.Decoded } else { $Record.Path })
        WrapperChain = $(if ($Record.PSObject.Properties['WrapperChain']) { $Record.WrapperChain } else { '' })
    })
}
function Fingerprint([byte[]]$Bytes) {
    return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '')
}
function Split-InfoPaths([string[]]$Paths) {
    $batches = [Collections.Generic.List[object]]::new()
    $batch = [Collections.Generic.List[string]]::new()
    $length = 5
    foreach ($path in $Paths) {
        $size = $path.Length + 3
        if ($size + 5 -gt 29000) { throw 'One Nitro source path exceeds the safe command-line length.' }
        if ($length + $size -gt 29000) {
            $batches.Add($batch.ToArray())
            $batch = [Collections.Generic.List[string]]::new()
            $length = 5
        }
        $batch.Add($path)
        $length += $size
    }
    if ($batch.Count -gt 0) { $batches.Add($batch.ToArray()) }
    return ,$batches
}
# Canonical text for a converter that will not start. CandidateNitro.cs writes the same sentence, so
# a missing tool reads the same in review.csv whichever runtime reports it.
$script:MissingToolMessage = 'The Nitro metadata tool could not be started: apicula-latest-windows\apicula.exe'
function Read-InfoBatch([string[]]$Paths, [string]$Id) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = "$PSScriptRoot\apicula-latest-windows\apicula.exe"
    $start.Arguments = 'info ' + (($Paths | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    if ($start.Arguments.Length -gt 29000) { throw 'Nitro context exceeds safe command-line length; needs smaller reference scope.' }
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        try { $null = $process.Start() }
        catch { throw $script:MissingToolMessage }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $clock=[Diagnostics.Stopwatch]::StartNew()
        while (!$process.WaitForExit(100)) {
            if ($CancellationToken.IsCancellationRequested) { $process.Kill(); $process.WaitForExit(); $CancellationToken.ThrowIfCancellationRequested() }
            if ($clock.Elapsed.TotalSeconds -gt 60) { $process.Kill(); $process.WaitForExit(); throw 'Nitro metadata inspection timed out.' }
        }
        $text = $stdout.Result
        $errors = $stderr.Result
        [IO.File]::WriteAllText("$output\logs\$Id.txt", (ConvertTo-DqixSanitizedText $data ($text + "`r`n" + $errors)))
        if ($process.ExitCode -ne 0 -or $errors -match '\[ERROR\]') { throw "Nitro metadata errors; see logs\$Id.txt" }
        return $text
    }
    finally { $process.Dispose() }
}
function Read-Info([string[]]$Paths, [string]$Id) {
    $text = [Text.StringBuilder]::new()
    $number = 0
    foreach ($batch in (Split-InfoPaths $Paths)) {
        $number++
        $null = $text.AppendLine((Read-InfoBatch $batch ($Id + '_part' + $number)))
    }
    return $text.ToString()
}
function Get-References([string]$Text) {
    $items = [Collections.Generic.List[object]]::new()
    $source = ''; $material = ''; $texture = ''; $palette = ''; $section = ''
    foreach ($line in (($Text + "`nModel END:") -split '\r?\n')) {
        if ($line -match '^(Model |Texture |Palette |Pattern Animation |Material Animation |Animation )' -or
            $line -match '^    Material \d+:') {
            if ($texture) {
                $items.Add([pscustomobject]@{ SourcePath = $source; Texture = $texture; Palette = $palette; Binding = $material; Kind = 'material' })
                $texture = ''; $palette = ''
            }
        }
        if ($line -match '^Model ') { $section = 'model'; $source = ''; $material = '' }
        elseif ($line -match '^Pattern Animation ') { $section = 'pattern'; $source = '' }
        elseif ($line -match '^(Texture |Palette |Material Animation |Animation )') { $section = 'other' }
        elseif ($line -match '^  Found In: (.+)$') { $source = $Matches[1].Trim() }
        elseif ($section -eq 'model' -and $line -match '^    Material (\d+):') { $material = 'material:' + $Matches[1] }
        elseif ($section -eq 'model' -and $line -match '^      Texture: (.+?) \(') { $texture = $Matches[1] }
        elseif ($section -eq 'model' -and $line -match '^      Palette: (.+?) \(') { $palette = $Matches[1] }
        elseif ($section -eq 'pattern' -and $line -match '^      (\d+): (.+?) / (.+)$') {
            $items.Add([pscustomobject]@{ SourcePath = $source; Texture = $Matches[2]; Palette = $Matches[3]; Binding = 'pattern-frame:' + $Matches[1]; Kind = 'pattern' })
        }
    }
    return $items.ToArray()
}
function Get-NamedEntryIndex($Entries) {
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($entry in $Entries) {
        $name = $entry.Data.Name
        if (!$index.ContainsKey($name)) { $index[$name] = [Collections.Generic.List[object]]::new() }
        $index[$name].Add($entry)
    }
    return ,$index
}
function Resolve-Named($Entries, [string]$Name, [string]$ReferencePath, $Index = $null) {
    $matches = [Collections.Generic.List[object]]::new()
    $local = [Collections.Generic.List[object]]::new()
    if ($null -ne $Index) {
        if (!$Index.ContainsKey($Name)) { return @() }
        $named = $Index[$Name]
    }
    else { $named = $Entries }
    foreach ($entry in $named) {
        if ($entry.Data.Name -cne $Name) { continue }
        $matches.Add($entry)
        if ($entry.Record.Decoded -eq $ReferencePath) { $local.Add($entry) }
    }
    if ($local.Count -gt 0) { $matches = $local }
    if ($matches.Count -eq 0) { return @() }
    $identity = $matches[0].Identity
    foreach ($entry in $matches) { if ($entry.Identity -cne $identity) { return @() } }
    return $matches.ToArray()
}
function Resolve-StaticNamed($Entries, [byte[]]$Name, [string]$ReferencePath) {
    $matches=@($Entries | Where-Object {
        $_.Record.Decoded -ceq $ReferencePath -and [DqixTextureEvidence]::RawNameEquals($_.Data.NameBytes,$Name)
    })
    if($matches.Count -ne 1){return @()}
    return $matches
}
function Get-ArchiveAliasIndex($Candidates, [string[]]$CanonicalSources) {
    $wanted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($source in $CanonicalSources) { $null = $wanted.Add($source) }
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($candidate in $Candidates) {
        $end = $candidate.Source.IndexOf(' > ', [StringComparison]::Ordinal)
        while ($end -ge 0) {
            $ancestor = $candidate.Source.Substring(0, $end)
            if ($wanted.Contains($ancestor)) {
                if (!$index.ContainsKey($ancestor)) { $index[$ancestor] = [Collections.Generic.List[object]]::new() }
                $index[$ancestor].Add($candidate)
            }
            $end = $candidate.Source.IndexOf(' > ', $end + 3, [StringComparison]::Ordinal)
        }
    }
    return ,$index
}

try {
    foreach ($export in @('TEXTURE_EXPORT', 'TEXTURE_EFFECTS')) {
        $CancellationToken.ThrowIfCancellationRequested()
        if ($export -eq 'TEXTURE_EFFECTS' -and !(Test-Path -LiteralPath "$Workspace\$export\files.csv")) { continue }
        foreach ($row in (Import-Csv -LiteralPath "$Workspace\$export\files.csv")) {
            $key = $export + ':' + $row.Id
            $resolvedInput = Resolve-DqixPreparationPath $data $row.Path
            $record = [pscustomobject]@{
                Key = $key; Source = $row.Source; Path = $resolvedInput; Decoded = $resolvedInput
                Parent = $export + ':' + $row.Parent; Status = $row.Status
                Canonical = $export + ':' + $row.CanonicalId; Context = $export + ':' + $row.Parent
            }
            if ($export -eq 'TEXTURE_EFFECTS') { $record.Source = 'data\effect\' + $row.Source }
            $sources[$key] = $record
            $byPath[$resolvedInput] = $record
            $allRecords.Add($record)
            if ($AdditionalResourcesOnly -or $FailedSpritesOnly -or $TwoDimensionalOnly) { continue }
            if ($row.Extension -notin @('.nsbmd', '.nsbtx', '.nsbtp') -or $row.Source -match '[\\/]\.svn[\\/]') { continue }
            if ($SourceArchives.Count -gt 0 -and ($record.Source -split ' > ')[0] -cnotin $SourceArchives) { continue }
            if ($row.Status -eq 'unresolved' -and $export -eq 'TEXTURE_EXPORT') {
                $record.Decoded = "$Workspace\TEXTURE_COMPRESSED\$($row.Parent)\input\$($row.Id)$($row.Extension)"
            }
            if (!(Test-Path -LiteralPath $record.Decoded)) { Add-Review $record 'Decoded source unavailable.'; continue }
            if ($row.Source -match '^data\\map\\([^\\ >.]+)\.(ambl|amdj) > ') {
                $record.Context = $export + ':map-region:' + $Matches[1]
            }
            $record | Add-Member -NotePropertyName IsNitro -NotePropertyValue $true
        }
    }
    if ($AdditionalResourcesPath) {
        foreach ($row in (Import-Csv -LiteralPath $AdditionalResourcesPath)) {
            if ($SourceArchives.Count -gt 0 -and ($row.Source -split ' > ')[0] -cnotin $SourceArchives) { continue }
            $row.Decoded = Resolve-DqixPreparationPath $data ([string]$row.Decoded)
            if (!(Test-Path -LiteralPath $row.Decoded)) { throw "Recovered decoded source unavailable: $($row.Decoded)" }
            if ($sources.ContainsKey($row.Key)) { throw "Duplicate recovered source identity: $($row.Key)" }
            $row.IsNitro=$true
            $sources[$row.Key]=$row
            $allRecords.Add($row)
        }
    }
    $nitro = @($allRecords | Where-Object { $_.PSObject.Properties.Name -contains 'IsNitro' })
    $contexts = @($nitro | Group-Object Context | Sort-Object Name)
    if ($SampleGroups -gt 0) {
        $selected = @{}
        foreach ($category in @('Monsters','Characters','Environments','Effects','UI','Unclassified')) {
            $taken = 0
            foreach ($choice in @($contexts | Where-Object { (Get-Category $_.Group[0].Source) -eq $category })) {
                $hasTextures = $false
                foreach ($item in $choice.Group) {
                    try {
                        if ([IO.Path]::GetExtension($item.Decoded) -eq '.nsbtp') { continue }
                        if (([DqixTextureEvidence]::Read($item.Decoded)).Textures.Count -gt 0) { $hasTextures = $true; break }
                    }
                    catch { Add-Review $item ("Sample resource inspection failed: " + $_.Exception.Message) }
                }
                if (!$hasTextures) { continue }
                $selected[$choice.Name] = $choice
                $taken++
                if ($taken -ge [Math]::Max(1, [int]($SampleGroups / 6))) { break }
            }
        }
        $contexts = @($selected.Values | Sort-Object Name)
    }
    $contextCount = 0
    foreach ($context in $contexts) {
        $CancellationToken.ThrowIfCancellationRequested()
        $contextCount++
        $textures = [Collections.Generic.List[object]]::new()
        $palettes = [Collections.Generic.List[object]]::new()
        $paths = @($context.Group.Decoded | Sort-Object -Unique)
        try {
            foreach ($record in $context.Group) {
                $magic = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($record.Decoded), 0, 4)
                if ($magic -eq 'BTP0') { continue }
                $resource = [DqixTextureEvidence]::Read($record.Decoded)
                foreach ($texture in $resource.Textures) {
                    $identity = [DqixTextureEvidence]::ContentIdentity($texture)
                    $textures.Add([pscustomobject]@{ Data = $texture; Record = $record; Identity = $identity; Used = $false })
                }
                foreach ($palette in $resource.Palettes) {
                    $tail = [byte[]]::new($palette.Data.Length - $palette.Offset)
                    [Buffer]::BlockCopy($palette.Data, $palette.Offset, $tail, 0, $tail.Length)
                    $palettes.Add([pscustomobject]@{ Data = $palette; Record = $record; Identity = Fingerprint $tail })
                }
            }
            if ($textures.Count -eq 0) { continue }
            if ($StaticMaterialBindingsOnly) {
                $references = @(
                    foreach ($record in $context.Group) {
                        if ([IO.Path]::GetExtension($record.Decoded) -eq '.nsbtp') { continue }
                        foreach ($binding in [DqixTextureEvidence]::ReadStaticMaterialBindings($record.Decoded)) {
                            if ($binding.Reason) {
                                Add-Review $record ("Static model=$($binding.ModelIndex) material=$($binding.MaterialIndex): " + $binding.Reason)
                                continue
                            }
                            [pscustomobject]@{
                                SourcePath=$record.Decoded; Texture=$binding.TextureNameBytes; Palette=$binding.PaletteNameBytes
                                Binding="MDL0:$($binding.BlockOffset):model:$($binding.ModelIndex):material:$($binding.MaterialIndex)"
                                Kind='static-raw-name-common-material-index'
                            }
                        }
                    }
                )
            }
            else {
                $text = Read-Info $paths ('context{0:D5}' -f $contextCount)
                $references = @(Get-References $text)
            }
            $textureIndex = Get-NamedEntryIndex $textures
            $paletteIndex = Get-NamedEntryIndex $palettes
            $pairs = @{}
            foreach ($reference in $references) {
                $storedSource = Get-DqixPreparationRelativePath $data $reference.SourcePath
                if ($StaticMaterialBindingsOnly) {
                    $ts = @(Resolve-StaticNamed $textures $reference.Texture $reference.SourcePath)
                }
                else { $ts = @(Resolve-Named $textures $reference.Texture $reference.SourcePath $textureIndex) }
                if ($ts.Count -eq 0) {
                    $textureLabel = if ($StaticMaterialBindingsOnly) { [Convert]::ToBase64String($reference.Texture) } else { $reference.Texture }
                    Add-Review $context.Group[0] "Missing or ambiguous referenced texture '$textureLabel' in $storedSource."
                    continue
                }
                $ps = @()
                if ($ts[0].Data.Format -ne 7) {
                    if (!$reference.Palette) { Add-Review $ts[0].Record "Referenced indexed texture '$($reference.Texture)' has no palette."; continue }
                    if ($StaticMaterialBindingsOnly) {
                        $ps = @(Resolve-StaticNamed $palettes $reference.Palette $reference.SourcePath)
                    }
                    else { $ps = @(Resolve-Named $palettes $reference.Palette $reference.SourcePath $paletteIndex) }
                    if ($ps.Count -eq 0) {
                        $paletteLabel = if ($StaticMaterialBindingsOnly) { [Convert]::ToBase64String($reference.Palette) } else { $reference.Palette }
                        if ($StaticMaterialBindingsOnly) {
                            Add-Review $ts[0].Record "Missing or ambiguous referenced palette '$paletteLabel' in $storedSource; external context is not admitted by the static self-contained pilot."
                        }
                        else { Add-Review $ts[0].Record "Missing or ambiguous referenced palette '$paletteLabel'." }
                        continue
                    }
                }
                foreach ($t in $ts) {
                    $p = if ($ps.Count -gt 0) { $ps | Sort-Object { $_.Record.Key } | Select-Object -First 1 } else { $null }
                    $pairKey = if ($StaticMaterialBindingsOnly) {
                        $t.Record.Key + ':' + $t.Data.BlockOffset + ':' + $t.Data.EntryIndex + ':' + [Convert]::ToBase64String($reference.Palette)
                    }
                    else { $t.Record.Key + ':' + $t.Data.Name + ':' + $reference.Palette }
                    if (!$pairs.ContainsKey($pairKey)) {
                        $pairs[$pairKey] = [pscustomobject]@{
                            Texture = $t; Palette = $p; Evidence = $reference.Kind + '-named-reference'
                            Bindings = [Collections.Generic.List[string]]::new()
                        }
                    }
                    $pairs[$pairKey].Bindings.Add($storedSource + ' #' + $reference.Binding)
                    $t.Used = $true
                }
            }
            foreach ($t in $textures) {
                if (!$t.Used -and $t.Data.Format -eq 7) {
                    $pairs[$t.Record.Key + ':' + $t.Data.Name + ':direct'] = [pscustomobject]@{
                        Texture = $t; Palette = $null; Evidence = 'direct-color-no-palette'
                        Bindings = [Collections.Generic.List[string]]::new()
                    }
                    $t.Used = $true
                }
                elseif (!$t.Used) {
                    if ($StaticMaterialBindingsOnly) {
                        Add-Review $t.Record "Texture '$($t.Data.Name)' TEX0:$($t.Data.BlockOffset):$($t.Data.EntryIndex) raw=$([Convert]::ToBase64String($t.Data.NameBytes)) has no exact self-contained common-material-index pair; external models/palettes and runtime selection remain unproven."
                    }
                    else { Add-Review $t.Record "Texture '$($t.Data.Name)' has no unambiguous material/pattern palette reference in its source context." }
                }
            }
            foreach ($key in @($pairs.Keys | Sort-Object)) {
                $pair = $pairs[$key]; $t = $pair.Texture; $p = $pair.Palette
                try {
                    $bitmap = [DqixTextureEvidence]::Decode($t.Data, $(if ($p) { $p.Data } else { $null }))
                    Add-Image $t.Record $bitmap $t.Data.Name $(if ($p) { $p.Data.Name } else { '' }) $pair.Evidence 'nitro-texture' `
                        "native $($t.Data.Width)x$($t.Data.Height); DS format $($t.Data.Format)" $(if ($p) { $p.Record } else { $null }) `
                        (($pair.Bindings | Sort-Object -Unique) -join ' | ')
                }
                catch { Add-Review $t.Record ("Texture decode rejected: " + $_.Exception.Message) }
            }
        }
        catch { foreach ($record in $context.Group) { Add-Review $record ("Context inspection failed: " + $_.Exception.Message) } }
        if (($contextCount % 100) -eq 0) { Write-Host "Inspected $contextCount/$($contexts.Count) Nitro contexts; $($candidates.Count) candidates." }
    }

    $twoFiles = @{}
    $failedSpriteRecords=[Collections.Generic.List[object]]::new()
    $spriteBySource = @{}
    $ambiguousSpriteSources = @{}
    foreach ($row in (Import-Csv -LiteralPath "$twoRoot\files.csv")) {
        $resolvedTwo = Resolve-DqixPreparationPath $data $row.Path
        $record = [pscustomobject]@{
            Key = $twoNamespace + ':' + $row.Id; Source = $row.Source; Path = $resolvedTwo; Kind = $row.Kind
        }
        $twoFiles[$row.Id] = $record
        if ($row.Kind -eq 'SPR') {
            # A source that names two records cannot prove which member is the English peer, so the
            # byte-identity check never uses it and the row is admitted.
            if ($spriteBySource.ContainsKey($row.Source)) { $spriteBySource.Remove($row.Source); $ambiguousSpriteSources[$row.Source] = $true }
            elseif (!$ambiguousSpriteSources.ContainsKey($row.Source)) { $spriteBySource[$row.Source] = $record }
        }
        if ($row.Kind -eq 'SPR' -and $row.Status -eq 'failed') {
            $failedSpriteRecords.Add([pscustomobject]@{ Name=$row.Id; Group=@($row) })
        }
    }
    $images = @(Import-Csv -LiteralPath "$twoRoot\images.csv" | ForEach-Object {
        $image = $_.PSObject.Copy()
        $image.Path = Resolve-DqixPreparationPath $data ([string]$image.Path)
        $image
    })
    $spriteRecords = @($images | Where-Object Kind -eq 'sprite-frame' | Group-Object Id | Sort-Object Name)
    if ($FailedSpritesOnly) { $spriteRecords=@($failedSpriteRecords.ToArray()) }
    elseif (!$AdditionalResourcesOnly -and $SourceArchives.Count -eq 0) { $spriteRecords+=@($failedSpriteRecords.ToArray()) }
    if ($SourceArchives.Count -gt 0 -or $AdditionalResourcesOnly) { $spriteRecords = @() }
    if ($SampleGroups -gt 0) {
        $spriteRecords = @($spriteRecords | Where-Object { (Get-Language $_.Group[0].Source) -in @('English','Neutral') } | Select-Object -First $SampleGroups)
    }
    foreach ($group in $spriteRecords) {
        $CancellationToken.ThrowIfCancellationRequested()
        $record = $twoFiles[$group.Name]
        if($twoSourceFilter.Count -gt 0 -and !$twoSourceFilter.Contains($record.Source)){continue}
        # The separator before a member inside an archive is ' > ', so the rule must catch both forms.
        if ($record.Source -match '(?:[\\/]| > )\.svn[\\/]') { Add-Review $record 'Development copy excluded from primary runtime candidates.'; continue }
        $language = Get-Language $record.Source
        if ($language -notin @('English','Neutral')) {
            # The ROM ships the sprite family in French, Spanish, German and Italian, so those parts are
            # applicable resources. A part is dropped only when its bytes equal the English member's bytes.
            if ($language -notin @('de','es','fr','it')) { Add-Review $record 'Non-English or uncertain text language.'; continue }
            $peerSource = $record.Source -replace '_(de|es|fr|it)(?=\.spr$)','_en'
            $peer = $spriteBySource[$peerSource]
            $duplicate = $false
            if ($peerSource -ne $record.Source -and $peer -and (Test-Path -LiteralPath $peer.Path -PathType Leaf) -and
                (Test-Path -LiteralPath $record.Path -PathType Leaf)) {
                $duplicate = ((Get-FileHash -LiteralPath $record.Path -Algorithm SHA256).Hash -eq
                    (Get-FileHash -LiteralPath $peer.Path -Algorithm SHA256).Hash)
            }
            if ($duplicate) {
                Add-Review $record ("Byte-identical to the English member " + $peerSource + "; skipped as a duplicate by content identity, not by language.")
                continue
            }
        }
        try {
            $sprite = [DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes($record.Path))
            $layoutApproval = Get-DqixSpriteLayoutApproval $spriteLayoutApprovals $record.Source $record.Path
            for ($f = 0; $f -lt $sprite.Frames.Count; $f++) {
                for ($p = 0; $p -lt $sprite.Frames[$f].Parts.Count; $p++) {
                    $part = $sprite.Frames[$f].Parts[$p]
                    if ($sprite.Version -eq 4 -and ($part.Width -gt 128 -or $part.Height -gt 128) -and !$layoutApproval) {
                        Add-Review $record "Wide v4 SPR part frame=$f part=$p is structurally parsed, but its asset-specific row-major upload path is unverified; excluded from the primary library."
                        continue
                    }
                    $bitmap = [DqixTextureEvidence]::SpritePart($part.Width, $part.Height, $sprite.Bits, $part.Pixels, $sprite.Palette)
                    $name = [IO.Path]::GetFileNameWithoutExtension($record.Path) + ('_f{0:D3}_part{1:D2}' -f $f, $p)
                    $partEvidence='embedded-sprite-part-palette'
                    if ($layoutApproval) { $partEvidence+='; '+$layoutApproval.Evidence+'; source SHA256='+$layoutApproval.SourceSHA256 }
                    Add-Image $record $bitmap $name 'embedded' $partEvidence 'sprite-part' `
                        "row-major; frame=$f; part=$p; x=$($part.X); y=$($part.Y); bits=$($sprite.Bits); paletteOffset=$($sprite.PaletteOffset)" `
                        $record ''
                }
            }
        }
        catch { Add-Review $record ("Sprite part decode failed: " + $_.Exception.Message) }
    }

    $sheets = @($images | Where-Object Kind -eq 'raw-tiles' | Group-Object Id | Sort-Object Name)
    if ($SourceArchives.Count -gt 0 -or $AdditionalResourcesOnly -or $FailedSpritesOnly) { $sheets = @() }
    $sheetAccepted = 0
    $screens = @($images | Where-Object Kind -eq 'screen-layer')
    foreach ($group in $sheets) {
        $CancellationToken.ThrowIfCancellationRequested()
        $record = $twoFiles[$group.Name]
        if($twoSourceFilter.Count -gt 0 -and !$twoSourceFilter.Contains($record.Source)){continue}
        if ($record.Source -match '(?:[\\/]| > )\.svn[\\/]') { Add-Review $record 'Development copy excluded.'; continue }
        $first = $group.Group[0]
        try {
            $bytes = [IO.File]::ReadAllBytes($record.Path)
            $tiles = if ($record.Kind -eq 'NCGR') { [DqixGraphics]::ReadNcgr($bytes) } else { [DqixGraphics]::ReadTiles($bytes) }
            if ($tiles.DisplayDimensions) { Add-Review $record 'Tile sheet uses inferred display geometry, not a native layout.'; continue }
            if ($tiles.VramTransfer) { Add-Review $record 'VRAM transfer texture layout needs a runtime mapping.'; continue }
            $paletteRecord = $twoFiles[$first.PaletteId]
            $paletteBytes = [IO.File]::ReadAllBytes($paletteRecord.Path)
            $bankCount = if ($paletteRecord.Kind -eq 'NCLR') { ([DqixGraphics]::ReadNclr($paletteBytes)).Banks.Length } else { ([DqixGraphics]::ReadPalette($paletteBytes)).Length / (1 -shl $tiles.Bits) }
            $chosen = $null
            $evidence = ''
            if ($bankCount -eq 1 -and $first.Pairing -eq 'exact-basename') {
                $chosen = $first; $evidence = 'exact-source-basename-single-palette'
            }
            else {
                $uses = @($screens | Where-Object { $_.TilesId -eq $group.Name -and $_.PaletteId -eq $first.PaletteId })
                $banks = @{}
                foreach ($use in $uses) {
                    $screenRecord = $twoFiles[$use.Id]
                    if ((Get-Language $screenRecord.Source) -notin @('English','Neutral')) { continue }
                    $scBytes = [IO.File]::ReadAllBytes($screenRecord.Path)
                    $screen = if ($screenRecord.Kind -eq 'NSCR') { [DqixGraphics]::ReadNscr($scBytes) } else { [DqixGraphics]::ReadScreen($scBytes) }
                    foreach ($entry in $screen.Entries) {
                        $tile = [int]$entry -band 1023
                        $bank = if ($tiles.Bits -eq 8 -and $screen.ColorMode -eq 1) { 0 } else { ([int]$entry -shr 12) -band 15 }
                        if ($banks.ContainsKey($tile) -and $banks[$tile] -ne $bank) { throw 'Source tile is used with multiple genuine banks; no single source-sheet palette assignment.' }
                        $banks[$tile] = $bank
                    }
                }
                $uniqueBanks = @($banks.Values | Sort-Object -Unique)
                if ($banks.Count -eq $tiles.Count -and $uniqueBanks.Count -eq 1) {
                    $chosen = $group.Group | Where-Object { [int]$_.PaletteBank -eq $uniqueBanks[0] } | Select-Object -First 1
                    $evidence = 'screen-references-all-source-tiles-single-bank'
                }
            }
            if ($null -eq $chosen -and $paletteRecord.Kind -eq 'PALT') {
                $nativeScreens=[Collections.Generic.List[DqixGraphics+Screen]]::new()
                $screenEvidence=[Collections.Generic.List[object]]::new()
                foreach ($use in $uses) {
                    $screenRecord=$twoFiles[$use.Id]
                    if ((Get-Language $screenRecord.Source) -notin @('English','Neutral')) { continue }
                    $screenBytes=[IO.File]::ReadAllBytes($screenRecord.Path)
                    $screen=if ($screenRecord.Kind -eq 'NSCR') { [DqixGraphics]::ReadNscr($screenBytes) } else { [DqixGraphics]::ReadScreen($screenBytes) }
                    $nativeScreens.Add($screen)
                    $screenEvidence.Add(@{Source=$screenRecord.Source;SourcePath=$screenRecord.Path;SHA256=(Fingerprint $screenBytes)})
                }
                if ($nativeScreens.Count -gt 0) {
                    $tileBanks=[DqixGraphics]::ResolveTileBanks($tiles,$nativeScreens.ToArray())
                    $bitmap=[DqixGraphics]::RenderTiles($tiles,([DqixGraphics]::ReadPalette($paletteBytes)),$tileBanks)
                    $bindings=@{SchemaVersion=1;Kind='native-tile-palette-map';TileBanks=$tileBanks;Screens=@($screenEvidence.ToArray())}|ConvertTo-Json -Depth 6 -Compress
                    Add-Image $record $bitmap ([IO.Path]::GetFileNameWithoutExtension($record.Path)) 'per-tile:screen-evidenced' `
                        'screen-evidenced-native-tile-banks; -1 denotes proven all-zero transparent unreferenced tiles, not a guessed bank' `
                        'native-tile-sheet' "native $($tiles.Width*8)x$($tiles.Height*8); bits=$($tiles.Bits); linear=$($tiles.Linear)" $paletteRecord $bindings
                    $sheetAccepted++
                    if ($SampleGroups -gt 0 -and $sheetAccepted -ge $SampleGroups) { break }
                    continue
                }
            }
            if ($null -eq $chosen) { Add-Review $record 'No evidenced palette for every tile in the native sheet; blanket bank variants excluded.'; continue }
            $bitmap = [Drawing.Bitmap]::new($chosen.Path)
            Add-Image $record $bitmap ([IO.Path]::GetFileNameWithoutExtension($record.Path)) ('bank:' + $chosen.PaletteBank) `
                $evidence 'native-tile-sheet' "native $($tiles.Width * 8)x$($tiles.Height * 8); bits=$($tiles.Bits); linear=$($tiles.Linear)" $paletteRecord ''
            $sheetAccepted++
            if ($SampleGroups -gt 0 -and $sheetAccepted -ge $SampleGroups) { break }
        }
        catch { Add-Review $record ("Tile-sheet eligibility failed: " + $_.Exception.Message) }
    }

    # Expand exact duplicate archive aliases without copying their image bytes.
    $baseCandidates = @($candidates.ToArray())
    $duplicateArchives = @($allRecords | Where-Object Status -eq 'duplicate-archive')
    $canonicalSources = @($duplicateArchives | Where-Object { $sources.ContainsKey($_.Canonical) } |
        ForEach-Object { $sources[$_.Canonical].Source })
    $aliasIndex = Get-ArchiveAliasIndex $baseCandidates $canonicalSources
    foreach ($duplicate in $duplicateArchives) {
        if (!$sources.ContainsKey($duplicate.Canonical)) { continue }
        $canonical = $sources[$duplicate.Canonical]
        if (!$aliasIndex.ContainsKey($canonical.Source)) { continue }
        foreach ($candidate in $aliasIndex[$canonical.Source]) {
            $alias = $candidate.PSObject.Copy()
            $alias.Source = $duplicate.Source + $candidate.Source.Substring($canonical.Source.Length)
            $alias.OriginalId = $duplicate.Key + ':alias:' + $candidate.OriginalId
            $alias.SourcePath = $duplicate.Path
            $alias.Language = Get-Language $alias.Source
            $alias.Category = Get-Category $alias.Source
            $alias.Evidence += '; byte-identical-archive-alias'
            $candidates.Add($alias)
        }
    }
    $candidateColumns = @('ImagePath','Source','SourcePath','SourceTexture','Palette','Evidence','Kind','Category','Language','OriginalId','Layout','PaletteSource','PalettePath','Bindings','DecodedSourcePath','WrapperChain')
    $candidateRows = @(foreach ($candidate in $candidates) {
        $row = $candidate.PSObject.Copy()
        $row.ImagePath = Get-DqixPreparationRelativePath $data ([string]$row.ImagePath)
        $row.SourcePath = Get-DqixPreparationRelativePath $data ([string]$row.SourcePath)
        $row.PalettePath = Get-DqixPreparationRelativePath $data ([string]$row.PalettePath)
        $row.DecodedSourcePath = Get-DqixPreparationRelativePath $data ([string]$row.DecodedSourcePath)
        $row
    })
    if ($candidateRows.Count -gt 0) { $candidateRows | Export-Csv -LiteralPath "$output\candidates.csv" -NoTypeInformation -Encoding UTF8 }
    else { ('"' + ($candidateColumns -join '","') + '"') | Set-Content -LiteralPath "$output\candidates.csv" -Encoding UTF8 }
    $reviewRows = @(foreach ($entry in $review) {
        $row = $entry.PSObject.Copy()
        $row.SourcePath = Get-DqixPreparationRelativePath $data ([string]$row.SourcePath)
        $row
    })
    if ($reviewRows.Count -gt 0) { $reviewRows | Export-Csv -LiteralPath "$output\review.csv" -NoTypeInformation -Encoding UTF8 }
    else { '"Source","SourcePath","OriginalId","Reason"' | Set-Content -LiteralPath "$output\review.csv" -Encoding UTF8 }
    $summary = [ordered]@{
        CandidateOccurrences = $candidates.Count; ReviewItems = $review.Count; NitroContexts = $contexts.Count
        Sample = ($SampleGroups -gt 0); Images = $sequence; CompleteGameCoverageClaimed = $false
        SourceArchives = @($SourceArchives)
    }
    $summary | ConvertTo-Json | Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
    $summary | Format-List
}
finally { $sha.Dispose() }
