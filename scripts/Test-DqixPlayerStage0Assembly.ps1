<#
.SYNOPSIS
ROM-free contract checks for Stage 0, Stage 1 and Stage 2 of the assembled player viewer.

Covers the wpnpos.bin parser, native-bone rig reader, hand/back attachment rules,
rest-pose composition, exact d_<->p_ member pairing, the blank-background render
overload, declared co-located texture binding, manifest path fallback, and the
panel controls. Stage 1 adds: the viewer background constants, the head-part
catalog (face + hair on both rigs), idle/rest pose rules, corrected NSBCA pivot
and signed basis matrix expansion, DAE joint native-name parsing, DAE rest
decomposition, native and DAE animation sampling, hair NSBTX binding, and the
Stage 1 composer. Stage 2 adds: chara_pc idle from chara_mp.gp2!mp0201n.chr!stand.nsbca,
the nested motion-pack scan (26 packs / 131 clips), the per-rig clip catalog and
proof labels, cross-rig and track-count guards, smooth/step fractional sampling,
60 Hz DAE clip sampling, and model-viewer-matched loop/speed playback. All fixtures
are synthetic; no ROM, workspace, or converter output is required.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')

$checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (!$Condition) { throw ('FAIL: ' + $Name) }
    $script:checks++
    Write-Host ('PASS: ' + $Name)
}
function Near([double]$A, [double]$B) { return [Math]::Abs($A - $B) -lt 0.002 }
$Point = [System.Windows.Media.Media3D.Point3D]
$token = [System.Threading.CancellationToken]::None

function New-SyntheticWpnpos {
    $ms = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter($ms)
    $w.Write([int]12); $w.Write([int]832); $w.Write([int]0); $w.Write([int]0)
    $prefix = [byte[]](0x64, 0x00, 0x0f, 0xa5, 0xaa, 0xa9, 0x2a, 0xff)
    for ($kind = 0; $kind -lt 12; $kind++) {
        $w.Write($prefix)
        $bone1 = 2; $o1 = @(-4.5, 4.7, -3.0); $t1 = @(1.57, 0.0, 1.01)
        $bone2 = 4; $o2 = @(-2.4, -0.4, 0.0); $t2 = @(0.0, 0.0, 0.0)
        if ($kind -eq 1) { $o1 = @(3.7, 0.0, -3.0); $t1 = @(4.71, 0.0, 1.48) }
        if ($kind -eq 11) { $bone2 = 3; $o2 = @(2.4, 0.0, 0.0) }
        $w.Write([int]$kind); $w.Write([int]$bone1)
        foreach ($v in $o1) { $w.Write([single]$v) }
        foreach ($v in $t1) { $w.Write([single]$v) }
        $w.Write([int]$bone2)
        foreach ($v in $o2) { $w.Write([single]$v) }
        foreach ($v in $t2) { $w.Write([single]$v) }
    }
    $w.Flush()
    return $ms.ToArray()
}

function New-BoneNode([int]$Index, [string]$Name, [int]$Parent, [double]$X, [double]$Y, [double]$Z, [single[]]$Rotation = $null) {
    $n = [DqixNsbmdNode]::new()
    $n.Index = $Index; $n.Name = $Name; $n.Parent = $Parent
    $n.Translation = [single[]]@($X, $Y, $Z)
    $n.Scale = [single[]]@(1, 1, 1)
    if ($null -eq $Rotation) { $n.Rotation = [single[]]@(1, 0, 0, 0, 1, 0, 0, 0, 1) } else { $n.Rotation = $Rotation }
    return $n
}

function New-RigModel([string]$Name, [object[]]$Nodes) {
    $model = [DqixNsbmdModel]::new()
    $model.ModelName = $Name
    $model.Source = 'synthetic'
    foreach ($node in $Nodes) { $model.Nodes.Add($node) }
    return $model
}

function Set-BytesAscii([byte[]]$B, [int]$Offset, [string]$Text) { for ($i = 0; $i -lt $Text.Length; $i++) { $B[$Offset + $i] = [byte][char]$Text[$i] } }
function Set-BytesU16([byte[]]$B, [int]$Offset, [int]$Value) { [BitConverter]::GetBytes([uint16]$Value).CopyTo($B, $Offset) }
function Set-BytesU32([byte[]]$B, [int]$Offset, [int]$Value) { [BitConverter]::GetBytes([uint32]$Value).CopyTo($B, $Offset) }
function Set-BytesS16([byte[]]$B, [int]$Offset, [int]$Value) { [BitConverter]::GetBytes([int16]$Value).CopyTo($B, $Offset) }

# Synthetic BCA0 with two one-frame clips: "pivot" uses one pivot entry (shape 4, flags 0x24:
# a = 0, sigma = 1 -> rotation [0 0 -1; 0 1 0; 1 0 0]); "basis" uses two basis entries, an
# identity-like 13-bit 1.0.12 basis and a 45-degree basis with a negative encoded entry.
function New-Stage1BcaFixture {
    $b = New-Object byte[] 0xAE
    Set-BytesAscii $b 0 'BCA0'; Set-BytesU16 $b 4 0xFEFF; Set-BytesU16 $b 6 1; Set-BytesU32 $b 8 0xAE
    Set-BytesU16 $b 0x0C 0x10; Set-BytesU16 $b 0x0E 1; Set-BytesU32 $b 0x10 0x14
    $s = 0x14
    Set-BytesAscii $b $s 'JNT0'; Set-BytesU32 $b ($s + 4) 0x9A
    $d = $s + 8
    $b[$d] = 0; $b[$d + 1] = 2; Set-BytesU16 $b ($d + 2) 0x38; Set-BytesU16 $b ($d + 6) 0x0C
    Set-BytesU16 $b ($d + 0x0C) 4; Set-BytesU16 $b ($d + 0x0E) 12
    Set-BytesU32 $b ($d + 0x10) 0x40; Set-BytesU32 $b ($d + 0x14) 0x66
    Set-BytesAscii $b ($d + 0x18) 'pivot'; Set-BytesAscii $b ($d + 0x18 + 16) 'basis'
    $a1 = $s + 0x40
    $b[$a1] = [byte][char]'J'; $b[$a1 + 1] = 0; $b[$a1 + 2] = [byte][char]'A'; $b[$a1 + 3] = [byte][char]'C'
    Set-BytesU16 $b ($a1 + 4) 1; Set-BytesU16 $b ($a1 + 6) 1
    Set-BytesU32 $b ($a1 + 0x0C) 0x20; Set-BytesU32 $b ($a1 + 0x10) 0x26; Set-BytesU16 $b ($a1 + 0x14) 0x18
    Set-BytesU16 $b ($a1 + 0x18) 0x0302; $b[$a1 + 0x1B] = 0; Set-BytesU16 $b ($a1 + 0x1C) 0x8000
    Set-BytesU16 $b ($a1 + 0x20) 0x0024; Set-BytesS16 $b ($a1 + 0x22) 0; Set-BytesS16 $b ($a1 + 0x24) 0x1000
    $a2 = $s + 0x66
    $b[$a2] = [byte][char]'J'; $b[$a2 + 1] = 0; $b[$a2 + 2] = [byte][char]'A'; $b[$a2 + 3] = [byte][char]'C'
    Set-BytesU16 $b ($a2 + 4) 1; Set-BytesU16 $b ($a2 + 6) 1
    Set-BytesU32 $b ($a2 + 0x0C) 0; Set-BytesU32 $b ($a2 + 0x10) 0x20; Set-BytesU16 $b ($a2 + 0x14) 0x18
    Set-BytesU16 $b ($a2 + 0x18) 0x0302; $b[$a2 + 0x1B] = 0; Set-BytesU16 $b ($a2 + 0x1C) 0x0001
    $b0 = $a2 + 0x20
    Set-BytesS16 $b $b0 (4095 * 8); Set-BytesS16 $b ($b0 + 2) 0; Set-BytesS16 $b ($b0 + 4) 0
    Set-BytesS16 $b ($b0 + 6) 0; Set-BytesS16 $b ($b0 + 8) (4095 * 8)
    $b1 = $a2 + 0x2A
    Set-BytesS16 $b $b1 (2896 * 8); Set-BytesS16 $b ($b1 + 2) (2896 * 8); Set-BytesS16 $b ($b1 + 4) 0
    Set-BytesS16 $b ($b1 + 6) (-2896 * 8); Set-BytesS16 $b ($b1 + 8) (2896 * 8)
    return $b
}

function Align4Stage2([int]$Value) { return [int](($Value + 3) -band (-4)) }
function New-Stage2NarcFixture([string[]]$Names, [byte[][]]$Datas) {
    $count = $Names.Length
    $btafSize = 12 + $count * 8
    $nameBlob = New-Object 'System.Collections.Generic.List[byte]'
    foreach ($name in $Names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($name)
        [void]$nameBlob.Add([byte]$nb.Length)
        foreach ($x in $nb) { [void]$nameBlob.Add($x) }
    }
    [void]$nameBlob.Add(0)
    $btnfSize = 16 + $nameBlob.Count
    $dataSize = 0
    foreach ($d in $Datas) { $dataSize += ([byte[]]$d).Length }
    $total = 16 + $btafSize + $btnfSize + 8 + $dataSize
    $b = New-Object 'byte[]' $total
    Set-BytesAscii $b 0 'NARC'
    Set-BytesU16 $b 4 0xFFFE; Set-BytesU16 $b 6 0x0100; Set-BytesU32 $b 8 ([uint32]$total); Set-BytesU16 $b 12 16; Set-BytesU16 $b 14 3
    $btaf = 16
    Set-BytesAscii $b $btaf 'BTAF'; Set-BytesU32 $b ($btaf + 4) ([uint32]$btafSize); Set-BytesU16 $b ($btaf + 8) ([uint16]$count); Set-BytesU16 $b ($btaf + 10) 0
    $off = 0
    for ($i = 0; $i -lt $count; $i++) {
        Set-BytesU32 $b ($btaf + 12 + $i * 8) ([uint32]$off)
        $off += ([byte[]]$Datas[$i]).Length
        Set-BytesU32 $b ($btaf + 16 + $i * 8) ([uint32]$off)
    }
    $btnf = $btaf + $btafSize
    Set-BytesAscii $b $btnf 'BTNF'; Set-BytesU32 $b ($btnf + 4) ([uint32]$btnfSize); Set-BytesU32 $b ($btnf + 8) ([uint32]8); Set-BytesU16 $b ($btnf + 12) 0; Set-BytesU16 $b ($btnf + 14) 1
    $nameBlob.CopyTo($b, $btnf + 16)
    $gmif = $btnf + $btnfSize
    Set-BytesAscii $b $gmif 'GMIF'; Set-BytesU32 $b ($gmif + 4) ([uint32](8 + $dataSize))
    $off = 0
    for ($i = 0; $i -lt $count; $i++) { $d = [byte[]]$Datas[$i]; [Array]::Copy($d, 0, $b, $gmif + 8 + $off, $d.Length); $off += $d.Length }
    return $b
}
function New-Stage2Gpc1Fixture([string[]]$Names, [byte[][]]$Datas) {
    $count = $Names.Length
    $entries = @()
    for ($i = 0; $i -lt $count; $i++) {
        $crc = [DqixGpcVerifier]::NameCRC([Text.Encoding]::ASCII.GetBytes($Names[$i]))
        $entries += [pscustomobject]@{ Name = $Names[$i]; Data = [byte[]]$Datas[$i]; Crc = $crc }
    }
    $sorted = @($entries | Sort-Object Crc)
    $tableOffset = 20; $namesStart = $tableOffset + $count * 12
    $namesLen = 0
    foreach ($e in $sorted) { $namesLen += [Text.Encoding]::ASCII.GetByteCount($e.Name) + 1 }
    $dataOffset = Align4Stage2 ($namesStart + $namesLen)
    $offsets = New-Object 'int[]' $count
    $rel = 0
    for ($i = 0; $i -lt $count; $i++) {
        $offsets[$i] = $rel
        $rel += ([byte[]]$sorted[$i].Data).Length
        if ($i -lt ($count - 1)) { $rel = Align4Stage2 $rel }
    }
    $dataLen = Align4Stage2 $rel
    $total = $dataOffset + $dataLen
    $b = New-Object 'byte[]' $total
    Set-BytesAscii $b 0 'GPC1'
    Set-BytesU16 $b 4 ([uint16]$count); Set-BytesU16 $b 6 5; Set-BytesU16 $b 8 ([uint16]($namesStart / 4)); Set-BytesU16 $b 10 ([uint16]($dataOffset / 4))
    Set-BytesU32 $b 16 ([uint32]($dataLen / 4))
    $n = $namesStart
    for ($i = 0; $i -lt $count; $i++) {
        $e = $sorted[$i]; $table = $tableOffset + $i * 12
        [Array]::Copy([BitConverter]::GetBytes([uint32]$e.Crc), 0, $b, $table, 4); Set-BytesU32 $b ($table + 4) ([uint32]($offsets[$i] / 4)); Set-BytesU32 $b ($table + 8) ([uint32]([byte[]]$e.Data).Length)
        $nb = [Text.Encoding]::ASCII.GetBytes($e.Name)
        [Array]::Copy($nb, 0, $b, $n, $nb.Length); $n += $nb.Length + 1
        [Array]::Copy([byte[]]$e.Data, 0, $b, $dataOffset + $offsets[$i], ([byte[]]$e.Data).Length)
    }
    return $b
}

function New-TriangleMesh([double]$Size, [int]$R, [int]$G, [int]$B, [bool]$AlongZ = $false) {
    $mesh = [DqixModelMesh]::new()
    $part = [DqixModelPart]::new()
    $part.MaterialIndex = 0; $part.MaterialName = 'synthetic'
    $part.HasFlatColor = $true; $part.FlatR = $R; $part.FlatG = $G; $part.FlatB = $B; $part.DoubleSided = $true
    if ($AlongZ) {
        $part.Positions.Add($Point::new(0, 0, 0)); $part.Positions.Add($Point::new(0, $Size, 0)); $part.Positions.Add($Point::new(0, 0, $Size))
    } else {
        $part.Positions.Add($Point::new(0, 0, 0)); $part.Positions.Add($Point::new($Size, 0, 0)); $part.Positions.Add($Point::new(0, $Size, 0))
    }
    $part.Indices.AddRange([int[]](0, 1, 2))
    $mesh.Parts.Add($part); $mesh.MaterialNames.Add('synthetic')
    return $mesh
}

$temp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-stage0-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp -Force | Out-Null
try {
    # ---- wpnpos.bin ----
    $bytes = New-SyntheticWpnpos
    $table = [DqixWeaponPositionTable]::Parse($bytes)
    Assert 'wpnpos parses 12 records x 2 placements' ($table.Placements.Count -eq 24 -and $table.Get(0, 0).Kind -eq 0 -and $table.Get(11, 1).BoneName -eq 'arm1L')
    $back0 = $table.Get(0, 0)
    Assert 'sword back record = chest slot with ROM offset/turn' ($back0.BoneSlot -eq 2 -and $back0.BoneName -eq 'chest' -and (Near $back0.OffsetX -4.5) -and (Near $back0.OffsetY 4.7) -and (Near $back0.OffsetZ -3.0) -and (Near $back0.TurnX 1.57) -and (Near $back0.TurnY 0.0) -and (Near $back0.TurnZ 1.01))
    $hand0 = $table.Get(0, 1)
    Assert 'sword hand record = arm1R slot with ROM offset/turn' ($hand0.BoneSlot -eq 4 -and $hand0.BoneName -eq 'arm1R' -and (Near $hand0.OffsetX -2.4) -and (Near $hand0.OffsetY -0.4) -and (Near $hand0.OffsetZ 0.0) -and (Near $hand0.TurnX 0.0) -and (Near $hand0.TurnZ 0.0))
    $threw = $false; try { [void][DqixWeaponPositionTable]::Parse((New-Object byte[] 831)) } catch { $threw = $true }
    Assert 'wpnpos rejects a wrong length' $threw
    $badHeader = [byte[]]$bytes.Clone(); $badHeader[0] = 11
    $threw = $false; try { [void][DqixWeaponPositionTable]::Parse($badHeader) } catch { $threw = $true }
    Assert 'wpnpos rejects a wrong header record count' $threw
    $badPrefix = [byte[]]$bytes.Clone(); $badPrefix[16] = 0
    $threw = $false; try { [void][DqixWeaponPositionTable]::Parse($badPrefix) } catch { $threw = $true }
    Assert 'wpnpos rejects a wrong tag-100 record prefix' $threw
    $badSlot = [byte[]]$bytes.Clone(); [BitConverter]::GetBytes([int]7).CopyTo($badSlot, 16 + 8 + 4)
    $threw = $false; try { [void][DqixWeaponPositionTable]::Parse($badSlot) } catch { $threw = $true }
    Assert 'wpnpos rejects a bone slot outside 0..6' $threw
    $wpPath = Join-Path $temp 'wpnpos.bin'
    [IO.File]::WriteAllBytes($wpPath, $bytes)
    $sha = [DqixWeaponPositionTable]::Sha256Hex($bytes)
    $loaded = [DqixWeaponPositionTable]::LoadVerified($wpPath, $sha)
    Assert 'verified wpnpos load accepts the matching SHA-256' ($loaded.Placements.Count -eq 24)
    $threw = $false; try { [void][DqixWeaponPositionTable]::LoadVerified($wpPath, ('0' * 64)) } catch { $threw = $true }
    Assert 'verified wpnpos load rejects a wrong SHA-256' $threw

    # ---- native rig ----
    $pdNodes = @(
        (New-BoneNode 0 'root' -1 0 0 0),
        (New-BoneNode 1 'd_b090' 0 0 0 0),
        (New-BoneNode 2 'waist' 1 0 10.822265625 0),
        (New-BoneNode 3 'chest' 2 0 0 0),
        (New-BoneNode 4 'arm1R' 3 -2.75 3.99853515625 -0.3916015625),
        (New-BoneNode 5 'arm2R' 4 -3.83349609375 0 0),
        (New-BoneNode 6 'arm3R' 5 -2.74658203125 0 0),
        (New-BoneNode 7 'weaponR' 6 -1.0 -0.75 0),
        (New-BoneNode 8 'head' 3 0 6.3 0)
    )
    $pdRig = [DqixNativeBoneRig]::FromModel((New-RigModel 'd_b090-synthetic' $pdNodes))
    $chest = $pdRig.Require('chest'); $arm1R = $pdRig.Require('arm1R'); $weaponR = $pdRig.Require('weaponR')
    Assert 'native rig chest rest position' ((Near $chest.Position.X 0) -and (Near $chest.Position.Y 10.822265625) -and (Near $chest.Position.Z 0))
    Assert 'native rig arm1R rest position' ((Near $arm1R.Position.X -2.75) -and (Near $arm1R.Position.Y 14.82080078125) -and (Near $arm1R.Position.Z -0.3916015625))
    Assert 'native rig weaponR hand rest position' ((Near $weaponR.Position.X -10.330078125) -and (Near $weaponR.Position.Y 14.07080078125) -and (Near $weaponR.Position.Z -0.3916015625))
    Assert 'native rig world matrix agrees with world position' ((Near $weaponR.World.Transform($Point::new(0, 0, 0)).X $weaponR.Position.X) -and (Near $weaponR.World.Transform($Point::new(0, 0, 0)).Z $weaponR.Position.Z))
    $threw = $false; try { [void]$pdRig.Require('noSuchBone') } catch { $threw = $true }
    Assert 'native rig missing bone fails closed' $threw
    $rotNodes = @(
        (New-BoneNode 0 'root' -1 0 0 0),
        (New-BoneNode 1 'turned' 0 10 0 0 ([single[]]@(0, -1, 0, 1, 0, 0, 0, 0, 1))),
        (New-BoneNode 2 'child' 1 1 0 0)
    )
    $rotRig = [DqixNativeBoneRig]::FromModel((New-RigModel 'rotation-synthetic' $rotNodes))
    $child = $rotRig.Require('child')
    Assert 'native rig composes parent rotation into the child position' ((Near $child.Position.X 10) -and (Near $child.Position.Y 1) -and (Near $child.Position.Z 0))

    $pcNodes = @(
        (New-BoneNode 0 'root' -1 0 0 0),
        (New-BoneNode 1 'p_b090' 0 0 0 0),
        (New-BoneNode 2 'waist' 1 0 8.991943359375 0),
        (New-BoneNode 3 'chest' 2 0 0 0),
        (New-BoneNode 4 'arm0R' 3 -2.5 4.5 -0.496337890625),
        (New-BoneNode 5 'arm1R' 4 -3.30908203125 0 0)
    )
    $pcRig = [DqixNativeBoneRig]::FromModel((New-RigModel 'p_b090-synthetic' $pcNodes))

    # ---- base sets and pair map ----
    $setPd = [DqixPlayerStage0Catalog]::CreateSet('chara_pd')
    $setPc = [DqixPlayerStage0Catalog]::CreateSet('chara_pc')
    Assert 'chara_pd Stage 0 set uses b090/p090/a090/w024 and shield s009' ($setPd.BodyMember -eq 'd_b090.nsbmd' -and $setPd.LegwearMember -eq 'd_p090.nsbmd' -and $setPd.ArmsMember -eq 'd_a090.nsbmd' -and $setPd.WeaponMember -eq 'd_w024.nsbmd' -and $setPd.ShieldMember -eq 'd_s009.nsbmd')
    Assert 'chara_pc Stage 0 set uses b090/p090/w024 with no arms model and shield s009' ($setPc.BodyMember -eq 'p_b090.nsbmd' -and $setPc.LegwearMember -eq 'p_p090.nsbmd' -and $setPc.ArmsMember -eq '' -and $setPc.WeaponMember -eq 'p_w024.nsbmd' -and $setPc.ShieldMember -eq 'p_s009.nsbmd')
    $pdList = [string[]]@('d_b090.nsbmd', 'd_p090.nsbmd', 'd_a090.nsbmd', 'd_w024.nsbmd', 'd_hane.nsbmd')
    $pcList = [string[]]@('p_b090.nsbmd', 'p_p090.nsbmd', 'p_w024.nsbmd', 'p_w300a.nsbmd', 'p_test0.nsbmd')
    $pairs = [DqixPlayerStage0Pairs]::MapExactPairs($pdList, $pcList)
    $pairMap = @{}; foreach ($pair in $pairs) { $pairMap[$pair.Key] = $pair.Value }
    Assert 'exact pair map matches only the same suffix in both archives' ($pairs.Count -eq 3)
    Assert 'base pairs b090/p090/w024 map exactly' ($pairMap['d_b090.nsbmd'] -eq 'p_b090.nsbmd' -and $pairMap['d_p090.nsbmd'] -eq 'p_p090.nsbmd' -and $pairMap['d_w024.nsbmd'] -eq 'p_w024.nsbmd')
    Assert 'd_a090 stays pd-only against the pc BMD0 list (chara_pc arms are a texture)' (!$pairMap.ContainsKey('d_a090.nsbmd'))
    Assert 'a same-suffix pc BMD0 would pair (rule is member-driven)' ([DqixPlayerStage0Pairs]::MapExactPairs([string[]]@('d_h000a.nsbmd'), [string[]]@('p_h000a.nsbmd')).Count -eq 1)
    Assert 'pc-only w300a/test members are not paired' ($pairMap.Count -eq 3 -and [DqixPlayerStage0Pairs]::MapExactPairs([string[]]@(), $pcList).Count -eq 0)
    Assert 'measured real pair count is the sum of the seven families' ([DqixPlayerStage0Pairs]::MeasuredExactBmdPairs -eq (192 + 175 + 142 + 121 + 79 + 35 + 24))

    # ---- hand/back attachment rules ----
    $pdHand = [DqixPlayerStage0Attachments]::Resolve('chara_pd', 'In hand', $table)
    Assert 'chara_pd hand mounts on native weaponR with zero offset' ($pdHand.BoneName -eq 'weaponR' -and $pdHand.OffsetX -eq 0 -and $pdHand.OffsetY -eq 0 -and $pdHand.OffsetZ -eq 0 -and $pdHand.Evidence -match 'weaponR')
    $pdBack = [DqixPlayerStage0Attachments]::Resolve('chara_pd', 'On back', $table)
    Assert 'chara_pd back uses wpnpos chest offset and turn' ($pdBack.BoneName -eq 'chest' -and (Near $pdBack.OffsetX -4.5) -and (Near $pdBack.OffsetY 4.7) -and (Near $pdBack.OffsetZ -3.0) -and (Near $pdBack.TurnX 1.57) -and (Near $pdBack.TurnY 0.0) -and (Near $pdBack.TurnZ 1.01))
    $pcHand = [DqixPlayerStage0Attachments]::Resolve('chara_pc', 'Hand', $table)
    Assert 'chara_pc hand uses wpnpos arm1R offset' ($pcHand.BoneName -eq 'arm1R' -and (Near $pcHand.OffsetX -2.4) -and (Near $pcHand.OffsetY -0.4) -and (Near $pcHand.OffsetZ 0.0) -and (Near $pcHand.TurnX 0.0))
    $pcBack = [DqixPlayerStage0Attachments]::Resolve('chara_pc', 'Back', $table)
    Assert 'chara_pc back uses the same wpnpos chest placement' ($pcBack.BoneName -eq 'chest' -and (Near $pcBack.OffsetX -4.5) -and (Near $pcBack.OffsetY 4.7) -and (Near $pcBack.OffsetZ -3.0) -and (Near $pcBack.TurnZ 1.01))
    $threw = $false; try { [void][DqixPlayerStage0Attachments]::Resolve('chara_px', 'Hand', $table) } catch { $threw = $true }
    Assert 'unknown rig is rejected' $threw
    $threw = $false; try { [void][DqixPlayerStage0Attachments]::Resolve('chara_pd', 'shoulder', $table) } catch { $threw = $true }
    Assert 'unknown weapon placement is rejected' $threw
    $pdShieldAttach = [DqixPlayerStage0Attachments]::ResolveShield('chara_pd')
    Assert 'chara_pd shield mounts on native weaponL with zero offset and cites the overlay lookup' ($pdShieldAttach.BoneName -eq 'weaponL' -and $pdShieldAttach.OffsetX -eq 0 -and $pdShieldAttach.OffsetY -eq 0 -and $pdShieldAttach.OffsetZ -eq 0 -and $pdShieldAttach.TurnX -eq 0 -and $pdShieldAttach.TurnY -eq 0 -and $pdShieldAttach.TurnZ -eq 0 -and $pdShieldAttach.Evidence -match 'weaponL' -and $pdShieldAttach.Evidence -match 'func_ov023_021e5628' -and $pdShieldAttach.Evidence -match 'inferred' -and $pdShieldAttach.Evidence -match '0x21e5870' -and $pdShieldAttach.Evidence -match 'missing dependency' -and $pdShieldAttach.Evidence -match 'd_s009')
    $pcShieldAttach = [DqixPlayerStage0Attachments]::ResolveShield('chara_pc')
    Assert 'chara_pc shield mounts on arm1L with zero offset and marks the bone choice inferred' ($pcShieldAttach.BoneName -eq 'arm1L' -and $pcShieldAttach.OffsetX -eq 0 -and $pcShieldAttach.OffsetY -eq 0 -and $pcShieldAttach.OffsetZ -eq 0 -and $pcShieldAttach.Evidence -match 'arm1L' -and $pcShieldAttach.Evidence -match 'inferred' -and $pcShieldAttach.Evidence -match 'missing dependency' -and $pcShieldAttach.Evidence -match 'p_s009')

    # ---- rest-pose composition ----
    $baseMesh = New-TriangleMesh 4 200 40 40
    $weaponMesh = New-TriangleMesh 3 40 40 200 $true
    $baseList = New-Object 'System.Collections.Generic.List[DqixModelMesh]'
    $baseList.Add($baseMesh)
    $pdHandComp = [DqixPlayerStage0Composer]::Build($baseList, $weaponMesh, $pdRig, $pdHand, $token)
    Assert 'composition merges base and weapon parts' ($pdHandComp.Mesh.Parts.Count -eq 2 -and $pdHandComp.BasePartCount -eq 1 -and $pdHandComp.WeaponPartCount -eq 1)
    Assert 'chara_pd hand weapon origin is the native weaponR world position' ((Near $pdHandComp.WeaponOrigin.X -10.330078125) -and (Near $pdHandComp.WeaponOrigin.Y 14.07080078125) -and (Near $pdHandComp.WeaponOrigin.Z -0.3916015625))
    Assert 'base vertices stay in rest space' ((Near $pdHandComp.Mesh.Parts[0].Positions[0].X 0) -and (Near $pdHandComp.Mesh.Parts[0].Positions[1].X 4) -and (Near $pdHandComp.Mesh.Parts[0].Positions[2].Y 4))
    Assert 'weapon vertices move by the attachment world matrix' ((Near $pdHandComp.Mesh.Parts[1].Positions[0].X -10.330078125) -and (Near $pdHandComp.Mesh.Parts[1].Positions[0].Y 14.07080078125) -and (Near $pdHandComp.Mesh.Parts[1].Positions[2].Z 2.6083984375))
    $pdBackComp = [DqixPlayerStage0Composer]::Build($baseList, $weaponMesh, $pdRig, $pdBack, $token)
    Assert 'back placement origin sits behind and above the waist' ($pdBackComp.WeaponOrigin.Z -lt -1.0 -and $pdBackComp.WeaponOrigin.Y -gt 10.822265625)
    $expectedTip = $pdBackComp.WeaponWorld.Transform($Point::new(0, 0, 3))
    Assert 'back turn rotates the blade downward along the back' ((Near $pdBackComp.Mesh.Parts[1].Positions[2].X $expectedTip.X) -and (Near $pdBackComp.Mesh.Parts[1].Positions[2].Y $expectedTip.Y) -and $expectedTip.Y -lt ($pdBackComp.WeaponOrigin.Y - 1.5) -and $expectedTip.Z -lt -1.0)
    $pcHandComp = [DqixPlayerStage0Composer]::Build($baseList, $weaponMesh, $pcRig, $pcHand, $token)
    Assert 'chara_pc hand origin uses wpnpos arm1R plus offset' ((Near $pcHandComp.WeaponOrigin.X -8.20908212661743) -and (Near $pcHandComp.WeaponOrigin.Y 13.0919433534145) -and (Near $pcHandComp.WeaponOrigin.Z -0.496337890625))
    $threw = $false; try { [void][DqixPlayerStage0Composer]::Build($baseList, $weaponMesh, $pcRig, $pdHand, $token) } catch { $threw = $true }
    Assert 'composition fails closed when the rig lacks the attachment bone' $threw

    # ---- render adapter: default and blank backgrounds ----
    $inputs = New-Object 'System.Collections.Generic.List[DqixPlayerPreviewRenderPart]'
    $inputPart = [DqixPlayerPreviewRenderPart]::new()
    $inputPart.PartId = 'stage0:synthetic'; $inputPart.Mesh = $pdBackComp.Mesh; $inputPart.Binding = [DqixPlayerPreviewPartBinding]::new()
    $inputs.Add($inputPart)
    $camera = [DqixPlayerPreviewCamera]::new(); $camera.Yaw = 0.5; $camera.Pitch = 0.15
    $defaultBmp = [DqixPlayerPreviewRenderAdapter]::RenderRestPose($inputs, $camera, 128, 128, $token)
    try {
        $corner = $defaultBmp.GetPixel(0, 0)
        Assert 'default render keeps the diagnostic background' ($corner.R -eq 28 -and $corner.G -eq 32 -and $corner.B -eq 42)
    } finally { $defaultBmp.Dispose() }
    $blankBmp = [DqixPlayerPreviewRenderAdapter]::RenderRestPose($inputs, $camera, 128, 128, 245, 245, 245, $token)
    try {
        $corner = $blankBmp.GetPixel(0, 0)
        $foreground = 0
        for ($y = 0; $y -lt $blankBmp.Height; $y += 2) {
            for ($x = 0; $x -lt $blankBmp.Width; $x += 2) {
                $p = $blankBmp.GetPixel($x, $y)
                if ($p.R -ne 245 -or $p.G -ne 245 -or $p.B -ne 245) { $foreground++ }
            }
        }
        Assert 'blank-background overload clears to the requested colour' ($corner.R -eq 245 -and $corner.G -eq 245 -and $corner.B -eq 245)
        Assert 'blank-background render keeps visible packed geometry' ($foreground -gt 20)
    } finally { $blankBmp.Dispose() }
    $threw = $false; try { [void][DqixPlayerPreviewRenderAdapter]::RenderRestPose($inputs, $camera, 64, 64, 300, 0, 0, $token) } catch { $threw = $true }
    Assert 'blank-background overload rejects an out-of-range channel' $threw

    # ---- manifest member registry and declared co-located texture binding ----
    $manifestDir = Join-Path $temp 'evidence\pd'; $membersDir = Join-Path $manifestDir 'members'
    $daeDir = Join-Path $manifestDir 'dae\4a12bb78abbc0e26-d_test'
    New-Item -ItemType Directory -Path $membersDir -Force | Out-Null
    New-Item -ItemType Directory -Path $daeDir -Force | Out-Null
    $dummyNative = [byte[]](1, 2, 3)
    [IO.File]::WriteAllBytes((Join-Path $membersDir '4a12bb78abbc0e26-d_test.nsbmd'), $dummyNative)
    $dummyHash = [DqixWeaponPositionTable]::Sha256Hex($dummyNative)
    [IO.File]::WriteAllText((Join-Path $daeDir 'd_test.dae'), '<COLLADA/>')
    $manifestPath = Join-Path $manifestDir 'manifest.json'
    $row = [ordered]@{
        schemaVersion = 1; archive = 'chara_pd.gp2'; archiveSHA256 = ('4a12bb78abbc0e26' + ('0' * 48))
        memberName = 'd_test.nsbmd'; memberSHA256 = $dummyHash
        outputDirectory = 'Z:\not-present\evidence\player-model-samples-full-pd-v2\dae\4a12bb78abbc0e26-d_test'
        sourcePath = 'Z:\not-present\members\4a12bb78abbc0e26-d_test.nsbmd'
    }
    [IO.File]::WriteAllText($manifestPath, (ConvertTo-Json -InputObject ([ordered]@{ rows = @($row) }) -Depth 5))
    $manifestList = New-Object 'System.Collections.Generic.List[string]'
    $manifestList.Add($manifestPath)
    $sources = [DqixPlayerStage0Sources]::Load($manifestList, '')
    $member = $sources.Require('d_test.nsbmd')
    Assert 'manifest-relative DAE fallback resolves when outputDirectory is absent' ($member.DaePath -eq (Join-Path $daeDir 'd_test.dae'))
    Assert 'manifest-relative native NSBMD member resolves under members/' ($member.NativePath -eq (Join-Path $membersDir '4a12bb78abbc0e26-d_test.nsbmd'))
    $nativeBytes = $sources.ReadVerifiedNative('d_test.nsbmd')
    Assert 'native member is read after a manifest hash match' ($nativeBytes.Length -eq 3)
    $pngPath = Join-Path $temp 'arm.png'
    $bmp = New-Object System.Drawing.Bitmap 1, 1
    try { $bmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png) } finally { $bmp.Dispose() }
    $daePath = Join-Path $temp 'declared.dae'
    $daeXml = @'
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
  <library_images><image id="image-arm"><init_from>arm.png</init_from></image></library_images>
  <library_materials><material id="material1" name="p_a090_00"><instance_effect url="#effect1"/></material></library_materials>
  <library_effects><effect id="effect1"><profile_COMMON><newparam sid="Image-surface"><surface type="2D"><init_from>image-arm</init_from></surface></newparam></profile_COMMON></effect></library_effects>
</COLLADA>
'@
    [IO.File]::WriteAllText($daePath, $daeXml)
    $textureMesh = [DqixModelMesh]::new(); $texturePart = [DqixModelPart]::new(); $texturePart.MaterialName = 'p_a090_00'
    $textureMesh.Parts.Add($texturePart)
    [DqixPlayerStage0Sources]::BindDeclaredCoLocatedTextures($textureMesh, $daePath)
    $expectedPngHash = [DqixWeaponPositionTable]::Sha256Hex([IO.File]::ReadAllBytes($pngPath))
    Assert 'declared DAE image binds the co-located PNG when the material name differs' ($texturePart.TexturePath -eq $pngPath -and $texturePart.TextureSHA256 -eq $expectedPngHash -and $texturePart.BaseTexturePath -eq $pngPath)

    # ---- panel contract ----
    $panel = [DqixPlayerStage0Panel]::new()
    try {
        $rigBox = $panel.Controls.Find('Stage0Rig', $true)[0]
        $weaponBox = $panel.Controls.Find('Stage0WeaponPosition', $true)[0]
        Assert 'panel exposes both rig choices' ($null -ne $rigBox -and $rigBox.Items.Count -eq 2 -and [string]$rigBox.Items[0] -match 'chara_pd' -and [string]$rigBox.Items[1] -match 'chara_pc')
        Assert 'panel opens on chara_pd with the sword in hand' ($rigBox.SelectedIndex -eq 0 -and $weaponBox.SelectedIndex -eq 0)
        $hatBox = $panel.Controls.Find('Stage0Hat', $true)
        Assert 'hat toggle exists and is off by default' ($hatBox.Count -eq 1 -and -not ([Windows.Forms.CheckBox]$hatBox[0]).Checked -and -not $panel.HatEnabled)
        $panel.SetHat($true)
        Assert 'hat toggle can turn the hat on and off' ($panel.HatEnabled -and ([Windows.Forms.CheckBox]$hatBox[0]).Checked)
        $panel.SetHat($false)
        Assert 'hat toggle turns off again' (-not $panel.HatEnabled -and -not ([Windows.Forms.CheckBox]$hatBox[0]).Checked)
        Assert 'panel weapon switch offers In hand and On back' ($null -ne $weaponBox -and $weaponBox.Items.Count -eq 2 -and [string]$weaponBox.Items[0] -eq 'In hand' -and [string]$weaponBox.Items[1] -eq 'On back')
        Assert 'panel canvas, status and camera controls exist' ($panel.Controls.Find('Stage0Canvas', $true).Count -eq 1 -and $panel.Controls.Find('Stage0Status', $true).Count -eq 1 -and $panel.Controls.Find('Stage0CameraState', $true).Count -eq 1 -and $panel.Controls.Find('Stage0Render', $true).Count -eq 1)
        $empty = New-Object 'System.Collections.Generic.List[string]'
        $configured = $panel.Configure($empty, (Join-Path $temp 'missing-wpnpos.bin'))
        Assert 'panel fails closed with a reason when evidence is absent' (!$configured -and !$panel.Configured -and $panel.Stage0StatusText -match 'not available')
        Assert 'generic configure failure names the stage, not an inventory index' ($panel.Stage0StatusText -match 'Stage 2 not available')
        Assert 'unconfigured panel render is rejected' (!$panel.RenderStage0())
    } finally {
        $panel.Dispose(); $panel.Dispose()
    }
    $browser = [DqixPlayerPreviewBrowser]::new()
    try {
        $stage0 = [DqixPlayerStage0Panel]::new()
        $browser.SetStage0Panel($stage0)
        Assert 'browser hosts the Stage 0 panel in Stage0Host' ($browser.Controls.Find('Stage0Host', $true).Count -eq 1 -and $browser.Controls.Find('Stage0Host', $true)[0].Controls.Count -eq 1)
        Assert 'assembled preview is the default landing view' ($browser.Stage0Visible -and !$browser.DiagnosticVisible -and !$browser.Controls.Find('ShowDiagnosticPreview', $true)[0].Checked)
        Assert 'manual inventory-index controls are absent from the browser' ($browser.Controls.Find('InventoryIndexPath', $true).Count -eq 0 -and $browser.Controls.Find('LoadInventory', $true).Count -eq 0)
        $browser.SetDiagnosticVisible($true)
        Assert 'diagnostic preview is opt-in and hides the assembled view' ($browser.DiagnosticVisible -and !$browser.Stage0Visible -and $browser.Controls.Find('ShowDiagnosticPreview', $true)[0].Checked)
        $browser.SetDiagnosticVisible($false)
        Assert 'turning diagnostics off restores the assembled view' (!$browser.DiagnosticVisible -and $browser.Stage0Visible)
        $browser.SetStage0Panel($null)
        Assert 'browser removes the Stage 0 panel cleanly' ($browser.Controls.Find('Stage0Host', $true)[0].Controls.Count -eq 0)
        $stage0.Dispose()
    } finally { $browser.Dispose(); $browser.Dispose() }

    # ---- workspace resolution, runtime-converter decision and failure messages ----
    function New-SyntheticData([string]$DataDir) {
        New-Item -ItemType Directory -Path (Join-Path $DataDir 'pack_lv5') -Force | Out-Null
        New-Item -ItemType Directory -Path (Join-Path $DataDir 'bin') -Force | Out-Null
        foreach ($name in @('chara_pd.gp2', 'chara_pc.gp2', 'chara_mp.gp2')) { [IO.File]::WriteAllBytes((Join-Path (Join-Path $DataDir 'pack_lv5') $name), [byte[]](1, 2, 3)) }
        [IO.File]::WriteAllBytes((Join-Path (Join-Path $DataDir 'bin') 'wpnpos.bin'), [byte[]](1, 2, 3))
        return $DataDir
    }
    $dataSub = 'a5bbe96f69256d97\b-251d452f2153\UNPACKED\data\data'
    $ws = Join-Path $temp 'workspace'
    $wsData = New-SyntheticData (Join-Path $ws $dataSub)
    $conv = Join-Path $temp 'apicula.exe'
    [IO.File]::WriteAllText($conv, 'synthetic')
    $resolved = [DqixPlayerStage0Workspace]::Resolve([string[]]@($ws), $conv, (Join-Path $temp 'cache'))
    Assert 'resolver finds nested <rom>/<build>/UNPACKED/data/data archives' ($resolved.HasArchives -and $resolved.BuildDirectory -eq (Join-Path $ws 'a5bbe96f69256d97\b-251d452f2153') -and $resolved.DataDirectory -eq $wsData -and $resolved.PdArchive -eq (Join-Path $wsData 'pack_lv5\chara_pd.gp2') -and $resolved.PcArchive -eq (Join-Path $wsData 'pack_lv5\chara_pc.gp2') -and $resolved.MpArchive -eq (Join-Path $wsData 'pack_lv5\chara_mp.gp2') -and $resolved.WeaponPositionPath -eq (Join-Path $wsData 'bin\wpnpos.bin'))
    Assert 'resolver sees the converter and is ready without manifests' ($resolved.HasConverter -and !$resolved.HasManifests -and $resolved.Missing.Count -eq 0 -and $resolved.Ready -and $resolved.CacheRoot -eq (Join-Path $temp 'cache'))
    $required = [DqixPlayerStage0Workspace]::RequiredMemberNames()
    Assert 'resolver requires the fifteen assembled player members including shields and optional hats' ($required.Count -eq 15 -and $required -contains 'd_b090.nsbmd' -and $required -contains 'd_p090.nsbmd' -and $required -contains 'd_a090.nsbmd' -and $required -contains 'd_w024.nsbmd' -and $required -contains 'd_s009.nsbmd' -and $required -contains 'd_f004.nsbmd' -and $required -contains 'd_h030c.nsbmd' -and $required -contains 'd_m304.nsbmd' -and $required -contains 'p_b090.nsbmd' -and $required -contains 'p_p090.nsbmd' -and $required -contains 'p_w024.nsbmd' -and $required -contains 'p_s009.nsbmd' -and $required -contains 'p_f004.nsbmd' -and $required -contains 'p_h030c.nsbmd' -and $required -contains 'p_m304.nsbmd')

    $prepared = Join-Path $temp 'prepared'
    $scope = Join-Path $prepared 'a5bbe96f69256d97'
    $deepData = New-SyntheticData (Join-Path $scope 'extra\deep\UNPACKED\data\data')
    [IO.File]::WriteAllText((Join-Path $scope 'prepared-workspace.json'), (ConvertTo-Json -InputObject ([ordered]@{ SchemaVersion = 2; Kind = 'dqix-prepared-workspace'; RomSHA256 = 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'; DataWorkspaceRelative = 'extra\deep' }) -Depth 4))
    $resolvedPrepared = [DqixPlayerStage0Workspace]::Resolve([string[]]@($prepared), '', '')
    Assert 'resolver follows prepared-workspace.json DataWorkspaceRelative in the ROM scope folder' ($resolvedPrepared.HasArchives -and $resolvedPrepared.DataDirectory -eq $deepData -and $resolvedPrepared.BuildDirectory -eq (Join-Path $scope 'extra\deep'))
    $preparedAbs = Join-Path $temp 'prepared-absolute'
    New-Item -ItemType Directory -Path $preparedAbs -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $preparedAbs 'prepared-workspace.json'), (ConvertTo-Json -InputObject ([ordered]@{ SchemaVersion = 2; Kind = 'dqix-prepared-workspace'; RomSHA256 = 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'; DataWorkspace = $deepData }) -Depth 4))
    $resolvedAbs = [DqixPlayerStage0Workspace]::Resolve([string[]]@($preparedAbs), '', '')
    Assert 'resolver follows an absolute prepared-workspace.json DataWorkspace' ($resolvedAbs.HasArchives -and $resolvedAbs.DataDirectory -eq $deepData)

    $manifestWs = Join-Path $temp 'manifestws'
    $manifestWsData = New-SyntheticData (Join-Path $manifestWs $dataSub)
    New-Item -ItemType Directory -Path (Join-Path $manifestWs 'evidence\player-model-samples-full-v2') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $manifestWs 'evidence\player-model-samples-full-pd-v2') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $manifestWs 'evidence\index') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $manifestWs 'evidence\player-model-samples-full-v2\manifest.json'), '{}')
    [IO.File]::WriteAllText((Join-Path $manifestWs 'evidence\player-model-samples-full-pd-v2\manifest.json'), '{}')
    [IO.File]::WriteAllText((Join-Path $manifestWs 'evidence\index\equipment-inventory-index.json'), '{}')
    $resolvedManifest = [DqixPlayerStage0Workspace]::Resolve([string[]]@($manifestWs), '', '')
    Assert 'resolver finds both converter manifests and the optional inventory index' ($resolvedManifest.ManifestPaths.Count -eq 2 -and $resolvedManifest.InventoryIndexPath -eq (Join-Path $manifestWs 'evidence\index\equipment-inventory-index.json') -and $resolvedManifest.DataDirectory -eq $manifestWsData -and $resolvedManifest.HasArchives)

    $missingWs = Join-Path $temp 'missingws'
    New-Item -ItemType Directory -Path (Join-Path $missingWs 'pack_lv5') -Force | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $missingWs 'pack_lv5\chara_pd.gp2'), [byte[]](1, 2, 3))
    $resolvedMissing = [DqixPlayerStage0Workspace]::Resolve([string[]]@($missingWs), '', '')
    Assert 'resolver reports the missing files by name' ($resolvedMissing.Missing -contains 'chara_pc.gp2' -and $resolvedMissing.Missing -contains 'wpnpos.bin' -and !($resolvedMissing.Missing -contains 'chara_pd.gp2') -and !$resolvedMissing.Ready)
    $plain = $resolvedMissing.DescribeMissing()
    Assert 'missing reason names the files, where it looked and that no inventory index is needed' ($plain -match 'chara_pc\.gp2' -and $plain -match 'wpnpos\.bin' -and $plain -match 'Looked in:' -and $plain -match [regex]::Escape($missingWs) -and $plain -match 'No inventory index is needed')
    $resolvedNone = [DqixPlayerStage0Workspace]::Resolve([string[]]@((Join-Path $temp 'no-workspace')), '', '')
    $noneText = $resolvedNone.DescribeMissing()
    Assert 'fallback ancestor scan reports missing required files with where it looked' ($resolvedNone.Missing.Count -ge 1 -and $noneText -match 'Looked in:' -and $noneText -match 'No inventory index is needed')
    $isolated = Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-empty-' + [Guid]::NewGuid().ToString('N'))
    try {
        $resolvedEmpty = [DqixPlayerStage0Workspace]::Resolve([string[]]@((Join-Path $isolated 'no-workspace')), '', '')
        $emptyText = $resolvedEmpty.DescribeMissing()
        Assert 'empty workspace names all three required files and the looked-in folder' ($resolvedEmpty.Missing.Count -eq 3 -and $emptyText -match 'chara_pd\.gp2' -and $emptyText -match 'chara_pc\.gp2' -and $emptyText -match 'wpnpos\.bin' -and $emptyText -match 'Looked in:' -and $emptyText -match [regex]::Escape($isolated))
    } finally { if (Test-Path -LiteralPath $isolated) { Remove-Item -LiteralPath $isolated -Recurse -Force -ErrorAction SilentlyContinue } }

    $resolvedNoConverter = [DqixPlayerStage0Workspace]::Resolve([string[]]@($ws), '', '')
    Assert 'resolver without a converter or manifests is not ready' ($resolvedNoConverter.HasArchives -and !$resolvedNoConverter.HasConverter -and !$resolvedNoConverter.Ready)
    $panelNoConverter = [DqixPlayerStage0Panel]::new()
    try {
        Assert 'panel without manifests or converter states the real reason' (!$panelNoConverter.ConfigureFromWorkspace($resolvedNoConverter) -and $panelNoConverter.ConfigureFailure -match 'Apicula converter' -and $panelNoConverter.ConfigureFailure -match 'Looked in:' -and !$panelNoConverter.Configured -and $panelNoConverter.Stage0StatusText -eq $panelNoConverter.ConfigureFailure)
        Assert 'failed configuration keeps the reason when rendering is attempted' (!$panelNoConverter.RenderStage0() -and $panelNoConverter.Stage0StatusText -eq $panelNoConverter.ConfigureFailure)
        Assert 'failed configuration keeps the reason when a clip is requested' (!$panelNoConverter.SetClipByName('md0201m') -and $panelNoConverter.Stage0StatusText -eq $panelNoConverter.ConfigureFailure -and $panelNoConverter.Stage0StatusText -match 'Apicula converter')
    } finally { $panelNoConverter.Dispose() }
    $panelMissing = [DqixPlayerStage0Panel]::new()
    try {
        Assert 'panel with a missing workspace names the missing files and where it looked' (!$panelMissing.ConfigureFromWorkspace($resolvedMissing) -and $panelMissing.Stage0StatusText -match 'chara_pc\.gp2' -and $panelMissing.Stage0StatusText -match 'wpnpos\.bin' -and $panelMissing.Stage0StatusText -match 'Looked in:' -and $panelMissing.Stage0StatusText -match 'No inventory index is needed')
    } finally { $panelMissing.Dispose() }
    $panelNull = [DqixPlayerStage0Panel]::new()
    try {
        Assert 'panel with no workspace fails closed in plain words' (!$panelNull.ConfigureFromWorkspace($null) -and $panelNull.ConfigureFailure -match 'no prepared workspace' -and !$panelNull.Configured)
    } finally { $panelNull.Dispose() }
    $converterError = ''
    $noManifest = [DqixPlayerStage0RuntimeConverter]::EnsureManifest($resolvedNoConverter, [ref]$converterError)
    Assert 'runtime converter refuses to run without the Apicula converter' ($null -eq $noManifest -and $converterError -match 'Apicula converter')
    $emptyWorkspace = [DqixPlayerStage0Workspace]::new()
    $converterError = ''
    $noArchives = [DqixPlayerStage0RuntimeConverter]::EnsureManifest($emptyWorkspace, [ref]$converterError)
    Assert 'runtime converter refuses to run without archives' ($null -eq $noArchives -and $converterError -match 'archives or wpnpos')

    # ---- Stage 1: viewer background, head parts, pose rules ----
    Assert 'panel background matches the other Asset Explorer viewers (RGB 28,32,42)' ([DqixPlayerStage0Panel]::BackgroundR -eq 28 -and [DqixPlayerStage0Panel]::BackgroundG -eq 32 -and [DqixPlayerStage0Panel]::BackgroundB -eq 42)
    $pdHead = [DqixPlayerStage1Catalog]::HeadMembers('chara_pd')
    $pcHead = [DqixPlayerStage1Catalog]::HeadMembers('chara_pc')
    Assert 'chara_pd head = traced face d_f004 + hair d_h030c' ($pdHead.Length -eq 2 -and $pdHead[0] -eq 'd_f004.nsbmd' -and $pdHead[1] -eq 'd_h030c.nsbmd')
    Assert 'chara_pc head = traced face p_f004 + hair p_h030c' ($pcHead.Length -eq 2 -and $pcHead[0] -eq 'p_f004.nsbmd' -and $pcHead[1] -eq 'p_h030c.nsbmd')
    $pdHeadParts = [DqixPlayerStage1Catalog]::HeadParts('chara_pd')
    Assert 'head parts are roles Face + Hair on bone head and mark attachment inferred' ($pdHeadParts.Count -eq 2 -and $pdHeadParts[0].Role -eq 'Face' -and $pdHeadParts[1].Role -eq 'Hair' -and $pdHeadParts[0].Bone -eq 'head' -and $pdHeadParts[1].Bone -eq 'head' -and $pdHeadParts[0].AttachmentInferred -and $pdHeadParts[1].AttachmentInferred)
    Assert 'hair texture members are d_h030a.nsbtx / p_h030a.nsbtx' ([DqixPlayerStage1Catalog]::HairTextureMember('chara_pd') -eq 'd_h030a.nsbtx' -and [DqixPlayerStage1Catalog]::HairTextureMember('chara_pc') -eq 'p_h030a.nsbtx' -and $pdHeadParts[1].TextureMember -eq 'd_h030a.nsbtx' -and $pdHeadParts[1].TextureName -eq 'd_h030a_00')
    $pdHat = [DqixPlayerStage1Catalog]::HatPart('chara_pd')
    $pcHat = [DqixPlayerStage1Catalog]::HatPart('chara_pc')
    Assert 'hat catalog offers traced d_m304 / p_m304 off the default face+hair head set' ([DqixPlayerStage1Catalog]::HatMembers('chara_pd').Length -eq 1 -and [DqixPlayerStage1Catalog]::HatMembers('chara_pd')[0] -eq 'd_m304.nsbmd' -and [DqixPlayerStage1Catalog]::HatMembers('chara_pc')[0] -eq 'p_m304.nsbmd' -and $pdHat.Role -eq 'Hat' -and $pcHat.Role -eq 'Hat' -and $pdHat.Member -eq 'd_m304.nsbmd' -and $pcHat.Member -eq 'p_m304.nsbmd' -and $pdHat.Bone -eq 'head' -and $pcHat.Bone -eq 'head' -and $pdHat.AttachmentInferred -and $pdHat.Evidence -match 'd_m304' -and $pdHat.Evidence -match '142 exact' -and $pdHat.Evidence -match 'off by default' -and $pdHat.Evidence -match '0x21fdcef' -and $pdHat.Evidence -match 'missing dependency' -and $pdHat.Evidence -match 'd_m304')
    Assert 'chara_pd defaults to its own idle clip at frame 1' ([DqixPlayerStage1Catalog]::PoseMode('chara_pd') -eq 'Idle' -and [DqixPlayerStage1Catalog]::DefaultIdleFrame -eq 1 -and [DqixPlayerStage1Catalog]::PdIdleClipMember -eq 'md0201m.nsbca' -and [DqixPlayerStage1Catalog]::IdleClipName -eq 'stand' -and [DqixPlayerStage1Catalog]::PoseNote('chara_pd') -match 'md0201m.nsbca' -and [DqixPlayerStage1Catalog]::PoseNote('chara_pd') -match 'frame 1')
    Assert 'chara_pc opens in idle mode from its proven chara_mp stand clip (no longer rest pose)' ([DqixPlayerStage1Catalog]::PoseMode('chara_pc') -eq 'Idle' -and [DqixPlayerStage1Catalog]::PoseNote('chara_pc') -match 'chara_mp\.gp2!mp0201n\.chr!stand\.nsbca' -and [DqixPlayerStage1Catalog]::PoseNote('chara_pc') -match '9 frames' -and [DqixPlayerStage1Catalog]::PoseNote('chara_pc') -match '14 tracks' -and [DqixPlayerStage1Catalog]::PoseNote('chara_pc') -match 'no longer opens in rest pose')

    # ---- Stage 1: NSBCA matrix expansion (pivot c/d fix + signed 13-bit basis) ----
    $bcaBytes = New-Stage1BcaFixture
    $clips = [DqixNsbca]::Read($bcaBytes, 'synthetic/stage1.nsbca')
    Assert 'synthetic BCA0 reads two clips' ($clips.Count -eq 2 -and $clips[0].Name -ceq 'pivot' -and $clips[1].Name -ceq 'basis' -and $clips[0].Frames -eq 1 -and $clips[1].Frames -eq 1)
    $pivotClip = $clips[0]; $basisClip = $clips[1]
    Assert 'pivot clip carries one pivot matrix; basis clip carries two basis matrices' ($pivotClip.PivotMatrices.Count -eq 1 -and $basisClip.BasisMatrices.Count -eq 2 -and $pivotClip.Tracks.Count -eq 1 -and $basisClip.Tracks.Count -eq 1)
    $pivotRot = $pivotClip.RotationAt(0, 0)
    Assert 'pivot flags 0x24 shape 4 a=0 sigma=1 expands to row-major [0,0,-1, 0,1,0, 1,0,0]' ((Near $pivotRot[0] 0) -and (Near $pivotRot[1] 0) -and (Near $pivotRot[2] -1) -and (Near $pivotRot[3] 0) -and (Near $pivotRot[4] 1) -and (Near $pivotRot[5] 0) -and (Near $pivotRot[6] 1) -and (Near $pivotRot[7] 0) -and (Near $pivotRot[8] 0))
    $pivotWpf = [DqixPlayerStage1Animator]::MatrixFromTRS($pivotRot, 1, 1, 1, 0, 0, 0)
    Assert 'pivot rotation becomes the WPF matrix rows [0,0,1; 0,1,0; -1,0,0]' ((Near $pivotWpf.M11 0) -and (Near $pivotWpf.M13 1) -and (Near $pivotWpf.M22 1) -and (Near $pivotWpf.M31 -1) -and (Near $pivotWpf.M33 0))
    $basisId = $basisClip.BasisMatrices[0]
    Assert 'basis 13-bit identity decodes diagonals 4095/4096 and 0.999512' ((Near $basisId[0] 0.999756) -and (Near $basisId[4] 0.999756) -and (Near $basisId[8] 0.999512) -and (Near $basisId[1] 0) -and (Near $basisId[2] 0))
    $basis45 = $basisClip.RotationAt(0, 0)
    Assert 'basis 45-degree entry (index 1) decodes the signed negative value and its cross-product row' ((Near $basis45[0] 0.70703125) -and (Near $basis45[1] -0.70703125) -and (Near $basis45[3] 0.70703125) -and (Near $basis45[4] 0.70703125) -and (Near $basis45[8] 0.999786))
    $basisWpf = [DqixPlayerStage1Animator]::MatrixFromTRS($basis45, 1, 1, 1, 0, 0, 0)
    Assert 'basis 45-degree rotation becomes WPF rows [c,s,0; -s,c,0; 0,0,1]' ((Near $basisWpf.M11 0.70703125) -and (Near $basisWpf.M12 0.70703125) -and (Near $basisWpf.M21 -0.70703125) -and (Near $basisWpf.M22 0.70703125) -and (Near $basisWpf.M33 1))
    $ortho = $true
    foreach ($m in @($pivotWpf, $basisWpf)) {
        $row1 = @($m.M11, $m.M12, $m.M13); $row2 = @($m.M21, $m.M22, $m.M23); $row3 = @($m.M31, $m.M32, $m.M33)
        foreach ($row in @($row1, $row2, $row3)) { $n = [Math]::Sqrt($row[0] * $row[0] + $row[1] * $row[1] + $row[2] * $row[2]); if ([Math]::Abs($n - 1) -gt 0.002) { $ortho = $false } }
        if ([Math]::Abs($row1[0] * $row2[0] + $row1[1] * $row2[1] + $row1[2] * $row2[2]) -gt 0.002) { $ortho = $false }
        if ([Math]::Abs($row1[0] * $row3[0] + $row1[1] * $row3[1] + $row1[2] * $row3[2]) -gt 0.002) { $ortho = $false }
        if ([Math]::Abs($row2[0] * $row3[0] + $row2[1] * $row3[1] + $row2[2] * $row3[2]) -gt 0.002) { $ortho = $false }
    }
    Assert 'expanded pivot and basis rotations are orthonormal' $ortho

    # ---- Stage 1: DAE joint names, rest decomposition, native and DAE sampling ----
    $stage1Dae = Join-Path $temp 'stage1.dae'
    $daeText = @'
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
  <library_visual_scenes><visual_scene id="s" name="s">
    <node id="Armature" name="Armature" type="NODE">
      <node id="joint0" name="root" type="JOINT">
        <node id="joint1" name="head" type="JOINT">
          <node id="joint2" name="weaponR" type="JOINT"/>
        </node>
      </node>
    </node>
  </visual_scene></library_visual_scenes>
</COLLADA>
'@
    [IO.File]::WriteAllText($stage1Dae, $daeText)
    $jointNames = [DqixPlayerStage1Dae]::JointNativeNames($stage1Dae, 3)
    Assert 'DAE joint native names read joint<N> ids in ordinal order' ($jointNames.Length -eq 3 -and $jointNames[0] -eq 'root' -and $jointNames[1] -eq 'head' -and $jointNames[2] -eq 'weaponR')
    $threw = $false; try { [void][DqixPlayerStage1Dae]::JointNativeNames($stage1Dae, 2) } catch { $threw = $true }
    Assert 'DAE joint names fail closed on a wrong joint count' $threw
    $threw = $false; try { [void][DqixPlayerStage1Animator]::DaeLocalFrames([DqixModelMesh]::new(), [string[]]@('root'), $pdRig, $pivotClip, 0) } catch { $threw = $true }
    Assert 'DAE sampling fails closed when the mesh has no joint skeleton' $threw

    $animBase = [DqixPlayerStage1Animator]::MatrixFromTRS([single[]]@(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 1, 1, 0, 0, 0)
    $tinyRot = [single[]]@(1, 0, 0, 0, 1, 0.000244, 0, -0.000244, 1)
    $tinyRest = [DqixPlayerStage1Animator]::MatrixFromTRS($tinyRot, 1, 1, 1, 0, -3.82373046875, 0)
    $headRest = [DqixPlayerStage1Animator]::MatrixFromTRS([single[]]@(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 1, 1, 0, 6.3, 0)
    $animRig = New-RigModel 'stage1-synthetic' @(
        (New-BoneNode 0 'root' 0 0 0 0),
        (New-BoneNode 1 'head' 0 3 0 0),
        (New-BoneNode 2 'weaponR' 1 0 -2 0)
    )
    $restWorlds = [DqixPlayerStage1Animator]::NativeWorlds($animRig, $null, 0)
    $restHead = $restWorlds[1].Transform($Point::new(0, 0, 0)); $restWeapon = $restWorlds[2].Transform($Point::new(0, 0, 0))
    Assert 'native worlds accept a self-parented root (parent 0) and compose rest positions' ((Near $restHead.X 3) -and (Near $restHead.Y 0) -and (Near $restWeapon.X 3) -and (Near $restWeapon.Y -2))
    $poseWorlds = [DqixPlayerStage1Animator]::NativeWorlds($animRig, $pivotClip, 0)
    $poseHead = $poseWorlds[1].Transform($Point::new(0, 0, 0)); $poseWeapon = $poseWorlds[2].Transform($Point::new(0, 0, 0))
    Assert 'native worlds apply the idle pivot rotation to child bones' ((Near $poseHead.X 0) -and (Near $poseHead.Y 0) -and (Near $poseHead.Z 3) -and (Near $poseWeapon.X 0) -and (Near $poseWeapon.Z 3))
    $badWorlds = New-RigModel 'bad-parent' @(
        (New-BoneNode 0 'root' 1 0 0 0),
        (New-BoneNode 1 'head' 0 0 0 0)
    )
    $threw = $false; try { [void][DqixPlayerStage1Animator]::NativeWorlds($badWorlds, $pivotClip, 0) } catch { $threw = $true }
    Assert 'native worlds fail closed when a node parent comes after it' $threw

    $jointMesh = [DqixModelMesh]::new()
    $jointMesh.JointParent = [int[]]@(-1, 0)
    $jointMesh.JointRestLocal = [System.Windows.Media.Media3D.Matrix3D[]]@($animBase, $tinyRest)
    $daeLocals = [DqixPlayerStage1Animator]::DaeLocalFrames($jointMesh, [string[]]@('root', 'head'), $animRig, $pivotClip, 0)
    Assert 'DAE local frame takes the tracked rotation for the root joint' ((Near $daeLocals[0].M11 0) -and (Near $daeLocals[0].M13 1) -and (Near $daeLocals[0].M31 -1) -and (Near $daeLocals[0].OffsetY 0))
    Assert 'DAE local frame decomposes the quantized leg rest rotation and translation' ((Near $daeLocals[1].OffsetY -3.82373046875) -and ([Math]::Abs($daeLocals[1].M23 + 0.000244) -lt 0.0001) -and ([Math]::Abs($daeLocals[1].M32 - 0.000244) -lt 0.0001) -and (Near $daeLocals[1].M22 1))
    $basisLocals = [DqixPlayerStage1Animator]::DaeLocalFrames($jointMesh, [string[]]@('root', 'head'), $animRig, $basisClip, 0)
    Assert 'DAE local frame takes the 45-degree basis rotation for the root joint' ((Near $basisLocals[0].M11 0.70703125) -and (Near $basisLocals[0].M12 0.70703125) -and (Near $basisLocals[0].M21 -0.70703125))
    $daeWorlds = [DqixPlayerStage1Animator]::DaeWorlds($jointMesh, [string[]]@('root', 'head'), $animRig, $pivotClip, 0)
    $daeHeadWorld = $pivotWpf.Transform($tinyRest.Transform($Point::new(0, 0, 0)))
    $actualHeadWorld = $daeWorlds[1].Transform($Point::new(0, 0, 0))
    Assert 'DAE worlds compose child rest translation under the animated root' ((Near $actualHeadWorld.X $daeHeadWorld.X) -and (Near $actualHeadWorld.Y $daeHeadWorld.Y) -and (Near $actualHeadWorld.Z $daeHeadWorld.Z))
    $threw = $false; try { [void][DqixPlayerStage1Animator]::DaeLocalFrames($jointMesh, [string[]]@('root', 'nope'), $animRig, $pivotClip, 0) } catch { $threw = $true }
    Assert 'DAE sampling fails closed on a joint name the native rig lacks' $threw
    $threw = $false; try { [void][DqixPlayerStage1Animator]::DaeLocalFrames($jointMesh, [string[]]@('root'), $animRig, $pivotClip, 0) } catch { $threw = $true }
    Assert 'DAE sampling fails closed on a joint-name count mismatch' $threw
    $daeClip = [DqixPlayerStage1Animator]::DaeClip($jointMesh, [string[]]@('root', 'head'), $animRig, $pivotClip, 0)
    Assert 'DAE pose clip has one single-key track per joint' ($daeClip.Tracks.Count -eq 2 -and $daeClip.Tracks[0].Times.Length -eq 1 -and $daeClip.Tracks[0].Times[0] -eq 0 -and $daeClip.Tracks[0].Frames.Length -eq 1)

    # ---- Stage 1: hair NSBTX binding and composition ----
    $hairPartMesh = [DqixModelMesh]::new(); $hairPart = [DqixModelPart]::new(); $hairPart.MaterialName = 'd_h030a_00'; $hairPartMesh.Parts.Add($hairPart)
    $hairTex = [DqixPlayerStage1HairTexture]::new(); $hairTex.TextureName = 'd_h030a_00'; $hairTex.PngPath = 'stage1-hair.png'; $hairTex.PngSHA256 = ('a' * 64); $hairTex.Evidence = 'synthetic NSBTX evidence'
    [DqixPlayerStage1HairTextureLoader]::Bind($hairPartMesh, $hairTex)
    Assert 'hair NSBTX binding sets the decoded texture on the matching material part' ($hairPart.TexturePath -eq 'stage1-hair.png' -and $hairPart.BaseTexturePath -eq 'stage1-hair.png' -and $hairPart.TextureSHA256 -eq ('a' * 64) -and $hairPart.Disposition -eq 'stage1-nsbtx-texture')
    $wrongHairMesh = [DqixModelMesh]::new(); $wrongHairPart = [DqixModelPart]::new(); $wrongHairPart.MaterialName = 'other'; $wrongHairMesh.Parts.Add($wrongHairPart)
    $threw = $false; try { [DqixPlayerStage1HairTextureLoader]::Bind($wrongHairMesh, $hairTex) } catch { $threw = $true }
    Assert 'hair NSBTX binding fails closed when no material matches the texture name' $threw

    $headList = New-Object 'System.Collections.Generic.List[DqixModelMesh]'
    $headList.Add((New-TriangleMesh 2 20 200 20))
    $headWorld = [DqixPlayerStage1Animator]::MatrixFromTRS([single[]]@(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 1, 1, 0, 17.12, 0)
    $stage1Pose = [DqixPlayerStage1Pose]::new(); $stage1Pose.RigId = 'chara_pd'; $stage1Pose.Mode = 'Idle'; $stage1Pose.ClipMember = 'md0201m.nsbca'; $stage1Pose.Frame = 1; $stage1Pose.Frames = 8
    $headRestWorld = $pdRig.Require('head').World
    $stage1Comp = [DqixPlayerStage1Composer]::Build($baseList, $headList, $weaponMesh, $headWorld, $pdHand, $weaponR.World, $stage1Pose, $token)
    Assert 'Stage 1 composition merges base + head + weapon parts and keeps the pose' ($stage1Comp.Mesh.Parts.Count -eq 3 -and $stage1Comp.BasePartCount -eq 1 -and $stage1Comp.HeadPartCount -eq 1 -and $stage1Comp.WeaponPartCount -eq 1 -and $stage1Comp.Pose.Mode -eq 'Idle' -and $stage1Comp.Pose.Frame -eq 1)
    Assert 'Stage 1 composition moves head vertices by the head bone world' ((Near $stage1Comp.Mesh.Parts[1].Positions[0].Y 17.12) -and (Near $stage1Comp.Mesh.Parts[1].Positions[1].X 2) -and (Near $stage1Comp.Mesh.Parts[1].Positions[2].Y 19.12) -and (Near $stage1Comp.Mesh.Parts[0].Positions[1].X 4))
    Assert 'Stage 1 composition keeps the weapon origin on the native weaponR hand world' ((Near $stage1Comp.WeaponOrigin.X -10.330078125) -and (Near $stage1Comp.WeaponOrigin.Y 14.07080078125) -and (Near $stage1Comp.WeaponOrigin.Z -0.3916015625))
    $threw = $false; try { [void][DqixPlayerStage1Composer]::Build($baseList, (New-Object 'System.Collections.Generic.List[DqixModelMesh]'), $weaponMesh, $headWorld, $pdHand, $weaponR.World, $stage1Pose, $token) } catch { $threw = $true }
    Assert 'Stage 1 composition fails closed without head meshes' $threw
    $shieldMesh = New-TriangleMesh 1 180 120 20
    $shieldWorld = [DqixPlayerStage1Animator]::MatrixFromTRS([single[]]@(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 1, 1, -10, 15, 1)
    $stage1ShieldComp = [DqixPlayerStage1Composer]::Build($baseList, $headList, $weaponMesh, $headWorld, $pdHand, $weaponR.World, $stage1Pose, $shieldMesh, $shieldWorld, $token)
    Assert 'Stage 1 composition adds shield parts on the shield bone world and reports its origin' ($stage1ShieldComp.Mesh.Parts.Count -eq 4 -and $stage1ShieldComp.ShieldPartCount -eq 1 -and (Near $stage1ShieldComp.ShieldOrigin.X -10) -and (Near $stage1ShieldComp.ShieldOrigin.Y 15) -and (Near $stage1ShieldComp.ShieldOrigin.Z 1) -and (Near $stage1ShieldComp.Mesh.Parts[3].Positions[0].X -10) -and (Near $stage1ShieldComp.Mesh.Parts[3].Positions[0].Y 15) -and (Near $stage1ShieldComp.Mesh.Parts[3].Positions[0].Z 1))
    $threw = $false; try { [void][DqixPlayerStage1Composer]::Build($baseList, $headList, $weaponMesh, $headWorld, $pdHand, $weaponR.World, $stage1Pose, (New-Object DqixModelMesh), $shieldWorld, $token) } catch { $threw = $true }
    Assert 'Stage 1 composition fails closed with an empty shield mesh' $threw

    # ---- Stage 2: chara_pc animation source, nested pack scan, rig guards, playback ----
    Assert 'Stage 2 catalog defaults: md0201m frame 1 for chara_pd, stand frame 0 for chara_pc' ([DqixPlayerStage2Catalog]::DefaultClipName('chara_pd') -eq 'md0201m' -and [DqixPlayerStage2Catalog]::DefaultIdleFrame('chara_pd') -eq 1 -and [DqixPlayerStage2Catalog]::DefaultClipName('chara_pc') -eq 'stand' -and [DqixPlayerStage2Catalog]::DefaultIdleFrame('chara_pc') -eq 0)
    Assert 'Stage 2 pinned source: chara_mp.gp2, mp0201n.chr stand 9f/14t, mp0201ne.chr walk 9f, mp0201be.chr attack1a 19f' ([DqixPlayerStage1Catalog]::CharaMpArchiveName -eq 'chara_mp.gp2' -and [DqixPlayerStage1Catalog]::PcIdlePackMember -eq 'mp0201n.chr' -and [DqixPlayerStage1Catalog]::PcIdleClipName -eq 'stand' -and [DqixPlayerStage1Catalog]::PcIdleFrames -eq 9 -and [DqixPlayerStage1Catalog]::PcIdleTracks -eq 14 -and [DqixPlayerStage1Catalog]::PcWalkPackMember -eq 'mp0201ne.chr' -and [DqixPlayerStage1Catalog]::PcWalkClipMember -eq 'walk.nsbca' -and [DqixPlayerStage1Catalog]::PcWalkFrames -eq 9 -and [DqixPlayerStage1Catalog]::PcBattlePackMember -eq 'mp0201be.chr' -and [DqixPlayerStage1Catalog]::PcAttack1aClipMember -eq 'attack1a.nsbca' -and [DqixPlayerStage1Catalog]::PcAttack1aFrames -eq 19 -and [DqixPlayerStage1Catalog]::PcNestedPackCount -eq 26 -and [DqixPlayerStage1Catalog]::PcNestedClipCount -eq 131)
    Assert 'Stage 2 pins the proven chara_mp stand/walk/attack1a SHA-256 values' ([DqixPlayerStage1Catalog]::CharaMpArchiveSHA256 -eq 'ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437' -and [DqixPlayerStage1Catalog]::PcIdleClipSHA256 -eq 'ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7' -and [DqixPlayerStage1Catalog]::PcWalkClipSHA256 -eq '9cd8fad874b7e686f85fa4f24c6aaa83a5bf3230f31c3bd9935db789a1bc8289' -and [DqixPlayerStage1Catalog]::PcAttack1aClipSHA256 -eq 'e2b3bb0c9d5418c997eb68cd45becbfda79230c63a0ba201e0562b333be4451d')

    [byte[]]$nestedBca = [byte[]](1, 2, 3, 4, 5, 6, 7, 8)
    [byte[]]$nestedBcfg = [byte[]](9, 10, 11, 12)
    $narcInputs = [Array]::CreateInstance([byte[]], 2); $narcInputs[0] = $nestedBca; $narcInputs[1] = $nestedBcfg
    [byte[]]$nestedNarc = New-Stage2NarcFixture @('stand.nsbca', 'mp0201n.bcfg') $narcInputs
    $gpcInputs = [Array]::CreateInstance([byte[]], 1); $gpcInputs[0] = $nestedNarc
    [byte[]]$nestedGpc = New-Stage2Gpc1Fixture @('mp0201n.chr') $gpcInputs
    $pcScan = [DqixPlayerStage2Archive]::ScanCharaPc($nestedGpc, 'synthetic chara_pc.gp2')
    Assert 'Stage 2 chara_pc scan counts the nested motion pack, not only top-level members' ($pcScan.Members -eq 1 -and $pcScan.TopClips -eq 0 -and $pcScan.TopBcfgs -eq 0 -and $pcScan.NestedPacks -eq 1 -and $pcScan.NestedClips -eq 1 -and $pcScan.NestedBcfgs -eq 1 -and $pcScan.TotalClips -eq 1 -and $pcScan.TotalBcfgs -eq 1)
    Assert 'Stage 2 chara_pc scan names and keeps the nested pack bytes' ($pcScan.NestedPackNames.Count -eq 1 -and $pcScan.NestedPackNames[0] -eq 'mp0201n.chr' -and $pcScan.NestedPackData.ContainsKey('mp0201n.chr') -and $pcScan.NestedPackData['mp0201n.chr'].Length -eq $nestedNarc.Length)
    $flatInputs = [Array]::CreateInstance([byte[]], 2); $flatInputs[0] = [byte[]](1, 2, 3, 4); $flatInputs[1] = [byte[]](5, 6, 7, 8)
    [byte[]]$flatGpc = New-Stage2Gpc1Fixture @('flat.nsbca', 'flat.bcfg') $flatInputs
    $flatScan = [DqixPlayerStage2Archive]::ScanCharaPc($flatGpc, 'synthetic flat.gp2')
    Assert 'Stage 2 chara_pc scan still counts flat top-level NSBCA/BCFG members' ($flatScan.TopClips -eq 1 -and $flatScan.TopBcfgs -eq 1 -and $flatScan.NestedPacks -eq 0 -and $flatScan.TotalClips -eq 1)

    $s2Nodes = @(
        (New-BoneNode 0 'root' -1 0 0 0),
        (New-BoneNode 1 'head' 0 3 0 0),
        (New-BoneNode 2 'arm' 1 0 2 0)
    )
    $s2Rig = New-RigModel 'stage2-rig' $s2Nodes
    $s2Three = [DqixNsbcaAnimation]::new(); $s2Three.Name = 'three'; $s2Three.Frames = 1
    for ($ti = 0; $ti -lt 3; $ti++) { $tt = [DqixNsbcaTrack]::new(); $tt.Index = $ti; $tt.Target = $ti; $s2Three.Tracks.Add($tt) }
    $s2Clip3 = [DqixPlayerStage2Clip]::new(); $s2Clip3.RigId = 'chara_pc'; $s2Clip3.Name = 'three'; $s2Clip3.ClipMember = 'three.nsbca'; $s2Clip3.Frames = 1; $s2Clip3.Tracks = 3; $s2Clip3.Clip = $s2Three
    $s2Ok = $true; try { [DqixPlayerStage2Catalog]::ValidateClipForRig($s2Clip3, 'chara_pc', 3) } catch { $s2Ok = $false }
    Assert 'Stage 2 clip validation accepts a clip whose tracks cover every rig node' $s2Ok
    $s2Threw = $false; $s2Msg = ''
    try { [DqixPlayerStage2Catalog]::ValidateClipForRig($s2Clip3, 'chara_pc', 4) } catch { $s2Threw = $true; $s2Msg = $_.Exception.Message }
    Assert 'Stage 2 clip validation fails closed on track-count mismatch and says so' ($s2Threw -and $s2Msg -match 'track count mismatch' -and $s2Msg -match '3 track\(s\)' -and $s2Msg -match '4 node\(s\)')
    $s2Threw = $false; $s2Msg = ''
    try { [DqixPlayerStage2Catalog]::ValidateClipForRig($s2Clip3, 'chara_pd', 21) } catch { $s2Threw = $true; $s2Msg = $_.Exception.Message }
    Assert 'Stage 2 cross-rig guard never applies a chara_mp clip to the chara_pd rig' ($s2Threw -and $s2Msg -match 'never apply' -and $s2Msg -match 'bone order differs from index 4')
    $s2BadTrack = [DqixNsbcaAnimation]::new(); $s2BadTrack.Name = 'untracked'; $s2BadTrack.Frames = 1
    for ($ti = 0; $ti -lt 3; $ti++) { $tt = [DqixNsbcaTrack]::new(); $tt.Index = $ti; if ($ti -lt 2) { $tt.Target = $ti } else { $tt.Target = 1 }; $s2BadTrack.Tracks.Add($tt) }
    $s2ClipBad = [DqixPlayerStage2Clip]::new(); $s2ClipBad.RigId = 'chara_pc'; $s2ClipBad.Name = 'untracked'; $s2ClipBad.ClipMember = 'untracked.nsbca'; $s2ClipBad.Frames = 1; $s2ClipBad.Tracks = 3; $s2ClipBad.Clip = $s2BadTrack
    $s2Threw = $false; $s2Msg = ''
    try { [DqixPlayerStage2Catalog]::ValidateClipForRig($s2ClipBad, 'chara_pc', 3) } catch { $s2Threw = $true; $s2Msg = $_.Exception.Message }
    Assert 'Stage 2 clip validation fails closed when a rig node is left untracked' ($s2Threw -and $s2Msg -match 'untracked' -and $s2Msg -match 'track count mismatch')
    $s2Sub = [DqixNsbcaAnimation]::new(); $s2Sub.Name = 'd_hane'; $s2Sub.Frames = 14
    for ($ti = 0; $ti -lt 8; $ti++) { $tt = [DqixNsbcaTrack]::new(); $tt.Index = $ti; $tt.Target = $ti; $s2Sub.Tracks.Add($tt) }
    $subCause = [DqixPlayerStage2Catalog]::DescribeTrackCountRefusal($s2Sub, 'd_hane.nsbca', 'chara_pd', 21)
    Assert 'Stage 2 refusal cause names the 8-track sub-rig clip against the 21-node body rig' ($subCause -match 'd_hane\.nsbca' -and $subCause -match '8 track\(s\)' -and $subCause -match '0\.\.7' -and $subCause -match 'chara_pd body rig has 21 node\(s\)' -and $subCause -match '0\.\.20' -and $subCause -match 'partial sub-rig/accessory clip' -and $subCause -match 'no strict rule was relaxed')
    Assert 'Stage 2 refusal cause is empty when track count matches the rig' ([String]::IsNullOrEmpty([DqixPlayerStage2Catalog]::DescribeTrackCountRefusal($s2Sub, 'd_hane.nsbca', 'chara_pd', 8)))
    $s2ClipSub = [DqixPlayerStage2Clip]::new(); $s2ClipSub.RigId = 'chara_pd'; $s2ClipSub.Name = 'd_hane'; $s2ClipSub.ClipMember = 'd_hane.nsbca'; $s2ClipSub.Frames = 14; $s2ClipSub.Tracks = 8; $s2ClipSub.Clip = $s2Sub; $s2ClipSub.RefusalCause = $subCause; $s2ClipSub.RefusedRigNodeCount = 21
    Assert 'Stage 2 picker marks the refused 8-track clip before it is selected' ($s2ClipSub.PickerLabel -match '\[refused: 8 tracks vs 21 rig nodes\]')
    $s2Threw = $false; $s2Msg = ''
    try { [DqixPlayerStage2Catalog]::ValidateClipForRig($s2ClipSub, 'chara_pd', 21) } catch { $s2Threw = $true; $s2Msg = $_.Exception.Message }
    Assert 'Stage 2 rejection message carries the readable sub-rig cause and still fails closed' ($s2Threw -and $s2Msg -match 'track count mismatch; clip rejected' -and $s2Msg -match 'Cause:' -and $s2Msg -match '8 track\(s\) targeting rig node\(s\) 0\.\.7' -and $s2Msg -match 'chara_pd body rig has 21 node\(s\)')

    $s2Rot = [DqixNsbcaAnimation]::new(); $s2Rot.Name = 'rot'; $s2Rot.Frames = 2
    $rotTrack = [DqixNsbcaTrack]::new(); $rotTrack.Index = 0; $rotTrack.Target = 0; $rotTrack.HasRotation = $true
    $rotTrack.RotationIndex = [int[]]@(0, 1); $rotTrack.RotationIsPivot = [bool[]]@($true, $true)
    $s2Rot.Tracks.Add($rotTrack)
    $s2Rot.PivotMatrices.Add([single[]]@(1, 0, 0, 0, 1, 0, 0, 0, 1))
    $s2Rot.PivotMatrices.Add([single[]]@(0, 1, 0, -1, 0, 0, 0, 0, 1))
    $stepWorlds = [DqixPlayerStage1Animator]::NativeWorldsAt($s2Rig, $s2Rot, 0.5, $false)
    $smoothWorlds = [DqixPlayerStage1Animator]::NativeWorldsAt($s2Rig, $s2Rot, 0.5, $true)
    $stepHead = $stepWorlds[1].Transform($Point::new(0, 0, 0))
    $smoothHead = $smoothWorlds[1].Transform($Point::new(0, 0, 0))
    Assert 'Stage 2 native step mode holds the lower key at a fractional frame' ((Near $stepHead.X 3.0) -and (Near $stepHead.Y 0.0) -and (Near $stepHead.Z 0.0))
    Assert 'Stage 2 native smooth mode slerps the adjacent keys at a fractional frame' ((Near $smoothHead.X 2.1213203435596424) -and (Near ([Math]::Abs($smoothHead.Y)) 2.1213203435596424) -and (Near $smoothHead.Z 0.0))
    $smoothInt = [DqixPlayerStage1Animator]::NativeWorldsAt($s2Rig, $s2Rot, 0.0, $true)
    $smoothZero = $smoothInt[1].Transform($Point::new(0, 0, 0))
    Assert 'Stage 2 native smooth mode returns authored integer frames verbatim' ((Near $smoothZero.X 3.0) -and (Near $smoothZero.Y 0.0))
    $s2TwoFrameDae = [DqixPlayerStage1Animator]::DaeModelClip($jointMesh, [string[]]@('root', 'head'), $animRig, $s2Rot)
    Assert 'Stage 2 DAE model clip samples every clip frame at 60 Hz for each joint' ($s2TwoFrameDae.Tracks.Count -eq 2 -and $s2TwoFrameDae.Tracks[0].Times.Length -eq 2 -and (Near $s2TwoFrameDae.Tracks[0].Times[1] (1.0 / 60.0)) -and (Near $s2TwoFrameDae.Duration (1.0 / 60.0)))

    $pbClip = [DqixPlayerStage2Clip]::new(); $pbClip.RigId = 'chara_pd'; $pbClip.Name = 'md0201m'; $pbClip.ClipMember = 'md0201m.nsbca'; $pbClip.Frames = 8; $pbClip.Tracks = 21; $pbClip.LoopStartFrame = 1; $pbClip.DurationSeconds = 6.0 / 60.0
    Assert 'Stage 2 playback starts at the loop start frame and maps relative source time to frames' ((Near ([DqixPlayerStage2Playback]::AbsoluteFramePosition($pbClip, 0)) 1.0) -and (Near ([DqixPlayerStage2Playback]::AbsoluteFramePosition($pbClip, 0.06)) 4.6) -and ([DqixPlayerStage2Playback]::FrameIndex($pbClip, 0.06) -eq 4) -and ([DqixPlayerStage2Playback]::FrameIndex($pbClip, 0.13) -eq 2))
    Assert 'Stage 2 playback wraps relative source time at the loop duration' ((Near ([DqixPlayerStage2Playback]::AbsoluteFramePosition($pbClip, 0.1)) 1.0) -and (Near ([DqixPlayerStage2Playback]::AbsoluteFramePosition($pbClip, 0.13)) 2.8))
    Assert 'Stage 2 playback uses the model viewer 0.25 inspection scale and speed multipliers' ((Near ([DqixPlayerStage2Playback]::AdvanceWallTime(0, 0.12, 1.0, 0.1)) 0.03) -and (Near ([DqixPlayerStage2Playback]::AdvanceWallTime(0, 0.12, 4.0, 0.1)) 0.02) -and (Near ([DqixPlayerStage2Playback]::AdvanceWallTime(0.09, 0.08, 1.0, 0.1)) 0.01) -and (Near ([DqixPlayerStage2Playback]::EffectiveRate(1.0)) 15.0) -and (Near ([DqixPlayerStage2Playback]::EffectiveRate(4.0)) 60.0))
    $pbOne = [DqixPlayerStage2Playback]::PlaybackDuration(0.1, 1.0); $pbFour = [DqixPlayerStage2Playback]::PlaybackDuration(0.1, 4.0)
    Assert 'Stage 2 playback duration slows at 1x and matches source rate at 4x' ($pbOne -gt 0.399 -and $pbOne -lt 0.401 -and $pbFour -gt 0.099 -and $pbFour -lt 0.101)
    $rigClipPd = [DqixPlayerStage2Clip]::new(); $rigClipPd.RigId = 'chara_pd'; $rigClipPd.Name = 'md0201m'
    Assert 'Stage 2 rig guard accepts only a clip owned by the selected rig' ([DqixPlayerStage2Playback]::ClipBelongsToRig($rigClipPd, 'chara_pd') -and -not [DqixPlayerStage2Playback]::ClipBelongsToRig($rigClipPd, 'chara_pc') -and -not [DqixPlayerStage2Playback]::ClipBelongsToRig($null, 'chara_pd') -and -not [DqixPlayerStage2Playback]::ClipBelongsToRig($rigClipPd, ''))
    Assert 'Stage 2 playback clock reanchors after a rig or clip switch even when the timer is already on' ([DqixPlayerStage2Playback]::NeedsClockReanchor($true, $false, $true, $true) -and [DqixPlayerStage2Playback]::NeedsClockReanchor($false, $true, $true, $true) -and [DqixPlayerStage2Playback]::NeedsClockReanchor($false, $false, $true, $true) -and -not [DqixPlayerStage2Playback]::NeedsClockReanchor($true, $true, $true, $true) -and -not [DqixPlayerStage2Playback]::NeedsClockReanchor($true, $false, $false, $true) -and -not [DqixPlayerStage2Playback]::NeedsClockReanchor($true, $false, $true, $false))

    $s2Panel = [DqixPlayerStage0Panel]::new()
    try {
        $clipCtl = $s2Panel.Controls.Find('Stage0Clip', $true)
        $playCtl = $s2Panel.Controls.Find('Stage0PlayPause', $true)
        $smoothCtl = $s2Panel.Controls.Find('Stage0SmoothMotion', $true)
        $speedCtl = $s2Panel.Controls.Find('Stage0Speed', $true)
        Assert 'Stage 2 panel exposes clip picker, play/pause, smooth motion and speed controls' ($clipCtl.Count -eq 1 -and $playCtl.Count -eq 1 -and $smoothCtl.Count -eq 1 -and $speedCtl.Count -eq 1 -and $s2Panel.SmoothMotionEnabled -and (Near $s2Panel.PlaybackSpeed 1.0))
        Assert 'Stage 2 speed control offers the model viewer multipliers 0.5x through 8x' ($speedCtl[0].Items.Count -eq 5 -and $speedCtl[0].Items[0].ToString() -eq '0.5x' -and $speedCtl[0].Items[4].ToString() -eq '8x')
    }
    finally { $s2Panel.Dispose() }
    $layoutForm = [Windows.Forms.Form]::new()
    $layoutForm.ShowInTaskbar = $false
    $layoutForm.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $layoutForm.Location = [Drawing.Point]::new(-20000, -20000)
    $layoutForm.ClientSize = [Drawing.Size]::new(1350, 850)
    $layoutPanel = [DqixPlayerStage0Panel]::new()
    $layoutForm.Controls.Add($layoutPanel)
    try {
        $baseFont = $layoutPanel.Font
        $layoutPanel.Font = [Drawing.Font]::new($baseFont.FontFamily, [single]($baseFont.Size * 1.5), $baseFont.Style)
        $layoutForm.Show(); [Windows.Forms.Application]::DoEvents()
        $statusCtl = $layoutPanel.Controls.Find('Stage0Status', $true)[0]
        $holderCtl = $layoutPanel.Controls.Find('Stage0StatusHolder', $true)[0]
        $rigCtl = $layoutPanel.Controls.Find('Stage0Rig', $true)[0]
        $toolsRow = $rigCtl.Parent
        $statusCtl.Text = ('Long preview status ' * 90)
        [Windows.Forms.Application]::DoEvents(); $layoutPanel.PerformLayout(); [Windows.Forms.Application]::DoEvents()
        $holderTopInPanel = $holderCtl.Top + $holderCtl.Parent.Top
        $toolsBottomInPanel = $toolsRow.Bottom + $toolsRow.Parent.Top
        Assert 'At 1350x850 with 1.5x font the status sits below the Rig/Sword/Hat row in its own bounded holder' ($holderCtl.Height -ge 100 -and $holderTopInPanel -ge $toolsBottomInPanel -and $holderCtl.Bottom + $holderCtl.Parent.Top -le $layoutPanel.ClientSize.Height + 1 -and $statusCtl.Parent -eq $holderCtl)
        Assert 'The long status wraps inside the holder and scrolls instead of overlapping the controls' ($holderCtl.AutoScroll -and $statusCtl.Right -le $holderCtl.ClientSize.Width + 1 -and $statusCtl.Top -ge 0)
    }
    finally { $layoutForm.Close(); $layoutForm.Dispose(); $layoutPanel.Dispose() }

    Write-Host ("PASS: {0} Stage 0/1/2 assembly checks (ROM-free synthetic fixtures)" -f $checks)
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
