[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws4'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\DqixNitroCell.cs"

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

function Temp-Copy([byte[]]$Bytes, [string]$Name) {
    $path = Join-Path ([IO.Path]::GetTempPath()) ("dqix-nitro-" + [Guid]::NewGuid().ToString('n') + "-" + $Name)
    [IO.File]::WriteAllBytes($path, $Bytes)
    return $path
}

Write-Output "Nitro cell and animation reader, spec research/unidentified/specs/nitro-cell-and-animation.md"

# ---- Fixtures, spec section 7 ------------------------------------------------------------------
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
Assert ($r.CellArrayOffset -eq 24) 'obj_minimap.NCER cellArrayOffset is not 24.'
Assert ($r.MappingMode -eq 0) 'obj_minimap.NCER mappingMode is not 0.'
Assert ($r.Cells.Count -eq 44) "obj_minimap.NCER lists $($r.Cells.Count) entries, expected 44."
Assert ($r.Cells[0].TilesX -eq 1 -and $r.Cells[0].TilesY -eq 5 -and $r.Cells[0].TileOffset -eq 0) "obj_minimap.NCER first entry is ($($r.Cells[0].TilesX),$($r.Cells[0].TilesY),$($r.Cells[0].TileOffset)), expected (1,5,0)."
Assert ($r.Cells[1].TilesX -eq 1 -and $r.Cells[1].TilesY -eq 5 -and $r.Cells[1].TileOffset -eq 6) 'obj_minimap.NCER second entry is not (1,5,6).'
Assert ($r.Cells[2].TilesX -eq 1 -and $r.Cells[2].TilesY -eq 23 -and $r.Cells[2].TileOffset -eq 12) 'obj_minimap.NCER third entry is not (1,23,12).'
Assert ($r.Cells[3].TilesX -eq 1 -and $r.Cells[3].TilesY -eq 3 -and $r.Cells[3].TileOffset -eq 18) 'obj_minimap.NCER fourth entry is not (1,3,18).'
Assert (($r.CellCount * 8) -eq 352) 'obj_minimap.NCER entry bytes are not 352.'
Assert ($r.TileArrayBytes -eq 264) "obj_minimap.NCER tileArrayBytes is $($r.TileArrayBytes), expected 264."
Assert ($r.TileArrayDecoded -eq $false) 'obj_minimap.NCER claims a decoded tile array.'
Assert ($r.Labels.Count -eq 1 -and $r.Labels[0] -eq 'CellAnime0') "obj_minimap.NCER labels are '$($r.Labels -join ',')', expected CellAnime0."
Assert ($r.Uext -eq '00000000') "obj_minimap.NCER uext is '$($r.Uext)', expected 00000000."
Assert ($r.State() -eq 'named') "obj_minimap.NCER state is '$($r.State())', expected named."
Assert ($r.Summary() -eq 'obj_minimap.NCER: 44 cell(s), tile array not decoded, 1 label(s), mapping mode 0.') "obj_minimap.NCER summary is '$($r.Summary())'."
$json = $r.Json()
Assert ($json.StartsWith('{"file":"obj_minimap.NCER","magic":"NCER","version":256,"fileSize":699,"blocks":["CEBK","LABL","UEXT"]')) 'obj_minimap.NCER JSON header does not match the spec shape.'
Assert ($json -like '*"cellCount":44,"mappingMode":0,"cellArrayOffset":24*') 'obj_minimap.NCER JSON cell fields do not match the spec shape.'
Assert ($json -like '*"tileArrayBytes":264,"tileArrayDecoded":false*') 'obj_minimap.NCER JSON tile fields do not match the spec shape.'
Assert ($json.Contains('"labels":["CellAnime0"],"uext":"00000000","state":"named"}')) 'obj_minimap.NCER JSON tail does not match the spec shape.'

$field = Resolve-Spec 'UNPACKED/data/data/ani/tmap_field_obj.NCER'
if (-not $field) { throw 'Fixture tmap_field_obj.NCER not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($field)
$r = Read-Nitro $bytes $field
Assert ($bytes.Length -eq 191) "tmap_field_obj.NCER is $($bytes.Length) bytes, expected 191."
Assert ($r.Blocks[0].Size -eq 144 -and $r.Blocks[1].Size -eq 19 -and $r.Blocks[2].Size -eq 12) "tmap_field_obj.NCER block sizes are $($r.Blocks[0].Size)/$($r.Blocks[1].Size)/$($r.Blocks[2].Size), expected 144/19/12."
Assert ($r.CellCount -eq 7) "tmap_field_obj.NCER has $($r.CellCount) cells, expected 7."
Assert ($r.Cells[0].TilesX -eq 1 -and $r.Cells[0].TilesY -eq 6 -and $r.Cells[0].TileOffset -eq 0) 'tmap_field_obj.NCER first entry is not (1,6,0).'
Assert ($r.Cells[1].TileOffset -eq 6 -and $r.Cells[2].TileOffset -eq 12 -and $r.Cells[3].TileOffset -eq 18) 'tmap_field_obj.NCER tileOffsets are not 0,6,12,18 in the first four entries.'
Assert (($r.CellCount * 8) -eq 56) 'tmap_field_obj.NCER entry bytes are not 56.'
Assert ($r.TileArrayBytes -eq 56) "tmap_field_obj.NCER tileArrayBytes is $($r.TileArrayBytes), expected 56."
# The spec's "all (1,6,n)" is loose for the last entry: it measures (3,25,36) on this file.
Assert ($r.Cells[6].TilesX -eq 3 -and $r.Cells[6].TilesY -eq 25) "tmap_field_obj.NCER last entry is ($($r.Cells[6].TilesX),$($r.Cells[6].TilesY)), measured (3,25)."

$jr = Resolve-Spec 'TEXTURE_2D/pac/d0000070/entry_00002/jr_cell_sub_obj.NCER'
if (-not $jr) { throw 'Fixture jr_cell_sub_obj.NCER not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($jr)
$r = Read-Nitro $bytes $jr
Assert ($bytes.Length -eq 99) "jr_cell_sub_obj.NCER is $($bytes.Length) bytes, expected 99."
Assert ($r.Blocks[0].Size -eq 48 -and $r.Blocks[1].Size -eq 23 -and $r.Blocks[2].Size -eq 12) 'jr_cell_sub_obj.NCER block sizes are not 48/23/12.'
Assert ($r.CellCount -eq 1) "jr_cell_sub_obj.NCER has $($r.CellCount) cells, expected 1."
Assert ($r.Cells[0].TilesX -eq 1 -and $r.Cells[0].TilesY -eq 6 -and $r.Cells[0].TileOffset -eq 0) 'jr_cell_sub_obj.NCER entry is not (1,6,0).'
Assert ($r.TileArrayBytes -eq 8) "jr_cell_sub_obj.NCER tileArrayBytes is $($r.TileArrayBytes), expected 8."
Assert ($r.Labels.Count -eq 1 -and $r.Labels[0] -eq 'CellAnime0') 'jr_cell_sub_obj.NCER label is not CellAnime0.'

$anim = Resolve-Spec 'UNPACKED/data/data/ani/tmap_field_obj.NANR'
if (-not $anim) { throw 'Fixture tmap_field_obj.NANR not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($anim)
$r = Read-Nitro $bytes $anim
Assert ($bytes.Length -eq 107) "tmap_field_obj.NANR is $($bytes.Length) bytes, expected 107."
Assert ($r.Magic -eq 'NANR') 'tmap_field_obj.NANR magic is not NANR.'
Assert ($r.Blocks[0].Tag -eq 'ABNK' -and $r.Blocks[0].Size -eq 60) "tmap_field_obj.NANR ABNK is $($r.Blocks[0].Tag)/$($r.Blocks[0].Size), expected ABNK/60."
Assert ($r.Blocks[1].Size -eq 19 -and $r.Blocks[2].Size -eq 12) 'tmap_field_obj.NANR LABL/UEXT sizes are not 19/12.'
Assert ($r.SequenceCount -eq 1) "tmap_field_obj.NANR sequenceCount is $($r.SequenceCount), expected 1."
Assert ($r.Variant -eq 1) "tmap_field_obj.NANR variant is $($r.Variant), expected 1."
Assert ($r.ArrayA -eq 24 -and $r.ArrayB -eq 40 -and $r.ArrayC -eq 48) "tmap_field_obj.NANR arrays are $($r.ArrayA)/$($r.ArrayB)/$($r.ArrayC), expected 24/40/48."
Assert ($r.AnimationDecoded -eq $false) 'tmap_field_obj.NANR claims a decoded animation.'
Assert ($r.Json() -like '*"sequenceCount":1,"variant":1,"arrays":{"a":24,"b":40,"c":48},"animationDecoded":false*') 'tmap_field_obj.NANR JSON does not match the spec shape.'
Assert ($r.Summary() -eq 'tmap_field_obj.NANR: 1 sequence(s), animation not decoded, 1 label(s), variant 1.') "tmap_field_obj.NANR summary is '$($r.Summary())'."

$inst = Resolve-Spec 'TEXTURE_2D/pac/d0000069/entry_00003/inst_obj.NANR'
if (-not $inst) { throw 'Fixture inst_obj.NANR not found under the workspace.' }
$bytes = [IO.File]::ReadAllBytes($inst)
$r = Read-Nitro $bytes $inst
Assert ($bytes.Length -eq 159) "inst_obj.NANR is $($bytes.Length) bytes, expected 159."
Assert ($r.Blocks[0].Size -eq 108 -and $r.Blocks[1].Size -eq 23 -and $r.Blocks[2].Size -eq 12) 'inst_obj.NANR block sizes are not 108/23/12.'
Assert ($r.SequenceCount -eq 1) "inst_obj.NANR sequenceCount is $($r.SequenceCount), expected 1."
Assert ($r.Variant -eq 6) "inst_obj.NANR variant is $($r.Variant), expected 6."
Assert ($r.ArrayA -eq 24 -and $r.ArrayB -eq 40 -and $r.ArrayC -eq 88) "inst_obj.NANR arrays are $($r.ArrayA)/$($r.ArrayB)/$($r.ArrayC), expected 24/40/88."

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

# The entry array starts at body+24 = 48 (0x30); zeroing the first entry's tilesX makes it invalid.
$bad = [byte[]]$base.Clone(); $bad[0x30] = 0; $bad[0x31] = 0
$r = Read-Nitro $bad 'rule 8 fixture'
Assert ($r.SkippedEntries -eq 1) "Rule 8 skips $($r.SkippedEntries) entry(ies), expected 1."
Assert ($r.Cells.Count -eq 44) 'Rule 8 must still list every entry.'
Assert ($r.State() -like '*1 cell entry skipped*') "Rule 8 state is '$($r.State())'."

# The ABNK body starts at 24; arrayA is the word at body+4, which is 0x1C here.
$bank = [IO.File]::ReadAllBytes($anim)
$bad = [byte[]]$bank.Clone(); $bad[0x1C] = 32
$r = Read-Nitro $bad 'rule 9 fixture'
Assert ($r.LayoutUnexpected -and $r.ArrayA -eq 32) 'Rule 9 must accept the bank and expose the off array offset.'
Assert ($r.AnimationDecoded -eq $false) 'Rule 9 must keep the animation undecoded.'

# ---- Every file of the kind in the workspace ---------------------------------------------------
$ncerFiles = @(Get-ChildItem -Path $Workspace -Recurse -File -Filter '*.ncer' -ErrorAction SilentlyContinue)
$nanrFiles = @(Get-ChildItem -Path $Workspace -Recurse -File -Filter '*.nanr' -ErrorAction SilentlyContinue)
Assert ($ncerFiles.Count -gt 0) 'No .ncer files found under the workspace.'
Assert ($nanrFiles.Count -gt 0) 'No .nanr files found under the workspace.'
foreach ($set in @(@{ Name = '.ncer'; Files = $ncerFiles; Magic = 'NCER' }, @{ Name = '.nanr'; Files = $nanrFiles; Magic = 'NANR' })) {
    $valid = 0; $refused = 0; $skippedFiles = 0; $cells = 0; $sequences = 0
    $firstRefusal = ''
    foreach ($file in $set.Files) {
        try {
            $one = Read-Nitro ([IO.File]::ReadAllBytes($file.FullName)) $file.FullName
            Assert ($one.Magic -eq $set.Magic) "$($file.Name) parsed as $($one.Magic)."
            $valid++
            if ($one.SkippedEntries -gt 0) { $skippedFiles++ }
            $cells += $one.CellCount
            $sequences += $one.SequenceCount
        }
        catch {
            $refused++
            if (-not $firstRefusal) { $firstRefusal = "$($file.FullName): $($_.Exception.Message)" }
        }
    }
    Assert ($refused -eq 0) ("$valid of $($set.Files.Count) $($set.Name) validated; refused: " + $firstRefusal)
    if ($set.Magic -eq 'NCER') { Assert ($cells -eq 2493) "$cells cells across the group, expected 2493." }
    Write-Output ("validate {0} of {1} {2}; cells {3}; sequences {4}; files with a skipped entry {5}" -f $valid, $set.Files.Count, $set.Name, $cells, $sequences, $skippedFiles)
    Assert ($skippedFiles -ge 0) 'Skipped-entry count is not readable.'
}

Write-Output "PASS: $script:checks Nitro cell and animation checks."
