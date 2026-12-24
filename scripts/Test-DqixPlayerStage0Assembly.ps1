<#
.SYNOPSIS
ROM-free contract checks for Stage 0 of the assembled player viewer.

Covers the wpnpos.bin parser, native-bone rig reader, hand/back attachment rules,
rest-pose composition, exact d_<->p_ member pairing, the blank-background render
overload, declared co-located texture binding, manifest path fallback, and the
Stage 0 panel controls. All fixtures are synthetic; no ROM, workspace, or
converter output is required.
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
    Assert 'chara_pd Stage 0 set uses b090/p090/a090/w024' ($setPd.BodyMember -eq 'd_b090.nsbmd' -and $setPd.LegwearMember -eq 'd_p090.nsbmd' -and $setPd.ArmsMember -eq 'd_a090.nsbmd' -and $setPd.WeaponMember -eq 'd_w024.nsbmd')
    Assert 'chara_pc Stage 0 set uses b090/p090/w024 with no arms model' ($setPc.BodyMember -eq 'p_b090.nsbmd' -and $setPc.LegwearMember -eq 'p_p090.nsbmd' -and $setPc.ArmsMember -eq '' -and $setPc.WeaponMember -eq 'p_w024.nsbmd')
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
        Assert 'panel weapon switch offers In hand and On back' ($null -ne $weaponBox -and $weaponBox.Items.Count -eq 2 -and [string]$weaponBox.Items[0] -eq 'In hand' -and [string]$weaponBox.Items[1] -eq 'On back')
        Assert 'panel canvas, status and camera controls exist' ($panel.Controls.Find('Stage0Canvas', $true).Count -eq 1 -and $panel.Controls.Find('Stage0Status', $true).Count -eq 1 -and $panel.Controls.Find('Stage0CameraState', $true).Count -eq 1 -and $panel.Controls.Find('Stage0Render', $true).Count -eq 1)
        $empty = New-Object 'System.Collections.Generic.List[string]'
        $configured = $panel.Configure($empty, (Join-Path $temp 'missing-wpnpos.bin'))
        Assert 'panel fails closed with a reason when evidence is absent' (!$configured -and !$panel.Configured -and $panel.Stage0StatusText -match 'not available')
        Assert 'unconfigured panel render is rejected' (!$panel.RenderStage0())
    } finally {
        $panel.Dispose(); $panel.Dispose()
    }
    $browser = [DqixPlayerPreviewBrowser]::new()
    try {
        $stage0 = [DqixPlayerStage0Panel]::new()
        $browser.SetStage0Panel($stage0)
        Assert 'browser hosts the Stage 0 panel in Stage0Host' ($browser.Controls.Find('Stage0Host', $true).Count -eq 1 -and $browser.Controls.Find('Stage0Host', $true)[0].Controls.Count -eq 1)
        $browser.SetStage0Panel($null)
        Assert 'browser removes the Stage 0 panel cleanly' ($browser.Controls.Find('Stage0Host', $true)[0].Controls.Count -eq 0)
        $stage0.Dispose()
    } finally { $browser.Dispose(); $browser.Dispose() }

    Write-Host ("PASS: {0} Stage 0 assembly checks (ROM-free synthetic fixtures)" -f $checks)
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
