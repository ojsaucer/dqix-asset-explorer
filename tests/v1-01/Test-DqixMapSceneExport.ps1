<#
.SYNOPSIS
Exports assembled map scenes (glTF 2.0 + textures + collision + missing markers) and checks them against the scene report.
.DESCRIPTION
Real-checkpoint test. Needs a prepared workspace with the unpacked map tree and the pinned apicula
converter (passed through -Workspace or DQIX_WORKSPACE). It receives C01M14 (town), F02 (interior
with a missing converted model), and D13M02 (missing model member), checks the glTF hierarchy and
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
. (Join-Path $PSScriptRoot '..\..\Initialize-DqixSymbolsHelpers.ps1')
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
    $options.HelperHashes.Add($name, (Get-FileHash -LiteralPath (Join-Path $repo $name)).Hash)
}
$protected = @{}
foreach ($area in @('C01M14', 'F02', 'D13M02')) {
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

    # --- F02: interior with an explicitly named missing converted model marker ---
    $destF = Join-Path $outRoot 'F02'
    $rf = [DqixMapGeometryExport]::ExportScene($options, 'F02', $destF, $token, $true)
    $gltfF = Get-Content -LiteralPath (Join-Path $destF 'F02.gltf') -Raw | ConvertFrom-Json
    $reportF = Get-Content -LiteralPath (Join-Path $destF 'F02.scene.json') -Raw | ConvertFrom-Json
    $missingF = @($reportF.Missing | Where-Object { $_.Kind -ceq 'missing-geometry' -and $_.Name -ceq 'F02M0300' })
    Assert 'F02 names its missing-conversion model F02M0300 with a marker' ($missingF.Count -eq 1 -and [bool]$missingF[0].Marker -and [int]$missingF[0].PlacementKey -eq 14 -and [int]$reportF.Counts.MissingMarkers -eq 1)
    $missingGroup = @($gltfF.nodes | Where-Object { $null -ne $_.extras -and $_.extras.PSObject.Properties['kind'] -and $_.extras.kind -ceq 'missingGroup' })[0]
    $marker = ChildNode $gltfF $missingGroup 'MISSING_missing-geometry_F02M0300_p14'
    Assert 'F02 missing marker node is a magenta mesh under Missing' ($null -ne $missingGroup -and $null -ne $marker -and $null -ne $marker.mesh -and $gltfF.materials[[int]$gltfF.meshes[[int]$marker.mesh].primitives[0].material].name -ceq 'missing_marker' -and @($marker.scale).Count -eq 3 -and $marker.scale[0] -gt 0)
    Assert 'F02 model counts unchanged and collision placed' ([int]$reportF.Counts.ModelParts -eq 296 -and [int]$reportF.Counts.ModelVertices -eq 132446 -and [int]$reportF.Counts.ModelTriangles -eq 5015 -and [int]$reportF.Counts.CollisionNodes -eq 1 -and [int]$reportF.Counts.CollisionTriangles -eq 850)
    Assert 'F02 texture provenance only uses area chain F02M00T1 or own TEX0' (@($reportF.TextureSources | Where-Object { $_.TextureSource -notmatch '^(model TEX0|area chain F02M00T1)$' -or $_.PaletteSource -notmatch '^(model TEX0|area chain F02M00T1)$' }).Count -eq 0)

    # --- D13M02: missing model member + missing conversion + packages ---
    $destD = Join-Path $outRoot 'D13M02'
    $rd = [DqixMapGeometryExport]::ExportScene($options, 'D13M02', $destD, $token, $true)
    $gltfD = Get-Content -LiteralPath (Join-Path $destD 'D13M02.gltf') -Raw | ConvertFrom-Json
    $reportD = Get-Content -LiteralPath (Join-Path $destD 'D13M02.scene.json') -Raw | ConvertFrom-Json
    $missingModel = @($reportD.Missing | Where-Object { $_.Kind -ceq 'missing-model' -and $_.Name -ceq 'D13M0203' })
    $missingGeo = @($reportD.Missing | Where-Object { $_.Kind -ceq 'missing-geometry' -and $_.Name -ceq 'D13M0202' })
    $markerModel = @($gltfD.nodes | Where-Object { $_.name -ceq 'MISSING_missing-model_D13M0203_p15' })
    $markerGeo = @($gltfD.nodes | Where-Object { $_.name -ceq 'MISSING_missing-geometry_D13M0202_p14' })
    $p15 = NodeByExtras $gltfD 'placement' 15
    Assert 'D13M02 names missing model and missing geometry with markers' ($missingModel.Count -eq 1 -and $missingGeo.Count -eq 1 -and $markerModel.Count -eq 1 -and $markerGeo.Count -eq 1 -and [int]$reportD.Counts.MissingMarkers -eq 2)
    Assert 'D13M02 missing-model placement stays as an empty node, not a guessed mesh' ($null -ne $p15 -and $p15.name -ceq 'p15_D13M0203' -and $null -eq $p15.PSObject.Properties['mesh'] -and @($reportD.Missing | Where-Object { $_.Kind -ceq 'package-state' -and !$_.Marker }).Count -eq 4)
    Assert 'D13M02 collision is placed by direct 0x6F keys' ([int]$reportD.Counts.CollisionNodes -eq 4 -and [int]$reportD.Counts.CollisionTriangles -eq 257 -and @($reportD.Collisions | Where-Object { !$_.DirectPlacement -or $_.Unplaced }).Count -eq 0)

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
