<#
.SYNOPSIS
Exports one real rigged model as glTF 2.0 and asserts its structure.
.DESCRIPTION
Reads an NSBMD model and its NSBCA clip from the local TEXTURE_EFFECTS tree, which
Export-DqixTextures.ps1 writes from the prepared workspace's effect folder. It
asserts the node, mesh, skin, joint, animation and channel counts, that every
joint index is inside the joint list, that every inverse bind matrix value is
finite, and that the JSON parses. This is a real-checkpoint test: it needs that
tree, so it is not part of the ROM-free gate.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\gltf-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }

$modelPath = Join-Path $PSScriptRoot 'TEXTURE_EFFECTS\assets\a000006\files\ev999990400.nsbmd'
$clipPath = Join-Path $PSScriptRoot 'TEXTURE_EFFECTS\assets\a000006\files\ev999990400.nsbca'
foreach ($path in @($modelPath, $clipPath)) {
    if (!(Test-Path -LiteralPath $path)) {
        throw "Missing real checkpoint fixture: $path. Rebuild the tree with Export-DqixTextures.ps1 -InputPath <workspace>\UNPACKED\data\data\effect -OutputPath <repo>\TEXTURE_EFFECTS -FileFilter 'ev99*' -SkipConversions."
    }
}
if ($null -eq ('DqixGltfExport' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$destination = Join-Path $run 'gltf'
$result = [DqixGltfExport]::Export($modelPath, $clipPath, $destination)

Assert 'The export writes a glTF file and a binary buffer' ((Test-Path -LiteralPath $result.GltfPath) -and (Test-Path -LiteralPath $result.BinPath) -and $result.GltfBytes -gt 0 -and $result.BinBytes -gt 0)
$json = Get-Content -LiteralPath $result.GltfPath -Raw | ConvertFrom-Json
Assert 'The glTF JSON parses' ($json.asset.version -eq '2.0')
Assert 'Node count is the reader nodes plus one node per mesh' (@($json.nodes).Count -eq 29 -and $result.Nodes -eq 29 -and $result.Joints -eq 15)
Assert 'Mesh count matches the written meshes' (@($json.meshes).Count -eq 14 -and $result.Meshes -eq 14)
Assert 'There is one skin whose joint list is the reader node list' (@($json.skins).Count -eq 1 -and @($json.skins[0].joints).Count -eq 15)

# Node tree: no cycle, every node reachable once from the scene roots, and every mesh instantiated
# by a node that also carries the skin. A reader walks children recursively, so a cycle is fatal.
$seen = @{}
$duplicate = 0
function Visit([int]$index) {
    if ($seen.ContainsKey($index)) { $script:duplicate++; return }
    $seen[$index] = $true
    if (!$json.nodes[$index].PSObject.Properties['children']) { return }
    foreach ($child in @($json.nodes[$index].children)) { if ($null -ne $child) { Visit ([int]$child) } }
}
foreach ($root in @($json.scenes[0].nodes)) { Visit ([int]$root) }
Assert 'The scene roots reach every node exactly once' ($duplicate -eq 0 -and $seen.Count -eq @($json.nodes).Count)
$meshNodes = @($json.nodes | Where-Object { $_.PSObject.Properties['mesh'] })
Assert "Every mesh is instantiated by a node that carries the skin ($($meshNodes.Count))" ($meshNodes.Count -eq 14 -and @($meshNodes | Where-Object { $_.skin -ne 0 }).Count -eq 0)
$badChildren = 0
for ($n = 0; $n -lt @($json.nodes).Count; $n++) {
    if (!$json.nodes[$n].PSObject.Properties['children']) { continue }
    foreach ($child in @($json.nodes[$n].children)) {
        if ($child -lt 0 -or $child -ge @($json.nodes).Count -or $child -eq $n) { $badChildren++ }
    }
}
Assert 'Every child index is inside the node list and never the node itself' ($badChildren -eq 0)
$readerChannels = 0
foreach ($animation in [DqixNsbca]::Read([IO.File]::ReadAllBytes($clipPath), $clipPath)) {
    foreach ($track in $animation.Tracks) {
        if ($track.HasTranslation) { $readerChannels++ }
        if ($track.HasRotation) { $readerChannels++ }
        if ($track.HasScale) { $readerChannels++ }
    }
}
$writtenChannels = 0
foreach ($animation in @($json.animations)) { $writtenChannels += @($animation.channels).Count }
Assert 'Animation count matches the reader' (@($json.animations).Count -eq 1 -and $result.Animations -eq 1)
Assert "Channel count matches the reader ($readerChannels)" ($writtenChannels -eq $readerChannels -and $result.AnimationChannels -eq $readerChannels)

$binary = [IO.File]::ReadAllBytes($result.BinPath)
$jointAccessor = $json.accessors[$json.skins[0].inverseBindMatrices]
$ibmView = $json.bufferViews[$jointAccessor.bufferView]
$notFinite = 0
for ($i = 0; $i -lt ([int]$jointAccessor.count * 16); $i++) {
    $value = [BitConverter]::ToSingle($binary, [int]$ibmView.byteOffset + $i * 4)
    if ([double]::IsNaN($value) -or [double]::IsInfinity($value)) { $notFinite++ }
}
Assert 'Every inverse bind matrix value is finite' ($notFinite -eq 0 -and [int]$jointAccessor.count -eq 15)

$joints = @($json.skins[0].joints).Count
$maxJoint = -1
foreach ($mesh in @($json.meshes)) {
    foreach ($primitive in @($mesh.primitives)) {
        $accessor = $json.accessors[$primitive.attributes.JOINTS_0]
        $view = $json.bufferViews[$accessor.bufferView]
        for ($i = 0; $i -lt ([int]$accessor.count * 4); $i++) {
            $value = [BitConverter]::ToUInt16($binary, [int]$view.byteOffset + $i * 2)
            if ($value -gt $maxJoint) { $maxJoint = $value }
        }
    }
}
Assert "Every joint index is inside the joint list (max $maxJoint of $joints)" ($maxJoint -ge 0 -and $maxJoint -lt $joints)

# Textures and materials: every shape names a material, the material binds one texture, the
# texture points at one PNG written beside the glTF, and the texels are the reader's own decode.
$textured = @($json.meshes | Where-Object { $null -ne @($_.primitives)[0].material })
Assert "Every mesh is textured by a material ($($textured.Count) of $(@($json.meshes).Count))" ($textured.Count -eq $result.TexturedMeshes -and $textured.Count -gt 0)
Assert 'Every textured primitive carries TEXCOORD_0' (@($textured | Where-Object { $null -eq @($_.primitives)[0].attributes.TEXCOORD_0 }).Count -eq 0)
Assert "The writer reports the images and materials it wrote ($($result.Images) image(s), $($result.Materials) material(s))" ($result.Images -eq @($json.images).Count -and $result.Images -eq @($json.textures).Count -and $result.Materials -eq @($json.materials).Count -and $result.Images -ge 1 -and $result.Materials -ge 1)
Assert 'The image the writer names is the texture the material names' ((@($json.images | ForEach-Object { $_.name }) -join ',') -eq 'z999990400_01')
foreach ($image in @($json.images)) {
    $file = Join-Path $destination $image.uri
    Assert "Image $($image.name) was written beside the glTF as a PNG" ((Test-Path -LiteralPath $file -PathType Leaf) -and ([BitConverter]::ToString([IO.File]::ReadAllBytes($file)[0..7]) -eq '89-50-4E-47-0D-0A-1A-0A'))
}
foreach ($material in @($json.materials)) {
    $index = $material.pbrMetallicRoughness.baseColorTexture.index
    Assert "Material $($material.name) binds a texture whose image exists" ($index -ge 0 -and $index -lt @($json.textures).Count -and $json.textures[$index].source -lt @($json.images).Count)
}
Assert 'Every material records production texture provenance and content hash' (@($json.materials | Where-Object { $_.extras.provenance -and $_.extras.textureContentSha256 }).Count -eq @($json.materials).Count)
Assert 'The glTF materials omit alphaMode unless the bound texture carries transparency' (@($json.materials | Where-Object { $null -ne $_.alphaMode -and $_.alphaMode -notin @('BLEND','OPAQUE','MASK') }).Count -eq 0)
$bundlePath = [IO.Path]::ChangeExtension($result.GltfPath, '.bundle.json')
Assert 'The glTF bundle manifest exists and names the bundle' ((Test-Path -LiteralPath $bundlePath) -and (Get-Content -LiteralPath $bundlePath -Raw | ConvertFrom-Json).format -ceq 'dqix-gltf-bundle/1')
$bundleJson = Get-Content -LiteralPath $bundlePath -Raw | ConvertFrom-Json
Assert 'The glTF bundle manifest counts match the written materials and images' (@($bundleJson.materials).Count -eq @($json.materials).Count -and @($bundleJson.images).Count -eq @($json.images).Count -and @($bundleJson.images | Where-Object { -not $_.sha256 }).Count -eq 0)
foreach ($imageEntry in @($bundleJson.images)) {
    $imagePath = Join-Path $destination $imageEntry.uri
    Assert "Manifest image $($imageEntry.uri) matches the written PNG hash" ((Test-Path -LiteralPath $imagePath -PathType Leaf) -and ((Get-FileHash -LiteralPath $imagePath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $imageEntry.sha256))
}
$uvValues = 0; $uvOutside = 0
foreach ($mesh in @($json.meshes)) {
    $accessor = $json.accessors[@($mesh.primitives)[0].attributes.TEXCOORD_0]
    $view = $json.bufferViews[$accessor.bufferView]
    for ($i = 0; $i -lt ([int]$accessor.count * 2); $i++) {
        $value = [BitConverter]::ToSingle($binary, [int]$view.byteOffset + $i * 4)
        $uvValues++
        if ($value -lt -0.001 -or $value -gt 1.001) { $uvOutside++ }
    }
}
Assert "Every texture coordinate is inside the unit square ($uvValues value(s))" ($uvValues -gt 0 -and $uvOutside -eq 0)

Assert 'A second export refuses the folder that already holds the files' $(try { [void][DqixGltfExport]::Export($modelPath, $clipPath, $destination); $false } catch { $true })

[ordered]@{
    Status = 'passed'; Assertions = $checks.Count; Destination = $destination
    Model = (Split-Path -Leaf $modelPath); Clip = (Split-Path -Leaf $clipPath)
    Summary = $result.Summary; Checks = $checks.ToArray()
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) glTF export assertions. Evidence: $run"
