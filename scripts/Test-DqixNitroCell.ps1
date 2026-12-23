[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws4')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
# DqixGraphics supplies the NCGR tiles and NCLR palette the cell raster draws from; the view is the
# control the panel will host. DqixGraphics reads a NARC-stamped member through DqixNarc, so that
# helper is compiled in the same assembly.
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs", "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs", "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs", "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixNitroCell.cs", "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixNitroCellView.cs") -ReferencedAssemblies System.Drawing, System.Windows.Forms

$script:checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (-not $Ok) { throw $Message }
    $script:checks++
}

function Read-Nitro([byte[]]$Bytes, [string]$Source) {
    return [DqixNitroResource]::Read($Bytes, $Source)
}

# A refusal must name its rule. The exception message carries the reader's own text.
function Assert-Reject([byte[]]$Bytes, [string]$Rule) {
    $message = ''
    try { [void][DqixNitroResource]::Read($Bytes, 'refusal fixture') }
    catch { $message = $_.Exception.Message }
    Assert ($message -like "*$Rule*") "Expected a $Rule refusal, got: $message"
}

# Spec section 7 gives paths relative to the build directory. Use the exact path when the
# workspace has it, otherwise locate the same relative tail under the one build folder.
function Resolve-Spec([string]$Relative) {
    $direct = Join-Path $Workspace $Relative
    if (Test-Path -LiteralPath $direct) { return $direct }
    $tail = ($Relative -replace '/', '\')
    $leaf = Split-Path $Relative -Leaf
    foreach ($hit in Get-ChildItem -Path $Workspace -Recurse -File -Filter $leaf -ErrorAction SilentlyContinue) {
        if ($hit.FullName.EndsWith($tail, [StringComparison]::OrdinalIgnoreCase)) { return $hit.FullName }
    }
    return $null
}

function Get-PixelText([Drawing.Bitmap]$Image) {
    $text = New-Object System.Text.StringBuilder
    for ($y = 0; $y -lt $Image.Height; $y++) {
        for ($x = 0; $x -lt $Image.Width; $x++) { [void]$text.Append($Image.GetPixel($x, $y).ToArgb().ToString('x8', [Globalization.CultureInfo]::InvariantCulture)) }
    }
    return $text.ToString()
}

Write-Output "Nitro cell and animation reader, published layouts for CEBK objects and ABNK frames"

# ---- Cell bank fixtures ------------------------------------------------------------------------
$minimap = Resolve-Spec 'UNPACKED/data/data/ani/obj_minimap.NCER'
if (-not $minimap) { throw 'Fixture obj_minimap.NCER not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($minimap)
$r = Read-Nitro $bytes $minimap
Assert ($bytes.Length -eq 699) "obj_minimap.NCER is $($bytes.Length) bytes, expected 699."
Assert ($r.Magic -eq 'NCER') 'obj_minimap.NCER magic is not NCER.'
Assert ($r.Version -eq 256) 'obj_minimap.NCER version is not 0x0100.'
Assert ($r.Blocks.Count -eq 3) 'obj_minimap.NCER does not hold 3 blocks.'
Assert ($r.Blocks[0].Tag -eq 'CEBK' -and $r.Blocks[0].Size -eq 648) "obj_minimap.NCER CEBK is $($r.Blocks[0].Tag)/$($r.Blocks[0].Size), expected CEBK/648."
Assert ($r.Blocks[1].Tag -eq 'LABL' -and $r.Blocks[1].Size -eq 23) "obj_minimap.NCER LABL is $($r.Blocks[1].Tag)/$($r.Blocks[1].Size), expected LABL/23."
Assert ($r.Blocks[2].Tag -eq 'UEXT' -and $r.Blocks[2].Size -eq 12) "obj_minimap.NCER UEXT is $($r.Blocks[2].Tag)/$($r.Blocks[2].Size), expected UEXT/12."
Assert ($r.CellCount -eq 44) "obj_minimap.NCER has $($r.CellCount) cells, expected 44."
Assert ($r.UseBounds -eq 0) "obj_minimap.NCER useBounds is $($r.UseBounds), expected 0."
Assert ($r.CellArrayOffset -eq 24) 'obj_minimap.NCER cellArrayOffset is not 24.'
Assert ($r.SelectorByteScale -eq 0) "obj_minimap.NCER selector byte scale is $($r.SelectorByteScale), expected 0."
Assert ($r.Cells.Count -eq 44) "obj_minimap.NCER lists $($r.Cells.Count) entries, expected 44."
Assert ($r.CellsDecoded -eq $true) 'obj_minimap.NCER did not decode its cell objects.'
# 44 cells, one object each, six bytes per object: the object array is exactly 44 * 6.
Assert ($r.ObjectArrayBytes -eq 264) "obj_minimap.NCER object array is $($r.ObjectArrayBytes) bytes, expected 264."
Assert ($r.Cells[0].ObjectCount -eq 1 -and $r.Cells[0].ObjectOffset -eq 0) "obj_minimap.NCER first entry is ($($r.Cells[0].ObjectCount),$($r.Cells[0].ObjectOffset)), expected (1,0)."
Assert ($r.Cells[1].ObjectOffset -eq 6 -and $r.Cells[2].ObjectOffset -eq 12 -and $r.Cells[3].ObjectOffset -eq 18) 'obj_minimap.NCER object offsets are not 0,6,12,18.'
Assert ($r.Cells[0].ObjectCount -eq 1) 'obj_minimap.NCER first entry should hold one object.'
Assert ($r.Cells[0].Objects[0].Width -eq 32 -and $r.Cells[0].Objects[0].Height -eq 8) "obj_minimap.NCER first object is $($r.Cells[0].Objects[0].Width)x$($r.Cells[0].Objects[0].Height), expected 32x8."
Assert ($r.Cells[0].Objects[0].X -eq -16 -and $r.Cells[0].Objects[0].Y -eq 0) 'obj_minimap.NCER first object origin is not (-16,0).'
Assert ($r.Cells[3].Objects[0].TileIndex -eq 72 -and $r.Cells[3].Objects[0].PaletteBank -eq 4) 'obj_minimap.NCER fourth object is not tile 72 in bank 4.'
Assert ($r.SkippedEntries -eq 0) "obj_minimap.NCER skipped $($r.SkippedEntries) cell(s)."
Assert ($r.Labels.Count -eq 1 -and $r.Labels[0] -eq 'CellAnime0') "obj_minimap.NCER labels are '$($r.Labels -join ',')', expected CellAnime0."
Assert ($r.Uext -eq '00000000') "obj_minimap.NCER uext is '$($r.Uext)', expected 00000000."
Assert ($r.State() -eq 'named') "obj_minimap.NCER state is '$($r.State())', expected named."
Assert ($r.Summary() -eq 'obj_minimap.NCER: 44 cell(s) with 44 object(s) decoded, 1 label(s), selector scale 0.') "obj_minimap.NCER summary is '$($r.Summary())'."
$json = $r.Json()
Assert ($json.StartsWith('{"file":"obj_minimap.NCER","magic":"NCER","version":256,"fileSize":699,"blocks":["CEBK","LABL","UEXT"]')) 'obj_minimap.NCER JSON header does not match the layout shape.'
Assert ($json -like '*"cellCount":44,"useBounds":0,"cellArrayOffset":24,"selectorByteScale":0*') 'obj_minimap.NCER JSON cell fields do not match the layout shape.'
Assert ($json -like '*"objectArrayBytes":264,"cellsDecoded":true,*') 'obj_minimap.NCER JSON object fields do not match the layout shape.'
Assert ($json.Contains('"labels":["CellAnime0"],"uext":"00000000","state":"named"}')) 'obj_minimap.NCER JSON tail does not match the layout shape.'

$field = Resolve-Spec 'TEXTURE_2D/pac/d0007662/entry_00000/tmap_field_obj.NCER'
if (-not $field) { $field = Resolve-Spec 'UNPACKED/data/data/ani/tmap_field_obj.NCER' }
if (-not $field) { throw 'Fixture tmap_field_obj.NCER not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($field)
$r = Read-Nitro $bytes $field
Assert ($r.CellCount -eq 7) "tmap_field_obj.NCER has $($r.CellCount) cells, expected 7."
Assert ($r.Cells[0].ObjectCount -eq 1 -and $r.Cells[0].ObjectOffset -eq 0) 'tmap_field_obj.NCER first entry is not (1,0).'
Assert ($r.Cells[1].ObjectOffset -eq 6 -and $r.Cells[2].ObjectOffset -eq 12 -and $r.Cells[3].ObjectOffset -eq 18) 'tmap_field_obj.NCER object offsets are not 0,6,12,18 in the first four entries.'
# The last cell holds two objects at byte 36: a 32x16 tile group at x=64 and a 64x32 group at x=0.
Assert ($r.Cells[6].ObjectCount -eq 2 -and $r.Cells[6].ObjectOffset -eq 36) "tmap_field_obj.NCER last entry is ($($r.Cells[6].ObjectCount),$($r.Cells[6].ObjectOffset)), expected (2,36)."
Assert ($r.Cells[6].Width -eq 96 -and $r.Cells[6].Height -eq 32) "tmap_field_obj.NCER last cell is $($r.Cells[6].Width)x$($r.Cells[6].Height), expected 96x32."
Assert ($r.Cells[6].Objects[0].X -eq 64 -and $r.Cells[6].Objects[0].TileIndex -eq 24) 'tmap_field_obj.NCER last cell first object is not tile 24 at x=64.'
Assert ($r.Cells[6].Objects[1].Width -eq 64 -and $r.Cells[6].Objects[1].TileIndex -eq 32) 'tmap_field_obj.NCER last cell second object is not a 64x32 group at tile 32.'
# Seven cells, eight objects: six cells of one object and one of two.
Assert ($r.ObjectArrayBytes -eq 48) "tmap_field_obj.NCER object array is $($r.ObjectArrayBytes) bytes, expected 48."

$jr = Resolve-Spec 'TEXTURE_2D/pac/d0000070/entry_00002/jr_cell_sub_obj.NCER'
if (-not $jr) { throw 'Fixture jr_cell_sub_obj.NCER not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($jr)
$r = Read-Nitro $bytes $jr
Assert ($bytes.Length -eq 99) "jr_cell_sub_obj.NCER is $($bytes.Length) bytes, expected 99."
Assert ($r.CellCount -eq 1) "jr_cell_sub_obj.NCER has $($r.CellCount) cells, expected 1."
Assert ($r.Cells[0].ObjectCount -eq 1 -and $r.Cells[0].ObjectOffset -eq 0) 'jr_cell_sub_obj.NCER entry is not (1,0).'
Assert ($r.Cells[0].Objects[0].Width -eq 16 -and $r.Cells[0].Objects[0].Height -eq 16) 'jr_cell_sub_obj.NCER object is not 16x16.'
Assert ($r.ObjectArrayBytes -eq 8) "jr_cell_sub_obj.NCER object array is $($r.ObjectArrayBytes) bytes, expected 8 (six bytes and two of padding)."
Assert ($r.Labels.Count -eq 1 -and $r.Labels[0] -eq 'CellAnime0') 'jr_cell_sub_obj.NCER label is not CellAnime0.'

# ---- Animation bank fixtures -------------------------------------------------------------------
$anim = Resolve-Spec 'TEXTURE_2D/pac/d0007662/entry_00001/tmap_field_obj.NANR'
if (-not $anim) { $anim = Resolve-Spec 'UNPACKED/data/data/ani/tmap_field_obj.NANR' }
if (-not $anim) { throw 'Fixture tmap_field_obj.NANR not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($anim)
$r = Read-Nitro $bytes $anim
Assert ($r.Magic -eq 'NANR') 'tmap_field_obj.NANR magic is not NANR.'
Assert ($r.Blocks[0].Tag -eq 'ABNK' -and $r.Blocks[0].Size -eq 60) "tmap_field_obj.NANR ABNK is $($r.Blocks[0].Tag)/$($r.Blocks[0].Size), expected ABNK/60."
Assert ($r.SequenceCount -eq 1) "tmap_field_obj.NANR sequenceCount is $($r.SequenceCount), expected 1."
Assert ($r.FrameTotal -eq 1) "tmap_field_obj.NANR frame total is $($r.FrameTotal), expected 1."
Assert ($r.ArrayA -eq 24 -and $r.ArrayB -eq 40 -and $r.ArrayC -eq 48) "tmap_field_obj.NANR arrays are $($r.ArrayA)/$($r.ArrayB)/$($r.ArrayC), expected 24/40/48."
Assert ($r.AnimationDecoded -eq $true) 'tmap_field_obj.NANR did not decode its frames.'
Assert ($r.Sequences.Count -eq 1) "tmap_field_obj.NANR lists $($r.Sequences.Count) sequence(s), expected 1."
Assert ($r.Sequences[0].FrameCount -eq 1 -and $r.Sequences[0].Frames.Count -eq 1) 'tmap_field_obj.NANR sequence does not hold one frame.'
Assert ($r.Sequences[0].AnimationType -eq 0 -and $r.Sequences[0].CellType -eq 1) 'tmap_field_obj.NANR sequence is not a unique-cell sequence.'
Assert ($r.Sequences[0].Frames[0].Duration -eq 4) "tmap_field_obj.NANR duration is $($r.Sequences[0].Frames[0].Duration), expected 4 ticks."
Assert ($r.CellAt(0, 0) -eq 6) "tmap_field_obj.NANR frame 0 names cell $($r.CellAt(0, 0)), expected 6."
Assert ($r.Json() -like '*"sequenceCount":1,"frameTotal":1,"arrays":{"a":24,"b":40,"c":48},"sequencesDecoded":true*') 'tmap_field_obj.NANR JSON does not match the layout shape.'
Assert ($r.Summary() -eq 'tmap_field_obj.NANR: 1 sequence(s) with 1 frame(s) decoded, 1 label(s), first at 6 cell.') "tmap_field_obj.NANR summary is '$($r.Summary())'."

# ---- The named pair: one cell at two frames ----------------------------------------------------
$titleNcer = Resolve-Spec 'TEXTURE_2D/pac/d0006348/entry_00002/titleget.NCER'
$titleNanr = Resolve-Spec 'TEXTURE_2D/pac/d0006348/entry_00003/titleget.NANR'
$titleNcgr = Resolve-Spec 'TEXTURE_2D/pac/d0006348/entry_00000/titleget_chara.NCGR'
$titleNclr = Resolve-Spec 'TEXTURE_2D/pac/d0006348/entry_00001/titleget_pltt.NCLR'
if ($titleNcer -and $titleNanr) {
    $cells = Read-Nitro ([IO.File]::ReadAllBytes($titleNcer)) $titleNcer
    $bank = Read-Nitro ([IO.File]::ReadAllBytes($titleNanr)) $titleNanr
    Assert ($cells.CellCount -eq 4) "titleget.NCER has $($cells.CellCount) cells, expected 4."
    Assert ($cells.Cells[0].Width -eq 64 -and $cells.Cells[0].Height -eq 32) 'titleget.NCER cell 0 is not 64x32.'
    Assert ($cells.Cells[2].Objects[0].TileIndex -eq 64) "titleget.NCER cell 2 names tile $($cells.Cells[2].Objects[0].TileIndex), expected 64."
    Assert ($bank.Sequences.Count -eq 1) 'titleget.NANR does not hold one sequence.'
    $sequence = $bank.Sequences[0]
    Assert ($sequence.FrameCount -eq 6 -and $sequence.Frames.Count -eq 6) 'titleget.NANR sequence does not hold six frames.'
    Assert ($sequence.LoopMode -eq 2) "titleget.NANR loop mode is $($sequence.LoopMode), expected 2 (repeat)."
    Assert ($sequence.Ticks -eq 24) "titleget.NANR sequence lasts $($sequence.Ticks) ticks, expected 24."
    $chosen = @(0..($sequence.Frames.Count - 1) | ForEach-Object { $bank.CellAt(0, $_) })
    Assert (($chosen -join ',') -eq '0,1,2,3,2,1') "titleget.NANR names cells $($chosen -join ',') across its frames, expected 0,1,2,3,2,1."
    # Frame 2 and frame 4 both name cell 2: the same cell at two frames.
    Assert ($bank.CellAt(0, 2) -eq 2 -and $bank.CellAt(0, 4) -eq 2) 'titleget.NANR frames 2 and 4 do not both name cell 2.'
    if ($titleNcgr -and $titleNclr) {
        $tiles = [DqixGraphics]::ReadNcgr([IO.File]::ReadAllBytes($titleNcgr))
        $palette = [DqixGraphics]::ReadNclr([IO.File]::ReadAllBytes($titleNclr))
        $first = [DqixNitroCellRaster]::Compose($cells.Cells[$bank.CellAt(0, 2)], $tiles, $palette)
        $second = [DqixNitroCellRaster]::Compose($cells.Cells[$bank.CellAt(0, 4)], $tiles, $palette)
        $other = [DqixNitroCellRaster]::Compose($cells.Cells[$bank.CellAt(0, 0)], $tiles, $palette)
        try {
            Assert ($first.Width -eq 64 -and $first.Height -eq 32) "The cell raster is $($first.Width)x$($first.Height), expected 64x32."
            # Frame 2 and frame 4 name the same cell, so they must draw the same pixels.
            Assert ((Get-PixelText $first) -eq (Get-PixelText $second)) 'Frames 2 and 4 of the same cell do not draw the same pixels.'
            Assert ((Get-PixelText $first) -ne (Get-PixelText $other)) 'Cell 2 and cell 0 draw the same pixels, so the animation would not show a change.'
        }
        finally {
            $first.Dispose(); $second.Dispose(); $other.Dispose()
        }
        # The preview control takes the cell bank, the sequence and a frame index, and draws it.
        $view = New-Object DqixNitroCellView
        try {
            $view.Size = New-Object Drawing.Size(160, 120)
            $view.Bind($cells, $tiles, $palette)
            Assert ($view.ShowFrame($bank.Sequences[0], 2)) 'The view does not draw a decoded frame.'
            Assert ($view.CellIndex -eq 2) "The view names cell $($view.CellIndex), expected 2."
            Assert ($view.Status -like 'Frame 2 of 6*cell 2*64x32*') "The view says '$($view.Status)'."
            $shot = New-Object Drawing.Bitmap(160, 120)
            $view.DrawToBitmap($shot, (New-Object Drawing.Rectangle(0, 0, 160, 120)))
            $gold = 0
            for ($y = 0; $y -lt 120; $y++) { for ($x = 0; $x -lt 160; $x++) { $p = $shot.GetPixel($x, $y); if ($p.R -gt 150 -and $p.R -gt $p.B + 40) { $gold++ } } }
            Assert ($gold -gt 100) "The control painted $gold sparkle pixel(s)."
            Assert (-not $view.ShowFrame($bank.Sequences[0], 9)) 'The view drew a frame outside the sequence.'
            Assert ($view.Failed -and $view.Status -like '*outside the 6 frame*') "The refusal says '$($view.Status)'."
            $shot.Dispose()
            # A multi-cell sequence needs an NMCR bank, which this ROM does not hold.
            $multi = Read-Nitro ([IO.File]::ReadAllBytes($titleNanr)) $titleNanr
            $multi.Sequences[0].CellType = 2
            Assert (-not $view.ShowFrame($multi.Sequences[0], 0)) 'The view drew a multi-cell sequence.'
            Assert ($view.Status -like '*NMCR*') "The multi-cell refusal says '$($view.Status)'."
            Assert ($view.Failed) 'The multi-cell refusal did not mark the view failed.'
        }
        finally {
            $view.Dispose()
        }
    }
    else {
        Write-Output 'titleget NCGR/NCLR missing: the raster check is skipped, the record check ran.'
    }
}

# ---- Refusals, spec section 5 rules 1-6 --------------------------------------------------------
$base = [IO.File]::ReadAllBytes($minimap)

$bad = [byte[]]$base.Clone(); $bad[0] = 0x58
Assert-Reject $bad 'Rule 1 (magic)'

$bad = [byte[]]$base.Clone(); $bad[4] = 0x00
Assert-Reject $bad 'Rule 2 (header)'
$bad = [byte[]]$base.Clone(); $bad[6] = 0x01
Assert-Reject $bad 'Rule 2 (header)'

$bad = [byte[]]$base.Clone(); $bad[8] = ($bad[8] + 1) -band 0xFF
Assert-Reject $bad 'Rule 3 (file size)'

$bad = [byte[]]$base.Clone(); $bad[0x0C] = 0x14
Assert-Reject $bad 'Rule 4 (header size)'

$bad = [byte[]]$base.Clone(); $bad[16] = 0x00
Assert-Reject $bad 'Rule 5 (block at offset 16)'
$bad = [byte[]]$base.Clone(); $bad[20] = 0xFF; $bad[21] = 0xFF; $bad[22] = 0xFF; $bad[23] = 0x00
Assert-Reject $bad 'Rule 5 (block at offset 16)'

# The UEXT block starts at 687 in obj_minimap.NCER; its size word sits at +4. Shrinking it by one
# leaves one byte uncovered, so the walk must not reach the file end.
$bad = [byte[]]$base.Clone(); $bad[(687 + 4)] = $bad[(687 + 4)] - 1
Assert-Reject $bad 'Rule 6 (block walk)'

# ---- Accepted states, spec section 5 rules 7-9 -------------------------------------------------
# CEBK body starts at 24; cellArrayOffset is the word at body+4, which is 0x1C here.
$bad = [byte[]]$base.Clone(); $bad[0x1C] = 28
$r = Read-Nitro $bad 'rule 7 fixture'
Assert ($r.LayoutUnexpected -and $r.LayoutNote -like '*cellArrayOffset is 28*') 'Rule 7 must accept the file and say cellArrayOffset is off.'

# The entry array starts at body+24 = 48 (0x30); an object count of 200 is outside 0..128, so that
# entry is skipped and named. A count of 0 is an empty cell and is not a skip.
$bad = [byte[]]$base.Clone(); $bad[0x30] = 200; $bad[0x31] = 0
$r = Read-Nitro $bad 'rule 8 fixture'
Assert ($r.SkippedEntries -eq 1) "Rule 8 skips $($r.SkippedEntries) entry(ies), expected 1."
Assert ($r.Cells.Count -eq 44) 'Rule 8 must still list every entry.'
Assert ($r.Cells[0].Reason -like '*object count 200*') "Rule 8 reason is '$($r.Cells[0].Reason)'."
Assert ($r.State() -like '*1 cell entry skipped*') "Rule 8 state is '$($r.State())'."

# An empty cell: obj_quest cell 0 names no objects, so it draws nothing and is not a skip.
$quest = Resolve-Spec 'TEXTURE_2D/pac/d0007652/entry_00002/obj_quest.NCER'
if ($quest) {
    $q = Read-Nitro ([IO.File]::ReadAllBytes($quest)) $quest
    Assert ($q.CellCount -eq 3) "obj_quest.NCER has $($q.CellCount) cells, expected 3."
    Assert ($q.Cells[0].ObjectCount -eq 0 -and $q.Cells[0].Valid) 'obj_quest.NCER cell 0 is not an accepted empty cell.'
    Assert ($q.Cells[0].Width -eq 0 -and $q.Cells[0].Height -eq 0) 'obj_quest.NCER cell 0 is not empty (0x0).'
    Assert ($q.SkippedEntries -eq 0) "obj_quest.NCER skips $($q.SkippedEntries) cell(s), expected 0."
    Assert ($q.Cells[1].ObjectCount -eq 9) "obj_quest.NCER cell 1 holds $($q.Cells[1].ObjectCount) object(s), expected 9."
    Assert ($q.Summary() -like '*3 cell(s) with 15 object(s)*') "obj_quest.NCER summary is '$($q.Summary())'."
}

# The ABNK body starts at 24; arrayA is the word at body+4, which is 0x1C here.
$bank = [IO.File]::ReadAllBytes($anim)
$bad = [byte[]]$bank.Clone(); $bad[0x1C] = 32
$r = Read-Nitro $bad 'rule 9 fixture'
Assert ($r.LayoutUnexpected -and $r.ArrayA -eq 32) 'Rule 9 must accept the bank and expose the off array offset.'
Assert ($r.AnimationDecoded -eq $false) 'Rule 9 must keep the frames undecoded.'

# An extended cell entry (useBounds 1) is accepted and named, not decoded.
$bad = [byte[]]$base.Clone(); $bad[0x1A] = 1
$r = Read-Nitro $bad 'use bounds fixture'
Assert ($r.UseBounds -eq 1 -and $r.CellsDecoded -eq $false) 'An extended cell entry must be accepted and left undecoded.'

# ---- Every file of the kind in the workspace ---------------------------------------------------
$ncerFiles = @(Get-ChildItem -Path $Workspace -Recurse -File -Filter '*.ncer' -ErrorAction SilentlyContinue)
$nanrFiles = @(Get-ChildItem -Path $Workspace -Recurse -File -Filter '*.nanr' -ErrorAction SilentlyContinue)
Assert ($ncerFiles.Count -gt 0) 'No .ncer files found under the workspace.'
Assert ($nanrFiles.Count -gt 0) 'No .nanr files found under the workspace.'
foreach ($set in @(@{ Name = '.ncer'; Files = $ncerFiles; Magic = 'NCER' }, @{ Name = '.nanr'; Files = $nanrFiles; Magic = 'NANR' })) {
    $valid = 0; $refused = 0; $skippedFiles = 0; $cells = 0; $sequences = 0; $frames = 0; $undecoded = 0
    $firstRefusal = ''
    foreach ($file in $set.Files) {
        try {
            $one = Read-Nitro ([IO.File]::ReadAllBytes($file.FullName)) $file.FullName
            Assert ($one.Magic -eq $set.Magic) "$($file.Name) parsed as $($one.Magic)."
            $valid++
            if ($one.SkippedEntries -gt 0) { $skippedFiles++ }
            if ($set.Magic -eq 'NCER') { $cells += $one.CellCount; if (-not $one.CellsDecoded) { $undecoded++ } }
            else { $sequences += $one.SequenceCount; if (-not $one.AnimationDecoded) { $undecoded++ }; foreach ($s in $one.Sequences) { $frames += $s.Frames.Count } }
        }
        catch {
            $refused++
            if (-not $firstRefusal) { $firstRefusal = "$($file.FullName): $($_.Exception.Message)" }
        }
    }
    Assert ($refused -eq 0) ("$valid of $($set.Files.Count) $($set.Name) validated; refused: " + $firstRefusal)
    if ($set.Magic -eq 'NCER') { Assert ($cells -eq 2493) "$cells cells across the group, expected 2493." }
    Write-Output ("validate {0} of {1} {2}; cells {3}; sequences {4}; frames {5}; files with a skipped entry {6}; files left undecoded {7}" -f $valid, $set.Files.Count, $set.Name, $cells, $sequences, $frames, $skippedFiles, $undecoded)
    Assert ($undecoded -eq 0) "$undecoded $($set.Name) file(s) were not decoded."
}

Write-Output "PASS: $script:checks Nitro cell and animation checks."
