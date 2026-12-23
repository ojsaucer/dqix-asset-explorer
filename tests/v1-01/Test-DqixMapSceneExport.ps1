<#
.SYNOPSIS
Exports assembled map scenes (glTF 2.0 + textures + collision + missing markers) and checks them against the scene report.
.DESCRIPTION
Real-checkpoint test. Needs a prepared workspace with the unpacked map tree and the pinned apicula
converter (passed through -Workspace or DQIX_WORKSPACE). It receives C01M14 (town), F02 (interior
with a converter model whose optional normals are non-finite), D13M02 (missing model member
plus a textureless flat-colour model), Z05M01 (18 BMDJ scripts whose local placement keys
repeat per script), and H05/X01M05 (palette-less direct-colour format 7 scene textures), checks the glTF hierarchy and
local transforms against the encoded placement values, checks textures/materials resolve, checks
collision nodes are placed by the hierarchy, checks explicit missing markers, checks the improved
OBJ bundle (MTL + textures + placed collision), and checks source archive hashes are unchanged.
#>
[CmdletBinding()]
param([string]$Workspace, [string]$OutputDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
$given = @(@($Workspace, $env:DQIX_WORKSPACE, $env:DQIX_VIEWER_WORKSPACE) | Where-Object { $_ })
if ($given.Count -eq 0) {
    Write-Host 'NOT RUN: Test-DqixMapSceneExport needs a prepared workspace with the unpacked map tree.'
    Write-Host 'Pass -Workspace, or set DQIX_WORKSPACE to one.'
    exit 2
}
. (Join-Path $PSScriptRoot '..\..\scripts\Initialize-DqixSymbolsHelpers.ps1')
$token = [Threading.CancellationToken]::None
$checks = 0
function Assert([string]$Name, [bool]$Passed) {
    if (!$Passed) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host ("PASS: " + $Name)
}
function Near([double]$Left, [double]$Right, [double]$Tolerance = 0.001) { return [Math]::Abs($Left - $Right) -le $Tolerance }
function NodeByExtras($Gltf, [string]$Kind, [int]$Key) {
    foreach ($n in @($Gltf.nodes)) {
        if ($null -eq $n.extras) { continue }
        $k = $n.extras.PSObject.Properties['kind']; if ($null -eq $k -or $k.Value -cne $Kind) { continue }
        $keyProp = $n.extras.PSObject.Properties['key']
        if ($null -ne $keyProp -and [int]$keyProp.Value -eq $Key) { return $n }
    }
    return $null
}
function ChildNode($Gltf, $Node, [string]$Name) {
    foreach ($i in @($Node.children)) { if ($Gltf.nodes[[int]$i].name -ceq $Name) { return $Gltf.nodes[[int]$i] } }
    return $null
}
function ReadAccessorMinMax($Gltf, [int]$Accessor, [byte[]]$Bin) {
    $a = $Gltf.accessors[$Accessor]; $v = $Gltf.bufferViews[[int]$a.bufferView]
    $offset = [int]$v.byteOffset; $count = [int]$a.count
    $minX = [double]::MaxValue; $minY = [double]::MaxValue; $minZ = [double]::MaxValue
    $maxX = [double]::MinValue; $maxY = [double]::MinValue; $maxZ = [double]::MinValue
    for ($i = 0; $i -lt $count; $i++) {
        $o = $offset + $i * 12
        $x = [BitConverter]::ToSingle($Bin, $o); $y = [BitConverter]::ToSingle($Bin, $o + 4); $z = [BitConverter]::ToSingle($Bin, $o + 8)
        if ([double]::IsNaN($x) -or [double]::IsInfinity($x) -or [double]::IsNaN($y) -or [double]::IsInfinity($y) -or [double]::IsNaN($z) -or [double]::IsInfinity($z)) { throw 'non-finite vertex in glTF accessor' }
        if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
        if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
        if ($z -lt $minZ) { $minZ = $z }; if ($z -gt $maxZ) { $maxZ = $z }
    }
    return [pscustomobject]@{ MinX = $minX; MinY = $minY; MinZ = $minZ; MaxX = $maxX; MaxY = $maxY; MaxZ = $maxZ }
}
function Get-GltfHierarchyProblems($Gltf) {
    $problems = New-Object System.Collections.Generic.List[string]
    $nodes = @($Gltf.nodes); $parent = @{}
    for ($i = 0; $i -lt $nodes.Count; $i++) {
        $cp = $nodes[$i].PSObject.Properties['children']
        if ($null -eq $cp -or $null -eq $cp.Value) { continue }
        $seen = @{}
        foreach ($cValue in @($cp.Value)) {
            $c = [int]$cValue
            if ($c -lt 0 -or $c -ge $nodes.Count) { $problems.Add("node $i bad child $c"); continue }
            if ($seen.ContainsKey($c)) { $problems.Add("node $i duplicate child $c") }
            $seen[$c] = $true
            if ($parent.ContainsKey($c)) { $problems.Add("child $c parented by " + $parent[$c] + " and $i") } else { $parent[$c] = $i }
            if ($c -eq $i) { $problems.Add("node $i is its own child") }
        }
    }
    $roots = @($Gltf.scenes[[int]$Gltf.scene].nodes)
    if ($roots.Count -ne 1) { $problems.Add("scene roots " + $roots.Count) }
    $reach = @{}; $stack = New-Object System.Collections.Generic.List[int]
    foreach ($r in $roots) { $stack.Add([int]$r) }
    while ($stack.Count -gt 0) {
        $n = $stack[$stack.Count - 1]; $stack.RemoveAt($stack.Count - 1)
        if ($reach.ContainsKey($n)) { $problems.Add("cycle or repeat at node $n"); continue }
        $reach[$n] = $true
        $cp = $nodes[$n].PSObject.Properties['children']
        if ($null -ne $cp -and $null -ne $cp.Value) { foreach ($c in @($cp.Value)) { $stack.Add([int]$c) } }
    }
    if ($reach.Count -ne $nodes.Count) { $problems.Add("reachable " + $reach.Count + "/" + $nodes.Count) }
    return @($problems)
}
function Parse-ObjObjects([string]$Path) {
    $objects = @{}; $current = $null; $vertices = New-Object System.Collections.Generic.List[object]
    foreach ($line in [IO.File]::ReadLines($Path)) {
        if ($line.StartsWith('o ')) {
            $current = $line.Substring(2).Trim()
            if (!$objects.ContainsKey($current)) { $objects[$current] = New-Object System.Collections.Generic.List[int] }
        } elseif ($line.StartsWith('v ')) {
            $p = $line.Substring(2).Split(' ')
            $vertices.Add(@([double]::Parse($p[0], [Globalization.CultureInfo]::InvariantCulture), [double]::Parse($p[1], [Globalization.CultureInfo]::InvariantCulture), [double]::Parse($p[2], [Globalization.CultureInfo]::InvariantCulture)))
        } elseif ($line.StartsWith('f ') -and $null -ne $current) {
            $parts = $line.Substring(2).Split(' ')
            foreach ($part in $parts) {
                $idx = [int]($part.Split('/')[0]) - 1
                $objects[$current].Add($idx)
            }
        }
    }
    return [pscustomobject]@{ Vertices = $vertices; Objects = $objects }
}

$mapWorkspace = $null; $MapTree = $null
foreach ($candidate in $given) {
    $full = [IO.Path]::GetFullPath([string]$candidate)
    if (!(Test-Path -LiteralPath $full)) { continue }
    try { $MapTree = [DqixAreaScenes]::MapFolder($full); $mapWorkspace = $full; break } catch { }
}
if (!$MapTree) { Write-Host 'NOT RUN: no unpacked map tree was found in the given workspace.'; exit 2 }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $env:TEMP ('dqix-mapscene-' + [Guid]::NewGuid().ToString('N')) }
$outRoot = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $outRoot) { throw 'Use a fresh test output directory.' }
[void][IO.Directory]::CreateDirectory($outRoot)
$scratch = Join-Path $mapWorkspace ('Staging\area-scene-test-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$options = [DqixModelOptions]::new()
$options.Workspace = $mapWorkspace; $options.CodeDirectory = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$options.CacheDirectory = Join-Path $scratch 'cache'
$repo = $options.CodeDirectory
foreach ($name in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) {
    $options.HelperHashes.Add($name, (Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $repo $name) -PathType Leaf) { Join-Path $repo $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $repo ('src\DqixDesktop\' + $name) } ) }))).Hash)
}
$protected = @{}
foreach ($area in @('C01M14', 'F02', 'D13M02', 'Z05M01', 'H05', 'X01M05')) {
    foreach ($ext in @('amdj', 'ambl')) {
        $path = Join-Path $MapTree ($area + '.' + $ext)
        $protected[$path] = (Get-FileHash -LiteralPath $path).Hash
    }
}
try {
    # --- C01M14: town with props, textures, placed collision, packages ---
    $dest = Join-Path $outRoot 'C01M14'
    $r = [DqixMapGeometryExport]::ExportScene($options, 'C01M14', $dest, $token, $true)
    $gltfPath = Join-Path $dest 'C01M14.gltf'; $binPath = Join-Path $dest 'C01M14.bin'; $reportPath = Join-Path $dest 'C01M14.scene.json'
    foreach ($p in @($gltfPath, $binPath, $reportPath)) { Assert ("C01M14 writes " + [IO.Path]::GetFileName($p)) (Test-Path -LiteralPath $p -PathType Leaf) }
    Assert 'C01M14 images folder exists' (Test-Path -LiteralPath (Join-Path $dest 'images') -PathType Container)
    $gltf = Get-Content -LiteralPath $gltfPath -Raw | ConvertFrom-Json
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    $bin = [IO.File]::ReadAllBytes($binPath)
    Assert 'C01M14 scene report kind and schema' ($report.Kind -ceq 'dqix-map-scene-1' -and [int]$report.SchemaVersion -eq 1 -and $report.MapId -ceq 'C01M14')
    Assert 'C01M14 glTF asset is 2.0' ($gltf.asset.version -ceq '2.0' -and @($gltf.scenes).Count -eq 1)
    Assert 'C01M14 glTF buffer byte length matches file' ([int]$gltf.buffers[0].byteLength -eq $bin.Length -and $gltf.buffers[0].uri -ceq 'C01M14.bin')
    Assert 'C01M14 report counts match glTF arrays' ([int]$report.Counts.Nodes -eq @($gltf.nodes).Count -and [int]$report.Counts.Meshes -eq @($gltf.meshes).Count -and [int]$report.Counts.Materials -eq @($gltf.materials).Count -and [int]$report.Counts.Images -eq @($gltf.images).Count)
    $root = $gltf.nodes[0]
    Assert 'C01M14 root node is area_C01M14' ($root.name -ceq 'area_C01M14' -and @($gltf.scenes[0].nodes)[0] -eq 0)
    $group = ChildNode $gltf $root 'group_C01M1400'
    Assert 'C01M14 BMBL group C01M1400 preserved' ($null -ne $group)
    Assert 'C01M14 all 27 placement nodes exist' (@($gltf.nodes | Where-Object { $null -ne $_.extras -and $_.extras.PSObject.Properties['kind'] -and $_.extras.kind -ceq 'placement' }).Count -eq 27 -and [int]$report.Counts.Placements -eq 27)
    # p7 prop placement is a root placement under the group; p8 collision placement is its child at local origin.
    $p7 = NodeByExtras $gltf 'placement' 7
    $p8 = NodeByExtras $gltf 'placement' 8
    Assert 'C01M14 placement p7 is C01M14D1 under group' ($null -ne $p7 -and $p7.name -ceq 'p7_C01M14D1' -and $null -ne (ChildNode $gltf $group $p7.name))
    Assert 'C01M14 placement p7 translation equals encoded BMDJ position' (@($p7.translation).Count -eq 3 -and (Near $p7.translation[0] -0.8115234375) -and (Near $p7.translation[1] 0.0998535156) -and (Near $p7.translation[2] -10.4499511719))
    Assert 'C01M14 collision instance p8 is child of its prop p7' ($null -ne $p8 -and $p8.name -ceq 'p8_C01A14D1' -and $null -ne (ChildNode $gltf $p7 $p8.name) -and $null -eq $p8.PSObject.Properties['translation'])
    Assert 'C01M14 prop and collision nodes reference named meshes' ($null -ne $p7.mesh -and $null -ne $p8.mesh -and $gltf.meshes[[int]$p7.mesh].name -ceq 'model_C01M14D1' -and $gltf.meshes[[int]$p8.mesh].name -ceq 'collision_C01A14D1.col2')
    Assert 'C01M14 model part/vertex/triangle counts match the decoded environment' ([int]$report.Counts.ModelParts -eq 146 -and [int]$report.Counts.ModelVertices -eq 90010 -and [int]$report.Counts.ModelTriangles -eq 2377 -and [int]$report.Counts.Instances -eq 18)
    # Collision placed by hierarchy: terrain plus eight prop boxes.
    Assert 'C01M14 reports 9 collision nodes and 512 triangles' ([int]$report.Counts.CollisionNodes -eq 9 -and [int]$report.Counts.CollisionTriangles -eq 512 -and [int]$report.Counts.CollisionMembers -eq 9 -and @($report.Collisions).Count -eq 9)
    $collInfo = @($report.Collisions | Where-Object { $_.Resource -ceq 'C01A14D1' })[0]
    Assert 'C01M14 collision C01A14D1 is placed by direct 0x6F key 8' ($null -ne $collInfo -and [int]$collInfo.PlacementKey -eq 8 -and [bool]$collInfo.DirectPlacement -and !$collInfo.Unplaced)
    Assert 'C01M14 collision C01A14D1 world origin equals prop placement' ((Near $collInfo.WorldOrigin[0] -0.8115234375) -and (Near $collInfo.WorldOrigin[1] 0.0998535156) -and (Near $collInfo.WorldOrigin[2] -10.4499511719))
    $collAccessor = [int]$gltf.meshes[[int]$p8.mesh].primitives[0].attributes.POSITION
    $collBounds = ReadAccessorMinMax $gltf $collAccessor $bin
    Assert 'C01M14 collision mesh stays local model space (0..0.875 x, 0..1.882 y)' ((Near $collBounds.MinX 0) -and (Near $collBounds.MaxX 0.875) -and (Near $collBounds.MinY 0) -and (Near $collBounds.MaxY 1.882))
    Assert 'C01M14 placed collision bounds cover terrain and props' ((Near ([double]$report.Bounds.Collision.MinX) -20.1377 0.002) -and (Near ([double]$report.Bounds.Collision.MaxY) 3.5488 0.002) -and (Near ([double]$report.Bounds.Collision.MinZ) -30.4688 0.002) -and (Near ([double]$report.Bounds.Collision.MaxX) 17.207 0.002))
    Assert 'C01M14 model bounds match the placed scene' ((Near ([double]$report.Bounds.Model.MinX) -17.3613 0.002) -and (Near ([double]$report.Bounds.Model.MaxX) 17.3613 0.002) -and (Near ([double]$report.Bounds.Model.MinZ) -30.2227 0.002) -and (Near ([double]$report.Bounds.Model.MaxY) 2.499 0.002))
    # Textures and materials resolve, with donor provenance limited to the verified zone chain.
    $imageUris = @($gltf.images | ForEach-Object { $_.uri })
    Assert 'C01M14 writes every referenced image file' ($imageUris.Count -eq 77 -and @($imageUris | Where-Object { !(Test-Path -LiteralPath (Join-Path $dest $_) -PathType Leaf) }).Count -eq 0)
    $png = [IO.File]::ReadAllBytes((Join-Path $dest $imageUris[0]))
    Assert 'C01M14 images are PNG files' ($png.Length -gt 8 -and $png[0] -eq 0x89 -and $png[1] -eq 0x50 -and $png[2] -eq 0x4E -and $png[3] -eq 0x47)
    Assert 'C01M14 every primitive names a valid material and valid accessors' (@($gltf.meshes | ForEach-Object { $_.primitives } | Where-Object { [int]$_.material -lt 0 -or [int]$_.material -ge @($gltf.materials).Count -or [int]$_.indices -ge @($gltf.accessors).Count -or [int]$_.attributes.POSITION -ge @($gltf.accessors).Count }).Count -eq 0)
    $texturedCount = 0; $materialsOk = $true
    foreach ($m in @($gltf.materials)) {
        $pbr = $m.pbrMetallicRoughness
        if ($null -eq $pbr) { $materialsOk = $false; continue }
        $bc = $pbr.PSObject.Properties['baseColorTexture']
        if ($null -eq $bc) { continue }
        $texturedCount++
        $ti = [int]$bc.Value.index
        if ($ti -lt 0 -or $ti -ge @($gltf.textures).Count) { $materialsOk = $false; continue }
        $tex = @($gltf.textures)[$ti]
        if ([int]$tex.source -ge @($gltf.images).Count -or [int]$tex.sampler -ge @($gltf.samplers).Count) { $materialsOk = $false }
    }
    Assert 'C01M14 textured materials reference valid texture/image/sampler' ($materialsOk -and $texturedCount -gt 0)
    $sourcesOk = $true
    foreach ($ts in @($report.TextureSources)) {
        if ($ts.TextureSource -notmatch '^(model TEX0|area chain C01M14T[0-9]+)$' -or $ts.PaletteSource -notmatch '^(model TEX0|area chain C01M14T[0-9]+)$') { $sourcesOk = $false }
    }
    Assert 'C01M14 texture provenance only uses the zone-chain donor order' ($sourcesOk -and @($report.TextureSources).Count -gt 0)
    # Missing components are explicit and named.
    Assert 'C01M14 names its two BCFG package-state limitations' (@($report.Missing).Count -eq 2 -and @($report.Missing | Where-Object { $_.Kind -ceq 'package-state' -and ($_.Name -ceq 'C01M14G1' -or $_.Name -ceq 'C01M14G2') }).Count -eq 2 -and [int]$report.Counts.MissingMarkers -eq 0)
    # Source archive hashes and second-export refusal.
    Assert 'C01M14 report archive hashes equal the source files' ($report.SourceArchives[0].SHA256 -ieq $protected[(Join-Path $MapTree 'C01M14.ambl')] -and $report.SourceArchives[1].SHA256 -ieq $protected[(Join-Path $MapTree 'C01M14.amdj')])
    $second = $false; $secondMessage = ''
    try { [DqixMapGeometryExport]::ExportScene($options, 'C01M14', $dest, $token, $true) | Out-Null } catch { $second = $true; $secondMessage = $_.Exception.Message }
    Assert 'C01M14 second scene export into the same folder is refused' ($second -and $secondMessage -match 'already holds')

    # --- Improved OBJ export: MTL + textures, placed collision OBJ ---
    $objDest = Join-Path $outRoot 'C01M14-obj'
    $ro = [DqixMapGeometryExport]::Export($options, 'C01M14', $objDest, $token, $true)
    $objText = [IO.File]::ReadAllText((Join-Path $objDest 'C01M14.model.obj'))
    $mtlPath = Join-Path $objDest 'C01M14.model.mtl'; $mtlText = [IO.File]::ReadAllText($mtlPath)
    Assert 'OBJ model references an MTL and materials' ($objText -match '(?m)^mtllib C01M14\.model\.mtl' -and $objText -match '(?m)^usemtl ' -and $mtlText -match '(?m)^newmtl ' -and $mtlText -match '(?m)^map_Kd images/' -and (Test-Path -LiteralPath (Join-Path $objDest 'images') -PathType Container))
    $mapReport = Get-Content -LiteralPath (Join-Path $objDest 'C01M14.map.json') -Raw | ConvertFrom-Json
    Assert 'OBJ report still matches file counts with materials' ([int]$mapReport.Model.Vertices -eq 90010 -and [int]$mapReport.Model.Triangles -eq 2377 -and [int]$mapReport.Model.Parts -eq 146 -and [int]$mapReport.Model.Images -eq 77 -and $mapReport.Model.MaterialFile -ceq 'C01M14.model.mtl')
    $collObj = Parse-ObjObjects (Join-Path $objDest 'C01M14.collision.obj')
    $propColl = $collObj.Objects['C01A14D1_p8']
    Assert 'OBJ collision C01A14D1 is transformed into prop world space' ($null -ne $propColl -and $propColl.Count -eq 12)
    $minX = [double]::MaxValue; $maxX = [double]::MinValue; $minY = [double]::MaxValue; $maxY = [double]::MinValue; $minZ = [double]::MaxValue; $maxZ = [double]::MinValue
    foreach ($vi in $propColl) {
        $v = $collObj.Vertices[$vi]
        if ($v[0] -lt $minX) { $minX = $v[0] }; if ($v[0] -gt $maxX) { $maxX = $v[0] }
        if ($v[1] -lt $minY) { $minY = $v[1] }; if ($v[1] -gt $maxY) { $maxY = $v[1] }
        if ($v[2] -lt $minZ) { $minZ = $v[2] }; if ($v[2] -gt $maxZ) { $maxZ = $v[2] }
    }
    Assert 'OBJ collision box sits at the C01M14D1 prop position' ((Near $minX -0.8115234375) -and (Near $maxX (-0.8115234375 + 0.875)) -and (Near $minY 0.0998535156) -and (Near $maxY (0.0998535156 + 1.882)) -and (Near $minZ -10.4499511719) -and (Near $maxZ -10.4499511719))
    Assert 'OBJ collision report bounds are placed-world bounds' ((Near ([double]$mapReport.Collision.Bounds.MinX) -20.1377 0.002) -and (Near ([double]$mapReport.Collision.Bounds.MaxY) 3.5488 0.002))

    # --- F02: interior whose converter model has non-finite optional normals ---
    $destF = Join-Path $outRoot 'F02'
    $rf = [DqixMapGeometryExport]::ExportScene($options, 'F02', $destF, $token, $true)
    $gltfF = Get-Content -LiteralPath (Join-Path $destF 'F02.gltf') -Raw | ConvertFrom-Json
    $reportF = Get-Content -LiteralPath (Join-Path $destF 'F02.scene.json') -Raw | ConvertFrom-Json
    $p14F = NodeByExtras $gltfF 'placement' 14
    Assert 'F02 exports F02M0300 geometry after dropping non-finite optional normals' ($null -ne $p14F -and $p14F.name -ceq 'p14_F02M0300' -and $null -ne $p14F.PSObject.Properties['mesh'] -and $gltfF.meshes[[int]$p14F.mesh].name -ceq 'model_F02M0300' -and @($gltfF.meshes[[int]$p14F.mesh].primitives).Count -eq 8 -and [int]$reportF.Counts.MissingComponents -eq 0 -and [int]$reportF.Counts.MissingMarkers -eq 0 -and @($reportF.Missing).Count -eq 0)
    Assert 'F02 model counts include F02M0300 and collision is placed' ([int]$reportF.Counts.Nodes -eq 31 -and [int]$reportF.Counts.Meshes -eq 28 -and [int]$reportF.Counts.Materials -eq 305 -and [int]$reportF.Counts.Images -eq 46 -and [int]$reportF.Counts.ModelParts -eq 304 -and [int]$reportF.Counts.ModelVertices -eq 133670 -and [int]$reportF.Counts.ModelTriangles -eq 5096 -and [int]$reportF.Counts.CollisionNodes -eq 1 -and [int]$reportF.Counts.CollisionTriangles -eq 850)
    Assert 'F02 texture provenance only uses area chain F02M00T1 or own TEX0' (@($reportF.TextureSources | Where-Object { $_.TextureSource -notmatch '^(model TEX0|area chain F02M00T1)$' -or $_.PaletteSource -notmatch '^(model TEX0|area chain F02M00T1)$' }).Count -eq 0)

    # --- D13M02: missing model member + textureless flat-colour model + packages ---
    $destD = Join-Path $outRoot 'D13M02'
    $rd = [DqixMapGeometryExport]::ExportScene($options, 'D13M02', $destD, $token, $true)
    $gltfD = Get-Content -LiteralPath (Join-Path $destD 'D13M02.gltf') -Raw | ConvertFrom-Json
    $reportD = Get-Content -LiteralPath (Join-Path $destD 'D13M02.scene.json') -Raw | ConvertFrom-Json
    $missingModel = @($reportD.Missing | Where-Object { $_.Kind -ceq 'missing-model' -and $_.Name -ceq 'D13M0203' })
    $missingGeo = @($reportD.Missing | Where-Object { $_.Kind -ceq 'missing-geometry' -and $_.Name -ceq 'D13M0202' })
    $markerModel = @($gltfD.nodes | Where-Object { $_.name -ceq 'MISSING_missing-model_D13M0203_p15' })
    $markerGeo = @($gltfD.nodes | Where-Object { $_.name -ceq 'MISSING_missing-geometry_D13M0202_p14' })
    $p14 = NodeByExtras $gltfD 'placement' 14
    $p15 = NodeByExtras $gltfD 'placement' 15
    Assert 'D13M02 names missing model with one marker and no missing geometry' ($missingModel.Count -eq 1 -and $missingGeo.Count -eq 0 -and $markerModel.Count -eq 1 -and $markerGeo.Count -eq 0 -and [int]$reportD.Counts.MissingMarkers -eq 1)
    Assert 'D13M02 textureless flat-colour model D13M0202 exports its geometry' ($null -ne $p14 -and $p14.name -ceq 'p14_D13M0202' -and $null -ne $p14.PSObject.Properties['mesh'] -and $gltfD.meshes[[int]$p14.mesh].name -ceq 'model_D13M0202' -and @($gltfD.meshes[[int]$p14.mesh].primitives).Count -eq 3)
    $flatMat = $gltfD.materials[[int]$gltfD.meshes[[int]$p14.mesh].primitives[0].material]
    Assert 'D13M0202 textureless material uses its native flat colour, not a missing marker' ($null -eq $flatMat.pbrMetallicRoughness.PSObject.Properties['baseColorTexture'] -and (Near $flatMat.pbrMetallicRoughness.baseColorFactor[0] 0.709804 0.0001) -and (Near $flatMat.pbrMetallicRoughness.baseColorFactor[1] 0.709804 0.0001) -and (Near $flatMat.pbrMetallicRoughness.baseColorFactor[2] 0.709804 0.0001))
    Assert 'D13M02 model counts include the flat-colour model' ([int]$reportD.Counts.ModelParts -eq 54 -and [int]$reportD.Counts.ModelVertices -eq 74525 -and [int]$reportD.Counts.ModelTriangles -eq 1397 -and [int]$reportD.Counts.Nodes -eq 23 -and [int]$reportD.Counts.Meshes -eq 18 -and [int]$reportD.Counts.Materials -eq 56 -and [int]$reportD.Counts.Images -eq 41)
    Assert 'D13M02 missing-model placement stays as an empty node, not a guessed mesh' ($null -ne $p15 -and $p15.name -ceq 'p15_D13M0203' -and $null -eq $p15.PSObject.Properties['mesh'] -and @($reportD.Missing | Where-Object { $_.Kind -ceq 'package-state' -and !$_.Marker }).Count -eq 4)
    Assert 'D13M02 collision is placed by direct 0x6F keys' ([int]$reportD.Counts.CollisionNodes -eq 4 -and [int]$reportD.Counts.CollisionTriangles -eq 257 -and @($reportD.Collisions | Where-Object { !$_.DirectPlacement -or $_.Unplaced }).Count -eq 0)

    # --- Z05M01: 18 BMDJ scripts share local placement keys 0 and 1 ---
    $destZ = Join-Path $outRoot 'Z05M01'
    $rz = [DqixMapGeometryExport]::ExportScene($options, 'Z05M01', $destZ, $token, $true)
    $gltfZ = Get-Content -LiteralPath (Join-Path $destZ 'Z05M01.gltf') -Raw | ConvertFrom-Json
    $reportZ = Get-Content -LiteralPath (Join-Path $destZ 'Z05M01.scene.json') -Raw | ConvertFrom-Json
    $zProblems = @(Get-GltfHierarchyProblems $gltfZ)
    Assert 'Z05M01 glTF hierarchy has one parent per child, no duplicates or cycles' ($zProblems.Count -eq 0 -and $gltfZ.nodes[0].name -ceq 'area_Z05M01' -and @($gltfZ.scenes[0].nodes)[0] -eq 0)
    Assert 'Z05M01 scene counts separate 18 model meshes and 15 collision meshes' ([int]$reportZ.Counts.Nodes -eq 53 -and [int]$reportZ.Counts.Meshes -eq 33 -and [int]$reportZ.Counts.Materials -eq 67 -and [int]$reportZ.Counts.Images -eq 16 -and [int]$reportZ.Counts.ModelParts -eq 66 -and [int]$reportZ.Counts.ModelVertices -eq 7709 -and [int]$reportZ.Counts.ModelTriangles -eq 1018 -and [int]$reportZ.Counts.CollisionNodes -eq 15 -and [int]$reportZ.Counts.CollisionTriangles -eq 252 -and [int]$reportZ.Counts.Nodes -eq @($gltfZ.nodes).Count -and [int]$reportZ.Counts.Meshes -eq @($gltfZ.meshes).Count)
    $modelNodesZ = @($gltfZ.nodes | Where-Object { $null -ne $_.extras -and $_.extras.PSObject.Properties['kind'] -and $_.extras.kind -ceq 'placement' -and $_.extras.resourceName.Length -ge 4 -and $_.extras.resourceName[3] -ne 'A' })
    $collNodesZ = @($gltfZ.nodes | Where-Object { $null -ne $_.extras -and $_.extras.PSObject.Properties['kind'] -and $_.extras.kind -ceq 'placement' -and $_.extras.resourceName.Length -ge 4 -and $_.extras.resourceName[3] -eq 'A' })
    $modelMeshesOk = @($modelNodesZ | Where-Object { $null -eq $_.mesh -or $gltfZ.meshes[[int]$_.mesh].name -cne ('model_' + $_.extras.resourceName) }).Count -eq 0
    $collMeshesOk = @($collNodesZ | Where-Object { $null -eq $_.mesh -or $gltfZ.meshes[[int]$_.mesh].name -cne ('collision_' + $_.extras.resourceName + '.col2') }).Count -eq 0
    Assert 'Z05M01 every script keeps its own model and collision placement mesh' ($modelNodesZ.Count -eq 18 -and $collNodesZ.Count -eq 15 -and $modelMeshesOk -and $collMeshesOk)
    $zNodes = @($gltfZ.nodes)
    $p0First = @($zNodes | Where-Object { $_.name -ceq 'p0_Z05MD01A' })[0]
    $p1First = @($zNodes | Where-Object { $_.name -ceq 'p1_Z05AD01A' })[0]
    $p0Last = @($zNodes | Where-Object { $_.name -ceq 'p0_Z05MW04A' })[0]
    $p1Last = @($zNodes | Where-Object { $_.name -ceq 'p1_Z05AW04A' })[0]
    $p1FirstIndex = [array]::IndexOf($zNodes, $p1First); $p1LastIndex = [array]::IndexOf($zNodes, $p1Last)
    $p1FirstParent = @($zNodes | Where-Object { $cp = $_.PSObject.Properties['children']; $null -ne $cp -and $null -ne $cp.Value -and @($cp.Value) -contains $p1FirstIndex })
    $p1LastParent = @($zNodes | Where-Object { $cp = $_.PSObject.Properties['children']; $null -ne $cp -and $null -ne $cp.Value -and @($cp.Value) -contains $p1LastIndex })
    $p0WithChildren = @($modelNodesZ | Where-Object { $cp = $_.PSObject.Properties['children']; $null -ne $cp -and $null -ne $cp.Value -and @($cp.Value).Count -gt 0 })
    $collNoChildren = @($collNodesZ | Where-Object { $cp = $_.PSObject.Properties['children']; $null -ne $cp -and $null -ne $cp.Value -and @($cp.Value).Count -gt 0 }).Count -eq 0
    $p0FirstChildren = @($p0First.children); $p0LastChildren = @($p0Last.children)
    Assert 'Z05M01 parent key 0 resolves inside its own script group' ($null -ne $p0First -and $null -ne $p1First -and $null -ne $p0Last -and $null -ne $p1Last -and $p0FirstChildren.Count -eq 1 -and $p0FirstChildren[0] -eq $p1FirstIndex -and $p0LastChildren.Count -eq 1 -and $p0LastChildren[0] -eq $p1LastIndex -and $p1FirstParent.Count -eq 1 -and $p1FirstParent[0].name -ceq 'p0_Z05MD01A' -and $p1LastParent.Count -eq 1 -and $p1LastParent[0].name -ceq 'p0_Z05MW04A' -and $p0WithChildren.Count -eq 15 -and $collNoChildren)
    $zCross = @($reportZ.TextureSources | Where-Object { $_.Model -ceq 'Z05MO01A' -and $_.Material -ceq 'Mat_z01ds02_' -and $_.Texture -ceq 'z01ds02' })
    Assert 'Z05M01 binds z01ds02 by the proved cross-area identical-copy rule' ($zCross.Count -eq 1 -and $zCross[0].TextureSource -ceq 'cross-area identical-copy fallback (2 identical banks): Z01M01/Z01M01T1.nsbtx' -and $zCross[0].PaletteSource -ceq 'cross-area identical-copy fallback (2 identical banks): Z01M01/Z01M01T1.nsbtx')
    Assert 'Z05M01 reports no missing texture or marker after cross-area binding' (@($reportZ.Missing | Where-Object { $_.Kind -ceq 'missing-texture' }).Count -eq 0 -and [int]$reportZ.Counts.MissingMarkers -eq 0)

    # --- H05 and X01M05: palette-less direct-colour (format 7) scene textures ---
    foreach ($directCase in @(@('H05', 'H05M0100', 'Mat_h05m01gds09_', 'h05m01gds09'), @('X01M05', 'X01M0500', 'Mat_x01m05flw01_', 'x01m05flw01'))) {
        $directArea = $directCase[0]; $directModel = $directCase[1]; $directMaterial = $directCase[2]; $directTexture = $directCase[3]
        $directDest = Join-Path $outRoot $directArea
        $directResult = [DqixMapGeometryExport]::ExportScene($options, $directArea, $directDest, $token, $true)
        $directGltf = Get-Content -LiteralPath (Join-Path $directDest ($directArea + '.gltf')) -Raw | ConvertFrom-Json
        $directReport = Get-Content -LiteralPath (Join-Path $directDest ($directArea + '.scene.json')) -Raw | ConvertFrom-Json
        $directSources = @($directReport.TextureSources | Where-Object { $_.Model -ceq $directModel -and $_.Material -ceq $directMaterial -and $_.Texture -ceq $directTexture })
        Assert "$directArea direct-colour scene texture binds with no palette" ($directSources.Count -eq 1 -and $directSources[0].Palette -ceq '' -and $directSources[0].PaletteSource -ceq 'direct colour (format 7)' -and $directSources[0].TextureSource -cmatch '^area chain ')
        Assert "$directArea reports no missing texture entry" (@($directReport.Missing | Where-Object { $_.Kind -ceq 'missing-texture' }).Count -eq 0 -and [int]$directReport.Counts.Images -gt 0)
        $directGltfMaterial = @($directGltf.materials | Where-Object { $_.name -ceq ($directModel + '_' + $directMaterial) })
        Assert "$directArea glTF material carries the direct-colour texture" ($directGltfMaterial.Count -eq 1 -and $null -ne $directGltfMaterial[0].pbrMetallicRoughness.PSObject.Properties['baseColorTexture'])
        $directImage = Join-Path $directDest ('images\\' + $directModel + '_' + $directMaterial + '.png')
        $directPng = @(Get-ChildItem -LiteralPath (Join-Path $directDest 'images') -Filter '*.png')
        Assert "$directArea writes its direct-colour PNG image" ((Test-Path -LiteralPath $directImage -PathType Leaf) -and $directPng.Count -eq [int]$directReport.Counts.Images)
    }

    # --- Source archives unchanged ---
    $unchanged = $true
    foreach ($path in $protected.Keys) { if ((Get-FileHash -LiteralPath $path).Hash -cne $protected[$path]) { $unchanged = $false } }
    Assert 'Scene export leaves every source map archive byte-identical' $unchanged

    Write-Host ("PASS: {0} map scene export checks. C01M14 nodes={1} meshes={2} materials={3} images={4} collisionNodes={5}; F02 missingMarkers={6}; D13M02 missingMarkers={7}." -f $checks, $r.SceneNodes, $r.SceneMeshes, $r.SceneMaterials, $r.SceneImages, $r.SceneCollisionNodes, $rf.SceneMissingMarkers, $rd.SceneMissingMarkers)
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
    if (!$OutputDirectory -or $OutputDirectory -like '*dqix-mapscene-*') { Remove-Item -LiteralPath $outRoot -Recurse -Force -ErrorAction SilentlyContinue }
}
